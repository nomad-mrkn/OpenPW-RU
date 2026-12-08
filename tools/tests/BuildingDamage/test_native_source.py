"""Check the installed damage banks and every supported CHR anchor binding."""

import os
import re
from pathlib import Path
from struct import unpack_from

import pytest

ROOT = Path(__file__).resolve().parents[3]
RACES = ('primitive', 'elf', 'tyrano', 'demon')


@pytest.fixture(scope='module')
def source():
    folder = os.environ.get('GAME_SRC_DIR')
    if folder is None:
        pytest.skip('GAME_SRC_DIR is needed for installed asset checks')
    trc = pytest.importorskip('tools.extract.trc')
    return Path(folder), trc.parse_trc


def test_chr_damage_anchors(source):
    folder, parse_trc = source
    characters = parse_trc((folder / 'Jw2_09.trc').read_bytes()).members
    rules = (ROOT / 'mods/pw/rules/building-damage.yaml').read_text(encoding='utf-8')
    bindings = dict(re.findall(r'^([\w-]+):\n((?:\t[^\n]*\n)+)', rules, re.MULTILINE))
    for member in characters[96:160]:
        if len(member.payload) < 0x24BC:
            continue
        count, = unpack_from('<i', member.payload, 0x13E0)
        if not count:
            continue
        race = RACES[(member.index - 96) // 16]
        short_name = member.name_bytes.split(b'.')[0].rstrip(b'\0').decode('ascii').lower()
        actor, = [name for name in bindings if name.startswith(f'{race}-{short_name}')]
        rule = bindings.pop(actor)
        mode, = unpack_from('<i', member.payload, 0x338)
        assert mode == (6 if 'Darken: true' in rule else 4), actor
        expected = list(zip(*(unpack_from(f'<{count}i', member.payload, field)
                              for field in (0x180C, 0x190C, 0x170C)), strict=True))
        anchors = [tuple(map(int, match)) for match in
                   re.findall(r'^\t\t\t\d+: (-?\d+), (-?\d+), (\d+)$', rule, re.MULTILINE)]
        assert anchors == expected, actor
    assert not bindings


def test_all_damage_banks_decode(source):
    folder, parse_trc = source
    spz = pytest.importorskip('tools.extract.spz')
    members = parse_trc((folder / 'Jw2_07.trc').read_bytes()).members
    for family in range(9):
        palette = 40 + 64 * family
        assert len(members[palette].payload) == 1024
        for entry in members[palette + 1:palette + 64]:
            frame = spz.decode_spz(entry.payload)
            assert frame.width > 0 and frame.height > 0
            assert len(frame.indices) == frame.width * frame.height
