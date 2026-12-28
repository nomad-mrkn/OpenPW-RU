"""Attribute release damage callbacks to named units without changing the simulation."""
import re
import sys
from pathlib import Path


def hits(root, mission, seed):
    name = f"{mission}-01-en-{seed}-754"
    direct, probe = [(root / mode / name / "stdout.log").read_text(encoding="utf-8")
                     for mode in ("direct", "origin")]
    hashes = []
    for text in (direct, probe):
        if f"Random seed: {seed}\n" not in text or "TestTickLimit (exit code 2)" not in text:
            raise ValueError(f"{name}: incomplete run")
        hashes.append(re.findall(r"Final state: world tick 754, sync hash (-?\d+)", text))
    if len(hashes[0]) != 1 or hashes[0] != hashes[1] or "WOUND " in direct:
        raise ValueError(f"{name}: observer changed control {hashes}")
    return [tuple(map(int, event)) for event in re.findall(
        r"Lua debug: WOUND (\d+) (\d+) (\d+) (\d+)", probe)]


def check(root, seed):
    primitive = hits(root, "primitive", seed)
    early = [event for event in primitive if event[1] == 36 and event[0] <= 50]
    if early != [(25, 36, 19, 8), (43, 36, 20, 8), (43, 36, 54, 8)]:
        raise ValueError(f"TECH-012: {early}")
    print(f"TECH-012 seed {seed}: {early}")

    tyrano = hits(root, "tyrano", seed)
    nest = [event for event in tyrano if event[1] == 40 and event[0] <= 90]
    if nest != [(23, 40, 43, 25), (24, 40, 44, 25), (87, 40, 43, 25), (88, 40, 44, 25)]:
        raise ValueError(f"TECH-015: {nest}")
    print(f"TECH-015 seed {seed}: {nest}")

    demon = hits(root, "demon", seed)
    hunt = [event for event in demon if event[1] in (57, 58) and event[0] <= 600]
    prey = [event for event in primitive if event[1] in (22, 39) and event[0] <= 600]
    expected = [(550, 57, 28, 30), (587, 39, 36, 22)] if seed == 17 else [
        (550, 58, 28, 30), (596, 22, 36, 22)]
    if hunt + prey != expected:
        raise ValueError(f"TECH-018: {hunt}, {prey}")
    print(f"TECH-018 seed {seed}: {hunt}, {prey}")


if __name__ == "__main__":
    for seed in (17, 45):
        check(Path(sys.argv[1]), seed)
