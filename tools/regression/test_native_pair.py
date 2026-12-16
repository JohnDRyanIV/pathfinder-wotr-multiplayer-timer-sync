import unittest

if __package__:
    from .native_pair import check_spider_lifecycle, check_recipient
else:
    from native_pair import check_spider_lifecycle, check_recipient


class SpiderLifecycle(unittest.TestCase):
    rows = [
        "Clemency spider Stage=spawn Unit=s Initiator=c Buff=lifetime Id=a Left=00:00:18",
        "Clemency spider Stage=remove Unit=s Buff=lifetime Id=a Left=00:00:00",
        "Clemency spider Stage=deactivate Unit=s Buff=lifetime Id=a Left=00:00:00",
        "Clemency spider Stage=dispose Unit=s",
    ]

    def test_threshold_requires_native_result_and_marker_refresh(self):
        hit = dict(caster="c", stand="s", marker="m")
        spawned = dict(marker="new")
        def row(stage, hp, temp=0, result="null", crossing="null", stand="null", marker="null"):
            return (f"Clemency recipient Stage={stage} Unit=2CE969 Source=388F1 Caster=c Diehard=True "
                    f"Effect=e LastStandEffect=null Exclusion=null HP={hp} Temp={temp} Result={result} "
                    f"Crossing={crossing} LastStand={stand} OnSpawn={marker}")
        rows = [row("before", 207, 14), row("threshold", 1, result=220, crossing="False"), row("after", 1),
                row("before", 1), row("threshold", 0, result=1, crossing="True"),
                row("after", 0, stand="s", marker="m"), row("laststand-deactivate", 0, marker="new")]
        self.assertEqual(check_recipient(rows, hit, spawned), "e")
        for i, old, new in [(0, "Temp=14", "Temp=0"), (2, "Effect=e", "Effect=b"), (4, "Crossing=True", "Crossing=False"),
                            (5, "OnSpawn=m", "OnSpawn=null"), (6, "OnSpawn=new", "OnSpawn=m")]:
            with self.subTest(stage=i), self.assertRaises(RuntimeError):
                check_recipient([*rows[:i], rows[i].replace(old, new), *rows[i+1:]], hit, spawned)

    def test_distinguishes_membership_expiry_and_disposal(self):
        rows = self.rows
        check_spider_lifecycle([rows[0].replace("Unit=s", "Unit=other"), *rows], "c", "s", "a")
        for unexpected in (rows[:-1], rows[1:], [rows[0], *rows],
                           [rows[0], rows[2], rows[1], rows[3]],
                           [rows[0], rows[1].replace("Id=a", "Id=b"), *rows[2:]],
                           [rows[0], rows[1].replace("00:00:00", "00:00:05"), *rows[2:]]):
            with self.subTest(unexpected=unexpected), self.assertRaises(RuntimeError):
                check_spider_lifecycle(unexpected, "c", "s", "a")
