"""Check an Elf 01 single-player win and its stock Null playback receipt."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import struct


ORDER = "PwCampaignOutroFinished"
MAP_UID = "7f584020ce0a1ba95dbbaedf07c664b4ed832c75"


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


class Reader:
    def __init__(self, data):
        self.data = data
        self.pos = 0

    def take(self, size):
        end = self.pos + size
        require(size >= 0 and end <= len(self.data), f"Invalid length at {self.pos}")
        start, self.pos = self.pos, end
        return self.data[start:end]

    def number(self, fmt="i"):
        return struct.unpack("<" + fmt, self.take(struct.calcsize("<" + fmt)))[0]

    def string(self):
        size = 0
        for offset in range(0, 35, 7):
            part = self.number("B")
            size |= (part & 127) << offset
            if part < 128:
                require(size < 2**31, "Oversized string")
                return self.take(size).decode("utf-8")
        raise ValueError("Invalid length prefix")


def fields(packet):
    while packet.pos < len(packet.data):
        tag = packet.number("B")
        name = packet.string()
        if tag == 0xFE:
            yield packet.string(), name, None, None
            continue
        require(tag == 0xFF, "Unsupported order tag")
        flags = packet.number("H")
        require(flags <= 0x1FF, "Unsupported order fields")
        subject = packet.number("I") if flags & 128 else None
        if flags & 1:
            kind = packet.number("B")
            if kind in (1, 3):
                packet.take(8)
            elif kind == 2 and flags & 64:
                packet.take(5)
            elif kind == 2:
                packet.take(12)
                count = packet.number("h")
                require(count >= -1, "Bad terrain count")
                packet.take(12 * max(0, count))
            else:
                raise ValueError("Unsupported target kind")
        payload = packet.string() if flags & 4 else None
        for bit in (2, 16, 32, 256):
            if flags & bit:
                count = packet.number() if bit in (2, 256) else 1
                packet.take(4 * count)
        yield payload, name, flags, subject


def inspect(data):
    replay = Reader(data)
    sync, hits = [], []
    regular = closed = 0
    started = False
    lobby = False
    while True:
        client = replay.number()
        if client == -1:
            break
        require(client == 0, "Expected the single local client")
        size = replay.number()
        packet = Reader(replay.take(size))
        frame = packet.number()
        require(frame >= 0, "Negative frame")
        if packet.data[4:5] == b"\x65":
            require(frame == len(sync) + 1 and size == 17, "Invalid sync stream")
            packet.take(1)  # OrderType.SyncHash precedes the signed hash and defeat mask.
            sync.append((packet.number(), packet.number("Q")))
            require(packet.pos == size, "Trailing sync data")
            continue
        if frame:
            require(started and frame == regular + 1, "Invalid regular frame sequence")
            regular = frame
            closed = len(sync)
        for payload, name, flags, subject in fields(packet):
            if not frame and name == "SyncInfo":
                require(payload and re.findall(r"(?m)^\tMap: (.*)$", payload) == [MAP_UID],
                        "Wrong lobby map")
                lobby = True
            if not frame and name == "StartGame" and flags is not None:
                require(lobby and not started, "Missing lobby or duplicate start")
                started = True
            if name != ORDER:
                continue
            require(frame > 0 and flags == 128 and subject not in (0, 0xFFFFFFFF, None),
                    "Outro must be a regular unqueued subject-only order")
            hits.append((frame, subject))

    require(replay.number() == 1, "Expected v1 footer")
    size = replay.number()
    footer = replay.take(size).decode("utf-8")
    require(footer.startswith("Root:") and replay.number() == size + 4
            and replay.number() == -2 and replay.pos == len(data), "Invalid footer")
    # The three local Elf 01 fixtures close their last regular chunk two frames behind.
    require(regular > 2 and closed == regular - 2 and len(sync) in (closed, closed + 1),
            "Missing or inconsistent streams")
    return regular, closed, hits, footer


def check(recording: Path, replay: Path, log: Path, timer=False):
    source = recording.read_bytes()
    require(source == replay.read_bytes(), "Playback input differs from the recording")
    receipt = json.loads(log.with_name("exit.json").read_bytes())
    raw = log.read_bytes()
    require(receipt["hash"] == hashlib.sha256(raw).hexdigest(), "Log differs from receipt")
    require(receipt["sourceSHA"] == receipt["replaySHA"] == hashlib.sha256(source).hexdigest(),
            "Playback receipt is for another recording")
    require(type(receipt["exit"]) is int and receipt["exit"] == 0 and receipt["stop"] is None
            and receipt["bad"] == [] and receipt["mapSame"] is True and receipt["defaultAbsent"] is True,
            "Failed Null playback")
    output = raw.decode("utf-8-sig")
    require(not re.search(r"out of sync|unhandled exception|test fail", output, re.I),
            "Playback failed")
    end = re.findall(r"Replay finished in sync at net frame (\d+) \(world tick (\d+)\)\.", output)
    state = re.findall(r"Final state: world tick (\d+), sync hash (-?\d+)\.", output)
    require(len(end) == len(state) == 1 and end[0][1] == state[0][0], "Missing or ambiguous endpoint")
    require(receipt["netWorld"] == [list(end[0])] and receipt["state"] == [list(state[0])],
            "Wrong endpoint in receipt")
    require(receipt["end"] == [["Success", "0"]] and
            re.findall(r"Test run ended: .*", output.splitlines()[-1]) == ["Test run ended: Success (exit code 0)."]
            and output.count("Test run ended:") == 1, "Playback did not exit successfully")
    frame, closed, orders, footer = inspect(source)
    require(frame == int(end[0][0]), "Did not reach the last recorded frame")
    sections = re.split(r"(?m)^Player@", footer)
    require(len(sections) == 2 and sections[1].startswith("0:\n")
            and re.findall(r"(?m)^\tMapUid: (.*)$", sections[0]) == [MAP_UID], "Wrong map or roster")
    for field, value in (("ClientIndex", "0"), ("IsHuman", "True"), ("IsBot", "False"),
                         ("FactionId", "elf"), ("Outcome", "Won")):
        require(re.findall(rf"(?m)^\t{field}: (.*)$", sections[1]) == [value], f"Invalid {field}")
    if timer:
        require(not orders, "Unexpected audio notification on the timer path")
    else:
        require(len(orders) == 1 and orders[0][1] == 6, "Expected one notification for Elf 01 player actor 6")
        require(orders[0][0] < closed, "No comparable sync after the notification")
    print(f"Verified playback through N{frame} W{end[0][1]}, notifications={len(orders)}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("recording", type=Path)
    parser.add_argument("replay", type=Path)
    parser.add_argument("log", type=Path, help="Playback stdout next to its exit.json receipt")
    parser.add_argument("--timer", action="store_true", help="Require the silent control without an audio order")
    args = parser.parse_args()
    check(args.recording, args.replay, args.log, args.timer)
