"""Compare two Null save runs of the paused One VS One regression fixture."""
from pathlib import Path
import sys


def timeline(path, second_load):
    lines = Path(path).read_text(encoding='utf-8').splitlines()
    controls = ['RESUME 1056 380'] if second_load else [
        'RESUME 825 297', 'SAVE 1050 373', 'HOLD 1051 374', 'RESUME 1056 380']
    if [x for x in lines if x.startswith(('RESUME ', 'SAVE ', 'HOLD '))] != controls:
        raise ValueError('Missing or mistimed pause control')
    if lines[-2:] != ['LIMIT 6000 2029', 'EXIT Success']:
        raise ValueError('Incomplete continuation')
    data = []
    for line in lines:
        if not line.startswith('OBS '):
            continue
        fields = line.split()
        if len(fields) != 12 or int(fields[2]) != len(data):
            raise ValueError('Missing or malformed observation')
        # The loading flag intentionally differs during reconstruction.
        data.append(fields[1:4] + fields[5:])
    if len(data) != 6085 or data[-1][:4] != ['6000', '6084', '2029', 'False']:
        raise ValueError('Incomplete simulation')
    return data


def compare(held, reloaded):
    for x, y in zip(timeline(held, False), timeline(reloaded, True), strict=True):
        if x != y:
            raise ValueError(f'Diverged at world {x[0]}, local {x[1]}, net {x[2]}')
    print('Matched 6085 samples through W6000')


if __name__ == '__main__':
    compare(*sys.argv[1:])
