"""Compare the captured primitive bar's bottom rail with the native atlas."""

import json
import math
import os
from pathlib import Path

import pytest
from PIL import Image


@pytest.mark.parametrize(("width", "height"), [(1920, 1080), (1280, 720)])
def test_uniform_pieces_and_seamless_tiles(width, height):
    if not (capture_root := os.environ.get("OPW43_CAPTURES")):
        pytest.skip("Set OPW43_CAPTURES and OPW43_BAR_ART to replay captured frames")

    capture = Path(capture_root) / str(width)
    bounds = json.loads((capture / "bounds.json").read_bytes())
    assert bounds["race"] == "primitive"
    assert bounds["view"] == [0, 0, width, height]
    assert bounds["aperture"] == bounds["minimap"]

    scale = 226.8 / 161 if width == 1920 else 1
    top = height - 161 * scale
    center = (width - 352 * scale) / 2
    right = center + 352 * scale
    left_tiles = center - 62 * scale
    right_tiles = width - 91 * scale
    # Source x, native width, and the screen interval used by each piece.
    pieces = (
        (0, 77, 0, 77 * scale, False),
        (77, 74, 77 * scale, left_tiles, True),
        (151, 62, left_tiles, center, False),
        (213, 352, center, right, False),
        (565, 69, right, right + 69 * scale, False),
        (634, 75, right + 69 * scale, right_tiles, True),
        (709, 91, right_tiles, width, False),
    )

    with Image.open(os.environ["OPW43_BAR_ART"]) as sheet, Image.open(capture / "candidate.png") as frame:
        assert frame.size == (width, height)
        atlas = sheet.convert("RGB")
        image = frame.convert("RGB")
        for source, native, start, stop, tiled in pieces:
            errors = []
            for x in range(math.ceil(start - 0.5), math.ceil(stop - 0.5)):
                offset = (x + 0.5 - start) / scale
                if tiled:
                    # Reflect the extra partial pair, then follow the mirrored full tiles.
                    extra = ((stop - start) / scale - native) % (2 * native)
                    if offset < extra:
                        offset = min(offset, extra - offset)
                    else:
                        phase = (offset - extra) % (2 * native)
                        offset = min(phase, 2 * native - phase)
                for row in (155, 157, 159):
                    y = int(top + row * scale)
                    original = atlas_sample(atlas, source + offset - 0.5, (y + 0.5 - top) / scale - 0.5)
                    pixel = image.getpixel((x, y))
                    errors.append(sum(abs(a - b) for a, b in zip(original, pixel, strict=True)) / 3)
            # The GL renderer insets UVs. At a half-pixel clip boundary either adjacent tile can supply the sample.
            assert sum(errors) / len(errors) < 3, (width, source)
            assert sum(error > 12 for error in errors) <= len(errors) * 0.02, (width, source)


def atlas_sample(image, x, y):
    left, top = math.floor(x), math.floor(y)
    fx, fy = x - left, y - top
    return tuple(
        a * (1 - fx) * (1 - fy) + b * fx * (1 - fy) + c * (1 - fx) * fy + d * fx * fy
        for a, b, c, d in zip(
            image.getpixel((max(0, left), top)),
            image.getpixel((max(0, left + 1), top)),
            image.getpixel((max(0, left), top + 1)),
            image.getpixel((max(0, left + 1), top + 1)),
            strict=True,
        )
    )
