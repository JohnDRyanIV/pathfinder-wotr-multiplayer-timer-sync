"""Bounded, local evidence for offline paired runs. Only compare closed turn windows."""
import json
import re
from pathlib import Path

from compare_mechanics import read
from paired_state import compare

ROLES = ("Host", "Client")
ERROR = re.compile(r"\[Error\]|\[FAIL\]|(?<!\w)\w+Exception\s*:|error (?:CS|MSB)\d+|UNITY_NATIVE_UNAVAILABLE")
REFERENCE = {
    "rng": "Services/MultiplayerRollProcessor.RollDice",
    "counts": "Entities/Combat/MechanicalEvents.Accept",
    "membership": "Services/GameInteraction/AreaRoundExecution",
    "buffs": "Services/GameInteraction/MechanicalComparison",
    "combat": "Services/GameInteraction/MechanicalComparison",
}


def _json(path):
    return json.loads(path.read_text(encoding="utf-8-sig")) if path.is_file() else {}


def _turns(out, result):
    host, client = (read(out / (role + ".log"), role) for role in ROLES)
    order = {key: i for i, key in enumerate(client)}
    last = -1
    aligned = []
    for key, a in host.items():
        b = client.get(key)
        if not a or not b or key[0][0] is None or order[key] <= last:
            continue
        last = order[key]
        aligned.append((a, b))

    result["windows"] = [len(aligned), len(host), len(client)]
    categories = [{event[0] for pair in aligned for event in pair[i].events} for i in (0, 1)]
    shared = categories[0] & categories[1]
    result["shared"] = sorted(shared)
    complete = bool(shared) and categories[0] == categories[1] and len(set(result["windows"])) == 1
    first = None
    for number, (a, b) in enumerate(aligned, 1):
        anchor = f"turn {number} Host.log:{a.start}-{a.end} Client.log:{b.start}-{b.end}"
        # Never order events from independent processes by wall clock.
        for role, window in zip(ROLES, (a, b)):
            for line, kind, detail in window.warnings[:2]:
                if len(result["warnings"]) < 4:
                    result["warnings"].append(f"{anchor} {role}.log:{line} {kind} {detail[:180]}")
        for event in dict.fromkeys([*a.events, *b.events]):
            kind, name = event
            if kind not in shared:
                continue
            left, right = a.events.get(event, []), b.events.get(event, [])
            mismatch = next(((i, x, j, y) for (i, x), (j, y) in zip(left, right) if x != y), None)
            if mismatch:
                i, x, j, y = mismatch
                detail = f"Host.log:{i}={str(x)[:95]} Client.log:{j}={str(y)[:95]}"
            elif len(left) != len(right):
                role, extra = ("Host", left[len(right)]) if len(left) > len(right) else ("Client", right[len(left)])
                detail = f"count {len(left)}/{len(right)}, extra {role}.log:{extra[0]}"
                if kind == "RNG":
                    kind = "counts"
            else:
                continue
            kind = kind.lower()
            rule = re.match(r"[A-Za-z]+Roll(?=:)", name)
            signature = "turn:" + kind + (":" + rule[0] if rule else "")
            first = first or signature
            if len(result["evidence"]) < 5:
                result["evidence"].append(f"{anchor} {kind} {detail} {name[:170]}")
    return first, complete


def _diagnose(out, result):
    texts = []
    for role in ROLES:
        env = _json(out / (role + "-environment.json"))
        inputs = env.get("inputs", {})
        result["versions"][role] = {k: inputs[k] for k in ("gameVersion", "assemblyCSharpSha256") if k in inputs}
        battle = env.get("battles", {})
        if env.get("startupError") or battle.get("dirty") or battle.get("failedCleanups"):
            result["errors"].append(f"{role}-environment.json startup or cleanup issue")
        if env.get("logErrors"):
            error = next(iter(env["logErrors"]))
            detail = error.get("message") if isinstance(error, dict) else str(error)
            result["errors"].append(f"{role}-environment.json logErrors[0] {str(detail)[:180]}")
        for suffix in ("-build.log", ".log", ".trace"):
            path = out / (role + suffix)
            if not path.exists():
                if suffix != "-build.log":
                    result["errors"].append(f"Missing {path.name}")
                continue
            if path.stat().st_size > (4 if suffix == ".trace" else 64) * 1024 * 1024:
                raise ValueError(f"{path.name} exceeds input limit")
            with path.open(encoding="utf-8-sig", errors="replace") as stream:
                for line, raw in enumerate(stream, 1):
                    if ERROR.search(raw):
                        result["errors"].append(f"{path.name}:{line} {raw.strip()[:220]}")
                        break
            if suffix == ".trace":
                texts.append(path.read_text(encoding="utf-8-sig", errors="replace"))

    first, complete = _turns(out, result) if all((out / f"{r}.log").exists() for r in ROLES) else (None, False)
    completed = len(texts) == 2 and all(text.rstrip().endswith("\ndone") for text in texts)
    if completed:
        diff = compare(*texts)
        if diff:
            kind = diff["kind"]
            result["evidence"].append(f"checkpoint {kind} Host.trace:{diff['host_line']} {str(diff['host'])[:150]} "
                                      f"Client.trace:{diff['client_line']} {str(diff['client'])[:150]}")
            if kind in ("assembly", "session", "stage", "area"):
                result["errors"].append("Incompatible peers or setup")
            else:
                first = first or "checkpoint:" + kind
    if result["errors"]:
        return "infrastructure", "infrastructure"
    if not completed:
        return "incomplete", "incomplete"
    if first:
        result["investigate"] = REFERENCE.get(first.split(":")[1], "docs/dev/engine-index.md")
        return "mismatch", first
    if result["warnings"]:
        return "warning", "warning"
    return ("clean", "clean") if complete else ("incomplete", "incomplete")


def report(out: Path, options: dict) -> dict:
    """Write diagnosis.json alongside raw evidence. Signatures omit volatile IDs and seeds."""
    out = Path(out)
    scenario = "sirocco" if options.get("scenario") == "sirocco" else "combat"
    command = ["python", "-B", "tools/regression/paired.py", scenario]
    for name in ("seed", "latency", "jitter", "interval", "offset"):
        if options.get(name) is not None:
            command.extend(["--" + name, str(options[name])])
    result = {"command": options.get("command") or " ".join(command), "options": options,
              "evidence": [], "warnings": [], "errors": [], "versions": {}}
    try:
        result["versions"]["mod"] = _json(out / "hashes.json")
        status, signature = _diagnose(out, result)
    except (ValueError, IndexError, KeyError, OSError) as exc:
        result["errors"].append(str(exc)[:240])
        status = signature = "infrastructure"
    result.update(status=status, signature=signature, mechanical=status == "mismatch")
    (out / "diagnosis.json").write_text(json.dumps(result, indent=2, default=str), encoding="utf-8")
    return result
