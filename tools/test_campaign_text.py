"""Exercise campaign text and audio conversion with synthetic TRCs and the built OpenPW utility.

Set OPENPW_CAMPAIGN_CONVERTER_ROOT to the built tree with engine/bin and mods,
and DOTNET_ROOT to the .NET SDK directory. Run pytest tools/test_campaign_text.py.
"""

import json
import os
import shutil
import struct
import subprocess
from pathlib import Path

import pytest

pytestmark = pytest.mark.skipif(
    "OPENPW_CAMPAIGN_CONVERTER_ROOT" not in os.environ,
    reason="requires a built OpenPW converter",
)

# MPEG-1 Layer III, 128 kbps, 44.1 kHz. Synthetic frames and a trailing ID3v1 tag.
MP3_FRAME = bytes.fromhex("fffb90c4") + bytes(413)
MP3 = MP3_FRAME * 2 + b"TAG" + bytes(125)
RESERVED_PREFIX = bytes(417)


@pytest.fixture(scope="module", autouse=True)
def suppress_windows_crash_dialogs():
    # The utility exits with an unhandled exception on an invalid source section.
    if os.name != "nt":
        yield
        return

    from ctypes import windll

    kernel = windll.kernel32
    previous = kernel.GetErrorMode()
    kernel.SetErrorMode(previous | 0x0002)  # SEM_NOGPFAULTERRORBOX
    try:
        yield
    finally:
        kernel.SetErrorMode(previous)


def write_trc(path, sections):
    count = len(sections)
    data_offset = 32 + 32 * count
    header = struct.pack("<4sIII16x", b"TRC\x1a", count, count, data_offset)
    directory = bytearray()
    payload = bytearray()
    for name, data in sections.items():
        size = len(data)
        directory.extend(
            struct.pack(
                "<12sIIIHHI", name.encode("ascii"), len(payload), size, size, 0, 0, 0
            )
        )
        payload.extend(data)
    path.write_bytes(header + directory + payload)


def make_campaign(
    source,
    encoding,
    title_field,
    speaker,
    message,
    intro=MP3,
    outro=MP3,
    heading=None,
    title="Sample",
    objective=None,
    objective_field=None,
    story=(),
    player_races=None,
    action15_player=None,
    transmission=None,
    first_picture=1,
    starting_score=None,
    recap=None,
):
    source.mkdir()
    for archive in (1, 2, 5, 7, 9, 11, 12, 15, 16):
        write_trc(source / f"Jw2_{archive:02d}.trc", {})
    # The preview samples the first pixel of the jungle tileset.
    write_trc(source / "Jw2_03.trc", {"terrain": bytes(0x800)})

    p_map = bytearray(0x16C)
    struct.pack_into("<III", p_map, 0x160, 0, 1, 1)
    scenario = bytearray(0x2808)
    header = f"{title_field}: {title}\r\n".encode(encoding)
    if objective is not None:
        header += f"{objective_field}: {objective}\r\n".encode(encoding)
    if heading is not None:
        header = f"  {heading}\r\n".encode(encoding) + header
    scenario[8 : 8 + len(header)] = header
    intro_text = f"#{first_picture}\r\n{speaker}\r\n\r\n{message}".encode(encoding)
    scenario[0x808 : 0x808 + len(intro_text)] = intro_text
    ending = (recap if recap is not None else f"{message}\r\n\r\n{speaker}").encode(encoding)
    scenario[0x1808 : 0x1808 + len(ending)] = ending
    script = bytearray(0x92A99C - 0x8EC420)
    trigger = 4
    action = trigger + 0x8A6
    script[trigger + 0x1BCE] = 1
    struct.pack_into("<I", script, action, 1)
    if transmission is None:
        transmission = f"  [{speaker}] -\r\n  [{message}]  "
    opening = transmission.encode(encoding)
    text = action + 0x58
    script[text : text + len(opening)] = opening
    script[text + len(opening) + 1] = ord("x")
    if action15_player is not None:
        second = 4 + 0x1C4A
        script[second + 0x1BCE] = 1
        second_action = second + 0x8A6
        struct.pack_into("<I", script, second_action, 15)
        struct.pack_into("<I", script, second_action + 8, action15_player)
    playe = bytearray(0x254)
    jw2 = bytearray(0x1440 if starting_score is None else 0x1694)
    if starting_score is not None:
        for offset, value in zip((0x1454, 0x1474, 0x15D4, 0x15F4, 0x1654, 0x1674), starting_score, strict=True):
            struct.pack_into("<I", jw2, offset, value)
        struct.pack_into("<I", playe, 0x234, 5)
    for player, race in (player_races or {}).items():
        struct.pack_into("<I", playe, 0xA4 + 4 * player, race)
    if story:
        paragraphs = "\r\n\r\n".join("\r\n".join(p.split("\n")) for p in story)
        raw = f"#1\r\n{paragraphs}\r\n".encode(encoding)
        scenario[0x808 : 0x808 + len(raw)] = raw
    write_trc(
        source / "Jw2_06.trc",
        {
            "P01_S.MP3": intro,
            "P_MAP": p_map,
            "P_SCENA": scenario,
            "P01_0.JPG": b"",
            "P01_1.JPG": b"",
            "P_PLAYE": playe,
            "P_UB": bytes(8 * 170),
            "P_SCRIP": script,
            "OBC": b"",
            "JW2": jw2,
            "MAP1": bytes(4),
            "MAP2": bytes(4),
            "MAP3": bytes(4),
            "P01_E.MP3": outro,
        },
    )


def convert_campaign(source, output, ui_locale="en"):
    root = Path(os.environ["OPENPW_CAMPAIGN_CONVERTER_ROOT"]).resolve()
    engine = root / "engine"
    dotnet = Path(os.environ["DOTNET_ROOT"]) / (
        "dotnet.exe" if os.name == "nt" else "dotnet"
    )
    return subprocess.run(
        [
            dotnet,
            engine / "bin/OpenRA.Utility.dll",
            "pw",
            "--install-assets",
            source,
            "--only",
            "campaign",
            "--out",
            output,
        ],
        cwd=engine,
        env=os.environ
        | {
            "ENGINE_DIR": str(engine),
            "MOD_SEARCH_PATHS": f"{root / 'mods'},{engine / 'mods'}",
            "OPENPW_UI_LOCALE": ui_locale,
        },
        capture_output=True,
        text=True,
        encoding="utf-8",
        timeout=45,
        check=False,
    )


def test_briefing_pictures_preserve_map_identity_on_reinstall(tmp_path):
    output = tmp_path / "output"
    mission = output / "maps/primitive-01"
    snapshots = []
    for i, marker in enumerate(("#1\r\n", "", "#1\r\n")):
        source = tmp_path / f"source-{i}"
        make_campaign(source, "cp949", "Title", "Scout", marker + "Report",
                      first_picture=0, transmission="Report")
        result = convert_campaign(source, output)
        assert result.returncode == 0, result.stdout + result.stderr
        yaml = (mission / "map.yaml").read_text(encoding="utf-8")
        assert "0: briefing-0.png|Scout\\n\\nReport" in yaml
        pictures = (mission / "briefing-pictures.txt").read_text(encoding="utf-8")
        assert pictures.splitlines() == (["0", "1"] if marker else ["0"])
        snapshots.append({p.name: p.read_bytes() for p in mission.iterdir()
                          if p.suffix in {".yaml", ".bin", ".lua"} or p.name == "map.png"})
    assert snapshots[0] == snapshots[1] == snapshots[2]


@pytest.mark.parametrize(
    "encoding,title_field,speaker,message,ui_locale",
    [
        ("cp1251", "Название", "Тест", "Пробная фраза.", "en"),
        ("cp949", "Title", "Scout 한", "Sample line.", "ru"),
    ],
    ids=["ru-source", "legacy-source"],
)
def test_campaign_text_uses_source_edition(
    tmp_path, encoding, title_field, speaker, message, ui_locale
):
    source = tmp_path / "source"
    output = tmp_path / "output"
    make_campaign(source, encoding, title_field, speaker, message)
    result = convert_campaign(source, output, ui_locale)
    assert result.returncode == 0, result.stdout + result.stderr
    mission = output / "maps/primitive-01"
    script = (mission / "mission.lua").read_text(encoding="utf-8")
    ftl = (mission / "map.ftl").read_text(encoding="utf-8")
    yaml = (mission / "map.yaml").read_text(encoding="utf-8")
    assert 'Speaker = "speaker-0", Text = "transmission-0",' in script
    assert 'Ending = "ending",' in script
    assert f"speaker-0 =\n    {speaker}\n" in ftl
    assert f"transmission-0 =\n    {message}\n" in ftl
    assert f"ending =\n    {message}\n    \n    {speaker}\n" in ftl
    assert not (mission / "campaign-score.txt").exists()
    assert speaker not in script
    assert message not in script
    assert f"    {speaker}\n\n    {message}\n" in ftl.split("objective =", 1)[0]
    assert f"0: briefing-1.png|{speaker}\\n\\n{message}" in yaml


def test_campaign_reinstall_removes_stale_starting_scores(tmp_path):
    output = tmp_path / "output"
    score = "maps/primitive-01/campaign-score.txt"
    for index, values in enumerate(((3, 2, 100, 200, 30, 40), None)):
        source = tmp_path / f"source-{index}"
        make_campaign(source, "cp949", "Title", "Scout", "March.", starting_score=values)
        result = convert_campaign(source, output)
        assert result.returncode == 0, result.stdout + result.stderr
        manifest = (output / "install-manifest.txt").read_text(encoding="utf-8").splitlines()
        assert (output / score).exists() == (values is not None)
        assert (score in manifest) == (values is not None)


def test_campaign_recap_keeps_layout_and_starting_scores(tmp_path):
    source = tmp_path / "source"
    output = tmp_path / "output"
    make_campaign(
        source, "cp949", "Title", "Scout", "March.", heading="Stage 1",
        objective_field="Objective", objective="Find\r\n    the watchtower\r\n  Location : Valley",
        recap="#-----#\r\nFirst line\r\nsecond line.\r\n\r\nLast.\r\n\r\n@",
        starting_score=(3, 2, 100, 200, 30, 40),
    )
    result = convert_campaign(source, output)
    assert result.returncode == 0, result.stdout + result.stderr
    mission = output / "maps/primitive-01"
    assert (mission / "campaign-score.txt").read_text(encoding="utf-8").splitlines() == ["Primitive 3 2 370 5"]
    ftl = (mission / "map.ftl").read_text(encoding="utf-8")
    assert "pw-recap-header =" in ftl and "  Location : Valley" in ftl
    assert "pw-recap-story =\n    First line\n    second line.\n    \n    Last.\n\n" in ftl
    assert "ending =\n    First line second line.\n    \n    Last.\n" in ftl


@pytest.mark.parametrize(
    "raw,speaker,body",
    [
        ("[Scout] - First\r\nSecond", "Scout", "First\n    Second"),
        ("[Scout] -\r\nFirst\r\nSecond", "Scout", "First\n    Second"),
        ("First\r\nLeft - right", None, "First\n    Left - right"),
    ],
)
def test_campaign_separates_speaker_only_on_the_first_line(tmp_path, raw, speaker, body):
    source = tmp_path / "source"
    output = tmp_path / "output"
    make_campaign(source, "cp949", "Title", "Scout", "Sample", transmission=raw)
    result = convert_campaign(source, output)
    assert result.returncode == 0, result.stdout + result.stderr
    mission = output / "maps/primitive-01"
    ftl = (mission / "map.ftl").read_text(encoding="utf-8")
    script = (mission / "mission.lua").read_text(encoding="utf-8")
    if speaker is None:
        assert "speaker-0 =" not in ftl
        assert 'Speaker = nil, Text = "transmission-0",' in script
    else:
        assert f"speaker-0 =\n    {speaker}\n" in ftl
        assert 'Speaker = "speaker-0", Text = "transmission-0",' in script
    assert f"transmission-0 =\n    {body}\n" in ftl


def test_campaign_uses_player_race_array_and_trigger_references(tmp_path):
    source = tmp_path / "source"
    output = tmp_path / "output"
    make_campaign(
        source,
        "cp949",
        "Title",
        "Scout",
        "Sample",
        player_races={0: 1, 2: 3},
        action15_player=2,
    )
    result = convert_campaign(source, output)
    assert result.returncode == 0, result.stdout + result.stderr
    mission = output / "maps/primitive-01"
    script = (mission / "mission.lua").read_text(encoding="utf-8")
    yaml = (mission / "map.yaml").read_text(encoding="utf-8")
    assert 'Human = "Elf",' in script
    assert '[0] = "Elf", [2] = "Demon", [8] = "Creeps"' in script
    assert "Demon = 0" in script
    assert "PlayerReference@Demon:" in yaml
    assert "\t\tFaction: demon\n" in yaml
    assert "\t\tFaction: elf\n" in yaml


def test_campaign_rejects_invalid_player_race(tmp_path):
    source = tmp_path / "source"
    output = tmp_path / "output"
    make_campaign(source, "cp949", "Title", "Scout", "Sample", player_races={0: 9})
    result = convert_campaign(source, output)
    assert result.returncode != 0
    assert "campaign P01: invalid race 9 for player 0" in result.stderr


def test_campaign_mp3_strips_only_the_reserved_prefix(tmp_path):
    source = tmp_path / "source"
    output = tmp_path / "output"
    make_campaign(
        source, "cp949", "Title", "Scout", "Sample", intro=RESERVED_PREFIX + MP3
    )

    result = convert_campaign(source, output)
    assert result.returncode == 0, result.stdout + result.stderr
    mission = output / "maps/primitive-01"
    assert (mission / "intro.mp3").read_bytes() == MP3
    assert (mission / "outro.mp3").read_bytes() == MP3


def test_campaign_decodes_raw_mpeg2_ending(tmp_path):
    source = tmp_path / "source"
    output = tmp_path / "output"
    # 24 kbps, 16 kHz, mono MPEG-2 Layer III with zero side information and payload.
    outro = (bytes.fromhex("fff338c0") + bytes(104)) * 5
    make_campaign(source, "cp949", "Title", "Scout", "Sample line.", outro=outro)
    result = convert_campaign(source, output)
    assert result.returncode == 0, result.stdout + result.stderr
    assert (output / "maps/primitive-01/outro.mp3").read_bytes() == outro
    receipt = json.loads(
        (output / "audio-decode-receipt.json").read_text(encoding="utf-8")
    )
    audio = {entry["path"]: entry for entry in receipt["files"]}
    assert audio["maps/primitive-01/outro.mp3"]["error"] is None
    assert audio["maps/primitive-01/outro.mp3"]["pcmBytes"] == 5 * 576 * 2


@pytest.mark.parametrize(
    "track",
    [
        b"",
        RESERVED_PREFIX[:-1] + MP3,
        RESERVED_PREFIX + b"\x00" + MP3,
        RESERVED_PREFIX[:-1] + b"\x01" + MP3,
        RESERVED_PREFIX + bytes.fromhex("fffbfcc4") + MP3_FRAME[4:] + MP3_FRAME,
        RESERVED_PREFIX + MP3_FRAME[:-1],
        RESERVED_PREFIX + MP3_FRAME + bytes(len(MP3_FRAME)),
    ],
    ids=[
        "empty",
        "short-prefix",
        "long-prefix",
        "nonzero-prefix",
        "invalid-frame-header",
        "truncated-frame",
        "isolated-frame",
    ],
)
def test_campaign_mp3_rejects_malformed_narration(tmp_path, track):
    source = tmp_path / "source"
    output = tmp_path / "output"
    make_campaign(source, "cp949", "Title", "Scout", "Sample", outro=track)

    result = convert_campaign(source, output)
    assert result.returncode != 0
    assert (
        "campaign: P01_E.MP3 has no valid MP3 frame at the expected boundary"
        in result.stderr
    )
    mission = output / "maps/primitive-01"
    assert not (mission / "intro.mp3").exists()
    assert not (mission / "outro.mp3").exists()


# A conversion output laid out as the game's support folder, so the production
# content mount (~^SupportDir|Content/pw/: content) reaches it.
SUPPORT_CONTENT = "game/Support/Content/pw"


def convert_into_support(tmp_path, source):
    content = tmp_path / SUPPORT_CONTENT
    result = convert_campaign(source, content)
    assert result.returncode == 0, result.stdout + result.stderr
    return content


_SMOKE_BUILD = {}


@pytest.fixture(scope="session")
def smoke_bin(tmp_path_factory):
    """tools/campaign-smoke built once against the built tree's engine."""
    if "OPENPW_CAMPAIGN_CONVERTER_ROOT" not in os.environ:
        return None
    root = Path(os.environ["OPENPW_CAMPAIGN_CONVERTER_ROOT"]).resolve()
    engine = root / "engine"
    dotnet = Path(os.environ["DOTNET_ROOT"]) / (
        "dotnet.exe" if os.name == "nt" else "dotnet"
    )
    key = (root, dotnet)
    if key not in _SMOKE_BUILD:
        build = tmp_path_factory.mktemp("smoke") / "bin"
        result = subprocess.run(
            [
                dotnet,
                "build",
                Path(__file__).parent / "campaign-smoke/CampaignSmoke.csproj",
                "-c",
                "Release",
                f"-p:OpenRAEngine={engine}",
                "-o",
                build,
                "--nologo",
                "-v",
                "q",
            ],
            capture_output=True,
            text=True,
            encoding="utf-8",
            timeout=300,
            check=False,
        )
        assert result.returncode == 0, result.stdout + result.stderr

        # The mod assemblies ObjectCreator loads from Platform.BinDir.
        for path in engine.joinpath("bin").iterdir():
            if path.name.endswith((".dll", ".deps.json", ".runtimeconfig.json")):
                shutil.copy2(path, build / path.name)
        _SMOKE_BUILD[key] = build

    return _SMOKE_BUILD[key]


def run_campaign_smoke(smoke_bin, content, expectations):
    """Run the built campaign smoke on a conversion output."""
    root = Path(os.environ["OPENPW_CAMPAIGN_CONVERTER_ROOT"]).resolve()
    engine = root / "engine"
    dotnet = Path(os.environ["DOTNET_ROOT"]) / (
        "dotnet.exe" if os.name == "nt" else "dotnet"
    )
    expectations_file = smoke_bin.parent / "expectations.json"
    expectations_file.write_text(
        json.dumps(expectations, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
    )
    run = subprocess.run(
        [
            dotnet,
            smoke_bin / "CampaignSmoke.dll",
            engine,
            root / "mods",
            content.parent.parent,
            content,
            expectations_file,
        ],
        capture_output=True,
        text=True,
        encoding="utf-8",
        timeout=120,
        check=False,
    )
    assert run.returncode == 0, run.stdout + run.stderr
    for check in ("check13", "check14"):
        assert f"{expectations[check]} PASS" in run.stdout.splitlines(), (
            run.stdout + run.stderr
        )


def test_campaign_russian_names_briefing_and_group(tmp_path, smoke_bin):
    source = tmp_path / "source"
    make_campaign(
        source,
        "cp1251",
        "Название",
        "Тест",
        "Пробная фраза.",
        heading="Первобытные Этап 1",
        title="Битва в Сельбаросе",
        objective="Уничтожить зомби в Сельбаросе",
        objective_field="Цели",
        story=("Первая строка истории.", "Вторая часть истории."),
    )
    content = convert_into_support(tmp_path, source)
    mission = content / "maps/primitive-01"

    # The browser list and the in-game info (objectives) window header.
    map_yaml = (mission / "map.yaml").read_text(encoding="utf-8")
    assert "Title: Первобытные 1: Битва в Сельбаросе\n" in map_yaml
    # The briefing reference and the map's own catalog.
    assert "FluentMessages: map.ftl\n" in map_yaml
    assert "Briefing: pw-campaign-briefing\n" in map_yaml
    assert (
        "Header: Первобытные Этап 1\\nНазвание: Битва в Сельбаросе\\n"
        "Цели: Уничтожить зомби в Сельбаросе\n" in map_yaml
    )
    assert "0: briefing-1.png|Первая строка истории.\\n\\nВторая часть истории." in map_yaml
    ftl = (mission / "map.ftl").read_text(encoding="utf-8")
    assert ftl.startswith("# Generated by install-assets")
    assert "pw-campaign-briefing =\n" in ftl
    assert "    Первобытные Этап 1\n" in ftl
    assert "    Название: Битва в Сельбаросе\n" in ftl
    assert "    Цели: Уничтожить зомби в Сельбаросе\n" in ftl
    # One blank line between the fields and the story, and between its paragraphs.
    assert (
        "    Цели: Уничтожить зомби в Сельбаросе\n\n    Первая строка истории.\n" in ftl
    )
    assert "    Первая строка истории.\n\n    Вторая часть истории.\n" in ftl
    assert "\\n" not in ftl
    # The objectives panel gets the source edition's objective.
    assert 'Objective = "objective"' in (
        mission / "mission.lua"
    ).read_text(encoding="utf-8")
    assert "objective =\n    Уничтожить зомби в Сельбаросе\n" in ftl
    # The mission browser group, in the content folder.
    missions = (content / "missions/pw.yaml").read_text(encoding="utf-8")
    assert "Кампания Первобытных:\n" in missions
    assert "\tprimitive-01:\n" in missions
    assert "\tprimitive-12:\n" in missions

    run_campaign_smoke(
        smoke_bin,
        content,
        {
            "check13": "OPW13_RU_MISSION_NAMES",
            "check14": "OPW14_RU_BRIEFING",
            "missionsGroup": "Кампания Первобытных",
            "missionFolders": [f"primitive-{n:02d}" for n in range(1, 13)],
            "maps": [
                {
                    "folder": "primitive-01",
                    "title": "Первобытные 1: Битва в Сельбаросе",
                    "briefingLines": [
                        "Первобытные Этап 1",
                        "Название: Битва в Сельбаросе",
                        "Цели: Уничтожить зомби в Сельбаросе",
                        "",
                        "Первая строка истории.",
                        "",
                        "Вторая часть истории.",
                    ],
                }
            ],
        },
    )


def test_campaign_english_names_briefing_and_group(tmp_path, smoke_bin):
    source = tmp_path / "source"
    make_campaign(
        source,
        "cp949",
        "Title",
        "Scout",
        "Sample line.",
        heading="The Primitives Stage 1",
        title="Battle at Sellbaros",
        objective="Obstruct the Skeletons",
        objective_field="Objective",
        story=("First story paragraph.", "Second story paragraph."),
    )
    content = convert_into_support(tmp_path, source)
    mission = content / "maps/primitive-01"

    # The English control keeps its names and group.
    map_yaml = (mission / "map.yaml").read_text(encoding="utf-8")
    assert "Title: Primitive 1: Battle at Sellbaros\n" in map_yaml
    assert "FluentMessages: map.ftl\n" in map_yaml
    assert "Briefing: pw-campaign-briefing\n" in map_yaml
    ftl = (mission / "map.ftl").read_text(encoding="utf-8")
    assert "    The Primitives Stage 1\n" in ftl
    assert "    Title: Battle at Sellbaros\n" in ftl
    assert "    Objective: Obstruct the Skeletons\n" in ftl
    assert "\\n" not in ftl
    assert 'Objective = "objective"' in (
        mission / "mission.lua"
    ).read_text(encoding="utf-8")
    assert "objective =\n    Obstruct the Skeletons\n" in ftl
    missions = (content / "missions/pw.yaml").read_text(encoding="utf-8")
    assert "Primitive Campaign:\n" in missions

    run_campaign_smoke(
        smoke_bin,
        content,
        {
            "check13": "OPW13_RU_MISSION_NAMES",
            "check14": "OPW14_RU_BRIEFING",
            "missionsGroup": "Primitive Campaign",
            "missionFolders": [f"primitive-{n:02d}" for n in range(1, 13)],
            "maps": [
                {
                    "folder": "primitive-01",
                    "title": "Primitive 1: Battle at Sellbaros",
                    "briefingLines": [
                        "The Primitives Stage 1",
                        "Title: Battle at Sellbaros",
                        "Objective: Obstruct the Skeletons",
                        "",
                        "First story paragraph.",
                        "",
                        "Second story paragraph.",
                    ],
                }
            ],
        },
    )
