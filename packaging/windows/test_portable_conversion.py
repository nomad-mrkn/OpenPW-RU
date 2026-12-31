"""Check a Windows portable ZIP built by package-windows.ps1.

Set OPENPW_WINDOWS_PORTABLE_ZIP and OPENPW_{EN,RU}_SOURCE to absolute paths.
Use pytest --basetemp with a fresh local directory to retain logs and receipts.
"""

import hashlib
import json
import os
import re
import subprocess
import time
from pathlib import Path
from zipfile import ZipFile

import pytest

ROOT = Path(__file__).resolve().parents[2]
ARCHIVE_GAME = "OpenPW/game/"
TEST_MAPS = {
    "bot-test": "4-the-x-cross",
    "battle-four-ways": "4-four-ways",
    "battle-primitive-tyrano": "2-one-vs-one",
    "battle-primitive-demon": "2-one-vs-one",
    "battle-primitive-elf": "2-one-vs-one",
    "battle-tyrano-demon": "2-one-vs-one",
    "battle-tyrano-elf": "2-one-vs-one",
    "battle-demon-elf": "2-one-vs-one",
    "pathing-test": "2-one-vs-one",
}


def sha256(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def inventory(root, paths):
    return {path.relative_to(root).as_posix(): sha256(path) for path in sorted(paths)}


def source_inventory(source):
    files = [source / "Pw.exe", *source.glob("*.trc"), *source.joinpath("Maps").rglob("*.jw2")]
    return inventory(source, files)


def write_receipt(path, fields):
    path.write_text(json.dumps(fields, indent=2) + "\n", encoding="utf-8")


@pytest.fixture(scope="session")
def portable():
    path = os.environ.get("OPENPW_WINDOWS_PORTABLE_ZIP")
    if not path or os.name != "nt":
        pytest.skip("requires a Windows portable ZIP on Windows")
    return Path(path).resolve(strict=True)


@pytest.mark.skipif(os.name != "nt", reason="Windows portable updater")
@pytest.mark.parametrize("suffix", ["", "\\", "/"], ids=["plain", "backslash", "slash"])
def test_update_pack_preserves_local_progress_without_exporting_it(tmp_path, suffix):
    destination = tmp_path / "portable"
    support = destination / "game/Support"
    uid = "0123456789abcdef0123456789abcdef"
    local = [
        "pw-campaign.yaml",
        f"pw-campaign.yaml.{uid}.pending",
        f"pw-campaign.yaml.{uid}.tmp",
        f"pw-campaign.yaml.{uid}.pending.tmp",
        f"pw-campaign.yaml.{uid}.pending.{uid}.tmp",
        "Logs/debug.log",
        "Replays/test.orarep",
        "ModMetadata/test.yaml",
        *(f"Content/pw/maps/{name}/test.lua" for name in TEST_MAPS),
    ]
    kept = [
        "settings.yaml", "Content/pw/install-manifest.txt", "Content/pw/pw-campaign.yaml",
        "Content/pw/maps/primitive-01/map.yaml", "Content/pw/maps/battle-river/map.yaml",
        "Content/pw/other/pathing-test/example.txt",
    ]
    for name in local + kept:
        path = support / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(name.encode())

    run_update(tmp_path, destination, suffix, "-SkipContent")
    for name in local + kept:
        assert (support / name).read_bytes() == name.encode()
    with ZipFile(tmp_path / "portable-test.zip") as archive:
        assert "OpenPW/game/OpenPW.exe" in archive.namelist()
        assert not any("/maps/cheat-campaign-" in name for name in archive.namelist())
        assert ARCHIVE_GAME + "mods/pw/maps/shellmap/map.yaml" in archive.namelist()
        prefix = ARCHIVE_GAME + "Support/"
        assert {name.removeprefix(prefix) for name in archive.namelist() if name.startswith(prefix)} == set(kept)


@pytest.mark.skipif(os.name != "nt", reason="Windows portable updater")
def test_update_pack_excludes_generated_test_maps(tmp_path):
    destination = tmp_path / "portable"
    content = tmp_path / "content"
    installed = destination / "game/Support/Content/pw"
    files = ["install-manifest.txt", "maps/primitive-01/map.yaml", "maps/battle-river/map.yaml",
             "other/pathing-test/example.txt"]
    for name in files + [f"maps/{m}/test.lua" for m in TEST_MAPS]:
        path = content / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(name.encode())
    stale = installed / "maps/pathing-test/test.lua"
    stale.parent.mkdir(parents=True)
    stale.write_bytes(b"old")

    run_update(tmp_path, destination, "")
    assert {f.relative_to(installed).as_posix() for f in installed.rglob("*") if f.is_file()} == set(files)
    assert (content / "maps/pathing-test/test.lua").is_file()
    with ZipFile(tmp_path / "portable-test.zip") as archive:
        prefix = ARCHIVE_GAME + "Support/Content/pw/"
        assert {name.removeprefix(prefix) for name in archive.namelist() if name.startswith(prefix)} == set(files)


def run_update(tmp_path, destination, suffix, *options):
    # Wrap the 16px artwork in a single-entry ICO for the launcher compiler.
    png = (ROOT / "packaging/artwork/icon_16x16.png").read_bytes()
    icon = bytes.fromhex("0000010001001010000001002000") + len(png).to_bytes(4, "little") + b"\x16\0\0\0" + png
    release = tmp_path / "input.zip"
    with ZipFile(release, "w") as archive:
        archive.writestr("OpenPW/game/OpenPW.exe", b"synthetic")
        archive.writestr("OpenPW/game/pw.ico", icon)
        # Older Windows archives shipped these fixtures alongside the shellmap.
        for name in ("cheat-campaign-01", "cheat-campaign-02", "shellmap"):
            archive.writestr(ARCHIVE_GAME + f"mods/pw/maps/{name}/map.yaml", name)

    subprocess.run(
        ["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File",
         str(ROOT / "packaging/windows/update-portable.ps1"), "-Destination", str(destination) + suffix,
         "-Zip", str(release), "-Tag", "test", "-Content", str(tmp_path / "content"), *options, "-Pack"],
        env={**os.environ, "TEMP": str(tmp_path), "TMP": str(tmp_path)}, cwd=tmp_path, check=True, timeout=60,
    )


def test_portable_archive_excludes_local_content(portable, tmp_path):
    with ZipFile(portable) as archive:
        names = archive.namelist()
        assert len(names) == len({name.casefold() for name in names})
        assert all(name.startswith("OpenPW/") and "\\" not in name for name in names)
        assert {name for name in names if name.startswith(ARCHIVE_GAME + "Support/")} == {
            ARCHIVE_GAME + "Support/settings.yaml"
        }
        assert not any(Path(name).suffix.lower() in {".trc", ".trt", ".jw2"} for name in names)
        assert "OpenPW/OpenPW.exe" in names
        assert ARCHIVE_GAME + "OpenPW.exe" in names

        tracked = subprocess.check_output(
            ["git.exe", "ls-files", "--cached", "--", "mods"], cwd=ROOT, text=True, timeout=10
        ).splitlines()
        # Identify fixtures by their test entry point independently of the packager's category check.
        dev_maps = tuple(path.removesuffix("test.lua") for path in tracked
                         if re.match(r"^mods/[^/]+/maps/[^/]+/test\.lua$", path))
        expected = {
            path for path in tracked
            if not re.match(r"^mods/[^/]+/maps/([^/]+-test|test)/", path) and not path.startswith(dev_maps)
        }
        packaged = {
            name.removeprefix(ARCHIVE_GAME)
            for name in names
            if name.startswith((ARCHIVE_GAME + "mods/pw/", ARCHIVE_GAME + "mods/pw-content/"))
        }
        assert "mods/pw/maps/shellmap/map.yaml" in packaged
        assert packaged == expected
        for path in packaged - {"mods/pw/mod.yaml", "mods/pw-content/mod.yaml"}:
            assert archive.read(ARCHIVE_GAME + path) == (ROOT / path).read_bytes(), path

        engine = archive.read(ARCHIVE_GAME + "VERSION").decode("ascii").strip()
        config = (ROOT / "mod.config").read_text(encoding="utf-8")
        expected_engine = re.search(r'^ENGINE_VERSION="([^"]+)"$', config, re.MULTILINE)
        assert expected_engine and engine == expected_engine[1]
        critical = ("OpenRA.Utility.exe", "OpenRA.Utility.dll", "OpenRA.Game.dll", "OpenRA.Mods.Pw.dll")
        write_receipt(tmp_path / "archive.json", {
            "archive": str(portable),
            "archive_sha256": sha256(portable),
            "entry_count": len(names),
            "packaged_mod_files": len(packaged),
            "engine": engine,
            "binary_sha256": {name: hashlib.sha256(archive.read(ARCHIVE_GAME + name)).hexdigest() for name in critical},
        })


def check_campaign_text(campaign, edition):
    yaml = (campaign / "map.yaml").read_text(encoding="utf-8")
    messages = (campaign / "map.ftl").read_text(encoding="utf-8")
    script = (campaign / "mission.lua").read_text(encoding="ascii")
    assert "FluentMessages: map.ftl\n" in yaml
    assert "Briefing: pw-campaign-briefing\n" in yaml
    assert "Mission = {" in script
    assert 'Objective = "objective"' in script and 'Ending = "ending"' in script

    # The Lua script references Fluent keys. Check each localized value separately.
    title = re.search(r"^Title: (.+)$", yaml, re.MULTILINE)
    assert title, campaign
    values = {"title": title[1]}
    for key in ("pw-campaign-briefing", "objective", "ending"):
        message = re.search(rf"^{key} =\n    (.+)$", messages, re.MULTILINE)
        assert message, (campaign, key)
        values[key] = message[1]
    for key, value in values.items():
        assert re.search(r"[a-zA-Z\u0400-\u04ff]", value), (campaign, key)
        assert bool(re.search(r"[\u0400-\u04ff]", value)) == (edition == "RU"), (campaign, key, edition)


def check_maps(content, edition):
    maps = content / "maps"
    checked = []
    for number in range(1, 13):
        campaign = maps / f"primitive-{number:02}"
        for name in ("map.yaml", "map.ftl", "map.bin", "terrain.bin", "mission.lua", "intro.mp3", "outro.mp3"):
            path = campaign / name
            assert path.stat().st_size > 0, path
            checked.append(path)
        check_campaign_text(campaign, edition)

    library = (ROOT / "mods/pw/maps/economy-test/testlib.lua").read_bytes()
    for name, base in TEST_MAPS.items():
        generated = maps / name
        yaml = (generated / "map.yaml").read_text(encoding="utf-8")
        assert "Categories: Test\n" in yaml
        assert "Scripts: testlib.lua, test.lua\n" in yaml
        assert (generated / "testlib.lua").read_bytes() == library
        assert (generated / "test.lua").stat().st_size > 0
        for filename in ("map.bin", "map.png", "terrain.bin"):
            assert (generated / filename).read_bytes() == (maps / base / filename).read_bytes()
        checked.extend(path for path in generated.iterdir() if path.is_file())
    assert not (maps / "economy-test").exists()
    return checked


@pytest.mark.parametrize("edition", ["EN", "RU"])
def test_clean_portable_conversion(portable, tmp_path, edition):
    source = Path(os.environ[f"OPENPW_{edition}_SOURCE"]).absolute()
    inputs = source_inventory(source)
    assert any(name.startswith("Maps/") for name in inputs)

    extract = tmp_path / "extract"
    with ZipFile(portable) as archive:
        archive.extractall(extract)
    game = extract / ARCHIVE_GAME
    content = game / "Support/Content/pw"
    assert not (game / "Support/Content").exists()
    assert not (game / "mods/pw/maps/economy-test").exists()
    assert not (game / "mods/pw/maps/opw1a-converted-canary").exists()

    env = os.environ.copy()
    for key in ("ENGINE_DIR", "MOD_SEARCH_PATHS"):
        env.pop(key, None)
    for key in ("APPDATA", "LOCALAPPDATA", "USERPROFILE", "TEMP", "TMP"):
        folder = tmp_path / key
        folder.mkdir()
        env[key] = str(folder)
    assert not env.get("DOTNET_STARTUP_HOOKS")
    exe = game / "OpenRA.Utility.exe"
    command = [str(exe), "pw", "--install-assets", str(source)]
    stdout = tmp_path / "stdout.log"
    stderr = tmp_path / "stderr.log"
    receipt = {
        "edition": edition,
        "source": str(source),
        "resolved_source": str(source.resolve(strict=True)),
        "input_sha256": inputs,
        "archive_sha256": sha256(portable),
        "command": command,
        "cwd": str(game),
        "profile": {key: env[key] for key in ("APPDATA", "LOCALAPPDATA", "USERPROFILE", "TEMP", "TMP")},
        "utility_sha256": sha256(exe),
        "engine": (game / "VERSION").read_text(encoding="ascii"),
        "clean_content_root": str(content),
    }
    start = time.monotonic()
    try:
        with stdout.open("wb") as out, stderr.open("wb") as err:
            result = subprocess.run(command, cwd=game, env=env, stdout=out, stderr=err, timeout=85, check=False)
        receipt["exit_code"] = result.returncode
    finally:
        receipt.update(seconds=time.monotonic() - start, stdout_sha256=sha256(stdout), stderr_sha256=sha256(stderr))
        write_receipt(tmp_path / "conversion.json", receipt)
    assert result.returncode == 0, stderr.read_text(encoding="utf-8", errors="replace")
    log = stdout.read_text(encoding="utf-8", errors="replace")
    assert "Done in " in log

    manifest = content / "install-manifest.txt"
    manifest_lines = manifest.read_text(encoding="utf-8").splitlines()
    outputs = set(manifest_lines[1:])
    assert "missions/pw.yaml" in outputs
    assert outputs == {
        path.relative_to(content).as_posix() for path in content.rglob("*") if path.is_file() and path != manifest
    }
    assert len(outputs) == len(manifest_lines) - 1
    checked = check_maps(content, edition)
    assert source_inventory(source) == inputs
    receipt.update(
        output_file_count=len(outputs),
        output_sha256=inventory(content, [manifest, *checked]),
        source_unchanged=True,
        warnings=[line for line in log.splitlines() if line.startswith("WARNING: ")],
    )
    write_receipt(tmp_path / "conversion.json", receipt)
