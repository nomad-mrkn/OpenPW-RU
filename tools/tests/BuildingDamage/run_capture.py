"""Capture the building damage probe in an isolated OpenPW window on Windows."""

import argparse
import ctypes
import json
import os
import subprocess
import time
from ctypes import wintypes
from pathlib import Path

from PIL import Image


def owned_windows(user, pid):
    found = []
    callback = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)

    @callback
    def visit(hwnd, _):
        owner = wintypes.DWORD()
        user.GetWindowThreadProcessId(hwnd, ctypes.byref(owner))
        rect = wintypes.RECT()
        if (owner.value == pid and user.IsWindowVisible(hwnd) and user.GetClientRect(hwnd, ctypes.byref(rect))
                and (rect.right, rect.bottom) == (1000, 720)):
            found.append(hwnd)
        return True

    user.EnumWindows.argtypes = (callback, wintypes.LPARAM)
    user.EnumWindows(visit, 0)
    return found


def run(args):
    out = args.output
    out.mkdir(parents=True)
    binary = args.candidate / 'bin'
    trace = out / 'trace.jsonl'
    env = dict(os.environ, OPENPW_UI_LOCALE='en', OPW41D_TRACE=str(trace), DOTNET_STARTUP_HOOKS=str(args.hook))
    for key in ('APPDATA', 'LOCALAPPDATA', 'TEMP', 'TMP'):
        directory = out / key
        directory.mkdir()
        env[key] = str(directory)
    command = [
        str(args.dotnet), 'exec', '--additional-deps', str(binary / 'OpenRA.Game.deps.json'),
        '--additional-deps', str(binary / 'OpenRA.Mods.Pw.deps.json'), str(binary / 'OpenPW.dll'),
        f'Engine.EngineDir={args.engine}', f"Engine.LaunchPath={binary / 'OpenPW.exe'}",
        f"Engine.ModSearchPaths={args.engine / 'mods'},{args.candidate / 'mods'}",
        f"Engine.SupportDir={args.candidate / 'support'}", f"Engine.LogDir={out / 'logs'}",
        f"Engine.ReplayDir={out / 'replays'}", 'Graphics.Mode=Windowed', 'Graphics.WindowedSize=1000,720',
        'Graphics.UIScale=1', 'Graphics.GLProfile=Modern', 'Game.Mod=pw', 'Game.FetchNews=false',
        'Game.EnableDiscordService=false', 'Game.ViewportEdgeScroll=false', 'Server.AdvertiseOnline=false',
    ]
    user = ctypes.WinDLL('user32', use_last_error=True)
    user.GetWindowThreadProcessId.argtypes = (wintypes.HWND, ctypes.POINTER(wintypes.DWORD))
    user.IsWindowVisible.argtypes = (wintypes.HWND,)
    user.GetClientRect.argtypes = (wintypes.HWND, ctypes.POINTER(wintypes.RECT))
    user.PostMessageW.argtypes = (wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM)
    kernel = ctypes.WinDLL('kernel32', use_last_error=True)
    kernel.CreateMutexW.argtypes = (ctypes.c_void_p, wintypes.BOOL, wintypes.LPCWSTR)
    kernel.CreateMutexW.restype = wintypes.HANDLE
    kernel.WaitForSingleObject.argtypes = (wintypes.HANDLE, wintypes.DWORD)
    kernel.ReleaseMutex.argtypes = (wintypes.HANDLE,)
    kernel.CloseHandle.argtypes = (wintypes.HANDLE,)
    mutex_name = r'Local\PWDesktop1446'
    mutex = kernel.CreateMutexW(None, False, mutex_name)
    assert mutex
    evidence = {'argv': command, 'cwd': str(binary), 'hook': str(args.hook), 'mutex': mutex_name}
    locked = False
    game = None

    def wait_for(check, seconds):
        deadline = time.monotonic() + seconds
        while time.monotonic() < deadline and game.poll() is None:
            if result := check():
                return result
            time.sleep(0.06)
        raise RuntimeError(f'{check.__name__} timed out or candidate exited with {game.poll()}')

    try:
        locked = kernel.WaitForSingleObject(mutex, 25000) in (0, 0x80)
        assert locked, 'Desktop mutex busy'
        evidence['mutex_acquired'] = True
        with (out / 'process.log').open('wb') as log:
            game = subprocess.Popen(command, cwd=binary, env=env, stdout=log,
                                    stderr=subprocess.STDOUT, creationflags=subprocess.CREATE_NO_WINDOW)
        evidence['child'] = game.pid
        hwnd, = wait_for(lambda: owned_windows(user, game.pid), 30)
        evidence['hwnd'] = hwnd
        ready = Path(str(trace) + '.ready')
        wait_for(ready.is_file, 30)
        assert ready.read_text(encoding='utf-8') == str(game.pid)

        def post(message, wparam=0, lparam=0):
            assert owned_windows(user, game.pid) == [hwnd]
            assert user.PostMessageW(hwnd, message, wparam, lparam)

        post(0x0100, 27, 0x00010001)
        time.sleep(0.08)
        post(0x0101, 27, 0xC0010001)
        seen = set()
        complete = Path(str(trace) + '.complete')

        def capture():
            if trace.is_file():
                for line in trace.read_bytes().splitlines():
                    try:
                        record = json.loads(line)
                    except json.JSONDecodeError:
                        continue
                    name = record['Name']
                    if name in seen:
                        continue
                    assert record['pid'] == game.pid and owned_windows(user, game.pid) == [hwnd]
                    try:
                        with Image.open(out / f'{name}.png') as frame:
                            frame.load()
                            assert frame.size == (1000, 720)
                    except OSError:
                        continue
                    Path(f'{trace}.{name}').touch()
                    seen.add(name)
            return complete.is_file() and complete.read_text(encoding='utf-8') == str(game.pid)

        wait_for(capture, 65)
        assert len(seen) == 12
        post(0x0010)  # WM_CLOSE
        evidence['wm_close'] = True
        assert game.wait(timeout=10) == 0
        assert not list(out.rglob('exception*.log'))
    finally:
        if game is not None:
            if game.poll() is None:
                evidence['terminated'] = True
                game.kill()
                game.wait(timeout=8)
            evidence.update(exit=game.returncode, process_exited=game.poll() is not None)
        if locked:
            evidence['mutex_released'] = bool(kernel.ReleaseMutex(mutex))
        kernel.CloseHandle(mutex)
        (out / 'launch.json').write_text(json.dumps(evidence, indent=2) + '\n', encoding='utf-8')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    for argument in ('dotnet', 'engine', 'candidate', 'hook', 'output'):
        parser.add_argument(argument, type=lambda value: Path(value).resolve())
    run(parser.parse_args())
