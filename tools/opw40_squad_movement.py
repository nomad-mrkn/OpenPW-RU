"""Recompute the OPW-40g P01 comparison from the two retained captures."""

import argparse
import hashlib
import json
import math
import statistics
import struct
import sys
import zipfile
from itertools import combinations, pairwise
from pathlib import Path

MARKER = "OPW40_SQUAD_MOVEMENT_COMPARISON_FOCUSED PASS"
PINS = {
    "source": "1a0def40bb66e80de4187a261de5910069982cc7",
    "tree": "8c0e6aaa04f2130b9a3e67ea74d8de207bc0efd4",
    "engine": "a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697",
}
SLOTS = (35, 38, 55)
STOCK_IDS = tuple(slot * 464 for slot in SLOTS)
OPENPW_IDS = (332, 331, 330)
TARGET = (76, 83)
STOCK_IMAGE = "4c7fb83f7ca1ff7c90e8cf0b00e4034a47c59148d3d75febbf81d56e089162cc"


def read_json(path):
    return json.loads(path.read_bytes())


def digest(data):
    return hashlib.sha256(data).hexdigest()


def file_sha256(path):
    with path.open("rb") as handle:
        return hashlib.file_digest(handle, "sha256").hexdigest()


def checked(path, expected, *, lf=False):
    data = path.read_bytes()
    if lf:
        data = data.replace(b"\r\n", b"\n")
    assert digest(data) == expected, f"SHA-256 mismatch: {path}"
    return data


def stock_cell(xy):
    return tuple(value // 32 + 1 for value in xy)


def check_source(trc, map_dir, coordinator):
    sys.path.insert(0, str(coordinator))
    from tools.extract.trc import parse_trc

    members = parse_trc(checked(
        trc, "57697f389d99953c30e3f431b72d94cc0f4e7fae0921f5d1e2c62218127e06b3"
    )).members
    assert members[0].name_bytes.rstrip(b"\0") == b"P01_S.MP3"
    assert [members[i].name_bytes.rstrip(b"\0") for i in (3, 9, 12, 13)] == [b"P_MAP", b"OBC", b"MAP1", b"MAP2"]
    width, height = struct.unpack_from("<2i", members[3].payload, 0x164)
    terrain = checked(map_dir / "terrain.bin", "9576f32d67fc786905a10b6fb2fb7cb63f69ee234941fc431869ba6fcd0dca6c")
    assert terrain[:12] == struct.pack("<4s4H", b"PWT1", width, height, 1, 1)
    assert len(terrain) == 12 + 8 * width * height
    for offset, member in ((12, 12), (16, 13)):
        converted = b"".join(terrain[i:i + 4] for i in range(offset, len(terrain), 8))
        source = members[member].payload
        assert converted == b"".join(source[y * 1024:y * 1024 + 4 * width] for y in range(height))
    checked(map_dir / "map.bin", "f6f13073a39c9cb6cf2d3d6ef8579b79cc0ca9d36ea58a36708505030288c570")
    obc = members[9].payload
    yaml = (map_dir / "map.yaml").read_text(encoding="utf-8")
    starts = []
    for slot, offset in zip(SLOTS, STOCK_IDS, strict=True):
        assert struct.unpack_from("<2i", obc, offset) == (0, 0)
        xy = struct.unpack_from("<2i", obc, offset + 0xB8)
        x, y = stock_cell(xy)
        assert f"\tUnit{slot}: primitive-buildman\n\t\tOwner: Primitive\n\t\tLocation: {x},{y}\n" in yaml
        starts.append(xy)
    return starts


def stock_capture(fixture, starts):
    raw = checked(fixture, "9444dd09de577a0d4f946826a968e47ccf4e8318772ffa42c037982b9f1ba3a5", lf=True)
    run = json.loads(raw)["attempts"][0]
    assert run["name"] == "run41a_retry" and run["commands"] is None
    process = run["process"]
    assert process["image_sha256"] == STOCK_IMAGE and process["error"] is None
    assert process["trace_sha256"] == "0b6b85e8074260c4bfc5569126acc271fc32434f5cf3e46551a11c896eed4b47"
    assert run["capture"]["dropped"] == 0
    assert [e["kind"] for e in run["ui"]] == ["drag", "right"]
    assert run["ui"][1]["xy"] == [480, 405]
    selected = {r[1] for r in run["gui_receipts"] if r[0] == 156 and r[2] == 128}
    orders = {r[1]: r[5:7] for r in run["gui_receipts"] if r[0] == 159 and r[2] == 128 and r[4] == 21}
    assert selected == orders.keys() == set(STOCK_IDS)
    assert len({tuple(xy) for xy in orders.values()}) == 3
    samples = run["samples"]
    assert [tick for tick, _ in samples] == list(range(40, 1240))
    by_tick = {tick: {a[0]: a for a in actors} for tick, actors in samples}
    rows = [[actors[i] for i in STOCK_IDS] for actors in by_tick.values()]
    assert all(a[1:3] == [0, 0] for squad in rows for a in squad)
    assert [tuple(by_tick[158][i][9:11]) for i in STOCK_IDS] == starts
    assert all(by_tick[159][i][3] == 21 and by_tick[159][i][5:7] == orders[i] for i in STOCK_IDS)
    points = {tick: [actors[i][9:11] for i in STOCK_IDS] for tick, actors in by_tick.items()}
    provenance = {**process, "raw_probe_sha256": run["raw_probe_sha256"]}
    return points, [orders[i] for i in STOCK_IDS], provenance


def fresh_stock_capture(lane, starts, retained_points, retained_orders):
    folder = lane / "stock-5"
    launch, cleanup, target = (read_json(folder / f"{name}.json") for name in ("launch", "cleanup", "target"))
    assert launch["pid"] == cleanup["pid"] and launch["hwnd"] and launch["created_filetime"]
    assert launch["image_sha256"] == STOCK_IMAGE and cleanup["source_inventory_unchanged"] is True
    assert cleanup["process_exit"] is not None and read_json(folder / "errors.json") == []
    trace = json.loads(checked(
        folder / "trace.json", "ac935b65fbd62d6ba1d7be5476207b9b478e46738b7f4b696feab3cb464e9600"
    ))
    assert [row["tick"] for row in trace] == list(range(1, len(trace) + 1))
    assert all(row["scenario_after"] == {"campaign": 0, "mission": 0} for row in trace)
    by_tick = {row["tick"]: {a["offset"]: a for a in row["actors"]} for row in trace}
    assert all(set(actors) == set(STOCK_IDS) for actors in by_tick.values())
    assert all(a["type_candidate"] == a["owner_candidate"] == 0 for actors in by_tick.values() for a in actors.values())
    move = "dispatch_0x60_candidate"
    start = min(tick for tick, actors in by_tick.items() if any(a[move] == 21 for a in actors.values()))
    assert all(a[move] == 21 for a in by_tick[start].values())
    assert not trace[start - 2]["other_local_selected"]
    assert all(a["flags_0x08_candidate"] & 128 for a in by_tick[start - 1].values())
    orders = [by_tick[start][i]["route_target_0x6c_candidate"] for i in STOCK_IDS]
    assert orders == retained_orders
    assert target["client"] == [480, 405]
    world = tuple(a + b for a, b in zip(target["client"], target["camera"][:2], strict=True))
    assert list(world) == target["world"] and stock_cell(world) == TARGET
    inputs = read_json(folder / "inputs.json")
    x, y = target["client"]
    assert [i[2:] for i in inputs[-2:]] == [[0x204, 2, x | (y << 16)], [0x205, 0, x | (y << 16)]]
    assert inputs[-2][0] < start <= inputs[-1][0] + 5

    points = {tick: [[actors[i]["x_candidate"], actors[i]["y_candidate"]] for i in STOCK_IDS]
              for tick, actors in by_tick.items()}
    assert [tuple(xy) for xy in points[start - 1]] == starts
    done = [1 + max(t for t, actors in by_tick.items() if actors[i][move] == 21) for i in STOCK_IDS]
    matched = sum(points[t] == retained_points[159 + t - start] for t in range(start, len(trace) + 1))
    intervals = [(b["received_ns"] - a["received_ns"]) / 1e6 for a, b in pairwise(trace)]
    assert len(intervals) >= 100 and 60 < statistics.median(intervals) < 80
    evidence = {
        "launch": launch, "target": target, "median_tick_ms": statistics.median(intervals),
        "matching_retained_position_ticks": matched, "post_order_samples": len(trace) - start + 1,
    }
    return points, start, done, evidence


def replay_orders(data):
    """Read the client packet containing P01's recorded selection and Move orders."""
    offset = 5269
    client, length, frame = struct.unpack_from("<iii", data, offset)
    assert (client, frame) == (0, 21)
    packet = data[offset + 12:offset + 8 + length]
    header = b"\xff\x0bCreateGroup\x82\0"
    assert packet.startswith(header)
    size, count = struct.unpack_from("<II", packet, len(header))
    assert (size, count) == (4, 3)
    start = len(header) + 8
    group = struct.unpack_from("<3I", packet, start)
    orders = packet[start + 12:]
    assert len(orders) == 3 * 18
    targets = {}
    for i in range(0, len(orders), 18):
        order = orders[i:i + 18]
        assert order[:8] == b"\xff\x04Move\xc1\0"
        actor, target_type, cell, subcell = struct.unpack_from("<IBIB", order, 8)
        assert target_type == 2 and cell & 0xFF == 0 and subcell == 0
        targets[actor] = (cell >> 20, (cell >> 8) & 0xFFF)
    assert set(group) == targets.keys() == set(OPENPW_IDS)
    assert set(targets.values()) == {TARGET}
    return frame, targets


def openpw_capture(lane, game, starts, replay):
    folder = lane / "openpw-3"
    launch, window, cleanup, inputs = (
        read_json(folder / f"{name}.json") for name in ("launch", "window", "cleanup", "inputs")
    )
    assert window["pid"] == cleanup["pid"] and window["hwnd"] and cleanup["process_exit"] is not None
    assert Path(launch["command"][0]).resolve() == (game / "OpenPW.exe").resolve()
    assert launch["env"]["OPENPW_UI_LOCALE"] == "ru"
    raw = checked(folder / "trace.ndjson", "be93c316195d9a53221e2e0b76f5f9fa129118b416926ff8d597adcef02eaefa")
    trace = [json.loads(line) for line in raw.splitlines()]
    assert [row["tick"] for row in trace] == list(range(len(trace)))
    assert all(
        row["pid"] == window["pid"] and row["timestep"] == 36 and not row["paused"]
        and row["map"] == "f5ce4948a06a3411f59e9a876c001d679d48508f" for row in trace
    )
    assert all([(a["slot"], a["id"]) for a in row["actors"]] == list(zip(
        (f"Unit{slot}" for slot in SLOTS), OPENPW_IDS, strict=True
    )) for row in trace)
    assert all(a["active"] and a["type"] == "primitive-buildman" and a["terrainSpeed"] == 80
               for row in trace for a in row["actors"])
    assert [tuple(a["cell"]) for a in trace[0]["actors"]] == [stock_cell(xy) for xy in starts]
    assert all(a["xy"] == [v * 1024 + 512 for v in a["cell"]] for a in trace[0]["actors"])
    raw = checked(replay, "3429ccd9cb94db935920b6548479cff7ac4152a3435d86df7afbfc366c29502e")
    frame, targets = replay_orders(raw)
    assert [i[2] for i in inputs[-2:]] == [0x204, 0x205]
    for tick, _, _, _, pixel in inputs[-2:]:
        assert trace[tick]["target"] == {"screen": pixel, "cell": list(TARGET)}
        assert trace[tick]["selected"] == sorted(targets)
    assert all(a["activity"] is None for a in trace[45]["actors"])
    assert all(a["activity"] == "Move" for a in trace[46]["actors"])
    assert all(tuple(a["cell"]) == TARGET for a in trace[-1]["actors"])
    points = {row["tick"]: [a["xy"] for a in row["actors"]] for row in trace}
    done = [1 + max(row["tick"] for row in trace if row["actors"][i]["activity"] == "Move") for i in range(3)]
    return points, done, {"window": window, "launch": launch, "frame": frame, "targets": targets}


def spacing(points):
    pairs = [math.dist(a, b) for a, b in combinations(points, 2)]
    return {"min": min(pairs), "mean": statistics.mean(pairs), "max": max(pairs), "pairs": pairs}


def measure(points, start, done, tick_seconds, units_per_cell, border=0):
    before = start - 1
    steps = range(start, max(points) + 1)
    positions = {tick: [[v / units_per_cell + border for v in xy] for xy in squad]
                 for tick, squad in points.items() if tick >= before}
    arrivals = []
    units = {}
    for i, (slot, end) in enumerate(zip(SLOTS, done, strict=True)):
        lengths = {t: math.dist(positions[t - 1][i], positions[t][i]) for t in steps}
        moves = [t for t, distance in lengths.items() if distance]
        first, last = moves[0], moves[-1]
        assert max(points) - last >= 30, f"Unit{slot} lacks a stationary tail"
        assert first <= end
        arrivals.append(last)
        path = sum(lengths.values())
        units[f"Unit{slot}"] = {
            "first_displacement_tick": first, "last_displacement_tick": last,
            "order_completion_tick": end, "path_cells": path,
            "travel_cells_per_second": path / ((last - first + 1) * tick_seconds),
            "moving_ticks_cells_per_second": path / (len(moves) * tick_seconds),
            "arrival_seconds": (last - before) * tick_seconds,
        }
    mid = (before + max(arrivals)) // 2
    snapshots = {name: {"tick": t, "xy_cells": positions[t], "spacing_cells": spacing(positions[t])}
                 for name, t in (("start", before), ("midpoint", mid), ("settled", max(arrivals)))}
    max_gap = max(spacing(positions[t])["max"] for t in range(before, max(arrivals) + 1))
    speeds = [row["travel_cells_per_second"] for row in units.values()]
    return {
        "tick_seconds": tick_seconds, "units": units, "snapshots": snapshots,
        "peak_pair_gap_cells": max_gap, "travel_speed_spread_cells_per_second": max(speeds) - min(speeds),
        "arrival_spread_seconds": (max(arrivals) - min(arrivals)) * tick_seconds,
        "order_completion_spread_seconds": (max(done) - min(done)) * tick_seconds,
    }


def compare(lane, coordinator, game, stock):
    coord_runtime = coordinator / ".runtime/coordinator"
    staging = coord_runtime / "tick1356-20261206/release-staging.json"
    release = json.loads(checked(staging, "dc23860f894da5e2b16e3592b1e6cde0c46592e7925935ebfc8a3e739c4e719b"))
    assert {key: release[key] for key in PINS} == PINS
    backlog = coord_runtime / "tick1374-20261206/operator-backlog-post-v05.md"
    wave0 = coord_runtime / "tick1371-20261206/coverage.json"
    checked(backlog, "ab634612f22a6c9ff5c4a55495471ed350872d64a6f9487ca14e391794d0db4d")
    checked(wave0, "ab99d5e81d209f918f243d948d0c6d69e5d944a320ee10cd7cf3c3c5f3ba56be")
    package = "OpenPW-v0.5-RU-x64-winportable.zip"
    archive = Path(release["release_directory"]) / package
    checked(archive, release["assets"][package]["sha256"])
    assert (game / "VERSION").read_text().strip() == PINS["engine"]
    with zipfile.ZipFile(archive) as zipped:
        for name in ("VERSION", "OpenPW.exe", "OpenRA.Game.dll", "OpenRA.Mods.Common.dll", "OpenRA.Mods.Pw.dll"):
            assert (game / name).read_bytes() == zipped.read(f"OpenPW/game/{name}"), name

    trc = stock / "Jw2_06.trc"
    stock_exe = stock / "Pw.exe"
    checked(stock_exe, "11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5")
    map_dir = game / "Support/Content/pw/maps/primitive-01"
    starts = check_source(trc, map_dir, coordinator)
    fixture = coordinator / "tests/data/movement_run41_crowd_oracle.json"
    retained_points, stock_orders, retained_process = stock_capture(fixture, starts)
    stock_points, stock_start, stock_done, stock_evidence = fresh_stock_capture(
        lane, starts, retained_points, stock_orders
    )
    stock_copy = Path(stock_evidence["launch"]["image"])
    assert file_sha256(stock_copy) == STOCK_IMAGE
    assert file_sha256(stock_copy.with_name(trc.name)) == file_sha256(trc)
    replay, = (lane / "openpw-3/replays").glob("*.orarep")
    openpw_points, openpw_done, openpw_orders = openpw_capture(lane, game, starts, replay)

    artifacts = [staging, backlog, wave0, archive, trc, stock_exe, stock_copy, fixture, replay, Path(__file__).resolve()]
    artifacts.extend(map_dir / name for name in ("terrain.bin", "map.bin", "map.yaml", "mission.lua"))
    artifacts.extend(lane / name for name in ("StartupHook.cs", "OpenPwProbe.csproj", "stock.py", "openpw.py", "conversion.log"))
    for attempt in ("stock-4", "stock-5", "openpw-3"):
        artifacts.extend(sorted(p for p in (lane / attempt).iterdir() if p.is_file()))
    artifacts.extend(lane / attempt / "cleanup.json" for attempt in ("stock-1", "stock-2", "stock-3", "openpw-2"))
    artifacts.append(lane / "openpw-1/child-cleanup.json")
    return {
        "result": MARKER, "task": "OPW-40g", "tick": 1374, "backlog_item": 23,
        "release": "v0.5-RU", **PINS, "map": "primitive-01", "slots": SLOTS,
        "stock_offsets": STOCK_IDS, "stock_start_pixels": starts, "openpw_click_cell": TARGET,
        "stock_retained_reference": retained_process, "stock_capture": stock_evidence,
        "stock_formation_targets_pixels": stock_orders, "openpw_order_evidence": openpw_orders,
        "stock": measure(stock_points, stock_start, stock_done, 0.071, 32, 1),
        "openpw": measure(openpw_points, 46, openpw_done, 0.036, 1024),
        "scope": {
            "stock_movement": "Fresh stock-5 GUI movement, cross-checked against retained run41a_retry.",
            "excluded_attempts": "Stock attempts 1–3 lack accepted moves, stock-4 ends during movement, and two earlier OpenPW attempts ended before movement.",
            "speed_matching": "Three identical BuildMen measure same-type travel-speed spread on this route.",
            "acceptance": "The worker marker verifies the measurement; coordinator delivery replay and authentication remain.",
        },
        "artifacts_sha256": {p.resolve().as_posix(): file_sha256(p) for p in artifacts},
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("lane", "coordinator", "game", "stock"):
        parser.add_argument(f"--{name}", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    if not __debug__:
        parser.error("run with assertions enabled")
    receipt = compare(args.lane, args.coordinator, args.game, args.stock)
    temporary = args.output.with_suffix(".json.tmp")
    temporary.write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
    temporary.replace(args.output)
    print(MARKER)


if __name__ == "__main__":
    main()
