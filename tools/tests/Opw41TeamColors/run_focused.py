"""Check imported team colors, actor palettes and radar in owned Windows windows."""

import argparse
import colorsys
import ctypes
import hashlib
import json
import os
import subprocess
import time
from ctypes import wintypes
from pathlib import Path

from PIL import Image

ENGINE_PIN = "c544bb8307000ad8d9c5e4ae5647cba2297ab933"
MARKER = "OPW41_TEAM_COLORS_FOCUSED PASS"


def save(path, record):
    path.write_text(json.dumps(record, indent=2) + "\n", encoding="utf-8")


def windows(pid):
    user = ctypes.WinDLL("user32", use_last_error=True)
    user.GetWindowThreadProcessId.argtypes = (wintypes.HWND, ctypes.POINTER(wintypes.DWORD))
    user.IsWindowVisible.argtypes = (wintypes.HWND,)
    user.GetClientRect.argtypes = (wintypes.HWND, ctypes.POINTER(wintypes.RECT))
    callback = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
    owned = []

    @callback
    def visit(hwnd, _):
        owner = wintypes.DWORD()
        thread = user.GetWindowThreadProcessId(hwnd, ctypes.byref(owner))
        if owner.value == pid and user.IsWindowVisible(hwnd):
            rect = wintypes.RECT()
            if user.GetClientRect(hwnd, ctypes.byref(rect)) and rect.right == 1280 and rect.bottom == 800:
                owned.append((hwnd, thread))
        return True

    user.EnumWindows.argtypes = (callback, wintypes.LPARAM)
    user.EnumWindows(visit, 0)
    return owned


def candidate(args, case, hook, support, env):
    out = args.output / case
    out.mkdir()
    binary = args.runtime / "bin"
    command = [
        str(args.dotnet), "exec",
        "--additional-deps", str(binary / "OpenRA.Game.deps.json"),
        "--additional-deps", str(binary / "OpenRA.Mods.Pw.deps.json"),
        str(binary / "OpenPW.dll"),
        f"Engine.EngineDir={args.engine}",
        f"Engine.LaunchPath={binary / 'OpenPW.exe'}",
        f"Engine.ModSearchPaths={args.engine / 'mods'},{args.runtime / 'mods'}",
        f"Engine.SupportDir={support}",
        f"Engine.LogDir={out / 'logs'}",
        f"Engine.ReplayDir={out / 'replays'}",
        "Graphics.Mode=Windowed", "Graphics.WindowedSize=1280,800", "Graphics.GLProfile=Modern",
        "Game.Mod=pw", "Game.UsePlayerStanceColors=false", "Game.ViewportEdgeScroll=false", "Server.AdvertiseOnline=false",
    ]
    candidate_env = {
        **env,
        "DOTNET_STARTUP_HOOKS": str(hook),
        "OPENPW_UI_LOCALE": "en",
        "OPW_TEAM_ARCHIVES": os.pathsep.join(map(str, args.archive)),
        "OPW_TEAM_TRACE": str(out),
        "OPW_TEAM_SKIRMISH": "" if case == "campaign" else "2-one-vs-one",
    }
    if case == "campaign":
        command.append("Launch.Map=primitive-01")

    user = ctypes.WinDLL("user32", use_last_error=True)
    user.PostMessageW.argtypes = (wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM)
    evidence = {"command": command}
    game = None
    try:
        with (out / "console.log").open("wb") as log:
            game = subprocess.Popen(
                command, cwd=binary, env=candidate_env, stdout=log,
                stderr=subprocess.STDOUT, creationflags=subprocess.CREATE_NO_WINDOW,
            )
        evidence["pid"] = game.pid
        deadline = time.monotonic() + 42
        while time.monotonic() < deadline and game.poll() is None:
            matches = windows(game.pid)
            if len(matches) == 1 and (out / "state.json").is_file() and (out / "swatches.png").is_file():
                hwnd, thread = matches[0]
                evidence.update(hwnd=hwnd, window_thread=thread, client_size=[1280, 800])
                break
            time.sleep(0.15)
        else:
            raise RuntimeError(f"{case} timed out or exited with status {game.poll()}. See {out / 'console.log'}")

        assert windows(game.pid) == [(hwnd, thread)]
        assert user.PostMessageW(hwnd, 0x0010, 0, 0)
        assert game.wait(timeout=10) == 0
        assert not list(out.rglob("exception*.log"))
        check_pixels(out)
    finally:
        if game is not None:
            if game.poll() is None:
                game.terminate()
                game.wait(timeout=8)
            evidence.update(exit=game.returncode, process_exited=game.poll() is not None)
        save(out / "window.json", evidence)


def check_pixels(out):
    state = json.loads((out / "state.json").read_text(encoding="utf-8"))
    counts = []
    with Image.open(out / "swatches.png") as screenshot:
        rgba = screenshot.convert("RGB")
        for area, sample in zip(state["Swatches"], state["Samples"], strict=True):
            x, y = area["X"], area["Y"]
            width, height = area["Width"], area["Height"]
            control = rgba.crop((x, y, x + width, y + height))
            recolored = rgba.crop((x, y + height, x + width, y + 2 * height))
            changed, unaffected = 0, 0
            source_pixels = zip(*[iter(control.tobytes())] * 3, strict=True)
            recolored_pixels = zip(*[iter(recolored.tobytes())] * 3, strict=True)
            for source, actual in zip(source_pixels, recolored_pixels, strict=True):
                hue, saturation, value = colorsys.rgb_to_hsv(*map(to_linear, source))
                if 0.834 < hue <= 0.846:
                    assert source != actual, (out.name, source, actual)
                    dh, ds, dv = sample["shift"][4:7]
                    expected = colorsys.hsv_to_rgb((hue + dh) % 1, max(0, min(1, saturation + ds)), value * dv)
                    assert all(abs(c - to_srgb(e)) <= 2 for c, e in zip(actual, expected, strict=True)), (
                        out.name, source, actual, expected,
                    )
                    changed += 1
                else:
                    assert source == actual, (out.name, source, actual)
                    unaffected += source != (0, 0, 0)
            counts.append({"changed": changed, "unaffected": unaffected})
    assert all(row["unaffected"] > 0 for row in counts), counts
    assert all(row["changed"] > 0 for row in counts), counts
    gameplay_hashes = set()
    for name in ("local.png", "remote.png"):
        with Image.open(out / name) as image:
            rgb = image.convert("RGB")
            assert rgb.size == (1280, 800) and rgb.getcolors(256) is None
            gameplay_hashes.add(hashlib.sha256(rgb.tobytes()).digest())
    assert len(gameplay_hashes) == 2, f"{out.name} local and remote views must differ"
    save(out / "pixels.json", counts)


def to_linear(channel):
    value = channel / 255
    return value / 12.92 if value <= 0.04045 else ((value + 0.055) / 1.055) ** 2.4


def to_srgb(channel):
    return round(255 * (12.92 * channel if channel <= 0.0031308 else 1.055 * channel ** (1 / 2.4) - 0.055))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("dotnet", "engine", "runtime", "output"):
        parser.add_argument(f"--{name}", type=lambda value: Path(value).resolve(), required=True)
    parser.add_argument("--archive", type=lambda value: Path(value).resolve(), required=True, action="append")
    args = parser.parse_args()
    here = Path(__file__).resolve().parent
    root = here.parents[2]
    lane = root / ".runtime" / "opw41g-team-colors-1559"
    assert args.output.is_relative_to(lane) and args.runtime.is_relative_to(lane)
    assert (args.engine / "VERSION").read_text(encoding="ascii").strip().startswith(ENGINE_PIN)
    args.output.mkdir(parents=True)
    env = dict(os.environ)
    for name in ("APPDATA", "LOCALAPPDATA", "TEMP", "TMP", "DOTNET_CLI_HOME", "NUGET_PACKAGES"):
        path = args.output / name
        path.mkdir()
        env[name] = str(path)
    env.update(DOTNET_GENERATE_ASPNET_CERTIFICATE="false", DOTNET_CLI_TELEMETRY_OPTOUT="1")
    command = [
        str(args.dotnet), "build", str(here / "Probe.csproj"), "--disable-build-servers",
        f"-p:EngineBin={args.runtime / 'bin'}", f"-p:BaseIntermediateOutputPath={args.output.as_posix()}/obj/",
        "-o", str(args.output / "probe"),
    ]
    with (args.output / "build.log").open("wb") as log:
        result = subprocess.run(command, env=env, stdout=log, stderr=subprocess.STDOUT, timeout=60, check=False)
    save(args.output / "build.json", {"command": command, "exit": result.returncode})
    result.check_returncode()
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.CreateMutexW.argtypes = (ctypes.c_void_p, wintypes.BOOL, wintypes.LPCWSTR)
    kernel.CreateMutexW.restype = wintypes.HANDLE
    kernel.WaitForSingleObject.argtypes = (wintypes.HANDLE, wintypes.DWORD)
    kernel.ReleaseMutex.argtypes = (wintypes.HANDLE,)
    kernel.CloseHandle.argtypes = (wintypes.HANDLE,)
    mutex = kernel.CreateMutexW(None, False, r"Local\PWDesktop1446")
    assert mutex
    locked = False
    try:
        locked = kernel.WaitForSingleObject(mutex, 15000) in (0, 0x80)
        assert locked
        hook = args.output / "probe" / "Probe.dll"
        for case in ("campaign", "skirmish"):
            candidate(args, case, hook, args.runtime / "support", env)
    finally:
        if locked:
            save(args.output / "desktop.json", {"mutex_released": bool(kernel.ReleaseMutex(mutex))})
        kernel.CloseHandle(mutex)
    print(MARKER)


if __name__ == "__main__":
    main()
