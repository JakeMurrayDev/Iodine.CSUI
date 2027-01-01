using System.Globalization;

using Iodine.CSUI;
using Iodine.CSUI.Skins.Windows;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

using Calendar = Iodine.Headless.CSUI.Calendar;

namespace Iodine.CSUI.Playground;

static partial class WindowsPage
{
    // The playground is built without cultures, so it says how dates are written.
    static readonly DateTimeFormatInfo s_dates = new()
    {
        FirstDayOfWeek = DayOfWeek.Monday, CalendarWeekRule = CalendarWeekRule.FirstFourDayWeek,
        YearMonthPattern = "MMMM yyyy", LongDatePattern = "dddd d MMMM yyyy", ShortDatePattern = "d MMM yyyy",
    };

    static Node DatesSection()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var arrival = Signal<DateOnly?>(today.AddDays(3));
        var stay = Signal<DayRange?>(new DayRange(today, today.AddDays(6)));
        var view = Signal<DateOnly?>(null);
        return Kit.Section("Dates",
            "Arrival opens a calendar on its day, and a pick closes it. The arrows move by a day and a week, Page Up and Page Down " +
            "turn the month, Home and End go to the ends of the week. Stay takes two picks, in either order, or a range by " +
            "name; Shift and a press move its end. The month's name goes out to the months, and from there to the years. In " +
            "the calendar below, Sundays can't be picked, nor can days that have passed.",
            Both(() => Div().FlexCol().Gap(18).Children(
                Row(
                    Div().W(180).Child(Win.CalendarDatePicker(new Calendar(arrival) { Format = s_dates }, header: "Arrival")),
                    Div().W(260).Child(Win.CalendarDatePicker(new Calendar(stay) { Format = s_dates }, "Any dates", "Stay", beside: popover => Named(popover, stay, today)))),
                Div().FlexRow().Child(Win.CalendarView(new Calendar(view)
                {
                    Format = s_dates,
                    Min = () => today,
                    Unavailable = static day => day.DayOfWeek == DayOfWeek.Sunday ? "Closed on Sundays" : null,
                }, weekNumbers: true)))));
    }

    static Node Named(Popover popover, Signal<DayRange?> stay, DateOnly today)
    {
        Node Range(string name, DayRange? range) =>
            popover.Close(Win.Button(name, WinButtonStyle.Subtle)).JustifyStart().OnClick(_ => stay.Value = range);
        return Div().FlexCol().Gap(2).Children(
            Range("Any dates", null),
            Range("This week", new DayRange(today, today.AddDays(6))),
            Range("Two weeks", new DayRange(today, today.AddDays(13))),
            Range("Thirty days", new DayRange(today, today.AddDays(29))));
    }
}
