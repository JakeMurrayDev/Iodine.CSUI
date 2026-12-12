using static Iodine.CSUI.Typography.GraphemeBreakClass;

namespace Iodine.CSUI.Typography;

/// <summary>
/// Extended grapheme clusters (UAX #29, Unicode 17): what a reader sees as one character, such as a letter
/// with its accents, a Hangul syllable, an emoji sequence, a flag, or an Indic conjunct. Conformance is
/// checked against the full GraphemeBreakTest.txt.
/// </summary>
internal static class Graphemes
{
    /// <summary>The end of the cluster that starts at <paramref name="start"/> (a cluster boundary).</summary>
    public static int Next(ReadOnlySpan<char> text, int start)
    {
        if (start >= text.Length)
        {
            return text.Length;
        }

        int cp = UnicodeData.CodePointAt(text, start, out int len);
        uint props = UnicodeData.Props(cp);
        var prev = UnicodeData.GraphemeBreak(props);
        int regional = prev == RI ? 1 : 0;
        int emoji = UnicodeData.IsPictographic(props) ? 1 : 0;
        int conjunct = UnicodeData.IndicConjunct(props) == IndicConjunctBreak.Consonant ? 1 : 0;
        int i = start + len;
        while (i < text.Length)
        {
            cp = UnicodeData.CodePointAt(text, i, out len);
            props = UnicodeData.Props(cp);
            var cur = UnicodeData.GraphemeBreak(props);
            var incb = UnicodeData.IndicConjunct(props);
            if (IsBreak(prev, cur, props, incb, regional, emoji, conjunct))
            {
                break;
            }

            regional = cur == RI ? regional + 1 : 0;
            emoji = UnicodeData.IsPictographic(props) ? 1
                : emoji == 1 && cur == Extend ? 1
                : emoji == 1 && cur == ZWJ ? 2
                : 0;
            conjunct = incb switch
            {
                IndicConjunctBreak.Consonant => 1,
                IndicConjunctBreak.Linker => conjunct > 0 ? 2 : 0,
                IndicConjunctBreak.Extend => conjunct,
                _ => 0,
            };
            prev = cur;
            i += len;
        }
        return i;
    }

    /// <summary>The cluster boundary at or before <paramref name="index"/>.</summary>
    public static int Floor(ReadOnlySpan<char> text, int index)
    {
        if (index >= text.Length)
        {
            return text.Length;
        }

        if (index <= 0)
        {
            return 0;
        }
        int at = index;
        while (at > 0 && !(text[at] < 0x80 && text[at] != '\n'
                           && UnicodeData.GraphemeBreak(UnicodeData.Props(text[at - 1])) != Prepend))
        {
            at--;
        }

        while (true)
        {
            int next = Next(text, at);
            if (next > index)
            {
                return at;
            }

            at = next;
        }
    }

    /// <summary>The cluster boundary before <paramref name="index"/>: one step left.</summary>
    public static int Previous(ReadOnlySpan<char> text, int index)
    {
        if (index <= 0)
        {
            return 0;
        }

        if (index > text.Length)
        {
            index = text.Length;
        }

        return Floor(text, index - 1);
    }

    static bool IsBreak(GraphemeBreakClass prev, GraphemeBreakClass cur, uint props, IndicConjunctBreak incb,
        int regional, int emoji, int conjunct)
    {
        if (prev == CR && cur == LF)
        {
            return false;
        }

        if (prev is Control or CR or LF)
        {
            return true;
        }

        if (cur is Control or CR or LF)
        {
            return true;
        }

        if (prev == L && cur is L or V or LV or LVT)
        {
            return false;
        }

        if (prev is LV or V && cur is V or T)
        {
            return false;
        }

        if (prev is LVT or T && cur == T)
        {
            return false;
        }

        if (cur is Extend or ZWJ or SpacingMark)
        {
            return false;
        }

        if (prev == Prepend)
        {
            return false;
        }

        if (conjunct == 2 && incb == IndicConjunctBreak.Consonant)
        {
            return false;
        }

        if (prev == ZWJ && emoji == 2 && UnicodeData.IsPictographic(props))
        {
            return false;
        }

        if (prev == RI && cur == RI && (regional & 1) == 1)
        {
            return false;
        }

        return true;
    }
}
