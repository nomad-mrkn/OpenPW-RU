"""Capture engine framebuffer PNGs through the lane-local INC-029 startup hook."""

import argparse
import json
import os
import shutil
import subprocess
import time
from contextlib import ExitStack
from pathlib import Path

RACES = ("primitive", "elf", "tyrano", "demon")


def launch(stack, game, hook, output, race, mode, size, locale):
    output.mkdir(parents=True)
    support = output / "support"
    support.mkdir()
    # Each process gets its own profile. Its package supplies the same installed content.
    subprocess.run(
        ["powershell.exe", "-NoProfile", "-Command",
         "New-Item -ItemType Junction -Path $env:INC029_LINK -Target $env:INC029_CONTENT | Out-Null"],
        env={**os.environ, "INC029_LINK": str(support / "Content"), "INC029_CONTENT": str(game / "Support/Content")},
        timeout=10, check=True,
    )
    env = dict(os.environ)
    for name in ("APPDATA", "LOCALAPPDATA", "USERPROFILE", "TEMP", "TMP"):
        directory = output / name
        directory.mkdir()
        env[name] = str(directory)
    for name in ("ENGINE_DIR", "MOD_SEARCH_PATHS"):
        env.pop(name, None)
    env.update(
        DOTNET_STARTUP_HOOKS=str(hook),
        INC029_MODE=mode,
        INC029_RACE=race,
        INC029_OUTPUT=str(output),
        OPENPW_UI_LOCALE=locale,
        OPENPW_UI_LOCALE_DEFAULT=locale,
        DOTNET_GCConserveMemory="9",
    )
    if mode == "guest":
        # The portable omits Null. Bring the pinned platform into the private game directory.
        shutil.copyfile(hook.parent / "OpenRA.Platforms.Null.dll", game / "OpenRA.Platforms.Null.dll")
    argv = [
        str(game / "OpenPW.exe"),
        "Game.Mod=pw",
        f"Game.Platform={'Null' if mode == 'guest' else 'Default'}",
        f"Engine.EngineDir={game}",
        f"Engine.SupportDir={support}",
        f"Engine.ModSearchPaths={game / 'mods'}",
        f"Engine.LogDir={output / 'logs'}",
        f"Engine.ReplayDir={output / 'replays'}",
        "Game.FetchNews=false",
        "Game.IntroductionPromptVersion=2",
        "Game.EnableDiscordService=false",
        f"Game.PlayerName=INC029-{mode}",
        "Debug.CheckVersion=false",
        "Debug.SystemInformationVersionPrompt=999",
        "Graphics.Mode=Windowed",
        f"Graphics.WindowedSize={size}",
        "Graphics.UIScale=1",
        "Graphics.ViewportEdgeScroll=false",
        "Graphics.GLProfile=Embedded",
    ]
    log = stack.enter_context((output / "process.log").open("wb"))
    proc = subprocess.Popen(argv, cwd=game, env=env, stdout=log, stderr=subprocess.STDOUT)
    record = {"argv": argv, "cwd": str(game), "pid": proc.pid, "mode": mode, "race": race}

    def close():
        forced = proc.poll() is None
        if forced:
            # The portable launcher starts a child engine process.
            subprocess.run(["taskkill.exe", "/PID", str(proc.pid), "/T", "/F"], timeout=5, check=True)
            proc.wait(timeout=5)
        record.update(exit=proc.returncode, forced=forced)
        (output / "process.json").write_text(json.dumps(record, indent=2), encoding="utf-8")

    stack.callback(close)
    return proc


def run(args):
    with ExitStack() as stack:
        if args.mode == "pvp":
            host = launch(stack, args.game, args.hook, args.output / "host", "demon", "host", args.size, args.locale)
            guest = launch(stack, args.game, args.hook, args.output / "guest", "elf", "guest", args.size, args.locale)
            processes = [host, guest]
        else:
            processes = [launch(stack, args.game, args.hook, args.output, args.mode, "campaign", args.size, args.locale)]
        deadline = time.monotonic() + 55
        for process in processes:
            process.wait(timeout=max(1, deadline - time.monotonic()))
            if process.returncode:
                raise RuntimeError(f"Game PID {process.pid} exited {process.returncode}. See process.log.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path)
    parser.add_argument("hook", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("mode", choices=(*RACES, "pvp"))
    # Atlas comparisons use English. Capture Russian separately for the text variant.
    parser.add_argument("--locale", choices=("en", "ru"), default="en")
    parser.add_argument("--size", default="1280,720")
    args = parser.parse_args()
    args.game = args.game.resolve()
    args.hook = args.hook.resolve()
    args.output = args.output.resolve()
    run(args)


if __name__ == "__main__":
    main()
