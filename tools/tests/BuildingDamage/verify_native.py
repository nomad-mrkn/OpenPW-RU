"""Pair stock oracle draws with the actual OpenPW framebuffer at native pixel density."""

import argparse
import json
import sys
from collections import defaultdict
from hashlib import sha256
from itertools import pairwise
from pathlib import Path
from struct import iter_unpack

FIXTURES = {
    100: ('primitive-powerhouse', 'Primitive', (1, 3)),
    96: ('primitive-sanctuary', 'Primitive', (1, 3)),
    114: ('elf-elftree', 'Elf', (6,)),
    130: ('tyrano-nest', 'Tyrano', (2,)),
    147: ('demon-volcano', 'Demon', (0,)),
}


def digest(data):
    return sha256(data).hexdigest()


def trace(path):
    return [json.loads(line) for line in path.read_bytes().splitlines()]


def blob(directory, record, key):
    data = (directory / record[key]).read_bytes()
    assert digest(data) == record['sha256'], record
    return data


def stock_draws(directory):
    groups = defaultdict(dict)
    for record in trace(directory / 'events.jsonl'):
        if 'key' in record:
            group = groups[record['key']]
            assert record['kind'] not in group, record
            group[record['kind']] = record

    draws = {}
    for group in groups.values():
        row = group['stock.before']
        actor = row['actor']
        key = (actor['type'], row['ordinal'], row['band'], row['phase'])
        assert key not in draws, key
        draws[key] = group
    return draws


def rgb565(bgra):
    return ((bgra >> 8) & 0xF800) | ((bgra >> 5) & 0x07E0) | ((bgra >> 3) & 0x001F)


def composite(background, source, darken):
    result = 0
    for shift, levels in ((11, 32), (5, 64), (0, 32)):
        dest = background >> shift & (levels - 1)
        src = source >> shift & (levels - 1)
        value = dest * (levels - src) // levels if darken else min(levels - 1, max(src, dest * levels // (levels - src)))
        result |= value << shift
    return result


def pixel_matches(pixels, indices, palette, darken, key):
    changed = 0
    first_mismatch = None
    mismatches = 0
    for i, (index, (before, after)) in enumerate(zip(indices, pixels, strict=True)):
        expected = composite(before, palette[index], darken) if index else before
        changed += before != after
        if after != expected:
            mismatches += 1
            if first_mismatch is None:
                first_mismatch = (i, index, before, expected, after)
    assert not mismatches, (key, mismatches, first_mismatch)
    return changed


def frame_evidence(key, candidate, stock, group, local, reference, archive, decode_spz):
    actor_type, ordinal, band, phase = key
    actor, race, families = FIXTURES[actor_type]
    family = families[ordinal]
    mode = 6 if race in ('Demon', 'Tyrano') else 4
    member = 41 + 64 * family + 21 * (band - 1) + phase
    for record in (candidate, stock):
        for name, expected in (('family', family), ('mode', mode), ('member', member)):
            assert record[name] == expected, (key, name, record)

    stock_actor = stock['actor']
    relative_anchor = [pos + cam - origin for pos, cam, origin in
                       zip(stock['anchor'], stock['camera'], stock_actor['pos'], strict=True)]
    assert candidate['actor'] == actor and candidate['anchor'] == relative_anchor, (key, candidate, relative_anchor)
    assert candidate['viewport'] == [1000, 720] and stock['viewport'] == [800, 600], key
    assert candidate['hp'] == candidate['maxHP'] - band * (candidate['maxHP'] // 4) - 1, candidate
    assert stock_actor['hp'] == stock_actor['max'] - band * (stock_actor['max'] // 4) - 1, stock_actor
    assert candidate['tick'] // 2 % 21 == stock['tick'] % 21 == phase, (key, candidate, stock)

    payload = archive[member].payload
    decoded = decode_spz(payload)
    palette = archive[40 + 64 * family].payload
    bgra = [palette[i:i + 3][::-1] + b'\xff' for i in range(0, 1024, 4)]
    bgra[0] = b'\0' * 4
    frame_hash = digest(b''.join(bgra[i] for i in decoded.indices))
    assert candidate['source'] == frame_hash, (key, candidate['source'], frame_hash)
    assert candidate['size'] == stock['size'] == [decoded.width, decoded.height], key
    assert candidate['offset'] == stock['offset'] == list(decoded.header_words[:2]), key
    rows = blob(reference, group['stock.spz.rows'], 'bin')
    assert payload[32:32 + len(rows)] == rows, key
    colors = [rgb565(int.from_bytes(pixel, 'little')) for pixel in bgra]
    assert colors[1:] == [color for color, in iter_unpack('<H', blob(reference, group['stock.palette16'], 'bin'))][1:], key

    stock_before = blob(reference, stock, 'bin')
    stock_after = blob(reference, group['stock.after'], 'bin')
    cand_before = blob(local, candidate['before'], 'file')
    cand_after = blob(local, candidate['after'], 'file')
    # The viewport and body/terrain differ. Align the native pixels by each anchor,
    # then check both blitters against their own captured background in RGB565.
    left, top, right, bottom = stock['bounds']
    x = left - stock['anchor'][0] - stock['offset'][0]
    y = top - stock['anchor'][1] - stock['offset'][1]
    cropped = b''.join(decoded.indices[row * decoded.width + x:row * decoded.width + x + right - left]
                       for row in range(y, y + bottom - top))
    reference_pixels = ((a, b) for (a,), (b,) in zip(iter_unpack('<H', stock_before),
                                                    iter_unpack('<H', stock_after), strict=True))
    actual_pixels = ((rgb565(a), rgb565(b)) for (a,), (b,) in zip(iter_unpack('<I', cand_before),
                                                                iter_unpack('<I', cand_after), strict=True))
    return {
        'actor': actor, 'race': race, 'stock_type': actor_type, 'family': family, 'ordinal': ordinal,
        'band': band, 'phase': phase, 'anchor': relative_anchor, 'size': candidate['size'], 'offset': candidate['offset'],
        'archive_member': member, 'source_sha256': digest(payload), 'index_sha256': digest(decoded.indices),
        'palette_sha256': digest(palette), 'bgra_sha256': frame_hash,
        'stock': {'actor': stock_actor, 'tick': stock['tick'], 'time': stock['time'], 'sample': stock['key'],
                  'viewport': stock['viewport'], 'bounds': stock['bounds'], 'before': stock['sha256'],
                  'after': group['stock.after']['sha256'], 'rows': group['stock.spz.rows']['sha256'],
                  'changed': pixel_matches(reference_pixels, cropped, colors, mode == 6, ('stock', key))},
        'candidate': {'hp': candidate['hp'], 'max_hp': candidate['maxHP'], 'tick': candidate['tick'],
                      'time': candidate['time'], 'viewport': candidate['viewport'],
                      'before': candidate['before']['sha256'], 'after': candidate['after']['sha256'],
                      'changed': pixel_matches(actual_pixels, decoded.indices, colors, mode == 6, ('candidate', key))},
    }


def timing(evidence):
    series = defaultdict(list)
    for row in evidence:
        for side in ('stock', 'candidate'):
            series[side, row['actor'], row['ordinal'], row['band']].append(row[side])

    result = []
    for (side, actor, ordinal, band), frames in series.items():
        ordered = sorted(frames, key=lambda row: row['tick'])
        expected_period = 71 if side == 'stock' else 72
        divisor = 1 if side == 'stock' else 2
        ticks = [row['tick'] // divisor for row in ordered]
        assert len(ticks) == 21 and ticks == list(range(ticks[0], ticks[0] + 21)), (side, actor, ordinal, band, ticks)
        intervals = [b['time'] - a['time'] for a, b in pairwise(ordered)]
        elapsed = sum(intervals)
        assert elapsed > 0 and abs(elapsed / 20 - expected_period) <= 5, (side, actor, ordinal, band, elapsed)
        result.append({
            'side': side, 'actor': actor, 'ordinal': ordinal, 'band': band, 'start_tick': ordered[0]['tick'],
            'end_tick': ordered[-1]['tick'], 'mean_phase_ms': elapsed / 20, 'nominal_phase_ms': expected_period,
        })
    return result


def verify(local, reference, source, parse_trc, decode_spz):
    archive_bytes = source.read_bytes()
    archive = parse_trc(archive_bytes).members
    stock = stock_draws(reference)
    candidate = {}
    for row in trace(local / 'frames.jsonl'):
        key = (row['stockType'], row['ordinal'], row['band'], row['phase'])
        assert key not in candidate, key
        candidate[key] = row
    expected = {(kind, ordinal, band, phase)
                for kind, (_, _, families) in FIXTURES.items() for ordinal in range(len(families))
                for band in range(1, 4) for phase in range(21)}
    assert set(stock) == set(candidate) == expected, (
        sorted(expected - set(stock)), sorted(expected - set(candidate)),
        sorted((set(stock) | set(candidate)) - expected),
    )

    frames = [
        frame_evidence(key, candidate[key], stock[key]['stock.before'], stock[key], local, reference, archive, decode_spz)
        for key in sorted(expected)
    ]
    return {
        'archive_sha256': digest(archive_bytes),
        'stock_trace_sha256': digest((reference / 'events.jsonl').read_bytes()),
        'candidate_trace_sha256': digest((local / 'frames.jsonl').read_bytes()),
        'frames': frames,
        'timing': timing(frames),
    }


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ('candidate', 'stock', 'archive', 'extract_root', 'output'):
        parser.add_argument(name, type=Path)
    args = parser.parse_args()
    sys.path.insert(0, str(args.extract_root))
    from tools.extract.spz import decode_spz
    from tools.extract.trc import parse_trc

    manifest = verify(args.candidate, args.stock, args.archive, parse_trc, decode_spz)
    args.output.write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8')
    print('OPW41_BUILDING_DAMAGE_NATIVE_APPEARANCE PASS')
