import unittest

import w6000


class PairReportTests(unittest.TestCase):
    def test_equal_losses_match_hashes_but_fail_survival(self):
        loss = "Random seed: 45\ncampaign: lost at tick 50\nFinal state: world tick 100, sync hash -42.\n"
        self.assertEqual(w6000.hash_report(loss, loss), "hashes=MATCH en=-42 ru=-42")
        with self.assertRaises(ValueError):
            w6000.check(loss, 1, "elf-10", "en", "local")

    def test_only_distinct_valid_hashes_mismatch(self):
        log = "Final state: world tick 6000, sync hash 5.\n"
        self.assertEqual(w6000.hash_report(log, log.replace("hash 5", "hash 6")), "hashes=MISMATCH en=5 ru=6")
        for incomplete in ("", log + log, "campaign: lost"):
            self.assertEqual(w6000.hash_report(log, incomplete), "hashes=UNKNOWN")

    def test_equal_hashes_do_not_excuse_a_wrong_tick(self):
        log = "Final state: world tick 6000, sync hash 7.\n"
        short = log.replace("6000", "5999")
        self.assertEqual(w6000.hash_report(log, short), "hashes=MATCH en=7 ru=7")
        with self.assertRaises(ValueError):
            w6000.check(short, 2, "elf-01", "ru", "idle")


if __name__ == "__main__":
    unittest.main()
