"""Rebuild the 44-case ledger from the coordinator logs and OpenPW maps."""
import argparse
import csv
import hashlib
import io
import re
from pathlib import Path


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


def records(path):
    with path.open(encoding="utf-8-sig", newline="") as f:
        return list(csv.DictReader(f))


def read(path, digest=None):
    raw = path.read_bytes()
    if digest:
        require(hashlib.sha256(raw).hexdigest() == digest, path)
    log = raw.decode("utf-8-sig")
    require("Random seed: 45\n" in log.replace("\r\n", "\n"), path)
    final = re.findall(r"Final state: world tick (\d+), sync hash (-?\d+)", log)
    require(len(final) == 1, path)
    end, state = final[0]
    if "TestTickLimit (exit code 2)" in log:
        require(end == "6000", path)
    else:
        require("TestFailed (exit code 1)" in log and
                f"campaign: lost at tick {int(end)//2}" in log, path)
    # A loss trigger can finish logging AFTER the final state.
    events = re.findall(r"campaign: tick (\d+), trigger (\d+) .*? done", log)
    require(len(events) == log.count(") done"), path)
    return [(int(i), int(t)) for t, i in events], int(end), state


def encode(events):
    return " ".join(f"{i}@{t}" for i, t in events)


def compare(runtime, maps):
    phase = runtime / "fix4-20261226"
    release = runtime / "release-0.7.1-20261228/validation"
    fresh = runtime / "tech-deep-072"
    previous = {r["key"]: r for r in records(release / "W6000.csv")}
    registry = records(phase / "phase75/triggers.csv")
    expected = {f"{race}-{i:02}" for race in ("primitive", "tyrano", "elf", "demon")
                for i in range(2, 13)}
    require(len(registry) == 44 and {r["mission"] for r in registry} == expected, "coverage")
    for r in sorted(registry, key=lambda x: x["mission"]):
        mission = r["mission"]
        key = f"{mission}-en-45-6000"
        require(key == r["longId"], key)
        old, stop, _ = read(phase / r["currentLog"])
        require(encode(old) == r["currentEvents"] == r["longEvents"] and
                stop == int(r["currentTick"]), key)
        prior = previous[key]
        mixed, _, _ = read(release / prior["log"], prior["logSHA256"])
        require(r["mixedPolicy"] == prior["policy"] and encode(mixed) == r["mixedEvents"], key)
        new, end, state = read(fresh / "direct" / key / "stdout.log")
        lua = (maps / mission / "mission.lua").read_text(encoding="utf-8-sig")
        definitions = re.findall(
            r'\[(\d+)\] = \{ Name = "Trigger \d+",\s+Condition = \{ Type = (\d+), (-?\d+),'
            r'[^}]*\},\s+Action = \{ Type = (\d+),', lua)
        rules = {int(i): (int(c), int(arg), int(a)) for i, c, arg, a in definitions}
        require(len(rules) == int(r["declared"]), mission)
        require([i for i, _ in old] == [i for i, _ in new] and
                all(i in rules and t * 2 <= end for i, t in new), key)
        first = next(((i, before, after) for (i, before), (_, after) in zip(old, new)
                      if before != after), None)
        card = ""
        condition = ""
        if first:
            i, before, after = first
            c, team, action = rules[i]
            require(c == 17, mission)
            condition = f"{i}@{before}->{after} team={team} action={action}"
            probe = fresh / "team" / key / "stdout.log"
            require(read(probe) == (new, end, state), probe)
            require(f"COUNT {after} {team} 0\n" in probe.read_text(encoding="utf-8"), probe)
        if first or stop != end:
            card = "INT-" + mission.upper()
        if mission == "tyrano-02":
            require(r["retailStatus"] == "OBSERVED_OPENING" and
                    [rules[i][2] for i, _ in new if i != 5] == [1, 1, 1, 1, 0], mission)
            card = "EXT-TYRANO-02"
        else:
            require(r["retailStatus"] == "BLOCKED" and r["retailEvents"] == "unknown", mission)
        yield dict(mission=mission, route=r["retailEntry"], external_status=r["retailStatus"],
                   external_observation=r["retailEvents"], external_seed="unknown",
                   locale="en", seed=45, orders="idle", world_limit=6000, declared=len(rules),
                   phase75_idle=encode(old), phase75_end=stop, release072_idle=encode(new),
                   release072_end=end, release072_hash=state, first_change=condition, card=card,
                   release071_policy=prior["policy"], release071_events=encode(mixed))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("runtime", type=Path)
    parser.add_argument("maps", type=Path)
    parser.add_argument("--write", action="store_true")
    args = parser.parse_args()
    ledger = list(compare(args.runtime, args.maps))
    path = Path(__file__).resolve().parents[3] / "docs/audit/trigger_conditions.csv"
    buf = io.StringIO()
    writer = csv.DictWriter(buf, fieldnames=ledger[0].keys(), lineterminator="\n")
    writer.writeheader()
    writer.writerows(ledger)
    if args.write:
        path.write_bytes(buf.getvalue().encode("utf-8"))
    else:
        require(path.read_text(encoding="utf-8") == buf.getvalue(), "ledger differs")
    print("External: 0 full pairs, 1 opening only. Internal: 44 idle pairs.")
    print("Events:", sum(len(r["release072_idle"].split()) for r in ledger))
    for row in ledger:
        if row["card"]:
            print(row["card"], row["first_change"], row["phase75_end"], row["release072_end"])
