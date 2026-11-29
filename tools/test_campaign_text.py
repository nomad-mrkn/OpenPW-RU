"""Exercise campaign conversion with synthetic TRCs and the built OpenPW utility.

Set OPENPW_CAMPAIGN_CONVERTER_ROOT to the built tree with engine/bin and mods,
and DOTNET_ROOT to the .NET SDK directory. Run pytest tools/test_campaign_text.py.
"""

import os
import struct
import subprocess
from pathlib import Path

import pytest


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


def make_campaign(source, encoding, title_field, speaker, message):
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
            "P01_S.MP3": b"",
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
            "P01_E.MP3": b"",
        },
    )


@pytest.mark.skipif(
    "OPENPW_CAMPAIGN_CONVERTER_ROOT" not in os.environ,
    reason="requires a built OpenPW converter",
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
    root = Path(os.environ["OPENPW_CAMPAIGN_CONVERTER_ROOT"]).resolve()
    engine = root / "engine"
    source = tmp_path / "source"
    output = tmp_path / "output"
    make_campaign(source, encoding, title_field, speaker, message)
    dotnet = Path(os.environ["DOTNET_ROOT"]) / (
        "dotnet.exe" if os.name == "nt" else "dotnet"
    )
    result = subprocess.run(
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
