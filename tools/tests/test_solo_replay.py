"""Compare completed OpenPW campaign logs. A generic EOF alone never proves a result."""
import argparse
import hashlib
import struct
from pathlib import Path
import re


def inspect(data, *, loss=False):
    outcome, status, code = (b"lost", b"TestFailed", b"1") if loss else (b"won", b"Success", b"0")
    if (b"\r" in data.replace(b"\r\n", b"\n")
            or re.search(rb"out of sync|unhandled exception|test fail|missionloss|lua error|fatal error|Replay finished", data, re.I)
            or len(re.findall(rb"campaign:[ \t]*(?:won|lost)\b", data, re.I)) != 1
            or data.count(b"Final state:") != 1 or data.count(b"Test run ended:") != 1):
        raise ValueError("Failed or ambiguous campaign result")
    lines = data.splitlines()
    if lines[-1:] == [b"EXIT " + status]:
        lines.pop()
    if any(re.match(rb"\s*EXIT\b", line, re.I) for line in lines):
        raise ValueError("Unexpected exit marker")
    events = []
    late = []
    event = re.compile(rb"Lua debug: campaign: tick (\d+), trigger (\d+) \([^\r\n]*\) done")
    for index, line in enumerate(lines):
        if re.search(rb"campaign:[ \t]*tick\b", line, re.I):
            if not event.fullmatch(line):
                raise ValueError("Malformed campaign event")
            events.append(line)
        if line.startswith(b"Test run ended:"):
            late = lines[index + 1:]
            lines = lines[:index + 1]
    if len(lines) < 3 or (not loss and (not events or late)):
        raise ValueError("Incomplete campaign log")
    result = re.fullmatch(rb"campaign: " + outcome + rb" at tick (\d+)", lines[-3])
    state = re.fullmatch(rb"Final state: world tick (\d+), sync hash (-?\d+)\.", lines[-2])
    if not result or not state or lines[-1] != b"Test run ended: %s (exit code %s)." % (status, code):
        raise ValueError("Unexpected campaign outcome or final state")
    for line in late:
        match = event.fullmatch(line)
        if not match or match[1] != result[1]:
            raise ValueError("Unexpected output after the verdict")
    return events, result[1], state.groups(), late


def inventory(data, *, outcome=None):
    """Count envelopes in an authenticated, local single-player recording."""
    offset = total = payload = checks = 0
    while offset + 8 <= len(data):
        client, size = struct.unpack_from("<ii", data, offset)
        if client == -1:
            if size != 1 or offset + 12 > len(data):
                break
            length, = struct.unpack_from("<i", data, offset + 8)
            if (length <= 0 or offset + length + 20 != len(data)
                    or struct.unpack_from("<ii", data, len(data) - 8) != (length + 4, -2)):
                break
            if outcome is not None:
                footer = data[offset + 12:-8]
                if re.findall(rb"(?m)^\tOutcome: ([^\r\n]+)\r?$", footer) != [outcome]:
                    raise ValueError("Recording outcome differs from expected result")
            return total, payload, checks
        offset += 8
        if client != 0 or not 4 <= size <= len(data) - offset:
            break
        frame, = struct.unpack_from("<i", data, offset)
        tag = data[offset + 4] if size > 4 else None
        if tag == 101:
            if size != 17 or frame != checks + 1:
                break
            checks += 1
        elif tag in (None, 254, 255):
            if frame:
                if frame != total + 1:
                    break
                total += 1
            if size > 4:
                payload = frame or total + 1
        else:
            break
        offset += size
    raise ValueError("Invalid single-client packet sequence or footer")


def compare(source, playback, recording, trusted_sha256, *, ordinary=False, loss=False):
    digest = hashlib.sha256(recording).hexdigest()
    marker = re.compile(rb"verified[ \t]+solo[ \t]+input[ \t]*:", re.I)
    normalized = playback.replace(b"\r\n", b"\n")
    expected = b"Verified solo input: " + digest.encode()
    if (digest != trusted_sha256 or b"\r" in normalized or marker.search(source)
            or len(marker.findall(normalized)) != (0 if ordinary else 1)
            or (not ordinary and expected not in normalized.splitlines())):
        raise ValueError("Unexpected playback mode or recording SHA-256")
    direct = inspect(source, loss=loss)
    if direct != inspect(playback, loss=loss):
        raise ValueError("Trigger sequence, result tick, world tick or hash differs")
    proof = re.findall(rb"(?m)^Solo replay: orders (\d+)/(\d+), last payload (\d+), checksums (\d+)/(\d+)\.\r?$", playback)
    diagnostic = re.compile(rb"\bsolo[ \t]+replay\b", re.I)
    if len(proof) != 1 or len(diagnostic.findall(playback)) != 1 or diagnostic.search(source):
        raise ValueError("Missing verification counters")
    orders, total, payload, checks, recorded = map(int, proof[0])
    if (total, payload, recorded) != inventory(recording, outcome=b"Lost" if loss else b"Won"):
        raise ValueError("Counters differ from the archived packets")
    if not (0 <= payload <= orders <= total <= orders + 1 and checks == recorded and 0 < checks <= orders):
        raise ValueError("Unconsumed payloads, invalid tail or unverified checksums")
    return len(direct[0]), orders, checks


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("playback", type=Path)
    parser.add_argument("recording", type=Path)
    parser.add_argument("trusted_sha256", help="SHA-256 from the direct session receipt")
    parser.add_argument("--ordinary", action="store_true", help="Check ordinary headless playback without digest mode")
    parser.add_argument("--loss", action="store_true", help="Require a simulated defeat and TestFailed exit 1")
    args = parser.parse_args()
    print("Triggers, orders, checksums", compare(args.source.read_bytes(), args.playback.read_bytes(),
                                              args.recording.read_bytes(), args.trusted_sha256, ordinary=args.ordinary, loss=args.loss))
