import fnmatch
import hashlib
import json
import os
import shutil
import subprocess
from pathlib import Path
from zipfile import ZipFile

import pytest
import yaml

WORKFLOW = Path(__file__).resolve().parents[1] / ".github/workflows/release-windows.yml"
SOURCE = "MP3Sharp-1.0.5-opw7.1-source.zip"
SHA = "1a0def40bb66e80de4187a261de5910069982cc7"
TAG = "v0.5-RU"


def identity(data):
    return {"size": len(data), "digest": "sha256:" + hashlib.sha256(data).hexdigest()}


def run_step(step, work, env):
    assert step["shell"] == "pwsh"
    shell = shutil.which("pwsh") or shutil.which("powershell")
    script = work / f"{step['name']}.ps1"
    # The Actions pwsh runner stops on errors and propagates the last native exit code.
    script.write_text(
        "$ErrorActionPreference = 'Stop'\n"
        + step["run"]
        + "\nif (Test-Path variable:LASTEXITCODE) { exit $LASTEXITCODE }\n",
        encoding="ascii",
    )
    return subprocess.run(
        [
            shell,
            "-NoProfile",
            "-NonInteractive",
            "-ExecutionPolicy",
            "Bypass",
            "-File",
            str(script),
        ],
        cwd=work,
        env=env,
        check=True,
        capture_output=True,
        text=True,
        timeout=30,
    ).returncode


def replay(path, work, event, ref_name):
    workflow = yaml.load(path.read_bytes(), Loader=yaml.BaseLoader)
    if event == "push":
        assert any(
            fnmatch.fnmatchcase(ref_name, tag) for tag in workflow["on"]["push"]["tags"]
        )
    else:
        assert event in workflow["on"]
    ref_type = "tag" if event == "push" else "branch"
    env = dict(
        os.environ, GITHUB_REF_TYPE=ref_type, GITHUB_REF_NAME=ref_name, GITHUB_SHA=SHA
    )

    # Substitute the external build while executing the workflow's package invocation verbatim.
    packager = work / "packaging/windows/package-windows.ps1"
    packager.parent.mkdir(parents=True)
    packager.write_text(
        "param([string]$Tag, [string]$OutputDir)\n"
        "$ErrorActionPreference = 'Stop'\n"
        "New-Item -ItemType Directory -Path $OutputDir | Out-Null\n"
        'Set-Content -LiteralPath "$OutputDir/OpenPW-$Tag-x64.exe" -Value "CI installer $Tag"\n'
        'Compress-Archive -Path "$OutputDir/OpenPW-$Tag-x64.exe" '
        '-DestinationPath "$OutputDir/OpenPW-$Tag-x64-winportable.zip"\n',
        encoding="ascii",
    )

    staged_names = [
        f"OpenPW-{TAG}-x64.exe",
        f"OpenPW-{TAG}-x64-winportable.zip",
        *(f"OpenPW-{TAG}-HD-pack.zip.part{part:02}" for part in range(1, 5)),
        "RELEASE-NOTES.en.md",
        "SHA256SUMS.txt",
    ]
    before = {
        "id": 700,
        "draft": True,
        "assets": {
            name: {"id": asset_id, **identity(f"staged {name}".encode())}
            for asset_id, name in enumerate(staged_names, 1)
        },
    }
    after = dict(before, assets=before["assets"].copy())
    steps = []
    artifact = None
    release_calls = []
    windows = workflow["jobs"]["windows"]
    assert windows["runs-on"] == "windows-latest"
    for step in windows["steps"]:
        name = step.get("name", step.get("uses"))
        if step.get("if") == "github.ref_type == 'tag'" and ref_type != "tag":
            steps.append({"name": name, "mode": "skipped by tag condition"})
            continue
        assert step.get("if") in (None, "github.ref_type == 'tag'"), step
        mode = "simulated"
        if name == "Stage OpenPW dependency feed":
            package = work / ".runtime/nuget/feed/MP3Sharp.1.0.5-opw7.1.nupkg"
            package.parent.mkdir(parents=True)
            source_zip = work / SOURCE
            with ZipFile(source_zip, "w") as archive:
                archive.writestr("README", "dependency source fixture")
            with ZipFile(package, "w") as archive:
                archive.write(source_zip, SOURCE)
        elif name in ("Package", "Include MP3Sharp corresponding source"):
            steps.append(
                {
                    "name": name,
                    "mode": "PowerShell run block",
                    "exit": run_step(step, work, env),
                }
            )
            continue
        elif step.get("uses") == "actions/upload-artifact@v4":
            inputs = step["with"]
            archive_path = work / f"{inputs['name']}.zip"
            with ZipFile(archive_path, "w") as archive:
                for file in sorted(work.glob(inputs["path"])):
                    archive.write(file, file.name)
            with ZipFile(archive_path) as archive:
                artifact = {
                    "name": inputs["name"],
                    "path": archive_path.name,
                    **identity(archive_path.read_bytes()),
                    "entries": {
                        name: identity(archive.read(name))
                        for name in archive.namelist()
                    },
                }
            mode = "local Actions artifact ZIP"
        elif step.get("uses") == "softprops/action-gh-release@v2":
            release_calls.append(name)
            if workflow["permissions"]["contents"] == "write":
                after["draft"] = step["with"].get("draft") == "true"
                for asset_id, file in enumerate(
                    sorted(work.glob(step["with"]["files"])), 100
                ):
                    after["assets"][file.name] = {
                        "id": asset_id,
                        **identity(file.read_bytes()),
                    }
            mode = "local release draft mutation"
        else:
            assert name in (
                "actions/checkout@v4",
                "actions/setup-dotnet@v4",
                "Fetch the engine and build",
                "Install NSIS",
            ), step
        steps.append({"name": name, "mode": mode})

    result = {
        "event": event,
        "ref_type": ref_type,
        "ref_name": ref_name,
        "steps": steps,
        "before": before,
        "after": after,
        "release_calls": release_calls,
        "artifact": artifact,
    }
    (work / "replay.json").write_text(
        json.dumps(result, indent=2) + "\n", encoding="utf-8"
    )
    return workflow, result


@pytest.mark.skipif(
    not shutil.which("powershell"), reason="workflow requires Windows PowerShell"
)
@pytest.mark.parametrize(
    ("event", "ref_name", "version"),
    [("push", TAG, TAG), ("workflow_dispatch", "master", f"dev-{SHA[:7]}")],
    ids=["tag", "manual"],
)
def test_windows_workflow_keeps_release_draft(tmp_path, event, ref_name, version):
    workflow, result = replay(WORKFLOW, tmp_path, event, ref_name)
    artifact = result["artifact"]
    assert artifact["name"] == "OpenPW-windows"
    assert set(artifact["entries"]) == {
        f"OpenPW-{version}-x64.exe",
        f"OpenPW-{version}-x64-winportable.zip",
        SOURCE,
    }
    assert result["after"] == result["before"]
    assert not result["release_calls"]
    assert workflow["permissions"] == {"contents": "read"}
