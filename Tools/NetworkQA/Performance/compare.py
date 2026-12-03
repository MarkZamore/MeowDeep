"""Compare matched Windows Player traces and preserve the measurements without the QA installations."""
import argparse
import csv
import hashlib
import json
import math
from pathlib import Path
import re
import shutil
import statistics


def percentile(values, fraction):
    if not values:
        return None
    rank = math.ceil(len(values) * fraction) - 1
    return sorted(values)[rank]


def motion(rows, phase, position):
    steps = []
    times = []
    movement_times = []
    for previous, current in zip(rows, rows[1:]):
        if previous["phase"] != phase or current["phase"] != phase:
            continue
        step = math.hypot(
            float(current[position + "X"]) - float(previous[position + "X"]),
            float(current[position + "Z"]) - float(previous[position + "Z"]),
        )
        steps.append(step)
        times.append(float(current["ms"]))
        if step >= .001:
            movement_times.append(float(current["t"]))
    if not steps:
        raise ValueError(f"No samples for {position} in phase {phase}")
    intervals = [1000 * (b - a) for a, b in zip(movement_times, movement_times[1:])]
    return {
        "phase": phase,
        "frames": len(steps),
        "travelMetres": round(sum(steps), 3),
        "stationaryPercent": round(100 * (len(steps) - len(movement_times)) / len(steps), 2),
        "spatialStepP95cm": round(100 * percentile(steps, .95), 3),
        "spatialStepMaxCm": round(100 * max(steps), 3),
        "changedPoseGapP95ms": percentile(intervals, .95),
        "speedP95": percentile([s * 1000 / t for s, t in zip(steps, times) if t > 0], .95),
    }


def add_transport_details(payload, source):
    managed = Path(payload["player"]).parent / "MeowDeep_Data/Managed"
    if "assemblySha256" not in payload and managed.is_dir():
        names = ("MeowDeep.dll", "MeowDeep.Photon.dll", "Fusion.Runtime.dll")
        payload["assemblySha256"] = {name: hashlib.sha256((managed / name).read_bytes()).hexdigest()
                                     for name in names}
    if payload["mode"] == "internet":
        with (source / "guest/player.log").open(encoding="utf-8-sig", errors="replace") as log:
            match = re.search(r"Connected to server as \[Player:\d+\]: ([A-Za-z]+)", log.read())
        if match:
            payload["connectionType"] = match[1]
        else:
            payload.setdefault("connectionType", "unknown")


def compare_run(source, target):
    payload = json.loads((source / "summary.json").read_text(encoding="utf-8"))
    target.mkdir(exist_ok=True)
    shutil.copy2(source / "summary.json", target / "summary.json")
    add_transport_details(payload, source)
    for role, stats in payload["measurements"].items():
        for name in ("frames.csv", "arrivals.csv"):
            shutil.copy2(source / role / name, target / f"{role}-{name}")
        with (source / role / "frames.csv").open(encoding="utf-8-sig") as frame_file:
            # Its first duration is measured from the recording trigger inside the frame.
            rows = list(csv.DictReader(frame_file))[1:]
        if role != "solo":
            stats["remoteMotion"] = motion(rows, "guest" if role == "host" else "host", "remoteView")
        if role == "host":
            revisions = int(rows[-1]["revision"]) - int(rows[0]["revision"])
            duration = float(rows[-1]["t"]) - float(rows[0]["t"])
            stats["authoritativeSnapshotHz"] = round(revisions / duration, 2)
        stats["ownCameraMotion"] = motion(rows, "guest" if role == "guest" else "host", "camera")
        backlog = [max(0, int(row["submitted"]) - int(row["lastInput"])) for row in rows]
        stats["inputBacklogMedian"] = statistics.median(backlog)
        stats["inputBacklogP95"] = percentile(backlog, .95)
        replay_steps = sum(int(row["replay"]) for row in rows)
        stats["replayStepsPerSecond"] = round(replay_steps / float(rows[-1]["t"]), 2)
    return payload


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path, help="QA directory with base-natural, fixed-natural and other runs")
    parser.add_argument("report", type=Path)
    parser.add_argument("--fixed-prefix", default="fixed", help="name prefix for the fixed runs")
    parser.add_argument("--scenarios", nargs="+", choices=("natural", "impaired", "solo"),
                        default=("natural", "impaired", "solo"))
    parser.add_argument("--include-relay", action="store_true", help="include the final fixed-only Photon Relay run")
    args = parser.parse_args()
    args.report.mkdir(parents=True, exist_ok=True)
    comparison = {}
    for scenario in args.scenarios:
        pair = comparison[scenario] = {}
        role = "solo" if scenario == "solo" else "guest"
        for revision, prefix in (("base", "base"), ("fixed", args.fixed_prefix)):
            name = f"{prefix}-{scenario}"
            payload = pair[revision] = compare_run(args.source / name, args.report / name)
            stats = payload["measurements"][role]
            print(scenario, revision, role, "FPS", stats["fps"], "p95 frame ms", stats["frameP95Ms"],
                  "RTT", stats["medianRttMs"], "snapshots/s", stats["snapshotHz"],
                  "still %", stats.get("remoteMotion", {}).get("stationaryPercent"))
    if args.include_relay:
        name = args.fixed_prefix + "-relay"
        payload = compare_run(args.source / name, args.report / name)
        if payload.get("connectionType") != "Relayed":
            raise ValueError("The final run did not record a relayed gameplay connection")
        comparison["relay"] = {"fixed": payload}
    (args.report / "comparison.json").write_text(json.dumps(comparison, indent=2), encoding="utf-8")


if __name__ == "__main__":
    main()
