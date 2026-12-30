namespace Iodine.CSUI.Typography;


/// <summary>Represents one line of a wrapped paragraph: a range of its glyphs and a range of its text.</summary>
/// <remarks>
/// The glyph range is in storage order, where words are in logical order. <see cref="Width"/> leaves out
/// whitespace at the line's end, which hangs past the edge.
/// </remarks>
internal record struct TextLine
{
    /// <summary>Represents the line's glyph range: <see cref="GlyphStart"/> is its first glyph and <see cref="GlyphEnd"/> the glyph after its last.</summary>
    public int GlyphStart, GlyphEnd;
    /// <summary>Represents the line's text range: <see cref="TextStart"/> is its first UTF-16 index and <see cref="TextEnd"/> the index after its last.</summary>
    public int TextStart, TextEnd;
    /// <summary>Represents the line's advance width without its trailing whitespace, which is what alignment and measuring use.</summary>
    public float Width;
    /// <summary>Represents the pen positions of the line's start and end in the paragraph laid out on one line.</summary>
    public float PenStart, PenEnd;
}

/// <summary>A word, or part of one, as a line shows it: its glyph range and bidi level.</summary>
internal record struct LinePiece(int Start, int End, byte Level);

/// <summary>Breaks a shaped paragraph into lines, and finds where carets and points fall on them.</summary>
/// <remarks>
/// Glyphs are not shaped again at a break: a line takes whole words, and a word wider than the line by itself is
/// split between grapheme clusters. Lines with right-to-left text show their words in the order the Unicode
/// bidirectional algorithm's rule L2 gives. Positions on a line are measured from the line's start, before
/// alignment (see <see cref="AlignOffset(in TextLine, float, TextAlign, byte)"/>).
/// </remarks>
internal static class TextLayout
{
    /// <summary>Returns the advance of glyph <paramref name="g"/> of a shaped paragraph.</summary>
    /// <remarks>Pen positions only grow through the glyph array, so the advance is the distance to the next glyph's pen position, or to the paragraph's end for the last glyph.</remarks>
    /// <param name="glyphs">The paragraph's glyphs.</param>
    /// <param name="g">The index of the glyph.</param>
    /// <param name="paragraphWidth">The pen position after the paragraph's last glyph.</param>
    /// <returns>The glyph's advance in logical pixels.</returns>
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

    /// <summary>Determines whether a character is whitespace that hangs at a line's end: a space, a tab or a line break.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> if <paramref name="c"/> hangs past the end of a line; otherwise, <see langword="false"/>.</returns>
    public static bool IsHanging(char c) => c is ' ' or '\t' or '\u3000' or '\n' or '\r' or '\v' or '\f' or '\u0085' or '\u2028' or '\u2029';

    /// <summary>Determines whether a character is a hard line break.</summary>
    /// <remarks>The hard breaks are line feed, carriage return, vertical tab, form feed, next line (U+0085), and the line and paragraph separators (U+2028 and U+2029).</remarks>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> if <paramref name="c"/> is a hard line break; otherwise, <see langword="false"/>.</returns>
    public static bool IsHardBreak(char c) => c is '\n' or '\r' or '\v' or '\f' or '\u0085' or '\u2028' or '\u2029';

    /// <summary>Represents the characters <see cref="IsHardBreak(char)"/> accepts, for searching text.</summary>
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

    /// <summary>Returns the whole paragraph as one line, as a paragraph without breaks that fits its box shows it.</summary>
    /// <param name="text">The paragraph's text.</param>
    /// <param name="glyphs">The paragraph's glyphs.</param>
    /// <param name="paragraphWidth">The pen position after the paragraph's last glyph.</param>
    /// <returns>A line that holds every glyph and every character of the paragraph.</returns>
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

    /// <summary>Breaks a paragraph into lines no wider than <paramref name="maxWidth"/>, at most <paramref name="maxLines"/> of them.</summary>
    /// <remarks>
    /// A line may be wider by 1/64 of a pixel, so rounding never breaks text in a box made to fit it.
    /// Whitespace at a line's end doesn't count toward its width. Text that ends in a line break ends on an empty
    /// line, where a caret after the break goes; when the line limit leaves no room for that line, it is dropped
    /// without marking the text truncated, since it shows nothing.
    /// </remarks>
    /// <param name="text">The paragraph's text.</param>
    /// <param name="glyphs">The paragraph's glyphs.</param>
    /// <param name="paragraphWidth">The pen position after the paragraph's last glyph.</param>
    /// <param name="maxWidth">The widest a line may be, in logical pixels.</param>
    /// <param name="maxLines">The most lines to make, or 0 or less for no limit.</param>
    /// <param name="lines">The array the lines are written into, grown as needed; <see langword="null"/> to only count and measure them.</param>
    /// <param name="widest">When this method returns, the width of the widest line, its trailing whitespace left out.</param>
    /// <param name="truncated">When this method returns, <see langword="true"/> if text was left over past <paramref name="maxLines"/>; otherwise, <see langword="false"/>.</param>
    /// <returns>The number of lines.</returns>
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

    /// <summary>Breaks part of a run of text into lines, for an edit that changed only that part.</summary>
    /// <remarks>
    /// The part must start a line (at the text's start, or after a hard break) and end one (at a hard break, or the
    /// text's end). Lines restart after every hard break, so the lines around the part stay as they were. The lines'
    /// glyph indices count from the part's first glyph.
    /// </remarks>
    /// <param name="text">The whole text.</param>
    /// <param name="glyphs">The part's glyphs, positioned in the whole run.</param>
    /// <param name="penEnd">The pen position after the part's last glyph.</param>
    /// <param name="textEnd">The text index after the part's last glyph.</param>
    /// <param name="endsText"><see langword="true"/> if the part runs to the text's end, where text that ends in a line break ends on an empty line; otherwise, <see langword="false"/>.</param>
    /// <param name="maxWidth">The widest a line may be, in logical pixels.</param>
    /// <param name="lines">The array the lines are written into, grown as needed; <see langword="null"/> to only count and measure them.</param>
    /// <param name="widest">When this method returns, the width of the widest line, its trailing whitespace left out.</param>
    /// <returns>The number of lines.</returns>
    public static int WrapPart(ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, float penEnd, int textEnd, bool endsText,
        float maxWidth, ref TextLine[]? lines, out float widest)
    {
        var w = new Wrapper(text, glyphs, penEnd, textEnd, endsText, int.MaxValue, lines);
        w.Run(maxWidth);
        lines = w.Lines;
        widest = w.Widest;
        return w.Count;
    }

    /// <summary>
    /// How far past its room a line may reach and still fit, in logical pixels. A box made to fit its text gives the text
    /// its own width less what rounding took when padding and borders were added and taken away again.
    /// </summary>
    internal const float Slack = 1 / 64f;

    ref struct Wrapper
    {
        readonly ReadOnlySpan<char> _text;
        readonly ReadOnlySpan<ShapedGlyph> _glyphs;
        readonly float _paragraphWidth;
        readonly int _maxLines;
        readonly int _textEnd;
        readonly bool _endsText;
        public TextLine[]? Lines;
        public int Count;
        public float Widest;
        public bool Truncated;
        int _lineStart;
        float _lineWidth;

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
            maxWidth += Slack;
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

                    continue;
                }
                if (g == _lineStart && w - ws > maxWidth && !glyphs[g].IsRtl)
                {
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
        Span<byte> levels = count <= 128 ? stackalloc byte[count] : ReorderScratch.Levels(count);
        Span<int> order = count <= 128 ? stackalloc int[count] : ReorderScratch.Order(count);
        for (int p = 0; p < count; p++)
        {
            levels[p] = pieces[p].Level;
        }

        BidiResolver.Reorder(levels, order);
        Span<LinePiece> logical = count <= 64 ? stackalloc LinePiece[count] : ReorderScratch.Logical(count);
        pieces.AsSpan(0, count).CopyTo(logical);
        for (int p = 0; p < count; p++)
        {
            pieces[p] = logical[order[p]];
        }

        return count;
    }

    /// <summary>
    /// The thread's room for reordering a line too long for the stack: a mixed-direction line of over 128 words. Each
    /// array is kept and grows to twice its size or more, so painting such a line again allocates nothing.
    /// </summary>
    static class ReorderScratch
    {
        [ThreadStatic] static byte[]? t_levels;
        [ThreadStatic] static int[]? t_order;
        [ThreadStatic] static LinePiece[]? t_logical;

        public static Span<byte> Levels(int count) => Room(ref t_levels, count);

        public static Span<int> Order(int count) => Room(ref t_order, count);

        public static Span<LinePiece> Logical(int count) => Room(ref t_logical, count);

        static Span<T> Room<T>(ref T[]? array, int count)
        {
            if (array == null || array.Length < count)
            {
                array = new T[Math.Max(count, (array?.Length ?? 0) * 2)];
            }

            return array.AsSpan(0, count);
        }
    }

    /// <summary>Returns where a line starts, from its box's left edge, for an alignment.</summary>
    /// <remarks>A line too long for its box starts at its start edge and overflows the end.</remarks>
    /// <param name="line">The line.</param>
    /// <param name="boxWidth">The width of the box the line is aligned in, in logical pixels.</param>
    /// <param name="align">The alignment.</param>
    /// <param name="baseLevel">The paragraph's base bidi level: even for left to right, odd for right to left.</param>
    /// <returns>The line's offset from the box's left edge in logical pixels, negative for a right-to-left line that overflows its box.</returns>
    public static float AlignOffset(in TextLine line, float boxWidth, TextAlign align, byte baseLevel)
    {
        bool rtl = (baseLevel & 1) != 0;
        float slack = boxWidth - (rtl ? line.PenEnd - line.PenStart : line.Width);
        if (slack < 0)
        {
            return rtl ? slack : 0;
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

    /// <summary>Returns the line that holds text index <paramref name="index"/>, where a caret before that index sits.</summary>
    /// <param name="lines">The paragraph's lines, in order.</param>
    /// <param name="index">The text index.</param>
    /// <returns>The index of the last line that starts at or before <paramref name="index"/>, or 0 if none does.</returns>
    public static int LineOf(ReadOnlySpan<TextLine> lines, int index)
    {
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

    /// <summary>Returns the x of a caret before text index <paramref name="index"/> on its line.</summary>
    /// <remarks>
    /// The caret sits at the leading edge of the cluster that starts at the index: its right side in right-to-left
    /// text. Past the line's end, it sits at the line's end in the paragraph's direction.
    /// </remarks>
    /// <param name="text">The paragraph's text.</param>
    /// <param name="glyphs">The paragraph's glyphs.</param>
    /// <param name="paragraphWidth">The pen position after the paragraph's last glyph.</param>
    /// <param name="line">The line the caret is on.</param>
    /// <param name="baseLevel">The paragraph's base bidi level: even for left to right, odd for right to left.</param>
    /// <param name="index">The text index the caret is before.</param>
    /// <returns>The caret's x from the line's start, before alignment, in logical pixels.</returns>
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

    /// <summary>
    /// Finds where on a line the glyphs of a character are, from the line's start before alignment. Where the direction changes
    /// the carets before and after a character aren't its two edges.
    /// </summary>
    /// <returns><see langword="false"/> if no glyph is its own, as with a later character of a ligature.</returns>
    internal static bool GlyphEdges(ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, float paragraphWidth, in TextLine line, byte baseLevel, int start, int end, out float left, out float right)
    {
        LinePiece[] pieces = s_pieces ??= new LinePiece[16];
        int count = VisualPieces(text, glyphs, line, baseLevel, ref pieces);
        s_pieces = pieces;
        (left, right) = (float.MaxValue, float.MinValue);
        float x = 0;
        for (int p = 0; p < count; p++)
        {
            var piece = pieces[p];
            float pieceStart = glyphs[piece.Start].X;
            for (int g = piece.Start; g < piece.End; g++)
            {
                if (glyphs[g].Cluster >= start && glyphs[g].Cluster < end)
                {
                    left = MathF.Min(left, x + glyphs[g].X - pieceStart);
                    right = MathF.Max(right, x + PenAt(glyphs, g + 1, paragraphWidth) - pieceStart);
                }
            }

            x += PenAt(glyphs, piece.End, paragraphWidth) - pieceStart;
        }

        return left <= right;
    }

    [ThreadStatic] static LinePiece[]? s_pieces;

    /// <summary>Returns the text index nearest <paramref name="x"/> on a line: a caret position between grapheme clusters.</summary>
    /// <remarks>A hard break that ends the line is never chosen: the caret goes before it.</remarks>
    /// <param name="text">The paragraph's text.</param>
    /// <param name="glyphs">The paragraph's glyphs.</param>
    /// <param name="paragraphWidth">The pen position after the paragraph's last glyph.</param>
    /// <param name="line">The line to look on.</param>
    /// <param name="baseLevel">The paragraph's base bidi level: even for left to right, odd for right to left.</param>
    /// <param name="x">The x from the line's start, before alignment, in logical pixels.</param>
    /// <returns>The text index of the caret position nearest <paramref name="x"/>.</returns>
    public static int HitTest(ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, float paragraphWidth, in TextLine line, byte baseLevel, float x)
    {
        LinePiece[] pieces = s_pieces ??= new LinePiece[16];
        int count = VisualPieces(text, glyphs, line, baseLevel, ref pieces);
        s_pieces = pieces;
        bool rtlLine = (baseLevel & 1) != 0;
        int lineEnd = line.TextEnd;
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
