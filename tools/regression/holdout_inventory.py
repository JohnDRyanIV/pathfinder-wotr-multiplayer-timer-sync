"""Read-only local WotR save triage. Output is private. Never extract archives."""
import argparse
import json
import math
import re
import sys
import zipfile
from collections import Counter
from pathlib import Path


MOBS = "0f539babafb47fe4586b719d02aff7c4"  # Factions/Mobs.jbp
LIFETIME = "8728e884eeaa8b047be04197ecf1a0e4"


def seconds(value):
    hours, minutes, rest = value.split(":")
    days, _, hours = hours.rpartition(".")
    return 86400 * int(days or 0) + 3600 * int(hours) + 60 * int(minutes) + float(rest)


def point(unit):
    return [int(x) / 100 for x in unit["Position"].split("|")]


def kind(o):
    return o.get("$type", "").split(",")[0].split(".")[-1]


def scan(path, inspect):
    with zipfile.ZipFile(path) as z:
        def read(name):
            return json.loads(z.read(name + ".json").decode("utf-8-sig"))
        header = read("header")
        area = header["Area"]
        row = dict(stem=path.stem, area=area, part=header.get("AreaPart"),
                   turn_state="tbm.json" in z.namelist() and z.getinfo("tbm.json").file_size > 0,
                   mod_list="header.json.ModList.json" in z.namelist())
        if not inspect:
            return row
        now = seconds(header["GameSaveTime"])
        player = read("player")
        party = set(player["PartyCharacters"])
        entities = read("party")["m_EntityData"]
        for name in z.namelist():
            if name.startswith(area) and name.endswith(".json"):
                data = read(name[:-5])
                entities.extend(data.get("m_MainState", data).get("m_EntityData") or [])
        units = [e for e in entities if kind(e) == "UnitEntityData"]
        active = [u for u in units if u["UniqueId"] in party]
        deadlines = []
        summons = {}
        mobs = []
        for unit in units:
            desc = unit["Descriptor"]
            state = desc.get("State", {})
            if unit.get("m_IsInGame") is False or state.get("IsFinallyDead") or state.get("LifeState") == "Dead":
                continue
            for fact in unit.get("Facts", {}).get("m_Facts", []):
                if kind(fact) != "Buff" or fact.get("IsActive") is False:
                    continue
                end = fact.get("m_EndTime")
                if not end:
                    continue
                left = seconds(end) - now
                if left > 0 and unit["UniqueId"] in party:
                    deadlines.append(left)
                if left > 0 and fact.get("Blueprint") == LIFETIME:
                    summons[unit["UniqueId"]] = round(left, 3)
            if desc.get("Faction") == MOBS and active and unit.get("Position"):
                pos = point(unit)
                distance = min(math.dist(point(a), pos) for a in active)
                mobs.append((round(distance, 2), unit["UniqueId"], pos))
        effects = [e for e in entities if kind(e) == "AreaEffectEntityData"]
        open_effects = []
        for effect in effects:
            if effect.get("m_ForceEnded"):
                continue
            duration = effect.get("m_Duration")
            if duration and seconds(effect["m_CreationTime"]) + seconds(duration) <= now:
                continue
            open_effects.append(effect)
        overlaps = Counter(uid for e in open_effects
                           for uid in {ref.get("Reference") for ref in e.get("m_UnitsInside") or []}
                           if uid in party)
        row.update(party=len(active), timed=len(deadlines), within_minute=sum(t <= 60 for t in deadlines),
                   min_sec=round(min(deadlines), 3) if deadlines else None,
                   effects=len(effects), open_effects=len(open_effects),
                   max_party_overlap=max(overlaps.values(), default=0),
                   summon_lifetimes=len(summons), summon_sec=sorted(summons.values()),
                   mobs=len(mobs), nearest=sorted(mobs)[:2])
        return row


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--match", default="^Manual_", help="Regular expression on save stem")
    parser.add_argument("--inspect", action="store_true", help="Also count serialized facts and entities")
    args = parser.parse_args()
    if not args.folder.is_dir():
        parser.error("Missing save directory")
    pattern = re.compile(args.match, re.I)
    failed = 0
    for path in sorted(args.folder.glob("*.zks")):
        if pattern.search(path.stem):
            try:
                print(json.dumps(scan(path, args.inspect)), flush=True)
            except (OSError, ValueError, KeyError, TypeError, AttributeError, zipfile.BadZipFile) as exc:
                print(path.stem, type(exc).__name__, file=sys.stderr)
                failed += 1
    return int(failed != 0)


if __name__ == "__main__":
    raise SystemExit(main())
