"""Verify a normal Windows Release build through OpenRA's MP3 loader."""

import argparse
import hashlib
import json
import shutil
import subprocess
from pathlib import Path

from prepare import ASSEMBLY, ASSET, HERE, VERSION

PACKAGE = f"MP3Sharp/{VERSION}"


def require(condition, message):
    if not condition:
        raise ValueError(message)


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def dependency_manifest(path):
    manifest = read_json(path)
    libraries = manifest["libraries"]
    selected = [name for name in libraries if name.lower().startswith("mp3sharp/")]
    require(
        selected == [PACKAGE], f"{path.name} selected {selected}, expected {PACKAGE}"
    )
    target = manifest["targets"][manifest["runtimeTarget"]["name"]]
    require(
        list(target[PACKAGE]["runtime"]) == [ASSET],
        f"{path.name} runtime asset mismatch",
    )
    return {"file": str(path), "sha256": digest(path), "library": libraries[PACKAGE]}


def restore_manifest(assets_file, feed):
    assets = read_json(assets_file)
    request = assets["project"]["frameworks"]["net10.0"]["dependencies"]["MP3Sharp"]
    require(
        request["version"] == f"[{VERSION}, {VERSION}]", f"Unexpected request {request}"
    )
    library = assets["libraries"][PACKAGE]
    installed = [
        Path(folder) / library["path"] / ASSET
        for folder in assets["packageFolders"]
        if (Path(folder) / library["path"] / ASSET).is_file()
    ]
    require(
        len(installed) == 1 and digest(installed[0]) == ASSEMBLY,
        "Wrong installed MP3Sharp",
    )
    package_dir = installed[0].parents[2]
    package = package_dir / f"mp3sharp.{VERSION}.nupkg"
    deployed = feed / f"MP3Sharp.{VERSION}.nupkg"
    require(
        digest(package) == digest(deployed),
        "Restored package differs from the deployment feed",
    )
    source = read_json(package_dir / ".nupkg.metadata")["source"]
    require(Path(source) == feed, f"MP3Sharp was restored from {source}")
    return {
        "file": str(assets_file),
        "sha256": digest(assets_file),
        "configFiles": assets["project"]["restore"]["configFilePaths"],
        "request": request["version"],
        "packageSha512": library["sha512"],
        "packageSha256": digest(package),
        "source": source,
        "installedAssembly": str(installed[0]),
        "installedAssemblySha256": digest(installed[0]),
    }


def run(*command, timeout=40):
    result = subprocess.run(
        command, check=False, text=True, capture_output=True, timeout=timeout
    )
    if result.returncode != 0:
        raise RuntimeError(result.stdout + result.stderr)
    return result


def probe(checkout, output, ffmpeg):
    engine = checkout / "engine"
    bin_dir = engine / "bin"
    pw_deps = bin_dir / "OpenRA.Mods.Pw.deps.json"
    engine_version = (engine / "VERSION").read_text(encoding="utf-16").strip()
    pin = (
        (checkout / "mod.config").read_text().split('ENGINE_VERSION="')[1].split('"')[0]
    )
    require(
        pin == engine_version, f"OpenRA version {engine_version} differs from {pin}"
    )
    evidence = {
        "engine": engine_version,
        "package": PACKAGE,
        "runtimeAsset": ASSET,
        "restore": restore_manifest(
            engine / "OpenRA.Mods.Common/obj/project.assets.json",
            checkout / ".runtime/nuget/feed",
        ),
        "deps": [
            dependency_manifest(bin_dir / "OpenRA.Mods.Common.deps.json"),
            dependency_manifest(pw_deps),
        ],
    }
    output.mkdir()
    project = output / "probe"
    shutil.copytree(HERE / "probe", project)
    probe_name = "OPW7.Mp3Probe.dll"
    run(
        "dotnet",
        "build",
        project / "Probe.csproj",
        "-c",
        "Release",
        "--disable-build-servers",
        f"-p:EngineBin={bin_dir}",
    )
    probe_dll = bin_dir / probe_name
    require(not probe_dll.exists(), f"Probe already exists at {probe_dll}")
    # Load OpenRA.Game in the default context and use AssemblyLoader for the mod.
    shutil.copyfile(project / "bin/Release/net10.0" / probe_name, probe_dll)
    results = {}
    tones = (
        (1, "mono", "0.55*sin(2*PI*441*t)"),
        (2, "stereo", "0.55*sin(2*PI*441*t)|0.30*sin(2*PI*735*t)"),
    )
    try:
        for channels, layout, signal in tones:
            fixture = output / f"{layout}.mp3"
            run(
                ffmpeg,
                "-hide_banner",
                "-loglevel",
                "error",
                "-xerror",
                "-n",
                "-f",
                "lavfi",
                "-i",
                f"aevalsrc={signal}:s=44100:d=1.25:c={layout}",
                "-map_metadata",
                "-1",
                "-c:a",
                "libmp3lame",
                "-b:a",
                "128k",
                "-joint_stereo",
                "0",
                "-threads",
                "1",
                "-write_xing",
                "0",
                "-id3v2_version",
                "0",
                "-write_id3v1",
                "0",
                "-f",
                "mp3",
                fixture,
            )
            result = run(
                "dotnet",
                "exec",
                "--depsfile",
                bin_dir / "OpenRA.Game.deps.json",
                "--runtimeconfig",
                bin_dir / "OpenRA.runtimeconfig.json",
                probe_dll,
                fixture,
                str(channels),
                "56448",
                ASSEMBLY,
                bin_dir / "OpenRA.Mods.Common.dll",
            )
            report = json.loads(result.stdout)
            require(
                Path(report["path"]) == bin_dir / "MP3Sharp.dll",
                "Unexpected loader path",
            )
            require(
                Path(report["loaderPath"]) == bin_dir / "OpenRA.Mods.Common.dll",
                "Probe did not use the built OpenRA loader",
            )
            results[layout] = report
    finally:
        probe_dll.unlink()
    evidence["fixtures"] = results
    (output / "normal-build.json").write_text(
        json.dumps(evidence, indent=2) + "\n", encoding="utf-8"
    )


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("checkout", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("ffmpeg", type=Path)
    args = parser.parse_args()
    probe(args.checkout.resolve(), args.output.resolve(), args.ffmpeg.resolve())
    print("OPW7_MP3SHARP_NORMAL_BUILD PASS")


if __name__ == "__main__":
    main()
