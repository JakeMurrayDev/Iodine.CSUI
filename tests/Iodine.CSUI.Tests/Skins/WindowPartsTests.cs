using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The parts of a window in the Mac and the Windows skin: title bars, icons in a sidebar, and panes without a limit.</summary>
[Collection(AllocationBudgets.Name)]
public class WindowPartsTests
{
    static readonly SvgDocument Folder = SvgDocument.Parse("""<svg viewBox="0 0 16 16"><rect x="1" y="3" width="14" height="10" fill="currentColor"/></svg>""");
    static readonly SvgDocument Tag = SvgDocument.Parse("""<svg viewBox="0 0 16 16"><circle cx="8" cy="8" r="6" fill="currentColor"/></svg>""");

    static TestWindow Window(string skin, Func<Node> build, Size? size = null) =>
        new(() => (skin == "Mac" ? Mac.Root(Div().SizeFull().FlexCol()) : Win.Root(Div().SizeFull().FlexCol())).Child(build()), size ?? new Size(600, 400));

    static SvgDocument? Icon(AccessNode row) => Find(row.Node);

    static SvgDocument? Find(Node node)
    {
        for (var child = node.FirstChild; child.Id != 0; child = child.NextSibling)
        {
            if (child.Store.ContentOf(child.Id)?.Svg is { } svg && (ReferenceEquals(svg, Folder) || ReferenceEquals(svg, Tag)))
            {
                return svg;
            }

            if (Find(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    static Tree<string, string> Mailboxes()
    {
        string[] roots = ["Inbox", "Tags"], tags = [.. Enumerable.Range(0, 400).Select(static i => "tag " + i)];
        var items = new TreeCollection<string, string>(() => roots, s => s == "Tags" ? tags : null, static s => s, static s => s);
        items.Expanded.Add("Tags");
        return new Tree<string, string>(items);
    }

    static Node Sidebar(string skin, Tree<string, string> tree, Func<string, SvgDocument?> icon) =>
        skin == "Mac" ? Mac.Sidebar(tree, static row => Text(() => row.Item), icon) : Win.NavigationPane(tree, icon);

    [Theory]
    [InlineData("Mac")]
    [InlineData("Win")]
    public void A_sidebars_icon_is_its_items_own_as_rows_are_reused_and_as_it_changes(string skin) => TestWindow.Run(() =>
    {
        var starred = Signal("");
        var tree = Mailboxes();
        using var w = Window(skin, () => Div().W(260).Flex1().MinH(0).Child(Sidebar(skin, tree, s => s == "Tags" ? null : s == starred.Value || s.EndsWith('7') ? Tag : Folder)));
        void Check()
        {
            foreach (var row in w.QueryAll(Role.TreeItem))
            {
                Icon(row).Should().BeSameAs(row.Name == "Tags" ? null : row.Name == starred.Value || row.Name!.EndsWith('7') ? Tag : Folder, row.Name);
            }
        }

        w.Draw();
        Check();
        w.Get(Role.TreeItem, "Inbox").Node.Focus();
        w.Key(Key.End).Draw();
        w.Get(Role.TreeItem, "tag 399").Should().NotBeNull();
        Check();
        starred.Value = "tag 398";
        w.Draw();
        Icon(w.Get(Role.TreeItem, "tag 398")).Should().BeSameAs(Tag);
        Check();
    });

    [Fact]
    public void A_Mac_sidebars_title_begins_where_an_icon_would_when_its_item_has_none() => TestWindow.Run(() =>
    {
        var tree = new Tree<string, string>(new TreeCollection<string, string>(static () => ["With", "Without"], static _ => null, static s => s, static s => s));
        Dictionary<string, Node> titles = [];
        using var w = Window("Mac", () => Mac.Sidebar(tree, row =>
        {
            var title = Text(() => row.Item);
            titles[row.Item] = title;
            return title;
        }, static s => s == "With" ? Folder : null));
        w.Draw();
        (titles["With"].WindowPosition.X - titles["Without"].WindowPosition.X).Should().Be(16 + 6);
    });

    [Theory]
    [InlineData("Mac")]
    [InlineData("Win")]
    public void Scrolling_a_sidebar_with_icons_allocates_nothing(string skin) => TestWindow.Run(() =>
    {
        var tree = Mailboxes();
        using var w = Window(skin, () => Div().W(260).Flex1().MinH(0).Child(Sidebar(skin, tree, static s => s.EndsWith('7') ? Tag : Folder)));
        w.Draw();
        var at = w.Get(Role.TreeItem, "tag 3").Node.MiddleInWindow;
        w.CheckAllocations(i => w.Wheel(at, i / 40 % 2 == 0 ? -30 : 30));
    });

    static Node Panes(string skin, Node first, Node second, Signal<float> size, float? most, bool sizesSecond = false, float? leastOther = null) => skin == "Mac"
        ? Mac.SplitView(first, second, size, 120, most, "Width", sizesSecond: sizesSecond, leastOther: leastOther)
        : Win.Splitter(first, second, size, 120, most, "Width", sizesSecond: sizesSecond, leastOther: leastOther);

    [Theory]
    [InlineData("Mac", false)]
    [InlineData("Mac", true)]
    [InlineData("Win", false)]
    [InlineData("Win", true)]
    public void A_pane_without_a_most_takes_all_but_the_least_the_other_keeps(string skin, bool sizesSecond) => TestWindow.Run(() =>
    {
        var size = Signal(200f);
        Node first = default, second = default;
        using var w = Window(skin, () => Panes(skin, first = Div().Bg(Rgba.White), second = Div().Bg(Rgba.White), size, null, sizesSecond), new Size(900, 300));
        w.Draw();
        var divider = w.Get(Role.Separator, "Width");
        float thick = divider.Node.Layout.Width;
        divider.Node.Focus();
        w.Key(Key.End).Draw();
        var (sized, rest) = sizesSecond ? (second, first) : (first, second);
        (sized.Layout.Width, rest.Layout.Width).Should().Be((900 - thick - 120, 120));
        size.Value.Should().Be(900 - thick - 120);
        w.Get(Role.Separator, "Width").Range!.Value.Max.Should().Be(900 - thick - 120);

        w.Resize(new Size(500, 300)).Draw();
        (sized.Layout.Width, rest.Layout.Width).Should().Be((500 - thick - 120, 120));
    });

    [Theory]
    [InlineData("Mac", 1)]
    [InlineData("Win", 8)]
    public void An_outer_panes_least_has_to_cover_the_dividers_inside_it_as_the_docs_say(string skin, float divider) => TestWindow.Run(() =>
    {
        float PastTheEnd(float? least)
        {
            Node last = default;
            using var w = Window(skin, () => Panes(skin, Div(), Panes(skin, Div(), last = Div().Bg(Rgba.White), Signal(200f), null, leastOther: 300), Signal(2000f), null, leastOther: least),
                new Size(700, 300));
            w.Draw();
            return last.WindowPosition.X + last.Layout.Width - 700;
        }

        PastTheEnd(120 + divider + 300).Should().Be(0);
        PastTheEnd(null).Should().Be(300 + divider, "the outer one leaves 120, and the inner one needs 420 and its divider");
    });

    [Theory]
    [InlineData("Mac")]
    [InlineData("Win")]
    public void The_other_pane_keeps_what_it_is_given_and_a_most_still_holds(string skin) => TestWindow.Run(() =>
    {
        var size = Signal(200f);
        Node rest = default;
        using (var w = Window(skin, () => Panes(skin, Div(), rest = Div(), size, null, leastOther: 40), new Size(900, 300)))
        {
            w.Draw();
            w.Get(Role.Separator, "Width").Node.Focus();
            w.Key(Key.End).Draw();
            rest.Layout.Width.Should().Be(40);
        }

        using var held = Window(skin, () => Panes(skin, Div(), Div(), size, 300), new Size(900, 300));
        held.Draw();
        held.Get(Role.Separator, "Width").Node.Focus();
        held.Key(Key.End).Draw();
        size.Value.Should().Be(300);
    });

    [Fact]
    public void A_Mac_title_bar_is_as_high_as_a_toolbar_and_drags_the_window_around_what_it_holds() => TestWindow.Run(() =>
    {
        Node bar = default, tools = default;
        var toolbar = new Toolbar();
        int pressed = 0;
        using var w = Window("Mac", () => Div().FlexCol().Children(
            bar = Mac.TitleBar(null, Mac.ToolbarButton(new Toolbar(), Folder, "New", () => pressed++)),
            tools = Mac.Toolbar(toolbar)));
        w.Draw();
        (bar.Layout.Height, tools.Layout.Height).Should().Be((52, 52));
        var box = bar.WindowBounds().Box;
        w.Window.RegionAt(new Point(box.Right - 20, box.Y + 26)).Should().Be(WindowRegion.Drag);
        w.Window.RegionAt(w.Get(Role.Button, "New").Node.MiddleInWindow).Should().NotBe(WindowRegion.Drag);
        w.Click(w.Get(Role.Button, "New"));
        pressed.Should().Be(1);
    });

    [Theory]
    [InlineData(TextDirection.LeftToRight)]
    [InlineData(TextDirection.RightToLeft)]
    public void A_Mac_title_bar_keeps_clear_of_the_windows_buttons_and_takes_their_place_in_full_screen(TextDirection direction) => TestWindow.Run(() =>
    {
        var buttons = Signal<Bounds?>(new Bounds(9, 9, 60, 14));
        Node held = default;
        using var w = new TestWindow(() => Provide(ReadingDirection, direction, () =>
            Mac.Root(Div().SizeFull().FlexCol()).Child(Mac.Cleared(Mac.TitleBar(null, held = Div().Flex1().H(20)), () => buttons.Value))), new Size(600, 400));
        w.Draw();
        (held.WindowPosition.X, held.WindowBounds().Box.Right).Should().Be((69 + 12, 600 - 12), "the buttons are at the left whichever way the app reads");
        buttons.Value = null;
        w.Draw();
        (held.WindowPosition.X, held.WindowBounds().Box.Right).Should().Be((12, 600 - 12));
    });

    [Fact]
    public void A_Mac_title_bar_off_a_Mac_draws_the_three_buttons_which_press_what_they_name() => TestWindow.Run(() =>
    {
        int closed = 0, minimized = 0, zoomed = 0;
        Node bar = default;
        using var w = Window("Mac", () => Div().FlexCol().Children(
            bar = Mac.Lit(Mac.Lights(() => closed++, () => minimized++, () => zoomed++), [Text("Notes")]),
            Mac.Lit(Mac.Lights(() => closed++, () => minimized++, null), [])));
        w.Draw();
        float at = bar.WindowPosition.X;
        string[] names = ["Close", "Minimize", "Zoom"];
        names.Select(n => w.QueryAll(Role.Button, n)[0].Node.WindowBounds().Box).Select(b => (b.X - at, b.Y - bar.WindowPosition.Y, b.Width, b.Height))
            .Should().Equal((9, 19, 14, 14), (32, 19, 14, 14), (55, 19, 14, 14));
        foreach (string name in names)
        {
            var button = w.QueryAll(Role.Button, name)[0];
            w.Window.RegionAt(button.Node.MiddleInWindow).Should().NotBe(WindowRegion.Drag);
            w.Click(button);
        }

        (closed, minimized, zoomed).Should().Be((1, 1, 1));
        w.QueryAll(Role.Button, "Zoom")[1].States.Should().HaveFlag(AccessStates.Disabled, "a window that can't be resized isn't zoomed");
        w.Tab();
        w.QueryAll(Role.Button).Should().OnlyContain(static b => !b.Node.IsFocused, "the buttons of a window take no focus");
    });
}
