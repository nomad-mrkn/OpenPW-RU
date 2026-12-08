"""Replay the Wave 2 P01 crawl assertions against fresh Windows captures."""

import hashlib
import json
import os
import re
import struct
import zlib
from functools import cache
from itertools import pairwise
from pathlib import Path

import pytest
from PIL import Image, ImageChops
from test_paired_briefing import capture_image

STORY = (165, 180, 585, 495)
CLIP_TOP, ENTRY_ROW, PITCH = 210, 465, 23
COLORS = {"stock": (247, 243, 247), "candidate": (245, 235, 215)}


def foreground(image, region, color):
    crop = image.crop(region)
    r, g, b = ImageChops.difference(crop, Image.new("RGB", crop.size, color)).split()
    return ImageChops.lighter(r, ImageChops.lighter(g, b)).point([255] + [0] * 255)


def has_title(image, run):
    return foreground(image, tuple(run["header"]), tuple(run["title_color"])).histogram()[255] >= 80


def frame_at(run, index):
    return capture_image(run["frames"][run["samples"][index]["frame"]])


def event_interval(samples, index):
    assert index > 0
    return samples[index - 1]["begin_ns"], samples[index]["end_ns"]


def relative_seconds(origin, event):
    return [(event[0] - origin[1]) / 1e9, (event[1] - origin[0]) / 1e9]


@pytest.fixture(scope="module")
def pair():
    manifest = os.environ.get("OPW41_BRIEFING_CRAWL_PAIR")
    if not manifest:
        pytest.skip("Set OPW41_BRIEFING_CRAWL_PAIR to the fresh Windows pair manifest")
    return json.loads(Path(manifest).read_bytes())


def analyze_run(run, color):
    samples = run["samples"][: run["before"] + 1]

    @cache
    def decode(index):
        image = capture_image(run["frames"][index])
        # This patch of the picture is outside story, header, button and mouse target.
        scene = image.crop((52, 140, 61, 149)).tobytes()
        edge = image.crop((STORY[0], ENTRY_ROW, STORY[2], ENTRY_ROW + 1))
        return has_title(image, run), scene, foreground(image, STORY, color), edge

    frames = [decode(sample["frame"]) for sample in samples]
    entry = next(i for i, frame in enumerate(frames) if frame[0])
    assert all(frame[0] for frame in frames[entry:])
    # Remove exact-color background pixels present throughout each picture. Stock can
    # change picture partway through the crawl.
    backgrounds = {}
    for _, scene, mask, _ in frames[entry:]:
        backgrounds[scene] = ImageChops.darker(backgrounds.get(scene, mask), mask)
    masks = [ImageChops.subtract(mask, backgrounds[scene]) for _, scene, mask, _ in frames[entry:]]

    # Count partially covered antialiased foreground at entry. The opaque mask
    # would timestamp a later step once an entirely covered pixel arrives.
    # The stock title can precede the fully painted backdrop. Take the lower-row
    # baseline after that paint has stabilized, well ahead of the entry delay.
    baseline = next(i for i, row in enumerate(samples) if row["begin_ns"] > samples[entry]["end_ns"] + 400_000_000)
    blank_scene, blank_edge = frames[baseline][1], frames[baseline][3]
    first = next(
        i for i in range(baseline + 1, len(frames))
        if frames[i][1] == blank_scene and ImageChops.subtract(frames[i][3], blank_edge).getbbox()
    )
    changing = [i for i, (a, b) in enumerate(pairwise(masks), 1) if ImageChops.difference(a, b).getbbox()]
    last = changing[-1]
    assert last + entry > first
    bounds = [box for mask in masks[first - entry:] if (box := mask.getbbox())]
    assert min(box[1] for box in bounds) + STORY[1] == CLIP_TOP
    assert max(box[3] for box in bounds) - 1 + STORY[1] == ENTRY_ROW
    assert masks[last].histogram()[255] > 150

    # Compare the upper edge of adjacent captures across one-pixel upward steps.
    # The row at the top in the earlier frame must disappear as the rows below rise.
    edge = CLIP_TOP - STORY[1]
    width = masks[0].width
    clips = []
    for i in changing:
        a, b = masks[i - 1], masks[i]
        if not a.crop((0, edge, width, edge + 1)).getbbox():
            continue
        top = b.crop((0, edge, width, edge + 25))
        if top.histogram()[255] >= 30 and not ImageChops.difference(
            a.crop((0, edge + 1, width, edge + 26)), top
        ).getbbox():
            clips.append(i + entry)
    assert clips, "Expected successive upward motion to be clipped at the top row"

    origin = event_interval(samples, entry)
    ink = event_interval(samples, first)
    finish = event_interval(samples, last + entry)
    assert (samples[-1]["begin_ns"] - finish[1]) / 1e9 >= 3.4
    assert max((hi - lo) / 1e9 for lo, hi in (origin, ink, finish)) <= 0.15
    return {
        "entry": entry, "first": first, "last": last + entry, "clip": clips[0],
        "entry_ns": origin, "first_ns": ink, "completion_ns": finish,
        "delay_s": relative_seconds(origin, ink), "cycle_s": relative_seconds(origin, finish),
    }


@pytest.fixture(scope="module")
def timings(pair):
    return {name: analyze_run(pair[name], story_color(pair[name], name)) for name in COLORS}


def story_color(run, name):
    return tuple(run.get("story_color", COLORS[name]))


def interval_gap(a, b):
    return max(a[0] - b[1], b[0] - a[1], 0)


def test_paired_observable_clock_and_clipped_crawl(timings, record_property):
    stock, candidate = timings["stock"], timings["candidate"]
    assert 1.1 <= stock["delay_s"][0] <= stock["delay_s"][1] <= 1.6
    assert 32.0 <= stock["cycle_s"][0] <= stock["cycle_s"][1] <= 33.0
    # At most one 80 ms crawl step beyond the uncertainty of the two capture brackets.
    assert interval_gap(candidate["delay_s"], stock["delay_s"]) <= 0.080
    assert interval_gap(candidate["cycle_s"], stock["cycle_s"]) <= 0.080
    record_property("clock_and_clip", json.dumps(timings))


def points_for_run(text, glyphs, advances):
    left = 0
    points = []
    for c in text:
        points.extend((left + x, y) for x, y in glyphs[c])
        left += advances[c]
    return points


def fit(mask, points, xs):
    min_y = min(y for _, y in points)
    points = [(x, y - min_y) for x, y in points]
    height = max(y for _, y in points) + 1
    first, last = min(x for x, _ in points), max(x for x, _ in points)
    pixels = mask.load()
    return max(
        (sum(pixels[left + x, top + y] == 255 for x, y in points), left, top)
        for left in xs
        if 0 <= left + first and left + last < mask.width
        for top in range(mask.height - height + 1)
    )


def test_cyrillic_advances_and_line_pitch_in_both_renders(pair, timings, record_property):
    evidence = {}
    for name in COLORS:
        run, clock = pair[name], timings[name]
        fonts = pair["typography"]
        capture_time = clock["entry_ns"][1] + 7_000_000_000
        index = next(i for i, row in enumerate(run["samples"]) if row["begin_ns"] >= capture_time)
        image = frame_at(run, index)
        origin_rows = []
        matches = []
        for profile in fonts[name]:
            title = profile["title"]
            region = tuple(run["header"]) if title else (175, 375, 580, 440)
            mask = foreground(image, region, tuple(run["title_color"]) if title else story_color(run, name))
            xs = range(mask.width) if title else [180 - region[0]]
            text = profile["text"]
            glyphs = profile["glyphs"]
            points = points_for_run(text, glyphs, fonts["reference_advances"])
            _, min_y = min(points, key=lambda p: p[1])
            hits, x, y = fit(mask, points, xs)
            assert hits == len(points), (name, text, hits, len(points))
            if not title:
                origin_rows.append(y - min_y + region[1])
            before = points_for_run(text, glyphs, profile["unadjusted_advances"])
            wrong_hits, _, _ = fit(mask, before, xs)
            assert wrong_hits <= hits * 0.85
            matches.append({
                "title": title, "hits": hits, "wrong_hits": wrong_hits,
                "origin": [x + region[0], y - min_y + region[1]],
            })
        assert origin_rows[1] - origin_rows[0] == PITCH
        evidence[name] = {"frame": run["samples"][index]["frame"], "bindings": matches}
    assert fonts["reference_advances"]["К"] == 8
    assert fonts["reference_advances"]["Я"] == 10
    assert fonts["reference_advances"][" "] == 12
    record_property("typography", json.dumps(evidence))


def test_early_continue_completed_enter_and_escape_reach_play(pair, timings):
    assert pair["controls"].keys() == {"complete", "early", "escape"}
    for route, run in pair["controls"].items():
        entry, before, play = (frame_at(run, run[label]) for label in ("entry", "before", "play"))
        header = tuple(run["header"])
        press = run["inputs"]["continue"]
        assert entry.crop(header).tobytes() == before.crop(header).tobytes()
        assert not has_title(play, run)
        assert press["up"]["end_ns"] < run["samples"][run["play"]]["begin_ns"]
        assert any(re.search(r"campaign: tick [1-9]\d*, trigger", row) for row in run["gameplay_lines"])
        story = foreground(before, STORY, story_color(run, "candidate"))
        if route == "complete":
            assert press["down"]["message"] == 0x100 and press["down"]["wparam"] == 13
            assert run["samples"][run["before"]]["begin_ns"] - timings["candidate"]["completion_ns"][1] >= 3_400_000_000
            assert story.histogram()[255] > 150
        else:
            assert press["down"]["begin_ns"] - run["samples"][run["entry"]]["end_ns"] < 3_000_000_000
            assert story.getbbox()[1] + STORY[1] >= 440
            if route == "early":
                assert press["down"]["message"] == 0x201 and press["point"] == [400, 548]
                assert run["inputs"]["outside"]["point"] == [250, 390]
                assert has_title(frame_at(run, run["outside"]), run)
            else:
                assert press["down"]["message"] == 0x100 and press["down"]["wparam"] == 27


def pinned_bytes(pin):
    data = Path(pin["path"]).read_bytes()
    assert len(data) == pin["bytes"]
    assert hashlib.sha256(data).hexdigest() == pin["sha256"]
    return data


def trc_member(archive, name):
    magic, count, _, offset = struct.unpack_from("<4sIII", archive)
    assert magic == b"TRC\x1a"
    assert offset == 32 + 32 * count
    entries = [struct.unpack_from("<12sIII", archive, 32 + 32 * i) for i in range(count)]
    (entry,) = [e for e in entries if e[0].rstrip(b"\0") == name]
    _, start, size, packed = entry
    data = archive[offset + start:offset + start + packed]
    data = data if size == packed else zlib.decompress(data)
    assert len(data) == size
    return data


def expand_channel(value, bits):
    reduced = value >> (8 - bits)
    return reduced << (8 - bits) | reduced >> (2 * bits - 8)


def test_licensed_bitmap_masks_and_advances(pair, timings, record_property):
    if "licensed_font" not in pair:
        pytest.skip("The historical pair predates the licensed renderer")

    source = pair["licensed_font"]
    archive = pinned_bytes(source["archive"])
    font = trc_member(archive, b"Fe1218rd.fnt")
    palette = trc_member(archive, b"Font.pnt")
    assert hashlib.sha256(font).hexdigest() == "e9bd3b188a9387145cf4e83c10aee73353b17cc978c825acac58c48f247410ee"
    assert font == pinned_bytes(source["installed_font"])
    assert palette == pinned_bytes(source["installed_palette"])
    assert len(font) == 256 + 256 * 12 * 18 and len(palette) == 256 * 4

    rgb = [tuple(expand_channel(palette[4 * i + k], bits) for k, bits in enumerate((5, 6, 5))) for i in range(256)]
    backdrop = capture_image(source["candidate_picture"])
    evidence = {}
    for name in COLORS:
        run, clock = pair[name], timings[name]
        capture_time = clock["entry_ns"][1] + 7_000_000_000
        sample = next(i for i, row in enumerate(run["samples"]) if row["begin_ns"] >= capture_time)
        image = frame_at(run, sample)
        assert image.size == (800, 600)
        pixels = image.load()
        blank = frame_at(run, clock["first"] - 1)
        bindings = []
        for profile in pair["typography"]["stock"]:
            title = profile["title"]
            region = tuple(run["header"]) if title else (175, 375, 580, 440)
            opaque = foreground(image, region, rgb[1])
            origins, outlines, painting, advance, core = [], [], {}, 0, []
            text = profile["text"]
            for code in text.encode("cp1251"):
                start = 256 + 12 * 18 * code
                outline = [(i % 12, i // 12, v) for i, v in enumerate(font[start:start + 12 * 18]) if v]
                origins.append(advance)
                outlines.append(outline)
                painting.update({(advance + x, y): rgb[v] for x, y, v in outline})
                core.extend((advance + x, y) for x, y, v in outline if v == 1)
                advance += font[code]
            xs = range(opaque.width) if title else [180 - region[0]]
            hits, dx, dy = fit(opaque, core, xs)
            assert hits == len(core)
            left = dx + region[0]
            top = dy + region[1] - min(y for _, y in core)
            glyphs = []
            for char, x, mask in zip(text, origins, outlines, strict=True):
                if not mask:
                    assert char == " "
                    continue
                # Locate each glyph independently using its palette pixels.
                placements = [
                    origin for origin in range(left + x - 4, left + x + 5)
                    if all(pixels[origin + a, top + b] == rgb[v] for a, b, v in mask)
                ]
                assert placements == [left + x], (name, char, left + x, placements)
                glyphs.append({
                    "character": char, "x": placements[0], "pixels": len(mask),
                    "source_advance": font[char.encode("cp1251")[0]],
                })

            base = backdrop if name == "candidate" else blank if not title else None
            if base is not None:
                # Compare the composited text, including untouched backdrop pixels.
                for y in range(18):
                    for x in range(advance):
                        expected = painting.get((x, y), base.getpixel((left + x, top + y)))
                        assert pixels[left + x, top + y] == expected, (name, title, left + x, top + y, expected)
            else:
                painted_core = {
                    (x, y) for y in range(18) for x in range(advance) if pixels[left + x, top + y] == rgb[1]
                }
                assert painted_core == set(core)

            for a, b in pairwise(glyphs):
                a["advance_to_next"] = b["x"] - a["x"]
            bindings.append({"title": title, "origin": [left, top], "glyphs": glyphs, "opaque": len(core)})
        evidence[name] = {"frame": run["samples"][sample]["frame"], "bindings": bindings}
    record_property("licensed_font", json.dumps(evidence))
