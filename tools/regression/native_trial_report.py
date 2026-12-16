"""Inspect native pair evidence independently of process exit and completion markers."""
from collections import Counter
import json
from pathlib import Path
import sys
import re

ROLES = ("Host", "Client")
LIFETIME = "8728e884eeaa8b047be04197ecf1a0e4"


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def service(path):
    areas, events = {}, []
    for row in path.read_text(encoding="utf-8-sig").splitlines():
        words = row.split()
        if words[0] == "area":
            if words[1] in areas:
                raise ValueError("Duplicate area row")
            areas[words[1]] = dict(calls=int(words[2]), positive=int(words[3]), ms=float(words[4]))
        else:
            kind, uid, now, detail = words
            events.append((kind,uid,int(now),detail))
    return areas, events


def compare(rows):
    (a,x), (b,y) = rows
    def order(events):
        return [(k,uid,detail if k != "service" else "") for k,uid,t,detail in events]
    host, client = order(x), order(y)
    def changes(keys):
        return [e for e in keys if e[0] != "service"]
    def timed(events):
        return [(k,u,t) for k,u,t,_ in events]
    return dict(changes_equal=changes(host)==changes(client),
                change_counts=[len(changes(host)),len(changes(client))],
                relative_timing_equal=host==client and timed(x)==timed(y),
                area_count=[len(a),len(b)], area_id_difference=sorted(a.keys() ^ b.keys()),
                positive_count_difference=sum(a[k]["positive"] != b[k]["positive"] for k in a.keys() & b.keys()),
                max_area_gap_ms=round(max((abs(a[k]["ms"]-b[k]["ms"]) for k in a.keys() & b.keys()), default=0),3),
                invocation_counts=[len(x),len(y)], order_equal=host == client,
                missing=sum((Counter(host)-Counter(client)).values()),
                extra=sum((Counter(client)-Counter(host)).values()),
                first_mismatch=next((i for i,(h,c) in enumerate(zip(host,client)) if h!=c),
                                    min(len(x),len(y)) if len(x)!=len(y) else None))


def membership_history(lines, windows):
    # Local frame numbers differ by design. Game ticks, callback multiplicity,
    # ordered area transitions and each sampled roster must still agree.
    events = []
    stages = {f"{stage}-{i}": [] for i in range(windows) for stage in ("start", "end")}
    for line in lines:
        fields = line.split()
        if fields and fields[0] == "members" and len(fields) >= 7:
            events.append(tuple(fields[:2] + fields[3:]))
        elif fields and fields[0] == "round" and len(fields) == 4:
            events.append(tuple(fields[:2] + fields[3:]))
        elif fields and fields[0] in stages and len(fields) >= 5:
            stages[fields[0]].append(tuple(fields[1:]))
        else:
            raise ValueError("Invalid area membership row")
    if not events or not stages or not all(stages.values()):
        raise ValueError("Incomplete area membership trace")
    return events, {k:sorted(v) for k,v in stages.items()}


def matrix(folder):
    output = []
    for trial in read(folder/"native-matrix.json"):
        pair = trial["peers"]
        traces = [service(folder/r/p["service"]) for r,p in zip(ROLES,pair)]
        delta = compare(traces)
        paths = [folder/r/p["service"].replace("service-", "steps-") for r,p in zip(ROLES,pair)]
        delta["area_steps_equal"] = None
        if any(f.exists() for f in paths):
            steps = [f.read_text(encoding="utf-8-sig").splitlines() for f in paths]
            for rows,(areas,_) in zip(steps,traces):
                if len(rows)!=sum(v["positive"] for v in areas.values()):
                    raise ValueError("Incomplete positive service trace")
            delta["area_steps_equal"] = steps[0]==steps[1]
        origin_gap = None
        if all("originTicks" in p for p in pair):
            origin_gap = (int(pair[0]["originTicks"])-int(pair[1]["originTicks"]))/10000
        output.append(dict(start_gap_ms=origin_gap,rate=trial["rate"],mode=trial["mode"],speed=trial["speed"],
                           gap=trial["gap"],cpu=[round(int(p["cpuMs"])*100/t,2)
                           for p,t in zip(pair,trial["wall"])], **delta))
    return output


def verify_gated(rows, initialization=None):
    if initialization and (not initialization["relative_timing_equal"] or initialization["area_id_difference"]
                           or initialization.get("membership_equal") is False
                           or initialization.get("readiness_equal") is False):
        raise ValueError("Initial area service differed")
    if not rows:
        raise ValueError("No exploration samples")
    for row in rows:
        if (row["mode"]!="sustained" or row["start_gap_ms"]!=0 or row["gap"]!=0 or
                not row["relative_timing_equal"] or row["area_id_difference"] or
                row["positive_count_difference"] or row["max_area_gap_ms"] or
                row.get("area_steps_equal") is False):
            raise ValueError("Clock or observed service differs at " + str(row["rate"]))


def removals(initial, events, horizon):
    due = {uid for uid,row in initial.items() if int(row[-1]) <= horizon}
    removed = [(uid,t) for k,uid,t,_ in events if k=="OnRemove" and uid in initial and t<=horizon]
    counts = Counter(uid for uid,t in removed)
    return dict(due=len(due), sequence=[uid for uid,t in removed],
                due_without_removal=sorted(due-counts.keys()),
                repeated=sorted(uid for uid,n in counts.items() if n>1),
                offset_ms=[(t-int(initial[uid][-1]))/10000 for uid,t in removed])


def corrections(lines):
    # The closed-window comparator intentionally excludes opening and open
    # turns. Retain direct pre-correction warnings separately, even on hangs.
    selected = []
    turns = 0
    for n,line in enumerate(lines,1):
        if "Main: Loading mod." in line:
            selected.clear()
            turns = 0
        if "Combat started" in line:
            turns = 0
        if "Turn start is allowed." in line:
            turns += 1
        if "Mechanical differences before correction." in line:
            selected.append(dict(line=n,turns_started=turns,
                                 details=line.split("before correction.",1)[1].strip()[:1024]))
    return selected


def summon_scans(lines):
    """Verify one temporary budget and restoration per controller per requested frame."""
    requested, seen, pending = set(), set(), None
    controllers = {"ScriptZoneController", "AreaEffectsController"}
    for line in lines:
        frame, kind, *args = line.split()
        frame = int(frame)
        if kind == "summon":
            requested.add(frame + 1)
        elif kind == "restored":
            if pending != (frame, args):
                raise ValueError("Unexpected scan budget restoration")
            pending = None
        elif (kind not in controllers or frame not in requested or pending is not None
              or (frame, kind) in seen or len(args) != 2 or args[1] != "1"):
            raise ValueError("Unexpected scan scope")
        else:
            seen.add((frame, kind))
            pending = (frame, args[:1])
    if pending or len(seen) != len(controllers) * len(requested):
        raise ValueError("Incomplete controller scan")
    return len(requested)


def encounter(folder):
    peer, observations = {}, {}
    for r in ROLES:
        d = folder/r
        timers = sorted(d.glob("timers-*.txt"), key=lambda p:int(p.stem[7:]))
        if not timers:
            raise ValueError(r + " missing timer observations")
        def inventory(path):
            return {row[2]:row for row in (s.split() for s in path.read_text(encoding="utf-8-sig").splitlines())}
        initial, final = inventory(timers[0]), inventory(timers[-1])
        _, events = service(d/"lifecycle.txt")
        observed = int(timers[-1].stem[7:])-int(timers[0].stem[7:])
        observations[r] = initial, events, observed
        summons = {i:v for i,v in initial.items() if v[3]==LIFETIME}
        removed = [(uid,t) for k,uid,t,detail in events if k=="OnRemove" and uid in summons]
        steps = [json.loads(s) for s in (d/"actions.jsonl").read_text().splitlines()]
        commands = [s[2] for s in steps if s[3].startswith("ok=1") and s[2].split("\t")[0] in ("attack","cast","move","approach","engage","end")]
        status = [dict(x.split("=",1) for x in s[3].split("\t") if "=" in x)
                  for s in steps if s[2]=="status"]
        with (d/"unity.log").open(encoding="utf-8-sig",errors="replace") as stream:
            warnings = corrections(stream)
        peer[r] = dict(corrections=warnings,last_status=status[-1] if status else None, sample_ms=observed/10000, samples=len(timers), timed=len(initial),
                       initial_summons=sorted(summons), removed=removed,
                       due_but_present=[i for i,v in summons.items() if int(v[-1]) <= observed and i in final],
                       remaining=sorted(summons.keys() & final.keys()), commands=commands,
                       combat_seen=any(s.get("combat")=="1" for s in status),
                       turns=list(dict.fromkeys((s.get("round"),s.get("turn")) for s in status if s.get("turn"))))
        scan = d/"summon-scans.txt"
        if read(folder/"trial.json").get("summon_scan"):
            peer[r]["scan_frames"] = summon_scans(scan.read_text(encoding="utf-8-sig").splitlines()) if scan.exists() else 0
    report = compare([service(folder/r/"lifecycle.txt") for r in ROLES])
    horizon = min(v[2] for v in observations.values())
    aligned = {r:removals(v[0], v[1], horizon) for r,v in observations.items()}
    a,b = [observations[r][0] for r in ROLES]
    return dict(peers=peer, raw_windows=report,
                sampled_turns_equal=peer["Host"]["turns"]==peer["Client"]["turns"], common_elapsed_ms=horizon/10000,
                initial_timer_difference=sorted(a.keys() ^ b.keys()),
                max_initial_gap_ms=max((abs(int(a[i][-1])-int(b[i][-1]))/10000
                                        for i in a.keys() & b.keys()), default=0),
                timed_removals=aligned,
                timed_order_equal=aligned["Host"]["sequence"]==aligned["Client"]["sequence"],
                same_removal_sequence=[u for u,t in peer["Host"]["removed"]] == [u for u,t in peer["Client"]["removed"]])


def common_prefix(a, b):
    return next((n for n,(x,y) in enumerate(zip(a,b)) if x != y), min(len(a),len(b)))


def seeded_turns(lines):
    # A later encounter cannot erase an already observed matching prefix.
    # Bind the combat seed to each turn so a reset cannot extend it either.
    seeds, turns = [], []
    for line in lines:
        if match := re.search(r"Sending NotifyCombatInitializationRequired\. CombatSeed=(-?\d+)", line):
            seeds.append(match[1])
        if match := re.search(r"Sending NotifyCombatTurnStarted\. UnitId=([^,]+), Round=(\d+), Seed=(-?\d+)", line):
            if not seeds:
                raise ValueError("Turn before recorded combat initialization")
            turns.append((len(seeds), seeds[-1], *match.groups()))
    return seeds, turns


def recorded_inputs(folder):
    load = read(folder/"load.json")
    initial = [load["host"][k] for k in ("session","save","seed")]
    with (folder/"Host"/"unity.log").open(encoding="utf-8-sig",errors="replace") as stream:
        seeds, turns = seeded_turns(stream)
    return initial + seeds, turns


def paired_runs(control, candidate):
    base, new = [read(p/"trial.json") for p in (control,candidate)]
    if (base["mode"] != "encounter" or new["mode"] != "encounter" or not new.get("frozen")
            or any(base.get(k)!=new.get(k) for k in ("save","campaign","explore","approach","actions"))
            or base.get("actions")):
        raise ValueError("Expected comparable encounter trials without external actions")
    a,b = [run(p) for p in (control,candidate)]
    if not a["restored"] or not b["restored"] or a["save"]!=b["save"]:
        raise ValueError("Missing cleanup or mismatched save")
    trials = [r["observations"] for r in (a,b)]
    def commands(row):
        return [[cmd.split("token=")[0] for cmd in row["peers"][role]["commands"]] for role in ROLES]
    (initial, left), (later, right) = [recorded_inputs(p) for p in (control,candidate)]
    prefix = common_prefix(left, right) if initial[:3] == later[:3] else 0
    return dict(save=a["save"], builds=[a["mod"],b["mod"]],
                initial_seeds=[initial,later], same_seeded_turn_prefix=prefix,
                host_turn_counts=[len(left),len(right)], next_turn=[left[prefix:prefix+1],right[prefix:prefix+1]],
                completed=[a["completed"],b["completed"]],
                session_seeds=[read(p/"load.json")["host"]["session"] for p in (control,candidate)],
                same_submissions=commands(trials[0])==commands(trials[1]),
                same_host_turns=trials[0]["peers"]["Host"]["turns"]==trials[1]["peers"]["Host"]["turns"],
                peers_match_turns=[t["sampled_turns_equal"] for t in trials],
                peers_match_removals=[t["timed_order_equal"] for t in trials])


def run(folder):
    if read(folder/"Host-hashes.json") != read(folder/"Client-hashes.json"):
        raise ValueError("Different builds")
    source = read(folder/"load.json")
    result = (matrix if read(folder/"trial.json")["mode"]=="matrix" else encounter)(folder)
    initialization = None
    if any(read(folder/"trial.json").get(k) for k in ("prime_areas", "ready_areas")):
        initialization = compare([service(folder/r/"lifecycle.txt") for r in ROLES])
        ready = read(folder/"trial.json").get("ready_areas")
        paths = [folder/r/"membership.txt" for r in ROLES]
        if ready or any(p.exists() for p in paths):
            histories = [membership_history(p.read_text(encoding="utf-8-sig").splitlines(), len(result)) for p in paths]
            initialization["membership_equal"] = histories[0] == histories[1]
        if ready:
            states = [(folder/r/"area-ready.txt").read_bytes() for r in ROLES]
            initialization["readiness_equal"] = bool(states[0]) and states[0] == states[1]
    out = dict(initialization=initialization,save=source["sha256"], mod=read(folder/"Host-hashes.json")["WOTRMultiplayer.dll"],
               completed=(folder/"completed").exists(), restored=(folder/"restored").exists(), observations=result)
    (folder/"service-report.json").write_text(json.dumps(out,indent=2))
    return out


if __name__ == "__main__":
    if sys.argv[1:2]==["--pair"]:
        print(json.dumps(paired_runs(*map(Path,sys.argv[2:])),indent=2))
        sys.exit(0)
    for arg in sys.argv[1:]:
        print(arg,json.dumps(run(Path(arg))))
