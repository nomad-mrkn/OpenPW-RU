"""Replay the OPW-16 first-run localization check against the pinned engine and the working tree.

Stages the pinned engine archive plus the repo patches, builds the patched engine and mod
assemblies offline, then runs the FirstRunSettingsSmoke harness over the production loaders:
the Russian first-run conversion dialog with OPENPW_UI_LOCALE unset through the launcher
chain (launcher test), the None/Joystick/Modern settings values, and the explicit English
control. Prints OPW16_RU_FIRST_RUN_SETTINGS PASS on success.
"""

import argparse
import hashlib
import json
import os
import shutil
import subprocess
import sys
import tempfile
from datetime import datetime, timezone
from pathlib import Path
from zipfile import ZipFile

TOOLS = Path(__file__).resolve().parent
ROOT = TOOLS.parents[1]
ENGINE_ARCHIVE = Path(
    "D:/PW/primitive-wars-goal/.runtime/coordinator/tick700-20261129/openra-source.zip"
)
ENGINE_ARCHIVE_SHA256 = (
    "10bd832f730fa0ba0f762bc224356cf992c76d5e6d67402568b01fa79ab390b3"
)
ENGINE_VERSION = "a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697"
ENGINE_PATCHES = [
    ("packaging/mp3sharp/openra-1.0.5-opw7.1.patch", []),
    ("packaging/eluant/openra-1.0.23-opw6.697.patch", ["--unidiff-zero"]),
    ("tools/patches/openra-settings-values-fluent.patch", []),
]
SDK = Path(
    "D:/PW/primitive-wars-worktrees/codex-opw6-p12-slots000-005-564/.runtime/inputs/sdk"
)
SDK_DOTNET_SHA256 = "b74c001a6f6f5c979f88eda19a8f782346ee17ecea6add3647ad05f5c6e2b8bd"
FEED = Path("D:/PW/openpw-pilot-build/.runtime/nuget/feed")
PROJECTS = [
    "engine/OpenRA.Mods.Common/OpenRA.Mods.Common.csproj",
    "OpenRA.Mods.Pw/OpenRA.Mods.Pw.csproj",
]
# Untracked delivery files this check stages in addition to the tracked tree.
NEW_FILES = [
    "tools/patches/openra-settings-values-fluent.patch",
    "mods/pw/fluent/en/settings.ftl",
    "mods/pw/fluent/ru/settings.ftl",
    "mods/pw-content/fluent/ru/content.ftl",
]


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def git(*args):
    return (
        subprocess.check_output(["git", *args], cwd=ROOT, timeout=60).decode().strip()
    )


def env_for(stage):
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
        path.mkdir(parents=True, exist_ok=True)
        env[key] = str(path)

    env.update(
        PATH=f"{SDK};{os.environ['PATH']}",
        DOTNET_ROOT=str(SDK),
        DOTNET_NOLOGO="1",
        DOTNET_CLI_TELEMETRY_OPTOUT="1",
        DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1",
        MSBUILDDISABLENODEREUSE="1",
        NuGetAudit="false",
        RestoreSources=str(stage / "s/.runtime/nuget/feed"),
    )
    return env


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--runtime",
        type=Path,
        default=ROOT / ".runtime/opw16-first-run-settings-763/check",
    )
    parser.add_argument(
        "--reuse",
        action="store_true",
        help="reuse an existing staged tree instead of re-staging",
    )
    args = parser.parse_args()

    if digest(ENGINE_ARCHIVE) != ENGINE_ARCHIVE_SHA256:
        raise SystemExit("engine archive digest mismatch")
    if digest(SDK / "dotnet.exe") != SDK_DOTNET_SHA256:
        raise SystemExit("SDK dotnet.exe digest mismatch")
    if f'ENGINE_VERSION="{ENGINE_VERSION}"' not in git("show", "HEAD:mod.config"):
        raise SystemExit("HEAD mod.config pins a different engine version")

    args.runtime.mkdir(parents=True, exist_ok=True)
    run = Path(tempfile.mkdtemp(prefix="opw16-", dir=args.runtime))
    print(f"Evidence directory {run}", flush=True)
    stage = run / "stage"
    source = stage / "s"
    commands = []
    inputs = {
        "head": git("rev-parse", "HEAD"),
        "branch": git("branch", "--show-current"),
        "dirty": git("status", "--porcelain"),
        "engineVersion": ENGINE_VERSION,
        "engineArchive": {"path": str(ENGINE_ARCHIVE), "sha256": ENGINE_ARCHIVE_SHA256},
        "sdk": {"path": str(SDK), "dotnetSha256": SDK_DOTNET_SHA256},
        "feed": str(FEED),
        "worktreeFiles": {},
        "commands": commands,
    }

    if not (args.reuse and (source / "engine/bin/OpenRA.Mods.Pw.dll").exists()):
        source.mkdir(parents=True)
        tracked = git("ls-files", "--cached").splitlines()
        for name in tracked + NEW_FILES:
            path = ROOT / name
            if not path.is_file():
                raise SystemExit(f"missing worktree file {name}")
            target = source / name
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(path, target)
            if name in NEW_FILES or name.startswith(
                ("OpenRA.Mods.Pw/", "mods/pw/", "mods/pw-content/")
            ):
                inputs["worktreeFiles"][name] = digest(target)

        with ZipFile(ENGINE_ARCHIVE) as archive:
            archive.extractall(source)
        (source / f"OpenRA-{ENGINE_VERSION.split('-')[0]}").rename(source / "engine")
        (source / "engine/VERSION").write_text(ENGINE_VERSION, encoding="ascii")

        feed = source / ".runtime/nuget/feed"
        feed.mkdir(parents=True)
        for package in sorted(FEED.glob("*.nupkg")):
            shutil.copyfile(package, feed / package.name)

        for name, extra in ENGINE_PATCHES:
            argv = ["git", "apply", "--directory=engine", *extra, name]
            # GIT_WORK_TREE must point at the staged tree: without it git resolves the
            # patch against the enclosing worktree and silently skips every path
            # outside the current directory.
            env = {
                **os.environ,
                "GIT_DIR": str(ROOT / ".git"),
                "GIT_WORK_TREE": str(source),
            }
            result = subprocess.run(
                argv,
                cwd=source,
                env=env,
                capture_output=True,
                text=True,
                timeout=60,
                check=False,
            )
            if result.returncode != 0:
                raise SystemExit(f"patch {name} failed: {result.stderr}")
            commands.append(
                {"argv": argv, "cwd": str(source), "exit": result.returncode}
            )
    else:
        print("Reusing staged tree", flush=True)

    dotnet = str(SDK / "dotnet.exe")
    env = env_for(stage)
    version = subprocess.check_output(
        [dotnet, "--version"], env=env, cwd=source, timeout=120, text=True
    ).strip()
    if version != "10.0.100":
        raise SystemExit(f"unexpected SDK version {version}")

    def invoke(label, *command, cwd=source, timeout=1500):
        argv = [str(a) for a in command]
        log = run / f"{label}.log"
        with log.open("wb") as stream:
            result = subprocess.run(
                argv,
                cwd=cwd,
                env=env,
                timeout=timeout,
                stdout=stream,
                stderr=subprocess.STDOUT,
                check=False,
            )
        commands.append(
            {
                "argv": argv,
                "cwd": str(cwd),
                "exit": result.returncode,
                "log": str(log),
                "logSha256": digest(log),
            }
        )
        text = log.read_text(encoding="utf-8", errors="replace")
        if result.returncode != 0:
            sys.stdout.write(text[-4000:])
            raise SystemExit(f"{label} exited {result.returncode}")
        return text

    for project in PROJECTS:
        invoke(
            Path(project).stem + "-build",
            dotnet,
            "build",
            project,
            "-c",
            "Release",
            "--nologo",
            "-p:TargetPlatform=win-x64",
            "-m:2",
        )

    harness = run / "harness"
    harness.mkdir()
    for path in TOOLS.iterdir():
        if path.suffix in {".cs", ".csproj"}:
            shutil.copy2(path, harness)
    restore_config = harness / "NuGet.Config"
    restore_config.write_text(
        "<configuration><packageSources><clear /></packageSources></configuration>\n",
        "utf-8",
    )
    binaries = harness / "bin"
    invoke(
        "harness-build",
        dotnet,
        "build",
        harness / "FirstRunSettingsSmoke.csproj",
        f"-p:OpenRABin={source / 'engine/bin'}",
        f"-p:RestoreConfigFile={restore_config}",
        "--nologo",
        "-o",
        binaries,
    )
    for path in (source / "engine/bin").iterdir():
        if path.name.endswith((".dll", ".deps.json")):
            shutil.copy2(path, binaries)
    inputs["smokeAssembly"] = digest(binaries / "FirstRunSettingsSmoke.dll")
    inputs["checkFiles"] = {
        path.name: digest(path)
        for path in sorted(TOOLS.iterdir())
        if path.suffix in {".cs", ".csproj", ".py"}
    }

    support = run / "support"
    output = invoke(
        "harness",
        dotnet,
        binaries / "FirstRunSettingsSmoke.dll",
        source / "mods",
        source / "engine",
        support,
        source / "engine",
        timeout=300,
    )

    marker = "OPW16_RU_FIRST_RUN_SETTINGS PASS"
    if marker not in output.splitlines():
        raise SystemExit(f"harness did not emit {marker}")

    receipt = {
        "check": marker,
        "utc": datetime.now(timezone.utc).isoformat(),
        "run": str(run),
        "inputs": inputs,
    }
    (run / "receipt.json").write_text(
        json.dumps(receipt, indent=2) + "\n", encoding="utf-8"
    )
    (run / "result.txt").write_text(marker + "\n", encoding="utf-8")
    print(marker)


if __name__ == "__main__":
    main()
