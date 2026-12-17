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


def behavior(step):
    def identity(handle):
        return "unregistered" if handle else None

    events = [{**event, "target": identity(event["target"]), "blockedBy": identity(event["blockedBy"])}
              for event in step["events"]]
    fields = ("name", "width", "height", "x", "y", "attempts", "drawn", "layoutProblem",
              "access", "diagnostics", "droppedDiagnostics", "droppedEvents", "observationFailed", "failed")
    return dict(events=events, focus=identity(step["focus"]), **{key: step[key] for key in fields})


def compare(left, right):
    for field in ("scenario", "width", "height", "scale"):
        if left[field] != right[field]:
            raise ValueError("different scenario or starting viewport")
    for i, (a, b) in enumerate(zip_longest(left["steps"], right["steps"])):
        if not a or not b:
            return dict(step=i, difference="sequence length")
        x, y = behavior(a), behavior(b)
        changed = {key: [x[key], y[key]] for key in x if x[key] != y[key]}
        if changed:
            return dict(step=i, name=b["name"], difference=changed)
    return dict(difference=None)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="command", required=True)
    diff = sub.add_parser("compare")
    diff.add_argument("control", type=Path)
    diff.add_argument("actual", type=Path)
    show = sub.add_parser("inspect")
    show.add_argument("file", type=Path)
    show.add_argument("--step", type=int)
    args = parser.parse_args()
    if args.command == "compare":
        result = compare(read(args.control), read(args.actual))
        print(json.dumps(result, separators=(",", ":")))
        return int(result["difference"] is not None)
    steps = read(args.file)["steps"]
    index = args.step if args.step is not None else len(steps) - 1
    if not 0 <= index < len(steps):
        parser.error("step out of range")
    print(json.dumps(steps[index], separators=(",", ":")))
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (ValueError, KeyError, TypeError, AttributeError, RecursionError, OSError) as error:
        print(f"Cannot read report: {error!r}", file=sys.stderr)
        sys.exit(2)
