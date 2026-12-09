"""Compare a private OPW-42b capture set against its installed art and stock frames."""

import json
import os
from pathlib import Path

import pytest
from PIL import Image, ImageChops, ImageStat
from test_paired_briefing import capture_image

RACES = ("primitive", "elf", "tyrano", "demon")
BACKGROUND = (0, 0, 800, 600)
BUTTON = (354, 550, 457, 585)
COMMON_BUTTON = (336, 532, 466, 564)
ART_REGIONS = ((20, 20, 160, 470), (620, 20, 780, 480), (20, 531, 340, 597), (480, 531, 780, 597))
COMMON_ART_REGIONS = (*ART_REGIONS[:2], (20, 531, COMMON_BUTTON[0], 597), ART_REGIONS[3])
MISSION_REGION = (86, 226, 716, 430)
TEXT_COLOR = (247, 243, 247)


@pytest.fixture(scope="module")
def chrome_pair():
    manifest = os.environ.get("OPW42_BRIEFING_CHROME_PAIR")
    if not manifest:
        pytest.skip("Set OPW42_BRIEFING_CHROME_PAIR to the private visual capture manifest")
    return json.loads(Path(manifest).read_bytes())


@pytest.mark.parametrize("race", RACES)
def test_installed_race_art_and_continue_match_stock(chrome_pair, race):
    pair = chrome_pair["races"][race]
    stock = capture_image(pair["stock"])
    atlas = capture_image(pair["atlas"])
    installed_picture = capture_image(pair["mission_picture"])
    reference_button = atlas.crop((0, 600, 103, 635))
    assert stock.size == (800, 600)
    assert atlas.crop(BACKGROUND).tobytes() == installed_picture.crop(BACKGROUND).tobytes()
    for box in ART_REGIONS:
        difference = ImageChops.difference(stock.crop(box), installed_picture.crop(box))
        assert max(ImageStat.Stat(difference).mean) < 6
    assert max(ImageStat.Stat(ImageChops.difference(stock.crop(BUTTON), reference_button)).mean) < 6


@pytest.mark.parametrize("race", RACES)
def test_candidate_race_art_and_layout(chrome_pair, race):
    pair = chrome_pair["races"][race]
    stock, candidate = (capture_image(pair[name]) for name in ("stock", "candidate"))
    atlas = capture_image(pair["atlas"])
    installed_picture = capture_image(pair["mission_picture"])
    assert candidate.size == (800, 600)
    for box in ART_REGIONS:
        assert candidate.crop(box).tobytes() == installed_picture.crop(box).tobytes()
    assert max(ImageStat.Stat(ImageChops.difference(candidate.crop(BUTTON), atlas.crop((0, 600, 103, 635)))).mean) < 1

    # The first title row uses the native left margin and baseline in every campaign.
    for frame in (stock, candidate):
        region = frame.crop((190, 80, 490, 102))
        red, green, blue = ImageChops.difference(region, Image.new("RGB", region.size, TEXT_COLOR)).split()
        mask = ImageChops.lighter(ImageChops.lighter(red, green), blue).point([255] + [0] * 255)
        left, top, _, _ = mask.getbbox()
        assert 204 <= left + 190 <= 208
        assert 84 <= top + 80 <= 88


def test_picture_priority_and_common_chrome_fallback(chrome_pair):
    for route in ("mission-priority", "race-fallback", "common"):
        evidence = chrome_pair["fallback"][route]
        screenshot = capture_image(evidence["candidate"])
        picture = capture_image(evidence["expected_picture"])
        art_regions = COMMON_ART_REGIONS if route == "common" else ART_REGIONS
        for box in (*art_regions, MISSION_REGION):
            actual, expected = screenshot.crop(box), picture.crop(box)
            if route == "race-fallback":
                # ChromeProvider uses linear filtering when it draws the atlas directly.
                delta = ImageChops.difference(actual, expected)
                assert all(high <= 2 for _, high in delta.getextrema())
            else:
                assert actual.tobytes() == expected.tobytes()
        if route == "common":
            assert screenshot.crop(COMMON_BUTTON).tobytes() != picture.crop(COMMON_BUTTON).tobytes()

    alternate = capture_image(chrome_pair["fallback"]["mission-priority"]["expected_picture"])
    atlas = capture_image(chrome_pair["races"]["primitive"]["atlas"])
    assert alternate.crop(MISSION_REGION).tobytes() != atlas.crop(MISSION_REGION).tobytes()

    common = chrome_pair["fallback"]["common"]
    assert common["continue_point"] == [400, 548]
    assert common["gameplay_lines"]


@pytest.mark.parametrize("race", RACES)
def test_native_continue_and_old_outside_point(chrome_pair, race):
    run = chrome_pair["races"][race]["controls"]
    assert run["inputs"]["old-point"]["point"] == [400, 548]
    assert run["inputs"]["continue"]["point"] == [400, 568]
    idle = capture_image(run["snapshots"]["idle"]["file"])
    outside = capture_image(run["snapshots"]["after-548"]["file"])
    gameplay = capture_image(run["snapshots"]["gameplay"]["file"])
    header = tuple(run["header"])
    assert idle.crop(header).tobytes() == outside.crop(header).tobytes()
    assert idle.crop(ART_REGIONS[0]).tobytes() != gameplay.crop(ART_REGIONS[0]).tobytes()
    assert run["inputs"]["continue"]["up"]["end_ns"] < run["samples"][run["play"]]["begin_ns"]
    assert run["gameplay_lines"]


@pytest.mark.parametrize(("route", "key"), [("complete", 13), ("escape", 27)])
def test_native_keyboard_close_routes(chrome_pair, route, key):
    run = chrome_pair["keyboard"][route]
    press = run["inputs"]["continue"]
    assert press["down"]["message"] == 0x100
    assert press["down"]["wparam"] == key
    assert press["up"]["end_ns"] < run["samples"][run["play"]]["begin_ns"]
    before = capture_image(run["snapshots"]["before"]["file"])
    gameplay = capture_image(run["snapshots"]["gameplay"]["file"])
    assert before.crop(ART_REGIONS[0]).tobytes() != gameplay.crop(ART_REGIONS[0]).tobytes()
    assert not run["startup_triggers"]
    assert run["gameplay_lines"]
