import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from failure_report import report


class DiagnosisTests(unittest.TestCase):
    def setUp(self):
        folder = TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.out = Path(folder.name)
        for role in ("Host", "Client"):
            (self.out / (role + ".trace")).write_text("unit a 10\ndone\n")
            self.roll(role, 4)

    def roll(self, role, result, end=True):
        log = ("Area seed has been set. Instance=21, Seed=22\n"
               "Turn start is allowed. TurnUnitId=a, TurnSeed=1\n"
               f"rolled deterministically. Result={result}, Lifetime=Area, Identifier=SavingThrowRoll:a\n")
        if end:
            log += "Turn start is allowed. TurnUnitId=b, TurnSeed=2\n"
        (self.out / (role + ".log")).write_text(log)

    def test_matched_windows(self):
        self.assertEqual(report(self.out, {})["status"], "clean")

    def test_first_mismatch_and_persisted_evidence(self):
        self.roll("Client", 5)
        (self.out / "Client.trace").write_text("unit a 9\ndone\n")
        result = report(self.out, {"seed": 44})
        self.assertTrue(result["mechanical"])
        self.assertEqual(result["signature"], "turn:rng:SavingThrowRoll")
        self.assertIn("Client.log:3", result["evidence"][0])
        self.assertIn("checkpoint hit-points", result["evidence"][1])
        self.assertIn("--seed 44", json.loads((self.out / "diagnosis.json").read_text())["command"])

    def test_open_tail_never_compared(self):
        self.roll("Client", 5, end=False)
        self.assertEqual(report(self.out, {})["status"], "incomplete")

    def test_worker_error_excludes_minimization(self):
        self.roll("Client", 5)
        (self.out / "Client.trace").write_text("TimeoutException: no actor\n")
        result = report(self.out, {})
        self.assertFalse(result["mechanical"])
        self.assertEqual(result["status"], "infrastructure")

    def test_missing_files_not_clean(self):
        (self.out / "Client.log").unlink()
        self.assertEqual(report(self.out, {})["status"], "infrastructure")

    def test_unsupported_engine_error_preserved(self):
        path = self.out / "Host-environment.json"
        path.write_text(json.dumps({"logErrors": [{"message": "bad path"}]}))
        result = report(self.out, {"scenario": "sirocco"})
        self.assertIn("bad path", result["errors"][0])
        self.assertIn("sirocco", result["command"])
        self.assertFalse(result["mechanical"])
