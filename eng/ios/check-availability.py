"""Finds what the framework asks of iOS that its oldest supported version doesn't have: python3 -I eng/ios/check-availability.py [--list].

The Objective-C runtime is called by names in strings, so no compiler sees that a name is newer than the version an app may
run on, and there the app dies as it is called. This reads the installed SDK's headers, through the preprocessor, for the
version each class, protocol, method, property and constant came with, and compares every string in the C# files that call
the runtime, and every C function they import. A name is too new:

- if everything in the headers by that name is newer than the minimum, or
- if a class named in the same file has it, and is newer or got it later: other classes had `initWithDelegate:` long before
  `UIPencilInteraction` did.

A name the code does without where it is missing goes in newer-names.txt, beside this file, with how. A line there that
nothing needs any more fails too. What a number stands for, such as an enumeration's value, isn't seen. It needs a Mac with
Xcode, and takes a few seconds. --list prints every name that is newer, on the list or not.
"""
import collections
import pathlib
import re
import subprocess
import sys

here = pathlib.Path(__file__).resolve().parent
root = here.parent.parent
sources = sorted(p for p in (root / "src").rglob("*.cs") if not {"obj", "bin"} & set(p.parts))
minimum = re.search(r"<SupportedOSPlatformVersion>([\d.]+)<", (root / "samples/Phone.props").read_text())[1]
frameworks = ["Foundation", "UIKit", "QuartzCore", "Metal", "CoreGraphics", "CoreText", "ImageIO", "PhotosUI", "UniformTypeIdentifiers",
              "UserNotifications", "AVFoundation", "CoreHaptics", "LinkPresentation"]


def version(text):
    return tuple(int(n) for n in (text + ".0").split(".")[:2])


def named(v):
    return ".".join(map(str, v))


def since(text, outer=(0, 0)):
    """The version a declaration came with, by its attributes: the outer one's if it says nothing; None if never on iOS."""
    if re.search(r"availability\(ios,unavailable\)|__attribute__\(\(unavailable", text):
        return None
    found = re.search(r"availability\(ios,introduced=([\d.]+)", text)
    return max(outer, version(found[1])) if found else outer


def headers():
    """What each name is in the SDK: (owner, version) for every declaration of it, and what each class is under."""
    imports = "".join(f"#import <{f}/{f}.h>\n" for f in frameworks)
    run = subprocess.run(["xcrun", "-sdk", "iphonesimulator", "clang", "-E", "-P", "-x", "objective-c", "-target",
                          f"arm64-apple-ios{minimum}-simulator", "-"], input=imports, capture_output=True, text=True)
    if run.returncode:
        sys.exit("The SDK's headers can't be read. Is Xcode installed and chosen (xcode-select -p)?\n" + run.stderr)
    names, parents = collections.defaultdict(set), {}
    owner, outer, pushed, waiting = None, (0, 0), [(0, 0)], ""

    def add(name, by, when):
        if when is not None:
            names[name].add((by, when))

    for line in run.stdout.splitlines():
        if line.startswith("#pragma clang attribute"):
            if "push" in line:
                pushed.append(pushed[-1])
            if "pop" in line:
                pushed.pop()
            elif "(__attribute__" in line and (when := since(line, pushed[-1])):
                pushed[-1] = when
            continue
        if line.startswith("#"):
            continue
        if re.match(r"\s*@end\b", line):
            owner, waiting = None, ""
            continue
        if re.match(r"\s*@(optional|required|public|private|protected|package)\s*$", line) or owner and not waiting and re.match(r"\s*<", line):
            continue
        waiting = f"{waiting} {line.strip()}" if waiting else line.strip()
        if m := re.search(r"@(interface|protocol)\s+(\w+)(?!\w)(?!\s*[;,])", waiting):
            owner = m[2]
            outer = since(waiting, pushed[-1])
            if m[1] == "interface" and "(" not in waiting[m.end():].split("<")[0]:
                add(owner, None, outer)
                if under := re.match(r"\s*(?:<[^:{]*>)?\s*:\s*(\w+)", waiting[m.end():]):
                    parents[owner] = under[1]
            elif m[1] == "protocol":
                add(owner, None, outer)
            waiting = ""
            continue
        if not waiting.endswith((";", "}")):
            continue
        text, waiting = waiting, ""
        when = None if owner and outer is None else since(text, outer if owner else pushed[-1])
        bare = re.sub(r"__attribute__\(\((?:[^()]|\((?:[^()]|\([^()]*\))*\))*\)\)", "", text)
        if owner and bare.startswith("@property"):
            name = re.search(r"\(\s*\^\s*\w*\s*(\w+)\s*\)", bare) or re.search(r"(\w+)\s*;", bare)
            if name:
                getter = re.search(r"getter\s*=\s*(\w+)", bare)
                setter = re.search(r"setter\s*=\s*(\w+:)", bare)
                add(getter[1] if getter else name[1], owner, when)
                add(setter[1] if setter else f"set{name[1][0].upper()}{name[1][1:]}:", owner, when)
        elif owner and bare[:1] in "+-":
            flat = bare
            while (shorter := re.sub(r"\([^()]*\)|\[[^\[\]]*\]", " ", flat)) != flat:
                flat = shorter
            parts = re.findall(r"(\w*)\s*:", flat)
            name = "".join(p + ":" for p in parts) if parts else (re.search(r"(\w+)\s*;", flat) or [None, None])[1]
            if name:
                add(name, owner, when)
        elif not owner and re.match(r"extern\b", bare) and (name := re.search(r"(\w+)\s*(?:\(.*\)\s*)?;$", bare)):
            add(name[1], None, when)
    return names, parents


def nearest(names, parents, cls, name):
    """What a class has by a name: its own, or that of the nearest class above it."""
    while cls:
        if found := [(by, when) for by, when in names[name] if by == cls]:
            return found
        cls = parents.get(cls)
    return []


def main():
    names, parents = headers()
    if len(names) < 10000 or ("UITouch", (17, 5)) not in names["rollAngle"]:
        sys.exit(f"The SDK's headers aren't read as they should be: {len(names)} names.")
    least = version(minimum)
    allowed = {}
    for line in (here / "newer-names.txt").read_text().splitlines():
        if line and not line.startswith("#"):
            file, name, how = line.split(maxsplit=2)
            allowed[file, name] = how
    needed, wrong = set(), 0
    for path in sources:
        code = path.read_text(encoding="utf-8-sig")
        calls = re.search(r"\bObjC\.|libobjc", code)
        if not calls and "System/Library/Frameworks" not in code:
            continue
        code = re.sub(r"(?m)^\s*///.*$", "", code)
        said = {m[1]: code.count("\n", 0, m.start()) + 1 for m in re.finditer(r'"([A-Za-z_][\w:]*)"', code) if calls}
        said |= {m[1]: code.count("\n", 0, m.start()) + 1 for m in re.finditer(r"\bpartial\s+[\w.*]+\s+(\w+)\(", code)}
        classes = [name for name in said if name in parents]
        for name, line in said.items():
            if name not in names:
                continue
            here_too = [d for c in classes for d in nearest(names, parents, c, name)]
            newer = [(by, when) for by, when in here_too if when > least and not (by in said and names[by] == {(None, when)})]
            if not newer and not here_too and min(when for _, when in names[name]) > least:
                newer = [min(names[name], key=lambda d: (d[1], d[0] or ""))]
            for by, when in sorted(set(newer), key=lambda d: (d[1], d[0] or "")):
                key = path.name, f"{by}.{name}" if by else name
                needed.add(key)
                if key in allowed and "--list" not in sys.argv:
                    continue
                wrong += key not in allowed
                print(f"{path.relative_to(root)}:{line}: {key[1]} is iOS {named(when)}'s" + (f" ({allowed[key]})" if key in allowed else ""))
    for file, name in sorted(allowed.keys() - needed):
        wrong += 1
        print(f"eng/ios/newer-names.txt: {file} doesn't need {name} any more")
    if wrong:
        sys.exit(f"{wrong} to look at. An app runs on iOS {minimum} too: ask ObjC.Responds first, or for the class, and note it in eng/ios/newer-names.txt.")
    print(f"Nothing asks iOS {minimum} for what it doesn't have: it does without {len(needed)} newer names.")


main()
