#!/usr/bin/env python3
"""OPW-47k-lane-ai-skirmish static parity checks (stdlib only).

Run from the worktree root: python tools/tests/AiSkirmishParity/test_ai_skirmish_parity.py
Reads the sibling OPW-47i/47k artifacts under C:/Users/user/orca/workspaces/OpenPW-RU
(or OPW47I_ROOT / OPW47K_WORKTREE overrides) and the OpenPW rules/sources.
Use --raw-only with OPW47K_ORIGINALS_RU pointing to trc-ru to check the
original script and local rules without the historical export databases.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
SIBLINGS = ROOT.parent
OPW47I = Path(os.environ.get("OPW47I_ROOT", SIBLINGS / "codex-opw47i-stats-2345/.runtime/OPW-47i"))
ORIG_RU = Path(os.environ.get("OPW47K_ORIGINALS_RU", SIBLINGS / "opencode-opw47k-inv-2345/.runtime/originals/trc-ru"))


def check(cond, msg):
    if not cond:
        raise AssertionError(msg)


def parse_miniyaml(text):
    root = {"key": None, "value": "", "line": 0, "children": []}
    stack = [(-1, root)]
    for lineno, raw in enumerate(text.splitlines(), 1):
        if not raw.strip() or raw.lstrip().startswith("#"):
            continue
        indent = len(raw) - len(raw.lstrip("\t"))
        content = raw.strip()
        if ":" in content:
            key, value = content.split(":", 1)
            key, value = key.strip(), value.strip()
        else:
            key, value = content, ""
        if " #" in value:
            value = value.split(" #", 1)[0].rstrip()
        node = {"key": key, "value": value, "line": lineno, "children": []}
        while stack and stack[-1][0] >= indent:
            stack.pop()
        stack[-1][1]["children"].append(node)
        stack.append((indent, node))
    return root


def child(node, key):
    for c in node["children"]:
        if c["key"] == key:
            return c
    return None


def parse_raw_ai00(path):
    raw = path.read_bytes()
    text = raw.decode("cp949")
    prog = []
    for lineno, line in enumerate(text.splitlines(), 1):
        code = line.partition(";")[0].strip()
        if not code:
            continue
        words = code.split()
        args = []
        for w in words[1:]:
            try:
                args.append(int(w))
            except ValueError:
                args.append(w)
        prog.append({"line": lineno, "op": words[0], "args": args})
    return raw, prog


def check_exports(raw, raw_prog):
    # 1. OPW-47i AI DB + raw Ai_00 original.
    ai = json.loads((OPW47I / "db/ai.json").read_text(encoding="utf-8"))
    sources = json.loads((OPW47I / "db/sources.json").read_text(encoding="utf-8"))
    check(len(ai) == 385, "385 AI programs expected")
    check(len([e for e in ai if e["file"] == "Ai_00.txt"]) == 1, "one skirmish program")
    campaign = [e for e in ai if e["file"] != "Ai_00.txt"]
    check(len(campaign) == 384, "384 campaign programs expected")
    races = Counter(e["file"][0] for e in campaign)
    check(races == {"P": 96, "E": 96, "T": 96, "D": 96}, f"campaign races {races}")
    source_entry = sources["trc-ru/Jw2_14"]["entries"][0]
    check(source_entry["file"] == "Ai_00.txt", "Jw2_14 entry is Ai_00.txt")
    check(source_entry["sha256"] == hashlib.sha256(raw).hexdigest(), "Ai_00 raw sha matches 47i sources")
    ai00 = next(e for e in ai if e["file"] == "Ai_00.txt")["program"]
    check(ai00 == raw_prog, "47i Ai_00 program equals raw CP949 original parse")
    check_tables()


def check_script(raw_prog, raw):
    check(len(raw_prog) == 28, "28 Ai_00 instruction entries expected")
    ops = {x["op"] for x in raw_prog}
    check(len(ops) == 20, f"20 distinct Ai_00 opcodes expected, got {len(ops)}")
    text_md = (ROOT / "docs/formats/text.md").read_text(encoding="utf-8")
    for op in ops:
        if op.startswith(":") or op == "END":
            continue
        check(op in text_md, f"Ai_00 opcode {op} documented in text.md")
    # Ai_00 effective settings.
    def last_args(op):
        xs = [x for x in raw_prog if x["op"] == op]
        check(bool(xs), f"missing {op}")
        return xs[-1]["args"]
    check(last_args("SET_NO_BUILDER_BERY") == [250], "Ai_00 NO_BUILDER_BERY 250")
    check(last_args("SET_NO_SUPPLY_BY_UNIT") == [130], "Ai_00 NO_SUPPLY_BY_UNIT last 130")
    check(last_args("SET_DEFENSE_TOWER") == [0], "Ai_00 DEFENSE_TOWER 0")
    check(last_args("SET_ATTACK_COUNTER") == [8], "Ai_00 ATTACK_COUNTER 8")
    check(last_args("SET_HUNT") == [70], "Ai_00 HUNT 70")
    check(last_args("SET_ATTACK_MOVE") == [70], "Ai_00 ATTACK_MOVE 70")
    check(last_args("SET_DEFENSE_POS") == [15], "Ai_00 DEFENSE_POS 15")
    check(last_args("SET_NEW_BASE_BERY") == [10], "Ai_00 NEW_BASE_BERY 10")
    expansion = next(x for x in reversed(raw_prog) if x["op"] == "SET_NEW_BASE_BERY")
    comment = raw.decode("cp949").splitlines()[expansion["line"] - 1].partition(";")[2].strip()
    # The stock author describes preparation when 10% of berries remain.
    check(comment == "10%\ubca0\ub9ac\uac00 \ub0a8\uc73c\uba74 \ud655\uc7a5 \uc900\ube44.",
          "Ai_00 NEW_BASE_BERY comment specifies 10% berries remaining")


def check_tables():
    # 2. OPW-47n dependency receipt.
    n_receipt = json.loads((SIBLINGS / "opencode-opw47n-maz-2100/.runtime/OPW-47n/receipt.json").read_text(encoding="utf-8"))
    check(n_receipt["verify_marker"] == "OPW47N_RECEIPT_VERIFY PASS", "47n receipt marker")
    n_spells = json.loads((SIBLINGS / "opencode-opw47n-maz-2100/.runtime/OPW-47n/db/spells.json").read_text(encoding="utf-8"))
    check(len(n_spells["records"]) == 24, "47n 24 spell records")

    # 3. 47i types/upgrades/spells cross-checks.
    types = {x["slot"]: x for x in json.loads((OPW47I / "db/types.json").read_text(encoding="utf-8"))}
    upgrades = {x["slot"]: x for x in json.loads((OPW47I / "db/upgrades.json").read_text(encoding="utf-8"))}
    spells = {x["slot"]: x for x in json.loads((OPW47I / "db/spells.json").read_text(encoding="utf-8"))}
    check(len(types) == 119 and len(upgrades) == 64 and len(spells) == 24, "47i table sizes")
    check(upgrades[1]["english"] == "Improve Fall out for Chief" and upgrades[1]["levels"][0]["cost"] == 500, "Fall out upgrade record")
    check(upgrades[24]["english"] == "Upgrade Mutant Morphosis", "Mutant Morphosis upgrade record")
    check(upgrades[25]["english"] == "Upgrade Ground Dinos Mutation Weapon", "Tyrano weapon upgrade")
    check(upgrades[26]["english"] == "Upgrade Ground Dino Mutation Armor", "Tyrano armor upgrade")
    check(spells[0]["english"] == "Fall out" and spells[0]["manaCost"] == 80 and spells[0]["research"] == 1 and spells[0]["minLevel"] == 0,
          "47i Fall out spell record matches PwFallOut source data")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--raw-only", action="store_true", help="skip the OPW-47i and OPW-47n export checks")
    args = parser.parse_args()
    raw, raw_prog = parse_raw_ai00(ORIG_RU / "Jw2_14/Ai_00.txt")
    check(hashlib.sha256(raw).hexdigest() == "a4719fbb08c43cac0be936b62786a1d6c0df3d3edcd27ebd9815000e02c33caa",
          "unexpected RU Ai_00 script")
    check_script(raw_prog, raw)
    if not args.raw_only:
        check_exports(raw, raw_prog)

    # 4. Candidate ai.yaml fixed values.
    ai_yaml = (ROOT / "mods/pw/rules/ai.yaml").read_text(encoding="utf-8")
    tree = parse_miniyaml(ai_yaml)
    player = child(tree, "player")
    def mod(level_suffix, module):
        n = child(player, f"{module}@{level_suffix}")
        check(n is not None, f"missing {module}@{level_suffix}")
        return n
    def yval(node, key):
        c = child(node, key)
        return c["value"] if c else None
    for lvl in ("easy", "medium"):
        base = mod(lvl, "PwBaseBuilderBotModule")
        check(yval(base, "GuardSpots") == "false", f"{lvl} GuardSpots false")
        check(yval(base, "SupplyPercent") == "130", f"{lvl} SupplyPercent 130")
        limits = child(base, "BuildingLimits")
        for tower in ("primitive-stonetower", "tyrano-ascomoid", "demon-volcano", "elf-bubble"):
            check(yval(limits, tower) == "0", f"{lvl} tower limit {tower}=0")
        unit = mod(lvl, "PwUnitBuilderBotModule")
        check(yval(mod(lvl, "PwHuntingBotModule"), "HuntPercent") == "70", f"{lvl} SET_HUNT 70")
        check(yval(mod(lvl, "PwDetectorBotModule"), "DetectorsAgainst") == "demon-mudman", f"{lvl} type 50")
        check(yval(unit, "BuilderBerryPercent") == "250", f"{lvl} BuilderBerryPercent 250")
        sq = mod(lvl, "SquadManagerBotModule")
        check(yval(sq, "SquadSize") == "8", f"{lvl} SquadSize 8")
        check(yval(sq, "SquadSizeRandomBonus") == "0", f"{lvl} SquadSizeRandomBonus 0")
    check(yval(mod("medium", "PwUnitBuilderBotModule"), "MaximumWorkers") == "15", "Medium max workers 15")

    # 5. C# source formulas.
    base_cs = (ROOT / "OpenRA.Mods.Pw/Traits/BotModules/PwBaseBuilderBotModule.cs").read_text(encoding="utf-8")
    check("public readonly int SupplyPercent = 0;" in base_cs, "SupplyPercent field")
    check("System.Math.Min(160, PwPopulation.Used(player) * Info.SupplyPercent / 100)" in base_cs, "supply formula")
    unit_cs = (ROOT / "OpenRA.Mods.Pw/Traits/BotModules/PwUnitBuilderBotModule.cs").read_text(encoding="utf-8")
    check("public readonly int BuilderBerryPercent = 0;" in unit_cs, "BuilderBerryPercent field")
    check("System.Math.Min(15, bushes) * Info.BuilderBerryPercent / 100" in unit_cs, "worker formula")

    # 6. Rules actor existence, merge recipes, priority upgrades, spell list.
    actors = {}
    for p in sorted((ROOT / "mods/pw/rules").rglob("*.yaml")):
        t = parse_miniyaml(p.read_text(encoding="utf-8"))
        for top in t["children"]:
            if top["key"] in actors:
                actors[top["key"]]["children"].extend(top["children"])
            else:
                actors[top["key"]] = top
    for ref in ("primitive-stonetower", "tyrano-ascomoid", "demon-volcano", "elf-bubble", "primitive-trap",
                "tyrano-twinvelocis", "tyrano-mutant", "tyrano-twinrhamphos", "tyrano-tyrano" + "nest"):
        check(ref in actors, f"rules actor {ref}")
    # Merge recipes.
    for into, expected in {
        "tyrano-twinvelocis": "tyrano-velocis, tyrano-velocis",
        "tyrano-twinrhamphos": "tyrano-rhamphos, tyrano-rhamphos",
        "tyrano-mutant": "tyrano-dilophos, tyrano-pteras, tyrano-trices",
    }.items():
        node = child(actors[into], "PwMerged")
        check(node is not None and child(node, "From")["value"] == expected, f"merge recipe {into}")
    # Priority research upgrade actors exist.
    for lvl in ("easy", "medium"):
        prio = yval(mod(lvl, "PwUnitBuilderBotModule"), "PriorityResearch")
        for base in [x.strip() for x in prio.split(",") if x.strip()]:
            check(f"{base}-1" in actors, f"priority upgrade actor {base}-1")
    # Spell names in AI list exist as PwSpell rules and 47i spell records.
    ai_spells = [x.strip() for x in yval(mod("easy", "PwSpellBotModule"), "Spells").split(",") if x.strip()]
    candidate_spell_names = set()
    for name, node in actors.items():
        for c in node["children"]:
            if c["key"].startswith("PwSpell@"):
                nm = child(c, "Name")
                if nm:
                    candidate_spell_names.add(nm["value"])
    for s in ai_spells:
        check(s in candidate_spell_names, f"AI spell {s} has PwSpell rule")
    for level in ("easy", "medium"):
        spells = {s.strip() for s in yval(mod(level, "PwSpellBotModule"), "Spells").split(",")}
        check({"stone-curse", "rise-death"} <= spells, f"{level} Demon spells enabled")

    # 7. Headless test fixtures present and cover expected checks.
    root_test = (ROOT / "mods/pw/maps/ai-parity-test/test.lua").read_text(encoding="utf-8")
    for needle in ("Easy Demon bot assigns an idle Insect", "Easy Demon bot trains a Skeleton",
                   "Medium Demon bot trains a DeathEye detector", "Medium Tyrano bot merges two Rhamphos",
                   "no Demon Volcano", "no Ascomoid tower"):
        check(needle in root_test, f"ai-parity-test check present: {needle}")
    for m in ("bot-modules-test", "bot-medium-test", "ai-parity-test"):
        check((ROOT / f"mods/pw/maps/{m}/map.yaml").exists() and (ROOT / f"mods/pw/maps/{m}/test.lua").exists(), f"map fixture {m}")

    if args.raw_only:
        print("AI SKIRMISH RAW SCRIPT AND RULES PASS (47i/47n exports skipped)")
    else:
        print("AI SKIRMISH STATIC PARITY PASS")
        print("checks: 47i-ai-inventory=385 skirmish=1 campaign=384")
    print("raw Ai_00=28 entries / 20 opcodes")
    print("fixed: DEFENSE_TOWER=0, NO_BUILDER_BERY=250 formula, NO_SUPPLY_BY_UNIT=130 formula, ATTACK_COUNTER=8")
    print("Ai_00 NEW_BASE_BERY: prepare expansion at 10% berries remaining (runtime formula open)")


if __name__ == "__main__":
    main()
