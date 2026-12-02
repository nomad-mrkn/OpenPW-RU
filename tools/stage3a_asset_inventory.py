"""Inventory the files in an OpenPW converted-content directory."""

import argparse
import hashlib
import json
import re
import struct
from collections import Counter
from pathlib import Path
from tempfile import NamedTemporaryFile

from PIL import Image

MANIFEST = "install-manifest.txt"
MARKER = "OPW23_STAGE3A_ASSET_INVENTORY PASS"
PNG = "png-input"
FORMAT_AWARE = "format-aware"
OUTSIDE = "outside-graphics"
TILE_SIZE = 32
TILE_COUNT = 3600

SHEETS = {
    "units": "unit-and-building-sprites",
    "objects": "doodad-and-item-sprites",
    "effects": "projectile-impact-and-spell-sprites",
    "chrome": "interface-art",
    "cursors": "cursor-art",
}
MAP_ROLES = {
    "map.png": ("png", "map-preview", PNG),
    "terrain.bin": ("pwt1", "terrain-composition-cells", FORMAT_AWARE),
    "map.bin": ("openra-map-bin-v2", "movement-and-template-grid", OUTSIDE),
    "map.yaml": ("yaml", "map-and-mission-definition", OUTSIDE),
    "map.ftl": ("fluent", "campaign-text", OUTSIDE),
    "mission.lua": ("lua", "mission-script", OUTSIDE),
    "test.lua": ("lua", "test-map-script", OUTSIDE),
    "testlib.lua": ("lua", "test-map-script", OUTSIDE),
    "intro.mp3": ("mp3", "campaign-narration", OUTSIDE),
    "outro.mp3": ("mp3", "campaign-narration", OUTSIDE),
}
OTHER_ROLES = {
    "chrome/campaign-select.yaml": ("yaml", "interface-region-layout", OUTSIDE),
    "missions/pw.yaml": ("yaml", "campaign-roster", OUTSIDE),
    "audio-decode-receipt.json": ("json", "audio-validation-receipt", OUTSIDE),
}


def manifest_paths(manifest):
    paths = set()
    folded = set()
    for line in manifest.decode("utf-8").splitlines():
        if not line or line.startswith("#"):
            continue
        if (not re.fullmatch(r"[A-Za-z0-9._/-]+", line)
                or set(line.split("/")) & {"", ".", ".."}
                or line.casefold() == MANIFEST):
            raise ValueError(f"invalid manifest identity: {line!r}")
        if line.casefold() in folded:
            raise ValueError(f"duplicate manifest identity: {line!r}")
        paths.add(line)
        folded.add(line.casefold())
    if not paths:
        raise ValueError("manifest has no file records")
    return paths


def installed_paths(root):
    def raise_walk_error(error):
        raise error

    paths = set()
    for directory, subdirs, files in root.walk(on_error=raise_walk_error):
        for name in subdirs + files:
            entry = directory / name
            if entry.is_symlink() or entry.is_junction():
                raise ValueError(f"linked entry in content: {entry.relative_to(root).as_posix()}")
        paths.update((directory / name).relative_to(root).as_posix() for name in files)
    return paths - {MANIFEST}


def classify(relative):
    parts = relative.split("/")
    category, name = parts[0], parts[-1]
    extension = Path(name).suffix.lower()
    if relative in OTHER_ROLES:
        return (category if len(parts) > 1 else "install", *OTHER_ROLES[relative])
    if len(parts) == 2:
        if category in SHEETS and extension == ".png":
            return category, "png", SHEETS[category], PNG
        if category == "tilesets" and extension == ".trt":
            return category, "trt-rgb565", "terrain-tiles", FORMAT_AWARE
        if category == "sounds" and extension == ".wav":
            return category, "wav", "sound-effect-or-voice", OUTSIDE
        if category == "music" and extension == ".mp3":
            return category, "mp3", "music", OUTSIDE
    if len(parts) == 3 and category == "maps":
        if name in MAP_ROLES:
            return (category, *MAP_ROLES[name])
        if re.fullmatch(r"briefing-\d+\.png", name):
            return category, "png", "campaign-briefing-art", PNG
    raise ValueError(f"unsupported content identity: {relative}")


def format_details(stream, file_format, size):
    if file_format == "png":
        with Image.open(stream, formats=("PNG",)) as image:
            image.load()
            details = {"width": image.width, "height": image.height, "mode": image.mode}
            text = image.text
            indexed_frames = sum(bool(re.fullmatch(r"Frame\[\d+\]", key)) for key in text)
            if indexed_frames:
                details.update(png_layout="indexed-frames", frame_count=indexed_frames)
            elif "FrameSize" in text and "FrameAmount" in text:
                details.update(png_layout="uniform-frames", frame_count=int(text["FrameAmount"]),
                               frame_size=[int(value) for value in text["FrameSize"].split(",")])
            else:
                details["png_layout"] = "image"
            return details
    if file_format == "trt-rgb565":
        if size != TILE_COUNT * TILE_SIZE * TILE_SIZE * 2:
            raise ValueError("invalid TRT tileset byte length")
        return {"tile_count": TILE_COUNT, "tile_width": TILE_SIZE, "tile_height": TILE_SIZE}
    if file_format == "pwt1":
        magic, width, height, _, _ = struct.unpack("<4s4H", stream.read(12))
        if magic != b"PWT1" or not width or not height or size != 12 + 8 * width * height:
            raise ValueError("invalid PWT1 terrain grid")
        return {"cell_width": width, "cell_height": height}
    if file_format == "openra-map-bin-v2":
        version, width, height = struct.unpack("<BHH", stream.read(5))
        if version != 2 or not width or not height or size != 17 + 5 * width * height:
            raise ValueError("invalid OpenRA map.bin grid")
        return {"cell_width": width, "cell_height": height}
    return {}


def inventory(root, expected_manifest_sha256):
    manifest_path = root / MANIFEST
    if manifest_path.is_symlink():
        raise ValueError("linked install manifest")
    manifest = manifest_path.read_bytes()
    digest = hashlib.sha256(manifest).hexdigest()
    if digest != expected_manifest_sha256.lower():
        raise ValueError(f"manifest SHA-256 mismatch: expected {expected_manifest_sha256}, got {digest}")
    expected = manifest_paths(manifest)
    actual = installed_paths(root)
    if expected != actual:
        raise ValueError(f"manifest coverage mismatch: missing={sorted(expected - actual)}, "
                         f"extra={sorted(actual - expected)}")

    test_maps = {path.rsplit("/", 1)[0] for path in expected
                 if path.startswith("maps/") and path.endswith("/test.lua")}
    records = []
    for relative in sorted(expected):
        category, file_format, use, handling = classify(relative)
        path = root / relative
        try:
            with path.open("rb") as stream:
                size = stream.seek(0, 2)
                stream.seek(0)
                sha256 = hashlib.file_digest(stream, "sha256").hexdigest()
                stream.seek(0)
                details = format_details(stream, file_format, size)
        except (OSError, ValueError, struct.error, Image.DecompressionBombError) as error:
            raise ValueError(f"{relative}: {error}") from error
        records.append({
            "path": relative, "category": category, "format": file_format, "use": use,
            "handling": handling, "bytes": size, "sha256": sha256, **details,
        })
        if relative.rsplit("/", 1)[0] in test_maps:
            records[-1]["test_map"] = True
    if manifest_path.read_bytes() != manifest:
        raise ValueError("install manifest changed during scan")
    return {
        "schema": 1,
        "manifest_sha256": digest,
        "manifest_records": len(expected),
        "counts": {key: dict(Counter(record[key] for record in records))
                   for key in ("category", "format", "use", "handling")},
        "records": records,
    }


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--content", required=True, type=Path)
    parser.add_argument("--expect-manifest-sha256", required=True)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args(argv)
    root = args.content.resolve()
    output = args.output.resolve()
    if output.is_relative_to(root):
        parser.error("output must be outside the content directory")
    try:
        result = inventory(root, args.expect_manifest_sha256)
        data = (json.dumps(result, indent=2, sort_keys=True) + "\n").encode("utf-8")
        output.parent.mkdir(parents=True, exist_ok=True)
        with NamedTemporaryFile(dir=output.parent, delete=False) as temporary:
            candidate = Path(temporary.name)
        try:
            candidate.write_bytes(data)
            candidate.replace(output)
        finally:
            candidate.unlink(missing_ok=True)
    except (OSError, ValueError) as error:
        parser.error(str(error))
    print(f"Manifest SHA-256 {result['manifest_sha256']}, {result['manifest_records']} records")
    print(f"Inventory SHA-256 {hashlib.sha256(data).hexdigest()}")
    print(MARKER)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
