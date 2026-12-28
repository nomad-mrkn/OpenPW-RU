"""Build and run the construction orders probe against the pinned OpenRA engine."""

import ctypes
import hashlib
import json
import os
import shutil
import subprocess
import zipfile
from ctypes import wintypes
from datetime import UTC, datetime
from pathlib import Path

import pytest

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
MARKER = "OPW41_CONSTRUCTION_ORDERS_FOCUSED PASS"
PANEL_MARKER = "OPW41_CONSTRUCTION_PANEL_CANCEL PASS"
RALLY_MARKER = "OPW45AO_RALLY PASS"
PAIR_MARKER = "RALLY_TWO_PRODUCERS PASS"
ENGINE = "a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697"
PINS = {
    "OpenRA.Game.dll": "45355d7045a16e94c7ac0d21cd6f620e01af2a5bdffd13b60aee6e621daa52b7",
    "OpenRA.Mods.Common.dll": "057d6940cae51711f8273edad9c088b0b76cacb36e4804d94f459aeedaadc2ce",
    "OpenRA.Platforms.Null.dll": "25985f5c5461ca5e0daed206dd56e0319323e5b98b33ef6334365031849d8298",
    "CompileMod.csproj": "d3073ac57428db3cf051865953439b0d4ad67012b168b7dbbff9fc85f3307ef6",
    "dotnet.exe": "b74c001a6f6f5c979f88eda19a8f782346ee17ecea6add3647ad05f5c6e2b8bd",
    "openra-base.zip": "10bd832f730fa0ba0f762bc224356cf992c76d5e6d67402568b01fa79ab390b3",
}


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def test_construction_orders():
    if "OPW41_ENGINE" not in os.environ:
        pytest.skip("Set OPW41_ENGINE, OPW41_ENGINE_ARCHIVE, OPW41_DOTNET, OPW41_COMPILE_RECIPE and OPW41_OUTPUT")
    engine = Path(os.environ["OPW41_ENGINE"]).resolve(strict=True)
    dotnet = Path(os.environ["OPW41_DOTNET"]).resolve(strict=True)
    recipe = Path(os.environ["OPW41_COMPILE_RECIPE"]).resolve(strict=True)
    archive = Path(os.environ["OPW41_ENGINE_ARCHIVE"]).resolve(strict=True)
    out = Path(os.environ["OPW41_OUTPUT"]).resolve()
    assert out.is_relative_to(ROOT / ".runtime"), out
    out.mkdir(parents=True)
    version = (engine / "VERSION").read_text(encoding="ascii").strip()
    external = {"dotnet.exe": dotnet, "CompileMod.csproj": recipe, "openra-base.zip": archive}
    if version == ENGINE:
        for name, digest in PINS.items():
            path = external.get(name, engine / "bin" / name)
            assert sha(path) == digest, path
        bin_files = [
            item for item in (engine / "bin").iterdir()
            if item.suffix == ".dll" or item.name in ("OpenRA.Game.deps.json", "OpenRA.Mods.Pw.deps.json")
        ]
    else:
        pin = json.loads((HERE / "wave2-c544bb83.json").read_bytes())
        assert version == pin["version"]
        assert sha(engine / "VERSION") == pin["version_sha256"]
        for name, path in external.items():
            assert sha(path) == pin["external"][name], path
        for name, digest in pin["overlays"].items():
            assert sha(ROOT / name) == digest, name
        for name, digest in pin["bin"].items():
            assert sha(engine / "bin" / name) == digest, name
        bin_files = [engine / "bin" / name for name in pin["bin"]]

    def record(**fields):
        with (out / "commands.jsonl").open("a", encoding="utf-8") as log:
            print(json.dumps({"utc": datetime.now(UTC).isoformat(), **fields}), file=log)

    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.CreateMutexW.argtypes = (ctypes.c_void_p, wintypes.BOOL, wintypes.LPCWSTR)
    kernel.CreateMutexW.restype = wintypes.HANDLE
    kernel.WaitForSingleObject.argtypes = (wintypes.HANDLE, wintypes.DWORD)
    kernel.WaitForSingleObject.restype = wintypes.DWORD
    kernel.ReleaseMutex.argtypes = (wintypes.HANDLE,)
    kernel.CloseHandle.argtypes = (wintypes.HANDLE,)
    name = r"Local\PWBuild1446"
    mutex = kernel.CreateMutexW(None, False, name)
    assert mutex, ctypes.get_last_error()
    wait = None
    try:
        record(event="mutex-wait", name=name)
        wait = kernel.WaitForSingleObject(mutex, 60000)
        assert wait in (0, 0x80), f"Build mutex status {wait}"
        record(event="mutex-acquired", name=name, abandoned=wait == 0x80)
        build_and_run(bin_files, archive, dotnet, recipe, out, record)
    finally:
        if wait in (0, 0x80):
            record(event="mutex-released", name=name, success=bool(kernel.ReleaseMutex(mutex)))
        kernel.CloseHandle(mutex)


def build_and_run(bin_files, archive, dotnet, recipe, out, record):
    binary = out / "bin"
    binary.mkdir()
    for item in bin_files:
        shutil.copyfile(item, binary / item.name)
    mods = out / "mods"
    shaders = out / "glsl"
    shaders.mkdir()
    with zipfile.ZipFile(archive) as contents:
        for file in contents.namelist():
            if "/glsl/" in file and not file.endswith("/"):
                (shaders / Path(file).name).write_bytes(contents.read(file))
    fixture = mods / "fixture"
    shutil.copytree(HERE / "Fixture", fixture)
    for name in ("terrain.yaml", "metrics.yaml"):
        shutil.copyfile(HERE.parent / "TrainingCue" / "Fixture" / name, fixture / name)
    shutil.copyfile(ROOT / "mods/pw/fluent/chrome.ftl", fixture / "chrome.ftl")
    project = out / "CompileMod.csproj"
    project.write_text(
        recipe.read_text(encoding="utf-8").replace("../../", ROOT.as_posix() + "/"),
        encoding="utf-8",
    )
    for name in ("support", "tmp", "nuget"):
        (out / name).mkdir()
    env = {
        **os.environ,
        "DOTNET_CLI_HOME": str(out / "dotnet-home"),
        "DOTNET_CLI_UI_LANGUAGE": "en-US",
        "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
        "DOTNET_NOLOGO": "1",
        "DOTNET_PROCESSOR_COUNT": "4",
        "DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE": "1",
        "DOTNET_GENERATE_ASPNET_CERTIFICATE": "false",
        "NUGET_PACKAGES": str(out / "nuget"),
        "TEMP": str(out / "tmp"),
        "TMP": str(out / "tmp"),
    }

    def run(stage, *args):
        command = [str(dotnet), *map(str, args)]
        log = out / f"{stage}.log"
        record(event="started", stage=stage, command=command, cwd=str(out))
        try:
            with log.open("wb") as stream:
                result = subprocess.run(
                    command, cwd=out, env=env, stdout=stream, stderr=subprocess.STDOUT,
                    check=False, timeout=42,
                )
        except subprocess.TimeoutExpired:
            record(event="timed-out", stage=stage, log=str(log), sha256=sha(log))
            raise
        record(event="exited", stage=stage, exit=result.returncode, log=str(log), sha256=sha(log))
        output = log.read_text(encoding="utf-8", errors="replace")
        assert result.returncode == 0, output
        print(output, end="")
        return output

    options = (
        "-c", "Release", f"-p:EngineBin={binary}", "--disable-build-servers", "-m:4",
        "-p:UseSharedCompilation=false", "-p:NuGetAudit=false", f"-p:RestoreSources={out / 'nuget'}",
    )
    run("compile-mod", "build", project, *options)
    dll = binary / "OpenRA.Mods.Pw.dll"
    shutil.copyfile(out / "compiled/OpenRA.Mods.Pw.dll", dll)
    record(event="candidate", path=str(dll), sha256=sha(dll))
    run("compile-probe", "build", HERE / "Opw41Construction.csproj", *options,
        f"-p:BaseIntermediateOutputPath={out.as_posix()}/probe-obj/", "-o", binary)
    result = run(
        "focused", "exec", "--additional-deps", binary / "OpenRA.Game.deps.json",
        "--additional-deps", binary / "OpenRA.Mods.Pw.deps.json", binary / "Opw41Construction.dll",
        out, mods, out / "support",
    )
    assert MARKER in result.splitlines(), result
    assert PANEL_MARKER in result.splitlines(), result
    assert any(line.startswith(RALLY_MARKER) for line in result.splitlines()), result
    assert PAIR_MARKER in result.splitlines(), result
