import hashlib
import json
import shutil
import struct

import pytest
from PIL import Image, PngImagePlugin
from stage3a_asset_inventory import MANIFEST, MARKER, inventory, main


def write_manifest(root, paths):
    manifest = ("# OpenPW content v1, converted from sample\n" + "\n".join(paths) + "\n").encode()
    (root / MANIFEST).write_bytes(manifest)
    return hashlib.sha256(manifest).hexdigest()


@pytest.fixture
def install(tmp_path):
    root = tmp_path / "content"
    images = {
        "units/a.png": (11, 6),
        "objects/a.png": (7, 5),
        "effects/a.png": (6, 8),
        "chrome/a.png": (5, 9),
        "cursors/cursors.png": (12, 4),
        "maps/first/map.png": (2, 3),
        "maps/second/map.png": (2, 3),
        "maps/first/briefing-0.png": (8, 8),
    }
    for relative, size in images.items():
        path = root / relative
        path.parent.mkdir(parents=True, exist_ok=True)
        metadata = PngImagePlugin.PngInfo()
        if relative == "units/a.png":
            metadata.add_text("Frame[0]", "0,0,3,4;1,2")
        elif relative == "cursors/cursors.png":
            metadata.add_text("FrameSize", "4,4")
            metadata.add_text("FrameAmount", "3")
        Image.new("RGBA", size).save(path, pnginfo=metadata)

    other = {
        "tilesets/jungle.trt": bytes(7_372_800),
        "maps/first/terrain.bin": struct.pack("<4s4H", b"PWT1", 2, 3, 0, 0) + bytes(8 * 2 * 3),
        "maps/first/map.bin": struct.pack("<BHHIII", 2, 4, 5, 17, 0, 77) + bytes(5 * 4 * 5),
        "maps/first/map.yaml": b"Title: First",
        "maps/first/map.ftl": b"briefing = Sample",
        "maps/first/mission.lua": b"-- Sample",
        "maps/first/intro.mp3": b"audio placeholder",
        "maps/second/test.lua": b"-- Test",
        "maps/second/testlib.lua": b"-- Test helper",
        "chrome/campaign-select.yaml": b"layout placeholder",
        "missions/pw.yaml": b"first",
        "music/track.mp3": b"audio placeholder",
        "sounds/voice.wav": b"audio placeholder",
        "audio-decode-receipt.json": b"{}",
    }
    for relative, data in other.items():
        path = root / relative
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
    return root, write_manifest(root, list(images) + list(other))


def run_inventory(root, digest, output):
    return main(["--content", str(root), "--expect-manifest-sha256", digest, "--output", str(output)])


def test_complete_report_is_byte_repeatable(install, tmp_path, capsys):
    root, digest = install
    copied = shutil.copytree(root, tmp_path / "different-root")
    first, second = tmp_path / "first.json", tmp_path / "second.json"
    assert run_inventory(root, digest, first) == run_inventory(copied, digest, second) == 0
    data = first.read_bytes()
    assert data == second.read_bytes()
    output = capsys.readouterr().out
    assert output.count(MARKER) == 2
    assert hashlib.sha256(data).hexdigest() in output
    report = json.loads(data)
    assert report["manifest_sha256"] == digest
    assert report["manifest_records"] == 22
    assert report["counts"]["handling"] == {"png-input": 8, "format-aware": 2, "outside-graphics": 12}
    paths = [record["path"] for record in report["records"]]
    assert paths == sorted(path.relative_to(root).as_posix() for path in root.rglob("*")
                           if path.is_file() and path.name != MANIFEST)
    for record in report["records"]:
        content = (root / record["path"]).read_bytes()
        assert record["bytes"] == len(content)
        assert record["sha256"] == hashlib.sha256(content).hexdigest()


def test_reports_graphics_formats_and_use(install):
    root, digest = install
    rows = {record["path"]: record for record in inventory(root, digest)["records"]}
    unit = rows["units/a.png"]
    assert (unit["category"], unit["width"], unit["height"], unit["mode"]) == ("units", 11, 6, "RGBA")
    assert (unit["png_layout"], unit["frame_count"]) == ("indexed-frames", 1)
    cursor = rows["cursors/cursors.png"]
    assert (cursor["png_layout"], cursor["frame_size"], cursor["frame_count"]) == ("uniform-frames", [4, 4], 3)
    assert rows["maps/first/map.png"]["use"] == rows["maps/second/map.png"]["use"] == "map-preview"
    assert "test_map" not in rows["maps/first/map.png"]
    assert rows["maps/second/map.png"]["test_map"] is True
    assert rows["maps/second/testlib.lua"]["use"] == "test-map-script"
    assert rows["maps/first/briefing-0.png"]["use"] == "campaign-briefing-art"
    trt = rows["tilesets/jungle.trt"]
    assert (trt["format"], trt["tile_count"], trt["tile_width"], trt["tile_height"]) == ("trt-rgb565", 3600, 32, 32)
    assert "width" not in trt and "height" not in trt
    terrain = rows["maps/first/terrain.bin"]
    assert (terrain["format"], terrain["cell_width"], terrain["cell_height"]) == ("pwt1", 2, 3)
    assert terrain["handling"] == trt["handling"] == "format-aware"
    movement = rows["maps/first/map.bin"]
    assert (movement["format"], movement["cell_width"], movement["cell_height"]) == ("openra-map-bin-v2", 4, 5)
    for path in ("maps/first/map.bin", "maps/first/intro.mp3", "maps/first/map.yaml",
                 "maps/first/mission.lua", "maps/first/map.ftl", "chrome/campaign-select.yaml",
                 "missions/pw.yaml", "music/track.mp3", "sounds/voice.wav", "audio-decode-receipt.json"):
        assert rows[path]["handling"] == "outside-graphics"


@pytest.mark.parametrize(("missing", "extra"), [(True, False), (False, True), (True, True)])
def test_rejects_missing_or_extra_files(install, tmp_path, capsys, missing, extra):
    root, digest = install
    if missing:
        (root / "units/a.png").unlink()
    if extra:
        (root / "sounds/obsolete.wav").write_bytes(b"stale")
    output = tmp_path / "report.json"
    with pytest.raises(SystemExit) as error:
        run_inventory(root, digest, output)
    assert error.value.code == 2
    messages = capsys.readouterr()
    assert f"missing={['units/a.png'] if missing else []}" in messages.err
    assert f"extra={['sounds/obsolete.wav'] if extra else []}" in messages.err
    assert MARKER not in messages.out
    assert not output.exists()


def test_rejects_modified_manifest_against_pin(install):
    root, digest = install
    manifest = root / MANIFEST
    manifest.write_bytes(manifest.read_bytes() + b"# different bytes, same paths\n")
    with pytest.raises(ValueError, match="manifest SHA-256 mismatch"):
        inventory(root, digest)


@pytest.mark.parametrize("record", ["units/a.png", "Units/A.PNG", "../outside.png", MANIFEST])
def test_rejects_invalid_manifest_identities(install, record):
    root, _ = install
    digest = write_manifest(root, ["units/a.png", record])
    with pytest.raises(ValueError, match="(?:duplicate|invalid) manifest identity"):
        inventory(root, digest)


@pytest.mark.parametrize(("path", "error"), [
    ("units/a.png", "cannot identify image"),
    ("tilesets/jungle.trt", "invalid TRT"),
    ("maps/first/terrain.bin", "terrain grid"),
])
def test_rejects_mislabeled_or_invalid_graphics(install, path, error):
    root, digest = install
    (root / path).write_bytes(b"x" * 12)
    with pytest.raises(ValueError, match=error):
        inventory(root, digest)


def test_rejects_png_in_unrecognized_category(tmp_path):
    (tmp_path / "sounds").mkdir()
    Image.new("RGBA", (1, 1)).save(tmp_path / "sounds/a.png")
    digest = write_manifest(tmp_path, ["sounds/a.png"])
    with pytest.raises(ValueError, match="unsupported content identity: sounds/a.png"):
        inventory(tmp_path, digest)
