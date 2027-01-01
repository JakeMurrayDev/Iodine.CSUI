using System.Globalization;
using System.Runtime.CompilerServices;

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
/// <code>
/// static readonly NumberFormat s_dollars = new() { Style = NumberStyle.Currency, Currency = "$", MaximumFractionDigits = 2 };
///
/// var price = new DecimalField(1250m) { Min = 0, Step = 0.01m, Format = s_dollars };
/// </code>
/// shows $1,250.00, and reads 1250, 1,250.00 and $1,250 alike.
/// </summary>
/// <remarks>
/// <para>Make one and keep it: it resolves the culture's number rules the first time it is used.</para>
/// <para>In an app that runs in invariant globalization mode, as one built with <c>InvariantGlobalization</c> does, every
/// culture has the same rules, and its currency symbol is ¤. Give <see cref="Currency"/> there, and <see cref="Symbols"/>
/// for separators other than 1,234.5.</para>
/// </remarks>
public sealed class NumberFormat : IEquatable<NumberFormat>
{
    /// <summary>Represents a plain number in the current culture, with up to three decimals.</summary>
    public static readonly NumberFormat Decimal = new();

    NumberFormatInfo? _info;
    string _group = "";

    /// <summary>Initializes a new instance of the <see cref="NumberFormat"/> class.</summary>
    public NumberFormat()
    {
    }

    /// <summary>Gets or initializes what kind of number the format shows.</summary>
    /// <value>The style. The default is <see cref="NumberStyle.Decimal"/>.</value>
    public NumberStyle Style { get; init; }

    /// <summary>Gets or initializes the currency symbol to show for <see cref="NumberStyle.Currency"/>.</summary>
    /// <value>The symbol, or <see langword="null"/> for the culture's own.</value>
    /// <remarks>
    /// It is shown as it is written, and is not looked up: <c>"$"</c> shows $5.00, and the code <c>"USD"</c> shows USD5.00.
    /// Where it goes and how a negative amount looks are the culture's, or <see cref="Symbols"/>'.
    /// </remarks>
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
    /// <remarks>Separators typed or pasted are read either way.</remarks>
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
        _group = Style switch
        {
            NumberStyle.Currency => info.CurrencyGroupSeparator,
            NumberStyle.Percent => info.PercentGroupSeparator,
            _ => info.NumberGroupSeparator,
        };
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

    /// <summary>How many decimals of the value make none of the number shown: a percentage shows a fraction a hundredfold.</summary>
    int Shift => Style == NumberStyle.Percent ? 2 : 0;

    /// <summary>The decimal separator of the numbers shown.</summary>
    internal string Point => Style switch
    {
        NumberStyle.Currency => Info.CurrencyDecimalSeparator,
        NumberStyle.Percent => Info.PercentDecimalSeparator,
        _ => Info.NumberDecimalSeparator,
    };

    /// <summary>The currency's symbol, without the marks for the reading direction some cultures end theirs with; empty but for money.</summary>
    internal ReadOnlySpan<char> Symbol => Style == NumberStyle.Currency ? Info.CurrencySymbol.AsSpan().Trim("\u200e\u200f") : default;

    /// <summary>Whether a character parts the thousands of the numbers shown. Any space does where the culture's separator is one.</summary>
    internal bool Groups(char c)
    {
        _ = Info;
        return _group is [var g] && (c == g || char.GetUnicodeCategory(g) == UnicodeCategory.SpaceSeparator && char.GetUnicodeCategory(c) == UnicodeCategory.SpaceSeparator);
    }

    /// <summary>Whether a negative number is shown in parentheses, which then read as a minus.</summary>
    bool Parentheses => Style switch
    {
        NumberStyle.Currency => Info.CurrencyNegativePattern is 0 or 4 or 14 or 15,
        NumberStyle.Percent => false,
        _ => Info.NumberNegativePattern == 0,
    };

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
        if (double.IsFinite(value) && Math.Abs(value) < 7.9e26)
        {
            return TryFormat(AsWritten(value), destination, out written);
        }

        Span<char> format = stackalloc char[3];
        return value.TryFormat(destination, out written, Digits(format, MaxFraction), Info);
    }

    /// <summary>Writes a decimal number, exactly, as this format shows it into a span of characters.</summary>
    /// <param name="value">The number.</param>
    /// <param name="destination">The span to write into.</param>
    /// <param name="written">The number of characters written.</param>
    /// <returns><see langword="true"/> if the text fit; otherwise, <see langword="false"/>.</returns>
    /// <remarks>Nothing is allocated, and the number never passes through a <see cref="double"/>.</remarks>
    [OverloadResolutionPriority(-1)]
    public bool TryFormat(decimal value, Span<char> destination, out int written)
    {
        int max = MaxFraction, digits = MinFraction;
        decimal rounded = Round(value);
        while (digits < max && Math.Round(rounded, digits + Shift) != rounded)
        {
            digits++;
        }

        Span<char> format = stackalloc char[3];
        return rounded.TryFormat(destination, out written, Digits(format, digits), Info);
    }

    /// <summary>
    /// The decimal number a <see cref="double"/> is written as: 1.005 for 1.005. A cast gives the same on .NET 10, which rounds
    /// to 15 digits. From .NET 11 it gives the binary number exactly, 1.00499999999999989…, which rounds the other way.
    /// </summary>
    internal static decimal AsWritten(double value)
    {
        Span<char> text = stackalloc char[32];
        value.TryFormat(text, out int length, "G15", CultureInfo.InvariantCulture);
        return decimal.Parse(text[..length], NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    /// <summary>The number shown for a value: the value to the most decimals shown.</summary>
    internal decimal Round(decimal value) => Math.Round(value, MaxFraction + Shift, MidpointRounding.AwayFromZero);

    ReadOnlySpan<char> Digits(Span<char> format, int digits)
    {
        format[0] = Style switch { NumberStyle.Percent => 'P', NumberStyle.Currency => 'C', _ => 'N' };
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
    /// sign shifts the number in decimal, not binary, so 12% is 0.12 exactly. Where the format shows a negative number in
    /// parentheses, it reads them too. Nothing is allocated.
    /// </remarks>
    public bool TryParse(ReadOnlySpan<char> text, out double value)
    {
        value = 0;
        Span<char> buffer = stackalloc char[MaxTyped];
        if (!TryScan(text, buffer, out var number, out bool negative, out int divisor))
        {
            return false;
        }

        if (decimal.TryParse(number, Plain, CultureInfo.InvariantCulture, out var exact))
        {
            value = (double)(negative ? -(exact / divisor) : exact / divisor);
            return true;
        }

        if (!double.TryParse(number, Plain, CultureInfo.InvariantCulture, out var big) || !double.IsFinite(big))
        {
            return false;
        }

        value = negative ? -(big / divisor) : big / divisor;
        return true;
    }

    /// <summary>Reads a decimal number typed in this format, exactly.</summary>
    /// <param name="text">The text typed.</param>
    /// <param name="value">The number read, or 0 if none was.</param>
    /// <returns>
    /// <see langword="true"/> if the text reads as a number a <see cref="decimal"/> can hold; otherwise, <see langword="false"/>.
    /// </returns>
    /// <remarks>
    /// It reads what <see cref="TryParse(ReadOnlySpan{char}, out double)"/> does, and the number never passes through a
    /// <see cref="double"/>. Declare the variable it sets as <see cref="decimal"/>: with <c>out var</c> the number is a
    /// <see cref="double"/>.
    /// </remarks>
    [OverloadResolutionPriority(-1)]
    public bool TryParse(ReadOnlySpan<char> text, out decimal value)
    {
        value = 0;
        Span<char> buffer = stackalloc char[MaxTyped];
        if (!TryScan(text, buffer, out var number, out bool negative, out int divisor)
            || !decimal.TryParse(number, Plain, CultureInfo.InvariantCulture, out var exact))
        {
            return false;
        }

        value = negative ? -(exact / divisor) : exact / divisor;
        return true;
    }

    /// <summary>The longest text read as a number.</summary>
    internal const int MaxTyped = 128;

    const NumberStyles Plain = NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;

    /// <summary>
    /// Writes the digits of a typed number with a point and an exponent, as the invariant culture has them, to
    /// <paramref name="buffer"/>, and says what its signs make of them.
    /// </summary>
    bool TryScan(ReadOnlySpan<char> text, Span<char> buffer, out ReadOnlySpan<char> number, out bool negative, out int divisor)
    {
        number = default;
        negative = false;
        divisor = 1;
        text = text.Trim();
        if (text.IsEmpty || text.Length > MaxTyped)
        {
            return false;
        }

        var info = Info;
        int n = 0, signs = 0;
        if (text is ['(', .., ')'] && Parentheses)
        {
            (negative, signs) = (true, 1);
            text = text[1..^1].Trim();
        }

        string point = Point, group = _group;
        string plain = info.NumberDecimalSeparator == group ? point : info.NumberDecimalSeparator;
        var currency = Symbol;
        bool spaceGroup = group.Length == 1 && char.GetUnicodeCategory(group[0]) == UnicodeCategory.SpaceSeparator;
        bool quoteGroup = group is "'" or "’";
        bool percent = Style == NumberStyle.Percent, permille = false, digits = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (currency.Length > 0 && text[i..].StartsWith(currency, StringComparison.Ordinal)) { i += currency.Length - 1; continue; }
            if (DigitOf(c) is var digit and >= 0) { buffer[n++] = (char)('0' + digit); digits = true; continue; }
            var category = char.GetUnicodeCategory(c);
            if (category == UnicodeCategory.Format)
            {
                continue;
            }

            if (point.Length == 1 && c == point[0] || plain.Length == 1 && c == plain[0] || c is '．' or '٫') { buffer[n++] = '.'; continue; }
            if (group.Length == 1 && c == group[0] || c is '，' or '٬' || quoteGroup && c is '\'' or '’'
                || category == UnicodeCategory.SpaceSeparator && (spaceGroup || !BetweenDigits(text, i)))
            {
                continue;
            }

            if (c == '.') { buffer[n++] = '.'; continue; }
            bool exponentSign = n > 0 && buffer[n - 1] == 'e';
            if (Minuses.Contains(c) || Pluses.Contains(c))
            {
                bool minus = Minuses.Contains(c);
                if (exponentSign) { buffer[n++] = minus ? '-' : '+'; continue; }
                if (++signs > 1 || (n > 0 && !EndsHere(text, i + 1, currency)))
                {
                    return false;
                }

                negative = minus;
                continue;
            }
            if (Percents.Contains(c)) { percent = true; continue; }
            if (Permilles.Contains(c)) { permille = true; continue; }
            if (c is 'e' or 'E' && digits) { buffer[n++] = 'e'; continue; }
            return false;
        }

        if (!digits)
        {
            return false;
        }

        int last = buffer[..n].LastIndexOf('.');
        if (last > 0)
        {
            int kept = 0;
            for (int i = 0; i < n; i++)
            {
                if (buffer[i] != '.' || i == last)
                {
                    buffer[kept++] = buffer[i];
                }
            }

            n = kept;
        }

        number = buffer[..n];
        divisor = permille ? 1000 : percent ? 100 : 1;
        return true;
    }

    /// <summary>Whether the spaces at <paramref name="i"/> part two digits, and not a number from its symbol or sign.</summary>
    static bool BetweenDigits(ReadOnlySpan<char> text, int i)
    {
        var before = text[..i].TrimEnd();
        var after = text[i..].TrimStart();
        return !before.IsEmpty && !after.IsEmpty && DigitOf(before[^1]) >= 0 && DigitOf(after[0]) >= 0;
    }

    static bool EndsHere(ReadOnlySpan<char> text, int i, ReadOnlySpan<char> currency)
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
        chars.Append(Point).Append(info.NumberDecimalSeparator).Append(_group);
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

        if (_group is [var g] && char.GetUnicodeCategory(g) == UnicodeCategory.SpaceSeparator)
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
            if (Parentheses)
            {
                chars.Append("()");
            }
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
