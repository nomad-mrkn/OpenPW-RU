"""Run the Windows W6000 campaign gate with isolated, localized Content trees."""
import argparse
from concurrent.futures import ThreadPoolExecutor, wait
import csv
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[3]
ENGINE = ROOT / "engine"
BIN = ENGINE / "bin"
DRIVER = Path(__file__).parent.resolve() / "bin/Release/net10.0/Survival.dll"
MISSIONS = [f"{race}-{i:02}" for race in ("demon", "elf", "primitive", "tyrano") for i in range(1, 13)]
POLICIES = {
    "demon-03": "shelter", "elf-03": "scatter", "elf-10": "local", "primitive-01": "protect",
    "primitive-04": "cover", "primitive-09": "south", "tyrano-12": "guard",
}


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def final_states(log):
    return re.findall(r"^Final state: world tick (\d+), sync hash (-?\d+)\.$", log, re.M)


def hash_report(en_log, ru_log):
    # A symmetric campaign loss fails survival even when the simulations agree.
    en, ru = final_states(en_log), final_states(ru_log)
    if len(en) != 1 or len(ru) != 1:
        return "hashes=UNKNOWN"
    a, b = int(en[0][1]), int(ru[0][1])
    return f"hashes={'MATCH' if a == b else 'MISMATCH'} en={a} ru={b}"


def check(log, code, mission, locale, policy):
    final = final_states(log)
    if (code != 2 or len(final) != 1 or final[0][0] != "6000"
            or "TestTickLimit (exit code 2)" not in log or "Random seed: 45\n" not in log
            or re.search(r"campaign: (lost|won)|fatal lua|unhandled exception|out of sync", log, re.I)):
        raise ValueError(f"Unexpected result ({code}): {log[-300:]}")

    objectives = re.findall(r"^OBJECTIVE (.+)$", log, re.M)
    if (f"START {mission} {policy} W0\n" not in log or not objectives
            or not re.search("[a-zA-Z]" if locale == "en" else r"[\u0400-\u04ff]", objectives[0])
            or (locale == "en" and re.search(r"[\u0400-\u04ff]", objectives[0]))):
        raise ValueError(f"Check mission and objective language: {objectives}")

    orders = re.findall(r"^ORDER .+$", log, re.M)
    if bool(orders) != (policy != "idle"):
        raise ValueError(f"Unexpected order count {len(orders)} for {policy}")
    return int(final[0][1]), orders


def run(mission, locale, content, out):
    policy = POLICIES.get(mission, "idle")
    folder = out / f"{mission}-{locale}"
    support = folder / "support"
    support.mkdir(parents=True)
    link = support / "Content"
    env = dict(os.environ, OPENPW_UI_LOCALE=locale, SDL_VIDEODRIVER="dummy", SDL_AUDIODRIVER="dummy")
    env.pop("OPENPW_UI_LOCALE_DEFAULT", None)
    env.pop("DOTNET_STARTUP_HOOKS", None)
    cmd = [
        str(Path(env["DOTNET_ROOT"]) / "dotnet.exe"), "exec",
        "--runtimeconfig", str(BIN / "OpenRA.runtimeconfig.json"),
        "--depsfile", str(BIN / "OpenRA.deps.json"), str(DRIVER), policy,
        "Game.Mod=pw", f"Engine.EngineDir={ENGINE}", f"Engine.SupportDir={support}",
        f"Engine.ModSearchPaths={ROOT / 'mods'},{ENGINE / 'mods'}", f"Engine.LogDir={folder / 'logs'}",
        f"Engine.ReplayDir={folder / 'replays'}", f"Launch.Map={mission}", "Launch.Seed=45",
        "Game.Platform=Null", "Launch.Uncapped=true", "Launch.MaxTicks=6000",
        "Graphics.Mode=Windowed", "Graphics.WindowedSize=800,600", "Game.FetchNews=false",
        "Game.EnableDiscordService=false", "Debug.CheckVersion=false", "Server.AdvertiseOnline=false",
        "Server.AdvertiseOnLocalNetwork=false", "Server.DiscoverNatDevices=false", "Server.EnableGeoIP=false",
        "Server.QueryMapRepository=false", "Game.AllowDownloading=false", "Debug.SendSystemInformation=false",
    ]
    map_dir = content / "pw/maps" / mission
    record = dict(cmd=cmd, locale=locale, content=str(content), ftl=digest(map_dir / "map.ftl"),
                  driver=digest(DRIVER), mod=digest(BIN / "OpenRA.Mods.Pw.dll"),
                  yaml=digest(map_dir / "map.yaml"), lua=digest(map_dir / "mission.lua"))
    (folder / "launch.json").write_text(json.dumps(record, indent=2))
    subprocess.run(["powershell.exe", "-NoProfile", "-Command",
                    "New-Item -ItemType Junction -Path $env:PW_LINK -Target $env:PW_CONTENT "
                    "-ErrorAction Stop | Out-Null"],
                   env=dict(env, PW_LINK=str(link), PW_CONTENT=str(content)), check=True)
    try:
        if not link.is_junction() or link.resolve() != content:
            raise RuntimeError(f"Invalid content junction: {link}")
        path = folder / "stdout.log"
        with path.open("wb") as stream:
            code = subprocess.run(cmd, env=env, cwd=ENGINE, stdout=stream,
                                  stderr=subprocess.STDOUT, timeout=480).returncode
        (folder / "exit.txt").write_text(str(code))
        sync_hash, orders = check(path.read_text(encoding="utf-8"), code, mission, locale, policy)
        return sync_hash, orders, record
    finally:
        if link.is_junction() and link.resolve() == content:
            link.rmdir()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for locale in ("en", "ru"):
        parser.add_argument("--" + locale, type=Path, required=True, help="Localized OpenRA Content directory")
    parser.add_argument("--jobs", type=int, default=6)
    args = parser.parse_args()
    results = ROOT / "test-results"
    results.mkdir(exist_ok=True)
    out = Path(tempfile.mkdtemp(prefix="w6000-", dir=results))
    print(out, flush=True)
    binaries = digest(DRIVER), digest(BIN / "OpenRA.Mods.Pw.dll")
    passed = 0
    with ThreadPoolExecutor(max_workers=args.jobs) as pool, (out / "baseline.csv").open("w", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(["mission", "seed", "policy", "tick", "outcome", "orders", "en_hash", "ru_hash", "map_yaml_sha256"])
        runs = {m: [pool.submit(run, m, loc, getattr(args, loc).resolve(), out) for loc in ("en", "ru")]
                for m in MISSIONS}
        for mission, pair in runs.items():
            try:
                (en, orders, a), (ru, other, b) = [f.result() for f in pair]
                if (en != ru or orders != other or a["ftl"] == b["ftl"]
                        or a["yaml"] != b["yaml"] or a["lua"] != b["lua"]
                        or any((r["driver"], r["mod"]) != binaries for r in (a, b))):
                    raise ValueError("Check inputs, orders and binary identity" if en == ru else "Sync hashes differ")
            except Exception as error:
                wait(pair)
                try:
                    report = hash_report(*((out / f"{mission}-{loc}" / "stdout.log").read_text(
                        encoding="utf-8", errors="replace") for loc in ("en", "ru")))
                except OSError:
                    report = "hashes=UNKNOWN"
                print(mission, "ok=False", report, error, flush=True)
                continue
            writer.writerow([mission, 45, POLICIES.get(mission, "idle"), 6000, "TestTickLimit",
                             len(orders), en, ru, a["yaml"]])
            stream.flush()
            print(mission, "ok=True", en, ru, len(orders), flush=True)
            passed += 1

    if passed != len(MISSIONS) or binaries != (digest(DRIVER), digest(BIN / "OpenRA.Mods.Pw.dll")):
        raise SystemExit(f"FAIL: {passed}/{len(MISSIONS)} pairs, check logs and binary identity")
    print(f"PASS {passed} pairs, {2 * passed} launches, 0 losses")


if __name__ == "__main__":
    main()
