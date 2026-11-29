import json
import os
import zipfile
from pathlib import Path
from xml.etree import ElementTree as ET

import pytest
from check import PACKAGE, dependency_manifest, digest, read_json
from prepare import ASSEMBLY, ASSET, VERSION


def test_dependency_manifest_rejects_upstream_version(tmp_path):
    manifest = tmp_path / "OpenRA.Mods.Common.deps.json"
    manifest.write_text(
        json.dumps({"libraries": {"MP3Sharp/1.0.5": {"type": "package"}}}),
        encoding="utf-8",
    )
    with pytest.raises(ValueError, match=f"expected {PACKAGE}"):
        dependency_manifest(manifest)


@pytest.mark.skipif(
    "OPW7_LANE" not in os.environ, reason="requires the OPW-7 build evidence"
)
def test_authenticated_distribution_and_normal_build():
    lane = Path(os.environ["OPW7_LANE"])
    distribution = lane / "dist-final"
    package = distribution / "feed" / f"MP3Sharp.{VERSION}.nupkg"
    source = distribution / f"MP3Sharp-{VERSION}-source.zip"
    evidence = read_json(lane / "probe3/normal-build.json")
    assert evidence["package"] == PACKAGE
    assert evidence["restore"]["packageSha256"] == digest(package)
    assert evidence["restore"]["installedAssemblySha256"] == ASSEMBLY
    for layout, channels in (("mono", 1), ("stereo", 2)):
        fixture = evidence["fixtures"][layout]
        assert fixture["resolvedByOpenRa"]
        assert fixture["sha256"] == ASSEMBLY
        assert fixture["channels"] == channels
        assert fixture["pcmBytes"] == 56448 * channels * 2

    with zipfile.ZipFile(package) as archive:
        nuspec = ET.fromstring(archive.read("MP3Sharp.nuspec"))
        assert nuspec.find(".//{*}version").text == VERSION
        for name in (
            "COPYING.LESSER.txt",
            "COPYING.GPL.txt",
            "NOTICE.txt",
            source.name,
        ):
            assert archive.read(name) == (distribution / name).read_bytes()
        assert (
            archive.read(ASSET)
            == Path(evidence["restore"]["installedAssembly"]).read_bytes()
        )

    upstream = next(lane.glob("MP3Sharp-8731947*.zip"))
    with zipfile.ZipFile(source) as archive, zipfile.ZipFile(upstream) as original:
        files = set(archive.namelist())
        upstream_files = {
            name for name in original.namelist() if not name.endswith("/")
        }
        upstream_files.remove("MP3Sharp/Buffer16BitStereo.cs")
        assert upstream_files <= files
        assert "MP3Sharp/Buffer16BitPcm.cs" in files
        test = "MP3Sharp.UnitTests/UnitTest1.cs"
        assert archive.read(test).replace(b"\r\n", b"\n") == original.read(
            test
        ).replace(b"\r\n", b"\n")

    negative = (lane / "old2/build.log").read_text(encoding="utf-8", errors="replace")
    assert (
        "error NU1102: Unable to find package MP3Sharp with version (= 1.0.5-opw7.1)"
        in negative
    )
    assert "Nearest version: 1.0.5 ]" in negative
    assert not (lane / "old2/engine/bin/MP3Sharp.dll").exists()
