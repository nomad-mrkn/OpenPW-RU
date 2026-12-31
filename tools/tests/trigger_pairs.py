"""Run the 44 registered mission controls locally with the Null platform.

Python 3.12+ on Windows. Build with make.cmd all and install the converted
campaign maps first. See trigger_pairs.md for the baseline and interpretation.
"""

import argparse
import csv
import os
import re
import subprocess
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
ROUTES = {"demon": "route-d", "elf": "route-e", "primitive": "route-pp", "tyrano": "route-t"}


def scenarios():
    with Path(__file__).with_suffix(".csv").open(encoding="utf-8", newline="") as source:
        rows = list(csv.DictReader(source))
    expected = {f"{race}-{i:02}": route for race, route in ROUTES.items() for i in range(2, 13)}
    expected["tyrano-02"] = "esc-t-02"
    if len(rows) != 44 or {row["mission"]: row["route"] for row in rows} != expected:
        raise ValueError("Expected one registered route per campaign mission 02-12")
    for row in rows:
        if not re.fullmatch(r"\d+@\d+( \d+@\d+)*", row["events"]) or row["exit"] not in ("1", "2"):
            raise ValueError(f"Invalid control for {row['mission']}")
    return rows


def check(case, log, code):
    errors = []
    lines = log.splitlines()
    if [s for s in lines if s.startswith("Random seed:")] != ["Random seed: 45"]:
        errors.append("missing or wrong seed")
    if re.search(r"fatal lua|unhandled exception|out of sync|campaign: won", log, re.I):
        errors.append("unexpected game outcome or runtime error")

    events = []
    for line in lines:
        if "campaign: tick " in line:
            match = re.fullmatch(r"Lua debug: campaign: tick (\d+), trigger (\d+) \(.*\) done", line)
            if not match:
                errors.append(f"malformed event {line!r}")
                continue
            tick, trigger = match.groups()
            events.append(f"{trigger}@{tick}")
    actual = " ".join(events)
    if actual != case["events"]:
        errors.append(f"events [{actual}] expected [{case['events']}]")

    final = re.findall(r"Final state: world tick (\d+), sync hash (-?\d+)\.", log)
    if final != [(case["tick"], case["hash"])]:
        errors.append(f"tick/hash {final} expected {case['tick']}/{case['hash']}")

    loss = case["exit"] == "1"
    status = "TestFailed" if loss else "TestTickLimit"
    end = f"Test run ended: {status} (exit code {case['exit']})."
    if code != int(case["exit"]) or [s for s in lines if s.startswith("Test run ended:")] != [end]:
        errors.append(f"exit {code}, expected {end}")
    # All four recorded losses occur on the second world tick of a campaign tick.
    expected = (f"campaign: lost at tick {int(case['tick']) // 2}" if loss else
                "TEST FAIL: tick limit reached (world tick 6000, Launch.MaxTicks=6000) with no test result.")
    outcomes = [s for s in lines if s.startswith(("campaign: lost", "TEST FAIL:"))]
    if outcomes != [expected]:
        errors.append(f"outcome {outcomes} expected {expected}")
    return errors


def run(case, root, content, output, *, mods=None, max_ticks=6000, validate=check):
    mission = case["mission"]
    engine = root / "engine"
    folder = output / mission
    support = folder / "support"
    support.mkdir(parents=True)
    link = support / "Content"
    env = dict(os.environ, OPENPW_UI_LOCALE="en", SDL_VIDEODRIVER="dummy", SDL_AUDIODRIVER="dummy")
    env.pop("OPENPW_UI_LOCALE_DEFAULT", None)
    env.pop("DOTNET_STARTUP_HOOKS", None)
    command = [
        str(Path(env["DOTNET_ROOT"]) / "dotnet.exe"), str(engine / "bin/OpenRA.dll"),
        "Game.Mod=pw", f"Engine.EngineDir={engine}", f"Engine.SupportDir={support}",
        f"Engine.ModSearchPaths={mods or root / 'mods'},{engine / 'mods'}",
        f"Engine.LogDir={folder / 'logs'}", f"Engine.ReplayDir={folder / 'replays'}",
        f"Launch.Map={mission}", "Launch.Seed=45", "Game.Platform=Null", "Launch.Uncapped=true",
        f"Launch.MaxTicks={max_ticks}", "Graphics.Mode=Windowed", "Graphics.WindowedSize=800,600",
        "Game.FetchNews=false", "Game.EnableDiscordService=false", "Debug.CheckVersion=false",
        "Server.AdvertiseOnline=false", "Server.AdvertiseOnLocalNetwork=false",
        "Server.DiscoverNatDevices=false", "Server.EnableGeoIP=false",
        "Server.QueryMapRepository=false", "Game.AllowDownloading=false", "Debug.SendSystemInformation=false",
    ]
    try:
        subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command",
                        "New-Item -ItemType Junction -Path $env:PW_LINK -Target $env:PW_CONTENT -ErrorAction Stop"],
                       env=dict(env, PW_LINK=str(link), PW_CONTENT=str(content)),
                       stdout=subprocess.DEVNULL, check=True, timeout=60)
        if not link.is_junction() or link.resolve() != content.resolve():
            return ["content junction failed"]
        path = folder / "stdout.log"
        with path.open("wb") as stream:
            result = subprocess.run(command, cwd=engine, env=env, stdout=stream,
                                    stderr=subprocess.STDOUT, timeout=480)
        return validate(case, path.read_text(encoding="ascii", errors="replace"), result.returncode)
    except (OSError, subprocess.SubprocessError) as exc:
        return [str(exc)]
    finally:
        if link.is_junction():
            link.rmdir()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--build-root", type=Path, default=ROOT, help="SDK containing the local build and mods")
    parser.add_argument("--jobs", type=int, default=6)
    args = parser.parse_args()
    root = args.build_root.resolve()
    rows = scenarios()
    content = Path(os.environ["APPDATA"]) / "OpenRA/Content"
    for path in [root / "engine/bin/OpenRA.dll", root / "engine/bin/OpenRA.Mods.Pw.dll",
                 *(content / "pw/maps" / row["mission"] / "map.yaml" for row in rows)]:
        if not path.is_file():
            parser.error(f"Missing {path}")

    results = ROOT / "test-results"
    results.mkdir(exist_ok=True)
    output = Path(tempfile.mkdtemp(prefix="trigger-pairs-", dir=results))
    print(f"Build: {root}\nLogs: {output}", flush=True)
    passed = 0
    with ThreadPoolExecutor(max_workers=args.jobs) as pool:
        runs = [(row, pool.submit(run, row, root, content, output)) for row in rows]
        for row, future in runs:
            errors = future.result()
            passed += not errors
            print("FAIL" if errors else "PASS", "EXT-" + row["mission"].upper(), row["route"],
                  "; ".join(errors), flush=True)
    print(f"{passed}/{len(rows)} PASS (local idle controls)")
    return int(passed != len(rows))


if __name__ == "__main__":
    sys.exit(main())
