"""Compare a D01 placed-level replay with recorded deaths and the release."""
import csv
import re
import sys
from pathlib import Path


def check(root, seed):
    text = (root / "recheck/d01-placed" / str(seed) / "stdout.log").read_text(encoding="utf-8")
    if (f"Random seed: {seed}\n" not in text or "TestTickLimit (exit code 2)" not in text
            or "Final state: world tick 754," not in text):
        raise ValueError(f"Missing seed or incomplete D01 replay for {seed}")
    positions = re.findall(r"Lua debug: POS (\d+) 17 (\d+) (\d+)", text)
    if positions != [("1", "81312", "81888")]:
        raise ValueError(f"Giant moved or started at the wrong position: {positions}")
    with Path(__file__).with_name("TECH-014.csv").open(encoding="utf-8") as stream:
        deaths = [r for r in csv.DictReader(stream) if r["field"] == "zero"]
    actual = [(int(slot), int(w)) for w, slot in re.findall(r"Lua debug: OBS (\d+) (\d+) 0\n", text)]
    expected = [(111, 112), (107, 115), (112, 137), (106, 185), (110, 227), (105, 266)]
    if actual != expected or [int(r["slot"]) for r in deaths] != [slot for slot, _ in actual]:
        raise ValueError(f"Reassess D01 removal order or timing: {actual}")
    for row, (slot, w) in zip(deaths, actual):
        recorded = int(row["stock"])
        before = (int(row[str(seed)]) - 1) / 2 - recorded
        after = (w - 1) / 2 - recorded
        print(f"seed {seed}, slot {slot}, recorded t{recorded}, offset {before:+} -> {after:+}")


if __name__ == "__main__":
    for seed in (17, 45):
        check(Path(sys.argv[1]), seed)
