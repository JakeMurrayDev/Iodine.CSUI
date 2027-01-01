using System.Globalization;

using Iodine.Headless.CSUI;

namespace Iodine.CSUI.Purser.Model;

/// <summary>The ranges of days offered by name, and how a day is written.</summary>
static class DateRange
{
    const string Written = "d MMM yyyy";

    public static DayRange MonthOf(DateOnly day)
    {
        var first = new DateOnly(day.Year, day.Month, 1);
        return new(first, first.AddMonths(1).AddDays(-1));
    }

    public static IReadOnlyList<(string Name, DayRange? Range)> Presets(DateOnly today) =>
    [
        ("All dates", null),
        ("This month", MonthOf(today)),
        ("Last month", MonthOf(MonthOf(today).First.AddDays(-1))),
        ("Last 90 days", new DayRange(today.AddDays(-89), today)),
        ("This year", new DayRange(new DateOnly(today.Year, 1, 1), new DateOnly(today.Year, 12, 31))),
    ];

    public static string Day(DateOnly day) => day.ToString(Written, CultureInfo.InvariantCulture);

    /// <summary>Writes a day, and makes no string.</summary>
    public static TextBuilder Day(this TextBuilder text, DateOnly day)
    {
        Span<char> room = stackalloc char[16];
        return day.TryFormat(room, out int length, Written, CultureInfo.InvariantCulture) ? text.Append(room[..length]) : text;
    }
}
