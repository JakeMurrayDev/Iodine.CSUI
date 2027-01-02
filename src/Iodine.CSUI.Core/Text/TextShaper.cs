using System.Runtime.InteropServices;

namespace Iodine.CSUI.Typography;

/// <summary>Represents the font text asks for: a family, a weight, whether it is italic, and which of its shapes to use.</summary>
/// <remarks>The size is given separately, to <see cref="TextShaper.Shape(ReadOnlySpan{char}, in TextFont, float, TextDirection, float)"/> or in a <see cref="FontRun"/>.</remarks>
/// <param name="Family">The font family.</param>
/// <param name="Weight">The weight.</param>
/// <param name="Italic"><see langword="true"/> for an italic face; otherwise, <see langword="false"/>.</param>
/// <param name="Features">Which of the font's alternative shapes to draw in.</param>
public readonly record struct TextFont(FontFamily Family, FontWeight Weight = FontWeight.Normal, bool Italic = false, FontFeatures Features = FontFeatures.None)
{
    /// <summary>Gets the system UI font at normal weight, upright.</summary>
    /// <value>The <see cref="FontFamily.SystemUI"/> family at <see cref="FontWeight.Normal"/>, not italic.</value>
    public static TextFont Default => new(FontFamily.SystemUI);
}

/// <summary>Represents part of a paragraph shaped in one font and size.</summary>
/// <remarks>Runs cover a paragraph in order: a run covers the characters from the previous run's end up to its own <see cref="End"/>, and the last run takes the rest.</remarks>
/// <param name="End">The text index where the run ends.</param>
/// <param name="Font">The font the run is shaped in.</param>
/// <param name="Size">The font size in logical pixels.</param>
/// <param name="Spacing">The space added after each letter, in logical pixels.</param>
/// <param name="Drawing">The width of the drawing the run's one character, <see cref="Stand"/>, stands for, in logical pixels; negative for a run of text.</param>
internal readonly record struct FontRun(int End, TextFont Font, float Size, float Spacing = 0, float Drawing = -1)
{
    /// <summary>Represents the character that stands for a drawing in text: Unicode's object replacement character.</summary>
    /// <remarks>A line can break before and after it, and it has no direction of its own.</remarks>
    public const char Stand = '\uFFFC';
}

/// <summary>Represents a glyph of a shaped paragraph.</summary>
/// <remarks>
/// Glyphs come in words: runs between line-break opportunities, all of one font, script and bidi level. Words are
/// in logical order, and each word's glyphs in visual order, so a right-to-left word's glyphs run right to left
/// through the text. <see cref="X"/> is the pen position in the paragraph laid out on one line in logical order,
/// which is what wrapping measures; painting rearranges words by line.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
internal record struct ShapedGlyph
{
    /// <summary>Represents the pen position from the paragraph's start, in logical pixels, before the glyph's own offset.</summary>
    public float X;
    /// <summary>Represents the UTF-16 index of the first character of the glyph's cluster.</summary>
    public int Cluster;
    /// <summary>Represents the glyph's offset from the pen, in 1/64 of a pixel, with y pointing down.</summary>
    public short Dx, Dy;
    /// <summary>Represents the glyph's id in its font.</summary>
    /// <remarks>A mark that no font has is given <see cref="ushort.MaxValue"/>, which is no glyph, so it draws nothing rather than a missing-glyph box over its letter.</remarks>
    public ushort Id;
    /// <summary>Represents the font slot the glyph is drawn from (see <see cref="FontCollection"/>); <see cref="FontCollection.NoFont"/> draws nothing.</summary>
    public byte Font;
    /// <summary>Represents the glyph's bidi level in bits 0 to 6, and in bit 7 whether it is the first glyph of a word.</summary>
    public byte Bits;

    /// <summary>Gets the glyph's bidi level.</summary>
    /// <value>The level held in <see cref="Bits"/>: even for left to right, odd for right to left.</value>
    public readonly int Level => Bits & 0x7F;

    /// <summary>Gets a value indicating whether the glyph is the first of a word.</summary>
    /// <value><see langword="true"/> if the glyph starts a word; otherwise, <see langword="false"/>.</value>
    public readonly bool StartsWord => (Bits & 0x80) != 0;

    /// <summary>Gets a value indicating whether the glyph is laid out right to left.</summary>
    /// <value><see langword="true"/> if the glyph's bidi level is odd; otherwise, <see langword="false"/>.</value>
    public readonly bool IsRtl => (Bits & 1) != 0;
}

/// <summary>Represents what shaping found out about a paragraph.</summary>
/// <param name="Width">The pen position after the last glyph: the paragraph's width laid out on one line, in logical pixels.</param>
/// <param name="PrimaryFont">The font slot of the font asked for; for a paragraph shaped in runs, the first run's.</param>
/// <param name="BaseLevel">The base bidi level of the text's first paragraph: 0 for left to right, 1 for right to left.</param>
/// <param name="HasBidi"><see langword="true"/> if bidi levels were resolved, because the text may hold right-to-left characters or was shaped right to left; otherwise, <see langword="false"/>, and every glyph is left to right.</param>
/// <param name="HasHardBreaks"><see langword="true"/> if the text holds a hard line break; otherwise, <see langword="false"/>.</param>
internal readonly record struct ShapedParagraph(float Width, byte PrimaryFont, byte BaseLevel, bool HasBidi, bool HasHardBreaks);

/// <summary>Turns a paragraph into positioned glyphs.</summary>
/// <remarks>
/// <para>
/// Shaping finds bidi levels (UAX #9), line-break opportunities (UAX #14) and script runs, picks a font for each
/// grapheme cluster (the one asked for, the color emoji font, or a system fallback), then shapes each word with
/// HarfBuzz. Each paragraph of the text is itemized afresh, so a paragraph shapes the same whatever comes before it.
/// </para>
/// <para>
/// Words are cached by text, font, script and direction, so text that repeats words, or that changes a little as
/// it is typed, reshapes only what is new. A shaper belongs to one thread.
/// </para>
/// </remarks>
internal sealed unsafe class TextShaper : IDisposable
{
    readonly FontCollection _fonts;
    readonly IntPtr _buffer = HB.BufferCreate();
    readonly IntPtr _language;
    readonly BidiResolver _bidi = new();
    readonly WordCache _cache = new();

    byte[] _levels = new byte[256];
    LineBreakKind[] _breaks = new LineBreakKind[256];
    byte[] _fontOf = new byte[256];
    byte[] _scriptOf = new byte[256];

    /// <summary>Represents the glyphs of the last paragraph shaped; the first <see cref="GlyphCount"/> of them are valid.</summary>
    /// <remarks>Each shaping writes over the array, and replaces it with a larger one when the glyphs don't fit.</remarks>
    public ShapedGlyph[] Glyphs = new ShapedGlyph[256];

    /// <summary>Represents how many of <see cref="Glyphs"/> the last shaping made.</summary>
    public int GlyphCount;

    TextFont _lastFont;
    float _lastSize = float.NaN;
    FontFace? _lastFace;
    byte _lastSlot;
    int _lastRegistered;
    float _spacing;
    WordForm _features;
    static readonly byte s_latin = (byte)UnicodeData.Script(UnicodeData.Props('a'));

    /// <summary>Off in tests, to check <see cref="ShapePlain"/> against the general path.</summary>
    internal bool PlainPath = true;

    /// <summary>Initializes a new instance of the <see cref="TextShaper"/> class.</summary>
    /// <remarks>HarfBuzz is told the language of the current UI culture, or English when it names none.</remarks>
    /// <param name="fonts">The fonts to shape with.</param>
    public TextShaper(FontCollection fonts)
    {
        _fonts = fonts;
        var culture = System.Globalization.CultureInfo.CurrentUICulture.Name;
        _language = HB.Language(string.IsNullOrEmpty(culture) ? "en" : culture);
    }

    /// <summary>Gets the fonts the shaper shapes with.</summary>
    /// <value>The font collection given to the constructor.</value>
    public FontCollection Fonts => _fonts;

    /// <summary>Gets how many words the cache holds, and how often a word was found there.</summary>
    /// <value>The words held, the lookups that found their word, and the lookups that did not.</value>
    public (int Words, long Hits, long Misses) CacheStats => (_cache.Count, _cache.Hits, _cache.Misses);

    /// <summary>Whether what is shaped now is private, such as a revealed password: its words are not looked up in the word cache or added to it.</summary>
    internal bool Private
    {
        get => _cache.Private;
        set => _cache.Private = value;
    }

    /// <summary>Clear what the last private shaping left in the shaper's buffers: its glyphs and HarfBuzz's buffer.</summary>
    internal void ForgetPrivate()
    {
        Glyphs.AsSpan(0, GlyphCount).Clear();
        GlyphCount = 0;
        _cache.ForgetScratch();
        HB.BufferClearContents(_buffer);
    }

    /// <summary>Shapes <paramref name="text"/> in one font and size into <see cref="Glyphs"/>.</summary>
    /// <remarks>Printable ASCII that <paramref name="font"/> covers, as most labels are, skips itemizing and bidi.</remarks>
    /// <param name="text">The text to shape.</param>
    /// <param name="font">The font to shape in; clusters it lacks take a fallback font.</param>
    /// <param name="size">The font size in logical pixels.</param>
    /// <param name="direction">The text's direction, or <see cref="TextDirection.Auto"/> to take each paragraph's from its text.</param>
    /// <param name="spacing">The space added after each letter, in logical pixels.</param>
    /// <returns>What shaping found out about the text. The glyphs are the first <see cref="GlyphCount"/> of <see cref="Glyphs"/>.</returns>
    public ShapedParagraph Shape(ReadOnlySpan<char> text, in TextFont font, float size, TextDirection direction = TextDirection.Auto, float spacing = 0)
    {
        _spacing = spacing;
        _features = FormOf(font.Features);
        int n = text.Length;
        FontFace primaryFace;
        byte primary;
        int registered = FontRegistry.Version;
        if (_lastFace != null && font == _lastFont && size == _lastSize && registered == _lastRegistered) { primaryFace = _lastFace; primary = _lastSlot; }
        else
        {
            primaryFace = _fonts.FaceFor(font.Family, font.Weight, font.Italic);
            primary = _fonts.SlotFor(primaryFace, (int)font.Weight, size, font.Italic);
            (_lastFace, _lastFont, _lastSize, _lastSlot, _lastRegistered) = (primaryFace, font, size, primary, registered);
        }
        GlyphCount = 0;
        if (n == 0)
        {
            return new ShapedParagraph(0, primary, direction == TextDirection.RightToLeft ? (byte)1 : (byte)0, false, false);
        }

        if (_levels.Length < n)
        {
            GrowScratch(n);
        }

        bool ascii = PrintableAscii(text, primaryFace, out bool letters, out bool plain);
        if (plain && PlainPath && direction != TextDirection.RightToLeft)
        {
            return ShapePlain(text, primary, letters, size);
        }

        bool bidi = direction == TextDirection.RightToLeft || (!ascii && BidiResolver.NeedsResolving(text));
        byte baseLevel = Levels(text, direction, bidi);

        LineBreaker.Compute(text, _breaks);
        bool hardBreaks;
        if (ascii)
        {
            _fontOf.AsSpan(0, n).Fill(primary);
            _scriptOf.AsSpan(0, n).Fill(letters ? s_latin : (byte)UnicodeData.CommonScript);
            hardBreaks = false;
        }
        else
        {
            hardBreaks = Itemize(text, primaryFace, primary, (int)font.Weight, size);
        }

        float pen = 0;
        int w = 0;
        while (w < n)
        {
            byte slot = _fontOf[w], script = _scriptOf[w], level = _levels[w];
            int end = w + 1;
            while (end < n && _breaks[end] == LineBreakKind.None && _fontOf[end] == slot && _scriptOf[end] == script && _levels[end] == level)
            {
                end++;
            }

            pen = AddWord(text, w, end, slot, script, level, size, pen);
            w = end;
        }
        return new ShapedParagraph(pen, primary, baseLevel, bidi, hardBreaks);
    }

    /// <summary>Shapes <paramref name="text"/> in several fonts and sizes into <see cref="Glyphs"/>.</summary>
    /// <remarks>
    /// Each run's words are shaped in its font and size, and a word that runs on past a run's end is shaped in parts,
    /// without kerning or ligatures across the join. A line still breaks only where the text allows it: the parts of
    /// a word stay one word, except right-to-left ones, which are drawn as words of their own and so may break between
    /// them. The paragraph's primary font is the first run's.
    /// </remarks>
    /// <param name="text">The text to shape.</param>
    /// <param name="runs">The runs that cover the text, in order.</param>
    /// <param name="direction">The text's direction, or <see cref="TextDirection.Auto"/> to take each paragraph's from its text.</param>
    /// <returns>What shaping found out about the text. The glyphs are the first <see cref="GlyphCount"/> of <see cref="Glyphs"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="runs"/> is empty.</exception>
    public ShapedParagraph Shape(ReadOnlySpan<char> text, ReadOnlySpan<FontRun> runs, TextDirection direction)
    {
        if (runs.IsEmpty)
        {
            throw new ArgumentException("Iodine: At least one run is needed.", nameof(runs));
        }

        if (runs.Length == 1 && runs[0].Drawing < 0)
        {
            return Shape(text, runs[0].Font, runs[0].Size, direction, runs[0].Spacing);
        }

        int n = text.Length;
        var head = runs[0].Font;
        byte primary = _fonts.SlotFor(_fonts.FaceFor(head.Family, head.Weight, head.Italic), (int)head.Weight, runs[0].Size, head.Italic);
        GlyphCount = 0;
        if (n == 0)
        {
            return new ShapedParagraph(0, primary, direction == TextDirection.RightToLeft ? (byte)1 : (byte)0, false, false);
        }

        if (_levels.Length < n)
        {
            GrowScratch(n);
        }

        bool bidi = direction == TextDirection.RightToLeft || BidiResolver.NeedsResolving(text);
        byte baseLevel = Levels(text, direction, bidi);
        LineBreaker.Compute(text, _breaks);

        var state = ItemizeState.Start;
        for (int r = 0, start = 0; r < runs.Length && start < n; r++)
        {
            int end = r == runs.Length - 1 ? n : Math.Min(runs[r].End, n);
            if (end <= start)
            {
                continue;
            }

            if (runs[r].Drawing >= 0)
            {
                state.Pass(text, start);
                _fontOf.AsSpan(start, end - start).Fill(primary);
                _scriptOf.AsSpan(start, end - start).Fill(UnicodeData.CommonScript);
                start = end;
                continue;
            }

            var f = runs[r].Font;
            var face = _fonts.FaceFor(f.Family, f.Weight, f.Italic);
            Itemize(text, start, end, face, _fonts.SlotFor(face, (int)f.Weight, runs[r].Size, f.Italic), (int)f.Weight, runs[r].Size, ref state);
            start = end;
        }

        float pen = 0;
        int w = 0, run = 0, runStart = 0;
        while (w < n)
        {
            while (run < runs.Length - 1 && runs[run].End <= w)
            {
                runStart = runs[run++].End;
            }

            int runEnd = run == runs.Length - 1 ? n : runs[run].End;
            if (runs[run].Drawing >= 0)
            {
                AddControls(text, w, runEnd, _levels[w], 0, pen);
                pen += runs[run].Drawing;
                w = runEnd;
                continue;
            }

            byte slot = _fontOf[w], script = _scriptOf[w], level = _levels[w];
            int end = w + 1;
            while (end < runEnd && _breaks[end] == LineBreakKind.None && _fontOf[end] == slot && _scriptOf[end] == script && _levels[end] == level)
            {
                end++;
            }
            bool joins = w == runStart && w > 0 && _breaks[w] == LineBreakKind.None && (level & 1) == 0 && _levels[w - 1] == level;
            _spacing = runs[run].Spacing;
            _features = FormOf(runs[run].Font.Features);
            pen = AddWord(text, w, end, slot, script, level, runs[run].Size, pen, !joins);
            w = end;
        }
        return new ShapedParagraph(pen, primary, baseLevel, bidi, state.HardBreaks);
    }

    /// <summary>
    /// Bidi levels, paragraph by paragraph (a paragraph ends after a paragraph separator), when
    /// <paramref name="resolve"/>; otherwise all left to right. Returns the first paragraph's level.
    /// </summary>
    byte Levels(ReadOnlySpan<char> text, TextDirection direction, bool resolve)
    {
        int n = text.Length;
        if (!resolve)
        {
            _levels.AsSpan(0, n).Clear();
            return 0;
        }
        byte baseLevel = 0;
        int start = 0;
        for (int i = 0; i < n; i++)
        {
            if (!IsParagraphSeparator(text[i]) || (text[i] == '\r' && i + 1 < n && text[i + 1] == '\n'))
            {
                continue;
            }

            byte level = _bidi.Resolve(text[start..(i + 1)], direction, _levels.AsSpan(start));
            if (start == 0)
            {
                baseLevel = level;
            }

            start = i + 1;
        }
        if (start < n)
        {
            byte level = _bidi.Resolve(text[start..], direction, _levels.AsSpan(start));
            if (start == 0)
            {
                baseLevel = level;
            }
        }
        return baseLevel;
    }

    void GrowScratch(int n)
    {
        int size = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)n);
        _levels = new byte[size];
        _breaks = new LineBreakKind[size];
        _fontOf = new byte[size];
        _scriptOf = new byte[size];
    }

    /// <summary>Determines whether a paragraph ends after the character at <paramref name="i"/>.</summary>
    /// <remarks>A paragraph ends after a paragraph separator (see <see cref="IsParagraphSeparator(char)"/>), but not after a carriage return followed by a line feed.</remarks>
    /// <param name="text">The text.</param>
    /// <param name="i">The index of the character.</param>
    /// <returns><see langword="true"/> if a paragraph ends after the character; otherwise, <see langword="false"/>.</returns>
    public static bool EndsParagraph(ReadOnlySpan<char> text, int i) =>
        IsParagraphSeparator(text[i]) && !(text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n');

    /// <summary>Determines whether a character separates paragraphs.</summary>
    /// <remarks>The separators are line feed, carriage return, the information separators U+001C to U+001E, next line (U+0085) and the paragraph separator (U+2029).</remarks>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> if <paramref name="c"/> separates paragraphs; otherwise, <see langword="false"/>.</returns>
    public static bool IsParagraphSeparator(char c) => c is '\n' or '\r' or '\u001C' or '\u001D' or '\u001E' or '\u0085' or '\u2029';
    static bool IsControl(int cp) => cp < 0x20 || (cp >= 0x7F && cp < 0xA0) || cp is 0x2028 or 0x2029;

    /// <summary>Default-ignorable code points: drawn as nothing, so a font need not have them.</summary>
    internal static bool IsIgnorable(int cp) =>
        cp is 0x200B or 0x200C or 0x200D or 0x2060 or 0xFEFF or 0x00AD
        || (cp >= 0xFE00 && cp <= 0xFE0F) || (cp >= 0xE0000 && cp <= 0xE0FFF) || (cp >= 0x2061 && cp <= 0x2064);

    /// <summary>
    /// A font slot and a script for every grapheme cluster. Returns whether there is a hard line break.
    /// Each paragraph starts afresh (its Common characters join its own first script, and the fallback font
    /// last used is forgotten), so a paragraph shapes the same whatever comes before it, and an edit need
    /// reshape only the paragraphs it touches.
    /// </summary>
    bool Itemize(ReadOnlySpan<char> text, FontFace primaryFace, byte primary, int weight, float size)
    {
        var state = ItemizeState.Start;
        Itemize(text, 0, text.Length, primaryFace, primary, weight, size, ref state);
        return state.HardBreaks;
    }

    /// <summary>Where itemizing has got to, carried from one font run to the next.</summary>
    struct ItemizeState
    {
        public int LastScript;
        public int Paragraph;
        public int PendingCommon;
        public bool HardBreaks;

        public static ItemizeState Start => new() { LastScript = -1 };

        /// <summary>Go past the character at <paramref name="i"/>, which has no script: it may be the first of a paragraph.</summary>
        public void Pass(ReadOnlySpan<char> text, int i)
        {
            if (i > 0 && EndsParagraph(text, i - 1))
            {
                LastScript = -1;
                Paragraph = PendingCommon = i;
            }
        }
    }

    /// <summary>Characters [<paramref name="from"/>, <paramref name="to"/>) of the paragraph, in one font run.</summary>
    void Itemize(ReadOnlySpan<char> text, int from, int to, FontFace primaryFace, byte primary, int weight, float size, ref ItemizeState st)
    {
        text = text[..to];
        int n = text.Length;
        bool hardBreaks = st.HardBreaks;
        FontFace? fallback = null;
        byte fallbackSlot = primary;
        int lastScript = st.LastScript, paragraph = st.Paragraph, pendingCommon = st.PendingCommon;
        for (int i = from; i < n;)
        {
            if (i > 0 && EndsParagraph(text, i - 1))
            {
                fallback = null;
                fallbackSlot = primary;
                lastScript = -1;
                paragraph = pendingCommon = i;
            }
            char c = text[i];
            int end, script;
            byte slot;
            if (c < 0x80 && (i + 1 == n || text[i + 1] < 0x300) && !IsControl(c))
            {
                end = i + 1;
                script = (uint)((c | 0x20) - 'a') <= 'z' - 'a' ? s_latin : UnicodeData.CommonScript;
                slot = primaryFace.Covers(c) ? primary : FontForCluster(text[i..end], c, primaryFace, primary, ref fallback, ref fallbackSlot, weight, size);
            }
            else
            {
                end = Graphemes.Next(text, i);
                int cp = UnicodeData.CodePointAt(text, i, out _);
                if (IsControl(cp))
                {
                    slot = FontCollection.NoFont;
                    if (UnicodeData.LineBreak(UnicodeData.Props(cp)) is LineBreakClass.BK or LineBreakClass.CR or LineBreakClass.LF or LineBreakClass.NL)
                    {
                        hardBreaks = true;
                    }
                }
                else
                {
                    slot = FontForCluster(text[i..end], cp, primaryFace, primary, ref fallback, ref fallbackSlot, weight, size);
                }

                script = ClusterScript(text[i..end]);
            }

            if (script == UnicodeData.CommonScript || script == UnicodeData.InheritedScript)
            {
                if (lastScript < 0) { pendingCommon = end; script = UnicodeData.CommonScript; }
                else
                {
                    script = lastScript;
                }
            }
            else
            {
                if (lastScript < 0 && pendingCommon > paragraph)
                {
                    _scriptOf.AsSpan(paragraph, pendingCommon - paragraph).Fill((byte)script);
                }

                lastScript = script;
            }
            if (end == i + 1)
            {
                _fontOf[i] = slot;
                _scriptOf[i] = (byte)script;
            }
            else
            {
                _fontOf.AsSpan(i, end - i).Fill(slot);
                _scriptOf.AsSpan(i, end - i).Fill((byte)script);
            }
            i = end;
        }
        (st.LastScript, st.Paragraph, st.PendingCommon, st.HardBreaks) = (lastScript, paragraph, pendingCommon, hardBreaks);
    }

    /// <summary>
    /// Whether the text is printable ASCII (no controls, no line breaks) that <paramref name="face"/> has every
    /// character of; and whether it is also "plain": letters, digits, spaces and <c>. , : ;</c> only.
    /// </summary>
    static bool PrintableAscii(ReadOnlySpan<char> text, FontFace face, out bool letters, out bool plain)
    {
        letters = false;
        plain = true;
        bool covered = face.CoversPrintableAscii;
        foreach (char c in text)
        {
            if (c < 0x20 || c > 0x7E || (!covered && !face.Covers(c))) { plain = false; return false; }
            bool letter = (uint)((c | 0x20) - 'a') <= 'z' - 'a';
            letters |= letter;
            plain &= letter || char.IsAsciiDigit(c) || c is ' ' or '.' or ',' or ':' or ';';
        }
        return true;
    }

    /// <summary>
    /// Plain text (see <see cref="PrintableAscii"/>) in one pass: one font, one script, left to right, and words that
    /// end where <see cref="LineBreaker"/>'s plain-text rule allows a break, so nothing per character is kept.
    /// </summary>
    ShapedParagraph ShapePlain(ReadOnlySpan<char> text, byte primary, bool letters, float size)
    {
        byte script = letters ? s_latin : (byte)UnicodeData.CommonScript;
        float pen = 0;
        int w = 0;
        for (int i = 1; i < text.Length; i++)
        {
            if (text[i - 1] != ' ')
            {
                continue;
            }

            char c = text[i];
            if (c is not (' ' or '.' or ',' or ':' or ';') || (c != ' ' && i + 1 < text.Length && char.IsAsciiDigit(text[i + 1])))
            {
                pen = AddWord(text, w, i, primary, script, 0, size, pen);
                w = i;
            }
        }
        pen = AddWord(text, w, text.Length, primary, script, 0, size, pen);
        return new ShapedParagraph(pen, primary, 0, false, false);
    }

    internal static int ClusterScript(ReadOnlySpan<char> cluster)
    {
        for (int i = 0; i < cluster.Length;)
        {
            int cp = UnicodeData.CodePointAt(cluster, i, out int len);
            int s = UnicodeData.Script(UnicodeData.Props(cp));
            if (s != UnicodeData.CommonScript && s != UnicodeData.InheritedScript)
            {
                return s;
            }

            i += len;
        }
        return UnicodeData.CommonScript;
    }

    byte FontForCluster(ReadOnlySpan<char> cluster, int cp, FontFace primaryFace, byte primary,
        ref FontFace? fallback, ref byte fallbackSlot, int weight, float size)
    {
        bool emoji = WantsEmoji(cluster, cp);
        if (emoji && _fonts.Emoji is { } e && e.Covers(cp))
        {
            return _fonts.SlotFor(e, weight, size, italic: false);
        }

        if (Covers(primaryFace, cluster))
        {
            return primary;
        }

        if (fallback != null && Covers(fallback, cluster))
        {
            return fallbackSlot;
        }
        var face = _fonts.Fallback(primaryFace, cluster, FirstMissing(primaryFace, cluster, cp), emoji, weight, Private);
        if (face == null || face != _fonts.Emoji && !face.Covers(cp) && primaryFace.Covers(cp))
        {
            return primary;
        }

        fallback = face;
        fallbackSlot = _fonts.SlotFor(face, weight, size, _fonts.Slots[primary].IsItalic);
        return fallbackSlot;
    }

    internal static int FirstMissing(FontFace face, ReadOnlySpan<char> cluster, int first)
    {
        for (int i = 0; i < cluster.Length;)
        {
            int cp = UnicodeData.CodePointAt(cluster, i, out int len);
            if (!IsIgnorable(cp) && !face.Covers(cp))
            {
                return cp;
            }

            i += len;
        }
        return first;
    }

    internal static bool Covers(FontFace face, ReadOnlySpan<char> cluster)
    {
        for (int i = 0; i < cluster.Length;)
        {
            int cp = UnicodeData.CodePointAt(cluster, i, out int len);
            if (!IsIgnorable(cp) && !face.Covers(cp))
            {
                return false;
            }

            i += len;
        }
        return true;
    }

    /// <summary>Whether a cluster asks to be a colour emoji: VS16, or emoji presentation by default and no VS15.</summary>
    internal static bool WantsEmoji(ReadOnlySpan<char> cluster, int cp)
    {
        bool text = false;
        foreach (char c in cluster)
        {
            if (c == '️')
            {
                return true;
            }

            if (c == '︎')
            {
                text = true;
            }
        }
        return !text && UnicodeData.IsEmojiPresentation(UnicodeData.Props(cp));
    }

    float AddWord(ReadOnlySpan<char> text, int start, int end, byte slot, byte script, byte level, float size, float pen, bool startsWord = true)
    {
        if (slot == FontCollection.NoFont)
        {
            return AddControls(text, start, end, level, size, pen, startsWord);
        }

        var instance = _fonts.Slots[slot];
        var word = text[start..end];
        var form = _features | ((level & 1) != 0 ? WordForm.RightToLeft : WordForm.None);
        bool spaced = _spacing != 0 && !IsCursive(script);
        if (spaced)
        {
            form |= WordForm.NoLigatures;
        }

        int entry = _cache.Find(word, slot, script, form);
        if (entry < 0)
        {
            entry = ShapeWord(word, instance, slot, script, form);
        }

        float scale = instance.Scale(size);
        var glyphs = _cache.GlyphsOf(entry);
        if (GlyphCount + glyphs.Length > Glyphs.Length)
        {
            Array.Resize(ref Glyphs, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)(GlyphCount + glyphs.Length)));
        }

        int units = 0, first = GlyphCount;
        byte bits = startsWord ? (byte)(level | 0x80) : level;
        float offsetScale = scale * 64f;
        for (int g = 0; g < glyphs.Length; g++)
        {
            ref readonly var cg = ref glyphs[g];
            ref var o = ref Glyphs[GlyphCount++];
            o.X = pen + units * scale;
            o.Cluster = start + cg.Cluster;
            o.Dx = cg.Dx == 0 ? (short)0 : ClampShort(cg.Dx * offsetScale);
            o.Dy = cg.Dy == 0 ? (short)0 : ClampShort(-cg.Dy * offsetScale);
            o.Id = cg.Id;
            o.Font = slot;
            o.Bits = bits;
            bits = level;
            units += cg.Advance;
        }

        pen += units * scale;
        return spaced ? pen + Space(Glyphs.AsSpan(first, glyphs.Length), glyphs, scale, form) : pen;
    }

    /// <summary>
    /// Put the spacing after each cluster of a word's glyphs and return how much wider it made the word. After a cluster
    /// read from right to left is at its left, so its glyphs move in from the pen. A cluster never gets narrower than
    /// nothing, so pen positions only ever go up.
    /// </summary>
    float Space(Span<ShapedGlyph> glyphs, ReadOnlySpan<WordCache.Glyph> advances, float scale, WordForm form)
    {
        bool rtl = (form & WordForm.RightToLeft) != 0;
        float shift = 0;
        for (int g = 0; g < glyphs.Length;)
        {
            int next = g, units = 0;
            do
            {
                units += advances[next++].Advance;
            }
            while (next < glyphs.Length && glyphs[next].Cluster == glyphs[g].Cluster);

            float add = MathF.Max(_spacing, -units * scale);
            foreach (ref var glyph in glyphs[g..next])
            {
                glyph.X += shift;
                if (rtl)
                {
                    glyph.Dx = ClampShort(glyph.Dx + add * 64);
                }
            }

            shift += add;
            g = next;
        }

        return shift;
    }

    static readonly bool[] s_cursive = CursiveScripts();

    /// <summary>Whether a script's letters join up, so that space between them would break their strokes.</summary>
    static bool IsCursive(byte script) => s_cursive[script];

    static bool[] CursiveScripts()
    {
        string[] tags = ["Adlm", "Arab", "Mand", "Mani", "Mong", "Nkoo", "Ougr", "Phag", "Phlp", "Rohg", "Sogd", "Syrc"];
        var cursive = new bool[256];
        for (int i = 0; i < UnicodeData.ScriptCount; i++)
        {
            cursive[i] = Array.Exists(tags, t => HB.Tag(t) == UnicodeData.ScriptTag(i));
        }

        return cursive;
    }

    static short ClampShort(float v) => (short)Math.Clamp(MathF.Round(v), short.MinValue, short.MaxValue);

    /// <summary>Control characters draw nothing; a tab advances by four spaces.</summary>
    float AddControls(ReadOnlySpan<char> text, int start, int end, byte level, float size, float pen, bool startsWord = true)
    {
        if (GlyphCount + (end - start) > Glyphs.Length)
        {
            Array.Resize(ref Glyphs, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)(GlyphCount + end - start)));
        }

        byte bits = startsWord ? (byte)(level | 0x80) : level;
        for (int i = start; i < end; i++)
        {
            ref var o = ref Glyphs[GlyphCount++];
            o = default;
            o.X = pen;
            o.Cluster = i;
            o.Font = FontCollection.NoFont;
            o.Bits = bits;
            bits = level;
            if (text[i] == '\t')
            {
                pen += size * 4 * 0.27f;
            }
        }
        return pen;
    }

    /// <summary>The font features each form asks HarfBuzz for, and whether on or off.</summary>
    static readonly (WordForm Form, uint Tag, uint Value)[] s_features =
    [
        (WordForm.NoLigatures, HB.Tag("liga"), 0), (WordForm.NoLigatures, HB.Tag("clig"), 0),
        (WordForm.TabularFigures, HB.Tag("tnum"), 1), (WordForm.ProportionalFigures, HB.Tag("pnum"), 1),
        (WordForm.LiningFigures, HB.Tag("lnum"), 1), (WordForm.OldStyleFigures, HB.Tag("onum"), 1),
        (WordForm.SlashedZero, HB.Tag("zero"), 1), (WordForm.SmallCapitals, HB.Tag("smcp"), 1),
    ];

    static WordForm FormOf(FontFeatures features) => (WordForm)((int)features << 1);

    int ShapeWord(ReadOnlySpan<char> word, FontInstance instance, byte slot, byte script, WordForm form)
    {
        HB.BufferClearContents(_buffer);
        fixed (char* p = word)
        {
            HB.BufferAddUtf16(_buffer, p, word.Length, 0, word.Length);
        }

        HB.BufferSetDirection(_buffer, (form & WordForm.RightToLeft) != 0 ? HB.DirectionRtl : HB.DirectionLtr);
        HB.BufferSetScript(_buffer, UnicodeData.ScriptTag(script));
        HB.BufferSetLanguage(_buffer, _language);
        var asked = stackalloc HB.Feature[s_features.Length];
        uint features = 0;
        foreach (var (flag, tag, value) in s_features)
        {
            if ((form & flag) != 0)
            {
                asked[features++] = new(tag, value);
            }
        }

        HB.Shape(instance.Font, _buffer, asked, features);

        var infos = HB.BufferGetGlyphInfos(_buffer, out uint count);
        var positions = HB.BufferGetGlyphPositions(_buffer, out _);
        return _cache.Add(word, slot, script, form, new ReadOnlySpan<HB.GlyphInfo>(infos, (int)count), new ReadOnlySpan<HB.GlyphPosition>(positions, (int)count));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        HB.BufferDestroy(_buffer);
        _cache.Dispose();
    }
}

/// <summary>What else a word is shaped by than its text, font and script.</summary>
/// <remarks>All but the first are <see cref="FontFeatures"/>, one bit up.</remarks>
[Flags]
internal enum WordForm : byte
{
    None = 0,
    RightToLeft = 1,
    TabularFigures = (int)FontFeatures.TabularFigures << 1,
    ProportionalFigures = (int)FontFeatures.ProportionalFigures << 1,
    LiningFigures = (int)FontFeatures.LiningFigures << 1,
    OldStyleFigures = (int)FontFeatures.OldStyleFigures << 1,
    SlashedZero = (int)FontFeatures.SlashedZero << 1,
    SmallCapitals = (int)FontFeatures.SmallCapitals << 1,
    NoLigatures = (int)FontFeatures.NoLigatures << 1,
}

/// <summary>
/// Shaped words, found by their text, font slot, script and form without allocating: an open hash
/// table over flat arrays of characters and glyphs (in font units, so a word serves every size its font
/// instance is drawn at). When it fills up, it empties and refills from what is shaped next.
/// <para>The arrays are native memory. They hold no references, and text that keeps bringing new words
/// (a counter, a clock) grows them now and then: growing native memory leaves no garbage for the GC.</para>
/// </summary>
internal sealed unsafe class WordCache : IDisposable
{
    public struct Glyph
    {
        public int Cluster;
        public int Advance;
        public short Dx, Dy;
        public ushort Id;
    }

    struct Entry
    {
        public int Hash, Next;
        public int CharStart, GlyphStart;
        public ushort CharLength, GlyphCount;
        public byte Slot, Script;
        public WordForm Form;
    }

    const int MaxWordLength = 256;
    const int MaxEntries = 1 << 15;
    const int MaxChars = 1 << 19;
    const int MaxGlyphs = 1 << 18;

    NativeArray<char> _chars = new(4096);
    NativeArray<Glyph> _glyphs = new(4096);
    NativeArray<Entry> _entries = new(256);
    NativeArray<int> _buckets = new(512, clear: true);
    int _charTop, _glyphTop, _count;
    public long Hits, Misses;

    public int Count => _count;

    /// <summary>Bytes of native memory the cache holds.</summary>
    public long ReservedBytes => _chars.Bytes + _glyphs.Bytes + _entries.Bytes + _buckets.Bytes;

    static int HashOf(ReadOnlySpan<char> word, byte slot, byte script, WordForm form) =>
        string.GetHashCode(word) ^ (slot << 8 | script << 16 | (int)form << 24) * 16777619;

    public bool Private;

    public void ForgetScratch()
    {
        _scratch.AsSpan(0, _scratchCount).Clear();
        _scratchCount = 0;
    }

    public int Find(ReadOnlySpan<char> word, byte slot, byte script, WordForm form)
    {
        if (Private) { return -1; }
        if (word.Length > MaxWordLength) { Misses++; return -1; }
        int hash = HashOf(word, slot, script, form);
        var entries = _entries.Span;
        var chars = _chars.Span;
        for (int e = _buckets.Span[hash & (_buckets.Length - 1)] - 1; e >= 0; e = entries[e].Next - 1)
        {
            ref readonly var x = ref entries[e];
            if (x.Hash == hash && x.Slot == slot && x.Script == script && x.Form == form
                && word.SequenceEqual(chars.Slice(x.CharStart, x.CharLength)))
            {
                Hits++;
                return e;
            }
        }
        Misses++;
        return -1;
    }

    public ReadOnlySpan<Glyph> GlyphsOf(int entry)
    {
        if (entry < 0)
        {
            return _scratch.AsSpan(0, _scratchCount);
        }

        ref readonly var x = ref _entries.Span[entry];
        return _glyphs.Span.Slice(x.GlyphStart, x.GlyphCount);
    }

    Glyph[] _scratch = new Glyph[256];
    int _scratchCount;

    public int Add(ReadOnlySpan<char> word, byte slot, byte script, WordForm form, ReadOnlySpan<HB.GlyphInfo> infos, ReadOnlySpan<HB.GlyphPosition> positions)
    {
        int n = infos.Length;
        Span<Glyph> dst;
        bool cache = !Private && word.Length <= MaxWordLength && n <= ushort.MaxValue;
        if (cache && (_count == MaxEntries || _charTop + word.Length > MaxChars || _glyphTop + n > MaxGlyphs))
        {
            Clear();
        }

        if (cache)
        {
            if (_charTop + word.Length > _chars.Length)
            {
                _chars.Grow(Math.Max(_chars.Length * 2, _charTop + word.Length));
            }

            if (_glyphTop + n > _glyphs.Length)
            {
                _glyphs.Grow(Math.Max(_glyphs.Length * 2, _glyphTop + n));
            }

            dst = _glyphs.Span.Slice(_glyphTop, n);
        }
        else
        {
            if (_scratch.Length < n)
            {
                _scratch = new Glyph[(int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)n)];
            }

            dst = _scratch.AsSpan(0, n);
            _scratchCount = n;
        }
        for (int i = 0; i < n; i++)
        {
            dst[i] = new Glyph
            {
                Id = infos[i].Codepoint == 0 && positions[i].XAdvance == 0 ? ushort.MaxValue : (ushort)infos[i].Codepoint,
                Cluster = (int)infos[i].Cluster,
                Advance = positions[i].XAdvance,
                Dx = (short)positions[i].XOffset,
                Dy = (short)positions[i].YOffset,
            };
        }
        if (!cache)
        {
            return -1;
        }

        if (_count == _entries.Length)
        {
            _entries.Grow(_count * 2);
        }

        if (_count * 2 > _buckets.Length)
        {
            Rehash(_buckets.Length * 2);
        }

        int hash = HashOf(word, slot, script, form);
        int e = _count++;
        word.CopyTo(_chars.Span.Slice(_charTop));
        ref int bucket = ref _buckets.Span[hash & (_buckets.Length - 1)];
        _entries.Span[e] = new Entry
        {
            Hash = hash,
            Next = bucket,
            CharStart = _charTop,
            CharLength = (ushort)word.Length,
            GlyphStart = _glyphTop,
            GlyphCount = (ushort)n,
            Slot = slot,
            Script = script,
            Form = form,
        };
        bucket = e + 1;
        _charTop += word.Length;
        _glyphTop += n;
        return e;
    }

    void Rehash(int size)
    {
        _buckets.Grow(size);
        var buckets = _buckets.Span;
        buckets.Clear();
        var entries = _entries.Span;
        for (int e = 0; e < _count; e++)
        {
            ref var x = ref entries[e];
            ref int bucket = ref buckets[x.Hash & (size - 1)];
            x.Next = bucket;
            bucket = e + 1;
        }
    }

    public void Clear()
    {
        _count = 0;
        _charTop = 0;
        _glyphTop = 0;
        _buckets.Span.Clear();
    }

    ~WordCache() => Free();

    public void Dispose()
    {
        Free();
        GC.SuppressFinalize(this);
    }

    void Free()
    {
        _chars.Free();
        _glyphs.Free();
        _entries.Free();
        _buckets.Free();
    }
}

/// <summary>An array of unmanaged values in native memory: grows in place where it can, and is freed by its owner.</summary>
internal unsafe struct NativeArray<T> where T : unmanaged
{
    T* _items;
    public int Length { get; private set; }

    public NativeArray(int length, bool clear = false)
    {
        _items = (T*)(clear ? NativeMemory.AllocZeroed((nuint)length, (nuint)sizeof(T)) : NativeMemory.Alloc((nuint)length, (nuint)sizeof(T)));
        Length = length;
    }

    public readonly Span<T> Span => new(_items, Length);
    public readonly long Bytes => (long)Length * sizeof(T);

    /// <summary>Make room for <paramref name="length"/> values, keeping those there (new ones are undefined).</summary>
    public void Grow(int length)
    {
        if (length <= Length)
        {
            return;
        }

        _items = (T*)NativeMemory.Realloc(_items, (nuint)length * (nuint)sizeof(T));
        Length = length;
    }

    public void Free()
    {
        if (_items == null)
        {
            return;
        }

        NativeMemory.Free(_items);
        _items = null;
        Length = 0;
    }
}
