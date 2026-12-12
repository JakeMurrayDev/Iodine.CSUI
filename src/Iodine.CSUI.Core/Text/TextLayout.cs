namespace Iodine.CSUI.Typography;


/// <summary>
/// One line of a wrapped paragraph: a range of its glyphs (in storage order: words in logical order) and of
/// its text. <see cref="Width"/> leaves out whitespace at the line's end, which hangs past the edge.
/// </summary>
public record struct TextLine
{
    public int GlyphStart, GlyphEnd;
    public int TextStart, TextEnd;
    /// <summary>Advance width without trailing whitespace: what alignment and measuring use.</summary>
    public float Width;
    /// <summary>Pen positions of the line's start and end in the unwrapped paragraph.</summary>
    public float PenStart, PenEnd;
}

/// <summary>A word, or part of one, as a line shows it: its glyph range and bidi level.</summary>
internal record struct LinePiece(int Start, int End, byte Level);

/// <summary>
/// Breaking a shaped paragraph into lines, and finding where things are on them. Glyphs are not shaped
/// again at a break: a line takes whole words, and a word wider than the line by itself is split between
/// grapheme clusters. Lines with right-to-left text show their words in the order rule L2 gives.
/// </summary>
public static class TextLayout
{
    /// <summary>Glyph <paramref name="g"/>'s advance: pen positions only grow through the glyph array.</summary>
    public static float Advance(ReadOnlySpan<ShapedGlyph> glyphs, int g, float paragraphWidth) =>
        (g + 1 < glyphs.Length ? glyphs[g + 1].X : paragraphWidth) - glyphs[g].X;

    static float PenAt(ReadOnlySpan<ShapedGlyph> glyphs, int g, float paragraphWidth) =>
        g < glyphs.Length ? glyphs[g].X : paragraphWidth;

    static int WordEnd(ReadOnlySpan<ShapedGlyph> glyphs, int g)
    {
        int e = g + 1;
        while (e < glyphs.Length && !glyphs[e].StartsWord)
        {
            e++;
        }

        return e;
    }

    static int WordStart(ReadOnlySpan<ShapedGlyph> glyphs, int g)
    {
        while (g > 0 && !glyphs[g].StartsWord)
        {
            g--;
        }

        return g;
    }

    /// <summary>Whitespace that hangs at a line's end: spaces, tabs and the line break itself.</summary>
    public static bool IsHanging(char c) => c is ' ' or '\t' or '\u3000' or '\n' or '\r' or '\v' or '\f' or '\u0085' or '\u2028' or '\u2029';

    public static bool IsHardBreak(char c) => c is '\n' or '\r' or '\v' or '\f' or '\u0085' or '\u2028' or '\u2029';

    /// <summary>The characters <see cref="IsHardBreak"/> accepts, for searching.</summary>
    public static readonly System.Buffers.SearchValues<char> HardBreaks = System.Buffers.SearchValues.Create("\n\r\v\f\u0085\u2028\u2029");

    /// <summary>The first character of the text the glyphs from <paramref name="g"/> on show.</summary>
    static int TextStartAt(ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, int g)
    {
        if (g >= glyphs.Length)
        {
            return text.Length;
        }

        if (!glyphs[g].IsRtl)
        {
            return glyphs[g].Cluster;
        }
        // An RTL word lists its glyphs right to left: its first character is its last glyph's.
        int min = glyphs[g].Cluster;
        for (int k = g + 1; k < glyphs.Length && !glyphs[k].StartsWord; k++)
        {
            min = Math.Min(min, glyphs[k].Cluster);
        }

        return min;
    }

    /// <summary>Width of the whitespace at the logical end of glyphs [start, end) of one word.</summary>
    static float TrailingWhitespace(ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, int start, int end, float paragraphWidth)
    {
        float w = 0;
        if (start < end && glyphs[start].IsRtl)
        {
            for (int k = start; k < end && IsHanging(text[glyphs[k].Cluster]); k++)
            {
                w += Advance(glyphs, k, paragraphWidth);
            }
        }
        else
        {
            for (int k = end - 1; k >= start && IsHanging(text[glyphs[k].Cluster]); k--)
            {
                w += Advance(glyphs, k, paragraphWidth);
            }
        }
        return w;
    }

    static bool EndsWithHardBreak(ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, int start, int end)
    {
        if (start >= end)
        {
            return false;
        }

        int last = glyphs[start].IsRtl ? glyphs[start].Cluster : glyphs[end - 1].Cluster;
        for (int k = start; k < end; k++)
        {
            last = Math.Max(last, glyphs[k].Cluster);
        }

        return IsHardBreak(text[last]);
    }

    /// <summary>The whole paragraph as one line (what a paragraph without breaks that fits its box shows).</summary>
    public static TextLine SingleLine(ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, float paragraphWidth)
    {
        int n = glyphs.Length;
        float trailing = 0;
        for (int k = n - 1; k >= 0 && !glyphs[k].IsRtl && IsHanging(text[glyphs[k].Cluster]); k--)
        {
            trailing += Advance(glyphs, k, paragraphWidth);
        }

        return new TextLine
        {
            GlyphStart = 0,
            GlyphEnd = n,
            TextStart = 0,
            TextEnd = text.Length,
            Width = paragraphWidth - trailing,
            PenStart = 0,
            PenEnd = paragraphWidth,
        };
    }

    /// <summary>
    /// Break a paragraph into lines no wider than <paramref name="maxWidth"/> (whitespace at a line's end
    /// aside), at most <paramref name="maxLines"/> of them. Writes the lines into <paramref name="lines"/>
    /// (grown as needed) unless it is null, and returns how many there are.
    /// </summary>
    public static int Wrap(ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, float paragraphWidth, float maxWidth,
        int maxLines, ref TextLine[]? lines, out float widest, out bool truncated)
    {
        var w = new Wrapper(text, glyphs, paragraphWidth, text.Length, endsText: true, maxLines <= 0 ? int.MaxValue : maxLines, lines);
        w.Run(maxWidth);
        lines = w.Lines;
        widest = w.Widest;
        truncated = w.Truncated;
        return w.Count;
    }

    /// <summary>
    /// Break part of a run of text into lines, for an edit that changed only that part. The part must start
    /// a line (at the text's start, or after a hard break) and end one (at a hard break, or the text's end):
    /// lines restart after every hard break, so the lines around it stay as they were.
    /// <paramref name="glyphs"/> are the part's glyphs, positioned in the whole run; <paramref name="penEnd"/>
    /// is the pen after them, and <paramref name="textEnd"/> the text index after them.
    /// <paramref name="endsText"/> says whether the part runs to the text's end, where text that ends in a
    /// line break ends on an empty line. The lines' glyph indices count from the part's first glyph.
    /// </summary>
    public static int WrapPart(ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, float penEnd, int textEnd, bool endsText,
        float maxWidth, ref TextLine[]? lines, out float widest)
    {
        var w = new Wrapper(text, glyphs, penEnd, textEnd, endsText, int.MaxValue, lines);
        w.Run(maxWidth);
        lines = w.Lines;
        widest = w.Widest;
        return w.Count;
    }

    ref struct Wrapper
    {
        readonly ReadOnlySpan<char> _text;
        readonly ReadOnlySpan<ShapedGlyph> _glyphs;
        readonly float _paragraphWidth;   // the pen after the last glyph
        readonly int _maxLines;
        readonly int _textEnd;            // the text index after the last glyph
        readonly bool _endsText;
        public TextLine[]? Lines;
        public int Count;
        public float Widest;
        public bool Truncated;
        int _lineStart;
        float _lineWidth;   // pen width so far, trailing whitespace included

        public Wrapper(ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, float paragraphWidth, int textEnd, bool endsText, int maxLines, TextLine[]? lines)
        {
            _text = text;
            _glyphs = glyphs;
            _paragraphWidth = paragraphWidth;
            _textEnd = textEnd;
            _endsText = endsText;
            _maxLines = maxLines;
            Lines = lines;
        }

        public void Run(float maxWidth)
        {
            var glyphs = _glyphs;
            int n = glyphs.Length;
            int g = 0;
            bool trailingBreak = false;
            while (g < n)
            {
                int we = WordEnd(glyphs, g);
                float w = PenAt(glyphs, we, _paragraphWidth) - glyphs[g].X;
                float ws = TrailingWhitespace(_text, glyphs, g, we, _paragraphWidth);
                bool hard = EndsWithHardBreak(_text, glyphs, g, we);
                if (g > _lineStart && _lineWidth + w - ws > maxWidth)
                {
                    if (!Emit(g))
                    {
                        return;
                    }

                    continue;   // the word starts the next line
                }
                if (g == _lineStart && w - ws > maxWidth && !glyphs[g].IsRtl)
                {
                    // A word wider than the line: split it between clusters, keeping at least one.
                    int split = g + 1;
                    while (split < we && glyphs[split].Cluster == glyphs[g].Cluster)
                    {
                        split++;
                    }

                    for (int k = split; k < we; k++)
                    {
                        if (glyphs[k].Cluster == glyphs[k - 1].Cluster)
                        {
                            continue;
                        }

                        if (glyphs[k].X - glyphs[g].X > maxWidth)
                        {
                            break;
                        }

                        split = k;
                    }
                    // Keep grapheme clusters whole: move back to a cluster boundary that is a grapheme boundary.
                    while (split > g + 1 && split < we && Graphemes.Floor(_text, glyphs[split].Cluster) != glyphs[split].Cluster)
                    {
                        split--;
                    }

                    if (split < we)
                    {
                        if (!Emit(split))
                        {
                            return;
                        }

                        g = split;
                        continue;
                    }
                }
                _lineWidth += w;
                g = we;
                if (hard)
                {
                    if (!Emit(g))
                    {
                        return;
                    }

                    trailingBreak = g == n;
                }
            }
            // Text that ends in a line break ends on an empty line (where a caret after the break goes);
            // a line limit drops it quietly, since it shows nothing.
            if (trailingBreak)
            {
                if (Count < _maxLines && _endsText)
                {
                    Emit(n);
                }
            }
            else if (_lineStart < n || Count == 0)
            {
                Emit(n);
            }
        }

        bool Emit(int end)
        {
            if (Count == _maxLines)
            {
                Truncated = true;
                return false;
            }
            var glyphs = _glyphs;
            int start = _lineStart;
            float penStart = PenAt(glyphs, start, _paragraphWidth), penEnd = PenAt(glyphs, end, _paragraphWidth);
            float visible = 0;
            if (end > start)
            {
                int lastWord = Math.Max(start, WordStart(glyphs, end - 1));
                visible = penEnd - penStart - TrailingWhitespace(_text, glyphs, lastWord, end, _paragraphWidth);
            }
            if (Lines != null)
            {
                if (Count == Lines.Length)
                {
                    Array.Resize(ref Lines, Math.Max(4, Count * 2));
                }

                Lines[Count] = new TextLine
                {
                    GlyphStart = start,
                    GlyphEnd = end,
                    TextStart = start < glyphs.Length ? TextStartAt(_text, glyphs, start) : _textEnd,
                    TextEnd = end < glyphs.Length ? TextStartAt(_text, glyphs, end) : _textEnd,
                    Width = visible,
                    PenStart = penStart,
                    PenEnd = penEnd,
                };
            }
            Widest = MathF.Max(Widest, visible);
            Count++;
            _lineStart = end;
            _lineWidth = 0;
            return true;
        }
    }

    /// <summary>
    /// The pieces of a line in visual order, left to right: one piece for a line of left-to-right text,
    /// else its words reordered by rule L2. Returns how many were written into <paramref name="pieces"/>.
    /// </summary>
    internal static int VisualPieces(ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, in TextLine line, byte baseLevel, ref LinePiece[] pieces)
    {
        int start = line.GlyphStart, end = line.GlyphEnd;
        if (start >= end)
        {
            return 0;
        }

        bool simple = baseLevel == 0;
        for (int g = start; simple && g < end; g++)
        {
            simple = glyphs[g].Level == 0;
        }

        if (simple)
        {
            pieces[0] = new LinePiece(start, end, 0);
            return 1;
        }
        int count = 0;
        for (int g = start; g < end;)
        {
            int e = Math.Min(WordEnd(glyphs, g), end);
            if (count == pieces.Length)
            {
                Array.Resize(ref pieces, count * 2);
            }

            pieces[count++] = new LinePiece(g, e, (byte)glyphs[g].Level);
            g = e;
        }
        // L1: whitespace at the end of the line goes back to the paragraph level.
        for (int p = count - 1; p >= 0; p--)
        {
            bool blank = true;
            for (int g = pieces[p].Start; blank && g < pieces[p].End; g++)
            {
                blank = IsHanging(text[glyphs[g].Cluster]);
            }

            if (!blank)
            {
                break;
            }

            pieces[p].Level = baseLevel;
        }
        Span<byte> levels = count <= 128 ? stackalloc byte[count] : new byte[count];
        Span<int> order = count <= 128 ? stackalloc int[count] : new int[count];
        for (int p = 0; p < count; p++)
        {
            levels[p] = pieces[p].Level;
        }

        BidiResolver.Reorder(levels, order);
        Span<LinePiece> logical = count <= 64 ? stackalloc LinePiece[count] : new LinePiece[count];
        pieces.AsSpan(0, count).CopyTo(logical);
        for (int p = 0; p < count; p++)
        {
            pieces[p] = logical[order[p]];
        }

        return count;
    }

    /// <summary>Where a line starts, from its box's left edge, for an alignment.</summary>
    public static float AlignOffset(in TextLine line, float boxWidth, TextAlign align, byte baseLevel)
    {
        bool rtl = (baseLevel & 1) != 0;
        float slack = boxWidth - (rtl ? line.PenEnd - line.PenStart : line.Width);
        if (slack < 0)
        {
            return rtl ? slack : 0;   // a line too long for its box starts at the start and overflows the end
        }

        return align switch
        {
            TextAlign.Left => 0,
            TextAlign.Right => slack,
            TextAlign.Center => MathF.Floor(slack / 2),
            TextAlign.End => rtl ? 0 : slack,
            _ => rtl ? slack : 0,
        };
    }

    /// <summary>The line holding text index <paramref name="index"/> (a caret before it).</summary>
    public static int LineOf(ReadOnlySpan<TextLine> lines, int index)
    {
        // The last line starting at or before the index (lines start in increasing order).
        int lo = 0, hi = lines.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) >>> 1;
            if (lines[mid].TextStart <= index)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }
        return Math.Max(0, lo);
    }

    /// <summary>
    /// The x (from the line's start, before alignment) of a caret before text index <paramref name="index"/>
    /// on its line: the leading edge of the cluster there, or the end of the line.
    /// </summary>
    public static float CaretX(ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, float paragraphWidth, in TextLine line, byte baseLevel, int index)
    {
        LinePiece[] pieces = s_pieces ??= new LinePiece[16];
        int count = VisualPieces(text, glyphs, line, baseLevel, ref pieces);
        s_pieces = pieces;
        float x = 0;
        bool rtlLine = (baseLevel & 1) != 0;
        for (int p = 0; p < count; p++)
        {
            var piece = pieces[p];
            float pieceStart = glyphs[piece.Start].X;
            float pieceEnd = PenAt(glyphs, piece.End, paragraphWidth);
            bool rtl = (piece.Level & 1) != 0;
            for (int g = piece.Start; g < piece.End; g++)
            {
                if (glyphs[g].Cluster != index)
                {
                    continue;
                }
                // RTL: the cluster's leading edge is its right side, after all of its glyphs.
                if (!rtl)
                {
                    return x + glyphs[g].X - pieceStart;
                }

                int last = g;
                while (last + 1 < piece.End && glyphs[last + 1].Cluster == index)
                {
                    last++;
                }

                return x + PenAt(glyphs, last + 1, paragraphWidth) - pieceStart;
            }
            x += pieceEnd - pieceStart;
        }
        // Past the end, or inside a cluster: the end of the line in its direction.
        if (index >= line.TextEnd || index >= text.Length)
        {
            return rtlLine ? 0 : line.Width;
        }

        float best = rtlLine ? 0 : line.Width;
        int bestCluster = -1;
        x = 0;
        for (int p = 0; p < count; p++)
        {
            var piece = pieces[p];
            float pieceStart = glyphs[piece.Start].X;
            for (int g = piece.Start; g < piece.End; g++)
            {
                int c = glyphs[g].Cluster;
                if (c <= index && c > bestCluster)
                {
                    bestCluster = c;
                    best = x + glyphs[g].X - pieceStart;
                }
            }
            x += PenAt(glyphs, piece.End, paragraphWidth) - pieceStart;
        }
        return best;
    }

    [ThreadStatic] static LinePiece[]? s_pieces;

    /// <summary>
    /// The text index nearest <paramref name="x"/> (from the line's start, before alignment) on a line: a
    /// caret position between grapheme clusters.
    /// </summary>
    public static int HitTest(ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, float paragraphWidth, in TextLine line, byte baseLevel, float x)
    {
        LinePiece[] pieces = s_pieces ??= new LinePiece[16];
        int count = VisualPieces(text, glyphs, line, baseLevel, ref pieces);
        s_pieces = pieces;
        bool rtlLine = (baseLevel & 1) != 0;
        int lineEnd = line.TextEnd;
        // The text end of the line, less a hard break that ends it (the caret goes before the break).
        while (lineEnd > line.TextStart && lineEnd <= text.Length && IsHardBreak(text[lineEnd - 1]))
        {
            lineEnd--;
        }

        if (x <= 0)
        {
            return rtlLine ? lineEnd : line.TextStart;
        }

        float left = 0;
        for (int p = 0; p < count; p++)
        {
            var piece = pieces[p];
            float pieceStart = glyphs[piece.Start].X;
            bool rtl = (piece.Level & 1) != 0;
            for (int g = piece.Start; g < piece.End;)
            {
                int c = glyphs[g].Cluster;
                int last = g;
                while (last + 1 < piece.End && glyphs[last + 1].Cluster == c)
                {
                    last++;
                }

                float x0 = left + glyphs[g].X - pieceStart;
                float x1 = left + PenAt(glyphs, last + 1, paragraphWidth) - pieceStart;
                if (x < x1)
                {
                    int start = Graphemes.Floor(text, c);
                    int end = Graphemes.Next(text, start);
                    bool before = x < (x0 + x1) / 2;
                    int hit = before != rtl ? start : end;
                    return Math.Min(hit, lineEnd);
                }
                g = last + 1;
            }
            left += PenAt(glyphs, piece.End, paragraphWidth) - pieceStart;
        }
        return rtlLine ? line.TextStart : lineEnd;
    }
}
