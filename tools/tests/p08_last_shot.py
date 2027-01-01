"""Run with Python 3.12+ on Windows after make.cmd all and installing Primitive 08.

Set DOTNET_ROOT to the SDK directory. Logs and private mod copies go under test-results.
"""

import argparse
import os
from pathlib import Path
import shutil
import tempfile

from trigger_pairs import ROOT, run

WIN_CASES = ("lethal", "hidden-chief")
LOSS_TICKS = {"stranded": 1001, "nonlethal": 1021, "hidden-nonlethal": 909}


def validate(case, log, code):
    mode = case["mode"]
    if mode.startswith("hidden-"):
        expected = ["P08 hidden chief hit"]
    else:
        expected = ["P08 cargo loaded"] if mode == "cargo" else ["P08 stranded"]
        if mode != "stranded":
            expected.append("P08 late arrow hit")
    if mode in WIN_CASES:
        expected += ["P08 chief returned", "campaign: won at tick "]
    elif mode == "cargo":
        expected.append("P08 cargo unloaded")
    else:
        expected.append(f"campaign: lost at tick {LOSS_TICKS[mode]}\n")
    expected_code = 1 if mode in LOSS_TICKS else 0
    errors = [] if code == expected_code else [f"unexpected exit {code}"]
    if any(message in log.lower() for message in ("fatal lua", "unhandled exception", "out of sync")):
        errors.append("unexpected runtime error")
    for marker in expected:
        if marker not in log:
            errors.append(f"missing {marker.strip()}")
    return errors


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--build-root", type=Path, default=ROOT)
    parser.add_argument("--results", type=Path, default=ROOT / "test-results")
    parser.add_argument("--content", type=Path, default=Path(os.environ["APPDATA"]) / "OpenRA/Content")
    args = parser.parse_args()
    root, content = args.build_root.resolve(), args.content.resolve()
    if not (content / "pw/maps/primitive-08/mission.lua").is_file():
        parser.error("Install the converted primitive-08 mission first")
    results = args.results.resolve()
    results.mkdir(parents=True, exist_ok=True)
    output = Path(tempfile.mkdtemp(prefix="p08-", dir=results))
    print(f"Logs: {output}", flush=True)
    fixture = Path(__file__).with_suffix(".lua").read_text(encoding="utf-8")
    failed = False
    for mode in ("hidden-chief", "hidden-nonlethal", "stranded", "lethal", "nonlethal", "cargo"):
        folder = output / mode
        mods = folder / "mods"
        shutil.copytree(root / "mods/pw", mods / "pw")
        with (mods / "pw/scripts/campaign.lua").open("a", encoding="utf-8") as script:
            script.write(f'\nlocal lastShot = "{mode}"\n{fixture}')
        errors = run({"mission": "primitive-08", "mode": mode}, root, content, folder,
                     mods=mods, max_ticks=12000 if mode in WIN_CASES else 3000, validate=validate)
        print(folder.name, "FAIL" if errors else "PASS", *errors, flush=True)
        failed |= bool(errors)
    return int(failed)


if __name__ == "__main__":
    raise SystemExit(main())
