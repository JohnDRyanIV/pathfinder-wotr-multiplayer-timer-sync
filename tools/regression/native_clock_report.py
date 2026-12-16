"""Summarize native render, scaled and game durations within each sampling interval."""
import csv
import json
from pathlib import Path


def measure(path):
    with path.open(encoding="utf-8-sig") as stream:
        rows = list(csv.DictReader(stream, delimiter="\t"))
    if len(rows) < 2:
        raise ValueError("Insufficient samples")
    def diff(field, factor):
        return round((float(rows[-1][field]) - float(rows[0][field])) * factor, 3)
    timing = dict(wall=diff("monoMs", 1), scaled=diff("unitySec", 1000),
                  unscaled=diff("unscaledSec", 1000), mechanical=diff("gameTicks", .0001))
    timing["frames"] = len(rows)-1
    timing["max"] = round(1000*float(rows[-1]["maximumSec"]), 3)
    timing["paused"] = sorted({r["paused"] for r in rows})
    timing["accelerated"] = sorted({r["accelerated"] for r in rows})
    timing["scale"] = sorted({r["scale"] for r in rows})
    timing["peak"] = {k: round(max(float(row[k]) for row in rows[1:])*1000, 3)
                      for k in ("deltaSec", "unscaledDeltaSec", "gameDeltaSec")}
    timing["gaps"] = sum(int(b["frame"]) != int(a["frame"])+1 for a,b in zip(rows,rows[1:]))
    timing["integral"] = round(sum(float(row["gameDeltaSec"])*1000 for row in rows[1:]), 3)
    # Paused GameDeltaTime can stay nonzero when the player clock is frozen.
    rounded = [0 if r["paused"] == "True" else int(float(r["gameDeltaSec"])*1000+.5)
               for r in rows[1:]]
    timing["rounded_ms"] = sum(rounded)
    timing["rounding_mismatches"] = sum(
        int(b["gameTicks"]) - int(a["gameTicks"]) != ms*10000
        for a,b,ms in zip(rows, rows[1:], rounded))
    return timing


def report(folder):
    trials = json.loads((folder / "native-clock.json").read_text())
    result = {trial["label"]: [measure(folder / role / item["file"])
              for role,item in zip(("Host","Client"),trial["peers"])] for trial in trials}
    (folder / "clock-metrics.json").write_text(json.dumps(result, indent=2))
    return result


if __name__ == "__main__":
    import sys
    for label, pair in report(Path(sys.argv[1])).items():
        print(label, [(p["frames"], p["wall"], p["scaled"], p["mechanical"], p["max"], p["peak"]) for p in pair])
