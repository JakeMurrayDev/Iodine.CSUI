"""Marks the public API as shipped, as a release does: python3 -I eng/ship-public-api.py [--check].

Moves each project's PublicAPI.Unshipped.txt into its PublicAPI.Shipped.txt. Additions go in, and what is marked
*REMOVED* comes out, also where it was added since the last release and never shipped. Nothing is written if a removal
names something that is in neither file. --check changes nothing and exits 1 if anything is unshipped, which stops a
release.
"""
import pathlib
import sys

HEADER = "#nullable enable"
REMOVED = "*REMOVED*"
check = sys.argv[1:] == ["--check"]
if sys.argv[1:] and not check:
    sys.exit(__doc__)


def entries(path):
    return {line for line in path.read_text(encoding="utf-8").splitlines() if line and line != HEADER}


def write(path, lines):
    path.write_text("\n".join([HEADER, *lines]) + "\n", encoding="utf-8", newline="\n")


unshipped = {}
for path in sorted(pathlib.Path(__file__).resolve().parent.parent.glob("src/*/PublicAPI.Unshipped.txt")):
    if changes := entries(path):
        unshipped[path] = changes

if check:
    for path, changes in unshipped.items():
        print(f"{path.parent.name}: {len(changes)} unshipped")
    sys.exit("Run python3 -I eng/ship-public-api.py and commit what it changes before a release." if unshipped else 0)

moves = []
for path, changes in unshipped.items():
    shipped = path.with_name("PublicAPI.Shipped.txt")
    before = entries(shipped)
    removed = {line[len(REMOVED):] for line in changes if line.startswith(REMOVED)}
    known = before | {line for line in changes if not line.startswith(REMOVED)}
    if unknown := removed - known:
        sys.exit(f"{path.parent.name}: marked removed, but in neither file:\n" + "\n".join(sorted(unknown)))
    moves.append((path, shipped, before, known - removed))

for path, shipped, before, after in moves:
    write(shipped, sorted(after))
    write(path, [])
    print(f"{path.parent.name}: {len(after - before)} added, {len(before - after)} removed")
