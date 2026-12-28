"""Check the exit record and log of a headless OpenPW multiplayer replay."""

import argparse
import re
from pathlib import Path


def check_run(log, code, expected, last, blocked=None):
    if last < 1 or (expected == "incomplete" and (blocked is None or not 1 <= blocked <= last)):
        raise ValueError("Invalid frame bounds")
    if expected != "incomplete" and blocked is not None:
        raise ValueError("Only incomplete input has a blocked frame")
    outcomes = {
        "consumed": ("Success", 0, f"Multiplayer replay consumed {last} order frames (world tick {{tick}})."),
        "incomplete": ("TestFailed", 1, f"Incomplete multiplayer replay: blocked at order frame {blocked} of {last}."),
        "mismatch": ("OutOfSync", 5, f"Out of sync in frame {last}. See syncreport.log."),
    }
    status, required, message = outcomes[expected]
    lines = log.splitlines()
    states = re.findall(r"^Final state: world tick (\d+), sync hash (-?\d+)\.$", "\n".join(lines), re.M)
    if len(states) != 1 or code != required or re.search(r"exception|fatal error|Replay finished|tick limit", log, re.I):
        raise ValueError("Unexpected replay termination")
    tick, checksum = states[0]
    end = f"Test run ended: {status} (exit code {code})."
    reports = ("Multiplayer replay consumed ", "Incomplete multiplayer replay:", "Out of sync in frame ",
               "Test run ended:", "Final state:")
    tail = [message.format(tick=tick), f"Final state: world tick {tick}, sync hash {checksum}.", end]
    if [line for line in lines if line.startswith(reports)] != tail or lines[-3:] != tail:
        raise ValueError("Missing, conflicting or incomplete final report")
    return int(tick), int(checksum)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("log", type=Path)
    parser.add_argument("code", type=int)
    parser.add_argument("expected", choices=["consumed", "incomplete", "mismatch"])
    parser.add_argument("last", type=int, help="Last recorded order frame, or the expected desync frame")
    parser.add_argument("--blocked", type=int)
    args = parser.parse_args()
    print(check_run(args.log.read_text(encoding="utf-8"), args.code, args.expected, args.last, args.blocked))
