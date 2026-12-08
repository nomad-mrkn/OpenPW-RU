"""Verify the stock and candidate measurements from the Wave 2 Windows pair."""

import hashlib
import json
import os
from pathlib import Path

import pytest
from PIL import Image, ImageChops
from test_windows_evidence import mask_for_ink


@pytest.fixture(scope="module")
def evidence():
    path = os.environ.get("OPW41_BRIEFING_PAIR")
    if not path:
        pytest.skip("Set OPW41_BRIEFING_PAIR to the paired Windows evidence directory.")
    root = Path(path)
    return tuple(
        json.loads((root / name).read_text(encoding="utf-8"))
        for name in ("stock-measurements.json", "candidate-measurements.json", "typography.json")
    )


def capture_image(record):
    path = Path(record["path"])
    with path.open("rb") as stream:
        assert hashlib.file_digest(stream, "sha256").hexdigest() == record["sha256"]
    with Image.open(path) as image:
        return image.convert("RGB")


def stock_ink(record):
    image = capture_image(record["file"])
    difference = ImageChops.difference(image, Image.new("RGB", image.size, (247, 243, 247)))
    red, green, blue = difference.split()
    return ImageChops.lighter(red, ImageChops.lighter(green, blue)).point([255] + [0] * 255)


def test_stock_story_enters_clipped_and_leaves_through_the_top(evidence):
    stock, _, _ = evidence
    frames = stock["capture"]
    first = stock["first"]
    assert stock["regions"]["moving_ink_y"] == [210, 465]
    assert stock_ink(frames[first - 1]).crop((175, 464, 568, 467)).getbbox() is None
    assert stock_ink(frames[first]).crop((175, 464, 568, 467)).getbbox() == (60, 1, 61, 2)
    clip = stock["top_clip"][0]
    before = stock_ink(frames[clip["before"]])
    after = stock_ink(frames[clip["after"]])
    assert before.crop((175, 210, 568, 211)).getbbox()
    assert after.crop((175, 209, 568, 210)).getbbox() is None
    assert before.crop((175, 211, 568, 222)).tobytes() == after.crop((175, 210, 568, 221)).tobytes()


def test_candidate_reveal_and_clocks_show_the_measured_mismatch(evidence):
    stock, candidate, _ = evidence
    first = candidate["first"]
    samples = candidate["samples"]
    records = candidate["files"]
    opening = mask_for_ink(capture_image(records[samples[first]["index"]]["file"]))
    later = mask_for_ink(capture_image(records[samples[first + 14]["index"]]["file"]))
    assert opening.getbbox() == (3, 12, 4, 13)
    assert later.getbbox()[2] > opening.getbbox()[2]
    assert ImageChops.multiply(opening, later).tobytes() == opening.tobytes()
    for run in (stock, candidate):
        assert 0 < run["first_window_s"][1] - run["first_window_s"][0] < 0.075
        assert 0 < run["last_window_s"][1] - run["last_window_s"][0] < 0.075
        assert run["stable_s"] > 3
    assert stock["first_window_s"][1] < candidate["first_window_s"][0]
    assert candidate["last_window_s"][1] < stock["last_window_s"][0]


def test_candidate_line_pitch_matches_but_cyrillic_advances_differ(evidence):
    stock, _, fonts = evidence
    image = capture_image(fonts["candidate_evidence"])
    assert image.size == (800, 600)
    assert fonts["candidate_pitch"] == fonts["stock_pitch"] == 23
    assert [(b["font"], b["matched"], b["points"]) for b in fonts["bindings"]] == [
        ("FreeSans", 21, 21),
        ("FreeSans", 31, 31),
        ("FreeSans", 18, 18),
        ("FreeSansBold", 177, 177),
    ]
    assert [b["origin"][1] for b in fonts["bindings"][:3]] == [134, 157, 180]
    settled_rows = stock["capture"][stock["last"]]["rows"]
    assert settled_rows[5][0] - settled_rows[4][0] == 23
    assert fonts["stock_advances"][" "] == 12
    assert fonts["candidate_advance_render_inputs"]["FreeSans"][" "] == 4
    assert fonts["stock_advances"]["щ"] == 12
    assert fonts["candidate_advance_render_inputs"]["FreeSans"]["щ"] == 10
