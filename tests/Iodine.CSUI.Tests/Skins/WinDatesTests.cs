using System.Globalization;

using Iodine.CSUI;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

using Calendar = Iodine.Headless.CSUI.Calendar;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The Windows skin's calendar and date picker, driven as a person would. What they pick is the headless calendar's business; these check the
/// look, by WinUI's sizes and colors, and the picker's button and popover.
/// </summary>
public sealed class WinDatesTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly DateOnly Today = new(2027, 1, 13);
    static readonly TimeSpan Settled = TimeSpan.FromSeconds(1);
    static readonly DateTimeFormatInfo Monday = new()
    {
        FirstDayOfWeek = DayOfWeek.Monday, YearMonthPattern = "MMMM yyyy", LongDatePattern = "dddd d MMMM yyyy", ShortDatePattern = "d MMM yyyy",
    };

    static DateOnly Jan(int day) => new(2027, 1, day);

    static Calendar One(Signal<DateOnly?> day) => new(day) { Today = static () => Today, Format = Monday };

    static Calendar Several(Signal<DayRange?> days) => new(days) { Today = static () => Today, Format = Monday };

    static TestWindow Window(Func<Node> build, float width = 800, float height = 600) => new(() =>
        Win.Root(Div().SizeFull().FlexCol().ItemsStart().Gap(8).P(8)).Child(build()), new Size(width, height));

    static AccessNode Cell(TestWindow w, DateOnly day) =>
        w.QueryAll(Role.Cell).Single(c => c.Name!.StartsWith(day.ToString("dddd d MMMM yyyy", CultureInfo.InvariantCulture), StringComparison.Ordinal));

    static void Light()
    {
        Win.UseThemes(Rgba.Hex(0x0078D4));
        Themes.Mode = ThemeMode.Light;
    }

    [Fact]
    public void A_day_is_a_circle_of_40_pixels_with_a_pixel_around_it() => TestWindow.Run(() =>
    {
        using var w = Window(static () => Win.CalendarView(One(Signal<DateOnly?>(null))));
        w.Draw();
        Bounds first = Cell(w, new DateOnly(2026, 12, 28)).Bounds, next = Cell(w, new DateOnly(2026, 12, 29)).Bounds, under = Cell(w, Jan(4)).Bounds;
        (first.Width, first.Height).Should().Be((40, 40));
        (next.X - first.X, under.Y - first.Y).Should().Be((42, 42));
        w.QueryAll(Role.Cell).Should().HaveCount(42);
    });

    [Fact]
    public void Today_is_filled_and_a_chosen_day_has_a_ring() => TestWindow.Run(() =>
    {
        Light();
        var day = Signal<DateOnly?>(Jan(20));
        using var w = Window(() => Win.CalendarView(One(day)));
        var accent = Themes.App.Accent;
        Cell(w, Today).Node.Style.Background.Should().Be(accent);
        Cell(w, Jan(20)).Node.Style.Background.IsTransparent.Should().BeTrue();
        Cell(w, Jan(20)).Node.Style.BorderColor.Should().Be(accent);
        Cell(w, Jan(21)).Node.Style.BorderColor.IsTransparent.Should().BeTrue();
        w.Click(Cell(w, Jan(21)));
        day.Value.Should().Be(Jan(21));
        w.Hover(new Point(1, 1));
        Cell(w, Jan(20)).Node.Style.BorderColor.IsTransparent.Should().BeTrue();
        Cell(w, Jan(21)).Node.Style.BorderColor.Should().Be(accent);
    });

    [Fact]
    public void A_day_that_cannot_be_picked_is_struck_through_and_one_out_of_bounds_is_grayed() => TestWindow.Run(() =>
    {
        Light();
        using var w = Window(static () => Win.CalendarView(new Calendar(Signal<DateOnly?>(null))
        {
            Today = static () => Today, Format = Monday, Min = static () => Jan(5), Unavailable = static d => d.Day == 20 ? "Closed" : null,
        }));
        w.Draw();
        Strikes(Jan(20)).Should().Be(1);
        Strikes(Jan(21)).Should().Be(0);
        Strikes(Jan(4)).Should().Be(0);
        Cell(w, Jan(20)).Node.Style.TextColor.Should().Be(Themes.App.Text);
        Cell(w, Jan(4)).Node.Style.TextColor.Should().Be(Themes.App.TextDisabled);

        int Strikes(DateOnly day)
        {
            var node = Cell(w, day).Node;
            int found = 0;
            for (int i = node.Store.Tree.FirstChild(node.Id); i != 0; i = node.Store.Tree.NextSibling(i))
            {
                var child = node.Store.NodeOf(i);
                if (child.Style is { Position: Position.Absolute, Hidden: false })
                {
                    child.WindowBounds().Box.Width.Should().BeGreaterThan(16);
                    found++;
                }
            }

            return found;
        }
    });

    [Fact]
    public void A_range_has_a_band_behind_it_that_follows_the_pointer_until_it_is_picked() => TestWindow.Run(() =>
    {
        var days = Signal<DayRange?>(null);
        using var w = Window(() => Win.CalendarView(Several(days)));
        w.Draw();
        Bands().Should().BeEmpty();
        w.Click(Cell(w, Jan(7)));
        days.Value.Should().BeNull("the other end is still to come");
        w.Hover(Cell(w, Jan(19)));
        w.Draw();
        Bands().Should().Equal((Cell(w, Jan(7)).Bounds.X, Cell(w, Jan(10)).Bounds.Right), (Cell(w, Jan(11)).Bounds.X, Cell(w, Jan(17)).Bounds.Right), (Cell(w, Jan(18)).Bounds.X, Cell(w, Jan(19)).Bounds.Right));
        w.Click(Cell(w, Jan(8)));
        days.Value.Should().Be(new DayRange(Jan(7), Jan(8)));
        w.Draw();
        Bands().Should().Equal((Cell(w, Jan(7)).Bounds.X, Cell(w, Jan(8)).Bounds.Right));

        List<(float, float)> Bands()
        {
            var bands = new List<(float, float)>();
            foreach (var row in w.QueryAll(Role.Row))
            {
                var node = row.Node;
                int first = node.Store.Tree.FirstChild(node.Id);
                if (first != 0 && node.Store.NodeOf(first) is var band && band.Style is { Position: Position.Absolute, Hidden: false })
                {
                    var box = band.WindowBounds().Box;
                    bands.Add((MathF.Round(box.X, 2), MathF.Round(box.Right, 2)));
                }
            }

            return bands;
        }
    });

    [Fact]
    public void The_title_goes_out_to_the_months_and_the_years_and_a_press_comes_back_in() => TestWindow.Run(() =>
    {
        using var w = Window(static () => Win.CalendarView(One(Signal<DateOnly?>(null))));
        w.Click(w.Get(Role.Button, "January 2027")).Advance(Settled);
        w.QueryAll(Role.Cell).Should().HaveCount(16);
        w.Click(w.Get(Role.Button, "2027")).Advance(Settled);
        w.Click(w.Get(Role.Cell, "2029")).Advance(Settled);
        w.Click(w.Get(Role.Cell, "March 2029")).Advance(Settled);
        w.Get(Role.Button, "March 2029").Should().NotBeNull();
        w.QueryAll(Role.Cell).Should().HaveCount(42);
    });

    [Fact]
    public void Zooming_keeps_the_calendars_size() => TestWindow.Run(() =>
    {
        Node view = default;
        using var w = Window(() => view = Win.CalendarView(One(Signal<DateOnly?>(null))));
        w.Draw();
        var before = view.WindowBounds().Box;
        w.Click(w.Get(Role.Button, "January 2027")).Advance(Settled);
        var after = view.WindowBounds().Box;
        after.Width.Should().Be(before.Width);
        after.Height.Should().BeApproximately(before.Height, 1);
    });

    [Fact]
    public void Week_numbers_stand_before_the_weeks_and_are_no_cells() => TestWindow.Run(() =>
    {
        using var w = Window(static () => Win.CalendarView(One(Signal<DateOnly?>(null)), weekNumbers: true));
        w.Draw();
        w.QueryAll(Role.Cell).Should().HaveCount(42);
        w.Get(Role.ColumnHeader, "Monday").Bounds.X.Should().Be(Cell(w, Jan(4)).Bounds.X);
        Cell(w, Jan(4)).Bounds.X.Should().BeGreaterThan(40);
    });

    [Fact]
    public void A_picker_says_its_day_and_opens_on_it_and_closes_as_one_is_picked() => TestWindow.Run(() =>
    {
        var day = Signal<DateOnly?>(null);
        using var w = Window(() => Win.CalendarDatePicker(One(day), header: "Arrival"));
        var button = w.Get(Role.Button, "Arrival");
        button.Bounds.Height.Should().Be(32);
        button.Value.Should().Be("Select a date");
        w.Click(button).Advance(Settled);
        w.Tree.Focus!.Name.Should().StartWith("Wednesday 13 January 2027");
        w.Key(Key.Right).Key(Key.Enter).Advance(Settled);
        day.Value.Should().Be(Jan(14));
        w.QueryAll(Role.Cell).Should().BeEmpty();
        w.Tree.Focus!.Name.Should().Be("Arrival");
        w.Get(Role.Button, "Arrival").Value.Should().Be("14 Jan 2027");
        w.Key(Key.Enter).Advance(Settled);
        w.Tree.Focus!.Name.Should().StartWith("Thursday 14 January 2027");
        w.Key(Key.Escape).Advance(Settled);
        w.QueryAll(Role.Cell).Should().BeEmpty();
        day.Value.Should().Be(Jan(14));
    });

    [Fact]
    public void A_picker_without_a_header_is_called_a_calendar_until_it_is_named() => TestWindow.Run(() =>
    {
        using var w = Window(static () => Win.CalendarDatePicker(One(Signal<DateOnly?>(Jan(20)))));
        w.Get(Role.Button, "Calendar").Value.Should().Be("20 Jan 2027");
    });

    [Fact]
    public void A_short_window_scrolls_the_calendar_to_the_day_the_keys_go_to() => TestWindow.Run(() =>
    {
        using var w = Window(static () => Win.CalendarDatePicker(One(Signal<DateOnly?>(Jan(1))), header: "Arrival"), height: 260);
        w.Click(w.Get(Role.Button, "Arrival")).Advance(Settled);
        w.Key(Key.Down).Key(Key.Down).Key(Key.Down).Key(Key.Down).Advance(Settled);
        w.Tree.Focus!.Name.Should().StartWith("Friday 29 January 2027");
        w.Tree.Focus!.Bounds.Bottom.Should().BeLessThanOrEqualTo(260);
    });

    [Fact]
    public void A_short_window_opens_the_calendar_scrolled_to_its_day() => TestWindow.Run(() =>
    {
        using var w = Window(static () => Win.CalendarDatePicker(One(Signal<DateOnly?>(Jan(29))), header: "Arrival"), height: 260);
        w.Click(w.Get(Role.Button, "Arrival")).Advance(Settled);
        w.Tree.Focus!.Name.Should().StartWith("Friday 29 January 2027");
        w.Tree.Focus!.Bounds.Bottom.Should().BeLessThanOrEqualTo(260);
    });

    [Fact]
    public void A_picker_of_a_range_stays_open_for_its_second_end_and_closes_from_what_is_beside_it() => TestWindow.Run(() =>
    {
        var days = Signal<DayRange?>(null);
        using var w = Window(() => Win.CalendarDatePicker(Several(days), "Any dates", "Stay", static r => $"{r.Days} days",
            popover => popover.Close(Win.Button("First week")).OnClick(_ => days.Value = new DayRange(Jan(4), Jan(10)))));
        w.Click(w.Get(Role.Button, "Stay")).Advance(Settled);
        w.Click(Cell(w, Jan(20))).Advance(Settled);
        w.Click(Cell(w, Jan(18))).Advance(Settled);
        days.Value.Should().Be(new DayRange(Jan(18), Jan(20)));
        w.QueryAll(Role.Cell).Should().BeEmpty();
        w.Get(Role.Button, "Stay").Value.Should().Be("3 days");
        w.Click(w.Get(Role.Button, "Stay")).Advance(Settled);
        w.Click(w.Get(Role.Button, "First week")).Advance(Settled);
        days.Value.Should().Be(new DayRange(Jan(4), Jan(10)));
        w.QueryAll(Role.Cell).Should().BeEmpty();
    });

    [Fact]
    public void A_disabled_picker_does_not_open() => TestWindow.Run(() =>
    {
        using var w = Window(static () => Win.CalendarDatePicker(new Calendar(Signal<DateOnly?>(null)) { Disabled = static () => true }, header: "Arrival"));
        w.Get(Role.Button, "Arrival").Has(AccessStates.Disabled).Should().BeTrue();
        w.Click(w.Get(Role.Button, "Arrival")).Advance(Settled);
        w.QueryAll(Role.Cell).Should().BeEmpty();
    });

    [Fact]
    public void What_is_invalid_has_its_edge_in_the_color_for_errors() => TestWindow.Run(() =>
    {
        Light();
        var invalid = Signal(false);
        Node view = default;
        using var w = Window(() => Div().FlexCol().ItemsStart().Gap(8).Children(
            Win.CalendarDatePicker(One(Signal<DateOnly?>(null)), header: "Arrival"),
            view = Win.CalendarView(One(Signal<DateOnly?>(null))).State(NodeStates.Invalid, () => invalid.Value)));
        var button = w.Get(Role.Button, "Arrival").Node.State(NodeStates.Invalid, () => invalid.Value);
        view.Style.BorderColor.Should().NotBe(Themes.App.Danger);
        invalid.Value = true;
        w.Draw();
        view.Style.BorderColor.Should().Be(Themes.App.Danger);
        button.Style.BorderColor.Should().Be(Themes.App.Danger);
    });

    [Fact]
    public void Larger_text_makes_the_days_larger() => TestWindow.Run(() =>
    {
        Preferences.TextScale = 2.25f;
        using var w = Window(static () => Win.CalendarView(One(Signal<DateOnly?>(null))), 800, 900);
        w.Draw();
        var cell = Cell(w, Jan(28));
        cell.Bounds.Width.Should().BeApproximately(cell.Bounds.Height, 0.5f).And.BeGreaterThan(60);
    });

    [Theory]
    [InlineData(1f)]
    [InlineData(2.25f)]
    public void A_narrow_window_holds_the_whole_calendar_and_what_is_beside_it(float scale) => TestWindow.Run(() =>
    {
        Preferences.TextScale = scale;
        using var w = Window(static () => Win.CalendarDatePicker(Several(Signal<DayRange?>(null)), header: "Stay",
            beside: static popover => popover.Close(Win.Button("This month"))), 260, 900);
        w.Click(w.Get(Role.Button, "Stay")).Advance(Settled);
        foreach (var node in w.QueryAll(Role.Cell).Append(w.Get(Role.Button, "This month")).Append(w.Get(Role.Button, "Next month")))
        {
            node.Bounds.X.Should().BeGreaterThanOrEqualTo(0, node.Name);
            node.Bounds.Right.Should().BeLessThanOrEqualTo(260, node.Name);
        }

        w.Get(Role.Button, "This month").Bounds.Bottom.Should().BeLessThan(w.Get(Role.Button, "Next month").Bounds.Y);
    });

    [Fact]
    public void A_calendar_in_a_narrow_place_gets_narrower_days_of_the_same_height() => TestWindow.Run(() =>
    {
        using var w = Window(static () => Win.CalendarView(One(Signal<DateOnly?>(null)), weekNumbers: true), width: 240);
        w.Draw();
        w.QueryAll(Role.Cell).Max(static c => c.Bounds.Right).Should().BeLessThan(240 - 8);
        Cell(w, Jan(13)).Bounds.Height.Should().Be(40);
    });

    [Fact]
    public void Turning_moving_pointing_and_picking_allocate_nothing() => TestWindow.Run(() =>
    {
        var days = Signal<DayRange?>(new DayRange(Jan(7), Jan(20)));
        using var w = Window(() => Win.CalendarView(new Calendar(days)
        {
            Today = static () => Today, Format = Monday, Unavailable = static d => d.Day == 23 ? "Closed" : null,
        }, weekNumbers: true));
        w.Click(w.Get(Role.Button, "Next month"));
        var box = Cell(w, new DateOnly(2027, 2, 10)).Bounds;
        var at = new Point(box.X + 20, box.Y + 20);
        w.Click(at);
        w.CheckAllocations(i => w.Hover(new Point(at.X + i % 3 * 42, at.Y + i % 2 * 42)));
        w.CheckAllocations(i => w.Key(i % 2 == 0 ? Key.Right : Key.Left));
        w.CheckAllocations(i => w.Key(i % 2 == 0 ? Key.PageDown : Key.PageUp));
        w.CheckAllocations(i => w.Key(Key.Space));
    });

    [Fact]
    public void Today_shows_on_the_band_of_a_range_in_a_persons_contrast_theme() => TestWindow.Run(() =>
    {
        Preferences.ContrastColors = new ContrastColors
        {
            Background = Rgba.Black, Text = Rgba.White, Highlight = Rgba.Hex(0xD6B4FD), HighlightText = Rgba.Hex(0x2B2B2B),
            Button = Rgba.Black, ButtonText = Rgba.Hex(0xFFEE32), Disabled = Rgba.Hex(0xA6A6A6), Link = Rgba.Hex(0x8080FF),
        };
        Preferences.IncreaseContrast = true;
        Light();
        using var w = Window(static () => Win.CalendarView(Several(Signal<DayRange?>(new DayRange(Jan(7), Jan(20))))));
        w.Draw();
        Cell(w, Jan(12)).Node.Style.Shadows.Count.Should().Be(0);
        Cell(w, Today).Node.Style.Shadows[0].Color.Should().Be(Themes.App.TextOnAccent);
        Cell(w, Jan(7)).Node.Style.Background.Should().Be(Themes.App.Background, "the ends are cut out of the band");
    });

    [Theory]
    [InlineData(ThemeMode.Light)]
    [InlineData(ThemeMode.Dark)]
    public void Every_day_stands_out_for_a_person_who_asks_for_more_contrast(ThemeMode mode) => TestWindow.Run(() =>
    {
        Win.UseThemes(Rgba.Hex(0x0078D4));
        Themes.Mode = mode;
        using var w = Window(static () => Div().FlexCol().ItemsStart().Gap(8).Children(
            Win.CalendarDatePicker(One(Signal<DateOnly?>(Jan(20))), header: "Arrival"),
            Win.CalendarView(Several(Signal<DayRange?>(new DayRange(Jan(7), Jan(27)))), weekNumbers: true),
            Win.CalendarView(One(Signal<DateOnly?>(Today)))), 500, 900);
        w.Draw();
        w.CheckContrast();
        w.ShouldStandOutWhenAsked(gpu);
    });
}
