"""Validate each peer against the script as well as against the other peer."""
import json
from pathlib import Path


def check(valid, reason):
    if not valid:
        raise ValueError(reason)


def diagnose(out):
    """Keep the first observation even if a worker aborts before validation."""
    peers = []
    for name in ("Host", "Client"):
        path = out / (name + ".ticks")
        rows = {}
        if path.exists():
            for num, line in enumerate(path.read_text(errors="replace").splitlines(), 1):
                parts = line.split(" ")
                if len(parts) < 5 or parts[0] != "tick" or not parts[1].isdigit():
                    continue
                state = dict(part.split("=", 1) for part in parts[4:] if "=" in part)
                rows[int(parts[1])] = (num, dict(command=parts[3], **state))
        peers.append(rows)
    a, b = peers
    common = sorted(a.keys() & b.keys())
    first = next((i for i in common if a[i][1] != b[i][1]), None)
    result = {"first_tick": first, "last_common": common[-1] if common else None,
              "unpaired": sorted(a.keys() ^ b.keys())}
    if first is not None:
        left, right = a[first][1], b[first][1]
        result.update(host_line=a[first][0], client_line=b[first][0],
                      events=[left["command"], right["command"]],
                      differences={k: [left.get(k), right.get(k)] for k in sorted(left.keys() | right.keys())
                                   if left.get(k) != right.get(k)},
                      next_match=next((i for i in common if i > first and a[i][1] == b[i][1]), None))
    (out / "tick-differences.json").write_text(json.dumps(result, indent=2))
    return result

def report(out):
    opts = json.loads((out / "options.json").read_text())
    step, width = opts["step"], opts["width"]
    mode = opts.get("barrier", "off")
    if mode in ("premature", "missing", "disconnect"):
        for role, ticks in (("Host", 24), ("Client", 16)):
            lines = (out / (role + ".ticks")).read_text().splitlines()
            check(lines[-1] == f"abort {mode} {ticks}", "Unexpected failure or transition")
            check([int(s.split()[1]) for s in lines if s.startswith("window ")] == [8, 16] and not any(s.startswith("summary ") for s in lines), "Released after abort")
            check(sum(s.startswith("tick ") for s in lines) == ticks, "Unexpected post-failure action")
        return dict(rejected=mode, released=0)
    fault = opts["tick_fault"] == "expiry"
    actions = {2: "apply,hit", 10: "heal"}
    if opts["accelerate"]:
        actions.update({9: "fast", 17: "normal"})
    repeat = opts.get("repeat_speed", False)
    if repeat:
        actions.update({20: "fast", 23: "normal"})
    pause = opts.get("pause_ms", 0)
    if pause:
        actions.update({3: "arm", 4: "pause", 6: "fire"})
    end = ((6 + width - 1) // width) * width if fault else 24
    peers, hashes, metrics, areas = [], [], {}, []
    for role in ("Host", "Client"):
        lines = (out / (role + ".ticks")).read_text().splitlines()
        check(lines[0] == "clockOnly present=True", "Native clock-only control changed")
        check(lines[1] == ("raw A1,B2,A7,B8,A13" if role == "Host" else "raw A1,B1"), "Area control")
        check(lines[2].startswith("fixed A"), "Missing area trace")
        check(lines[3].startswith("extended A"), "Missing extended area trace")
        areas.append(lines[2:4])
        ticks = [s.split(" ") for s in lines if s.startswith("tick ")]
        check(len(ticks) == end, "Missing or extra tick")
        snapshots = []
        for i, row in enumerate(ticks, 1):
            check(int(row[1]) == i and row[3] == actions.get(i, ""), f"Order at {i}")
            state = dict(x.split("=") for x in row[4:])
            expected = {"unit": f"wotr-battle:paired:mage,{63 if 2 <= i < 10 else 64},0",
                        "events": f"{int(i >= 2)},{int(i >= 10)}",
                        "buff": str((6-i)*step*10000 if 2 <= i < 6 else -1),
                        "clock": str(i*step*10000), "areas": "" if i == 1 else "A2" if i < 5 else "A2,B5",
                        "speed": "2" if opts["accelerate"] and (9 <= i < 17 or repeat and 20 <= i < 23) else "1"}
            if pause:
                expected["hazard"] = str(int(i >= 6))
                check(lines.count(f"paused 4 {pause} {3*step*10000}") == 1, "Clock moved during pause")
            if fault and role == "Client" and i == 6:
                expected["buff"] = "0"
            check(state == expected, f"{role} tick {i} {state} != {expected}")
            snapshots.append(state)
        peers.append(snapshots)
        windows = [s.split() for s in lines if s.startswith("window ")]
        hashes.append([w[3] for w in windows])
        if fault:
            check(lines[-1] == f"stopped {end}", "Unbounded fault")
            continue
        check([int(w[1]) for w in windows] == list(range(width, 25, width)), "Window gap")
        tag, count, elapsed, grants, messages, size = lines[-1].split()
        check(tag == "summary" and int(count) == 24 and int(messages) == int(grants) == 24 // width,
              "Window count")
        metrics[role] = dict(ms=int(elapsed), ticks_per_second=round(24000 / int(elapsed), 2),
                             messages=int(messages), payload_bytes=int(size),
                             hit_ms=int(ticks[1][2]), heal_ms=int(ticks[9][2]),
                             max_late_ms=max(int(row[2])-step*i - (pause if i >= 4 else 0) + ((min(8, max(0, i-9)) + (min(3, max(0, i-20)) if repeat else 0))*((step+1)//2) if opts["accelerate"] else 0)
                                             for i, row in enumerate(ticks, 1)),
                             longest_window_ms=max(int(w[2]) for w in windows))
        if mode == "on":
            seals = [s.split() for s in lines if s.startswith("sealed ")]
            queued = [s.split() for s in lines if s.startswith("queued ")]
            for rows in (seals, queued):
                check([int(row[1]) for row in rows] == list(range(width,25,width)), "Missing sealed prefix")
            metrics[role]["first_queue_ms"] = int(queued[0][2]) - int(seals[0][2])
            if role == "Host" and opts["accelerate"]:
                check(lines.count("speed 2 requests 1 decision") == 1, "Acceleration requests")
    check(areas[0] == areas[1], "Different fixed area callback ticks")
    differences = [(i, key, a[key], b[key]) for i, (a, b) in enumerate(zip(*peers), 1)
                   for key in a if a[key] != b[key]]
    check(differences == ([(6, "buff", "-1", "0")] if fault else []), "Unexpected drift")
    if not fault:
        check(hashes[0] == hashes[1], "Digest mismatch")
    result = dict(first_difference=differences[:1], stopped_at=end if fault else None,
                  reconverged=bool(differences and peers[0][-1] == peers[1][-1]), peers=metrics)
    (out / "tick-report.json").write_text(json.dumps(result, indent=2))
    return result


if __name__ == "__main__":
    import sys
    for folder in sys.argv[1:]:
        print(folder, report(Path(folder)))
