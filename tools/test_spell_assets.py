"""Check spell sheets and sequences from fresh EN and RU converter runs.

Set OPENPW_SPELL_SMOKE_ROOT to a directory with en-stock, ru-stock,
en-generated and ru-generated runs. Each run has support/Content/pw;
generated runs also have mods/pw, converted with --write-yaml.
Run with pytest tools/test_spell_assets.py (requires PyYAML).
"""

import os
import re
import struct
from pathlib import Path

import pytest
import yaml

ROOT = Path(__file__).resolve().parents[1]
STOCK = ROOT / "mods/pw/sequences/spells.yaml"
FRAME_COUNTS = {
    "fall-out": 68,
    "thunder-bolt": 10,
    "shield": 57,
    "mass-temper": 31,
    "teleport": 40,
    "jump-portal": 28,
    "drop-stone": 58,
    "vanishing": 25,
    "fake": 25,
    "meteo": 93,
    "resurrect": 61,
    "stone-curse": 70,
    "suicide": 17,
    "noxious-gas": 34,
    "quake": 31,
    "rise-death": 58,
    "berry-fly": 56,
    "elf-build": 49,
    "cure": 51,
    "egg-mine": 14,
    "mana-fill": 21,
    "morale": 10,
    "level-up": 47,
}


def png_frames(data):
    assert data[:8] == b"\x89PNG\r\n\x1a\n"
    offset = 8
    frames = []
    while offset < len(data):
        length, kind = struct.unpack_from(">I4s", data, offset)
        if kind == b"tEXt":
            keyword = data[offset + 8 : offset + 8 + length].split(b"\0", 1)[0]
            frame = re.fullmatch(rb"Frame\[(\d+)\]", keyword)
            if frame:
                frames.append(int(frame[1]))
        offset += 12 + length
    return sorted(frames)


@pytest.mark.skipif(
    "OPENPW_SPELL_SMOKE_ROOT" not in os.environ,
    reason="requires EN and RU converter outputs",
)
@pytest.mark.parametrize("edition", ["en", "ru"])
@pytest.mark.parametrize("mode", ["stock", "generated"])
def test_spell_assets(edition, mode):
    run = Path(os.environ["OPENPW_SPELL_SMOKE_ROOT"]) / f"{edition}-{mode}"
    content = run / "support/Content/pw"
    sequence_path = STOCK if mode == "stock" else run / "mods/pw/sequences/spells.yaml"
    sequences = yaml.safe_load(
        sequence_path.read_text(encoding="utf-8").replace("\t", "  ")
    )
    images = {f"spell-{name}": count for name, count in FRAME_COUNTS.items()}
    assert set(sequences) == set(images)
    assert {path.stem for path in (content / "effects").glob("spell-*.png")} == set(
        images
    )

    sheets = set()
    for image, count in images.items():
        defaults = sequences[image]["Defaults"]
        assert defaults["Filename"] == f"effects/{image}.png"
        sheet = (content / defaults["Filename"]).read_bytes()
        assert sheet not in sheets, image
        sheets.add(sheet)
        assert png_frames(sheet) == list(range(count)), image

        covered = set()
        for name, part in sequences[image].items():
            if name == "Defaults":
                continue
            fields = defaults | part
            assert fields["Filename"] == defaults["Filename"], (image, name)
            start = fields.get("Start", 0)
            length = fields["Length"] * abs(fields.get("Facings", 1))
            order = fields.get("Frames")
            frames = (
                list(map(int, order.split(",")))
                if order
                else range(start, start + length)
            )
            assert len(frames) == length, (image, name)
            assert all(0 <= frame < count for frame in frames), (image, name)
            covered.update(frames)
        assert covered == set(range(count)), image
