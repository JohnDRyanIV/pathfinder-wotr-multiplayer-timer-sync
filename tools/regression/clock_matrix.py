"""Benchmark connected Acture workers with simulated polling, never live Unity players.

python -B tools/regression/clock_matrix.py --profiles 0/0/0 70/35/250
Each profile specifies one-way latency, symmetric jitter and client stall in ms.
Use --resume NAME with the printed matrix directory name and the same options.
"""
import argparse
import datetime
import hashlib
import json
from pathlib import Path
import re
import subprocess
import sys


HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
ROOT = REPO / "bin/acture-audit"
RATES = {"60/60": (17, 17), "60/30": (17, 33), "60/15": (17, 67),
         "15/60": (67, 17), "15/15": (67, 67), "uncapped": (1, 1)}
MODES = ("off", "on", "pipeline")
ROLES = ("Host", "Client")


def require(condition, message):
    if not condition:
        raise ValueError(message)


def profile(value):
    parts = value.split("/")
    if len(parts) != 3 or not all(p.isdecimal() and int(p) <= cap
                                  for p, cap in zip(parts, (500, 500, 2000))):
        raise argparse.ArgumentTypeError("Use LATENCY/JITTER/STALL in ms (max 500/500/2000)")
    return tuple(map(int, parts))


def settings(rate, mode, network, step):
    latency, jitter, stall = network
    host, client = RATES[rate]
    return dict(host_frame=host, client_frame=client, step=step, width=8, latency=latency,
                jitter=jitter, stall=stall, barrier="off" if mode == "off" else "on",
                pipeline=mode == "pipeline")


def command(opts):
    args = [sys.executable, "-B", str(HERE / "paired.py"), "ticks"]
    for name, value in opts.items():
        if value is False:
            continue
        args.append("--" + name.replace("_", "-"))
        if value is not True:
            args.append(str(value))
    return args


def samples(lines, step):
    # Do not key by tick before checking duplicates and ordering.
    rows = [s.split(" ") for s in lines if s.startswith("tick ")]
    require([int(r[1]) for r in rows] == list(range(1, 25)), "Missing, extra or unordered tick")
    events = [(int(r[1]), r[3]) for r in rows if r[3]]
    require(events == [(2, "apply,hit"), (10, "heal")], "Unexpected command order")
    times = [int(r[2]) for r in rows]
    require(times == sorted(times) and times[0] >= 0, "Non-monotonic worker samples")
    clocks = []
    for tick, row in enumerate(rows, 1):
        state = dict(v.split("=", 1) for v in row[4:])
        expected = f"{int(tick >= 2)},{int(tick >= 10)}"
        require(state["events"] == expected, "Unexpected hit or heal count")
        require(state["areas"] == ("" if tick < 2 else "A2" if tick < 5 else "A2,B5"),
                "Missing, extra or unordered area callback")
        require(int(state["buff"]) == ((6 - tick) * step * 10000 if 2 <= tick < 6 else -1),
                "Unexpected buff service")
        clocks.append(int(state["clock"]) / 10000)
    require(clocks == [step * tick for tick in range(1, 25)], "Incorrect mechanical progression")
    return times, clocks


def one(lines, tag):
    records = [s.split() for s in lines if s.startswith(tag + " ")]
    require(len(records) == 1, "Expected one " + tag)
    return records[0][1:]


def peer_stats(lines, step):
    times, clocks = samples(lines, step)
    count, elapsed, windows, sent, size = map(int, one(lines, "summary"))
    require(count == 24 and elapsed >= times[-1] > 0 and windows == 3 and sent > 0 and size > 0,
            "Incomplete worker summary")
    costs = {k: int(v) for k, v in (s.split("=") for s in one(lines, "cost"))}
    for key in ("cpuMs", "waitMs", "pacingMs", "txMs"):
        require(costs[key] >= 0, "Invalid cost " + key)
    result = dict(elapsed_ms=elapsed, speed_pct=round(100 * clocks[-1] / elapsed, 3),
                  last_step_ms=times[-1], grant_messages=sent, framed_bytes=size,
                  cpu_pct_one_core=round(100 * costs["cpuMs"] / elapsed, 2), costs=costs,
                  hit_from_start_ms=times[1], heal_from_start_ms=times[9],
                  hit_late_ms=times[1]-step*2, heal_late_ms=times[9]-step*10,
                  peak_late_ms=max(t - c for t, c in zip(times, clocks)))
    return result, times, clocks


def pair_stats(traces, step):
    (host, ht, hc), (client, ct, cc) = [peer_stats(traces[r], step) for r in ROLES]
    # Mono Stopwatch stamps have different process origins. Compare each
    # peer against its own interval and report the slower worker's speed.
    elapsed = max(host["elapsed_ms"], client["elapsed_ms"])
    speed = 100 * min(hc[-1], cc[-1]) / elapsed
    return dict(host=host, client=client, speed_pct=round(speed, 3), meets_95_pct=speed >= 95,
                speed_elapsed_ms=elapsed, aligned_clock_gap_ms=max(abs(a-b) for a, b in zip(hc, cc)),
                max_relative_completion_skew_ms=max(abs(a-b) for a, b in zip(ht, ct)),
                framed_bytes=host["framed_bytes"] + client["framed_bytes"])


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def fingerprint():
    base = REPO / "src/WOTRMultiplayer"
    files = [HERE / n for n in ("TickProbe.cs", "AreaTickProbe.cs", "MechanicalWindow.cs", "tick_report.py")]
    files.append(base / "Entities/Combat/CompletionBarrier.cs")
    files.extend(base / "bin/Release/net481" / ("WOTRMultiplayer" + suffix + ".dll")
                 for suffix in ("", ".Networking", ".Localization", ".Logging"))
    return {p.name: digest(p) for p in files}


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def measure(folder, opts, frozen):
    require(read(folder / "hashes.json") == {k: v for k, v in frozen.items() if k.endswith(".dll")},
            "Staged DLLs differ from matrix candidate")
    actual = read(folder / "options.json")
    require(all(actual[k] == v for k, v in opts.items()) and actual["scenario"] == "ticks" and
            not actual["accelerate"] and not actual["pause_ms"] and actual["tick_fault"] == "none",
            "Different run settings")
    verdict = read(folder / "tick-report.json")
    require(not verdict["first_difference"] and verdict["stopped_at"] is None, "Tick mismatch")
    traces = {r: (folder / (r + ".ticks")).read_text().splitlines() for r in ROLES}
    stats = pair_stats(traces, opts["step"])
    return stats


def save(path, data):
    tmp = path.with_suffix(".tmp")
    tmp.write_text(json.dumps(data, indent=2), encoding="utf8")
    tmp.replace(path)


def matrix_folder(name):
    require(re.fullmatch(r"matrix-\d{8}-\d{6}-\d{6}", name), "Use only the matrix name")
    folder = ROOT / name
    require(folder.resolve().parent == ROOT.resolve(), "Unexpected location")
    return folder


def recheck(data):
    # Never reclassify a failed or unexecuted cell as successful. Do not
    # carry forward any derived metric from earlier matrix versions.
    for result in data["attempts"]:
        if result["passed"]:
            require(result["exit"] == 0, "Inconsistent runner exit")
            case = data["plan"][result["index"]]
            result["metrics"] = measure(ROOT / "runs" / result["run"], case["options"], data["candidate"])
    data["results"] = {str(r["index"]): r for r in data["attempts"]}


def table(data):
    yield "# Connected simulation benchmark"
    yield ""
    yield "Each cell covers 24 ticks. Rates are simulated polling intervals in Acture. Uncapped uses a one-millisecond poll. " \
          "The slower local elapsed interval includes the final receipt. Mono process clocks cannot establish simultaneous world time."
    yield ""
    yield "Paired measurements are host/client. Wait counts blocked transport time. CPU is process time as a percentage of one logical core. " \
          "Command delay is measured past its scheduled tick. Traffic counts framed grant and acknowledgment bytes only."
    yield ""
    yield "| Poll FPS | Mode | Latency/jitter/stall ms | Step ms | Speed % | Clock gap at equal ticks ms | Wait ms | CPU % | Hit late ms | Heal late ms | Bytes | Run |"
    yield "|---|---|---|---|---|---|---|---|---|---|---|---|"
    for index, case in enumerate(data["plan"]):
        result = data["results"].get(str(index), {})
        opts = case["options"]
        net = "/".join(str(opts[k]) for k in ("latency", "jitter", "stall"))
        fields = [case["rate"], case["mode"], net, opts["step"]]
        if result.get("passed"):
            metrics = result["metrics"]
            peers = (metrics["host"], metrics["client"])
            fields.extend([metrics["speed_pct"], metrics["aligned_clock_gap_ms"],
                           "/".join(str(p["costs"]["waitMs"]) for p in peers)])
            for key in ("cpu_pct_one_core", "hit_late_ms", "heal_late_ms"):
                fields.append("/".join(str(p[key]) for p in peers))
            fields.append(metrics["framed_bytes"])
        else:
            fields.extend(["failed" if result else "unrun"] + ["-"] * 6)
        fields.append(result.get("run", "-"))
        yield "| " + " | ".join(map(str, fields)) + " |"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--rates", nargs="+", choices=RATES, default=list(RATES))
    parser.add_argument("--modes", nargs="+", choices=MODES, default=list(MODES))
    parser.add_argument("--profiles", nargs="+", type=profile, default=[(0, 0, 0)])
    parser.add_argument("--step", type=int, choices=(25, 50, 100), default=50)
    parser.add_argument("--repeat", type=int, choices=range(1, 21), default=1)
    existing = parser.add_mutually_exclusive_group()
    existing.add_argument("--resume", help="Existing matrix directory name")
    existing.add_argument("--recheck", help="Recompute from raw logs only, writing a separate JSON file")
    args = parser.parse_args()
    if args.recheck:
        folder = matrix_folder(args.recheck)
        data = read(folder / "results.json")
        recheck(data)
        out = folder / datetime.datetime.now().strftime("rechecked-%Y%m%d-%H%M%S-%f.json")
        save(out, data)
        out.with_suffix(".md").write_text("\n".join(table(data)) + "\n", encoding="utf8")
        passed = sum(r["passed"] for r in data["results"].values())
        print(passed, "verified of", len(data["plan"]), "in", out)
        return int(passed != len(data["plan"]))
    plan = [dict(rate=rate, mode=mode, repeat=i, options=settings(rate, mode, net, args.step))
            for net in args.profiles for rate in args.rates for i in range(args.repeat)
            for mode in args.modes]
    frozen = fingerprint()
    if args.resume:
        folder = matrix_folder(args.resume)
        data = read(folder / "results.json")
        require(data["plan"] == plan and data["candidate"] == frozen, "Options or candidate changed")
        recheck(data)
    else:
        folder = ROOT / datetime.datetime.now().strftime("matrix-%Y%m%d-%H%M%S-%f")
        folder.mkdir()
        data = dict(candidate=frozen, plan=plan, attempts=[], results={})
        save(folder / "results.json", data)
    print("Matrix", folder.name, flush=True)
    for i, case in enumerate(plan):
        opts = case["options"]
        previous = data["results"].get(str(i))
        if previous and previous["passed"]:
            continue
        require(fingerprint() == frozen, "Candidate changed during benchmark")
        stamp = datetime.datetime.now().strftime("%H%M%S-%f")
        path = folder / f"{i:03d}-{stamp}.log"
        result = dict(index=i, log=path.name, passed=False)
        print(i+1, "/", len(plan), case["rate"], case["mode"], flush=True)
        with path.open("xb") as stream:
            run = subprocess.run(command(opts), cwd=REPO, stdout=stream, stderr=subprocess.STDOUT)
        result["exit"] = run.returncode
        try:
            evidence = re.findall(rb"^Evidence [^\n]*?(\d{8}-\d{6}-\d{6})\s*$", path.read_bytes(), re.M)
            require(len(evidence) == 1, "Missing or ambiguous run ID")
            result["run"] = evidence[0].decode()
            require(run.returncode == 0, "Paired runner failed, inspect " + path.name)
            stats = measure(ROOT / "runs" / result["run"], opts, frozen)
            result.update(passed=True, metrics=stats)
            print(result["run"], stats["speed_pct"], "%", stats["framed_bytes"], "bytes", flush=True)
        except (OSError, ValueError, KeyError, IndexError) as exc:
            result["error"] = str(exc)
            print("FAILED", result.get("run"), exc, flush=True)
        data["attempts"].append(result)
        data["results"][str(i)] = result
        save(folder / "results.json", data)
    failed = sum(not r["passed"] for r in data["results"].values())
    print("Failures", failed, "of", len(plan), "in", folder.name)
    return int(failed != 0)


if __name__ == "__main__":
    raise SystemExit(main())
