"""Check EN and RU opening frames using the installed campaign and the Null platform."""

import argparse
from concurrent.futures import ThreadPoolExecutor
import os
from pathlib import Path
import subprocess
import tempfile


HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
ENGINE = ROOT / "engine"
HOOK = HERE / "bin/Release/net10.0/BriefingLocale.dll"


def check_opening(case):
    mission, locale = case
    with tempfile.TemporaryDirectory(prefix="briefing-") as output:
        command = [
            "dotnet", "bin/OpenRA.dll", "Game.Mod=pw", "Game.Platform=Null",
            "Graphics.Mode=Windowed", "Graphics.WindowedSize=800,600",
            f"Launch.Map={mission}", "Launch.MaxTicks=500", "Server.AdvertiseOnline=false",
            f"Engine.EngineDir={ENGINE}", f"Engine.ModSearchPaths={ROOT / 'mods'},{ENGINE / 'mods'}",
            f"Engine.SupportDir={ENGINE / 'Support'}", f"Engine.LogDir={output}/logs",
            f"Engine.ReplayDir={output}/replays",
        ]
        env = dict(os.environ, OPENPW_UI_LOCALE=locale, DOTNET_STARTUP_HOOKS=str(HOOK))
        result = subprocess.run(command, cwd=ENGINE, env=env, timeout=120, stdout=subprocess.PIPE,
                                stderr=subprocess.STDOUT, encoding="utf-8", errors="replace")
        prefix = f"PASS opening {mission} {locale} "
        matches = [line for line in result.stdout.splitlines() if line.startswith(prefix)]
        if result.returncode or len(matches) != 1:
            raise RuntimeError(f"{mission} {locale} exited {result.returncode}\n{result.stdout}")
        return matches[0]


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--jobs", type=int, default=1)
    parser.add_argument("--all", action="store_true", help="Include missions 02 to 12")
    args = parser.parse_args()
    if not HOOK.is_file():
        raise FileNotFoundError(f"Build BriefingLocale in Release mode first: {HOOK}")
    cases = [(f"{tribe}-{number:02}", locale)
             for number in range(1, 13 if args.all else 2)
             for tribe in ("primitive", "elf", "demon", "tyrano")
             for locale in ("en", "ru")]
    with ThreadPoolExecutor(max_workers=args.jobs) as pool:
        for line in pool.map(check_opening, cases):
            print(line, flush=True)
