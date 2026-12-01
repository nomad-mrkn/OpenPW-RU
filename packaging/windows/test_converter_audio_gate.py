"""Exercise the packaged Windows utility with synthetic TRCs and the rebuilt mod.

Set OPENPW_AUDIO_GATE_GAME to the staged package's game directory.
"""

import hashlib
import io
import json
import os
import struct
import subprocess
import wave
from pathlib import Path

import pytest

MANIFEST = "install-manifest.txt"
RECEIPT = "audio-decode-receipt.json"
ARCHIVES = (1, 2, 3, 5, 6, 7, 9, 11, 12, 15, 16)


def wav(samples=b"\x00\x01" * 128):
    buffer = io.BytesIO()
    with wave.open(buffer, "wb") as stream:
        stream.setparams((1, 2, 11025, 0, "NONE", "not compressed"))
        stream.writeframes(samples)
    return buffer.getvalue()


def mp3():
    # Four unpadded 128 kbps MPEG-1 Layer III frames with silent side info and payload.
    return (b"\xff\xfb\x90\xc4" + bytes(413)) * 4


def trc(*clips):
    header = struct.pack("<4sIII16x", b"TRC\x1a", len(clips), len(clips), 0x20 + 32 * len(clips))
    index = bytearray()
    offset = 0
    for i, clip in enumerate(clips):
        index.extend(struct.pack("<12sIII8x", f"clip{i}".encode(), offset, len(clip), len(clip)))
        offset += len(clip)
    return header + index + b"".join(clips)


@pytest.fixture(scope="session")
def game():
    folder = os.environ.get("OPENPW_AUDIO_GATE_GAME")
    if not folder or os.name != "nt":
        pytest.skip("requires a staged Windows utility with the rebuilt mod")
    return Path(folder).resolve(strict=True)


def convert(game, tmp_path, waves, tracks, previous):
    source = tmp_path / "source"
    source.mkdir()
    for number in ARCHIVES:
        data = {5: trc(*waves), 15: trc(*tracks)}.get(number, trc())
        (source / f"Jw2_{number:02}.trc").write_bytes(data)

    content = tmp_path / "content"
    content.mkdir()
    (content / MANIFEST).write_text("# previous conversion\n" + "\n".join(previous) + "\n", encoding="utf-8")
    for relative, data in previous.items():
        if data is not None:
            path = content / relative
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)

    result, receipt = run_conversion(game, tmp_path, source, content, "audio,music")
    return content, result, receipt


def run_conversion(game, output, source, content, only):
    env = os.environ.copy()
    for name in ("ENGINE_DIR", "MOD_SEARCH_PATHS", "DOTNET_STARTUP_HOOKS"):
        env.pop(name, None)
    for name in ("APPDATA", "LOCALAPPDATA", "USERPROFILE", "TEMP", "TMP"):
        profile = output / name
        profile.mkdir(parents=True)
        env[name] = str(profile)

    command = [
        str(game / "OpenRA.Utility.exe"),
        "pw",
        "--install-assets",
        str(source),
        "--out",
        str(content),
        "--only",
        only,
    ]
    result = subprocess.run(
        command, cwd=game, env=env, capture_output=True, timeout=30, check=False
    )
    (output / "stdout.log").write_bytes(result.stdout)
    (output / "stderr.log").write_bytes(result.stderr)
    (output / "command.json").write_text(
        json.dumps(
            {
                "argv": command,
                "cwd": str(game),
                "exit_status": result.returncode,
            }
        ),
        encoding="utf-8",
    )
    report = (content / RECEIPT).read_bytes()
    (output / RECEIPT).write_bytes(report)
    manifest = content / MANIFEST
    if manifest.is_file():
        (output / MANIFEST).write_bytes(manifest.read_bytes())
    return result, json.loads(report)


def check_receipt(content, receipt, expected):
    files = {entry["path"]: entry for entry in receipt["files"]}
    assert files.keys() == expected.keys()
    assert receipt["audioFiles"] == len(receipt["files"]) == len(expected)
    assert receipt["passed"] == sum(expected.values())
    assert receipt["failed"] == len(expected) - receipt["passed"]
    for relative, passed in expected.items():
        path = content / relative
        assert files[relative]["sha256"] == (hashlib.sha256(path.read_bytes()).hexdigest() if path.exists() else None)
        if passed:
            assert files[relative]["error"] is None
            assert files[relative]["pcmBytes"] > 0
        else:
            assert files[relative]["error"]
    return files


def test_conversion_requires_engine_decoded_audio(game, tmp_path):
    previous = {"sounds/preserved.WAV": wav(), "notes.txt": b"non-audio"}
    content, result, receipt = convert(game, tmp_path, [wav()], [mp3()], previous)
    assert result.returncode == 0, result.stderr
    assert b"Done in " in result.stdout
    manifest = (content / MANIFEST).read_bytes()
    paths = manifest.decode().splitlines()[1:]
    assert set(paths) == {*previous, "sounds/ui-00.wav", "music/title.mp3", RECEIPT}
    assert receipt["manifestSha256"] == hashlib.sha256(manifest).hexdigest()
    assert receipt["inventoryFiles"] == len(paths)
    files = check_receipt(content, receipt, {
        "music/title.mp3": True, "sounds/preserved.WAV": True, "sounds/ui-00.wav": True,
    })
    assert files["sounds/ui-00.wav"]["pcmBytes"] == 256
    assert files["music/title.mp3"]["pcmBytes"] == 4 * 1152 * 2


def test_conversion_rejects_bad_audio_and_records_every_outcome(game, tmp_path):
    invalid_wav = bytearray(wav())
    invalid_wav[20:22] = b"\xff\xff"
    content, result, receipt = convert(
        game, tmp_path, [invalid_wav, wav(b""), wav()],
        [bytes(64) + mp3(), b"ID3\x03\x00\x00\x00\x00\x00\x00" + bytes(32), mp3()],
        {"sounds/missing.wav": None},
    )
    assert result.returncode == 1
    assert b"Done in " not in result.stdout
    assert b"Audio decode failed for 'music/primitive-1.mp3'" in result.stderr
    assert not (content / MANIFEST).exists()
    assert receipt["inventoryFiles"] == 8
    files = check_receipt(content, receipt, {
        "music/title.mp3": False, "music/primitive-1.mp3": False, "music/primitive-2.mp3": True,
        "sounds/missing.wav": False, "sounds/ui-00.wav": False, "sounds/ui-01.wav": False, "sounds/ui-02.wav": True,
    })
    assert files["sounds/ui-01.wav"]["pcmBytes"] == 0
    assert "no PCM samples" in files["sounds/ui-01.wav"]["error"]


def test_partial_retry_revalidates_retained_audio(game, tmp_path):
    previous = {"sounds/preserved.WAV": wav(), "notes.txt": b"non-audio"}
    bad = "music/primitive-1.mp3"
    invalid_mp3 = bytes(64) + mp3()
    content, initial, initial_receipt = convert(
        game, tmp_path, [wav()], [mp3(), invalid_mp3], previous
    )
    expected = {
        "music/title.mp3": True,
        bad: False,
        "sounds/preserved.WAV": True,
        "sounds/ui-00.wav": True,
    }
    source = tmp_path / "source"

    assert initial.returncode == 1, initial.stderr
    assert b"Audio decode failed for 'music/primitive-1.mp3'" in initial.stderr
    assert not (content / MANIFEST).exists()
    assert initial_receipt["inventoryFiles"] == 6
    check_receipt(content, initial_receipt, expected)

    retry, retry_receipt = run_conversion(
        game, tmp_path / "bad-retry", source, content, "audio"
    )
    assert retry.returncode == 1, retry.stderr
    assert b"Audio decode failed for 'music/primitive-1.mp3'" in retry.stderr
    assert not (content / MANIFEST).exists()
    assert (content / bad).read_bytes() == invalid_mp3
    assert retry_receipt["inventoryFiles"] == 6
    check_receipt(content, retry_receipt, expected)

    (content / bad).write_bytes(mp3())
    repaired, repaired_receipt = run_conversion(
        game, tmp_path / "repaired-retry", source, content, "audio"
    )
    assert repaired.returncode == 0, repaired.stderr
    assert b"Done in " in repaired.stdout
    manifest = (content / MANIFEST).read_bytes()
    paths = manifest.decode().splitlines()[1:]
    assert set(paths) == {*previous, *expected, RECEIPT}
    assert repaired_receipt["inventoryFiles"] == len(paths) == 6
    assert repaired_receipt["manifestSha256"] == hashlib.sha256(manifest).hexdigest()
    check_receipt(content, repaired_receipt, dict.fromkeys(expected, True))
