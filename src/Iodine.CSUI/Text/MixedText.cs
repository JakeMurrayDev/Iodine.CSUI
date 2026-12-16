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

    TextFont[] _fonts = new TextFont[4];
    float[] _sizes = new float[4], _spacings = new float[4], _lineHeights = new float[4];
    float[] _above = new float[4], _below = new float[4];
    float[] _ascents = new float[4], _descents = new float[4];
    byte[] _slots = new byte[4];
    RunPaint[] _paints = new RunPaint[4];
    FontRun[] _fontRuns = new FontRun[4];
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
    protected (float Ascent, float Descent) Reach(int n) => (_ascents[n], _descents[n]);

    /// <summary>Format <paramref name="n"/> shapes and sits in a line as <paramref name="style"/> says.</summary>
    protected void Put(int n, TextSystem text, in TextStyle style)
    {
        if (n >= _fonts.Length)
        {
            int size = Math.Max(n + 1, _fonts.Length * 2);
            Array.Resize(ref _fonts, size);
            Array.Resize(ref _sizes, size);
            Array.Resize(ref _spacings, size);
            Array.Resize(ref _lineHeights, size);
            Array.Resize(ref _above, size);
            Array.Resize(ref _below, size);
            Array.Resize(ref _ascents, size);
            Array.Resize(ref _descents, size);
            Array.Resize(ref _slots, size);
            Array.Resize(ref _paints, size);
        }

        float box = style.LineBoxHeight;
        byte slot = text.Fonts.Resolve(style.Family, style.Weight, style.Italic, style.FontSize);
        var font = text.Fonts.Slots[slot];
        float scale = font.Scale(style.FontSize);
        float above = text.Metrics(slot, style.FontSize, 0, box).Ascent;
        var d = text.DecorationMetrics(slot, style.FontSize);
        _fonts[n] = style.Font;
        _sizes[n] = style.FontSize;
        _spacings[n] = style.SpacingPx;
        _lineHeights[n] = box;
        _above[n] = above;
        _below[n] = box - above;
        _ascents[n] = font.Ascender * scale;
        _descents[n] = -font.Descender * scale;
        _slots[n] = slot;
        _paints[n] = new RunPaint(style.FontSize, default, false, false, d.UnderlineOffset, d.UnderlineThickness, d.StrikeOffset, d.StrikeThickness);
        MaxSize = MathF.Max(MaxSize, style.FontSize);
        BoxesStale = true;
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
            int f = EmptyFormat(0);
            _fontRuns[0] = new FontRun(to - from, _fonts[f], _sizes[f], _spacings[f]);
            return _fontRuns.AsSpan(0, 1);
        }
        for (int k = RunAt(from); k < Count && Starts[k] < to; k++)
        {
            int f = Formats[k], end = Math.Min(End(k), to) - from;
            if (n > 0 && _fontRuns[n - 1].Font == _fonts[f] && _fontRuns[n - 1].Size == _sizes[f] && _fontRuns[n - 1].Spacing == _spacings[f])
            {
                _fontRuns[n - 1] = _fontRuns[n - 1] with { End = end };
                continue;
            }
            if (n == _fontRuns.Length)
            {
                Array.Resize(ref _fontRuns, n * 2);
            }

            _fontRuns[n++] = new FontRun(end, _fonts[f], _sizes[f], _spacings[f]);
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
                    int f = Formats[k];
                    above = MathF.Max(above, _above[f]);
                    below = MathF.Max(below, _below[f]);
                }
            }
            else
            {
                int f = EmptyFormat(a);
                above = _above[f];
                below = _below[f];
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
            int f = Formats[run];
            if (g.Font == _slots[f] || !UiStore.Grows(text, g.Font))
            {
                continue;
            }

            float box = _lineHeights[f], up = UiStore.AboveIn(text, g.Font, _sizes[f], box);
            if (MathF.Abs(up - UiStore.AboveIn(text, _slots[f], _sizes[f], box)) >= _sizes[f] * UiStore.MinGrowth)
            {
                above = MathF.Max(above, up);
                below = MathF.Max(below, box - up);
            }
        }
    }
}
