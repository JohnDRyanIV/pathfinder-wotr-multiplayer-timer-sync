"""State checkpoints from the connected probe, in causal order."""
from itertools import zip_longest
import re

from compare_effects import ROLL


def compare(host, client):
    """Return the first difference with one-based raw trace locations."""
    def rows(text):
        for line, raw in enumerate(text.splitlines(), 1):
            fields = raw.split()
            if fields[0] in ('pid', 'listen', 'clock'):
                continue
            if fields[0] == 'session':
                fields = fields[:2]  # Local player IDs are intentionally different.
            yield line, fields

    for left, right in zip_longest(rows(host), rows(client), fillvalue=(None, [])):
        hline, h = left
        cline, c = right
        if h == c:
            continue
        kind = (h or c)[0]
        if not h or not c or h[0] != c[0]:
            kind = 'execution-count'
        elif kind == 'unit':
            kind = ('entity' if h[1] != c[1] else
                    'hit-points' if h[2] != c[2] else 'buffs')
        elif kind == 'ready':
            kind = 'combat-readiness'
        return dict(kind=kind, host_line=hline, client_line=cline, host=h, client=c)
    return None


def validate(text, log, host, timeout=False):
    def require(condition, message):
        if not condition:
            raise ValueError(message)

    def one(pattern):
        values = re.findall('^' + pattern + '$', text, re.M)
        require(len(values) == 1, 'Missing or duplicate ' + pattern)
        return values[0]

    one(r'assembly [0-9a-f-]+')
    one(r'clock \d+')
    pid = one(r'pid (\d+)')
    session, player = map(int, one(r'session (-?\d+) (-?\d+)'))
    require(player == (-1 if host else 1), 'Unexpected local player')
    one('stage Playing')
    area, seed = map(int, one(r'area (-?\d+) (-?\d+)'))
    require(area >> 32 == session and area & 0xffffffff == 1, 'Wrong area generation')
    require(re.findall(r'^timer (\d+)$', text, re.M) == ['1', '2', '3'], 'Missing timer')
    for verb in (['sent'] if host else ['received', 'released']):
        seq = re.findall(rf'Delay {verb} {seed} fixture (\d+)\b', log)
        require(seq == ['1', '2', '3'], f'Delay {verb} order {seq}')
    require(log.count('Delay timeout') == int(timeout), 'Unexpected fallback count')
    if timeout:
        require(' wrong 1, offset 5' in log, 'Missing wrong-stream timeout')
    require('[Error]' not in log and
            'Error while consuming message' not in log, 'Mod error or fallback')
    require(re.findall(r'^unit (\S+)', text, re.M) == ['a', 'b', 'c', 'mage'], 'Unit set')
    one('ready .*')
    roll = int(one(r'rng (\d+)'))
    observed = [(result, key) for result, key in ROLL.findall(log)
                if 'UN_-1513681920_1:RuleSavingThrow:0:SaveReflex:SpikedPit:' in key]
    require(len(observed) == 1 and observed[0][0] == str(roll), 'Missing or duplicated raw save')
    key = observed[0][1]
    turn = 1941462157 if host else -1509790946
    expected = ('_Effect:AE_1701132073_1:entry_' in key and 'CombatTurnSeed=excluded' in key
                if roll == 8 else f'CombatTurnSeed={turn},' in key)
    require(expected, 'Wrong seed scope in raw save')
    one('done')
    return int(pid), roll

def check_control(host, client, fault, archived):
    """Only the intended discrepancy may differ, even after the first mismatch."""
    if archived or fault == 'scope':
        host = host.replace('rng 2\n', 'rng 12\n', 1)
    elif fault == 'timer':
        if client.count('fallback 2\n') != 1:
            raise ValueError('Expected one timeout marker')
        client = client.replace('fallback 2\n', '', 1)
    residual = compare(host, client)
    if residual:
        raise ValueError(f'Unexplained difference {residual}')
