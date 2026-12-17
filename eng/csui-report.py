"""Read TestScenario artifacts offline. No report field is executed."""
import argparse
from itertools import zip_longest
import json
from pathlib import Path
import sys


def read(file):
    with file.open("rb") as stream:
        data = stream.read(16 * 1024 * 1024 + 1)
    if len(data) > 16 * 1024 * 1024:
        raise ValueError("report exceeds 16 MiB")
    report = json.loads(data)
    if report["schema"] != 1 or not 1 <= len(report["steps"]) <= 1024:
        raise ValueError("unknown schema or invalid step count")
    for i, step in enumerate(report["steps"]):
        if step["index"] != i:
            raise ValueError("misaligned step index")
    return report


def behavior(step, allocations):
    def identity(handle):
        if not handle:
            return None
        aliases = sorted(n["alias"] for n in step["nodes"] if n["path"] and n["path"][0]["handle"] == handle)
        return aliases or "unregistered"

    events = [{**event, "target": identity(event["target"]), "blockedBy": identity(event["blockedBy"])}
              for event in step["events"]]
    fields = ("name", "width", "height", "x", "y", "attempts", "drawn", "layoutProblem",
              "access", "diagnostics", "droppedDiagnostics", "droppedEvents", "observationFailed", "failed")
    result = dict(events=events, focus=identity(step["focus"]), **{key: step[key] for key in fields})
    if step.get("frames") is not None:
        result["frames"] = [dict(outcome=f["outcome"], reasons=f["reasons"], layoutPasses=f["layoutPasses"],
                                 paintPasses=f["paintPasses"], droppedSources=f["droppedSources"],
                                 sources=[dict(node=identity(s["node"]), reason=s["reason"], requests=s["requests"])
                                          for s in f["sources"]]) for f in step["frames"]]
        result["droppedFrames"] = step["droppedFrames"]
    result["effectRuns"] = step.get("effectRuns")
    result["timeMs"] = round(step["timeMs"], 3)
    result["droppedWatches"] = step["droppedWatches"]
    for node in step["nodes"]:
        result["node." + node["alias"]] = dict(itemKey=node["itemKey"], moreAncestors=node["moreAncestors"],
            path=[{k: v for k, v in box.items() if k != "handle"} for box in node["path"]])
    if allocations:
        result["allocatedBytes"] = step["allocatedBytes"]
    return result


def compare(left, right, allocations):
    for field in ("scenario", "width", "height", "scale"):
        if left[field] != right[field]:
            raise ValueError("different scenario or starting viewport")
    for i, (a, b) in enumerate(zip_longest(left["steps"], right["steps"])):
        if not a or not b:
            return dict(step=i, difference="sequence length")
        x, y = behavior(a, allocations), behavior(b, allocations)
        changed = {key: [x.get(key), y.get(key)] for key in sorted(x.keys() | y.keys())
                   if x.get(key) != y.get(key)}
        if changed:
            return dict(step=i, name=b["name"], difference={k: v for k, v in changed.items() if not k.startswith("node.")},
                        changedNodes=[k[5:] for k in changed if k.startswith("node.")])
    return dict(difference=None)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="command", required=True)
    diff = sub.add_parser("compare")
    diff.add_argument("control", type=Path)
    diff.add_argument("actual", type=Path)
    diff.add_argument("--allocations", action="store_true", help="also compare current-thread managed byte counts")
    show = sub.add_parser("inspect")
    show.add_argument("file", type=Path)
    show.add_argument("--step", type=int)
    show.add_argument("--alias")
    show.add_argument("--role")
    show.add_argument("--depth", type=int, choices=range(9), default=3)
    show.add_argument("--offset", type=int, default=0)
    show.add_argument("--limit", type=int, choices=range(1, 33), default=8)
    args = parser.parse_args()
    if args.command == "compare":
        result = compare(read(args.control), read(args.actual), args.allocations)
        print(json.dumps(result, separators=(",", ":")))
        return int(result["difference"] is not None)
    steps = read(args.file)["steps"]
    index = args.step if args.step is not None else len(steps) - 1
    if not 0 <= index < len(steps):
        parser.error("step out of range")
    if args.offset < 0:
        parser.error("negative offset")
    step = steps[index]
    nodes = [n for n in step["nodes"] if (args.alias is None or n["alias"] == args.alias)
             and (args.role is None or (n["path"] and n["path"][0]["role"] == args.role))]
    page = nodes[args.offset:args.offset + args.limit]
    for n in page:
        n["moreAncestors"] |= len(n["path"]) > args.depth + 1
        n["path"] = n["path"][:args.depth + 1]
    step.update(matches=len(nodes), ambiguous=len(nodes) > 1, offset=args.offset,
                more=args.offset + len(page) < len(nodes), nodes=page)
    print(json.dumps(step, separators=(",", ":")))
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (ValueError, KeyError, TypeError, AttributeError, RecursionError, OSError) as error:
        print(f"Cannot read report: {error!r}", file=sys.stderr)
        sys.exit(2)
