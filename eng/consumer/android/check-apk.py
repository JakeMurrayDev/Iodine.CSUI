"""Looks inside an Android app made from the packages: python3 -I eng/consumer/android/check-apk.py <apk>.

It must hold the framework's four native libraries and its own for both processors, and nothing of the desktop's. Each is
laid out for memory pages of 16 KB, which newer phones have and Google Play demands, and carries nothing for a debugger.
"""
import struct
import sys
import zipfile

if len(sys.argv) != 2:
    sys.exit(__doc__)
problems = []
libraries = {"libConsumer.so", "libHarfBuzzSharp.so", "libSDL3.so", "libaccesskit.so", "libwgpu_native.so"}
with zipfile.ZipFile(sys.argv[1]) as apk:
    names = apk.namelist()
    for abi in ("arm64-v8a", "x86_64"):
        found = {n.rsplit("/", 1)[1] for n in names if n.startswith(f"lib/{abi}/")}
        if found != libraries:
            problems.append(f"{abi} has {sorted(found)}, not {sorted(libraries)}")
        for name in sorted(found):
            elf = apk.read(f"lib/{abi}/{name}")
            table, = struct.unpack_from("<Q", elf, 32)
            size, count = struct.unpack_from("<HH", elf, 54)
            segments = [table + i * size for i in range(count)]
            pages = [struct.unpack_from("<Q", elf, s + 48)[0] for s in segments if struct.unpack_from("<I", elf, s)[0] == 1]
            if not pages or min(pages) < 16384:
                problems.append(f"{abi}/{name} isn't laid out for pages of 16 KB")
            if b".debug_info\0" in elf:
                problems.append(f"{abi}/{name} carries what only a debugger reads")
            print(f"      {abi}/{name}: {len(elf):,} bytes")
    others = {n.split("/")[1] for n in names if n.startswith("lib/")} - {"arm64-v8a", "x86_64"}
    if others:
        problems.append(f"it is for {sorted(others)} too, for which there is no wgpu")
    problems += [f"{n} is the desktop's" for n in names if n.endswith((".dylib", ".dll"))]
if problems:
    sys.exit("\n".join(problems))
