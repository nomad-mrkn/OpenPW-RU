"""Verify action 10 honors operand a1 (move order for a1=0, attack-move for a1=1).

Build hook first:
  dotnet build tools/tests/Action10OrderKinds/Action10OrderKinds.csproj -c Release -p:EngineBin=<engine>/bin -o <hook-dir>

Runs a private copy of the tracked campaign-triggers-test map with a two-trigger
mission.lua; the startup hook asserts unit activities and calls EndTest (exit 0 pass,
exit 1 fail). Usable as a script (--hook-dll) or pytest (OPENPW_A10_HOOK_DLL and
optional OPENPW_A10_CONTENT / OPENPW_A10_BIN_DIR / OPENPW_A10_MODS / OPENPW_A10_WORK).
"""
import argparse
import os
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]

MISSION_LUA = """Mission = {
\tHuman = "Primitive",
\tPlayers = { [0] = "Primitive", [1] = "Elf", [2] = "Tyrano", [3] = "Demon", [8] = "Creeps" },
\tCash = { Primitive = 1000, Elf = 500, Tyrano = 500, Demon = 500 },
\tObjective = nil,
\tEnding = nil,
\tCamera = { 20, 20 },
\tLocations = {
\t\t[7] = { 416, 256, 448, 288 },
\t\t[8] = { 1216, 800, 1248, 832 },
\t},
\tTypes = { },
\tTeams = {
\t\t[1] = { "Unit1" },
\t\t[2] = { "Unit3" },
\t},
\tTriggers = {
\t\t[0] = { Name = "Move order a1=0", Condition = { Type = 0, 0, 0, 0, 0 }, Action = { Type = 10, 0, 1, 7, 0, 0 } },
\t\t[1] = { Name = "Attack order a1=1", Condition = { Type = 0, 0, 0, 0, 0 }, Action = { Type = 10, 1, 2, 8, 0, 0 } },
\t},
}
"""

TEST_LUA = """local CampaignWorldLoaded, CampaignTick = WorldLoaded, Tick

WorldLoaded = function()
    CampaignWorldLoaded()
end

Tick = function()
    CampaignTick()
end
"""


def make_junction(link: Path, target: Path):
    link.parent.mkdir(parents=True, exist_ok=True)
    subprocess.run(["cmd", "/c", "mklink", "/J", str(link), str(target)], check=True,
                   stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)


def overlay_support(support: Path, content_pw: Path, map_name: str, map_dir: Path):
    (support / "Content" / "pw").mkdir(parents=True)
    for entry in content_pw.iterdir():
        dst = support / "Content" / "pw" / entry.name
        if entry.name == "maps":
            dst.mkdir()
            for m in entry.iterdir():
                if m.is_dir():
                    make_junction(dst / m.name, m)
        elif entry.is_dir():
            make_junction(dst, entry)
        else:
            shutil.copy2(entry, dst)
    shutil.copytree(map_dir, support / "Content" / "pw" / "maps" / map_name)


def run_action10_check(mods_dir: Path, engine_dir: Path, bin_dir: Path, content_pw: Path, work: Path,
                       hook_dll: Path) -> int:
    work.mkdir(parents=True, exist_ok=True)
    fixture_src = ROOT / "mods/pw/maps/campaign-triggers-test"
    map_dir = work / "fixture" / "action10order"
    if map_dir.exists():
        shutil.rmtree(map_dir)
    map_dir.mkdir(parents=True)
    for name in ("map.yaml", "map.bin", "map.ftl", "map.png"):
        shutil.copy2(fixture_src / name, map_dir / name)
    (map_dir / "mission.lua").write_text(MISSION_LUA, encoding="utf-8")
    (map_dir / "test.lua").write_text(TEST_LUA, encoding="utf-8")

    support = work / "support"
    if support.exists():
        shutil.rmtree(support)
    overlay_support(support, content_pw, "action10order", map_dir)

    exe = bin_dir / "OpenRA.exe"
    cmd = ([str(exe)] if exe.is_file() else ["dotnet", str(bin_dir / "OpenRA.dll")]) + [
        "Game.Mod=pw", f"Engine.EngineDir={engine_dir}",
        f"Engine.ModSearchPaths={mods_dir},{engine_dir / 'mods'}",
        f"Engine.SupportDir={support}", f"Engine.LogDir={work / 'logs'}", f"Engine.ReplayDir={work / 'replays'}",
        "Launch.Map=action10order", "Launch.Seed=45", "Game.Platform=Null", "Launch.Uncapped=true",
        "Graphics.Mode=Windowed", "Graphics.WindowedSize=800,600", "Launch.MaxTicks=2000",
        "Game.FetchNews=false", "Game.EnableDiscordService=false", "Debug.CheckVersion=false",
        "Debug.SendSystemInformation=false", "Server.AdvertiseOnline=false", "Server.AdvertiseOnLocalNetwork=false",
        "Server.DiscoverNatDevices=false", "Server.EnableGeoIP=false", "Server.QueryMapRepository=false",
        "Game.AllowDownloading=false",
    ]
    env = dict(os.environ, OPENPW_UI_LOCALE="en", PYTHONDONTWRITEBYTECODE="1", DOTNET_STARTUP_HOOKS=str(hook_dll))
    env.pop("OPENPW_UI_LOCALE_DEFAULT", None)
    with open(work / "stdout.log", "wb") as out, open(work / "stderr.log", "wb") as err:
        proc = subprocess.run(cmd, cwd=work, env=env, stdout=out, stderr=err, timeout=120)
    text = (work / "stdout.log").read_text(encoding="utf-8", errors="replace").replace("\r\n", "\n")
    lines = [l for l in text.splitlines() if "A10 " in l or "Test run ended" in l or "Lua" in l]
    print(f"exit={proc.returncode} markers={lines[-6:]}", flush=True)
    ok = proc.returncode == 0 and "A10 PASS:" in text and "Test run ended: Success (exit code 0)." in text
    return 0 if ok else 1


def test_campaign_action10(tmp_path):
    content_pw = Path(os.environ.get("OPENPW_A10_CONTENT", str(ROOT / ".runtime/support-en/Content/pw")))
    bin_dir = Path(os.environ.get("OPENPW_A10_BIN_DIR", str(ROOT / "engine/bin")))
    work = Path(os.environ["OPENPW_A10_WORK"]) if os.environ.get("OPENPW_A10_WORK") else tmp_path / "a10"
    mods_dir = Path(os.environ.get("OPENPW_A10_MODS", str(ROOT / "mods")))
    hook_dll = Path(os.environ.get("OPENPW_A10_HOOK_DLL", str(ROOT / ".runtime/hooks/Action10OrderKinds/bin/Action10OrderKinds.dll")))
    assert run_action10_check(mods_dir, ROOT / "engine", bin_dir, content_pw, work, hook_dll) == 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--mods", type=Path, default=ROOT / "mods")
    parser.add_argument("--engine", type=Path, default=ROOT / "engine")
    parser.add_argument("--bin-dir", type=Path, default=None)
    parser.add_argument("--hook-dll", type=Path, default=None)
    parser.add_argument("--content-pw", type=Path, required=True)
    parser.add_argument("--work", type=Path, required=True)
    args = parser.parse_args()
    hook_dll = (args.hook_dll or Path(os.environ["OPENPW_A10_HOOK_DLL"])).resolve()
    return run_action10_check(args.mods.resolve(), args.engine.resolve(),
                              (args.bin_dir or args.engine / "bin").resolve(),
                              args.content_pw.resolve(), args.work.resolve(), hook_dll)


if __name__ == "__main__":
    sys.exit(main())
