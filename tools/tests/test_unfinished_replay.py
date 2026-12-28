"""Verify exhaustion of an unfinished single-player recording with no tick limit."""
import argparse
import hashlib
from pathlib import Path
import re

from test_bounded_replay import bounded_state
from test_solo_replay import inventory


def check_logs(source, playback, tick, digest, packets, *, strict=False):
    events, sync = bounded_state(source, tick)
    orders, payload, checks = packets
    if not 0 <= payload <= orders or not 0 < checks <= orders:
        raise ValueError("Invalid packet inventory")
    terminal = [
        b"Solo replay: orders %d/%d, last payload %d, checksums %d/%d." %
        (orders, orders, payload, checks, checks),
        b"Solo replay ended without a test result.",
        b"Final state: world tick %d, sync hash %d." % (tick, sync),
        b"Test run ended: TestFailed (exit code 1).",
    ]
    lines = playback.replace(b"\r\n", b"\n").removesuffix(b"\n").split(b"\n")
    if lines[-4:] != terminal or b"\r" in b"".join(lines):
        raise ValueError("Missing or incorrect exhaustion verdict")
    prefix = lines[:-4]
    proof = b"Verified solo input: " + digest.encode("ascii")
    markers = [line for line in prefix if re.search(rb"verified\s+solo\s+input", line, re.I)]
    if markers != ([proof] if strict else []):
        raise ValueError("Unexpected verification mode or digest")
    if strict and events and (events[0] not in prefix or prefix.index(proof) > prefix.index(events[0])):
        raise ValueError("Input proof follows the first campaign event")
    if re.search(rb"multiplayer\s+replay", playback, re.I):
        raise ValueError("Unexpected multiplayer replay")
    if re.search(rb"(?:solo|multiplayer)\s+replay|verified\s+solo\s+input", source, re.I):
        raise ValueError("Expected a direct recording log")
    invalid = re.compile(
        rb"out of sync|exception|missionloss|lua error|fatal error|replay finished|"
        rb"campaign:\s*(won|lost)\b|timed? ?out|test fail|test run ended|final state|"
        rb"solo\s+replay|^\s*exit\b|SHA-256 differs", re.I)
    if any(invalid.search(line) for line in prefix):
        raise ValueError("Unexpected error or competing verdict")
    if [line for line in prefix if re.search(rb"campaign:\s*tick\b", line, re.I)] != events:
        raise ValueError("Different trigger sequence")
    return len(events), sync


def compare(source, playback, recording, trusted_sha256, tick, *, strict=False):
    if hashlib.sha256(recording).hexdigest() != trusted_sha256:
        raise ValueError("Recording differs from trusted receipt")
    packets = inventory(recording, outcome=b"Undefined")
    return check_logs(source, playback, tick, trusted_sha256, packets, strict=strict)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("source", "playback", "recording"):
        parser.add_argument(name, type=Path)
    parser.add_argument("trusted_sha256")
    parser.add_argument("tick", type=int)
    parser.add_argument("--strict", action="store_true")
    args = parser.parse_args()
    print("Triggers, hash", compare(args.source.read_bytes(), args.playback.read_bytes(),
                                    args.recording.read_bytes(), args.trusted_sha256,
                                    args.tick, strict=args.strict))
