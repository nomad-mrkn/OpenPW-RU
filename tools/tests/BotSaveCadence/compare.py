"""Compare a paused Null continuation with a reload of the same checkpoint."""
from pathlib import Path
import sys

CHECKPOINTS = {
    'campaign': (12, 5, 340, 117),
    'hunt128': (128, 44, 450, 153),
    'hunt132': (132, 45, 450, 153),
    'hunt135': (135, 46, 450, 153),
    'train': (285, 96, 1300, 437),
    'assault': (1311, 438, 1600, 537),
}

HUNT_SAMPLES = ['HUNT 128 False', 'HUNT 136 True', 'HUNT 384 True',
                'HUNT 400 True', 'HUNT 448 True']


def timeline(path, second_load, mode):
    lines = Path(path).read_text(encoding='utf-8').splitlines()
    controls = ['RESUME 1056 380'] if second_load else [
        'RESUME 825 297', 'SAVE 1050 373', 'HOLD 1051 374', 'RESUME 1056 380']
    final = ['6000', '6084', '2029', 'False']
    ending = ['LIMIT 6000 2029', 'EXIT Success']
    if mode in CHECKPOINTS:
        checkpoint, net, end, end_net = CHECKPOINTS[mode]
        resume, resume_net = checkpoint + 6, net + 3
        if mode == 'hunt128':
            # W128 falls between network frames. Frame 44 covers playback through W129.
            checkpoint_end = 129
            resume, resume_net = (135, 47) if second_load else (132, 46)
        else:
            checkpoint_end = checkpoint
        controls = [f'SAVE {checkpoint} {net}', f'RESUME {resume} {resume_net}']
        if second_load:
            controls = controls[1:]
        final = [str(end), str(end + 6), str(end_net), 'False']
        ending = ['EXIT Success']
        if sum(x.startswith('INPUT ') for x in lines) != int(second_load):
            raise ValueError('Expected a fresh run and a reload')
        if mode.startswith('hunt') and [x for x in lines if x.startswith('HUNT ')] != HUNT_SAMPLES:
            raise ValueError(f'Unexpected FlightHunter dragon hunting state in {path}')
    elif mode != 'hold':
        raise ValueError('Unknown test mode')
    if [x for x in lines if x.startswith(('RESUME ', 'SAVE ', 'HOLD '))] != controls:
        raise ValueError('Missing or mistimed pause control')
    if lines[-len(ending):] != ending:
        raise ValueError('Incomplete continuation')
    data = []
    for line in lines:
        if not line.startswith('OBS '):
            continue
        fields = line.split()
        if len(fields) != 12 or int(fields[2]) != len(data):
            raise ValueError('Missing or malformed observation')
        if mode in CHECKPOINTS:
            if fields[4] != str(second_load and len(data) <= checkpoint_end):
                raise ValueError('Unexpected save reconstruction interval')
            if mode == 'hunt128':
                local = len(data)
                expected_tick = local - min(max(local - resume, 0), 6)
                if (int(fields[1]) != expected_tick or int(fields[3]) != (local + 2) // 3 + 1
                        or fields[5] != str(resume < local <= resume + 6)):
                    raise ValueError(f'Unexpected pause cadence at local {local}')
                if fields[5] == 'True' and fields[6:] != data[-1][4:]:
                    raise ValueError(f'State changed while paused at local {local}')
        # The loading flag intentionally differs during reconstruction.
        data.append(fields[1:4] + fields[5:])
    if len(data) != int(final[1]) + 1 or data[-1][:4] != final:
        raise ValueError('Incomplete simulation')
    return data


def compare(held, reloaded, mode='hold'):
    control = timeline(held, False, mode)
    replay = timeline(reloaded, True, mode)
    if mode == 'hunt128':
        # The two six-frame pauses occur at different world ticks.
        control = [row for row in control if row[3] == 'False']
        replay = [row for row in replay if row[3] == 'False']
    for x, y in zip(control, replay, strict=True):
        if x != y and (mode != 'hunt128' or x[0] != y[0] or x[4:] != y[4:]):
            raise ValueError(f'Diverged at world {x[0]}, local {x[1]}, net {x[2]}')
    print(f'Matched {len(control)} samples through W{control[-1][0]}')


if __name__ == '__main__':
    compare(*sys.argv[1:])
