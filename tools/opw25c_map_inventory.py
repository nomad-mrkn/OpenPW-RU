"""Inventory OPW-25c map packages and verify imported berry stock by source cell."""

import hashlib
import json
import re
import struct
from collections import Counter
from pathlib import Path, PurePosixPath
from zipfile import ZipFile

MARKER = "OPW25C_STAGE3A_MAP_INVENTORY PASS"
COORD = Path("D:/PW/primitive-wars-goal")
DERIVED = {
    "6-dino-hunting-fixed": "6-dino-hunting",
    "battle-four-ways": "4-four-ways",
    "bot-test": "4-the-x-cross",
    "pathing-test": "2-one-vs-one",
    **{f"battle-{pair}": "2-one-vs-one" for pair in (
        "primitive-demon", "primitive-elf", "primitive-tyrano", "demon-elf", "tyrano-demon", "tyrano-elf",
    )},
}
DEVELOPER = DERIVED.keys() - {"6-dino-hunting-fixed"}
RACES = {"P": "primitive", "E": "elf", "D": "demon", "T": "tyrano"}
INITIALIZER = re.compile(rb"^\t\tPwBerryAmount: (\d+)\n", re.MULTILINE)


def require(condition, message):
    if not condition:
        raise ValueError(message)


def sha(data):
    return hashlib.sha256(data).hexdigest()


def fingerprint(data):
    return {"bytes": len(data), "sha256": sha(data)}


def file_sha(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def dump(path, document):
    data = (json.dumps(document, sort_keys=True, indent=2, ensure_ascii=True) + "\n").encode()
    path.write_bytes(data)
    return sha(data)


def load(path):
    return json.loads(path.read_bytes())


def member_name(member):
    return member.name_bytes.partition(b"\0")[0].decode("ascii")


def decode_source(root, installed_pins, opw26, parse_trc):
    source_maps = {}
    prior_maps = {row["id"]: row for row in opw26["maps"]}

    def read_archive(relative):
        data = (root / relative).read_bytes()
        identity = fingerprint(data)
        require(identity == installed_pins[relative], f"installed input differs from tick 834: {relative} {identity}")
        return identity["sha256"], parse_trc(data).members

    def record(slug, source_id, relative, container_sha, member):
        require(slug not in source_maps, f"duplicate source output slug: {slug}")
        require(len(member.payload) == 256 * 256 * 4, f"unexpected MAP3 size: {source_id}")
        rows = [
            (i % 256, i // 256, (word >> 2) & 3, (word >> 12) & 0xFFFF, f"{word:08x}")
            for i, (word,) in enumerate(struct.iter_unpack("<I", member.payload)) if word & 0xF00 == 0x100
        ]
        counts = Counter((variant, amount) for _, _, variant, amount, _ in rows)
        source_maps[slug] = {
            "source_id": source_id, "container": relative, "container_sha256": container_sha,
            "map3_ordinal": member.index, "map3_sha256": sha(member.payload), "cells": rows,
            "opw26": {k: v for k, v in prior_maps[source_id].items() if k != "cells"},
            "counts": [[v, a, n] for (v, a), n in sorted(counts.items())],
        }

    relative = "Jw2_06.trc"
    container_sha, members = read_archive(relative)
    scenario = None
    for member in members:
        name = member_name(member).upper()
        if re.fullmatch(r"[PEDT]\d\d_S\.MP3", name):
            scenario = name[:3]
        if name == "MAP3":
            require(scenario is not None, f"campaign MAP3 outside scenario at ordinal {member.index}")
            record(f"{RACES[scenario[0]]}-{scenario[1:]}", scenario, relative, container_sha, member)
    campaign_count = len(source_maps)

    skirmish = sorted(p.relative_to(root).as_posix() for p in (root / "Maps").rglob("*") if p.suffix.lower() == ".jw2")
    require(set(skirmish) == {p for p in installed_pins if p.startswith("Maps/")}, "installed skirmish paths differ")
    for relative in skirmish:
        container_sha, members = read_archive(relative)
        sections = {member_name(m).upper(): m for m in members}
        title = sections["P_MAP"].payload[:0x20].partition(b"\0")[0].decode("cp949")
        slug = re.sub(r"[^a-z0-9]+", "-", title.lower()).strip("-")
        record(slug, relative, relative, container_sha, sections["MAP3"])

    require((campaign_count, len(skirmish)) == (48, 17), "expected 48 campaign and 17 skirmish sources")
    require({row["source_id"] for row in source_maps.values()} == prior_maps.keys(), "OPW-26 source identity set differs")
    return source_maps


def inventory(root):
    manifest = (root / "install-manifest.txt").read_bytes()
    declared = [line for line in manifest.decode().splitlines() if line.startswith(("maps/", "missions/"))]
    files = {
        path.relative_to(root).as_posix(): path
        for folder in ("maps", "missions") for path in (root / folder).rglob("*") if path.is_file()
    }
    require(sorted(files) == sorted(declared), f"map manifest and map files differ: {root}")
    paths, payloads, packages = {}, {}, {}
    for relative, path in sorted(files.items()):
        data = path.read_bytes()
        paths[relative] = fingerprint(data)
        if path.suffix.lower() not in {".oramap", ".zip"}:
            payloads[relative] = data
            if path.name == "map.yaml":
                require(path.parent.name not in packages, f"duplicate map package {relative}")
                packages[path.parent.name] = relative
            continue
        with ZipFile(path) as archive:
            names = [entry.filename for entry in archive.infolist() if not entry.is_dir()]
            require(len(set(names)) == len(names), f"duplicate ZIP member: {relative}")
            definitions = [name for name in names if PurePosixPath(name).name == "map.yaml"]
            require(len(definitions) == 1, f"expected one map.yaml in {relative}: {definitions}")
            slug = path.stem
            require(slug not in packages, f"duplicate map package {relative}")
            packages[slug] = f"{relative}!{definitions[0]}"
            for name in sorted(names):
                payloads[f"{relative}!{name}"] = archive.read(name)
    return {"paths": paths, "payloads": {p: fingerprint(data) for p, data in payloads.items()}, "maps": packages}, payloads


def berry_actors(data):
    actors, values = {}, []
    in_actors = False
    current = None
    for raw in data.decode("utf-8").splitlines():
        if raw and not raw[0].isspace():
            in_actors = raw == "Actors:"
            current = None
        if in_actors and (match := re.fullmatch(r"\t([^:\t]+): (\S+)", raw)):
            current, actor = match.groups()
            require(current not in actors, f"duplicate actor {current}")
            actors[current] = (actor, {})
        if raw.lstrip().startswith("PwBerryAmount:"):
            require(in_actors and current is not None and raw.startswith("\t\t"), f"misplaced initializer: {raw!r}")
        if not in_actors or current is None or not raw.startswith("\t\t"):
            continue
        key, _, value = raw[2:].partition(": ")
        if key in {"Location", "Owner", "PwBerryAmount"}:
            fields = actors[current][1]
            require(key not in fields, f"duplicate {key} on {current}")
            fields[key] = value
    for actor_id, (actor, fields) in actors.items():
        if not actor.startswith("berry-bush-"):
            require("PwBerryAmount" not in fields, f"initializer on non-bush actor {actor_id}: {actor}")
            continue
        variant = re.fullmatch(r"berry-bush-([0-3])", actor)
        location = re.fullmatch(r"(\d+),(\d+)", fields.get("Location", ""))
        amount = re.fullmatch(r"\d+", fields.get("PwBerryAmount", ""))
        require(variant and location and amount and fields.get("Owner") == "Neutral", f"invalid bush {actor_id}: {actor} {fields}")
        x, y = map(int, location.groups())
        values.append((x, y, int(variant[1]), int(amount[0])))
    return Counter(values)


def pair_changes(before, after):
    return {path: {"before": before.get(path), "after": after.get(path)}
            for path in sorted(before.keys() | after.keys()) if before.get(path) != after.get(path)}


def compare_mode(previous, current, previous_data, current_data):
    changes = {key: pair_changes(previous[key], current[key]) for key in ("paths", "payloads", "maps")}
    for path, pair in changes["payloads"].items():
        if path in previous_data and path in current_data and PurePosixPath(path.split("!", 1)[-1]).name == "map.yaml":
            stripped, count = INITIALIZER.subn(b"", current_data[path])
            pair["initializer_lines"] = count
            pair["only_berry_initializers"] = stripped == previous_data[path]
    return changes


def expected_actors(source):
    # The converter adds a one-tile border to the source grid.
    return Counter((x + 1, y + 1, variant, stock) for x, y, variant, stock, _ in source["cells"])


def compare_bushes(packages, data, source_maps):
    results = {}
    for slug, path in packages.items():
        source = source_maps[DERIVED.get(slug, slug)]
        expected = expected_actors(source)
        try:
            observed = berry_actors(data[path])
        except ValueError as error:
            raise ValueError(f"{source['source_id']} -> {path} ({sha(data[path])}): {error}") from error
        results[slug] = {
            "source_id": source["source_id"], "output": path, "output_sha256": sha(data[path]),
            "expected": expected.total(), "observed": observed.total(),
            "missing": sorted((cell, n) for cell, n in (expected - observed).items()),
            "extra": sorted((cell, n) for cell, n in (observed - expected).items()),
        }
    return results


def baseline_for(auth, fallback):
    retained = Path(auth["run"])
    try:
        require(file_sha(retained / "receipt.json") == auth["receiptSha256"], "tick 834 replay receipt hash differs")
    except PermissionError as error:
        return fallback, {"requested": str(retained), "used": str(fallback), "reason": str(error)}
    return retained, {"requested": str(retained), "used": str(retained)}


def validate(replay, expect):
    import sys

    sys.path.insert(0, str(COORD))
    from common import SOURCE, tick
    from tools.extract.trc import parse_trc

    expected_report = load(expect) if expect is not None else None
    auth_path = tick(834, "replay-authentication.json")
    opw26_path = tick(836, "replay-authentication.json")
    auth, opw26 = load(auth_path), load(opw26_path)
    require(auth["result"] == "TICK834_OPW25A_COORDINATOR_REPLAY PASS" and auth["invocation"]["exitCode"] == 0,
            "tick 834 authentication missing")
    require(auth["engine"] == replay.receipt["engine"] and auth["patches"] == replay.receipt["patches"],
            "effective OpenRA differs from tick 834")
    require(opw26["result"] == "TICK836_OPW26_COORDINATOR_REPLAY PASS", "tick 836 source authentication missing")
    worker = Path("D:/PW/primitive-wars-worktrees/codex-opw25a-converter-repin-830/.runtime/opw25a-converter-repin-830/run-nzc15htn")
    prior_root, custody = baseline_for(auth, worker)
    replay.receipt["baseline_custody"] = custody
    prior_pins = prior_root / "replacement-pins.json"
    require(file_sha(prior_pins) == auth["replacementPinsSha256"], "baseline replacement pins hash differs")
    source_counts = Path(opw26["replayReceipt"]).parents[1] / "map-counts.json"
    require(file_sha(source_counts) == opw26["sourceCountsSha256"], "OPW-26 source evidence pin mismatch")
    replay.receipt["map_references"] = {str(p): file_sha(p) for p in (auth_path, prior_pins, opw26_path, source_counts)}
    source_maps = decode_source(SOURCE, load(prior_pins)["installed_inputs"], load(source_counts), parse_trc)
    source_hash = dump(replay.out / "source-map3.json", source_maps)
    require(sum(len(row["cells"]) for row in source_maps.values()) == 3261, "expected 3,261 distinct source bushes")
    require(all(row["map3_sha256"] == row["opw26"]["map3_sha256"] and row["counts"] == row["opw26"]["counts"]
                and row["map3_ordinal"] == row["opw26"]["ordinal"] for row in source_maps.values()),
            "MAP3 identity or stock histogram differs from tick 836, see source-map3.json")
    require(all(row["container_sha256"] == row["opw26"]["container_sha256"]
                for row in source_maps.values() if row["container"].startswith("Maps/")),
            "skirmish container identity differs from tick 836, see source-map3.json")

    report = {"source_map3_sha256": source_hash, "modes": {}}
    current_modes = {}
    failures = []
    for mode in ("cli", "player"):
        baseline_inventory = prior_root / f"{mode}-inventory.json"
        pins = auth["modes"][mode]
        require(file_sha(baseline_inventory) == pins["inventory"], f"{mode} baseline inventory pin mismatch")
        prior, prior_data = inventory(prior_root / mode)
        records = {row["path"]: {k: row[k] for k in ("bytes", "sha256")}
                   for row in load(baseline_inventory)["records"] if row["path"].startswith(("maps/", "missions/"))}
        require(prior["paths"] == records, f"{mode} baseline bytes differ from authenticated inventory")
        current_root = getattr(replay, mode)
        current, current_data = inventory(current_root)
        manifest = file_sha(current_root / "install-manifest.txt")
        require(file_sha(prior_root / mode / "install-manifest.txt") == pins["manifest"], f"{mode} baseline manifest mismatch")
        mode_pins = {
            "baseline_full_inventory_sha256": pins["inventory"],
            "baseline_paths_and_payloads_sha256": dump(replay.out / f"{mode}-baseline-maps.json", prior),
            "new_paths_and_payloads_sha256": dump(replay.out / f"{mode}-maps.json", current),
            "baseline_manifest_sha256": pins["manifest"], "new_manifest_sha256": manifest,
        }
        current_modes[mode] = current
        changes = compare_mode(prior, current, prior_data, current_data)
        mode_pins["baseline_delta_sha256"] = dump(replay.out / f"{mode}-baseline-delta.json", changes)
        mode_pins["changed_physical_paths"] = len(changes["paths"])
        mode_pins["changed_payload_paths"] = len(changes["payloads"])
        mode_pins["initializer_only_yaml_paths"] = sum(v.get("only_berry_initializers", False) for v in changes["payloads"].values())

        expected_maps = source_maps.keys() | (DERIVED.keys() if mode == "cli" else {"6-dino-hunting-fixed"})
        if current["maps"].keys() != expected_maps:
            failures.append(f"{mode} map identity mismatch: {sorted(current['maps'].keys() ^ expected_maps)}")
        covered = {slug: path for slug, path in current["maps"].items() if slug in expected_maps}
        coverage = compare_bushes(covered, current_data, source_maps)
        mode_pins["stock_coverage_sha256"] = dump(replay.out / f"{mode}-stock.json", coverage)
        mode_pins["outputs"] = len(current["maps"])
        mode_pins["physical_files"] = len(current["paths"])
        mode_pins["payload_files"] = len(current["payloads"])
        mode_pins["primary_bushes"] = sum(v["observed"] for k, v in coverage.items() if k in source_maps)
        mode_pins["fixed_map_bushes"] = coverage.get("6-dino-hunting-fixed", {}).get("observed", 0)
        mode_pins["developer_map_bushes"] = sum(v["observed"] for k, v in coverage.items() if k in DEVELOPER)
        for slug, row in coverage.items():
            if row["missing"] or row["extra"]:
                failures.append(f"{mode} {slug}: {row}")
        if changes["maps"] or prior["paths"].keys() != current["paths"].keys():
            failures.append(f"{mode} baseline map paths differ, see {mode}-baseline-delta.json")
        if manifest != pins["manifest"]:
            failures.append(f"{mode} install manifest differs: {pins['manifest']} -> {manifest}")
        for path, pair in changes["payloads"].items():
            if not pair.get("only_berry_initializers", False):
                failures.append(f"{mode} non-initializer payload difference: {path} {pair}")
        report["modes"][mode] = mode_pins

    player, cli = (current_modes[mode] for mode in ("player", "cli"))
    cross_mode = {key: pair_changes(player[key], cli[key]) for key in ("paths", "payloads", "maps")}
    report["mode_delta_sha256"] = dump(replay.out / "player-to-cli-delta.json", cross_mode)
    report["cli_only_maps"] = sorted(cli["maps"].keys() - player["maps"].keys())
    if report["cli_only_maps"] != sorted(DEVELOPER):
        failures.append("unexpected CLI-only maps")
    for key, changes in cross_mode.items():
        for path, pair in changes.items():
            slug = path if key == "maps" else Path(path.split("!", 1)[0].split("/")[1]).stem
            if pair["before"] is not None or slug not in DEVELOPER:
                failures.append(f"unexpected mode {key} difference: {path} {pair}")
    report["failures"] = failures
    replay.receipt["map_pins_sha256"] = dump(replay.out / "map-pins.json", report)
    require(not failures, f"map comparison failed, see {replay.out / 'map-pins.json'}")
    if expect is not None:
        require(report == expected_report, f"map pins differ from worker: {expect}")
