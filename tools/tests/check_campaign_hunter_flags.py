"""Compare stock faction PwLevels rules to the campaign hunter mask in Jw2_09.trc."""

import argparse
import struct
import zlib
from pathlib import Path

from check_campaign_obi import member


RULES = Path(__file__).resolve().parents[2] / "mods/pw/rules"
RACES = ("primitive", "elf", "tyrano", "demon")
# Units.ArchiveSlug overrides these truncated equipment names in slots 0–63.
EQUIPPED = {
    10: "powerman-shield-of-peace",
    11: "soldier-fire-arrow",
    12: "soldier-venom-arrow",
    13: "knight-spear-of-justice",
}


def level_rules():
    # Stock faction files declare PwLevels directly, including equipped variants.
    actors = {}
    for race in RACES:
        source = (RULES / race / "units.yaml").read_text(encoding="utf-8")
        actor = None
        for line in source.splitlines():
            line = line.partition("#")[0].rstrip()
            if line and not line[0].isspace():
                actor = line.removesuffix(":") if line.startswith(race + "-") else None
                if actor:
                    actors[actor] = False
            elif actor and line == "\tPwLevels:":
                actors[actor] = True
    return actors


def check(path, actors):
    remaining = actors.copy()
    enabled = 0
    with path.open("rb") as stream:
        if struct.unpack_from("<4sIII", stream.read(32)) != (b"TRC\x1a", 170, 170, 32 + 170 * 32):
            raise ValueError("expected a stock Jw2_09.trc")
        directory = stream.read(170 * 32)
        for slot in range(64):
            name = directory[slot * 32:slot * 32 + 12].split(b"\0")[0]
            if name == b"Null.chr":
                member(stream, directory, slot, name, (1,))
                continue

            data = member(stream, directory, slot, name, range(0x24BC, 8 * 1024 * 1024))
            slug = EQUIPPED.get(slot, Path(name.decode("ascii")).stem.lower())
            actor = f"{RACES[slot // 16]}-{slug}"
            if actor not in remaining:
                raise ValueError(f"slot {slot}: missing or duplicate actor {actor}")
            flags, = struct.unpack_from("<I", data, 0x1F4)
            levels = remaining.pop(actor)
            # Pw.exe 0x422223: and edx, 2.
            native = bool(flags & 2)
            if native != levels:
                raise ValueError(f"slot {slot} {actor}: CHR flags={flags:#x}, PwLevels={levels}")
            enabled += native

    if remaining or (len(actors), enabled) != (54, 38):
        raise ValueError(f"unexpected roster: {len(actors)} types, {enabled} enabled, unmatched {sorted(remaining)}")
    print(f"PASS {path}: slots 0-63, 54 actors, 38 with PwLevels, 10 empty")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archives", type=Path, nargs="+", help="local Jw2_09.trc file(s)")
    args = parser.parse_args()
    rules = level_rules()
    for archive in args.archives:
        try:
            check(archive, rules)
        except (OSError, ValueError, struct.error, zlib.error) as error:
            parser.exit(1, f"FAIL {archive}: {error}\n")
