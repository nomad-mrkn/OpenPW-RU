"""Check P01 captures from the two focused Windows briefing routes."""

import json
import os
from itertools import pairwise
from pathlib import Path

import pytest
from PIL import Image, ImageChops


def open_frame(record):
    with Image.open(record["file"]["path"]) as image:
        return image.convert("RGB")


def mask_for_ink(image):
    difference = ImageChops.difference(image, Image.new("RGB", image.size, (245, 235, 215)))
    red, green, blue = difference.split()
    return ImageChops.lighter(red, ImageChops.lighter(green, blue)).point([255] + [0] * 255)


def ink_count(mask):
    return mask.histogram()[255]


@pytest.fixture(scope="module")
def runs():
    path = os.environ.get("OPW41_BRIEFING_EVIDENCE")
    if path is None:
        pytest.skip("Set OPW41_BRIEFING_EVIDENCE to the Windows capture manifest.")

    manifest = json.loads(Path(path).read_text(encoding="utf-8"))
    routes = {}
    for route, location in manifest.items():
        folder = Path(location)
        observations = json.loads((folder / "observations.json").read_text(encoding="utf-8"))
        frames = {Path(frame["file"]["path"]).stem: frame for frame in observations["frames"]}
        routes[route] = observations, frames
    return routes


def test_readable_story_reveals_one_wrapped_line_at_a_time(runs, record_property):
    completed, frames = runs["complete"]
    samples = completed["samples"]
    assert len(samples) >= 12
    bounds = tuple(samples[0]["crop"])
    start = open_frame(frames["briefing-first"]).crop(bounds)
    finish = open_frame(frames["briefing-before-continue"]).crop(bounds)
    story = ImageChops.subtract(mask_for_ink(finish), mask_for_ink(start))
    assert ink_count(story) > 150, "Expected legible foreground pixels in the completed story"

    rows = [y for y in range(story.height) if story.crop((0, y, story.width, y + 1)).getbbox()]
    first_break = next(y for a, y in pairwise(rows) if y - a >= 4)
    first_line = (0, 0, story.width, first_break)
    later_lines = (0, first_break, story.width, story.height)
    full_first_line = ink_count(story.crop(first_line))
    assert full_first_line > 50

    first_line_counts = []
    first_later_ink = None
    for sample in samples:
        active = ImageChops.multiply(story, mask_for_ink(open_frame(sample)))
        elapsed = sample["since_briefing_ms"]
        first_line_counts.append(ink_count(active.crop(first_line)))
        if first_later_ink is None and active.crop(later_lines).getbbox():
            first_later_ink = elapsed

    intermediate_counts = {count for count in first_line_counts if 0 < count < full_first_line}
    assert len(intermediate_counts) >= 5
    assert first_line_counts == sorted(first_line_counts)
    assert first_later_ink == pytest.approx(2829, abs=350)
    assert completed["continue_release_ns"] - completed["last_story_change_ns"] >= 3_400_000_000
    record_property("second_line_first_sample_ms", first_later_ink)
    record_property("intermediate_first_line_samples", len(intermediate_counts))


def test_early_continue_and_completed_enter_reach_play(runs):
    early, early_frames = runs["early"]
    completed, completed_frames = runs["complete"]
    bounds = tuple(completed["samples"][0]["crop"])
    start = open_frame(completed_frames["briefing-first"]).crop(bounds)
    final = open_frame(completed_frames["briefing-before-continue"]).crop(bounds)
    story = ImageChops.subtract(mask_for_ink(final), mask_for_ink(start))
    early_body = open_frame(early_frames["briefing-before-continue"]).crop(bounds)
    early_ink = ink_count(ImageChops.multiply(story, mask_for_ink(early_body)))
    assert 0 < early_ink < ink_count(story) / 2
    assert early["first_briefing_ns"] < early["outside_release_ns"] < early["continue_release_ns"]
    assert early["last_story_change_ns"] > early["outside_release_ns"]

    for observations, frames in runs.values():
        header = (435, 46, 1485, 175)
        first = open_frame(frames["briefing-first"]).crop(header)
        before_continue = open_frame(frames["briefing-before-continue"]).crop(header)
        gameplay = open_frame(frames["gameplay"]).crop(header)
        assert first.tobytes() == before_continue.tobytes()
        assert gameplay.tobytes() != first.tobytes()
        assert 0 < observations["gameplay_ns"] - observations["continue_release_ns"] < 10_000_000_000
        assert observations["gameplay_lua_after_continue"]
