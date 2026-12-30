using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.Tests.ScreenStackTests;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public partial class IosScreensTests
{
    static readonly IosDetent s_low = IosDetent.Height(200);

    /// <summary>A page with a sheet over it, on an iPhone unless given another window.</summary>
    sealed class Sheeted : IDisposable
    {
        public readonly Signal<bool> Open = Signal(false), Locked = Signal(false);
        public readonly Signal<IosDetent> Detent;
        public readonly TestWindow Window;
        public Node Inside;
        public int Asked, Built;

        public Sheeted(IosDetent[] detents, Size? size = null, Func<Node>? content = null)
        {
            Detent = Signal(detents[0]);
            Window = new TestWindow(() => Ios.Root(Div().SizeFull().SafeArea(SafeAreaEdges.None).Children(
                Ios.Page(new() { Title = static () => "Behind" }, static () => Tall("Behind")),
                Ios.Sheet(Open, () =>
                {
                    Built++;
                    return Ios.Page(new() { Title = static () => "Sheet", Trailing = () => [Ios.BarDone("Done", () => Open.Value = false)] }, content ?? (() => Inside = Tall("Sheet")));
                }, new() { Detents = [.. detents], Detent = Detent, Locked = () => Locked.Value, OnLocked = () => Asked++ }))), size ?? s_phone, 3)
                .SetInsets(size is null ? s_bars with { CornerRadius = 62 } : new(new Edges(32, 0, 20, 0), 0));
            Settle(Window);
        }

        public Sheeted Show()
        {
            Open.Value = true;
            Settle(Window);
            return this;
        }

        /// <summary>The sheet's own box, which is the first thing in what the drawer moves.</summary>
        public Bounds Box => Window.Get(Role.Dialog).Node.FirstChild.WindowBounds().Box;

        public void Dispose() => Window.Dispose();
    }

    static void ShouldBeAt(Bounds box, float x, float y, float width, float height)
    {
        (float, float)[] pairs = [(box.X, x), (box.Y, y), (box.Width, width), (box.Height, height)];
        pairs.Should().OnlyContain(static p => Math.Abs(p.Item1 - p.Item2) < 1, $"{box} is at ({x}, {y}), {width} by {height}");
    }

    [Fact]
    public void A_sheet_rests_where_UIKits_does_at_each_detent() => OnPhone(() =>
    {
        using var s = new Sheeted([s_low, IosDetent.Medium, IosDetent.Large]);
        s.Window.Query(Role.Dialog).Should().BeNull();
        s.Show().Window.Get(Role.Dialog).Name.Should().Be("Sheet", "its page's title names it");
        ShouldBeAt(s.Box, 8, 641.31f, 386, 224.69f);
        var done = s.Window.Get(Role.Button, "Done");
        done.Bounds.Should().Be(done.Node.WindowBounds().Box);
        done.Bounds.Y.Should().BeGreaterThan(641, "a screen reader finds it in the sheet");
        s.Detent.Value = IosDetent.Medium;
        Settle(s.Window);
        ShouldBeAt(s.Box, 8, 415.03f, 386, 450.97f);
        s.Detent.Value = IosDetent.Large;
        Settle(s.Window);
        ShouldBeAt(s.Box, 0, 62, 402, 812);
        s.Window.Click(s.Window.Get(Role.Button, IosStrings.Grabber));
        Settle(s.Window);
        s.Detent.Value.Should().Be(s_low, "the grabber goes from the largest to the smallest");
        s.Window.Click(s.Window.Get(Role.Button, IosStrings.Grabber));
        Settle(s.Window);
        s.Detent.Value.Should().Be(IosDetent.Medium);
        s.Built.Should().Be(1);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_sheets_button_is_tapped_by_its_outline_before_the_sheet_has_come_to_rest(bool low) => OnPhone(() =>
    {
        int sent = 0;
        var open = Signal(false);
        using var w = Whole(() => Ios.Sheet(open, () => Ios.Page(new() { Trailing = () => [Ios.BarDone("Send", () => sent++)] }, static () => Tall("Letter")),
            new() { Detents = low ? [IosDetent.Medium, IosDetent.Large] : [IosDetent.Large] }));
        open.Value = true;
        w.Advance(TimeSpan.FromMilliseconds(16)).Draw();
        var send = w.Get(Role.Button, "Send");
        var told = Middle(send);
        Settle(w, 100);
        Tap(w, told);
        (sent, open.Value).Should().Be((0, true), "what is behind it doesn't take a tap meant for the button");
        Settle(w, 320);
        (send.Node.WindowBounds().Box.Y - send.Bounds.Y).Should().BeGreaterThan(5, "it moves still");
        Tap(w, told);
        sent.Should().Be(1);
        Settle(w);
        Tap(w, new(200, 40));
        open.Value.Should().BeFalse("at rest a tap beside it closes it");
    });

    [Fact]
    public void A_finger_takes_a_sheet_from_one_detent_to_the_next_and_out() => OnPhone(() =>
    {
        using var s = new Sheeted([IosDetent.Medium, IosDetent.Large]).Show();
        var content = s.Inside.Layout;
        Finger(s.Window, new(200, 600), 0, -200, lifts: false, rests: true);
        s.Box.Y.Should().BeInRange(214, 230);
        s.Box.X.Should().BeInRange(2, 5, "it widens as it rises");
        s.Inside.Layout.Should().Be(content, "nothing in it is laid out on the way");
        s.Window.TouchUp(1).Draw();
        Settle(s.Window);
        (s.Detent.Value, s.Box.Y).Should().Be((IosDetent.Large, 62));

        Finger(s.Window, new(200, 80), 0, 420, rests: true);
        Settle(s.Window);
        (s.Detent.Value, s.Open.Value).Should().Be((IosDetent.Medium, true));
        Finger(s.Window, new(200, 440), 0, 300, steps: 5);
        Settle(s.Window);
        s.Open.Value.Should().BeFalse();
        s.Window.Query(Role.Dialog).Should().BeNull();
    });

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_sheet_moves_the_same_way_each_time_it_opens(int detents) => OnPhone(() =>
    {
        using var s = new Sheeted(detents == 1 ? [IosDetent.Large] : [IosDetent.Medium, IosDetent.Large]);
        List<Bounds> Way()
        {
            var way = new List<Bounds>();
            void Watch(int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    s.Window.Advance(TimeSpan.FromMilliseconds(16)).Draw();
                    way.Add(s.Window.Query(Role.Dialog) is { } sheet ? sheet.Node.FirstChild.WindowBounds().Box : default);
                }
            }

            s.Open.Value = true;
            Watch(60);
            s.Detent.Value = IosDetent.Large;
            Watch(60);
            s.Open.Value = false;
            Watch(90);
            s.Detent.Value = detents == 1 ? IosDetent.Large : IosDetent.Medium;
            return way;
        }

        var first = Way();
        first.Should().Contain(static b => b.Y == 62);
        Way().Should().Equal(first);
    });

    [Theory]
    [InlineData(100)]
    [InlineData(1000)]
    public void A_sheet_that_opens_again_is_at_the_detent_its_signal_holds(int after) => OnPhone(() =>
    {
        using var s = new Sheeted([IosDetent.Medium, IosDetent.Large]).Show();
        Finger(s.Window, new(200, 600), 0, -300, rests: true);
        Settle(s.Window);
        (s.Detent.Value, s.Box.Y).Should().Be((IosDetent.Large, 62));
        Finger(s.Window, new(200, 80), 0, 500, steps: 4);
        s.Open.Value.Should().BeFalse("it was thrown out");
        Settle(s.Window, after);
        s.Show();
        (s.Detent.Value, s.Box.Y).Should().Be((IosDetent.Large, 62));

        s.Open.Value = false;
        Settle(s.Window);
        s.Detent.Value = IosDetent.Medium;
        s.Show();
        s.Box.Y.Should().BeGreaterThan(400, "it was told so while it was closed");
    });

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void What_a_smaller_sheet_hides_brings_it_up_as_Tab_or_a_screen_reader_comes_to_it(bool tab, bool roomy) => OnPhone(() =>
    {
        using var s = new Sheeted([IosDetent.Medium, IosDetent.Large], roomy ? new Size(1024, 1366) : null, () => Div().FlexCol().Children(
            Ios.Button("First"), Div().H(roomy ? 800 : 500).FlexNone(), Ios.Button("Second"), Div().H(900).FlexNone(), Ios.Button("Third"))).Show();
        void Show(string name)
        {
            if (tab)
            {
                s.Window.Key(Key.Tab);
                s.Window.Focused.Should().Be(s.Window.Get(Role.Button, name).Node);
            }
            else
            {
                s.Window.Do(s.Window.Get(Role.Button, name), AccessAction.ScrollIntoView);
            }

            Settle(s.Window);
        }

        s.Window.Get(Role.Button, "Done").Node.Focus();
        if (tab)
        {
            while (s.Window.Focused != s.Window.Get(Role.Button, "First").Node)
            {
                s.Window.Key(Key.Tab);
            }
        }

        float bottom = (roomy ? 1366 : 874) - 20;
        s.Detent.Value.Should().Be(IosDetent.Medium, "the first shows");
        Show("Second");
        s.Detent.Value.Should().Be(IosDetent.Large);
        s.Window.Get(Role.Button, "Second").Bounds.Bottom.Should().BeLessThanOrEqualTo(bottom);
        Show("Third");
        s.Window.Get(Role.Button, "Third").Bounds.Bottom.Should().BeLessThanOrEqualTo(bottom);
    });

    [Fact]
    public void What_is_in_a_sheet_scrolls_once_it_is_whole_and_lets_go_at_its_top() => OnPhone(() =>
    {
        using var s = new Sheeted([IosDetent.Medium, IosDetent.Large]).Show();
        float At() => s.Inside.WindowBounds().Box.Y - s.Box.Y;
        float top = At();
        Finger(s.Window, new(200, 700), 0, -100, lifts: false, rests: true);
        At().Should().BeApproximately(top, 4, "a smaller sheet grows before it scrolls");
        s.Window.TouchUp(1).Draw();
        Settle(s.Window);
        s.Detent.Value = IosDetent.Large;
        Settle(s.Window);
        top = At();
        Finger(s.Window, new(200, 700), 0, -300, rests: true);
        Settle(s.Window);
        (At() - top).Should().BeInRange(-310, -250);
        s.Box.Y.Should().Be(62);
        Finger(s.Window, new(200, 200), 0, 500, rests: true);
        Settle(s.Window);
        (At() - top, s.Box.Y).Should().Be((0, 62), "a finger that began in the text brings back the text");
        Finger(s.Window, new(200, 200), 0, 300, rests: true);
        Settle(s.Window);
        s.Detent.Value.Should().Be(IosDetent.Medium, "from the top it takes the sheet");
    });

    [Fact]
    public void A_locked_sheet_gives_way_a_little_and_asks() => OnPhone(() =>
    {
        using var s = new Sheeted([IosDetent.Medium]).Show();
        s.Locked.Value = true;
        Finger(s.Window, new(200, 440), 0, 300, lifts: false, rests: true);
        (s.Box.Y - 415).Should().BeInRange(30, 100, "it follows the finger from afar");
        s.Window.TouchUp(1).Draw();
        Settle(s.Window);
        (s.Open.Value, s.Asked).Should().Be((true, 1));
        Finger(s.Window, new(200, 440), 0, -200, lifts: false, rests: true);
        (415 - s.Box.Y).Should().BeInRange(50, 110, "past its largest detent too");
        s.Window.TouchUp(1).Draw();
        Settle(s.Window);
        ShouldBeAt(s.Box, 8, 415.03f, 386, 450.97f);
        s.Window.Key(Key.Escape);
        s.Asked.Should().Be(2);
        s.Window.Click(new Point(200, 200));
        (s.Open.Value, s.Asked).Should().Be((true, 3), "a tap beside it asks too");
        s.Open.Value = false;
        Settle(s.Window);
        s.Window.Query(Role.Dialog).Should().BeNull("the app closes it all the same");
    });

    [Fact]
    public void On_an_iPad_a_sheet_is_a_form_in_the_middle_or_stands_above_the_bottom() => OnPhone(() =>
    {
        using (var form = new Sheeted([IosDetent.Large], new(834, 1210)).Show())
        {
            ShouldBeAt(form.Box, 127, 275, 580, 660);
            form.Window.Query(Role.Button, IosStrings.Grabber).Should().BeNull();
        }

        using var s = new Sheeted([s_low, IosDetent.Medium, IosDetent.Large], new(834, 1210)).Show();
        ShouldBeAt(s.Box, 127, 990, 580, 200);
        s.Detent.Value = IosDetent.Medium;
        Settle(s.Window);
        s.Box.Bottom.Should().BeApproximately(1190, 0.5f);
        s.Box.Height.Should().BeInRange(640, 670);
    });

    [Fact]
    public void A_sheet_rises_with_the_keyboard() => OnPhone(() =>
    {
        using var s = new Sheeted([s_low]).Show();
        s.Window.SetInsets(new(new Edges(62, 0, 34, 0), 300) { CornerRadius = 62 });
        Settle(s.Window);
        s.Box.Y.Should().BeLessThan(874 - 300 - 150, "what is in it is above the keys");
        s.Window.SetInsets(s_bars with { CornerRadius = 62 });
        Settle(s.Window);
        s.Box.Y.Should().BeApproximately(641.31f, 1);
    });

    [Fact]
    public void A_cover_is_the_whole_window_and_only_its_buttons_close_it() => OnPhone(() =>
    {
        var open = Signal(false);
        using var w = new TestWindow(() => Ios.Root(Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(Ios.FullScreenCover(open,
            () => Ios.Page(new() { Title = static () => "Cover", Leading = () => [Ios.BarClose("Close", () => open.Value = false)] }, static () => Tall("Cover"))))), s_phone, 3).SetInsets(s_bars);
        open.Value = true;
        w.Draw().Advance(TimeSpan.FromMilliseconds(16)).Advance(TimeSpan.FromMilliseconds(80)).Draw();
        var cover = w.Get(Role.Dialog, "Cover").Node;
        cover.WindowBounds().Box.Y.Should().BeInRange(50, 860, "it comes up");
        Settle(w);
        ShouldBeAt(cover.WindowBounds().Box, 0, 0, 402, 874);
        Finger(w, new(200, 80), 0, 500);
        Settle(w);
        open.Value.Should().BeTrue();
        cover.WindowBounds().Box.Y.Should().Be(0);
        w.Click(w.Get(Role.Button, "Close"));
        Settle(w);
        w.Query(Role.Dialog).Should().BeNull();
    });

    [Fact]
    public void A_sheet_that_moves_allocates_nothing() => OnPhone(() =>
    {
        using var s = new Sheeted([IosDetent.Medium, IosDetent.Large]).Show();
        bool up = true;
        void Step(int _)
        {
            Finger(s.Window, new(200, 500), 0, up ? -60 : 60, rests: true);
            up = !up;
            Settle(s.Window, 320);
        }

        int n = Allocation.WarmUp(Step, 20);
        long bytes = Allocation.Measure(Step, n, 10);
        bytes.Should().Be(0);
    });
}
