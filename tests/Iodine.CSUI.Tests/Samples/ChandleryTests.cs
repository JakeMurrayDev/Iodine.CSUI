using System.Globalization;

using AwesomeAssertions;

using Iodine.CSUI.Chandlery;
using Iodine.CSUI.Testing;

using Xunit;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The catalogue's acceptance: cards that are used again for other wares while their photos are on the way, arrows that go
/// where they point, filters, and a photo over the window that is never blank and never another ware's.
/// </summary>
public sealed class ChandleryTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Size Desk = new(1180, 780);

    static readonly string[] Looks = [.. Treatments.All.Select(t => t.Name)];

    static readonly IReadOnlyList<Ware> s_wares = new QuayStore(TimeSpan.Zero).Wares;

    static Theme Look(string name) => Treatments.All.Single(t => t.Name == name);

    /// <summary>A store whose photos come when the test says so. Each is of one colour.</summary>
    sealed class Waiting : IStore
    {
        readonly List<Action> _answers = [];

        public IReadOnlyList<Ware> Wares => s_wares;

        public Dictionary<ImageData, (int Ware, int Width)> Made { get; } = [];

        public List<(int Ware, int Width)> Asked { get; } = [];

        public int Waits => _answers.Count;

        public bool Fails { get; set; }

        public Task<ImageData> Fetch(Ware ware, int width, CancellationToken cancel)
        {
            Asked.Add((ware.Id, width));
            var answer = new TaskCompletionSource<ImageData>();
            _answers.Add(() =>
            {
                if (cancel.IsCancellationRequested)
                {
                    answer.TrySetCanceled(cancel);
                }
                else if (Fails)
                {
                    answer.TrySetException(new IOException("No answer"));
                }
                else
                {
                    var image = Plain(ware.Id);
                    Made[image] = (ware.Id, width);
                    answer.TrySetResult(image);
                }
            });
            return answer.Task;
        }

        public void Answer(int at)
        {
            var answer = _answers[at];
            _answers.RemoveAt(at);
            answer();
        }

        static ImageData Plain(int id)
        {
            byte[] pixels = new byte[8 * 6 * 4];
            for (int i = 0; i < pixels.Length; i += 4)
            {
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = ((byte)(90 + id % 40), (byte)(80 + id / 40 % 40), 70, 255);
            }

            return ImageData.FromRgba(8, 6, pixels, premultiplied: true);
        }
    }

    sealed class Session : IDisposable
    {
        public Session(string look = "Daylight", Size? size = null, TextDirection direction = TextDirection.LeftToRight, float scale = 1, IStore? store = null)
        {
            Store = store as Waiting ?? new Waiting();
            App = new ChandleryApp(store ?? Store);
            App.Treatment.Value = Look(look);
            W = new TestWindow(() => direction == TextDirection.RightToLeft ? Provide(ReadingDirection, direction, App.Build) : App.Build(), size ?? Desk, scale);
            W.Window.Announced += (words, _) => Said.Add(words);
            Land();
        }

        public Waiting Store { get; }

        public ChandleryApp App { get; }

        public TestWindow W { get; }

        public List<string> Said { get; } = [];

        public Node View => App.Grid.Node;

        public AccessNode? Dialog => W.Query(Role.Dialog);

        /// <summary>Every photo asked for comes, and those that ask for too.</summary>
        public Session Answer()
        {
            for (int i = 0; i < 60 && Store.Waits > 0; i++)
            {
                while (Store.Waits > 0)
                {
                    Store.Answer(0);
                }

                Land();
            }

            Store.Waits.Should().Be(0);
            return this;
        }

        /// <summary>What has been answered reaches the window.</summary>
        public Session Land()
        {
            for (int i = 0; i < 3; i++)
            {
                W.Advance(TimeSpan.FromMilliseconds(1)).Draw();
            }

            W.Window.CheckInvariants();
            return this;
        }

        /// <summary>Fades are over.</summary>
        public Session Settle()
        {
            W.Advance(TimeSpan.FromSeconds(1)).Draw().Draw();
            return this;
        }

        /// <summary>The cards on screen, by the ware at their place in the grid.</summary>
        public List<(Ware Ware, AccessNode Card)> Showing()
        {
            var view = View.WindowBounds().Box;
            var all = new List<(Ware, AccessNode)>();
            foreach (var card in W.QueryAll(Role.Option))
            {
                var box = card.Node.WindowBounds().Box;
                if (box.Bottom > view.Y + 1 && box.Y < view.Bottom - 1)
                {
                    int line = App.Grid.IndexAtOffset(box.Y + 1 - view.Y - View.Style.Padding.Top + View.ScrollOffset.Y);
                    var lines = W.QueryAll(Role.Option).Where(c => MathF.Abs(c.Node.WindowBounds().Box.Y - box.Y) < 1).OrderBy(c => c.Node.WindowBounds().Box.X).ToList();
                    int along = lines.FindIndex(c => c.Node == card.Node);
                    all.Add((App.Visible[line + (View.Store.Tree.IsRightToLeft(View.Id) ? lines.Count - 1 - along : along)], card));
                }
            }

            return all;
        }

        /// <summary>Which ware the photo in a node is of, and how wide it was asked for, if there is one.</summary>
        public (int Ware, int Width)? PhotoIn(Node node) => ImageIn(node) is { } image ? Store.Made[image] : null;

        public void Dispose() => W.Dispose();
    }

    static ImageData? ImageIn(Node node)
    {
        if (node.Style.Hidden)
        {
            return null;
        }

        if (node.Store.ContentOf(node.Id) is { Image: { } image })
        {
            return image;
        }

        for (var child = node.FirstChild; child.IsAlive; child = child.NextSibling)
        {
            if (ImageIn(child) is { } below)
            {
                return below;
            }
        }

        return null;
    }

    /// <summary>A ware's name as a screen reader gets it: the space that keeps a size with its unit is like any other.</summary>
    static string Spoken(Ware ware) => ware.Name.Replace('\u00A0', ' ');

    static string Costs(Ware ware) => "€" + ware.Price.ToString("N2", CultureInfo.CurrentCulture);

    /// <summary>Every card on screen says its own ware, and shows its own photo, or none yet.</summary>
    static int ShouldShowItsOwn(Session s, string because)
    {
        var showing = s.Showing();
        showing.Should().NotBeEmpty(because);
        int photos = 0;
        foreach (var (ware, card) in showing)
        {
            card.Name.Should().Contain(Spoken(ware), because).And.Contain(Costs(ware), because).And.Contain(ware.Left == 0 ? "Sold out" : ware.Maker, because);
            card.Name.Contains("In your basket", StringComparison.Ordinal).Should().Be(s.App.Basket.IsSelected(ware.Id), because);
            if (s.PhotoIn(card.Node) is { } photo)
            {
                photo.Should().Be((ware.Id, ChandleryApp.Small), $"{because}: {ware.Name}");
                photos++;
            }
        }

        return photos;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Cards_used_again_never_show_another_wares_name_or_photo(int seed) => TestWindow.Run(() =>
    {
        using var s = new Session();
        var random = new Random(seed);
        var details = new ChangeDetails(ChangeReason.None);
        int photos = 0;
        for (int step = 0; step < 120; step++)
        {
            switch (random.Next(5))
            {
                case 0:
                    s.App.Grid.ScrollToIndex(random.Next(s.App.Visible.Count));
                    break;
                case 1:
                    s.App.Basket.Toggle(s.Showing()[0].Ware.Id, ref details);
                    break;
                default:
                    s.W.Wheel(s.View, random.Next(-900, 1400));
                    break;
            }

            s.W.Draw();
            ShouldShowItsOwn(s, $"step {step}, scrolled");
            for (int answers = random.Next(30); answers > 0 && s.Store.Waits > 0; answers--)
            {
                s.Store.Answer(random.Next(s.Store.Waits));
            }

            s.Land();
            photos += ShouldShowItsOwn(s, $"step {step}, with photos come");
        }

        photos.Should().BeGreaterThan(300);
        s.W.QueryAll(Role.Option).Should().HaveCountLessThan(60, "only the cards that show are made, and a few beside them");
        s.Answer();
        ShouldShowItsOwn(s, "everything has come").Should().Be(s.Showing().Count);
        s.App.Cards.Count.Should().BeLessThanOrEqualTo(240);
    });

    [Fact]
    public void Photos_seen_lately_are_there_at_once_and_old_ones_are_let_go() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.Answer();
        s.W.Wheel(s.View, 1200);
        s.Answer();
        int asked = s.Store.Asked.Count;
        s.W.Wheel(s.View, -1200);
        s.W.Draw();
        ShouldShowItsOwn(s, "back at the start").Should().Be(s.Showing().Count);
        s.Store.Asked.Should().HaveCount(asked);
        for (int i = 0; i < 40; i++)
        {
            s.W.Wheel(s.View, 1200);
            s.Answer();
        }

        s.App.Cards.Count.Should().Be(240);
    });

    public static TheoryData<int, TextDirection> Ways() => new() { { 1180, TextDirection.LeftToRight }, { 1180, TextDirection.RightToLeft }, { 800, TextDirection.LeftToRight }, { 390, TextDirection.RightToLeft } };

    [Theory]
    [MemberData(nameof(Ways))]
    public void The_arrows_go_where_they_point_and_the_card_they_come_to_is_in_view(int width, TextDirection direction) => TestWindow.Run(() =>
    {
        using var s = new Session(size: new Size(width, 780), direction: direction);
        s.Showing()[0].Card.Node.Focus();
        int columns = s.App.Grid.Columns, at = 0, count = s.App.Visible.Count;
        columns.Should().BeGreaterThan(1);
        bool mirrored = direction == TextDirection.RightToLeft;
        var random = new Random(width);
        Key[] keys = [Key.Down, Key.Down, Key.Down, Key.Up, Key.Left, Key.Right, Key.Right, Key.PageDown, Key.End, Key.Home];
        for (int step = 0; step < 250; step++)
        {
            var key = keys[random.Next(step % 40 == 39 ? keys.Length : keys.Length - 2)];
            int to = key switch
            {
                Key.Down => at + columns,
                Key.Up => at - columns,
                Key.Left => at + (mirrored ? 1 : -1),
                Key.Right => at + (mirrored ? -1 : 1),
                Key.Home => 0,
                Key.End => count - 1,
                _ => -2,
            };
            s.W.Key(key).Draw().Draw();
            int now = Focused(s) - 1;
            if (to == -2)
            {
                (now % columns).Should().Be(at % columns, $"step {step}: {key} keeps the column");
                now.Should().BeGreaterThanOrEqualTo(at);
            }
            else
            {
                now.Should().Be(to >= 0 && to < count ? to : at, $"step {step}: {key} from {at}");
            }

            at = now;
            s.W.ShouldShow(s.W.Focused, $"step {step}: {key}");
        }
    });

    static int Focused(Session s) => s.Showing().Single(x => x.Card.Node == s.W.Focused).Ware.Id;

    [Fact]
    public void Filters_leave_what_they_say_and_go_back_to_the_top() => TestWindow.Run(() =>
    {
        using var s = new Session();
        var details = new ChangeDetails(ChangeReason.None);
        foreach (int id in new[] { 3, 40, 41, 900 })
        {
            s.App.Basket.Toggle(id, ref details);
        }

        Func<ChandleryApp, Func<Ware, bool>>[] filters =
        [
            a => { a.Words.Value = " rope "; return static w => w.Name.Contains("rope", StringComparison.OrdinalIgnoreCase); },
            a => { a.Shown.Value.Value = [Kind.Lamp, Kind.Bell]; return static w => w.Kind is Kind.Lamp or Kind.Bell; },
            a => { a.Price = (50, 100); return static w => w.Price is >= 50 and <= 100; },
            a => { a.InStock.Value = true; return static w => w.Left > 0; },
            a => { a.InBasket.Value = true; return static w => w.Id is 3 or 40 or 41 or 900; },
        ];
        for (int set = 1; set < 1 << filters.Length; set++)
        {
            s.App.Clear();
            s.App.Order = (Order)(set % 4);
            s.Land();
            s.App.Filters.Should().Be(0);
            s.App.Grid.ScrollToIndex(2000);
            s.W.Draw();
            s.View.ScrollOffset.Y.Should().BeGreaterThan(1000);
            var tests = filters.Where((_, i) => (set & (1 << i)) != 0).Select(f => f(s.App)).ToList();
            s.Land();
            s.App.Filters.Should().Be(tests.Count);
            s.App.Visible.Select(static w => w.Id).Should().BeEquivalentTo(s_wares.Where(w => tests.TrueForAll(t => t(w))).Select(static w => w.Id));
            (s.App.Order switch
            {
                Order.Cheapest => s.App.Visible.Zip(s.App.Visible.Skip(1), static (a, b) => a.Price <= b.Price),
                Order.Dearest => s.App.Visible.Zip(s.App.Visible.Skip(1), static (a, b) => a.Price >= b.Price),
                Order.Name => s.App.Visible.Zip(s.App.Visible.Skip(1), static (a, b) => string.CompareOrdinal(a.Name, b.Name) <= 0),
                _ => s.App.Visible.Zip(s.App.Visible.Skip(1), static (a, b) => a.Id < b.Id),
            }).Should().NotContain(false);
            s.View.ScrollOffset.Y.Should().Be(0);
            s.W.Get(Role.Status).Name.Should().Be($"{s.App.Visible.Count:N0} of 5,000 wares");
            (s.W.Query(Role.Button, "No ware is like that") is null).Should().BeTrue();
            s.W.QueryAll(Role.Label, "No ware is like that").Count.Should().Be(s.App.Visible.Count == 0 ? 1 : 0);
            if (s.App.Visible.Count > 0)
            {
                ShouldShowItsOwn(s, $"filters {set}");
            }
        }

        s.W.Click(s.W.QueryAll(Role.Button, "Show everything")[0]);
        s.Land();
        s.App.Visible.Should().HaveCount(5000);
    });

    [Fact]
    public void A_photo_opens_on_the_small_one_and_the_arrows_go_through_them_all() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.Answer();
        s.W.Click(s.Showing()[2].Card);
        s.W.Draw();
        var all = s.App.Visible;
        Shows(2, ChandleryApp.Small);
        s.Answer();
        Shows(2, ChandleryApp.Large);
        s.W.Key(Key.Right).Draw();
        Shows(3, ChandleryApp.Large);
        s.W.Key(Key.Left).Key(Key.Left).Draw();
        Shows(1, ChandleryApp.Large);
        s.W.Key(Key.Left).Key(Key.Left).Draw();
        Shows(0, ChandleryApp.Small);
        s.W.Get(Role.Button, "The ware before").Node.IsDisabled.Should().BeTrue();
        for (int i = 1; i <= 90; i++)
        {
            s.W.Click(s.W.Get(Role.Button, "The next ware"));
            s.W.Draw();
            Shows(i, null);
            if (i % 7 == 0)
            {
                s.Answer();
                Shows(i, ChandleryApp.Large);
            }
        }

        s.App.Photos.Count.Should().BeLessThanOrEqualTo(6);
        s.W.Key(Key.Escape);
        s.Settle().Answer();
        s.Dialog.Should().BeNull();
        Focused(s).Should().Be(all[90].Id, "focus goes to the card of the photo that showed last");
        s.W.ShouldShow(s.W.Focused, "it has focus");
        s.W.Key(Key.Enter).Draw();
        Shows(90, null);

        void Shows(int at, int? width)
        {
            s.Dialog!.Name.Should().Be(Spoken(all[at]));
            var picture = s.W.Get(Role.Image, all[at].Name);
            string words = string.Join("\n", s.Dialog!.Below().Select(static n => n.Name));
            words.Should().Contain($"{at + 1:N0} of {all.Count:N0}").And.Contain(Costs(all[at]));
            var photo = s.PhotoIn(picture.Node);
            (photo is null || photo.Value.Ware == all[at].Id).Should().BeTrue($"{photo} is no photo of ware {all[at].Id}");
            if (width is not null)
            {
                photo.Should().Be((all[at].Id, width.Value));
            }
        }
    });

    [Fact]
    public void Taking_wares_out_of_the_basket_while_only_it_shows_keeps_ones_place() => TestWindow.Run(() =>
    {
        using var s = new Session();
        var details = new ChangeDetails(ChangeReason.None);
        foreach (int id in new[] { 3, 40, 41, 900 })
        {
            s.App.Basket.Toggle(id, ref details);
        }

        s.W.Click(s.W.Get(Role.Button, "Basket, 4"));
        s.Land();
        s.App.Visible.Should().HaveCount(4);
        s.W.Click(s.Showing()[1].Card);
        s.W.Draw();
        s.W.Click(s.W.Get(Role.Button, "Take out of the basket"));
        s.W.Draw();
        s.App.Open!.Id.Should().Be(40);
        s.App.Visible.Should().HaveCount(3);
        s.W.Get(Role.Button, "Put in the basket");
        s.W.Key(Key.Right).Draw();
        s.App.Open!.Id.Should().Be(41);
        s.W.Click(s.W.Get(Role.Button, "Take out of the basket"));
        s.W.Key(Key.Escape);
        s.Settle();
        Focused(s).Should().Be(900, "the one that showed has gone, and this one took its place");
        s.W.Key(Key.Enter).Draw();
        s.W.Click(s.W.Get(Role.Button, "Take out of the basket"));
        s.W.Key(Key.Left).Draw();
        s.W.Click(s.W.Get(Role.Button, "Take out of the basket"));
        s.W.Key(Key.Escape);
        s.Settle();
        s.App.Visible.Should().BeEmpty();
        s.W.Get(Role.Label, "No ware is like that");
    });

    [Fact]
    public void A_photo_that_does_not_come_says_so_and_can_be_asked_for_again() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.Store.Fails = true;
        s.Answer();
        s.Showing().Should().AllSatisfy(static x => x.Card.Name.Should().Contain("No photo"));
        s.W.Click(s.Showing()[0].Card);
        s.W.Draw();
        s.Answer();
        s.Store.Fails = false;
        s.W.Click(s.W.Get(Role.Button, "Fetch the photo again"));
        s.Answer();
        s.PhotoIn(s.W.Get(Role.Image).Node).Should().Be((1, ChandleryApp.Large));
        s.W.Query(Role.Button, "Fetch the photo again").Should().BeNull();
    });

    [Fact]
    public void In_a_narrow_window_the_filters_are_in_a_popup_and_are_the_same_ones() => TestWindow.Run(() =>
    {
        using var s = new Session(size: new Size(390, 760));
        s.W.Query(Role.TextField, "Find by name").Should().BeNull();
        s.W.Click(s.W.Get(Role.Button, "Filters"));
        s.Settle();
        s.W.Click(s.W.Get(Role.CheckBox, "Lamps"));
        s.W.Get(Role.TextField, "Find by name").Node.Focus();
        s.W.Type("port").Draw();
        s.App.Visible.Should().OnlyContain(static w => w.Name == "Port lamp").And.NotBeEmpty();
        s.W.Key(Key.Escape);
        s.Settle();
        s.W.Get(Role.Button, "Filters, 2").Node.IsFocused.Should().BeTrue();
        s.W.Resize(new Size(1180, 760));
        s.Land();
        (s.W.Get(Role.CheckBox, "Lamps").States & AccessStates.Checked).Should().Be(AccessStates.Checked);
        s.W.Get(Role.TextField, "Find by name").Value.Should().Be("port");
    });

    [Fact]
    public void The_window_grows_and_shrinks_around_the_card_that_has_focus() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.App.Grid.ScrollToIndex(2500);
        s.W.Draw().Draw();
        s.Showing()[0].Card.Node.Focus();
        s.W.Key(Key.Down).Key(Key.Right).Draw();
        int ware = Focused(s), first = s.Showing()[0].Ware.Id;
        int columns = 0;
        var widths = Enumerable.Range(0, 90).Select(static i => 1400 - i * 12).ToArray();
        foreach (int width in widths.Concat(widths.Reverse()))
        {
            s.W.Resize(new Size(width, 780));
            s.W.Window.CheckInvariants();
            s.W.Focused.IsAlive.Should().BeTrue($"{width} wide");
            s.W.Tree.Focus!.Name.Should().Contain(Spoken(s_wares[ware - 1]), $"{width} wide");
            s.Showing().Take(s.App.Grid.Columns).Select(static x => x.Ware.Id).Should().Contain(first, $"{width} wide");
            ShouldShowItsOwn(s, $"{width} wide");
            columns = Math.Max(columns, s.App.Grid.Columns);
        }

        columns.Should().BeGreaterThan(4);
    });

    public static TheoryData<string, int, bool> Standings()
    {
        var data = new TheoryData<string, int, bool>();
        foreach (string look in Looks)
        {
            foreach (int width in new[] { 1180, 390 })
            {
                data.Add(look, width, false);
                data.Add(look, width, true);
            }
        }

        return data;
    }

    static void Arrange(Session s, bool open)
    {
        var details = new ChangeDetails(ChangeReason.None);
        s.App.Basket.Toggle(2, ref details);
        s.App.Price = (10, 200);
        s.Answer();
        if (open)
        {
            s.App.Look(s.App.Visible[4].Id);
            s.W.Draw();
            s.Answer();
        }

        s.Settle();
    }

    [Theory]
    [MemberData(nameof(Standings))]
    public void Right_to_left_it_is_its_own_mirror_image(string look, int width, bool open) => TestWindow.Run(() =>
    {
        List<(string, Bounds)> Standing(TextDirection direction)
        {
            using var s = new Session(look, new Size(width, 780), direction);
            Arrange(s, open);
            return s.W.Boxes();
        }

        Standing(TextDirection.RightToLeft).ShouldMirror(Standing(TextDirection.LeftToRight), width, $"{look} at {width}");
    });

    [Theory]
    [MemberData(nameof(Standings))]
    public void Every_control_has_a_name_and_room_to_be_pressed(string look, int width, bool open) => TestWindow.Run(() =>
    {
        using var s = new Session(look, new Size(width, 780));
        Arrange(s, open);
        s.W.Controls(atLeast: open ? 4 : 7).ShouldHaveRoom();
        s.W.ShouldFitLargeText(look);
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
            using var s = new Session(look, new Size(width, 780), scale: 2);
            Arrange(s, open);
            s.W.ShouldStandOut(gpu);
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
            static Picture Shown(string first, string? then, bool open)
            {
                using var s = new Session(first);
                Arrange(s, open);
                if (then is not null)
                {
                    s.W.Wheel(s.View, open ? 0 : 900);
                    s.Answer();
                    s.App.Treatment.Value = Look(then);
                    s.W.Draw();
                    s.Answer();
                }

                s.App.Grid.ScrollToIndex(0);
                return s.Settle().Answer().Settle().W.Picture();
            }

            foreach (bool open in new[] { false, true })
            {
                foreach (var (from, to) in new[] { (Looks[0], Looks[1]), (Looks[1], Looks[0]) })
                {
                    var difference = Shown(from, to, open).DifferenceFrom(Shown(to, null, open));
                    difference.Pixels.Should().Be(0, $"the window was {from} and is now {to}, photo open: {open}; what differs is at {difference.Where}, by {difference.Largest}");
                }
            }
        });
    }

    [Fact]
    public void With_less_motion_nothing_moves() => TestWindow.Run(() =>
    {
        bool before = Preferences.ReduceMotion;
        try
        {
            Preferences.ReduceMotion = true;
            using var s = new Session();
            s.Answer();
            Action[] acts = [() => s.W.Wheel(s.View, 700), () => s.W.Click(s.Showing()[8].Card), () => s.W.Key(Key.Right), () => s.W.Key(Key.Escape), () => s.W.Key(Key.PageDown)];
            for (int i = 0; i < acts.Length; i++)
            {
                acts[i]();
                s.W.Draw().Advance(TimeSpan.FromMilliseconds(16)).Advance(TimeSpan.FromMilliseconds(16));
                var soon = s.W.Boxes();
                s.W.Advance(TimeSpan.FromSeconds(1));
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
        for (int i = 0; i < 4; i++)
        {
            s.App.Treatment.Value = Treatments.All[i % 2];
            s.W.Draw();
            s.Answer();
        }

        s.W.ShouldKeepNothing(i => s.App.Treatment.Value = Treatments.All[i % 2]);
    });

    [Fact]
    public void Steady_use_allocates_nothing() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.Answer();
        for (int i = 0; i < 6; i++)
        {
            s.W.Wheel(s.View, 300);
            s.Answer();
        }

        var window = s.W.Window;
        var middle = s.View.WindowBounds().Box is var b ? new Point(b.X + b.Width / 2, b.Y + b.Height / 2) : default;
        Steady("scrolling through photos that are kept", i => window.Dispatch(new ScrollWheelEvent(middle, new Point(0, i % 60 < 30 ? 40 : -40), Precise: true)));
        s.Showing()[0].Card.Node.Focus();
        Steady("the arrows", i => s.W.Key(i % 8 < 4 ? Key.Down : Key.Up));
        Steady("the window going wider and narrower", i => s.W.Resize(new Size(700 + i % 2 * 12, 780)));
        for (int i = 0; i < 4; i++)
        {
            s.App.Treatment.Value = Treatments.All[i % 2];
            s.W.Draw();
            s.Answer();
        }

        Steady("switching the look", i => s.App.Treatment.Value = Treatments.All[i % 2]);
        s.Answer();
        s.App.Look(s.App.Visible[10].Id);
        s.W.Draw();
        s.Answer();
        s.W.Key(Key.Right).Draw();
        s.Answer();
        s.W.Key(Key.Left).Draw();
        s.Settle();
        Steady("going from a photo to the next and back", i => s.W.Key(i % 2 == 0 ? Key.Right : Key.Left));

        void Steady(string what, Action<int> act) => s.W.Invoking(w => w.CheckAllocations(act, steps: 200)).Should().NotThrow(what);
    });
}
