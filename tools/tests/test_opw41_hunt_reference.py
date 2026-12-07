"""Check the retained stock Primitive Stage I Hunt observations."""

import json
import os
from pathlib import Path

import pytest

JARRMYN = "59392"
BUILDMAN = "16240"
PROTOCERATOPS = "81200"
HUNT_FLAG = 0x80000000


@pytest.fixture(scope="module")
def capture():
    path = os.environ.get("OPW41_HUNT_REFERENCE")
    if path is None:
        pytest.skip("stock Hunt capture is retained locally")
    return Path(path)


def actor(path, name, slot=JARRMYN):
    return json.loads((path / f"{name}.json").read_text(encoding="utf-8"))["rows"][slot]


def hunting(row):
    return bool(row[3] & HUNT_FLAG)


def test_hunt_arms_buildman_and_jarrmyn(capture):
    before = actor(capture, "worker-hunt", BUILDMAN)
    after = actor(capture, "worker-click", BUILDMAN)
    assert before[0] == after[0] == 0
    assert not hunting(before) and hunting(after)
    assert before[46:48] == after[46:48]
    before = actor(capture, "hero-before")
    after = actor(capture, "hero-after")
    assert before[0] == after[0] == 9
    assert not hunting(before) and hunting(after)
    assert before[46:48] == after[46:48]


def test_hunt_order_interactions(capture):
    for name in ("hero-right-end", "guard-from-hunt", "hold-from-hunt", "patrol-from-hunt", "repeated"):
        assert hunting(actor(capture, name)), name
    armed = actor(capture, "attack-armed")
    executed = actor(capture, "attack-ground-end")
    assert hunting(armed) and not hunting(executed)
    assert armed[46:48] != executed[46:48]


def test_hunt_kills_collects_meat_and_stays_at_pickup(capture):
    trace = [
        json.loads(line) for line in (capture / "prey-follow-up.jsonl").read_text(encoding="utf-8").splitlines()
    ]
    assert all(hunting(sample["rows"][JARRMYN]) for sample in trace)
    assert any(sample["rows"][JARRMYN][46:48] == [2480, 2798] for sample in trace)
    alive = next(i for i, s in enumerate(trace) if s["rows"].get(PROTOCERATOPS, [0] * 7)[6] > 0)
    dead = next(i for i, s in enumerate(trace) if s["rows"].get(PROTOCERATOPS, [1] * 7)[6] == 0)
    collected = next(i for i, s in enumerate(trace) if s["rows"][JARRMYN][11] == 81)
    assert alive < dead < collected
    assert trace[dead]["rows"][PROTOCERATOPS][0] == 74
    assert trace[alive]["rows"][JARRMYN][11] == 0
    assert trace[-1]["tick"] - trace[collected]["tick"] >= 64
    assert all(s["rows"][JARRMYN][46:48] == [2527, 2844] for s in trace[collected:])
