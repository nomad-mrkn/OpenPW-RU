"""Stdlib unit tests for the W1-02 movement metric analyzer (run with python -m unittest)."""

import unittest

from run import compute_metrics, series_from_stock


class MetricsTests(unittest.TestCase):
    def test_spread_and_spacing_from_positions(self):
        # Two units: unit A last moves at t=10, unit B at t=13 -> spread 3 original ticks.
        rows_a = [{"t_rel": t, "x": 0.0 if t < 10 else 64.0, "y": 0.0, "idle": t >= 11} for t in range(0, 60)]
        rows_b = [{"t_rel": t, "x": 32.0 if t < 13 else 96.0, "y": 0.0, "idle": t >= 14} for t in range(0, 60)]
        by_unit = {101: rows_a, 102: rows_b}
        m = compute_metrics(by_unit, [101, 102], order_t_rel=0, max_orig=59, stationary=30)
        self.assertEqual(m["per_unit"]["101"]["last_disp_rel_orig"], 10)
        self.assertEqual(m["per_unit"]["102"]["last_disp_rel_orig"], 13)
        self.assertEqual(m["spread_last_disp_orig"], 3)
        self.assertAlmostEqual(m["spread_last_disp_s_stockscale"], 3 * 0.071, places=6)
        self.assertTrue(m["per_unit"]["101"]["arrival_tail_ok"])
        # End positions (64,0) and (96,0) -> pair spacing 1 cell.
        self.assertAlmostEqual(m["settled_mean_pair_spacing_cells"], 1.0, places=6)

    def test_stationary_tail_required(self):
        # Unit moves on every sampled tick through end of window -> arrival tail not satisfied.
        rows = [{"t_rel": t, "x": float(10 * t), "y": 0.0, "idle": False} for t in range(0, 40)]
        m = compute_metrics({1: rows}, [1], order_t_rel=0, max_orig=39, stationary=30)
        self.assertFalse(m["per_unit"]["1"]["arrival_tail_ok"])
        self.assertEqual(m["n_arrived_tail_ok"], 0)

    def test_stock_series_mapping(self):
        # state_offsets: a[3] is state, a[9], a[10] are position x/y pixels.
        attempt = {
            "samples": [
                (100, [[4624, 0, 0, 21, 0, 0, 0, 1, 3, 1500, 2600, 0, 0]]),
                (101, [[4624, 0, 0, 21, 1, 0, 0, 1, 3, 1505, 2600, 0, 0]]),
            ]
        }
        s = series_from_stock(attempt, [4624], time_origin_stock=100)
        self.assertEqual(len(s[4624]), 2)
        self.assertEqual(s[4624][0]["t_rel"], 0)
        self.assertFalse(s[4624][0]["idle"])
        self.assertEqual((s[4624][1]["x"], s[4624][1]["y"]), (1505.0, 2600.0))


if __name__ == "__main__":
    unittest.main()
