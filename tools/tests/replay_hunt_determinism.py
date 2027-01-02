"""Record a campaign map headless and verify strict bounded replay determinism.

Reproduces early PwHuntStart order divergence on maps whose opening campaign bot
party issues hunt orders before W6000 (e.g. tyrano-02).
"""
import argparse
import hashlib
import os
import subprocess
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from test_bounded_replay import compare as compare_bounded  # noqa: E402


def make_support(work: Path, content_pw: Path) -> Path:
    support = work / "support"
    (support / "Content").mkdir(parents=True, exist_ok=True)
    link = support / "Content" / "pw"
    if not link.exists():
        subprocess.run(["cmd", "/c", "mklink", "/J", str(link), str(content_pw)],
                       check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    return support


def launch(name: str, out_root: Path, mods_dir: Path, engine_dir: Path, bin_dir: Path,
           content_pw: Path, extra: list[str], timeout: int = 180) -> tuple[Path, int]:
    work = out_root / name
    work.mkdir(parents=True, exist_ok=True)
    support = make_support(work, content_pw)
    (work / "logs").mkdir(exist_ok=True)
    (work / "replays").mkdir(exist_ok=True)

    exe = bin_dir / "OpenRA.exe"
    cmd = ([str(exe)] if exe.is_file() else ["dotnet", str(bin_dir / "OpenRA.dll")]) + [
        "Game.Mod=pw", f"Engine.EngineDir={engine_dir}",
        f"Engine.ModSearchPaths={mods_dir},{engine_dir / 'mods'}",
        f"Engine.SupportDir={support}", f"Engine.LogDir={work / 'logs'}",
        f"Engine.ReplayDir={work / 'replays'}",
        "Game.Platform=Null", "Launch.Uncapped=true",
        "Graphics.Mode=Windowed", "Graphics.WindowedSize=800,600",
        "Game.FetchNews=false", "Game.EnableDiscordService=false", "Debug.CheckVersion=false",
        "Debug.SendSystemInformation=false", "Server.AdvertiseOnline=false",
        "Server.AdvertiseOnLocalNetwork=false", "Server.DiscoverNatDevices=false",
        "Server.EnableGeoIP=false", "Server.QueryMapRepository=false",
        "Game.AllowDownloading=false",
    ] + extra

    env = dict(os.environ, OPENPW_UI_LOCALE="en", PYTHONDONTWRITEBYTECODE="1")
    env.pop("OPENPW_UI_LOCALE_DEFAULT", None)
    env.pop("DOTNET_STARTUP_HOOKS", None)
    stdout_path = work / "stdout.log"
    with stdout_path.open("wb") as out, (work / "stderr.log").open("wb") as err:
        proc = subprocess.run(cmd, cwd=work, env=env, stdout=out, stderr=err, timeout=timeout)
    return stdout_path, proc.returncode


def run_case(mods_dir: Path, engine_dir: Path, bin_dir: Path, content_pw: Path, out_dir: Path,
             map_name: str, limit: int) -> int:
    src_log, src_code = launch("src", out_dir, mods_dir, engine_dir, bin_dir, content_pw,
                               [f"Launch.Map={map_name}", "Launch.Seed=45", f"Launch.MaxTicks={limit}"])
    if src_code != 2:
        print(f"FAIL: source exit {src_code}, expected 2 (see {src_log})", flush=True)
        return 1

    recordings = list(src_log.parent.glob("replays/*.orarep"))
    if len(recordings) != 1:
        print(f"FAIL: expected 1 recording, found {len(recordings)}", flush=True)
        return 1
    recording = recordings[0]
    digest = hashlib.sha256(recording.read_bytes()).hexdigest()

    play_log, play_code = launch("play", out_dir, mods_dir, engine_dir, bin_dir, content_pw, [
        f"Launch.Replay={recording}", "Launch.VerifySoloReplay=true",
        f"Launch.ReplaySHA256={digest}", f"Launch.MaxTicks={limit}",
    ])
    try:
        result = compare_bounded(src_log.read_bytes(), play_log.read_bytes(),
                                 recording.read_bytes(), digest, limit)
    except Exception as exc:
        print(f"FAIL: bounded replay mismatch: {exc} (see {play_log})", flush=True)
        return 1
    if play_code != 2:
        print(f"FAIL: playback exit {play_code}, expected 2 (see {play_log})", flush=True)
        return 1
    print(f"PASS {map_name} W{limit}: triggers={result[0]} final_hash={result[1]} "
          f"source_exit={src_code} replay_exit={play_code}", flush=True)
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--mods", type=Path, required=True, help="mods directory of the worktree")
    parser.add_argument("--engine", type=Path, required=True, help="engine root (Engine.EngineDir)")
    parser.add_argument("--bin-dir", type=Path, help="binary directory (default: <engine>/bin)")
    parser.add_argument("--content-pw", type=Path, required=True, help="converted Content/pw directory")
    parser.add_argument("--work", type=Path, required=True, help="output root for runs and replays")
    parser.add_argument("--map", default="tyrano-02")
    parser.add_argument("--limit", type=int, default=600)
    args = parser.parse_args()
    bin_dir = (args.bin_dir or args.engine / "bin").resolve()
    return run_case(args.mods.resolve(), args.engine.resolve(), bin_dir, args.content_pw.resolve(),
                    args.work.resolve(), args.map, args.limit)


if __name__ == "__main__":
    sys.exit(main())
