"""Compare live HUD pixels with the corresponding installed PNG crops."""

import argparse
import json
from pathlib import Path

from PIL import Image

SHELF_CROPS = {"primitive": (56, 161), "elf": (56, 164), "tyrano": (68, 179), "demon": (30, 148)}
# Native atlas cuts for the OPW-43 bar, in draw order. The second and sixth pieces repeat.
BAR_CUTS = {
    "primitive": (0, 77, 151, 213, 565, 634, 709, 800),
    "elf": (0, 81, 161, 213, 565, 571, 677, 800),
    "tyrano": (0, 37, 145, 213, 565, 566, 624, 800),
    "demon": (0, 46, 105, 213, 565, 625, 684, 800),
}
BUTTON_CROPS = {
    "primitive": ((0, 82), (166, 37), (242, 41), 32),
    "elf": ((0, 85), (172, 40), (254, 42), 31),
    "tyrano": ((0, 81), (164, 45), (256, 30), 28),
    "demon": ((0, 87), (176, 39), (256, 40), 27),
}


def read(path):
    return json.loads(path.read_text(encoding="utf-8"))


def image(path):
    with Image.open(path) as frame:
        return frame.convert("RGBA")


def pixel_match(frame, sheet, source, dest, zone):
    x, y, w, h = dest
    zx, zy, zw, zh = zone
    crop = sheet.crop(source)
    # The sprite renderer samples one bilinear footprint per framebuffer pixel.
    expected = crop.transform(
        (w, h), Image.Transform.AFFINE, (crop.width / w, 0, 0, 0, crop.height / h, 0), Image.Resampling.BILINEAR
    )
    sample = expected.load()
    actual = frame.load()
    total = matches = 0
    for j in range(max(y + 2, zy), min(y + h - 2, zy + zh), 2):
        for i in range(max(x + 2, zx), min(x + w - 2, zx + zw), 2):
            r, g, b, a = sample[i - x, j - y]
            # Exclude transparency and black pixels in the radar hole.
            if a < 250 or max(r, g, b) < 32:
                continue
            total += 1
            matches += max(abs(p - q) for p, q in zip((r, g, b), actual[i, j][:3])) <= 12
    assert total >= 25, (source, dest, zone, total)
    return round(matches / total, 4)


def tiled_bar(art, race, width):
    """Reconstruct the unscaled atlas for the 1280x720 capture, including mirrored partial tiles."""
    cuts = BAR_CUTS[race]
    height = SHELF_CROPS[race][1]
    assert art.width >= cuts[-1] and art.height >= height, (race, art.size)
    bar = Image.new("RGBA", (width, height))
    center = (width - (cuts[4] - cuts[3])) // 2
    # The panel and both joins move together. The outer caps stay on the screen edges.
    join_left = center - (cuts[3] - cuts[2])
    join_right = center + cuts[5] - cuts[3]
    cap_right = width - (cuts[7] - cuts[6])
    bar.paste(art.crop((0, 0, cuts[1], height)), (0, 0))
    bar.paste(art.crop((cuts[2], 0, cuts[5], height)), (join_left, 0))
    bar.paste(art.crop((cuts[6], 0, cuts[7], height)), (cap_right, 0))
    for piece, left, right in ((1, cuts[1], join_left), (5, join_right, cap_right)):
        first, last = cuts[piece : piece + 2]
        tile = last - first
        assert right - left >= tile, (race, left, right)
        extra = (right - left - tile) % (2 * tile)
        for x in range(left, right):
            offset = x - left
            if offset < extra:
                column = min(offset, extra - 1 - offset)
            else:
                phase = (offset - extra) % (2 * tile)
                column = min(phase, 2 * tile - 1 - phase)
            sx = first + column
            bar.paste(art.crop((sx, 0, sx + 1, height)), (x, 0))
    return bar


def scene_scores(folder, chrome, race):
    world = read(folder / "world.json")
    assert world["race"] == race, world
    process = read(folder / "process.json")
    assert process["exit"] == 0 and not process["forced"], process
    assert not list((folder / "logs").rglob("*exception*")), folder
    bounds = read(folder / "bounds.json")
    _, top, full, height = bounds["shelf"]
    cx, cy, cw, ch = bounds["raised"]
    assert bounds["radar"] == bounds["aperture"]
    idle = image(folder / "idle.png")
    pressed = image(folder / "pressed.png")
    assert idle.size == pressed.size == tuple(bounds["view"][2:]), (idle.size, bounds)

    art = image(chrome / f"bar-{race}.png")
    y, bottom = SHELF_CROPS[race]
    left = (0, top, cx, height)
    right = (cx + cw, top, full - cx - cw, height)
    if "solidMiddle" in bounds:
        # OPW-43 puts the controls inside the center, above the shelf. Check both full wings.
        assert bounds["view"] == [0, 0, 1280, 720], bounds
        assert bounds["raised"] == [464, 720 - bottom, 352, bottom], bounds
        assert bounds["shelf"] == [0, cy + y, full, bottom - y], bounds
        bar = tiled_bar(art, race, full)
        radar_left = cx + 310 - BAR_CUTS[race][3]
        zones = {
            "selection": bounds["selection"],
            "left-shelf": left,
            "right-shelf": right,
            "commands": bounds["command"],
            "radar-frame": (radar_left, cy, bounds["radar"][0] - radar_left, ch),
        }
        scores = {
            name: pixel_match(idle, bar, (0, 0, full, ch), (0, cy, full, ch), zone)
            for name, zone in zones.items()
        }
    else:
        # Preserve the three stretched regions in archived INC-029 before/after captures.
        radar = (cx, cy, cw, ch)
        scores = {
            "selection": pixel_match(idle, art, (0, y, 310, bottom), left, bounds["selection"]),
            "left-shelf": pixel_match(idle, art, (0, y, 310, bottom), left, left),
            "right-shelf": pixel_match(
                idle, art, (462, y, 800, bottom), right, (right[0], top, bounds["controls"][0] - right[0], height)
            ),
            "commands": pixel_match(idle, art, (462, y, 800, bottom), right, bounds["command"]),
            "radar-frame": pixel_match(idle, art, (310, 0, 462, bottom), radar, (cx, cy, bounds["radar"][0] - cx, ch)),
        }
    buttons = image(chrome / f"bar-{race}-buttons.png")
    *crops, button_height = BUTTON_CROPS[race]
    for name, (sx, sw), dest in zip(("menu", "allies", "messages"), crops, bounds["buttons"], strict=True):
        scores[name] = pixel_match(idle, buttons, (sx, 0, sx + sw, button_height), dest, dest)
        scores[f"{name}-pressed"] = pixel_match(
            pressed, buttons, (sx + sw + 1, 0, sx + 2 * sw + 1, button_height), dest, dest
        )
    return bounds, scores


def check_menu(folder, race, locale):
    menu = read(folder / "menu.json")
    assert read(folder / "world.json")["race"] == race
    assert menu["locale"] == locale and menu["tooltip"] == ("Меню" if locale == "ru" else "Menu"), menu
    localized = locale == "ru" and race in ("primitive", "tyrano")
    assert menu["image"] is not localized and menu["caption"] == ("МЕНЮ" if localized else ""), menu
    if localized:
        x, y, w, h = read(folder / "bounds.json")["buttons"][0]
        assert 0 < menu["width"] <= w and 0 < menu["height"] <= h, menu
        button = (x, y, x + w, y + h)
        idle = image(folder / "idle.png").crop(button)
        held = image(folder / "pressed.png").crop(button)
        assert idle.tobytes() != held.tobytes(), (race, "Missing press feedback")


def check(root, chrome, russian=None):
    results = {}
    for race in SHELF_CROPS:
        before, before_scores = scene_scores(root / "baseline" / race, chrome, race)
        after, after_scores = scene_scores(root / "fixed" / race, chrome, race)
        if russian is not None:
            check_menu(root / "fixed" / race, race, "en")
            check_menu(russian / race, race, "ru")
            assert read(russian / race / "bounds.json") == after, race
            for state in ("idle.png", "pressed.png"):
                en = image(root / "fixed" / race / state)
                ru = image(russian / race / state)
                for index, (x, y, w, h) in enumerate(after["buttons"]):
                    box = (x, y, x + w, y + h)
                    changed = index == 0 and race in ("primitive", "tyrano")
                    assert (en.crop(box).tobytes() != ru.crop(box).tobytes()) == changed, (race, state, index)
        assert before == after, (race, before, after)
        assert all(score < 0.5 for score in before_scores.values()), (race, before_scores)
        assert all(score >= 0.9 for score in after_scores.values()), (race, after_scores)
        results[race] = {"geometry": after, "baseline": before_scores, "fixed": after_scores}

    pvp = root / "fixed/pvp"
    host = read(pvp / "host/world.json")
    guest = read(pvp / "guest/world.json")
    assert host["Uid"] == guest["Uid"] and host["Title"] == "(2) One VS One"
    assert host["race"] == "demon" and guest["race"] == "elf" and host["localClient"] != guest["localClient"]
    assert host["clients"] == guest["clients"] and len(host["clients"]) == 2
    process = read(pvp / "guest/process.json")
    assert process["exit"] == 0 and not process["forced"], process
    assert (pvp / "host/lobby.png").is_file()
    bounds, scores = scene_scores(pvp / "host", chrome, "demon")
    assert all(score >= 0.9 for score in scores.values()), scores
    results["pvp"] = {"geometry": bounds, "mine": host["race"], "theirs": guest["race"], "fixed": scores}
    return results


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("capture_root", type=Path)
    parser.add_argument("chrome", type=Path)
    parser.add_argument("--russian", type=Path, help="Additional --locale ru captures by faction")
    args = parser.parse_args()
    print(json.dumps(check(args.capture_root, args.chrome, args.russian), indent=2))
    print("INC029_HUD_BAR_ART_FOCUSED PASS")


if __name__ == "__main__":
    main()
