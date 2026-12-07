"""Check the command and capture custody for the OPW-41b replay."""

import hashlib
import json
import os
from pathlib import Path

import pytest


@pytest.fixture(scope="module")
def capture():
    configured = os.environ.get("OPW41_STOCK_CAPTURE")
    if not configured:
        pytest.skip("Set OPW41_STOCK_CAPTURE to the OPW-41b contextual attack run")
    path = Path(configured)
    events = [json.loads(row) for row in (path / "events.jsonl").read_bytes().splitlines()]
    return path, events


def test_stock_capture_custody(capture):
    path, events = capture
    custody = json.loads((path / "custody.json").read_bytes())
    assert custody["baseline_sha256"] == "654f294a9455a2737ab2444b0930635bce3f8ed29eeb8ce80d89a12fb37a8463"
    assert custody["copy_hashes"]["Pw.exe"].lower() == custody["launch"]["image_sha256"].lower()
    assert events[-1]["kind"] == "cleanup"
    assert events[-1]["owned_process_stopped"] and events[-1]["source_unchanged"]
    frames = [event for event in events if event["kind"] == "frame"]
    assert any(frame["label"].startswith("gather-settle-") for frame in frames)
    assert any(frame["label"].startswith("attack-confirm-settle-") for frame in frames)
    for frame in frames:
        assert hashlib.sha256((path / f"{frame['label']}.png").read_bytes()).hexdigest() == frame["png_sha256"]


def test_stock_targeting_dispatch(capture):
    _, events = capture
    frames = {event["label"]: event for event in events if event["kind"] == "frame"}
    packets = [event for event in events if event["kind"] == "packet"]
    gather, = (event for event in packets if event["label"] == "gather")
    attack, = (event for event in packets if event["label"] == "attack-confirm")
    assert gather["registers"][1:4] == [7, 16240, 3072]
    assert frames["gather-hover-late"]["cursorMode"] == 7
    assert attack["registers"][1:4] == [5, 17168, 83056]
    assert frames["attack-confirm-hover-late"]["cursorMode"] == 5
    assert frames["attack-cancel-hover-late"]["mode"] == 5
    assert frames["attack-cancel-up"]["mode"] == 0
    assert all(not event["label"].endswith("-hover") and event["label"] != "attack-cancel" for event in packets)
    contextual = [event["registers"][1:4] for event in packets if event["label"].startswith("attack-context-")]
    assert [5, 17168, 83056] in contextual
    assert any(code == 4 and actor == 17168 for code, actor, _ in contextual)
