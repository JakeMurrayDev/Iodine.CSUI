namespace Iodine.CSUI.Typography;

/// <summary>
/// The Unicode properties the text algorithms read (line breaking, bidi, grapheme clusters, script
/// runs, emoji presentation), from the generated tables: one 32-bit value per code point, found through
/// a block index (code points come in blocks, and blocks with identical values share storage).
/// </summary>
internal static partial class UnicodeData
{
    // The packed value: bits 0-5 Line_Break, 6-10 Bidi_Class, 11-15 flags, 16-19 Grapheme_Cluster_Break,
    // 20-21 Indic_Conjunct_Break, 22-23 flags, 24-31 script number.
    const uint EastAsianFlag = 1 << 11;    // East_Asian_Width F, W or H
    const uint InitialQuoteFlag = 1 << 12; // General_Category Pi
    const uint FinalQuoteFlag = 1 << 13;   // General_Category Pf
    const uint PictographicUnassignedFlag = 1 << 14;   // Extended_Pictographic and unassigned
    const uint MarkFlag = 1 << 15;         // General_Category Mn or Mc
    const uint PictographicFlag = 1 << 22; // Extended_Pictographic
    const uint EmojiPresentationFlag = 1 << 23;

    public static uint Props(int cp)
    {
        if ((uint)cp >= 0x110000)
        {
            return 0;
        }

        int block = Index[cp >> Shift];
        return Blocks[(block << Shift) | (cp & ((1 << Shift) - 1))];
    }

    public static LineBreakClass LineBreak(uint props) => (LineBreakClass)(props & 63);
    public static BidiClass Bidi(uint props) => (BidiClass)((props >> 6) & 31);
    public static BidiClass Bidi(int cp) => Bidi(Props(cp));
    public static GraphemeBreakClass GraphemeBreak(uint props) => (GraphemeBreakClass)((props >> 16) & 15);
    public static IndicConjunctBreak IndicConjunct(uint props) => (IndicConjunctBreak)((props >> 20) & 3);
    public static int Script(uint props) => (int)(props >> 24);
    public static bool IsEastAsian(uint props) => (props & EastAsianFlag) != 0;
    public static bool IsInitialQuote(uint props) => (props & InitialQuoteFlag) != 0;
    public static bool IsFinalQuote(uint props) => (props & FinalQuoteFlag) != 0;
    public static bool IsPictographicUnassigned(uint props) => (props & PictographicUnassignedFlag) != 0;
    public static bool IsMark(uint props) => (props & MarkFlag) != 0;
    public static bool IsPictographic(uint props) => (props & PictographicFlag) != 0;
    public static bool IsEmojiPresentation(uint props) => (props & EmojiPresentationFlag) != 0;

    /// <summary>A script number's ISO 15924 tag, as HarfBuzz's <c>hb_script_t</c>.</summary>
    public static uint ScriptTag(int script) => ScriptTags[script];

    /// <summary>
    /// Whether <paramref name="cp"/> is a paired bracket (BD14, BD15): its pair, and true for an opening bracket.
    /// </summary>
    public static bool Bracket(int cp, out int pair, out bool opening)
    {
        var data = BracketData;
        int lo = 0, hi = data.Length / 3 - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            int c = data[mid * 3];
            if (c == cp)
            {
                pair = data[mid * 3 + 1];
                opening = data[mid * 3 + 2] == 1;
                return true;
            }
            if (c < cp)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }
        pair = 0;
        opening = false;
        return false;
    }

    /// <summary>The code point at <paramref name="i"/>, and how many UTF-16 units it takes. A lone surrogate is itself.</summary>
    public static int CodePointAt(ReadOnlySpan<char> s, int i, out int length)
    {
        char c = s[i];
        if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
        {
            length = 2;
            return char.ConvertToUtf32(c, s[i + 1]);
        }
        length = 1;
        return c;
    }
}
