"""Check the INC-028 1920x1080 Russian desktop contrast against the loaded art."""

import argparse
from pathlib import Path

from PIL import Image, ImageChops, ImageStat


def frame(directory, name):
    with Image.open(directory / f"{name}.png") as image:
        assert image.size == (1920, 1080), (name, image.size)
        return image.convert("RGB")


def compare_sprite(failing, fixed, atlas, source, destination):
    x, y = destination
    sx, sy, width, height = source
    box = (240 + int(x * 1.8), int(y * 1.8), 240 + int((x + width) * 1.8), int((y + height) * 1.8))
    expected = atlas.crop((sx, sy, sx + width, sy + height))
    expected = expected.resize((box[2] - box[0], box[3] - box[1]), Image.Resampling.BILINEAR)

    def error(image):
        diff = ImageChops.difference(expected, image.crop(box))
        return sum(ImageStat.Stat(diff).mean) / 3

    before, after = error(failing), error(fixed)
    assert after < 9 and before > after + 4, (source, destination, before, after)
    print(f"selector {source} at {destination}: mean error {before:.2f} -> {after:.2f}")


def check_logo(failing, fixed, logo):
    # INGAME_MENU places the top-left 256x256 region of loadscreen.png at (1624, 30).
    mask = logo.crop((0, 0, 256, 256)).getchannel("A").point(lambda alpha: 255 if alpha == 255 else 0)
    assert mask.getbbox() == (36, 62, 231, 192)

    def dark_fraction(image):
        logo_box = image.crop((1624, 30, 1880, 286)).convert("L")
        bins = logo_box.histogram(mask)
        return sum(bins[:16]) / sum(bins)

    before, after = dark_fraction(failing), dark_fraction(fixed)
    assert before > 0.98 and after < 0.1, (before, after)
    print(f"pause logo: black fraction inside the opaque glyphs {before:.3f} -> {after:.3f}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path, help="Private portable game directory")
    parser.add_argument("failing", type=Path, help="Baseline frame directory")
    parser.add_argument("fixed", type=Path, help="Fixed Russian frame directory")
    args = parser.parse_args()
    with Image.open(args.game / "Support/Content/pw/chrome/campaign-select.png") as image:
        atlas = image.convert("RGB")
    with Image.open(args.game / "mods/pw/chrome/assets/loadscreen.png") as image:
        logo = image.convert("RGBA")

    failing = frame(args.failing, "campaign-picker")
    fixed = frame(args.fixed, "campaign-picker")
    compare_sprite(failing, fixed, atlas, (1377, 0, 113, 33), (591, 253))
    compare_sprite(failing, fixed, atlas, (1833, 0, 155, 39), (575, 333))
    compare_sprite(failing, fixed, atlas, (468, 601, 141, 33), (583, 420))
    compare_sprite(failing, fixed, atlas, (1036, 601, 110, 35), (601, 495))

    failing = frame(args.failing, "primitive-missions")
    fixed = frame(args.fixed, "primitive-missions")
    compare_sprite(failing, fixed, atlas, (1480, 601, 245, 95), (73, 144))

    for surface in ("p01-pause", "p01-exit-confirm"):
        print(surface)
        check_logo(frame(args.failing, surface), frame(args.fixed, surface), logo)

    print("INC028_DESKTOP_RENDER_CONTRAST PASS")


if __name__ == "__main__":
    main()
