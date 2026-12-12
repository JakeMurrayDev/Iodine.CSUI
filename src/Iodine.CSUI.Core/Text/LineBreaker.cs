using static Iodine.CSUI.Typography.LineBreakClass;

namespace Iodine.CSUI.Typography;

/// <summary>Whether a line may, or must, break before a character.</summary>
public enum LineBreakKind : byte { None, Allowed, Mandatory }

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
        public int Start;            // UTF-16 index of the unit's first character
        public int CodePoint;        // the base character
        public uint Props;           // the base character's packed properties (cleared for a lone mark, LB10)
        public LineBreakClass Class; // resolved class (LB1, LB10)
        public bool EndsWithZwj;     // the last character is U+200D (LB8a)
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
            // Letters (AL), digits (NU), spaces (SP) and . , : ; (IS): nothing breaks between letters, digits and
            // infix punctuation (LB23, LB25, LB28, LB29), nothing before a space (LB7) or before infix punctuation
            // (LB15d) unless it starts a number after a space, as in " .5" (LB15c), and a break is allowed after
            // spaces (LB18).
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
        var units = t_units;
        if (units == null || units.Length < text.Length)
        {
            t_units = units = new Unit[Math.Max(text.Length, 64)];
        }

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

        var units = t_units;
        if (units == null || units.Length < text.Length)
        {
            t_units = units = new Unit[Math.Max(text.Length, 64)];
        }

        int n = BuildUnits(text, units);
        for (int u = 1; u < n; u++)
        {
            breaks[units[u].Start] = Rule(units, n, u);
        }
    }

    static int BuildUnits(ReadOnlySpan<char> text, Unit[] units)
    {
        int n = 0;
        for (int i = 0; i < text.Length;)
        {
            int cp = UnicodeData.CodePointAt(text, i, out int len);
            uint props = UnicodeData.Props(cp);
            var cls = Resolve(UnicodeData.LineBreak(props), props);
            // LB9: a combining mark or joiner joins the unit before it, unless that unit is a break or space.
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
                // LB10: a mark with nothing to join is a letter (U+0041's properties).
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
        var C = hasNext ? units[u + 1].Class : XX;   // the unit after b, if any

        // LB4, LB5: hard breaks.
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
        // LB6, LB7.
        if (B is BK or CR or LF or NL or SP or ZW)
        {
            return LineBreakKind.None;
        }
        // LB8: ZW SP* ÷
        int s = SkipSpacesBack(units, u - 1);
        if (s >= 0 && units[s].Class == ZW)
        {
            return LineBreakKind.Allowed;
        }
        // LB8a: ZWJ ×
        if (a.EndsWithZwj)
        {
            return LineBreakKind.None;
        }
        // LB11: × WJ, WJ ×
        if (A == WJ || B == WJ)
        {
            return LineBreakKind.None;
        }
        // LB12: GL ×
        if (A == GL)
        {
            return LineBreakKind.None;
        }
        // LB12a: [^SP BA HY HH] × GL
        if (B == GL && A is not (SP or BA or HY or HH))
        {
            return LineBreakKind.None;
        }
        // LB13: × CL, × CP, × EX, × SY
        if (B is CL or CP or EX or SY)
        {
            return LineBreakKind.None;
        }
        // LB14: OP SP* ×
        if (s >= 0 && units[s].Class == OP)
        {
            return LineBreakKind.None;
        }
        // LB15a: (sot | BK | CR | LF | NL | OP | QU | GL | SP | ZW) [\p{Pi}&QU] SP* ×
        if (s >= 0 && units[s].Class == QU && UnicodeData.IsInitialQuote(units[s].Props)
            && (s == 0 || units[s - 1].Class is BK or CR or LF or NL or OP or QU or GL or SP or ZW))
        {
            return LineBreakKind.None;
        }
        // LB15b: × [\p{Pf}&QU] ( SP | GL | WJ | CL | QU | CP | EX | IS | SY | BK | CR | LF | NL | ZW | eot)
        if (B == QU && UnicodeData.IsFinalQuote(b.Props)
            && (!hasNext || C is SP or GL or WJ or CL or QU or CP or EX or IS or SY or BK or CR or LF or NL or ZW))
        {
            return LineBreakKind.None;
        }
        // LB15c: SP ÷ IS NU
        if (A == SP && B == IS && C == NU)
        {
            return LineBreakKind.Allowed;
        }
        // LB15d: × IS
        if (B == IS)
        {
            return LineBreakKind.None;
        }
        // LB16: (CL | CP) SP* × NS
        if (B == NS && s >= 0 && units[s].Class is CL or CP)
        {
            return LineBreakKind.None;
        }
        // LB17: B2 SP* × B2
        if (B == B2 && s >= 0 && units[s].Class == B2)
        {
            return LineBreakKind.None;
        }
        // LB18: SP ÷
        if (A == SP)
        {
            return LineBreakKind.Allowed;
        }
        // LB19: × [QU - \p{Pi}], [QU - \p{Pf}] ×
        if (B == QU && !UnicodeData.IsInitialQuote(b.Props))
        {
            return LineBreakKind.None;
        }

        if (A == QU && !UnicodeData.IsFinalQuote(a.Props))
        {
            return LineBreakKind.None;
        }
        // LB19a: quotation marks next to anything but East Asian text.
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
        // LB20: ÷ CB, CB ÷
        if (A == CB || B == CB)
        {
            return LineBreakKind.Allowed;
        }
        // LB20a: (sot | BK | CR | LF | NL | SP | ZW | CB | GL) (HY | HH) × (AL | HL)
        if (A is HY or HH && B is AL or HL && (u < 2 || units[u - 2].Class is BK or CR or LF or NL or SP or ZW or CB or GL))
        {
            return LineBreakKind.None;
        }
        // LB21: × BA, × HH, × HY, × NS, BB ×
        if (B is BA or HH or HY or NS || A == BB)
        {
            return LineBreakKind.None;
        }
        // LB21a: HL (HY | HH) × [^HL]
        if (A is HY or HH && B != HL && u >= 2 && units[u - 2].Class == HL)
        {
            return LineBreakKind.None;
        }
        // LB21b: SY × HL
        if (A == SY && B == HL)
        {
            return LineBreakKind.None;
        }
        // LB22: × IN
        if (B == IN)
        {
            return LineBreakKind.None;
        }
        // LB23: (AL | HL) × NU, NU × (AL | HL)
        if (A is AL or HL && B == NU || A == NU && B is AL or HL)
        {
            return LineBreakKind.None;
        }
        // LB23a: PR × (ID | EB | EM), (ID | EB | EM) × PO
        if (A == PR && B is ID or EB or EM || A is ID or EB or EM && B == PO)
        {
            return LineBreakKind.None;
        }
        // LB24: (PR | PO) × (AL | HL), (AL | HL) × (PR | PO)
        if (A is PR or PO && B is AL or HL || A is AL or HL && B is PR or PO)
        {
            return LineBreakKind.None;
        }
        // LB25: numbers.
        if (Numeric(units, n, u, A, B, C))
        {
            return LineBreakKind.None;
        }
        // LB26: Korean syllable blocks.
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
        // LB27: (JL | JV | JT | H2 | H3) × PO, PR × (JL | JV | JT | H2 | H3)
        if (A is JL or JV or JT or H2 or H3 && B == PO)
        {
            return LineBreakKind.None;
        }

        if (A == PR && B is JL or JV or JT or H2 or H3)
        {
            return LineBreakKind.None;
        }
        // LB28: (AL | HL) × (AL | HL)
        if (A is AL or HL && B is AL or HL)
        {
            return LineBreakKind.None;
        }
        // LB28a: Brahmic orthographic syllables.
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
        // LB29: IS × (AL | HL)
        if (A == IS && B is AL or HL)
        {
            return LineBreakKind.None;
        }
        // LB30: (AL | HL | NU) × [OP-$EastAsian], [CP-$EastAsian] × (AL | HL | NU)
        if (A is AL or HL or NU && B == OP && !UnicodeData.IsEastAsian(b.Props))
        {
            return LineBreakKind.None;
        }

        if (A == CP && !UnicodeData.IsEastAsian(a.Props) && B is AL or HL or NU)
        {
            return LineBreakKind.None;
        }
        // LB30a: regional indicators pair up.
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
        // LB30b: EB × EM, [\p{Extended_Pictographic}&\p{Cn}] × EM
        if (B == EM && (A == EB || UnicodeData.IsPictographicUnassigned(a.Props)))
        {
            return LineBreakKind.None;
        }
        // LB31: break everywhere else.
        return LineBreakKind.Allowed;
    }

    /// <summary>LB25's rules: numbers keep their prefixes, suffixes, signs and separators.</summary>
    static bool Numeric(Unit[] units, int n, int u, LineBreakClass A, LineBreakClass B, LineBreakClass C)
    {
        if (B is PO or PR)
        {
            // NU (SY | IS)* (CL | CP)? × (PO | PR)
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
            // (PO | PR) × OP NU, (PO | PR) × OP IS NU, (PO | PR) × NU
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
            // HY × NU, IS × NU, NU (SY | IS)* × NU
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
