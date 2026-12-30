"""Check OpenPW observations against recorded encounter checkpoints."""
import csv
import re
import sys
from pathlib import Path


def read_run(root, mission, seed):
    name = f"{mission}-01-en-{seed}-754"
    logs = [(root / mode / name / "stdout.log").read_text(encoding="utf-8")
            for mode in ("direct", "audit")]
    hashes = []
    for log in logs:
        if f"Random seed: {seed}\n" not in log or "TestTickLimit (exit code 2)" not in log:
            raise ValueError(f"{name}: wrong seed or termination")
        hashes.append(re.findall(r"Final state: world tick 754, sync hash (-?\d+)", log))
    if len(hashes[0]) != 1 or hashes[0] != hashes[1] or "Lua debug: OBS " in logs[0]:
        raise ValueError(f"{name}: control mismatch {hashes}")

    hp, pos = {}, {}
    for kind, tick, slot, value in re.findall(r"Lua debug: (OBS|POS) (\d+) (\d+) ([\d -]+)", logs[1]):
        series = (hp if kind == "OBS" else pos).setdefault(int(slot), [])
        if not series and tick != "1" or series and int(tick) <= series[-1][0]:
            raise ValueError(f"{name}: incomplete or unordered {kind} on {slot}")
        series.append((int(tick), *map(int, value.split())))
    return hp, pos


def sample(run, slot, field):
    hp, pos = run
    if field.startswith("hp"):
        end = 2 * int(field[2:]) + 1
        return next(h for w, h in reversed(hp[slot]) if w <= end)
    if field == "zero":
        return next(w for w, h in hp[slot] if h == 0)
    if field == "loss":
        return next(w for w, h in hp[slot] if h < hp[slot][0][1])
    if field == "move":
        return pos[slot][1][0]
    if field in ("lastX", "lastY"):
        end = sample(run, slot, "zero")
        if end > 350:
            raise ValueError("Position capture ended before removal")
        # The archived encounter grid excludes one 32-pixel cell of map padding.
        return next(p[1 if field == "lastX" else 2] / 32 - 32
                    for p in reversed(pos[slot]) if p[0] < end)
    raise ValueError(field)


def check(root, card):
    runs = {}
    differences = 0
    checks = 0
    with card.open(encoding="utf-8") as f:
        for row in csv.DictReader(f):
            field = row["field"]
            ref = float(row["stock"])
            for seed in (17, 45):
                key = (row["map"], seed)
                if key not in runs:
                    runs[key] = read_run(root, *key)
                val = sample(runs[key], int(row["slot"]), field)
                if val != float(row[str(seed)]):
                    raise ValueError(f"{card.stem} {key} {row}: observed {val}")
                comparable = (val - 1) / 2 if field in ("zero", "loss", "move") else val
                checks += 1
                differences += comparable != ref
    if not checks:
        raise ValueError(f"Empty card {card}")
    print(f"{card.stem}: {checks} observations verified, {differences} differ from stock")


if __name__ == "__main__":
    for card in sorted(Path(__file__).parent.glob("TECH-*.csv")):
        check(Path(sys.argv[1]), card)
