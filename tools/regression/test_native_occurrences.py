import unittest

if __package__:
    from .native_occurrences import capture,compare
else:
    from native_occurrences import capture,compare


class OccurrenceTest(unittest.TestCase):
    def test_local_identity_does_not_mask_distinct_mechanical_state(self):
        lines = ["Turn start is allowed. UnitId=u, TurnSeed=7",
                 "Ability lifecycle. Stage=OnAction Actor=u Ability=f Target=v Command=4 Cast=5 Started=True Frame=1",
                 "Damage lifecycle. Stage=before Actor=u Target=v Ability=f Fact=null Area=null Attack=2 Cast=5 Rule=6 HP=1 Temp=2 Damage=9 Life=Conscious Frame=1"]
        other = [s.replace("Cast=5", "Cast=50").replace("Rule=6", "Rule=9").replace("Temp=2", "Temp=0") for s in lines]
        result = compare(capture(lines), capture(other))
        self.assertTrue(result["ability_stage"]["same_sequence"])
        self.assertEqual(result["damage_stage"]["count"], [1, 1])
        self.assertTrue(result["damage_stage"]["same_sequence"])
        self.assertFalse(result["damage_state"]["same_sequence"])
        self.assertFalse(compare(capture(lines), capture(other + other[-1:]))["damage_stage"]["same_sequence"])
        self.assertFalse(compare(capture(lines), capture(other[1:]))["ability_stage"]["same_sequence"])

    def test_separate_approval_action_roll_and_lifetime(self):
        common=["Clemency spider Stage=spawn Unit=u Id=x",
                "AoO command action entered Attacker=a Target=u"]
        other=common+[common[-1],"Identifier=AttackRoll:Hit:a:RuleAttackRoll:0:@:Melee:u:False"]
        rows=compare(capture(common),capture(other))
        self.assertTrue(rows["spawn"]["same_sequence"])
        self.assertEqual(rows["action"]["count"],[1,2])
        self.assertEqual(rows["hit_roll"]["client_excess"],{"a/u":1})
        self.assertFalse(compare(capture(common),capture([common[0]+" Id=y"]))["spawn"]["same_sequence"])
        dead = "Clemency spider Stage=death Unit=x"
        self.assertEqual(capture([dead,dead])["death"],[(1,"x")])
        with self.assertRaises(ValueError):
            capture(["Clemency spider Stage=spawn Unit=u"])

    def test_same_ids_different_damage_context(self):
        spawn = "Clemency spider Stage=spawn Unit=u Id=x"
        before = "Clemency recipient Stage=before Unit=v Source=s Attack=2 HP=12"
        after = before.replace("before", "after")
        a = capture([before, spawn, after, spawn])
        b = capture([before.replace("Source=s", "Source=t"), spawn, after, spawn])
        rows = compare(a, b)
        self.assertTrue(rows["spawn"]["same_sequence"])
        self.assertFalse(rows["spawn_context"]["same_sequence"])
        self.assertEqual(a["spawn_context"], [(2, "u/x/v/s/2"), (4, "u/x/unbracketed")])

    def test_rejection_must_follow_local_end_in_same_turn(self):
        start = "Turn start is allowed. UnitId=a, TurnSeed=-4"
        end = "Sending NotifyCombatLocalTurnEnded. PlayerId=1, UnitId=a"
        reject = "Rejected stale, invalid or duplicate attack decision. Unit=a Command=1 Index=2"
        events = capture([start, reject, end, reject, start, reject])
        self.assertEqual(events["late_rejection"], [(4, "a/-4/1/2")])

    def test_reentry_opportunity_precedes_next_turn(self):
        prefix = ["Turn start is allowed. UnitId=x, TurnSeed=-4",
                  "Sending NotifyCombatLocalTurnEnded. UnitId=x",
                  "MultiplayerHost: Combat ended",
                  "Rejected stale, invalid or duplicate attack decision. Unit=x Command=1 Index=2",
                  "MultiplayerHost: Combat started"]
        decision = "AoO other accepted Attacker=a Target=b Frame=7 Moving=False TargetMoving=False Remaining=0"
        damage = "Damage lifecycle. Stage=before Actor=a Target=b HP=15"
        client = capture(prefix + [decision, damage])
        host = capture(prefix + [decision.replace("accepted", "rejected").replace(" Moving=False", " Moving=True")])
        self.assertEqual(client["opportunity_decision"], [(6, "outside/-/a/b/other/accepted/False/False/0")])
        self.assertFalse(compare(host, client)["opportunity_decision"]["same_sequence"])
        self.assertTrue(client["damage_state"][0][1].startswith("outside/-/before/a/"))
        self.assertEqual(client["action"], [])
        self.assertEqual(client["late_rejection"], [])

    def test_zone_blueprint_does_not_identify_contact(self):
        line = "Native zone entry. Zone=lava Unit=u Effect=heat HP=13"
        first = capture([line + " Instance=west Frame=7"])
        def matches(suffix):
            return compare(first, capture([line + suffix]))["zone_contact"]["same_sequence"]
        self.assertTrue(matches(" Instance=west Frame=123"))
        self.assertFalse(matches(" Instance=east Frame=7"))
        self.assertEqual(capture([line, line + " Instance=null"])["zone_contact"], [])

    def test_equal_damage_can_miss_ring_threshold(self):
        line = "Clemency recipient Stage=threshold Unit=v Source=s Attack=null HP={} Temp=0 Result=9 Crossing={}"
        rows = compare(capture([line.format(-8, True)]), capture([line.format(-17, False)]))
        self.assertTrue(rows["recipient_damage"]["same_sequence"])
        self.assertEqual(rows["threshold"]["host_excess"], {"v/s/null/9/-8/True": 1})
        self.assertEqual(rows["threshold"]["client_excess"], {"v/s/null/9/-17/False": 1})
