"""Recompute archived comparisons. No executable, screenshot or sound input."""
import csv
import sys
import unittest
from pathlib import Path


def rows(name):
    with (root / name).open(encoding="utf-8-sig", newline="") as f:
        return list(csv.DictReader(f))


class RecordedEvidence(unittest.TestCase):
    def test_tree(self):
        # DEEP-004. The beam is excluded, and the reference repeats agree.
        data = rows("fix4-20261226/construction/highlights.csv")
        for cut, total in [(230, 1783), (235, 928), (240, 1064)]:
            series = [r for r in data if int(r["cut"]) == cut]
            self.assertEqual(len(series), 38)
            self.assertEqual(len({r["age"] for r in series}), 38)
            for r in series:
                diff = int(r["extra"]) + int(r["missing"])
                self.assertEqual(int(r["ref_xor"]), 0)
                self.assertEqual(diff, int(r["xor"]))
                self.assertGreater(diff, 0)
                if cut == 235:
                    self.assertLess(diff, int(r["best_nonzero_shift"]))
            self.assertEqual(sum(int(r["xor"]) for r in series), total)
            print(f"DEEP-004 RGB min >{cut}: 38/38 different, mean XOR {total/38:.3f}")


    def test_warnings(self):
        lanes = "audit4-full-20261226/lanes/"
        records = rows(lanes + "audio/episodes.csv")
        for tag in ("en-d01", "ru-d01", "v10-en-d01", "v10-ru-d01-b"):
            for measure in ("text", "radar"):
                episodes = [r for r in records if r["tag"] == tag and r["measure"] == measure]
                self.assertEqual([r["episode"] for r in episodes], ["1"])
                self.assertGreaterEqual(int(episodes[0]["throughMs"]), 34650)
        transitions = rows(lanes + "encounters/warning_transitions.csv")
        for side, times in [("paced_A", [2046, 13545]), ("paced_B", [1860])]:
            self.assertEqual([int(r["ms"]) for r in transitions if r["mission"] == "D"
                              and r["side"] == side and r["admitted"] == "True"], times)
        print("DEEP-026: one visible episode per long capture, audible repeats unknown")


if __name__ == "__main__":
    root = Path(sys.argv.pop(1))
    unittest.main()
