namespace Iodine.CSUI.Purser.Model;

/// <summary>How far the bank has got with a transaction.</summary>
enum Clearing
{
    Pending,
    Cleared,
    Reconciled,
}

/// <summary>One part of a transaction that was for several things at once.</summary>
sealed record SplitLine(string Category, decimal Amount, string Memo);

/// <summary>Money in or out of an account. What was spent is below zero.</summary>
sealed record Transaction(int Id, DateOnly Date, string Payee, string Category, string Account, decimal Amount, string Memo)
{
    public IReadOnlyList<string> Tags { get; init; } = [];

    public IReadOnlyList<SplitLine> Splits { get; init; } = [];

    public string Notes { get; init; } = "";

    public Clearing Clearing { get; init; } = Clearing.Cleared;

    /// <summary>The bank's own number for it.</summary>
    public string Reference { get; init; } = "";

    public bool IsSplit => Splits.Count > 0;

    /// <summary>Whether it, or a part of it once it is split, has no category yet.</summary>
    public bool IsUncategorised
    {
        get
        {
            for (int i = 0; i < Splits.Count; i++)
            {
                if (Splits[i].Category == Categories.None)
                {
                    return true;
                }
            }

            return !IsSplit && Category == Categories.None;
        }
    }
}

/// <summary>What a part of a fund or a company is worth, and what was paid for it.</summary>
sealed record Holding(string Symbol, string Name, string Kind, decimal Quantity, decimal Paid, decimal Price)
{
    public decimal Value => Quantity * Price;

    public decimal Cost => Quantity * Paid;

    public decimal Gain => Value - Cost;
}

/// <summary>A rule that gives a category to the transactions whose payee holds some words.</summary>
sealed class Rule(int id, string words, string category, bool enabled = true)
{
    public int Id { get; } = id;

    public string Words { get; } = words;

    public string Category { get; } = category;

    /// <summary>Whether the rule is used. It is a signal of its own, as the switch beside it binds to one.</summary>
    public Signal<bool> Enabled { get; } = new(enabled);
}

/// <summary>The categories there are, in the order lists show them.</summary>
static class Categories
{
    public const string None = "Uncategorised";

    public const int LongestMemo = 80;

    public static IReadOnlyList<string> All { get; } =
    [
        "Groceries", "Rent", "Utilities", "Transport", "Eating out", "Health", "Travel", "Subscriptions", "Shopping", "Salary", "Interest", None,
    ];

    public static IReadOnlyList<string> Tags { get; } = ["holiday", "recurring", "reimburse", "shared", "tax", "work"];

    public static IReadOnlyList<string> Accounts { get; } = ["Everyday", "Savings", "Credit card"];

    /// <summary>The category of that name, however it is written. Null when there is none.</summary>
    public static string? Named(string text)
    {
        foreach (string category in All)
        {
            if (text.AsSpan().Trim().Equals(category, StringComparison.OrdinalIgnoreCase))
            {
                return category;
            }
        }

        return null;
    }
}
