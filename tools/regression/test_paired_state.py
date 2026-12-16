"""Negative controls for the connected scenario's evidence checks."""
import unittest

from paired_state import compare, validate, check_control


class PairedStateTests(unittest.TestCase):
    def test_local_identity_and_clock(self):
        self.assertIsNone(compare("pid 2\nsession 4 -1\nclock 1", "pid 3\nsession 4 1\nclock 2"))
        self.assertEqual("session", compare("session 4 -1", "session 3 1")["kind"])

    def test_hierarchy(self):
        for change, expected in [
                ("unit b 8 key=1", "entity"), ("unit a 4 key=1", "hit-points"),
                ("unit a 8 key=2", "buffs"), ("", "execution-count")]:
            with self.subTest(change=change):
                first = compare("unit a 8 key=1\nrng 2", change + ("\n" if change else "") + "rng 12")
                self.assertEqual(expected, first["kind"])
                self.assertEqual(1, first["host_line"])

    def test_fault_does_not_excuse_later_divergence(self):
        check_control("timer 2\nrng 8\n", "fallback 2\ntimer 2\nrng 8\n", "timer", False)
        with self.assertRaises(ValueError):
            check_control("timer 2\nrng 8\n", "fallback 2\ntimer 2\nrng 1\n", "timer", False)
        with self.assertRaises(ValueError):
            check_control("rng 2\ndone\n", "rng 12\nextra\ndone\n", "scope", False)

    def test_missing_stream(self):
        with self.assertRaises(ValueError):
            validate("", "", True)

    def test_out_of_order_timer(self):
        text = ("assembly abc\npid 5\nclock 0\nsession 1 -1\nstage Playing\n"
                "area 4294967297 8\ntimer 1\ntimer 2\ntimer 3\n")
        log = "\n".join("Delay sent 8 fixture " + str(i) for i in [1, 3, 2])
        with self.assertRaisesRegex(ValueError, "Delay sent order"):
            validate(text, log, True)
