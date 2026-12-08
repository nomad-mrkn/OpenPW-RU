"""Compare live HUD pixels with the corresponding installed PNG crops."""

import argparse
import json
from pathlib import Path

from PIL import Image

SHELF_CROPS = {"primitive": (56, 161), "elf": (56, 164), "tyrano": (68, 179), "demon": (30, 148)}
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


def check(root, chrome):
    results = {}
    for race in SHELF_CROPS:
        before, before_scores = scene_scores(root / "baseline" / race, chrome, race)
        after, after_scores = scene_scores(root / "fixed" / race, chrome, race)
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
    args = parser.parse_args()
    print(json.dumps(check(args.capture_root, args.chrome), indent=2))
    print("INC029_HUD_BAR_ART_FOCUSED PASS")


if __name__ == "__main__":
    main()
