"""Inspect a saved two-encounter run without modifying the evidence."""
import json
from pathlib import Path
import sys


def differences(report):
    peers = report["peers"]
    a, b = (peers[r] for r in ("Host","Client"))
    result = []
    if any(p.get("entries") != 2 or p.get("exits") != 2 for p in (a,b)):
        result.append("incomplete combat boundaries")
    if any(len(p.get("choices", [])) != 2 or any(not c.get("rolls") or not c.get("first")
            for c in p["choices"]) for p in (a,b)) or a["choices"] != b["choices"]:
        result.append("initiative evidence missing or different")
    if not report.get("same_path") or report.get("deltas_ms") != [0]:
        result.append("movement evidence missing or different")
    for key in ("issue","first_move","reentry","remaining_at_round_ms"):
        def value(peer):
            v = peer.get(key)
            return v.get("ms") if isinstance(v,dict) else v
        x,y = value(a),value(b)
        if x is None or x == [] or x != y:
            result.append(f"{key} {x} / {y}")
    return result


if __name__ == "__main__":
    failed = False
    for arg in sys.argv[1:]:
        path = Path(arg)
        errors = differences(json.loads((path/"world-clock.json").read_text()))
        print(path.name, *errors if errors else ["transition observations agree"], sep=" | ")
        failed |= bool(errors)
    sys.exit(int(failed))
