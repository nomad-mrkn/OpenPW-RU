"""Verify the original campaign's linked OBI pools without extracting files."""

import argparse
import hashlib
import re
import struct
import zlib
from collections import Counter
from pathlib import Path


SLOT_SIZE = 60
POOL_SIZE = 512 * SLOT_SIZE
MISSIONS = [f"{race}{stage:02}" for stage in range(1, 13) for race in "PETD"]
EXPECTED = {
    "D02": {16: 1},
    "P03": {1: 12, 3: 10},
    "E05": {19: 1},
    "D05": {1: 1},
    "P07": {14: 1},
    "T12": {14: 1},
}
# Both editions have the same list heads and complete pools, including inactive slots.
REFERENCE = "a5ece5b1590a7cdc54db0a57a8ee69995bd254d678c94471b6293da3ba33b4ba"


def member(stream, directory, index, expected, sizes):
    name, offset, size, packed = struct.unpack_from("<12sIII", directory, index * 32)
    if name.split(b"\0")[0] != expected or size not in sizes or not 0 < packed <= size:
        raise ValueError(f"unexpected TRC entry {index}, expected {expected!r}")
    stream.seek(32 + len(directory) + offset)
    data = stream.read(packed)
    if packed != size:
        decoder = zlib.decompressobj()
        data = decoder.decompress(data, size + 1)
        if not decoder.eof or decoder.unused_data:
            raise ValueError(f"invalid compressed member {index}")
    if len(data) != size:
        raise ValueError(f"incorrect size for member {index}")
    return data


class LinkCycle(ValueError):
    pass


def walk(pool, head):
    previous = 0
    seen = set()
    while head:
        if head % SLOT_SIZE or not 0 < head < POOL_SIZE:
            raise ValueError(f"invalid slot offset {head}")
        if head in seen:
            raise LinkCycle(f"cycle at offset {head}")
        seen.add(head)
        back, following = struct.unpack_from("<II", pool, head + 0x34)
        if back != previous:
            raise ValueError(f"broken back link at offset {head}")
        yield head
        previous, head = head, following


def negative_control(pool, head):
    damaged = bytearray(pool)
    struct.pack_into("<I", damaged, head + 0x38, head)
    try:
        list(walk(damaged, head))
    except LinkCycle:
        return
    raise ValueError("failed to reject the injected P03 cycle")


def check_maps(folder, placements):
    races = dict(zip("PETD", ("primitive", "elf", "tyrano", "demon")))
    for mission, expected in placements.items():
        name = f"{races[mission[0]]}-{mission[1:]}"
        yaml = (folder / name / "map.yaml").read_text(encoding="utf-8")
        lines = yaml.splitlines()
        actual = []
        for index, line in enumerate(lines):
            if re.fullmatch(r"\t[^:]+: (meat-|story-item-).*", line):
                end = index + 1
                while end < len(lines) and lines[end].startswith("\t\t"):
                    end += 1
                actual.append("\n".join(lines[index:end]))
        if actual != expected:
            raise ValueError(f"{name}: expected {len(expected)} ground items, got {len(actual)} "
                             f"or mismatched actor data: {actual[:1]}")
    print(f"PASS {folder}: {len(placements)} maps, exact ground item types, quantities, positions and order")


def check(path, maps=None):
    digest = hashlib.sha256()
    placements = {}
    stale = total = 0
    with path.open("rb") as stream:
        header = stream.read(32)
        count = len(MISSIONS) * 32
        if struct.unpack_from("<4sIII", header) != (b"TRC\x1a", count, count, 32 + count * 32):
            raise ValueError("expected a 48-section Jw2_06.trc")
        directory = stream.read(count * 32)
        for section, mission in enumerate(MISSIONS):
            base = section * 32
            if directory[base * 32:base * 32 + 9] != f"{mission}_S.MP3".encode():
                raise ValueError(f"missing {mission} at section {section}")
            jw2 = member(stream, directory, base + 2, b"JW2", (94316, 94320))
            terrain = member(stream, directory, base + 3, b"P_MAP", (368,))
            pool = member(stream, directory, base + 10, b"OBI", (POOL_SIZE,))
            width, height = struct.unpack_from("<II", terrain, 0x164)
            heads = jw2[0x1448:0x1450]
            digest.update(heads)
            digest.update(pool)
            active, unused = struct.unpack("<II", heads)
            try:
                live, free = set(walk(pool, active)), set(walk(pool, unused))
            except ValueError as error:
                raise ValueError(f"{mission}: {error}") from error
            if live & free or len(live | free) != 511:
                raise ValueError(f"{mission}: live and free lists must partition slots 1–511")
            stale += sum(any(pool[p:p + 0x34]) for p in free)
            items = Counter()
            placements[mission] = []
            for p in walk(pool, active):
                item, x, y, field, amount = struct.unpack_from("<I32xIIII", pool, p)
                if x % 32 or y % 32 or x >= width * 32 or y >= height * 32:
                    raise ValueError(f"{mission}: invalid position ({x},{y}) at offset {p}")
                if amount != 1 or field != (1 if item in (1, 3) else 40):
                    raise ValueError(f"{mission}: unexpected item fields at offset {p}")
                items[item] += 1
                actor = {1: "meat-small", 3: "meat-large"}.get(item, f"story-item-{item:02}")
                block = (f"\tGround{p // SLOT_SIZE}: {actor}\n\t\tOwner: Neutral\n"
                         f"\t\tLocation: {x // 32 + 1},{y // 32 + 1}")
                if item <= 4:
                    block += f"\n\t\tPwMeatAmount: {amount}"
                placements[mission].append(block)
            if items != EXPECTED.get(mission, {}):
                raise ValueError(f"{mission}: unexpected live items {dict(items)}")
            total += len(live)
            if mission == "P03":
                negative_control(pool, active)
    if stale != 36 or digest.hexdigest() != REFERENCE:
        raise ValueError(f"unexpected OBI snapshot {digest.hexdigest()}, {stale} stale records")
    print(f"PASS {path}: {len(MISSIONS)} sections, {total} live, {stale} stale, P03 cycle rejected")
    if maps:
        check_maps(maps, placements)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--maps", type=Path, help="also verify a converted campaign maps directory")
    parser.add_argument("archives", type=Path, nargs="+", help="local Jw2_06.trc file(s)")
    args = parser.parse_args()
    for archive in args.archives:
        try:
            check(archive, args.maps)
        except (OSError, ValueError, struct.error, zlib.error) as error:
            parser.exit(1, f"FAIL {archive}: {error}\n")
