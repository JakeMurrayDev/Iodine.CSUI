using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.Tests.ScreenStackTests;
using static Iodine.CSUI.UI;

using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Tests;

public partial class IosScreensTests
{
    static readonly WindowInsets s_bars = new(new Edges(62, 0, 34, 0), 0);

    /// <summary>A phone with a stack of screens on it, as high as the window.</summary>
    static TestWindow Stack(ScreenPath<string> path, Func<string, Node> page, bool mirrored = false) =>
        new TestWindow(() => Provide(ReadingDirection, mirrored ? TextDirection.RightToLeft : TextDirection.LeftToRight, () =>
            Ios.Root(Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(Ios.NavigationStack(new ScreenStack<string>(path, s => page(s.Value)) { Title = static s => s })))), s_phone, 3).SetInsets(s_bars);

    static Node Tall(string name) => Div().H(3000).FlexNone().Child(Text("In " + name));

    static readonly SvgDocument s_dot = SvgDocument.Parse("""<svg viewBox="0 0 26 26"><circle cx="13" cy="13" r="8" fill="currentColor"/></svg>""");

    /// <summary>Where a node is drawn, and how much of it shows through what holds it.</summary>
    static (Bounds Box, float Opacity) Drawn(Node n)
    {
        float opacity = 1;
        for (var at = n; at.IsAlive; at = at.Parent)
        {
            opacity *= at.Style.Hidden ? 0 : at.Store.EffectsRef(at.Id).Opacity;
        }

        return (Untrack(() => n.WindowBounds().Box), opacity);
    }

    static (Bounds Box, float Opacity) Word(TestWindow w, string text, float size) =>
        Drawn(All(w.Window.Root).First(n => n.IsAlive && TextOf(n) == text && Math.Abs((n.Style.FontSize ?? 0) - size) < 0.01f));

    static IEnumerable<Node> All(Node n)
    {
        yield return n;
        for (var c = n.FirstChild; c.IsAlive; c = c.NextSibling)
        {
            foreach (var d in All(c))
            {
                yield return d;
            }
        }
    }

    /// <summary>The colors that are drawn over the whole window, the last on top.</summary>
    static List<Rgba> Backgrounds(TestWindow w)
    {
        var scene = w.Window.Scene;
        List<Rgba> found = [];
        for (int i = 0; i < scene.QuadCount; i++)
        {
            if (scene.SortedQuads[i] is { Bounds: { X: 0, Y: 0, Width: >= 402 * 3, Height: >= 874 * 3 } } quad)
            {
                found.Add(quad.Background);
            }
        }

        return found;
    }

    static string? TextOf(Node n) => (n.Store.Ui[n.Id].Flags & UiFlags.Text) != 0 ? n.Store.GetText(n) : null;

    static void NothingLaidOut(FrameProfile profile)
    {
        profile.Count.Should().BePositive();
        for (int i = 0; i < profile.Count; i++)
        {
            profile[i].LayoutPasses.Should().Be(0, "frame {0} only moves things", i);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_title_is_in_the_middle_until_the_buttons_leave_it_no_room(bool mirrored) => OnPhone(() =>
    {
        var wide = Signal(false);
        using var w = Stack(new("Mail", "Inbox"), name => Ios.Page(new()
        {
            Title = name == "Mail" ? null : () => wide.Value ? "A title of many words that are too long" : name,
            Trailing = static () => [Ios.BarButton("Add", static () => { }, s_dot), Ios.BarDone("Done", static () => { })],
        }, () => Tall(name)), mirrored);
        Settle(w);
        w.Get(Role.Heading, "Inbox").Level.Should().Be(1);
        var title = Drawn(w.Get(Role.Heading, "Inbox").Node).Box;
        (title.X + title.Width / 2).Should().BeApproximately(201, 0.5f);
        (title.Y + title.Height / 2).Should().BeApproximately(62 + 22, 0.7f);
        var back = w.Get(Role.Button, "Mail").Bounds;
        var done = w.Get(Role.Button, "Done").Bounds;
        back.Should().Be(new Bounds(mirrored ? 402 - 60 : 16, 62, 44, 44));
        done.Should().Be(new Bounds(mirrored ? 16 : 402 - 60, 62, 44, 44));

        wide.Value = true;
        Settle(w);
        title = Drawn(w.Get(Role.Heading, "A title of many words that are too long").Node).Box;
        var add = w.Get(Role.Button, "Add").Bounds;
        if (mirrored)
        {
            title.Right.Should().BeApproximately(402 - 72, 0.5f);
            title.X.Should().BeGreaterThan(add.Right);
        }
        else
        {
            title.X.Should().BeApproximately(72, 0.5f);
            title.Right.Should().BeLessThan(add.X);
        }
    });

    [Fact]
    public void Bars_leave_the_displays_corners_to_their_margin_and_make_room_for_a_windows_controls() => TestWindow.Run(() =>
    {
        var path = new ScreenPath<string>("Home");
        path.Push("Mail");
        using var w = Stack(path, static s => Ios.Page(new() { Title = () => s, Trailing = static () => [Ios.BarButton("Edit", static () => { })] }, () => Tall(s)));
        w.Draw();
        float Back() => Drawn(w.Get(Role.Button, "Home").Node).Box.X;
        float Edit() => Drawn(w.Get(Role.Button, "Edit").Node).Box.Right;
        Back().Should().Be(16);
        float edit = Edit();
        w.SetInsets(s_bars with { RowCorners = new(0, 18, 0, 18) });
        w.Draw();
        (Back(), Edit()).Should().Be((16, edit), "UIKit has its bars as near the corners");
        w.SetInsets(s_bars with { RowCorners = new(0, 18, 0, 88) });
        w.Draw();
        (Back(), Edit()).Should().Be((86, edit), "the window's buttons take 70 more at the start");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_screen_reader_finds_the_title_where_it_is_drawn(bool subtitle) => TestWindow.Run(() =>
    {
        var path = new ScreenPath<string>("Home");
        path.Push("Mail");
        using var w = Stack(path, s => Ios.Page(new() { Title = () => s, Subtitle = subtitle ? static () => "Now" : null }, () => Tall(s)));
        w.Draw();
        var title = w.Get(Role.Heading, "Mail");
        title.Bounds.Should().Be(Drawn(title.Node).Box);
        title.Bounds.X.Should().BeGreaterThan(60, "the button back is before it");
    });

    [Fact]
    public void A_large_title_goes_with_its_page_and_leaves_a_small_one() => OnPhone(() =>
    {
        using var w = Stack(new("Mail"), static name => Ios.Page(new() { Large = true }, () => Tall(name)));
        Settle(w);
        w.QueryAll(Role.Heading, "Mail").Should().ContainSingle("the small one says nothing new");
        Word(w, "Mail", 34).Box.Y.Should().BeApproximately(116, 0.1f, "its text is 3.67 under that");
        Word(w, "Mail", 17).Opacity.Should().Be(0);
        w.Query(Role.Button).Should().BeNull("there is nowhere to go back to");

        using (var profile = w.Window.StartFrameProfile(200))
        {
            Finger(w, new(200, 500), 0, -48, rests: true);
            Word(w, "Mail", 17).Opacity.Should().Be(0);
            Finger(w, new(200, 500), 0, -40, rests: true);
            Settle(w);
            NothingLaidOut(profile);
        }

        Word(w, "Mail", 17).Opacity.Should().Be(1);
        Word(w, "Mail", 17).Box.Y.Should().BeApproximately(73.67f, 0.7f);
        Word(w, "Mail", 34).Box.Bottom.Should().BeLessThan(116);
        Finger(w, new(200, 500), 0, 200);
        Settle(w);
        Word(w, "Mail", 17).Opacity.Should().Be(0);
    });

    [Fact]
    public void A_large_title_keeps_its_second_line_under_it() => OnPhone(() =>
    {
        var letters = Signal("5,000 letters");
        using var w = Stack(new("Archive"), name => Ios.Page(new() { Large = true, Subtitle = () => letters.Value }, () => Tall(name)));
        Settle(w);
        Word(w, "5,000 letters", 11).Box.Y.Should().BeApproximately(161, 0.5f);
        Word(w, "Archive", 34).Box.Y.Should().BeApproximately(116, 0.1f, "its text is 6.67 under that");

        letters.Value = "4,999 letters";
        Settle(w);
        Word(w, "4,999 letters", 11).Opacity.Should().Be(1);
        Word(w, "4,999 letters", 12).Opacity.Should().Be(0, "the bar's own comes with the small title");
        Finger(w, new(200, 500), 0, -60, rests: true);
        Settle(w);
        Word(w, "4,999 letters", 12).Opacity.Should().Be(0);
        Finger(w, new(200, 500), 0, -30, rests: true);
        Settle(w);
        Word(w, "4,999 letters", 12).Opacity.Should().Be(1);
    });

    [Fact]
    public void The_bar_changes_with_the_finger_in_a_swipe_back() => OnPhone(() =>
    {
        var path = new ScreenPath<string>("Mail", "Inbox", "Letter");
        var pressed = new List<string>();
        using var w = Stack(path, name => Ios.Page(new() { Trailing = () => [Ios.BarButton("Edit " + name, () => pressed.Add(name))] }, () => Tall(name)));
        Settle(w);
        w.Get(Role.Button, "Inbox");
        w.Query(Role.Button, "Edit Inbox").Should().BeNull();
        w.TouchDown(1, new Point(5, 400));
        for (int x = 20; x <= 200; x += 10)
        {
            w.Advance(TimeSpan.FromMilliseconds(16)).TouchMove(1, new Point(5 + x, 400)).Draw();
        }

        using (var profile = w.Window.StartFrameProfile(100))
        {
            for (int x = 200; x <= 260; x += 10)
            {
                w.Advance(TimeSpan.FromMilliseconds(16)).TouchMove(1, new Point(5 + x, 400)).Draw();
            }

            NothingLaidOut(profile);
            Enumerable.Range(0, profile.Count).Sum(i => profile[i].PaintPasses).Should().BeLessThanOrEqualTo(1, "only a button that can be pressed from now on is painted again");
        }

        float leaves = Word(w, "Letter", 17).Opacity, comes = Word(w, "Inbox", 17).Opacity;
        leaves.Should().BeInRange(0.01f, 0.4f);
        comes.Should().BeInRange(0.4f, 0.95f);
        Drawn(w.Get(Role.Button, "Mail").Node).Opacity.Should().Be(1, "both screens can go back, so the button stays, and says where from the one that comes");
        w.TouchUp(1);
        Settle(w);
        path.Current.Should().Be("Inbox");
        Word(w, "Inbox", 17).Opacity.Should().Be(1);
        w.Click(w.Get(Role.Button, "Edit Inbox"));
        pressed.Should().Equal("Inbox");
        w.Click(w.Get(Role.Button, "Mail"));
        Settle(w);
        path.Current.Should().Be("Mail");
        w.Query(Role.Button, "Back").Should().BeNull();
        w.QueryAll(Role.Button).Should().ContainSingle();
        path.Push("Inbox");
        path.Push("Letter");
        path.PopToRoot();
        Settle(w);
        All(w.Window.Root).Count(n => TextOf(n) == "Letter").Should().Be(0, "nothing is left in the bar of a screen that is gone");
    });

    [Fact]
    public void What_a_page_scrolls_to_comes_out_from_under_its_bars() => OnPhone(() =>
    {
        var rows = new Node[60];
        using var w = Stack(new("Mail"), name => Ios.Page(new()
        {
            Large = true,
            Toolbar = static () => [Ios.BarButton("All", static () => { }), Ios.BarSpacer(), Ios.BarButton("Two", static () => { }), Ios.BarSpacer(), Ios.BarGroup(Ios.BarButton("Write", static () => { }, s_dot))],
        }, () =>
        {
            var all = Div().FlexCol().FlexNone();
            for (int i = 0; i < rows.Length; i++)
            {
                all.Child(rows[i] = Div().H(50).FlexNone());
            }

            return all;
        }));
        Settle(w);
        rows[40].ScrollIntoView();
        w.Draw();
        rows[40].WindowPosition.Y.Should().BeApproximately(798 - 8 - 50, 0.5f, "a little above the toolbar");
        rows[3].ScrollIntoView();
        w.Draw();
        rows[3].WindowPosition.Y.Should().BeApproximately(116, 0.5f);
        var two = w.Get(Role.Button, "Two").Bounds;
        (two.X + two.Width / 2).Should().BeApproximately(201, 0.5f, "what is between two spacers stands in the middle");
        w.Get(Role.Button, "Write").Bounds.Right.Should().BeApproximately(402 - 28, 0.01f);
        (two.Y + two.Height / 2).Should().BeApproximately(822, 0.5f);
    });

    [Fact]
    public void The_field_at_the_bottom_rises_with_the_keyboard_and_gives_up_the_search() => OnPhone(() =>
    {
        var words = Signal("");
        using var w = Stack(new("Mail"), name => Ios.Page(new() { Search = new(words) { Placeholder = "Search mail" } }, () => Tall(name)));
        Settle(w);
        var field = w.Get(Role.SearchBox, "Search mail");
        w.Query(Role.Button, IosStrings.Cancel).Should().BeNull();
        w.Click(field);
        w.SetInsets(s_bars with { Keyboard = 336 });
        w.Type("ship");
        Settle(w);
        words.Value.Should().Be("ship");
        w.Get(Role.SearchBox, "Search mail").Bounds.Bottom.Should().BeLessThan(874 - 336);
        w.Click(w.Get(Role.Button, IosStrings.Cancel));
        w.SetInsets(s_bars);
        Settle(w);
        words.Value.Should().BeEmpty();
        w.Host.TextInput.Should().BeFalse("the keyboard goes");
        w.Query(Role.Button, IosStrings.Cancel).Should().BeNull();
    });

    [Fact]
    public void A_list_of_any_length_is_the_pages_scroll_view_and_its_title_goes_with_it() => OnPhone(() =>
    {
        var items = Enumerable.Range(0, 5000).ToArray();
        var list = new HL.ListBox<int>(new ListCollection<int, int>(() => items, static i => i, static i => $"Row {i}"));
        using var w = Stack(new("Mail"), name => Ios.Page(new() { Large = true }, () => Ios.List(IosListStyle.Plain, list, () => items, static i => i, 52,
            static row => Ios.Row(Text(() => $"Row {row.Item}"), IosAccessory.Chevron))));
        Settle(w);
        w.Get(Role.Option, "Row 0").Bounds.Y.Should().BeApproximately(168, 0.5f);
        Finger(w, new(200, 500), 0, -30, rests: true);
        Word(w, "Mail", 34).Box.Y.Should().BeApproximately(116 - 30, 1);
        w.Get(Role.Option, "Row 0").Bounds.Y.Should().BeApproximately(138, 0.5f);
        list.Layout!.ScrollToIndex(300);
        Settle(w);
        w.Get(Role.Option, "Row 300").Bounds.Bottom.Should().BeLessThanOrEqualTo(840.5f);
        Word(w, "Mail", 17).Opacity.Should().Be(1);
    });

    [Fact]
    public void A_page_by_itself_has_its_bar_and_the_gray_of_its_list() => OnPhone(() =>
    {
        int closed = 0;
        using var w = new TestWindow(() => Ios.Root(Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(Ios.Page(new() { Title = static () => "Settings", Leading = () => [Ios.BarClose("Close", () => closed++)] },
            static () => Ios.List(IosListStyle.InsetGrouped, static () => Ios.Section("Sound", null, Ios.Row("Ringtone")))))), s_phone, 3).SetInsets(s_bars);
        Settle(w);
        w.Get(Role.Heading, "Settings");
        w.Get(Role.Heading, "Sound").Bounds.Y.Should().BeGreaterThanOrEqualTo(116);
        Backgrounds(w).Last(static c => c.A > 0).Should().Be(IosColors.SystemGroupedBackground(Themes.App), "the page takes it from the list");
        w.Click(w.Get(Role.Button, "Close"));
        closed.Should().Be(1);
    });
}
