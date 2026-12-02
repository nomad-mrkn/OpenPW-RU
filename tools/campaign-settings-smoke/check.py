"""Replay Russian campaign and settings controls with the OpenRA Null platform."""

import argparse
import ctypes
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import zipfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
LANE = ROOT / ".runtime" / "opw21-ui-808"
PATCHES = (
    "packaging/mp3sharp/openra-1.0.5-opw7.1.patch",
    "packaging/eluant/openra-1.0.23-opw6.697.patch",
    "tools/patches/openra-viewport-edge-scroll.patch",
    "tools/patches/openra-skirmish-lobby-locale.patch",
    "tools/patches/openra-settings-values-fluent.patch",
    "tools/patches/openra-campaign-settings-ui.patch",
)
MARKER = "OPW21_STAGE3A_UI_REGRESSIONS PASS"


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def replay(args, receipt):
    config = dict(re.findall(r'^([A-Z_0-9]+)="([^"]+)"$', (ROOT / "mod.config").read_text(), re.MULTILINE))
    archive_hash = digest(args.archive)
    if archive_hash != config["ENGINE_ARCHIVE_SHA256"]:
        raise ValueError(f"OpenRA archive SHA-256 mismatch: {archive_hash}")
    receipt.update(
        engine_base=config["ENGINE_BASE_VERSION"],
        engine_effective=config["ENGINE_VERSION"],
        archive_sha256=archive_hash,
        sdk_sha256=digest(args.dotnet),
        patch_sha256={patch: digest(ROOT / patch) for patch in PATCHES},
    )
    env = os.environ.copy()
    for name in ("APPDATA", "LOCALAPPDATA", "TEMP", "TMP", "DOTNET_CLI_HOME", "NUGET_PACKAGES"):
        directory = LANE / name.lower()
        directory.mkdir(exist_ok=True)
        env[name] = str(directory)
    env.update(
        DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_GENERATE_ASPNET_CERTIFICATE="false",
        DOTNET_CLI_UI_LANGUAGE="en-US", MSBUILDDISABLENODEREUSE="1",
    )
    env.pop("OPENPW_UI_LOCALE", None)
    stage_id = hashlib.sha256(json.dumps(receipt["patch_sha256"], sort_keys=True).encode()).hexdigest()[:12]
    stage = LANE / f"replay-{stage_id}"
    stage.mkdir(exist_ok=True)
    engine = stage / f"OpenRA-{config['ENGINE_BASE_VERSION']}"

    def run(name, command, *, cwd=ROOT, timeout=110):
        logfile = LANE / f"{name}.log"
        command = list(map(str, command))
        step = {"command": command, "cwd": str(cwd), "log": str(logfile)}
        receipt["steps"][name] = step
        with logfile.open("wb") as stream:
            result = subprocess.run(
                command, cwd=cwd, env=env, stdout=stream, stderr=subprocess.STDOUT,
                timeout=timeout, check=False,
            )
        step["exit_code"] = result.returncode
        output = logfile.read_text(encoding="utf-8", errors="replace")
        if result.returncode:
            raise RuntimeError(f"{name} exited {result.returncode}. See {logfile}\n{output[-5000:]}")
        return output.strip()

    receipt["base"] = run("base", ["git.exe", "rev-parse", "HEAD"])
    receipt["branch"] = run("branch", ["git.exe", "branch", "--show-current"])
    if not (stage / "patches-applied").exists():
        with zipfile.ZipFile(args.archive) as source:
            source.extractall(stage)
        for index, patch in enumerate(PATCHES):
            extra = ["--unidiff-zero"] if "eluant" in patch else []
            run(f"patch-{index}", [
                "git.exe", "apply", *extra, f"--directory={engine.relative_to(ROOT).as_posix()}", ROOT / patch,
            ])
        (engine / "VERSION").write_text(config["ENGINE_VERSION"], encoding="ascii")
        (stage / "patches-applied").touch()
    mod_source = stage / "OpenRA.Mods.Pw"
    shutil.copytree(ROOT / "OpenRA.Mods.Pw", mod_source, dirs_exist_ok=True, ignore=shutil.ignore_patterns("bin", "obj"))
    fixture = stage / "mods/pw/maps/economy-test"
    fixture.mkdir(parents=True, exist_ok=True)
    shutil.copy2(ROOT / "mods/pw/maps/economy-test/testlib.lua", fixture)
    project = stage / HERE.name
    project.mkdir(exist_ok=True)
    for name in ("CampaignSettingsSmoke.csproj", "Program.cs"):
        shutil.copy2(HERE / name, project)
    build = [
        args.dotnet, "build", project / "CampaignSettingsSmoke.csproj", "-c", "Release", "-m:4",
        "--nologo", "-p:NuGetAudit=false", "-p:UseSharedCompilation=false", f"-p:EngineRootPath={engine.as_posix()}",
        "-p:RuntimeIdentifiers=", "-p:LauncherName=OpenRA.WindowsLauncher",
        "--source", args.feed,
    ]
    run("build", build, cwd=stage)
    support = LANE / "Support"
    content = support / "Content/pw"
    shutil.copytree(args.content, content, dirs_exist_ok=True, copy_function=shutil.copyfile)
    receipt["content_sha256"] = {
        path: digest(content / path)
        for path in ("install-manifest.txt", "missions/pw.yaml", "maps/primitive-01/map.yaml")
    }
    replay_dir = Path(tempfile.mkdtemp(prefix="session-", dir=LANE))
    output = run("ui-replay", [
        args.dotnet, engine / "bin/CampaignSettingsSmoke.dll", engine, ROOT / "mods", support, replay_dir,
    ], cwd=stage)
    print(output)
    if output.splitlines()[-1:] != ["Campaign settings harness complete"]:
        raise RuntimeError("The headless replay did not reach its final assertion")
    receipt["replay_stdout_sha256"] = digest(LANE / "ui-replay.log")
    receipt["settings_sha256"] = digest(support / "settings.yaml")


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    if os.name == "nt":
        ctypes.windll.kernel32.SetErrorMode(3)
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("archive", "dotnet", "feed", "content"):
        parser.add_argument(f"--{name}", type=Path, required=True)
    args = parser.parse_args()
    for name, value in vars(args).items():
        setattr(args, name, value.resolve(strict=True))
    LANE.mkdir(parents=True, exist_ok=True)
    receipt = {"command": [sys.executable, *sys.argv], "steps": {}}
    try:
        replay(args, receipt)
        receipt["result"] = MARKER
    except (OSError, RuntimeError, ValueError, KeyError, subprocess.SubprocessError, zipfile.BadZipFile) as error:
        receipt["result"] = f"{type(error).__name__}: {error}"
        print(receipt["result"], file=sys.stderr)
        return 1
    finally:
        (LANE / "result.json").write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
    print(MARKER)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
