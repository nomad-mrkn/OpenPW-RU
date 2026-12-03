"""Read the OPW-32 dispatch table from the pinned local installation."""

import hashlib
import os
import struct
from pathlib import Path

import pytest


@pytest.fixture(scope="module")
def pw_exe():
    source = os.environ.get("GAME_SRC_DIR")
    if not source:
        pytest.skip("Set GAME_SRC_DIR to the local original installation")
    data = (Path(source) / "Pw.exe").read_bytes()
    assert hashlib.sha256(data).hexdigest() == "11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5"
    return data


def file_offset(exe, address):
    pe = struct.unpack_from("<I", exe, 0x3C)[0]
    assert exe[pe : pe + 4] == b"PE\0\0"
    section_count = struct.unpack_from("<H", exe, pe + 6)[0]
    optional_size = struct.unpack_from("<H", exe, pe + 20)[0]
    optional = pe + 24
    assert struct.unpack_from("<H", exe, optional)[0] == 0x10B
    rva = address - struct.unpack_from("<I", exe, optional + 28)[0]
    for section in range(section_count):
        header = optional + optional_size + section * 40
        start, raw_size, raw_offset = struct.unpack_from("<III", exe, header + 12)
        if start <= rva < start + raw_size:
            return raw_offset + rva - start
    raise ValueError(f"Address {address:#x} has no raw section")


def signature(phrase):
    data = phrase.encode("ascii")
    return len(data), sum(byte ^ remaining for remaining, byte in zip(range(len(data), 0, -1), data))


@pytest.mark.parametrize(
    ("phrase", "index", "address"),
    [
        ("eat berry berry.", 32, 0x473AFB),
        ("i got a power.", 33, 0x473B0D),
        ("where am i ?", 18, 0x4738CB),
        ("skip the scenario.", 17, 0x4738B8),
        ("show ending story.", 31, 0x473AD1),
        *((f"go stage #{stage}", 18 + stage, 0x4738D9 + 0x2A * (stage - 1)) for stage in range(1, 13)),
    ],
)
def test_original_dispatch(pw_exe, phrase, index, address):
    keys = file_offset(pw_exe, 0x6690D8)
    jumps = file_offset(pw_exe, 0x6691E8)
    table = [struct.unpack_from("<II", pw_exe, keys + 8 * slot) for slot in range(34)]
    assert [slot for slot, key in enumerate(table) if key == signature(phrase)] == [index]
    assert struct.unpack_from("<I", pw_exe, jumps + 4 * index) == (address,)
    assert signature(phrase.upper()) != table[index]
    assert signature(phrase.rstrip(".?") if phrase.endswith((".", "?")) else phrase + ".") != table[index]
