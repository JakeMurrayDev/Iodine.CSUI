using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.Tests.ScreenStackTests;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public partial class IosScreensTests
{
    sealed class Tabbed : IDisposable
    {
        public readonly Signal<int> Chosen = Signal(0);
        public readonly Signal<string> Badge = Signal("3"), Words = Signal("");
        public readonly ScreenPath<string> Path = new("Mail", "Inbox");
        public readonly List<string> Built = [];
        public readonly TestWindow Window;
        public readonly Node[] Rows = new Node[80];

        public Tabbed(bool search = false, bool minimizes = false, bool sidebar = false, Size? size = null, bool mirrored = false)
        {
            Window = new TestWindow(() => Provide(ReadingDirection, mirrored ? TextDirection.RightToLeft : TextDirection.LeftToRight, () =>
                Ios.Root(Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(Ios.Tabs(new(Chosen,
                [
                    new(static () => "Mail", s_dot, () => Ios.NavigationStack(new ScreenStack<string>(Path, s => Ios.Page(new(), () => Tall(s.Value))) { Title = static s => s })) { Badge = () => Badge.Value },
                    new(static () => "Files", s_dot, () => Of("Files")),
                    new(static () => "Photos", s_dot, () => Of("Photos")),
                ])
                {
                    Search = search ? new(Words, () => Of("Results")) : null, Minimizes = minimizes, Sidebar = sidebar,
                })))), size ?? s_phone, 3).SetInsets(size is null ? s_bars : new(new Edges(32, 0, 20, 0), 0));
            Settle(Window);
        }

        Node Of(string name)
        {
            Built.Add(name);
            return Ios.Page(new() { Title = () => name, Large = true }, () =>
            {
                var all = Div().FlexCol().FlexNone();
                for (int i = 0; i < Rows.Length; i++)
                {
                    var row = Div().H(50).FlexNone();
                    all.Child(row);
                    if (name == "Files")
                    {
                        Rows[i] = row;
                    }
                }

                return all;
            });
        }

        public AccessNode Tab(string name) => Window.Get(Role.Tab, name);

        public Tabbed Press(string name)
        {
            Window.Click(Tab(name));
            Settle(Window);
            return this;
        }

        public float Scrolled => Rows[0].Parent.Parent.ScrollOffset.Y;

        public void Dispose() => Window.Dispose();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void An_iPads_search_field_lies_beside_its_first_pages_buttons_and_leaves_the_bar_to_the_next(bool mirrored, bool sidebar) => OnPhone(() =>
    {
        var path = new ScreenPath<string>("Search");
        using var w = new TestWindow(() => Provide(ReadingDirection, mirrored ? TextDirection.RightToLeft : TextDirection.LeftToRight, () =>
            Ios.Root(Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(Ios.Tabs(new(Signal(1), [new(static () => "Mail", s_dot, static () => Tall("Mail"))])
            {
                Search = new(Signal(""), () => Ios.NavigationStack(new ScreenStack<string>(path, s => Ios.Page(new() { Trailing = () => [Ios.BarButton("In " + s.Value, static () => { })] }, () => Tall(s.Value))) { Title = static s => s })),
                Sidebar = true, SidebarOpen = Signal(sidebar),
            })))), new Size(1210, 834)).SetInsets(new(new Edges(32, 0, 20, 0), 0));
        Settle(w);
        var (field, button) = (w.Get(Role.SearchBox).Bounds, w.Get(Role.Button, "In Search").Bounds);
        (mirrored ? field.Right < button.X : button.Right < field.X).Should().BeTrue("{0} and {1}", button, field);
        path.Push("Letter");
        Settle(w);
        w.Query(Role.SearchBox).Should().BeNull("the page has the bar to itself");
        var next = w.Get(Role.Button, "In Letter").Bounds;
        (mirrored ? next.X : 1210 - next.Right).Should().BeLessThan(20);
        path.Pop();
        Settle(w);
        w.Get(Role.SearchBox).Bounds.Should().Be(field);
    });

    [Fact]
    public void A_tab_that_the_app_chooses_under_a_finger_stays_chosen() => OnPhone(() =>
    {
        using var a = new Tabbed();
        Finger(a.Window, Middle(a.Tab("Mail, 3")), 20, 0, lifts: false, rests: true);
        a.Chosen.Value = 2;
        a.Window.Draw().TouchUp(1, canceled: true);
        Settle(a.Window);
        a.Chosen.Value.Should().Be(2);
    });

    [Fact]
    public void Each_tab_keeps_its_place_and_pressing_it_again_goes_back_in_it() => OnPhone(() =>
    {
        using var a = new Tabbed();
        a.Built.Should().BeEmpty("a tab is built when it is first chosen");
        a.Tab("Mail, 3").States.Should().HaveFlag(AccessStates.Selected);
        a.Badge.Value = "";
        a.Press("Files").Built.Should().Equal("Files");
        a.Chosen.Value.Should().Be(1);
        a.Window.Query(Role.Heading, "Inbox").Should().BeNull();
        Finger(a.Window, new(200, 500), 0, -300, rests: true);
        Settle(a.Window);
        float at = a.Scrolled;
        at.Should().BeGreaterThan(200);
        a.Press("Mail").Path.Screens.Should().Equal("Mail", "Inbox");
        a.Press("Mail").Path.Screens.Should().Equal("Mail");
        a.Press("Files").Built.Should().Equal("Files");
        a.Scrolled.Should().Be(at);
        a.Press("Files").Scrolled.Should().Be(0);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_finger_slides_over_the_tabs_and_chooses_the_one_it_leaves(bool mirrored) => OnPhone(() =>
    {
        var felt = new List<Haptic>();
        Haptics.t_heard = (haptic, _) => felt.Add(haptic);
        using var a = new Tabbed(mirrored: mirrored);
        var (from, to) = (Middle(a.Tab("Mail, 3")), Middle(a.Tab("Photos")));
        from.X.Should().BeApproximately(mirrored ? 201 + 86 : 201 - 86, 0.5f);
        Finger(a.Window, from, to.X - from.X, lifts: false, rests: true);
        a.Chosen.Value.Should().Be(0);
        felt.Should().Equal(Haptic.Selection, Haptic.Selection);
        Haptics.t_heard = null;
        a.Window.TouchUp(1);
        a.Chosen.Value.Should().Be(2);
        Settle(a.Window);
        a.Tab("Photos").States.Should().HaveFlag(AccessStates.Selected);
    });

    [Fact]
    public void Rows_scroll_out_from_under_the_tabs() => OnPhone(() =>
    {
        using var a = new Tabbed();
        a.Press("Files");
        a.Rows[60].ScrollIntoView();
        a.Window.Draw();
        a.Rows[60].WindowPosition.Y.Should().BeApproximately(874 - 83 - 50, 0.5f);
        var tab = a.Tab("Files").Bounds;
        tab.Y.Should().BeApproximately(791, 0.1f);
        tab.Height.Should().Be(62);
    });

    [Fact]
    public void The_bar_shrinks_as_the_page_scrolls_on_and_comes_back() => OnPhone(() =>
    {
        using var a = new Tabbed(minimizes: true);
        a.Press("Files");
        using (var profile = a.Window.Window.StartFrameProfile(400))
        {
            Finger(a.Window, new(200, 500), 0, -200, rests: true);
            Settle(a.Window);
        }

        a.Window.QueryAll(Role.Tab).Should().BeEmpty();
        var one = a.Window.Get(Role.Button, "Files");
        one.Bounds.Should().Be(new Bounds(28, 798, 48, 48));
        Finger(a.Window, new(200, 500), 0, 40, rests: true);
        Settle(a.Window);
        a.Window.QueryAll(Role.Tab).Should().HaveCount(3);
        Finger(a.Window, new(200, 500), 0, -100, rests: true);
        Settle(a.Window);
        a.Window.Click(a.Window.Get(Role.Button, "Files"));
        Settle(a.Window);
        a.Window.QueryAll(Role.Tab).Should().HaveCount(3, "a tap brings it back too");
        a.Chosen.Value.Should().Be(1);
    });

    [Fact]
    public void The_arrow_keys_go_through_the_tabs_and_the_search() => OnPhone(() =>
    {
        using var a = new Tabbed(search: true);
        a.Tab("Photos").Node.Focus();
        a.Window.Key(Key.Right).Draw();
        a.Tab(IosStrings.Search).States.Should().HaveFlag(AccessStates.Focused);
        a.Window.Key(Key.Left).Draw();
        a.Tab("Photos").States.Should().HaveFlag(AccessStates.Focused);
        a.Window.Key(Key.Enter);
        Settle(a.Window);
        a.Chosen.Value.Should().Be(2);
    });

    [Fact]
    public void The_search_takes_the_other_tabs_place() => OnPhone(() =>
    {
        using var a = new Tabbed(search: true);
        a.Press("Files").Press(IosStrings.Search);
        a.Chosen.Value.Should().Be(3);
        a.Built.Should().Equal("Files", "Results");
        var field = a.Window.Get(Role.SearchBox);
        a.Window.Get(Role.Button, "Files").Bounds.Should().Be(new Bounds(28, 798, 48, 48));
        a.Window.Click(field);
        a.Window.SetInsets(s_bars with { Keyboard = 336 }).Type("sun");
        Settle(a.Window);
        a.Words.Value.Should().Be("sun");
        a.Window.Get(Role.SearchBox).Bounds.Bottom.Should().BeLessThan(874 - 336);
        a.Window.Click(a.Window.Get(Role.Button, IosStrings.Cancel)).SetInsets(s_bars);
        Settle(a.Window);
        a.Words.Value.Should().BeEmpty();
        a.Window.Host.TextInput.Should().BeFalse();
        a.Window.Click(a.Window.Get(Role.Button, "Files"));
        Settle(a.Window);
        a.Chosen.Value.Should().Be(1);
        a.Window.QueryAll(Role.Tab).Should().HaveCount(4);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_sidebar_beside_the_page_goes_as_the_iPad_is_turned_upright_and_comes_back(bool sheet) => OnPhone(() =>
    {
        var side = Signal(true);
        var open = Signal(false);
        var name = Signal("");
        Node Field() => Ios.Page(new() { Title = static () => "Letter" }, () => Ios.TextField(name, "To"));
        using var w = Whole(() => Ios.Tabs(new(Signal(0), [new(static () => "Mail", s_dot, () => sheet ? Div().SizeFull().Child(Ios.Sheet(open, Field)) : Field())]) { Sidebar = true, SidebarOpen = side }), new(1210, 834));
        open.Value = sheet;
        Settle(w);
        w.Click(w.Get(Role.TextField));
        w.Type("An");
        w.Resize(new(834, 1210));
        Settle(w);
        w.Type("a");
        (side.Value, name.Value).Should().Be((false, "Ana"), "it doesn't come to lie over what a person writes in");
        w.Resize(new(1210, 834));
        Settle(w);
        w.Type("!");
        (side.Value, name.Value).Should().Be((true, "Ana!"));

        side.Value = false;
        w.Resize(new(834, 1210));
        Settle(w);
        w.Resize(new(1210, 834));
        Settle(w);
        side.Value.Should().BeFalse("it was shut before");
    });

    [Theory]
    [InlineData("sheet")]
    [InlineData("alert")]
    [InlineData("cover")]
    public void What_a_page_opens_while_a_sidebar_covers_it_works(string what) => OnPhone(() =>
    {
        int pressed = 0, asked = 0;
        var side = Signal(true);
        var open = Signal(false);
        Node Inside() => Ios.Page(new()
        {
            Title = static () => "Over", Leading = () => [Ios.BarClose("Close", () => open.Value = false)], Trailing = () => [Ios.BarButton("Do", () => pressed++)],
        }, static () => Tall("Over"));
        Node Over() => what switch
        {
            "sheet" => Ios.Sheet(open, Inside),
            "cover" => Ios.FullScreenCover(open, Inside),
            _ => Ios.Alert(open, "Sure?", null, [new("No", IosButtonRole.Cancel, () => asked++), new("Do", IosButtonRole.Primary, () => pressed++)]),
        };
        using var w = Whole(() => Ios.Tabs(new(Signal(0),
            [new(static () => "Mail", s_dot, () => Div().SizeFull().Children(Ios.Page(new() { Title = static () => "Mail", Trailing = static () => [Ios.BarButton("Write", static () => { })] }, static () => Tall("Mail")), Over()))])
        { Sidebar = true, SidebarOpen = side }), new(834, 1210));
        w.QueryAll(Role.Button, "Write").Should().BeEmpty("the sidebar covers the page");
        for (int i = 1; i <= 2; i++)
        {
            open.Value = true;
            Settle(w);
            var act = w.Get(Role.Button, "Do");
            w.QueryAll(Role.Tab).Should().BeEmpty("what is open holds the window");
            if (i == 1)
            {
                Tap(w, Middle(act));
                pressed.Should().Be(1);
                open.Value = false;
            }
            else
            {
                w.Key(Key.Escape);
                open.Value.Should().BeFalse("Escape is for what lies in front");
            }

            Settle(w);
            (side.Value, asked).Should().Be((true, i == 2 && what == "alert" ? 1 : 0), "the sidebar stays under it, as UIKit's does");
        }

        w.Key(Key.Escape);
        side.Value.Should().BeFalse();
    });

    [Fact]
    public void A_wide_window_has_the_tabs_at_the_top_and_a_sidebar() => OnPhone(() =>
    {
        using var a = new Tabbed(search: true, sidebar: true, size: new(1210, 834));
        var mail = a.Tab("Mail, 3").Bounds;
        mail.Y.Should().BeApproximately(32 + 4, 0.1f);
        mail.Height.Should().Be(36);
        a.Window.Get(Role.Heading, "Inbox").Bounds.X.Should().BeLessThan(200, "the tabs have the middle");
        a.Press("Files");
        a.Window.Click(a.Window.Get(Role.Button, IosStrings.Sidebar));
        Settle(a.Window);
        a.Tab("Mail, 3").Bounds.Should().Be(new Bounds(20, 32 + 44 + 9, 244, 44));
        a.Rows[0].WindowBounds().Box.X.Should().Be(280, "the page makes room");
        a.Press("Photos").Chosen.Value.Should().Be(2);
        a.Window.Click(a.Window.Get(Role.Button, IosStrings.Sidebar));
        Settle(a.Window);
        a.Tab("Photos").Bounds.Y.Should().BeApproximately(36, 0.1f);

        a.Window.Resize(new(402, 834));
        Settle(a.Window);
        a.Tab("Photos").Bounds.Bottom.Should().BeGreaterThan(780, "a narrow window has them at the bottom");
        a.Built.Should().Equal("Files", "Photos");
    });

    [Theory]
    [InlineData(834, 1210)]
    [InlineData(1210, 834)]
    [InlineData(402, 874)]
    public void Every_button_in_the_bars_answers_where_it_is_drawn(float width, float height) => OnPhone(() =>
    {
        List<string> pressed = [];
        using var w = new TestWindow(() => Ios.Root(Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(Ios.Tabs(new(Signal(0),
        [
            new(static () => "Mail", s_dot, () => Ios.NavigationStack(new ScreenStack<string>(new("Mail"), s => Ios.Page(new()
            {
                Large = true,
                Leading = () => [Ios.BarButton("One", () => pressed.Add("One"), s_dot)],
                Trailing = () => [Ios.BarGroup(Ios.BarButton("Two", () => pressed.Add("Two"), s_dot), Ios.BarButton("Three", () => pressed.Add("Three"), s_dot))],
            }, () => Tall(s.Value))) { Title = static s => s })),
            new(static () => "Files", s_dot, static () => Div()),
        ]) { Sidebar = true, Search = new(Signal(""), static () => Div()) }))), new(width, height), 3).SetInsets(new(new Edges(32, 0, 20, 0), 0));
        Settle(w);
        foreach (string name in (string[])["One", "Two", "Three"])
        {
            var box = w.Get(Role.Button, name).Bounds;
            foreach (float at in (float[])[0.2f, 0.5f, 0.8f])
            {
                w.TouchDown(1, new Point(box.X + box.Width * at, box.Y + box.Height * at)).Draw().TouchUp(1);
                Settle(w);
            }
        }

        pressed.Should().Equal("One", "One", "One", "Two", "Two", "Two", "Three", "Three", "Three");
    });

    [Fact]
    public void A_press_between_a_bars_buttons_stays_with_the_bar_and_one_beside_the_glass_below_goes_to_the_page() => OnPhone(() =>
    {
        int page = 0;
        using var w = Stack(new("Mail"), name => Ios.Page(new()
        {
            Title = static () => "Mail",
            Trailing = static () => [Ios.BarButton("Edit", static () => { })],
            Toolbar = static () => [Ios.BarButton("Reply", static () => { }), Ios.BarSpacer()],
        }, () => Div().H(2000).FlexNone().OnClick(_ => page++)));
        Settle(w);
        w.Click(new Point(100, 62 + 22));
        page.Should().Be(0, "UIKit's navigation bar takes a press along its whole width");
        w.Click(new Point(200, 400));
        page.Should().Be(1);
        w.Click(new Point(300, 874 - 50));
        page.Should().Be(2, "a toolbar takes one only on its glass");
    });

    [Theory]
    [InlineData(834, 1210)]
    [InlineData(1210, 834)]
    public void The_field_of_the_search_tab_stands_beside_the_tabs(float width, float height) => OnPhone(() =>
    {
        using var w = new TestWindow(() => Ios.Root(Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(Ios.Tabs(new(Signal(4),
        [
            new(static () => "Inbox", s_dot, static () => Div()), new(static () => "Boxes", s_dot, static () => Div()),
            new(static () => "Archive", s_dot, static () => Div()), new(static () => "Settings", s_dot, static () => Div()),
        ]) { Sidebar = true, Search = new(Signal(""), static () => Div()) }))), new(width, height), 3).SetInsets(new(new Edges(32, 0, 20, 0), 0));
        Settle(w);
        var tab = w.Get(Role.Tab, IosStrings.Search).Bounds;
        var field = w.Get(Role.SearchBox).Bounds;
        field.X.Should().BeGreaterThan(tab.Right + 4);
        field.Right.Should().BeLessThan(width - 10);
        field.Width.Should().BeInRange(60, 240);
    });
}
