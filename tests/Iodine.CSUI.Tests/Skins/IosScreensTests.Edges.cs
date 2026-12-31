using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.Tests.ScreenStackTests;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What an app or a person does at a bad moment: values out of range, two presses on what is going, a window that is narrow or turned, and a list that changes under a finger.</summary>
public partial class IosScreensTests
{
    [Fact]
    public void A_press_on_a_swiped_rows_button_while_the_row_closes_does_nothing_more() => TestWindow.Run(() =>
    {
        using var m = Mail.Open();
        Finger(m.Window, m.At("Ben"), -170, rests: true);
        Settle(m.Window);
        var flag = Middle(m.Window.Get(Role.Button, "Flag"));
        m.Window.TouchDown(1, flag).TouchUp(1).Draw();
        m.Window.Advance(TimeSpan.FromMilliseconds(32)).TouchDown(1, flag).TouchUp(1).Draw();
        Settle(m.Window);
        m.Done.Should().Equal("flag Ben");
    });

    [Fact]
    public void A_row_the_app_takes_away_under_a_finger_leaves_the_others_as_they_were() => TestWindow.Run(() =>
    {
        using var m = Mail.Open();
        Finger(m.Window, m.At("Ben"), -120, lifts: false);
        m.Items.Value = ["Ana", "Cleo"];
        m.Window.Draw().TouchMove(1, new Point(20, 100)).Draw().TouchUp(1).Draw();
        Settle(m.Window);
        m.Done.Should().BeEmpty();
        m.Shows("Delete").Should().BeFalse();
        m.Window.TouchDown(1, m.At("Cleo")).TouchUp(1);
        m.Done.Should().Equal("open Cleo");
    });

    [Fact]
    public void A_button_in_a_sheet_that_goes_is_pressed_once() => OnPhone(() =>
    {
        int sent = 0;
        var open = Signal(true);
        using var w = new TestWindow(() => Ios.Root(Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(Ios.Sheet(open,
            () => Ios.Page(new() { Title = static () => "Letter", Trailing = () => [Ios.BarDone("Send", () => { sent++; open.Value = false; })] }, static () => Tall("Letter"))))), s_phone, 3).SetInsets(s_bars);
        Settle(w);
        var send = Middle(w.Get(Role.Button, "Send"));
        w.TouchDown(1, send).TouchUp(1).Draw();
        w.Advance(TimeSpan.FromMilliseconds(32)).TouchDown(1, send).TouchUp(1).Draw();
        Settle(w);
        sent.Should().Be(1);
    });

    [Fact]
    public void Building_writes_none_of_the_apps_values() => OnPhone(() =>
    {
        int writes = 0;
        var (chosen, detent, open, side) = (Signal(1), Signal(IosDetent.Height(333)), Signal(true), Signal(false));
        using var w = new TestWindow(() =>
        {
            Effect(() => { _ = (chosen.Value, detent.Value, open.Value, side.Value); writes++; });
            return Ios.Root(Div().SizeFull().SafeArea(SafeAreaEdges.None).Children(
                Ios.Tabs(new(chosen, [new(static () => "One", s_dot, static () => Tall("One")), new(static () => "Two", s_dot, static () => Tall("Two"))]) { Sidebar = true, SidebarOpen = side }),
                Ios.Sheet(open, static () => Tall("Sheet"), new() { Detents = [IosDetent.Medium, IosDetent.Large], Detent = detent })));
        }, s_phone, 3).SetInsets(s_bars);
        Settle(w);
        (writes, chosen.Value, detent.Value).Should().Be((1, 1, IosDetent.Height(333)), "even one that fits no detent");
        w.Get(Role.Dialog).Node.FirstChild.WindowBounds().Box.Y.Should().BeApproximately(415, 1, "a sheet with an unknown detent has its smallest");
        open.Value = false;
        chosen.Value = 7;
        Settle(w);
        chosen.Value.Should().Be(0, "a tab that isn't there gives way to the first, as in every tab list");
        w.Get(Role.Tab, "One").States.Should().HaveFlag(AccessStates.Selected);
    });

    [Theory]
    [InlineData(5, false)]
    [InlineData(4, true)]
    public void Tabs_fit_a_window_320_wide(int count, bool search) => OnPhone(() =>
    {
        using var w = new TestWindow(() => Ios.Root(Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(Ios.Tabs(new(Signal(0),
            [.. Enumerable.Range(1, count).Select(static i => new IosTab(() => "Tab " + i, s_dot, () => Tall("Tab " + i)))]) { Search = search ? new(Signal(""), static () => Tall("Found")) : null }))), new(320, 568), 2).SetInsets(new(new Edges(20, 0, 0, 0), 0));
        Settle(w);
        var tabs = w.QueryAll(Role.Tab);
        tabs.Should().HaveCount(count + (search ? 1 : 0));
        float end = 0;
        foreach (var tab in tabs)
        {
            tab.Bounds.X.Should().BeGreaterThanOrEqualTo(end - 0.5f, "none lies over the one before");
            tab.Bounds.Width.Should().BeGreaterThanOrEqualTo(44);
            end = tab.Bounds.Right;
        }

        end.Should().BeLessThanOrEqualTo(320 - 8);
    });

    [Theory]
    [InlineData(320, 568)]
    [InlineData(500, 1100)]
    [InlineData(834, 480)]
    public void A_sheet_stays_in_a_window_of_any_size(float width, float height) => OnPhone(() =>
    {
        using var s = new Sheeted([IosDetent.Height(2000)], new(width, height)).Show();
        var window = new Bounds(0, 0, width, height);
        var box = s.Box;
        (box.X >= 0 && box.Y >= 0 && box.Right <= width && box.Bottom <= height).Should().BeTrue("{0} is in {1}", box, window);
        box.Height.Should().BeGreaterThan(height * 0.7f);
    });

    [Fact]
    public void A_phone_that_turns_keeps_what_was_open() => OnPhone(() =>
    {
        using var s = new Sheeted([IosDetent.Medium, IosDetent.Large]).Show();
        var turned = new WindowInsets(new Edges(0, 62, 20, 62), 0) { CornerRadius = 62 };
        s.Window.Resize(new(874, 402)).SetInsets(turned);
        Settle(s.Window);
        (s.Open.Value, s.Detent.Value).Should().Be((true, IosDetent.Medium));
        (s.Box.Y >= 0 && s.Box.Bottom <= 402).Should().BeTrue("{0}", s.Box);
        var done = s.Window.Get(Role.Button, "Done").Bounds;
        (done.Y >= s.Box.Y && done.Right <= 874 - 62).Should().BeTrue("Done is at {0}, clear of the rounded side", done);
        s.Window.Resize(s_phone).SetInsets(s_bars with { CornerRadius = 62 });
        Settle(s.Window);
        ShouldBeAt(s.Box, 8, 415.03f, 386, 450.97f);
    });

    [Fact]
    public void A_row_that_is_open_as_the_phone_turns_stays_with_its_buttons() => TestWindow.Run(() =>
    {
        using var m = Mail.Open();
        Finger(m.Window, m.At("Ben"), -170, rests: true);
        Settle(m.Window);
        m.Window.Resize(new(874, 402));
        Settle(m.Window);
        m.Window.Get(Role.Button, "Delete").Bounds.Right.Should().BeApproximately(864, 0.5f);
        m.Window.Click(m.At("Ana"));
        Settle(m.Window);
        m.Shows("Delete").Should().BeFalse();
    });

    [Theory]
    [InlineData(58, 0, 1f)]
    [InlineData(68, 40, 1f)]
    [InlineData(92, 50, 1f)]
    [InlineData(200, 50, 3.1f)]
    public void A_high_row_has_the_words_of_its_actions_under_their_pictures(float height, float round, float text) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.IOS;
        Preferences.TextScale = text;
        Node ana = default;
        using var w = new TestWindow(() => Ios.Root(Div().SizeFull().FlexCol().Child(ana = Ios.SwipeActions(Ios.Row("Ana").H(height).FlexNone(), static () => [new("Delete", static () => { }) { Icon = s_dot }, new("Flag", static () => { }) { Icon = s_dot }]))), new(402, 874), 3);
        Finger(w, new(300, height / 2), -160, 0);
        Settle(w);
        var row = ana.WindowBounds().Box;
        var button = w.Get(Role.Button, "Delete");
        var word = button.Node.WindowBounds().Box;
        button.Bounds.Width.Should().BeLessThan(110, "the word doesn't grow with the text");
        if (round == 0)
        {
            word.Height.Should().BeApproximately(50, 0.1f, "no button is higher");
            return;
        }

        var picture = button.Node.FirstChild.WindowBounds().Box;
        var icon = button.Node.FirstChild.FirstChild.WindowBounds().Box;
        picture.Height.Should().BeApproximately(round, 0.7f);
        picture.Width.Should().BeApproximately(round < 50 ? 60 : 50, 0.1f);
        (icon.X + icon.Width / 2).Should().BeApproximately(picture.X + picture.Width / 2, 0.4f);
        (picture.Y - row.Y).Should().BeApproximately(row.Bottom - button.Node.FirstChild.NextSibling.WindowBounds().Box.Bottom, 0.7f, "both together are in the row's middle");
    });

    /// <summary>An inbox whose button pushes a letter, and the letter, whose button deletes it. Both stand in the same place.</summary>
    static (TestWindow Window, ScreenPath<string> Path, List<string> Pressed) InboxAndLetter(bool toolbar)
    {
        var path = new ScreenPath<string>("Inbox");
        List<string> pressed = [];
        var w = Stack(path, s =>
        {
            Func<IReadOnlyList<Node>> one = () => [Ios.BarButton(s == "Inbox" ? "Compose" : "Delete", () =>
            {
                pressed.Add(s == "Inbox" ? "Compose" : "Delete");
                if (s == "Inbox")
                {
                    path.Push("Letter");
                }
            }, s_dot)];
            return Ios.Page(toolbar ? new() { Toolbar = one } : new() { Trailing = one }, () => Div().H(3000).FlexNone().OnClick(_ => pressed.Add("page")).Child(Text("In " + s)));
        });
        Settle(w);
        return (w, path, pressed);
    }

    /// <summary>How much of a button shows, though a screen reader may not be told of it.</summary>
    static float Seen(TestWindow w, string label) => All(w.Window.Root).Where(n => n.Store.AccessOf(n.Id)?.Label == label).Select(n => Drawn(n).Opacity).DefaultIfEmpty(0).Max();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void As_pages_move_a_tap_presses_only_the_button_that_is_seen_there(bool toolbar) => OnPhone(() =>
    {
        for (int ms = 16; ms <= 640; ms += 48)
        {
            foreach (bool back in (bool[])[false, true])
            {
                var (w, path, pressed) = InboxAndLetter(toolbar);
                using var _w = w;
                var at = Middle(w.Get(Role.Button, "Compose"));
                path.Push("Letter");
                if (back)
                {
                    Settle(w);
                    path.Pop();
                }

                w.Draw();
                for (int t = 0; t < ms; t += 16)
                {
                    w.Advance(TimeSpan.FromMilliseconds(16)).Draw();
                }

                var (comes, goes) = back ? ("Compose", "Delete") : ("Delete", "Compose");
                float seen = Seen(w, comes);
                Tap(w, at);
                pressed.Should().Equal(seen >= 0.5f ? [comes] : [], "{0} ms after going {1}, {2} of {3} shows and {4} of {5}", ms, back ? "back" : "on", seen, comes, Seen(w, goes), goes);
            }
        }
    });
}
