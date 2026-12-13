using static Iodine.CSUI.Typography.LineBreakClass;

namespace Iodine.CSUI.Typography;

/// <summary>Specifies whether a line may, or must, break before a character.</summary>
public enum LineBreakKind : byte
{
    /// <summary>Specifies that the line may not break before the character.</summary>
    None,

    /// <summary>Specifies that the line may break before the character.</summary>
    Allowed,

    /// <summary>Specifies that the line must break before the character, as it follows a hard line break.</summary>
    Mandatory,
}

/// <summary>
/// The Unicode line breaking algorithm (UAX #14, revision 55, Unicode 17), with its default rules and no
/// tailoring. Conformance is checked against the full LineBreakTest.txt.
/// <para>
/// The text is first grouped into units: a character with any combining marks and joiners after it (LB9),
/// which never break inside. The rules LB4–LB31 then run in order on each boundary between units, looking
/// back and ahead over units as the rules require.
/// </para>
/// </summary>
internal static class LineBreaker
{
    struct Unit
    {
        public int Start;
        public int CodePoint;
        public uint Props;
        public LineBreakClass Class;
        public bool EndsWithZwj;
    }

    [ThreadStatic] static Unit[]? t_units;

    /// <summary>
    /// For each UTF-16 index <c>i</c> of <paramref name="text"/>, the break opportunity before it. Index 0 is
    /// never a break (LB2); the end of text always is (LB3) and is not reported.
    /// </summary>
    public static void Compute(ReadOnlySpan<char> text, Span<LineBreakKind> breaks)
    {
        if (breaks.Length < text.Length)
        {
            throw new ArgumentException("Iodine: One entry per UTF-16 unit is needed.", nameof(breaks));
        }

        breaks[..text.Length].Clear();
        if (text.IsEmpty)
        {
            return;
        }

        if (IsPlain(text))
        {
            for (int i = 1; i < text.Length; i++)
            {
                if (text[i - 1] != ' ')
                {
                    continue;
                }

                char c = text[i];
                if (c is not (' ' or '.' or ',' or ':' or ';') || (c != ' ' && i + 1 < text.Length && char.IsAsciiDigit(text[i + 1])))
                {
                    breaks[i] = LineBreakKind.Allowed;
                }
            }
            return;
        }
        var units = Units(text.Length);
        int n = BuildUnits(text, units);
        for (int u = 1; u < n; u++)
        {
            breaks[units[u].Start] = Rule(units, n, u);
        }
    }

    /// <summary>Only ASCII letters, digits, spaces and infix punctuation: most interface text.</summary>
    static bool IsPlain(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is ' ' or '.' or ',' or ':' or ';'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The rules without the plain-text shortcut, for checking the shortcut against them.</summary>
    internal static void ComputeByRules(ReadOnlySpan<char> text, Span<LineBreakKind> breaks)
    {
        breaks[..text.Length].Clear();
        if (text.IsEmpty)
        {
            return;
        }

        var units = Units(text.Length);
        int n = BuildUnits(text, units);
        for (int u = 1; u < n; u++)
        {
            breaks[units[u].Start] = Rule(units, n, u);
        }
    }

    /// <summary>
    /// The thread's scratch units, at least <paramref name="length"/> long. It grows to twice its size or more, so text
    /// that gets longer a little at a time (a label appended to) reallocates a logarithmic number of times, not each time.
    /// </summary>
    static Unit[] Units(int length)
    {
        var units = t_units;
        if (units == null || units.Length < length)
        {
            t_units = units = new Unit[Math.Max(Math.Max(length, 64), (units?.Length ?? 0) * 2)];
        }

        return units;
    }

    static int BuildUnits(ReadOnlySpan<char> text, Unit[] units)
    {
        int n = 0;
        for (int i = 0; i < text.Length;)
        {
            int cp = UnicodeData.CodePointAt(text, i, out int len);
            uint props = UnicodeData.Props(cp);
            var cls = Resolve(UnicodeData.LineBreak(props), props);
            if ((cls is CM or ZWJ) && n > 0 && units[n - 1].Class is not (BK or CR or LF or NL or SP or ZW))
            {
                units[n - 1].EndsWithZwj = cls == ZWJ;
                i += len;
                continue;
            }
            ref var unit = ref units[n++];
            unit.Start = i;
            unit.CodePoint = cp;
            unit.EndsWithZwj = cls == ZWJ;
            if (cls is CM or ZWJ)
            {
                unit.Class = AL;
                unit.Props = 0;
            }
            else
            {
                unit.Class = cls;
                unit.Props = props;
            }
            i += len;
        }
        return n;
    }

    /// <summary>LB1's default resolution of the classes whose behaviour depends on context.</summary>
    static LineBreakClass Resolve(LineBreakClass c, uint props) => c switch
    {
        AI or SG or XX => AL,
        SA => UnicodeData.IsMark(props) ? CM : AL,
        CJ => NS,
        _ => c,
    };

    /// <summary>The first unit at or before <paramref name="u"/> that is not a space, or -1.</summary>
    static int SkipSpacesBack(Unit[] units, int u)
    {
        while (u >= 0 && units[u].Class == SP)
        {
            u--;
        }

        return u;
    }

    static bool IsAksara(in Unit u) => u.Class is AK or AS || u.CodePoint == 0x25CC;

    /// <summary>The rule for the boundary before unit <paramref name="u"/>.</summary>
    static LineBreakKind Rule(Unit[] units, int n, int u)
    {
        ref readonly var a = ref units[u - 1];
        ref readonly var b = ref units[u];
        var A = a.Class;
        var B = b.Class;
        bool hasNext = u + 1 < n;
        var C = hasNext ? units[u + 1].Class : XX;

        if (A == BK)
        {
            return LineBreakKind.Mandatory;
        }

        if (A == CR && B == LF)
        {
            return LineBreakKind.None;
        }

        if (A is CR or LF or NL)
        {
            return LineBreakKind.Mandatory;
        }
        if (B is BK or CR or LF or NL or SP or ZW)
        {
            return LineBreakKind.None;
        }
        int s = SkipSpacesBack(units, u - 1);
        if (s >= 0 && units[s].Class == ZW)
        {
            return LineBreakKind.Allowed;
        }
        if (a.EndsWithZwj)
        {
            return LineBreakKind.None;
        }
        if (A == WJ || B == WJ)
        {
            return LineBreakKind.None;
        }
        if (A == GL)
        {
            return LineBreakKind.None;
        }
        if (B == GL && A is not (SP or BA or HY or HH))
        {
            return LineBreakKind.None;
        }
        if (B is CL or CP or EX or SY)
        {
            return LineBreakKind.None;
        }
        if (s >= 0 && units[s].Class == OP)
        {
            return LineBreakKind.None;
        }
        if (s >= 0 && units[s].Class == QU && UnicodeData.IsInitialQuote(units[s].Props)
            && (s == 0 || units[s - 1].Class is BK or CR or LF or NL or OP or QU or GL or SP or ZW))
        {
            return LineBreakKind.None;
        }
        if (B == QU && UnicodeData.IsFinalQuote(b.Props)
            && (!hasNext || C is SP or GL or WJ or CL or QU or CP or EX or IS or SY or BK or CR or LF or NL or ZW))
        {
            return LineBreakKind.None;
        }
        if (A == SP && B == IS && C == NU)
        {
            return LineBreakKind.Allowed;
        }
        if (B == IS)
        {
            return LineBreakKind.None;
        }
        if (B == NS && s >= 0 && units[s].Class is CL or CP)
        {
            return LineBreakKind.None;
        }
        if (B == B2 && s >= 0 && units[s].Class == B2)
        {
            return LineBreakKind.None;
        }
        if (A == SP)
        {
            return LineBreakKind.Allowed;
        }
        if (B == QU && !UnicodeData.IsInitialQuote(b.Props))
        {
            return LineBreakKind.None;
        }

        if (A == QU && !UnicodeData.IsFinalQuote(a.Props))
        {
            return LineBreakKind.None;
        }
        if (B == QU)
        {
            if (!UnicodeData.IsEastAsian(a.Props))
            {
                return LineBreakKind.None;
            }

            if (!hasNext || !UnicodeData.IsEastAsian(units[u + 1].Props))
            {
                return LineBreakKind.None;
            }
        }
        if (A == QU)
        {
            if (!UnicodeData.IsEastAsian(b.Props))
            {
                return LineBreakKind.None;
            }

            if (u < 2 || !UnicodeData.IsEastAsian(units[u - 2].Props))
            {
                return LineBreakKind.None;
            }
        }
        if (A == CB || B == CB)
        {
            return LineBreakKind.Allowed;
        }
        if (A is HY or HH && B is AL or HL && (u < 2 || units[u - 2].Class is BK or CR or LF or NL or SP or ZW or CB or GL))
        {
            return LineBreakKind.None;
        }
        if (B is BA or HH or HY or NS || A == BB)
        {
            return LineBreakKind.None;
        }
        if (A is HY or HH && B != HL && u >= 2 && units[u - 2].Class == HL)
        {
            return LineBreakKind.None;
        }
        if (A == SY && B == HL)
        {
            return LineBreakKind.None;
        }
        if (B == IN)
        {
            return LineBreakKind.None;
        }
        if (A is AL or HL && B == NU || A == NU && B is AL or HL)
        {
            return LineBreakKind.None;
        }
        if (A == PR && B is ID or EB or EM || A is ID or EB or EM && B == PO)
        {
            return LineBreakKind.None;
        }
        if (A is PR or PO && B is AL or HL || A is AL or HL && B is PR or PO)
        {
            return LineBreakKind.None;
        }
        if (Numeric(units, n, u, A, B, C))
        {
            return LineBreakKind.None;
        }
        if (A == JL && B is JL or JV or H2 or H3)
        {
            return LineBreakKind.None;
        }

        if (A is JV or H2 && B is JV or JT)
        {
            return LineBreakKind.None;
        }

        if (A is JT or H3 && B == JT)
        {
            return LineBreakKind.None;
        }
        if (A is JL or JV or JT or H2 or H3 && B == PO)
        {
            return LineBreakKind.None;
        }

        if (A == PR && B is JL or JV or JT or H2 or H3)
        {
            return LineBreakKind.None;
        }
        if (A is AL or HL && B is AL or HL)
        {
            return LineBreakKind.None;
        }
        if (A == AP && IsAksara(b))
        {
            return LineBreakKind.None;
        }

        if (IsAksara(a) && B is VF or VI)
        {
            return LineBreakKind.None;
        }

        if (A == VI && (b.Class == AK || b.CodePoint == 0x25CC) && u >= 2 && IsAksara(units[u - 2]))
        {
            return LineBreakKind.None;
        }

        if (IsAksara(a) && IsAksara(b) && C == VF)
        {
            return LineBreakKind.None;
        }
        if (A == IS && B is AL or HL)
        {
            return LineBreakKind.None;
        }
        if (A is AL or HL or NU && B == OP && !UnicodeData.IsEastAsian(b.Props))
        {
            return LineBreakKind.None;
        }

        if (A == CP && !UnicodeData.IsEastAsian(a.Props) && B is AL or HL or NU)
        {
            return LineBreakKind.None;
        }
        if (A == RI && B == RI)
        {
            int count = 0;
            for (int k = u - 1; k >= 0 && units[k].Class == RI; k--)
            {
                count++;
            }

            if ((count & 1) == 1)
            {
                return LineBreakKind.None;
            }
        }
        if (B == EM && (A == EB || UnicodeData.IsPictographicUnassigned(a.Props)))
        {
            return LineBreakKind.None;
        }
        return LineBreakKind.Allowed;
    }

    /// <summary>LB25's rules: numbers keep their prefixes, suffixes, signs and separators.</summary>
    static bool Numeric(Unit[] units, int n, int u, LineBreakClass A, LineBreakClass B, LineBreakClass C)
    {
        if (B is PO or PR)
        {
            int k = u - 1;
            if (A is CL or CP)
            {
                k--;
            }

            while (k >= 0 && units[k].Class is SY or IS)
            {
                k--;
            }

            if (k >= 0 && units[k].Class == NU)
            {
                return true;
            }
        }
        if (A is PO or PR)
        {
            if (B == NU)
            {
                return true;
            }

            if (B == OP)
            {
                if (C == NU)
                {
                    return true;
                }

                if (C == IS && u + 2 < n && units[u + 2].Class == NU)
                {
                    return true;
                }
            }
        }
        if (B == NU)
        {
            if (A is HY or IS)
            {
                return true;
            }

            int k = u - 1;
            while (k >= 0 && units[k].Class is SY or IS)
            {
                k--;
            }

            if (k >= 0 && units[k].Class == NU)
            {
                return true;
            }
        }
        return false;
    }
}
