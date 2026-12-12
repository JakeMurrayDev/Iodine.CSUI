using System.Globalization;

namespace Iodine.Headless.CSUI;

/// <summary>Specifies what kind of number a <see cref="NumberFormat"/> shows.</summary>
public enum NumberStyle : byte
{
    /// <summary>Specifies a plain number: 1,234.5.</summary>
    Decimal,

    /// <summary>Specifies a fraction shown as a percentage: 0.25 shows as 25%, and 25 typed is 0.25.</summary>
    Percent,

    /// <summary>Specifies an amount of money, with the culture's currency symbol or <see cref="NumberFormat.Currency"/>.</summary>
    Currency,
}

/// <summary>
/// Describes how a number field shows its value and reads what is typed, in a culture's digits, separators and symbols.
/// <code>new NumberFormat { Style = NumberStyle.Currency, Currency = "€", Culture = CultureInfo.GetCultureInfo("de-DE") }</code>
/// </summary>
/// <remarks>Make one and keep it: it resolves the culture's number rules the first time it is used.</remarks>
public sealed class NumberFormat : IEquatable<NumberFormat>
{
    /// <summary>Represents a plain number in the current culture, with up to three decimals.</summary>
    public static readonly NumberFormat Decimal = new();

    NumberFormatInfo? _info;

    /// <summary>Initializes a new instance of the <see cref="NumberFormat"/> class.</summary>
    public NumberFormat()
    {
    }

    /// <summary>Gets or initializes what kind of number the format shows.</summary>
    /// <value>The style. The default is <see cref="NumberStyle.Decimal"/>.</value>
    public NumberStyle Style { get; init; }

    /// <summary>Gets or initializes the currency symbol to show for <see cref="NumberStyle.Currency"/>.</summary>
    /// <value>The symbol, or <see langword="null"/> for the culture's own.</value>
    public string? Currency { get; init; }

    /// <summary>Gets or initializes the fewest decimals shown, padded with zeros.</summary>
    /// <value>
    /// The number of decimals, or <see langword="null"/> for none in a number or percentage and the currency's own for money.
    /// </value>
    /// <remarks>Setting it (or <see cref="MaximumFractionDigits"/>) also rounds what is typed, when the field is left.</remarks>
    public int? MinimumFractionDigits { get; init; }

    /// <summary>Gets or initializes the most decimals shown, rounding half away from zero.</summary>
    /// <value>
    /// The number of decimals, or <see langword="null"/> for three in a number, none in a percentage and the currency's
    /// own for money.
    /// </value>
    /// <remarks>Setting it (or <see cref="MinimumFractionDigits"/>) also rounds what is typed, when the field is left.</remarks>
    public int? MaximumFractionDigits { get; init; }

    /// <summary>Gets or initializes a value indicating whether thousands are grouped (1,234 rather than 1234).</summary>
    /// <value><see langword="true"/> if thousands are grouped; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
    public bool Grouping { get; init; } = true;

    /// <summary>Gets or initializes the culture whose digits, separators and symbols the format uses.</summary>
    /// <value>The culture, or <see langword="null"/> for the current culture when the format is first used.</value>
    public CultureInfo? Culture { get; init; }

    /// <summary>Gets or initializes the separators and symbols to use in place of <see cref="Culture"/>'s.</summary>
    /// <value>The symbols, or <see langword="null"/> to use the culture's.</value>
    /// <remarks>
    /// Give them for an app that runs in invariant globalization mode, where no culture's are at hand, or that wants its own.
    /// </remarks>
    public NumberFormatInfo? Symbols { get; init; }

    /// <summary>Gets a value indicating whether the format rounds what is typed: either fraction-digit limit is set.</summary>
    /// <value>
    /// <see langword="true"/> if <see cref="MinimumFractionDigits"/> or <see cref="MaximumFractionDigits"/> is set;
    /// otherwise, <see langword="false"/>.
    /// </value>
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

    /// <summary>Writes a number as this format shows it into a span of characters.</summary>
    /// <param name="value">The number.</param>
    /// <param name="destination">The span to write into.</param>
    /// <param name="written">The number of characters written.</param>
    /// <returns><see langword="true"/> if the text fit; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// Nothing is allocated. Rounding works in decimal arithmetic wherever the value allows, so 0.07 shows as 7% and
    /// 1.005 rounds as written.
    /// </remarks>
    public bool TryFormat(double value, Span<char> destination, out int written)
    {
        var info = Info;
        Span<char> format = stackalloc char[3];
        format[0] = Style switch { NumberStyle.Percent => 'P', NumberStyle.Currency => 'C', _ => 'N' };
        int max = MaxFraction;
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

    const string Minuses = "-−－‒–—﹣";
    const string Pluses = "+＋﹢";
    const string Percents = "%٪％﹪";
    const string Permilles = "‰؉";

    /// <summary>Reads a number typed in this format.</summary>
    /// <param name="text">The text typed.</param>
    /// <param name="value">The number read, or 0 if none was.</param>
    /// <returns>
    /// <see langword="true"/> if the text reads as a number; otherwise, <see langword="false"/>, as for an empty or
    /// sign-only text.
    /// </returns>
    /// <remarks>
    /// The text may hold digits of any common script (Arabic-Indic, Persian, full-width, Han), the culture's separators
    /// and symbols, one sign before or after, and a percent or per-mille sign that divides it. Group separators are
    /// dropped, and of several decimal points only the last counts: 1.234.567.89 is 1234567.89. A percent or per-mille
    /// sign shifts the number in decimal, not binary, so 12% is 0.12 exactly. Nothing is allocated.
    /// </remarks>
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
                continue;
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

    /// <inheritdoc />
    public bool Equals(NumberFormat? other) =>
        other is not null && Style == other.Style && Currency == other.Currency && MinimumFractionDigits == other.MinimumFractionDigits
        && MaximumFractionDigits == other.MaximumFractionDigits && Grouping == other.Grouping && Equals(Culture, other.Culture)
        && Equals(Symbols, other.Symbols);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as NumberFormat);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Style, Currency, MinimumFractionDigits, MaximumFractionDigits, Grouping, Culture);
}
