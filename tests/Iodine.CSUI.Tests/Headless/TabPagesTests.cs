using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What a set of tabs does with the pages it shows: when each is built, how long it stays, and where focus goes as it leaves.</summary>
[Collection(AllocationBudgets.Name)]
public class TabPagesTests
{
    public static TheoryData<PanelMount> Mounts => [PanelMount.WhileSelected, PanelMount.OnceSelected, PanelMount.Always];

    public static TheoryData<string> Skins => ["Win", "Mac", "Adw", "Ios"];

    /// <summary>Whether any of a node shows in its window, hidden as it may be by itself or by what holds it.</summary>
    static bool Seen(Node node)
    {
        for (var n = node; n.IsAlive; n = n.Parent)
        {
            if (n.Style.Hidden)
            {
                return false;
            }
        }

        return node.WindowBounds() is var b && !b.Box.Intersect(b.Clip).IsEmpty;
    }

    /// <summary>Tabs over three pages of a field each, in a window that shows them under a row 20 pixels high.</summary>
    sealed class Set
    {
        public readonly Tabs<string> Tabs = new("a");
        public readonly Dictionary<string, Node> Tab = [], Panel = [], Field = [];
        public readonly List<string> Built = [];
        public Node Outside;

        public Node Make(PanelMount mount, Func<Node, Node>? look = null)
        {
            var list = Tabs.List(Div().FlexRow().H(20).FlexNone());
            var body = Div().FlexCol().Flex1().MinH(0);
            foreach (string v in new[] { "a", "b", "c" })
            {
                list.Child(Tab[v] = Tabs.Tab(Div().Size(20).Label(v), v));
                Tabs.Panel(body, v, () =>
                {
                    Built.Add(v);
                    return Panel[v] = (look ?? (static n => n))(Div().FlexCol().Flex1().MinH(0).Child(Field[v] = TextField().H(20)));
                }, mount);
            }

            return Tabs.Root(Div().SizeFull().FlexCol().Children(list, body, Outside = TextField().H(20).FlexNone()));
        }

        public IEnumerable<string> Shown => Panel.Where(static p => p.Value.IsAlive && Seen(p.Value)).Select(static p => p.Key);
    }

    [Fact]
    public void A_panel_is_built_when_its_lifetime_says_and_stays_as_long() => TestWindow.Run(() =>
    {
        foreach (var (mount, first, then, back) in new (PanelMount, string, string, string)[]
        {
            (PanelMount.WhileSelected, "a", "ab", "aba"),
            (PanelMount.OnceSelected, "a", "ab", "ab"),
            (PanelMount.Always, "abc", "abc", "abc"),
        })
        {
            var set = new Set();
            using var w = new TestWindow(() => set.Make(mount));
            string.Concat(set.Built).Should().Be(first, "{0}", mount);
            var a = set.Panel["a"];
            set.Tabs.Value.Value = "b";
            w.Draw();
            string.Concat(set.Built).Should().Be(then, "{0}", mount);
            w.Advance(TimeSpan.FromMilliseconds(50));
            a.IsAlive.Should().Be(mount != PanelMount.WhileSelected, "{0}", mount);
            set.Tabs.Value.Value = "a";
            w.Draw();
            string.Concat(set.Built).Should().Be(back, "{0}", mount);
        }
    });

    [Theory]
    [MemberData(nameof(Mounts))]
    public void The_panel_left_is_gone_in_the_frame_that_shows_the_new_one(PanelMount mount) => TestWindow.Run(() =>
    {
        var set = new Set();
        using var w = new TestWindow(() => set.Make(mount), new Size(300, 240));
        foreach (string next in new[] { "b", "a", "c", "b" })
        {
            set.Tabs.Value.Value = next;
            w.Draw();
            set.Shown.Should().Equal(next);
            set.Panel[next].WindowBounds().Box.Should().Be(new Bounds(0, 20, 300, 200));
        }
    });

    [Theory]
    [MemberData(nameof(Mounts))]
    public void A_panel_with_a_closing_transition_stays_until_it_ends(PanelMount mount) => TestWindow.Run(() =>
    {
        var set = new Set();
        using var w = new TestWindow(() => set.Make(mount, static n => n.Transition(StyleProps.Opacity, 100).When(NodeStates.Ending, static s => s.Opacity(0))), new Size(300, 240));
        set.Tabs.Value.Value = "b";
        w.Draw();
        set.Shown.Should().Equal("a", "b");
        w.Advance(TimeSpan.FromMilliseconds(50));
        set.Shown.Should().Equal("a", "b");
        w.Advance(TimeSpan.FromMilliseconds(100));
        set.Shown.Should().Equal("b");
    });

    [Theory]
    [MemberData(nameof(Mounts))]
    public void Focus_in_the_panel_left_goes_to_the_tab_chosen(PanelMount mount) => TestWindow.Run(() =>
    {
        var set = new Set();
        using var w = new TestWindow(() => set.Make(mount));
        set.Field["a"].Focus();
        w.Draw();
        set.Tabs.Value.Value = "b";
        w.Draw();
        set.Tab["b"].IsFocused.Should().BeTrue();
        set.Panel["b"].Focus();
        using (Reactive.BatchScope())
        {
            set.Tabs.Value.Value = "a";
            set.Tabs.Value.Value = "c";
        }

        w.Draw();
        set.Tab["c"].IsFocused.Should().BeTrue();
        w.Type("x");
        set.Field["c"].Text.Should().BeEmpty();
    });

    [Theory]
    [MemberData(nameof(Mounts))]
    public void Focus_outside_the_panel_left_or_moved_by_the_app_stays(PanelMount mount) => TestWindow.Run(() =>
    {
        var set = new Set();
        using var w = new TestWindow(() => set.Make(mount));
        set.Outside.Focus();
        set.Tabs.Value.Value = "b";
        w.Draw();
        set.Outside.IsFocused.Should().BeTrue();
        set.Field["b"].Focus();
        set.Tabs.Value.Value = "c";
        set.Field["c"].Focus();
        w.Draw();
        set.Field["c"].IsFocused.Should().BeTrue();
    });

    [Fact]
    public void A_change_of_panel_allocates_nothing_once_each_is_built() => TestWindow.Run(() =>
    {
        foreach (var mount in new[] { PanelMount.OnceSelected, PanelMount.Always })
        {
            var set = new Set();
            using var w = new TestWindow(() => set.Make(mount));
            string[] values = ["a", "b", "c"];
            w.CheckAllocations(i => set.Tabs.Value.Value = values[i % 3]);
        }
    });

    /// <summary>A skin's tab view over three pages, given the window's room or none.</summary>
    static Node View(string skin, Signal<int> value, Func<int, Node> page, bool room)
    {
        Func<Node> Of(int i) => () => page(i);
        Node Sized(Node n) => room ? n.Flex1().MinH(0) : n;
        return skin switch
        {
            "Win" => Win.Root(Div().SizeFull().FlexCol().Child(Sized(Win.SelectorBar(value, [(0, "One", Of(0)), (1, "Two", Of(1)), (2, "Three", Of(2))])))),
            "Mac" => Mac.Root(Div().SizeFull().FlexCol().Child(Sized(Mac.TabView(value, [(0, "One", Of(0)), (1, "Two", Of(1)), (2, "Three", Of(2))])))),
            "Adw" => Adw.Root(Div().SizeFull().FlexCol().Child(Sized(Adw.ViewSwitcher(value, [(0, "One", null, Of(0)), (1, "Two", null, Of(1)), (2, "Three", null, Of(2))])))),
            _ => Ios.Root(Div().SizeFull().FlexCol().Child(Ios.Tabs(new IosTabs(value, [new IosTab(static () => "One", s_icon, Of(0)), new IosTab(static () => "Two", s_icon, Of(1)), new IosTab(static () => "Three", s_icon, Of(2))])))),
        };
    }

    static readonly SvgDocument s_icon = SvgDocument.Parse("""<svg viewBox="0 0 24 24"><path d="M4 4 L20 4 L20 20 Z"/></svg>""");

    [Theory]
    [MemberData(nameof(Skins))]
    public void A_skins_page_is_built_the_first_time_it_shows_and_kept(string skin) => TestWindow.Run(() =>
    {
        var value = Signal(0);
        var built = new List<int>();
        using var w = new TestWindow(() => View(skin, value, i => { built.Add(i); return Text("Page " + i); }, room: true), new Size(400, 600));
        built.Should().Equal(0);
        value.Value = 2;
        w.Draw();
        built.Should().Equal(0, 2);
        value.Value = 0;
        w.Draw();
        value.Value = 2;
        w.Draw();
        built.Should().Equal(0, 2);
    });

    [Theory]
    [MemberData(nameof(Skins))]
    public void A_skins_page_fills_the_room_its_view_is_given_and_is_drawn_where_the_last_was(string skin) => TestWindow.Run(() =>
    {
        var value = Signal(0);
        var pages = new Node[3];
        using var w = new TestWindow(() => View(skin, value, i => pages[i] = Div().Flex1().MinH(0).OverflowYScroll().Child(Div().H(5000)), room: true), new Size(400, 600));
        w.Advance(TimeSpan.FromMilliseconds(500));
        var box = pages[0].WindowBounds().Box;
        box.Height.Should().BeInRange(450, 600);
        pages[0].ScrollState().Range.Height.Should().BeGreaterThan(4000);
        foreach (int next in new[] { 1, 2, 0 })
        {
            value.Value = next;
            w.Draw();
            pages[next].WindowBounds().Box.Should().Be(box);
            pages.Count(static p => p.IsAlive && Seen(p)).Should().Be(1);
        }
    });

    [Theory]
    [InlineData("Win")]
    [InlineData("Mac")]
    [InlineData("Adw")]
    public void A_skins_view_with_no_room_of_its_own_is_as_tall_as_its_page(string skin) => TestWindow.Run(() =>
    {
        var value = Signal(0);
        var pages = new Node[3];
        using var w = new TestWindow(() => View(skin, value, i => pages[i] = Div().H(50 + 30 * i).FlexNone(), room: false), new Size(400, 600));
        float Around() => pages[value.Peek()].Parent.Parent.Parent.Layout.Height;
        pages[0].Layout.Height.Should().Be(50);
        float first = Around();
        value.Value = 2;
        w.Draw();
        pages[2].Layout.Height.Should().Be(110);
        (Around() - first).Should().Be(60);
    });

    [Theory]
    [MemberData(nameof(Skins))]
    public void Focus_in_a_skins_page_goes_to_the_tab_chosen(string skin) => TestWindow.Run(() =>
    {
        var value = Signal(0);
        var fields = new Node[3];
        using var w = new TestWindow(() => View(skin, value, i => Div().Child(fields[i] = TextField().H(20)), room: true), new Size(400, 600));
        fields[0].Focus();
        w.Draw();
        value.Value = 1;
        w.Draw();
        (w.Tree.Focus?.Role, w.Tree.Focus?.Name).Should().Be((Role.Tab, "Two"));
    });

    [Fact]
    public void An_app_lays_out_a_selector_bar_with_a_button_at_its_end() => TestWindow.Run(() =>
    {
        var value = Signal(0);
        Node page = default, bar = default;
        int made = 0;
        using var w = new TestWindow(() => Win.Root(Div().SizeFull().FlexCol().Child(
            Win.SelectorBar(value, [(0, "One", () => page = Div().Flex1().MinH(0)), (1, "Two", static () => Text("Two"))], "Pages",
                titles => bar = Div().FlexRow().ItemsCenter().Px(12).Py(6).Gap(12).BorderB(1).Children(titles.Flex1(), Win.Button("New").OnClick(_ => made++)))
            .Flex1().MinH(0))), new Size(400, 600));
        w.Get(Role.TabList, "Pages").Bounds.X.Should().Be(12);
        var button = w.Get(Role.Button, "New").Bounds;
        (button.X + button.Width).Should().Be(388);
        bar.Layout.Width.Should().Be(400);
        page.WindowBounds().Box.Should().Be(new Bounds(0, bar.Layout.Height, 400, 600 - bar.Layout.Height));
        w.Click(w.Get(Role.Button, "New"));
        made.Should().Be(1);
        w.Click(w.Get(Role.Tab, "Two"));
        value.Value.Should().Be(1);
    });
}
