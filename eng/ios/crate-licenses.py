"""Writes the licences of every crate in a library: python3 -I eng/ios/crate-licenses.py <checkout> <targets> <features> <output> [crate] [library].

Whoever hands out a compiled library must pass on the notices of what is in it, and wgpu and AccessKit are linked from many
crates. It asks cargo what the library is made of for the targets, with commas between them, and the features, leaving out
what only builds or tests it, and copies the licence files of each from cargo's own copy of its source. The crate is
wgpu-native unless another is named, with the library it makes.
"""
import json
import pathlib
import subprocess
import sys

if len(sys.argv) not in (5, 7):
    sys.exit(__doc__)
checkout, targets, features, output = pathlib.Path(sys.argv[1]).resolve(), sys.argv[2].split(","), sys.argv[3], pathlib.Path(sys.argv[4])
made, library = sys.argv[5:] or ("wgpu-native", "libwgpu_native")
packages, linked = {}, set()
for target in targets:
    metadata = json.loads(subprocess.run(
        ["cargo", "metadata", "--locked", "--format-version", "1", "--filter-platform", target,
         "--no-default-features", "--features", features],
        cwd=checkout, check=True, stdout=subprocess.PIPE).stdout)
    packages |= {package["id"]: package for package in metadata["packages"]}
    nodes = {node["id"]: node for node in metadata["resolve"]["nodes"]}
    found, waiting = set(), [next(p["id"] for p in metadata["packages"] if p["name"] == made)]
    while waiting:
        crate = waiting.pop()
        if crate in found or any("proc-macro" in t["kind"] for t in packages[crate]["targets"]):
            continue
        found.add(crate)
        waiting += [d["pkg"] for d in nodes[crate]["deps"] if any(kind["kind"] is None for kind in d["dep_kinds"])]
    linked |= found

parts, bare, seen = [], [], {}
for package in sorted((packages[crate] for crate in linked), key=lambda p: (p["name"], p["version"])):
    own = folder = pathlib.Path(package["manifest_path"]).parent
    from_git = (package["source"] or "").startswith("git")
    files = []
    while not files and (folder == own or from_git and folder != folder.parent):
        files = sorted(f for f in folder.iterdir() if f.is_file() and f.name.upper().startswith(("LICENSE", "LICENCE", "COPYING", "NOTICE", "COPYRIGHT")))
        folder = folder.parent
    title = f"{package['name']} {package['version']} ({package['license']})"
    if not files:
        bare.append(f"{title}, by {', '.join(package['authors']) or 'its authors'}: {package['repository']}")
        continue
    texts = ["\n".join(["=" * 80, title, *filter(None, [package["repository"]])])]
    for file in files:
        text = file.read_text(encoding="utf-8", errors="replace").strip()
        first = seen.setdefault(" ".join(text.split()), f"{package['name']}'s {file.name}")
        texts.append(text if first == f"{package['name']}'s {file.name}" else f"{file.name}: the same text as {first}, above.")
    parts.append("\n\n".join(texts))
if bare:
    parts.append(f"{'=' * 80}\nCrates whose source carries no licence file, under the licence each names:\n\n" + "\n".join(bare))
output.write_text(f"{library} is made of these crates and Rust's standard library (MIT OR Apache-2.0).\n\n" + "\n\n".join(parts) + "\n", encoding="utf-8")
print(f"{output}: {len(parts) - bool(bare)} crates' licences, {len(bare)} named without one")
