using System.Globalization;

using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The iPhone skin's date pickers at the edges: the ends of time and of a range, other cultures' calendars, narrow windows, and
/// a wheel that turns or is held while another changes the date.
/// </summary>
public class IosDatesTests
{
    const string CultureVariable = "IODINE_CSUI_CULTURE_CASE";

    static readonly DateTime s_day = new(2026, 12, 10, 9, 30, 0);

    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    static TestWindow Window(Func<Node> build, float width = 402) =>
        new(() => Ios.Root(Div().SizeFull().FlexCol().ItemsStart().P(16).Child(build())), new Size(width, 874));

    static AccessNode Wheel(TestWindow w, string name) => w.Get(Role.SpinButton, name);

    static AccessNode Button(TestWindow w, string starts) => w.QueryAll(Role.Button).Single(b => b.Name!.StartsWith(starts, StringComparison.Ordinal));

    static Point Middle(AccessNode node, float y = 0) => new(node.Bounds.X + node.Bounds.Width / 2, node.Bounds.Y + node.Bounds.Height / 2 + y);

    /// <summary>Drags a wheel up by this much and lets go in motion.</summary>
    static void Flick(TestWindow w, string wheel, float by = 100)
    {
        var node = Wheel(w, wheel);
        w.TouchDown(1, Middle(node));
        for (int i = 1; i <= 8; i++)
        {
            w.Advance(Ms(16)).TouchMove(1, Middle(node, -by * i / 8));
        }

        w.TouchUp(1);
    }

    [Theory]
    [InlineData("Month"), InlineData("Year")]
    public void A_flicked_day_stays_as_the_month_or_year_is_turned_before_it_rests(string other) => TestWindow.Run(() =>
    {
        var when = Signal(s_day);
        using var w = Window(() => Ios.DatePicker(when, style: IosDatePickerStyle.Wheels));
        Flick(w, "Day");
        w.Advance(Ms(100));
        w.Do(Wheel(w, other), AccessAction.Increment).Advance(Ms(3000));
        when.Value.Day.Should().NotBe(10);
        (other == "Month" ? when.Value.Month : when.Value.Year - 2026).Should().Be(1);
    });

    [Fact]
    public void A_day_that_the_month_turned_to_doesnt_have_becomes_its_last_under_a_resting_finger() => TestWindow.Run(() =>
    {
        var when = Signal(new DateTime(2027, 1, 31));
        using var w = Window(() => Ios.DatePicker(when, style: IosDatePickerStyle.Wheels));
        w.TouchDown(1, Middle(Wheel(w, "Day")));
        w.Do(Wheel(w, "Month"), AccessAction.Increment).Advance(Ms(1000));
        w.TouchUp(1).Advance(Ms(1000));
        when.Value.Should().Be(new DateTime(2027, 2, 28));
    });

    public static TheoryData<DateTime> Ends => [DateTime.MinValue, DateTime.MaxValue, new DateTime(1, 1, 31), new DateTime(9999, 12, 1)];

    [Theory]
    [MemberData(nameof(Ends))]
    public void A_calendar_reaches_both_ends_of_time(DateTime end) => TestWindow.Run(() =>
    {
        foreach (var first in Enum.GetValues<DayOfWeek>())
        {
            var when = Signal(end);
            var words = (DateTimeFormatInfo)DateTimeFormatInfo.InvariantInfo.Clone();
            words.FirstDayOfWeek = first;
            using var w = Window(() => Ios.DatePicker(when, style: IosDatePickerStyle.Inline, format: words));
            w.Get(Role.Grid).Node.Focus();
            int down = end.Year == 1 ? -1 : 1;
            foreach (var key in new[] { Key.Left, Key.Right, Key.Up, Key.Down, Key.PageUp, Key.PageDown })
            {
                w.Key(key);
                w.Draw();
            }

            w.Click(Button(w, "Previous month")).Click(Button(w, "Next month")).Draw();
            when.Value = down < 0 ? DateTime.MinValue : DateTime.MaxValue;
            w.Draw();
            w.QueryAll(Role.Button).Count(static b => b.Name!.Contains("day,", StringComparison.Ordinal)).Should().Be(31);
        }
    });

    [Fact]
    public void The_arrows_lead_to_the_range_from_a_date_outside_it() => TestWindow.Run(() =>
    {
        var when = Signal(new DateTime(2026, 9, 5));
        using var w = Window(() => Ios.DatePicker(when, style: IosDatePickerStyle.Inline, min: new DateTime(2026, 12, 3), max: new DateTime(2027, 2, 20)));
        for (int i = 0; i < 8; i++)
        {
            w.Click(Button(w, "Next month")).Draw();
        }

        w.Get(Role.Grid).Name.Should().Be("2027 February", "it stops at the last month of the range");
        when.Value.Should().Be(new DateTime(2026, 9, 5), "turning the page picks nothing");
        when.Value = new DateTime(2027, 5, 5);
        for (int i = 0; i < 8; i++)
        {
            w.Draw().Click(Button(w, "Previous month"));
        }

        w.Draw();
        w.Get(Role.Grid).Name.Should().Be("2026 December");
        w.Get(Role.Grid).Node.Focus();
        w.Key(Key.Left);
        when.Value.Should().Be(new DateTime(2027, 2, 20), "a key goes to the range as well");
    });

    [Fact]
    public void The_right_arrow_reaches_a_last_day_that_ends_as_it_begins() => TestWindow.Run(() =>
    {
        var when = Signal(new DateTime(2026, 12, 24, 9, 30, 0));
        using var w = Window(() => Ios.DatePicker(when, IosDatePickerMode.DateAndTime, IosDatePickerStyle.Inline, min: new DateTime(2026, 12, 23, 18, 0, 0), max: new DateTime(2026, 12, 25)));
        w.Get(Role.Grid).Node.Focus();
        w.Key(Key.Right);
        when.Value.Should().Be(new DateTime(2026, 12, 25));
        w.Key(Key.Right);
        when.Value.Should().Be(new DateTime(2026, 12, 25));
        w.Key(Key.Left);
        w.Key(Key.Left);
        when.Value.Should().Be(new DateTime(2026, 12, 23, 18, 0, 0));
    });

    [Theory]
    [InlineData(DateTimeKind.Utc), InlineData(DateTimeKind.Local)]
    public void Picking_keeps_the_kind_of_date(DateTimeKind kind) => TestWindow.Run(() =>
    {
        var when = Signal(DateTime.SpecifyKind(s_day, kind));
        using (var w = Window(() => Ios.DatePicker(when, IosDatePickerMode.DateAndTime, IosDatePickerStyle.Inline)))
        {
            w.Get(Role.Grid).Node.Focus();
            w.Key(Key.Right);
            when.Value.Should().Be(s_day.AddDays(1)).And.BeIn(kind);
            w.Key(Key.PageDown);
            when.Value.Should().BeIn(kind);
        }

        foreach (var mode in Enum.GetValues<IosDatePickerMode>())
        {
            using var w = Window(() => Ios.DatePicker(when, mode, IosDatePickerStyle.Wheels));
            foreach (var wheel in w.QueryAll(Role.SpinButton))
            {
                var before = when.Value;
                w.Do(wheel, AccessAction.Increment).Advance(Ms(1000));
                when.Value.Should().NotBe(before).And.BeIn(kind);
            }
        }
    });

    [Fact]
    public void A_date_outside_the_range_stays_until_a_person_picks_another() => TestWindow.Run(() =>
    {
        var before = new DateTime(2020, 5, 5, 8, 0, 0);
        var when = Signal(before);
        foreach (var style in Enum.GetValues<IosDatePickerStyle>())
        {
            foreach (var mode in Enum.GetValues<IosDatePickerMode>())
            {
                using var w = Window(() => Ios.DatePicker(when, mode, style, min: s_day, max: s_day.AddYears(1)));
                w.Advance(Ms(1000));
                when.Value.Should().Be(before, $"{style} {mode}");
            }
        }
    });

    [Theory]
    [InlineData(IosDatePickerStyle.Compact, 320), InlineData(IosDatePickerStyle.Inline, 320), InlineData(IosDatePickerStyle.Compact, 402), InlineData(IosDatePickerStyle.Inline, 402)]
    public void A_calendar_fits_a_narrow_window_at_every_text_size(IosDatePickerStyle style, float width) => TestWindow.Run(() =>
    {
        foreach (float scale in new[] { 1, 23 / 17f, 53 / 17f })
        {
            Preferences.TextScale = scale;
            var when = Signal(new DateTime(2026, 9, 10));
            using var w = Window(() => Ios.DatePicker(when, IosDatePickerMode.DateAndTime, style), width);
            if (style == IosDatePickerStyle.Compact)
            {
                w.Click(Button(w, "Date")).Advance(Ms(1000));
            }

            float edge = style == IosDatePickerStyle.Compact ? 16 : 0;
            void Fits(string what)
            {
                foreach (var node in w.QueryAll(Role.Button).Concat(w.QueryAll(Role.SpinButton)))
                {
                    node.Bounds.X.Should().BeGreaterThanOrEqualTo(edge - 0.01f, $"{what}, {node.Name} at {scale}");
                    node.Bounds.Right.Should().BeLessThanOrEqualTo(width - edge + 0.01f, $"{what}, {node.Name} at {scale}");
                }
            }

            Fits("the month");
            w.Click(w.QueryAll(Role.Button).Single(static b => b.Name!.Contains("Saturday, 26", StringComparison.Ordinal)));
            when.Value.Day.Should().Be(26);
            w.Click(Button(w, "2026 September")).Advance(Ms(1000));
            Fits("its wheels");
        }
    });

    /// <summary>The names of the days in the header, as boxes in the window.</summary>
    static Bounds[] DayNames(TestWindow w) =>
        [.. w.Get(Role.Grid).Node.Parent.ChildNodes.First().ChildNodes.Select(static column => column.ChildNodes.First().WindowBounds().Box).OrderBy(static b => b.X)];

    static void NamesStandApart()
    {
        foreach (string font in new[] { "", "Verdana" })
        {
            foreach (bool popup in new[] { false, true })
            {
                Preferences.TextScale = 1;
                using var w = Window(() => Ios.DatePicker(Signal(s_day), style: popup ? IosDatePickerStyle.Compact : IosDatePickerStyle.Inline));
                if (font.Length > 0)
                {
                    w.Window.Root.Font(FontFamily.Named(font));
                }

                if (popup)
                {
                    w.Click(Button(w, "Date")).Advance(Ms(1000));
                }

                foreach (float body in new[] { 17f, 23f, 53f, 17f })
                {
                    Preferences.TextScale = body / 17;
                    w.Draw();
                    var names = DayNames(w);
                    string what = $"{(popup ? "a popup" : "a page")} in {(font.Length > 0 ? font : "its own font")} at {body}: {string.Join(", ", names.Select(static n => $"{n.X:0.0}–{n.Right:0.0}"))}";
                    names.Zip(names.Skip(1)).Should().OnlyContain(static pair => pair.Second.X - pair.First.Right >= 2, what);
                    names.Select(static n => n.Height).Distinct().Should().ContainSingle("they are of one size, " + what);
                }
            }
        }
    }

    [Fact]
    public void The_names_of_the_days_stand_apart_at_every_text_size_and_in_a_wide_font() => TestWindow.Run(NamesStandApart);

    [Fact]
    public void The_names_of_the_days_grow_with_the_text_while_they_have_room() => TestWindow.Run(static () =>
    {
        var format = (DateTimeFormatInfo)CultureInfo.InvariantCulture.DateTimeFormat.Clone();
        format.AbbreviatedDayNames = ["So", "Mo", "Di", "Mi", "Do", "Fr", "Sa"];
        using var w = Window(() => Ios.DatePicker(Signal(s_day), style: IosDatePickerStyle.Inline, format: format));
        float usual = DayNames(w)[1].Width;
        Preferences.TextScale = 23 / 17f;
        w.Draw();
        DayNames(w)[1].Width.Should().BeApproximately(usual * 19 / 13, 1);
    });

    public static TheoryData<string> WordyCultures => ["pl-PL", "fa-IR", "vi-VN", "nds-DE"];

    [Theory]
    [MemberData(nameof(WordyCultures))]
    public void Long_names_of_days_stand_apart_too(string culture) =>
        ChildTest.Run(typeof(IosDatesTests).FullName + "." + nameof(In_a_wordy_culture), CultureVariable, culture, ("DOTNET_SYSTEM_GLOBALIZATION_INVARIANT", "0"));

    [Fact(Explicit = true)]
    public void In_a_wordy_culture() => TestWindow.Run(static () =>
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(Environment.GetEnvironmentVariable(CultureVariable)!);
            NamesStandApart();
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    });

    public static TheoryData<string> Cultures => ["th-TH", "ar-SA", "fa-IR"];

    /// <summary>The tests run without cultures, as the samples do, so these run in a process that has them.</summary>
    [Theory]
    [MemberData(nameof(Cultures))]
    public void A_culture_with_another_calendar_gives_its_words_to_the_Gregorian_one(string culture) =>
        ChildTest.Run(typeof(IosDatesTests).FullName + "." + nameof(In_a_culture), CultureVariable, culture, ("DOTNET_SYSTEM_GLOBALIZATION_INVARIANT", "0"));

    [Fact(Explicit = true)]
    public void In_a_culture() => TestWindow.Run(static () =>
    {
        var culture = new CultureInfo(Environment.GetEnvironmentVariable(CultureVariable)!);
        var format = culture.DateTimeFormat;
        format.Calendar = culture.OptionalCalendars.First(static c => c is not GregorianCalendar);
        foreach (int year in new[] { 1850, 2026, 2100 })
        {
            var when = Signal(new DateTime(year, 12, 30, 9, 30, 0));
            using var w = Window(() => Div().FlexCol().Children(
                Ios.DatePicker(when, IosDatePickerMode.DateAndTime, IosDatePickerStyle.Inline, format: format), Ios.DatePicker(when, format: format),
                Ios.DatePicker(when, style: IosDatePickerStyle.Wheels, format: format)));
            string month = Wheel(w, "Month").Value!, title = w.Get(Role.Grid).Name!;
            title.Should().Contain(month).And.Contain(year.ToString(CultureInfo.InvariantCulture));
            Button(w, "Date").Name.Should().Contain(year.ToString(CultureInfo.InvariantCulture));
            Wheel(w, "Year").Value.Should().Be(year.ToString(CultureInfo.InvariantCulture));
            w.QueryAll(Role.Button).Should().ContainSingle(b => b.Name!.Contains("30", StringComparison.Ordinal) && b.Name.Contains(month, StringComparison.Ordinal) && !b.Name.StartsWith("Date", StringComparison.Ordinal));
        }
    });
}
