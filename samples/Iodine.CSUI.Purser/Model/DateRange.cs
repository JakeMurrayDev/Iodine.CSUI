using System.Globalization;

namespace Iodine.CSUI.Purser.Model;

/// <summary>The days from one to another, both included. An end left out is open.</summary>
readonly record struct DateRange(DateOnly? From, DateOnly? To)
{
    public static DateRange All => default;

    public bool IsAll => From is null && To is null;

    public bool Contains(DateOnly day) => (From is not { } from || day >= from) && (To is not { } to || day <= to);

    /// <summary>The range between two days, whichever comes first.</summary>
    public static DateRange Between(DateOnly a, DateOnly b) => a <= b ? new(a, b) : new(b, a);

    public static DateRange MonthOf(DateOnly day)
    {
        var first = new DateOnly(day.Year, day.Month, 1);
        return new(first, first.AddMonths(1).AddDays(-1));
    }

    /// <summary>The ranges offered by name.</summary>
    public static IReadOnlyList<(string Name, DateRange Range)> Presets(DateOnly today) =>
    [
        ("All dates", All),
        ("This month", MonthOf(today)),
        ("Last month", MonthOf(MonthOf(today).From!.Value.AddDays(-1))),
        ("Last 90 days", new(today.AddDays(-89), today)),
        ("This year", new(new DateOnly(today.Year, 1, 1), new DateOnly(today.Year, 12, 31))),
    ];

    public string Says() => (From, To) switch
    {
        (null, null) => "All dates",
        ({ } from, null) => $"From {Day(from)}",
        (null, { } to) => $"Until {Day(to)}",
        ({ } from, { } to) when from == to => Day(from),
        ({ } from, { } to) => $"{Day(from)} – {Day(to)}",
    };

    public static string Day(DateOnly day) => day.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
}
