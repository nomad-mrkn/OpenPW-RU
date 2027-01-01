"""Check the campaign AI tables and conversion against the original data.

Set OPW_PW_EXE and OPW_PW_EXE_RU to the pinned EN and RU builds for both table checks.
Set OPENPW_CAMPAIGN_CONVERTER_ROOT, OPW_CAMPAIGN_SOURCE and OPW_47I_DB for
the conversion check; the latter is the OPW-47i db/ directory.
"""

from __future__ import annotations

import collections
import json
import os
import struct
import subprocess
import sys
from pathlib import Path

import pefile
import pytest
import yaml

ROOT = Path(__file__).resolve().parents[1]
PW_HASH = "11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5"
PW_RU_HASH = "15c94cd5d377117983c564b0d1767a29528cd15a75731ee7abcb42b74c52f1d8"
RACES = ["primitive", "elf", "tyrano", "demon"]

# 47i Jw2_09 slots to the actor names the installer generates. Only unit slots 0..63 are needed here.
UNIT_NAMES = {
    0: "primitive-buildman", 1: "primitive-powerman", 2: "primitive-giant", 3: "primitive-soldier",
    4: "primitive-knight", 5: "primitive-revolver", 6: "primitive-bowmachine", 7: "primitive-squadron",
    8: "primitive-flattop", 9: "primitive-chief", 10: "primitive-powerman-shield-of-peace",
    11: "primitive-soldier-fire-arrow", 12: "primitive-soldier-venom-arrow",
    13: "primitive-knight-spear-of-justice", 14: "primitive-kalma", 16: "elf-wizard", 17: "elf-redelf",
    18: "elf-whiteelf", 19: "elf-ranger", 20: "elf-blueelf", 21: "elf-unicorn", 22: "elf-pixie",
    23: "elf-manaspread", 24: "elf-elfring", 25: "elf-dragon", 26: "elf-phoenix", 27: "elf-angelelf",
    32: "tyrano-dinos", 33: "tyrano-masos", 34: "tyrano-velocis", 35: "tyrano-twinvelocis",
    36: "tyrano-dilophos", 37: "tyrano-rhamphos", 38: "tyrano-twinrhamphos", 39: "tyrano-pteras",
    40: "tyrano-trices", 41: "tyrano-dsunguri", 42: "tyrano-eggthrower", 43: "tyrano-mutant",
    44: "tyrano-tyranos", 48: "demon-insect", 49: "demon-skeleton", 50: "demon-mudman",
    51: "demon-deatheye", 52: "demon-phantom", 53: "demon-gargoyle", 54: "demon-kelpa",
    55: "demon-warlock", 56: "demon-kingdemon", 57: "demon-darkbat", 58: "demon-devil",
    59: "demon-risezombie1", 60: "demon-risezombie2", 61: "demon-imp",
}


def pw_path(variable="OPW_PW_EXE", expected_hash=PW_HASH):
    path = os.environ.get(variable)
    if not path or not Path(path).is_file():
        pytest.skip(f"set {variable} to the pinned Pw.exe")
    import hashlib
    assert hashlib.sha256(Path(path).read_bytes()).hexdigest() == expected_hash
    return Path(path)


class PwExe:
    def __init__(self, path):
        self.pe = pefile.PE(str(path))
        self.base = self.pe.OPTIONAL_HEADER.ImageBase
        self.data = path.read_bytes()

    def i32(self, va, n):
        off = self.pe.get_offset_from_rva(va - self.base)
        return struct.unpack(f"<{n}i", self.data[off:off + 4 * n])

    def tiers(self):
        out = {}
        for name, base, stride in [("NO_BASE_UNIT", 0x5476F4, 4), ("NO_MIDDLE_UNIT", 0x547734, 6),
                                   ("NO_HIGH_UNIT", 0x547794, 4)]:
            rows = []
            for race in range(4):
                row = []
                for value in self.i32(base + race * stride * 4, stride):
                    if value == -1:
                        break
                    row.append(UNIT_NAMES[value])
                rows.append(row)
            out[name] = rows
        return out

    def counters(self):
        out = {}
        for ri, race in enumerate(RACES):
            for enemy in range(64):
                vals = self.i32(0x547B28 + ri * 0x600 + enemy * 0x18, 6)
                pairs = {UNIT_NAMES[vals[k]]: vals[k + 1] for k in (0, 2, 4) if vals[k] != -1}
                if pairs:
                    out.setdefault(race, {})[UNIT_NAMES[enemy]] = pairs
        return out

    def counter_attack_percents(self):
        out = {}
        for ri, race in enumerate(RACES):
            for enemy in range(64):
                a, b, c, d, e, f = self.i32(0x547B28 + ri * 0x600 + enemy * 0x18, 6)
                if e != -1 and f != d:
                    out.setdefault(race, {}).setdefault(UNIT_NAMES[enemy], {})[UNIT_NAMES[e]] = d
        return out


def load_rules(filename, trait):
    text = (ROOT / "mods/pw/rules" / filename).read_text(encoding="utf-8").replace("\t", "  ")
    return yaml.safe_load(text)["player"][trait]


@pytest.mark.parametrize("variable,expected_hash", [("OPW_PW_EXE", PW_HASH), ("OPW_PW_EXE_RU", PW_RU_HASH)], ids=["en", "ru"])
def test_campaign_ai_tables_match_pw_exe(variable, expected_hash):
    exe = PwExe(pw_path(variable, expected_hash))
    module = load_rules("campaign-ai.yaml", "PwCampaignBotModule@campaign")
    assault = load_rules("ai.yaml", "PwAssaultBotModule")
    assert "Counters" not in module
    assert assault["Counters"] == exe.counters()
    tiers = exe.tiers()
    for field, opcode in (("BaseUnits", "NO_BASE_UNIT"), ("MiddleUnits", "NO_MIDDLE_UNIT"), ("HighUnits", "NO_HIGH_UNIT")):
        assert {race: [unit.strip() for unit in units.split(",")] for race, units in assault[field].items()} == dict(zip(RACES, tiers[opcode]))
    assert module["CounterAttackPercents"] == exe.counter_attack_percents()
    assert module["Detectors"] == {RACES[i]: UNIT_NAMES[v] for i, v in enumerate(exe.i32(0x5477E4, 4))}
    def set_value(value):
        return {x.strip() for x in value.split(",")} if isinstance(value, str) else set(value)

    assert set_value(module["DetectorsAgainst"]) == {"demon-mudman"}
    siege = {RACES[i]: {UNIT_NAMES[exe.i32(0x549328 + i * 0x18, 1)[0]]: exe.i32(0x549328 + i * 0x18 + 4, 1)[0]}
             for i in range(4)}
    assert module["Siege"] == siege
    assert set_value(module["SiegeAgainst"]) == {"primitive-stonetower", "elf-bubble", "tyrano-ascomoid", "demon-volcano"}


def read_map(path):
    text = Path(path).read_text(encoding="utf-8")
    lines = text.splitlines()
    players = {}
    in_players = False
    current = None
    for line in lines:
        if line == "Players:":
            in_players = True
            continue
        if in_players:
            if line and not line.startswith("\t"):
                break
            if line.startswith("\tPlayerReference@"):
                current = {}
                players[line.split("@", 1)[1].rstrip(":")] = current
            elif line.startswith("\t\t") and current is not None and ":" in line:
                k, v = line.strip().split(":", 1)
                current[k] = v.strip()
    start = next(i for i, line in enumerate(lines) if line == "\t\tPwCampaignBotModule@campaign:")
    plan = {"Train": {}, "Settings": {}, "LaterTrain": {}, "Later": {}, "LaterAfter": {}, "Kept": {}}
    i = start + 1
    while i < len(lines) and lines[i].startswith("\t\t\t"):
        line = lines[i]
        key = line.strip().rstrip(":")
        if len(line) - len(line.lstrip("\t")) != 3 or key not in plan:
            i += 1
            continue
        field = key
        i += 1
        while i < len(lines) and lines[i].startswith("\t" * 4):
            raw = lines[i].strip()
            if field in ("LaterAfter", "Kept"):
                player, value = (x.strip() for x in raw.split(":", 1))
                plan[field][player] = int(value) if field == "LaterAfter" else [x.strip() for x in value.split(",")]
                i += 1
                continue
            player = raw.rstrip(":")
            i += 1
            values = {}
            while i < len(lines) and lines[i].startswith("\t" * 5):
                k, v = lines[i].strip().split(":", 1)
                values[k.strip()] = int(v.strip())
                i += 1
            plan[field][player] = values
    return players, {k: v for k, v in plan.items() if v}


def expected_campaign(db, tiers):
    campaign = json.loads((Path(db) / "campaign.json").read_text(encoding="utf-8"))
    scripts = {r["file"]: r["program"] for r in json.loads((Path(db) / "ai.json").read_text(encoding="utf-8"))}
    out = {}
    for mission in campaign:
        prefix, local = mission["mission"], mission["local"]
        slots = {p["id"]: p for p in mission["playerSlots"]}
        owners = sorted({p["owner"] for p in mission["placements"] if p.get("owner") is not None and p["owner"] <= 7} | {local})
        races = {o: RACES[slots[o]["race"]] for o in owners}
        names = {}
        for o in owners:
            name = races[o].capitalize()
            names[o] = f"{name}{o}" if name in names.values() else name
        team_slots = {s for t in mission["script"]["teams"] if t.get("flagByte", 0) != 0
                      for s in t.get("slots", []) if s != 0}
        plan = {"Train": {}, "Settings": {}, "LaterTrain": {}, "Later": {}, "LaterAfter": {}, "Kept": {}}
        for owner in owners:
            if owner == local:
                continue
            filename = f"{prefix}_{owner:02d}.txt" if prefix[0] in "PD" else f"{prefix}_{owner}.txt"
            blocks = collections.defaultdict(list)
            current = ""
            for line in scripts[filename]:
                if line["op"].startswith(":"):
                    current = line["op"][1:]
                else:
                    blocks[current].append(line)
            train, settings, later_train, later = {}, {}, {}, {}
            keep = False

            def apply(lines, target_train, target_settings):
                nonlocal keep
                for line in lines:
                    op, args = line["op"], line["args"]
                    if op in ("UNUSE_SCRIPT", "UNUSED_SCRIPT"):
                        target_settings["PASSIVE"] = 1
                    elif op == "UNUNSED_SCRIPT" or op == "END" or op.startswith("GO"):
                        pass
                    elif op == "ON_EXCEPT_TRIGGER_TEAM":
                        keep = True
                    elif op == "SET_UNIT_MAKE":
                        target_train[UNIT_NAMES[args[0]]] = args[1]
                    elif op.startswith("SET_") and op[4:] in tiers:
                        for unit in tiers[op[4:]][RACES.index(races[owner])]:
                            target_train[unit] = args[0]
                    elif op.startswith("SET_"):
                        target_settings[op[4:]] = args[0]
                    elif op.startswith("ADD_"):
                        target_settings[op] = args[0]
                        target_settings[op + "_MAX"] = args[1]
                    else:
                        raise AssertionError((filename, line))

            main = blocks[""]
            start = next((p for p in main if p["op"] == "GO_IF_UNDER_RELCNT"), None)
            after = next((p for p in main if p["op"] == "GO_IF_OVER_ATTCNT"), None)
            apply([p for p in main if not p["op"].startswith("GO") and p["op"] != "END"], train, settings)
            if start:
                apply(blocks[start["args"][0]], train, settings)
            if after:
                later_train = dict(train)
                apply(blocks[after["args"][0]], later_train, later)
            name = names[owner]
            if train:
                plan["Train"][name] = train
            if settings:
                plan["Settings"][name] = settings
            if after:
                if later_train:
                    plan["LaterTrain"][name] = later_train
                if later:
                    plan["Later"][name] = later
                plan["LaterAfter"][name] = after["args"][1]
            if keep:
                kept = [f"Unit{p['slot']}" for p in mission["placements"]
                        if p.get("owner") == owner and p["slot"] in team_slots]
                if kept:
                    plan["Kept"][name] = kept
        out[prefix] = {"owners": owners, "races": races, "names": names, "local": local,
                       "plan": {k: v for k, v in plan.items() if v}}
    return out


@pytest.fixture(scope="module")
def converted(tmp_path_factory):
    root = os.environ.get("OPENPW_CAMPAIGN_CONVERTER_ROOT")
    source = os.environ.get("OPW_CAMPAIGN_SOURCE")
    db = os.environ.get("OPW_47I_DB")
    if not root or not source or not db:
        pytest.skip("set OPENPW_CAMPAIGN_CONVERTER_ROOT, OPW_CAMPAIGN_SOURCE and OPW_47I_DB")
    root = Path(root).resolve()
    engine = root / "engine"
    dotnet = Path(os.environ.get("DOTNET_ROOT", Path(sys.executable).parents[2])) / ("dotnet.exe" if os.name == "nt" else "dotnet")
    output = tmp_path_factory.mktemp("campaign-ai")
    result = subprocess.run(
        [dotnet, engine / "bin/OpenRA.Utility.dll", "pw", "--install-assets", source, "--only", "campaign", "--out", output],
        cwd=engine, capture_output=True, text=True, encoding="utf-8", timeout=180, check=False,
        env=os.environ | {"ENGINE_DIR": str(engine),
                          "MOD_SEARCH_PATHS": f"{root / 'mods'},{engine / 'mods'}"})
    assert result.returncode == 0, result.stdout + result.stderr
    return output, db


def test_campaign_conversion_matches_47i_scripts(converted):
    output, db = converted
    expected = expected_campaign(db, PwExe(pw_path()).tiers())
    assert len(expected) == 48
    for prefix, want in sorted(expected.items()):
        folder = {"P": "primitive", "E": "elf", "T": "tyrano", "D": "demon"}[prefix[0]] + "-" + prefix[1:]
        players, plan = read_map(output / "maps" / folder / "map.yaml")
        assert plan == want["plan"], f"{prefix} AI rules"
        for owner in want["owners"]:
            name = want["names"][owner]
            assert players[name]["Faction"] == want["races"][owner], f"{prefix} {name} faction"
            assert ("Bot" in players[name]) == (owner != want["local"]), f"{prefix} {name} bot"
    # The two fixed regressions, stated directly.
    players, plan = read_map(output / "maps/tyrano-08/map.yaml")
    assert players["Tyrano2"]["Faction"] == "tyrano" and "Tyrano2" in plan["Train"]
    players, plan = read_map(output / "maps/demon-02/map.yaml")
    assert plan == {"Settings": {"Demon": {"PASSIVE": 1}}}
