"""PID-pinned local Acture probes. Uses fresh audit profiles, never the live pair."""
from pathlib import Path
import hashlib
import json
import os
import shutil
import socket
import subprocess
import time
import threading
import concurrent.futures
from datetime import datetime

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
ROOT = REPO / "bin/acture-audit"
SRC = ROOT / "source"
PLAYERS = ("Host", "Client")
LOW = Path.home() / "AppData/LocalLow/Owlcat Games"
TEMPLATE = "WotR Acture Batch Audit 20261215_"
SAVE = "Manual_457_Blackwater__17_Sarenith__VI__4716__01_19_45"


def check(condition, reason):
    if not condition:
        raise RuntimeError(reason)


def prepare_game(role, probe_output=None):
    original = ROOT / "game"
    # Keep the executable path stable across runs. Only the profile and evidence
    # directory need to be unique. Never fall back to a new binary for a probe.
    folder = ROOT / (("compare" if probe_output else "native") + role)
    marker = folder / ".paired-copy"
    if probe_output:
        check(marker.is_file(), "Missing fixed comparison player")
    if not folder.exists():
        copy = subprocess.run(["robocopy", str(original), str(folder), "/E", "/XJ", "/XD", "Bundles",
                        "Audio", "logs", "/XF", "*.log", "/R:1", "/W:1"],
                       stdout=subprocess.DEVNULL, timeout=300, check=False)
        check(copy.returncode < 8, "Audit player copy failed")
        for name in ["Bundles", "Wrath_Data/StreamingAssets/Audio"]:
            target = (original / name).resolve()
            check(target.is_dir(), "Missing shared asset directory")
            subprocess.run(["powershell.exe", "-NoProfile", "-Command",
                            "New-Item -ItemType Junction -Path $env:PAIR_LINK -Target $env:PAIR_TARGET"],
                           env=dict(os.environ, PAIR_LINK=str(folder / name), PAIR_TARGET=str(target)),
                           check=True, stdout=subprocess.DEVNULL)
        check((folder / "Wrath.exe").is_file(), "Incomplete game copy")
        marker.write_text(role)
    check(folder.resolve() == folder and marker.read_text() == role, "Unexpected test copy")
    if probe_output:
        release = REPO / "src/WOTRMultiplayer/bin/Release/net481"
        hashes = {}
        for suffix in ("", ".Networking", ".Logging", ".Localization"):
            name = "WOTRMultiplayer" + suffix + ".dll"
            target = folder / "Mods/00_WOTRMultiplayer" / name
            check(target.resolve() == target and target.stat().st_nlink == 1, "Unexpected probe DLL")
            if os.environ.get("WOTR_PROBE_KEEP_DLLS") != "1":
                shutil.copyfile(release / name, target)
            hashes[name] = hashlib.sha256(target.read_bytes()).hexdigest()
        (probe_output / (role + "-hashes.json")).write_text(json.dumps(hashes, indent=2))
    return folder


def profile(folder, role, tag, save, stack=False, campaign=False):
    product = ("WotR Pair " + role + " " + tag).ljust(len(TEMPLATE), "_")
    check(len(product) == len(TEMPLATE), "Product name too long")
    home = LOW / product
    home.mkdir(exist_ok=False)
    shutil.copyfile(LOW / TEMPLATE / "general_settings.json", home / "general_settings.json")
    if role == "Host":
        host = "WotR Stack Check Host____________" if stack else "WotR Multiplayer Test Host_______"
        if campaign:
            host = "Pathfinder Wrath Of The Righteous"
        source = LOW / host / "Saved Games" / (save + ".zks")
        check(source.parent == LOW / host / "Saved Games" and source.is_file(),
              "Provide a save stem from the local test host")
        (home / "Saved Games").mkdir()
        shutil.copyfile(source, home / "Saved Games" / source.name)
    for name in ["app.info", "globalgamemanagers"]:
        content = (ROOT / "game/Wrath_Data" / name).read_bytes()
        check(content.count(TEMPLATE.encode()) == 1, "Unexpected original product identity")
        (folder / "Wrath_Data" / name).write_bytes(content.replace(TEMPLATE.encode(), product.encode()))
    return home

def prepare_fixture(role, folder, out, extended=False):
    fixtures = SRC / "tests/fixtures"
    project = fixtures / ("NativePair" + role)
    if not project.exists():
        project.mkdir()
        (project / ".generated").touch()
    check((project / ".generated").exists(), "Refusing to overwrite a local fixture")
    template = fixtures / "InGameTests"
    xml = (template / "InGameTests.csproj").read_text()
    xml = xml.replace("</Project>", '<ItemGroup><Reference Include="$(WotrManaged)/UnityModManager/0Harmony.dll" Private="false" /></ItemGroup></Project>')
    (project / (project.name + ".csproj")).write_text(xml)
    for file in ("MenuProbe.cs", "PairBridge.cs", "NativeLobby.cs", "NativeCommands.cs", "NativeDialog.cs",
                 "NativeAttackProbe.cs", "NativeClockProbe.cs", "NativeClockWindow.cs", "ExplorationPace.cs", "NativeServiceTrace.cs", "NativeClemencyProbe.cs", "CommandFence.cs", "CompletionBarrier.cs"):
        source = REPO / "src/WOTRMultiplayer/Entities/Combat" if file == "CompletionBarrier.cs" else HERE
        shutil.copyfile(source / file, project / file)
    shutil.copyfile(template / "PlayerTests.cs", project / "PlayerTests.cs")
    props = ["-p:WotrTestMode=ingame", "-p:WotrTestKind=tests", "-p:WotrInGameConnection=attach",
             "-p:WotrInGameStartupTimeoutSeconds=75", f"-p:WotrInGameTestTimeoutSeconds={1200 if extended else 720}"]
    args = dict(cwd=SRC, env=dict(os.environ, WrathInstallDir=str(folder), WOTR_INPUT_ROOT=str(folder)))
    with (out / "build.log").open("wb") as log:
        subprocess.run(["dotnet", "build", str(project), "-c", "Release", "-p:NuGetAudit=false", "-v:q", *props],
                       **args, stdout=log, stderr=subprocess.STDOUT, check=True, timeout=150)
    return ["dotnet", "test", str(project), "-c", "Release", "--no-build", "--no-restore", "--filter",
            "FullyQualifiedName~PairBridge", *props], args


class Player:
    def __init__(self, role, out, tag, save, probe=False, campaign=False, extended=False):
        self.role = role
        self.seq = 0
        self.out = out / role
        self.out.mkdir()
        self.folder = prepare_game(role, out if probe else None)
        self.home = profile(self.folder, role, tag, save, stack=probe, campaign=campaign)
        self.test, self.params = prepare_fixture(role, self.folder, self.out, extended)
        if extended:
            self.params["env"]["WOTR_PAIR_EXTENDED"] = "1"
        self.proc = self.runner = None
        self.log = self.out / "unity.log"
        self.logs = self.folder / "Mods/00_WOTRMultiplayer/logs"
        self.offsets = {f.name: f.stat().st_size for f in self.logs.glob("*.log")}

    def launch(self):
        env = dict(self.params["env"], WOTR_PAIR_DIR=str(self.out), WOTR_PAIR_HOME=self.home.name,
                   WOTR_TRACE_MECHANICS="1", WOTR_TRACE_DELAYS="1", WOTR_TRACE_AOO="1")
        self.proc = subprocess.Popen([str(self.folder / "Wrath.exe"), "-batchmode", "-nographics",
                                      "-noaudio", "-logFile", str(self.log)], cwd=self.folder, env=env,
                                     creationflags=subprocess.CREATE_NO_WINDOW)
        print(self.role, self.proc.pid, self.home.name, flush=True)

    def wait(self, predicate, limit, phase):
        until = time.monotonic() + limit
        while not predicate():
            check(self.proc.poll() is None, f"{self.role} Unity exited during {phase}")
            if self.params["env"].get("WOTR_PAIR_SINGLE")=="1" and self.log.exists():
                with self.log.open("rb") as log:
                    log.seek(max(0,self.log.stat().st_size - 8192))
                    check(b"Rethrow as LoadGameException" not in log.read(), "Native save load failed")
            check(not self.runner or self.runner.poll() is None, f"{self.role} test stopped during {phase}")
            check(time.monotonic() < until, f"{self.role} timeout during {phase}")
            time.sleep(.05)

    def attach(self, warmup=9, diagnose_startup=False):
        start = time.monotonic()
        def startup():
            contents = self.log.read_bytes() if self.log.exists() else b""
            if b"Locale has been configured" in contents:
                return True
            if diagnose_startup and time.monotonic()-start >= 50 and b"Audit frame running" in contents:
                (self.out / "startup-diagnostic").touch()
                return True
            return False
        self.wait(startup, 140, "startup")
        time.sleep(warmup)
        with (self.out / "attach.log").open("wb") as log:
            self.runner = subprocess.Popen([*self.test, f"-p:WotrInGamePid={self.proc.pid}"], **self.params,
                                           stdout=log, stderr=subprocess.STDOUT)
        self.wait(lambda: (self.out / "online").exists(), 100, "menu")

    def send(self, *parts, limit=70):
        self.seq += 1
        path = self.out / str(self.seq)
        request = "\t".join(map(str, parts))
        path.with_suffix(".tmp").write_text(request)
        path.with_suffix(".tmp").rename(path.with_suffix(".cmd"))
        if request == "exit":
            return
        result = path.with_suffix(".reply")
        self.wait(result.exists, limit, request)
        for attempt in range(30):
            try:
                frame, answer = result.read_text(encoding="utf-8-sig").split("\t", 1)
                break
            except PermissionError:
                if attempt == 29:
                    raise
                time.sleep(.01)
        with (self.out / "actions.jsonl").open("a", encoding="utf8") as f:
            print(json.dumps([time.monotonic(), frame, request, answer]), file=f)
        check(not answer.startswith("error="), self.role + " " + request + " " + answer)
        return answer

    def close(self):
        if self.proc is None:
            return
        if self.runner and self.runner.poll() is None:
            try:
                self.send("exit")
                self.runner.wait(timeout=12)
            except subprocess.TimeoutExpired:
                self.runner.terminate()
        if self.proc.poll() is None:
            self.proc.terminate()
            self.proc.wait(timeout=15)
        for file in self.logs.glob("*.log"):
            with file.open("rb") as source, (self.out / file.name).open("wb") as dest:
                source.seek(self.offsets.get(file.name, 0))
                shutil.copyfileobj(source, dest)


def state(line):
    return dict(field.split("=", 1) for field in line.split() if "=" in field)


def poll(who, command, predicate, seconds):
    deadline = time.monotonic() + seconds
    while True:
        answer = who.send(command)
        data = state(answer)
        if predicate(data):
            return data
        check(time.monotonic() < deadline, who.role + " waiting for " + command + " " + answer)
        time.sleep(.35)


def start(host, client, args, out, executor):
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        port = sock.getsockname()[1]
    print("Creating lobby", host.send("host", args.save, port), flush=True)
    info = poll(host, "lobby", lambda s: int(s.get("port", "0")) > 0, 25)
    print(info, flush=True)
    print("Joining", client.send("client", info["port"]), flush=True)
    poll(client, "lobby", lambda s: s.get("players") == "2" and s.get("controls") == "1", 30)
    client.send("ready")
    poll(host, "lobby", lambda s: s.get("ready") == "1", 25)
    if getattr(args,"gate_load",False):
        for p in (host, client):
            command(p, "gate-load")
    print("Loading", host.send("start"), flush=True)
    def loaded(s):
        return (s.get("stage") == "Playing" and s.get("area","-") != "-" and
                s.get("loading") == "0" and s["area"] == s.get("native") and
                s.get("pause") == "0" and s.get("instance", "0") != "0")
    reports = [executor.submit(poll, player, "lobby", loaded, 160) for player in (host, client)]
    a, b = [f.result() for f in reports]
    print("Loaded", a, b, flush=True)
    host_save = host.home / "Saved Games" / (args.save + ".zks")
    client_save = client.home / "Multiplayer/Saved Games/latest received save.zks"
    hashes = [hashlib.sha256(s.read_bytes()).hexdigest() for s in [host_save, client_save]]
    check(hashes[0] == hashes[1], "Received save differs from source")
    (out / "load.json").write_text(json.dumps(dict(host=a, client=b, sha256=hashes[0]), indent=2))
    check(a["role"] == "Host" and b["role"] == "Client" and a["player"] != b["player"], "Roles")
    for key in ("area", "seed", "instance", "native", "save", "session"):
        check(a[key] == b[key], "Area mismatch " + key)
    for p in (host, client):
        print(p.role, p.send("status"), flush=True)
        p.send("units")


def command(player, *parts):
    line = player.send(*parts)
    values = state(line)
    check(values.get("ok") == "1", player.role + " " + str(parts) + ": " + line)
    return values


def approach(player):
    # Reuse the party waypoints from the recorded Blackwater approach at 02:47:05.
    moves = json.loads((HERE / "blackwater.json").read_text())
    party = command(player, "discover")["party"].split(",")
    check(all(uid in party for uid in moves["approach"]), "Wrong party or ownership for Blackwater")
    for uid, point in moves["approach"].items():
        command(player, "approach", uid, *point)
    deadline = time.monotonic() + 55
    sent = set()
    while time.monotonic() < deadline:
        if command(player, "status")["combat"] == "1":
            return
        dialog = command(player, "dialog")
        if dialog.get("ready") == "1" and dialog["cue"] not in sent:
            print("Dialog", command(player, "advance"), flush=True)
            sent.add(dialog["cue"])
        time.sleep(.35)
    command(player, "snapshot")
    raise TimeoutError("Check approach, dialog witnesses and combat state")


def submit_turn(player, parts, token, scripted):
    # NativeCommands rejects both cases before dispatch. Never retry a
    # submitted action, an unknown reply or a scripted command on a new turn.
    line = player.send(*parts, "token="+token)
    if not scripted and line in ("ok=0\treason=turn unavailable", "ok=0\treason=stale turn"):
        return False
    check(state(line).get("ok")=="1", player.role+" "+str(parts)+": "+line)
    return True


def combat(players, args, out, executor):
    """One action per observed ownership token, with a later native confirmation."""
    plan = json.loads(args.actions.read_text()) if args.actions else []
    check(isinstance(plan, list), "Expected JSON array of actions")
    entered = False
    attempted = set()
    started = time.monotonic()
    last_change = started
    last_turn = None
    pending = None
    quiet = None
    actions = 0
    index = 0
    limit = getattr(args, "combat_limit", 420)
    while time.monotonic() - started < limit:
        states = list(executor.map(lambda p: command(p, "status"), players))
        now = time.monotonic()
        if any(s.get("mode")=="GameOver" for s in states):
            if all(s.get("mode")=="GameOver" for s in states):
                (out / "game-over").touch()
                raise RuntimeError("Both players reached GameOver")
            check(now-last_change < 55, "One-sided GameOver")
            time.sleep(.2)
            continue
        if all(s["combat"] == "0" for s in states):
            if entered:
                quiet = quiet or now
                if now - quiet > 3:
                    check(index == len(plan), "Battle ended before scripted actions")
                    check(actions > 0, "No observed player action")
                    for player in players:
                        command(player, "snapshot")
                    print("Combat ended on both players, submissions", actions, flush=True)
                    return
            elif "engage" not in attempted:
                if states[0]["paused"] == "1":
                    if "unpause" not in attempted:
                        command(players[0], "unpause")
                        attempted.add("unpause")
                else:
                    discovery = command(players[0], "discover")
                    if discovery.get("source") and discovery.get("target"):
                        command(players[0], "engage", discovery["source"], discovery["target"])
                        attempted.add("engage")
            check(now - started < 45 or entered, "No combat. Inspect discover and status")
            time.sleep(.4)
            continue
        quiet = None
        if all(s["combat"] == "1" for s in states):
            entered = True
        check(now - last_change < 55, "Stalled turn " + str(states))
        if not entered or len({(s["round"],s["turn"]) for s in states}) != 1:
            time.sleep(.2)
            continue
        turn = (states[0]["round"], states[0]["turn"])
        if turn != last_turn:
            last_turn, last_change, pending = turn, now, None
        owners = [(p,s) for p,s in zip(players,states) if s["ready"] == "1"]
        check(len(owners) <= 1, "Duplicate local ownership " + str(turn))
        if not owners:
            time.sleep(.15)
            continue
        player, s = owners[0]
        token = s["token"]
        key = (player.role, token)
        if pending:
            if pending[0] == "end" or now - pending[1] < 1.2:
                time.sleep(.15)
                continue
            check(not s["busy"] == "1", "Busy while ready")
        scripted = key not in attempted and index < len(plan)
        if key not in attempted:
            for side in players:
                command(side, "snapshot")
            command(player, "abilities")
            if index < len(plan):
                action = plan[index]
                check(action["owner"] == player.role, "Script owner mismatch")
                if "unit" in action:
                    check(action["unit"] == s["turn"], "Unexpected actor")
                parts = action["command"]
                check(isinstance(parts,list) and parts and parts[0] in
                      ("attack","move","end","accelerate","cast"), "Unsupported action")
            else:
                parts = ["attack","nearest"] if s["canattack"] == "1" else ["end"]
        else:
            parts = ["end"]
        if not submit_turn(player, parts, token, scripted):
            time.sleep(.15)
            continue
        attempted.add(key)
        if scripted:
            index += 1
        pending = parts[0], now
        actions += 1
        print("Command", player.role, turn, parts, flush=True)
        time.sleep(.25)
    raise TimeoutError(f"Combat exceeded {limit}s")


def check_recipient(lines, hit, spawned):
    rows = []
    for line in lines:
        _, marker, detail = line.partition("Clemency recipient Stage=")
        if marker and "Unit=2CE969 " in detail:
            rows.append(state("stage=" + detail))
    stages = [r["stage"] for r in rows]
    check(stages[:6] == ["before", "threshold", "after"] * 2, f"Unexpected damage callbacks {stages}")
    check(all(r["Source"] == "388F1" and r["Caster"] == hit["caster"] and r["Diehard"] == "True"
              and r["LastStandEffect"] == r["Exclusion"] == "null"
              and r["Effect"] == rows[0]["Effect"] != "null" for r in rows[:6]), "Different ring eligibility")
    check(int(rows[0]["HP"]) + int(rows[0]["Temp"]) == int(rows[1]["Result"]) + 1
          and rows[1]["HP"] == rows[3]["HP"] == "1" and rows[1]["Crossing"] == "False"
          and rows[1]["Temp"] == rows[4]["Temp"] == rows[4]["HP"] == "0"
          and rows[4]["Result"] == "1" and rows[4]["Crossing"] == "True", "Different HP transition")
    check(all(r["LastStand"] == r["OnSpawn"] == "null" for r in rows[:5])
          and rows[5]["LastStand"] == hit["stand"] and rows[5]["OnSpawn"] == hit["marker"],
          "Unexpected ring application")
    check("laststand-deactivate" in stages and spawned["marker"] not in ("-", hit["marker"])
          and rows[stages.index("laststand-deactivate")]["OnSpawn"] == spawned["marker"],
          "Missing marker replacement")
    return rows[0]["Effect"]


def check_spider_lifecycle(lines, caster, unit, lifetime):
    # Membership alone cannot distinguish disposal, a vanished view and expiry.
    stages = []
    for line in lines:
        _, marker, detail = line.partition("Clemency spider Stage=")
        if not marker:
            continue
        row = state("stage=" + detail)
        if row["Unit"] != unit:
            continue
        stage = row["stage"]
        if stage == "spawn":
            check(row["Initiator"] == caster and row["Left"] == "00:00:18", "Unexpected spawn source or duration")
        elif stage in ("remove", "deactivate"):
            if row["Buff"] != "lifetime":
                continue
            check(row["Left"] == "00:00:00", "Premature lifetime removal")
        elif stage != "dispose":
            continue
        if stage != "dispose":
            check(row["Id"] == lifetime, "Different lifetime instance")
        stages.append(stage)
    check(stages == ["spawn", "remove", "deactivate", "dispose"], f"Unexpected spider lifecycle {stages}")


def probe_clemency(player):
    hit = state(player.send("ring-hit"))
    print(player.role, "threshold", hit, flush=True)
    check(hit["hp"] == "0" and hit["temp"] == "0" and hit["caster"] != "-" and hit["stand"] != "-" and hit["marker"] != "-"
          and hit["ticks"] == "60000000" and hit["spider"] == "-", "Unexpected ring threshold")
    spawned = poll(player, "ring-status", lambda s: s["spider"] != "-", 35)
    print(player.role, "spawn", spawned, flush=True)
    check(spawned["stand"] == "-" and spawned["lifetime"] != "-" and 0 < int(spawned["left"]) <= 180000000,
          "Unexpected spider lifetime")
    ended = poll(player, "ring-status", lambda s: s["spider"] == "-", 55)
    print(player.role, "end", ended, flush=True)
    return hit, spawned, ended


def sample_clocks(players, executor, out):
    samples = []
    def take(label, rates, duration, stalls):
        def one(i):
            row = state(players[i].send("clock-probe", rates[i], duration, stalls[i]))
            check(row.get("ok") == "1" and int(row["frames"]) > 0, "No frames")
            return row
        pair = list(executor.map(one, (0, 1)))
        samples.append(dict(label=label, peers=pair))
        (out / "native-clock.json").write_text(json.dumps(samples, indent=2))
        print(label, [p["gameMs"] for p in pair], flush=True)
    for cycle in range(2):
        for paused in ("1", "0"):
            players[0 if paused == "1" else 1].send("clock-pause")
            for player in players:
                poll(player, "status", lambda s: s["paused"] == paused, 10)
            take(("pause" if paused == "1" else "resume") + str(cycle), (60, 15), 1700, (0, 0))

    take("steady", (60, 60), 12000, (0, 0))
    take("split", (60, 15), 12000, (0, 0))
    take("host-stall", (60, 15), 4000, (700, 0))
    take("client-stall", (60, 15), 4000, (0, 700))


def bounded_clock(players, executor, out):
    windows = list(executor.map(lambda p: state(p.send("clock-window")), players))
    (out / "window.json").write_text(json.dumps(windows, indent=2))
    print("bounded", windows, flush=True)
    for peer in windows:
        check(peer["ticks"] == "120" and peer["ms"] == "3960" and int(peer["wait"]) > 0,
              "Unexpected bounded clock")


def run_native(args):
    tag = datetime.now().strftime("%y%m%d%H%M%S")
    out = ROOT / "runs" / ("unity-" + tag)
    out.mkdir(parents=True)
    print("Evidence", out, flush=True)
    clocks = getattr(args, "scenario", "") == "clock-probe"
    ring = clocks or getattr(args, "scenario", "") == "clemency-probe"
    probe = ring or getattr(args, "scenario", "") == "attack-probe"
    players = []
    try:
        for role in PLAYERS:
            players.append(Player(role, out, tag, args.save, probe))
            if ring:
                players[-1].params["env"]["WOTR_PAIR_CLEMENCY"] = "1"
                if clocks:
                    players[-1].params["env"]["WOTR_PAIR_SUMMON_EDGE"] = "1"
        if probe:
            check((out / "Host-hashes.json").read_bytes() == (out / "Client-hashes.json").read_bytes(),
                  "Different mod assemblies")
        with concurrent.futures.ThreadPoolExecutor(6) as executor:
            # Still serialize discovery and attachment. Minimize the time
            # spent idle at the menu during the extended clock experiment.
            if clocks:
                for player in players:
                    player.launch()
            for player in players:
                if not clocks:
                    player.launch()
                player.attach()
            start(*players, args, out, executor)
            window_failure = None
            if clocks:
                try:
                    bounded_clock(players, executor, out)
                except Exception as exc:
                    window_failure = exc
                    (out / "window-failure.txt").write_text(str(exc))
                    print("Clock trial failed", exc, flush=True)
                sample_clocks(players, executor, out)
            if ring:
                host, client = executor.map(probe_clemency, players)
                if clocks:
                    for row in (host[-1], client[-1]):
                        check(row["edge"] == "1" and int(row["expired"]) >= int(row["due"])
                              and row["beforeCombat"] == row["afterCombat"] == "False", "Invalid summon edge")
                for stage, fields in enumerate((("damage", "caster", "stand", "marker"), ("spider", "lifetime", "marker"), ("hp",))):
                    for key in fields:
                        check(host[stage][key] == client[stage][key], "Mismatch in " + key)
                if window_failure is not None:
                    raise window_failure
            elif probe:
                def sample_frames(player):
                    rate = 60 if player.role == "Host" else 15
                    row = state(player.send("sample-frames\t" + str(rate)))
                    check(int(row["frames"]) > 0 and int(row["ms"]) >= 1000, "Frame sample")
                    print(player.role, "frame sample", row, flush=True)
                list(executor.map(sample_frames, players))
                for player in players:
                    result = state(player.send("attack-probe"))
                    print(player.role, result, flush=True)
                    check(all(result.get(k) == "1" for k in ("ok", "control", "originalEmpty", "interrupted", "moveInstalled", "held", "delayed", "released"))
                          and result.get("result") == "Interrupt", "Unexpected native replacement behavior")
            if getattr(args, "scenario", "") == "blackwater":
                if args.save == SAVE:
                    approach(players[0])
                combat(players, args, out, executor)
    finally:
        with concurrent.futures.ThreadPoolExecutor(2) as executor:
            list(executor.map(lambda p: p.close(), players))
    if ring:
        parents = []
        for player in players:
            with player.log.open(encoding="utf-8-sig", errors="replace") as lines:
                check_spider_lifecycle(lines, host[0]["caster"], host[1]["spider"], host[1]["lifetime"])
                lines.seek(0)
                parents.append(check_recipient(lines, host[0], host[1]))
        check(parents[0] == parents[1], "Different aura parents")


if __name__ == "__main__":
    import argparse
    parser = argparse.ArgumentParser()
    parser.add_argument("--save", default=SAVE)
    run_native(parser.parse_args())
