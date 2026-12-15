using AwesomeAssertions;

using Iodine.CSUI.Bridge;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using Xunit;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The dense workspace's acceptance: each test uses two features at once, in the pairs where the second audit found
/// defects. What a look, a width or a direction leaves behind is compared with a window that never had another.
/// </summary>
public sealed class BridgeTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Size Desk = new(1200, 760);

    static readonly string[] Looks = [.. Treatments.All.Select(t => t.Name)];

    static Theme Look(string name) => Treatments.All.Single(t => t.Name == name);

    sealed class Session : IDisposable
    {
        public Session(string look = "Desk", Size? size = null, TextDirection direction = TextDirection.LeftToRight, float scale = 1)
        {
            App = new BridgeApp();
            App.Treatment.Value = Look(look);
            W = new TestWindow(() => direction == TextDirection.RightToLeft ? Provide(ReadingDirection, direction, App.Build) : App.Build(), size ?? Desk, scale);
            W.Window.Keymap = BridgeApp.Keys;
            Pick(4);
        }

        public BridgeApp App { get; }

        public TestWindow W { get; }

        public Node Note => W.Get(Role.TextArea, "Note").Node;

        public Bounds Grid => W.Get(Role.Grid, "Ships").Bounds;

        public void Pick(int id)
        {
            var details = new ChangeDetails(ChangeReason.None);
            App.Selection.Replace(id, ref details);
            W.Draw();
        }

        public void Scroll(float y)
        {
            var rows = App.Rows.Node;
            rows.ScrollOffset = new Point(0, y);
            W.Draw();
        }

        public void OpenCommands()
        {
            W.Key(Key.K, ModifierKeys.Primary);
            W.Get(Role.SearchBox, "Command").Node.IsFocused.Should().BeTrue("the commands are open, ready to be typed into");
        }

        public List<(string Node, Bounds Box)> Boxes()
        {
            var all = new List<(string, Bounds)>();
            Add(W.Window.Root);
            all.Count.Should().BeGreaterThan(50);
            return all;

            void Add(Node node)
            {
                var (box, shown) = (node.WindowBounds().Box, App.Rows.Node.WindowBounds().Box);
                if (node.Style.Hidden || node.Parent == App.Rows.Node && (box.Bottom <= shown.Y || box.Y >= shown.Bottom))
                {
                    return;
                }

                if (box.Width > 0 && box.Height > 0)
                {
                    all.Add(($"{node}", box));
                }

                for (var child = node.FirstChild; child.IsAlive; child = child.NextSibling)
                {
                    Add(child);
                }
            }
        }

        public void Dispose() => W.Dispose();
    }

    static void ShouldStandAs(List<(string Node, Bounds Box)> now, List<(string Node, Bounds Box)> then, string because, float within = 0.01f)
    {
        now.Count.Should().Be(then.Count, because);
        for (int i = 0; i < now.Count; i++)
        {
            var (a, b) = (now[i].Box, then[i].Box);
            float off = MathF.Max(MathF.Max(MathF.Abs(a.X - b.X), MathF.Abs(a.Y - b.Y)), MathF.Max(MathF.Abs(a.Width - b.Width), MathF.Abs(a.Height - b.Height)));
            if (off > within)
            {
                a.Should().Be(b, $"{because}: box {i}, {now[i].Node}");
            }
        }
    }

    public static TheoryData<string, string> Switches()
    {
        var data = new TheoryData<string, string>();
        foreach (string from in Looks)
        {
            foreach (string to in Looks.Where(to => to != from))
            {
                data.Add(from, to);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Switches))]
    public void A_look_switched_to_is_the_look_started_in_to_the_pixel(string from, string to)
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        TestWindow.Run(() =>
        {
            static Picture Shown(string first, string? then)
            {
                using var s = new Session(first);
                s.Pick(40);
                s.Scroll(3000);
                s.App.Rows.ScrollToIndex(30, ScrollAlign.Start);
                s.W.Draw().Hover(new Point(600, 300));
                s.OpenCommands();
                if (then is not null)
                {
                    s.W.Advance(TimeSpan.FromMilliseconds(30));
                    s.App.Treatment.Value = Look(then);
                    s.W.Draw();
                    s.App.Rows.ScrollToIndex(30, ScrollAlign.Start);
                }

                s.W.Advance(TimeSpan.FromSeconds(4));
                return s.W.Picture();
            }

            var difference = Shown(from, to).DifferenceFrom(Shown(to, null));
            difference.Pixels.Should().Be(0, $"the window was {from} and is now {to}; what differs is at {difference.Where}, by {difference.Largest}");
        });
    }

    [Fact]
    public void Every_width_keeps_focus_the_selection_the_text_and_the_scroll_and_stands_the_same_both_ways() => TestWindow.Run(() =>
    {
        using var s = new Session(size: new Size(1600, 900));
        var note = s.Note;
        note.Focus();
        s.W.Type("Tide at six");
        note.Select(2, 6);
        s.Scroll(2000);
        (bool, object, string, bool, float) State() => (note.IsAlive && note.IsFocused, note.Selection, s.App.NoteOf(4).Peek(), s.App.Selection.TryGetFirst(out int picked) && picked == 4, s.App.Rows.Node.ScrollOffset.Y);
        var start = State();
        start.Item1.Should().BeTrue();
        start.Item3.Should().Be("Tide at six");

        var down = new Dictionary<int, List<(string, Bounds)>>();
        for (int width = 1600; width >= 320; width -= 8)
        {
            s.W.Resize(new Size(width, 900));
            State().Should().Be(start, $"the window narrowed to {width}");
            s.App.Rows.Node.WindowBounds().Box.Right.Should().BeLessThan(width);
            down[width] = s.Boxes();
        }

        for (int width = 320; width <= 1600; width += 8)
        {
            s.W.Resize(new Size(width, 900));
            State().Should().Be(start, $"the window widened to {width}");
            ShouldStandAs(s.Boxes(), down[width], $"at {width}, widening and narrowing agree");
        }
    });

    [Fact]
    public void A_handle_drags_its_pane_by_as_much_as_the_pointer_moves_and_the_arrow_keys_move_it_too() => TestWindow.Run(() =>
    {
        using var s = new Session();
        var before = s.Boxes();
        foreach (var (name, width, by) in new[] { ("Filters' width", s.App.Side, 80f), ("Details' width", s.App.Details, -240f) })
        {
            float start = width.Peek(), wider = start + MathF.Abs(by);
            var at = s.W.Get(Role.Slider, name).Bounds;
            var from = new Point(at.X + at.Width / 2, 300);
            s.W.Press(from);
            for (int i = 1; i <= 20; i++)
            {
                s.W.Hover(new Point(from.X + by * i / 20, 300 + i)).Window.CheckInvariants();
            }

            width.Peek().Should().BeApproximately(wider, 0.01f, name);
            s.W.Get(Role.Slider, name).Bounds.X.Should().BeApproximately(at.X + by, 0.01f, name);
            for (int i = 20; i >= 0; i--)
            {
                s.W.Hover(new Point(from.X + by * i / 20, 300));
            }

            s.W.Release();
            width.Peek().Should().Be(start, name);

            s.W.Get(Role.Slider, name).Node.Focus();
            s.W.Key(by > 0 ? Key.Right : Key.Left);
            width.Peek().Should().Be(start + 16, name);
            s.W.Key(by > 0 ? Key.Left : Key.Right);
            width.Peek().Should().Be(start, name);
        }

        ShouldStandAs(s.Boxes(), before, "both panes are back where they were");
    });

    public static TheoryData<string, int> Mirrored()
    {
        var data = new TheoryData<string, int>();
        foreach (string look in Looks)
        {
            data.Add(look, 1200);
            data.Add(look, 420);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Mirrored))]
    public void Right_to_left_it_is_its_own_mirror_image(string look, int width) => TestWindow.Run(() =>
    {
        List<(string, Bounds)> Standing(TextDirection direction)
        {
            using var s = new Session(look, new Size(width, 900), direction);
            return s.Boxes();
        }

        var mirrored = Standing(TextDirection.RightToLeft).ConvertAll(x => (x.Item1, new Bounds(width - x.Item2.Right, x.Item2.Y, x.Item2.Width, x.Item2.Height)));
        ShouldStandAs(mirrored.GetRange(1, mirrored.Count - 1), Standing(TextDirection.LeftToRight) is var plain ? plain.GetRange(1, plain.Count - 1) : [], $"{look} at {width}", within: 0.6f);
    });

    [Fact]
    public void Right_to_left_a_handle_still_follows_the_pointer_and_the_arrows() => TestWindow.Run(() =>
    {
        using var s = new Session(direction: TextDirection.RightToLeft);
        var at = s.W.Get(Role.Slider, "Filters' width").Bounds;
        var from = new Point(at.X + 4, 300);
        s.W.Drag(from, new Point(from.X - 60, 300));
        s.App.Side.Peek().Should().Be(260);
        s.W.Get(Role.Slider, "Filters' width").Bounds.X.Should().BeApproximately(at.X - 60, 0.01f);
        s.W.Get(Role.Slider, "Filters' width").Node.Focus();
        s.W.Key(Key.Right);
        s.App.Side.Peek().Should().Be(244);
    });

    [Fact]
    public void A_command_is_found_by_its_name_and_gives_focus_back() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.Note.Focus();
        s.OpenCommands();
        s.W.Type("tonn").Key(Key.Enter).Advance(TimeSpan.FromSeconds(1));

        s.App.Visible[0].Tons.Should().Be(s.App.Visible.Max(x => x.Tons));
        s.W.Query(Role.Menu, "Commands").Should().BeNull();
        s.OpenCommands();
        s.W.Type("deck").Key(Key.Enter).Advance(TimeSpan.FromSeconds(1));
        s.App.Treatment.Peek().Name.Should().Be("Deck");
        s.W.Get(Role.Button, "Commands").Node.IsFocused.Should().BeTrue();
    });

    [Fact]
    public void Rows_say_the_ship_they_show_after_they_are_used_again() => TestWindow.Run(() =>
    {
        using var s = new Session();
        var random = new Random(5);
        for (int step = 0; step < 60; step++)
        {
            switch (random.Next(4))
            {
                case 0:
                    s.App.Filter.Value = new[] { "", "an", "petrel", "zzz" }[random.Next(4)];
                    break;
                case 1:
                    s.App.Sort.Value = new SortDescriptor(new[] { "name", "state", "berth", "tons" }[random.Next(4)], (SortDirection)random.Next(2));
                    break;
                case 2:
                    s.App.Treatment.Value = Look(Looks[random.Next(Looks.Length)]);
                    break;
                default:
                    s.App.Rows.ScrollToIndex(random.Next(10_000), ScrollAlign.Start);
                    break;
            }

            s.W.Draw();
            s.W.Window.CheckInvariants();
            foreach (var row in s.W.QueryAll(Role.Row).Where(r => r.Children.Any(c => c.Role == Role.RowHeader)))
            {
                string name = row.Children[0].Name;
                var ship = s.App.Visible.Single(x => x.Name == name);
                row.Children[1].Name.Should().Be(ship.State.ToString(), $"step {step}, {name}");
            }
        }
    });

    public static TheoryData<string, int> Shown() => Mirrored();

    [Theory]
    [MemberData(nameof(Shown))]
    public void Every_control_has_a_name_and_room_to_be_pressed(string look, int width) => TestWindow.Run(() =>
    {
        using var s = new Session(look, new Size(width, 900));
        var controls = Controls();
        foreach (var small in controls.Where(n => n.Bounds.Width < 24 || n.Bounds.Height < 24))
        {
            var (x, y) = (small.Bounds.X + small.Bounds.Width / 2, small.Bounds.Y + small.Bounds.Height / 2);
            controls.Where(n => n != small && !Below(n).Contains(small) && !Below(small).Contains(n) && Away(n.Bounds, x, y) < 12)
                .Should().BeEmpty($"{small} is {small.Bounds.Width}×{small.Bounds.Height}, so nothing else may be within 12 px of its middle");
        }

        s.OpenCommands();
        Controls().Count.Should().BeGreaterThan(controls.Count);

        List<AccessNode> Controls()
        {
            var all = Below(s.W.Tree.Root).Where(n => (n.States & AccessStates.Focusable) != 0 && n.Bounds.Height > 0).ToList();
            all.Should().HaveCountGreaterThan(8);
            all.Where(n => string.IsNullOrWhiteSpace(n.Name) && !n.Children.Any(c => c.Role == Role.RowHeader)).Should().BeEmpty("a control says what it is, or its row header does");
            return all;
        }

        static float Away(Bounds box, float x, float y) =>
            MathF.Sqrt(MathF.Pow(MathF.Max(MathF.Max(box.X - x, x - box.Right), 0), 2) + MathF.Pow(MathF.Max(MathF.Max(box.Y - y, y - box.Bottom), 0), 2));
    });

    static IEnumerable<AccessNode> Below(AccessNode node) => node.Children.SelectMany(c => Below(c).Prepend(c));

    [Theory]
    [MemberData(nameof(Shown))]
    public void Text_stands_out_in_every_look_with_the_commands_over_it(string look, int width)
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        TestWindow.Run(() =>
        {
            using var s = new Session(look, new Size(width, 900), scale: 2);
            s.W.CheckContrast();
            s.OpenCommands();
            s.W.Advance(TimeSpan.FromSeconds(1)).CheckContrast();
        });
    }

    [Fact]
    public void With_less_motion_nothing_moves() => TestWindow.Run(() =>
    {
        Preferences.ReduceMotion = true;
        using var s = new Session();
        Action[] acts =
        [
            s.OpenCommands,
            () => s.W.Type("deck"),
            () => s.W.Key(Key.Enter),
            () => s.App.Rows.ScrollToIndex(500, animate: true),
            () => s.W.Get(Role.Grid, "Ships").Node.Focus(),
            () => s.W.Key(Key.PageDown),
        ];
        for (int i = 0; i < acts.Length; i++)
        {
            acts[i]();
            s.W.Draw().Advance(TimeSpan.FromMilliseconds(16)).Advance(TimeSpan.FromMilliseconds(16));
            var soon = s.Boxes();
            s.W.Advance(TimeSpan.FromSeconds(1));
            ShouldStandAs(s.Boxes(), soon, $"act {i}");
        }

        s.App.Treatment.Peek().Name.Should().Be("Deck");
    });

    [Fact]
    public void Steady_use_allocates_nothing() => TestWindow.Run(() =>
    {
        using var s = new Session();
        var window = s.W.Window;
        var grid = s.Grid;
        var middle = new Point(grid.X + 100, grid.Y + 200);
        Steady("pointing at one row, then another", i => window.Dispatch(new MouseMoveEvent(new Point(middle.X, grid.Y + 50 + i % 20 * 25))));
        Steady("scrolling", i => window.Dispatch(new ScrollWheelEvent(middle, new Point(0, i % 200 < 100 ? -24 : 24), Precise: true)));
        Steady("dragging the panes across the table's breakpoint and the details'", i => (s.App.Side.Value, s.App.Details.Value) = (140 + i % 100, 300 + i % 40 * 8));
        Steady("the window crossing the width where the panes stack", i => s.W.Resize(new Size(700 + i % 2 * 120, 760)));
        Steady("switching the look", i => s.App.Treatment.Value = i % 2 == 0 ? Treatments.Night : Treatments.Desk);

        void Steady(string what, Action<int> act) => Allocation.Steady(
            i =>
            {
                act(i);
                window.Draw();
            },
            400,
            200).Should().Be(0, what);
    });
}
