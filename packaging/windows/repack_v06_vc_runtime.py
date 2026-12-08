"""Build and audit the v0.6-RU Windows replacement assets from the dispatch."""

import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

ROOT = Path(__file__).resolve().parents[2]
TAG = "v0.6-RU"
ZIP_GAME = "OpenPW/game/"
RUNTIME = {
    "msvcp140.dll": "dc1a23807996fa7876a73df67568e1d447e11c100bdcd55bd93c16102b342264",
    "vcruntime140.dll": "79fff492268d30dd8a9b0d36ad40f9fb1128fe9c94f3b1fb5059f31a38584055",
    "vcruntime140_1.dll": "6355ae86da8aa1ae02abd22dec90ef1cf84157eb208312380674dfe056912a47",
}


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def write_json(path, value):
    path.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8", newline="\n")


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def pin(path):
    return {"path": str(path), "bytes": path.stat().st_size, "sha256": digest(path)}


def authenticate(record):
    path = Path(record["path"])
    if pin(path) != record:
        raise ValueError(f"Input pin mismatch: {path}")
    return path


def files(root):
    return {p.relative_to(root).as_posix(): digest(p) for p in sorted(root.rglob("*")) if p.is_file()}


def compare(label, observed, expected):
    if observed != expected:
        added = sorted(observed.keys() - expected.keys())
        missing = sorted(expected.keys() - observed.keys())
        changed = sorted(k for k in observed.keys() & expected.keys() if observed[k] != expected[k])
        raise ValueError(f"{label}: added={added}, missing={missing}, changed={changed}")


def zip_payload(path):
    with ZipFile(path) as archive:
        names = archive.namelist()
        if len({name.casefold() for name in names}) != len(names):
            raise ValueError(f"Duplicate Windows ZIP path in {path}")
        result = {}
        for entry in archive.infolist():
            if not entry.is_dir():
                with archive.open(entry) as stream:
                    result[entry.filename] = hashlib.file_digest(stream, "sha256").hexdigest()
        return result


def repack_zip(original, output, runtime_dir):
    baseline = zip_payload(original)
    additions = {ZIP_GAME + name: sha for name, sha in RUNTIME.items()}
    if {n.casefold() for n in baseline} & {n.casefold() for n in additions}:
        raise ValueError("The accepted ZIP already contains an app-local runtime path")
    shutil.copyfile(original, output)
    with ZipFile(output, "a", compression=ZIP_DEFLATED) as archive:
        for name in RUNTIME:
            entry = ZipInfo(ZIP_GAME + name)
            archive.writestr(entry, (runtime_dir / name).read_bytes(), compress_type=ZIP_DEFLATED)
    replacement = zip_payload(output)
    compare("replacement ZIP", replacement, baseline | additions)
    return baseline, replacement


def repack(task, output):
    dispatch = read_json(task / "dispatch.json")
    original_zip = authenticate(dispatch["previous_portable"])
    original_setup = authenticate(dispatch["previous_installer"])
    authenticate(dispatch["prompt"])
    for record in dispatch["inputs"].values():
        authenticate(record)

    inputs = task / "inputs"
    previous = read_json(inputs / "baseline-installer-payload-check.json")
    tools = read_json(inputs / "tick1651-installer-package.json")
    makensis, seven_zip = [authenticate(record) for record in tools["tool_binaries"]]
    for record in tools["tools"]:
        authenticate(record)
    config_path = authenticate(tools["pinned_source_files"]["mod.config"])
    license_path = authenticate(tools["pinned_source_files"]["COPYING"])
    config = dict(re.findall(r'^([A-Z_]+)="(.*)"$', config_path.read_text(encoding="utf-8"), re.MULTILINE))
    source = ROOT / "packaging/windows/buildpackage.nsi"
    if (digest(source) != previous["source_sha256"] or previous["installer"] != dispatch["previous_installer"]
            or config["ENGINE_BASE_VERSION"] != dispatch["openra"] or tools["tag"] != TAG):
        raise ValueError("NSIS source, original installer, OpenRA or release version pin mismatch")
    runtime_dir = task / "provenance/x64"
    compare("runtime staging", {name: digest(runtime_dir / name) for name in RUNTIME}, RUNTIME)

    output.mkdir(parents=True)
    scratch = output / "scratch"
    scratch.mkdir()
    commands = {}
    env = {**os.environ, "TEMP": str(scratch), "TMP": str(scratch)}

    def run(name, exe, *arguments):
        command = [str(exe), *map(str, arguments)]
        commands[name] = command
        with (output / f"{name}.log").open("wb") as log:
            subprocess.run(command, cwd=output, env=env, stdout=log, stderr=subprocess.STDOUT, check=True, timeout=75)

    run("nsis-version", makensis, "/VERSION")
    if (output / "nsis-version.log").read_text().strip() != tools["nsis_version"]:
        raise ValueError("Unexpected NSIS version")
    baseline_dir = scratch / "baseline"
    run("extract-original", seven_zip, "x", "-y", f"-o{baseline_dir}", original_setup)
    game_files = previous["matched_hashes"]
    installer_only = previous["installer_only"]
    compare("original installer", files(baseline_dir), game_files | installer_only)

    zip_output = output / original_zip.name
    zip_before, zip_after = repack_zip(original_zip, zip_output, runtime_dir)
    portable_record = read_json(inputs / "tick1649-portable-package.json")
    if len(game_files) != 466 or len(zip_before) != 478 or previous["matched"] != 466:
        raise ValueError("Unexpected original inventory totals")
    compare("ZIP to original installer game files", {name: zip_before.get(ZIP_GAME + name) for name in game_files},
            game_files)
    zip_binary_pins = portable_record["binary_sha256"]
    compare("original ZIP binary pins", {name: zip_before.get(name) for name in zip_binary_pins}, zip_binary_pins)

    # Reuse the game files and timestamps from the accepted installer. NSIS helpers live outside its game payload.
    stage = scratch / "stage"
    stage.mkdir()
    for name in game_files:
        target = stage / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(baseline_dir / name, target)
    for name in RUNTIME:
        target = stage / name
        shutil.copyfile(runtime_dir / name, target)
        os.utime(target, (1735689600, 1735689600))  # Stable file timestamps for NSIS.

    setup = output / original_setup.name
    definitions = {"SRCDIR": stage, "TAG": TAG, "MOD_ID": config["MOD_ID"]}
    for name in ("WINDOWS_INSTALL_DIR_NAME", "WINDOWS_LAUNCHER_NAME", "DISPLAY_NAME", "WEBSITE_URL",
                 "AUTHORS", "WINDOWS_REGISTRY_KEY"):
        key = f"PACKAGING_{name}"
        definitions[key] = config[key]
    definitions.update(PACKAGING_WINDOWS_LICENSE_FILE=license_path, OUTFILE=setup)
    run("build-installer", makensis, "-V2", *(f"-D{k}={v}" for k, v in definitions.items()), source)
    extract = scratch / "replacement"
    run("extract-replacement", seven_zip, "x", "-y", f"-o{extract}", setup)
    observed = files(extract)
    # The same NSIS script embeds the same helpers and ordinary uninstaller.
    compare("replacement installer", observed, game_files | installer_only | RUNTIME)
    matched = {name: observed[name] for name in game_files.keys() | RUNTIME.keys()}
    installed = matched | {"uninstaller.exe": observed["uninstaller.exe"]}
    compare("replacement ZIP to replacement installer game files",
            {name: zip_after.get(ZIP_GAME + name) for name in matched}, matched)

    write_json(output / "commands.json", commands)
    write_json(output / "portable-files.json", {"baseline": zip_before, "replacement": zip_after})
    write_json(output / "payload-check.json", {
        "result": "PASS",
        "installer": pin(setup),
        "source_sha256": digest(source),
        "matched": len(matched),
        "matched_hashes": dict(sorted(matched.items())),
        "diff": {},
        "installer_only": installer_only,
        "baseline_game_files": len(game_files),
        "baseline_installed_files": len(game_files) + 1,
        "runtime_hashes": RUNTIME,
        "installed_file_count": len(installed),
        "installed_hashes": dict(sorted(installed.items())),
    })
    return zip_output, setup


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("task", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    for package in repack(args.task.resolve(), args.output.resolve()):
        print(json.dumps(pin(package)))
