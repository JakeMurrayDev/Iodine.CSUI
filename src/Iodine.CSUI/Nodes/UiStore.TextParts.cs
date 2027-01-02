using System.Diagnostics.CodeAnalysis;

using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

/// <summary>Text made of other text nodes: see <see cref="InlineText"/>.</summary>
internal sealed partial class UiStore
{
    MixedText?[] _richTexts = new MixedText?[4];
    readonly Stack<int> _freeRich = new();
    int _richTop;

    /// <summary>Keep a run's mixed text and return its number, which is never 0.</summary>
    int KeepRich(MixedText rich)
    {
        if (!_freeRich.TryPop(out int slot))
        {
            if (_richTop == _richTexts.Length)
            {
                Array.Resize(ref _richTexts, _richTop * 2);
            }

            slot = _richTop++;
        }

        _richTexts[slot] = rich;
        return slot + 1;
    }

    void FreeRich(int number)
    {
        if (number < 0)
        {
            return;
        }

        _richTexts[number - 1] = null;
        _freeRich.Push(number - 1);
        if (_freeRich.Count == _richTop)
        {
            _freeRich.Clear();
            _richTop = 0;
        }
    }

    /// <summary>How many runs have mixed text: what this thread's live nodes hold of it.</summary>
    internal int RichCount => _richTop - _freeRich.Count;

    /// <summary>The parts a text node is made of, or <see langword="null"/> for one with text of its own.</summary>
    internal InlineText? InlineOf(int id) =>
        (Ui[id].Flags & UiFlags.Text) != 0 && Runs[Tree.Payload(id)].Rich is > 0 and var rich ? _richTexts[rich - 1] as InlineText : null;

    /// <summary>Make a text node one that shows the text nodes in it. What it says already becomes the first of them.</summary>
    internal InlineText MakeInline(int id)
    {
        if (InlineOf(id) is { } inline)
        {
            return inline;
        }

        int r = Tree.Payload(id), length = Runs[r].Length;
        Node own = default;
        if (length > 0)
        {
            Arena.Chars.Hold();
            try
            {
                var chars = Arena.Chars.AsSpan(Runs[r].Offset, length);
                own = NewText(chars);
                SetTextOf(own.Id, chars, ColorsOf(in Runs[r]));
            }
            finally { Arena.Chars.Release(); }
        }

        inline = new InlineText(this);
        Runs[r].Rich = KeepRich(inline);
        Runs[r].GlyphCount = -1;
        Runs[r].Edited = false;
        if (length > 0)
        {
            AddChild(NodeOf(id), own);
        }

        return inline;
    }

    /// <summary>Check that a node can go inside text, and note that it is there.</summary>
    void JoinText(int child)
    {
        if ((Ui[child].Flags & UiFlags.Content) != 0)
        {
            return;
        }

        if ((Ui[child].Flags & UiFlags.Text) == 0)
        {
            ThrowNotInline();
        }

        if ((Ui[child].Flags & UiFlags.Selectable) != 0)
        {
            ThrowPartSelectable();
        }

        Runs[Tree.Payload(child)].Part = true;
    }

    [DoesNotReturn]
    static void ThrowNotInline() =>
        throw new InvalidOperationException("Iodine: Only text can go inside text, and images, SVG drawings and canvases. Put the text and other nodes side by side in a row instead.");

    [DoesNotReturn]
    static void ThrowPartSelectable() =>
        throw new InvalidOperationException("Iodine: Text inside other text can't be selectable by itself. Make the text around it selectable.");

    [DoesNotReturn]
    static void ThrowMadeOfParts() =>
        throw new InvalidOperationException("Iodine: This text is made of other text. Set the text of one of its parts instead.");

    /// <summary>The children of a text node were linked again.</summary>
    void PartsRelinked(int id)
    {
        for (int c = Tree.FirstChild(id); c != 0; c = Tree.NextSibling(c))
        {
            JoinText(c);
        }

        MakeInline(id).Stale = true;
        PartChanged(id);
    }

    /// <summary>A text node's text, style or parts changed: the text it is in, if any, looks again before it is next used.</summary>
    void PartChanged(int id)
    {
        if ((Ui[id].Flags & UiFlags.Text) != 0 && !Runs[Tree.Payload(id)].Part)
        {
            return;
        }

        for (int p = Tree.Parent(id); p != 0 && InlineOf(p) is { } inline; p = Tree.Parent(p))
        {
            inline.Stale = true;
        }
    }

    /// <summary>The room a drawing in text takes: the size its style gives, or its natural one, and its margins. One side alone keeps its shape.</summary>
    internal Size RoomOfDrawing(int id)
    {
        ref readonly var st = ref Tree.StyleOf(id);
        var natural = _contents[id].Natural;
        float aroundX = st.Padding.Horizontal + st.BorderWidths.Horizontal, aroundY = st.Padding.Vertical + st.BorderWidths.Vertical;
        float shape = !float.IsNaN(st.AspectRatio) && st.AspectRatio > 0 ? st.AspectRatio : natural.Height > 0 ? natural.Width / natural.Height : float.NaN;
        float w = st.Width.Resolve(Tree, id, float.NaN), h = st.Height.Resolve(Tree, id, float.NaN);
        if (float.IsNaN(w))
        {
            w = float.IsNaN(h) || float.IsNaN(shape) ? natural.Width + aroundX : (h - aroundY) * shape + aroundX;
        }

        w = Within(w, st.MinWidth.Resolve(Tree, id, float.NaN), st.MaxWidth.Resolve(Tree, id, float.NaN));
        if (float.IsNaN(h))
        {
            h = float.IsNaN(shape) ? natural.Height + aroundY : (w - aroundX) / shape + aroundY;
        }

        h = Within(h, st.MinHeight.Resolve(Tree, id, float.NaN), st.MaxHeight.Resolve(Tree, id, float.NaN));
        return new Size(MathF.Max(0, w + st.Margin.Horizontal), MathF.Max(0, h + st.Margin.Vertical));

        static float Within(float size, float min, float max)
        {
            size = float.IsNaN(max) ? size : MathF.Min(size, max);
            return MathF.Max(0, float.IsNaN(min) ? size : MathF.Max(size, min));
        }
    }

    /// <summary>What a drawing in text says where words are wanted, as when the text is copied: its label, or nothing.</summary>
    ReadOnlySpan<char> WordsOfDrawing(int id) => AccessOf(id) is { Unheard: false, Label: { } label } ? label : default;

    /// <summary>
    /// Characters [<paramref name="start"/>, <paramref name="end"/>) of a text node as words alone: each drawing in it is its
    /// label.
    /// </summary>
    internal string WordsIn(int id, int start, int end)
    {
        var chars = TextChars(id)[start..end];
        if (InlineOf(id) is not { } inline || !chars.Contains(FontRun.Stand))
        {
            return chars.ToString();
        }

        var said = new System.Text.StringBuilder(chars.Length + 32);
        int at = start;
        foreach (ref readonly var part in inline.Parts.AsSpan(0, inline.PartCount))
        {
            if (part.Drawn && part.Start >= start && part.End <= end)
            {
                said.Append(chars[(at - start)..(part.Start - start)]).Append(WordsOfDrawing(part.Id));
                at = part.End;
            }
        }

        return said.Append(chars[(at - start)..]).ToString();
    }

    /// <summary>As <see cref="PartChanged"/>, for a node that may be neither text nor a drawing.</summary>
    void PartMayHaveChanged(int id)
    {
        if ((Ui[id].Flags & (UiFlags.Text | UiFlags.Content)) != 0)
        {
            PartChanged(id);
        }
    }

    /// <summary>A text node's run with the characters it has now.</summary>
    ref TextRun Fresh(int id)
    {
        ref var run = ref Runs[Tree.Payload(id)];
        if (run.Rich > 0 && _richTexts[run.Rich - 1] is InlineText { Stale: true } inline)
        {
            Gather(id, ref run, inline);
        }

        return ref run;
    }

    /// <summary>
    /// List a text node's parts again, and put their text together as its own. When one part changed length, the edit is
    /// kept to where characters have the part they had, so that what isn't shaped again has the font it was shaped in; when
    /// more did, all of it is shaped again.
    /// </summary>
    void Gather(int id, ref TextRun run, InlineText inline)
    {
        int start = _scratchLength;
        try
        {
            inline.Begin();
            GatherIn(id, -1);
            inline.Done();
            if (inline.Resized > 1)
            {
                run.GlyphCount = -1;
                run.Edited = false;
            }

            var now = _scratch.AsSpan(start, _scratchLength - start);
            if (!now.SequenceEqual(Arena.Chars.AsSpan(run.Offset, run.Length)))
            {
                var (from, oldEnd, newEnd) = inline.Resized == 1 ? inline.ResizedPart : (0, int.MaxValue, int.MaxValue);
                StoreText(id, ref run, now, default, Math.Min(oldEnd, newEnd), Math.Min(now.Length, run.Length) - from);
            }
        }
        finally { _scratchLength = start; }

        void GatherIn(int parent, int index)
        {
            for (int c = Tree.FirstChild(parent); c != 0; c = Tree.NextSibling(c))
            {
                if (Tree.StyleOf(c).Hidden)
                {
                    FlexLayout.Place(Tree, Tree.Nodes, c, 0, 0, 0, 0);
                    continue;
                }

                if ((Ui[c].Flags & UiFlags.Content) != 0)
                {
                    int drawing = inline.Add(c, Tree.Generation(c), index, _scratchLength - start, drawn: true);
                    ScratchAppend([FontRun.Stand]);
                    inline.Close(drawing, _scratchLength - start, text: true);
                    continue;
                }

                ref readonly var text = ref Runs[Tree.Payload(c)];
                int part = inline.Add(c, Tree.Generation(c), index, _scratchLength - start);
                if (text.Rich > 0)
                {
                    GatherIn(c, part);
                }
                else
                {
                    ScratchAppend(Arena.Chars.AsSpan(text.Offset, text.Length));
                    inline.Colored |= text.Rich < 0;
                }

                inline.Close(part, _scratchLength - start, text.Rich <= 0);
            }
        }
    }

    /// <summary>
    /// The text style a part has where the text around it has <paramref name="around"/>. Its opacity is worked into that of
    /// what it is in, as is whether the pointer goes through it.
    /// </summary>
    internal TextStyle PartStyle(int id, in TextStyle around, ref float opacity, ref bool noHits)
    {
        ref readonly var ui = ref Ui[id];
        if ((ui.Flags & UiFlags.Effects) != 0)
        {
            ref var fx = ref EffectsOf(id);
            opacity *= fx.Opacity;
            noHits |= fx.PassThrough || fx.Inert;
        }

        return WithOwnColor(in ui, around.Refine(in Tree.StyleOf(id)));
    }

    /// <summary>A text node's parts, placed for the width of its box and painting as they do where it has <paramref name="ts"/>. Says where their pieces are counted from.</summary>
    internal InlineText PlacedParts(int id, in TextStyle ts, out Point content)
    {
        ref readonly var st = ref Tree.StyleOf(id);
        content = new Point(st.Padding.Left + st.BorderWidths.Left, st.Padding.Top + st.BorderWidths.Top);
        ref var run = ref Shaped(id, Tree.Payload(id));
        var inline = InlineOf(id)!;
        inline.Resolve(ts, Text!);
        PlaceParts(id, ref run, inline, Tree.Box(id).Width, ts);
        return inline;
    }

    /// <summary>Give every part of a text node <paramref name="width"/> wide the box its pieces make together.</summary>
    void PlaceParts(int id, ref TextRun run, InlineText inline, float width, in TextStyle ts)
    {
        ref readonly var st = ref Tree.StyleOf(id);
        float boxWidth = width - st.Padding.Horizontal - st.BorderWidths.Horizontal;
        Wrap(ref run, boxWidth);
        TextLine single = default;
        var view = Paragraph(ref run, ref single);
        var content = new Point(st.Padding.Left + st.BorderWidths.Left, st.Padding.Top + st.BorderWidths.Top);
        if (!inline.Place(Text!, view, PaintOf(in run, ts, boxWidth), content))
        {
            return;
        }

        for (int i = 0; i < inline.PartCount; i++)
        {
            ref readonly var part = ref inline.Parts[i];
            var at = part.Box.Offset(part.Parent < 0 ? content : new Point(0, 0) - inline.Parts[part.Parent].Box.Origin);
            if (part.Drawn && part.First >= 0)
            {
                ref readonly var own = ref Tree.StyleOf(part.Id);
                var m = own.Margin;
                at = new Bounds(at.X + m.Left, at.Y + m.Top, MathF.Max(0, at.Width - m.Horizontal), MathF.Max(0, at.Height - m.Vertical));
                if (Tree.Ink is { } ink)
                {
                    ink[part.Id] = FlexLayout.OwnInk(own, at.Width, at.Height);
                }
            }

            FlexLayout.Place(Tree, Tree.Nodes, part.Id, at.X, at.Y, at.Width, at.Height);
        }
    }

    internal Point MiddleOf(Node node)
    {
        int id = Check(node), top = id;
        var box = Tree.Box(id);
        while ((Ui[top].Flags & UiFlags.Text) != 0 && Runs[Tree.Payload(top)].Part && Tree.Parent(top) is > 0 and var p)
        {
            top = p;
        }

        if (top != id && InlineOf(top) is { Stale: false } inline)
        {
            foreach (ref readonly var part in inline.Parts.AsSpan(0, inline.PartCount))
            {
                if (part.Id == id && part.First >= 0)
                {
                    var at = inline.Pieces[part.First].At;
                    return node.ToWindow(new Point(at.X + at.Width / 2 - part.Box.X, at.Y + at.Height / 2 - part.Box.Y));
                }
            }
        }

        return node.ToWindow(new Point(box.Width / 2, box.Height / 2));
    }

    /// <summary>
    /// The lines a part of some text covers, in window coordinates, into <paramref name="lines"/>: on each line, the
    /// stretches of it there put together. Returns how many, or 0 for a node that isn't part of text that was laid out.
    /// </summary>
    /// <param name="node">The part.</param>
    /// <param name="window">The part's box in the window, which its own box is.</param>
    /// <param name="lines">Where the lines go, first to last.</param>
    internal int LinesOf(Node node, Bounds window, Span<Bounds> lines)
    {
        int id = Check(node), top = id;
        while ((Ui[top].Flags & UiFlags.Text) != 0 && Runs[Tree.Payload(top)].Part && Tree.Parent(top) is > 0 and var p)
        {
            top = p;
        }

        if (top == id || InlineOf(top) is not { Stale: false } inline)
        {
            return 0;
        }

        foreach (ref readonly var part in inline.Parts.AsSpan(0, inline.PartCount))
        {
            if (part.Id != id)
            {
                continue;
            }

            int n = 0, line = -1;
            for (int p = part.First; p >= 0; p = inline.Pieces[p].Next)
            {
                ref readonly var piece = ref inline.Pieces[p];
                var at = new Bounds(window.X + piece.At.X - part.Box.X, window.Y + piece.At.Y - part.Box.Y, piece.At.Width, piece.At.Height);
                if (piece.Line == line)
                {
                    lines[n - 1] = lines[n - 1].Union(at);
                }
                else if (n < lines.Length)
                {
                    lines[n++] = at;
                    line = piece.Line;
                }
                else
                {
                    break;
                }
            }

            return n;
        }

        return 0;
    }

    static ParagraphPaint PaintOf(in TextRun run, in TextStyle ts, float boxWidth) =>
        new(run.FontSize, run.LineHeight, run.Ascent, run.Width, run.BaseLevel, run.PrimaryFont, ts.Align, boxWidth,
            ts.Overflow == TextOverflow.Ellipsis, run.Truncated, ts.Underline, ts.Strikethrough);
}
