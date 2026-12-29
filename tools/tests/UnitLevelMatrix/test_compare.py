import tempfile
import unittest
from pathlib import Path

from compare_traces import compare_trace


class CompareTraceTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.archive = Path(folder.name) / "archive.csv"
        self.current = Path(folder.name) / "current.csv"
        self.rows = "unit,display_level,delta_hp\nunit-1,3,5\nunit-1,3,7\n"
        self.archive.write_text(self.rows, encoding="utf-8")

    def test_accepts_equivalent_rows_with_bom(self):
        self.current.write_text(self.rows, encoding="utf-8-sig")
        self.assertEqual(compare_trace(self.archive, self.current, 2), 2)

    def test_reports_changed_damage_with_actor_and_level(self):
        self.current.write_text(self.rows.replace(",7", ",8"), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "unit-1 L3.*delta_hp.*7.*8"):
            compare_trace(self.archive, self.current, 2)

    def test_rejects_missing_event(self):
        self.current.write_text(self.rows.split("unit-1,3,7")[0], encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "missing"):
            compare_trace(self.archive, self.current, 2)

    def test_rejects_extra_event(self):
        self.current.write_text(self.rows + "unit-1,3,7\n", encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "extra"):
            compare_trace(self.archive, self.current, 2)

    def test_rejects_shared_truncation(self):
        self.current.write_text(self.rows, encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "expected 3"):
            compare_trace(self.archive, self.current, 3)

    def test_rejects_self_comparison(self):
        with self.assertRaisesRegex(ValueError, "same file"):
            compare_trace(self.archive, self.archive, 2)

    def test_native_trace_has_no_display_level(self):
        self.archive.write_text("unit,hp\npixie,12\n", encoding="utf-8")
        self.current.write_text("unit,hp\npixie,13\n", encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "pixie native.*hp.*12.*13"):
            compare_trace(self.archive, self.current, 1, native=True)
