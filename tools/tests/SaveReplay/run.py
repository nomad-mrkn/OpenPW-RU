"""Run from the repository root with matching engine/bin and .runtime/Content."""
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess


here = Path(__file__).resolve().parent
root = Path.cwd()
engine = root / "engine"
work = root / ".runtime"
out = work / "out"
src = engine / "OpenRA.Game"

scenario = work / "Content/pw/maps/save-replay-test"


def prepare():
    scenario.mkdir(exist_ok=True)
    template = root / "mods/pw/maps/combat-test"
    shutil.copy(template / "map.bin", scenario)
    yaml = (template / "map.yaml").read_text().split("Actors:")[0]
    yaml = yaml.replace("Test: Combat", "Test: Save Replay").replace("NonCombatant: True\n\t\tFaction: primitive", "Faction: primitive\n\t\tEnemies: CombatFoe").replace("Enemies: Combat\n", "Enemies: Multi0\n")
    (scenario / "map.yaml").write_text(yaml + """Actors:
	Spawn0: mpspawn
		Owner: Neutral
		Location: 2,2

Rules:
	player:
		Shroud:
			FogCheckboxEnabled: False
			FogCheckboxLocked: True
			ExploredMapCheckboxEnabled: True
			ExploredMapCheckboxLocked: True
		-ConquestVictoryConditions:
	world:
		-SpawnStartingUnits:
		LuaScript:
			Scripts: test.lua
""")
    shutil.copy(here / "test.lua", scenario)
    changes = {
        "ObjectCreator.cs": [("assembly = loader.LoadDefaultAssembly();", "assembly = System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromAssemblyPath(resolvedPath);")],
        "Game.cs": [
            ('Log.Write("graphics", $"{e}");', 'Console.WriteLine(e); Log.Write("graphics", $"{e}");'),
            ("CreateAndStartLocalServer(map.Uid, orders);",
             'if (Probe.Load) orders[0] = Order.FromTargetString("LoadGameSave", Probe.Save, true);\n\t\t\tCreateAndStartLocalServer(map.Uid, orders);'),
            ("world.Tick();", "world.Tick(); Probe.Tick(world);"),
            ("PerformDelayedActions();", "PerformDelayedActions(); Probe.Resume(OrderManager?.World);")],
        "Network/OrderManager.cs": [
            ("recorder?.Receive(clientId, orders.Serialize(frameNumber));",
             "Probe.Packet(clientId, frameNumber, orders); recorder?.Receive(clientId, orders.Serialize(frameNumber));"),
            ("foreach (var o in orders.GetOrders(World))",
             "Probe.Packet(clientId, 0, orders); foreach (var o in orders.GetOrders(World))")]}
    files = [here / "Probe.cs"]
    for path in src.rglob("*.cs"):
        rel = path.relative_to(src)
        if rel.parts[0] in ("obj", "bin"):
            continue
        if rel.as_posix() in changes:
            code = path.read_text(encoding="utf-8-sig")
            for old, new in changes[rel.as_posix()]:
                if code.count(old) != 1:
                    raise ValueError(old)
                code = code.replace(old, new)
            path = work / path.name
            path.write_text(code, encoding="utf8")
        files.append(path)
    (work / "sources").write_text("\n".join(map(str, files)))


def run(mode, tick=0, replay=None, map_name="save-replay-test"):
    folder = out / mode
    folder.mkdir(parents=True, exist_ok=True)
    for directory in (folder, folder / "back"):
        for name in ("orders", "world.jsonl", "speed", "eof"):
            (directory / name).unlink(missing_ok=True)
    sdk = Path(os.environ["DOTNET_ROOT"]) / "sdk" / subprocess.check_output(
        ["dotnet", "--version"], text=True).strip() / "Roslyn/bincore"
    cmd = ["dotnet", "fsi", "--quiet", *[f"-r:{sdk}/{name}.dll" for name in
           ("Microsoft.CodeAnalysis", "Microsoft.CodeAnalysis.CSharp")],
           "--exec", here / "host.fsx", work / "sources",
           "Game.Mod=pw", f"Engine.EngineDir={engine}", f"Engine.ModSearchPaths={root}/mods,{engine}/mods",
           f"Engine.SupportDir={work}", f"Engine.LogDir={folder}/logs", f"Engine.ReplayDir={folder}",
           "Game.Platform=Null", "Launch.Seed=45", "Launch.MaxTicks=400",
           f"Launch.Replay={replay}" if replay else f"Launch.Map={map_name}"]
    if replay:
        cmd.extend(["Launch.VerifySoloReplay=true", "Launch.ReplaySHA256=" + hashlib.sha256(replay.read_bytes()).hexdigest()])
    if not replay:
        cmd.append("Launch.Uncapped=true")
    env = dict(os.environ, PW_MAP=map_name, PW_MODE=mode, PW_TICK=str(tick), PW_OUT=str(folder),
               PATH=str(engine / "bin") + os.pathsep + os.environ["PATH"])
    with (folder / "run.log").open("w") as log:
        p = subprocess.run(cmd, env=env, stdout=log, stderr=subprocess.STDOUT, timeout=150)
    print(mode, p.returncode, flush=True)
    if p.returncode:
        raise RuntimeError((folder / "run.log").read_text(errors="replace")[-2000:])


def require(ok, message):
    if not ok:
        raise AssertionError(message)


def timeline(mode, ticks=300):
    rows = [json.loads(line) for line in (out / mode / "world.jsonl").read_text().splitlines()]
    require([row["tick"] for row in rows] == list(range(1, ticks + 1)), f"{mode}: incomplete timeline")
    return rows


def packets(mode):
    return (out / mode / "orders").read_bytes().splitlines()


def framed_inputs(mode):
    result = []
    for line in packets(mode):
        client, frame, payload = line.split()
        if int(frame):
            data = bytes.fromhex(payload.decode())
            require(int(client) == 0 and int(frame) == len(result) + 1 == int.from_bytes(data[:4], "little"),
                    f"{mode}: invalid frame {frame}")
            result.append(data[4:])
    return result


def frames(mode):
    result = framed_inputs(mode)
    require(len(result) >= 3 and b"Attack" in result[2], f"{mode}: no player attack")
    return result


def compare_save(tick):
    save, load = f"save{tick}", f"load{tick}"
    before, after = timeline(save), timeline(load)
    for a, b in zip(before, after):
        for key in ("tick", "hash", "actors", "effects"):
            require(a[key] == b[key], f"{load}: {key} differs at {a['tick']}")
    request = before[tick - 1]
    last = request["frame"]
    require(all(r["last"] == last and r["loading"] == (r["tick"] < tick + 3) for r in after),
            f"{load}: unexpected restore boundary")
    restored = after[tick + 2]
    require(restored["frame"] == last + 1, f"{load}: wrong restore frame")
    bullets = [e for e in request["effects"] if e["type"] == "PwBullet"]
    require(len(bullets) == (4 if tick == 46 else 2) and
            all("PwBullet.flightTicks" in e["fields"] and "Bullet.pos" in e["fields"] for e in bullets),
            f"{load}: missing flight state")
    require(any(e["type"] == "PwBullet" for e in restored["effects"]), f"{load}: no restored projectile")
    melee = [a for a in request["actors"] if a["type"] == "primitive-powerman"]
    require(len(melee) == 4 and len({a["owner"] for a in melee}) == 2, "Missing squads")
    if tick == 37:
        require(any(x["type"] == "Walk" for x in melee[0]["activity"]), "Missing approach")
    if tick == 100:
        require(all(a["hp"] < 160 for a in melee[:2]), "Missing melee hits")

    # The load UI pauses the restored game. Validate both control packets and
    # the two extra network frames while the simulation clock is stopped.
    expected = frames(save)
    require(len(expected) == 100 and not any(expected[last:]), "Unexpected post-save input")
    unpause = bytes.fromhex("FF09506175736547616D65040007556E5061757365")
    pause = bytes.fromhex("FF09506175736547616D650400055061757365")
    expected.extend([b"", b""])
    expected[last + 1] = unpause + pause
    expected[last + 3] = unpause
    require(frames(load) == expected, f"{load}: order mismatch")
    print(save, tick, request["hash"], len(bullets), restored["tick"], restored["hash"], "matched")


def compare_replays():
    baseline = timeline("straight")
    require(len(frames("straight")) == 100, "Wrong replay length")
    for mode in ("record", "straight", "speed", "restart", "restart/back"):
        require(timeline(mode) == baseline, f"{mode}: world drift")
        require(packets(mode) == packets("straight"), f"{mode}: order drift")
        if mode != "record":
            require((out / mode / "eof").read_text().splitlines() == ["100 100 100 100"],
                    f"{mode}: incomplete EOF")
        print(mode, baseline[-1]["hash"], len(packets(mode)), "packets matched")
    require((out / "speed/speed").read_text().splitlines() == ["60 0", "60 36", "90 9", "180 36"],
            "Missing replay speed changes")
    require((out / "restart/speed").read_text().splitlines() == ["1 1"], "Missing fast forward")


def main():
    prepare()
    for tick in (37, 46, 100):
        path = work / "Saves/pw/{DEV_VERSION}" / f"combat-{tick}.orasav"
        path.unlink(missing_ok=True)
        run(f"save{tick}", tick)
        require(path.is_file() and path.stat().st_size, f"Missing save at {tick}")
        run(f"load{tick}", tick)
        compare_save(tick)
    previous = set((out / "record").glob("*.orarep"))
    run("record")
    replay, = set((out / "record").glob("*.orarep")) - previous
    for mode in ("straight", "speed", "restart"):
        run(mode, replay=replay)
    compare_replays()


if __name__ == "__main__":
    main()
