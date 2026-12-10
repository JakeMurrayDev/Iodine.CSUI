#!/usr/bin/env python3
"""
Generates src/Iodine.CSUI.Core/Text/UnicodeData.g.cs: per code point, the Line_Break class (UAX #14), the
Bidi_Class (UAX #9), the Grapheme_Cluster_Break and Indic_Conjunct_Break values (UAX #29), the Script, and
the few other properties those algorithms read, packed into 32 bits and stored as a two-level table; plus
the bidi paired brackets and the script tags.

Inputs, all of the same Unicode version (checked):
  - LineBreak.txt from the Unicode Character Database (pass its path);
  - Python's own unicodedata: Bidi_Class, East_Asian_Width, General_Category;
  - ICU (macOS's /usr/lib/libicucore.dylib, or pass another libicuuc): Grapheme_Cluster_Break,
    Indic_Conjunct_Break, Extended_Pictographic, Emoji_Presentation, Script;
  - HarfBuzz's Bidi_Mirroring_Glyph data for bracket pairs, from the libHarfBuzzSharp the build uses.

    python3 tools/unicode/gen_unicode.py <LineBreak.txt> <libHarfBuzzSharp> [libicu] > src/Iodine.CSUI.Core/Text/UnicodeData.g.cs
"""
import ctypes, sys, unicodedata

UNICODE = "17.0.0"
assert unicodedata.unidata_version == UNICODE, f"Python has Unicode {unicodedata.unidata_version}, need {UNICODE}"

LB = ["XX","BK","CR","LF","NL","SP","ZW","ZWJ","CM","WJ","GL","BA","HH","HY","BB","B2","CB","CL","CP","EX","IN","NS",
      "OP","QU","IS","NU","PO","PR","SY","AI","AK","AL","AP","AS","CJ","EB","EM","H2","H3","HL","ID","JL","JT","JV",
      "RI","SA","SG","VF","VI"]
BIDI = ["L","R","AL","EN","ES","ET","AN","CS","NSM","BN","B","S","WS","ON","LRE","LRO","RLE","RLO","PDF","LRI","RLI","FSI","PDI"]
GCB = ["Other","Control","CR","LF","Extend","ZWJ","RI","Prepend","SpacingMark","L","V","T","LV","LVT"]
INCB = ["None","Consonant","Extend","Linker"]
assert len(LB) <= 64 and len(BIDI) <= 32 and len(GCB) <= 16

icu = ctypes.CDLL(sys.argv[3] if len(sys.argv) > 3 else "/usr/lib/libicucore.dylib")
version = (ctypes.c_uint8 * 4)()
icu.u_getUnicodeVersion(version)
assert ".".join(str(x) for x in version[:3]) == UNICODE, f"ICU has Unicode {list(version)}, need {UNICODE}"
icu.u_getPropertyEnum.restype = ctypes.c_int32
icu.u_getPropertyEnum.argtypes = [ctypes.c_char_p]
icu.u_getIntPropertyValue.restype = ctypes.c_int32
icu.u_getIntPropertyValue.argtypes = [ctypes.c_int32, ctypes.c_int32]
icu.u_hasBinaryProperty.restype = ctypes.c_int8
icu.u_hasBinaryProperty.argtypes = [ctypes.c_int32, ctypes.c_int32]
icu.u_getPropertyValueName.restype = ctypes.c_char_p
icu.u_getPropertyValueName.argtypes = [ctypes.c_int32, ctypes.c_int32, ctypes.c_int32]
P_GCB, P_INCB, P_EP, P_EPRES, P_SCRIPT = (icu.u_getPropertyEnum(n) for n in
    (b"Grapheme_Cluster_Break", b"Indic_Conjunct_Break", b"Extended_Pictographic", b"Emoji_Presentation", b"Script"))
ICU_GCB = {"XX": "Other", "CN": "Control", "CR": "CR", "LF": "LF", "EX": "Extend", "ZWJ": "ZWJ", "RI": "RI",
           "PP": "Prepend", "SM": "SpacingMark", "L": "L", "V": "V", "T": "T", "LV": "LV", "LVT": "LVT"}
ICU_INCB = {"None": "None", "Consonant": "Consonant", "Extend": "Extend", "Linker": "Linker"}
def icu_value_name(prop, value, choice):
    name = icu.u_getPropertyValueName(prop, value, choice)
    return name.decode() if name else None
scripts = []   # ISO 15924 tags, in first-seen order; index 0 is Zyyy (Common)
def script_index(cp):
    tag = icu_value_name(P_SCRIPT, icu.u_getIntPropertyValue(cp, P_SCRIPT), 0)
    if tag not in scripts: scripts.append(tag)
    return scripts.index(tag)
script_index(0x20)
assert scripts == ["Zyyy"]

line_break = ["XX"] * 0x110000
with open(sys.argv[1], encoding="utf-8") as f:
    for line in f:
        line = line.split("#")[0].strip()
        if not line: continue
        cps, cls = [s.strip() for s in line.split(";")]
        lo, _, hi = cps.partition("..")
        for cp in range(int(lo, 16), int(hi or lo, 16) + 1): line_break[cp] = cls
for c in set(line_break): assert c in LB, c

# Bidi_Class of unassigned code points (DerivedBidiClass.txt @missing ranges): R and AL blocks, ET for
# currency symbols, BN for noncharacters and default ignorables, L elsewhere.
R_RANGES = [(0x0590,0x05FF),(0x07C0,0x085F),(0xFB1D,0xFB4F),(0x10800,0x10CFF),(0x10D40,0x10EBF),(0x10F00,0x10F2F),
            (0x10F70,0x10FFF),(0x1E800,0x1EC6F),(0x1ECC0,0x1ECFF),(0x1ED50,0x1EDFF),(0x1EF00,0x1EFFF)]
AL_RANGES = [(0x0600,0x07BF),(0x0860,0x08FF),(0xFB50,0xFDCF),(0xFDF0,0xFDFF),(0xFE70,0xFEFF),(0x10D00,0x10D3F),
             (0x10EC0,0x10EFF),(0x10F30,0x10F6F),(0x1EC70,0x1ECBF),(0x1ED00,0x1ED4F),(0x1EE00,0x1EEFF)]
def default_bidi(cp):
    if any(lo <= cp <= hi for lo, hi in R_RANGES): return "R"
    if any(lo <= cp <= hi for lo, hi in AL_RANGES): return "AL"
    if 0x20A0 <= cp <= 0x20CF: return "ET"
    if (cp & 0xFFFE) == 0xFFFE or 0xFDD0 <= cp <= 0xFDEF or 0xE0000 <= cp <= 0xE0FFF or 0x2060 <= cp <= 0x206F \
       or 0xFFF0 <= cp <= 0xFFF8 or 0x1BCA0 <= cp <= 0x1BCA3: return "BN"
    return "L"

def props(cp):
    if 0xD800 <= cp <= 0xDFFF:
        gc, bidi, ea = "Cs", "L", "N"
    else:
        ch = chr(cp)
        gc, bidi, ea = unicodedata.category(ch), unicodedata.bidirectional(ch), unicodedata.east_asian_width(ch)
        if not bidi: bidi = default_bidi(cp)
    v = LB.index(line_break[cp]) | (BIDI.index(bidi) << 6)
    if ea in ("F", "W", "H"): v |= 1 << 11
    if gc == "Pi": v |= 1 << 12
    if gc == "Pf": v |= 1 << 13
    # Extended_Pictographic & Cn, for LB30b: the unassigned code points of the emoji blocks.
    if gc == "Cn" and (0x1F000 <= cp <= 0x1FAFF or 0x1FC00 <= cp <= 0x1FFFD): v |= 1 << 14
    if gc in ("Mn", "Mc"): v |= 1 << 15
    v |= GCB.index(ICU_GCB[icu_value_name(P_GCB, icu.u_getIntPropertyValue(cp, P_GCB), 0)]) << 16
    v |= INCB.index(ICU_INCB[icu_value_name(P_INCB, icu.u_getIntPropertyValue(cp, P_INCB), 1)]) << 20
    if icu.u_hasBinaryProperty(cp, P_EP): v |= 1 << 22
    if icu.u_hasBinaryProperty(cp, P_EPRES): v |= 1 << 23
    v |= script_index(cp) << 24
    return v

values = [props(cp) for cp in range(0x110000)]

assert len(scripts) <= 256

def split(shift):
    block = 1 << shift
    blocks, index, seen = [], [], {}
    for b in range(0x110000 >> shift):
        chunk = tuple(values[b * block:(b + 1) * block])
        if chunk not in seen:
            seen[chunk] = len(blocks)
            blocks.append(chunk)
        index.append(seen[chunk])
    return index, blocks
# The block size that makes the two tables smallest.
SHIFT = min(range(4, 10), key=lambda sh: (lambda ib: len(ib[0]) * 2 + len(ib[1]) * (1 << sh) * 4)(split(sh)))
BLOCK = 1 << SHIFT
index, blocks = split(SHIFT)
assert len(blocks) < 65536

# Paired brackets (BD14-BD16): an opening (Ps) or closing (Pe) punctuation mark that mirrors to its pair.
hb = ctypes.CDLL(sys.argv[2])
hb.hb_unicode_funcs_get_default.restype = ctypes.c_void_p
hb.hb_unicode_mirroring.restype = ctypes.c_uint32
hb.hb_unicode_mirroring.argtypes = [ctypes.c_void_p, ctypes.c_uint32]
funcs = hb.hb_unicode_funcs_get_default()
brackets = []
for cp in range(0x110000):
    if 0xD800 <= cp <= 0xDFFF: continue
    gc = unicodedata.category(chr(cp))
    if gc not in ("Ps", "Pe") or not unicodedata.mirrored(chr(cp)): continue
    pair = hb.hb_unicode_mirroring(funcs, cp)
    if pair == cp: continue
    brackets.append((cp, pair, 1 if gc == "Ps" else 2))

out = []
w = out.append
w("// <auto-generated>")
w(f"// Generated by tools/unicode/gen_unicode.py from Unicode {UNICODE} (LineBreak.txt, Python's unicodedata) and")
w("// HarfBuzz's Bidi_Mirroring_Glyph data. Do not edit: run the script again.")
w("// Unicode data is covered by the Unicode License v3: https://www.unicode.org/license.txt")
w("// </auto-generated>")
w("namespace Iodine.CSUI.Typography;")
w("")
w("/// <summary>Line_Break classes (UAX #14), in the order the generated table uses.</summary>")
w("internal enum LineBreakClass : byte { " + ", ".join(LB) + " }")
w("")
w("/// <summary>Bidi_Class values (UAX #9), in the order the generated table uses.</summary>")
w("internal enum BidiClass : byte { " + ", ".join(BIDI) + " }")
w("")
w("/// <summary>Grapheme_Cluster_Break values (UAX #29), in the order the generated table uses.</summary>")
w("internal enum GraphemeBreakClass : byte { " + ", ".join(GCB) + " }")
w("")
w("/// <summary>Indic_Conjunct_Break values (UAX #29), in the order the generated table uses.</summary>")
w("internal enum IndicConjunctBreak : byte { " + ", ".join(INCB) + " }")
w("")
w("internal static partial class UnicodeData")
w("{")
w(f"    public const string Version = \"{UNICODE}\";")
w(f"    const int Shift = {SHIFT};")
w("")
w(f"    // {len(index)} block numbers, one per {BLOCK} code points.")
w("    static ReadOnlySpan<ushort> Index => [")
for i in range(0, len(index), 32): w("        " + ", ".join(str(x) for x in index[i:i + 32]) + ",")
w("    ];")
w("")
w(f"    // {len(blocks)} distinct blocks of {BLOCK} packed values.")
w("    static ReadOnlySpan<uint> Blocks => [")
for blk in blocks:
    for i in range(0, BLOCK, 16): w("        " + ", ".join(f"0x{x:08X}" for x in blk[i:i + 16]) + ",")
w("    ];")
w("")
w(f"    // {len(brackets)} paired brackets: code point, its pair, 1 opening or 2 closing; sorted by code point.")
w("    static ReadOnlySpan<int> BracketData => [")
for i in range(0, len(brackets), 8): w("        " + ", ".join(f"0x{c:04X}, 0x{p:04X}, {t}" for c, p, t in brackets[i:i + 8]) + ",")
w("    ];")
w("")
w(f"    // {len(scripts)} scripts: their ISO 15924 tags, as HarfBuzz takes them (hb_script_t), by script number.")
w("    static ReadOnlySpan<uint> ScriptTags => [")
tags = [int.from_bytes(t.encode(), "big") for t in scripts]
for i in range(0, len(tags), 12): w("        " + ", ".join(f"0x{t:08X}" for t in tags[i:i + 12]) + ",")
w("    ];")
w("")
w("    public const int CommonScript = 0;")
w(f"    public const int InheritedScript = {scripts.index('Zinh')};")
w(f"    public const int UnknownScript = {scripts.index('Zzzz')};")
w("}")
print("\n".join(out))
print(f"shift {SHIFT}: index {len(index)} ({len(index) * 2 / 1024:.0f} KB), blocks {len(blocks)} ({len(blocks) * BLOCK * 4 / 1024:.0f} KB), brackets {len(brackets)}, scripts {len(scripts)}", file=sys.stderr)
