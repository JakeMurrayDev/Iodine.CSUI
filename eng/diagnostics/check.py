"""Exercise the public example and the offline reader against a JIT or Native AOT build."""
import json
from pathlib import Path
import subprocess
import sys
import tempfile


def run(*args, expected=0):
    result = subprocess.run(args, capture_output=True, text=True)
    if result.returncode != expected:
        raise RuntimeError(f"{args} returned {result.returncode}: {result.stderr}")
    return result.stdout


def check(exe, folder):
    app = ["dotnet", exe] if exe.suffix == ".dll" else [exe]
    reader = [sys.executable, "-I", Path(__file__).resolve().parents[1] / "csui-report.py"]
    healthy, broken, fixed = (folder / name for name in ("healthy.json", "broken.json", "fixed.json"))
    run(*app, "control", healthy)
    run(*app, "fault", broken, expected=1)
    assert "Private label" not in broken.read_text()
    difference = json.loads(run(*reader, "compare", healthy, broken, expected=1))
    assert difference["step"] == 0 and difference["difference"]["focus"] == [["save"], ["cover"]]
    for offset in range(2):
        page = json.loads(run(*reader, "inspect", broken, "--step", "0", "--role", "Button",
                              "--limit", "1", "--depth", "0", "--offset", str(offset)))
        assert page["matches"] == 2 and page["ambiguous"] and page["more"] == (offset == 0)
        assert page["nodes"][0]["moreAncestors"] and len(page["nodes"][0]["path"]) == 1
    run(*app, "control", fixed, broken)
    assert json.loads(run(*reader, "compare", healthy, fixed))["difference"] is None
    fixed.write_text("{}")
    run(*reader, "inspect", fixed, expected=2)


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as tmp:
        check(Path(sys.argv[1]).resolve(), Path(tmp))
    print("Capture, comparison, inspection and replay passed.")
