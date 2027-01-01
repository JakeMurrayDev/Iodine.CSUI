using System.Diagnostics;
using System.Globalization;

using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

using Calendar = Iodine.Headless.CSUI.Calendar;

namespace Iodine.CSUI.Tests;

/// <summary>A calendar of days: what a press, a key, the pointer and the app do to it, and what it says of each day.</summary>
public class HeadlessCalendarTests
{
    /// <summary>A Friday. January 2027 starts on one, so a week that starts on Monday shows it from 28 December.</summary>
    static readonly DateOnly Today = new(2027, 1, 15);

    static readonly DateTimeFormatInfo Monday = new()
    {
        FirstDayOfWeek = DayOfWeek.Monday,
        YearMonthPattern = "MMMM yyyy",
        LongDatePattern = "dddd d MMMM yyyy",
        ShortDatePattern = "d MMM yyyy",
    };

    static DateOnly Jan(int day) => new(2027, 1, day);

    static DateOnly Feb(int day) => new(2027, 2, day);

    /// <summary>A calendar in a plain look: a title between two buttons, the names of the days, and the days.</summary>
    sealed class Rig : IDisposable
    {
        public readonly Calendar Calendar;
        public readonly TestWindow W;
        public readonly Dictionary<int, CalendarDay> Days = [];
        readonly Dictionary<int, Node> _nodes = [];
        public Node Before, After, Title;

        public Rig(Func<Calendar> make, Func<Node, Node>? around = null)
        {
            Calendar calendar = null!;
            W = new TestWindow(() =>
            {
                calendar = make();
                var built = Build(calendar);
                return Div().SizeFull().P(20).ItemsStart().Child(around is null ? built : around(built));
            }, new Size(600, 500));
            Calendar = calendar;
        }

        Node Build(Calendar calendar) => calendar.Root(Div().FlexCol().W(280)).Children(
            Div().FlexRow().Children(
                Before = calendar.Previous(Div().Size(24)),
                Title = calendar.Title(Div().Flex1().Child(Text(calendar.WriteTitle)), zooms: true),
                After = calendar.Next(Div().Size(24))),
            Div().FlexCol().Show(() => calendar.Zoom == CalendarZoom.Month, () => Div().FlexCol().Children(
                calendar.WeekDays(Div().FlexRow(), day => Div().W(40).Child(Text(calendar.Format.GetShortestDayName(day)))),
                calendar.Days(Div().FlexCol(), day =>
                {
                    Days[day.Place] = day;
                    return _nodes[day.Place] = Div().Size(40).Child(Text(day.WriteNumber));
                }))),
            Div().FlexCol().Show(() => calendar.Zoom != CalendarZoom.Month, () =>
                calendar.Periods(Div().FlexCol(), period => Div().W(70).H(40).Child(Text(period.WriteName)))));

        /// <summary>The place of a day, which shows now.</summary>
        public CalendarDay Day(DateOnly date) => Days.Values.Single(d => d.Date == date);

        public Node NodeOf(DateOnly date) => _nodes[Day(date).Place];

        public Rig Click(DateOnly date, Modifiers modifiers = Modifiers.None)
        {
            W.Click(NodeOf(date), modifiers: modifiers);
            return this;
        }

        /// <summary>The day with the focus, which has to be one.</summary>
        public DateOnly Focused => Days[_nodes.Single(n => n.Value == W.Focused).Key].Date;

        public AccessNode Access(DateOnly date) => W.Tree.Find(NodeOf(date))!;

        public string Shown => Title.TextContent();

        public DateOnly[] Where(Func<CalendarDay, bool> which) => [.. Days.Values.Where(which).Select(static d => d.Date).Order()];

        public void Dispose() => W.Dispose();
    }

    static Rig One(Signal<DateOnly?> day, DateTimeFormatInfo? format = null) =>
        new(() => new Calendar(day) { Today = static () => Today, Format = format ?? Monday });

    static Rig Range(Signal<DayRange?> range) => new(() => new Calendar(range) { Today = static () => Today, Format = Monday });

    [Fact]
    public void It_shows_the_month_of_its_day_or_of_today_in_six_weeks_from_the_first_day_of_the_week() => TestWindow.Run(() =>
    {
        using (var r = One(Signal<DateOnly?>(null)))
        {
            r.Shown.Should().Be("January 2027");
            r.Days.Should().HaveCount(42);
            r.Days[0].Date.Should().Be(new DateOnly(2026, 12, 28));
            r.Days[41].Date.Should().Be(Feb(7));
            r.Where(static d => !d.IsOutside).Should().HaveCount(31).And.StartWith(Jan(1)).And.EndWith(Jan(31));
            r.Where(static d => d.IsToday).Should().Equal(Today);
            r.Where(static d => d.IsChosen).Should().BeEmpty();
        }

        using (var r = One(Signal<DateOnly?>(new DateOnly(2026, 2, 10))))
        {
            r.Shown.Should().Be("February 2026");
            r.Where(static d => d.IsChosen).Should().Equal(new DateOnly(2026, 2, 10));
            r.Where(static d => d.IsToday).Should().BeEmpty();
        }

        using (var r = One(Signal<DateOnly?>(null), new DateTimeFormatInfo { FirstDayOfWeek = DayOfWeek.Sunday }))
        {
            r.Days[0].Date.Should().Be(new DateOnly(2026, 12, 27));
            r.W.QueryAll(Role.ColumnHeader).Select(static h => h.Name).Should().Equal("Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday");
        }
    });

    [Fact]
    public void A_press_picks_a_day_and_asks_the_app_first() => TestWindow.Run(() =>
    {
        var day = Signal<DateOnly?>(null);
        bool refuse = false;
        List<DayRange> asked = [];
        using var r = new Rig(() => new Calendar(day)
        {
            Today = static () => Today,
            Format = Monday,
            OnChange = (picked, ref details) =>
            {
                asked.Add(picked);
                details.Reason.Should().Be(ChangeReason.ItemPress);
                if (refuse)
                {
                    details.Cancel();
                }
            },
        });
        r.Click(Jan(20));
        day.Value.Should().Be(Jan(20));
        r.Focused.Should().Be(Jan(20));
        r.Where(static d => d.IsChosen).Should().Equal(Jan(20));
        refuse = true;
        r.Click(Jan(21));
        day.Value.Should().Be(Jan(20));
        asked.Should().Equal(new DayRange(Jan(20), Jan(20)), new DayRange(Jan(21), Jan(21)));
    });

    [Fact]
    public void A_signal_that_always_has_a_day_works_too() => TestWindow.Run(() =>
    {
        var day = Signal(Jan(6));
        using var r = new Rig(() => new Calendar(day) { Today = static () => Today, Format = Monday });
        r.Where(static d => d.IsChosen).Should().Equal(Jan(6));
        r.Click(Jan(7));
        day.Value.Should().Be(Jan(7));
    });

    [Fact]
    public void Several_days_are_picked_and_dropped_one_by_one() => TestWindow.Run(() =>
    {
        var days = new SelectionModel<DateOnly>(SelectionMode.Multiple);
        using var r = new Rig(() => new Calendar(days) { Today = static () => Today, Format = Monday });
        r.Click(Jan(6)).Click(Jan(8)).Click(Jan(20)).Click(Jan(8));
        days.ToImmutableArray().Should().BeEquivalentTo([Jan(6), Jan(20)]);
        r.Where(static d => d.IsChosen).Should().Equal(Jan(6), Jan(20));
    });

    [Fact]
    public void Arrows_move_by_days_and_weeks_Home_and_End_in_the_week_and_the_page_keys_by_months_and_years() => TestWindow.Run(() =>
    {
        var day = Signal<DateOnly?>(Jan(13));
        using var r = One(day);
        r.W.Tab().Tab().Tab().Tab();
        r.Focused.Should().Be(Jan(13), "Tab stops on the day that is chosen");
        void Goes(Key key, DateOnly to, Modifiers modifiers = Modifiers.None)
        {
            r.W.Key(key, modifiers);
            r.Focused.Should().Be(to, $"{modifiers} {key}");
        }

        Goes(Key.Right, Jan(14));
        Goes(Key.Down, Jan(21));
        Goes(Key.Left, Jan(20));
        Goes(Key.Up, Jan(13));
        Goes(Key.Home, Jan(11));
        Goes(Key.End, Jan(17));
        Goes(Key.PageDown, Feb(17));
        r.Shown.Should().Be("February 2027");
        Goes(Key.PageUp, Jan(17));
        Goes(Key.PageDown, new DateOnly(2028, 1, 17), Modifiers.Shift);
        r.Shown.Should().Be("January 2028");
        Goes(Key.PageUp, Jan(17), Modifiers.Shift);
        day.Value.Should().Be(Jan(13), "moving picks nothing");
        r.W.Key(Key.Enter);
        day.Value.Should().Be(Jan(17));
        Goes(Key.Right, Jan(18));
        r.W.Key(Key.Space);
        day.Value.Should().Be(Jan(18));
    });

    [Fact]
    public void Moving_past_the_edge_of_the_month_turns_it_and_the_focus_stays_on_a_day() => TestWindow.Run(() =>
    {
        using var r = One(Signal<DateOnly?>(Jan(31)));
        r.Calendar.Focus();
        r.W.Key(Key.Right);
        r.Shown.Should().Be("February 2027");
        r.Focused.Should().Be(Feb(1));
        r.W.Key(Key.Up);
        r.Shown.Should().Be("January 2027");
        r.Focused.Should().Be(Jan(25));
        r.W.Key(Key.Down).Key(Key.Down).Key(Key.Down).Key(Key.Down).Key(Key.Down);
        r.Shown.Should().Be("March 2027");
        r.Focused.Should().Be(new DateOnly(2027, 3, 1));
        r.W.Key(Key.Home);
        r.Focused.Should().Be(new DateOnly(2027, 3, 1));

        r.Calendar.Show(new DateOnly(2027, 3, 31));
        r.Focused.Should().Be(new DateOnly(2027, 3, 31), "the app moves the focus with the day when a day has it");
        r.W.Key(Key.PageUp);
        r.Focused.Should().Be(Feb(28), "the last day there is");
    });

    [Fact]
    public void Right_to_left_the_left_arrow_goes_to_the_next_day() => TestWindow.Run(() =>
    {
        var day = Signal<DateOnly?>(Jan(13));
        Calendar calendar = null!;
        var nodes = new Dictionary<int, Node>();
        var days = new Dictionary<int, CalendarDay>();
        using var w = new TestWindow(() => Provide(ReadingDirection, TextDirection.RightToLeft, () =>
        {
            calendar = new Calendar(day) { Today = static () => Today, Format = Monday };
            return calendar.Root(Div().SizeFull()).Child(calendar.Days(Div().FlexCol(), d =>
            {
                days[d.Place] = d;
                return nodes[d.Place] = Div().Size(40).Child(Text(d.WriteNumber));
            }));
        }));
        DateOnly Focused() => days[nodes.Single(n => n.Value == w.Focused).Key].Date;
        calendar.Focus();
        w.Key(Key.Left);
        Focused().Should().Be(Jan(14));
        w.Key(Key.Right).Key(Key.Right);
        Focused().Should().Be(Jan(12));
        w.Key(Key.Home);
        Focused().Should().Be(Jan(11));
        nodes[0].WindowBounds().Box.X.Should().BeGreaterThan(nodes[1].WindowBounds().Box.X);
    });

    [Fact]
    public void The_month_shown_is_the_apps_to_read_and_set() => TestWindow.Run(() =>
    {
        var month = Signal(new DateOnly(2027, 6, 18));
        var day = Signal<DateOnly?>(Jan(13));
        using var r = new Rig(() => new Calendar(day) { Today = static () => Today, Format = Monday, Month = month });
        r.Shown.Should().Be("June 2027", "the app's month wins over the chosen day's");
        r.W.Click(r.After);
        r.Shown.Should().Be("July 2027");
        month.Value.Should().Be(new DateOnly(2027, 7, 1));
        r.W.Click(r.Before).Click(r.Before);
        month.Value.Should().Be(new DateOnly(2027, 5, 1));
        month.Value = Feb(3);
        r.W.Draw();
        r.Shown.Should().Be("February 2027");
        day.Value = new DateOnly(2027, 9, 9);
        r.W.Draw();
        r.Shown.Should().Be("September 2027", "a day the app chose comes into sight");
        r.W.Click(r.Before);
        r.Shown.Should().Be("August 2027");
    });

    [Fact]
    public void A_day_of_another_month_is_picked_and_turns_to_its_month() => TestWindow.Run(() =>
    {
        var day = Signal<DateOnly?>(null);
        using var r = One(day);
        r.Click(Feb(3));
        day.Value.Should().Be(Feb(3));
        r.Shown.Should().Be("February 2027");
        r.Focused.Should().Be(Feb(3));
    });

    [Fact]
    public void Nothing_before_the_least_day_or_after_the_greatest_is_reached() => TestWindow.Run(() =>
    {
        var day = Signal<DateOnly?>(null);
        var least = Signal(Jan(10));
        using var r = new Rig(() => new Calendar(day) { Today = static () => Today, Format = Monday, Min = () => least.Value, Max = static () => Feb(20) });
        r.Where(static d => d.IsUnavailable).Should().HaveCount(13);
        r.Where(static d => d.IsOutOfBounds).Should().HaveCount(13);
        r.Click(Jan(9));
        day.Value.Should().BeNull();
        r.Calendar.CanTurn(-1).Should().BeFalse();
        r.Access(Jan(9)).Has(AccessStates.Disabled).Should().BeTrue();
        r.Access(Jan(10)).Has(AccessStates.Disabled).Should().BeFalse();
        r.W.Click(r.Before);
        r.Shown.Should().Be("January 2027");
        r.Calendar.Focus();
        r.Focused.Should().Be(Today);
        r.W.Key(Key.PageUp);
        r.Focused.Should().Be(Jan(10), "a key stops at the least day");
        r.W.Key(Key.Left);
        r.Focused.Should().Be(Jan(10));
        r.W.Key(Key.PageDown, Modifiers.Shift);
        r.Focused.Should().Be(Feb(20));
        r.Calendar.CanTurn(1).Should().BeFalse();
        least.Value = Jan(1);
        r.W.Key(Key.PageUp);
        r.Where(static d => d.IsUnavailable).Should().HaveCount(4);
    });

    [Fact]
    public void A_day_that_cant_be_picked_is_reached_and_says_why() => TestWindow.Run(() =>
    {
        var day = Signal<DateOnly?>(Jan(13));
        using var r = new Rig(() => new Calendar(day)
        {
            Today = static () => Today,
            Format = Monday,
            Unavailable = static d => d.DayOfWeek is DayOfWeek.Saturday ? "Closed on Saturdays" : d == Jan(20) ? "" : null,
        });
        r.Where(static d => d.IsOutOfBounds).Should().BeEmpty();
        r.Click(Jan(16));
        day.Value.Should().Be(Jan(13));
        r.Access(Jan(16)).Has(AccessStates.Disabled).Should().BeTrue();
        r.Access(Jan(16)).Description.Should().Be("Closed on Saturdays");
        r.Access(Jan(20)).Has(AccessStates.Disabled).Should().BeTrue();
        r.Access(Jan(20)).Description.Should().BeNullOrEmpty();
        r.Access(Jan(21)).Has(AccessStates.Disabled).Should().BeFalse();
        r.Calendar.Show(Jan(13));
        r.W.Key(Key.Right).Key(Key.Right).Key(Key.Right);
        r.Focused.Should().Be(Jan(16), "a screen reader has to hear why");
        r.W.Key(Key.Enter).Key(Key.Space);
        day.Value.Should().Be(Jan(13));
        r.W.Key(Key.Right);
        r.Focused.Should().Be(Jan(17));
    });

    [Theory]
    [InlineData(5, 12)]
    [InlineData(12, 5)]
    public void A_range_takes_two_presses_in_either_order_and_shows_what_it_will_be(int one, int other) => TestWindow.Run(() =>
    {
        var range = Signal<DayRange?>(new DayRange(Jan(25), Jan(26)));
        using var r = Range(range);
        r.Calendar.IsPicking.Should().BeFalse();
        r.Click(Jan(one));
        r.Calendar.IsPicking.Should().BeTrue();
        range.Value.Should().Be(new DayRange(Jan(25), Jan(26)), "half a range is no range");
        r.Where(static d => d.IsChosen).Should().Equal(Jan(one));
        r.W.Hover(r.NodeOf(Jan(8)));
        r.Where(static d => d.IsPreview).Should().Equal(Days(Math.Min(one, 8), Math.Max(one, 8)));
        r.W.Hover(r.NodeOf(Jan(other)));
        r.Where(static d => d.IsPreview).Should().Equal(Days(5, 12));
        r.Click(Jan(other));
        range.Value.Should().Be(new DayRange(Jan(5), Jan(12)));
        r.Calendar.IsPicking.Should().BeFalse();
        r.Where(static d => d.IsPreview).Should().BeEmpty();
        r.Where(static d => d.IsChosen).Should().Equal(Days(5, 12));
        r.Where(static d => d.IsFirst).Should().Equal(Jan(5));
        r.Where(static d => d.IsLast).Should().Equal(Jan(12));
    });

    static IEnumerable<DateOnly> Days(int first, int last) => Enumerable.Range(first, last - first + 1).Select(Jan);

    [Fact]
    public void A_range_by_keys_follows_the_focused_day_over_months_and_Escape_drops_half_of_one() => TestWindow.Run(() =>
    {
        var range = Signal<DayRange?>(null);
        bool outer = false;
        using var r = new Rig(() => new Calendar(range) { Today = static () => Today, Format = Monday },
            n => Div().OnKeyDown(k => outer = k.Key == Key.Escape).Child(n));
        r.Calendar.Focus();
        r.W.Key(Key.Enter).Key(Key.Right);
        r.Where(static d => d.IsPreview).Should().Equal(Days(15, 16));
        r.W.Key(Key.Escape);
        outer.Should().BeFalse("the Escape dropped the day, and closes nothing");
        r.Calendar.IsPicking.Should().BeFalse();
        r.Where(static d => d.IsPreview || d.IsChosen).Should().BeEmpty();
        r.W.Key(Key.Escape);
        outer.Should().BeTrue();

        r.W.Key(Key.Enter).Key(Key.PageDown).Key(Key.Enter);
        range.Value.Should().Be(new DayRange(Jan(16), Feb(16)));
        r.Days[0].IsChosen.Should().BeTrue("the range goes on from the month before");
        r.Days[0].IsFirst.Should().BeFalse();
    });

    [Fact]
    public void Shift_and_a_press_or_Enter_moves_the_end_of_the_range_there_is() => TestWindow.Run(() =>
    {
        var range = Signal<DayRange?>(new DayRange(Jan(5), Jan(8)));
        using var r = Range(range);
        r.Click(Jan(20), Modifiers.Shift);
        range.Value.Should().Be(new DayRange(Jan(5), Jan(20)));
        r.Calendar.IsPicking.Should().BeFalse();
        r.W.Key(Key.Left).Key(Key.Enter, Modifiers.Shift);
        range.Value.Should().Be(new DayRange(Jan(5), Jan(19)));
        r.Click(Jan(2), Modifiers.Shift);
        range.Value.Should().Be(new DayRange(Jan(2), Jan(5)));
    });

    [Fact]
    public void The_app_can_refuse_a_range_and_the_first_day_stays_for_another_end() => TestWindow.Run(() =>
    {
        var range = Signal<DayRange?>(null);
        using var r = new Rig(() => new Calendar(range)
        {
            Today = static () => Today,
            Format = Monday,
            OnChange = static (picked, ref details) =>
            {
                if (picked.Days > 5)
                {
                    details.Cancel();
                }
            },
        });
        r.Click(Jan(4)).Click(Jan(20));
        range.Value.Should().BeNull();
        r.Calendar.IsPicking.Should().BeTrue();
        r.Click(Jan(8));
        range.Value.Should().Be(new DayRange(Jan(4), Jan(8)));
    });

    [Fact]
    public void Each_day_says_its_whole_date_and_what_it_is() => TestWindow.Run(() =>
    {
        var range = Signal<DayRange?>(new DayRange(Jan(12), Jan(18)));
        using var r = Range(range);
        var grid = r.W.Get(Role.Grid);
        grid.Name.Should().Be("January 2027");
        r.Access(Jan(4)).Name.Should().Be("Monday 4 January 2027");
        r.Access(Jan(4)).Has(AccessStates.Selected).Should().BeFalse();
        r.Access(Jan(12)).Name.Should().Be("Tuesday 12 January 2027, first day");
        r.Access(Jan(14)).Name.Should().Be("Thursday 14 January 2027, in range");
        r.Access(Jan(15)).Name.Should().Be("Friday 15 January 2027, today, in range");
        r.Access(Jan(18)).Name.Should().Be("Monday 18 January 2027, last day");
        foreach (var day in Days(12, 18))
        {
            r.Access(day).Has(AccessStates.Selected).Should().BeTrue();
            r.Access(day).Role.Should().Be(Role.Cell);
        }

        r.Access(Today).Current.Should().BeTrue();
        r.W.Get(Role.Button, "Previous month");
        r.W.Click(r.W.Get(Role.Button, "Next month"));
        r.W.Get(Role.Grid).Name.Should().Be("February 2027");
        r.Access(Feb(1)).Name.Should().Be("Monday 1 February 2027");
        r.Access(new DateOnly(2027, 3, 14)).Name.Should().Be("Sunday 14 March 2027");
    });

    [Fact]
    public void The_words_are_the_apps_and_need_no_culture() => TestWindow.Run(() =>
    {
        var german = new DateTimeFormatInfo
        {
            FirstDayOfWeek = DayOfWeek.Monday,
            DayNames = ["Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag"],
            ShortestDayNames = ["So", "Mo", "Di", "Mi", "Do", "Fr", "Sa"],
            MonthNames = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember", ""],
            MonthGenitiveNames = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember", ""],
            YearMonthPattern = "MMMM yyyy",
            LongDatePattern = "dddd, d. MMMM yyyy",
        };
        using var r = new Rig(() => new Calendar(Signal<DateOnly?>(null))
        {
            Today = static () => Today,
            Format = german,
            Words = new CalendarWords { Today = "heute", NextMonth = "Nächster Monat" },
        });
        r.Shown.Should().Be("Januar 2027");
        r.Access(Today).Name.Should().Be("Freitag, 15. Januar 2027, heute");
        r.W.Click(r.W.Get(Role.Button, "Nächster Monat")).Click(r.After);
        r.Shown.Should().Be("März 2027");
        r.W.QueryAll(Role.ColumnHeader)[0].Name.Should().Be("Montag");
    });

    [Fact]
    public void The_first_day_of_the_week_can_be_given_alone() => TestWindow.Run(() =>
    {
        using var r = new Rig(() => new Calendar(Signal<DateOnly?>(null)) { Today = static () => Today, Format = Monday, FirstDayOfWeek = DayOfWeek.Saturday });
        r.Days[0].Date.Should().Be(new DateOnly(2026, 12, 26));
        r.Calendar.Focus();
        r.W.Key(Key.Home);
        r.Focused.Should().Be(Jan(9));
    });

    [Theory]
    [InlineData(CalendarWeekRule.FirstFourDayWeek, 53, 1)]
    [InlineData(CalendarWeekRule.FirstDay, 1, 2)]
    [InlineData(CalendarWeekRule.FirstFullWeek, 52, 1)]
    public void Weeks_have_their_numbers(CalendarWeekRule rule, int first, int second) => TestWindow.Run(() =>
    {
        var format = (DateTimeFormatInfo)Monday.Clone();
        format.CalendarWeekRule = rule;
        var weeks = new List<CalendarWeek>();
        using var w = new TestWindow(() =>
        {
            var calendar = new Calendar(Signal<DateOnly?>(null)) { Today = static () => Today, Format = format };
            return calendar.Root(Div()).Child(calendar.Days(Div(), static d => Div().Size(20).Child(Text(d.WriteNumber)), week =>
            {
                weeks.Add(week);
                return Div().FlexRow();
            }));
        });
        weeks.Select(static k => k.Number).Should().Equal(first, second, second + 1, second + 2, second + 3, second + 4);
    });

    [Fact]
    public void A_week_knows_which_of_its_days_are_in_the_range() => TestWindow.Run(() =>
    {
        var weeks = new List<CalendarWeek>();
        var range = Signal<DayRange?>(new DayRange(Jan(7), Jan(18)));
        using var w = new TestWindow(() =>
        {
            var calendar = new Calendar(range) { Today = static () => Today, Format = Monday };
            return calendar.Root(Div()).Child(calendar.Days(Div(), static d => Div().Size(20).Child(Text(d.WriteNumber)), week =>
            {
                weeks.Add(week);
                return Div().FlexRow();
            }));
        });
        weeks.Select(static k => (k.RangeStart, k.RangeDays)).Should().Equal((0, 0), (3, 4), (0, 7), (0, 1), (0, 0), (0, 0));
        range.Value = null;
        weeks.Should().OnlyContain(static k => k.RangeDays == 0);
    });

    [Fact]
    public void The_title_zooms_out_to_months_and_years_and_a_press_zooms_in() => TestWindow.Run(() =>
    {
        var day = Signal<DateOnly?>(Jan(13));
        using var r = One(day);
        r.W.Click(r.Title);
        r.Calendar.Zoom.Should().Be(CalendarZoom.Year);
        r.Shown.Should().Be("2027");
        r.W.Get(Role.Cell, "January 2027").Current.Should().BeTrue();
        r.W.Click(r.W.Get(Role.Button, "Next year"));
        r.Shown.Should().Be("2028");
        r.W.Click(r.Title);
        r.Calendar.Zoom.Should().Be(CalendarZoom.Decade);
        r.Shown.Should().Be("2020–2029");
        r.W.Click(r.W.Get(Role.Cell, "2025"));
        r.Calendar.Zoom.Should().Be(CalendarZoom.Year);
        r.Shown.Should().Be("2025");
        r.W.Click(r.W.Get(Role.Cell, "March 2025"));
        r.Calendar.Zoom.Should().Be(CalendarZoom.Month);
        r.Shown.Should().Be("March 2025");
        r.Focused.Should().Be(new DateOnly(2025, 3, 1), "the focus goes on to a day");
        day.Value.Should().Be(Jan(13), "zooming picks nothing");
    });

    [Fact]
    public void Months_and_years_are_moved_through_by_keys() => TestWindow.Run(() =>
    {
        using var r = One(Signal<DateOnly?>(Jan(13)));
        string On() => r.W.Tree.Focus!.Name;
        r.Calendar.Focus();
        r.W.Key(Key.Up, Modifiers.Control);
        On().Should().Be("January 2027");
        r.W.Key(Key.Right).Key(Key.Down);
        On().Should().Be("June 2027");
        r.W.Key(Key.Left);
        On().Should().Be("May 2027");
        r.W.Key(Key.End);
        On().Should().Be("August 2027");
        r.W.Key(Key.PageDown);
        On().Should().Be("August 2028");
        r.W.Key(Key.Up).Key(Key.Up);
        On().Should().Be("December 2027");
        r.Shown.Should().Be("2027");
        r.W.Key(Key.Up, Modifiers.Control);
        On().Should().Be("2027");
        r.W.Key(Key.Down);
        On().Should().Be("2031");
        r.Shown.Should().Be("2030–2039");
        r.W.Key(Key.Enter);
        On().Should().Be("December 2031");
        r.W.Key(Key.Down, Modifiers.Control);
        r.Focused.Should().Be(new DateOnly(2031, 12, 1));
        r.W.Key(Key.Up, Modifiers.Control).Key(Key.Escape);
        r.Calendar.Zoom.Should().Be(CalendarZoom.Month, "Escape goes back to the days");
    });

    [Fact]
    public void Disabled_it_takes_no_focus_and_picks_nothing() => TestWindow.Run(() =>
    {
        var day = Signal<DateOnly?>(Jan(13));
        var off = Signal(true);
        using var r = new Rig(() => new Calendar(day) { Today = static () => Today, Format = Monday, Disabled = () => off.Value });
        r.Click(Jan(20));
        day.Value.Should().Be(Jan(13));
        r.W.Tab();
        r.W.Focused.IsAlive.Should().BeFalse();
        r.W.Click(r.After);
        r.Shown.Should().Be("January 2027");
        off.Value = false;
        r.W.Draw();
        r.Click(Jan(20));
        day.Value.Should().Be(Jan(20));
    });

    [Fact]
    public void The_first_and_the_last_month_there_are_dont_go_past_the_days_there_are() => TestWindow.Run(() =>
    {
        var day = Signal<DateOnly?>(DateOnly.MinValue);
        using var r = One(day, new DateTimeFormatInfo { FirstDayOfWeek = DayOfWeek.Sunday });
        r.Days[0].IsMissing.Should().BeTrue();
        r.Days[1].Date.Should().Be(DateOnly.MinValue);
        r.Calendar.Focus();
        r.W.Key(Key.Left).Key(Key.Up).Key(Key.PageUp).Key(Key.Home);
        r.Focused.Should().Be(DateOnly.MinValue);
        r.Calendar.CanTurn(-1).Should().BeFalse();
        day.Value = DateOnly.MaxValue;
        r.W.Draw();
        r.Calendar.Focus();
        r.W.Key(Key.Right).Key(Key.Down).Key(Key.PageDown, Modifiers.Shift).Key(Key.End);
        r.Focused.Should().Be(DateOnly.MaxValue);
        r.Calendar.CanTurn(1).Should().BeFalse();
        r.W.Key(Key.Up, Modifiers.Control).Key(Key.Right).Key(Key.Up, Modifiers.Control).Key(Key.PageDown).Key(Key.Enter).Key(Key.Enter);
        r.Calendar.Zoom.Should().Be(CalendarZoom.Month);
    });

    /// <summary>The computer's clock, which goes on with the window's timers and also while they stand still, as in a computer asleep.</summary>
    sealed class ComputerClock(DateTime local, TimeZoneInfo? zone = null) : TimeProvider
    {
        readonly DateTimeOffset _start = new(local, TimeSpan.Zero);
        long? _from;

        public TimeSpan Asleep { get; set; }

        /// <summary>How many times it was read.</summary>
        public int Reads { get; private set; }

        public override TimeZoneInfo LocalTimeZone => zone ?? TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow()
        {
            Reads++;
            long now = Dispatcher.Current.Now;
            return _start + Stopwatch.GetElapsedTime(_from ??= now, now) + Asleep;
        }
    }

    /// <summary>Lets time go by in steps of a second, or longer ones, with a frame after each.</summary>
    static void Pass(TestWindow w, TimeSpan time, TimeSpan? step = null)
    {
        var d = Dispatcher.Current;
        for (long end = d.Now + Dispatcher.Ticks(time); d.Now < end;)
        {
            d.UseManualTime(Math.Min(end, d.Now + Dispatcher.Ticks(step ?? TimeSpan.FromSeconds(1))) - 1);
            w.Advance(TimeSpan.FromTicks(1));
        }
    }

    static Rig OnTheClock(ComputerClock clock) => new(() => new Calendar(Signal<DateOnly?>(null)) { Clock = clock, Format = Monday });

    [Fact]
    public void The_computers_date_moves_on_at_midnight() => TestWindow.Run(() =>
    {
        using var r = OnTheClock(new ComputerClock(new DateTime(2027, 1, 15, 23, 40, 0)));
        r.Where(static d => d.IsToday).Should().Equal(Jan(15));
        Pass(r.W, TimeSpan.FromMinutes(20) - TimeSpan.FromSeconds(1));
        r.Where(static d => d.IsToday).Should().Equal(Jan(15));
        Pass(r.W, TimeSpan.FromSeconds(1.1));
        r.Where(static d => d.IsToday).Should().Equal(Jan(16));
        Pass(r.W, TimeSpan.FromDays(1), TimeSpan.FromMinutes(1));
        r.Where(static d => d.IsToday).Should().Equal(Jan(17));
    });

    /// <summary>A timer's clock stands still in a computer asleep, so the wait for midnight went on for hours after it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_midnight_slept_through_is_made_up_for(bool comesBack) => TestWindow.Run(() =>
    {
        var clock = new ComputerClock(new DateTime(2027, 1, 15, 20, 0, 0));
        using var r = OnTheClock(clock);
        Pass(r.W, TimeSpan.FromMinutes(5));
        r.W.Window.Dispatch(new WindowFocusEvent(false));
        clock.Asleep = TimeSpan.FromHours(11);
        r.W.Draw();
        r.Where(static d => d.IsToday).Should().Equal(Jan(15));
        if (comesBack)
        {
            r.W.Window.Dispatch(new WindowFocusEvent(true));
            r.W.Draw();
        }
        else
        {
            Pass(r.W, TimeSpan.FromMinutes(10));
        }

        r.Where(static d => d.IsToday).Should().Equal(Jan(16));
    });

    /// <summary>The day is an hour shorter then, and the wait for its end was not.</summary>
    [Fact]
    public void Midnight_comes_when_it_does_on_the_day_the_clocks_go_forward() => TestWindow.Run(() =>
    {
        static TimeZoneInfo.TransitionTime At(int hour, int month) => TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, hour, 0, 0), month, 15);
        var zone = TimeZoneInfo.CreateCustomTimeZone("Here", TimeSpan.Zero, "Here", "Here", "Here in summer",
            [TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(DateTime.MinValue.Date, DateTime.MaxValue.Date, TimeSpan.FromHours(1), At(2, 1), At(3, 10))]);
        var clock = new ComputerClock(new DateTime(2027, 1, 15, 0, 30, 0), zone);
        using var r = OnTheClock(clock);
        Pass(r.W, TimeSpan.FromHours(22.5) - TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1));
        clock.GetLocalNow().TimeOfDay.Hours.Should().Be(23);
        r.Where(static d => d.IsToday).Should().Equal(Jan(15));
        Pass(r.W, TimeSpan.FromSeconds(1.1));
        r.Where(static d => d.IsToday).Should().Equal(Jan(16));
    });

    [Fact]
    public void The_month_that_is_now_moves_on_at_midnight_too() => TestWindow.Run(() =>
    {
        var clock = new ComputerClock(new DateTime(2027, 1, 31, 23, 55, 0));
        List<CalendarPeriod> periods = [];
        using var w = new TestWindow(() =>
        {
            var calendar = new Calendar(Signal<DateOnly?>(null)) { Clock = clock, Format = Monday };
            calendar.ZoomOut();
            return calendar.Periods(Div().FlexCol(), period =>
            {
                periods.Add(period);
                return Div().W(70).H(40).Child(Text(period.WriteName));
            });
        });
        periods.Single(static p => p.IsNow).Place.Should().Be(0);
        Pass(w, TimeSpan.FromMinutes(5.1));
        periods.Single(static p => p.IsNow).Place.Should().Be(1);
    });

    [Fact]
    public void Only_a_calendar_that_shows_wakes_the_app_and_then_six_times_an_hour() => TestWindow.Run(() =>
    {
        var clock = new ComputerClock(new DateTime(2027, 1, 15, 8, 0, 0));
        using (var r = OnTheClock(clock))
        {
            int reads = clock.Reads;
            Pass(r.W, TimeSpan.FromHours(8), TimeSpan.FromMinutes(1));
            (clock.Reads - reads).Should().BeInRange(1, 48);
        }

        List<Node> days = [];
        using var w = new TestWindow(() => Picker(new DatePicker(new Calendar(Signal<DateOnly?>(null)) { Clock = clock, Format = Monday }), days));
        w.Draw();
        int waiting = Dispatcher.Current.TimerCount;
        w.Tab().Key(Key.Enter).Advance(Settle);
        w.Get(Role.Dialog);
        w.Key(Key.Escape).Advance(Settle);
        w.Query(Role.Dialog).Should().BeNull();
        int before = clock.Reads;
        Pass(w, TimeSpan.FromHours(20), TimeSpan.FromMinutes(1));
        clock.Reads.Should().Be(before, "nobody sees the day of a picker that is closed");
        Dispatcher.Current.TimerCount.Should().BeLessThanOrEqualTo(waiting);
    });

    [Fact]
    public void The_day_an_app_gives_for_today_is_followed() => TestWindow.Run(() =>
    {
        var today = Signal(Today);
        using var r = new Rig(() => new Calendar(Signal<DateOnly?>(null)) { Today = () => today.Value, Format = Monday });
        today.Value = Jan(16);
        r.W.Draw();
        r.Where(static d => d.IsToday).Should().Equal(Jan(16));
    });

    [Fact]
    public void Turning_moving_and_pointing_allocate_nothing() => TestWindow.Run(() =>
    {
        var range = Signal<DayRange?>(new DayRange(Jan(5), Jan(12)));
        using var r = new Rig(() => new Calendar(range)
        {
            Today = static () => Today,
            Format = Monday,
            Min = static () => new DateOnly(2000, 1, 1),
            Unavailable = static d => d.Day == 13 ? "Unlucky" : null,
        });
        var nodes = Enumerable.Range(0, 42).Select(i => r.NodeOf(r.Days[i].Date)).ToArray();
        r.W.CheckAllocations(i => r.Calendar.Turn(i % 24 < 12 ? 1 : -1));
        r.W.CheckAllocations(i => r.W.Hover(nodes[i % 42]));
        r.Calendar.Focus();
        Key[] path = [Key.Right, Key.Down, Key.Right, Key.PageDown, Key.Left, Key.Up, Key.Left, Key.PageUp];
        r.W.CheckAllocations(i => r.W.Window.Dispatch(new KeyDownEvent(path[i % path.Length], Modifiers.None)));
        r.W.Key(Key.Enter);
        r.Calendar.IsPicking.Should().BeTrue();
        r.W.CheckAllocations(i => r.W.Hover(nodes[i % 42]));
        r.W.CheckAllocations(i => r.W.Window.Dispatch(new KeyDownEvent(path[i % path.Length], Modifiers.None)));
        r.W.CheckAllocations(i => r.Calendar.Turn(i % 24 < 12 ? 1 : -1));
    });

    [Fact]
    public void Picking_allocates_nothing() => TestWindow.Run(() =>
    {
        var day = Signal<DateOnly?>(Jan(5));
        using var r = One(day);
        var (one, other) = (r.NodeOf(Jan(6)), r.NodeOf(Jan(20)));
        r.W.CheckAllocations(i => r.W.Click(i % 2 == 0 ? one : other));
        day.Value.Should().NotBe(Jan(5));
    });

    static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(400);

    /// <summary>A date picker in a plain look: a button, and the calendar under it.</summary>
    static Node Picker(DatePicker picker, List<Node> days) => Div().SizeFull().P(20).Child(Div().FlexRow().Children(
        picker.Trigger(Div().W(200).H(32)).Label("When").Child(picker.ValueText(Div(), "Pick a day")),
        picker.Portal(() => picker.Popover.Positioner(Div()).Child(picker.Popup(Div().P(8)).Child(
            picker.Calendar.Root(Div()).Child(picker.Calendar.Days(Div(), d =>
            {
                var node = Div().Size(40).Child(Text(d.WriteNumber));
                days.Add(node);
                return node;
            })))))));

    [Fact]
    public void A_date_picker_opens_on_its_day_and_closes_on_a_pick() => TestWindow.Run(() =>
    {
        var day = Signal<DateOnly?>(null);
        List<Node> days = [];
        using var w = new TestWindow(() => Picker(new DatePicker(new Calendar(day) { Today = static () => Today, Format = Monday }), days));
        var trigger = w.Get(Role.Button, "When");
        trigger.Node.TextContent().Should().Be("Pick a day");
        w.Tab().Key(Key.Enter).Advance(Settle);
        w.Get(Role.Dialog);
        w.Focused.Should().Be(days[18], "with no day chosen the focus is on today");
        w.Key(Key.Right).Key(Key.Enter).Advance(Settle);
        day.Value.Should().Be(Jan(16));
        w.Query(Role.Dialog).Should().BeNull();
        w.Focused.Should().Be(trigger.Node, "the focus goes back to the button");
        trigger = w.Get(Role.Button, "When");
        trigger.Value.Should().Be("16 Jan 2027");
        trigger.Node.TextContent().Should().Be("16 Jan 2027");

        days.Clear();
        w.Key(Key.Enter).Advance(Settle);
        w.Focused.Should().Be(days[19]);
        w.Key(Key.PageDown).Key(Key.Escape).Advance(Settle);
        w.Query(Role.Dialog).Should().BeNull();
        days.Clear();
        w.Key(Key.Enter).Advance(Settle);
        w.Focused.Should().Be(days[19], "it opens on its day again, not where it was left");
        w.Key(Key.Enter).Advance(Settle);
        w.Query(Role.Dialog).Should().BeNull("a press on the chosen day is a pick too");
        day.Value.Should().Be(Jan(16));
    });

    [Fact]
    public void A_date_picker_of_a_range_closes_on_its_second_day_and_forgets_half_of_one() => TestWindow.Run(() =>
    {
        var range = Signal<DayRange?>(null);
        List<Node> days = [];
        DatePicker picker = null!;
        using var w = new TestWindow(() => Picker(picker = new DatePicker(new Calendar(range) { Today = static () => Today, Format = Monday }), days));
        var trigger = w.Get(Role.Button, "When").Node;
        w.Click(trigger).Advance(Settle);
        w.Click(days[7]).Advance(Settle);
        picker.Calendar.IsPicking.Should().BeTrue();
        w.Get(Role.Dialog);
        w.Key(Key.Escape).Advance(Settle);
        w.Get(Role.Dialog);
        w.Key(Key.Enter).Key(Key.Right).Key(Key.Right).Key(Key.Enter).Advance(Settle);
        w.Query(Role.Dialog).Should().BeNull();
        range.Value.Should().Be(new DayRange(Jan(4), Jan(6)));
        trigger.TextContent().Should().Be("4 Jan 2027 – 6 Jan 2027");

        days.Clear();
        w.Click(trigger).Advance(Settle);
        w.Click(days[20]).Click(new Point(590, 490)).Advance(Settle);
        w.Query(Role.Dialog).Should().BeNull();
        picker.Calendar.IsPicking.Should().BeFalse();
        range.Value = new DayRange(Jan(9), Jan(9));
        w.Draw();
        trigger.TextContent().Should().Be("9 Jan 2027");
    });

    [Fact]
    public void A_date_picker_works_in_a_form() => TestWindow.Run(() =>
    {
        var day = Signal<DateOnly?>(null);
        var form = new Form();
        List<Node> days = [];
        using var w = new TestWindow(() =>
        {
            var picker = new DatePicker(new Calendar(day) { Today = static () => Today, Format = Monday });
            return Div().SizeFull().Child(form.Root(Div().FlexCol(), () =>
            {
                var field = new FormField("when") { Required = true, Validate = () => day.Value is null ? "Choose a day" : null };
                return Div().FlexCol().Children(
                    field.Label(Text("Arrival")),
                    field.Control(picker.Trigger(Div().W(200).H(32)).Child(picker.ValueText(Div(), "Pick a day")), () => day.Value),
                    field.ErrorText(Div()),
                    form.SubmitButton(Div().Size(40).Label("Send")));
            }));
        });
        w.Click(w.Get(Role.Button, "Send"));
        var trigger = w.Get(Role.Button, "Arrival");
        trigger.Has(AccessStates.Invalid).Should().BeTrue();
        trigger.Has(AccessStates.Required).Should().BeTrue();
        trigger.Description.Should().Contain("Choose a day");
        w.Focused.Should().Be(trigger.Node);
    });

    [Fact]
    public void A_date_picker_is_for_a_day_or_a_range()
    {
        var act = static () => new DatePicker(new Calendar(new SelectionModel<DateOnly>(SelectionMode.Multiple)));
        act.Should().Throw<ArgumentException>().WithMessage("Iodine: *");
    }

    [Fact]
    public void A_range_of_days_takes_its_ends_in_either_order()
    {
        var range = new DayRange(Jan(12), Jan(5));
        range.Should().Be(new DayRange(Jan(5), Jan(12)));
        (range.First, range.Last, range.Days).Should().Be((Jan(5), Jan(12), 8));
        range.Contains(Jan(5)).Should().BeTrue();
        range.Contains(Jan(12)).Should().BeTrue();
        range.Contains(Jan(13)).Should().BeFalse();
        range.ToString().Should().Contain("2027");
    }
}
