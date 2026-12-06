"""Check the retained stock P01 input, camera and orders for OPW-40f."""

import hashlib
import json
import os
import struct
from pathlib import Path

import pytest

UNIT = 17168
SQUAD = (UNIT, 25984)
DEFAULT_RUN = (
    Path(__file__).resolve().parents[2] / ".runtime/opw40-minimap-orders-1374/p01-observed"
)
EXE = "11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5"
COPY = "4c7fb83f7ca1ff7c90e8cf0b00e4034a47c59148d3d75febbf81d56e089162cc"
WRAPPER = "85e0f7d530dfda134793a57cb3e76b0287dcc96892ee57162dd68f47283b03a9"


@pytest.fixture(scope="module")
def capture():
    path = Path(os.environ.get("OPW40_MINIMAP_ORDERS_CAPTURE", DEFAULT_RUN))
    if path == DEFAULT_RUN and not path.is_dir() and "OPW40_MINIMAP_ORDERS_CAPTURE" not in os.environ:
        pytest.skip("stock P01 capture is retained locally")
    events = [json.loads(line) for line in (path / "events.jsonl").read_text().splitlines()]
    return path, events


def test_custody_and_fixture(capture):
    path, events = capture
    custody = json.loads((path / "custody.json").read_text())
    source, copy = custody["source_hashes"], custody["copy_hashes"]
    assert len(source) == 41 and source["Pw.exe"].lower() == EXE
    assert copy["Pw.exe"].lower() == COPY and copy["ddraw.dll"].lower() == WRAPPER
    assert set(copy) == set(source) | {"ddraw.dll", "ddraw.ini"}
    assert all(copy[name] == digest for name, digest in source.items() if name != "Pw.exe")
    assert custody["launch"]["instance_branch_offset"] == 0x263F
    assert events[0]["kind"] == "window" and events[0]["pid"] == custody["launch"]["pid"]
    assert events[0]["creation"] > 0 and events[0]["exe_sha256"] == COPY
    assert events[0]["client"] == [800, 600]
    assert all(e["hwnd"] == events[0]["hwnd"] for e in events if e["kind"] == "input")
    assert [e["seq"] for e in events] == list(range(1, len(events) + 1))
    assert not any(e["kind"] == "instrumentation_error" for e in events)
    assert events[-1]["kind"] == "cleanup"
    assert events[-1]["owned_process_stopped"] and events[-1]["source_unchanged"]
    opening, = (e for e in events if e["kind"] == "frame" and e["label"] == "opening")
    assert opening["local"] == 0 and opening["size"] == [96, 96]
    assert opening["origin"] == [339, 480] and opening["camera"] == [1939, 2219]
    assert [opening["actors"][str(a)]["xy"] for a in SQUAD] == [[2473, 2333], [2655, 2305]]
    for frame in (e for e in events if e["kind"] == "frame"):
        data = (path / (frame["label"] + ".png")).read_bytes()
        assert data[:8] == b"\x89PNG\r\n\x1a\n" and struct.unpack(">2I", data[16:24]) == (800, 600)
        assert hashlib.sha256(data).hexdigest() == frame["png_sha256"]


@pytest.mark.parametrize(
    ("label", "point", "button", "mode", "camera", "order", "destinations"),
    [
        ("unit-left", (418, 551), 1, 0, (2144, 1984), None, {}),
        ("unit-right", (417, 556), 2, 0, (2144, 1984), 4, {UNIT: (2496, 2432)}),
        ("unit-attack-left", (420, 556), 1, 5, (2144, 1984), 5, {UNIT: (2592, 2432)}),
        ("unit-attack-right", (419, 556), 2, 5, (2144, 1984), None, {}),
        ("squad-left", (423, 553), 1, 0, (2272, 2048), None, {}),
        ("squad-right", (419, 555), 2, 0, (2272, 2048), 4,
         {UNIT: (2569, 2381), 25984: (2541, 2381)}),
        ("squad-attack-left", (417, 555), 1, 5, (2272, 2048), 5,
         {UNIT: (2500, 2410), 25984: (2484, 2388)}),
        ("squad-attack-right", (416, 555), 2, 5, (2272, 2048), None, {}),
    ],
)
def test_minimap_input(capture, label, point, button, mode, camera, order, destinations):
    _, events = capture
    case = [e for e in events if e.get("label") == label]
    begin, = (e for e in case if e["kind"] == "begin")
    end, = (e for e in case if e["kind"] == "end")
    before, after = begin["state"], end["state"]
    assert begin["point"] == list(point) and begin["mods"] == 0
    assert begin["button"] == {1: "left", 2: "right"}[button]
    assert begin["mode"] == {0: "default", 5: "attack-button"}[mode]
    assert before["mode"] == mode and after["mode"] == 0
    assert after["camera"] == list(camera)
    selected = SQUAD if label.startswith("squad-") else (UNIT,)
    for state in (before, after):
        assert {int(slot) for slot, a in state["actors"].items() if a["selected"]} == set(selected)
        assert all(state["actors"][str(slot)]["typeOwner"] == [1, 0] for slot in selected)
    down, up = {1: (0x201, 0x202), 2: (0x204, 0x205)}[button]
    inputs = [e for e in case if e["kind"] == "input"]
    assert [(e["message"], e["flags"], e["point"]) for e in inputs] == [
        (0x200, 0, list(point)), (down, button, list(point)), (up, 0, list(point))
    ]
    assert all(begin["seq"] < e["seq"] < end["seq"] and e["unix_ns"] > 0 for e in inputs)
    for suffix in ("before", "after"):
        frame, = (e for e in events if e["kind"] == "frame" and e["label"] == f"{label}-{suffix}")
        if suffix == "before":
            assert frame["seq"] < begin["seq"] and frame["mode"] == mode
        else:
            assert inputs[-1]["seq"] < frame["seq"] < end["seq"] and frame["mode"] == 0
    if mode:
        icon = [e for e in events if e.get("label") == f"{label}-attack-button"]
        assert [(e["message"], e["point"]) for e in icon] == [
            (message, [483, 531]) for message in (0x200, 0x201, 0x202)
        ]
        assert icon[-1]["seq"] < begin["seq"]

    dispatches = [e for e in case if e["kind"] == "radar_order"]
    packets = [e for e in case if e["kind"] == "packet"]
    if order is None:
        assert not dispatches and not packets
        if mode == 0:
            assert before["camera"] != after["camera"]
            for slot in map(str, selected):
                assert before["actors"][slot]["xy"] == after["actors"][slot]["xy"]
                assert before["actors"][slot]["pending"] == after["actors"][slot]["pending"]
        else:
            assert before["camera"] == after["camera"]
        return

    dispatch, = dispatches
    assert before["camera"] == after["camera"]
    assert dispatch["mode"] == mode and dispatch["order"] == order
    assert dispatch["site"] == {4: 0x475B33, 5: 0x47596C}[order]
    assert dispatch["destination"] == [32 * (p - origin) for p, origin in zip(point, before["origin"])]
    assert inputs[1]["before"] <= dispatch["tick"] < inputs[2]["before"]
    assert len(packets) == len(selected)
    assert {e["registers"][2] for e in packets} == set(selected)
    for packet in packets:
        owner_order, code, slot, target, x, y = packet["registers"]
        assert (owner_order, code, target) == (0x02000000, order, 0)
        assert (x, y) == destinations[slot]
        assert packet["tick"] == dispatch["tick"] and packet["camera"] == list(camera)
        samples = [
            e["actors"][str(slot)] for e in case
            if e["kind"] == "sample" and packet["tick"] < e["tick"] <= packet["tick"] + 3
        ]
        assert any(a["pending"][2:] == [x, y] and a["action"] == {4: 21, 5: 33}[order] for a in samples)
        assert before["actors"][str(slot)]["xy"] != after["actors"][str(slot)]["xy"]
