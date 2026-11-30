"""Replay the OPW-10a locale checks against the authenticated Windows pilot."""

import argparse
import csv
import hashlib
import json
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path
from zipfile import ZipFile

TOOLS = Path(__file__).resolve().parent
ROOT = TOOLS.parents[1]
FORK = "cb5be481bcc3870b52811d89114d5e053eedd47e"
ENGINE = "a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697"
PORTABLE = "89315241f31b439bd0caddb3e4efdf72a15b08651fc802b0cc71454ee1f8868f"
RU_README = "1e4db3f0441d7a725aa08388ae7da2e2cce2d57d6748b6b4f814ea433c87d851"
OVERLAY = "mods/pw/fluent/ru/ui.ftl"
LOCALE = "mods/pw/mod.locale.yaml"
PDB_NAMES = {"OpenRA.Game.pdb", "OpenRA.Mods.Common.pdb", "OpenRA.Mods.Pw.pdb"}


def digest(data):
    return hashlib.sha256(data).hexdigest()


def file_digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def check_digest(path, expected):
    actual = file_digest(path)
    if actual != expected:
        raise ValueError(
            f"SHA256 mismatch for {path}: expected {expected}, got {actual}"
        )
    return actual


def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT, timeout=15)


def pinned_fork_file(path):
    return git("show", f"{FORK}:{path}").replace(b"\r\n", b"\n")


def read_pin(path):
    with path.open(encoding="utf-8", newline="") as stream:
        rows = list(csv.DictReader(stream, delimiter="\t"))
    ids = [row["id"] for row in rows]
    if not ids or ids != sorted(set(ids)):
        raise ValueError(f"Expected nonempty, sorted, unique IDs in {path}")
    return rows


def stage_engine(archive, engine):
    check_digest(archive, PORTABLE)
    staged = {}
    with ZipFile(archive) as package:
        for entry in package.infolist():
            name = entry.filename.removeprefix("OpenPW/game/")
            if name == entry.filename or entry.is_dir():
                continue
            if not (
                name.startswith(("mods/common/", "mods/common-content/"))
                or name == "VERSION"
                or name in PDB_NAMES
                or ("/" not in name and name.endswith((".dll", ".deps.json")))
            ):
                continue
            path = engine / name
            path.parent.mkdir(parents=True, exist_ok=True)
            data = package.read(entry)
            path.write_bytes(data)
            staged[name] = digest(data)
    if (engine / "VERSION").read_text(encoding="utf-8").strip() != ENGINE:
        raise ValueError("Engine VERSION differs from the task pin")
    return staged


def authenticate_fork(refs):
    git("merge-base", "--is-ancestor", FORK, "HEAD")
    overlay = (ROOT / OVERLAY).read_bytes().replace(b"\r\n", b"\n")
    original = pinned_fork_file(OVERLAY)
    if not overlay.startswith(original):
        raise ValueError("Original OPW-2 overlay changed")
    locale = pinned_fork_file(LOCALE).replace(
        b"\tpw-ui|ui.ftl", b"\tcommon|fluent/ingame-debug.ftl\n\tpw-ui|ui.ftl"
    )
    if (ROOT / LOCALE).read_bytes().replace(b"\r\n", b"\n") != locale:
        raise ValueError("Locale manifest differs from the pinned overlay order")

    # Authenticate all manifest fragments and fork assets read by either smoke.
    paths = {ref.removeprefix("fork/") for ref in refs if ref.startswith("fork/")}
    paths.update(
        git("ls-tree", "-r", "--name-only", FORK, "mods/pw", "mods/pw-content")
        .decode()
        .splitlines()
    )
    files = {OVERLAY: file_digest(ROOT / OVERLAY), LOCALE: file_digest(ROOT / LOCALE)}
    for path in sorted(paths - files.keys()):
        if Path(path).suffix not in {".cs", ".yaml", ".ftl"}:
            continue
        actual = (ROOT / path).read_bytes()
        if actual.replace(b"\r\n", b"\n") != pinned_fork_file(path):
            raise ValueError(f"Fork input differs from {FORK}: {path}")
        files[path] = digest(actual)
    return files


def authenticate_sources(refs, source, checksums, engine_files):
    pdb = {}
    for line in checksums.splitlines():
        path, checksum = line.split("\t")
        for prefix in ("OpenRA.Game/", "OpenRA.Mods.Common/", "OpenRA.Mods.Pw/"):
            if f"/{prefix}" in path:
                pdb[path[path.index(f"/{prefix}") + 1 :]] = checksum
                break
    verified = {}
    for ref in sorted(refs):
        if ref.startswith("engine/"):
            path = ref.removeprefix("engine/")
            expected = pdb[path] if path.endswith(".cs") else engine_files[path]
            verified[ref] = check_digest(source / path, expected)
        elif ref.startswith("fork/OpenRA.Mods.Pw/"):
            path = ref.removeprefix("fork/")
            verified[ref] = check_digest(ROOT / path, pdb[path])
    return verified


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--portable", type=Path, required=True)
    parser.add_argument("--engine-source", type=Path, required=True)
    parser.add_argument("--ru-readme", type=Path, required=True)
    parser.add_argument("--dotnet", type=Path, required=True)
    args = parser.parse_args()

    runtime = ROOT / ".runtime/opw10a-ru-engine-fluent-714"
    runtime.mkdir(parents=True, exist_ok=True)
    run = Path(tempfile.mkdtemp(prefix="check-", dir=runtime))
    print(f"Evidence directory {run}", flush=True)
    engine, harness, fixture = (
        run / name for name in ("engine", "harness", "pw-content")
    )
    harness.mkdir()
    env = {
        **os.environ,
        "DOTNET_CLI_HOME": str(run),
        "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
        "DOTNET_NOLOGO": "1",
        "DOTNET_CLI_UI_LANGUAGE": "en",
        "DOTNET_ADD_GLOBAL_TOOLS_TO_PATH": "0",
        "DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE": "true",
        "DOTNET_SKIP_FIRST_TIME_EXPERIENCE": "1",
        "TEMP": str(run),
        "TMP": str(run),
    }
    commands = [[sys.executable, "-B", *sys.argv]]

    def invoke(label, *command):
        cmd = [str(args.dotnet.resolve()), *map(str, command)]
        commands.append(cmd)
        (run / "commands.json").write_text(
            json.dumps(commands, indent=2) + "\n", "utf-8"
        )
        output = run / f"{label}.log"
        with output.open("wb") as stream:
            result = subprocess.run(
                cmd,
                cwd=ROOT,
                env=env,
                stdout=stream,
                stderr=subprocess.STDOUT,
                timeout=100,
                check=False,
            )
        text = output.read_text(encoding="utf-8", errors="replace")
        if result.returncode:
            raise RuntimeError(f"{label} exited {result.returncode}\n{text}")
        return text

    inventory = TOOLS / "engine-inventory.tsv"
    fallback = TOOLS / "engine-fallback.tsv"
    required, uncovered = read_pin(inventory), read_pin(fallback)
    refs = {row["definition"] for row in required + uncovered}
    refs.update(ref for row in required for ref in row["uses"].split(";"))
    refs.update(
        {
            "engine/OpenRA.Mods.Common/Traits/World/CrateSpawner.cs",
            "engine/OpenRA.Mods.Common/Traits/World/MapBuildRadius.cs",
            "engine/OpenRA.Mods.Common/Traits/World/TimeLimitManager.cs",
            "engine/OpenRA.Mods.Common/Widgets/Logic/Settings/DisplaySettingsLogic.cs",
            "engine/OpenRA.Mods.Common/Widgets/Logic/Settings/InputSettingsLogic.cs",
            "engine/mods/common/chrome/mainmenu.yaml",
            "fork/OpenRA.Mods.Pw/PwFileSystemLoader.cs",
        }
    )
    fork_files = authenticate_fork(refs)
    engine_files = stage_engine(args.portable, engine)
    ru_readme = check_digest(args.ru_readme, RU_README)
    input_hashes = {
        "fork": FORK,
        "engineVersion": ENGINE,
        "portable": {"path": str(args.portable.resolve()), "sha256": PORTABLE},
        "engineFiles": engine_files,
        "engineSourceRoot": str(args.engine_source.resolve()),
        "forkFiles": fork_files,
        "originalRussianReadme": {
            "path": str(args.ru_readme.resolve()),
            "sha256": ru_readme,
        },
        "dotnet": {
            "path": str(args.dotnet.resolve()),
            "sha256": file_digest(args.dotnet),
        },
        "sdkVersion": invoke("sdk", "--version").strip(),
        "checkFiles": {},
    }
    for path in sorted(TOOLS.iterdir()):
        if path.suffix in {".cs", ".csproj", ".py", ".tsv"}:
            input_hashes["checkFiles"][path.name] = file_digest(path)
        if path.suffix in {".cs", ".csproj"}:
            shutil.copy2(path, harness)
    restore_config = run / "NuGet.Config"
    restore_config.write_text(
        "<configuration><packageSources><clear /></packageSources></configuration>\n",
        "utf-8",
    )
    binaries = harness / "bin"
    print(
        invoke(
            "build",
            "build",
            harness / "LocaleSmoke.csproj",
            f"-p:OpenRABin={engine}",
            f"-p:RestoreConfigFile={restore_config}",
            "--disable-build-servers",
            "-o",
            binaries,
        ).strip(),
        flush=True,
    )
    for path in engine.iterdir():
        if path.name.endswith((".dll", ".deps.json")):
            shutil.copy2(path, binaries)
    smoke = binaries / "LocaleSmoke.dll"
    checksums = invoke("pdb-source-checksums", smoke, "--source-checksums", engine)
    input_hashes["smokeAssembly"] = file_digest(smoke)
    input_hashes["sourceFiles"] = authenticate_sources(
        refs, args.engine_source, checksums, engine_files
    )
    (run / "inputs.json").write_text(
        json.dumps(input_hashes, indent=2, sort_keys=True) + "\n", "utf-8"
    )

    def ids(filename, rows):
        path = run / filename
        path.write_text("".join(f"{row['id']}\n" for row in rows), encoding="utf-8")
        return path

    shutil.copytree(ROOT / "mods/pw-content", fixture)
    for label, marker, command in (
        (
            "opw2-content",
            "OPW-2 LOCALIZATION SMOKE PASS",
            ("--content-fallback", fixture, engine),
        ),
        (
            "opw2-fork-and-engine",
            "OPW2_FORK_RU_UI_SMOKE PASS",
            (
                ROOT / "mods",
                engine,
                run / "support",
                ids("required.txt", required),
                ids("fallback.txt", uncovered),
                run / "coverage.json",
            ),
        ),
    ):
        output = invoke(label, smoke, *command)
        if marker not in output.splitlines():
            raise RuntimeError(f"{label} did not emit {marker}")
        print(output.strip(), flush=True)

    receipt = "OPW10_RU_ENGINE_FLUENT PASS"
    (run / "result.txt").write_text(receipt + "\n", encoding="utf-8")
    print(receipt)


if __name__ == "__main__":
    main()
