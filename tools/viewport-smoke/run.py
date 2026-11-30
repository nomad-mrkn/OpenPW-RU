import argparse
import ctypes as c
import hashlib
import json
import math
import os
import re
import shutil
import subprocess
import time
from ctypes import wintypes as w
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent
GAME = ROOT / "game"
SUPPORT = GAME / "Support"
MANIFEST = ROOT / "hosted-inputs.json"
P01 = SUPPORT / "Content/pw/maps/primitive-01"
MAP_HASH = "fe5646bea695e90cbae9c7f926dda679c76aeefad6dd5686f6a0dca641727875"
SETTINGS_HASH = "f46c006014923da7ddf5bcfa1a1a10d6b272c8c35cf6b2a95c52a3ab8c99d905"
PORTABLE_SETTINGS = b"Graphics:\n\tMode: PseudoFullscreen\n\tGLProfile: Modern\n"
LOCALE = "OPENPW_UI_LOCALE"
USER32 = c.WinDLL("user32", use_last_error=True)
CALLBACK = c.WINFUNCTYPE(w.BOOL, w.HWND, w.LPARAM)
for name, result, args in (
    ("EnumWindows", w.BOOL, (CALLBACK, w.LPARAM)),
    ("GetWindowThreadProcessId", w.DWORD, (w.HWND, c.POINTER(w.DWORD))),
    ("GetClassNameW", c.c_int, (w.HWND, w.LPWSTR, c.c_int)),
    ("IsWindowVisible", w.BOOL, (w.HWND,)),
    ("GetClientRect", w.BOOL, (w.HWND, c.POINTER(w.RECT))),
    ("PostMessageW", w.BOOL, (w.HWND, w.UINT, w.WPARAM, w.LPARAM)),
    ("SetProcessDpiAwarenessContext", w.BOOL, (c.c_void_p,)),
):
    api = getattr(USER32, name)
    api.restype = result
    api.argtypes = args


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def write(path, value):
    path.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")


def owned_window(pid):
    windows = []

    @CALLBACK
    def visit(hwnd, _):
        owner = w.DWORD()
        name = c.create_unicode_buffer(64)
        USER32.GetWindowThreadProcessId(hwnd, c.byref(owner))
        USER32.GetClassNameW(hwnd, name, len(name))
        if owner.value == pid and USER32.IsWindowVisible(hwnd) and name.value == "SDL_app":
            windows.append(hwnd)
        return True

    USER32.EnumWindows(visit, 0)
    return windows[0] if windows else None


def send(pid, hwnd, msg, key, data, events=None):
    assert hwnd == owned_window(pid), (pid, hwnd)
    posted_at = time.monotonic()
    utc = time.time_ns() // 1_000_000
    c.set_last_error(0)
    queued = bool(USER32.PostMessageW(hwnd, msg, key, data))
    error = c.get_last_error() if not queued else 0
    event = {"message": hex(msg), "wparam": key, "lparam": data, "utc": utc,
             "monotonic": posted_at, "queued": queued, "win32_error": error}
    if events is not None:
        events.append(event)
    if not queued:
        raise c.WinError(error)
    return event


def aim_at(pid, hwnd, xy, trace, before, motion):
    x, y = xy
    started = time.monotonic()
    deadline = started + 3
    target = f"{x},{y}"
    for _ in range(8):
        if time.monotonic() >= deadline:
            break
        send(pid, hwnd, 0x200, 0, (x - 1) | (y << 16), motion["posts"])
        time.sleep(0.04)
        post = send(pid, hwnd, 0x200, 0, x | (y << 16), motion["posts"])
        observe_until = min(deadline, time.monotonic() + 0.26)
        while time.monotonic() < observe_until:
            latest = traces(trace)
            if latest:
                row = latest[-1]
                motion["last_trace"] = row
                if (row["utc"] >= post["utc"] and row["mouse"] == target
                        and row["lastMouseMove"] != before["lastMouseMove"]):
                    acknowledged_at = time.monotonic()
                    motion.update(
                        acknowledgment=row,
                        elapsed_ms=round((acknowledged_at - started) * 1000, 3),
                        target_post_to_ack_ms=round((acknowledged_at - post["monotonic"]) * 1000, 3),
                    )
                    return row
            time.sleep(0.025)
    motion["elapsed_ms"] = round((time.monotonic() - started) * 1000, 3)
    raise RuntimeError(f"OpenRA did not acknowledge mouse position {target} within {motion['elapsed_ms']} ms")


def traces(path):
    return [json.loads(line) for line in path.read_text().splitlines() if line.endswith("}")] if path.exists() else []


def request_capture(trace):
    # Publish a closed file. The game can consume the marker as soon as it sees it.
    pending = trace.with_suffix(".pending")
    pending.touch()
    pending.replace(trace.with_suffix(".capture"))


def uses_modern_renderer(log):
    return b"OpenGL (Modern) renderer" in log.read_bytes()


def verify(output):
    observations = json.loads((output / "observations.json").read_text())
    command = json.loads((output / "command.json").read_text())
    p01 = P01
    if command.get("portable"):
        assert command["settings_input_sha256"] == hashlib.sha256(PORTABLE_SETTINGS).hexdigest()
        assert LOCALE not in command["env"] and LOCALE in command["absent_env"]
        top, relay, game = observations["processes"]
        assert len({top["pid"], relay["pid"], game["pid"]}) == 3
        assert relay["parent"] == top["pid"] and game["parent"] == relay["pid"]
        assert game["pid"] == observations["pid"]
        assert all(process["exit"] == 0 for process in (top, relay, game))
        root = Path(command["cwd"])
        assert Path(top["image"]) == Path(command["args"][0]) == root / "OpenPW.exe"
        assert Path(relay["image"]) == Path(game["image"]) == root / "game/OpenPW.exe"
        p01 = root / "game/Support/Content/pw/maps/primitive-01"
    else:
        assert command["settings_input_sha256"] == SETTINGS_HASH
        assert command["env"]["OPENPW_UI_LOCALE"] == "ru"
    assert observations["client_size"] == [1920, 1080]
    assert observations["exit"] == 0, observations["exit"]
    assert uses_modern_renderer(output / "game.log")
    frames = {frame["file"]: frame for frame in observations["frames"]}
    opening = frames["opening.png"]["before"]
    post = frames["post-intro.png"]["before"]
    if command.get("portable"):
        for row in (opening, post):
            assert row["pid"] == observations["pid"]
            assert row["locale"] == "ru" and row["introLabel"] == "Вступление"
            assert row["settingsLabel"] == "Настройки"
    assert post["map"] == "Primitive 1: P01"
    assert post["mode"] == "PseudoFullscreen" and post["gl"] == post["control"] == "Modern"
    assert post["edgeScroll"], "The hosted edge-scroll setting must be enabled"
    assert opening["music"] == "intro.mp3" and post["music"] == "primitive-start.mp3"
    assert post["tick"] >= 1080
    match = re.search(r'Speaker = "([^"]+)", Text = "([^"]+)"', (p01 / "mission.lua").read_text(encoding="utf-8"))
    assert match and opening["opening"] == list(match.groups()), "Opening transmission changed"
    assert digest(p01 / "map.yaml") == MAP_HASH

    # A world-only crop excludes the minimap, HUD, tooltip, and chat. Require
    # appreciable textured terrain instead of counting a few nonblack pixels.
    fractions = {}
    for name in ("post-intro.png", "after-minimap.png"):
        frame = output / name
        assert digest(frame) == frames[name]["sha256"]
        with Image.open(frame) as shot:
            assert shot.size == (1920, 1080)
            sample = shot.crop((100, 50, 1820, 820)).convert("RGB").resize((172, 77))
            colors = sample.getcolors(172 * 77)
            fraction = sum(count for count, (r, g, b) in colors if max(r, g, b) > 24) / (172 * 77)
        assert fraction >= 0.05 and len(colors) >= 128, f"{name}: world appears black ({fraction:.3%})"
        fractions[name] = round(fraction, 4)

    click = observations["click"]
    motion = observations["motion"]
    acknowledgment = motion["acknowledgment"]
    assert motion["target"] == click["target"]
    assert acknowledgment["mouse"] == ",".join(map(str, click["target"]))
    assert motion["posts"][-1]["queued"]
    assert motion["posts"][-1]["utc"] <= acknowledgment["utc"] <= click["utc_down"]
    assert [event["message"] for event in click["posts"][:2]] == ["0x201", "0x202"]
    assert all(event["queued"] for event in click["posts"])
    before, after, settled = (click[key] for key in ("before", "after", "settled"))
    assert math.dist([2192, 2160], before["camera"]) < 1, "Camera drifted before any gameplay input"
    assert before["hasRadar"] and click["button"] == "Left" and before["action"] == "Right"
    x, y = click["target"]
    left, top, width, height = map(int, before["radarMap"].split(","))
    assert left <= x < left + width and top <= y < top + height
    # P01's rectangular map has a one-cell border and 32 px cells.
    expected = [32 * (1.5 + (v - origin) / before["radarScale"])
                for v, origin in zip((x, y), (left, top), strict=True)]
    assert math.dist(before["camera"], after["camera"]) >= 32, "Minimap click did not move the camera"
    arrived = next((row for row in traces(output / "viewport.jsonl")
                    if click["utc_down"] <= row["utc"] <= after["utc"]
                    and math.dist(expected, row["camera"]) < 1), None)
    assert arrived is not None, (expected, after["camera"])
    assert math.dist(expected, settled["camera"]) < 32, "Camera left the minimap target"
    assert settled["tick"] >= before["tick"] + 140
    assert math.dist(after["camera"], settled["camera"]) < 1, "Camera drifted after the minimap click"
    assert post["lastMouseMove"] == opening["lastMouseMove"], "Pointer moved during the startup observation"

    result = {"check": "OPW1_RU_P01_VIEWPORT PASS", "gameplay_fraction": fractions,
              "opening": opening, "post_intro": post, "minimap": click | {"arrived": arrived},
              "command_sha256": digest(output / "command.json"),
              "observations_sha256": digest(output / "observations.json"),
              "trace_sha256": digest(output / "viewport.jsonl"),
              "opening_frame_sha256": frames["opening.png"]["sha256"]}
    write(output / "result.json", result)
    print(result["check"])


def run(label, xy, game, capture_only, portable=None):
    output = ROOT / label
    output.mkdir()
    if portable:
        game = portable / "game"
        support = game / "Support"
        assert (support / "settings.yaml").read_bytes() == PORTABLE_SETTINGS
    else:
        support = output / "support"
        support.mkdir()
        # OpenRA resolves the generated content relative to the private run's support root.
        content = support / "Content"
        subprocess.run(["cmd.exe", "/d", "/c", "mklink", "/J", str(content), str(SUPPORT / "Content")],
                       check=True, capture_output=True, timeout=10)
        shutil.copy2(SUPPORT / "settings.yaml", support / "settings.yaml")
    p01 = (support / "Content/pw/maps/primitive-01") if portable else P01
    trace = output / "viewport.jsonl"
    raw_env = {
        "OPW_VIEWPORT_TRACE": str(trace),
        "DOTNET_STARTUP_HOOKS": str(ROOT / "probe/bin/Release/net10.0/Probe.dll"),
    }
    for key in ("APPDATA", "LOCALAPPDATA", "TEMP", "TMP", "DOTNET_CLI_HOME"):
        path = output / "profile" / key.lower()
        path.mkdir(parents=True, exist_ok=True)
        raw_env[key] = str(path)
    mission_args = ["Launch.Map=primitive-01", "Launch.MaxTicks=1700", "Server.AdvertiseOnline=false"]
    if portable:
        cwd = portable
        cmd = [str(portable / "OpenPW.exe"), *mission_args]
        absent = (LOCALE, "ENGINE_DIR", "MOD_SEARCH_PATHS")
        launch_env = {key: value for key, value in os.environ.items() if key.upper() not in absent} | raw_env
        details = {"portable": True, "absent_env": list(absent), "launcher_sha256": digest(Path(cmd[0]))}
    else:
        cwd = game
        cmd = [str(game / "OpenPW.exe"), f"Engine.LaunchPath={game / 'OpenPW.exe'}",
               "Game.Mod=pw", f"Engine.EngineDir={game}",
               f"Engine.ModSearchPaths={game / 'mods'}", f"Engine.SupportDir={support}",
               f"Engine.LogDir={output / 'logs'}", f"Engine.ReplayDir={output / 'replays'}",
               "Graphics.Mode=PseudoFullscreen", "Graphics.FullscreenSize=0,0", "Graphics.GLProfile=Modern",
               *mission_args]
        raw_env[LOCALE] = "ru"
        launch_env = os.environ | raw_env
        details = {"hosted_manifest_sha256": digest(MANIFEST)}
    write(output / "command.json", {"args": cmd, "cwd": str(cwd), "env": raw_env, **details,
                                   "runner_sha256": digest(Path(__file__)),
        "settings_input_sha256": digest(support / "settings.yaml"),
                                   "map_input_sha256": digest(p01 / "map.yaml"),
                                   "mission_input_sha256": digest(p01 / "mission.lua"),
                                   "runtime_sha256": {name: digest(game / name) for name in (
                                       "OpenPW.exe", "OpenPW.dll", "OpenRA.Game.dll", "OpenRA.Mods.Common.dll",
                                       "OpenRA.Mods.Pw.dll", "OpenRA.Platforms.Default.dll", "VERSION")},
                                   "probe_sha256": digest(Path(raw_env["DOTNET_STARTUP_HOOKS"]))})
    USER32.SetProcessDpiAwarenessContext(c.c_void_p(-4))
    with (output / "game.log").open("wb") as log:
        launch = subprocess.Popen(cmd, cwd=cwd, env=launch_env, stdin=subprocess.DEVNULL,
                                  stdout=log, stderr=subprocess.STDOUT)
        proc = None if portable else launch
        relay = None
        screenshots = support / "Screenshots"
        deadline = time.monotonic() + 90
        receipt = {"frames": []}

        def wait(predicate):
            while time.monotonic() < deadline and (proc is None or proc.poll() is None) and launch.poll() in (None, 0):
                result = predicate()
                if result:
                    return result
                time.sleep(0.04)
            raise RuntimeError(f"timed out or exited: launcher={launch.poll()}, game={proc and proc.poll()}, "
                               f"trace={traces(trace)[-1:]}")

        def state_at(tick):
            return wait(lambda: next((row for row in traces(trace)[-30:] if row["tick"] >= tick), None))

        def screenshot(name):
            before = set(screenshots.rglob("*.png"))
            start = traces(trace)[-1]
            request_capture(trace)

            def saved():
                for path in set(screenshots.rglob("*.png")) - before:
                    try:
                        with Image.open(path) as shot:
                            shot.load()
                            assert shot.size == (1920, 1080), shot.size
                        return path
                    except OSError:
                        pass
                return None

            frame = output / f"{name}.png"
            shutil.copy2(wait(saved), frame)
            receipt["frames"].append({"file": frame.name, "sha256": digest(frame),
                                      "before": start, "after": traces(trace)[-1]})

        try:
            if portable:
                from windows_children import OwnedChild

                relay = wait(lambda: OwnedChild.find(launch.pid, game / "OpenPW.exe"))
                proc = wait(lambda: OwnedChild.find(relay.pid, game / "OpenPW.exe"))
            receipt["pid"] = proc.pid
            hwnd = wait(lambda: owned_window(proc.pid))
            rect = w.RECT()
            assert USER32.GetClientRect(hwnd, c.byref(rect))
            assert (rect.right, rect.bottom) == (1920, 1080), (rect.right, rect.bottom)
            receipt.update(hwnd=hex(hwnd), window_class="SDL_app", client_size=[rect.right, rect.bottom])
            for tick, name in (
                (35, "opening"),
                (548, "transition"),
            ):
                state_at(tick)
                screenshot(name)
            wait(lambda: next((row for row in traces(trace)[-30:] if row["tick"] >= 1080
                               and row["music"] == "primitive-start.mp3"), None))
            screenshot("post-intro")
            if capture_only:
                return

            before = traces(trace)[-1]
            x, y = xy
            packed = x | (y << 16)
            motion = {"target": [x, y], "before": before, "posts": []}
            receipt["motion"] = motion
            acknowledgment = aim_at(proc.pid, hwnd, xy, trace, before, motion)
            click = {"target": [x, y], "button": "Left", "before": before, "posts": []}
            receipt["click"] = click
            down = send(proc.pid, hwnd, 0x201, 1, packed, click["posts"])
            click["utc_down"] = down["utc"]
            time.sleep(0.08)
            send(proc.pid, hwnd, 0x202, 0, packed, click["posts"])
            # SDL releases mouse capture on button-up and may report the
            # unchanged desktop pointer. Keep the target window's input at the
            # click position without moving the shared desktop pointer.
            for _ in range(3):
                send(proc.pid, hwnd, 0x200, 0, packed, click["posts"])
                time.sleep(0.02)
            click["after"] = state_at(acknowledgment["tick"] + 30)
            click["settled"] = state_at(acknowledgment["tick"] + 140)
            screenshot("after-minimap")
        finally:
            if proc is not None and proc.poll() is None:
                hwnd = owned_window(proc.pid)
                if hwnd:
                    try:
                        send(proc.pid, hwnd, 0x10, 0, 0, receipt.setdefault("close_posts", []))
                    except OSError as error:
                        receipt["close_error"] = str(error)
            processes = []
            for child in (proc, relay, launch if portable else None):
                if child is None:
                    continue
                try:
                    exit_code = child.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    child.terminate()
                    exit_code = child.wait(timeout=5)
                if child is proc:
                    receipt["exit"] = exit_code
                if portable:
                    row = {"pid": child.pid, "image": cmd[0], "exit": exit_code}
                    if child is not launch:
                        row.update(parent=child.parent, image=child.image)
                        child.close()
                    processes.insert(0, row)
            if portable:
                receipt["processes"] = processes
            write(output / "observations.json", receipt)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("label")
    parser.add_argument("--xy", type=int, nargs=2, default=(1003, 1038))
    parser.add_argument("--game", type=Path, default=GAME)
    parser.add_argument("--portable", type=Path, help="launch an extracted Windows ZIP through its top-level OpenPW.exe")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--capture-only", action="store_true", help="capture opening and post-intro frames")
    mode.add_argument("--verify-only", action="store_true")
    args = parser.parse_args()
    if not args.verify_only:
        if not args.portable:
            assert digest(SUPPORT / "settings.yaml") == SETTINGS_HASH
            assert digest(P01 / "map.yaml") == MAP_HASH
            if not MANIFEST.exists():
                hashes = {p.relative_to(GAME).as_posix(): digest(p) for p in sorted(GAME.rglob("*")) if p.is_file()}
                write(MANIFEST, {"source": r"D:\PW\openpw-hosted-pilot\portable\OpenPW\game",
                                 "dispatch_settings_sha256":
                                     "f46c006014923da7dff5bcfa1a1a10d6b272c8c35cf6b2a95c52a3ab8c99d905",
                                 "sha256": hashes})
        run(args.label, args.xy, args.game.resolve(), args.capture_only, args.portable and args.portable.resolve())
    if not args.capture_only:
        verify(ROOT / args.label)
