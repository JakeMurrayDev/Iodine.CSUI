using System.Globalization;

namespace Iodine.CSUI.Purser.Model;

/// <summary>Writes and reads amounts of money.</summary>
/// <remarks>
/// Money is <see cref="decimal"/> all through the app. The framework's number fields hold a <see cref="double"/>, so amounts
/// are typed into text fields and read here.
/// </remarks>
static class Money
{
    public const decimal Most = 1_000_000m;

    const NumberStyles Accepted = NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands | NumberStyles.AllowLeadingSign
        | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;

    /// <summary>An amount with its sign: <c>+$1,250.00</c> or <c>−$42.10</c>.</summary>
    public static string Signed(decimal amount) => (amount > 0 ? "+" : amount < 0 ? "−" : "") + Plain(Math.Abs(amount));

    /// <summary>An amount with a sign only when it is below zero.</summary>
    public static string Plain(decimal amount) => (amount < 0 ? "−$" : "$") + Math.Abs(amount).ToString("N2", CultureInfo.InvariantCulture);

    /// <summary>An amount to the whole, for a label with little room.</summary>
    public static string Whole(decimal amount) => (amount < 0 ? "−$" : "$") + Math.Abs(amount).ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>An amount as an editor starts with it.</summary>
    public static string Typed(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>What is wrong with a typed amount, or null when it can be read.</summary>
    public static string? Problem(string text)
    {
        if (text.Trim().Length == 0)
        {
            return "Enter an amount";
        }

        if (!Read(text, out var amount))
        {
            return "Enter a number, such as 42.50";
        }

        return amount == 0 ? "The amount can’t be zero"
            : decimal.Round(amount, 2) != amount ? "Use two decimal places at most"
            : Math.Abs(amount) >= Most ? "The amount must be under $1,000,000"
            : null;
    }

    /// <summary>Reads an amount with or without a currency sign, and with either kind of minus.</summary>
    public static bool Read(string text, out decimal amount) =>
        decimal.TryParse(text.Replace("$", "", StringComparison.Ordinal).Replace('−', '-'), Accepted, CultureInfo.InvariantCulture, out amount);
}
