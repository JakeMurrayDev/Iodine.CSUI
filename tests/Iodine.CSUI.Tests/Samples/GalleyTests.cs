using AwesomeAssertions;

using Iodine.CSUI.Galley;
using Iodine.CSUI.Testing;

using Xunit;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The cook's tablet's acceptance: a finger put down anywhere and moved any way moves one thing, knobs follow it on a stove
/// that is scaled and leans, the recipe comes up and goes down by it, and words at twice their size still fit.
/// </summary>
public sealed class GalleyTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Size Phone = new(390, 844);

    static readonly string[] Looks = [.. Treatments.All.Select(t => t.Name)];

    static Theme Look(string name) => Treatments.All.Single(t => t.Name == name);

    sealed class Session : IDisposable
    {
        public Session(string look = "Enamel", Size? size = null, TextDirection direction = TextDirection.LeftToRight, float scale = 1, float words = 1, TextSystem? text = null)
        {
            App = new GalleyApp(new Stores());
            App.Treatment.Value = Look(look);
            App.Words.Value = words;
            W = new TestWindow(() => direction == TextDirection.RightToLeft ? Provide(ReadingDirection, direction, App.Build) : App.Build(), size ?? Phone, scale, text) { PointerKind = PointerKind.Touch };
            W.Window.Announced += (text, _) => Said.Add(text);
            Settle();
        }

        public GalleyApp App { get; }

        public TestWindow W { get; }

        public List<string> Said { get; } = [];

        public Stores Stores => App.Stores;

        /// <summary>Slides and fades are over. Time stands still otherwise.</summary>
        public Session Settle()
        {
            for (int i = 0; i < 3; i++)
            {
                W.Advance(TimeSpan.FromMilliseconds(400)).Draw();
            }

            return this;
        }

        /// <summary>A row of the store.</summary>
        public Node Row(string name) => W.Tree.Root.Below().Single(n => n.Role == Role.ListItem && n.Name.StartsWith(name, StringComparison.Ordinal)).Node;

        /// <summary>The page is so far down.</summary>
        public void Scroll(float to)
        {
            W.Window.Dispatch(new ScrollWheelEvent(new Point(App.Page.MiddleInWindow.X, 4), new Point(0, App.Page.ScrollOffset.Y - to), Precise: true));
            Settle();
            App.Page.ScrollOffset.Y.Should().BeApproximately(to, 0.01f);
        }

        /// <summary>A finger goes down, moves in steps, rests, and lifts.</summary>
        public void Finger(Point from, Point by)
        {
            W.Press(from);
            for (int i = 1; i <= 12; i++)
            {
                W.Hover(new Point(from.X + by.X * i / 12, from.Y + by.Y * i / 12));
                W.Draw();
            }

            W.Advance(TimeSpan.FromMilliseconds(120));
            W.Release();
            W.Draw();
        }

        /// <summary>Everything a finger can change, by name.</summary>
        public Dictionary<string, string> State()
        {
            var all = new Dictionary<string, string>
            {
                ["page"] = $"{App.Page.ScrollOffset.Y:0.0}",
                ["strip"] = $"{App.Strip.ScrollOffset.X:0.0}",
                ["look"] = App.Treatment.Value.Name,
                ["words"] = $"{App.Words.Value}",
                ["hangs"] = $"{App.Hangs.Value}",
                ["recipe"] = $"{App.Recipe.Open} {App.Recipe.SnapPoint}",
            };
            foreach (var ring in Stores.Rings)
            {
                all[ring.Name] = $"{ring.Heat.Value}";
            }

            foreach (var boil in Stores.Boils)
            {
                all["boil " + boil.Name] = $"{boil.Runs.Value}";
            }

            foreach (var provision in Stores.Provisions)
            {
                all[provision.Name] = $"{provision.Left.Value} {provision.Wanted.Value}";
            }

            foreach (var step in Stores.Steps)
            {
                all[step.Words] = $"{step.Done.Value}";
            }

            return all;
        }

        public void Dispose() => W.Dispose();
    }

    static List<string> Changed(Dictionary<string, string> before, Dictionary<string, string> after) => [.. before.Where(b => after[b.Key] != b.Value).Select(static b => b.Key)];

    public static TheoryData<string, int, TextDirection, float> Hands()
    {
        var data = new TheoryData<string, int, TextDirection, float>();
        foreach (string look in Looks)
        {
            data.Add(look, 390, TextDirection.LeftToRight, 0);
            data.Add(look, 820, TextDirection.RightToLeft, 7);
            data.Add(look, 390, TextDirection.LeftToRight, -9);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Hands))]
    public void A_finger_put_down_anywhere_moves_one_thing_the_way_it_goes(string look, int width, TextDirection direction, float heel) => TestWindow.Run(() =>
    {
        using var s = new Session(look, new Size(width, 620), direction, words: width == 820 ? 1.5f : 1);
        s.App.Heel.Value = heel;
        s.Settle();
        var page = s.App.Page.WindowBounds().Box;
        int across = 0;
        for (int at = 0; at < 3; at++)
        {
            for (float y = page.Y + 12; y < page.Bottom - 4; y += 31)
            {
                for (float x = 10; x < width; x += 37)
                {
                    float room = s.App.Page.ContentSize.Height - page.Height;
                    s.Scroll(MathF.Round(room * (0.15f + at * 0.35f)));
                    float from = s.App.Page.ScrollOffset.Y;
                    from.Should().BeInRange(1, room - 1);
                    string where = $"from {x}, {y} with the page at {from}";

                    var before = s.State();
                    s.Finger(new Point(x, y), new Point(3, -110));
                    var moved = Changed(before, s.State());
                    moved.Should().Equal(["page"], $"a finger went up {where}");
                    s.App.Page.ScrollOffset.Y.Should().BeApproximately(MathF.Min(room, from + 110), 1, where);
                    s.Scroll(from);
                    s.Settle();

                    foreach (int by in new[] { 110, -110 })
                    {
                        before = s.State();
                        s.Finger(new Point(x, y), new Point(by, 3));
                        s.Settle();
                        moved = Changed(before, s.State());
                        moved.Should().HaveCountLessThanOrEqualTo(1, $"a finger went {by} across {where}: {string.Join(", ", moved)}");
                        moved.Should().NotContain("page", where).And.NotContain("recipe", where);
                        across += moved.Count;
                        s.App.Treatment.Value = Look(look);
                        s.App.Words.Value = width == 820 ? 1.5f : 1;
                        s.App.Hangs.Value = true;
                    }
                }
            }
        }

        across.Should().BeGreaterThan(100, "strips, rows and knobs were under the finger too");
        s.W.Window.CheckInvariants();
    });

    [Theory]
    [InlineData(340, 0f)]
    [InlineData(390, 9f)]
    [InlineData(390, -9f)]
    [InlineData(600, 5f)]
    [InlineData(1100, -4f)]
    public void Knobs_follow_the_finger_on_a_stove_that_is_scaled_and_leans(int width, float heel) => TestWindow.Run(() =>
    {
        foreach (var direction in new[] { TextDirection.LeftToRight, TextDirection.RightToLeft })
        {
            using var s = new Session(size: new Size(width, 1200), direction: direction);
            s.App.Heel.Value = heel;
            s.Settle();
            s.Settle();
            var (cos, sin) = (MathF.Cos(heel * MathF.PI / 180), MathF.Sin(heel * MathF.PI / 180));
            foreach (var ring in s.Stores.Rings)
            {
                var knob = s.W.Get(Role.Slider, ring.Name).Node;
                for (int heat = 9; heat >= 0; heat--)
                {
                    ring.Heat.Value = 0;
                    s.W.Draw();
                    var zero = knob.MiddleInWindow;
                    ring.Heat.Value = 9;
                    s.W.Draw();
                    var nine = knob.MiddleInWindow;
                    float rail = MathF.Sqrt(MathF.Pow(nine.X - zero.X, 2) + MathF.Pow(nine.Y - zero.Y, 2)) * (direction == TextDirection.RightToLeft ? -1 : 1);
                    (nine.X - zero.X).Should().BeApproximately(rail * cos, 0.2f, "the rail leans as the ship does");
                    (nine.Y - zero.Y).Should().BeApproximately(rail * sin, 0.2f, "the rail leans as the ship does");
                    ring.Heat.Value = 5;
                    s.W.Draw();
                    var from = knob.MiddleInWindow;
                    var to = new Point(zero.X + (nine.X - zero.X) * heat / 9, zero.Y + (nine.Y - zero.Y) * heat / 9);
                    if (heat != 5)
                    {
                        s.Finger(from, new Point(to.X - from.X, to.Y - from.Y));
                    }

                    ring.Heat.Value.Should().Be(heat, $"{ring.Name}, {width} wide, leaning {heel}");
                    var middle = knob.MiddleInWindow;
                    (MathF.Abs(middle.X - to.X) + MathF.Abs(middle.Y - to.Y)).Should().BeLessThan(0.6f, "the knob is under the finger");
                }
            }

            s.App.Page.ScrollOffset.Y.Should().Be(0);
        }
    });

    [Fact]
    public void The_stove_fits_its_card_however_it_leans() => TestWindow.Run(() =>
    {
        foreach (float words in new[] { 1f, 2f })
        {
            using var s = new Session(words: words);
            for (int width = 320; width <= 1200; width += 44)
            {
                s.W.Resize(new Size(width, 900));
                foreach (float heel in new[] { -20f, -5, 0, 9 })
                {
                    s.App.Heel.Value = heel;
                    s.Settle();
                    var room = s.App.Stove.Parent.Parent.WindowBounds().Box;
                    var stove = s.App.Stove.WindowBounds().Box;
                    (stove.X >= room.X - 0.5f && stove.Right <= room.Right + 0.5f && stove.Y >= room.Y - 0.5f && stove.Bottom <= room.Bottom + 0.5f)
                        .Should().BeTrue($"{width} wide, leaning {heel}: {stove} in {room}");
                    stove.Width.Should().BeGreaterThan(room.Width * 0.8f, "and is as large as it can be when it leans the most");
                }
            }
        }
    });

    [Fact]
    public void A_row_pushed_far_enough_does_what_it_says_and_one_let_go_sooner_slides_back() => TestWindow.Run(() =>
    {
        foreach (var direction in new[] { TextDirection.LeftToRight, TextDirection.RightToLeft })
        {
            using var s = new Session(direction: direction);
            int sign = direction == TextDirection.RightToLeft ? -1 : 1;
            var cod = s.Stores.Provisions[2];
            var name = s.Row("Salt cod").FirstChild.NextSibling.FirstChild;
            name.ScrollIntoView();
            s.Settle();
            var start = name.MiddleInWindow;
            s.Finger(start, new Point(sign * 80, 0));
            (cod.Left.Value, cod.Wanted.Value).Should().Be((9, false));
            s.Finger(start, new Point(sign * 110, 0));
            (cod.Left.Value, cod.Wanted.Value).Should().Be((8, false));
            s.Settle();
            name.MiddleInWindow.Should().Be(start, "it slid back");
            s.Finger(start, new Point(sign * -110, 0));
            (cod.Left.Value, cod.Wanted.Value).Should().Be((8, true));
            s.Settle();
            s.Finger(start, new Point(sign * -110, 0));
            cod.Wanted.Value.Should().BeFalse();
            s.Settle();
            s.W.Click(s.W.Get(Role.Button, "Use one, Salt cod")).Click(s.W.Get(Role.Button, "Buy, Salt cod"));
            (cod.Left.Value, cod.Wanted.Value).Should().Be((7, true), "what a push does is on a button too");
        }
    });

    [Fact]
    public void The_recipe_is_pulled_up_stops_half_way_and_all_the_way_and_is_pushed_down_again() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.Scroll(200);
        s.Settle();
        s.Finger(new Point(60, 820), new Point(0, -330));
        s.Settle();
        (s.App.Recipe.Open, s.App.Recipe.SnapPoint).Should().Be((true, 0.5f));
        Top().Should().BeApproximately(844 * 0.5f, 1);
        s.App.Page.ScrollOffset.Y.Should().Be(200, "the page behind stays where it was");

        s.Finger(Handle(), new Point(0, -300));
        s.Settle();
        s.App.Recipe.SnapPoint.Should().Be(0.94f);
        Top().Should().BeApproximately(844 * 0.06f, 1);

        s.App.Words.Value = 2;
        s.Settle();
        var inList = new Point(200, 600);
        s.App.Steps.ContentSize.Height.Should().BeGreaterThan(s.App.Steps.Layout.Height + 200);
        s.Finger(inList, new Point(0, -150));
        s.App.Steps.ScrollOffset.Y.Should().BeApproximately(150, 1, "its steps scroll first");
        Top().Should().BeApproximately(844 * 0.06f, 1);
        s.Finger(inList, new Point(0, 150));
        s.App.Steps.ScrollOffset.Y.Should().BeApproximately(0, 1);
        s.Finger(inList, new Point(0, 150));
        s.Settle();
        Top().Should().BeGreaterThan(50, "and with nothing left to scroll the drawer follows the finger");

        s.Finger(Handle(), new Point(0, 700));
        s.Settle();
        s.App.Recipe.Open.Should().BeFalse();
        s.App.Page.ScrollOffset.Y.Should().Be(200);
        Changed(s.State(), s.State()).Should().BeEmpty();

        float Top() => s.W.Get(Role.Dialog).Node.WindowBounds().Box.Y;
        Point Handle() => new(195, Top() + 12);
    });

    /// <summary>All the text a window shows lies inside the window and inside whatever cuts it, and none lies over another.</summary>
    static void ShouldFit(Session s, string because)
    {
        var all = new List<(string Words, Bounds Box, Node Node)>();
        foreach (var text in Words(s.W.Window.Root))
        {
            var box = text.WindowBounds().Box;
            (text.ContentSize.Width <= text.Layout.Width + 0.5f).Should().BeTrue($"{because}: \"{text.Text}\" is {text.ContentSize.Width} wide in {text.Layout.Width}");
            for (var at = text.Parent; at.IsAlive; at = at.Parent)
            {
                if (at == s.App.Strip)
                {
                    break;
                }

                if (at.Style.OverflowX != Overflow.Visible || !at.Parent.IsAlive)
                {
                    var cut = at.WindowBounds().Box;
                    (box.X >= cut.X - 0.5f && box.Right <= cut.Right + 0.5f).Should().BeTrue($"{because}: \"{text.Text}\" at {box} is cut by {cut}");
                }
            }

            all.Add((text.Text, box, text));
        }

        all.Should().HaveCountGreaterThan(20);
        s.App.Page.ContentSize.Width.Should().BeLessThanOrEqualTo(s.App.Page.Layout.Width + 0.5f, because);
        foreach (var (words, box, node) in all)
        {
            foreach (var (other, over, beside) in all)
            {
                if (node != beside && InPage(node) && InPage(beside) && MathF.Min(box.Right, over.Right) - MathF.Max(box.X, over.X) is > 1 && MathF.Min(box.Bottom, over.Bottom) - MathF.Max(box.Y, over.Y) is > 1)
                {
                    throw new InvalidOperationException($"{because}: \"{words}\" at {box} lies over \"{other}\" at {over}");
                }
            }
        }

        static IEnumerable<Node> Words(Node node) => node.Style.Hidden ? []
            : node.ChildNodes.SelectMany(Words).Concat((node.Store.Ui[node.Id].Flags & UiFlags.Text) != 0 && node.Text.Length > 0 ? [node] : []);

        bool InPage(Node n) => s.App.Page.Contains(n) && !s.App.Stove.Contains(n) && !s.App.Strip.Contains(n);
    }

    [Fact]
    public void Words_up_to_twice_their_size_fit_at_every_width() => TestWindow.Run(() =>
    {
        foreach (string look in Looks)
        {
            using var s = new Session(look);
            foreach (float words in new[] { 1f, 1.5f, 2f })
            {
                s.App.Words.Value = words;
                for (int width = 1200; width >= 320; width -= 40)
                {
                    s.W.Resize(new Size(width, 900));
                    s.W.Draw();
                    ShouldFit(s, $"{look}, {width} wide, words ×{words}");
                }
            }
        }
    });

    [Fact]
    public void Everything_to_press_is_as_large_as_a_fingertip() => TestWindow.Run(() =>
    {
        foreach (string look in Looks)
        {
            foreach (bool open in new[] { false, true })
            {
                using var s = new Session(look);
                if (open)
                {
                    s.App.Recipe.Show();
                    s.Settle();
                }

                var controls = s.W.Controls(atLeast: open ? 5 : 12);
                controls.ShouldHaveRoom();
                s.W.ShouldFitLargeText(look);
                foreach (var control in controls.Where(static c => c.Role is Role.Button or Role.RadioButton or Role.Switch))
                {
                    (control.Bounds.Width >= 44 && control.Bounds.Height >= 44).Should().BeTrue($"{look}: {control} is {control.Bounds.Width} × {control.Bounds.Height}");
                }
            }
        }
    });

    [Fact]
    public void Time_is_up_once_and_is_said() => TestWindow.Run(() =>
    {
        using var s = new Session();
        var tea = s.W.Get(Role.Button, "Start, Tea");
        tea.Node.ScrollIntoView();
        s.Settle().W.Click(tea);
        for (int i = 0; i < 250; i++)
        {
            s.App.Tick();
            s.W.Draw();
        }

        s.Said.Should().Equal(["Tea: time is up"]);
        s.W.GetByText("Done");
        s.W.Click(s.W.Get(Role.Button, "Again, Tea"));
        s.W.GetByText("4:00");
        s.W.Get(Role.Button, "Start, Tea");
    });

    public static TheoryData<string, int, bool> Standings()
    {
        var data = new TheoryData<string, int, bool>();
        foreach (string look in Looks)
        {
            foreach (int width in new[] { 820, 390 })
            {
                data.Add(look, width, false);
                data.Add(look, width, true);
            }
        }

        return data;
    }

    static void Arrange(Session s, bool open)
    {
        foreach (var boil in s.Stores.Boils)
        {
            boil.Runs.Value = false;
        }

        s.Stores.Boils[1].Left.Value = 0;
        s.Stores.Provisions[1].Wanted.Value = true;
        if (open)
        {
            s.App.Recipe.Show();
        }

        s.Settle();
    }

    [Theory]
    [MemberData(nameof(Standings))]
    public void Right_to_left_it_is_its_own_mirror_image(string look, int width, bool open) => TestWindow.Run(() =>
    {
        List<(string, Bounds)> Standing(TextDirection direction)
        {
            using var s = new Session(look, new Size(width, 844), direction, words: 1.5f);
            Arrange(s, open);
            return s.W.Boxes();
        }

        Standing(TextDirection.RightToLeft).ShouldMirror(Standing(TextDirection.LeftToRight), width, $"{look} at {width}");
    });

    [Theory]
    [MemberData(nameof(Standings))]
    public void Text_stands_out_in_every_look(string look, int width, bool open)
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        TestWindow.Run(() =>
        {
            using var s = new Session(look, new Size(width, 844), scale: 2);
            Arrange(s, open);
            s.W.ShouldStandOut(gpu);
        });
    }

    /// <summary>
    /// Both windows draw from one text system, so the letters sit in the same places in its atlas. Where they sit can move
    /// a letter on the heeled stove by up to two levels, which is not what this compares.
    /// </summary>
    [Fact]
    public void A_look_switched_to_is_the_look_started_in_to_the_pixel()
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        TestWindow.Run(() =>
        {
            using var text = TextSystem.CreateDefault();
            Picture Shown(string first, string? then, bool open)
            {
                using var s = new Session(first, text: text);
                s.App.Heel.Value = 6;
                Arrange(s, open);
                if (then is not null)
                {
                    s.App.Treatment.Value = Look(then);
                    s.Settle();
                }

                s.W.Draw();
                return s.Settle().Settle().W.Picture();
            }

            foreach (bool open in new[] { false, true })
            {
                foreach (var (from, to) in new[] { (Looks[0], Looks[1]), (Looks[1], Looks[0]) })
                {
                    var difference = Shown(from, to, open).DifferenceFrom(Shown(to, null, open), tolerance: 1);
                    difference.Pixels.Should().Be(0, $"the window was {from} and is now {to}, recipe open: {open}; what differs is at {difference.Where}, by {difference.Largest}");
                }
            }
        });
    }

    [Fact]
    public void With_less_motion_nothing_slides_and_the_stove_goes_where_it_hangs_at_once() => TestWindow.Run(() =>
    {
        bool before = Preferences.ReduceMotion;
        try
        {
            Preferences.ReduceMotion = true;
            using var s = new Session();
            var cod = s.Row("Salt cod");
            cod.ScrollIntoView();
            s.Settle();
            var at = cod.FirstChild.NextSibling.FirstChild.MiddleInWindow;
            Action[] acts = [() => s.App.Heel.Value = 8, () => s.Finger(at, new Point(120, 0)), () => s.App.Recipe.Show(), () => s.App.Recipe.Hide()];
            for (int i = 0; i < acts.Length; i++)
            {
                acts[i]();
                s.W.Draw().Advance(TimeSpan.FromMilliseconds(16)).Advance(TimeSpan.FromMilliseconds(16));
                var soon = s.W.Boxes();
                s.Settle();
                s.W.Boxes().ShouldStandAs(soon, $"act {i}");
            }
        }
        finally
        {
            Preferences.ReduceMotion = before;
        }
    });

    [Fact]
    public void Switching_the_look_for_hours_keeps_nothing() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.W.ShouldKeepNothing(i => s.App.Treatment.Value = Treatments.All[i % 2]);
    });

    [Fact]
    public void Steady_use_allocates_nothing() => TestWindow.Run(() =>
    {
        using var s = new Session();
        var window = s.W.Window;
        var knob = s.W.Get(Role.Slider, "Fore port").Node;
        var strip = s.App.Strip.MiddleInWindow;
        Steady("a knob under a finger", i => Drag(knob.MiddleInWindow, i, new Point(6, 0)));
        Steady("the strip under a finger", i => Drag(strip, i, new Point(-12, 0)));
        Steady("the stove leaning", i => s.App.Heel.Value = i % 20 - 10);
        Steady("words growing", i => s.App.Words.Value = i % 2 == 0 ? 1 : 2);
        s.App.Words.Value = 1;
        s.Settle();
        Steady("the page under a finger", i => Drag(new Point(12, 600), i, new Point(0, i % 24 < 12 ? -9 : 9)));
        var cod = s.Row("Salt cod").FirstChild.NextSibling.FirstChild;
        cod.ScrollIntoView();
        s.Settle();
        var row = cod.MiddleInWindow;
        Steady("a row under a finger", i => Drag(row, i, new Point(7, 0)));
        Steady("switching the look", i => s.App.Treatment.Value = Treatments.All[i % 2]);
        Steady("the window crossing the width where the store goes below", i => s.W.Resize(new Size(660 + i % 2 * 60, 844)));
        s.W.Resize(Phone);
        s.App.Recipe.Show();
        s.Settle();
        Steady("the drawer under a finger", i => Drag(new Point(195, 440), i, new Point(0, 8)));

        void Drag(Point from, int i, Point by)
        {
            int at = i % 12;
            var to = new Point(from.X + by.X * at, from.Y + by.Y * at);
            if (at == 0)
            {
                window.Dispatch(new MouseDownEvent(from, MouseButton.Left, Pointer: PointerKind.Touch));
            }
            else if (at == 11)
            {
                window.Dispatch(new MouseUpEvent(new Point(from.X + by.X, from.Y + by.Y), MouseButton.Left, Pointer: PointerKind.Touch));
            }
            else
            {
                window.Dispatch(new MouseMoveEvent(to, Pointer: PointerKind.Touch));
            }
        }

        void Steady(string what, Action<int> act) => s.W.Invoking(w => w.CheckAllocations(act, steps: 240)).Should().NotThrow(what);
    });
}
