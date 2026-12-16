import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

if __package__:
    from .native_trial_report import summon_scans, membership_history, seeded_turns, common_prefix, compare, service, removals, verify_gated, corrections
else:
    from native_trial_report import summon_scans, membership_history, seeded_turns, common_prefix, compare, service, removals, verify_gated, corrections


class NativeTrialReport(unittest.TestCase):
    def test_joint_scan_restores_native_limits_even_for_a_group(self):
        rows = ["4 summon a", "4 summon b", "5 ScriptZoneController 3 1", "5 restored 3",
                "5 AreaEffectsController 4 1", "5 restored 4"]
        self.assertEqual(summon_scans(rows), 1)
        self.assertEqual(summon_scans([]), 0)
        for bad in (rows[:-1], rows[:-2], rows[:-1]+["5 restored 3"], rows+rows[-2:], rows+["6 summon c"]):
            with self.assertRaises(ValueError):
                summon_scans(bad)

    def test_next_combat_does_not_erase_or_extend_first_prefix(self):
        start = "Sending NotifyCombatInitializationRequired. CombatSeed="
        turn = "Sending NotifyCombatTurnStarted. UnitId=u, Round=1, Seed=9"
        _, first = seeded_turns([start+"1", turn])
        _, both = seeded_turns([start+"1", turn, start+"2", turn])
        _, other = seeded_turns([start+"1", turn, start+"3", turn])
        self.assertEqual(common_prefix(first, both), 1)
        self.assertEqual(common_prefix(both, other), 1)
        self.assertEqual(common_prefix(both, both), 2)
        with self.assertRaises(ValueError):
            seeded_turns([turn])

    def test_actor_and_seed_must_both_match_on_every_turn(self):
        first = [("unit",1,11), ("unit",2,12)]
        self.assertEqual(common_prefix(first, first), 2)
        self.assertEqual(common_prefix(first, [first[0], ("unit",2,13)]), 1)
        self.assertEqual(common_prefix(first, [("other",1,11)]), 0)
        self.assertEqual(common_prefix(first, []), 0)

    def test_initial_timer_deadlines_and_shorter_window(self):
        events = [("OnRemove",i,t,"bp") for i,t in (("x",11000),("x",12000),("y",23000))]
        sample = removals({"x":["10000"],"y":["20000"],"z":["30000"]},events,21000)
        self.assertEqual(sample["due"],2)
        self.assertEqual(sample["due_without_removal"],["y"])
        self.assertEqual(sample["repeated"],["x"])
        self.assertEqual(sample["offset_ms"],[.1,.2])

    def test_timing_order_and_duplicate_are_separate(self):
        with TemporaryDirectory() as temp:
            path = Path(temp) / "trace"
            def sample(body):
                path.write_text(body)
                return service(path)
            a = sample("area a 80 40 1000\nOnRemove x 23 b\nOnAttach y 24 c\n")
            b = sample("area a 300 30 900\nOnAttach y 25 c\nOnRemove x 26 b\n")
            result = compare([a,b])
            self.assertEqual(result["max_area_gap_ms"], 100)
            self.assertEqual(result["positive_count_difference"], 1)
            self.assertFalse(result["order_equal"])
            self.assertFalse(result["changes_equal"])
            shifted = compare([sample("service x 1 5\n"),sample("service x 2 5\n")])
            self.assertTrue(shifted["order_equal"])
            self.assertFalse(shifted["relative_timing_equal"])
            self.assertEqual((result["missing"], result["extra"]), (0,0))
            result = compare([a, sample("OnRemove x 20 b\nOnRemove x 21 b\n")])
            self.assertEqual((result["missing"], result["extra"]), (1,1))
            self.assertEqual(result["area_id_difference"], ["a"])

    def test_membership_checks_owner_and_game_time_not_frame_number(self):
        def rows(frame=1, tick=7, caster="a"):
            return [f"members {tick} {frame} ae bp caster 1,2 u",
                    "start-0 u bp 1,2 True aura@a", f"end-0 u bp 1,2 True aura@{caster}"]
        reference = membership_history(rows(), 1)
        self.assertEqual(reference, membership_history(rows(frame=20), 1))
        self.assertNotEqual(reference, membership_history(rows(tick=8), 1))
        self.assertNotEqual(reference, membership_history(rows(caster="b"), 1))
        with self.assertRaises(ValueError):
            membership_history(rows()[:-1], 1)

    def test_gated_rejects_equal_progress_with_service_skew(self):
        row = dict(mode="sustained", rate=[60,15], start_gap_ms=0,gap=0,
                   relative_timing_equal=True,area_id_difference=[],
                   positive_count_difference=0,max_area_gap_ms=0)
        verify_gated([row])
        for key in ("membership_equal", "readiness_equal"):
            with self.assertRaises(ValueError):
                verify_gated([row], {**row, key:False})
        for changes in (dict(start_gap_ms=1),dict(relative_timing_equal=False),
                        dict(max_area_gap_ms=76),dict(positive_count_difference=1),dict(area_steps_equal=False)):
            with self.assertRaises(ValueError):
                verify_gated([{**row,**changes}])
        with self.assertRaises(ValueError):
            verify_gated([])

    def test_opening_and_tail_warnings_survive_without_closed_window(self):
        row = "Mechanical differences before correction. Phase=turn start"
        result = corrections([row,"Main: Loading mod.","Combat started",row,
                              "Turn start is allowed.",row])
        self.assertEqual([(r["line"],r["turns_started"]) for r in result],[(4,0),(6,1)])
