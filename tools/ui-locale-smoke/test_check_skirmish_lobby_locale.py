import re
import subprocess
from pathlib import Path

import pytest
from check_skirmish_lobby_locale import FROZEN_PATHS, read_ids

TOOLS = Path(__file__).resolve().parent
ROOT = TOOLS.parents[1]
CHROME = ROOT / "mods/pw/fluent/chrome.ftl"
RUSSIAN = ROOT / "mods/pw/fluent/ru/ui.ftl"
MAPS_CS = ROOT / "OpenRA.Mods.Pw/AssetInstaller/Maps.cs"
PATCH = ROOT / "tools/patches/openra-skirmish-lobby-locale.patch"

MESSAGE = re.compile(
    r"^(map-title-[a-z0-9-]+|map-category-[a-z0-9-]+|label-skirmish-game) = (.+)$",
    re.MULTILINE,
)
FACTION = re.compile(r"^faction-random =$", re.MULTILINE)
ATTRIBUTES = re.compile(r"^    \.(\w+) = ", re.MULTILINE)
BOTS = ("bot-easy", "bot-medium", "bot-campaign")


def catalog(path):
    return path.read_text(encoding="utf-8")


def opw15_messages(path):
    return {match.group(1): match.group(2) for match in MESSAGE.finditer(catalog(path))}


@pytest.mark.parametrize("ids", [("a", "a"), ("z", "a"), ()])
def test_pin_rejects_duplicate_unsorted_and_empty_ids(tmp_path, ids):
    pin = tmp_path / "inventory.tsv"
    pin.write_text(
        "id\tdefinition\n" + "".join(f"{key}\tbase.ftl\n" for key in ids),
        encoding="utf-8",
    )

    with pytest.raises(ValueError, match="sorted, unique IDs"):
        read_ids(pin)


def test_opw15_english_and_russian_catalogs_cover_the_same_keys():
    english, russian = opw15_messages(CHROME), opw15_messages(RUSSIAN)

    assert (
        len(english) == 20
    )  # label-skirmish-game, Conquest and the 18 lobby map titles
    assert set(english) == set(russian)
    assert all(english[key] != russian[key] for key in english)


def test_opw15_map_title_keys_use_the_converter_slug_rule():
    slug_line = re.search(
        r"static string Slug\(string title\) => Regex\.Replace\(title\.ToLowerInvariant\(\), \"([^\"]+)\", \"-\"\)\.Trim\('-'\);",
        catalog(MAPS_CS),
    )
    assert slug_line is not None
    pattern = slug_line.group(1)

    def slug(title):
        return re.sub(pattern, "-", title.lower()).strip("-")

    titles = {
        key: value
        for key, value in opw15_messages(CHROME).items()
        if key.startswith("map-title-")
    }
    assert len(titles) == 18
    for key, title in titles.items():
        assert key == f"map-title-{slug(title)}"


def test_opw15_patch_helper_matches_the_converter_slug_rule():
    patch = PATCH.read_text(encoding="utf-8")

    assert "label-skirmish-game" in patch and '"Skirmish Game"' in patch
    helper = re.search(
        r"\+.*Regex\.Replace\(value\.ToLowerInvariant\(\), \"([^\"]+)\", \"-\"\)\.Trim\('-'\)",
        patch,
    )
    maps = re.search(
        r"Regex\.Replace\(title\.ToLowerInvariant\(\), \"([^\"]+)\"", catalog(MAPS_CS)
    )
    assert helper is not None and maps is not None
    assert helper.group(1) == maps.group(1)


def test_opw15_russian_overrides_keep_the_english_attribute_shape():
    russian = catalog(RUSSIAN)
    block = russian[russian.index("faction-random =") : russian.index("\nbot-easy =")]

    assert FACTION.search(catalog(ROOT / "mods/pw/fluent/rules.ftl"))
    attributes = [
        ATTRIBUTES.match(line).group(1)
        for line in block.splitlines()
        if line.startswith("    .")
    ]
    assert {"name", "description"} == set(attributes)
    for bot in BOTS:
        block = russian[russian.index(bot + " =") :]
        assert re.match(r"^    \.name = ", block.splitlines()[1])


def test_opw15_catalogs_stay_utf8_without_bom():
    for path in (CHROME, RUSSIAN):
        data = path.read_bytes()
        assert not data.startswith(b"\xef\xbb\xbf")
        assert data.startswith(b"##")
        assert b"\r\n" in data  # the pinned CRLF endings of the existing catalogs


def test_lane_frozen_paths_are_unchanged():
    result = subprocess.run(
        ["git", "diff", "--quiet", "HEAD", "--", *FROZEN_PATHS],
        cwd=ROOT,
        check=False,
    )
    assert result.returncode == 0
