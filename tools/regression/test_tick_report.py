import tempfile
import unittest
from pathlib import Path

if __package__:
    from .tick_report import diagnose
else:
    from tick_report import diagnose


class TickReport(unittest.TestCase):
    def test_early_fault_resolves_before_window_end(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            host = "tick 6 50  buff=-1 events=1\ntick 7 60  buff=-1 events=1\ntick 8 70  buff=-1 events=1\n"
            (root / "Host.ticks").write_text(host)
            (root / "Client.ticks").write_text(host.replace("50  buff=-1", "70  buff=0").replace("60 ", "77 "))
            diff = diagnose(root)
            self.assertEqual((diff["first_tick"], diff["next_match"]), (6, 7))
            self.assertEqual(diff["differences"], {"buff": ["-1", "0"]})

    def test_stall_is_not_a_state_difference(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "Host.ticks").write_text("tick 2 99 apply,hit unit=a\n")
            diff = diagnose(root)
            self.assertEqual(diff["unpaired"], [2])
            self.assertIsNone(diff["first_tick"])
