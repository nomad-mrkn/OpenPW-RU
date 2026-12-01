"""Replay the OPW-15 skirmish lobby locale check against the pinned engine and portable.

Stages the pinned engine source (mod.config ENGINE_ARCHIVE_SHA256), applies the pinned
MP3Sharp and Eluant dependency patches plus tools/patches/openra-skirmish-lobby-locale.patch,
builds the patched OpenRA.Game and OpenRA.Mods.Common, builds the LocaleSmoke harness
against them, and resolves the skirmish lobby values through the production
PwFileSystemLoader with the locale unset, English and Russian. The OPW-2 fork smoke and the
extended engine coverage check run afterwards as regressions: the Russian catalog parity,
the inventory membership and the English fallbacks must all still hold.
"""

import argparse
import csv
import hashlib
import json
import os
import shutil
import subprocess
import sys
from pathlib import Path
from zipfile import ZipFile

TOOLS = Path(__file__).resolve().parent
ROOT = TOOLS.parents[1]
ENGINE_BASE = "a539bcd57def6eab4319c2a34c46635d46a57fd3"
ENGINE_VERSION = ENGINE_BASE + "-opw7.1-opw6.697"
ENGINE_ARCHIVE_SHA256 = (
    "10bd832f730fa0ba0f762bc224356cf992c76d5e6d67402568b01fa79ab390b3"
)
PORTABLE_SHA256 = "7e3c9b4329da53b1b0bd3d626dfac938a98e84158bd2a55209ae03c7a919acd3"
SDK_SHA256 = "b74c001a6f6f5c979f88eda19a8f782346ee17ecea6add3647ad05f5c6e2b8bd"
GEOIP_SHA256 = "0f3ee961ad4211ada01294d829598ce71d4bcc75f90d43d6f05606ad18582326"
SKIRMISH_PATCH = "tools/patches/openra-skirmish-lobby-locale.patch"
DEPENDENCY_PATCHES = (
    ("packaging/mp3sharp/openra-1.0.5-opw7.1.patch", []),
    ("packaging/eluant/openra-1.0.23-opw6.697.patch", ["--unidiff-zero"]),
)
RECEIPT = "OPW15_RU_SKIRMISH_LOBBY PASS"
# The lane freezes these paths: converted map metadata, the missions and the locale manifest
# keep their stable identities, and the packaging wiring stays with the coordinator.
FROZEN_PATHS = (
    "OpenRA.Mods.Pw/AssetInstaller/Maps.cs",
    "OpenRA.Mods.Pw/AssetInstaller/Campaign.cs",
    "mods/pw/missions",
    "mods/pw-content",
    "packaging/windows",
    "mods/pw/mod.locale.yaml",
)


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


def read_ids(tsv):
    with tsv.open(encoding="utf-8", newline="") as stream:
        rows = list(csv.DictReader(stream, delimiter="\t"))
    ids = [row["id"] for row in rows]
    if not ids or ids != sorted(set(ids)):
        raise ValueError(f"Expected nonempty, sorted, unique IDs in {tsv}")
    return ids


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--engine-zip", type=Path, required=True)
    parser.add_argument("--portable", type=Path, required=True)
    parser.add_argument("--sdk", type=Path, required=True)
    parser.add_argument("--feed", type=Path, required=True)
    parser.add_argument("--geoip", type=Path, required=True)
    parser.add_argument("--run-dir", type=Path, default=None)
    args = parser.parse_args()

    stage = args.run_dir or ROOT / ".runtime/opw15-skirmish-locale-763/check"
    if stage.exists():
        shutil.rmtree(stage)
    (stage / "env").mkdir(parents=True)
    engine, harness, support = stage / "engine", stage / "harness", stage / "support"
    harness.mkdir()
    commands = [[sys.executable, "-B", *sys.argv]]

    inputs = {
        "engineArchive": {
            "path": str(args.engine_zip.resolve()),
            "sha256": check_digest(args.engine_zip, ENGINE_ARCHIVE_SHA256),
        },
        "portable": {
            "path": str(args.portable.resolve()),
            "sha256": check_digest(args.portable, PORTABLE_SHA256),
        },
        "sdk": {
            "path": str(args.sdk.resolve()),
            "sha256": check_digest(args.sdk / "dotnet.exe", SDK_SHA256),
        },
        "geoip": {
            "path": str(args.geoip.resolve()),
            "sha256": check_digest(args.geoip, GEOIP_SHA256),
        },
        "engineVersion": ENGINE_VERSION,
        "sourceRevision": subprocess.check_output(
            ["git", "rev-parse", "HEAD"], cwd=ROOT, timeout=30, text=True
        ).strip(),
        "skirmishPatch": {
            "path": SKIRMISH_PATCH,
            "sha256": file_digest(ROOT / SKIRMISH_PATCH),
        },
    }

    def invoke(label, *command, cwd=ROOT, timeout=900):
        cmd = [str(c) for c in command]
        commands.append(cmd)
        output = stage / f"{label}.log"
        with output.open("wb") as stream:
            result = subprocess.run(
                cmd,
                cwd=cwd,
                env=env,
                stdout=stream,
                stderr=subprocess.STDOUT,
                timeout=timeout,
                check=False,
            )
        text = output.read_text(encoding="utf-8", errors="replace")
        if result.returncode:
            raise RuntimeError(f"{label} exited {result.returncode}\n{text[-2000:]}")
        return text

    env = os.environ.copy()
    for key in (
        "DOTNET_CLI_HOME",
        "NUGET_PACKAGES",
        "NUGET_HTTP_CACHE_PATH",
        "NUGET_SCRATCH",
        "APPDATA",
        "LOCALAPPDATA",
        "TEMP",
        "TMP",
    ):
        path = stage / "env" / key
        path.mkdir()
        env[key] = str(path)
    sdk = str(args.sdk.resolve())
    env.update(
        PATH=f"{sdk};{env['PATH']}",
        DOTNET_ROOT=sdk,
        DOTNET_NOLOGO="1",
        DOTNET_CLI_TELEMETRY_OPTOUT="1",
        DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1",
        MSBUILDDISABLENODEREUSE="1",
        NuGetAudit="false",
        RestoreSources=str(args.feed.resolve()),
    )

    print(f"Staging the pinned engine into {engine}", flush=True)
    with ZipFile(args.engine_zip) as archive:
        archive.extractall(stage)
    (stage / f"OpenRA-{ENGINE_BASE}").rename(engine)
    shutil.copyfile(args.geoip, engine / args.geoip.name)

    # git apply resolves --directory relative to its repository, so stage the engine under a
    # repo-relative path (the run dir lives under the ignored .runtime/ by default).
    staged = Path(os.path.relpath(engine, ROOT)).as_posix()
    for name, options in DEPENDENCY_PATCHES:
        invoke(
            "apply-" + name.split("/")[-1],
            "git",
            "apply",
            f"--directory={staged}",
            *options,
            name,
        )
    invoke(
        "apply-skirmish-locale", "git", "apply", f"--directory={staged}", SKIRMISH_PATCH
    )
    invoke(
        "reverse-check",
        "git",
        "apply",
        "--reverse",
        "--check",
        f"--directory={staged}",
        SKIRMISH_PATCH,
    )
    (engine / "VERSION").write_text(ENGINE_VERSION, encoding="ascii")

    print(
        invoke(
            "engine-build",
            args.sdk / "dotnet.exe",
            "build",
            engine / "OpenRA.Mods.Common/OpenRA.Mods.Common.csproj",
            "-c",
            "Release",
            "--nologo",
            "-maxcpucount:2",
            cwd=engine,
        ).strip(),
        flush=True,
    )
    binaries = engine / "bin"

    restore_config = stage / "NuGet.Config"
    restore_config.write_text(
        "<configuration><packageSources><clear /></packageSources></configuration>\n",
        encoding="utf-8",
    )
    print(
        invoke(
            "harness-build",
            args.sdk / "dotnet.exe",
            "build",
            TOOLS / "LocaleSmoke.csproj",
            f"-p:OpenRABin={binaries}",
            f"-p:RestoreConfigFile={restore_config}",
            "--disable-build-servers",
            "--nologo",
            "-o",
            harness,
        ).strip(),
        flush=True,
    )
    for path in binaries.iterdir():
        if path.name.endswith((".dll", ".deps.json")):
            shutil.copy2(path, harness)
    with ZipFile(args.portable) as archive:
        for name in ("OpenRA.Mods.Pw.dll", "OpenRA.Mods.Pw.deps.json"):
            (harness / name).write_bytes(archive.read(f"OpenPW/game/{name}"))
        inputs["modLoader"] = {
            "path": f"OpenPW/game/OpenRA.Mods.Pw.dll in {args.portable}",
            "sha256": hashlib.sha256(
                archive.read("OpenPW/game/OpenRA.Mods.Pw.dll")
            ).hexdigest(),
        }

    smoke = [args.sdk / "dotnet.exe", harness / "LocaleSmoke.dll"]
    output = invoke(
        "skirmish-lobby",
        *smoke,
        "--skirmish-lobby",
        ROOT / "mods",
        engine,
        support,
        cwd=stage,
    )
    if RECEIPT not in output.splitlines():
        raise RuntimeError(f"skirmish-lobby did not emit {RECEIPT}")
    print(output.strip(), flush=True)

    ids = stage / "ids"
    ids.mkdir()
    required = read_ids(TOOLS / "engine-inventory.tsv")
    fallback = read_ids(TOOLS / "engine-fallback.tsv")
    (ids / "required.txt").write_text(
        "".join(line + "\n" for line in required), encoding="utf-8"
    )
    (ids / "fallback.txt").write_text(
        "".join(line + "\n" for line in fallback), encoding="utf-8"
    )
    regression = invoke(
        "opw2-smoke",
        *smoke,
        ROOT / "mods",
        engine,
        stage / "support-opw2",
        ids / "required.txt",
        ids / "fallback.txt",
        stage / "coverage.json",
        cwd=stage,
    )
    if "OPW2_FORK_RU_UI_SMOKE PASS" not in regression.splitlines():
        raise RuntimeError("The OPW-2 fork smoke regression failed")
    coverage = json.loads((stage / "coverage.json").read_text(encoding="utf-8"))
    opw15 = {
        key: value
        for key, value in coverage["resolved"].items()
        if key.startswith(
            (
                "map-title-",
                "map-category-",
                "label-skirmish-game",
                "faction-random.",
                "bot-",
            )
        )
    }
    if len(opw15) != 25 or any(key in coverage["identicalToEnglish"] for key in opw15):
        raise RuntimeError(f"Unexpected OPW-15 coverage: {sorted(opw15)}")
    print(
        f"Regression OPW2_FORK_RU_UI_SMOKE PASS with {len(opw15)} OPW-15 patterns resolved",
        flush=True,
    )

    scope = subprocess.run(
        ["git", "diff", "--quiet", "HEAD", "--", *FROZEN_PATHS], cwd=ROOT, check=False
    )
    if scope.returncode:
        raise RuntimeError(
            f"The lane froze these paths but they changed: {FROZEN_PATHS}"
        )

    (stage / "commands.json").write_text(
        json.dumps(commands, indent=2) + "\n", encoding="utf-8"
    )
    (stage / "inputs.json").write_text(
        json.dumps(inputs, indent=2, sort_keys=True) + "\n", encoding="utf-8"
    )
    (stage / "result.txt").write_text(RECEIPT + "\n", encoding="utf-8")
    print(RECEIPT)


if __name__ == "__main__":
    main()
