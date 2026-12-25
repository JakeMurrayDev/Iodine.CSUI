"""Checks packages before anyone gets them: python3 -I eng/check-packages.py <feed folder> <commit> [version].

The folder must hold exactly the packages eng/packages.txt lists, all at one version (the one given, if any) and built
from the commit. Each carries its readme, icon, licence and tags. Each library has a symbol package with a PDB for every
assembly, whose Source Link points at that commit on GitHub. CI runs this on what it packs, and a release on what it is
about to publish.
"""
import pathlib
import re
import sys
import zipfile

if len(sys.argv) not in (3, 4):
    sys.exit(__doc__)
feed, commit = pathlib.Path(sys.argv[1]), sys.argv[2]
names = (pathlib.Path(__file__).resolve().parent / "packages.txt").read_text(encoding="utf-8").split()
first = [p.name for p in feed.glob("*.nupkg") if re.fullmatch(re.escape(names[0]) + r"\.\d.*\.nupkg", p.name)]
version = sys.argv[3] if len(sys.argv) == 4 else first[0][len(names[0]) + 1:-len(".nupkg")] if first else "?"
source = f"https://raw.githubusercontent.com/JakeMurrayDev/Iodine.CSUI/{commit}/*".encode()
problems = []

expected = {f"{name}.{version}.nupkg" for name in names}
libraries = [name for name in names if name != "Iodine.CSUI.Templates"]
expected |= {f"{name}.{version}.snupkg" for name in libraries}
found = {p.name for p in feed.iterdir() if p.suffix in (".nupkg", ".snupkg")}
problems += [f"{name}: missing" for name in sorted(expected - found)]
problems += [f"{name}: not in eng/packages.txt at {version}" for name in sorted(found - expected)]

for name in names:
    package = feed / f"{name}.{version}.nupkg"
    if not package.exists():
        continue
    with zipfile.ZipFile(package) as archive:
        files = set(archive.namelist())
        nuspec = archive.read(f"{name}.nuspec").decode("utf-8")
    for what, wanted in (
        ("version", f"<version>{version}</version>"),
        ("commit", f'commit="{commit}"'),
        ("icon", "<icon>icon.png</icon>"),
        ("readme", "<readme>README.md</readme>"),
        ("licence", '<license type="expression">MIT</license>'),
        ("tags", "<tags>"),
    ):
        if wanted not in nuspec:
            problems.append(f"{name}: its {what} isn't {wanted}")
    problems += [f"{name}: no {file} in it" for file in ("icon.png", "README.md", "LICENSE") if file not in files]
    symbols = feed / f"{name}.{version}.snupkg"
    if name not in libraries or not symbols.exists():
        continue
    with zipfile.ZipFile(symbols) as archive:
        for assembly in sorted(f for f in files if f.startswith("lib/") and f.endswith(".dll")):
            pdb = assembly[:-len(".dll")] + ".pdb"
            if pdb not in archive.namelist():
                problems.append(f"{name}: no symbols for {assembly}")
            elif source not in archive.read(pdb):
                problems.append(f"{name}: {pdb} has no Source Link to {commit}")

if problems:
    sys.exit("\n".join(problems))
print(f"{len(names)} packages at {version} from {commit}, {len(libraries)} with symbols")
