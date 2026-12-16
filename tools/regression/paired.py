"""Development runner. Blackwater launches disposable native players."""
import argparse
import concurrent.futures
import datetime
import hashlib
import json
import os
from pathlib import Path
import random
import re
import shutil
import socket
import subprocess
import time

from paired_state import compare, validate, check_control

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
ROOT = REPO / "bin/acture-audit"
SRC = ROOT / "source"
PIN = "6f781aad7fac9b5619465f01e155a9a8596555a5"
ARCHIVE = "4d159d3ebaf36f88eddb33fedede22c5fa9befd85944e7b11e02e42082560c52".lower()
ROLES = ("Host", "Client")
LOOP = "127.0.0.1"


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


def stage_build(out, archived):
    stage = out / "mod"
    shutil.copytree(ROOT / "adapted", stage)
    base = (REPO / "bin/live/pre-spider-20261215-024525/Host" if archived
            else REPO / "src/WOTRMultiplayer/bin/Release/net481")
    hashes = {}
    for suffix in ("", ".Localization", ".Logging", ".Networking"):
        name = "WOTRMultiplayer" + suffix + ".dll"
        shutil.copyfile(base / name, stage / name)
        hashes[name] = hashlib.sha256((stage / name).read_bytes()).hexdigest()
    if archived:
        require(hashes["WOTRMultiplayer.dll"] == ARCHIVE, "Unexpected pre-spider archive")
    (out / "hashes.json").write_text(json.dumps(hashes, indent=2))
    return stage / "WOTRMultiplayer.dll"


def prepare(role, out, env, prop):
    # Derive local test projects from the pinned checkout. Never edit BattleTests.
    fixtures = SRC / "tests/fixtures"
    template = fixtures / "BattleTests"
    project = fixtures / ("WotrPair" + role)
    marker = project / ".generated-by-paired"
    if not project.exists():
        project.mkdir()
        marker.touch()
    require(marker.exists() and not project.is_symlink(), f"Not a generated project: {project}")
    xml = (template / "WotR.Testing.BattleTests.csproj").read_text()
    prefix, found, _ = xml.partition('<Target Name="BuildRuleMod"')
    require(found, "Fixture template changed")
    xml = prefix + '<ItemGroup><Compile Include="../BattleTests/BattleTests.cs" Link="BattleTests.cs" /></ItemGroup></Project>'
    (project / (project.name + ".csproj")).write_text(xml)
    shutil.copyfile(template / "xunit.runner.json", project / "xunit.runner.json")
    probes = ("BuffRegression.cs", "ClemencyRegression.cs", "ExplorationPace.cs") if role == "Effects" else ("ConnectedProbe.cs", "CombatTimeline.cs", "WorldClockTrace.cs", "OfflineCombat.cs", "TickProbe.cs", "CompletionBarrier.cs", "MechanicalWindow.cs", "AreaTickProbe.cs")
    for name in probes:
        source = REPO / "src/WOTRMultiplayer/Entities/Combat" if name == "CompletionBarrier.cs" else HERE
        shutil.copyfile(source / name, project / name)
    with (out / (role + "-build.log")).open("wb") as log:
        subprocess.run(["dotnet", "build", str(project), "-c", "Release", "-v:q", "-p:NuGetAudit=false", prop],
                       cwd=SRC, env=env, stdout=log, stderr=subprocess.STDOUT, check=True, timeout=180)
    return str(project)


def listener():
    sock = socket.socket()
    sock.bind((LOOP, 0))
    sock.listen(1)
    return sock


def pump(source, destination, log, args):
    # One writer per stream. TCP can coalesce adjacent writes into one chunk.
    rng = random.Random(log.stem)
    with log.open("w") as events:
        while True:
            data = source.recv(65536)
            if not data:
                destination.shutdown(socket.SHUT_WR)
                return
            base_delay = args.client_latency if log.stem == "Client" and args.client_latency is not None else args.latency
            delay = max(0, base_delay + rng.randint(-args.jitter, args.jitter))
            time.sleep(delay / 1000)
            destination.sendall(data)
            print(time.monotonic(), len(data), delay, hashlib.sha256(data).hexdigest(),
                  file=events, flush=True)


def trace(out, role):
    path = out / (role + ".trace")
    return path.read_text() if path.exists() else ""


def connect(out, projects, env, args, prop, archived, fault):
    workers = []
    sockets = []
    pumps = []
    pool = concurrent.futures.ThreadPoolExecutor(max_workers=2)
    try:
        with listener() as tmp:
            port = tmp.getsockname()[1]
        proxy = listener()
        sockets.append(proxy)
        proxy.settimeout(0.2)
        hashes = json.loads((out / "hashes.json").read_text())
        env = dict(env, **{"PAIR_" + Path(k).stem: v.upper() for k, v in hashes.items()})
        for role in ROLES:
            settings = dict(env, PAIR_OUT=str(out), PAIR_OFFSET=str(args.offset), PAIR_ROLE=role,
                            PAIR_PORT=str(port), PAIR_CONNECT=str(proxy.getsockname()[1]),
                            PAIR_INTERVAL=str(1 if role == "Host" else args.interval),
                            PAIR_BUILD="archive" if archived else "current", PAIR_FAULT=fault)
            with (out / (role + ".log")).open("wb") as log:
                workers.append(subprocess.Popen(
                    ["dotnet", "test", projects[role], "-c", "Release", "--no-build", "--no-restore", "--filter",
                     "FullyQualifiedName~ConnectedProbe", "-p:WotrRuntime=mono", prop],
                    cwd=SRC, env=settings, stdout=log, stderr=subprocess.STDOUT))
        deadline = time.monotonic() + 180
        while time.monotonic() < deadline:
            require(all(w.poll() is None for w in workers), "Early exit, inspect peer logs")
            for future in pumps:
                if future.done():
                    future.result()
                    raise RuntimeError("Transport closed before completion")
            if not pumps and "listen " in trace(out, "Host"):
                require(f"listen {LOOP}:{port}\n" in trace(out, "Host"), "Unexpected server endpoint")
                (out / "ready").touch()
                try:
                    client, _ = proxy.accept()
                except socket.timeout:
                    continue
                sockets.append(client)
                host = socket.create_connection((LOOP, port), timeout=5)
                host.settimeout(None)
                sockets.append(host)
                for a, b, role in [(client, host, "Client"), (host, client, "Host")]:
                    pumps.append(pool.submit(pump, a, b, out / (role + ".wire"), args))
            if all("done\n" in trace(out, role) for role in ROLES):
                break
            time.sleep(0.05)
        else:
            raise TimeoutError("Pair deadline exceeded")
        (out / "release").touch()
        codes = [w.wait(timeout=55) for w in workers]
        require(not any(codes), f"Test or cleanup failure {codes}")
    finally:
        (out / "release").touch()
        for sock in sockets:
            try:
                sock.shutdown(socket.SHUT_RDWR)
            except OSError:
                pass
            sock.close()
        pool.shutdown()
        for worker in workers:
            if worker.poll() is None:
                try:
                    worker.wait(timeout=45)
                except subprocess.TimeoutExpired:
                    worker.terminate()
                    worker.wait(timeout=10)

def inspect(out, mod, args, archive, fault):
    texts = [trace(out, r) for r in ROLES]
    difference = compare(*texts)
    result = {"difference": difference, "build": "archive" if archive else "current",
              "fault": fault, "options": vars(args)}
    (out / "comparison.json").write_text(json.dumps(result, indent=2))
    print("First difference:", difference, flush=True)
    rolls, pids, clocks = [], [], []
    for role, text in zip(ROLES, texts):
        log = (out / (role + ".log")).read_text(errors="replace")
        require(re.search(r"Passed!.*Passed:\s+1, Skipped:\s+0, Total:\s+1,", log), "Discovery failed")
        report = Path(re.findall(r"WotR reports: (.+)", log)[-1].strip()) / "environment.json"
        data = json.loads(report.read_text(encoding="utf-8-sig"))
        shutil.copyfile(report, out / (role + "-environment.json"))
        require(data["mod"]["id"] == "WOTRMultiplayer" and Path(data["mod"]["assembly"]) == mod,
                "Wrong assembly")
        b = data["battles"]
        require(not (data["startupError"] or data["logErrors"] or b["dirty"] or b["failedCleanups"]),
                "Dirty worker or logged errors")
        require((out / (role + ".wire")).stat().st_size, "No relay traffic")
        pid, roll = validate(text, log, role == "Host", fault == "timer" and role == "Client")
        require(pid == data["process"]["id"], "Process identity mismatch")
        rolls.append(roll)
        pids.append(pid)
        clocks.append(int(re.search(r"^clock (\d+)$", text, re.M)[1]))
    require(pids[0] != pids[1] and clocks[1] - clocks[0] == args.offset * 10000, "Peer isolation")
    expected = [2, 12] if archive or fault == "scope" else [8, 8]
    require(rolls == expected, f"Unexpected rolls {rolls}")
    if expected == [2, 12]:
        require(difference and difference["kind"] == "rng", "Did not isolate the historical RNG fault")
    elif fault == "timer":
        require(difference and difference["client"] == ["fallback", "2"], "Missed timer fault")
    else:
        require(not difference, "Unexpected divergence")
    check_control(*texts, fault, archive)
    print("Verified", pids, "rolls", rolls, "fault", fault, flush=True)


def run_effects():
    out = ROOT / "runs" / datetime.datetime.now().strftime("effects-%Y%m%d-%H%M%S-%f")
    out.mkdir(parents=True)
    print("Evidence", out, flush=True)
    env = dict(os.environ, WrathInstallDir=str(ROOT / "game"), WOTR_INPUT_ROOT=str(ROOT / "game"),
               WOTR_PROBE_NO_UI="1", WOTR_TRACE_DELAYS="1", WOTR_TRACE_STACKS="1",
               WOTR_EXPERIMENT_PET_PLACEMENT="1", WOTR_EXPERIMENT_ZONE_ENTRY="1", WOTR_EXPERIMENT_RETIRED_EDGES="1", WOTR_EXPERIMENT_SHARED_DAMAGE="1", WOTR_TRACE_RESOLUTION="1")
    prop = "-p:WotrModAssembly=" + str(stage_build(out, False))
    project = prepare("Effects", out, env, prop)
    log = out / "effects.log"
    with log.open("wb") as stream:
        subprocess.run(["dotnet", "test", project, "-c", "Release", "--no-build", "--no-restore",
                        "--filter", "FullyQualifiedName~BuffRegression|FullyQualifiedName~ClemencyRegression",
                        "-p:WotrRuntime=mono", prop], cwd=SRC, env=env, stdout=stream,
                       stderr=subprocess.STDOUT, timeout=180, check=True)
    report = log.read_text(errors="replace")
    require(re.search(r"Passed!.*Passed:\s+38, Skipped:\s+0, Total:\s+38,", report),
            "Expected all buff, area cadence and Clemency cases in effects.log")
    require("[Error]" not in report, "Mod error in effects.log")
    environment = Path(re.findall(r"WotR reports: (.+)", report)[-1].strip()) / "environment.json"
    data = json.loads(environment.read_text(encoding="utf-8-sig"))
    shutil.copyfile(environment, out / "environment.json")
    require(Path(data["mod"]["assembly"]) == out / "mod/WOTRMultiplayer.dll", "Unexpected mod assembly")
    require(not (data["startupError"] or data["logErrors"] or data["battles"]["dirty"]
                 or data["battles"]["failedCleanups"]), "Unclean worker or game errors")
    print("Verified native buff and Clemency cases")


def run(args, archive=False, fault="none"):
    out = ROOT / "runs" / datetime.datetime.now().strftime("%Y%m%d-%H%M%S-%f")
    out.mkdir(parents=True)
    print("Evidence", out, flush=True)
    env = dict(os.environ, WrathInstallDir=str(ROOT / "game"), WOTR_INPUT_ROOT=str(ROOT / "game"),
               WOTR_PROBE_NO_UI="1", WOTR_TRACE_DELAYS="1", WOTR_TRACE_MECHANICS="1")
    if args.scenario == "ticks":
        env["PAIR_PIPELINE"] = str(int(args.pipeline))
        env["PAIR_PAUSE_MS"] = str(args.pause_ms)
        env["PAIR_BARRIER"] = args.barrier
        env["PAIR_DELAY"] = str(args.event_delay)
        env["PAIR_REPEAT_SPEED"] = str(int(args.repeat_speed))
        env["PAIR_ACCELERATE"] = str(int(args.accelerate))
        for key in ("step", "width", "host_frame", "client_frame", "stall", "latency", "jitter", "tick_fault"):
            env["PAIR_" + key.upper()] = str(getattr(args, key))
    else:
        env.pop("PAIR_STEP", None)
    combat = args.scenario in ("combat", "sirocco")
    if combat:
        env["PAIR_ALIGN_TAIL"] = str(int(args.align_tail))
        env["WOTR_EXPERIMENT_OVERDUE"] = str(int(args.overdue))
        env["PAIR_EARLY_ROUND"] = str(int(args.early_round))
        env["PAIR_NO_ROUND_WAIT"] = str(int(args.no_round_wait))
        env["WOTR_EXPERIMENT_PREPARE"] = str(int(args.prepare_first))
        env["WOTR_EXPERIMENT_CLOCK"] = str(int(args.world_clock))
        env["WOTR_EXPERIMENT_COMPLETION"] = str(int(args.completion))
        env["PAIR_EXIT_STALL"] = str(args.exit_stall)
        env["WOTR_EXPERIMENT_SETTLE"] = str(int(args.settle))
        env["WOTR_EXPERIMENT_RETIRE_TURN"] = str(int(args.retire_turn))
        env["PAIR_TRACE_PATH"] = str(int(args.trace_path))
        env["PAIR_EXIT_CREDIT"] = str(int(args.exit_credit))
        env["PAIR_HOST_STALL"] = str(args.host_stall)
        env["PAIR_TIMELINE"] = str(int(args.timeline))
        env["WOTR_EXPERIMENT_EXIT"] = "1" if args.exit_rounds else "0"
        env.update(PAIR_PREBUFF=str(int(args.prebuff)), PAIR_COMBAT="1", PAIR_STATIONARY=str(int(args.stationary)), PAIR_DIRECT_CAST=str(int(args.direct_cast)), PAIR_SIROCCO=str(int(args.scenario == "sirocco")))
        if args.seed is not None:
            env["PAIR_SEED"] = str(args.seed)
    (out / "options.json").write_text(json.dumps(vars(args), default=str))
    mod = stage_build(out, archive)
    prop = "-p:WotrModAssembly=" + str(mod)
    projects = {role: prepare(role, out, env, prop) for role in ROLES}
    try:
        connect(out, projects, env, args, prop, archive, fault)
    finally:
        if args.timeline:
            from timeline_report import timeline, verify
            observed = timeline(out)
            from world_clock_report import report as world_report
            measurements = world_report(out)
        if args.scenario == "ticks":
            from tick_report import diagnose
            print("Tick diagnostics", diagnose(out))
    if combat:
        for role in ROLES:
            steps = (out / (role + ".combat")).read_text()
            require("exited" in steps and ("ended=" if role == "Host" else "entered") in steps,
                    role + " missing combat exit")
            log = (out / (role + ".log")).read_text(errors="replace")
            require("Combat ended" in log and "RuleAttackRoll has been rolled" in log,
                    role + " incomplete combat evidence")
        if args.direct_cast:
            require("direct command UnitUseAbility" in (out / "Host.combat").read_text(), "Missing native command")
            ids = []
            for role in ROLES:
                log = (out / (role + ".log")).read_text(errors="replace")
                ids.append(set(re.findall(r"RuleSavingThrow has been rolled[^\n]*:Sirocco:[^\n]*?_Effect:(AE_-?\d+_\d+):", log)))
            require(len(ids[0]) == 1 and ids[0] == ids[1], "Missing or different Sirocco effect IDs")
        with (out / "mechanics.log").open("w") as f:
            result = subprocess.run([os.sys.executable, "-B", str(HERE / "compare_mechanics.py"),
                                     str(out / "Host.log"), str(out / "Client.log")], stdout=f, stderr=subprocess.STDOUT)
        print((out / "mechanics.log").read_text()[:530])
        if args.prepare_first and args.timeline and args.seed == 17 and not args.stationary:
            from world_clock_report import verify_initiative
            verify_initiative(measurements)
        if args.retire_turn and args.host_stall == 650:
            host_log = (out / "Host.log").read_text(errors="replace")
            _, skipped, tail = host_log.partition("Skipped turn start during negotiated combat exit.")
            require(skipped, "Did not exercise the retiring turn guard")
            before, initialized, _ = tail.partition("Sending NotifyCombatInitializationRequired. CombatSeed=18198519,")
            require(initialized and "Sending NotifyCombatTurnStarted." not in before,
                    "Retiring turn advanced before the expected second encounter seed")
        if args.overdue and args.timeline and args.seed == 17 and not args.stationary:
            from world_clock_report import verify_overdue
            verify_overdue(out)
        if args.early_round:
            from world_clock_report import verify_early_round
            verify_early_round(out, measurements)
        if args.world_clock and args.timeline and args.seed == 17 and not args.stationary:
            from world_clock_report import verify_transition
            verify_transition(measurements, observed)
            print("Matched post-combat movement, re-entry and Sirocco lifetime")
        if args.exit_rounds:
            check_exit_rounds(out)
    inspect(out, mod, args, archive, fault)
    if args.prebuff:
        check_prebuff(out)
    if args.scenario == "ticks":
        from tick_report import report
        print("Tick validation", report(out))
    if combat:
        if args.timeline and args.seed == 17 and not args.stationary:
            verify(observed, args.completion, args.exit_stall, args.settle)
        require(result.returncode == 0, "Check mechanics.log for divergence or incomplete traces")
        for role in ROLES:
            exits = exit_counts(out, role)
            require(exits, role + " missing exit evidence")
            if not args.exit_rounds or role != "Host":
                require(all(n == 0 for n in exits), role + " undelivered events")


def check_prebuff(out):
    snapshots = {}
    for role in ROLES:
        rows = [line.split() for line in (out / (role + ".prebuff")).read_text().splitlines()]
        start, *updates, end = rows
        require(start[0] == "before" and end[0] == "after" and start[1] == end[1], role + " changed buff")
        deadline = int(start[3])
        for kind, before, after, expected, actual in updates:
            require(kind == "sync" and int(before) == deadline and expected == actual, role + " unexpected buff update")
            deadline = int(after)
        require(int(end[3]) == deadline and int(end[4]) == deadline - int(end[2]), role + " unexplained deadline")
        require(len(exit_counts(out, role)) >= 2, role + " missing second combat exit")
        exits = re.findall(r"^buff-exit (-?\d+) (\S+) (\d+) (\d+) (\d+)", (out / (role + ".combat")).read_text(), re.M)
        require(len(exits) == len(exit_counts(out, role)), role + " missing exit duration")
        tail = int(end[2]) - int(exits[-1][2])
        snapshots[role] = dict(id=end[1], corrections=len(updates), shift=int(end[3]) - int(start[3]),
                               changes=sum(before != after for _, before, after, _, _ in updates),
                               elapsed_after_exit=tail, lost_after_exit=int(exits[-1][4])-int(end[4]),
                               left=int(end[4]), exits=[(seed, uid, int(left)) for seed, uid, now, due, left in exits])
    require(snapshots["Host"]["id"] == snapshots["Client"]["id"], "Different original buff IDs")
    (out / "prebuff.json").write_text(json.dumps(snapshots, indent=2))
    print("Prebuff (TimeSpan ticks)", snapshots)
    require(snapshots["Host"]["exits"] == snapshots["Client"]["exits"], "Different combat-exit prebuff durations")
    require(all(row["elapsed_after_exit"] == row["lost_after_exit"] >= 0 for row in snapshots.values()),
            "Unexplained post-exit prebuff change")
    print("Both exit samples matched. Final elapsed ticks", [r["elapsed_after_exit"] for r in snapshots.values()])
    require(snapshots["Host"]["left"] == snapshots["Client"]["left"], "Different final prebuff durations")


def exit_counts(out, role):
    return [int(n) for n in re.findall(r"^combat-exit pending=(\d+)", (out / (role + ".combat")).read_text(), re.M)]


def check_exit_rounds(out):
    logs = {role: (out / (role + ".log")).read_text(errors="replace") for role in ROLES}
    sent = re.findall(r"Sent exit rounds\. Receipt=(\S+) Through=(\d+) Count=(\d+)", logs["Host"])
    replies = re.findall(r"Exit round receipt\. Receipt=(\S+) Player=1 Completed=(\w+)", logs["Host"])
    rounds = []
    for key, through, count in sent:
        seed = int(key.split("/")[-2])
        for seq in range(int(through) - int(count) + 1, int(through) + 1):
            pattern = rf"(\w+) has been rolled deterministically\..*?Result=(-?\d+), .*?Identifier=(.*?:HandleRound:{seed}:{seq})_Session"
            rounds.append({role: re.findall(pattern, log) for role, log in logs.items()})
    report = dict(sent=sent, replies=replies, rounds=rounds)
    (out / "exit-rounds.json").write_text(json.dumps(report, indent=2))
    require(sent and [int(n) for _, _, n in sent] == [n for n in exit_counts(out, "Host") if n]
            and sorted(replies) == sorted((key, "True") for key, _, _ in sent), "Unconfirmed exit occurrence")
    require(all(r["Host"] and r["Host"] == r["Client"] for r in rounds), "Exit roll mismatch")
    print("Confirmed exit batches", len(sent), "ordered rolls", sum(len(r["Host"]) for r in rounds))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("scenario", choices=["ticks", "pair", "history", "controls", "suite", "regression", "effects", "clock-probe", "attack-probe", "clemency-probe",
                                             "unity-frames", "unity-menu", "pit-native", "blackwater", "load-blackwater", "combat", "sirocco", "batch"])
    parser.add_argument("--latency", type=int, default=10, help="per-direction milliseconds per TCP chunk")
    parser.add_argument("--jitter", type=int, default=3, help="symmetric jitter in milliseconds")
    parser.add_argument("--interval", type=int, default=2, help="client pacing multiplier")
    parser.add_argument("--offset", type=int, default=250, help="client initial game clock offset in ms")
    parser.add_argument("--pid", type=int, help="dedicated audit Unity process, for Unity probes")
    parser.add_argument("--save", help="Alternate existing host save stem for native runs")
    parser.add_argument("--repeat", type=int, default=1)
    parser.add_argument("--actions", type=Path, help="Native JSON action plan")
    parser.add_argument("--seed", type=int, help="Reproducible offline combat input and host seed source")
    parser.add_argument("--align-tail", action="store_true")
    parser.add_argument("--overdue", action="store_true")
    parser.add_argument("--early-round", action="store_true")
    parser.add_argument("--no-round-wait", action="store_true")
    parser.add_argument("--prepare-first", action="store_true")
    parser.add_argument("--world-clock", action="store_true")
    parser.add_argument("--completion", action="store_true")
    parser.add_argument("--settle", action="store_true")
    parser.add_argument("--retire-turn", action="store_true")
    parser.add_argument("--trace-path", action="store_true")
    parser.add_argument("--exit-credit", action="store_true")
    parser.add_argument("--host-stall", type=int, choices=range(0, 1001), metavar="MS", default=0)
    parser.add_argument("--client-latency", type=int, choices=range(0, 501), metavar="MS")
    parser.add_argument("--exit-stall", type=int, choices=range(0, 1001), metavar="MS", default=0)
    parser.add_argument("--timeline", action="store_true")
    parser.add_argument("--prebuff", action="store_true", help="Apply timed Arcane Weapon to C before combat")
    parser.add_argument("--exit-rounds", action="store_true", help="Negotiate final exit round delivery on the Sirocco pair")
    parser.add_argument("--stationary", action="store_true", help="End the mage's turns after the direct Sirocco cast")
    parser.add_argument("--direct-cast", action="store_true", help="Sirocco only, issue the native ability command without cursor input")
    parser.add_argument("--pipeline", action="store_true")
    parser.add_argument("--barrier", choices=("off", "on", "missing", "disconnect", "premature"), default="off")
    parser.add_argument("--pause-ms", type=int, choices=range(0, 1001), metavar="MS", default=0)
    parser.add_argument("--event-delay", type=int, choices=range(0, 2001), metavar="MS", default=0)
    parser.add_argument("--repeat-speed", action="store_true")
    parser.add_argument("--accelerate", action="store_true", help="Schedule 2x pacing during ticks 10 through 17")
    parser.add_argument("--step", type=int, choices=(25, 50, 100), default=50)
    parser.add_argument("--width", type=int, choices=(1, 4, 8, 12), default=8)
    parser.add_argument("--stall", type=int, choices=range(0, 2001), metavar="MS", default=0)
    parser.add_argument("--host-frame", type=int, choices=range(1, 151), metavar="MS", default=8)
    parser.add_argument("--client-frame", type=int, choices=range(1, 151), metavar="MS", default=67)
    parser.add_argument("--tick-fault", choices=("none", "expiry"), default="none")
    args = parser.parse_args()
    if args.pipeline and args.barrier != "on":
        parser.error("--pipeline requires --barrier on")
    if args.barrier != "off" and (args.scenario != "ticks" or args.tick_fault != "none"):
        parser.error("Barrier trials use ticks with no expiry injection")
    if args.barrier != "off" and args.width != 8 and (args.barrier != "on" or args.accelerate):
        parser.error("Barrier faults and speed requests require width 8")
    if args.pause_ms and args.barrier != "on":
        parser.error("Pause requires --barrier on")
    if args.event_delay and args.barrier == "off":
        parser.error("Event delay requires a barrier")
    if args.repeat_speed and (args.scenario != "ticks" or not args.accelerate or args.barrier != "on"):
        parser.error("--repeat-speed requires ticks --accelerate --barrier on")
    if args.align_tail and not (args.prebuff and args.seed == 17 and not args.stationary):
        parser.error("--align-tail requires seed 17 moving prebuff fixture")
    if args.no_round_wait and not args.early_round:
        parser.error("--no-round-wait requires --early-round")
    if args.early_round and not (args.world_clock and args.prepare_first and args.timeline
                                 and args.seed == 17 and not args.stationary):
        parser.error("--early-round requires the seed 17 moving clock trial with --timeline and --prepare-first")
    if args.world_clock and not args.completion:
        parser.error("--world-clock requires --completion")
    if (args.exit_credit or args.retire_turn) and not (args.world_clock and args.timeline and args.seed == 17
                                 and args.direct_cast and not args.stationary):
        parser.error("--exit-credit and --retire-turn require the moving seed 17 clock fixture")
    if args.trace_path and not args.timeline:
        parser.error("--trace-path requires --timeline")
    if args.host_stall and not args.timeline:
        parser.error("--host-stall requires --timeline")
    if (args.completion or args.exit_stall) and not args.exit_rounds:
        parser.error("Completion and exit stalls require --exit-rounds")
    if (args.timeline or args.settle) and not args.direct_cast:
        parser.error("Timeline and settlement require --direct-cast")
    if args.prebuff and not args.direct_cast:
        parser.error("--prebuff requires --direct-cast")
    if args.exit_rounds and not args.direct_cast:
        parser.error("--exit-rounds requires --direct-cast")
    if args.stationary and not args.direct_cast:
        parser.error("--stationary requires --direct-cast")
    if args.direct_cast and args.scenario != "sirocco":
        parser.error("--direct-cast requires sirocco")
    if args.seed is not None and not 0 <= args.seed < 2**31:
        parser.error("Seed out of range")
    if not 1 <= args.repeat <= 20:
        parser.error("Repeat count must be 1..20")
    if args.scenario == "regression":
        subprocess.run(["powershell.exe", "-NoProfile", "-File", "tools/regression/check.ps1",
                        "-Historical", "-Engine"], cwd=REPO, check=True)
        return
    if args.scenario == "pit-native":
        parser.error("Unity required. Connected save/area verification unavailable. No offline substitution.")
    if not 0 <= args.latency <= 500 or not 0 <= args.jitter <= 500 or not 1 <= args.interval <= 30 or abs(args.offset) > 60000:
        parser.error("Use latency/jitter 0..500, interval 1..30 and offset +/-60000 ms")
    require(subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=SRC, text=True).strip() == PIN,
            "Verify Acture checkout before use")
    if args.scenario in ("unity-frames", "unity-menu"):
        if not args.pid or args.pid < 1:
            parser.error("Requires --pid of a running disposable audit player")
        exe = subprocess.check_output(["powershell.exe", "-NoProfile", "-Command",
                                       f"(Get-Process -Id {args.pid}).Path"], text=True).strip()
        require(Path(exe).resolve() == (ROOT / "game/Wrath.exe").resolve(), "Only audit Wrath.exe allowed")
        menu = args.scenario == "unity-menu"
        if menu:
            target = SRC / "tests/fixtures/InGameTests/MenuProbe.cs"
            code = (HERE / "MenuProbe.cs").read_text()
            if target.exists():
                require(target.read_text().strip() == code.strip(), "Preserve local MenuProbe edits")
            else:
                target.write_text(code)
        test, count = ("MenuProbe", 1) if menu else ("PlayerTests", 4)
        env = dict(os.environ, WrathInstallDir=str(ROOT / "game"), WOTR_INPUT_ROOT=str(ROOT / "game"))
        native = subprocess.run(["dotnet", "test", "tests/fixtures/InGameTests", "--no-restore", "--filter",
                        f"FullyQualifiedName~{test}", "-p:WotrTestMode=ingame", "-p:WotrTestKind=tests",
                        "-p:WotrInGameConnection=attach", f"-p:WotrInGamePid={args.pid}",
                        "-p:WotrInGameStartupTimeoutSeconds=35"], cwd=SRC, env=env, check=True, timeout=120,
                       stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        print(native.stdout)
        require(re.search(rf"Passed!.*Passed:\s+{count}, Skipped:\s+0, Total:\s+{count},", native.stdout),
                f"Expected {count} passing {test} cases")
        return
    # The generated fixture projects are shared between successive runs.
    import msvcrt
    with (ROOT / "paired.lock").open("a+b") as lock:
        lock.seek(0)
        msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
        for iteration in range(args.repeat):
            if args.scenario == "effects":
                run_effects()
                continue
            if args.scenario in ("blackwater", "load-blackwater", "clock-probe", "attack-probe", "clemency-probe"):
                from native_pair import run_native, SAVE
                if args.scenario in ("clock-probe", "attack-probe", "clemency-probe") and not args.save:
                    parser.error("The probe requires --save with a Stack Check host save stem")
                args.save = args.save or SAVE
                with (ROOT / "native.lock").open("a+b") as native_lock:
                    native_lock.seek(0)
                    msvcrt.locking(native_lock.fileno(), msvcrt.LK_NBLCK, 1)
                    run_native(args)
                continue
            if args.scenario in ("history", "suite"):
                run(args, archive=True)
            run(args)
            if args.scenario in ("controls", "suite"):
                run(args, fault="scope")
                run(args, fault="timer")


if __name__ == "__main__":
    main()
