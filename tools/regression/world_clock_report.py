"""Audit the first exit, attack and re-entry without using aligned wall time as simulation time."""
import datetime
import json
import re
from pathlib import Path


def read_clock(out, role):
    def lines(ext):
        path = out / (role + "." + ext)
        return path.read_text(errors="replace").splitlines() if path.exists() else []
    clock = [r.split() for r in lines("clock")]
    if not clock:
        return {}
    frequency = int(clock[0][1])
    exits = [i for i, row in enumerate(clock) if row[1] == "CombatEnded"]
    entries = [i for i, row in enumerate(clock) if row[1] == "CombatStarted"]
    if not exits or not entries:
        return {"exits": len(exits), "entries": len(entries)}
    start = clock[exits[0]]
    rows = clock[exits[0]:]
    def event(row):
        return dict(ms=(int(row[3])-int(start[3])) / 10000,
                    wall=round((int(row[0])-int(start[0]))*1000/frequency, 3),
                    frame=int(row[2])-int(start[2]), prone=row[13], getting_up=row[14])
    def first(predicate):
        return next((event(r) for r in rows if predicate(r)), None)
    log = lines("log")
    def stamp(phrase):
        return next((line[:23] for line in log if phrase in line), None)
    choices = []
    for line in log:
        if "Combat started" in line:
            choices.append(dict(rolls=[], first=None))
        if choices and choices[-1]["first"] is None:
            if "Random initiative has been rolled." in line:
                choices[-1]["rolls"].append(line.split("UnitId=")[1].split(",")[0])
            if "Next unit chosen. UnitId=" in line:
                choices[-1]["first"] = line.split("UnitId=")[1].strip()
    trace = lines("timeline")
    buffs = lines("prebuff")
    exits_at = [r.split() for r in lines("combat") if r.startswith("buff-exit ")]
    tail = None
    if buffs and exits_at and buffs[-1].startswith("after "):
        end = buffs[-1].split()
        tail = dict(elapsed_ms=(int(end[2])-int(exits_at[-1][3]))/10000,
                    lost_ms=(int(exits_at[-1][-1])-int(end[4]))/10000,
                    deadline_shift_ms=(int(end[3])-int(exits_at[-1][4]))/10000)
    rounds = []
    for line in trace:
        if " round-request " in line and " left=" in line:
            rounds.append(int(line.split(" left=")[1].split()[0])/10000)
    moves = []
    for row in trace:
        if " CombatStarted " in row and moves:
            break
        if " position " in row and "paired:mage xyz=" in row and int(row.split()[1]) >= int(start[3]):
            moves.append(((int(row.split()[1])-int(start[3])) / 10000, row.split("xyz=")[1].split()[0]))
    labels = ("CombatStarted", "CombatEnded", "ReplayExitRound", "RunUnitAttackCommand", "OnUnitAttackCommandStarted")
    return dict(choices=choices, tail=tail, remaining_at_round_ms=rounds,
                exits=len(exits), entries=len(entries), exit_wall=stamp("Combat ended"),
                release=stamp("Released exit commands."), hold=stamp("Holding exit command."),
                reentry=first(lambda r: r[1]=="CombatStarted"),
                issue=first(lambda r: r[1]=="OnUnitAttackCommandStarted"),
                up=first(lambda r: r[14]=="True"), ready=first(lambda r: r[13:15]==["False","False"]),
                steps=[(r[1],event(r)) for r in clock if r[1] in labels],
                first_move=moves[0][0] if moves else None, positions=moves)


def report(out):
    peers = {role: read_clock(out, role) for role in ("Host","Client")}
    result = dict(peers=peers)
    a,b = (peers[r].pop("positions", []) for r in ("Host","Client"))
    if a and b:
        result["counts"] = [len(a),len(b)]
        result["same_path"] = [x[1] for x in a] == [x[1] for x in b]
        result["deltas_ms"] = sorted(set(round(x[0]-y[0], 3) for x,y in zip(a,b)))
    if all(p.get("exit_wall") for p in peers.values()):
        def date(r):
            return datetime.datetime.fromisoformat(peers[r]["exit_wall"])
        result["client_exit_lag_ms"] = round((date("Client")-date("Host")).total_seconds()*1000, 3)
    (out / "world-clock.json").write_text(json.dumps(result, indent=2))
    return result


def verify_transition(data, timeline):
    """Seed 17, two moving encounters. This never replaces the full comparison."""
    peers = list(data["peers"].values())
    if len(peers) != 2 or any(p.get("entries") != 2 or p.get("exits") != 2 for p in peers):
        raise ValueError("Incomplete combat boundaries")
    if not data.get("same_path") or data.get("deltas_ms") != [0]:
        raise ValueError("Movement or elapsed time differs")
    for peer in peers:
        if (not peer["issue"] or peer["issue"]["prone"] != "False" or
                peer["issue"]["ms"] != 2921 or peer["first_move"] != 3482 or
                not peer["reentry"] or peer["reentry"]["ms"] != 10082):
            raise ValueError("Unexpected command timing")
    for role in ("Host", "Client"):
        events = timeline[role]["lifetime"]
        remaining = [e["remaining"] for e in events if e["phase"] == "CombatStarted"]
        if not remaining or remaining[-1] != 79180000:
            raise ValueError(role + " Sirocco deadline differs at re-entry")


def verify_initiative(data):
    peers = data["peers"]
    a, b = [peers[role]["choices"] for role in ("Host", "Client")]
    if a != b or [len(c["rolls"]) for c in a] != [3, 2] or not (a[-1]["first"] or "").endswith(":c"):
        raise ValueError("First selection did not follow the same initiative rolls")


def verify_early_round(out, data):
    expected = [30000, 24000, 18000, 12142, 6085]
    for role in ("Host", "Client"):
        if data["peers"][role]["remaining_at_round_ms"] != expected:
            raise ValueError("Unexpected Sirocco service time")
        rows = (out / (role + ".timeline")).read_text().splitlines()
        damage = [r for r in rows if " damage amount=21 " in r and "paired:c xyz=" in r]
        if len(damage) != 1:
            raise ValueError("Missing or duplicated round damage")
    stages = [r.split()[1] for r in (out / "Client.clock").read_text().splitlines()]
    if [s for s in stages if s in ("admitted", "confirmed", "invalid-confirmation")] != ["admitted", "confirmed"]:
        raise ValueError("Early dispatch did not match the regular turn batch")


def verify_overdue(out):
    # Verify the native service before correction can hide a missed callback.
    for role in ("Host", "Client"):
        lines = (out / (role + ".timeline")).read_text().splitlines()
        marker = "24cf3deb078d3df4d92ba24b176bda97/"
        attach = [s for s in lines if " OnAttach " + marker in s and "paired:c xyz=" in s]
        if len(attach) != 1:
            raise ValueError(role + " unexpected C buff applications")
        uid = attach[0].split(marker)[1].split()[0]
        service = [s for s in lines if " service buff=" + uid + " " in s]
        removal = [s for s in lines if " OnRemove " + marker + uid + " " in s]
        if len(service) != 1 or len(removal) != 1:
            raise ValueError(role + " unexpected service or removal count")
        now, due = map(int, re.search(r"now=(\d+) due=(\d+)", service[0]).groups())
        if now - due != 60000000:
            raise ValueError(role + " lost six-second overdue deadline")
        if not lines.index(attach[0]) < lines.index(service[0]) < lines.index(removal[0]):
            raise ValueError(role + " unexpected lifecycle order")


if __name__ == "__main__":
    import sys
    for folder in sys.argv[1:]:
        data = report(Path(folder))
        peers = data.pop("peers")
        print(folder, data)
        for role, p in peers.items():
            print(role, {k:p.get(k) for k in ("issue","first_move","reentry")})
