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


    def check_effect(self, area, peaks, common):
        lane = "audit4-full-20261226/lanes/effects/"
        clean = [r for r in rows(lane + "samples.csv") if r["area"] == area
                 and r["date"] == "26" and r["clean"] == "True"]
        self.assertEqual({int(r["hit"]) for r in clean}, set(range(1, len(peaks) + 1)))
        for i, expected in enumerate(peaks, 1):
            hit = [r for r in clean if int(r["hit"]) == i]
            self.assertEqual(len({r["t"] for r in hit}), len(hit))
            stock, candidate = [max(hit, key=lambda r: int(r[k])) for k in ("stock", "v10")]
            actual = (len(hit), int(stock["stock"]), int(candidate["v10"]),
                      int(candidate["t"]) - int(stock["t"]))
            self.assertEqual(actual, expected)
        shared = [r for r in rows(lane + "common.csv") if r["area"] == area]
        self.assertEqual((len(shared), sum(int(r["sharedMismatch"]) for r in shared),
                          sum(int(r["repeatXor"]) for r in shared)), common)
        full = [r for r in rows("fix4-20261226/effects/summary.csv")
                if r["area"] == area and r["date"] == "26" and r["soft"] == "0"
                and r["hit"] == "all" and r["window"] == "full"]
        self.assertEqual(len(full), 1)
        profile = full[0]
        for shift in ("delayXor", "advanceXor", "bestNonzeroXor"):
            self.assertLess(float(profile["alignedXor"]), float(profile[shift]))
        print(area, "V10 minus recorded peak areas", [v - s for _, s, v, _ in peaks])

    def test_cloud(self):
        # DEEP-027: (clean samples, stock area, V10 area, peak tick offset).
        self.check_effect("cloud", [(17, 796, 842, -6), (10, 792, 805, 0),
                                    (17, 800, 857, 0), (17, 844, 920, 0)], (45, 630, 107))


    def test_fire(self):
        # DEEP-028: use all three 23-phase windows, including the falling edge.
        self.check_effect("fire", [(23, 947, 1004, -1), (23, 955, 1038, -1),
                                   (23, 1029, 957, -1)], (34, 5788, 6663))


if __name__ == "__main__":
    root = Path(sys.argv.pop(1))
    unittest.main()
