"""Verify that the focused renderer transcript has matching on-screen fires."""

import argparse
import json
from pathlib import Path

from PIL import Image, ImageChops

STEPS = (
    'undamaged', '75-equal', '75-below', '50-equal', '50-below', '25-equal',
    '25-below', 'still-burning', 'repair-25', 'repair-50', 'repair-75', 'repair-full',
)
ANCHORS = {'power': ((19, 20), (-27, -5)), 'bubble': ((0, -22),)}


def samples(record):
    return {'power': record['power'], 'sanctuary': record['sanctuary'], 'bubble': record['bubble'], **record['families']}


def changed_pixels(diff, box):
    return sum(bool(r or g or b) for r, g, b in diff.crop(box).get_flattened_data())


def verify(directory):
    trace = directory / 'trace.jsonl'
    records = [json.loads(line) for line in trace.read_text(encoding='utf-8').splitlines()]
    assert tuple(record['Name'] for record in records) == STEPS
    launch = json.loads((directory / 'launch.json').read_text(encoding='utf-8'))
    pid = launch['child']
    assert launch['exit'] == 0 and launch['process_exited'] and launch['wm_close'] and launch['mutex_released']
    assert all(record['pid'] == pid for record in records)
    assert (directory / 'trace.jsonl.complete').read_text(encoding='utf-8') == str(pid)
    assert records[7]['tick'] - records[6]['tick'] >= 24

    with Image.open(directory / 'undamaged.png') as image:
        baseline = image.convert('RGB')
    for record in records:
        name = record['Name']
        with Image.open(directory / f'{name}.png') as image:
            frame = image.convert('RGB')
        assert frame.size == (1000, 720) and frame.getbbox(), name
        diff = ImageChops.difference(frame, baseline)
        for actor, offsets in ANCHORS.items():
            sample = record[actor]
            x, y = sample['point']
            for dx, dy in offsets:
                cx, cy = x + dx, y + dy
                area = diff.crop((cx - 12, cy - 15, cx + 12, cy + 12))
                pixels = sum(bool(r or g or b) for r, g, b in area.get_flattened_data())
                assert (pixels >= 10 if sample['count'] else pixels == 0), (name, actor, dx, dy, pixels)

        for actor, sample in samples(record).items():
            assert sample['body'] > 0 and sample['count'] == len(sample['fires']), (name, actor)
            for fire in sample['fires']:
                point = [x + dx for x, dx in zip(sample['origin'], fire['anchor'], strict=True)]
                assert fire['point'] == point, (name, actor, fire)
                x, y = (v + offset for v, offset in zip(point, fire['offset'], strict=True))
                w, h = fire['size']
                assert changed_pixels(diff, (x, y, x + w, y + h)) >= 10, (name, actor, fire)

        assert all(record[excluded]['count'] == 0 for excluded in ('worker', 'site', 'trap')), name
    return records


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('capture', type=Path)
    verify(parser.parse_args().capture)
    print('OPW41_BUILDING_DAMAGE_FOCUSED PASS')
