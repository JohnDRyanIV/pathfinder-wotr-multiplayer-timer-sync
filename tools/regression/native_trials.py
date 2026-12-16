"""Isolated same-PC clock and encounter trials using the existing comparison pair."""
import argparse
import concurrent.futures
from contextlib import contextmanager
from datetime import datetime
import hashlib
import json
import os
import re
from pathlib import Path
import shutil
import subprocess
import sys
import time

import native_pair as pair

ROOT = pair.ROOT
DLLS = ["WOTRMultiplayer" + suffix + ".dll" for suffix in ("", ".Networking", ".Logging", ".Localization")]
MOD = Path("Mods/00_WOTRMultiplayer")
FLAGS = ("EXIT", "COMPLETION", "SETTLE", "CLOCK", "PREPARE", "OVERDUE")


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def freeze():
    folder = ROOT / ("frozen-" + datetime.now().strftime("%Y%m%d-%H%M%S"))
    folder.mkdir()
    for name in DLLS:
        shutil.copyfile(pair.REPO / "src/WOTRMultiplayer/bin/Release/net481" / name, folder / name)
    hashes = {name: digest(folder / name) for name in DLLS}
    (folder / "candidate.json").write_text(json.dumps(hashes, indent=2))
    print(folder.name, hashes, flush=True)


@contextmanager
def stage(out, frozen):
    # Only change the marked disposable players. Restore their prior bytes even
    # if preparation, attachment or an assertion fails. Never touch a live mod.
    changes = []
    try:
        for role in pair.PLAYERS:
            game = ROOT / ("compare" + role)
            pair.check(game.resolve() == game and (game / ".paired-copy").read_text() == role, "Wrong player")
            for name in [Path("Wrath_Data/app.info"), Path("Wrath_Data/globalgamemanagers")] + (
                    [MOD / f for f in DLLS] if frozen else []):
                dest = game / name
                pair.check(dest.resolve() == dest and dest.stat().st_nlink == 1, "Shared file")
                backup = out / (role + "-original") / name
                backup.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(dest, backup)
                changes.append((dest, backup))
                if dest.suffix == ".dll":
                    shutil.copyfile(frozen / name.name, dest)
        yield
    finally:
        for dest, backup in reversed(changes):
            shutil.copy2(backup, dest)
            pair.check(digest(backup) == digest(dest), "Restore failure")
        (out / "restored").touch()


def single(args):
    """No multiplayer mod. Attach the existing test bridge to the disposable host only."""
    tag = datetime.now().strftime("%y%m%d%H%M%S")
    out = ROOT / "runs" / ("single-" + tag)
    out.mkdir()
    print("Evidence", out, flush=True)
    (out/"trial.json").write_text(json.dumps(vars(args), default=str, indent=2))
    os.environ["WOTR_PROBE_KEEP_DLLS"] = "1"
    with stage(out, None):
        player = pair.Player("Host", out, tag, args.save, True, campaign=args.campaign)
        config = player.folder / "Wrath_Data/Managed/UnityModManager/Params.xml"
        pair.check(config.resolve()==config and config.stat().st_nlink == 1, "Shared player configuration")
        original = config.read_bytes()
        enabled = b'<Mod Id="WOTRMultiplayer" Enabled="true">'
        pair.check(original.count(enabled)==1, "Unexpected mod settings")
        (out/"original-params.xml").write_bytes(original)
        player.params["env"]["WOTR_PAIR_SINGLE"] = "1"
        player.params["env"]["WOTR_OBSERVE_OPENING"] = str(int(args.observe_opening))
        try:
            config.write_bytes(original.replace(enabled, enabled.replace(b"true", b"false")))
            player.launch()
            player.attach(warmup=4, diagnose_startup=True)
            result = player.send("single-control", args.save, args.fps, limit=190)
            print(result, flush=True)
            pair.check(result.startswith("ok=1") and "Main: Loading mod." not in player.log.read_text(errors="replace"),
                       "Not a passive single-player control")
            (out/"completed").touch()
        finally:
            try:
                player.close()
            finally:
                config.write_bytes(original)
                pair.check(config.read_bytes()==original, "Restore failure")


def matrix(players, pool, out, args):
    results = []
    if args.prime_areas or args.ready_areas:
        operation = "ready-areas" if args.ready_areas else "prime-areas"
        replies = list(pool.map(lambda p:pair.command(p,operation), players))
        print("Initialization", replies, flush=True)
        if args.ready_areas:
            pair.check(replies[0]["cycle"] == replies[1]["cycle"] and
                       (out/"Host"/"area-ready.txt").read_bytes() == (out/"Client"/"area-ready.txt").read_bytes(),
                       "Mismatched native area readiness")
    rates = [(60,15),(15,60),(15,15),(60,30),(60,60),(-1,-1)]
    modes = ("sustained",) if args.sustained else ("paced","raw","bounded")
    if args.rate:
        rates = [r for r in rates if "%s/%s" % r in args.rate]
        pair.check(len(rates) == len(args.rate), "Unknown or duplicate rate")
    for index, (host, client, mode) in enumerate((h,c,m) for h,c in rates for m in modes):
        def run(i):
            return pair.state(players[i].send("clock-trial", mode, (host, client)[i], index,
                                              args.stall if i else 0))
        rows = list(pool.map(run, (0,1)))
        game = [float(r["gameMs" if mode == "raw" else "ms"]) for r in rows]
        wall = [float(r["ms" if mode == "raw" else "wall"]) for r in rows]
        speed = round(min(game) * 100 / max(wall), 2)
        markers = list(out.glob(f"window-{index}-*"))
        results.append(dict(rate=[host,client], mode=mode, game=game, wall=wall, speed=speed,
                            gap=abs(game[0]-game[1]), peers=rows, marker_count=len(markers),
                            marker_bytes=sum(p.stat().st_size for p in markers)))
        (out / "native-matrix.json").write_text(json.dumps(results, indent=2))
        print(host, client, mode, game, wall, speed, flush=True)
        if mode != "raw":
            target, ticks = {"sustained":(12000,156), "paced":(3960,52), "bounded":(3960,120)}[mode]
            pair.check(game == [target,target], "Mismatched service")
            pair.check(all(int(r["ticks"]) == ticks for r in rows), "Missing steps")


def encounter(players, pool, out, args):
    def both(action):
        return list(pool.map(lambda p: pair.command(p, action), players))
    both("watch-begin")
    try:
        start = time.monotonic()
        while True:
            both("snapshot")
            states = both("status")
            if any(s["combat"] == "1" for s in states) or time.monotonic()-start >= args.explore:
                break
            time.sleep(1)
            both("watch-sample")
        if args.approach and all(s["combat"] == "0" for s in states):
            host = players[0]
            if states[0]["paused"] == "1":
                pair.command(host, "unpause")
            info = pair.command(host, "discover")
            if not info.get("target"):
                party = info["party"].split(",")
                units = [u.split("|") for u in pair.command(host, "units")["units"].split(";")]
                ready = [u for u in units if u[0] in party and int(u[2]) > 0 and u[4] == "0"]
                pair.check(ready, "No local actor for approach")
                import math
                source = min(ready, key=lambda u: math.dist(map(float,u[5].split(",")), args.approach))
                pair.command(host, "approach", source[0], *args.approach)
        pair.combat(players, args, out, pool)
    finally:
        for p in players:
            if p.proc.poll() is None:
                try:
                    p.send("watch-sample", limit=5)
                    p.send("snapshot", limit=5)
                except Exception as exc:
                    print("Final sample failed", p.role, exc)


def seed_inputs(source, save_digest):
    load = json.loads((source/"load.json").read_text())
    pair.check(load["sha256"] == save_digest, "Seed source save differs")
    seeds = []
    for key in ("session", "save", "seed"):
        pair.check(load["host"][key] == load["client"][key], "Different initial seeds")
        seeds.append(int(load["host"][key]))
    turns = []
    with (source/"Host"/"unity.log").open(encoding="utf-8-sig",errors="replace") as stream:
        for line in stream:
            if match := re.search(r"Sending NotifyCombatInitializationRequired\. CombatSeed=(-?\d+)",line):
                seeds.append(int(match[1]))
            if match := re.search(r"Sending NotifyCombatTurnStarted\. UnitId=([^,]+), Round=(\d+), Seed=(-?\d+)",line):
                turns.append(match.groups())
                seeds.append(int(match[3]))
    pair.check(len(seeds)==4+len(turns) and turns, "Require one observed combat with recorded turn starts")
    return seeds, turns


def run(args):
    tag = datetime.now().strftime("%y%m%d%H%M%S")
    out = ROOT / "runs" / ("unity-" + tag)
    out.mkdir()
    print("Evidence", out, flush=True)
    (out / "trial.json").write_text(json.dumps(vars(args), default=str, indent=2))
    frozen = None
    if args.frozen:
        frozen = ROOT / args.frozen
        pair.check(frozen.resolve().parent == ROOT and frozen.name.startswith("frozen-"), "Wrong freeze")
        expected = json.loads((frozen / "candidate.json").read_text())
        pair.check(expected == {n:digest(frozen/n) for n in DLLS}, "Modified candidate")
    os.environ["WOTR_PROBE_KEEP_DLLS"] = "1"
    players = []
    with stage(out, frozen), concurrent.futures.ThreadPoolExecutor(6) as pool:
        try:
            for role in pair.PLAYERS:
                player = pair.Player(role, out, tag, args.save, True, campaign=args.campaign,
                                     extended=args.mode == "encounter" and args.combat_limit > 540)
                players.append(player)
                if args.seed_source and role=="Host":
                    source = ROOT/"runs"/args.seed_source
                    digest_save = digest(player.home/"Saved Games"/(args.save+".zks"))
                    seeds, turns = seed_inputs(source, digest_save)
                    (player.out/"seeds.txt").write_text("".join(str(i)+"\n" for i in seeds))
                    (out/"expected-turns.json").write_text(json.dumps(turns))
                    player.params["env"]["WOTR_PAIR_SEEDS"] = "1"
                player.params["env"]["WOTR_EXPERIMENT_DISENGAGE"] = str(int(args.preserve_disengage))
                player.params["env"]["WOTR_TRACE_RESOLUTION"] = "1"
                player.params["env"]["WOTR_TRACE_ATTACKS"] = "1"
                player.params["env"]["WOTR_EXPERIMENT_GROUP_PLACEMENT"] = str(int(args.group_placement))
                player.params["env"]["WOTR_EXPERIMENT_SUMMON_PLACEMENT"] = str(int(args.summon_placement))
                player.params["env"]["WOTR_EXPERIMENT_OPENING_HEALTH"] = str(int(args.opening_health))
                player.params["env"]["WOTR_EXPERIMENT_PET_PLACEMENT"] = str(int(args.pet_placement))
                player.params["env"]["WOTR_EXPERIMENT_ZONE_ENTRY"] = str(int(args.zone_entry))
                player.params["env"]["WOTR_EXPERIMENT_END_HANDS"] = str(int(args.end_hands))
                player.params["env"]["WOTR_EXPERIMENT_RETIRED_EDGES"] = str(int(args.retired_edges))
                player.params["env"]["WOTR_PAIR_SUMMON_SCAN"] = str(int(args.summon_scan))
                player.params["env"]["WOTR_EXPERIMENT_AREA_MOVEMENT"] = str(int(args.area_movement))
                player.params["env"]["WOTR_EXPERIMENT_OPENING_EFFECTS"] = str(int(args.opening_effects))
                player.params["env"]["WOTR_EXPERIMENT_SHARED_DAMAGE"] = str(int(args.shared_damage))
                player.params["env"]["WOTR_EXPERIMENT_COMMON_FIRST"] = str(int(args.common_first))
                player.params["env"]["WOTR_EXPERIMENT_RETIRE_TURN"] = "0"
                player.params["env"]["WOTR_PAIR_AREA_STEPS"] = str(int(args.area_steps))
                for flag in FLAGS:
                    player.params["env"]["WOTR_EXPERIMENT_"+flag] = str(int(bool(frozen) and flag not in args.disable))
            pair.check((out/"Host-hashes.json").read_bytes() == (out/"Client-hashes.json").read_bytes(), "Different builds")
            if frozen:
                pair.check(json.loads((out/"Host-hashes.json").read_text()) == expected, "Staging failure")
            for p in players:
                if frozen and p is players[1]:
                    time.sleep(5)
                p.launch()
                if not frozen:
                    p.attach(warmup=3, diagnose_startup=True)
            if frozen:
                for p in players:
                    p.attach(warmup=3, diagnose_startup=True)
            pair.start(*players, args, out, pool)
            (matrix if args.mode == "matrix" else encounter)(players, pool, out, args)
            (out / "completed").touch()
        finally:
            if args.gate_load:
                for p in players:
                    if p.proc and p.proc.poll() is None and (p.out/"online").exists():
                        try:
                            p.send("release-load", limit=4)
                        except Exception as exc:
                            print("Gate cleanup during process exit", exc)
            list(pool.map(lambda p:p.close(), players))
    if args.gate_load:
        import native_trial_report as audit
        trace = audit.run(out)
        audit.verify_gated(trace["observations"],trace["initialization"])
        (out / "verified-service").touch()
    if args.mode == "encounter":
        with (out / "comparison.log").open("w") as report:
            result = subprocess.run([sys.executable,"-B",str(pair.HERE/"compare_mechanics.py"),
                                     *(str(p.log) for p in players)], stdout=report,stderr=subprocess.STDOUT)
        pair.check(result.returncode == 0, "Review comparison.log")


if __name__ == "__main__":
    import msvcrt
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=["freeze","matrix","encounter","single"])
    parser.add_argument("--fps", type=int, choices=[15,30,60], default=60)
    parser.add_argument("--save")
    parser.add_argument("--campaign", action="store_true")
    parser.add_argument("--frozen")
    parser.add_argument("--disable", nargs="+", choices=FLAGS, default=[])
    parser.add_argument("--seed-source")
    parser.add_argument("--actions", type=Path)
    parser.add_argument("--approach", nargs=3, type=float, metavar=("X","Y","Z"))
    parser.add_argument("--combat-limit", type=int, choices=range(1,961), metavar="SECONDS", default=420)
    parser.add_argument("--explore", type=int, default=15)
    parser.add_argument("--group-placement", action="store_true")
    parser.add_argument("--summon-placement", action="store_true")
    parser.add_argument("--opening-health", action="store_true")
    parser.add_argument("--pet-placement", action="store_true")
    parser.add_argument("--zone-entry", action="store_true")
    parser.add_argument("--end-hands", action="store_true")
    parser.add_argument("--retired-edges", action="store_true")
    parser.add_argument("--observe-opening", action="store_true", help="Passive single-player opening controller sample")
    parser.add_argument("--summon-scan", action="store_true", help="Disposable controller budget experiment after combat summons")
    parser.add_argument("--area-movement", action="store_true")
    parser.add_argument("--opening-effects", action="store_true")
    parser.add_argument("--shared-damage", action="store_true")
    parser.add_argument("--common-first", action="store_true")
    parser.add_argument("--preserve-disengage", action="store_true")
    parser.add_argument("--ready-areas", action="store_true")
    parser.add_argument("--prime-areas", action="store_true")
    parser.add_argument("--area-steps", action="store_true")
    parser.add_argument("--gate-load", action="store_true")
    parser.add_argument("--sustained", action="store_true")
    parser.add_argument("--rate", nargs="+")
    parser.add_argument("--stall", type=int, default=0)
    args = parser.parse_args()
    if args.observe_opening and args.mode != "single":
        parser.error("--observe-opening is only for a passive single-player control")
    if args.seed_source and (args.mode!="encounter" or not re.fullmatch(r"unity-\d{12}",args.seed_source)):
        parser.error("--seed-source needs a recorded native encounter folder name")
    if args.pet_placement and (not args.frozen or args.mode not in ("encounter", "matrix")):
        parser.error("Pet placement requires a frozen encounter or matrix")
    if (args.group_placement or args.opening_health or args.summon_placement or args.zone_entry or args.end_hands or args.retired_edges or args.summon_scan or args.area_movement or args.opening_effects or args.shared_damage or args.common_first or args.preserve_disengage) and (not args.frozen or args.mode!="encounter"):
        parser.error("Combat experiment requires a frozen encounter")
    if args.ready_areas and (args.prime_areas or not args.area_steps):
        parser.error("--ready-areas requires --area-steps and excludes --prime-areas")
    if args.prime_areas and not args.area_steps:
        parser.error("--prime-areas requires --area-steps")
    if args.area_steps and not args.gate_load:
        parser.error("--area-steps requires --gate-load")
    if args.gate_load and (args.mode != "matrix" or not args.sustained):
        parser.error("--gate-load requires matrix --sustained")
    if args.mode == "freeze":
        freeze()
    else:
        pair.check(args.save and Path(args.save).name == args.save, "Expected save stem")
        with (ROOT / "native.lock").open("a+b") as lock:
            lock.seek(0)
            msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
            if args.mode == "single":
                pair.check(not (args.frozen or args.gate_load or args.disable), "No multiplayer switches in single control")
                single(args)
            else:
                run(args)
