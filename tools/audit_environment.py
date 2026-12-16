"""Read the installed blueprints.zip without extracting game files. Python 3.10+."""
import argparse
import csv
import json
import re
import zipfile
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PATCH = ROOT / 'src/WOTRMultiplayer/HarmonyPatches/GameInstance/CutscenePatches.cs'


def kind(node):
    return node.get('$type', '').split(', ')[-1]


def nodes(value):
    if isinstance(value, dict):
        yield value
        for item in value.values():
            yield from nodes(item)
    elif isinstance(value, list):
        for item in value:
            yield from nodes(item)


def ref(value):
    return (value or '').removeprefix('!bp_')


def write(path, rows):
    with path.open('w', encoding='utf-8', newline='') as out:
        writer = csv.writer(out, lineterminator='\n')
        writer.writerows(rows)
    print(path.name, len(rows) - 1)


def audit(archive, output):
    output.mkdir(parents=True, exist_ok=True)
    patch = PATCH.read_text(encoding='utf-8-sig')
    section = " ".join(re.findall(
        r'HashSet<BlueprintGuid> (?:TrapScenes|EnvironmentalScenes) = new[^{}]*[{]([^{}]*)[}];', patch))
    allowed = set(re.findall(r'BlueprintGuid.Parse\("([a-f0-9]{32})"\)', section))
    names, data, effects, callers = {}, {}, [], []
    types = Counter()
    iz = []
    steps = [['scene', 'gateId', 'track', 'step', 'command', 'id', 'types', 'time', 'randomMax', 'unitOrSpell']]
    with zipfile.ZipFile(archive) as assets:
        rain_ids = [json.loads(assets.read(p))['AssetId'].encode() for p in assets.namelist()
                    if 'rainofblood' in p.lower() and p.endswith('.jbp')]
        for path in assets.namelist():
            if not path.endswith('.jbp'):
                continue
            raw = assets.read(path)
            obj = json.loads(raw)
            uid, item = obj['AssetId'], obj['Data']
            if uid in names:
                raise ValueError(f'Duplicate asset {uid} in {path}')
            names[uid] = path[:-4]
            t = kind(item)
            types[t] += 1
            if any(key in raw for key in rain_ids) or re.search(rb'(?i)blood[ _-]*rain|rain[ _-]*(?:of[ _-]*)?blood', raw) or (
                    '/Iz/' in path and re.search(rb'(?i)blood|(?<!b)rain(?!ing)|TrapCastSpell', raw)):
                iz.append([names[uid], t, '|'.join(sorted({kind(n) for n in nodes(item) if kind(n)}))])
            if t in ('Cutscene', 'Gate') or t.startswith('Command'):
                data[uid] = item
            if t in ('BlueprintTrap', 'BlueprintTrapSettings') or b'AreaEffectPit' in raw or b'TrapCastSpell' in raw:
                for node in nodes(item):
                    if kind(node) in ('AreaEffectPit', 'TrapCastSpell', 'BlueprintTrap', 'BlueprintTrapSettings'):
                        effects.append((kind(node), uid, ref(node.get('m_Spell'))))
            if b'PlayCutscene' in raw:
                for node in nodes(item):
                    if kind(node) == 'PlayCutscene':
                        callers.append((uid, ref(node.get('m_Cutscene'))))

        for gate in list(data.values()):
            for track in gate.get('m_Tracks') or []:
                for key in track.get('m_Commands') or []:
                    cid = ref(key)
                    if cid in names and cid not in data:
                        data[cid] = json.loads(assets.read(names[cid] + '.jbp'))['Data']

    write(output / 'rain-search.csv', [['asset', 'type', 'nestedTypes']] + sorted(iz))
    print('trap types', {k:v for k,v in types.items() if 'Trap' in k})
    scenes = {u for u in data if kind(data[u]) == 'Cutscene'}
    assert allowed and allowed <= scenes, 'Check the patch list and installed game version'
    print('assets', len(names), 'scenes', len(scenes), 'allowed', len(allowed))
    rows = [['scene', 'id', 'listed', 'delays', 'randomDelays', 'repeatTracks',
             'randomGates', 'actionTypes', 'delaySeconds', 'missingRefs']]
    gates = [['scene', 'listed', 'gateId', 'trackCount', 'directTrackTypes']]
    reached = set()
    for scene in sorted(scenes, key=names.get):
        pending, visited, commands, missing = [scene], set(), set(), set()
        random_gates = repeats = 0
        listed = int(scene in allowed)
        while pending:
            uid = pending.pop()
            if not uid or uid in visited:
                continue
            visited.add(uid)
            if uid not in data:
                missing.add(uid)
                continue
            gate = data[uid]
            tracks = gate.get('m_Tracks') or []
            branches = []
            for track_index, track in enumerate(tracks):
                pending.append(ref(track.get('m_EndGate')))
                repeats += int(track.get('m_Repeat', False))
                branch = set()
                for step, key in enumerate(track.get('m_Commands') or []):
                    cid = ref(key)
                    if cid not in data:
                        missing.add(str(key))
                        continue
                    commands.add(cid)
                    command = data[cid]
                    nested = list(nodes(command))
                    targets = [ref(n.get('m_Unit') or n.get('m_Spell')) for n in nested
                               if kind(n) in ('Summon', 'TrapCastSpell')]
                    steps.append([names[scene], uid, track_index, step, kind(command), cid,
                                  '|'.join(sorted({kind(n) for n in nested} - {''})),
                                  command.get('Time', ''), command.get('MaxTime', '') if command.get('Random') else '',
                                  '|'.join(names.get(k, k) for k in targets)])
                    for node in nested:
                        branch.add(kind(node))
                        if kind(node) == 'TrapCastSpell':
                            spell = ref(node.get('m_Spell'))
                            branch.add(names.get(spell, spell).split('/')[-1])
                        if node.get('m_Gate'):
                            pending.append(ref(node['m_Gate']))
                branches.append('+'.join(sorted(branch - {''})))
            if gate.get('m_ActivationMode') == 'RandomTrack':
                random_gates += 1
                gates.append([names[scene], listed, uid, len(tracks), '|'.join(branches)])
        reached.update(visited | commands)
        delays = [data[c] for c in commands if kind(data[c]) == 'CommandDelay']
        durations = sorted(f"{d['Time']}..{d['MaxTime']}" if d.get('Random') else str(d['Time'])
                           for d in delays)
        actions = {kind(n) for c in commands for n in nodes(data[c])} - {''}
        rows.append([names[scene], scene, listed, len(delays), sum(bool(d.get('Random')) for d in delays),
                     repeats, random_gates, '|'.join(sorted(actions)), '|'.join(durations), '|'.join(sorted(missing))])

    write(output / 'scenes.csv', rows)
    write(output / 'steps.csv', steps)
    signals = {'TrapCastSpell', 'Summon', 'CommandUnitCastSpell', 'CommandUnitAttack', 'AttachBuff'}
    flagged = {g[0] for g in gates[1:] if signals.intersection(re.split(r'[+|]', g[-1]))}
    write(output / 'review.csv', [rows[0]] + [
        r for r in rows[1:] if not r[2] and (r[0] in flagged or 'TrapCastSpell' in r[7].split('|')
                                            or (r[4] and 'Summon' in r[7].split('|')))])
    write(output / 'gates.csv', gates)
    write(output / 'effects.csv', [['type', 'owner', 'id', 'spell']] +
          sorted((t, names[u], u, names.get(spell, spell)) for t, u, spell in effects))
    write(output / 'calls.csv', [['caller', 'scene']] +
          sorted((names[u], names.get(v, v)) for u, v in callers))
    write(output / 'unlinked.csv', [['type', 'asset', 'id']] +
          sorted((kind(d), names[u], u) for u, d in data.items() if u not in reached and
                 (kind(d) == 'CommandDelay' or d.get('m_ActivationMode') == 'RandomTrack')))
    print('delays', types['CommandDelay'], 'scenes with missing links', sum(bool(r[-1]) for r in rows[1:]))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('archive', type=Path)
    parser.add_argument('--output', type=Path, default=ROOT / 'bin/environmental-audit')
    args = parser.parse_args()
    audit(args.archive, args.output)
