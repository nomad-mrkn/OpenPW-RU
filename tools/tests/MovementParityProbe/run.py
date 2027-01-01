#!/usr/bin/env python3
"""Deterministic headless movement/group-arrival harness (W1-02).

Runs real OpenPW processes with Game.Platform=Null, Launch.Uncapped=true and Launch.Seed=45 on
stock maps (primitive-01, 2-one-vs-one, 4-the-x-cross, plus the installer-built pathing-test on
2-one-vs-one). A DOTNET_STARTUP_HOOKS probe samples positions once per world tick and issues real
orders through world.IssueOrder, so the engine writes .orarep replays under each run's Engine.ReplayDir.

All outputs (hook build, traces, order logs, replays, logs, summary) go under --out. Nothing is written
outside --out and the supplied support profiles (which must already exist and live on D:).
"""

import argparse
import concurrent.futures
import csv
import hashlib
import itertools
import json
import math
import os
import re
import struct
import subprocess
import sys
from pathlib import Path

STOCK_FIXTURE_SHA256_LF = "9444dd09de577a0d4f946826a968e47ccf4e8318772ffa42c037982b9f1ba3a5"
STOCK_IMAGE_SHA256 = "4c7fb83f7ca1ff7c90e8cf0b00e4034a47c59148d3d75febbf81d56e089162cc"
STOCK_DT = 0.071
OPW_DT = 0.036
FINAL_STATE = re.compile(r"Final state: world tick (\d+), sync hash (-?\d+)")


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def parse_map_actors(map_yaml):
    """Return {actor_key: (type, x, y)} for placed actors in a converted map.yaml."""
    out = {}
    cur = None
    for line in map_yaml.read_text(encoding="utf-8").splitlines():
        m = re.match(r"^\t([A-Za-z0-9_]+): ([^\s]+)\s*$", line)
        if m:
            cur = m.group(1)
            out[cur] = [m.group(2), None, None]
            continue
        m = re.match(r"^\t\tLocation: (-?\d+),(-?\d+)\s*$", line)
        if m and cur is not None and out[cur][1] is None:
            out[cur][1] = int(m.group(1))
            out[cur][2] = int(m.group(2))
    return out


def load_terrain_map1(map_dir):
    data = (map_dir / "terrain.bin").read_bytes()
    magic, w, h, _, _ = struct.unpack_from("<4s4H", data, 0)
    assert magic == b"PWT1"
    assert len(data) == 12 + 8 * w * h
    map1 = [struct.unpack_from("<I", data, 12 + 8 * i)[0] for i in range(w * h)]
    return w, h, map1


def find_cross_cells(map_dir):
    """Deterministic clear start and target cells (OpenPW CPos including border=1) on 4-the-x-cross."""
    w, h, map1 = load_terrain_map1(map_dir)
    actors = parse_map_actors(map_dir / "map.yaml")
    occupied = [(x - 1, y - 1) for (_, x, y) in actors.values() if x is not None]

    def walkable(ox, oy):
        return 0 <= ox < w and 0 <= oy < h and bool(map1[oy * w + ox] & 0x20000000)

    def block_ok(ox, oy, bw=4, bh=2):
        for y in range(oy - 1, oy + bh + 1):
            for x in range(ox - 1, ox + bw + 1):
                if not walkable(x, y):
                    return False
        for ax, ay in occupied:
            if ox - 2 <= ax <= ox + bw + 2 and oy - 2 <= ay <= oy + bh + 2:
                return False
        return True

    # Connected components on stock walkable bit so start and target share a terrain route.
    from collections import deque
    comp = [-1] * (w * h)
    sizes = []
    for i in range(w * h):
        if walkable(i % w, i // w) and comp[i] < 0:
            cid = len(sizes)
            q = deque([i])
            comp[i] = cid
            n = 0
            while q:
                cur = q.popleft()
                n += 1
                x, y = cur % w, cur // w
                for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
                    if 0 <= nx < w and 0 <= ny < h:
                        ni = ny * w + nx
                        if walkable(nx, ny) and comp[ni] < 0:
                            comp[ni] = cid
                            q.append(ni)
            sizes.append(n)
    main_comp = max(range(len(sizes)), key=lambda c: sizes[c])

    candidates = []
    for oy in range(8, h - 10):
        for ox in range(8, w - 24):
            if comp[oy * w + ox] == main_comp and block_ok(ox, oy):
                candidates.append((ox, oy))
    assert candidates, "no clear start block in main component on 4-the-x-cross"
    start = candidates[len(candidates) // 2]
    target = None
    best_d = None
    for cand in candidates:
        d = math.hypot(cand[0] - start[0], cand[1] - start[1])
        if 12.0 <= d <= 24.0 and (best_d is None or d < best_d):
            target = cand
            best_d = d
    assert target is not None, "no reachable clear target block found on 4-the-x-cross"
    spawn_cells = [[start[0] + 1 + i % 4, start[1] + 1 + i // 4] for i in range(8)]
    target_cell = [target[0] + 1, target[1] + 1]
    return spawn_cells, target_cell


def load_stock_fixture(path):
    raw = path.read_bytes()
    assert sha256(raw.replace(b"\r\n", b"\n")) == STOCK_FIXTURE_SHA256_LF, "stock fixture SHA-256 mismatch"
    data = json.loads(raw)
    for a in data["attempts"]:
        assert a["process"]["image_sha256"] == STOCK_IMAGE_SHA256
    return data


def build_specs(support_en, stock_data):
    p01_dir = support_en / "Content/pw/maps/primitive-01"
    p01_actors = parse_map_actors(p01_dir / "map.yaml")
    cross_dir = support_en / "Content/pw/maps/4-the-x-cross"
    cross_spawns, cross_target = find_cross_cells(cross_dir)
    two_dir = support_en / "Content/pw/maps/2-one-vs-one"

    specs = {}

    def p01_named_from_offsets(offsets):
        units = []
        for off in offsets:
            slot = off // 464
            key = f"Unit{slot}"
            typ, x, y = p01_actors[key]
            units.append({"key": key, "type": typ, "cell": {"x": x, "y": y}, "stock_id": off})
        return units

    a = stock_data["attempts"][0]
    # IDs in stock order [25520, 17632, 16240] = Unit55, Unit38, Unit35 (OpenPW ActorID ascending).
    ids_a = a["ids"]
    units_a = p01_named_from_offsets(ids_a)
    # Stock positions at tick 158 (before the move order enters dispatch 21 at tick 159).
    s158 = {r[0]: r for t, rows in a["samples"] if t == 158 for r in rows}
    units_a_al = []
    for u in units_a:
        v = dict(u)
        r = s158[u["stock_id"]]
        v["stock_pos"] = [r[9], r[10]]
        units_a_al.append(v)

    click_sx, click_sy = 2419, 2624
    specs["p01-gui3"] = {
        "map": "primitive-01",
        "setup": "named",
        "units": units_a,
        "owner": "Primitive",
        "events": [{"kind": "gui_right", "rel_w": 8, "world_px_x": click_sx + 32, "world_px_y": click_sy + 32}],
        "duration_world_ticks": 1000,
        "stock_ref": {"attempt": 0, "mode": "gui", "time_origin_stock": 155, "order_t_rel": 4, "max_orig": 400},
    }
    specs["p01-gui3-aligned"] = {
        "map": "primitive-01",
        "setup": "named",
        "units": units_a_al,
        "owner": "Primitive",
        "events": [{"kind": "gui_right", "rel_w": 8, "world_px_x": click_sx + 32, "world_px_y": click_sy + 32}],
        "duration_world_ticks": 1000,
        "stock_ref": {"attempt": 0, "mode": "gui", "time_origin_stock": 155, "order_t_rel": 4, "max_orig": 400},
    }

    # Run 41 B, C, D: guarded individual Move orders to exact stock pixel targets, starts aligned to stock.
    for key, idx, name in (("run41b", 1, "p01-shared6"), ("run41c_retry", 2, "p01-neck3"), ("run41d", 3, "p01-redirect")):
        att = stock_data["attempts"][idx]
        cmds = att["commands"]["commands"]
        base_tick = min(c["tick"] for c in cmds) - 1
        offsets = []
        for c in cmds:
            if c["offset"] not in offsets:
                offsets.append(c["offset"])
        units = p01_named_from_offsets(offsets)
        for u in units:
            c0 = next(c for c in cmds if c["offset"] == u["stock_id"])
            u["stock_pos"] = c0["position"]
        events = []
        for c in cmds:
            ui = offsets.index(c["offset"])
            events.append({
                "kind": "order_move",
                "rel_w": 2 * (c["tick"] - base_tick),
                "unit_indices": [ui],
                "px_x": c["destination"][0],
                "px_y": c["destination"][1],
            })
        last_stock_t = att["samples"][-1][0]
        dur_w = min(2 * (last_stock_t - base_tick), 1000)
        specs[name] = {
            "map": "primitive-01",
            "setup": "named",
            "units": units,
            "owner": "Primitive",
            "events": events,
            "duration_world_ticks": dur_w,
            "stock_ref": {"attempt": idx, "mode": "orders", "time_origin_stock": base_tick, "order_t_rel": 0, "max_orig": dur_w // 2},
        }

    # pathing-test unmodified (built on stock 2-one-vs-one): pure observation of its own Lua group move.
    specs["pathing-observe"] = {
        "map": "pathing-test",
        "setup": "find",
        "owner_name": "Group",
        "spawn_type": "primitive-powerman",
        "init_world_tick": 3,
        "events": [],
        "duration_world_ticks": 1200,
    }

    # 2-one-vs-one stock skirmish map: same ramp scenario driven by (a) real group right click and (b) per-unit Move orders.
    ramp_spawns = [[29 + i % 4, 23 + i // 4] for i in range(12)]
    for name, kind in (("ramp-gui12", "gui_right"), ("ramp-order12", "order_move")):
        if kind == "gui_right":
            ev = [{"kind": "gui_right", "rel_w": 8, "world_px_x": 22 * 32 + 16, "world_px_y": 15 * 32 + 16}]
        else:
            ev = [{"kind": "order_move", "rel_w": 8, "cell_x": 22, "cell_y": 15, "unit_indices": list(range(12))}]
        specs[name] = {
            "map": "2-one-vs-one",
            "clear_mobile": True,
            "explore_all": True,
            "setup": "spawn",
            "spawn_type": "primitive-powerman",
            "spawn_cells": ramp_spawns,
            "events": ev,
            "duration_world_ticks": 1200,
            "order_t_rel": 4,
        }

    # Third stock map 4-the-x-cross: mixed-speed group right-click (4 Powermen + 4 Soldiers).
    specs["cross-mixed8"] = {
        "map": "4-the-x-cross",
        "clear_mobile": True,
        "explore_all": True,
        "setup": "spawn",
        "spawn_type": "primitive-powerman",
        "spawn_types": ["primitive-powerman"] * 4 + ["primitive-soldier"] * 4,
        "spawn_cells": cross_spawns,
        "events": [{
            "kind": "gui_right",
            "rel_w": 8,
            "world_px_x": cross_target[0] * 32 + 16,
            "world_px_y": cross_target[1] * 32 + 16,
        }],
        "duration_world_ticks": 1200,
        "order_t_rel": 4,
    }
    return specs


def series_from_trace(trace_path):
    by_unit = {}
    with trace_path.open(newline="", encoding="utf-8") as f:
        for row in csv.DictReader(f):
            relw = int(row["rel_world_tick"])
            if relw % 2 != 0:
                continue
            aid = int(row["actor_id"])
            by_unit.setdefault(aid, []).append({
                "t_rel": relw // 2,
                "x": float(row["stock_px_x"]),
                "y": float(row["stock_px_y"]),
                "idle": row["is_idle"] == "1",
                "cell": (int(row["cell_x"]), int(row["cell_y"])),
                "activity": row["activity"],
                "striding": row["striding"] == "1",
            })
    for aid in by_unit:
        by_unit[aid].sort(key=lambda r: r["t_rel"])
    return by_unit


def series_from_stock(attempt, ids, time_origin_stock):
    by_unit = {sid: [] for sid in ids}
    for t, rows in attempt["samples"]:
        rel = t - time_origin_stock
        by_id = {r[0]: r for r in rows}
        for sid in ids:
            r = by_id.get(sid)
            if r is None:
                continue
            by_unit[sid].append({
                "t_rel": rel,
                "x": float(r[9]),
                "y": float(r[10]),
                "idle": r[3] == 1,
                "state": r[3],
            })
    return by_unit


def compute_metrics(by_unit, unit_ids, order_t_rel, max_orig, stationary=30):
    # Sample window [order_t_rel, order_t_rel + max_orig], positions indexed by t_rel - order_t_rel.
    per = {}
    for uid in unit_ids:
        rows = [r for r in by_unit[uid] if order_t_rel <= r["t_rel"] <= order_t_rel + max_orig]
        if len(rows) < 10:
            continue
        # Deduplicate t_rel keeping last sample of that original tick
        dedup = {}
        for r in rows:
            dedup[r["t_rel"]] = r
        ts = sorted(dedup)
        pos = {t: (dedup[t]["x"], dedup[t]["y"]) for t in ts}
        t_end = ts[-1]
        start_pos = pos[ts[0]]
        # first movement tick relative to order_t_rel
        first_move = None
        last_change = None
        for t in ts:
            prev_t = t - 1
            if prev_t in pos and pos[t] != pos[prev_t]:
                if first_move is None:
                    first_move = t - order_t_rel
                last_change = t - order_t_rel
        if first_move is None:
            first_move = 0
            last_change = 0
        tail_stationary = (t_end - order_t_rel) - last_change >= stationary

        # continuous idle completion (position-independent)
        idle_start = None
        complete_t = None
        for t in ts:
            if dedup[t]["idle"]:
                if idle_start is None:
                    idle_start = t
                if (t - idle_start) >= stationary:
                    complete_t = idle_start - order_t_rel
                    break
            else:
                idle_start = None

        # Path length over [order_t_rel, last_change]
        path_len_px = 0.0
        prev = None
        for t in ts:
            if t - order_t_rel > (last_change if last_change else first_move):
                break
            p = pos[t]
            if prev is not None:
                path_len_px += math.hypot(p[0] - prev[0], p[1] - prev[1])
            prev = p

        end_pos = pos[t_end]
        sx, sy = end_pos[0] - start_pos[0], end_pos[1] - start_pos[1]
        straight_px = math.hypot(sx, sy)
        max_dev_px = 0.0
        for t in ts:
            if t - order_t_rel > last_change:
                break
            p = pos[t]
            if straight_px > 1e-6:
                # perpendicular distance from segment start->end_pos
                cross = abs((p[0] - start_pos[0]) * sy - (p[1] - start_pos[1]) * sx) / straight_px
            else:
                cross = math.hypot(p[0] - start_pos[0], p[1] - start_pos[1])
            max_dev_px = max(max_dev_px, cross)

        per[str(uid)] = {
            "first_move_rel_orig": first_move,
            "last_disp_rel_orig": last_change,
            "arrival_tail_ok": tail_stationary,
            "travel_span_orig": max(0, last_change - first_move),
            "idle_complete_rel_orig": complete_t,
            "path_cells_to_last_disp": path_len_px / 32.0,
            "straight_cells": straight_px / 32.0,
            "max_straight_dev_cells": max_dev_px / 32.0,
            "start_px": list(start_pos),
            "end_px": list(end_pos),
        }

    # Group metrics on a common time grid
    valid_ids = [uid for uid in unit_ids if str(uid) in per]
    by_t = {uid: {r["t_rel"]: r for r in by_unit[uid]} for uid in valid_ids}
    max_rel = (min(max_orig, min(max(by_t[uid]) for uid in valid_ids) - order_t_rel)) if valid_ids else 0
    pair_mean_series = []
    max_pair_series = []
    for tr in range(0, max(0, max_rel) + 1):
        t = order_t_rel + tr
        pts = []
        for uid in valid_ids:
            r = by_t[uid].get(t)
            if r is not None:
                pts.append((r["x"], r["y"]))
        if len(pts) == len(valid_ids) and len(pts) >= 2:
            ds = [math.hypot(a[0] - b[0], a[1] - b[1]) / 32.0 for a, b in itertools.combinations(pts, 2)]
            pair_mean_series.append((tr, sum(ds) / len(ds)))
            max_pair_series.append((tr, max(ds)))

    last_changes = [per[str(uid)]["last_disp_rel_orig"] for uid in valid_ids]
    completes = [per[str(uid)]["idle_complete_rel_orig"] for uid in valid_ids if per[str(uid)]["idle_complete_rel_orig"] is not None]
    return {
        "stationary_window_orig": stationary,
        "per_unit": per,
        "n_arrived_tail_ok": sum(1 for uid in valid_ids if per[str(uid)]["arrival_tail_ok"]),
        "n_units": len(valid_ids),
        "spread_last_disp_orig": (max(last_changes) - min(last_changes)) if last_changes else None,
        "spread_last_disp_s_stockscale": (max(last_changes) - min(last_changes)) * STOCK_DT if last_changes else None,
        "spread_idle_complete_orig": (max(completes) - min(completes)) if len(completes) == len(valid_ids) and completes else None,
        "initial_mean_pair_spacing_cells": pair_mean_series[0][1] if pair_mean_series else None,
        "peak_mean_pair_spacing_cells": max(v for _, v in pair_mean_series) if pair_mean_series else None,
        "settled_mean_pair_spacing_cells": pair_mean_series[-1][1] if pair_mean_series else None,
        "settled_max_pair_spacing_cells": max_pair_series[-1][1] if max_pair_series else None,
        "pair_mean_series": pair_mean_series,
    }


def compare_keyed(stock_by, stock_keys, opw_by, opw_keys, order_t_s, order_t_o, max_orig):
    # stock_keys[i] corresponds to opw_keys[i]
    def fm_map(by, keys, t0):
        res = {}
        for k in keys:
            rs = sorted([r for r in by[k] if t0 <= r["t_rel"] <= t0 + max_orig], key=lambda r: r["t_rel"])
            if not rs:
                res[k] = 0
                continue
            p0 = (rs[0]["x"], rs[0]["y"])
            res[k] = next((r["t_rel"] - t0 for r in rs if (r["x"], r["y"]) != p0), 0)
        return res

    for mode in ("order", "first_move"):
        diffs = []
        per_unit_err = {}
        for sk, ok in zip(stock_keys, opw_keys):
            ds_map = {r["t_rel"] - order_t_s: (r["x"], r["y"]) for r in stock_by[sk]}
            do_map = {r["t_rel"] - order_t_o: (r["x"], r["y"]) for r in opw_by[ok]}
            if mode == "first_move":
                off_s = fm_map(stock_by, [sk], order_t_s)[sk]
                off_o = fm_map(opw_by, [ok], order_t_o)[ok]
            else:
                off_s = off_o = 0
            errs = []
            near = 0
            cnt = 0
            for k in range(0, min(max_orig, 200)):
                ps = ds_map.get(k + off_s)
                po = do_map.get(k + off_o)
                if ps is None or po is None:
                    continue
                e = math.hypot(ps[0] - po[0], ps[1] - po[1])
                errs.append(e)
                near += 1 if e <= 32.0 else 0
                cnt += 1
            if errs:
                rmse_px = math.sqrt(sum(e * e for e in errs) / len(errs))
                per_unit_err[str(ok)] = {
                    "rmse_cells": rmse_px / 32.0,
                    "mean_err_cells": (sum(errs) / len(errs)) / 32.0,
                    "within_1cell_frac": near / cnt if cnt else None,
                    "ticks": cnt,
                }
                diffs.extend(errs)
        if mode == "order":
            out_order = {
                "overall_rmse_cells": (math.sqrt(sum(d * d for d in diffs) / len(diffs)) / 32.0) if diffs else None,
                "per_unit": per_unit_err,
            }
        else:
            out_fm = {
                "overall_rmse_cells": (math.sqrt(sum(d * d for d in diffs) / len(diffs)) / 32.0) if diffs else None,
                "per_unit": per_unit_err,
            }
    return {"align_order": out_order, "align_first_move": out_fm}


def run_one(args, probe_dll, name, spec, locale, repeat_idx):
    run_id = f"{name}.{locale}" + (f".r{repeat_idx}" if args.repeat > 1 else "")
    run_dir = args.out / "runs" / run_id
    run_dir.mkdir(parents=True, exist_ok=True)
    spec_path = run_dir / "scenario.json"
    spec_path.write_text(json.dumps(dict(spec, scenario=name), indent=2) + "\n", encoding="utf-8")

    support = (args.support_en if locale == "en" else args.support_ru).resolve()
    engine = (args.root / "engine").resolve()
    tmp_dir = args.out / "tmp" / run_id
    tmp_dir.mkdir(parents=True, exist_ok=True)
    logs_dir = run_dir / "logs"
    replays_dir = run_dir / "replays"
    logs_dir.mkdir(exist_ok=True)
    replays_dir.mkdir(exist_ok=True)

    exe = engine / "bin/OpenRA.exe"
    if os.name == "nt" and exe.is_file():
        cmd = [str(exe)]
    else:
        cmd = [str(Path(os.environ.get("DOTNET_ROOT", r"D:\PW\.tools\dotnet")) / "dotnet.exe"), str(engine / "bin" / "OpenRA.dll")]
    cmd += [
        "Game.Mod=pw",
        "Game.Platform=Null",
        "Launch.Uncapped=true",
        f"Launch.Seed={args.seed}",
        f"Launch.Map={spec['map']}",
        f"Engine.EngineDir={engine}",
        f"Engine.ModSearchPaths={args.root / 'mods'},{engine / 'mods'}",
        f"Engine.SupportDir={support}",
        f"Engine.LogDir={logs_dir}",
        f"Engine.ReplayDir={replays_dir}",
        "Graphics.Mode=Windowed",
        "Graphics.WindowedSize=1920,1080",
        "Game.FetchNews=false",
        "Game.EnableDiscordService=false",
        "Debug.CheckVersion=false",
        "Game.IntroductionPromptVersion=2",
        "Debug.SystemInformationVersionPrompt=999",
        "Server.AdvertiseOnline=false",
        "Server.AdvertiseOnLocalNetwork=false",
        "Server.DiscoverNatDevices=false",
        "Server.EnableGeoIP=false",
        "Server.QueryMapRepository=false",
        "Game.AllowDownloading=false",
        "Debug.SendSystemInformation=false",
        f"Launch.MaxTicks={spec.get('max_ticks', 20000)}",
    ]

    env = dict(os.environ)
    tmp_s = str(tmp_dir.resolve())
    env["TEMP"] = tmp_s
    env["TMP"] = tmp_s
    env["TMPDIR"] = tmp_s
    env["DOTNET_STARTUP_HOOKS"] = str(probe_dll.resolve())
    env["PW_MOV_SPEC"] = str(spec_path.resolve())
    env["PW_MOV_OUT"] = str(run_dir.resolve())
    env["OPENPW_UI_LOCALE"] = locale
    env["MOD_SEARCH_PATHS"] = f"{args.root / 'mods'},{args.root},{engine / 'mods'},{engine}"

    stdout_path = run_dir / "stdout.txt"
    stderr_path = run_dir / "stderr.txt"
    with stdout_path.open("w", encoding="utf-8") as out, stderr_path.open("w", encoding="utf-8") as err:
        proc = subprocess.run(cmd, cwd=str(engine), env=env, stdout=out, stderr=err, timeout=args.timeout, check=False)

    stdout_text = stdout_path.read_text(encoding="utf-8", errors="replace")
    finals = FINAL_STATE.findall(stdout_text)
    final_tick, final_hash = (finals[-1] if finals else (None, None))
    replays = sorted(str(p) for p in replays_dir.rglob("*.orarep"))
    result = {
        "run_id": run_id,
        "scenario": name,
        "map": spec["map"],
        "locale": locale,
        "repeat": repeat_idx,
        "seed": args.seed,
        "exit_code": proc.returncode,
        "final_tick": int(final_tick) if final_tick is not None else None,
        "final_sync_hash": int(final_hash) if final_hash is not None else None,
        "replays": replays,
        "output": str(run_dir),
    }

    trace_path = run_dir / "trace.csv"
    if trace_path.exists():
        result["trace_sha256"] = sha256(trace_path.read_bytes())
        opw_by = series_from_trace(trace_path)
        meta_path = run_dir / "meta.json"
        meta = json.loads(meta_path.read_text(encoding="utf-8")) if meta_path.exists() else {}
        result["meta"] = meta
        unit_ids = [u["actor_id"] for u in meta.get("units", [])] or sorted(opw_by.keys())

        order_t_rel = spec.get("order_t_rel", 4)
        metrics = compute_metrics(opw_by, unit_ids, order_t_rel, spec.get("stock_ref", {}).get("max_orig", 400))
        result["metrics"] = metrics

        sref = spec.get("stock_ref")
        if sref:
            att = args.stock_data["attempts"][sref["attempt"]]
            stock_ids = [u["stock_id"] for u in spec["units"]]
            stock_by = series_from_stock(att, stock_ids, sref["time_origin_stock"])
            sm = compute_metrics(stock_by, stock_ids, sref["order_t_rel"], sref["max_orig"])
            result["stock_metrics"] = sm
            result["paired"] = {
                "align_order": None,
                "compare": compare_keyed(
                    stock_by, stock_ids, opw_by, unit_ids,
                    sref["order_t_rel"], order_t_rel, sref["max_orig"]),
                "deltas": {
                    "spread_last_disp_orig": (metrics["spread_last_disp_orig"] - sm["spread_last_disp_orig"])
                    if metrics["spread_last_disp_orig"] is not None and sm["spread_last_disp_orig"] is not None else None,
                    "settled_mean_pair_spacing_cells": (metrics["settled_mean_pair_spacing_cells"] - sm["settled_mean_pair_spacing_cells"])
                    if metrics["settled_mean_pair_spacing_cells"] is not None and sm["settled_mean_pair_spacing_cells"] is not None else None,
                },
            }
    else:
        result["error"] = "trace.csv missing"

    (run_dir / "run_result.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[3])
    parser.add_argument("--support-en", type=Path)
    parser.add_argument("--support-ru", type=Path)
    parser.add_argument("--fixture", type=Path, default=Path(r"D:/PW/primitive-wars-goal/tests/data/movement_run41_crowd_oracle.json"))
    parser.add_argument("--locales", default="en,ru")
    parser.add_argument("--only", help="comma-separated scenario names")
    parser.add_argument("--seed", type=int, default=45)
    parser.add_argument("--repeat", type=int, default=1)
    parser.add_argument("--jobs", type=int, default=4)
    parser.add_argument("--timeout", type=int, default=300)
    parser.add_argument("--skip-build", action="store_true")
    parser.add_argument("--probe-dll", type=Path, help="existing probe DLL to use with --skip-build")
    args = parser.parse_args()

    args.root = args.root.resolve()
    args.out = args.out.resolve()
    args.out.mkdir(parents=True, exist_ok=True)
    if args.support_en is None:
        args.support_en = args.root / ".runtime/profile-en/OpenRA"
    if args.support_ru is None:
        args.support_ru = args.root / ".runtime/profile-ru/OpenRA"

    args.stock_data = load_stock_fixture(args.fixture)

    engine_bin = args.root / "engine/bin"
    probe_build = args.out / "hook"
    probe_dll = args.probe_dll.resolve() if args.probe_dll else probe_build / "MovementParityProbe.dll"
    if args.skip_build and not probe_dll.is_file():
        parser.error(f"--skip-build given but probe DLL missing: {probe_dll} (pass --probe-dll or omit --skip-build)")
    if not args.skip_build:
        cmd = [
            str(Path(os.environ.get("DOTNET_ROOT", r"D:\PW\.tools\dotnet")) / "dotnet.exe"),
            "build",
            str(args.root / "tools/tests/MovementParityProbe/MovementParityProbe.csproj"),
            "-c", "Release", "--nologo", "-v", "q", "-p:NuGetAudit=false",
            f"-p:EngineBin={engine_bin}",
            "-o", str(probe_build),
        ]
        env = dict(os.environ)
        tmp_s = str((args.out / "tmp/build").resolve())
        Path(tmp_s).mkdir(parents=True, exist_ok=True)
        env["TEMP"] = env["TMP"] = env["TMPDIR"] = tmp_s
        r = subprocess.run(cmd, cwd=str(args.root), env=env, capture_output=True, text=True, timeout=300)
        (args.out / "build.log").write_text(r.stdout + "\n" + r.stderr, encoding="utf-8")
        if r.returncode != 0:
            sys.exit(f"probe build failed (exit {r.returncode}); see {args.out / 'build.log'}")

    specs = build_specs(args.support_en, args.stock_data)
    if args.only:
        keep = set(args.only.split(","))
        specs = {k: v for k, v in specs.items() if k in keep}

    locales = args.locales.split(",")
    tasks = []
    for name, spec in specs.items():
        for loc in locales:
            for rep in range(1, args.repeat + 1):
                # pathing-test on RU: only if map exists in that support profile
                map_path = (args.support_en if loc == "en" else args.support_ru) / "Content/pw/maps" / spec["map"] / "map.yaml"
                if map_path.exists():
                    tasks.append((name, spec, loc, rep))

    results = []
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.jobs) as pool:
        futs = {pool.submit(run_one, args, probe_dll, *t): t for t in tasks}
        for fut in concurrent.futures.as_completed(futs):
            r = fut.result()
            results.append(r)
            m = r.get("metrics", {})
            print(f"{r['run_id']:32} exit={r['exit_code']} hash={r['final_sync_hash']} "
                  f"arrived={m.get('n_arrived_tail_ok')}/{m.get('n_units')} "
                  f"spread_last_disp={m.get('spread_last_disp_orig')} settled_sp={m.get('settled_mean_pair_spacing_cells')}", flush=True)

    # Determinism check across repeats per (scenario, locale)
    det = {}
    by_key = {}
    for r in results:
        by_key.setdefault((r["scenario"], r["locale"]), []).append(r)
    for (sc, loc), rs in sorted(by_key.items()):
        if len(rs) > 1:
            hashes = {r.get("final_sync_hash") for r in rs}
            traces = {r.get("trace_sha256") for r in rs}
            det[f"{sc}.{loc}"] = {
                "runs": len(rs),
                "sync_hash_equal": len(hashes) == 1,
                "trace_sha256_equal": len(traces) == 1,
                "sync_hashes": sorted(h for h in hashes if h is not None),
            }

    # EN vs RU comparison per scenario (first repeat)
    en_ru = {}
    for sc in specs:
        e = next((r for r in results if r["scenario"] == sc and r["locale"] == "en" and r["repeat"] == 1), None)
        r_ = next((r for r in results if r["scenario"] == sc and r["locale"] == "ru" and r["repeat"] == 1), None)
        if e and r_:
            en_ru[sc] = {
                "exit_codes": [e["exit_code"], r_["exit_code"]],
                "final_sync_hash_equal": e["final_sync_hash"] == r_["final_sync_hash"],
                "trace_sha256_equal": e.get("trace_sha256") == r_.get("trace_sha256"),
            }

    summary = {
        "seed": args.seed,
        "headless_flags": ["Game.Platform=Null", "Launch.Uncapped=true", f"Launch.Seed={args.seed}"],
        "stock_fixture": str(args.fixture.resolve()),
        "determinism": det,
        "en_vs_ru": en_ru,
        "runs": sorted(results, key=lambda r: r["run_id"]),
    }
    (args.out / "summary.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    print(f"Wrote {args.out / 'summary.json'} ({len(results)} runs)")
    bad = [r for r in results if r["exit_code"] != 0 or "error" in r]
    unstable = [name for name, pair in det.items()
                if not pair["sync_hash_equal"] or not pair["trace_sha256_equal"]]
    if unstable:
        print("Non-deterministic repeats:", ", ".join(unstable), file=sys.stderr)
    sys.exit(1 if bad or unstable else 0)


if __name__ == "__main__":
    main()
