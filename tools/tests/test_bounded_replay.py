"""Check full playback of a tick-limited, unfinished OpenPW solo recording."""
import argparse
import hashlib
from pathlib import Path
import re

from test_solo_replay import inventory


def bounded_state(data, limit):
    lines = data.replace(b"\r\n", b"\n").split(b"\n")
    if lines[-1:] == [b""]:
        lines.pop()
    if lines[-1:] == [b"EXIT TestTickLimit"]:
        lines.pop()
    end = (b"TEST FAIL: tick limit reached (world tick %d, Launch.MaxTicks=%d) "
           b"with no test result.") % (limit, limit)
    if (limit <= 0 or len(lines) < 3 or lines[-3] != end
            or lines[-1] != b"Test run ended: TestTickLimit (exit code 2)."
            or any(b"\r" in line or re.match(rb"\s*EXIT\b", line, re.I) for line in lines)
            or re.search(rb"out of sync|exception|missionloss|lua error|fatal error|replay finished|"
                         rb"campaign:\s*(?:won|lost)\b|timed? ?out", data, re.I)
            or any(len(re.findall(marker, data, re.I)) != 1 for marker in
                   (b"TEST FAIL:", b"Final state:", b"Test run ended:"))):
        raise ValueError("Missing or ambiguous tick-limit verdict")
    state = re.fullmatch(rb"Final state: world tick (\d+), sync hash (-?\d+)\.", lines[-2])
    if not state or int(state[1]) != limit:
        raise ValueError("Unexpected final state")
    events = []
    for line in lines:
        if re.search(rb"campaign:[ \t]*tick\b", line, re.I):
            event = re.fullmatch(rb"Lua debug: campaign: tick (\d+), trigger (\d+) \([^\r\n]*\) done", line)
            if not event or int(event[1]) > limit:
                raise ValueError("Unexpected campaign event")
            events.append(line)
    return events, int(state[2])


def check_logs(source, playback, limit, digest, packets, *, ordinary):
    direct = bounded_state(source, limit)
    if direct != bounded_state(playback, limit):
        raise ValueError("Different trigger sequence or final hash")
    marks = re.compile(rb"verified[ \t]+solo[ \t]+input[ \t]*:", re.I)
    proof = re.compile(rb"\bsolo[ \t]+replay\b", re.I)
    lines = playback.splitlines()
    if (marks.search(source) or proof.search(source) or len(proof.findall(playback)) != 1
            or len(marks.findall(playback)) != (0 if ordinary else 1)
            or (not ordinary and b"Verified solo input: " + digest.encode("ascii") not in lines)):
        raise ValueError("Unexpected playback mode or input digest")
    orders, payload, checks = packets
    expected = b"Solo replay: orders %d/%d, last payload %d, checksums %d/%d." % (
        orders, orders, payload, checks, checks)
    if not 0 <= payload <= orders or not 0 < checks <= orders or expected not in lines:
        raise ValueError("Incomplete or incorrect replay counters")
    return len(direct[0]), direct[1]


def compare(source, playback, recording, trusted_sha256, limit, *, ordinary=False):
    digest = hashlib.sha256(recording).hexdigest()
    if digest != trusted_sha256:
        raise ValueError("Recording differs from the trusted receipt")
    packets = inventory(recording, outcome=b"Undefined")
    return check_logs(source, playback, limit, digest, packets, ordinary=ordinary)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("source", "playback", "recording"):
        parser.add_argument(name, type=Path)
    parser.add_argument("trusted_sha256")
    parser.add_argument("limit", type=int)
    parser.add_argument("--ordinary", action="store_true", help="Expect playback without strict verification")
    args = parser.parse_args()
    print("Triggers, hash", compare(args.source.read_bytes(), args.playback.read_bytes(),
                                    args.recording.read_bytes(), args.trusted_sha256,
                                    args.limit, ordinary=args.ordinary))
