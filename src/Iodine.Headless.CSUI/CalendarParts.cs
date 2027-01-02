using System.Globalization;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>Specifies what a <see cref="Calendar"/> shows at once.</summary>
public enum CalendarZoom : byte
{
    /// <summary>Specifies the days of a month.</summary>
    Month,

    /// <summary>Specifies the months of a year.</summary>
    Year,

    /// <summary>Specifies the years of a decade.</summary>
    Decade,
}

/// <summary>Represents the words a <see cref="Calendar"/> says to assistive technology beside the names of days and months.</summary>
/// <remarks>The names come from <see cref="Calendar.Format"/>. These are in English until an app gives others.</remarks>
public sealed record CalendarWords
{
    /// <summary>Initializes a new instance of the <see cref="CalendarWords"/> record.</summary>
    public CalendarWords() { }

    /// <summary>Gets or initializes what is said of the day that is today.</summary>
    /// <value>The words. The default is "today".</value>
    public string Today { get; init; } = "today";

    /// <summary>Gets or initializes what is said of the first day of a range.</summary>
    /// <value>The words. The default is "first day".</value>
    public string FirstDay { get; init; } = "first day";

    /// <summary>Gets or initializes what is said of the last day of a range.</summary>
    /// <value>The words. The default is "last day".</value>
    public string LastDay { get; init; } = "last day";

    /// <summary>Gets or initializes what is said of a day between the first and the last of a range.</summary>
    /// <value>The words. The default is "in range".</value>
    public string InRange { get; init; } = "in range";

    /// <summary>Gets or initializes the name of the button that goes back a month.</summary>
    /// <value>The name. The default is "Previous month".</value>
    public string PreviousMonth { get; init; } = "Previous month";

    /// <summary>Gets or initializes the name of the button that goes on a month.</summary>
    /// <value>The name. The default is "Next month".</value>
    public string NextMonth { get; init; } = "Next month";

    /// <summary>Gets or initializes the name of the button that goes back a year, while the months show.</summary>
    /// <value>The name. The default is "Previous year".</value>
    public string PreviousYear { get; init; } = "Previous year";

    /// <summary>Gets or initializes the name of the button that goes on a year, while the months show.</summary>
    /// <value>The name. The default is "Next year".</value>
    public string NextYear { get; init; } = "Next year";

    /// <summary>Gets or initializes the name of the button that goes back ten years, while the years show.</summary>
    /// <value>The name. The default is "Previous ten years".</value>
    public string PreviousDecade { get; init; } = "Previous ten years";

    /// <summary>Gets or initializes the name of the button that goes on ten years, while the years show.</summary>
    /// <value>The name. The default is "Next ten years".</value>
    public string NextDecade { get; init; } = "Next ten years";

    /// <summary>Gets or initializes the name of the box a <see cref="DatePicker"/> opens.</summary>
    /// <value>The name. The default is "Calendar".</value>
    public string Calendar { get; init; } = "Calendar";
}

/// <summary>What a place of a calendar's page is now.</summary>
[Flags]
enum CalendarMarks : ushort
{
    None = 0,
    Outside = 1,
    Now = 2,
    Unavailable = 4,
    Missing = 8,
    Chosen = 16,
    First = 32,
    Last = 64,
    Preview = 128,
    Beyond = 256,
}

/// <summary>
/// One of the 42 places of a <see cref="Calendar"/>, which shows one day after another as the month turns. Its properties are read
/// as signals.
/// </summary>
public sealed class CalendarDay
{
    readonly Signal<CalendarMarks> _marks = Signal(CalendarMarks.Missing | CalendarMarks.Outside | CalendarMarks.Unavailable);
    Signal<string>? _reason;

    internal CalendarDay(Calendar calendar, int place) => (Calendar, Place) = (calendar, place);

    internal Calendar Calendar { get; }

    internal Node Node { get; set; }

    /// <summary>What the month, the bounds and the clock make of the day, before what is picked.</summary>
    internal CalendarMarks Arranged { get; set; }

    internal CalendarMarks Marks { get => _marks.Value; set => _marks.Value = value; }

    internal Signal<string> Reason => _reason ??= Signal("");

    /// <summary>Gets the day's place among the 42, which stays as the month turns.</summary>
    /// <value>The place, from 0: a week in every seven, each from the first day of the week.</value>
    public int Place { get; }

    /// <summary>Gets the day.</summary>
    /// <value>The date the place shows now. A place that <see cref="IsMissing"/> gives the nearest day there is.</value>
    public DateOnly Date => DateOnly.FromDayNumber(Math.Clamp(Calendar.FirstShown + Place, 0, DateOnly.MaxValue.DayNumber));

    /// <summary>Gets a value indicating whether the day is today.</summary>
    /// <value><see langword="true"/> for today; otherwise, <see langword="false"/>.</value>
    public bool IsToday => Has(CalendarMarks.Now);

    /// <summary>Gets a value indicating whether the day belongs to the month before or after the one shown.</summary>
    /// <value><see langword="true"/> for a day of another month; otherwise, <see langword="false"/>.</value>
    public bool IsOutside => Has(CalendarMarks.Outside);

    /// <summary>Gets a value indicating whether the day is chosen.</summary>
    /// <value><see langword="true"/> for the chosen day, for every day of the chosen range, and for the day a range was started on; otherwise, <see langword="false"/>.</value>
    public bool IsChosen => Has(CalendarMarks.Chosen);

    /// <summary>Gets a value indicating whether the day is the first of the range, chosen or previewed.</summary>
    /// <value><see langword="true"/> for the first day; otherwise, <see langword="false"/>, as always in a calendar that doesn't pick a range.</value>
    public bool IsFirst => Has(CalendarMarks.First);

    /// <summary>Gets a value indicating whether the day is the last of the range, chosen or previewed.</summary>
    /// <value><see langword="true"/> for the last day; otherwise, <see langword="false"/>, as always in a calendar that doesn't pick a range.</value>
    public bool IsLast => Has(CalendarMarks.Last);

    /// <summary>Gets a value indicating whether the day would be in the range if its second end were picked now, at the pointer or the focused day.</summary>
    /// <value><see langword="true"/> while a range is half picked, for the days from its start to there; otherwise, <see langword="false"/>.</value>
    public bool IsPreview => Has(CalendarMarks.Preview);

    /// <summary>Gets a value indicating whether the day can't be picked.</summary>
    /// <value><see langword="true"/> for a day before the least, after the greatest, or that <see cref="Calendar.Unavailable"/> gives a reason for; otherwise, <see langword="false"/>.</value>
    public bool IsUnavailable => Has(CalendarMarks.Unavailable);

    /// <summary>Gets a value indicating whether the day comes before the least day that can be picked or after the greatest.</summary>
    /// <value><see langword="true"/> for a day out of <see cref="Calendar.Min"/> and <see cref="Calendar.Max"/>, which <see cref="IsUnavailable"/> too; otherwise, <see langword="false"/>.</value>
    public bool IsOutOfBounds => Has(CalendarMarks.Beyond);

    /// <summary>Gets a value indicating whether there is no day at the place: before the first day a <see cref="DateOnly"/> holds or after the last.</summary>
    /// <value><see langword="true"/> if there is none; otherwise, <see langword="false"/>.</value>
    public bool IsMissing => Has(CalendarMarks.Missing);

    /// <summary>Writes the number of the day in its month, or nothing where there is no day.</summary>
    /// <param name="text">The text to write to, as <c>Text(day.WriteNumber)</c> gives it.</param>
    public void WriteNumber(TextBuilder text)
    {
        if (!IsMissing)
        {
            text.Append(Date.Day);
        }
    }

    bool Has(CalendarMarks mark) => (_marks.Value & mark) != 0;

    internal void WriteName(TextBuilder text)
    {
        var marks = _marks.Value;
        if ((marks & CalendarMarks.Missing) != 0)
        {
            return;
        }

        var (format, words) = (Calendar.Format, Calendar.Words);
        Calendar.Write(text, Date, format.LongDatePattern, format);
        if ((marks & CalendarMarks.Now) != 0)
        {
            text.Append(", ").Append(words.Today);
        }

        if (Calendar.PicksRange && (marks & CalendarMarks.Chosen) != 0)
        {
            switch (marks & (CalendarMarks.First | CalendarMarks.Last))
            {
                case CalendarMarks.First: text.Append(", ").Append(words.FirstDay); break;
                case CalendarMarks.Last: text.Append(", ").Append(words.LastDay); break;
                case CalendarMarks.None: text.Append(", ").Append(words.InRange); break;
            }
        }
    }
}

/// <summary>One of the six weeks of a <see cref="Calendar"/>. Its properties are read as signals.</summary>
public sealed class CalendarWeek
{
    readonly Calendar _calendar;

    internal CalendarWeek(Calendar calendar, int place) => (_calendar, Place) = (calendar, place);

    /// <summary>Gets the week's place among the six, which stays as the month turns.</summary>
    /// <value>The place, from 0.</value>
    public int Place { get; }

    /// <summary>Gets how many of the week's days are in the range, chosen or previewed, which are next to each other.</summary>
    /// <value>The number of days, or 0 for none, as always in a calendar that doesn't pick a range.</value>
    /// <remarks>With <see cref="RangeStart"/> it lets one node of the week draw a band behind the days.</remarks>
    public int RangeDays => Span().Days;

    /// <summary>Gets which of the week's days is the first in the range, chosen or previewed.</summary>
    /// <value>The day's place in the week, from 0. It is 0 where <see cref="RangeDays"/> is.</value>
    public int RangeStart => Span().Start;

    (int Start, int Days) Span()
    {
        var (first, last) = _calendar.Ends;
        int week = _calendar.FirstShown + Place * 7, start = Math.Max(first, week), end = Math.Min(last, week + 6);
        return start > end ? default : (start - week, end - start + 1);
    }

    /// <summary>Gets the number of the week in its year.</summary>
    /// <value>
    /// The number, from 1, by the <see cref="DateTimeFormatInfo.CalendarWeekRule"/> of <see cref="Calendar.Format"/>. With weeks
    /// from Monday and the first that has four days, it is the week of ISO 8601. A week with days of two years has the number
    /// it has in the year the rule counts it in.
    /// </value>
    public int Number
    {
        get
        {
            var (rule, start) = (_calendar.Format.CalendarWeekRule, _calendar.WeekStart);
            int deciding = rule switch { CalendarWeekRule.FirstDay => 6, CalendarWeekRule.FirstFourDayWeek => 3, _ => 0 };
            int day = Math.Clamp(_calendar.FirstShown + Place * 7 + deciding, 0, DateOnly.MaxValue.DayNumber);
            return _calendar.Format.Calendar.GetWeekOfYear(DateOnly.FromDayNumber(day).ToDateTime(default), rule, start);
        }
    }
}

/// <summary>
/// One of the 16 places of a <see cref="Calendar"/> that shows a year's months or a decade's years. Its properties are read as
/// signals.
/// </summary>
public sealed class CalendarPeriod
{
    readonly Signal<CalendarMarks> _marks = Signal(CalendarMarks.Missing | CalendarMarks.Outside | CalendarMarks.Unavailable);

    internal CalendarPeriod(Calendar calendar, int place) => (Calendar, Place) = (calendar, place);

    internal Calendar Calendar { get; }

    internal Node Node { get; set; }

    internal CalendarMarks Marks { set => _marks.Value = value; }

    /// <summary>Gets the period's place among the 16, which stays as the year or the decade turns.</summary>
    /// <value>The place, from 0, four in a row.</value>
    public int Place { get; }

    /// <summary>Gets the first day of the month or the year.</summary>
    /// <value>The date. A place that <see cref="IsMissing"/> gives the nearest there is.</value>
    public DateOnly Date => Calendar.PeriodAt(Place);

    /// <summary>Gets a value indicating whether today is in the month or the year.</summary>
    /// <value><see langword="true"/> for the one with today; otherwise, <see langword="false"/>.</value>
    public bool IsNow => Has(CalendarMarks.Now);

    /// <summary>Gets a value indicating whether the month belongs to the next year, or the year to another decade.</summary>
    /// <value><see langword="true"/> for one outside what the title names; otherwise, <see langword="false"/>.</value>
    public bool IsOutside => Has(CalendarMarks.Outside);

    /// <summary>Gets a value indicating whether all of its days come before the least or after the greatest.</summary>
    /// <value><see langword="true"/> if it can't be gone to; otherwise, <see langword="false"/>.</value>
    public bool IsUnavailable => Has(CalendarMarks.Unavailable);

    /// <summary>Gets a value indicating whether there is nothing at the place: after the last year a <see cref="DateOnly"/> holds or before the first.</summary>
    /// <value><see langword="true"/> if there is nothing; otherwise, <see langword="false"/>.</value>
    public bool IsMissing => Has(CalendarMarks.Missing);

    /// <summary>Writes the short name of the month or the number of the year, or nothing where there is none.</summary>
    /// <param name="text">The text to write to, as <c>Text(period.WriteName)</c> gives it.</param>
    public void WriteName(TextBuilder text)
    {
        if (IsMissing)
        {
            return;
        }

        if (Calendar.Zoom == CalendarZoom.Year)
        {
            text.Append(Calendar.Format.GetAbbreviatedMonthName(Date.Month));
        }
        else
        {
            text.Append(Date.Year);
        }
    }

    bool Has(CalendarMarks mark) => (_marks.Value & mark) != 0;

    internal void WriteWholeName(TextBuilder text)
    {
        if (IsMissing)
        {
            return;
        }

        if (Calendar.Zoom == CalendarZoom.Year)
        {
            Calendar.Write(text, Date, Calendar.Format.YearMonthPattern, Calendar.Format);
        }
        else
        {
            text.Append(Date.Year);
        }
    }
}
