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
    modified = json.loads(healthy.read_text())
    modified["steps"][0]["nodes"].pop()
    fixed.write_text(json.dumps(modified))
    for a, b in ((fixed, healthy), (healthy, fixed)):
        diff = json.loads(run(*reader, "compare", a, b, expected=1))
        assert diff["changedNodes"] == ["cover"]
    run(*app, "restyle", healthy)
    run(*app, "repaint", broken)
    diff = json.loads(run(*reader, "compare", healthy, broken, expected=1))
    assert diff["step"] == 0
    retained, painted = diff["difference"]["frames"]
    assert retained[0]["outcome"] == "Restyled" and retained[0]["paintPasses"] == 0
    assert painted[0]["outcome"] == "Repainted" and painted[0]["paintPasses"] == 1
    assert any(s["node"] == ["target"] and s["reason"] == "NodePaint" for s in painted[0]["sources"])
    assert any(s["reason"] == "Background" for s in retained[0]["sources"])
    idle = json.loads(run(*reader, "inspect", broken, "--step", "1"))
    assert idle["frames"][0]["outcome"] == "Skipped" and idle["frame"] is None
    run(*app, "alloc-check")
    fixed.write_text("{}")
    run(*reader, "inspect", fixed, expected=2)


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as tmp:
        check(Path(sys.argv[1]).resolve(), Path(tmp))
    print("Capture, comparison, inspection, replay and allocation checks passed.")
