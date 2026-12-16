import unittest
from unittest.mock import Mock

if __package__:
    from .native_pair import submit_turn
else:
    from native_pair import submit_turn


class SubmissionTests(unittest.TestCase):
    def test_recheck_only_explicit_unsent_live_request(self):
        player = Mock(role="Host")
        for reason in ("turn unavailable", "stale turn"):
            player.send.return_value="ok=0\treason="+reason
            self.assertFalse(submit_turn(player,["end"],"x",False))
            with self.assertRaises(RuntimeError):
                submit_turn(player,["end"],"x",True)
        player.send.return_value="ok=0\treason=unknown"
        with self.assertRaises(RuntimeError):
            submit_turn(player,["end"],"x",False)
        player.send.return_value="ok=1\tsubmitted=end"
        self.assertTrue(submit_turn(player,["end"],"x",False))
        self.assertEqual(player.send.call_count,6)
        player.send.assert_called_with("end","token=x")
