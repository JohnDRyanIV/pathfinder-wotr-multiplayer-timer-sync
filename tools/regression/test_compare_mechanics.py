"""Run with python -B tools/regression/test_compare_mechanics.py."""
import io
from unittest.mock import Mock
import unittest
from contextlib import redirect_stdout
from pathlib import Path

if __package__:
    from .compare_mechanics import compare
else:
    from compare_mechanics import compare


AREA = "Area seed has been set. Instance=-4, Seed=7\n"
START = "Turn start is allowed. UnitId=A, TurnUnitId=A, TurnSeed=-8\n"
END = "Turn start is allowed. UnitId=B, TurnUnitId=B, TurnSeed=9\n"
ROLL = "rolled deterministically. Result=2, Lifetime=CombatTurn, Identifier=save:pit_Session=3,CombatTurnSeed=-8\n"


class PairedLogs(unittest.TestCase):
    def run_pair(self, host, client, expected, match=""):
        paths = [Mock(spec=Path), Mock(spec=Path)]
        for path, text in zip(paths, (host, client)):
            path.stat.return_value.st_size = len(text)
            path.open.return_value = io.StringIO(text)
        result = io.StringIO()
        with redirect_stdout(result):
            status = compare(*paths, match=match)
        self.assertEqual(status, expected, result.getvalue())
        return result.getvalue()

    def test_regill_decision_and_approval_do_not_imply_rule_entry(self):
        rule = "Attack trace Stage=rule Unit=388F1 Index=7 NextRule=7 Target=2CE969\n"
        both = AREA + START + rule.replace("Index=7", "Index=6")
        sent = "Sending NotifyFullAttackDecision. UnitId=388F1, Command=1, Index=7, TargetId=2CE969, Stop=false\n"
        received = sent.replace("Sending", 'Processing').replace("UnitId=", 'Channel="TCP", UnitId=')
        approved = "Full attack decision. Unit=388F1 Command=1 Index=7 Target=2CE969 Stop=false WaitMs=0\n"
        host = both + rule + sent + END
        client = both + received + approved
        output = self.run_pair(host, client + END, 1)
        self.assertIn("rule-entry host=1 client=0 first unmatched host:4", output)
        self.assertIn("client approval:5 command=1", output)
        self.assertNotIn("First observed decision", output)
        self.assertNotIn("client approval:", self.run_pair(host, client + approved + END, 1))
        self.run_pair(host, client + rule + END, 0)
        self.run_pair(host, AREA + START + received + END, 2)

    def test_place_of_execution_second_attack_target(self):
        for kind in ("Ranged", "Melee"):
            def shot(index, target):
                return ROLL.replace("save:pit", f"AttackRoll:Hit:F8C33:RuleAttackRoll:0:@:{kind}:{target}:False:0:0:@:{index}:False:{target}:False:False")
            both = AREA + START + shot(0, "373BCC")
            host = both + shot(1, "373C9E") + END
            client = both + shot(1, "373BCC") + END
            output = self.run_pair(host, client, 1)
            self.assertIn(f"{kind} unit=F8C33 index=1 host:4=373C9E client:4=373BCC", output)
            self.assertIn("counts", output)
            self.assertNotIn("attack-target", self.run_pair(host, client.replace("CombatTurnSeed=-8", "CombatTurnSeed=8"), 1))
            self.assertNotIn("attack-target", self.run_pair(host, both + shot(1, "373BCC") * 2 + END, 1))
            self.run_pair(host, host, 0)

    def test_filter_keeps_alignment_and_distinguishes_absent_evidence(self):
        both = AREA + START + ROLL
        host = both + ROLL.replace("save:pit", "save:Sirocco") + END
        client = both + END
        self.run_pair(host, client, 0, "pit")
        self.run_pair(host, client, 2, "absent")
        output = self.run_pair(host, client, 1, "sirocco")
        self.assertIn("Earliest aligned window", output)
        self.assertIn("first unmatched host:4", output)

    def test_combined_diagnostic_preserves_each_category(self):
        both = AREA + START + ROLL
        summary = "Mechanical differences before correction. First=u/damage host=2 local=0; u/buffs/x host=1; area/cloud host=a\n"
        output = self.run_pair(both + END, both + summary + END, 1)
        for category in ("combat", "buffs", "membership"):
            self.assertIn("First observed " + category, output)

    def test_only_latest_completed_windows(self):
        both = "Main: Loading mod.\n" + AREA + START + ROLL + END
        self.run_pair(AREA + START + ROLL + END + both, both + ROLL, 0)

    def test_host_only_perception(self):
        perception = ROLL.replace("save:pit", "SkillCheckRoll:Hit:SkillPerception:object")
        self.run_pair(AREA + START + perception + ROLL + END, AREA + START + ROLL + END, 0)

    def test_changed_seed_and_extra_roll(self):
        host = AREA + START + ROLL + END
        client = AREA + START + ROLL.replace("-8", "9").replace("=2,", "=12,") + ROLL + END
        output = self.run_pair(host, client, 1)
        self.assertIn("RNG unit=A seed=-8", output)
        self.assertIn("host:3=", output)
        self.assertIn("client:3=", output)
        self.assertIn("first unmatched client:4", output)

    def test_membership_and_diagnostic_warnings(self):
        host = AREA + START + "Host round. Boundary=2, Sequence=3, Effect=cloud, Targets=a,b\n" + END
        client = (AREA + START + 'Client round. Sequence=3, Effect=cloud, Targets="a,c"\n'
                  "Mechanical differences before correction. Phase=turn start, Count=1, First=u/buffs/fire\n"
                  "Mechanical differences before correction. Phase=turn end, Count=1, First=u/damage\n" + END)
        output = self.run_pair(host, client, 1)
        for category in ("membership", "buffs", "combat"):
            self.assertIn("First observed " + category, output)

    def test_death_callbacks_and_dummy_entities(self):
        death = "Clemency spider Stage=death Unit=spider HP=0\n"
        dummy = "Clemency spider Stage=dispose Unit=description-helper-unit-43 HP=0\n"
        self.run_pair(AREA + START + death + death + dummy + END, AREA + START + death + END, 0)
        output = self.run_pair(AREA + START + death + END, AREA + START + death.replace("spider HP", "other HP") + END, 1)
        self.assertIn("First observed lifecycle", output)

    def test_inconclusive_for_unaligned_windows_and_missing_traces(self):
        host = AREA + START + ROLL + END
        for client in ("", host.replace("Instance=-4", "Instance=5"), host.replace(ROLL, ""),
                       host.replace(END, START), host.replace(END, ""), host.replace(AREA, "")):
            self.run_pair(host, client, 2)
        self.run_pair(host.replace(ROLL, ""), host.replace(ROLL, ""), 2)


if __name__ == "__main__":
    unittest.main()
