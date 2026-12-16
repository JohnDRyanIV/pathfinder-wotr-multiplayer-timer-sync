"""Evidence for the seed-17 scripted two-encounter scenario, including failed runs."""
import json
import re
from pathlib import Path


def timeline(out):
    summary = {}
    for role in ("Host", "Client"):
        def lines(ext):
            path = out / (role + "." + ext)
            return path.read_text(errors="replace").splitlines() if path.exists() else []
        raw = lines("timeline")
        log = lines("log")
        def find(rows, *words):
            return [i for i, row in enumerate(rows, 1) if all(word in row for word in words)]
        # Preserve each local sample separately. Matching the ordinal alone
        # does not imply the same elapsed world time or a completed trigger.
        lifetime = []
        for row in raw:
            match = re.search(r" origin=(\d+) duration=(\d+) left=(-?\d+) round=(\S+)", row)
            if match:
                seq, now, phase = row.split()[:3]
                if phase in ("CombatStarted", "CombatEnded", "HandleUnitExit", "round-request", "before-correction"):
                    lifetime.append(dict(line=int(seq), phase=phase, time=int(now), origin=int(match[1]),
                                         duration=int(match[2]), remaining=int(match[3]), round=match[4]))
        summary[role] = dict(lifetime=lifetime,
            entries=find(raw, " HandleUnitEnter ", "paired:b xyz="),
            exits=find(raw, " HandleUnitExit ", "paired:b xyz="),
            death=find(raw, " life-after ", "paired:b xyz=", "life=Dead"),
            lethal=find(raw, " damage ", "paired:b xyz=", " hp=-2 "),
            knockdown=find(raw, " prone-controller ", "paired:c xyz=", "prone=True"),
            save=find(raw, " save ", "paired:c xyz=", "roll=7 passed=False"),
            damage=find(raw, " damage amount=21 ", "paired:c xyz="),
            started=find(log, "Combat started"),
            ended=find(log, "Combat ended"),
            held=find(log, "Holding exit command."),
            released=find(log, "Released exit commands."),
            attack=find(log, "Unit Attack command has been initiated.", "paired:c, ForceFullAttack=True"),
            timeout=find(log, "Round consequence timeout"),
            settled=find(log, "Round consequence settled."),
        )
    (out / "timeline.json").write_text(json.dumps(summary, indent=2))
    return summary


def verify(summary, completion, stall, settle):
    def check(test, message):
        if not test:
            raise ValueError(message)
    client = summary["Client"]
    if completion and stall:
        for field in ("held", "released", "attack"):
            check(len(client[field]) == 1, "Expected one " + field)
        check(len(client["ended"]) == len(client["started"]) == 2, "Did not complete both encounters")
        check(client["held"][0] < client["ended"][0] < client["released"][0] <
              client["attack"][0] < client["started"][1], "Attack crossed native exit")
    if settle:
        check(not client["timeout"] and len(client["settled"]) >= 2, "Missing controller settlement")
        for role, row in summary.items():
            for fields in (("entries", "lethal", "death", "exits"), ("save", "damage", "knockdown")):
                check(all(len(row[k]) == 1 for k in fields), role + " unexpected lifecycle " + str(fields))
                sequence = [row[k][0] for k in fields]
                check(sequence == sorted(sequence), role + " incorrect lifecycle order")


if __name__ == "__main__":
    import sys
    for arg in sys.argv[1:]:
        folder = Path(arg)
        print(folder, timeline(folder))
