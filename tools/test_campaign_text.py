"""Exercise campaign text and audio conversion with synthetic TRCs and the built OpenPW utility.

Set OPENPW_CAMPAIGN_CONVERTER_ROOT to the built tree with engine/bin and mods,
and DOTNET_ROOT to the .NET SDK directory. Run pytest tools/test_campaign_text.py.
"""

import os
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
    source, encoding, title_field, speaker, message, intro=MP3, outro=MP3
):
    source.mkdir()
    for archive in (1, 2, 5, 7, 9, 11, 12, 15, 16):
        write_trc(source / f"Jw2_{archive:02d}.trc", {})
    # The preview samples the first pixel of the jungle tileset.
    write_trc(source / "Jw2_03.trc", {"terrain": bytes(2)})

    p_map = bytearray(0x16C)
    struct.pack_into("<III", p_map, 0x160, 0, 1, 1)
    scenario = bytearray(0x2808)
    header = f"{title_field}: Sample\r\n".encode(encoding)
    scenario[8 : 8 + len(header)] = header
    intro = f"#1\r\n{speaker}\r\n\r\n{message}".encode(encoding)
    scenario[0x808 : 0x808 + len(intro)] = intro
    ending = f"{message}\r\n\r\n{speaker}".encode(encoding)
    scenario[0x1808 : 0x1808 + len(ending)] = ending
    script = bytearray(0x92A99C - 0x8EC420)
    trigger = 4
    action = trigger + 0x8A6
    script[trigger + 0x1BCE] = 1
    struct.pack_into("<I", script, action, 1)
    opening = f"  [{speaker}] -\r\n  [{message}]  ".encode(encoding)
    text = action + 0x58
    script[text : text + len(opening)] = opening
    script[text + len(opening) + 1] = ord("x")
    write_trc(
        source / "Jw2_06.trc",
        {
            "P01_S.MP3": intro,
            "P_MAP": p_map,
            "P_SCENA": scenario,
            "P01_1.JPG": b"",
            "P_PLAYE": bytes(0x254),
            "P_UB": bytes(8 * 170),
            "P_SCRIP": script,
            "OBC": b"",
            "JW2": bytes(0x1440),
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
    assert speaker not in script
    assert message not in script
    assert f"    {speaker}\n    \n    {message}\n" in ftl.split("objective =", 1)[0]
    assert f"0: briefing-1.png|{speaker}\\n\\n{message}" in yaml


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
