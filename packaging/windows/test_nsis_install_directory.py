"""Exercise the production .onInit with NSIS, without installing anything.

Run with Python on Windows and pass the path to makensis.exe. The marked
runtime directory is used for the probe executables, logs, and temp files.
"""

import argparse
import json
import os
import re
import subprocess
from pathlib import Path

SCRIPT = Path(__file__).with_name("buildpackage.nsi")
REGISTRY_READ = 'ReadRegStr $INSTDIR HKLM "Software\\${PACKAGING_WINDOWS_REGISTRY_KEY}" "InstallDir"'


def check_directory(compiler, source, output):
    output.mkdir(parents=True, exist_ok=True)
    probe = output / "directory probe.exe"
    result = output / "directory.txt"
    script = output / "directory.nsi"
    body = re.search(r"(?ms)^Function \.onInit\n.+?^FunctionEnd$", source.read_text(encoding="utf-8"))[0]
    assert body.count(REGISTRY_READ) == 1, "Probe must substitute the production registry read"
    body = body.replace(REGISTRY_READ, 'ReadEnvStr $INSTDIR "OPENPW_NSIS_PREVIOUS_DIR"')
    script.write_text(
        f'''Name "OpenPW destination probe"
OutFile "{probe}"
RequestExecutionLevel user
Unicode true
!define PACKAGING_WINDOWS_INSTALL_DIR_NAME OpenPW
{body}
Section
  FileOpen $0 "{result}" w
  FileWrite $0 "$INSTDIR"
  FileClose $0
SectionEnd
''',
        encoding="ascii",
    )
    env = {**os.environ, "TEMP": str(output), "TMP": str(output)}
    build = [str(compiler), "-V2", str(script)]
    compiled = subprocess.run(build, env=env, check=True, capture_output=True, timeout=30)
    default = Path(os.environ["ProgramW6432"]) / "OpenPW"
    previous = output / "Previous directory"
    requested = output / "Explicit destination"
    cases = [
        ("default", "", "/S", default),
        ("upgrade", str(previous), "/S", previous),
        ("explicit clean", "", f"/S /D={requested}", requested),
        ("explicit precedence", str(previous), f"/S /D={requested}", requested),
        ("incorrectly quoted switch", "", f'/S "/D={requested}"', default),
    ]
    observations = []
    for name, prior, arguments, expected in cases:
        result.unlink(missing_ok=True)
        env["OPENPW_NSIS_PREVIOUS_DIR"] = prior
        # A list would quote the entire /D switch. NSIS reads the raw remainder.
        command_line = f'"{probe}" {arguments}'
        process = subprocess.run(
            command_line, executable=probe, env=env, cwd=output, timeout=15, capture_output=True, check=False,
        )
        actual = result.read_text(encoding="utf-8") if result.exists() else None
        observations.append({
            "case": name, "command_line": command_line, "previous": prior, "exit": process.returncode,
            "expected": str(expected), "observed": actual, "passed": process.returncode == 0 and actual == str(expected),
        })
    return {
        "build": build, "build_exit": compiled.returncode, "source": str(source), "cases": observations,
        "passed": all(case["passed"] for case in observations),
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("makensis", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--source", type=Path, default=SCRIPT)
    args = parser.parse_args()
    evidence = check_directory(args.makensis.resolve(), args.source.resolve(), args.output.resolve())
    (args.output / "directory-check.json").write_text(json.dumps(evidence, indent=2), encoding="utf-8")
    print("NSIS_INSTALL_DIRECTORY", "PASS" if evidence["passed"] else "FAIL")
    return 0 if evidence["passed"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
