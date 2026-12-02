import pytest
from opw22_model_comparison import combine, inspect_pair, scrub_rgb
from PIL import Image


@pytest.fixture
def pair():
    source = Image.new("RGBA", (3, 1))
    for x, alpha in enumerate((0, 87, 255)):
        source.putpixel((x, 0), (219, 52, 173, alpha))
    raw = Image.new("RGB", (12, 4), (22, 107, 54))
    return source, raw


def test_rgb_preparation_only_clears_zero_alpha(pair):
    source, _ = pair
    rgb = scrub_rgb(source, source.getchannel("A"))
    assert rgb.tobytes() == bytes((0, 0, 0, 219, 52, 173, 219, 52, 173))


def test_combine_preserves_alpha_blocks_and_visible_model_rgb(pair):
    source, raw = pair
    result = combine(source, raw)
    row = bytes((0, 0, 0, 0)) * 4 + bytes((22, 107, 54, 87)) * 4 + bytes((22, 107, 54, 255)) * 4
    assert result.tobytes() == row * 4
    assert inspect_pair(source, raw, result) == {"size": [12, 4], "alpha_0_partial_255": [16, 16, 16]}


@pytest.mark.parametrize(("position", "pixel", "error"), [
    ((4, 2), (22, 107, 54, 88), "alpha differs"),
    ((0, 2), (1, 0, 0, 0), "RGB differs"),
    ((8, 2), (22, 106, 54, 255), "RGB differs"),
])
def test_inspection_rejects_tampered_pixels(pair, position, pixel, error):
    source, raw = pair
    result = combine(source, raw)
    result.putpixel(position, pixel)
    with pytest.raises(ValueError, match=error):
        inspect_pair(source, raw, result)


def test_inspection_rejects_wrong_dimensions(pair):
    source, raw = pair
    with pytest.raises(ValueError, match="expected 4x RGB"):
        combine(source, raw.crop((0, 0, 11, 4)))
    with pytest.raises(ValueError, match="expected 4x RGBA"):
        inspect_pair(source, raw, combine(source, raw).crop((0, 0, 11, 4)))
