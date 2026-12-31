using System.Runtime.CompilerServices;

using Iodine.CSUI;
using Iodine.CSUI.Playground;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.Tests.ScreenStackTests;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The Phone sample's Post, which is the iPhone skin's screens put together, used as a person would and by chance.</summary>
public sealed class PostTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Size s_phone = new(402, 874), s_small = new(320, 568);

    static readonly WindowInsets s_bars = new(new Edges(62, 0, 34, 0), 0), s_side = new(new Edges(0, 62, 20, 62), 0), s_pad = new(new Edges(32, 0, 20, 0), 0);

    static TestWindow Open(Post post, Size size, WindowInsets insets, bool mirrored = false, ThemeMode mode = ThemeMode.Light) => Settle(new TestWindow(() =>
    {
        Ios.UseThemes();
        Themes.Mode = mode;
        return Provide(ReadingDirection, mirrored ? TextDirection.RightToLeft : TextDirection.LeftToRight,
            () => Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(Ios.Root(IosScreens.Build(post, static () => { }).SizeFull())));
    }, size, 2).SetInsets(insets));

    static TestWindow Open(Post post) => Open(post, s_phone, s_bars);

    static TestWindow Settle(TestWindow w, int milliseconds = 1200)
    {
        for (int i = 0; i < milliseconds / 16; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(16));
        }

        return w.Draw();
    }

    [Theory]
    [InlineData(1210, 834, 834, 1210)]
    [InlineData(834, 1210, 1210, 834)]
    [InlineData(1210, 834, 500, 834)]
    public void An_iPad_that_turns_with_its_sidebar_open_keeps_its_tabs_in_reach(float width, float height, float then, float high) => TestWindow.Run(() =>
    {
        using var w = Open(new Post(), new(width, height), s_pad);
        Tap(w, Role.Button, IosStrings.Sidebar);
        w.Resize(new(then, high));
        Settle(w);
        Tap(w, Role.Tab, "Settings");
        First(w, Role.Tab, "Settings").States.Should().HaveFlag(AccessStates.Selected);
        int before = w.Host.FramesRequested;
        Settle(w);
        (w.Host.FramesRequested - before).Should().BeLessThan(5, "it is at rest");
    });

    [Theory]
    [InlineData("Boxes", "New Box", Role.AlertDialog)]
    [InlineData("Inbox", "New Letter", Role.Dialog)]
    public void What_is_being_written_goes_on_as_an_iPad_with_its_sidebar_turns(string tab, string button, Role role) => OnPhone(() =>
    {
        var post = new Post();
        using var w = Open(post, new(1210, 834), s_pad);
        Tap(w, Role.Button, IosStrings.Sidebar);
        Tap(w, Role.Tab, tab);
        Tap(w, Role.Button, button);
        w.QueryAll(Role.TextField)[0].Node.Focus();
        w.Type("At");
        w.Resize(new(834, 1210));
        Settle(w);
        w.QueryAll(role).Should().ContainSingle();
        w.Type("tic").Draw();
        w.QueryAll(Role.TextField)[0].Value.Should().Be("Attic");
        w.Key(Key.Enter, role == Role.Dialog ? ModifierKeys.Primary : Modifiers.None);
        Settle(w);
        w.QueryAll(role).Should().BeEmpty();
        post.Boxes.Value.Contains("Attic").Should().Be(role == Role.AlertDialog);
    });

    static AccessNode First(TestWindow w, Role role, string name) => w.QueryAll(role).First(n => n.Name.StartsWith(name, StringComparison.Ordinal));

    static Point Middle(AccessNode node) => new(node.Bounds.X + node.Bounds.Width / 2, node.Bounds.Y + node.Bounds.Height / 2);

    static void Tap(TestWindow w, Role role, string name)
    {
        w.TouchDown(1, Middle(First(w, role, name))).TouchUp(1).Draw();
        Settle(w);
    }

    static void Swipe(TestWindow w, Point from, float x, float y = 0, bool rests = true, int steps = 10)
    {
        w.TouchDown(1, from);
        for (int i = 1; i <= steps + (rests ? 12 : 0); i++)
        {
            float part = Math.Min(1, i / (float)steps);
            w.Advance(TimeSpan.FromMilliseconds(16)).TouchMove(1, new Point(from.X + x * part, from.Y + y * part)).Draw();
        }

        w.TouchUp(1).Draw();
    }

    [Fact]
    public void A_letter_moved_to_a_box_is_there_and_not_in_the_inbox() => OnPhone(() =>
    {
        var post = new Post();
        post.Boxes.Value = ["Theatre"];
        using var w = Open(post);
        Tap(w, Role.ListItem, "Mira");
        Tap(w, Role.Button, "More");
        Tap(w, Role.MenuItem, "Move to Cabin");
        post.Letters.Value.Should().HaveCount(9).And.NotContain(static l => l.Id == 1);
        Tap(w, Role.Tab, "Boxes");
        Tap(w, Role.ListItem, "Cabin");
        w.Tree.All.Should().NotContain(static n => n.Name == "Nothing here yet");
        Tap(w, Role.Button, "Mira");
        Tap(w, Role.Button, "More");
        Tap(w, Role.MenuItem, "Delete");
        w.Tree.All.Should().Contain(static n => n.Name == "Nothing here yet").And.NotContain(static n => n.Name.StartsWith("Mira", StringComparison.Ordinal));
    });

    [Theory]
    [InlineData(ThemeMode.Light, "Inbox")]
    [InlineData(ThemeMode.Dark, "Inbox")]
    [InlineData(ThemeMode.Light, "Boxes")]
    [InlineData(ThemeMode.Dark, "Boxes")]
    [InlineData(ThemeMode.Light, "Settings")]
    [InlineData(ThemeMode.Dark, "Settings")]
    [InlineData(ThemeMode.Light, "New Letter")]
    [InlineData(ThemeMode.Dark, "New Letter")]
    [InlineData(ThemeMode.Light, "Swiped")]
    [InlineData(ThemeMode.Dark, "Swiped")]
    [InlineData(ThemeMode.Light, "Sidebar")]
    [InlineData(ThemeMode.Dark, "Sidebar")]
    public void Its_text_stands_out_for_a_person_who_asks_for_more_contrast(ThemeMode mode, string shows) => OnPhone(() =>
    {
        bool wide = shows == "Sidebar";
        using var w = Open(new Post(), wide ? new(1210, 834) : s_phone, wide ? s_pad : s_bars, mode: mode);
        if (shows == "Swiped")
        {
            Swipe(w, new(300, Middle(First(w, Role.ListItem, "Tomas")).Y), -190);
        }
        else
        {
            Tap(w, shows is "New Letter" or "Sidebar" ? Role.Button : Role.Tab, wide ? IosStrings.Sidebar : shows);
        }

        Settle(w);
        w.ShouldStandOutWhenAsked(gpu);
    });

    [Theory]
    [InlineData(1f)]
    [InlineData(1.35f)]
    [InlineData(1.65f)]
    [InlineData(3.12f)]
    public void Its_bars_stay_in_the_window_and_the_archive_can_be_read_at_every_text_size(float scale) => OnPhone(() =>
    {
        Preferences.TextScale = scale;
        foreach (var (size, insets) in new[] { (s_phone, s_bars), (s_small, new WindowInsets(new Edges(20, 0, 0, 0), 0)), (new Size(874, 402), s_side) })
        {
            using var w = Open(new Post(), size, insets);
            foreach (string tab in (string[])["Inbox", "Boxes", "Settings", "Archive"])
            {
                Tap(w, Role.Tab, tab);
                First(w, Role.Tab, tab).States.Should().HaveFlag(AccessStates.Selected);
                w.QueryAll(Role.Tab).Concat(w.QueryAll(Role.Button).Where(static b => b.Bounds.Y < 100))
                    .Should().OnlyContain(b => b.Bounds.X > -0.5f && b.Bounds.Right < size.Width + 0.5f, "{0} at {1} in {2}", tab, scale, size);
            }

            foreach (var row in w.QueryAll(Role.Option))
            {
                var words = Texts(row.Node).ToArray();
                words.Should().HaveCount(3);
                foreach (var word in words)
                {
                    var (box, within) = (word.WindowBounds().Box, row.Bounds);
                    (box.Y >= within.Y && box.Bottom <= within.Bottom + 0.5f).Should().BeTrue("{0} is in its row, {1}, at {2} in {3}", box, within, scale, size);
                }

                words[0].WindowBounds().Box.Width.Should().BeGreaterThan(80, "a name is read at {0} in {1}", scale, size);
            }
        }
    });

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "HitTest")]
    static extern void HitTest(SignalWindow window, Point p, List<(int Id, int Gen)> path);

    /// <summary>How much of a node is seen, by the opacities around it.</summary>
    static float Seen(Node n)
    {
        float opacity = 1;
        for (; n.IsAlive; n = n.Parent)
        {
            opacity *= n.Style.Hidden ? 0 : n.Store.EffectsRef(n.Id).Opacity;
        }

        return opacity;
    }

    static bool Within(Node n, Func<Node, bool> what)
    {
        while (n.IsAlive && !what(n))
        {
            n = n.Parent;
        }

        return n.IsAlive;
    }

    static readonly Role[] s_pressed = [Role.Button, Role.Tab, Role.ListItem, Role.Option, Role.Switch, Role.MenuItem, Role.TextField];

    /// <summary>What a person could do next, taken by chance.</summary>
    sealed class Walk(TestWindow w, Post post, Random random, bool wide, bool mirrored)
    {
        static readonly (Size Size, WindowInsets Insets)[] s_sizes = [(s_phone, s_bars), (new(874, 402), s_side), (new(834, 1210), s_pad), (new(1210, 834), s_pad), (new(500, 834), s_pad)];

        public const string Goes = "a letter goes";

        int _letters = 900;
        bool _keyboard;
        public Size Size { get; private set; } = s_sizes[wide ? 2 : 0].Size;
        WindowInsets _insets = s_sizes[wide ? 2 : 0].Insets;

        AccessNode? Any(params Role[] roles)
        {
            var all = roles.SelectMany(r => w.QueryAll(r)).Where(n => new Bounds(0, 0, Size.Width, Size.Height).Contains(Middle(n))).ToArray();
            return all.Length == 0 ? null : all[random.Next(all.Length)];
        }

        void Press(Point at) => w.TouchDown(1, at).TouchUp(1).Draw();

        /// <summary>Does one thing, and says what.</summary>
        public string? Step()
        {
            int kind = random.Next(18);
            bool rests = random.Next(2) == 0;
            int steps = random.Next(3, 12);
            switch (kind)
            {
                case <= 4 when Any(s_pressed) is { } node:
                    string says = $"tap{(kind == 4 ? " twice" : "")} {node.Role} {node.Name}";
                    var at = Middle(node);
                    Press(at);
                    if (kind == 4)
                    {
                        Settle(w, random.Next(200));
                        Press(at);
                    }

                    return says;
                case 5 when Any(s_pressed) is { States: var states } node && !states.HasFlag(AccessStates.Disabled):
                    says = $"VoiceOver presses {node.Role} {node.Name}";
                    w.Window.DoAccessAction(node.Node, AccessAction.Click);
                    w.Draw();
                    return says;
                case 6 or 7 when Any(Role.ListItem, Role.Option) is { } row:
                    float x = (random.Next(2) == 0 ? -1 : 1) * random.Next(40, 360);
                    says = $"swipe {row.Name} by {x}";
                    Swipe(w, Middle(row), x, rests: rests, steps: steps);
                    return says;
                case 8 or 9:
                    var from = new Point(random.Next(20, (int)Size.Width - 20), random.Next(100, (int)Size.Height - 80));
                    float y = random.Next(-500, 500);
                    Swipe(w, from, 0, y, rests, steps);
                    return $"drag from {from} by {y}";
                case 10:
                    Swipe(w, new(mirrored ? Size.Width - 5 : 5, 300), (mirrored ? -1 : 1) * random.Next(20, 300), rests: rests, steps: steps);
                    return "swipe back";
                case 11 when w.QueryAll(Role.Image, IosStrings.Reorder) is [_, ..] handles:
                    y = random.Next(-400, 400);
                    Swipe(w, Middle(handles[random.Next(handles.Count)]), 0, y, rests, steps);
                    return $"reorder by {y}";
                case 12:
                    var key = ((Key[])[Key.Escape, Key.Tab, Key.Down, Key.Up])[random.Next(4)];
                    w.Key(key).Draw();
                    return $"key {key}";
                case 13:
                    w.Type("a");
                    return "type";
                case 14:
                    post.Letters.Value = rests ? [new Letter(_letters++, "New", $"Subject {_letters}", "Text", "Now", unread: true), .. post.Letters.Peek()] : [.. post.Letters.Peek().Skip(1)];
                    w.Draw();
                    return rests ? "a letter comes" : Goes;
                case 15:
                    (Size, _insets) = s_sizes[wide ? random.Next(2, 5) : random.Next(2)];
                    _keyboard = false;
                    w.Resize(Size).SetInsets(_insets).Draw();
                    return $"the window is {Size}";
                case 17 when wide && w.QueryAll(Role.Dialog).Count + w.QueryAll(Role.AlertDialog).Count == 0:
                    return TurnsWith(rests ? ("Boxes", "New Box") : ("Inbox", "New Letter"));
                case 16 when random.Next(3) == 0:
                    _keyboard = !_keyboard;
                    w.SetInsets(_insets with { Keyboard = !_keyboard ? 0 : Size.Height > 600 ? 300 : 200 }).Draw();
                    return $"the keyboard is {(_keyboard ? "up" : "down")}";
                default:
                    return null;
            }
        }

        void Turns(int to)
        {
            (Size, _insets) = s_sizes[to];
            _keyboard = false;
            w.Resize(Size).SetInsets(_insets).Draw();
        }

        /// <summary>An iPad on its side, with its sidebar and then something from the page open, is turned upright.</summary>
        string TurnsWith((string Tab, string Button) opens)
        {
            Turns(3);
            Settle(w);
            foreach (var (role, name) in new[] { (Role.Button, IosStrings.Sidebar), (Role.Tab, opens.Tab), (Role.Tab, opens.Tab), (Role.Button, opens.Button) })
            {
                if (w.QueryAll(role).FirstOrDefault(n => n.Name.StartsWith(name, StringComparison.Ordinal)) is { } node && !node.States.HasFlag(AccessStates.Expanded))
                {
                    Press(Middle(node));
                    Settle(w, name == opens.Button ? random.Next(800) : 1200);
                }
            }

            Turns(2);
            return $"the iPad turns with its sidebar and {opens.Button} open";
        }

        /// <summary>What is wrong with a window at rest: what is in reach has to be seen, uncovered and in the window, with nothing behind a dialog.</summary>
        public List<string> Wrong()
        {
            var wrong = new List<string>();
            var tree = w.Tree;
            var over = tree.All.Where(static n => n.Role is Role.Dialog or Role.AlertDialog).Select(static n => n.Node).ToArray();
            if (over.Length == 0 && Everything(w.Window.Root).Any(static n => n.Store.AccessOf(n.Id) is { Role: Role.Dialog or Role.AlertDialog } && Seen(n) > 0.02f))
            {
                wrong.Add("a dialog shows that nobody can get to");
            }

            var path = new List<(int Id, int Gen)>();
            foreach (var node in tree.All.Where(static n => n.Role is Role.Button or Role.Tab or Role.Option or Role.MenuItem or Role.TextField))
            {
                string name = $"{node.Role} {node.Name} at {node.Bounds}";
                if (Seen(node.Node) < 0.02f)
                {
                    wrong.Add(name + " isn't seen");
                }

                if (over.Length > 0 && !over.Any(d => Within(node.Node, n => n == d)))
                {
                    wrong.Add(name + " is behind a dialog");
                }

                if (Within(node.Node, static n => n.Style.Scrolls) || node.States.HasFlag(AccessStates.Disabled))
                {
                    continue;
                }

                HitTest(w.Window, Middle(node), path);
                if (!path.Exists(p => Within(new Node(node.Node.Store, p.Id, p.Gen), n => n == node.Node)))
                {
                    wrong.Add(name + " is covered or outside");
                }
            }

            return wrong;
        }
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Whatever_a_person_does_everything_in_reach_is_seen_and_one_thing_deletes_one_letter(int seed) => OnPhone(() =>
    {
        Preferences.TextScale = seed % 5 == 4 ? 3.1f : 1;
        Preferences.ReduceMotion = seed % 7 == 6;
        var post = new Post();
        bool wide = seed % 2 == 1, mirrored = seed % 3 == 2;
        using var w = Open(post, wide ? new(834, 1210) : s_phone, wide ? s_pad : s_bars, mirrored);
        var random = new Random(seed);
        var walk = new Walk(w, post, random, wide, mirrored);
        var done = new List<string>();
        for (int i = 1; i <= 100; i++)
        {
            int letters = post.Letters.Peek().Count;
            if (walk.Step() is not { } did)
            {
                continue;
            }

            done.Add(did);
            Settle(w, random.Next(480));
            post.Letters.Peek().Count.Should().BeGreaterThanOrEqualTo(letters - (did == Walk.Goes ? 2 : 1), "one thing was done, beside a row that may still slide out: {0}", did);
            if (i % 10 == 0)
            {
                Settle(w, 3200);
                if (w.QueryAll(Role.Menu).Count > 0)
                {
                    w.Key(Key.Escape);
                    Settle(w);
                }

                walk.Wrong().Should().BeEmpty("it is at rest after\n{0}\nin\n{1}", string.Join('\n', done.TakeLast(20)), w.Snapshot());
            }
        }
    });

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(0, 21)];

    static IEnumerable<Node> Everything(Node n)
    {
        yield return n;
        for (var c = n.FirstChild; c.IsAlive; c = c.NextSibling)
        {
            foreach (var within in Everything(c))
            {
                yield return within;
            }
        }
    }

    static IEnumerable<Node> Texts(Node n)
    {
        if ((n.Store.Ui[n.Id].Flags & UiFlags.Text) != 0)
        {
            yield return n;
        }

        for (var c = n.FirstChild; c.IsAlive; c = c.NextSibling)
        {
            foreach (var text in Texts(c))
            {
                yield return text;
            }
        }
    }
}
