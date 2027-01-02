# Text: shaping, fonts and paragraphs

**Styling.** Text styles inherit down the tree, and the nearest setting wins, including the text node's own:
- `.TextSize(px)`, `.TextColor(c)`
- `.FixedTextSize()` (keeps the size given, where text otherwise grows with [the person's text size](services.md))
- `.FontMono()`, `.FontSerif()`, `.Font(FontFamily.Named("…"))`
- `.Weight(w)`, `.Medium()`, `.SemiBold()`, `.Bold()`, `.Italic()`
- `.Leading(1.5f)` (line height as a multiple of the size)
- `.Tracking(0.05f)` (space added after each letter, as a multiple of the size)
- `.TabularNums()`, `.FontFeatures(FontFeatures.SmallCapitals | …)` (the font's alternative shapes)
- `.Underline()`, `.Strikethrough()`
- `.TextAlign(…)`, `.TextCenter()`, `.TextEnd()`
- `.NoWrap()`, `.LineClamp(n)` (n lines, then "…"), `.Truncate()` (one line ending in "…")

A change to a box's size, line height, letter spacing, family, weight, italics, font features, wrapping or line clamp, set directly, bound or from a state style, shapes and measures the texts under it again, and lays out the boxes there whose length is counted in characters. Colour, alignment and the two lines are applied when painting, so changing them reshapes nothing.

**Shaping.** HarfBuzz 15, called through `LibraryImport`; its calls are blittable, so Native AOT needs nothing generated at run time.
- **Words.** Text is cut into words at line-break opportunities and wherever the font, script or direction changes. Each word is shaped once, at the font's design size, and cached by its characters, font, script and direction. A paragraph of known words costs a hash lookup and a copy per word.
- **The cache lives in native memory.** It is a hash table of a few large blocks. Growing it frees the old blocks at once, so it leaves the GC nothing to collect and an interaction frame that meets a new number allocates nothing.
- **Fonts are scaled per use.** San Francisco is variable: weights come from its `wght` axis, and optical size follows the font size (`opsz`, clamped to 17–96).

**Fonts and fallback.**
- **Families.** The system UI font, monospace and serif (SF, SF Mono and New York on macOS), or any installed family by name. A name is only ever a name: one holding a path's separators is refused, so an SVG's `font-family` can't open a file or a network share. Bold and italic come from the family's own files, or from its variable axes. A family with no italic has its upright glyphs slanted by 0.2, as browsers do; colour glyphs stay upright. `Fonts.Register(path)` and `Fonts.Register(data)` add a font file's faces, which a style finds by their family's name and fallback tries before the system's fonts; it returns the families added, and refuses what is not a font.
- **Files are mapped, not read.** A font costs memory only for the pages text touches. HarfBuzz's own way to open a file maps it only in some builds, and the one in use read it whole: an app's first emoji on macOS took 194 MB and 29 ms, and now takes 2 MB and 8. A file another holds locked is tried again for up to 100 ms: off Windows, one just written stays locked for a moment if a process starts meanwhile, and its font then counted as unreadable.
- **Fallback.** A grapheme cluster the font cannot draw goes, whole, to the font the system picks for it (CoreText on macOS), so an emoji sequence or a base letter with its marks stays in one font. Windows and Linux try a list of the system's own fonts by script, opened as each is first needed. When none has a character, every installed font is searched for one, once (45 to 115 ms for a Mac's 371 files), except for private-use characters, which mean something else in each font.
  - The first missing code point is used to check registered fonts and validate the platform’s choice. The platform receives the whole cluster. If a fallback has the mark but lacks a letter the primary covers, the primary draws the letter.
  - Fallback choices depend on the primary face, weight, emoji presentation and exact cluster. A Thai mark on its own can need a different face from the same mark on a space. Single code points use numeric keys. For longer clusters, a span lookup reuses the cached choice without allocating. Private text bypasses this cache, and registering a font clears both sets of choices.
  - A mark no font has draws nothing, rather than a missing-glyph box over its letter.
  - **Android** lists its fonts in a file: `/system/etc/font_fallback.xml` from Android 15, `/system/etc/fonts.xml` before, and a phone maker's own in `/product/etc/fonts_customization.xml`. Names, aliases, weights, the axes of variable fonts and the fallback order come from there, chosen as Android's text engine chooses: the family of the character's script and of the languages the person reads, then the first listed. `system-ui` is its `sans-serif`. A list that is missing or broken gives way to the older one, and then to the files in `/system/fonts`.
    - The list is read once per process, with the reader that SVG has: the BCL's would add megabytes to an app. A font file is opened only when a character needs it. Android scores every family that has the character, which would mean opening some 130 files here, so the families that name its script are tried first, then those for symbols and for East Asia, and then the rest.
    - A font listed at fixed axes (`wdth` 75 for the condensed Roboto, `ital` 1 for its italic) carries them in its `SystemFontRef`. Its `wght` follows the text's weight, except where the list gives the axis another scale, as for Khmer, or an alias stands for a weight, as `sans-serif-medium` does.
    - The PostScript names in the list are ignored: all the faces of the East Asian collection have the Japanese one's, and only the index tells them apart.
    - The form of a Han character follows `AndroidFonts.Languages`, which the app's start sets from the phone's languages. An app built without cultures has none of its own to ask, and gets Android's first, the simplified Chinese.
  - A face whose outlines HarfBuzz can't read is drawn by the platform. On macOS 26 CoreText's choice for Chinese is PingFang UI, which keeps its outlines only in Apple's `hvgl` table; HarfBuzz 15 reads glyf, CFF and CFF2. CoreText draws its glyphs from the font it picked, as grey coverage into the atlas, in the sub-pixel atlas too. A face neither can draw is passed over for the next in the system's cascade.
- **Colour glyphs.** Emoji and other colour glyphs come, in this order, from PNG bitmaps (Apple Color Emoji's `sbix`), from COLR version 1 paint graphs, from COLR version 0 layers, then on macOS from CoreText (the composite family sequences, for one), and last from the plain outline. They are drawn from a second, RGBA atlas.
- **COLR version 1** is painted on the CPU, on every platform, by HarfBuzz's paint callbacks: solid fills, linear, radial and sweep gradients with their pad, repeat and reflect modes, transforms, clips by glyph outline and by box, and groups composited in all of the format's blend modes. Layers are kept as premultiplied floats until the tile is written. It matches Chrome's drawing of the same test font within one or two levels per channel. A glyph is painted once per size and colour, then drawn from the atlas like any other.
- **Glyphs in the text colour.** A colour glyph can paint parts of itself in the text colour (palette entry 0xFFFF): an outlined emoji, or a layer of a colour icon font. Those parts take the text's own colour, where they used to be black. Such a glyph gets a tile for each opaque text colour it is drawn in; the colour's alpha is applied when it is drawn, so fading text makes no new tiles. Text holding such glyphs repaints on a colour change instead of being recoloured in place.

**Unicode 17.**
- **Conformance.** Line breaking (UAX #14), grapheme clusters (UAX #29) and bidi (UAX #9, through reordering) run from generated property tables. They pass every case in Unicode's own test files: 19,338 line-break cases, 766 grapheme cases and 91,707 bidi cases.
- **Plain-text shortcut.** Text of only ASCII letters, digits, spaces and `. , : ;`, which is most interface text, breaks by a shortcut. A test checks it against the full rules on 200,000 random strings.
- **Plain text in one pass.** In a font that has every printable ASCII character, such text also skips itemizing, the bidi check and the line breaker: one pass cuts its words by the shortcut's rule and looks each up in the word cache. A test checks the glyphs and paragraph it gives against the full path on 310 strings at two sizes.

**Paragraphs.**
- **Breaking.** Lines break at word boundaries, and spaces at a line's end hang past the edge. Hard breaks are kept, and `LineClamp` and `Truncate` cut to a line limit with an ellipsis.
- **Long words.** A word longer than the line breaks between grapheme clusters. CSS would let it overflow instead.
- **Overflow.** A line still too wide for its box starts at the box's start edge and overflows the end.
- **Bidi.** Each line is reordered on its own: mixed Arabic, Hebrew and Latin read correctly, and carets and hit tests follow the visual order.
- **Re-wrapping.** Narrowing a box towards its widest line keeps the lines it has, so dragging a window's edge re-breaks a paragraph only when a line's last word stops fitting.
- **A trailing line break** ends the text on an empty line, as in native text views and editors, so text that ends in `\n` is a line taller than it was.
- **Measuring.** A wrapped text is as wide as its widest line.
- **Rounding.** A line may be wider than its room by 1/64 px and still fit. A box made to fit its text adds its padding to the text's width and takes it away again, and in floats that can come out a hair narrower than the text: without the slack, a padding in transition broke a word in two for a frame here and there, and text with room ended in "…".

**Letter spacing** is added by the shaper after each grapheme cluster, the last one included, as browsers do.
- **Ligatures.** Spaced text turns optional ligatures off (`liga`, `clig`), so "fi" opens up into its letters. Letters that join, as in Arabic, are left alone: a gap would break the word.
- **The word cache.** A word is cached once for spaced text and once for other text; the space itself is added as the word is copied, so any amount shares one entry.

**Font features** choose among the shapes a font has for a letter: figures of one width, each of its own, as tall as capitals or rising and falling; a zero with a stroke; small capitals; and no ligatures. They are OpenType's `tnum`, `pnum`, `lnum`, `onum`, `zero`, `smcp` and `liga`.
- **A font draws what it has.** San Francisco has tabular figures and small capitals, but no slashed zero and, in italics, no small capitals. A feature it lacks changes nothing, and nothing is drawn in its place.
- **The nearest setting replaces the rest**, as with any text style, so a box that sets `SlashedZero` inside one with `TabularFigures` has only the zero. Combine them with `|`.
- **The word cache** keeps a word once for each set of features it is drawn with.
- **Fonts with Apple's own tables** (`morx`) are shaped with those, so a feature that only their OpenType tables have does nothing, as in Trattatello.

**How wide a character is.** `Length.Characters(80)` is as long as 80 characters are in the font of the node that has it, as CSS's `ch` is. It is what gives rows of code the width of their longest line: `.MinW(() => Length.Characters(longest.Value))`.
- **What it counts.** The advance of a "0", shaped as the node's text would be: in its family, weight, italics and features, at its size with the person's text size in it, and with its letter spacing. In a monospace font that is every letter's. What takes two columns, as a Chinese character or an emoji does, counts as two; and a font that stands in for one without a glyph may have another width.
- **Where it works:** wherever a `Length` does, which is a width, a height, their least and most, and a flex item's basis, of any box, a grid's included, and of a drawing among words. A grid's tracks are not `Length`s and have no such size: make the track `Auto` and give the width to what is in it. Padding, margins, gaps and insets are plain pixels.
- **When it is worked out.** As a layout starts, before any box is laid out: a walk over what is marked for layout measures a character for each node there that has such a length. Every layout starts that way, a window's and that of what is carried in a drag, so no kind of container has to remember to, and a subgrid's items have theirs before the grid around them sizes its columns. What isn't marked keeps the width it had, which still holds: a new family, size, weight or spacing on a box marks the boxes under it that have such a length, on the walk that marks the text. A font registered later counts for what is marked from then on, as it does for text.
- **What it costs.** The text system remembers the width for the last 16 fonts at a size, whichever they are, so 400 rows in two sizes that each ask in every layout shape nothing and allocate nothing. The answers are in an array by node id, which only a tree with such a length has, and which `UI.TrimExcess` gives back with the last of them. Until an app makes such a length, a layout tests one flag: laying out 1,000 rows of 5 takes the time it took before the unit came, within a percent. Once it makes one, the walk adds 9% where all 6,000 nodes are laid out again, and nothing that can be measured where a list scrolls.
- **What a change of font costs.** The walk that marks the text tests the same flag once, and then only a box that has such a length is laid out again. Until an app makes one, a new font size over 2,000 boxes, a new text size over 600 texts and a new theme take the instructions they took before the unit came, compiled as Native AOT does, without a profile. With one in the app, the first two take 6% and 2% more and the theme nothing. All of them allocate 0 bytes.
- **Why a length only reads a number.** The first version asked for the font where a length is worked out. That call was never made in an app without the unit, but each place a length is read had it, which kept the numbers around it out of registers: a flex layout took 6% more time. A test of the flag for each child took 4%. Having each container measure its children first cost nothing, but a subgrid's items are read by the grid around it, before the subgrid is laid out, and so were read unmeasured.
- **How it is kept right.** In the framework's tests, every frame ends by comparing the width each laid-out node has with what its font gives now, and random trees in characters are laid out as the same trees in pixels are.
- `Length.Resolve(parent)` has no node to ask, and gives NaN for it, as for any length that isn't definite.

> **Decision: a unit, not a way to measure a string.** An app that measures has to do it again for each font, text size and theme, and to know when. The unit says what is meant once. *Rejected:* a number of characters for a grid's track, which would need the grid's own font for its columns and nobody has asked for; the average width a font's tables give, which knows nothing of the weight, the features or the spacing asked for; and a width kept on each node, which every node would pay for.

**Underlines and strikethroughs** sit where the font says and are as thick, at least one device pixel. One runs unbroken under pieces of one look, stops where the visible text of the line does (not under the spaces a line broke at), and runs on under an ellipsis. It isn't cut where a letter's tail crosses it. They are inherited apart, so `.Underline(false)` inside underlined text takes one away.

**Text made of text.** `Text("Agree to the ", Text("terms").Underline().Role(Role.Link).OnClick(Open), ".")` is one paragraph whose parts are ordinary text nodes.
- **One paragraph.** The parts' characters are put together in the outer node, which is shaped, broken into lines, cut short, selected and drawn as one. A line is as tall as the tallest text on it.
- **The parts are nodes.** Each has the style around it and its own on top, its own bindings, states, handlers, focus and role. Its box is what it covers of all the lines together; the pointer, its background and its outline use the stretches of line it covers.
- **What changes.** A part's new text reshapes the paragraph (between hard breaks) it is in; a part's new size or weight reshapes the whole text; a colour or a line repaints. A part with `For` or `Show` works as in any node.
- **What parts don't have:** what lays a box out (size, padding, margin, alignment, wrapping, a line limit) or a transform. Set those on the outer text.
- **Drawings among the words.** An image, an SVG drawing or a canvas can be a part too, such as an emoji of the app's own. One character stands for it, U+FFFC, which Unicode keeps for this: a line may break before and after it, and it has no direction of its own.
  - It takes the room of its size and margins, with its middle level with the letters', and its line grows only if it is taller. It paints as the node it is, so it can have a background, corners, handlers and an animation.
  - Where words are wanted, as when the text is copied or read out, it is its `Label`, or nothing.
- **Assistive technology** reads text of only words as one sentence. Once a part has a role or takes focus, the text is a group of its parts in order, with the link a node of its own.

> **Decision: parts are text nodes, not a list of styled ranges.** A span type would need its own handlers, states, focus, role, binding and inspector support, each a second way to do what a node does. Nodes cost more memory a part (a node record and a run), and text has few parts. The rich text area keeps its ranges, since there the person makes them.

> **Decision: only drawings go among words, not any box.** A drawing's size comes from its style and its picture alone. A row or a column would have to be laid out before the text that holds it can be, once for each width the text is tried at, and nobody has needed one yet.

**One text in many colours.** Code, a log or a diff has a colour for every few letters and nothing else that differs. What a written text appends may have a colour:

```csharp
Text(t =>
{
    var theme = Themes.Current;
    foreach (var run in row.Item.Runs)
    {
        t.Append(run.Text, ColorOf(theme, run.Kind));
    }
})
```

- **It is one plain text** to everything but paint: it is shaped, broken into lines, cut short, selected, marked by `LineSelection`, copied and read out as if it had no colours. Letters kern and join across a change of colour, and a ligature has the colour of its first character. An "…" has the text's own colour, as has what was appended without one. A line under or through the text has the colour of what it marks.
- **A colour that changes alone** repaints. The characters are compared first and then the colours, so nothing is shaped or laid out. The write reads `Themes.Current` or a signal like anything else, so it runs again for light and dark, or for a theme provided above.
- **As a part of other text** it keeps its colours, as faint as the part is.
- **Where the colours are.** In the text's own block of the character arena, after its characters: where a stretch starts and ends and its colour, 24 bytes. `TextRun.Rich` says how many, below zero, so the record of a text is as large as it was and a text without colours keeps and compares what it did.
- **What it doesn't do.** A transition of `TextColor` runs for the text's own colour; one that was appended changes at once. `AccessValue` and a written label take the same builder and ignore its colours.

A list of 5,000 lines of code with 40 in view, in 1 to 20 colours each, against the same lines as 24 parts (`CodeLinesTests`, with one plain colour for comparison; 45 rows exist, and most of the bytes to build are the scene's glyphs, which all three have):

| a window of 40 lines | nodes | to build and draw | characters and colours | a frame that shows other lines |
|---|---:|---:|---:|---:|
| one text in one colour | 95 | 884,040 B | 7,408 B | 0 B, about 120 µs |
| one text in its colours | 95 | 884,040 B | 19,520 B | 0 B, about 134 µs |
| a text of 24 parts | 1,175 | 1,869,248 B | 19,520 B | 0 B, about 285 µs |

> **Decision: a colour goes with what is appended.** It is said where the characters are, so the two can't get out of step, and the app keeps no list of ranges. *Rejected:* `t.Color(c)` for all that follows, since a builder is a value that is passed on and a colour left on would leak into what the next method appends; ranges beside the text, which an app has to shift itself; tokens that take a `Theme`, since reading the theme already subscribes the write; and parts that share a node, since a part is a node so that it can have handlers, a role and a font, and a colour needs none of them.
>
> **Decision: only a colour.** A weight or a size shapes differently, so it can't be ignored by all but paint. Parts do that.
>
> *Rejected for storage:* a `MixedText` for each such text, which is an object with six arrays a row; an arena of its own, which every store would pay for; and a field more in `TextRun`, which every text would.

**Rendering.**
- **Rasterizing.** HarfBuzz walks each glyph's outline with the font's variations applied, and a rasterizer accumulates exact area coverage.
- **Sub-pixel positions.** Each glyph is rasterized at 4 horizontal sub-pixel positions as it is first drawn, so glyphs sit where shaping put them, not on whole pixels.
- **Gamma.** Coverage gets a gamma of 1.6 in proportion to the text colour's luminance. Light text on a dark background thickens, as it does on macOS, and dark text is left as it is.
- **A line takes one draw order.** A line's glyphs go into the scene together, ordered once from what lies under the whole line, where each glyph used to look under itself. Glyphs of a line keep their order among themselves, and anything added later over the text still draws above it. A colour glyph, drawn from the other atlas, ends the run before it.
- **Tile lookups.** The last tile found in each of 1,024 slots sits in front of the tile dictionary, so a glyph drawn again costs a hash and a compare.
- **LCD sub-pixel antialiasing.** Where the system smooths text for an LCD's stripes, glyphs are rasterized at three times their width and filtered (FreeType's five-tap filter), giving each of a pixel's red, green and blue stripes its own coverage. That follows Windows' ClearType setting and its stripe order. macOS has drawn greyscale text since 10.14, and Linux has no one setting to read, so both stay grey; `IODINE_SUBPIXEL=rgb`, `bgr` or `none` overrides the choice anywhere, and `new TextSystem(subpixel: …)` sets it in code. Text under a turn or a skew, and text over a window that clears to a translucent colour, falls back to grey, since the stripes no longer line up or have nothing to blend against.

**Selectable text.**
- **Selecting.** `.Selectable()` lets the user drag a selection across a text's lines. A double click selects a word and a triple click the paragraph.
- **Keys.** ⌘C (Ctrl+C elsewhere) copies and ⌘A selects all.
- **State.** The selection is read and set with `node.Selection` and `node.Select(anchor, caret)`, as for text fields, and clears when the node loses focus.

**Selecting across lines.** A log, a chat, a file or its diff is many text nodes, one for each line, and most lines of a long one have no node at all. `LineSelection` selects across them:

```csharp
var selection = new LineSelection(() => log.Count, i => log[i]);
var list = VirtualList(items, 20, row => Div().Children(selection.Line(Text(() => row.Item), row)));
selection.Layout = list;
return selection.Root(list);
```

- **Positions, not nodes.** The selection is two `LinePosition`s, a line and a column. A drag past the edge scrolls the list and goes on, and ⌘A takes 20,000 lines while about 40 have nodes. Each line's node carries a mark for its part, set by an effect, so a drag repaints the lines whose part changed.
- **What is hit.** A point is looked up among the lines that show, by their boxes, and past the last one the nearest counts. Asking the list for the line at an offset would go wrong by rounding far down a long one.
- **Marks touch.** A mark fills its line's box from top to bottom, and to the far edge where the selection goes on, so the marks on lines one under another make one shape.
- **Focus.** The view takes focus, not the lines, so a row that scrolls away takes nothing with it. The selection stays when focus leaves, drawn at half its strength.
- **Copying something else.** `CopyLine` gives the text of part of a line, for lines that show something else than they stand for, as a tab drawn as spaces.
- **A finger scrolls.** The drag is a pan the view takes only after a press of the mouse or a pen, so dragging by touch still scrolls.

**What it costs**, measured by `bench text` on one thread after warm-up (Apple M5 Pro, .NET 10). Medians, with the managed bytes each operation allocates:

| operation | median µs | per unit | allocated |
|---|---:|---:|---:|
| shape 100-word paragraph, words cached | 2.53 | 0.021 µs/word | 0 B |
| shape 100-word paragraph, every word new | 98.48 | 0.985 µs/word | 0 B |
| shape "Clicks: N", N new each time | 0.06 |  | 0 B |
| shape mixed-script line, words cached | 6.98–23.12 | 0.036 µs/char | 0 B |
| wrap 100-word paragraph at 300 px (15 lines) | 1.02 | 0.009 µs/word | 0 B |
| wrap at a new width each time (150–450 px) | 1.17 |  | 0 B |
| caret x of an index on a line | 0.03 |  | 0 B |
| hit test a point on a line | 0.05–0.06 |  | 0 B |
| paint the paragraph wrapped at 300 px (641 glyphs, @2x) | 8.64 | 0.013 µs/glyph | 0 B |
| paint a COLR version 1 glyph at 32 px, first sight (9 kinds in turn) | 6.5–7.7 | | 0 B |
| &nbsp;&nbsp;rasterize an outline glyph at 32 px, for comparison | 1.7–1.8 | | 0 B |
| a bound part of a five-part sentence changes, frame included | 4.5–6.0 | | 0 B |
| the pointer enters or leaves a link in that sentence, frame included | 2.2–2.8 | | 0 B |
| build, draw and remove that sentence | 7.1–9.4 | | 4,184 B |

Under the JIT, shaping the mixed-script line now measures 7–19 µs from run to run, mostly 7–9, against about 7 before. Plain text no longer runs through itemizing and the line breaker, so those methods are compiled with a different profile by the time the mixed line is timed. Shaped alone, or with tiered compilation off, the line takes the same time as before, and Native AOT does not tier.

The table benchmark's rows exercise the same paths. Creating 10,000 rows shapes 30,000 labels during layout. The two ranges in the table are two runs: those operations take tens of nanoseconds, and the median moves by a step of the timer.

> **Decisions for colour fonts, LCD text and rich text (phase 5e)**
> - *Kept: COLR version 1 painted on the CPU into the colour atlas.* A glyph is painted once per size and colour, as a PNG emoji is decoded once, so the GPU path stays one sprite per glyph. Painting one of the test font's glyphs at 32 px takes 6.5–7.7 µs (7.2 under Native AOT), against 1.7–1.8 (1.9) to rasterize an outline glyph, and nothing is allocated. Painting on the GPU would have meant a gradient and clip pipeline for text alone, for a cost met once per glyph.
> - *Kept: a glyph that paints in the text colour has a tile per opaque text colour.* Keying by the colour with its alpha would make a tile for every step of a fade; the alpha is applied when the sprite is drawn instead.
> - *Kept: three passes for LCD text, each writing one colour channel.* The usual way blends each channel with its own coverage in one pass, through dual-source blending, but the wgpu-native that Silk.NET 2.23 ships has no such feature to request: it ignores the request, and its shader compiler rejects the second output. Two passes (alpha, then colour) were rejected: where glyphs overlap, as joined scripts' do, the second pass brightens what the first already covered. Each pass is a plain blend, and batching is unchanged, so a page of 3,349 glyphs draws in 4 calls instead of 2 and its frame costs the same within noise (2,035 against 2,010 µs, GPU 1.55 against 1.54 ms; under AOT 2,149 against 2,139).
> - *Kept: LCD text only where the system asks for it.* macOS has drawn greyscale text since 10.14, so it stays grey there. Windows follows ClearType's setting and stripe order. Linux has no single setting to read, so it is grey unless `IODINE_SUBPIXEL` says otherwise.
> - *Kept: rich text as runs beside the characters, not spans of objects.* An edit shifts the run starts after it and merges runs that meet in one format; nothing is made per edit. A keystroke in 1,200 runs costs 17 µs more than in plain text under the JIT, and 19 µs more under AOT.
> - *Kept: a run boundary inside a word is no break opportunity.* The shaper starts a new word where a run starts, so a bold letter mid-word first opened a break there. The second part now joins the first, except in right-to-left text, where parts are reordered as words and must stay separate.
> - *Changed after measuring: itemizing stores a one-character cluster directly.* Itemizing works out each character's font and script. Shaping by runs made it work on a range of the text, and an A/B against phase 5d found plain shaping of the editor's 98,599 characters about 10% slower under the JIT: itemizing alone went from 449 to 609 µs. The range had cost the JIT its proof that reads stay inside the text, and every character also went through two `Span.Fill` calls to store one byte each. Now the range is a slice of the text, a one-character cluster is stored directly, and an ASCII letter takes the Latin script without a table lookup. Itemizing takes 257 µs, and shaping the text 1,420–1,449 µs against 5d's 1,610–1,640 under the JIT, and 2,063–2,078 against 2,319 under AOT. A keystroke in the area and in the field, and a caret move, are within about 1% of 5d's, measured across 8 memory layouts under the JIT and 12 under AOT.
> - *Fixed: Arabic, Hebrew and Devanagari were boxes on Windows, and italic did nothing there or on Linux.* The list named too few fonts, and the lookup took a family's weight but not its slant. The tests now look for a font for thirteen scripts on macOS and Windows, and draw italics on all three.
