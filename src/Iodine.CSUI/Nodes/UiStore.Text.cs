using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

internal sealed partial class UiStore
{
    internal string GetText(Node n)
    {
        int node = Check(n);
        int id = TextNodeOf(node);
        if ((Ui[id].Flags & UiFlags.Text) == 0)
        {
            ThrowNotText();
        }

        ref readonly var run = ref Fresh(id);
        var chars = Arena.Chars.AsSpan(run.Offset, run.Length);
        if (id != node && EditorRef(node) is { Composing: true } ed)
        {
            return string.Concat(chars[..ed.ComposeStart], ed.Held.AsSpan(0, ed.HeldLength), chars[(ed.ComposeStart + ed.ComposeLength)..]);
        }

        return chars.ToString();
    }

    internal void SetText(Node n, ReadOnlySpan<char> value) => SetText(n, value, default);

    void SetText(Node n, ReadOnlySpan<char> value, ReadOnlySpan<ColorRun> colors)
    {
        int id = Check(n);
        if ((Ui[id].Flags & UiFlags.Editor) != 0) { SetFieldText(id, value); return; }
        if (InlineOf(id) != null)
        {
            ThrowMadeOfParts();
        }

        SetTextOf(id, value, colors);
    }

    /// <summary>The text node a node's text lives in: itself, or a text field's line.</summary>
    int TextNodeOf(int id) => (Ui[id].Flags & UiFlags.Editor) != 0 ? EditorRef(id).Line : id;

    void SetTextOf(int id, ReadOnlySpan<char> value, ReadOnlySpan<ColorRun> colors = default)
    {
        if ((Ui[id].Flags & UiFlags.Text) == 0)
        {
            ThrowNotText();
        }

        ref var run = ref Runs[Tree.Payload(id)];
        var old = Arena.Chars.AsSpan(run.Offset, run.Length);
        if (value.SequenceEqual(old))
        {
            if (run.Rich < 0 || !colors.IsEmpty)
            {
                Recolor(id, ref run, value, colors);
            }

            return;
        }

        StoreText(id, ref run, value, colors);
        Tree.MarkDirty(id);
        PartChanged(id);
    }

    /// <summary>
    /// Give a run other characters, noting which changed. Of those that are the same, no more than
    /// <paramref name="keepStart"/> at the start and <paramref name="keepEnd"/> at the end count as unchanged.
    /// </summary>
    void StoreText(int id, ref TextRun run, ReadOnlySpan<char> value, ReadOnlySpan<ColorRun> colors = default, int keepStart = int.MaxValue, int keepEnd = int.MaxValue)
    {
        var old = Arena.Chars.AsSpan(run.Offset, run.Length);
        bool editorLine = IsEditorLine(id);
        TextTouched(id);
        if (run.GlyphCount >= 0 || editorLine)
        {
            int prefix = old.CommonPrefixLength(value);
            int room = Math.Min(Math.Min(old.Length, value.Length) - prefix, keepEnd), suffix = 0;
            while (suffix < room && old[^(suffix + 1)] == value[^(suffix + 1)])
            {
                suffix++;
            }

            prefix = Math.Min(prefix, keepStart);
            if (run.GlyphCount >= 0)
            {
                NoteEdit(ref run, prefix, old.Length - suffix, value.Length - suffix);
            }

            if (editorLine)
            {
                EditorTextChanged(id, prefix, old.Length - suffix, value.Length - suffix);
            }
        }
        Keep(ref run, value, colors);
        if ((Ui[id].Flags & UiFlags.Selectable) != 0)
        {
            ClampSelection(id, value.Length);
        }
    }

    static void ThrowNotText() => throw new InvalidOperationException("Iodine: Not a text node.");

    /// <summary>
    /// Record that characters [start, oldEnd) became [start, newEnd). A second edit before the run is shaped
    /// again widens the range to cover both, still measured from the text that was shaped.
    /// </summary>
    static void NoteEdit(ref TextRun run, int start, int oldEnd, int newEnd)
    {
        if (!run.Edited)
        {
            run.Edited = true;
            (run.EditStart, run.EditOldEnd, run.EditNewEnd) = (start, oldEnd, newEnd);
            return;
        }
        int b = run.EditOldEnd, c = run.EditNewEnd;
        int end = Math.Max(c, oldEnd);
        run.EditStart = Math.Min(run.EditStart, start);
        run.EditOldEnd = end == c ? b : oldEnd - c + b;
        run.EditNewEnd = end + (newEnd - oldEnd);
    }

    /// <summary>The text node's run, shaped for its current characters (shaping it now if need be).</summary>
    ref TextRun Shaped(int id, int r)
    {
        ref var run = ref Runs[r];
        var rich = run.Rich > 0 ? _richTexts[run.Rich - 1] : null;
        var inline = rich as InlineText;
        if (inline is { Stale: true })
        {
            Gather(id, ref run, inline);
        }

        if (run.GlyphCount >= 0 && !run.Edited && inline is not { Restyled: true })
        {
            return ref run;
        }

        var ts = ResolveTextStyle(id);
        var text = Text!;
        bool restyled = rich != null && rich.Resolve(ts, text);
        bool secret = IsPrivateLine(id);
        if (run.GlyphCount >= 0 && run.FontSize == ts.ShownSize && !restyled && !secret)
        {
            if (run.Edited)
            {
                Reshape(ref run, ts);
            }

            return ref run;
        }
        run.Edited = false;
        var chars = Arena.Chars.AsSpan(run.Offset, run.Length);
        text.Shaper.Private = secret;
        var p = rich != null ? text.Shaper.Shape(chars, rich.FontRuns(0, run.Length), TextDirection.Auto) : text.Shaper.Shape(chars, ts.Font, ts.ShownSize, spacing: ts.SpacingPx);
        text.Shaper.Private = false;
        int n = text.Shaper.GlyphCount;
        if (run.GlyphClass != TextRun.NoSlot)
        {
            int cap = SlotArena<ShapedGlyph>.CapacityOf(run.GlyphClass);
            if (n > cap || (cap > SlotArena<ShapedGlyph>.MinCapacity && n <= cap / 4))
            {
                if (run.Tall)
                {
                    _tall?.Remove(run.GlyphOffset);
                }

                Glyphs.Free(run.GlyphOffset, run.GlyphClass);
                run.GlyphClass = TextRun.NoSlot;
            }
        }
        if (run.GlyphClass == TextRun.NoSlot && n > 0)
        {
            run.GlyphOffset = Glyphs.Alloc(n, out int c);
            run.GlyphClass = (byte)c;
        }
        text.Shaper.Glyphs.AsSpan(0, n).CopyTo(Glyphs.Items.AsSpan(run.GlyphOffset));
        if (secret)
        {
            text.Shaper.ForgetPrivate();
        }
        run.GlyphCount = n;
        run.FontSize = ts.ShownSize;
        run.LineHeight = ts.LineBoxHeight;
        run.Ascent = text.Metrics(p.PrimaryFont, ts.ShownSize, p.Width, run.LineHeight).Ascent;
        run.Width = p.Width;
        run.PrimaryFont = p.PrimaryFont;
        run.BaseLevel = p.BaseLevel;
        run.Tall = rich == null && TallFallback(Glyphs.Items.AsSpan(run.GlyphOffset, n), p.PrimaryFont, ts.ShownSize, run.LineHeight);
        run.HardBreaks = p.HasHardBreaks;
        run.NoWrap = ts.Wrap == TextWrap.NoWrap;
        run.MaxLines = ts.MaxLines;
        run.LineCount = 0;
        return ref run;
    }

    /// <summary>
    /// Shape again only the paragraphs an edit touched, and splice their glyphs in between the old glyphs
    /// before and after, which move by the change in length and in advance. The shaper starts each paragraph
    /// afresh, so this gives the glyphs shaping the whole text would. Typing into a long text costs what its
    /// paragraph costs, not what the text does.
    /// </summary>
    void Reshape(ref TextRun run, in TextStyle ts)
    {
        run.Edited = false;
        int lineCount = run.LineCount;
        run.LineCount = 0;
        var shaper = Text!.Shaper;
        var chars = Arena.Chars.AsSpan(run.Offset, run.Length);
        int delta = run.EditNewEnd - run.EditOldEnd;

        int p0 = 0;
        for (int i = Math.Min(run.EditStart, chars.Length) - 2; i >= 0; i--)
        {
            i = chars[..(i + 1)].LastIndexOfAny(ParagraphEnds);
            if (i < 0)
            {
                break;
            }

            if (TextShaper.EndsParagraph(chars, i)) { p0 = i + 1; break; }
        }
        int p1 = chars.Length;
        for (int i = run.EditNewEnd; i < chars.Length; i++)
        {
            int next = chars[i..].IndexOfAny(ParagraphEnds);
            if (next < 0)
            {
                break;
            }

            i += next;
            if (TextShaper.EndsParagraph(chars, i)) { p1 = i + 1; break; }
        }
        int p1Old = p1 - delta;

        var old = Glyphs.Items.AsSpan(run.GlyphOffset, run.GlyphCount);
        int g0 = FirstGlyphFrom(old, p0), g1 = FirstGlyphFrom(old, p1Old);
        float startPen = g0 < old.Length ? old[g0].X : run.Width;
        float endPen = g1 < old.Length ? old[g1].X : run.Width;

        var p = run.Rich > 0
            ? shaper.Shape(chars[p0..p1], _richTexts[run.Rich - 1]!.FontRuns(p0, p1), TextDirection.Auto)
            : shaper.Shape(chars[p0..p1], ts.Font, ts.ShownSize, spacing: ts.SpacingPx);
        int m = shaper.GlyphCount, count = run.GlyphCount, after = count - g1;
        int n = g0 + m + after;
        float shift = startPen + p.Width - endPen;

        int cap = run.GlyphClass == TextRun.NoSlot ? 0 : SlotArena<ShapedGlyph>.CapacityOf(run.GlyphClass);
        bool move = n > cap || (cap > SlotArena<ShapedGlyph>.MinCapacity && n <= cap / 4);
        int from = run.GlyphOffset, to = from, toClass = run.GlyphClass;
        if (move)
        {
            if (n > 0) { to = Glyphs.Alloc(n, out int c); toClass = c; }
            else
            {
                toClass = TextRun.NoSlot;
            }
        }
        var items = Glyphs.Items;
        if (after > 0)
        {
            items.AsSpan(from + g1, after).CopyTo(items.AsSpan(to + g0 + m, after));
        }

        if (move && g0 > 0)
        {
            items.AsSpan(from, g0).CopyTo(items.AsSpan(to, g0));
        }

        for (int g = to + g0 + m, end = to + n; g < end; g++)
        {
            items[g].Cluster += delta;
            items[g].X += shift;
        }
        var made = shaper.Glyphs.AsSpan(0, m);
        if (run.Rich <= 0 && !run.Tall)
        {
            run.Tall = TallFallback(made, run.PrimaryFont, run.FontSize, run.LineHeight);
        }

        for (int g = 0; g < m; g++)
        {
            ref var o = ref items[to + g0 + g];
            o = made[g];
            o.Cluster += p0;
            o.X += startPen;
        }
        if (move)
        {
            if (run.Tall)
            {
                _tall?.Remove(from);
            }

            if (run.GlyphClass != TextRun.NoSlot)
            {
                Glyphs.Free(from, run.GlyphClass);
            }

            run.GlyphOffset = to;
            run.GlyphClass = (byte)toClass;
        }
        run.GlyphCount = n;
        run.Width += shift;
        if (p0 == 0)
        {
            run.BaseLevel = p.BaseLevel;
        }

        run.HardBreaks = p.HasHardBreaks
            || (run.HardBreaks && (chars[..p0].IndexOfAny(TextLayout.HardBreaks) >= 0 || chars[p1..].IndexOfAny(TextLayout.HardBreaks) >= 0));
        Rewrap(ref run, chars, p0, p1Old, delta, n - count, shift, lineCount);
    }

    /// <summary>
    /// After an edit, break into lines again only what it touched, if the run kept its lines: from the
    /// hard break before the reshaped paragraphs to the hard break after them. Lines restart after every hard
    /// break, so those before are as they were, and those after move by the edit's length and width.
    /// Otherwise the run is broken again whole when next laid out.
    /// </summary>
    void Rewrap(ref TextRun run, ReadOnlySpan<char> chars, int p0, int p1Old, int delta, int glyphDelta, float shift, int lineCount)
    {
        if (run.LineClass == TextRun.NoSlot || lineCount < 2 || run.Truncated || run.MaxLines > 0)
        {
            return;
        }

        var old = Lines.Items.AsSpan(run.LineOffset, lineCount);
        int l0 = TextLayout.LineOf(old, p0);
        while (l0 > 0 && !TextLayout.IsHardBreak(chars[old[l0].TextStart - 1]))
        {
            l0--;
        }

        int l1 = l0 + 1;
        while (l1 < lineCount && old[l1].TextStart < p1Old)
        {
            l1++;
        }

        while (l1 < lineCount && !(old[l1].TextStart + delta > 0 && TextLayout.IsHardBreak(chars[old[l1].TextStart + delta - 1])))
        {
            l1++;
        }

        int w1 = l1 < lineCount ? old[l1].TextStart + delta : chars.Length;
        int gw0 = old[l0].GlyphStart, gw1 = l1 < lineCount ? old[l1].GlyphStart + glyphDelta : run.GlyphCount;
        var glyphs = Glyphs.Items.AsSpan(run.GlyphOffset, run.GlyphCount);
        float penEnd = gw1 < glyphs.Length ? glyphs[gw1].X : run.Width;
        int k = TextLayout.WrapPart(chars, glyphs[gw0..gw1], penEnd, w1, l1 == lineCount, run.WrapWidth, ref _lineScratch, out _);

        int count = lineCount - (l1 - l0) + k, tail = lineCount - l1;
        if (count < 2)
        {
            return;
        }

        int from = run.LineOffset, to = from, toClass = run.LineClass;
        if (count > SlotArena<TextLine>.CapacityOf(run.LineClass)) { to = Lines.Alloc(count, out toClass); }
        var items = Lines.Items;
        if (tail > 0)
        {
            items.AsSpan(from + l1, tail).CopyTo(items.AsSpan(to + l0 + k, tail));
        }

        if (to != from && l0 > 0)
        {
            items.AsSpan(from, l0).CopyTo(items.AsSpan(to, l0));
        }

        for (int i = to + l0 + k, end = to + count; i < end; i++)
        {
            ref var line = ref items[i];
            line.GlyphStart += glyphDelta;
            line.GlyphEnd += glyphDelta;
            line.TextStart += delta;
            line.TextEnd += delta;
            line.PenStart += shift;
            line.PenEnd += shift;
        }
        for (int i = 0; i < k; i++)
        {
            ref var line = ref items[to + l0 + i];
            line = _lineScratch![i];
            line.GlyphStart += gw0;
            line.GlyphEnd += gw0;
        }
        if (to != from)
        {
            Lines.Free(from, run.LineClass);
            run.LineOffset = to;
            run.LineClass = (byte)toClass;
        }
        float widest = 0;
        foreach (ref readonly var line in items.AsSpan(to, count))
        {
            widest = MathF.Max(widest, line.Width);
        }

        run.LineCount = count;
        run.Widest = widest;
        if (run.Rich > 0)
        {
            _richTexts[run.Rich - 1]!.BoxesStale = true;
        }
    }

    /// <summary>A text node's lines broken at <paramref name="width"/>, for tests and tools.</summary>
    internal TextLine[] WrappedLines(Node n, float width, out float widest)
    {
        int id = Check(n);
        if ((Ui[id].Flags & UiFlags.Text) == 0)
        {
            ThrowNotText();
        }

        ref var run = ref Shaped(id, Tree.Payload(id));
        Wrap(ref run, width);
        widest = run.Widest;
        TextLine single = default;
        return Paragraph(ref run, ref single).Lines.ToArray();
    }

    /// <summary>A text node's glyphs as shaping left them (shaping it now if need be), for tests and tools.</summary>
    internal ReadOnlySpan<ShapedGlyph> ShapedGlyphs(Node n, out float width, out byte baseLevel)
    {
        int id = Check(n);
        if ((Ui[id].Flags & UiFlags.Text) == 0)
        {
            ThrowNotText();
        }

        ref var run = ref Shaped(id, Tree.Payload(id));
        width = run.Width;
        baseLevel = run.BaseLevel;
        return Glyphs.Items.AsSpan(run.GlyphOffset, run.GlyphCount);
    }

    static readonly System.Buffers.SearchValues<char> ParagraphEnds = System.Buffers.SearchValues.Create("\n\r\u001C\u001D\u001E\u0085\u2029");

    /// <summary>The first glyph shaped from character <paramref name="index"/> or later, where a paragraph starts.</summary>
    static int FirstGlyphFrom(ReadOnlySpan<ShapedGlyph> glyphs, int index)
    {
        int lo = 0, hi = glyphs.Length;
        while (lo < hi)
        {
            int mid = (lo + hi) >>> 1;
            if (glyphs[mid].Cluster < index)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }
        return lo;
    }

    /// <summary>
    /// Break the run's paragraph into lines for a box <paramref name="width"/> wide, unless the lines it has
    /// already are the ones that width gives. A paragraph that fits on one line keeps no line records.
    /// </summary>
    void Wrap(ref TextRun run, float width)
    {
        if (!run.HardBreaks && (run.NoWrap || !(width + TextLayout.Slack < run.Width)))
        {
            if (run.Rich > 0 && run.LineCount != 1)
            {
                _richTexts[run.Rich - 1]!.BoxesStale = true;
            }

            FreeLines(ref run);
            run.LineCount = 1;
            run.Widest = run.Width;
            run.WrapWidth = width;
            run.Truncated = false;
            return;
        }
        float max = run.NoWrap ? float.PositiveInfinity : width;
        if (run.LineCount > 0 && (run.LineClass != TextRun.NoSlot || run.Truncated) && max <= run.WrapWidth && max + TextLayout.Slack >= run.Widest)
        {
            return;
        }

        if (run.Rich > 0)
        {
            _richTexts[run.Rich - 1]!.BoxesStale = true;
        }

        var chars = Arena.Chars.AsSpan(run.Offset, run.Length);
        var glyphs = Glyphs.Items.AsSpan(run.GlyphOffset, run.GlyphCount);
        int count = TextLayout.Wrap(chars, glyphs, run.Width, max, run.MaxLines, ref _lineScratch, out float widest, out bool truncated);
        if (count > 1 || truncated)
        {
            if (run.LineClass != TextRun.NoSlot && count > SlotArena<TextLine>.CapacityOf(run.LineClass))
            {
                FreeLines(ref run);
            }

            if (run.LineClass == TextRun.NoSlot)
            {
                run.LineOffset = Lines.Alloc(count, out int c);
                run.LineClass = (byte)c;
            }
            _lineScratch.AsSpan(0, count).CopyTo(Lines.Items.AsSpan(run.LineOffset));
        }
        else
        {
            FreeLines(ref run);
        }

        run.LineCount = count;
        run.Widest = widest;
        run.WrapWidth = max;
        run.Truncated = truncated;
    }

    void FreeLines(ref TextRun run)
    {
        if (run.LineClass == TextRun.NoSlot)
        {
            return;
        }

        Lines.Free(run.LineOffset, run.LineClass);
        run.LineClass = TextRun.NoSlot;
    }

    /// <summary>The run's characters, glyphs and lines (one line spanning everything when it keeps no line records).</summary>
    internal ParagraphView Paragraph(ref TextRun run, ref TextLine single)
    {
        var chars = Arena.Chars.AsSpan(run.Offset, run.Length);
        var glyphs = Glyphs.Items.AsSpan(run.GlyphOffset, run.GlyphCount);
        if (run.LineClass != TextRun.NoSlot)
        {
            var lines = Lines.Items.AsSpan(run.LineOffset, run.LineCount);
            return new(chars, glyphs, lines, run.Rich > 0 ? _richTexts[run.Rich - 1]!.Boxes(lines, chars, glyphs) : run.Tall ? TallBoxes(ref run, lines, glyphs) : default);
        }
        single = TextLayout.SingleLine(chars, glyphs, run.Width);
        var one = new ReadOnlySpan<TextLine>(in single);
        return new(chars, glyphs, one, run.Rich > 0 ? _richTexts[run.Rich - 1]!.Boxes(one, chars, glyphs) : run.Tall ? TallBoxes(ref run, one, glyphs) : default);
    }

    /// <summary>How tall a text node's wrapped lines stand together.</summary>
    float TextHeight(ref TextRun run)
    {
        if (run.Rich <= 0 && !run.Tall)
        {
            return run.LineCount * run.LineHeight;
        }

        TextLine single = default;
        return Paragraph(ref run, ref single).Height(run.LineHeight);
    }

    /// <summary>Emit a text node's glyphs, its border box's top-left at <paramref name="origin"/>.</summary>
    internal void PaintText(int id, TextSystem text, Scene scene, Point origin, in TextStyle ts, in Bounds mask, float scale)
    {
        int r = Tree.Payload(id);
        ref var run = ref Shaped(id, r);
        ref readonly var st = ref Tree.StyleOf(id);
        float boxWidth = Tree.Box(id).Width - st.Padding.Horizontal - st.BorderWidths.Horizontal;
        Wrap(ref run, boxWidth);
        TextLine single = default;
        var view = Paragraph(ref run, ref single);
        var content = new Point(origin.X + st.Padding.Left + st.BorderWidths.Left, origin.Y + st.Padding.Top + st.BorderWidths.Top);
        if ((Ui[id].Flags & UiFlags.Selectable) != 0)
        {
            PaintSelection(id, ref run, view, boxWidth, ts.Align, content, scene, mask, scale);
        }

        if (_marks.Count != 0)
        {
            PaintMark(id, ref run, view, boxWidth, ts.Align, origin, content, scene, mask, scale);
        }

        int first = scene.SpriteCount, colorFirst = scene.ColorSpriteCount;
        if (run.Rich > 0)
        {
            var rich = _richTexts[run.Rich - 1]!;
            rich.Resolve(ts, text);
            var rp = PaintOf(in run, ts, boxWidth);
            if (rich is RichText)
            {
                rp = rp with { Ellipsis = false };
            }

            ReadOnlySpan<int> starts = rich.Starts.AsSpan(0, rich.Count), numbers = rich.Formats.AsSpan(0, rich.Count);
            var paints = rich.Paints(ts);
            if (rich is InlineText inline && HasColors(inline))
            {
                int count = PaintsOf(inline, paints);
                starts = _paintStarts.AsSpan(0, count);
                numbers = _paintNumbers.AsSpan(0, count);
                paints = _paints;
            }

            text.PaintRichLines(scene, view.Text, view.Glyphs, view.Lines, view.Boxes, starts, numbers, paints, rp, content, mask, scale);
            run.SpriteFirst = first;
            run.SpriteCount = scene.SpriteCount - first;
            run.OneColor = false;
            return;
        }
        var p = PaintOf(in run, ts, boxWidth);
        if (run.Rich < 0)
        {
            var d = ts.Underline || ts.Strikethrough ? text.DecorationMetrics(run.PrimaryFont, run.FontSize) : default;
            int count = PaintsOf(in run, new RunPaint(run.FontSize, ts.Color, ts.Underline, ts.Strikethrough, d.UnderlineOffset, d.UnderlineThickness, d.StrikeOffset, d.StrikeThickness));
            text.PaintRichLines(scene, view.Text, view.Glyphs, view.Lines, view.Boxes, _paintStarts.AsSpan(0, count), _paintNumbers.AsSpan(0, count), _paints, p, content, mask, scale);
            run.SpriteFirst = first;
            run.SpriteCount = scene.SpriteCount - first;
            run.OneColor = false;
            return;
        }

        text.PaintLines(scene, view.Text, view.Glyphs, view.Lines, view.Boxes, p, content, ts.Color, mask, scale);
        run.SpriteFirst = first;
        run.SpriteCount = scene.SpriteCount - first;
        run.OneColor = scene.ColorSpriteCount == colorFirst && !ts.Underline && !ts.Strikethrough;
    }

    /// <summary>
    /// The colour a text node paints with: the nearest set text colour from it up (its own, else its style's),
    /// as paint refines it down the tree.
    /// </summary>
    internal Rgba PaintedTextColor(int id)
    {
        for (int n = id; n != 0; n = Tree.Parent(n))
        {
            if ((Ui[n].Flags & UiFlags.OwnTextColor) != 0)
            {
                return _backgrounds[Ui[n].TextColor];
            }

            if (Tree.StyleOf(n).TextColor is { } c)
            {
                return c;
            }
        }
        return TextStyle.Default.Color;
    }

    /// <summary>
    /// Recolour a text node's glyphs in the scene its window painted last; it paints all of them in one colour.
    /// False if it drew more than that: colour glyphs, whose tiles can hold the text colour, or lines under or through
    /// the text. Then the text is painted again.
    /// </summary>
    internal bool RecolorText(int id, Scene scene)
    {
        ref var run = ref Runs[Tree.Payload(id)];
        if (!run.OneColor)
        {
            return false;
        }

        if (run.SpriteCount > 0)
        {
            scene.RecolorSprites(run.SpriteFirst, run.SpriteCount, PaintedTextColor(id));
        }

        return true;
    }

    /// <summary>
    /// The text nodes that show in <paramref name="id"/>, each with the sprites it drew when it was last painted, for a tool that
    /// asks whose a letter is. One that wasn't painted last, being out of view, still has those it drew before.
    /// </summary>
    internal void TextIn(int id, List<(int First, int Count, Node Node)> into)
    {
        if (Tree.StyleOf(id).Hidden)
        {
            return;
        }

        if ((Ui[id].Flags & UiFlags.Text) != 0 && Runs[Tree.Payload(id)] is { SpriteCount: > 0 } run)
        {
            into.Add((run.SpriteFirst, run.SpriteCount, NodeOf(id)));
        }

        for (int c = Tree.FirstChild(id); c != 0; c = Tree.NextSibling(c))
        {
            TextIn(c, into);
        }
    }

    /// <summary>Run <paramref name="write"/> into the scratch buffer, then set the node's text from it.</summary>
    internal void WriteText(Node n, Action<TextBuilder> write)
    {
        int start = _scratchLength, around = _colorsFrom, aroundFirst = _colorsFirst, first = _colorCount;
        (_colorsFrom, _colorsFirst) = (start, first);
        try
        {
            write(new TextBuilder(this, colors: true));
            if (Tree.IsLive(n.Id, n.Gen))
            {
                SetText(n, _scratch.AsSpan(start, _scratchLength - start), _colors.AsSpan(first, _colorCount - first));
            }
        }
        finally { (_scratchLength, _colorsFrom, _colorsFirst, _colorCount) = (start, around, aroundFirst, first); }
    }

    /// <summary>Where what is appended next goes in the scratch buffer.</summary>
    internal int ScratchLength => _scratchLength;

    internal void ScratchAppend(ReadOnlySpan<char> text)
    {
        if (_scratchLength + text.Length > _scratch.Length)
        {
            GrowScratch(_scratchLength + text.Length);
        }

        text.CopyTo(_scratch.AsSpan(_scratchLength));
        _scratchLength += text.Length;
    }

    internal void ScratchFormat<T>(T value, string? format) where T : ISpanFormattable
    {
        int written;
        while (!value.TryFormat(_scratch.AsSpan(_scratchLength), out written, format, null))
        {
            GrowScratch(_scratch.Length * 2);
        }

        _scratchLength += written;
    }

    internal void ScratchReserve(int length)
    {
        if (_scratchLength + length > _scratch.Length)
        {
            GrowScratch(_scratchLength + length);
        }
    }

    void GrowScratch(int needed) =>
        Array.Resize(ref _scratch, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(needed, _scratch.Length * 2)));

    /// <summary>The text style a node inherits: each property from the nearest node (itself first) that sets it.</summary>
    const int InheritedSlots = 64;
    readonly int[] _inheritedNode = new int[InheritedSlots];
    readonly int[] _inheritedPass = new int[InheritedSlots];
    readonly TextStyle[] _inheritedStyle = new TextStyle[InheritedSlots];
    int _textPass;
    bool _inTextPass;

    /// <summary>Styles stay put until <see cref="EndTextPass"/>, so inherited text styles may be remembered.</summary>
    internal void BeginTextPass() { _textPass++; _inTextPass = true; }
    internal void EndTextPass() => _inTextPass = false;

    /// <summary>Styles changed during a pass, by a rule that reads the layout: what was remembered of them no longer holds.</summary>
    internal void ForgetInheritedText() => _textPass++;

    /// <summary>The text style a window's tree starts from: the usual one, at the size the person asks for.</summary>
    internal static TextStyle RootTextStyle => TextStyle.Default with { Larger = Preferences.Larger };

    internal TextStyle ResolveTextStyle(int id) =>
        _inTextPass ? Inherited(Tree.Parent(id)).Refine(in Tree.StyleOf(id)) : WalkTextStyle(id);

    TextStyle Inherited(int n)
    {
        if (n == 0)
        {
            return RootTextStyle;
        }

        int slot = n & (InheritedSlots - 1);
        if (_inheritedNode[slot] == n && _inheritedPass[slot] == _textPass)
        {
            return _inheritedStyle[slot];
        }

        var style = Inherited(Tree.Parent(n)).Refine(in Tree.StyleOf(n));
        _inheritedNode[slot] = n;
        _inheritedPass[slot] = _textPass;
        _inheritedStyle[slot] = style;
        return style;
    }

    TextStyle WalkTextStyle(int id)
    {
        bool? fixedSize = null;
        Rgba? color = null; float? size = null; FontFamily? family = null; FontWeight? weight = null; bool? italic = null;
        float? lineHeight = null, spacing = null; bool? underline = null, strikethrough = null; TextAlign? align = null; TextWrap? wrap = null; int? maxLines = null; TextOverflow? overflow = null; FontFeatures? features = null;
        for (int n = id; n != 0; n = Tree.Parent(n))
        {
            ref readonly var st = ref Tree.StyleOf(n);
            color ??= st.TextColor; size ??= st.FontSize; family ??= st.FontFamily; weight ??= st.FontWeight; italic ??= st.Italic;
            lineHeight ??= st.LineHeight; align ??= st.TextAlign; wrap ??= st.TextWrap; maxLines ??= st.MaxLines; overflow ??= st.TextOverflow;
            spacing ??= st.LetterSpacing; underline ??= st.Underline; strikethrough ??= st.Strikethrough; features ??= st.FontFeatures; fixedSize ??= st.FixedTextSize;
        }
        var d = RootTextStyle;
        return new TextStyle(color ?? d.Color, size ?? d.FontSize, family ?? d.Family, weight ?? d.Weight, italic ?? d.Italic,
            lineHeight ?? d.LineHeight, align ?? d.Align, wrap ?? d.Wrap, maxLines ?? d.MaxLines, overflow ?? d.Overflow,
            spacing ?? d.LetterSpacing, underline ?? d.Underline, strikethrough ?? d.Strikethrough, features ?? d.Features)
        {
            Larger = d.Larger,
            FixedSize = fixedSize ?? d.FixedSize,
        };
    }

    /// <summary>
    /// A paragraph that fits on one line is as wide as its advance; one that breaks is as wide as its widest
    /// line, and as tall as its lines.
    /// </summary>
    public Size Measure(LayoutTree tree, int node, int payload, float availableWidth)
    {
        if ((Ui[node].Flags & UiFlags.Content) != 0)
        {
            return MeasureContent(node, availableWidth);
        }

        ref var run = ref Shaped(node, payload);
        Wrap(ref run, availableWidth);
        return new Size(run.LineCount == 1 && !run.Truncated ? run.Width : run.Widest, TextHeight(ref run));
    }

    /// <summary>A text field is 240 px wide, and an area 320, where nothing gives it a width: what it holds doesn't.</summary>
    public float NaturalWidth(int node) => EditorRef(node).Multiline ? 320 : 240;

    /// <summary>How wide a character is in the font a node has or inherits, whether it holds text or not.</summary>
    public float CharacterWidth(int node) => Text?.CharacterWidth(ResolveTextStyle(node)) ?? float.NaN;

    /// <summary>The first line's baseline, where <see cref="PaintText"/> draws it. Images and canvases have none.</summary>
    public float Baseline(LayoutTree tree, int node, int payload, float width)
    {
        if ((Ui[node].Flags & UiFlags.Content) != 0)
        {
            return float.NaN;
        }

        ref readonly var st = ref tree.StyleOf(node);
        ref var run = ref Shaped(node, payload);
        float line = run.Ascent;
        if (run.Rich > 0 || run.Tall)
        {
            Wrap(ref run, width - st.Padding.Horizontal - st.BorderWidths.Horizontal);
            TextLine single = default;
            line = Paragraph(ref run, ref single).Boxes[0].Baseline;
        }

        return st.Padding.Top + st.BorderWidths.Top + line;
    }

    /// <summary>
    /// A text leaf draws its lines from its content box (see <see cref="PaintText"/>), wrapped for the box it was
    /// given. Glyphs can reach past their advance box (overhangs, accents), and a font size on every side is a
    /// generous bound; a right-to-left paragraph too long for its box overflows to the left. Text that ends in "…" where
    /// its box does has nothing past it, and the spaces a wrapped line ends in don't count, as in a browser.
    /// </summary>
    public Bounds Ink(LayoutTree tree, int node, int payload, float width, float height, out Bounds content)
    {
        if ((Ui[node].Flags & UiFlags.Content) != 0)
        {
            return content = new Bounds(0, 0, width, height);
        }

        ref readonly var st = ref tree.StyleOf(node);
        ref var run = ref Shaped(node, payload);
        if (run.Rich > 0 && _richTexts[run.Rich - 1] is InlineText inline)
        {
            PlaceParts(node, ref run, inline, width, ResolveTextStyle(node));
        }
        else
        {
            Wrap(ref run, width - st.Padding.Horizontal - st.BorderWidths.Horizontal);
        }

        float fs = run.Rich > 0 ? MathF.Max(run.FontSize, _richTexts[run.Rich - 1]!.MaxSize) : run.FontSize;
        float w = MathF.Max(run.Width, run.Widest);
        float left = st.Padding.Left + st.BorderWidths.Left - fs, top = st.Padding.Top + st.BorderWidths.Top - fs;
        float tall = TextHeight(ref run), room = width - st.Padding.Horizontal - st.BorderWidths.Horizontal;
        content = new Bounds(left + fs, top + fs, run.Widest, tall);
        if (run.Widest > room)
        {
            content = ResolveTextStyle(node).Overflow == TextOverflow.Ellipsis ? content with { Width = room }
                : (run.BaseLevel & 1) != 0 ? content with { X = content.X + room - run.Widest } : content;
        }

        if ((run.BaseLevel & 1) != 0) { left -= w; w *= 2; }
        return new Bounds(left, top, w + 2 * fs, tall + 2 * fs);
    }
}
