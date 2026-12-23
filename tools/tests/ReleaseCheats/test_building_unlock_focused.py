"""Run the building-unlock acceptance cases with the compiled ReleaseCheats startup hook."""

import json
import os
import re
import subprocess
from pathlib import Path

import pytest


def check_opening_transmission(mission, lua_log):
    # P01 P_SCRIP counts the untrimmed line, including markup and CRLF.
    # Identify the imported edition independently of the UI language and mission timer.
    messages = (mission / "map.ftl").read_text(encoding="utf-8-sig")
    (speaker,) = re.findall(r"^speaker-0 =\n    (.+)$", messages, re.MULTILINE)
    raw_lengths = {"Силач": 97, "Powerman": 104}
    assert speaker in raw_lengths, f"Unexpected P01 opening speaker {speaker!r}"
    duration = raw_lengths[speaker] // 2 + 80
    script = (mission / "mission.lua").read_text(encoding="utf-8-sig")
    assert f'Text = "transmission-0", Duration = {duration} }}' in script
    ticks = re.findall(r"campaign: tick (\d+), trigger 0 \(Trigger 1\) done", lua_log)
    assert ticks == [str(duration + 1)], lua_log


def test_building_unlock_focused():
    stage = os.environ.get("OPENPW_UNLOCK_STAGE")
    if not stage:
        pytest.skip("set OPENPW_UNLOCK_STAGE to the staged OpenPW source")
    stage = Path(stage).resolve()
    engine = stage / "engine"
    launcher = engine / "bin/OpenRA.dll"
    probe = stage / "tools/tests/ReleaseCheats/bin/Release/net10.0/Probe.dll"
    support = Path(os.environ["OPENPW_UNLOCK_SUPPORT"]).resolve()
    output = Path(os.environ["OPENPW_UNLOCK_OUTPUT"]).resolve()
    dotnet = Path(os.environ["OPENPW_UNLOCK_DOTNET"]).resolve()
    for source in (launcher, probe, dotnet):
        assert source.is_file(), source
    assert (support / "Content/pw/maps/primitive-01/map.yaml").is_file()
    output.mkdir(parents=True, exist_ok=False)

    def run(mode, replay=None):
        directory = output / mode
        directory.mkdir()
        env = {
            **os.environ,
            "DOTNET_STARTUP_HOOKS": str(probe),
            "OPENPW_RELEASE_CHEATS_FIXTURE": mode,
            "OPENPW_UNLOCK_SAVE_PREFIX": output.name,
        }
        if replay:
            env["OPENPW_UNLOCK_REPLAY"] = str(replay)
        command = [
            str(dotnet),
            str(launcher),
            "Game.Mod=pw",
            "Game.Platform=Null",
            "Game.FetchNews=false",
            "Game.EnableDiscordService=false",
            "Debug.CheckVersion=false",
            "Graphics.WindowedSize=800,600",
            "Launch.MaxTicks=330",
            f"Engine.EngineDir={engine}",
            f"Engine.ModSearchPaths={stage / 'mods'},{engine / 'mods'}",
            f"Engine.SupportDir={support}",
            f"Engine.LogDir={directory / 'logs'}",
            f"Engine.ReplayDir={directory / 'replays'}",
        ]
        stdout = directory / "stdout.log"
        stderr = directory / "stderr.log"
        verdict = {
            "argv": command,
            "cwd": str(engine),
            "environment": {k: v for k, v in env.items() if k in {
                "DOTNET_ROOT", "DOTNET_STARTUP_HOOKS", "OPENPW_RELEASE_CHEATS_FIXTURE", "OPENPW_UNLOCK_REPLAY",
                "OPENPW_UNLOCK_SAVE_PREFIX", "APPDATA", "LOCALAPPDATA", "TEMP", "TMP",
            }},
            "timeout_seconds": 30,
        }
        try:
            with stdout.open("wb") as out, stderr.open("wb") as err:
                verdict["exit"] = subprocess.run(
                    command, cwd=engine, env=env, stdout=out, stderr=err, timeout=30, check=False
                ).returncode
        except subprocess.TimeoutExpired:
            verdict["exit"] = "timeout"
            raise
        finally:
            (directory / "command.json").write_text(json.dumps(verdict, indent=2) + "\n", encoding="utf-8")

        log = stdout.read_text(encoding="utf-8", errors="replace")
        assert verdict["exit"] == 0, f"{mode}\n{log}\n{stderr.read_text(errors='replace')}"
        assert f"UNLOCK_FIXTURE {mode} PASS" in log, log
        if replay:
            assert "Replay finished in sync" in log, log
        print(f"{mode} PASS")

    run("unlock-skirmish")
    for kind in ("campaign", "hosted"):
        fresh = f"unlock-{kind}"
        run(fresh)
        if kind == "campaign":
            lua_log = (output / fresh / "logs/lua.log").read_text(encoding="utf-8")
            check_opening_transmission(support / "Content/pw/maps/primitive-01", lua_log)
        (replay,) = (output / fresh / "replays").rglob("*.orarep")
        run(f"resume-unlock-{kind}")
        run(f"replay-unlock-{kind}", replay)

    print("OPW40_UNLOCK_BUILDINGS_FOCUSED PASS")
