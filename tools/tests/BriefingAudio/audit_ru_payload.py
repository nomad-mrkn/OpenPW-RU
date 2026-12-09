"""Verify Russian briefing playback and paired MP3 payloads."""

import argparse
import json
from pathlib import Path

from tools.tests.BriefingAudio import audit

CHECK = "OPW42_BRIEFING_AUDIO_RU_PAYLOAD_PAIRED"


def verify(source, content, game, playback_roots, stock):
    if not __debug__:
        raise ValueError("the shared evidence validators require Python assertions")

    version = (game / "VERSION").read_text(encoding="ascii").strip()
    if not version.startswith(audit.ENGINE_PIN + "-"):
        raise ValueError(f"unexpected engine version {version}")

    report = audit.mapping("ru", source, content, None)
    rows = report["missions"]
    if rows.keys() != audit.MISSIONS.keys():
        raise ValueError("mapping must cover all 48 missions")
    playback = audit.check_playback(rows, playback_roots, game)
    if playback.keys() != rows.keys():
        raise ValueError("candidate playback must cover all 48 missions")
    pairs = audit.stock_playback("ru", stock, rows, source, content)
    if pairs.keys() != set(audit.SAMPLES):
        raise ValueError("stock playback must cover all four opener samples")

    with (source / "Jw2_06.trc").open("rb") as archive:
        for mission, pair in pairs.items():
            intro = rows[mission]["intro"]
            archive.seek(intro["original"]["archive_offset"])
            raw = archive.read(pair["stock_raw"]["bytes"])
            candidate = (content / intro["candidate"]["path"]).read_bytes()
            if audit.identity(raw) != pair["stock_raw"] or audit.identity(candidate) != pair["candidate"]:
                raise ValueError(f"{mission}: paired bytes differ from the bound observations")
            if not candidate or not pair["payload_identical"]:
                raise ValueError(f"{mission}: MP3 payload differs")
            if raw == candidate:
                pair["verified_zero_slot_bytes"] = 0
            elif raw == audit.ZERO_SLOT + candidate:
                pair["verified_zero_slot_bytes"] = len(audit.ZERO_SLOT)
            else:
                raise ValueError(f"{mission}: archive span differs outside the allowed 417-byte zero slot")

    return {**report, "engine_version": version, "playback": playback, "paired": pairs, "result": f"{CHECK} PASS"}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("source", "content", "game", "stock", "output"):
        parser.add_argument(f"--{name}", type=Path, required=True)
    parser.add_argument("--playback", type=Path, action="append", required=True)
    args = parser.parse_args()
    try:
        report = verify(args.source, args.content, args.game, args.playback, args.stock)
        args.output.write_text(json.dumps(report, indent=2), encoding="utf-8")
    except (AssertionError, KeyError, OSError, StopIteration, ValueError) as exc:
        reason = str(exc) or type(exc).__name__
        raise SystemExit(f"{CHECK} BLOCKED: {reason}") from exc
    print(report["result"])


if __name__ == "__main__":
    main()
