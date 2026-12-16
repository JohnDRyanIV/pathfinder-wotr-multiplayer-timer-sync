"""Count actual logged occurrences separately from attack rolls in one native trial."""
from collections import Counter
import json
from pathlib import Path
import re
import sys

ZONE = re.compile(r"Native zone entry\. Zone=(\S+) Unit=(\S+) Effect=(\S+) HP=(-?\d+) Instance=(\S+)")
SPIDER = re.compile(r"Clemency spider Stage=(spawn|death|remove|deactivate|dispose) Unit=(\S+)")
DECISION = re.compile(r"AoO (trickster|disengage|failed defensive casting|other) (accepted|rejected) Attacker=(\S+) Target=(\S+) (.*)")
ACTION = re.compile(r"AoO command action entered Attacker=(\S+) Target=(\S+)")
ROLL = re.compile(r"Identifier=AttackRoll:Hit:([^:]+):RuleAttackRoll:[^:]+:@:[^:]+:([^:]+):")


THRESHOLD = re.compile(r"Clemency recipient Stage=threshold Unit=(\S+) Source=(\S+) Attack=(\S+) HP=(-?\d+) Temp=\S+ Result=(-?\d+) Crossing=(True|False)")
RECIPIENT = re.compile(r"Clemency recipient Stage=(before|after) Unit=(\S+) Source=(\S+) Attack=(\S+)")
START = re.compile(r"Turn start is allowed[.] UnitId=([^,]+),.*TurnSeed=(-?\d+)")
END = re.compile(r"Sending NotifyCombatLocalTurnEnded[.].*UnitId=([^,\s]+)")
REJECT = re.compile(r"Rejected stale, invalid or duplicate attack decision[.] Unit=(\S+) Command=(\d+) Index=(\d+)")


LIFECYCLE = re.compile(r"(Damage|Ability) lifecycle[.] Stage=(\S+) Actor=(\S+) (.*)")
FIELD = re.compile(r"(\w+)=(\S+)")


def capture(lines):
    data = {k:[] for k in ("ability_stage","damage_stage","damage_state","zone_contact","spawn","spawn_context","recipient_damage","threshold","late_rejection","death","deactivate","dispose","remove","opportunity_decision","action","hit_roll")}
    dead=set()
    active=[]
    turn=ended=None
    for n,line in enumerate(lines,1):
        if "Main: Loading mod." in line:
            dead.clear()
            active.clear()
            turn=ended=None
            for rows in data.values():
                rows.clear()
        if line.rstrip().endswith(("Combat ended", "Combat started")):
            # Re-entry can provoke attacks before either side admits the first turn.
            turn=ended=None
            active.clear()
        elif m:=START.search(line):
            turn=m.groups()
            ended=None
            active.clear()
        elif m:=END.search(line):
            if turn and turn[0]==m[1]:
                ended=turn
        elif m:=REJECT.search(line):
            if ended and ended[0]==m[1]:
                data["late_rejection"].append((n,"/".join((*ended,m[2],m[3]))))
        elif m:=LIFECYCLE.search(line):
            # Frame, Cast, Command and Rule are local. Keep multiplicity, and
            # distinguish a missed callback from a different recipient state.
            fields = dict(FIELD.findall(m[4]))
            parts = [*(turn or ("outside", "-")), m[2], m[3]]
            parts.extend(fields.get(k, "?") for k in ("Ability", "Target"))
            if m[1] == "Ability":
                data["ability_stage"].append((n, "/".join(parts + [fields.get("Started", "?")])))
            else:
                parts.extend(fields.get(k, "?") for k in ("Fact", "Area", "Attack"))
                data["damage_stage"].append((n, "/".join(parts)))
                parts.extend(fields.get(k, "?") for k in ("HP", "Temp", "Damage", "Life"))
                data["damage_state"].append((n, "/".join(parts)))
        elif m:=THRESHOLD.search(line):
            recipient, source, attack, hp, amount, crossing = m.groups()
            key = "/".join((recipient, source, attack, amount))
            data["recipient_damage"].append((n, key))
            data["threshold"].append((n, "/".join((key, hp, crossing))))
        elif m:=RECIPIENT.search(line):
            event=m.groups()[1:]
            if m[1]=="before":
                active.append(event)
            elif active and active[-1]==event:
                active.pop()
            else:
                active.clear()
        elif m:=ZONE.search(line):
            # Legacy rows carry only a blueprint. They cannot establish which
            # instance made contact. Do not substitute local frame numbers.
            if m[5] != "null":
                data["zone_contact"].append((n, "/".join((*(turn or ("outside", "-")), *m.groups()))))
        elif m:=SPIDER.search(line):
            key=m[2]
            if m[1]=="death":
                # Life controller polls repeat while the entity is dead.
                if key in dead:
                    continue
                dead.add(key)
            if m[1]=="spawn":
                values = dict(s.split("=",1) for s in line.split() if "=" in s)
                if not values.get("Id") or values["Id"]=="null":
                    raise ValueError("Unidentified spider lifetime")
                key+="/"+values["Id"]
                # Observed damage bracket only. Unbracketed spawns can be legitimate.
                context="/".join(active[-1]) if active else "unbracketed"
                data["spawn_context"].append((n,key+"/"+context))
            data[m[1]].append((n,key))
        elif m:=DECISION.search(line):
            # Postfix state, including movement at the native decision. Remaining
            # may already reflect spending. Neither acceptance nor spending proves execution.
            fields = dict(FIELD.findall(m[5]))
            parts = [*(turn or ("outside", "-")), m[3], m[4], m[1], m[2]]
            parts.extend(fields.get(k, "?") for k in ("Moving", "TargetMoving", "Remaining"))
            data["opportunity_decision"].append((n, "/".join(parts)))
        elif m:=ACTION.search(line):
            data["action"].append((n,m[1]+"/"+m[2]))
        elif m:=ROLL.search(line):
            data["hit_roll"].append((n,m[1]+"/"+m[2]))
    return data


def compare(host,client):
    output={}
    for kind in host:
        left,right=([key for _,key in rows[kind]] for rows in (host,client))
        a,b=Counter(left),Counter(right)
        output[kind]=dict(count=[len(left),len(right)],same_sequence=left==right,
                          host_excess=dict(a-b),client_excess=dict(b-a))
    return output


def run(folder):
    sides=[]
    for role in ("Host","Client"):
        with (folder/role/"unity.log").open(encoding="utf-8-sig",errors="replace") as log:
            sides.append(capture(log))
    output=compare(*sides)
    (folder/"occurrences.json").write_text(json.dumps(output,indent=2))
    return output


if __name__=="__main__":
    for folder in sys.argv[1:]:
        print(json.dumps(run(Path(folder)),indent=2))
