import unittest

if __package__:
    from .compare_transition import differences
else:
    from compare_transition import differences


class TransitionTest(unittest.TestCase):
    def test_independent_failures(self):
        peer = dict(entries=2, exits=2, choices=[dict(rolls=["a"],first="a")]*2,
                    issue=dict(ms=1),first_move=2,reentry=dict(ms=3),remaining_at_round_ms=[6000])
        b = dict(peer)
        report = dict(peers=dict(Host=peer, Client=b),same_path=True,deltas_ms=[0])
        self.assertEqual(differences(report),[])
        b.update(choices=[],remaining_at_round_ms=[1833])
        report["deltas_ms"] = [528]
        self.assertEqual(len(differences(report)),3)
        self.assertGreater(len(differences(dict(peers=dict(Host={},Client={})))),3)
