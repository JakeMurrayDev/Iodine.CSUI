using System.Globalization;

using AwesomeAssertions;

using Iodine.CSUI.Testing;
using Iodine.CSUI.TideBoard;

using Xunit;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The dashboard's acceptance: charts and numbers that change ten times a second, for nothing and without moving what is
/// around them, limits that are said once, and the same board at a desk, on a wall and on a phone.
/// </summary>
public sealed class TideBoardTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Size Desk = new(1200, 680);

    static readonly string[] Looks = [.. Treatments.All.Select(t => t.Name)];

    static Theme Look(string name) => Treatments.All.Single(t => t.Name == name);

    sealed class Session : IDisposable
    {
        public Session(string look = "Office", Size? size = null, TextDirection direction = TextDirection.LeftToRight, float scale = 1, double minutes = 0, int hours = 6)
        {
            App.Harbour.Pass(minutes);
            App.Hours.Value = hours;
            App.Treatment.Value = Look(look);
            W = new TestWindow(() => direction == TextDirection.RightToLeft ? Provide(ReadingDirection, direction, App.Build) : App.Build(), size ?? Desk, scale);
            W.Window.Announced += (words, how) => Said.Add((words, how));
            Settle();
        }

        public TideBoardApp App { get; } = new(new Harbour());

        public Harbour Harbour => App.Harbour;

        public TestWindow W { get; }

        public List<(string Words, LiveRegion How)> Said { get; } = [];

        public AccessNode Wind => W.Get(Role.Slider, "Wind and Gusts", exact: false);

        public Node View => W.Get(Role.Region, "Readings").Node;

        public Session Settle()
        {
            W.Draw().Draw();
            W.Window.CheckInvariants();
            return this;
        }

        public void Dispose() => W.Dispose();
    }

    static string Fixed(Gauge gauge, float value) => value.ToString(gauge.Format, CultureInfo.CurrentCulture);

    [Fact]
    public void Every_number_is_the_gauges_own_all_day_long() => TestWindow.Run(() =>
    {
        using var s = new Session();
        for (int i = 0; i < 48; i++)
        {
            s.Harbour.Pass(30.1);
            s.W.Draw();
            foreach (var gauge in s.Harbour.Gauges)
            {
                var card = s.W.Get(Role.Group, gauge == s.Harbour.Gust ? "Wind" : gauge.Name);
                string words = string.Join("\n", card.Below().Select(static n => n.Name));
                words.Should().Contain(Fixed(gauge, gauge.Now));
                if (gauge.Limits.Count > 0)
                {
                    words.Should().Contain(gauge.Over?.Name ?? "Within limits");
                }
            }

            foreach (var basin in s.Harbour.Basins)
            {
                s.W.Get(Role.Meter, basin.Name).Value.Should().Be($"{basin.Taken.Peek()} of {basin.Berths}");
            }

            s.W.Get(Role.Group, "Tide").Below().Select(static n => n.Name).Should().Contain(s.Harbour.NextTurn.High ? "Rising" : "Falling");
        }
    });

    [Fact]
    public void Nothing_moves_as_the_numbers_do() => TestWindow.Run(() =>
    {
        using var s = new Session();
        var standing = Steady();
        for (int i = 0; i < 200; i++)
        {
            s.Harbour.Pass(0.1);
            s.W.Draw();
            Steady().ShouldStandAs(standing, $"tick {i}");
        }

        List<(string, Bounds)> Steady() => s.W.Boxes(static node => $"{node}".StartsWith("text", StringComparison.Ordinal) || node.Style.Position == Position.Absolute)
            .ConvertAll(static x => ("", x.Box));
    });

    [Fact]
    public void Switching_the_look_for_hours_keeps_nothing() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.W.ShouldKeepNothing(i => s.App.Treatment.Value = Treatments.All[i % 2]);
    });

    /// <summary>
    /// Three days, in which each limit is crossed again and again, once every list has grown to what it holds. How far a
    /// check warms up depends on the machine, so one over a short stretch meets a crossing in some runs only.
    /// </summary>
    [Fact]
    public void Crossing_limits_makes_nothing() => TestWindow.Run(() =>
    {
        using var s = new Session(hours: 24);
        s.Said.EnsureCapacity(1000);
        Days(3);
        s.Said.Clear();
        long before = GC.GetAllocatedBytesForCurrentThread();
        Days(3);
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().Be(0);
        s.Said.Should().HaveCountGreaterThan(30);

        void Days(int days)
        {
            for (int minute = 0; minute < days * Harbour.Day; minute++)
            {
                s.Harbour.Pass(1);
                s.W.Window.Draw();
            }
        }
    });

    /// <summary>Ten steps a second, in which every chart, number and trace changes.</summary>
    [Fact]
    public void Time_passing_allocates_nothing_and_leaves_the_letters_in_the_atlas() => TestWindow.Run(() =>
    {
        foreach (string look in Looks)
        {
            using var s = new Session(look, scale: 2, hours: 24);
            for (int i = 0; i < 1500; i++)
            {
                s.Harbour.Pass(1);
                s.W.Draw();
            }

            int emptied = s.W.Window.Text.AtlasGeneration;
            s.W.CheckAllocations(_ => s.Harbour.Pass(0.1), steps: 200);
            var plot = s.Wind.Bounds;
            s.W.CheckAllocations(i =>
            {
                s.Harbour.Pass(0.1);
                s.W.Hover(new Point(plot.X + 20 + i % 60 * 5, plot.Y + 50));
            }, steps: 200);
            s.W.Window.Text.AtlasGeneration.Should().Be(emptied, look);
        }
    });

    [Fact]
    public void A_limit_is_said_once_when_it_is_crossed_and_not_while_the_reading_trembles_about_it() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.Said.Should().BeEmpty("what is already so is no news");
        var expected = new List<(string, LiveRegion)>();
        var was = s.Harbour.Gauges.Select(static g => g.Standing).ToArray();
        for (int i = 0; i < 3 * Harbour.Day; i++)
        {
            s.Harbour.Pass(1);
            s.W.Draw();
            for (int g = 0; g < was.Length; g++)
            {
                var (gauge, now) = (s.Harbour.Gauges[g], s.Harbour.Gauges[g].Standing);
                if (now > was[g])
                {
                    expected.Add(($"{gauge.Name}: {gauge.Over!.Name}", now == Standing.Act ? LiveRegion.Assertive : LiveRegion.Polite));
                }

                was[g] = now;
            }
        }

        s.Said.Should().Equal(expected);
        s.Said.Should().Contain(("Wind: Gale", LiveRegion.Assertive)).And.Contain(("Tide: Shallow at the bar", LiveRegion.Polite));
        foreach (var (words, count) in s.Said.CountBy(static x => x.Words))
        {
            count.Should().BeLessThanOrEqualTo(20, $"three days passed, and nobody listens to \"{words}\" more often than that");
        }
    });

    [Fact]
    public void The_strip_names_what_is_crossed_and_nothing_under_it_moves() => TestWindow.Run(() =>
    {
        using var s = new Session();
        float top = s.W.Get(Role.Group, "Tide").Bounds.Y;
        bool calm = false, crossed = false;
        for (int i = 0; i < Harbour.Day / 5; i++)
        {
            s.Harbour.Pass(5);
            s.W.Draw();
            var over = s.Harbour.Gauges.Where(static g => g.Over is not null).ToList();
            var said = s.W.Get(Role.Group, "Limits crossed").Below().Where(static n => n.Name.Length > 0).Select(static n => n.Name).ToList();
            said.Should().Equal(over.Count == 0 ? ["Every reading is within its limits"] : over.SelectMany(static g => new[] { g.Name, g.Over!.Name }));
            s.W.Get(Role.Group, "Tide").Bounds.Y.Should().Be(top);
            (calm, crossed) = (calm || over.Count == 0, crossed || over.Count > 1);
        }

        (calm, crossed).Should().Be((true, true));
    });

    [Theory]
    [InlineData(TextDirection.LeftToRight)]
    [InlineData(TextDirection.RightToLeft)]
    public void The_pointer_and_the_arrow_keys_read_the_same_minute(TextDirection direction) => TestWindow.Run(() =>
    {
        using var s = new Session(direction: direction, minutes: 100.2);
        var (wind, gust) = (s.Harbour.Wind, s.Harbour.Gust);
        bool mirrored = direction == TextDirection.RightToLeft;
        s.Wind.Value.Should().StartWith("Now, Wind ");
        s.Wind.Node.Focus();
        s.W.Key(Key.Home).Draw();
        Reads(0);
        s.W.Key(mirrored ? Key.Left : Key.Right, Modifiers.Shift).Draw();
        Reads(0.1f);
        for (int i = 0; i < 6; i++)
        {
            s.W.Key(mirrored ? Key.Left : Key.Right);
        }

        s.W.Draw();
        Reads(0.2f);
        s.W.Key(Key.Escape).Draw();
        s.Wind.Value.Should().StartWith("Now, ");

        var box = s.Wind.Bounds;
        s.W.Hover(new Point(mirrored ? box.Right - box.Width * 0.2f : box.X + box.Width * 0.2f, box.Y + 30)).Draw();
        Reads(0.2f);
        s.App.Hours.Value = 24;
        s.W.Draw();
        Reads(0.2f);
        s.W.Hover(new Point(5, 5)).Draw();
        s.Wind.Value.Should().StartWith("Now, ");

        void Reads(float part)
        {
            int span = s.App.Hours.Peek() * 60, minute = (int)Math.Round(s.Harbour.Minute - span * (1 - part));
            s.Wind.Value.Should().Be($"{Harbour.At(minute):HH:mm}, Wind {Fixed(wind, wind.Past[minute])} kn, Gusts {Fixed(gust, gust.Past[minute])} kn");
            s.App.WindPlot.Minute.Should().Be(minute);
        }
    });

    [Fact]
    public void The_figures_are_the_readings_and_follow_the_time() => TestWindow.Run(() =>
    {
        using var s = new Session(minutes: 33);
        s.W.Click(s.W.Get(Role.Button, "Figures")).Draw();
        foreach (int hours in TideBoardApp.Ranges)
        {
            s.App.Hours.Value = hours;
            for (int i = 0; i < 5; i++)
            {
                s.Harbour.Pass(7.3);
                s.W.Draw();
                var rows = s.W.QueryAll(Role.Row).Skip(1).ToList();
                int minute = (int)s.Harbour.Minute, every = hours * 5, past = (Harbour.At(minute).Hour * 60 + Harbour.At(minute).Minute) % every;
                var minutes = Enumerable.Range(0, 12).Select(r => minute - past - r * every).Prepend(minute).Distinct().ToList();
                rows.Should().HaveCount(minutes.Count);
                for (int r = 0; r < rows.Count; r++)
                {
                    rows[r].Below().Where(static n => n.Role is Role.Cell or Role.RowHeader).Select(static n => n.Name).Should()
                        .Equal(s.Harbour.Gauges.Select(g => Fixed(g, g.Past[minutes[r]])).Prepend($"{Harbour.At(minutes[r]):HH:mm}"), $"row {r} of {hours} hours");
                }
            }
        }

        s.W.Click(s.W.Get(Role.Button, "Figures")).Draw();
        s.W.Query(Role.Row).Should().BeNull();
        s.Wind.Value.Should().StartWith("Now, ");
    });

    [Fact]
    public void With_less_motion_the_charts_move_once_a_minute() => TestWindow.Run(() =>
    {
        bool before = Preferences.ReduceMotion;
        try
        {
            foreach (bool less in new[] { false, true })
            {
                Preferences.ReduceMotion = less;
                using var s = new Session();
                var plot = s.Wind.Node.FirstChild;
                int moved = 0;
                var last = Line();
                for (int i = 0; i < 30; i++)
                {
                    s.Harbour.Pass(0.1);
                    s.W.Draw();
                    var now = Line();
                    moved += now == last ? 0 : 1;
                    last = now;
                }

                moved.Should().BeInRange(less ? 3 : 30, less ? 4 : 30, $"less motion: {less}");

                float Line()
                {
                    float sum = 0;
                    var scene = s.W.Window.Scene;
                    for (int i = 0; i < scene.QuadCount; i++)
                    {
                        sum += scene.SortedQuads[i].Shape == QuadShape.LinePiece && scene.SortedQuads[i].Bounds.Y < plot.WindowBounds().Box.Bottom ? scene.SortedQuads[i].Bounds.X : 0;
                    }

                    sum.Should().BeGreaterThan(0);
                    return sum;
                }
            }
        }
        finally
        {
            Preferences.ReduceMotion = before;
        }
    });

    [Fact]
    public void The_clock_passes_a_minute_a_second_until_it_is_paused() => TestWindow.Run(() =>
    {
        using var s = new Session();
        using var time = new Passing(s.App);
        double start = s.Harbour.Minute;
        s.W.Advance(TimeSpan.FromSeconds(2));
        s.Harbour.Minute.Should().BeApproximately(start + 2, 0.11);
        s.W.Click(s.W.Get(Role.Button, "Pause"));
        double at = s.Harbour.Minute;
        s.W.Advance(TimeSpan.FromSeconds(2));
        s.Harbour.Minute.Should().Be(at);
    });

    [Fact]
    public void On_the_wall_all_of_it_shows_at_once() => TestWindow.Run(() =>
    {
        using var s = new Session("Wall", new Size(1920, 1080), minutes: 400);
        for (int i = 0; i < 60; i++)
        {
            s.Harbour.Pass(24);
            s.W.Draw();
            s.View.ContentSize.Height.Should().BeLessThanOrEqualTo(s.View.Layout.Height, "nobody scrolls a wall");
        }
    });

    [Fact]
    public void A_window_of_any_width_holds_the_board_and_keeps_what_is_pointed_at() => TestWindow.Run(() =>
    {
        using var s = new Session(minutes: 500);
        s.Wind.Node.Focus();
        s.W.Key(Key.Home).Key(Key.Right, Modifiers.Shift).Draw();
        string read = s.Wind.Value!;
        for (int width = 1400; width >= 340; width -= 35)
        {
            s.W.Resize(new Size(width, 680));
            s.Settle();
            s.View.ContentSize.Width.Should().BeLessThanOrEqualTo(s.View.Layout.Width + 0.5f, $"{width} wide");
            s.Wind.Node.IsFocused.Should().BeTrue();
            s.Wind.Value.Should().Be(read);
            foreach (var card in s.W.QueryAll(Role.Group))
            {
                foreach (var part in card.Below())
                {
                    (part.Bounds.X >= card.Bounds.X - 0.5f && part.Bounds.Right <= card.Bounds.Right + 0.5f).Should().BeTrue($"{part} is in {card} at {width}");
                }
            }
        }
    });

    public static TheoryData<string, int, bool> Standings()
    {
        var data = new TheoryData<string, int, bool>();
        foreach (string look in Looks)
        {
            foreach (int width in new[] { 1200, 390 })
            {
                data.Add(look, width, false);
                data.Add(look, width, true);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Standings))]
    public void Right_to_left_it_is_its_own_mirror_image(string look, int width, bool figures) => TestWindow.Run(() =>
    {
        List<(string, Bounds)> Standing(TextDirection direction)
        {
            using var s = new Session(look, new Size(width, 680), direction, minutes: 732);
            s.App.Figures.Value = figures;
            s.App.TidePlot.Point(0.3f);
            return s.Settle().W.Boxes();
        }

        Standing(TextDirection.RightToLeft).ShouldMirror(Standing(TextDirection.LeftToRight), width, $"{look} at {width}");
    });

    [Theory]
    [MemberData(nameof(Standings))]
    public void Every_control_has_a_name_and_room_to_be_pressed(string look, int width, bool figures) => TestWindow.Run(() =>
    {
        using var s = new Session(look, new Size(width, 680));
        s.App.Figures.Value = figures;
        s.Settle().W.Controls(atLeast: 7).ShouldHaveRoom();
    });

    [Theory]
    [MemberData(nameof(Standings))]
    public void Text_stands_out_in_every_look(string look, int width, bool figures)
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        TestWindow.Run(() =>
        {
            using var s = new Session(look, new Size(width, 680), scale: 2, minutes: 732, hours: 24);
            s.App.Figures.Value = figures;
            s.Settle().W.CheckContrast();
            s.App.TidePlot.Point(0.3f);
            s.Settle().W.CheckContrast();
        });
    }

    [Fact]
    public void A_look_switched_to_is_the_look_started_in_to_the_pixel()
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        TestWindow.Run(() =>
        {
            static Picture Shown(string first, string? then)
            {
                using var s = new Session(first, minutes: 720);
                s.App.WindPlot.Point(0.4f);
                for (int i = 0; i < 20; i++)
                {
                    if (i == 7 && then is not null)
                    {
                        s.App.Treatment.Value = Look(then);
                    }

                    s.Harbour.Pass(0.1);
                    s.W.Draw();
                }

                s.W.Advance(TimeSpan.FromSeconds(2));
                return s.Settle().W.Picture();
            }

            foreach (var (from, to) in new[] { (Looks[0], Looks[1]), (Looks[1], Looks[0]) })
            {
                var difference = Shown(from, to).DifferenceFrom(Shown(to, null));
                difference.Pixels.Should().Be(0, $"the window was {from} and is now {to}; what differs is at {difference.Where}, by {difference.Largest}");
            }
        });
    }
}
