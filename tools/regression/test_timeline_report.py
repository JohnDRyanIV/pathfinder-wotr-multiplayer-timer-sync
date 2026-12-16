import unittest
from copy import deepcopy

if __package__:
    from .timeline_report import verify
    from .world_clock_report import verify_transition, verify_initiative
else:
    from timeline_report import verify
    from world_clock_report import verify_transition, verify_initiative


class TimelineChecks(unittest.TestCase):
    def test_initiative_must_precede_choice(self):
        choices = [dict(rolls=["mage", "a", "b"], first="paired:mage"),
                   dict(rolls=["mage", "c"], first="paired:c")]
        data = dict(peers={p: dict(choices=deepcopy(choices)) for p in ("Host", "Client")})
        verify_initiative(data)
        data["peers"]["Client"]["choices"][-1]["rolls"] = []
        with self.assertRaises(ValueError):
            verify_initiative(data)

    def test_matched_path_can_still_be_early(self):
        peer = dict(entries=2, exits=2, issue=dict(ms=2921, prone="False"),
                    first_move=3482, reentry=dict(ms=10082))
        data = dict(peers=dict(Host=peer, Client=deepcopy(peer)), same_path=True, deltas_ms=[0])
        trace = {role: dict(lifetime=[dict(phase="CombatStarted", remaining=79180000)])
                 for role in data["peers"]}
        verify_transition(data, trace)
        for delta in ([528], [0, 33], []):
            with self.assertRaises(ValueError):
                verify_transition(dict(data, deltas_ms=delta), trace)
        trace["Client"]["lifetime"][0]["remaining"] += 5280000
        with self.assertRaises(ValueError):
            verify_transition(data, trace)

    def test_false_success_after_correction(self):
        peer = dict(entries=[26], lethal=[139], death=[143], exits=[150],
                    save=[510], damage=[512], knockdown=[516],
                    started=[80, 322], ended=[310, 592], held=[302], released=[312],
                    attack=[313], settled=[234, 408], timeout=[])
        pair = dict(Host=peer, Client=deepcopy(peer))
        verify(pair, True, 400, True)
        for field, wrong in (("attack", [307]), ("entries", [26, 147]), ("exits", []),
                             ("knockdown", []), ("save", [515]), ("timeout", [236]),
                             ("held", []), ("started", [80]), ("released", [308, 312])):
            with self.subTest(field=field):
                broken = deepcopy(pair)
                broken["Client"][field] = wrong
                with self.assertRaises(ValueError):
                    verify(broken, True, 400, True)
