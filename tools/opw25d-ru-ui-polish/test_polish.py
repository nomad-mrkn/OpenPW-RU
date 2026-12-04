import hashlib
import os
import re
import subprocess
from pathlib import Path
from zipfile import ZipFile

import pytest
import yaml
from PIL import ImageFont

ROOT = Path(__file__).resolve().parents[2]
FORK = "c2dd5d33f07277decfb08d78d06b9bbf8de18729"
ENGINE = "a539bcd57def6eab4319c2a34c46635d46a57fd3"
ARCHIVE_SHA256 = "10bd832f730fa0ba0f762bc224356cf992c76d5e6d67402568b01fa79ab390b3"
BASELINE_PATCHES = (
    "packaging/mp3sharp/openra-1.0.5-opw7.1.patch",
    "packaging/eluant/openra-1.0.23-opw6.697.patch",
    "tools/patches/openra-viewport-edge-scroll.patch",
    "tools/patches/openra-skirmish-lobby-locale.patch",
    "tools/patches/openra-settings-values-fluent.patch",
    "tools/patches/openra-campaign-settings-ui.patch",
    "tools/patches/openra-singleplayer-messages.patch",
)
PATCH = ROOT / "tools/patches/openra-ru-ui-polish.patch"


@pytest.fixture(scope="module")
def patched_engine(tmp_path_factory):
    source = os.environ.get("OPW25D_ENGINE_ARCHIVE")
    if not source:
        pytest.skip("Set OPW25D_ENGINE_ARCHIVE to the pinned OpenRA source ZIP")
    with Path(source).open("rb") as stream:
        assert hashlib.file_digest(stream, "sha256").hexdigest() == ARCHIVE_SHA256

    stage = tmp_path_factory.mktemp("openra")
    engine = stage / f"OpenRA-{ENGINE}"
    directory = engine.relative_to(ROOT).as_posix()
    with ZipFile(source) as archive:
        archive.extractall(stage)
    for path in BASELINE_PATCHES:
        pinned = subprocess.check_output(["git", "show", f"{FORK}:{path}"], cwd=ROOT, timeout=15)
        assert read(ROOT / path).encode("utf-8") == pinned, path
        flags = ["--unidiff-zero"] if path.startswith("packaging/eluant/") else []
        subprocess.run(
            ["git", "apply", f"--directory={directory}", *flags, "-"],
            cwd=ROOT,
            input=pinned,
            check=True,
            timeout=15,
        )

    patch_command = ["git", "apply", f"--directory={directory}"]
    for flags in (["--check"], [], ["--reverse", "--check"]):
        subprocess.run([*patch_command, *flags, PATCH], cwd=ROOT, check=True, timeout=15)
    return engine


def read(path):
    return path.read_text(encoding="utf-8")


def parse_miniyaml(path):
    # MiniYaml's Logic property can have both a value and child arguments.
    text = re.sub(r"^([\t ]*Logic): .+$", r"\1:", read(path), flags=re.MULTILINE)
    return yaml.compose(text.expandtabs(4))


def yaml_node(node, key, default=None):
    return next((value for name, value in node.value if name.value == key), default)


def nested(node, *keys):
    for key in keys:
        node = yaml_node(node, key)
    return node


def width(node, parent):
    first, *reductions = yaml_node(node, "Width").value.split(" - ")
    return (parent if first == "PARENT_WIDTH" else int(first)) - sum(map(int, reductions))


def ftl_value(path, key):
    return re.search(rf"^{key} = (.+)$", read(path), re.MULTILINE)[1]


def test_account_description_reflows_at_1920x1080(patched_engine, capsys):
    chrome = patched_engine / "mods/common/chrome"
    settings = yaml_node(parse_miniyaml(chrome / "settings.yaml"), "Background@SETTINGS_PANEL")
    gameplay = yaml_node(parse_miniyaml(chrome / "settings-gameplay.yaml"), "Container@GAMEPLAY_PANEL")
    gameplay_panel = nested(settings, "Children", "Container@PANEL_CONTAINER", "Children", "Container@PANEL_TEMPLATE")
    scroll_panel = nested(gameplay, "Children", "ScrollPanel@SETTINGS_SCROLLPANEL")
    panel_width = width(settings, 1920)
    scroll_width = width(scroll_panel, width(gameplay, width(gameplay_panel, panel_width)))
    rows = [row for _, row in yaml_node(scroll_panel, "Children").value]
    for desc_index, row in enumerate(rows):
        children = yaml_node(row, "Children")
        label = yaml_node(children, "Label@FORUM_PROFILE_DESCRIPTION") if children else None
        if label:
            break
    assert label is not None
    assert yaml_node(label, "Text").value == "label-forum-profile-description"
    assert yaml_node(label, "Align").value == "Center"
    label_width = width(label, width(row, scroll_width))
    assert label_width == 646

    font_name = yaml_node(label, "Font").value
    fonts = parse_miniyaml(ROOT / "mods/pw/mod.chrome.yaml")
    font_spec = nested(fonts, "Fonts", font_name)
    assert yaml_node(font_spec, "Font").value == "common|FreeSans.ttf"
    font_size = int(yaml_node(font_spec, "Size").value)
    font = ImageFont.truetype(patched_engine / "mods/common/FreeSans.ttf", font_size)

    def measure(text):
        # SpriteFont.Measure sums individual hinted glyph advances without kerning.
        return sum(round(font.getlength(char)) for char in text)

    def wrapped_lines(text):
        lines = [text]
        for index, line in enumerate(lines):
            if measure(line) <= label_width:
                continue
            split = max(i for i, char in enumerate(line) if char == " " and measure(line[:i]) <= label_width)
            lines[index] = line[:split]
            lines.insert(index + 1, line[split + 1:])
        return lines

    en = ftl_value(patched_engine / "mods/common/fluent/chrome.ftl", "label-forum-profile-description")
    ru = ftl_value(ROOT / "mods/pw/fluent/ru/ui.ftl", "label-forum-profile-description")
    assert measure(en) <= label_width < measure(ru)
    lines = wrapped_lines(ru)
    assert len(lines) == 2
    assert " ".join(lines) == ru
    assert all(measure(line) <= label_width for line in lines)

    row_height = int(yaml_node(row, "Height").value)
    label_height = int(yaml_node(label, "Height").value)
    assert row_height == label_height == 10
    resized = row_height + max(label_height, font_size * len(lines)) - label_height
    assert resized == 24
    gap = int(yaml_node(scroll_panel, "ItemSpacing").value)
    next_row = rows[desc_index + 1]
    nested(next_row, "Children", "Container@USERNAME_CONTAINER", "Children", "TextField@USERNAME")
    nested(next_row, "Children", "Container@PASSWORD_CONTAINER", "Children", "PasswordField@PASSWORD")
    preceding_heights = (yaml_node(child, "Height") for child in rows[:desc_index])
    row_y = int(yaml_node(scroll_panel, "TopBottomSpacing").value) + sum(
        (int(height.value) if height else 0) + gap for height in preceding_heights
    )
    next_row_y = row_y + resized + gap
    assert next_row_y - (row_y + row_height + gap) == 14
    panel_height = int(yaml_node(settings, "Height").value)
    assert "".join(yaml_node(settings, "Y").value.split()) == "(WINDOW_HEIGHT-HEIGHT)/2"
    scroll_y = (1080 - panel_height) // 2 + int(yaml_node(gameplay_panel, "Y").value)
    assert yaml_node(gameplay_panel, "Height").value == "PARENT_HEIGHT - 105"
    viewport_height = panel_height - 105
    assert next_row_y + int(yaml_node(next_row, "Height").value) <= viewport_height
    assert scroll_y + viewport_height <= 1080

    logic = read(patched_engine / "OpenRA.Mods.Common/Widgets/Logic/Settings/GamePlaySettingsLogic.cs")
    fit = logic.index('GetOrNull<LabelWidget>("FORUM_PROFILE_DESCRIPTION")')
    resize = logic.index("description.Parent.Bounds.Height += description.Bounds.Height - height;", fit)
    assert logic.index("description.WordWrap = true;", fit) < resize
    assert logic.index("description.IncreaseHeightToFitCurrentText();", fit) < resize
    assert resize < logic.index("SettingsUtils.AdjustSettingsScrollPanelLayout(scrollPanel);", fit)
    with capsys.disabled():
        print(
            f"OPW25D_ACCOUNT_LAYOUT_FOCUSED PASS ({label_width}px available, "
            f"English {measure(en)}px, Russian {measure(ru)}px → "
            f"{[measure(line) for line in lines]}px, row {row_height}→{resized}px)"
        )


def test_conversion_stage_keys_follow_installer_ids():
    stages = read(ROOT / "OpenRA.Mods.Pw/AssetInstaller/Stages.cs")
    ids = set(re.findall(r'new\("([a-z]+)",', stages))
    content = read(ROOT / "mods/pw-content/fluent/ru/content.ftl")
    assert set(re.findall(r"^pw-content-stage-([a-z]+) =", content, re.MULTILINE)) == ids

    logic = read(ROOT / "OpenRA.Mods.Pw/Widgets/Logic/PwContentLogic.cs")
    assert 'uiLocale.TryGetMessage($"pw-content-stage-{stage.Name}", out var description)' in logic
    assert "return stage.Description;" in logic
    assert "currentStage = GetStageDescription(stage);" in logic


def test_release_name_actors_are_in_primitive_production():
    rules = ROOT / "mods/pw/rules/primitive"
    units = parse_miniyaml(rules / "units.yaml")
    types = nested(units, "primitive-buildman", "Builder", "Types").value
    assert "primitive-house" in [name.strip() for name in types.split(",")]

    upgrades = parse_miniyaml(rules / "upgrades.yaml")
    queue = nested(upgrades, "primitive-upgrade-fall-out-for-chief-1", "Buildable", "Queue")
    assert queue.value == "primitive-sanctuary"
