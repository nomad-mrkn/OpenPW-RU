"""Assemble the deployable feed from the authenticated package and source."""

import argparse
import hashlib
import os
import subprocess
import tempfile
import zipfile
from pathlib import Path
from xml.etree import ElementTree as ET

HERE = Path(__file__).resolve().parent
VERSION = "1.0.5-opw7.1"
SOURCE = "f81c710df09dbe7957233ac011422bede6dcd654d0d15e521b896266d90d91d9"
SCRATCH_PACKAGE = "48d03574895b62d1e3541f95231ad9b2ea163b2e0c49a4dfb98738610f3ee9b9"
ASSEMBLY = "f98cc86e6170360fdc95dc3080d42f5cfd5fb220adc9d10aab4cbf13a18d62f4"
ASSET = "lib/netstandard2.0/MP3Sharp.dll"
PATCH = "ef5f46ef7f9f266a42d71da9e8eda20c2b76d006fc6c9b810836c4561f62f824"


def verify(data, sha256, label):
    if hashlib.sha256(data).hexdigest() != sha256:
        raise ValueError(f"SHA-256 mismatch for {label}")


def write_zip(path, entries):
    with zipfile.ZipFile(path, "w") as out:
        for name, data in sorted(entries.items()):
            out.writestr(
                zipfile.ZipInfo(name), data, compress_type=zipfile.ZIP_DEFLATED
            )


def source_archive(upstream, out):
    patch = HERE / "mp3sharp-mono.patch"
    verify(patch.read_bytes(), PATCH, patch.name)
    with tempfile.TemporaryDirectory(dir=out.parent) as work:
        source = Path(work) / "source"
        with zipfile.ZipFile(upstream) as archive:
            archive.extractall(source)
        # The staged ZIP used CRLF. Match the regression's LF git archive.
        for path in source.rglob("*"):
            if path.is_file() and path.suffix not in {".mp3", ".png"}:
                path.write_bytes(path.read_bytes().replace(b"\r\n", b"\n"))
        env = {**os.environ, "GIT_CEILING_DIRECTORIES": work}
        subprocess.run(
            ["git", "apply", str(patch)], cwd=source, env=env, check=True, timeout=25
        )
        entries = {
            p.relative_to(source).as_posix(): p.read_bytes()
            for p in source.rglob("*")
            if p.is_file()
        }
    notices = {
        "COPYING.LESSER.txt": entries["license.txt"],
        "COPYING.GPL.txt": (HERE.parents[1] / "COPYING").read_bytes(),
        "NOTICE.txt": (HERE / "NOTICE.txt").read_bytes(),
    }
    entries.update(notices)
    entries["mp3sharp-mono.patch"] = patch.read_bytes()
    entries["BUILD.md"] = (HERE / "BUILD.md").read_bytes()
    write_zip(out, entries)
    return notices


def package_entries(scratch, notices, source):
    with zipfile.ZipFile(scratch) as archive:
        entries = {name: archive.read(name) for name in archive.namelist()}
    verify(entries[ASSET], ASSEMBLY, ASSET)

    nuspec = ET.fromstring(entries["MP3Sharp.nuspec"])
    namespace = nuspec.tag.split("}")[0][1:]
    ET.register_namespace("", namespace)
    metadata = nuspec.find(f"{{{namespace}}}metadata")
    for field in ("licenseUrl", "repository"):
        metadata.remove(metadata.find(f"{{{namespace}}}{field}"))
    ET.SubElement(
        metadata, f"{{{namespace}}}license", type="file"
    ).text = "COPYING.LESSER.txt"
    metadata.find(f"{{{namespace}}}releaseNotes").text = (
        "OpenPW mono PCM layout and byte-granular read fix (2026-11-28). "
        "See NOTICE.txt and the corresponding source archive."
    )
    entries["MP3Sharp.nuspec"] = ET.tostring(
        nuspec, encoding="utf-8", xml_declaration=True
    )

    types = ET.fromstring(entries["[Content_Types].xml"])
    namespace = types.tag.split("}")[0][1:]
    ET.register_namespace("", namespace)
    for extension, content_type in (("txt", "text/plain"), ("zip", "application/zip")):
        ET.SubElement(
            types,
            f"{{{namespace}}}Default",
            Extension=extension,
            ContentType=content_type,
        )
    entries["[Content_Types].xml"] = ET.tostring(
        types, encoding="utf-8", xml_declaration=True
    )
    entries.update(notices)
    entries[source.name] = source.read_bytes()
    return entries


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "upstream", type=Path, help="Authenticated MP3Sharp source archive"
    )
    parser.add_argument("scratch", type=Path, help="Authenticated scratch nupkg")
    parser.add_argument(
        "output", type=Path, help="New distribution directory under .runtime"
    )
    args = parser.parse_args()

    verify(args.upstream.read_bytes(), SOURCE, args.upstream)
    verify(args.scratch.read_bytes(), SCRATCH_PACKAGE, args.scratch)
    output = args.output.resolve()
    feed = output / "feed"
    feed.mkdir(parents=True)
    source = output / f"MP3Sharp-{VERSION}-source.zip"
    notices = source_archive(args.upstream, source)
    for name, data in notices.items():
        (output / name).write_bytes(data)
    package = feed / f"MP3Sharp.{VERSION}.nupkg"
    write_zip(package, package_entries(args.scratch, notices, source))
    for artifact in (package, source):
        print(f"{hashlib.sha256(artifact.read_bytes()).hexdigest()}  {artifact}")


if __name__ == "__main__":
    main()
