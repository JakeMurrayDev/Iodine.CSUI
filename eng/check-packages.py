"""Checks packages before anyone gets them: python3 -I eng/check-packages.py <feed folder> <commit> [version].

The folder must hold exactly the packages eng/packages.txt lists, all at one version (the one given, if any) and built
from the commit. Each carries its readme, icon, licence and tags. Each library has a symbol package with a PDB for every
assembly, whose Source Link points at that commit on GitHub. The core package has AccessKit's licences. The iOS package
holds wgpu and AccessKit for the device and the simulator, each with its privacy manifest, what the app's build takes
from it, and their licences. The Android package holds them for both processors inside its library. CI runs this on what
it packs, and a release on what it is about to publish.
"""
import io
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
core = "Iodine.CSUI.Core"
ios = "Iodine.CSUI.iOS"
android = "Iodine.CSUI.Android"
libraries = [name for name in names if name not in (ios, "Iodine.CSUI.Templates")]
expected |= {f"{name}.{version}.snupkg" for name in libraries}
found = {p.name for p in feed.iterdir() if p.suffix in (".nupkg", ".snupkg")}
problems += [f"{name}: missing" for name in sorted(expected - found)]
problems += [f"{name}: not in eng/packages.txt at {version}" for name in sorted(found - expected)]

# AccessKit's licences. LICENSES.txt has those of the crates it is made of.
adapter = {f"licenses/accesskit/LICENSE{of}" for of in ("-APACHE", "-MIT", ".chromium", "S.txt")}


def ios_problems(package, files, nuspec):
    """What an app's build for iOS would miss in the package."""
    framework = "net11.0-ios26.0"
    build = f"buildTransitive/{framework}/"
    wanted = {f"lib/{framework}/_._", f"{build}{ios}.props", f"{build}{ios}.targets", "licenses/wgpu/LICENSES.txt"}
    source = pathlib.Path(__file__).resolve().parent.parent / "src" / ios / "buildTransitive"
    wanted |= {build + file.name for file in source.iterdir()}
    wanted |= adapter
    binaries = []
    for library in ("libaccesskit", "libwgpu_native"):
        both = f"runtimes/ios/native/{library}.xcframework/"
        slices = [f"{both}{name}/{library}.framework/" for name in ("ios-arm64", "ios-arm64-simulator")]
        wanted |= {f"{both}Info.plist"} | {f"{s}{file}" for s in slices for file in ("Info.plist", "PrivacyInfo.xcprivacy", library)}
        binaries += [s + library for s in slices]
    found = [f"{ios}: no {file} in it" for file in sorted(wanted - files)]
    with zipfile.ZipFile(package) as archive:
        for library in binaries:
            if library in files and archive.read(library)[:8] != bytes.fromhex("cffaedfe0c000001"):
                found.append(f"{ios}: {library} isn't a library for arm64")
    for dependency in (f'<dependency id="Iodine.CSUI" version="[{version}]"', '<dependency id="HarfBuzzSharp.NativeAssets.iOS"'):
        if dependency not in nuspec:
            found.append(f"{ios}: doesn't say {dependency}")
    return found


def android_problems(package, files, nuspec):
    """What an app's build for Android would miss in the package."""
    framework = "net11.0-android37.0"
    library = f"lib/{framework}/{android}.aar"
    wanted = {library, f"lib/{framework}/{android}.dll", f"lib/{framework}/{android}.xml", "licenses/wgpu/LICENSES.txt"}
    source = pathlib.Path(__file__).resolve().parent.parent / "src" / android / "buildTransitive"
    wanted |= {f"buildTransitive/{framework}/{file.name}" for file in source.iterdir()}
    wanted |= adapter | {"licenses/accesskit/LICENSE.llvm"}
    found = [f"{android}: no {file} in it" for file in sorted(wanted - files)]
    if library in files:
        with zipfile.ZipFile(package) as archive, zipfile.ZipFile(io.BytesIO(archive.read(library))) as inner:
            natives = set(inner.namelist())
        for abi in ("arm64-v8a", "x86_64"):
            for native in ("libaccesskit.so", "libwgpu_native.so"):
                if f"jni/{abi}/{native}" not in natives:
                    found.append(f"{android}: no {native} for {abi} in its library")
    ours = f'<dependency id="Iodine.CSUI" version="[{version}]"'
    for dependency in (ours, '<dependency id="ppy.SDL3-CS"', '<dependency id="HarfBuzzSharp.NativeAssets.Android"'):
        if dependency not in nuspec:
            found.append(f"{android}: doesn't say {dependency}")
    return found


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
    if name == core:
        problems += [f"{name}: no {file} in it" for file in sorted(adapter - files)]
    if name == ios:
        problems += ios_problems(package, files, nuspec)
    if name == android:
        problems += android_problems(package, files, nuspec)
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
