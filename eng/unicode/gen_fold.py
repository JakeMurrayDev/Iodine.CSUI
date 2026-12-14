#!/usr/bin/env python3
"""
Generates src/Iodine.CSUI/Collections/TextFilter.g.cs: for each character of the Basic Multilingual Plane outside ASCII that a
search ignoring case, accents, width and kana type should read differently, what it reads as, in lower case.

- A letter with accents reads as its base letter ("é" as "e"), a full-width or circled letter or digit as the plain
  one, a superscript digit as the digit, katakana as hiragana, and final sigma as sigma.
- A letter or number whose compatibility decomposition holds two or three letters reads as them: "ﬁ" as "fi", "Ⅻ" as
  "xii", "ǅ" as "dz". Hangul syllables read as themselves, as both sides of a search hold them whole.
- Some letters read as others without a decomposition saying so, as collation's base strength reads them: "ß" as "ss",
  "æ" as "ae", "œ" as "oe", and letters with a stroke as their base letter ("ł" as "l", "ø" as "o").

Marks, spaces and punctuation are not in the table: TextFilter skips them by their general category at run time.
A value from 0xE000 names a run of FoldExpansions: (value - 0xE000) / 4 is where it starts, the rest one less than
its length. No character reads as one in that range, which is for private use.

The output carries no comments, as the repository's code holds none: this script is where its format is explained.
It holds Unicode data, covered by the Unicode License v3: https://www.unicode.org/license.txt

    python3 -I eng/unicode/gen_fold.py > src/Iodine.CSUI/Collections/TextFilter.g.cs
"""
import unicodedata

UNICODE = "17.0.0"
assert unicodedata.unidata_version == UNICODE, f"Python has Unicode {unicodedata.unidata_version}, need {UNICODE}"

EXPANSION = 0xE000
MAX_EXPANSION = 3
ASCII_SYMBOLS = set("$+<=>^`|~")

# Read as others with no decomposition saying so (lower case; the filter lower cases before it looks).
BY_HAND = {
    "ß": "ss", "æ": "ae", "œ": "oe",
    "ł": "l", "ø": "o", "đ": "d", "ħ": "h", "ŧ": "t", "ƀ": "b", "ƶ": "z", "ǥ": "g", "ɨ": "i", "ʉ": "u",
    "ȼ": "c", "ɇ": "e", "ɉ": "j", "ɍ": "r", "ɏ": "y", "ⱥ": "a", "ȿ": "s", "ɀ": "z", "ꝁ": "k", "ꝉ": "l",
}


def ignorable(cat):
    return cat[0] in "MZP" or cat in ("Cc", "Cf")


def kana(ch):
    cp = ord(ch)
    if 0x30A1 <= cp <= 0x30F6 or cp in (0x30FD, 0x30FE):   # katakana and its iteration marks, as hiragana
        return chr(cp - 0x60)
    return ch


def read(ch):
    """One character of a decomposition as the filter reads it: '' when it leaves it out."""
    cat = unicodedata.category(ch)
    if cat[0] == "M" or ignorable(cat):
        return ""
    low = ch.lower()
    if len(low) != 1:
        low = ch
    if ord(low) < 0x80:
        return low if low.isalnum() or low in ASCII_SYMBOLS else ""
    if low in BY_HAND:
        return BY_HAND[low]
    return kana(low)


folds, expansions = {}, {}
for cp in range(0x80, 0x10000):
    if 0xD800 <= cp <= 0xDFFF or 0xAC00 <= cp <= 0xD7A3:   # surrogates; Hangul syllables stay whole
        continue
    c = chr(cp)
    cat = unicodedata.category(c)
    if ignorable(cat) or cat in ("Cn", "Co"):
        continue
    low = c.lower() if len(c.lower()) == 1 else c
    if low in BY_HAND:
        r = BY_HAND[low]
    else:
        decomposed = unicodedata.normalize("NFKD", c)
        r = "".join(read(x) for x in decomposed)
        # A decomposition into several letters folds only a letter or a number: a symbol ("㍿") stays itself.
        if len(r) > 1 and cat[0] not in "LN":
            continue
    # A fold outside the Basic Multilingual Plane (a few compatibility ideographs) needs two UTF-16 units: left as it is.
    if not r or len(r) > MAX_EXPANSION or any(ord(x) > 0xFFFF for x in r) or r == c or r == low:
        continue
    if len(r) == 1:
        assert not (EXPANSION <= ord(r) < 0xF900), (hex(cp), r)
        folds[cp] = ord(r)
    else:
        expansions[cp] = r
folds[0x03C2] = 0x03C3   # final sigma reads as sigma: a difference of form, as case is

# The expansions share one pool, each run stored once.
pool, at = "", {}
for r in sorted(set(expansions.values()), key=lambda s: (-len(s), s)):
    i = pool.find(r)
    if i < 0:
        i = len(pool)
        pool += r
    at[r] = i
for cp, r in expansions.items():
    v = EXPANSION + at[r] * 4 + len(r) - 1
    assert v < 0xF900, "the expansion pool outgrew the private use range"
    folds[cp] = v

keys = sorted(folds)


def rows(values):
    out = []
    for i in range(0, len(values), 16):
        out.append("        " + ", ".join(f"0x{v:04X}" for v in values[i:i + 16]) + ",")
    return "\n".join(out)


print(f"""namespace Iodine.CSUI;

public sealed partial class TextFilter
{{
    static ReadOnlySpan<ushort> FoldKeys => [
{rows(keys)}
    ];

    static ReadOnlySpan<ushort> FoldValues => [
{rows([folds[k] for k in keys])}
    ];

    static ReadOnlySpan<char> FoldExpansions => "{''.join(ch if 0x20 <= ord(ch) < 0x7F and ch not in '"\\\\' else f"\\u{ord(ch):04X}" for ch in pool)}";

    const int ExpansionBase = 0x{EXPANSION:04X}, MaxExpansion = {MAX_EXPANSION};
}}""")
