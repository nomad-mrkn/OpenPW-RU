"""Run the native-click acceptance suite and optionally bind its audio replay."""

import argparse
import hashlib
import json
import os
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

FOCUSED = "OPW42_BRIEFING_NATIVE_CLICK_FOCUSED"
PAIRED = "OPW42_BRIEFING_NATIVE_CLICK_PAIRED"
AUDIO = {
    "en": "OPW42_BRIEFING_AUDIO_PAIRED PASS",
    "ru": "OPW42_BRIEFING_AUDIO_RU_PAYLOAD_PAIRED PASS",
}
AUDIO_SAMPLES = {"primitive-01", "elf-01", "tyrano-01", "demon-01"}
BINARIES = {
    "executable": "bin/OpenPW.dll",
    "mod": "bin/OpenRA.Mods.Pw.dll",
    "engine": "bin/OpenRA.Game.dll",
    "platform": "bin/OpenRA.Platforms.Default.dll",
}
HERE = Path(__file__).resolve().parent
CRAWL_TESTS = (
    "test_paired_observable_clock_and_clipped_crawl",
    "test_cyrillic_advances_and_line_pitch_in_both_renders",
    "test_licensed_bitmap_masks_and_advances",
)


def pin(path):
    path = Path(path).absolute()
    with path.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
        return {"path": path.as_posix(), "bytes": path.stat().st_size, "sha256": digest}


def checked(record):
    actual = pin(record["path"])
    if (actual["bytes"], actual["sha256"]) != (record["bytes"], record["sha256"]):
        raise ValueError(f"Evidence digest mismatch for {actual['path']}")
    return Path(actual["path"])


def read(record):
    return json.loads(checked(record).read_bytes())


def build_identity(build):
    revisions = {name: build[name] for name in ("commit", "tree", "openra")}
    if not all(re.fullmatch(r"[a-f0-9]{40}", value) for value in revisions.values()):
        raise ValueError("Expected full Git object IDs for the candidate and OpenRA")
    files = build["files"]
    required = {*BINARIES.values(), "bin/OpenRA.Mods.Common.dll", "mods/pw/chrome/briefing.yaml", "engine/VERSION"}
    if not required <= files.keys():
        raise ValueError("Incomplete candidate build inventory")
    for record in files.values():
        checked(record)
    if not checked(files["engine/VERSION"]).read_text(encoding="ascii").startswith(revisions["openra"] + "-"):
        raise ValueError("OpenRA VERSION differs from the engine pin")
    return {**revisions, "sha256": {name: record["sha256"] for name, record in files.items()}}


def bind_audio(record, build):
    receipt = read(record)
    if receipt["build"] != build:
        raise ValueError("The audio replay used a different candidate build")
    for edition, result in AUDIO.items():
        run = receipt["editions"][edition]
        audit = read(run["audit"])
        if run["exit"] != 0 or not run["argv"] or run["result"] != result:
            raise ValueError(f"No passing OPW-42a command for {edition}")
        if result not in checked(run["log"]).read_text(encoding="utf-8").splitlines():
            raise ValueError(f"Missing OPW-42a PASS marker for {edition}")
        if audit["edition"] != edition or not audit["engine_version"].startswith(build["openra"] + "-"):
            raise ValueError(f"Wrong audio edition or OpenRA identity for {edition}")
        passed = audit.get("paired_pass") is True if edition == "en" else audit.get("result") == result
        if not passed:
            raise ValueError(f"The OPW-42a audit did not pass for {edition}")
        missions, playback = audit["missions"], audit["playback"]
        if len(missions) != 48 or missions.keys() != playback.keys() or audit["paired"].keys() != AUDIO_SAMPLES:
            raise ValueError(f"Incomplete OPW-42a mission coverage for {edition}")
        for mission, observation in playback.items():
            race = observation["race"]
            if (race["Map"], race["ModSha256"], race["EngineSha256"]) != (
                mission, build["sha256"][BINARIES["mod"]], build["sha256"][BINARIES["engine"]]
            ):
                raise ValueError(f"Audio playback build mismatch for {edition} {mission}")
            trace = checked({"path": observation["path"], **observation["report"]})
            if race not in [json.loads(line) for line in trace.read_text(encoding="utf-8").splitlines()]:
                raise ValueError(f"Missing pinned audio playback observation for {edition} {mission}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--manifest", type=Path, required=True)
    parser.add_argument("--output-dir", type=Path, required=True)
    parser.add_argument("--audio-receipt", type=Path)
    parser.add_argument("--audio-receipt-sha256")
    args = parser.parse_args()
    if bool(args.audio_receipt) != bool(args.audio_receipt_sha256):
        parser.error("--audio-receipt and --audio-receipt-sha256 are required together")

    out = args.output_dir.absolute()
    out.mkdir(parents=True, exist_ok=True)
    receipt = {"focused": f"{FOCUSED} BLOCKED", "paired": f"{PAIRED} PENDING"}
    try:
        receipt["manifest"] = pin(args.manifest)
        manifest = read(receipt["manifest"])
        receipt["build"] = build_identity(manifest["build"])
        receipt["tested_files"] = [
            pin(HERE / name) for name in (
                "native_click.py", "test_native_click_windows.py", "test_crawl_windows.py",
                "test_briefing_chrome.py", "test_paired_briefing.py", "test_windows_evidence.py",
            )
        ]
        report, log = out / "native-click.xml", out / "native-click.log"
        argv = [
            sys.executable, "-B", "-m", "pytest", "-q", "-p", "no:cacheprovider", "-o", "junit_family=xunit1",
            f"--junitxml={report}", f"--basetemp={out / 'pytest-temp'}",
            str(HERE / "test_native_click_windows.py"), str(HERE / "test_briefing_chrome.py"),
            *(f"{HERE / 'test_crawl_windows.py'}::{name}" for name in CRAWL_TESTS),
        ]
        env = {
            "PYTEST_ADDOPTS": "",
            "OPW42_BRIEFING_NATIVE_CLICK_MANIFEST": str(args.manifest.absolute()),
            "OPW42_BRIEFING_CHROME_PAIR": str(checked(manifest["visual_pair"])),
            "OPW41_BRIEFING_CRAWL_PAIR": str(checked(manifest["crawl_pair"])),
        }
        receipt["pytest"] = {"argv": argv, "env": env, "cwd": str(Path.cwd())}
        with log.open("wb") as stream:
            proc = subprocess.run(
                argv, env=os.environ | env, stdout=stream, stderr=subprocess.STDOUT, timeout=115, check=False
            )
        receipt["pytest"].update(exit=proc.returncode, log=pin(log), junit=pin(report))
        cases = ET.parse(report).findall(".//testcase")
        if proc.returncode or len(cases) != 29 or any(case.find("skipped") is not None for case in cases):
            raise ValueError(f"Native-click assertions did not all pass. See {log}")
        receipt["focused"] = f"{FOCUSED} PASS"
        receipt["cases"] = len(cases)
        if args.audio_receipt:
            receipt["paired"] = f"{PAIRED} BLOCKED"
            receipt["audio"] = pin(args.audio_receipt)
            if receipt["audio"]["sha256"] != args.audio_receipt_sha256:
                raise ValueError("Audio receipt digest mismatch")
            bind_audio(receipt["audio"], receipt["build"])
            receipt["paired"] = f"{PAIRED} PASS"
    except (ET.ParseError, KeyError, OSError, ValueError, subprocess.TimeoutExpired) as exc:
        receipt["blocker"] = str(exc)
    (out / "native-click-replay.json").write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
    print(receipt["focused"])
    print(receipt["paired"])
    if "blocker" in receipt:
        print(receipt["blocker"], file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
