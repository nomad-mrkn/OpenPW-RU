"""Compare both E1 repair fixtures with the retained tick-by-tick readings."""
import csv
import re
import sys
from pathlib import Path


def check(reference, log, start, end):
    with reference.open(encoding="utf-8-sig") as source:
        data = {(int(r["tick"]), int(r["slot"])): r for r in csv.DictReader(source)}
    text = log.read_text(encoding="utf-8", errors="replace")
    orders = re.findall(r"ORDER,elf,\d+,(\d+),true,", text)
    if sorted(orders) != list("12345") or "Success (exit code 0)" not in text:
        raise ValueError(f"Incomplete fixture {log}")

    observed = {}
    for w, slot, x, y in re.findall(r"POS,(\d+),(\d+),([-\d.]+),([-\d.]+)", text):
        if int(w) % 2 == 0:
            key = int(w) // 2, int(slot)
            if key in observed:
                raise ValueError(f"Duplicate position {key}")
            observed[key] = float(x), float(y)
    exact = [0] * 5
    for tick in range(start, end + 1):
        hq = data[tick, 37]
        for slot in range(38, 43):
            actor = data[tick, slot]
            xy = tuple(int(actor[k]) - int(hq[k]) for k in ("x", "y"))
            exact[slot - 38] += xy == observed[tick, slot]

    expected = {}
    has_cash = "cash" in data[start, 37]
    for tick in range(start + 1, end + 1):
        hp = int(data[tick, 37]["hp"])
        delta = hp - int(data[tick - 1, 37]["hp"])
        if delta > 0:
            expected[2 * tick] = delta, hp, int(data[tick, 37]["cash"]) if has_cash else None
    batches = {}
    for w, gain, hp, cash in re.findall(r"GAIN,elf,(\d+),(\d+),(\d+),(\d+)", text):
        w = int(w)
        batches[w] = batches.get(w, (0,))[0] + int(gain), int(hp), int(cash) if has_cash else None
    if len(expected) != 14 or expected != batches:
        raise ValueError(f"{log}: expected {expected}, observed {batches}")
    print(f"{log.parent.name}: 14/14 pulses, exact positions {exact}")
    return exact


if __name__ == "__main__":
    runtime = Path(sys.argv[1])
    archive = runtime / "audit4-full-20261226/lanes/economy/original"
    for fixture, name, start, end, seeds, snapshot in (
        ("wizdetail", "E1-22", 507, 581, (17,), [75] * 5),
        ("e1-wizards-southeast", "E1-26", 527, 600, (17, 45), [74, 11, 17, 9, 74]),
    ):
        for locale in ("en", "ru"):
            for seed in seeds:
                folder = f"{fixture}-{locale}-{seed}"
                log = runtime / "tech-deep-072/recheck" / folder / "game.log"
                if check(archive / f"{name}.csv", log, start, end) != snapshot:
                    raise ValueError(f"Reassess changed position snapshot in {folder}")
