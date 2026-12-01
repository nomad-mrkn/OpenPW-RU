import re
from pathlib import Path

import pytest

TOOLS = Path(__file__).resolve().parent
ROOT = TOOLS.parents[1]
LOCALE_MANIFEST = ROOT / "mods/pw/mod.locale.yaml"
EN_SETTINGS = ROOT / "mods/pw/fluent/en/settings.ftl"
RU_SETTINGS = ROOT / "mods/pw/fluent/ru/settings.ftl"
RU_CONTENT = ROOT / "mods/pw-content/fluent/ru/content.ftl"
EN_CONTENT = ROOT / "mods/pw-content/fluent/content.ftl"
ENGINE_PATCH = ROOT / "tools/patches/openra-settings-values-fluent.patch"
PW_CONTENT_LOGIC = ROOT / "OpenRA.Mods.Pw/Widgets/Logic/PwContentLogic.cs"


def fluent_keys(path):
    text = path.read_bytes().decode("utf-8")
    keys = re.findall(r"(?m)^([a-z0-9][a-z0-9-]*)\s*=", text)
    return text, set(keys)


def test_locale_manifest_registers_the_settings_catalog_before_the_overlay():
    lines = LOCALE_MANIFEST.read_text(encoding="utf-8").splitlines()
    entries = [line.strip() for line in lines if line.startswith("\t")]
    assert entries == [
        "common|fluent/ingame-debug.ftl",
        "pw-ui|settings.ftl",
        "pw-ui|ui.ftl",
    ]
    assert lines[-1].startswith("\tpw-ui|ui.ftl")


def test_settings_catalog_pair_is_utf8_without_bom():
    for path in (EN_SETTINGS, RU_SETTINGS):
        data = path.read_bytes()
        assert not data.startswith(b"\xef\xbb\xbf")
        data.decode("utf-8")


def test_english_settings_catalog_is_a_stub_of_the_engine_base():
    text = EN_SETTINGS.read_text(encoding="utf-8")
    assert [line for line in text.splitlines() if line.strip()] == [
        "# English messages are already loaded by mod.chrome.yaml."
    ]


def test_russian_settings_catalog_covers_the_gl_profile_values():
    text, keys = fluent_keys(RU_SETTINGS)
    assert "options-gl-profile" in keys
    assert text.count(".automatic = Автоматически") == 1
    assert text.count(".angle = ANGLE") == 1
    assert text.count(".modern = Современный") == 1
    assert text.count(".embedded = Встроенный") == 1


@pytest.mark.parametrize(
    ("key", "expected"),
    [
        ("label-pw-content-title", "Файлы игры Primitive Wars"),
        ("button-pw-content-browse", "Выбрать папку…"),
        ("button-pw-content-install", "Установить"),
        ("button-pw-content-reinstall", "Установить снова"),
        ("button-pw-content-play", "Играть"),
        ("button-pw-content-quit", "Выход"),
        ("pw-content-installing", "Преобразование файлов игры…"),
        ("pw-content-failed", "Преобразование не удалось."),
        (
            "pw-content-browse-title",
            "Выберите папку Primitive Wars (ту, где лежат файлы Jw2_*.trc)",
        ),
    ],
)
def test_russian_dialog_catalog_values(key, expected):
    text = RU_CONTENT.read_bytes().decode("utf-8")
    match = re.search(rf"(?m)^{re.escape(key)}\s*=\s*(.*)$", text)
    assert match is not None
    assert match.group(1) == expected


def test_russian_dialog_catalog_covers_every_english_dialog_key_but_the_title():
    _, english = fluent_keys(EN_CONTENT)
    _, russian = fluent_keys(RU_CONTENT)
    assert english - russian == {"mod-title"}


def test_russian_dialog_catalog_keeps_the_dialog_placeables():
    text = RU_CONTENT.read_bytes().decode("utf-8")
    assert "pw-content-converting = { $stage }" in text
    match = re.search(r"(?m)^pw-content-not-game-folder = (.*)$", text)
    assert "{ $folder }" in match.group(1)
    assert "{ $missing }" in match.group(1)


def test_engine_patch_targets_the_three_settings_sites():
    text = ENGINE_PATCH.read_bytes().decode("utf-8")
    headers = [line for line in text.splitlines() if line.startswith("diff --git")]
    assert headers == [
        "diff --git a/OpenRA.Mods.Common/Widgets/Logic/Settings/InputSettingsLogic.cs b/OpenRA.Mods.Common/Widgets/Logic/Settings/InputSettingsLogic.cs",
        "diff --git a/OpenRA.Mods.Common/Widgets/Logic/Settings/DisplaySettingsLogic.cs b/OpenRA.Mods.Common/Widgets/Logic/Settings/DisplaySettingsLogic.cs",
        "diff --git a/mods/common/fluent/common.ftl b/mods/common/fluent/common.ftl",
    ]
    for wired in (
        "mouseScrollDropdown.GetText = () => FluentProvider.GetMessage(MouseScrollFluentKeys[gameSettings.MouseScroll]);",
        "zoomModifierDropdown.GetText = () => ModifiersExts.DisplayString(gameSettings.ZoomModifier);",
        "var glProfileLabel = new CachedTransform<GLProfile, string>(p => FluentProvider.GetMessage(GLProfileFluentKeys[p]));",
        "var label = FluentProvider.GetMessage(GLProfileFluentKeys[o]);",
        ".modern = Modern",
    ):
        assert wired in text


def test_pwcontent_logic_routes_the_dialog_through_the_overlay_lookup():
    text = PW_CONTENT_LOGIC.read_bytes().decode("utf-8")
    assert "LoadUiLocale(Game.ModData.DefaultFileSystem);" in text
    assert (
        'Get<LabelWidget>("TITLE").GetText = () => GetMessage("label-pw-content-title");'
        in text
    )
    assert 'GetText = () => GetMessage("button-pw-content-browse");' in text
    assert 'ImmutableArray.Create("pwcontent|fluent/ru/content.ftl")' in text
    # Every remaining provider call is the single fallback inside the overlay lookup.
    assert len(re.findall(r"(?m)\bFluentProvider\.GetMessage\(", text)) == 1
    # The dialog sites never resolve through the provider directly any more.
    assert "FluentProvider.GetMessage(state ==" not in text
    assert 'FluentProvider.GetMessage("pw-content-' not in text
