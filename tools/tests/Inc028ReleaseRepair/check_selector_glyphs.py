"""Check full selector rows against the loaded atlas on the 1920x1080 portable."""

import argparse
from pathlib import Path

from check_frames import frame
from PIL import Image, ImageChops, ImageStat


def screen_x(x):
    return 240 + int(x * 1.8)


def screen_y(y):
    return int(y * 1.8)


def error(actual, expected, box):
    diff = ImageChops.difference(actual.crop(box), expected.crop(box))
    return sum(ImageStat.Stat(diff).mean) / 3


def render_button(background, atlas, source, origin):
    sx, sy, width, height = source
    x, y = origin
    sprite = atlas.crop((sx, sy, sx + width, sy + height))
    size = (screen_x(x + width) - screen_x(x), screen_y(y + height) - screen_y(y))
    expected = background.copy()
    expected.paste(sprite.resize(size, Image.Resampling.BILINEAR), (screen_x(x), screen_y(y)))
    return expected


def check_row(atlas, background, baseline, fixed, retained, locale, name, source, old, new, band, states):
    sx, sy, width, height = source
    # Start beyond the portrait and include the entire selector edge and letterbox.
    row = (screen_x(540), screen_y(band[0]), 1920, screen_y(band[1]))
    # The dark label shows through between the old and corrected right edges.
    margin = (screen_x(old[0] + width), screen_y(new[1]), screen_x(new[0] + width), screen_y(new[1] + height))
    pinned_state, pinned_file = {
        "elf": ("elf-selected", "e01-grid"),
        "exit": ("exit-hover", "selector-exit-hover"),
    }[name]
    for state, highlighted in states:
        before = frame(baseline / locale, state)
        after = frame(fixed / locale, state)
        sprite = (sx + (width + 1) * highlighted, sy, width, height)
        pinned = render_button(background, atlas, sprite, old)
        aligned = render_button(background, atlas, sprite, new)
        label = (locale, name, state)
        assert error(before, pinned, row) < 0.5, label
        row_before, row_after = error(before, aligned, row), error(after, aligned, row)
        margin_before, margin_after = error(before, aligned, margin), error(after, aligned, margin)
        assert row_before > 1 and row_after < 0.5, (label, row_before, row_after)
        assert margin_before > 5 and margin_after < 0.75, (label, margin_before, margin_after)
        print(f"{' '.join(label)}: row {row_before:.2f} -> {row_after:.2f}, margin {margin_before:.2f} -> {margin_after:.2f}")

        if locale == "ru" and state == pinned_state:
            assert error(before, frame(retained, pinned_file), row) == 0, label


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("atlas", type=Path, help="Loaded Russian conversion's campaign-select.png")
    parser.add_argument("baseline", type=Path, help="Pinned capture directory containing ru/ and en/")
    parser.add_argument("fixed", type=Path, help="Fixed capture directory containing ru/ and en/")
    parser.add_argument("retained", type=Path, help="Tick 1639 directory with e01-grid and selector-exit-hover")
    args = parser.parse_args()
    with Image.open(args.atlas) as image:
        atlas = image.convert("RGB")

    background = Image.new("RGB", (1920, 1080))
    art = atlas.crop((0, 0, 800, 600)).resize((1440, 1080), Image.Resampling.BILINEAR)
    background.paste(art, (240, 0))
    client = (0, 0, 1920, 1080)
    grid = (0, 0, screen_x(540), 1080)
    for locale in ("ru", "en"):
        check_row(
            atlas, background, args.baseline, args.fixed, args.retained, locale,
            "elf", (1377, 0, 113, 33), (591, 253), (614, 254), (220, 320),
            (("idle", False), ("elf-hover", True), ("elf-selected", True), ("exit-hover", True)),
        )
        check_row(
            atlas, background, args.baseline, args.fixed, args.retained, locale,
            "exit", (1036, 601, 110, 35), (601, 495), (610, 495), (460, 565),
            (("idle", False), ("elf-selected", False), ("exit-hover", True)),
        )
        for state, box in (("elf-selected", grid), ("exit-click", client)):
            assert error(frame(args.baseline / locale, state), frame(args.fixed / locale, state), box) == 0, (locale, state)
        assert error(frame(args.fixed / locale, "idle"), frame(args.fixed / locale, "exit-click"), client) > 10, locale

    print("INC028_SELECTOR_GLYPHS_FOCUSED PASS")


if __name__ == "__main__":
    main()
