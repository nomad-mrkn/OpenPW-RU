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


if __name__ == "__main__":
    root = Path(sys.argv.pop(1))
    unittest.main()
