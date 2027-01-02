#!/usr/bin/env python3
"""Build the Iodine.CSUI documentation site.

    python3 -I site/build.py

Reads the page fragments in site/content, the template, styles and script in site/theme, and the C# in
site/snippets, and writes a static site to site/public. Standard library only. The examples that tests run are
in tests/Iodine.CSUI.Tests/Samples/GuideExamples.cs; site/snippets compiles that file too.

A page fragment shows code with placeholders:

    <snippet name="counter"/>                  a #region from the C# files above, dedented
    <snippet name="usings program counter"/>   several regions, one after another, as one block
    <snippet name="program" title="Program.cs"/>
    <codeblock lang="xml" title="Counter.csproj">...</codeblock>   code that is not C# (xml, shell)

C# is highlighted here, at build time, into spans; the pages need no script to show it. Headings get ids and
the "on this page" list; screenshots are copied from docs/assets/ and scaled down with macOS's sips. At the end the
output is checked: every internal link and anchor resolves, every asset exists, nothing is fetched from
elsewhere. The build fails on any problem.
"""

from __future__ import annotations

import html
import re
import shutil
import subprocess
import sys
from pathlib import Path

SITE = Path(__file__).resolve().parent
ROOT = SITE.parent
CONTENT = SITE / "content"
THEME = SITE / "theme"
SNIPPETS = SITE / "snippets"
TESTED = ROOT / "tests" / "Iodine.CSUI.Tests" / "Samples" / "GuideExamples.cs"
OUT = SITE / "public"
ASSETS = OUT / "assets"
DOCS = ROOT / "docs"

# slug, title in the sidebar and <h1>, sidebar group, description for <meta>
PAGES = [
    ("index", "Overview", "Introduction",
     "Iodine.CSUI is a GPU-rendered UI framework for C#: retained nodes, fine-grained signals, and frames that allocate nothing."),
    ("getting-started", "Getting started", "Introduction",
     "Make a project, open a window and build a first counter with Iodine.CSUI."),
    ("signals", "Signals", "Core",
     "Signals, memos and effects: how Iodine.CSUI knows what to update, and nothing else."),
    ("nodes", "Nodes and styling", "Core",
     "Building a tree of nodes, styling it with the fluent API, and styling states such as hover and focus."),
    ("layout", "Layout", "Core",
     "Flex rows and columns, wrapping, grids, aspect ratios, positioning and scrolling."),
    ("lists", "Lists and conditionals", "Core",
     "Keyed lists with For, conditional content with Show, and virtual lists for any number of rows."),
    ("if-you-are-about-to-write", "If you are about to write…", "Core",
     "Timers, events, flags and other code an app doesn't need, each beside the framework's own way."),
    ("text-input", "Text and input", "Interface",
     "Text styles and fonts, wrapping and truncation, text fields, focus and keys, actions and keymaps, drag and drop."),
    ("drawing", "Drawing", "Interface",
     "Gradients, images, SVG, paths and canvases, opacity and transforms, clips, overlays and scroll views."),
    ("animation", "Time and animation", "Interface",
     "Timers, posting work to the UI thread, animated values, tweens, springs, frame callbacks and async resources."),
    ("services", "Services", "Interface",
     "Context, error boundaries, and themes with light and dark mode."),
    ("behaviour", "Behaviour", "Interface",
     "Popups beside a trigger or over the window, groups the arrow keys move through, enter and exit states, typeahead and placing."),
    ("building-blocks", "Building blocks", "Interface",
     "Platform conventions, keyed collections, selection, selectable lists, dialog buttons, access keys and forms."),
    ("components", "Headless primitives", "Interface",
     "Controls with behaviour and no look, a port of Base UI: toggles, check boxes, tabs, sliders, popovers, dialogs and menus."),
    ("skins", "The Mac skin", "Interface",
     "The headless controls drawn as AppKit draws its own, in light and dark: buttons, fields, lists, tables and popups."),
    ("windows-skin", "The Windows skin", "Interface",
     "The headless controls drawn as WinUI 3 draws its own, in light and dark: buttons, fields, lists, menus and dialogs."),
    ("linux-skin", "The Linux skin", "Interface",
     "The headless controls drawn as GNOME's libadwaita draws its own, in light and dark: buttons, rows, lists, menus and dialogs."),
    ("ios-skin", "The iPhone and iPad skin", "Interface",
     "The headless controls drawn as UIKit draws its own, with Liquid Glass: buttons, fields, wheels, dates, menus and alerts."),
    ("shell", "Menus, dialogs and the tray", "Interface",
     "Menu bars, file dialogs, the tray, notifications, and dragging files and text between apps."),
    ("tools", "Accessibility, testing and tools", "Shipping",
     "The accessibility tree and screen readers, testing with Iodine.CSUI.Testing, the inspector and memory."),
    ("performance", "Performance", "Shipping",
     "How interaction frames stay free of allocation, and what the benchmark measures."),
]

# Screenshots copied from docs/assets/, by name, with the longest side they are scaled to.
SCREENSHOTS = {
    "table-signals": 1600,
    "gallery-signals": 1600,
    "layout-signals": 1600,
    "services-signals": 1600,
    "form-signals": 1440,
    "inspector-signals": 1600,
    "devtools-signals": 1350,
    "devtools-graph-signals": 1350,
    "mac-skin": 1600,
    "mac-menus": 1600,
    "win-skin": 1600,
    "win-menus": 1600,
    "win-dates": 1600,
    "adw-skin": 1600,
    "adw-menus": 1600,
    "ios-skin": 1600,
    "ios-menus": 1600,
}

SITE_NAME = "Iodine.CSUI"
LONGEST_LINE = 100   # characters a code line may have before the build warns

errors: list[str] = []
warnings: list[str] = []


def fail(message: str) -> None:
    errors.append(message)


def warn(message: str) -> None:
    warnings.append(message)


# ====================================================================================== snippets

REGION = re.compile(r"^\s*#region\s+(\S+)\s*$")
ENDREGION = re.compile(r"^\s*#endregion\b")


def dedent(lines: list[str]) -> str:
    while lines and not lines[0].strip():
        lines = lines[1:]
    while lines and not lines[-1].strip():
        lines = lines[:-1]
    indents = [len(l) - len(l.lstrip(" ")) for l in lines if l.strip()]
    cut = min(indents) if indents else 0
    return "\n".join(l[cut:].rstrip() if l.strip() else "" for l in lines)


def load_snippets() -> dict[str, tuple[str, str]]:
    """Every #region in site/snippets/*.cs and the tested examples, by name: (code, file name)."""
    snippets: dict[str, tuple[str, str]] = {}
    for path in [*sorted(SNIPPETS.glob("*.cs")), TESTED]:
        lines = path.read_text(encoding="utf-8").splitlines()
        stack: list[tuple[str, int]] = []
        for i, line in enumerate(lines):
            m = REGION.match(line)
            if m:
                stack.append((m.group(1), i))
                continue
            if ENDREGION.match(line):
                if not stack:
                    fail(f"{path.name}:{i + 1}: #endregion without #region")
                    continue
                name, start = stack.pop()
                body = [l for l in lines[start + 1:i] if not REGION.match(l) and not ENDREGION.match(l)]
                if name in snippets:
                    fail(f"{path.name}:{start + 1}: region '{name}' is also in {snippets[name][1]}")
                snippets[name] = (dedent(body), path.name)
        for name, start in stack:
            fail(f"{path.name}:{start + 1}: region '{name}' is never closed")
    return snippets


# ====================================================================================== highlighting

KEYWORDS = set("""
abstract as base bool break byte case catch char checked class const continue decimal default delegate do
double else enum event explicit extern false finally fixed float for foreach goto if implicit in int interface
internal is lock long namespace new null object operator out override params private protected public readonly
ref return sbyte sealed short sizeof stackalloc static string struct switch this throw true try typeof uint ulong
unchecked unsafe ushort using virtual void volatile while
var async await record with init get set nameof when not and or yield partial required scoped global dynamic
nint nuint
""".split())

# Keywords that name a type: a PascalCase word after one of these is being declared (int Id, string Name).
TYPE_KEYWORDS = set("bool byte char decimal double float int long object sbyte short string uint ulong ushort var void nint nuint dynamic".split())
DECLARES_TYPE = {"class", "struct", "record", "interface", "enum", "new"}

IDENT = re.compile(r"@?[A-Za-z_][A-Za-z0-9_]*")
NUMBER = re.compile(
    r"0[xX][0-9a-fA-F_]+[uUlL]*"
    r"|0[bB][01_]+[uUlL]*"
    r"|\d[\d_]*(?:\.\d[\d_]*)?(?:[eE][+-]?\d+)?[fFdDmMuUlL]{0,2}"
)
OPERATORS = ["=>", "==", "!=", "&&", "||", "??", "?.", "..", "++", "--", "+=", "-=", "^=", "|=", "&=", "*=", "/="]


def esc(text: str) -> str:
    return html.escape(text, quote=False)


def span(cls: str, text: str) -> str:
    return f'<span class="{cls}">{esc(text)}</span>' if text else ""


STRING_START = re.compile(r'(\$*)(@?)(\$*)("{3,}|"|\')')


def lex_string(src: str, i: int):
    """A string or char literal at i: (end, parts). Parts are ('s', text) or ('hole', open, expr, fmt, close)."""
    m = STRING_START.match(src, i)
    if not m:
        return None
    dollars = len(m.group(1)) + len(m.group(3))
    verbatim = bool(m.group(2))
    quote = m.group(4)
    start = i
    j = m.end()
    parts: list = []
    buf = src[start:j]

    def flush():
        nonlocal buf
        if buf:
            parts.append(("s", buf))
            buf = ""

    if quote == "'":
        while j < len(src) and src[j] != "'" and src[j] != "\n":
            j += 2 if src[j] == "\\" else 1
        j = min(j + 1, len(src))
        return j, [("s", src[start:j])]

    raw = len(quote) >= 3
    brace = "{" * max(dollars, 1) if raw else "{"
    close = "}" * max(dollars, 1) if raw else "}"
    interpolated = dollars > 0
    n = len(src)
    while j < n:
        ch = src[j]
        if raw:
            if src.startswith(quote, j):
                buf += quote
                j += len(quote)
                break
        else:
            if ch == '"':
                if verbatim and src.startswith('""', j):
                    buf += '""'
                    j += 2
                    continue
                buf += ch
                j += 1
                break
            if ch == "\\" and not verbatim:
                buf += src[j:j + 2]
                j += 2
                continue
            if ch == "\n" and not verbatim:
                break
        if interpolated and src.startswith(brace, j):
            if not raw and src.startswith("{{", j):
                buf += "{{"
                j += 2
                continue
            # a hole: find its end, at depth 0, skipping nested strings
            k = j + len(brace)
            depth = 0
            fmt_at = -1
            while k < n:
                c = src[k]
                if c in "\"'" or (c in "$@" and k + 1 < n and src[k + 1] in "\"$@"):
                    nested = lex_string(src, k)
                    if nested:
                        k = nested[0]
                        continue
                if c in "([{":
                    depth += 1
                elif c in ")]}":
                    if depth == 0 and src.startswith(close, k):
                        break
                    depth -= 1
                elif c == ":" and depth == 0 and fmt_at < 0 and not src.startswith("::", k) and src[k - 1] != ":":
                    fmt_at = k
                k += 1
            flush()
            expr_end = fmt_at if fmt_at >= 0 else k
            parts.append(("hole", brace, src[j + len(brace):expr_end], src[fmt_at:k] if fmt_at >= 0 else "", close))
            j = k + len(close)
            continue
        buf += ch
        j += 1
    flush()
    return j, parts


def generic_end(src: str, j: int) -> int:
    """If src[j] opens type arguments (<int>, <IReadOnlyList<Todo>>), the index after them, else -1."""
    depth = 0
    k = j
    limit = min(len(src), j + 120)
    while k < limit:
        ch = src[k]
        if ch == "<":
            depth += 1
        elif ch == ">":
            depth -= 1
            if depth == 0:
                return k + 1
        elif not (ch.isalnum() or ch in "_.,?[] ()"):
            return -1
        k += 1
    return -1


def next_char(src: str, j: int) -> tuple[str, int]:
    while j < len(src) and src[j] in " \t":
        j += 1
    return (src[j] if j < len(src) else ""), j


def highlight_cs(src: str) -> str:
    out: list[str] = []
    i = 0
    n = len(src)
    prev = ""           # the last significant token
    prev_word = False   # whether it was a word (identifier or keyword)
    in_using = False    # inside a using or namespace directive: names are plain

    while i < n:
        ch = src[i]

        if ch.isspace():
            j = i
            while j < n and src[j].isspace():
                j += 1
            out.append(esc(src[i:j]))
            i = j
            continue

        if src.startswith("//", i):
            j = src.find("\n", i)
            j = n if j < 0 else j
            out.append(span("c", src[i:j]))
            i = j
            continue
        if src.startswith("/*", i):
            j = src.find("*/", i + 2)
            j = n if j < 0 else j + 2
            out.append(span("c", src[i:j]))
            i = j
            continue

        if ch in "\"'" or (ch in "$@" and i + 1 < n and src[i + 1] in "\"$@"):
            lexed = lex_string(src, i)
            if lexed:
                end, parts = lexed
                for part in parts:
                    if part[0] == "s":
                        out.append(span("s", part[1]))
                    else:
                        _, open_, expr, fmt, close = part
                        out.append(span("si", open_))
                        out.append(highlight_cs(expr))
                        if fmt:
                            out.append(span("s", fmt))
                        out.append(span("si", close))
                i = end
                prev, prev_word = '"', False
                continue

        if ch.isdigit():
            m = NUMBER.match(src, i)
            out.append(span("n", m.group(0)))
            i = m.end()
            prev, prev_word = "0", False
            continue

        m = IDENT.match(src, i)
        if m:
            word = m.group(0)
            j = m.end()
            after, at = next_char(src, j)
            cls = ""
            if in_using:
                cls = "k" if word in KEYWORDS else ""
            elif prev in (".", "?."):
                if after == "(":
                    cls = "f"
                elif after == "<" and generic_end(src, at) > 0 and next_char(src, generic_end(src, at))[0] == "(":
                    cls = "f"
                else:
                    cls = "m"
            elif word in KEYWORDS:
                cls = "k"
                if word in ("using", "namespace") and prev in ("", ";", "}", "{"):
                    # a directive (using Iodine;), not a declaration (using var w = …)
                    end = src.find(";", j)
                    statement = src[j:end] if end >= 0 else ""
                    in_using = end >= 0 and "=" not in statement and "(" not in statement
            elif prev_word and prev in DECLARES_TYPE:
                cls = "t"
            elif after == ":" and not src.startswith("::", at) and prev in ("(", ",", "{"):
                cls = "m" if prev == "{" else ""   # a property pattern, or a named argument
            elif after == "(":
                cls = "f"
            elif after == "<" and generic_end(src, at) > 0:
                cls = "f" if next_char(src, generic_end(src, at))[0] == "(" else "t"
            elif word[0].isupper():
                declared = (prev_word and prev not in KEYWORDS) or prev in TYPE_KEYWORDS or prev in (">", "]", "?")
                if declared and after in (",", ")", ";", "=", "{", "") and not src.startswith("==", at):
                    cls = ""   # a name being declared: int Id, Rgba Panel = …
                elif after == "=" and not src.startswith("==", at) and not src.startswith("=>", at) and prev in ("{", ","):
                    cls = "m"  # an initializer: with { Email = … }
                else:
                    cls = "t"
            out.append(span(cls, word) if cls else esc(word))
            i = j
            prev, prev_word = word, True
            continue

        op = next((o for o in OPERATORS if src.startswith(o, i)), ch)
        if op == ";":
            in_using = False
        out.append(esc(op))
        i += len(op)
        prev, prev_word = op, False

    return "".join(out)


def highlight_xml(src: str) -> str:
    out: list[str] = []
    pos = 0
    for m in re.finditer(r"<!--.*?-->|<(/?)([\w.:-]+)((?:\s+[\w.:-]+\s*=\s*\"[^\"]*\")*)\s*(/?)>", src, re.S):
        out.append(esc(src[pos:m.start()]))
        if m.group(0).startswith("<!--"):
            out.append(span("c", m.group(0)))
        else:
            out.append(esc("<" + m.group(1)) + span("k", m.group(2)))
            for a in re.finditer(r"(\s+)([\w.:-]+)(\s*=\s*)(\"[^\"]*\")", m.group(3)):
                out.append(esc(a.group(1)) + span("m", a.group(2)) + esc(a.group(3)) + span("s", a.group(4)))
            out.append(esc(m.group(4) + ">"))
        pos = m.end()
    out.append(esc(src[pos:]))
    return "".join(out)


def highlight_shell(src: str) -> str:
    out: list[str] = []
    for line in src.split("\n"):
        if line.lstrip().startswith("#"):
            out.append(span("c", line))
            continue
        words = re.split(r"(\s+)", line)
        first = True
        piece: list[str] = []
        for w in words:
            if not w or w.isspace():
                piece.append(esc(w))
            elif first:
                piece.append(span("f", w))
                first = False
            elif w.startswith("-"):
                piece.append(span("m", w))
            else:
                piece.append(esc(w))
        out.append("".join(piece))
    return "\n".join(out)


HIGHLIGHTERS = {"csharp": highlight_cs, "xml": highlight_xml, "shell": highlight_shell, "text": esc}


def code_block(code: str, lang: str, title: str | None, label: str) -> str:
    for number, line in enumerate(code.split("\n"), 1):
        if len(line) > LONGEST_LINE:
            warn(f"{label}: line {number} is {len(line)} characters")
    body = HIGHLIGHTERS[lang](code)
    head = f'<div class="code-head">{esc(title)}</div>' if title else ""
    return (f'<div class="code">{head}'
            f'<button class="copy" type="button" hidden>Copy</button>'
            f'<pre tabindex="0"><code class="lang-{lang}">{body}</code></pre></div>')


# ====================================================================================== pages

ATTR = re.compile(r'(\w+)="([^"]*)"')
SNIPPET_TAG = re.compile(r"<snippet\s+([^>]*?)\s*/>")
CODEBLOCK_TAG = re.compile(r"<codeblock\s+([^>]*)>\n?(.*?)\n?\s*</codeblock>", re.S)
HEADING = re.compile(r"<(h[23])([^>]*)>(.*?)</\1>", re.S)


def slugify(text: str) -> str:
    text = re.sub(r"<[^>]+>", "", text)
    text = html.unescape(text).lower()
    text = re.sub(r"[^a-z0-9]+", "-", text).strip("-")
    return text or "section"


def expand(fragment: str, page: str, snippets: dict, used: set) -> str:
    def snippet(m: re.Match) -> str:
        attrs = dict(ATTR.findall(m.group(1)))
        unknown = set(attrs) - {"name", "title"}
        if unknown:
            fail(f"{page}: <snippet> has unknown attributes {sorted(unknown)}")
        names = attrs.get("name", "").split()
        if not names:
            fail(f"{page}: <snippet> without a name")
            return ""
        pieces = []
        for name in names:
            if name not in snippets:
                fail(f"{page}: no region named '{name}' in site/snippets")
                continue
            used.add(name)
            pieces.append(snippets[name][0])
        return code_block("\n\n".join(pieces), "csharp", attrs.get("title"), f"{page} <snippet name=\"{' '.join(names)}\">")

    def codeblock(m: re.Match) -> str:
        attrs = dict(ATTR.findall(m.group(1)))
        lang = attrs.get("lang", "text")
        if lang not in HIGHLIGHTERS:
            fail(f"{page}: <codeblock> has unknown lang '{lang}'")
            lang = "text"
        code = dedent(m.group(2).split("\n"))
        return code_block(html.unescape(code), lang, attrs.get("title"), f"{page} <codeblock>")

    fragment = CODEBLOCK_TAG.sub(codeblock, fragment)
    fragment = SNIPPET_TAG.sub(snippet, fragment)
    if "<snippet" in fragment or "<codeblock" in fragment:
        fail(f"{page}: a <snippet> or <codeblock> placeholder was not understood")
    return fragment


def add_headings(fragment: str, page: str) -> tuple[str, list[tuple[str, str, str]]]:
    toc: list[tuple[str, str, str]] = []
    seen: set[str] = set()

    def heading(m: re.Match) -> str:
        tag, attrs, inner = m.group(1), m.group(2), m.group(3)
        id_match = re.search(r'\bid="([^"]+)"', attrs)
        ident = id_match.group(1) if id_match else slugify(inner)
        base, k = ident, 2
        while ident in seen:
            ident = f"{base}-{k}"
            k += 1
        seen.add(ident)
        if not id_match:
            attrs = f' id="{ident}"' + attrs
        plain = re.sub(r"<[^>]+>", "", inner).strip()
        toc.append((tag, ident, plain))
        anchor = (f'<a class="anchor" href="#{ident}"><span aria-hidden="true">#</span>'
                  f'<span class="visually-hidden">Link to this section</span></a>')
        return f"<{tag}{attrs}>{inner}{anchor}</{tag}>"

    return HEADING.sub(heading, fragment), toc


def nav_html(current: str) -> str:
    lines = []
    group = None
    for slug, title, grp, _ in PAGES:
        if grp != group:
            if group is not None:
                lines.append("    </ul>")
            gid = "nav-" + slugify(grp)
            lines.append(f'    <p class="nav-group" id="{gid}">{esc(grp)}</p>')
            lines.append(f'    <ul aria-labelledby="{gid}">')
            group = grp
        current_attr = ' aria-current="page"' if slug == current else ""
        lines.append(f'      <li><a href="{slug}.html"{current_attr}>{esc(title)}</a></li>')
    lines.append("    </ul>")
    return "\n".join(lines)


def toc_html(toc: list[tuple[str, str, str]]) -> str:
    if len(toc) < 2:
        return '  <aside class="toc" aria-hidden="true"></aside>'
    items = []
    for tag, ident, text in toc:
        cls = ' class="sub"' if tag == "h3" else ""
        items.append(f'      <li{cls}><a href="#{ident}">{esc(text)}</a></li>')
    return ('  <aside class="toc">\n    <nav aria-labelledby="toc-title">\n'
            '      <p class="toc-title" id="toc-title">On this page</p>\n      <ul>\n'
            + "\n".join(items) + "\n      </ul>\n    </nav>\n  </aside>")


def pager_html(index: int) -> str:
    parts = ['    <nav class="pager" aria-label="Previous and next page">']
    if index > 0:
        slug, title, _, _ = PAGES[index - 1]
        parts.append(f'      <a class="prev" href="{slug}.html" rel="prev"><span class="pager-label">Previous</span>'
                     f'<span class="pager-title">{esc(title)}</span></a>')
    if index < len(PAGES) - 1:
        slug, title, _, _ = PAGES[index + 1]
        parts.append(f'      <a class="next" href="{slug}.html" rel="next"><span class="pager-label">Next</span>'
                     f'<span class="pager-title">{esc(title)}</span></a>')
    parts.append("    </nav>")
    return "\n".join(parts)


# ====================================================================================== assets

def copy_assets() -> None:
    ASSETS.mkdir(parents=True, exist_ok=True)
    for name in ("site.css", "site.js", "favicon.svg"):
        shutil.copyfile(THEME / name, ASSETS / name)

    sips = shutil.which("sips")
    for name, longest in SCREENSHOTS.items():
        source = DOCS / "assets" / f"{name}.png"
        target = ASSETS / f"{name}.png"
        if not source.exists():
            fail(f"docs/assets/{name}.png is missing")
            continue
        if target.exists() and target.stat().st_mtime >= source.stat().st_mtime:
            continue
        if sips:
            done = subprocess.run(["sips", "-Z", str(longest), str(source), "--out", str(target)],
                                  stdout=subprocess.DEVNULL, stderr=subprocess.PIPE, text=True)
            if done.returncode != 0:
                fail(f"sips could not scale docs/assets/{name}.png: {done.stderr.strip()}")
        else:
            warn(f"sips is not available (it comes with macOS): copying docs/assets/{name}.png at full size")
            shutil.copyfile(source, target)


# ====================================================================================== checking

outside: set[str] = set()


def check_output() -> None:
    """Every internal link and anchor resolves, every asset exists, nothing is fetched from elsewhere."""
    def markup(page: Path) -> str:
        # code is text, not markup: leave it out
        return re.sub(r"<pre\b.*?</pre>", "", page.read_text(encoding="utf-8"), flags=re.S)

    ids: dict[str, set[str]] = {}
    pages = sorted(OUT.glob("*.html"))
    for page in pages:
        ids[page.name] = set(re.findall(r'\sid="([^"]+)"', markup(page)))

    for page in pages:
        text = markup(page)
        for name in sorted(set(re.findall(r'assets/([\w-]+)\.png', text)) - set(SCREENSHOTS)):
            fail(f"{page.name}: assets/{name}.png is not in SCREENSHOTS, so a build into an empty public/ can't make it")
        for attr, url in re.findall(r'\s(href|src)="([^"]*)"', text):
            if re.match(r"[a-z][a-z0-9+.-]*:", url):
                if attr == "src" or url.startswith(("http:", "https:", "//")):
                    fail(f"{page.name}: links outside the site: {url}")
                continue
            if url.startswith("//"):
                fail(f"{page.name}: links outside the site: {url}")
                continue
            path, _, fragment = url.partition("#")
            if path.startswith("/"):
                fail(f"{page.name}: absolute path breaks file:// viewing: {url}")
                continue
            target = page.name if not path else path
            resolved = (OUT / target).resolve()
            if not resolved.is_relative_to(OUT.resolve()):
                outside.add(url)
                if not resolved.exists():
                    fail(f"{page.name}: broken link {url}")
                continue
            if not resolved.exists():
                fail(f"{page.name}: broken link {url}")
                continue
            if fragment and resolved.suffix == ".html":
                if fragment not in ids.get(resolved.name, set()):
                    fail(f"{page.name}: no id '{fragment}' in {resolved.name}")

    css = (ASSETS / "site.css").read_text(encoding="utf-8")
    if re.search(r"@import|url\(\s*['\"]?(https?:)?//", css):
        fail("site.css fetches from elsewhere")
    js = (ASSETS / "site.js").read_text(encoding="utf-8")
    if re.search(r"\bfetch\(|XMLHttpRequest|https?://", js):
        fail("site.js makes requests")


# ====================================================================================== main

def main() -> int:
    snippets = load_snippets()
    used: set[str] = set()
    template = (THEME / "template.html").read_text(encoding="utf-8")

    OUT.mkdir(exist_ok=True)
    copy_assets()
    written = set()

    for index, (slug, title, _, description) in enumerate(PAGES):
        source = CONTENT / f"{slug}.html"
        if not source.exists():
            fail(f"content/{slug}.html is missing")
            continue
        fragment = source.read_text(encoding="utf-8")
        fragment = expand(fragment, f"content/{slug}.html", snippets, used)
        fragment, toc = add_headings(fragment, slug)
        head_title = f"{SITE_NAME}: {title}" if slug != "index" else f"{SITE_NAME}: a GPU-rendered UI framework for C#"
        page = (template
                .replace("{{head_title}}", esc(head_title))
                .replace("{{description}}", html.escape(description))
                .replace("{{slug}}", slug)
                .replace("{{nav}}", nav_html(slug))
                .replace("{{content}}", fragment.strip())
                .replace("{{pager}}", pager_html(index))
                .replace("{{toc}}", toc_html(toc)))
        (OUT / f"{slug}.html").write_text(page, encoding="utf-8")
        written.add(f"{slug}.html")

    for stale in OUT.glob("*.html"):
        if stale.name not in written:
            stale.unlink()

    readme = (ROOT / "README.md").read_text(encoding="utf-8")
    for quoted in re.findall(r"^<!-- region: ([\w\- ]+) -->$", readme, re.MULTILINE):
        used.update(quoted.split())

    for name in sorted(set(snippets) - used):
        warn(f"region '{name}' in {snippets[name][1]} is not shown on any page or in the README")

    check_output()

    for message in warnings:
        print(f"warning: {message}", file=sys.stderr)
    for message in errors:
        print(f"error: {message}", file=sys.stderr)
    if errors:
        print(f"site build failed: {len(errors)} error(s)", file=sys.stderr)
        return 1
    print(f"built {len(written)} pages into {OUT.relative_to(ROOT)} ({len(used)} snippets, {len(warnings)} warning(s))")
    for url in sorted(outside):
        print(f"note: {url} points into the repository, outside public/; it works where the repository is")
    return 0


if __name__ == "__main__":
    sys.exit(main())
