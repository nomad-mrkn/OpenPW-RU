"""Observe briefing and race music in an isolated candidate Windows game."""

import argparse
import ctypes
import json
import os
import subprocess
import time
from ctypes import wintypes
from pathlib import Path

RACES = ("primitive", "elf", "tyrano", "demon")
SAMPLES = tuple(f"{race}-01" for race in RACES)


def desktop():
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.CreateMutexW.argtypes = (ctypes.c_void_p, wintypes.BOOL, wintypes.LPCWSTR)
    kernel.CreateMutexW.restype = wintypes.HANDLE
    kernel.WaitForSingleObject.argtypes = (wintypes.HANDLE, wintypes.DWORD)
    kernel.ReleaseMutex.argtypes = kernel.CloseHandle.argtypes = (wintypes.HANDLE,)
    handle = kernel.CreateMutexW(None, False, r"Local\PWDesktop1446")
    if not handle:
        raise ctypes.WinError(ctypes.get_last_error())
    return kernel, handle


def window(pid):
    user = ctypes.WinDLL("user32", use_last_error=True)
    user.GetWindowThreadProcessId.argtypes = (wintypes.HWND, ctypes.POINTER(wintypes.DWORD))
    user.IsWindowVisible.argtypes = (wintypes.HWND,)
    user.GetClientRect.argtypes = (wintypes.HWND, ctypes.POINTER(wintypes.RECT))
    callback = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
    user.EnumWindows.argtypes = (callback, wintypes.LPARAM)
    found = []

    @callback
    def visit(hwnd, _):
        owner, rect = wintypes.DWORD(), wintypes.RECT()
        user.GetWindowThreadProcessId(hwnd, ctypes.byref(owner))
        if (owner.value == pid and user.IsWindowVisible(hwnd) and user.GetClientRect(hwnd, ctypes.byref(rect))
                and rect.right >= 800 and rect.bottom >= 600):
            found.append(hwnd)
        return True

    user.EnumWindows(visit, 0)
    return found[0] if len(found) == 1 else None


def wait_for(game, observe, description):
    deadline = time.monotonic() + 30
    while time.monotonic() < deadline and game.poll() is None:
        value = observe()
        if value:
            return value
        time.sleep(0.1)
    raise RuntimeError(f"{description}: PID {game.pid}, exit {game.poll()}")


def run_game(args, mission, hook, env):
    output = args.output / mission
    output.mkdir()
    report = output / "playback.jsonl"
    env = dict(env, OPW_BRIEFING_AUDIO_REPORT=str(report), DOTNET_STARTUP_HOOKS=str(hook))
    executable = args.game / "OpenPW.exe"
    command = [
        str(executable), f"Engine.LaunchPath={executable}", "Game.Mod=pw", f"Launch.Map={mission}",
        f"Engine.EngineDir={args.game}", f"Engine.ModSearchPaths={args.game / 'mods'}",
        f"Engine.SupportDir={args.support}", f"Engine.LogDir={output / 'logs'}",
        f"Engine.ReplayDir={output / 'replays'}", "Graphics.Mode=Windowed",
        "Graphics.WindowedSize=1024,768", "Game.ViewportEdgeScroll=false",
        "Sound.MusicVolume=0.2", "Server.AdvertiseOnline=false",
    ]
    user = ctypes.WinDLL("user32", use_last_error=True)
    user.PostMessageW.argtypes = (wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM)
    game = None
    evidence = {"argv": command, "inputs": []}

    def post(hwnd, message, key=0, data=0):
        assert window(game.pid) == hwnd
        if not user.PostMessageW(hwnd, message, key, data):
            raise ctypes.WinError(ctypes.get_last_error())
        evidence["inputs"].append([message, key, data])

    try:
        with (output / "console.log").open("wb") as log:
            game = subprocess.Popen(command, cwd=args.game, env=env, stdout=log, stderr=subprocess.STDOUT)
        evidence["pid"] = game.pid
        hwnd = wait_for(game, lambda: window(game.pid), f"{mission} owned window")
        evidence["hwnd"] = hwnd
        wait_for(game, lambda: report.is_file() and report.stat().st_size, f"{mission} briefing playback")
        post(hwnd, 0x0100, 27, 0x10001)  # Escape dismisses the briefing through its usual key handler.
        time.sleep(0.08)
        post(hwnd, 0x0101, 27, 0xC0010001)
        wait_for(game, lambda: '"Phase":"race"' in report.read_text(encoding="utf-8"), f"{mission} race playback")
        if args.expect_ending:
            wait_for(game, lambda: '"Phase":"ending"' in report.read_text(encoding="utf-8"), f"{mission} ending")
        post(hwnd, 0x0010)
        assert game.wait(timeout=10) == 0
    finally:
        if game is not None:
            if game.poll() is None:
                game.terminate()
                game.wait(timeout=8)
            evidence["exit"] = game.returncode
        (output / "command.json").write_text(json.dumps(evidence, indent=2) + "\n", encoding="utf-8")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("dotnet", "game", "support", "output"):
        parser.add_argument(f"--{name}", required=True, type=lambda value: Path(value).resolve())
    parser.add_argument("--expect-ending", action="store_true", help="wait for a prepared mission to reach victory")
    parser.add_argument("missions", nargs="*", default=SAMPLES)
    args = parser.parse_args()
    args.output.mkdir(parents=True)
    env = dict(os.environ, OPENPW_UI_LOCALE="en", DOTNET_CLI_TELEMETRY_OPTOUT="1")
    for name in ("APPDATA", "LOCALAPPDATA", "USERPROFILE", "TEMP", "TMP", "DOTNET_CLI_HOME", "NUGET_PACKAGES"):
        location = args.output / name
        location.mkdir()
        env[name] = str(location)
    hook = args.output / "probe" / "BriefingAudio.dll"
    command = [
        str(args.dotnet), "build", str(Path(__file__).with_name("BriefingAudio.csproj")), "--disable-build-servers",
        f"-p:EngineBin={args.game}", f"-p:BaseIntermediateOutputPath={args.output.as_posix()}/obj/",
        "-o", str(hook.parent),
    ]
    with (args.output / "build.log").open("wb") as log:
        build = subprocess.run(command, env=env, stdout=log, stderr=subprocess.STDOUT, timeout=60, check=False)
    (args.output / "build.json").write_text(
        json.dumps({"argv": command, "exit": build.returncode}, indent=2) + "\n", encoding="utf-8"
    )
    build.check_returncode()

    kernel, handle = desktop()
    locked = False
    try:
        locked = kernel.WaitForSingleObject(handle, 60000) in (0, 0x80)
        if not locked:
            raise TimeoutError("Local\\PWDesktop1446")
        for mission in args.missions:
            run_game(args, mission, hook, env)
    finally:
        if locked:
            kernel.ReleaseMutex(handle)
        kernel.CloseHandle(handle)


if __name__ == "__main__":
    main()
