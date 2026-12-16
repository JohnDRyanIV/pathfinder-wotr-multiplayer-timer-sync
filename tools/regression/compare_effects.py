"""Compare effect-owned rolls in the latest session of paired mod logs."""
import argparse
import re
from collections import defaultdict
from pathlib import Path

ROLL = re.compile(r'rolled deterministically\..*?Result=([^,]+),.*?Identifier=(.+)')


def read(path, legacy):
    streams = defaultdict(list)
    with path.open(encoding="utf-8-sig", errors="replace") as log:
        for line in log:
            if "Main: Loading mod." in line:
                streams.clear()
            match = ROLL.search(line)
            if not match:
                continue
            result, identifier = match.groups()
            if "_Effect:" in identifier:
                key = identifier
            elif legacy and legacy in identifier and "_Session=" in identifier:
                # No per-effect ID in older logs. Group only as a diagnostic.
                key = identifier.split("_Session=")[0]
            else:
                continue
            seed = re.search(r"CombatTurnSeed=(-?\d+)", identifier)
            streams[key].append((result, line[11:23], seed[1] if seed else "-"))
    return streams


def compare(host, client):
    differences = 0
    for key in sorted(host.keys() | client.keys()):
        left, right = host.get(key, []), client.get(key, [])
        if len(left) != len(right):
            differences += 1
            print(f"Count host={len(left)} client={len(right)} {key}")
        for index, (a, b) in enumerate(zip(left, right), 1):
            if a[0] != b[0] or a[2] != b[2]:
                differences += 1
                print(f"First difference #{index} host={a} client={b} {key}")
                break
    return differences


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("host", type=Path)
    parser.add_argument("client", type=Path)
    parser.add_argument("--legacy", help="also match old roll IDs containing this string, e.g. SpikedPit")
    args = parser.parse_args()
    host, client = read(args.host, args.legacy), read(args.client, args.legacy)
    if not host and not client:
        parser.error("No matching rolls in the latest sessions")
    differences = compare(host, client)
    print(f"Rolls host={sum(map(len, host.values()))} client={sum(map(len, client.values()))} discrepancies={differences}")
    return int(differences > 0)


if __name__ == "__main__":
    raise SystemExit(main())
