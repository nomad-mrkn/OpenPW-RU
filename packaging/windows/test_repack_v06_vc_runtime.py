import hashlib
from zipfile import ZipFile

import pytest
import repack_v06_vc_runtime as package


def test_append_runtime_preserves_all_portable_files(tmp_path, monkeypatch):
    original = tmp_path / "original.zip"
    replacement = tmp_path / "replacement.zip"
    name = "msvcp140.dll"
    runtime = tmp_path / name
    runtime.write_bytes(b"runtime")
    sha256 = hashlib.sha256(runtime.read_bytes()).hexdigest()
    monkeypatch.setattr(package, "RUNTIME", {name: sha256})
    with ZipFile(original, "w") as archive:
        archive.writestr("OpenPW/OpenPW.exe", b"launcher")
        archive.writestr("OpenPW/game/OpenPW.exe", b"game")
        archive.writestr("OpenPW/game/Support/settings.yaml", b"settings")
    original_bytes = original.read_bytes()

    before, after = package.repack_zip(original, replacement, tmp_path)

    assert before == package.zip_payload(original)
    assert after == before | {"OpenPW/game/msvcp140.dll": sha256}
    assert original.read_bytes() == original_bytes
    with ZipFile(original) as old, ZipFile(replacement) as new:
        assert new.namelist()[:len(old.namelist())] == old.namelist()
        assert replacement.read_bytes()[:old.start_dir] == original_bytes[:old.start_dir]
        assert new.read("OpenPW/game/msvcp140.dll") == b"runtime"

    runtime.write_bytes(b"changed")
    with pytest.raises(ValueError, match=r"changed=\['OpenPW/game/msvcp140.dll'\]"):
        package.repack_zip(original, replacement, tmp_path)


def test_reject_existing_runtime_path_ignoring_case(tmp_path):
    original = tmp_path / "original.zip"
    replacement = tmp_path / "replacement.zip"
    with ZipFile(original, "w") as archive:
        archive.writestr("OpenPW/game/MSVCP140.DLL", b"existing runtime")

    with pytest.raises(ValueError, match="already contains an app-local runtime path"):
        package.repack_zip(original, replacement, tmp_path)

    assert not replacement.exists()
