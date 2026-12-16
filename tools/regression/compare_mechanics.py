"""Find the first observed differences between completed turn windows in paired mod logs."""
import argparse
import re
from collections import Counter, defaultdict
from dataclasses import dataclass, field
from pathlib import Path

if __package__:
    from .compare_effects import ROLL
else:
    from compare_effects import ROLL

AREA = re.compile(r"Area seed has been set\. Instance=(-?\d+), Seed=(-?\d+)")
TURN = re.compile(r"Turn start is allowed\..*?TurnUnitId=([^,]+), TurnSeed=(-?\d+)")
SEED = re.compile(r"\bCombatTurnSeed=(-?\d+)")
ROUND = re.compile(r"(Host|Client) round\. (?:Boundary=\d+, )?Sequence=(\d+), Effect=([^,]+), Targets=(.*)")
SPIDER = re.compile(r"Clemency spider Stage=(spawn|death|dispose|remove|deactivate) Unit=(\S+)")
RULE_ENTRY = re.compile(r"Attack trace Stage=rule Unit=(\S+) Index=(\d+) .*?\bTarget=(\S+)")
DECISION = re.compile(r"(Sending|Processing) NotifyFullAttackDecision\. .*?\bUnitId=(\S+), Command=(\d+), Index=(\d+), TargetId=(\S+), Stop=(\w+)")
APPROVED = re.compile(r"Full attack decision\. Unit=(\S+) Command=(\d+) Index=(\d+) Target=(\S+) Stop=false")
WARNINGS = {
    "Missing area target.": "membership",
    "Skipped missing, ended or incompatible area.": "lifecycle",
    "Area replay did not enumerate targets.": "counts",
    "Missing mechanical events": "counts",
    "Rejected stale mechanical batch": "combat",
    "Skipped conflicting or unsupported mechanical event": "counts",
    "Unexpected mechanical sequence": "counts",
    "Missing mechanical boundary": "counts",
    "Area round failed.": "combat",
    "Unable to find buff to update.": "buffs",
    "Skipping missing combat unit.": "combat",
}


# Only compare unambiguous indexed weapon hits. The two target fields must agree.
ATTACK = re.compile(
    r"AttackRoll:Hit:([^:]+):RuleAttackRoll:([^:]+):@:(Melee|Ranged):([^:]+):"
    r"([^:]+:[^:]+:[^:]+):@:(\d+):([^:]+):\4:([^:]+):([^:]+)(_Session=.+)"
)


def attack_targets(window):
    groups = defaultdict(list)
    for (category, name), rows in window.events.items():
        if category != "RNG" or not (hit := ATTACK.fullmatch(name)):
            continue
        for line, (_, seed) in rows:
            # Preserve the actual turn seed, even though the general RNG comparison masks it.
            key = hit.groups()[:3] + hit.groups()[4:] + (seed,)
            groups[key].append((line, hit[4], name))
    return groups


@dataclass
class Window:
    start: int
    end: int
    events: dict = field(default_factory=lambda: defaultdict(list))
    warnings: list = field(default_factory=list)
    approvals: dict = field(default_factory=lambda: defaultdict(list))


def read(path, role):
    # Refuse oversized inputs rather than silently pairing truncated sessions.
    if path.stat().st_size > 64 * 1024 * 1024:
        raise ValueError(f"{path} exceeds 64 MiB. Extract one paired session first.")
    windows, deaths = {}, set()
    area = previous = current = None
    with path.open(encoding="utf-8-sig", errors="replace") as lines:
        for number, line in enumerate(lines, 1):
            if number > 500_000 or len(line) > 1_048_576:
                raise ValueError(f"{path}:{number} exceeds input limits")
            if "Main: Loading mod." in line:
                windows.clear()
                deaths.clear()
                area = previous = current = None
            if match := AREA.search(line):
                area = match.groups()
                deaths.clear()
                previous = current = None
            if "Combat ended" in line or "Combat started" in line:
                previous = current = None
            if match := TURN.search(line):
                anchor = (area, *match.groups())
                if current:
                    current.end = number
                    key = previous, anchor
                    windows[key] = None if key in windows else current
                previous, current = anchor, Window(number, 0)
                continue
            if not current:
                continue
            if match := RULE_ENTRY.search(line):
                # Prefix only. A dead target can still skip the actual roll.
                event = ("rule-entry", f"unit={match[1]} index={match[2]} target={match[3]}")
                value = "entered"
            elif (match := DECISION.search(line)) and match[1] == ("Sending" if role == "Host" else "Processing"):
                event = ("decision", f"unit={match[2]} command={match[3]} index={match[4]}")
                value = (match[5], match[6])
            elif role == "Client" and (match := APPROVED.search(line)):
                current.approvals[f"unit={match[1]} index={match[3]} target={match[4]}"].append((number, match[2]))
                continue
            elif match := ROLL.search(line):
                result, identifier = match.groups()
                # PerceptionPatches authorizes some checks on the host alone.
                if identifier.startswith("SkillCheckRoll:") and ":SkillPerception:" in identifier:
                    continue
                # A roll can run in the same logical window with a different turn seed.
                seed = SEED.search(identifier)
                event = ("RNG", SEED.sub("CombatTurnSeed=*", identifier))
                value = (result, seed[1] if seed else None)
            elif (match := ROUND.search(line)) and match[1] == role:
                event = ("membership", f"sequence={match[2]} effect={match[3]}")
                value = match[4].strip().strip('"')
            elif match := SPIDER.search(line):
                stage, unit = match.groups()
                if unit.startswith("description-helper-"):
                    continue
                if stage == "death":
                    if unit in deaths:
                        continue
                    deaths.add(unit)
                buff = re.search(r"\bBuff=(\S+)", line)
                event = ("buffs" if stage in ("remove", "deactivate") else "lifecycle", f"{stage} {unit}")
                value = buff[1] if event[0] == "buffs" and buff else stage
            else:
                if "Mechanical differences before correction." in line:
                    # A single boundary can carry several categories. Keep
                    # representative detail for each instead of hiding later rows.
                    seen = set()
                    for item in line.partition("First=")[2].strip().strip('"').split("; "):
                        category = "buffs" if "/buffs/" in item else ("membership" if item.startswith("area/") else "combat")
                        if category not in seen:
                            current.warnings.append((number, category, item))
                            seen.add(category)
                else:
                    for marker, category in WARNINGS.items():
                        if marker in line:
                            current.warnings.append((number, category, line.strip()))
                            break
                continue
            current.events[event].append((number, value))
    return windows


def compare(host_path, client_path, match=""):
    host = read(host_path, "Host")
    client = read(client_path, "Client")
    findings, unpaired, first = Counter(), Counter(), {}
    client_order = {key: i for i, key in enumerate(client)}
    last, aligned = -1, []
    for key, a in host.items():
        b = client.get(key)
        if not a or not b or client_order[key] <= last or key[0][0] is None:
            continue
        last = client_order[key]
        aligned.append((key, a, b))

    paired = len(aligned)
    left = {event[0] for _, a, _ in aligned for event in a.events}
    right = {event[0] for _, _, b in aligned for event in b.events}
    shared = left & right
    needle = match.casefold()
    matched = 0
    earliest = None
    for key, a, b in aligned:
        label = f"unit={key[0][1]} seed={key[0][2]} host:{a.start}-{a.end} client:{b.start}-{b.end}"

        def note(category, text):
            nonlocal earliest
            if earliest is None:
                earliest = label
            findings[category] += 1
            first.setdefault(category, f"{category} {label} {text[:420]}")

        for role, window in (("host", a), ("client", b)):
            for line, category, text in window.warnings:
                if needle in text.casefold():
                    note(category, f"{role}:{line} warning {text}")

        # Supplement the full RNG keys and counts. Never pair repeated attack indices by arrival order.
        targets = attack_targets(b)
        for attack, host_rows in attack_targets(a).items():
            client_rows = targets.get(attack, [])
            if len(host_rows) != 1 or len(client_rows) != 1:
                continue
            (i, x, host_name), (j, y, client_name) = host_rows[0], client_rows[0]
            if x != y and (needle in host_name.casefold() or needle in client_name.casefold()):
                note("attack-target", f"{attack[2]} unit={attack[0]} index={attack[4]} host:{i}={x} client:{j}={y}")

        for event in dict.fromkeys([*a.events, *b.events]):
            category, name = event
            if needle not in name.casefold():
                continue
            x, y = a.events.get(event, []), b.events.get(event, [])
            if category not in shared:
                unpaired[category] += 1
                continue
            matched += 1
            for (i, v), (j, w) in zip(x, y):
                if v != w:
                    note(category, f"host:{i}={str(v)[:110]} client:{j}={str(w)[:110]} {name}")
                    break
            if len(x) != len(y):
                i = len(y) if len(x) > len(y) else len(x)
                side, extra = ("host", x[i]) if len(x) > len(y) else ("client", y[i])
                context = ""
                if category == "rule-entry" and len(x) == 1 and not y and len(b.approvals.get(name, [])) == 1:
                    line, command = b.approvals[name][0]
                    context = f" client approval:{line} command={command}"
                note("counts" if category == "RNG" else category,
                     f"{category} host={len(x)} client={len(y)} first unmatched {side}:{extra[0]} {name}{context}")

    print(f"Aligned adjacent turns={paired} closed windows host={len(host)} client={len(client)} "
          f"shared traces={','.join(sorted(shared)) or 'none'}")
    incomplete = paired != len(host) or paired != len(client) or unpaired or left != right
    if incomplete:
        print(f"Incomplete alignment or one-sided tracing. Unpaired event groups={dict(unpaired)}")
    print("Latest sessions only. Open tails and SkillPerception excluded. Counts are per window. Round lists are requested targets.")
    if earliest:
        print(f"Earliest aligned window with evidence {earliest}")
    for category, detail in first.items():
        print(f"First observed {detail} (reports={findings[category]})")
    if first:
        return 1
    if not paired or not shared or not matched or incomplete:
        print("Insufficient paired evidence.")
        return 2
    print("No differences observed in shared traces. Other mechanics remain unverified.")
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("host", type=Path)
    parser.add_argument("client", type=Path)
    parser.add_argument("--match", default="", help="literal substring of event key or warning, e.g. Sirocco")
    args = parser.parse_args()
    try:
        return compare(args.host, args.client, args.match)
    except (OSError, ValueError) as exc:
        parser.error(str(exc))


if __name__ == "__main__":
    raise SystemExit(main())
