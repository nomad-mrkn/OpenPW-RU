"""Compare deterministic OPW-45ap candidate replays. This does not test stock parity."""

import argparse
import csv
from itertools import zip_longest
from pathlib import Path


# Same probe version, seed 45, four faction lanes in the archived order.
TRACES = {
    "levels/unit_level_matrix.csv": 380,
    "levels/raw_movement_ticks.csv": 15200,
    "levels/raw_attack_events.csv": 1120,
    "levels/raw_level_events.csv": 2583,
    "patterns/raw_attack_pairs.csv": 380,
    "patterns/raw_attack_hp_events.csv": 1850,
    "patterns/raw_attack_shot_events.csv": 3700,
    "patterns/raw_attack_ticks.csv": 110265,
}


NATIVE_TRACES = {
    "unleveled/run/base1/raw_matrix.csv": 16,
    "unleveled/run/base1/raw_attack_events.csv": 26,
    "unleveled/run/base1/raw_movement_ticks.csv": 640,
    "detection/run/det1/raw_matrix.csv": 2,
    "detection/run/det1/raw_intake_events.csv": 2,
}


def compare_trace(archive, current, expected_rows, *, native=False):
    if archive.samefile(current):
        raise ValueError(f"{current}: same file as archive")
    with archive.open(encoding="utf-8-sig", newline="") as old, current.open(
        encoding="utf-8-sig", newline=""
    ) as new:
        before, after = csv.DictReader(old), csv.DictReader(new)
        fields = before.fieldnames or []
        required = {"unit"} if native else {"unit", "display_level"}
        if not required <= set(fields) or len(set(fields)) != len(fields):
            raise ValueError(f"{archive}: invalid header")
        if after.fieldnames != fields:
            raise ValueError(f"{current}: header differs from archive")

        count = 0
        for count, (expected, actual) in enumerate(zip_longest(before, after), 1):
            where = f"{current}:{count + 1}"
            if expected is None:
                raise ValueError(f"{where}: extra event")
            if actual is None:
                raise ValueError(f"{where}: missing event")
            for row in (expected, actual):
                if None in row or None in row.values():
                    raise ValueError(f"{where}: malformed row")
            if expected != actual:
                level = "native" if native else f"L{expected['display_level']}"
                key = f"{expected['unit']} {level}"
                changes = ", ".join(
                    f"{field} expected {value!r}, got {actual[field]!r}"
                    for field, value in expected.items() if value != actual[field]
                )
                raise ValueError(f"{where}: {key} {changes}")
        if count != expected_rows:
            raise ValueError(f"{current}: expected {expected_rows} records, got {count}")
        return count


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", type=Path, help="Prior candidate evidence root")
    parser.add_argument("current", type=Path, help="Fresh evidence root with the same directory structure")
    args = parser.parse_args()
    failures = 0
    traces = {**TRACES, **NATIVE_TRACES}
    for name, size in traces.items():
        try:
            count = compare_trace(args.archive / name, args.current / name, size, native=name in NATIVE_TRACES)
            print(f"MATCH {name} {count} records")
        except (OSError, ValueError, csv.Error) as error:
            failures += 1
            print(f"FAIL {error}")
    if failures:
        raise SystemExit(f"OPW45_CANDIDATE_REPLAY FAIL {failures}/{len(traces)} files")
    print("OPW45_CANDIDATE_REPLAY PASS")


if __name__ == "__main__":
    main()
