using System.Globalization;

using Iodine.CSUI.Purser.Model;
using Iodine.CSUI.Skins.Windows;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

using Calendar = Iodine.Headless.CSUI.Calendar;

namespace Iodine.CSUI.Purser.Views;

/// <summary>Buttons that open a calendar: one for a day, one for a range of days.</summary>
static class DateFields
{
    static readonly DateTimeFormatInfo s_format = new()
    {
        FirstDayOfWeek = DayOfWeek.Monday, YearMonthPattern = "MMMM yyyy", LongDatePattern = "dddd d MMMM yyyy", ShortDatePattern = "d MMM yyyy",
    };

    /// <summary>A button that says a day and opens a month to pick another from.</summary>
    public static Node Day(Signal<DateOnly> value, DateOnly today) =>
        Win.CalendarDatePicker(new Calendar(value) { Today = () => today, Format = s_format }, header: "Date");

    /// <summary>A button that says a range and opens ranges by name, and a month to pick the first and the last day from.</summary>
    public static Node Range(Filter filter) => Win.CalendarDatePicker(new Calendar(filter.Dates) { Today = () => filter.Today, Format = s_format },
        placeholder: "All dates", header: "Dates",
        beside: popover => Div().FlexCol().Gap(2).Role(Role.Group).Label("Ranges").Children([.. filter.Presets.Select(p =>
            popover.Close(Win.Button(p.Name, WinButtonStyle.Subtle).OnClick(_ => filter.Dates.Value = p.Range)))]));
}
