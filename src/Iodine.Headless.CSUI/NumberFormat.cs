using System.Globalization;

namespace Iodine.Headless.CSUI;

/// <summary>What kind of number a <see cref="NumberFormat"/> shows.</summary>
public enum NumberStyle : byte
{
    /// <summary>A plain number: 1,234.5.</summary>
    Decimal,
    /// <summary>A fraction shown as a percentage: 0.25 shows as 25%, and 25 typed is 0.25.</summary>
    Percent,
    /// <summary>An amount of money, with the culture's currency symbol or <see cref="NumberFormat.Currency"/>.</summary>
    Currency,
}

/// <summary>
/// How a number field shows its value and reads what is typed, in a culture's digits, separators and symbols. Made once
/// and kept: it resolves the culture's number rules the first time it is used.
/// <code>new NumberFormat { Style = NumberStyle.Currency, Currency = "€", Culture = CultureInfo.GetCultureInfo("de-DE") }</code>
/// </summary>
public sealed class NumberFormat : IEquatable<NumberFormat>
{
    /// <summary>A plain number in the current culture, with up to three decimals.</summary>
    public static readonly NumberFormat Decimal = new();

    NumberFormatInfo? _info;

    /// <summary>What kind of number it is.</summary>
    public NumberStyle Style { get; init; }

    /// <summary>The currency symbol to show for <see cref="NumberStyle.Currency"/>; null for the culture's own.</summary>
    public string? Currency { get; init; }

    /// <summary>
    /// The fewest decimals shown, padded with zeros. Null: none for a number or percentage, the currency's own for money.
    /// Setting it (or <see cref="MaximumFractionDigits"/>) also rounds what is typed, when the field is left.
    /// </summary>
    public int? MinimumFractionDigits { get; init; }

    /// <summary>The most decimals shown, rounding half away from zero. Null: three for a number, none for a percentage, the currency's own for money.</summary>
    public int? MaximumFractionDigits { get; init; }

    /// <summary>Whether thousands are grouped (1,234 rather than 1234). On unless turned off.</summary>
    public bool Grouping { get; init; } = true;

    /// <summary>The culture whose digits, separators and symbols it uses; null for the current culture when first used.</summary>
    public CultureInfo? Culture { get; init; }

    /// <summary>
    /// The separators and symbols to use in place of <see cref="Culture"/>'s: for an app that runs in invariant
    /// globalization mode, where no culture's are at hand, or that wants its own.
    /// </summary>
    public NumberFormatInfo? Symbols { get; init; }

    /// <summary>Whether it rounds what is typed: either fraction-digit limit is set.</summary>
    public bool Rounds => MinimumFractionDigits is not null || MaximumFractionDigits is not null;

    internal NumberFormatInfo Info => _info ??= Resolve();

    NumberFormatInfo Resolve()
    {
        var info = Symbols ?? (Culture ?? CultureInfo.CurrentCulture).NumberFormat;
        if (Currency is null && Grouping)
        {
            return Symbols is null ? info : NumberFormatInfo.ReadOnly(info);
        }

        info = (NumberFormatInfo)info.Clone();
        if (Currency is not null)
        {
            info.CurrencySymbol = Currency;
        }

        if (!Grouping)
        {
            info.NumberGroupSeparator = info.CurrencyGroupSeparator = info.PercentGroupSeparator = "";
        }

        return info;
    }

    int MinFraction => Math.Clamp(MinimumFractionDigits ?? (Style == NumberStyle.Currency ? Info.CurrencyDecimalDigits : 0), 0, 20);

    int MaxFraction => Math.Clamp(Math.Max(MinFraction,
        MaximumFractionDigits ?? Style switch { NumberStyle.Currency => Info.CurrencyDecimalDigits, NumberStyle.Percent => 0, _ => 3 }), 0, 20);

    /// <summary>
    /// Write <paramref name="value"/> as this format shows it into <paramref name="destination"/>; false if it does not fit.
    /// Nothing is allocated.
    /// </summary>
    public bool TryFormat(double value, Span<char> destination, out int written)
    {
        var info = Info;
        Span<char> format = stackalloc char[3];
        format[0] = Style switch { NumberStyle.Percent => 'P', NumberStyle.Currency => 'C', _ => 'N' };
        int max = MaxFraction;
        // Exact decimal arithmetic where it reaches, so 0.07 shows as 7% and 1.005 rounds as written.
        if (double.IsFinite(value) && Math.Abs(value) < 7.9e26)
        {
            decimal d = (decimal)value;
            if (Style == NumberStyle.Percent)
            {
                d *= 100;
            }

            decimal rounded = Math.Round(d, max, MidpointRounding.AwayFromZero);
            int digits = MinFraction;
            while (digits < max && Math.Round(rounded, digits) != rounded)
            {
                digits++;
            }

            if (Style == NumberStyle.Percent)
            {
                rounded /= 100;
            }

            return rounded.TryFormat(destination, out written, Digits(format, digits), info);
        }
        return value.TryFormat(destination, out written, Digits(format, max), info);
    }

    static ReadOnlySpan<char> Digits(Span<char> format, int digits)
    {
        if (digits < 10)
        {
            format[1] = (char)('0' + digits);
            return format[..2];
        }
        format[1] = (char)('0' + digits / 10);
        format[2] = (char)('0' + digits % 10);
        return format;
    }

    // ---------------------------------------------------------------- reading

    const string Minuses = "-−－‒–—﹣";
    const string Pluses = "+＋﹢";
    const string Percents = "%٪％﹪";
    const string Permilles = "‰؉";

    /// <summary>
    /// Read a number typed in this format: digits of any common script (Arabic-Indic, Persian, full-width, Han), the
    /// culture's separators and symbols, one sign before or after, and a percent or per-mille sign that divides it.
    /// Group separators are dropped, and of several decimal points only the last counts. False for anything else, and
    /// for an empty or sign-only text. Nothing is allocated.
    /// </summary>
    public bool TryParse(ReadOnlySpan<char> text, out double value)
    {
        value = 0;
        text = text.Trim();
        if (text.IsEmpty || text.Length > 128)
        {
            return false;
        }

        var info = Info;
        string group = info.NumberGroupSeparator, point = info.NumberDecimalSeparator;
        string currency = Style == NumberStyle.Currency ? info.CurrencySymbol : "";
        bool spaceGroup = group.Length == 1 && char.GetUnicodeCategory(group[0]) == UnicodeCategory.SpaceSeparator;
        bool quoteGroup = group is "'" or "’";
        Span<char> buf = stackalloc char[text.Length];
        int n = 0, signs = 0;
        bool negative = false, percent = Style == NumberStyle.Percent, permille = false, digits = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (currency.Length > 0 && text[i..].StartsWith(currency, StringComparison.Ordinal)) { i += currency.Length - 1; continue; }
            if (DigitOf(c) is var digit and >= 0) { buf[n++] = (char)('0' + digit); digits = true; continue; }
            if (char.GetUnicodeCategory(c) == UnicodeCategory.Format)
            {
                continue;   // bidirectional marks
            }

            if (point.Length == 1 && c == point[0] || c is '．' or '٫') { buf[n++] = '.'; continue; }
            if (group.Length == 1 && c == group[0] || c is '，' or '٬'
                || spaceGroup && char.GetUnicodeCategory(c) == UnicodeCategory.SpaceSeparator
                || quoteGroup && c is '\'' or '’')
            {
                continue;
            }

            if (c == '.') { buf[n++] = '.'; continue; }
            bool exponentSign = n > 0 && buf[n - 1] == 'e';
            if (Minuses.Contains(c) || Pluses.Contains(c))
            {
                bool minus = Minuses.Contains(c);
                if (exponentSign) { buf[n++] = minus ? '-' : '+'; continue; }
                // One sign, at the start or the end.
                if (++signs > 1 || (n > 0 && !EndsHere(text, i + 1, currency)))
                {
                    return false;
                }

                negative = minus;
                continue;
            }
            if (Percents.Contains(c)) { percent = true; continue; }
            if (Permilles.Contains(c)) { permille = true; continue; }
            if (c is 'e' or 'E' && digits) { buf[n++] = 'e'; continue; }
            return false;
        }
        if (!digits)
        {
            return false;
        }
        // Only the last decimal point counts: 1.234.567.89 is 1234567.89.
        int last = buf[..n].LastIndexOf('.');
        if (last > 0)
        {
            int kept = 0;
            for (int i = 0; i < n; i++)
            {
                if (buf[i] != '.' || i == last)
                {
                    buf[kept++] = buf[i];
                }
            }

            n = kept;
        }
        var number = buf[..n];
        const NumberStyles styles = NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;
        if (decimal.TryParse(number, styles, CultureInfo.InvariantCulture, out var exact))
        {
            // The shift is decimal, not binary: 12% is 0.12 exactly.
            if (permille)
            {
                exact /= 1000;
            }
            else if (percent)
            {
                exact /= 100;
            }

            value = (double)(negative ? -exact : exact);
            return true;
        }
        if (!double.TryParse(number, styles, CultureInfo.InvariantCulture, out var big) || !double.IsFinite(big))
        {
            return false;
        }

        if (permille)
        {
            big /= 1000;
        }
        else if (percent)
        {
            big /= 100;
        }

        value = negative ? -big : big;
        return true;
    }

    // Whether only symbols that may follow a trailing sign (percent, currency, spaces, marks) are left from i on.
    static bool EndsHere(ReadOnlySpan<char> text, int i, string currency)
    {
        for (; i < text.Length; i++)
        {
            char c = text[i];
            if (Percents.Contains(c) || Permilles.Contains(c) || char.IsWhiteSpace(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format)
            {
                continue;
            }

            if (currency.Length > 0 && text[i..].StartsWith(currency, StringComparison.Ordinal)) { i += currency.Length - 1; continue; }
            return false;
        }
        return true;
    }

    /// <summary>The digit <paramref name="c"/> stands for in any script .NET knows (and Han numerals), or -1.</summary>
    internal static int DigitOf(char c)
    {
        if ((uint)(c - '0') <= 9)
        {
            return c - '0';
        }

        if (c < 0x660)
        {
            return -1;
        }

        if (char.IsDigit(c))
        {
            return (int)char.GetNumericValue(c);
        }

        return c switch
        {
            '〇' or '零' => 0,
            '一' => 1,
            '二' => 2,
            '三' => 3,
            '四' => 4,
            '五' => 5,
            '六' => 6,
            '七' => 7,
            '八' => 8,
            '九' => 9,
            _ => -1,
        };
    }

    /// <summary>
    /// The characters besides digits that typing may add: separators of every common script, the culture's own and
    /// the symbols its formatted numbers show, percent signs for a percentage, and minus signs when negatives are allowed.
    /// </summary>
    internal string TypableSymbols(bool negatives)
    {
        var info = Info;
        var chars = new System.Text.StringBuilder(".,．，٫٬+＋﹢");
        chars.Append(info.NumberDecimalSeparator).Append(info.NumberGroupSeparator);
        Span<char> sample = stackalloc char[64];
        if (TryFormat(11111.1, sample, out int n))
        {
            foreach (char c in sample[..n])
            {
                if (DigitOf(c) < 0)
                {
                    chars.Append(c);
                }
            }
        }

        if (info.NumberGroupSeparator is [var g] && char.GetUnicodeCategory(g) == UnicodeCategory.SpaceSeparator)
        {
            chars.Append(' ');
        }

        if (Style == NumberStyle.Percent)
        {
            chars.Append(Percents);
        }

        if (negatives)
        {
            chars.Append(Minuses);
        }

        return chars.ToString();
    }

    public bool Equals(NumberFormat? other) =>
        other is not null && Style == other.Style && Currency == other.Currency && MinimumFractionDigits == other.MinimumFractionDigits
        && MaximumFractionDigits == other.MaximumFractionDigits && Grouping == other.Grouping && Equals(Culture, other.Culture)
        && Equals(Symbols, other.Symbols);
    public override bool Equals(object? obj) => Equals(obj as NumberFormat);
    public override int GetHashCode() => HashCode.Combine(Style, Currency, MinimumFractionDigits, MaximumFractionDigits, Grouping, Culture);
}
