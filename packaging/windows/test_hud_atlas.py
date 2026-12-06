"""Check the HUD atlas in source and, when supplied, in the Windows portable ZIP."""

import os
import re
from hashlib import sha256
from io import BytesIO
from pathlib import Path
from zipfile import ZipFile

import pytest
from PIL import Image

REPO = Path(__file__).resolve().parents[2]
ATLAS = "mods/pw/chrome/assets/hud-buttons.png"
CHROME = "mods/pw/chrome/chrome.yaml"
ORIGINAL_RGBA_SHA256 = "6f5f3724608d687cb86b48d002f10b35798c7779de3ee5a07f15beb1f105bddc"
PANEL_REGIONS = {
    b"hud-button": b"0, 0, 1, 1, 7, 7, 1, 1",
    b"hud-button-hover": b"0, 9, 1, 1, 7, 7, 1, 1",
    b"hud-button-pressed": b"0, 18, 1, 1, 7, 7, 1, 1",
    b"hud-button-disabled": b"0, 27, 1, 1, 7, 7, 1, 1",
    b"hud-button-highlighted": b"0, 36, 1, 1, 7, 7, 1, 1",
}


def check_hud_atlas(atlas, chrome):
    assert b"\n^HudButtons:\n\tImage: chrome/assets/hud-buttons.png\n" in chrome
    regions = dict(re.findall(
        rb"(?m)^([^\t\n:]+):\n\tInherits: \^HudButtons\n\tPanelRegion: (.+)$", chrome
    ))
    assert regions == PANEL_REGIONS
    with Image.open(BytesIO(atlas)) as image:
        assert image.size == (16, 64)
        rgba = image.convert("RGBA")
    assert sha256(rgba.crop((0, 0, 9, 45)).tobytes()).hexdigest() == ORIGINAL_RGBA_SHA256
    assert rgba.crop((9, 0, 16, 64)).getbbox() is None
    assert rgba.crop((0, 45, 9, 64)).getbbox() is None

    for region in regions.values():
        x, y, left, top, width, height, right, bottom = map(int, region.split(b", "))
        assert 0 <= x < x + left + width + right <= rgba.width
        assert 0 <= y < y + top + height + bottom <= rgba.height


def test_source_hud_atlas():
    check_hud_atlas((REPO / ATLAS).read_bytes(), (REPO / CHROME).read_bytes())


def test_portable_hud_atlas():
    package = os.environ.get("OPENPW_HUD_PORTABLE_ZIP")
    if not package:
        pytest.skip("Set OPENPW_HUD_PORTABLE_ZIP to the Windows portable ZIP")
    with ZipFile(package) as archive:
        atlas = archive.read(f"OpenPW/game/{ATLAS}")
        chrome = archive.read(f"OpenPW/game/{CHROME}")
    check_hud_atlas(atlas, chrome)
    assert sha256(atlas).digest() == sha256((REPO / ATLAS).read_bytes()).digest()
