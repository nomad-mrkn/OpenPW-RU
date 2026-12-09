"""Check native stock and candidate briefing input against pinned observations."""

import json
import os
import re
from pathlib import Path

import pytest
import test_crawl_windows as crawl
from native_click import BINARIES, bind_audio, checked, pin, read
from PIL import ImageChops
from test_paired_briefing import capture_image

STOCK_POINT = (400, 568)
OLD_POINT = (400, 548)
BUTTON_AREA = (320, 530, 480, 598)
CLIENT_SIZE = (800, 600)


@pytest.fixture(scope="module")
def evidence():
    path = os.environ.get("OPW42_BRIEFING_NATIVE_CLICK_MANIFEST")
    if not path:
        pytest.skip("Run native_click.py with a native-click capture manifest")
    return json.loads(Path(path).read_bytes())


@pytest.fixture(scope="module")
def visual(evidence):
    return read(evidence["visual_pair"])


@pytest.fixture(scope="module")
def crawl_pair(evidence):
    return read(evidence["crawl_pair"])


@pytest.fixture(scope="module")
def candidate_completion(crawl_pair):
    run = crawl_pair["candidate"]
    return crawl.analyze_run(run, crawl.story_color(run, "candidate"))


def inside(point, rect):
    x, y = point
    left, top, right, bottom = rect
    return left <= x < right and top <= y < bottom


def corresponding_point(stock_rect, candidate_rect):
    sl, st, sr, sb = stock_rect
    cl, ct, cr, cb = candidate_rect
    x, y = STOCK_POINT
    return (cl + (x - sl) * (cr - cl) // (sr - sl), ct + (y - st) * (cb - ct) // (sb - st))


def check_post(down, up, pid, point=None, key=None):
    assert down["pid"] == up["pid"] == pid
    assert down["hwnd"] == up["hwnd"] > 0
    assert down["method"] == up["method"] == "PostMessageW"
    if key is None:
        x, y = point
        assert 0 <= x < CLIENT_SIZE[0] and 0 <= y < CLIENT_SIZE[1]
        assert down["lparam"] == up["lparam"] == (x | y << 16)
        assert (down["message"], down["wparam"], up["message"], up["wparam"]) == (0x201, 1, 0x202, 0)
    else:
        assert (down["message"], down["wparam"], up["message"], up["wparam"]) == (0x100, key, 0x101, key)


@pytest.mark.parametrize("race", ("p", "e"))
def test_stock_native_early_click_reaches_play(evidence, race):
    stock = evidence["stock"]
    bound = read(stock["bounds"])[race]["idle"]["lower"]
    assert inside(STOCK_POINT, bound) and not inside(OLD_POINT, bound)
    run = read(stock["runs"][race])
    launch, events = run["launch"], run["events"]
    for name, digest in stock["launch_sha256"].items():
        assert launch[name] == digest
    assert run["source"]["sha256"] == stock["archive_sha256"]
    assert tuple(launch["client_size"]) == CLIENT_SIZE
    shot = {row["label"]: row for row in events if "file" in row}
    idle, before, play = (shot[name] for name in ("idle", "after-548", "gameplay"))
    for label, point in (("pinned-continue-point", OLD_POINT), ("continue", STOCK_POINT)):
        down, up = (row for row in events if row["label"] == label and row.get("message") in (0x201, 0x202))
        check_post(down, up, launch["pid"], point=point)
        assert down["tick"] == up["tick"] == 0
        if point == STOCK_POINT:
            assert before["end_ns"] < down["ns"] < up["ns"] < play["begin_ns"]
            assert down["ns"] - idle["end_ns"] < 4_000_000_000
        else:
            assert idle["end_ns"] < down["ns"] < up["ns"] < before["begin_ns"]
    assert idle["tick"] == before["tick"] == 0 < play["tick"]
    # Check actual pixels as well as the stock simulation tick.
    idle_frame, before_frame, play_frame = (capture_image(row["file"]) for row in (idle, before, play))
    header = (190, 80, 490, 102)
    panel = (0, 0, 86, 70)
    assert idle_frame.crop(header).tobytes() == before_frame.crop(header).tobytes()
    assert before_frame.crop(panel).tobytes() != play_frame.crop(panel).tobytes()
    entering = ImageChops.subtract(
        crawl.foreground(before_frame, crawl.STORY, crawl.COLORS["stock"]),
        crawl.foreground(idle_frame, crawl.STORY, crawl.COLORS["stock"]),
    )
    assert entering.histogram()[255] > 150


@pytest.mark.parametrize("race", ("primitive", "elf", "tyrano", "demon"))
def test_candidate_native_continue_targets_measured_button(evidence, visual, race, record_property):
    race_capture = visual["races"][race]
    stock_rect = read(evidence["stock"]["bounds"])[race[0]]["idle"]["lower"]
    candidate = capture_image(race_capture["candidate"])
    backdrop = capture_image(race_capture["mission_picture"])
    difference = ImageChops.difference(candidate.crop(BUTTON_AREA), backdrop.crop(BUTTON_AREA))
    rect = tuple(value + BUTTON_AREA[i % 2] for i, value in enumerate(difference.getbbox()))
    point = corresponding_point(stock_rect, rect)
    assert inside(STOCK_POINT, stock_rect) and inside(point, rect)
    run = candidate_run(evidence, race)
    assert run == race_capture["controls"]
    assert run["snapshots"]["idle"]["file"] == race_capture["candidate"]
    assert tuple(run["inputs"]["continue"]["point"]) == point
    record_property("button", json.dumps({"stock": stock_rect, "candidate": rect, "point": point}))


def candidate_run(evidence, name):
    capture = evidence["candidate"][name]
    process, run = read(capture["process"]), read(capture["observations"])
    for key, build_path in BINARIES.items():
        checked(process[key])
        assert process[key]["sha256"] == evidence["build"]["files"][build_path]["sha256"]
    assert process["exit"] == 0
    press = run["inputs"]["continue"]
    point = press.get("point")
    check_post(press["down"], press["up"], process["pid"], point=point, key=None if point else press["down"]["wparam"])
    assert press["down"]["end_ns"] < press["up"]["begin_ns"]
    checked(run["lua_log"])
    return run


@pytest.mark.parametrize(("route", "capture"), (
    ("early", "primitive"), ("normal", "normal"), ("complete", "complete"), ("escape", "escape"),
))
def test_candidate_briefing_routes_reach_play(evidence, crawl_pair, candidate_completion, route, capture):
    run = candidate_run(evidence, capture)
    if route != "normal":
        assert run == crawl_pair["controls"][route]
    entry, before, play = (crawl.frame_at(run, run[label]) for label in ("entry", "before", "play"))
    press = run["inputs"]["continue"]
    header = tuple(run["header"])
    assert entry.size == before.size == play.size == CLIENT_SIZE
    assert entry.crop(header).tobytes() == before.crop(header).tobytes()
    assert not crawl.has_title(play, run)
    assert run["samples"][run["before"]]["end_ns"] < press["down"]["begin_ns"]
    assert press["up"]["end_ns"] < run["samples"][run["play"]]["begin_ns"]
    assert not run["startup_triggers"]
    lua = checked(run["lua_log"]).read_text(encoding="utf-8").splitlines()
    assert any(row in lua and re.search(r"campaign: tick [1-9]\d*, trigger", row) for row in run["gameplay_lines"])
    story = crawl.foreground(before, crawl.STORY, crawl.story_color(run, "candidate"))
    before_ns = run["samples"][run["before"]]["begin_ns"]
    entry_ns = run["samples"][run["entry"]]["end_ns"]
    if route in ("complete", "normal"):
        assert story.histogram()[255] > 150
        if route == "complete":
            assert press["down"]["message"] == 0x100 and press["down"]["wparam"] == 13
            assert before_ns - candidate_completion["completion_ns"][1] >= 3_400_000_000
        else:
            measured = candidate_completion["completion_ns"][1] - candidate_completion["entry_ns"][1]
            assert before_ns - entry_ns - measured >= 3_400_000_000
            completed = crawl_pair["controls"]["complete"]
            assert before.crop(crawl.STORY).tobytes() == crawl.frame_at(
                completed, completed["before"]
            ).crop(crawl.STORY).tobytes()
            assert press["point"] == crawl_pair["controls"]["early"]["inputs"]["continue"]["point"]
    else:
        assert 0 < press["down"]["begin_ns"] - entry_ns < 3_000_000_000
        assert story.getbbox()[1] + crawl.STORY[1] >= 440
        if route == "early":
            assert run["inputs"]["outside"]["point"] == [250, 390]
            assert crawl.has_title(crawl.frame_at(run, run["outside"]), run)
        else:
            assert press["down"]["message"] == 0x100 and press["down"]["wparam"] == 27


def test_paired_gate_rejects_audio_from_another_build(tmp_path):
    receipt = tmp_path / "audio.json"
    receipt.write_text(json.dumps({"build": {"commit": "a" * 40}}), encoding="utf-8")
    with pytest.raises(ValueError, match="different candidate build"):
        bind_audio(pin(receipt), {"commit": "b" * 40})
