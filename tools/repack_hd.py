"""Rebuild the pinned OpenPW HD pack from a local v0.6.1-RU component."""

import argparse
import hashlib
import json
import shutil
import struct
from pathlib import Path
from tempfile import TemporaryDirectory
from zipfile import ZipFile

COMPONENT_SHA256 = "6f384b6c95c2dd1e8a4b45726bb7004e1519467adaef4cec21b5358a8e8bf1dd"
MANIFEST_SHA256 = "f624e4a6ebc46be4dd4a8628a3a3b86399662a9d101b6dc620fc44f6171ca05c"
INPUTS_SHA256 = "5aeacb479424da81f20a1aba822e0de9a9a47fe7863026a6163f4fe3adee5937"
PREFIX = "OpenPW-HD/pack/"
INPUTS = "player-opw24-png-inputs.json"
MANIFEST = "hd/manifest.json"
COUNT = 369


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def check_png(path, record, expected):
    with path.open("rb") as stream:
        header = stream.read(26)
    expected_header = b"\x89PNG\r\n\x1a\n\0\0\0\rIHDR" + struct.pack(
        ">IIBB", 4 * record["width"], 4 * record["height"], 8, 6
    )
    if header != expected_header or digest(path) != expected:
        raise ValueError(f"HD sheet failed geometry or SHA-256 check: {path}")


def unpack(archive, stage):
    def copy_member(name):
        target = stage / name
        target.parent.mkdir(parents=True, exist_ok=True)
        with archive.open(PREFIX + name) as src, target.open("xb") as dst:
            shutil.copyfileobj(src, dst)
        return target

    manifest = copy_member(MANIFEST)
    inputs = copy_member(INPUTS)
    if digest(manifest) != MANIFEST_SHA256 or digest(inputs) != INPUTS_SHA256:
        raise ValueError("HD metadata SHA-256 mismatch")

    assets = json.loads(manifest.read_bytes())["assets"]
    records = json.loads(inputs.read_bytes())["records"]
    by_path = {record["path"]: record for record in records}
    paths = {asset["path"] for asset in assets}
    if not (
        len(assets) == len(records) == len(paths) == COUNT and paths == by_path.keys()
    ):
        raise ValueError("HD metadata path mismatch")

    total = 0
    for asset in assets:
        name = asset["path"]
        record = by_path[name]
        if record["sha256"] != asset["input_sha256"]:
            raise ValueError(f"Standard input SHA-256 mismatch: {name}")
        # Only the authenticated manifest supplies output paths. Ignore the bundled launcher.
        path = copy_member("hd/" + name)
        check_png(path, record, asset["sha256"])
        total += path.stat().st_size
    return {"png_count": len(paths), "png_bytes": total}


def repack(component, destination):
    if destination.exists() or destination.is_symlink():
        raise FileExistsError(destination)
    with component.open("rb") as source:
        if hashlib.file_digest(source, "sha256").hexdigest() != COMPONENT_SHA256:
            raise ValueError("Expected the original v0.6.1-RU HD component SHA-256")
        source.seek(0)
        destination.parent.mkdir(parents=True, exist_ok=True)
        with (
            TemporaryDirectory(dir=destination.parent) as temp,
            ZipFile(source) as archive,
        ):
            stage = Path(temp) / "pack"
            result = unpack(archive, stage)
            stage.rename(destination)
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "component", type=Path, help="Local OpenPW-v0.6.1-RU-HD-component.zip"
    )
    parser.add_argument("destination", type=Path, help="New pack directory")
    args = parser.parse_args()
    print(json.dumps(repack(args.component, args.destination), sort_keys=True))


if __name__ == "__main__":
    main()
