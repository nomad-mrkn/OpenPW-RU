"""Run the OpenPW language selector against a pinned OpenRA archive and an offline NuGet feed."""

import argparse
import ctypes
import hashlib
import json
import os
import re
import shutil
import subprocess
import tempfile
import zipfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
MARKER = "OPW40_LANGUAGE_SELECTOR_FOCUSED PASS"
PATCHES = (
    ("packaging/mp3sharp/openra-1.0.5-opw7.1.patch", []),
    ("packaging/eluant/openra-1.0.23-opw6.697.patch", ["--unidiff-zero"]),
    ("tools/patches/openra-viewport-edge-scroll.patch", []),
    ("tools/patches/openra-skirmish-lobby-locale.patch", []),
    ("tools/patches/openra-settings-values-fluent.patch", []),
    ("tools/patches/openra-campaign-settings-ui.patch", []),
    ("tools/patches/openra-singleplayer-messages.patch", []),
    ("tools/patches/openra-ru-ui-polish.patch", []),
    ("tools/patches/openra-high-resolution-world-rendering.patch", ["--ignore-space-change"]),
    ("tools/patches/openra-sprite-texture-scale.patch", []),
    ("tools/patches/openra-language-settings.patch", []),
)


def main():
    if os.name == "nt":
        ctypes.windll.kernel32.SetErrorMode(3)
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("archive", "dotnet", "feed"):
        parser.add_argument(f"--{name}", type=lambda path: Path(path).resolve(strict=True), required=True)
    args = parser.parse_args()
    config = dict(re.findall(r'^([A-Z_0-9]+)="([^"]+)"$', (ROOT / "mod.config").read_text(), re.MULTILINE))
    with args.archive.open("rb") as stream:
        if hashlib.file_digest(stream, "sha256").hexdigest() != config["ENGINE_ARCHIVE_SHA256"]:
            parser.error("OpenRA archive digest differs from mod.config")

    lane = ROOT / ".runtime/opw40-locale-1374"
    lane.mkdir(parents=True, exist_ok=True)
    run_dir = Path(tempfile.mkdtemp(prefix="focused-", dir=lane))
    engine = run_dir / "engine"
    print(f"Replay logs: {run_dir}", flush=True)
    env = os.environ.copy()
    for key in ("APPDATA", "LOCALAPPDATA", "TEMP", "TMP", "DOTNET_CLI_HOME", "NUGET_PACKAGES",
                "NUGET_HTTP_CACHE_PATH", "NUGET_PLUGINS_CACHE_PATH", "NUGET_SCRATCH"):
        directory = run_dir / "env" / key
        directory.mkdir(parents=True)
        env[key] = str(directory)
    env.update(DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_GENERATE_ASPNET_CERTIFICATE="false",
               DOTNET_CLI_UI_LANGUAGE="en-US", MSBUILDDISABLENODEREUSE="1")
    steps = []

    def run(name, command, cwd=ROOT):
        command = list(map(str, command))
        log = run_dir / f"{name}.log"
        step = {"command": command, "cwd": str(cwd), "log": str(log), "exit_code": None}
        steps.append(step)
        try:
            with log.open("wb") as stream:
                result = subprocess.run(command, cwd=cwd, env=env, stdout=stream, stderr=subprocess.STDOUT,
                                        timeout=110, check=False)
            step["exit_code"] = result.returncode
            result.check_returncode()
        finally:
            (run_dir / "commands.json").write_text(json.dumps(steps, indent=2) + "\n", encoding="utf-8")
        return log.read_text(encoding="utf-8", errors="replace")

    with zipfile.ZipFile(args.archive) as archive:
        archive.extractall(run_dir)
    (run_dir / f"OpenRA-{config['ENGINE_BASE_VERSION']}").rename(engine)
    for patch, options in PATCHES:
        run(Path(patch).stem, ["git", "apply", "--whitespace=error", *options,
                               f"--directory={engine.relative_to(ROOT).as_posix()}", patch])
    (engine / "VERSION").write_text(config["ENGINE_VERSION"], encoding="ascii")
    shutil.copytree(ROOT / "OpenRA.Mods.Pw", run_dir / "OpenRA.Mods.Pw", ignore=shutil.ignore_patterns("bin", "obj"))
    fixture = run_dir / "mods/pw/maps/economy-test/testlib.lua"
    fixture.parent.mkdir(parents=True)
    shutil.copy2(ROOT / fixture.relative_to(run_dir), fixture)
    project = run_dir / HERE.name
    project.mkdir()
    for name in ("LanguageSelector.csproj", "Program.cs"):
        shutil.copy2(HERE / name, project / name)
    run("build", [args.dotnet, "build", project / "LanguageSelector.csproj", "-c", "Release", "-m:2", "--nologo",
                  "-p:NuGetAudit=false", "-p:UseSharedCompilation=false", "-p:RuntimeIdentifiers=",
                  "-p:LauncherName=OpenRA.WindowsLauncher", f"-p:EngineRootPath={engine.as_posix()}",
                  f"-p:OpenPwRoot={run_dir.as_posix()}", "--source", args.feed], cwd=run_dir)
    output = run("language-selector", [args.dotnet, engine / "bin/LanguageSelector.dll", engine,
                  ROOT / "mods", run_dir / "support folder"], cwd=run_dir)
    if output.splitlines()[-1:] != [MARKER]:
        raise RuntimeError("Language selector did not reach its final assertion")
    print(output, end="")


if __name__ == "__main__":
    main()
