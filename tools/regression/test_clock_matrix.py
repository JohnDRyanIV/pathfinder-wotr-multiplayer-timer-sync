import unittest
from unittest.mock import patch

if __package__:
    from . import clock_matrix as matrix
else:
    import clock_matrix as matrix


def trace(duration=1200, start=0):
    result = [f"origin {start} 10000000"]
    for i in range(1, 25):
        commands = {2: "apply,hit", 10: "heal"}.get(i, "")
        events = "0,0" if i == 1 else "1,0" if i < 10 else "1,1"
        area = "" if i == 1 else "A2" if i < 5 else "A2,B5"
        buff = (6 - i) * 500000 if 2 <= i < 6 else -1
        result.append(f"tick {i} {i * 50} {commands} events={events} clock={i * 500000} areas={area} buff={buff}")
    return result + ["cost cpuMs=120 waitMs=200 pacingMs=700 txMs=300", f"summary 24 {duration} 3 3 201"]


class ClockMatrixTests(unittest.TestCase):
    def test_speed_includes_release_and_ignores_process_relative_origins(self):
        metrics = matrix.pair_stats(dict(Host=trace(), Client=trace(1300, 800000000)), 50)
        self.assertEqual(metrics["aligned_clock_gap_ms"], 0)
        self.assertEqual(metrics["speed_pct"], 92.308)
        self.assertFalse(metrics["meets_95_pct"])
        self.assertEqual(metrics["framed_bytes"], 402)
        self.assertEqual(metrics["host"]["cpu_pct_one_core"], 10)
        self.assertEqual(metrics["client"]["costs"]["waitMs"], 200)
        self.assertNotIn("peak_transient_gap_ms", metrics)

    def test_completion_skew_is_distinct_from_game_time(self):
        client = trace()
        client[2] = client[2].replace("tick 2 100 ", "tick 2 140 ")
        metrics = matrix.pair_stats(dict(Host=trace(), Client=client), 50)
        self.assertEqual(metrics["max_relative_completion_skew_ms"], 40)
        self.assertEqual(metrics["client"]["hit_late_ms"], 40)
        self.assertEqual(metrics["aligned_clock_gap_ms"], 0)
        self.assertTrue(metrics["meets_95_pct"])

    def test_disallow_shared_faults(self):
        for i, old, new in ((2, "apply,hit", "hit,apply"), (5, "A2,B5", "B5,A2"),
                            (6, "buff=-1", "buff=0"), (10, "events=1,1", "events=1,2"),
                            (11, "clock=5500000", "clock=5499999")):
            bad = trace()
            bad[i] = bad[i].replace(old, new)
            with self.subTest(i=i), self.assertRaises(ValueError):
                matrix.pair_stats(dict(Host=bad, Client=bad), 50)
        duplicate = trace()
        duplicate.insert(3, duplicate[2])
        with self.assertRaises(ValueError):
            matrix.samples(duplicate, 50)

    def test_pipeline_is_an_independent_toggle(self):
        network = matrix.profile("70/35/250")
        current = matrix.settings("15/60", "on", network, 50)
        candidate = matrix.settings("15/60", "pipeline", network, 50)
        self.assertEqual(candidate, dict(current, pipeline=True))
        self.assertEqual(matrix.command(candidate), matrix.command(current) + ["--pipeline"])
        self.assertEqual((candidate["host_frame"], candidate["client_frame"]), (67, 17))

    def test_recheck_preserves_failures_and_unrun_cases(self):
        data = dict(plan=[dict(options={})] * 3, candidate={},
                    attempts=[dict(index=0, run="A", passed=True, exit=0, metrics={"old": 1}),
                              dict(index=1, passed=False, exit=1)])
        with patch.object(matrix, "measure", return_value=dict(speed_pct=99)) as measure:
            matrix.recheck(data)
        measure.assert_called_once()
        self.assertEqual(data["results"]["0"]["metrics"], dict(speed_pct=99))
        self.assertFalse(data["results"]["1"]["passed"])
        self.assertNotIn("2", data["results"])
