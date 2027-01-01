using System.Globalization;

using Iodine.Headless.CSUI;

namespace Iodine.CSUI.Purser.Model;

/// <summary>Writes amounts of money, and says what is wrong with one.</summary>
static class Money
{
    public const decimal Most = 1_000_000m;

    /// <summary>More characters than the largest decimal takes with its separators, its cents and both signs.</summary>
    const int Longest = 48;

    /// <summary>How an amount is typed: with cents or without, the dollar sign and the separators as the person likes.</summary>
    static readonly NumberFormat s_dollars = new() { Style = NumberStyle.Currency, Currency = "$", MaximumFractionDigits = 2, Culture = CultureInfo.InvariantCulture };

    /// <summary>A field for an amount, exact from what is typed to what is kept.</summary>
    public static DecimalField Field(Signal<decimal?> amount, decimal? least = null, decimal step = 1) => new(amount) { Min = least, Step = step, LargeStep = step * 10, Format = s_dollars };

    /// <summary>An amount with its sign: <c>+$1,250.00</c> or <c>−$42.10</c>.</summary>
    public static string Signed(decimal amount) => Written(amount, "N2", plus: true);

    /// <summary>An amount with a sign only when it is below zero.</summary>
    public static string Plain(decimal amount) => Written(amount, "N2", plus: false);

    /// <summary>An amount to the whole, for a label with little room.</summary>
    public static string Whole(decimal amount) => Written(amount, "N0", plus: false);

    /// <summary>Writes an amount with its sign, and makes no string.</summary>
    public static TextBuilder Signed(this TextBuilder text, decimal amount)
    {
        Span<char> room = stackalloc char[Longest];
        return text.Append(room[..Write(room, amount, "N2", plus: true)]);
    }

    /// <summary>Writes an amount with a sign only when it is below zero, and makes no string.</summary>
    public static TextBuilder Plain(this TextBuilder text, decimal amount)
    {
        Span<char> room = stackalloc char[Longest];
        return text.Append(room[..Write(room, amount, "N2", plus: false)]);
    }

    static string Written(decimal amount, string format, bool plus)
    {
        Span<char> room = stackalloc char[Longest];
        return new string(room[..Write(room, amount, format, plus)]);
    }

    static int Write(Span<char> room, decimal amount, string format, bool plus)
    {
        int at = 0;
        if (amount < 0 || (plus && amount > 0))
        {
            room[at++] = amount < 0 ? '−' : '+';
        }

        room[at++] = '$';
        _ = Math.Abs(amount).TryFormat(room[at..], out int digits, format, CultureInfo.InvariantCulture);
        return at + digits;
    }

    /// <summary>An amount as another program reads it.</summary>
    public static string Typed(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>What is wrong with a typed amount, or null when it can be kept.</summary>
    public static string? Problem(DecimalField amount) =>
        amount.IsUnreadable ? "Enter a number, such as 42.50"
        : amount.Value is not { } value ? "Enter an amount"
        : value == 0 ? "The amount can’t be zero"
        : Math.Abs(value) >= Most ? "The amount must be under $1,000,000"
        : null;
}
