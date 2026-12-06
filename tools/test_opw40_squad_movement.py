import struct

import pytest
from opw40_squad_movement import measure, replay_orders


def test_measure_counts_settling_after_order_completion():
    origin = [[0, 0], [0, 32], [0, 64]]
    points = {
        0: origin,
        1: [[32, 0], [32, 32], [0, 64]],
        2: [[32, 0], [64, 32], [32, 64]],
        3: [[64, 0], [64, 32], [32, 64]],
    }
    points.update({tick: points[3] for tick in range(4, 34)})
    result = measure(points, 1, [2, 2, 2], 0.5, 32, 1)

    assert result["order_completion_spread_seconds"] == 0
    assert result["arrival_spread_seconds"] == 0.5
    assert result["units"]["Unit35"]["travel_cells_per_second"] == pytest.approx(4 / 3)
    assert result["units"]["Unit35"]["moving_ticks_cells_per_second"] == 2
    assert result["units"]["Unit35"]["last_displacement_tick"] == 3
    assert result["snapshots"]["start"]["spacing_cells"]["pairs"] == [1, 2, 1]
    assert result["snapshots"]["settled"]["xy_cells"] == [[3, 1], [3, 2], [2, 3]]

    points.pop(33)
    with pytest.raises(AssertionError, match="stationary tail"):
        measure(points, 1, [2, 2, 2], 0.5, 32, 1)


def test_replay_requires_the_same_three_subjects_and_destination():
    group = (331, 332, 330)
    cell = 76 << 20 | 83 << 8
    header = b"\xff\x0bCreateGroup\x82\0" + struct.pack("<5I", 4, 3, *group)
    moves = b"".join(b"\xff\x04Move\xc1\0" + struct.pack("<IBIB", actor, 2, cell, 0) for actor in group)
    data = bytes(5269) + struct.pack("<iii", 0, 4 + len(header + moves), 21) + header + moves

    assert replay_orders(data) == (21, {331: (76, 83), 332: (76, 83), 330: (76, 83)})

    wrong_destination = data[:-5] + struct.pack("<IB", cell + (1 << 8), 0)
    with pytest.raises(AssertionError):
        replay_orders(wrong_destination)
