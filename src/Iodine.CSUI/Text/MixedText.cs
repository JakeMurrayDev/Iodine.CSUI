using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

/// <summary>
/// A paragraph whose characters don't all look the same: they are split into runs, each in one format. The runs are kept
/// as two arrays (where each starts, and its format's number), so an edit rewrites a few numbers and makes no objects.
/// <para>Per format it keeps the font, size and spacing it shapes in and what it needs from a line (above and below the
/// baseline), and per line of the paragraph, where the line sits.</para>
/// </summary>
internal abstract class MixedText
{
    public int[] Starts = new int[4];
    public int[] Formats = new int[4];
    public int Count;
    public int Length;
    public bool BoxesStale = true;

    /// <summary>What shaping and lines need to know of a format: how far it reaches up and down, as its letters do and as its line does.</summary>
    record struct Metrics(TextFont Font, float Size, float Spacing, float LineHeight, float Above, float Below, float Ascent, float Descent, byte Slot, float Drawing = -1);

    Metrics[] _metrics = new Metrics[4];
    RunPaint[] _paints = new RunPaint[4];
    FontRun[] _fontRuns = new FontRun[1];
    LineBox[] _boxes = new LineBox[4];
    int _boxCount;

    /// <summary>The largest font size in the paragraph, or in it since its style last changed.</summary>
    public float MaxSize { get; protected set; }

    /// <summary>How many times the lines' boxes were worked out, so what is placed by them knows when to look again.</summary>
    public int BoxesMade { get; private set; }

    /// <summary>
    /// Bring the formats up to date with the paragraph's text style. Returns whether that shapes the text differently, so
    /// all of it must be shaped again.
    /// </summary>
    public abstract bool Resolve(in TextStyle style, TextSystem text);

    /// <summary>How each format paints where the paragraph's own text style is <paramref name="style"/>.</summary>
    public abstract ReadOnlySpan<RunPaint> Paints(in TextStyle style);

    /// <summary>The format that gives an empty line at <paramref name="index"/> its height.</summary>
    protected abstract int EmptyFormat(int index);

    /// <summary>The run holding character <paramref name="index"/> (the last run for the text's end).</summary>
    public int RunAt(int index)
    {
        int at = Starts.AsSpan(0, Count).BinarySearch(index);
        return at >= 0 ? at : Math.Max(0, ~at - 1);
    }

    public int End(int run) => run + 1 < Count ? Starts[run + 1] : Length;

    /// <summary>The format number of character <paramref name="index"/>; 0 in an empty text.</summary>
    public int FormatAt(int index) => Count == 0 ? 0 : Formats[RunAt(index)];

    /// <summary>How far format <paramref name="n"/>'s letters reach above the baseline, and below it, in logical px.</summary>
    protected (float Ascent, float Descent) Reach(int n) => (_metrics[n].Ascent, _metrics[n].Descent);

    /// <summary>Format <paramref name="n"/> shapes and sits in a line as <paramref name="style"/> says.</summary>
    protected void Put(int n, TextSystem text, in TextStyle style)
    {
        if (n >= _metrics.Length)
        {
            int size = Math.Max(n + 1, _metrics.Length * 2);
            Array.Resize(ref _metrics, size);
            Array.Resize(ref _paints, size);
        }

        float box = style.LineBoxHeight;
        byte slot = text.Fonts.Resolve(style.Family, style.Weight, style.Italic, style.ShownSize);
        var font = text.Fonts.Slots[slot];
        float scale = font.Scale(style.ShownSize);
        float above = text.Metrics(slot, style.ShownSize, 0, box).Ascent;
        var d = text.DecorationMetrics(slot, style.ShownSize);
        _metrics[n] = new Metrics(style.Font, style.ShownSize, style.SpacingPx, box, above, box - above, font.Ascender * scale, -font.Descender * scale, slot);
        _paints[n] = new RunPaint(style.ShownSize, default, false, false, d.UnderlineOffset, d.UnderlineThickness, d.StrikeOffset, d.StrikeThickness);
        MaxSize = MathF.Max(MaxSize, style.ShownSize);
        BoxesStale = true;
    }

    /// <summary>
    /// Format <paramref name="n"/> is a drawing of this size among text in <paramref name="around"/>: its middle is level
    /// with that of the letters, and its line makes room for it.
    /// </summary>
    protected void PutDrawing(int n, TextSystem text, in TextStyle around, Size size)
    {
        Put(n, text, around);
        ref var m = ref _metrics[n];
        float above = (m.Ascent - m.Descent + size.Height) / 2;
        m = m with { LineHeight = size.Height, Above = above, Below = size.Height - above, Ascent = above, Descent = size.Height - above, Drawing = size.Width };
    }

    /// <summary>Format <paramref name="n"/> paints in this colour, with these lines.</summary>
    protected void Paint(int n, Rgba color, bool underline, bool strikethrough) =>
        _paints[n] = _paints[n] with { Color = color, Underline = underline, Strikethrough = strikethrough };

    protected ReadOnlySpan<RunPaint> Painted(int count) => _paints.AsSpan(0, count);

    /// <summary>The fonts and sizes to shape [<paramref name="from"/>, <paramref name="to"/>) in, with ends from <paramref name="from"/>.</summary>
    public ReadOnlySpan<FontRun> FontRuns(int from, int to)
    {
        int n = 0;
        if (Count == 0 || to <= from)
        {
            ref readonly var m = ref _metrics[EmptyFormat(0)];
            _fontRuns[0] = new FontRun(to - from, m.Font, m.Size, m.Spacing);
            return _fontRuns.AsSpan(0, 1);
        }
        for (int k = RunAt(from); k < Count && Starts[k] < to; k++)
        {
            ref readonly var m = ref _metrics[Formats[k]];
            int end = Math.Min(End(k), to) - from;
            if (n > 0 && m.Drawing < 0 && _fontRuns[n - 1].Drawing < 0 && _fontRuns[n - 1].Font == m.Font && _fontRuns[n - 1].Size == m.Size && _fontRuns[n - 1].Spacing == m.Spacing)
            {
                _fontRuns[n - 1] = _fontRuns[n - 1] with { End = end };
                continue;
            }
            if (n == _fontRuns.Length)
            {
                Array.Resize(ref _fontRuns, n * 2);
            }

            _fontRuns[n++] = new FontRun(end, m.Font, m.Size, m.Spacing, m.Drawing);
        }
        return _fontRuns.AsSpan(0, n);
    }

    /// <summary>
    /// Where each of <paramref name="lines"/> sits: as tall as its formats need above the baseline plus what
    /// they need below it, one under the other. A line's closing line break counts only when it is all the
    /// line holds (an empty paragraph keeps the height of its own format).
    /// </summary>
    public ReadOnlySpan<LineBox> Boxes(ReadOnlySpan<TextLine> lines, ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs)
    {
        if (!BoxesStale && _boxCount == lines.Length)
        {
            return _boxes.AsSpan(0, _boxCount);
        }

        if (_boxes.Length < lines.Length)
        {
            _boxes = new LineBox[Math.Max(lines.Length, _boxes.Length * 2)];
        }

        float top = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            int a = lines[i].TextStart, b = lines[i].TextEnd;
            if (b - a > 1 && TextLayout.IsHardBreak(text[b - 1]))
            {
                b--;
            }

            float above = 0, below = 0;
            if (b > a && Count > 0)
            {
                for (int k = RunAt(a); k < Count && Starts[k] < b; k++)
                {
                    ref readonly var m = ref _metrics[Formats[k]];
                    above = MathF.Max(above, m.Above);
                    below = MathF.Max(below, m.Below);
                }
            }
            else
            {
                ref readonly var m = ref _metrics[EmptyFormat(a)];
                above = m.Above;
                below = m.Below;
            }

            Grow(glyphs[lines[i].GlyphStart..lines[i].GlyphEnd], ref above, ref below);
            _boxes[i] = new LineBox(top, above + below, above);
            top += above + below;
        }
        _boxCount = lines.Length;
        BoxesStale = false;
        BoxesMade++;
        return _boxes.AsSpan(0, _boxCount);
    }

    /// <summary>Make room in a line for more than its formats ask for.</summary>
    protected virtual void Grow(ReadOnlySpan<ShapedGlyph> line, ref float above, ref float below)
    {
    }

    /// <summary>
    /// Make room for the glyphs of a line that come from a fallback font taller than their format's own, as lines of
    /// plain text do (see <see cref="UiStore.TallFallback"/>).
    /// </summary>
    protected void GrowForFallback(TextSystem text, ReadOnlySpan<ShapedGlyph> line, ref float above, ref float below)
    {
        int run = 0;
        byte last = FontCollection.NoFont;
        int lastRun = -1;
        foreach (ref readonly var g in line)
        {
            if (g.Font == FontCollection.NoFont || Count == 0)
            {
                continue;
            }

            if (g.Cluster < Starts[run] || g.Cluster >= End(run))
            {
                run = RunAt(g.Cluster);
            }

            if (g.Font == last && run == lastRun)
            {
                continue;
            }

            (last, lastRun) = (g.Font, run);
            ref readonly var m = ref _metrics[Formats[run]];
            if (g.Font == m.Slot || !UiStore.Grows(text, g.Font))
            {
                continue;
            }

            float up = UiStore.AboveIn(text, g.Font, m.Size, m.LineHeight);
            if (MathF.Abs(up - UiStore.AboveIn(text, m.Slot, m.Size, m.LineHeight)) >= m.Size * UiStore.MinGrowth)
            {
                above = MathF.Max(above, up);
                below = MathF.Max(below, m.LineHeight - up);
            }
        }
    }
}
