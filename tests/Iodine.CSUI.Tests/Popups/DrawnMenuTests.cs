using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Where the host has no system menus, as on Linux, a node's native menu and that of a list's row are drawn in the window by the skin whose
/// root holds them. The host here stands for Linux's: it refuses to show a menu.
/// </summary>
public sealed class DrawnMenuTests
{
    sealed record Delete;
    sealed record Archive;
    sealed record Flag;

    static readonly TimeSpan Settled = TimeSpan.FromMilliseconds(500);

    static readonly Dictionary<string, (Func<Node, Node> Root, Func<Node, Func<NativeMenu?>, Node> Over)> s_skins = new()
    {
        ["Adw"] = (Adw.Root, Adw.ContextMenu),
        ["Win"] = (Win.Root, Win.ContextMenu),
        ["Mac"] = (Mac.Root, Mac.ContextMenu),
        ["Ios"] = (Ios.Root, Ios.ContextMenu),
    };

    public static TheoryData<string, string> SkinsAndWays() => [.. from skin in s_skins.Keys from way in s_ways select (skin, way)];

    static readonly string[] s_ways = ["press", "menu key", "Shift+F10"];

    sealed class Rig : IDisposable
    {
        public readonly Signal<int[]> Items = Signal<int[]>([.. Enumerable.Range(1, 100)]);
        public readonly List<string> Log = [];
        public readonly ListBox<int> Box;
        public readonly TestWindow W;
        public Node Page, Board, Field;

        public Rig(bool reuses = true, string? skin = "Adw", PlatformKind platform = PlatformKind.Linux, bool shows = false, bool virtualFocus = false,
            Func<Rig, Node, Node>? around = null, Func<Rig, int, NativeMenu?>? menu = null)
        {
            PlatformConventions.Current = PlatformConventions.For(platform);
            Box = new ListBox<int>(new ListCollection<int, int>(() => Items.Value, static k => k, static k => $"Item {k}"), new SelectionModel<int>(SelectionMode.Multiple))
            {
                UsesVirtualFocus = virtualFocus,
                RowMenu = key => menu is not null ? menu(this, key) : new NativeMenu($"Item {key}",
                    NativeMenuItem.For("Delete", new Delete()), NativeMenuItem.Run("Tell", () => Log.Add($"told {key} of {string.Join(",", Box!.List.Selected)}"))),
            };
            W = new TestWindow(() =>
            {
                Node list;
                if (reuses)
                {
                    var rows = VirtualList<int>(() => Items.Value, 20, row => Box.Item(
                        Div().H(20).Child(Text(() => $"Item {row.Item}")).OnAction<Delete>(_ => Log.Add($"deleted {row.Item}")), row, static k => k));
                    Box.Layout = rows;
                    list = Box.Root(rows.Node.H(200).W(300));
                }
                else
                {
                    list = Box.Root(Div().FlexCol().W(300).H(200).OverflowScroll()).For(() => Items.Value, k => Box.Item(
                        Div().H(20).FlexNone().Child(Text($"Item {k}")).OnAction<Delete>(_ => Log.Add($"deleted {k}")), k));
                }

                Board = Div().W(300).H(100).FlexNone().Focusable().Label("Board").OnAction<Delete>(_ => Log.Add("deleted the board"))
                    .NativeContextMenu(() => new NativeMenu("Board", NativeMenuItem.For("Delete", new Delete()), NativeMenuItem.Run("Tell", () => Log.Add("told of the board"))));
                Field = Div().W(300).H(20).FlexNone().Focusable().OnClick(_ => Log.Add("pressed"));
                Page = Div().SizeFull().P(10).FlexCol().ItemsStart().OnAction<Delete>(_ => Log.Add("deleted the page")).Children(around?.Invoke(this, list) ?? list, Board, Field);
                return skin is null ? Page : s_skins[skin].Root(Page);
            }, new Size(600, 500));
            W.Host.ShowsMenus = shows;
            W.Draw();
        }

        public Rig Ask(Node node, string way)
        {
            if (way == "press")
            {
                W.Click(node, MouseButton.Right);
            }
            else
            {
                W.Click(node);
                W.Key(way == "menu key" ? Key.Menu : Key.F10, way == "menu key" ? Modifiers.None : Modifiers.Shift);
            }

            return Settle();
        }

        public Rig Settle()
        {
            W.Draw().Advance(Settled).Draw();
            return this;
        }

        public Rig Choose(string title)
        {
            W.Click(W.Get(Role.MenuItem, title));
            return Settle();
        }

        public int Open => W.QueryAll(Role.Menu).Count;

        public int Current => Box.List.Collection.KeyAt(Box.List.FocusedIndex);

        public void Dispose() => W.Dispose();
    }

    [Theory]
    [MemberData(nameof(SkinsAndWays))]
    public void The_menu_of_a_row_opens_and_acts_on_the_row(string skin, string way) => TestWindow.Run(() =>
    {
        using var r = new Rig(skin: skin);
        r.Ask(r.Box.List.RowOf(3), way);
        r.Open.Should().Be(1);
        r.Box.List.Selected.Should().Equal(3);
        r.W.QueryAll(Role.MenuItem).Select(static i => i.Name).Should().Equal("Delete", "Tell");
        r.Choose("Tell");
        r.Open.Should().Be(0);
        r.Ask(r.Box.List.RowOf(4), way).Choose("Delete");
        r.Log.Should().Equal("told 3 of 3", "deleted 4");
        r.W.Host.Menus.Should().BeEmpty();
    });

    [Theory]
    [MemberData(nameof(SkinsAndWays))]
    public void The_menu_of_a_node_opens_and_acts_on_the_node(string skin, string way) => TestWindow.Run(() =>
    {
        using var r = new Rig(skin: skin);
        r.W.Click(r.Box.List.RowOf(3));
        r.Ask(r.Board, way);
        r.Open.Should().Be(1);
        r.Choose("Delete");
        r.Ask(r.Board, way).Choose("Tell");
        r.Log.Should().Equal("deleted the board", "told of the board");
    });

    [Fact]
    public void The_pointers_menu_is_at_the_pointer_and_the_keys_under_the_row() => TestWindow.Run(() =>
    {
        using var r = new Rig();
        var row = r.Box.List.RowOf(3);
        r.W.Click(new Point(120, 45), MouseButton.Right);
        r.Settle();
        var menu = r.W.Get(Role.Menu).Bounds;
        (menu.X, menu.Y).Should().Be((122, 40), "as the skin's own context menu is");
        r.W.Key(Key.Escape);
        r.Settle().Ask(row, "menu key");
        menu = r.W.Get(Role.Menu).Bounds;
        var box = row.WindowBounds().Box;
        (menu.X, menu.Y).Should().Be((box.X, box.Y + box.Height));
    });

    [Fact]
    public void A_button_held_from_the_press_chooses_what_it_is_let_go_over() => TestWindow.Run(() =>
    {
        using var r = new Rig();
        r.W.Press(r.Box.List.RowOf(3), MouseButton.Right);
        r.Settle();
        r.Open.Should().Be(1);
        r.W.Hover(r.W.Get(Role.MenuItem, "Tell")).Release(MouseButton.Right);
        r.Settle();
        r.Log.Should().Equal("told 3 of 3");
        r.Open.Should().Be(0);
    });

    [Fact]
    public void Where_menus_open_as_the_button_comes_up_it_opens_then_and_stays() => TestWindow.Run(() =>
    {
        using var r = new Rig(skin: "Win", platform: PlatformKind.Windows);
        r.W.Press(r.Box.List.RowOf(3), MouseButton.Right);
        r.Settle();
        r.Open.Should().Be(0);
        r.W.Release(MouseButton.Right);
        r.Settle();
        r.Open.Should().Be(1);
        r.Choose("Tell");
        r.Log.Should().Equal("told 3 of 3");
    });

    [Theory]
    [InlineData("press")]
    [InlineData("menu key")]
    public void Escape_closes_it_and_gives_focus_back(string way) => TestWindow.Run(() =>
    {
        using var r = new Rig();
        r.Ask(r.Box.List.RowOf(3), way);
        r.W.Focused.Should().NotBe(r.Box.List.RowOf(3));
        r.W.Key(Key.Escape);
        r.Settle();
        r.Open.Should().Be(0);
        r.W.Focused.Should().Be(r.Box.List.RowOf(3));
        r.Log.Should().BeEmpty();
    });

    [Theory]
    [InlineData(MouseButton.Left)]
    [InlineData(MouseButton.Right)]
    public void A_press_outside_closes_it_and_does_nothing_else(MouseButton button) => TestWindow.Run(() =>
    {
        using var r = new Rig();
        r.Ask(r.Box.List.RowOf(1), "press");
        r.W.Click(button == MouseButton.Left ? r.Field : r.Box.List.RowOf(9), button);
        r.Open.Should().Be(0, "no second menu opens for the press that closes the first");
        r.Settle();
        r.Open.Should().Be(0);
        r.Box.List.Selected.Should().Equal(1);
        r.Log.Should().BeEmpty();
        r.Ask(r.Box.List.RowOf(9), "press").Choose("Tell");
        r.Log.Should().Equal("told 9 of 9");
        r.Ask(r.Box.List.RowOf(1), "press");
        r.W.Click(r.Board, button);
        r.Settle();
        r.Open.Should().Be(0);
        r.Ask(r.Board, "press").Choose("Tell");
        r.Log.Should().Equal("told 9 of 9", "told of the board");
    });

    [Fact]
    public void A_press_that_closes_one_with_no_motion_of_its_own_opens_no_other() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.For(PlatformKind.Linux);
        int drawn = 0;
        static Node Card(string name) => Div().W(100).H(50).FlexNone().NativeContextMenu(new NativeMenu("", NativeMenuItem.Run(name, static () => { })));
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().DrawsMenus(asked =>
        {
            drawn++;
            var menu = new ContextMenu<NativeMenuItem>(asked.Items);
            asked.Place(menu.Popover(() => Div().W(50).H(20)));
            menu.ShowAt(asked.At, asked.Pointer);
        }).Children(Card("One"), Card("Two")));
        w.Host.ShowsMenus = false;
        w.Draw().Click(new Point(20, 20), MouseButton.Right);
        w.QueryAll(Role.Menu).Should().HaveCount(1);
        w.Click(new Point(20, 90), MouseButton.Right);
        w.QueryAll(Role.Menu).Should().BeEmpty();
        w.Click(new Point(20, 90), MouseButton.Right);
        w.QueryAll(Role.Menu).Should().HaveCount(1);
        drawn.Should().Be(2);
    });

    [Fact]
    public void The_key_for_menus_opens_no_second_one_from_an_open_one() => TestWindow.Run(() =>
    {
        int pages = 0;
        using var r = new Rig();
        r.Page.NativeContextMenu(() =>
        {
            pages++;
            return new NativeMenu("Page", NativeMenuItem.Run("Reload", static () => { }));
        });
        r.Ask(r.Box.List.RowOf(3), "menu key");
        r.W.Key(Key.F10, Modifiers.Shift);
        r.Settle();
        r.Open.Should().Be(1);
        r.W.Query(Role.MenuItem, "Reload").Should().BeNull();
        r.W.Key(Key.Escape);
        r.Settle().Ask(r.Field, "menu key");
        r.W.Query(Role.MenuItem, "Reload").Should().NotBeNull();
    });

    static int[] Changed(string how) => how switch
    {
        "two before it" => [-1, 0, .. Enumerable.Range(1, 100)],
        "two fewer before it" => [3, 4, .. Enumerable.Range(5, 96)],
        "the other way round" => [8, 7, 6, 5, 4, 3, 2, 1, .. Enumerable.Range(9, 92)],
        "gone" => [1, 2, 3, .. Enumerable.Range(5, 96)],
        "out of view" => [.. Enumerable.Range(-50, 54), 4, .. Enumerable.Range(5, 96)],
        _ => [],
    };

    public static TheoryData<bool, string, string> Kept() => [.. from reuses in new[] { true, false } from way in s_ways[..2]
        from how in new[] { "two before it", "two fewer before it", "the other way round" } select (reuses, way, how)];

    [Theory]
    [MemberData(nameof(Kept))]
    public void It_acts_on_the_item_it_opened_for_whatever_the_list_does_meanwhile(bool reuses, string way, string how) => TestWindow.Run(() =>
    {
        using var r = new Rig(reuses);
        r.Ask(r.Box.List.RowOf(4), way);
        r.Items.Value = Changed(how);
        r.Settle();
        r.Open.Should().Be(1);
        r.Choose("Delete");
        r.Log.Should().Equal("deleted 4");
        r.W.Focused.Should().Be(r.Box.List.RowOf(4));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void It_acts_on_the_item_also_once_that_has_a_row_made_anew(bool reuses) => TestWindow.Run(() =>
    {
        using var r = new Rig(reuses);
        var row = r.Box.List.RowOf(4);
        r.Ask(row, "press");
        r.Items.Value = Changed("gone");
        r.W.Draw();
        r.Items.Value = [.. Enumerable.Range(1, 100)];
        r.Settle();
        r.W.Get(Role.MenuItem, "Delete").Has(AccessStates.Disabled).Should().BeFalse();
        r.Choose("Delete");
        r.Log.Should().Equal("deleted 4");
    });

    [Fact]
    public void While_no_row_shows_the_item_it_acts_from_the_list() => TestWindow.Run(() =>
    {
        using var r = new Rig();
        r.Ask(r.Box.List.RowOf(4), "press");
        r.Items.Value = Changed("out of view");
        r.Settle().Choose("Delete");
        r.Log.Should().Equal("deleted the page");
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Once_the_item_has_gone_it_does_nothing_to_another(bool reuses) => TestWindow.Run(() =>
    {
        using var r = new Rig(reuses);
        r.Ask(r.Box.List.RowOf(4), "press");
        r.Items.Value = Changed("gone");
        r.Settle().Choose("Tell");
        r.Log.Should().BeEmpty();
        if (r.Open == 1)
        {
            r.W.Key(Key.Escape);
            r.Settle();
        }

        r.Open.Should().Be(0);
        r.Current.Should().Be(5);
        r.W.Focused.Should().Be(r.Box.List.RowOf(5));
    });

    [Fact]
    public void A_menu_of_a_node_that_goes_does_nothing_and_closes_as_ever() => TestWindow.Run(() =>
    {
        var shows = Signal(true);
        var log = new List<string>();
        using var w = new TestWindow(() => Adw.Root(Div().SizeFull().FlexCol()).Show(() => shows.Value,
            () => Div().W(100).H(50).Label("Card").NativeContextMenu(new NativeMenu("", NativeMenuItem.Run("Tell", () => log.Add("told"))))));
        w.Host.ShowsMenus = false;
        w.Draw().Click(new Point(20, 20), MouseButton.Right).Advance(Settled);
        shows.Value = false;
        w.Draw();
        w.Get(Role.MenuItem, "Tell");
        w.Key(Key.Down).Key(Key.Enter).Advance(Settled);
        log.Should().BeEmpty();
        w.Key(Key.Escape).Advance(Settled);
        w.Query(Role.Menu).Should().BeNull();
    });

    [Fact]
    public void Items_show_their_state_and_follow_it_while_the_menu_is_open() => TestWindow.Run(() =>
    {
        Signal<bool> can = Signal(false), on = Signal(true);
        var name = Signal("Archive");
        int made = 0;
        using var r = new Rig(menu: (r, key) => new NativeMenu("",
            NativeMenuItem.Separator(),
            NativeMenuItem.For("Archive", new Archive()).Label(() => name.Value).Enabled(() => can.Value),
            NativeMenuItem.Standard(MenuRole.Quit),
            NativeMenuItem.Separator(), NativeMenuItem.Separator(),
            NativeMenuItem.Run("Pinned", () => r.Log.Add($"pinned {key}")).Checked(() => on.Value),
            NativeMenuItem.Of("Move to", () =>
            {
                made++;
                return new NativeMenu("", NativeMenuItem.Run("Inbox", () => r.Log.Add($"moved {key}")), NativeMenuItem.For("Delete", new Delete()));
            }),
            NativeMenuItem.Of("Nothing", static () => null)));
        r.W.Window.Keymap = new Keymap().Bind("ctrl-j", new Archive());
        r.Box.List.RowOf(3).Parent.OnAction<Archive>(_ => r.Log.Add("archived"));
        r.Ask(r.Box.List.RowOf(3), "press");
        made.Should().Be(1);
        r.W.QueryAll(Role.MenuItem).Select(static i => i.Name).Should().Equal("Archive", "Move to");
        var line = r.W.Get(Role.Separator).Bounds;
        line.Y.Should().BeInRange(r.W.Get(Role.MenuItem, "Archive").Bounds.Y, r.W.Get(Role.MenuItemCheckBox, "Pinned").Bounds.Y);
        r.W.Get(Role.MenuItem, "Archive").Has(AccessStates.Disabled).Should().BeTrue();
        r.W.Get(Role.MenuItemCheckBox, "Pinned").Has(AccessStates.Checked).Should().BeTrue();
        Drawn(r.W.Get(Role.MenuItem, "Archive").Node).Should().Be("ArchiveCtrl+J");
        (can.Value, on.Value, name.Value) = (true, false, "Archive it");
        r.Settle();
        r.W.Get(Role.MenuItem, "Archive it").Has(AccessStates.Disabled).Should().BeFalse();
        r.W.Get(Role.MenuItemCheckBox, "Pinned").Has(AccessStates.Checked).Should().BeFalse();

        r.W.Click(r.W.Get(Role.MenuItem, "Move to"));
        r.Settle();
        r.Items.Value = Changed("two before it");
        r.Settle().Choose("Delete");
        r.Ask(r.Box.List.RowOf(5), "press");
        r.W.Click(r.W.Get(Role.MenuItem, "Move to"));
        r.Settle().Choose("Inbox");
        r.Log.Should().Equal("deleted 3", "moved 5");
        made.Should().Be(2);
        r.Open.Should().Be(0);
    });

    static string Drawn(Node node) => (node.Store.Ui[node.Id].Flags & UiFlags.Text) != 0 ? $"{node.Text}" : string.Concat(node.ChildNodes.Select(Drawn));

    [Fact]
    public void Keys_an_item_presses_go_to_what_had_focus() => TestWindow.Run(() =>
    {
        var log = new List<string>();
        Node field = default;
        using var w = new TestWindow(() => Adw.Root(Div().SizeFull().FlexCol()).Children(
            field = Div().W(200).H(30).Focusable().OnKeyDown(k => { log.Add($"{k.Key}"); return k.Key == Key.J; }),
            Div().W(200).H(30).Label("Card").NativeContextMenu(new NativeMenu("", NativeMenuItem.Press("Jump", "j")))));
        w.Host.ShowsMenus = false;
        w.Draw().Click(field).Click(new Point(20, 45), MouseButton.Right).Advance(Settled);
        w.Click(w.Get(Role.MenuItem, "Jump")).Advance(Settled);
        log.Should().Equal("J");
        w.Focused.Should().Be(field);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void In_a_popover_or_a_dialog_it_opens_over_that_one_which_stays(bool modal) => TestWindow.Run(() =>
    {
        var popover = new Popover();
        var dialog = new Dialog();
        using var r = new Rig(around: (r, list) =>
        {
            var button = Div().W(80).H(20).FlexNone().Label("Open");
            return modal
                ? dialog.Trigger(button).FollowedBy(dialog.Portal(() => dialog.Popup(Div().P(10).Child(list))))
                : popover.Trigger(button).FollowedBy(popover.Portal(() => popover.Positioner(Div()).Child(popover.Popup(Div().P(10).Child(list)))));
        });
        bool IsOpen() => modal ? dialog.Open : popover.Open;
        r.W.Click(r.W.Get(Role.Button, "Open"));
        r.Settle();
        foreach (string way in s_ways)
        {
            r.Ask(r.Box.List.RowOf(3), way);
            r.Open.Should().Be(1);
            IsOpen().Should().BeTrue();
            r.Choose("Tell");
            r.Open.Should().Be(0);
            IsOpen().Should().BeTrue();
            r.Ask(r.Box.List.RowOf(4), way);
            r.W.Key(Key.Escape);
            r.Settle();
            IsOpen().Should().BeTrue();
            r.W.Focused.Should().Be(r.Box.List.RowOf(4));
        }

        r.Ask(r.Box.List.RowOf(3), "press");
        popover.Hide();
        dialog.Hide();
        r.Settle();
        r.Open.Should().Be(0);
        r.Log.Should().Equal("told 3 of 3", "told 3 of 3", "told 3 of 3");
        r.Ask(r.Board, "press").Choose("Tell");
        r.Log[^1].Should().Be("told of the board");
    });

    public static TheoryData<string, PlatformKind, bool, bool, string> Both() => [.. from s in new[] { ("Adw", PlatformKind.Linux), ("Win", PlatformKind.Windows), ("Mac", PlatformKind.MacOS) }
        from shows in new[] { false, true } from virtualFocus in new[] { false, true } from way in s_ways select (s.Item1, s.Item2, shows, virtualFocus, way)];

    [Theory]
    [MemberData(nameof(Both))]
    public void Of_a_list_with_a_row_menu_and_a_skins_menu_over_it_one_opens(string skin, PlatformKind platform, bool shows, bool virtualFocus, string way) => TestWindow.Run(() =>
    {
        int drawn = 0;
        using var r = new Rig(skin: skin, platform: platform, shows: shows, virtualFocus: virtualFocus, around: (r, list) => s_skins[skin].Over(list, () =>
        {
            drawn++;
            return r.Box.List.TrySelectForMenu(out int key) ? new NativeMenu("", NativeMenuItem.Run("Tell", () => r.Log.Add($"told {key} of {string.Join(",", r.Box.List.Selected)}"))) : null;
        }));
        r.Ask(r.Box.List.RowOf(3), way);
        drawn.Should().Be(0);
        (r.Open, r.W.Host.Menus.Count).Should().Be(shows ? (0, 1) : (1, 0));
        r.Box.List.Selected.Should().Equal(3);
        r.Items.Value = [1, 2, 3];
        r.Settle();
        r.W.Key(Key.Escape);
        r.Settle();
        r.W.Click(new Point(60, 150), button: MouseButton.Right);
        r.Settle();
        drawn.Should().Be(1, "where no row is, the menu over the list is the one");
    });

    [Theory]
    [InlineData(PlatformKind.Linux, false)]
    [InlineData(PlatformKind.Linux, true)]
    [InlineData(PlatformKind.Windows, false)]
    [InlineData(PlatformKind.Windows, true)]
    public void A_press_for_which_the_app_opens_a_menu_of_its_own_opens_no_native_one(PlatformKind platform, bool shows) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.For(platform);
        bool opens = true;
        var menu = new ContextMenu<string>(new ListCollection<string, string>(static () => ["Of the app"], static t => t, static t => t));
        using var w = new TestWindow(() => Adw.Root(Div().SizeFull()).Children(
            Div().W(200).H(200).NativeContextMenu(new NativeMenu("", NativeMenuItem.Run("Of the node", static () => { })))
                .OnMouseDown(d => Open(d.Button, d.Position, d.Pointer, false)).OnMouseUp(u => Open(u.Button, u.Position, u.Pointer, true)),
            Adw.ContextMenu(Div(), menu, () => [Adw.MenuItem(menu, "Of the app")])));
        void Open(MouseButton button, Point at, PointerKind by, bool released)
        {
            if (opens && button == MouseButton.Right && released == PlatformConventions.Current.ContextMenuOnRelease)
            {
                menu.ShowAt(at, by);
            }
        }

        w.Host.ShowsMenus = shows;
        w.Draw().Click(new Point(20, 20), MouseButton.Right).Advance(Settled);
        w.Get(Role.MenuItem, "Of the app");
        w.Query(Role.MenuItem, "Of the node").Should().BeNull();
        w.Host.Menus.Should().BeEmpty();
        w.Key(Key.Escape).Advance(Settled);
        opens = false;
        w.Click(new Point(20, 20), MouseButton.Right).Advance(Settled);
        (w.Host.Menus.Count + w.QueryAll(Role.MenuItem, "Of the node").Count).Should().Be(1);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Of_a_skins_menu_and_the_native_one_of_a_node_in_it_the_inner_opens(bool shows) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.For(PlatformKind.Linux);
        Node card = default, beside = default;
        using var w = new TestWindow(() => Adw.Root(Div().SizeFull()).Child(
            Adw.ContextMenu(Div().SizeFull().FlexCol(), new NativeMenu("", NativeMenuItem.Run("Of the page", static () => { }))).Children(
                card = Div().W(100).H(50).Focusable().NativeContextMenu(new NativeMenu("Card", NativeMenuItem.Run("Of the card", static () => { }))),
                beside = Div().W(100).H(50).Focusable())));
        w.Host.ShowsMenus = shows;
        w.Draw();
        string[] Opened(Action ask)
        {
            ask();
            w.Advance(Settled);
            string[] names = [.. w.QueryAll(Role.MenuItem).Select(static i => i.Name!), .. w.Host.Menus.Select(static m => m.Menu.Title)];
            w.Host.Menus.Clear();
            w.Key(Key.Escape).Advance(Settled);
            return names;
        }

        string inner = shows ? "Card" : "Of the card";
        Opened(() => w.Click(card, MouseButton.Right)).Should().Equal(inner);
        Opened(() => w.Click(beside, MouseButton.Right)).Should().Equal("Of the page");
        Opened(() => w.Click(card).Key(Key.Menu)).Should().Equal(inner);
        Opened(() => w.Click(beside).Key(Key.Menu)).Should().Equal("Of the page");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Of_a_skins_menu_and_the_native_one_of_the_same_node_the_skins_opens(bool shows) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.For(PlatformKind.Linux);
        Node card = default;
        using var w = new TestWindow(() => Adw.Root(Div().SizeFull()).Child(
            Adw.ContextMenu(card = Div().W(100).H(50).Focusable(), new NativeMenu("", NativeMenuItem.Run("Of the app", static () => { })))
                .NativeContextMenu(new NativeMenu("", NativeMenuItem.Run("Of the node", static () => { })))));
        w.Host.ShowsMenus = shows;
        w.Draw();
        foreach (Action ask in new Action[] { () => w.Click(card, MouseButton.Right), () => w.Click(card).Key(Key.Menu) })
        {
            ask();
            w.Advance(Settled);
            w.QueryAll(Role.MenuItem).Select(static i => i.Name).Should().Equal("Of the app");
            w.Host.Menus.Should().BeEmpty();
            w.Key(Key.Escape).Advance(Settled);
        }
    });

    [Fact]
    public void Without_a_skins_root_a_menu_the_app_draws_over_the_list_opens_as_before() => TestWindow.Run(() =>
    {
        using var r = new Rig(skin: null, around: static (r, list) => Adw.ContextMenu(list, () =>
            r.Box.List.TrySelectForMenu(out int key) ? new NativeMenu("", NativeMenuItem.Run("Tell", () => r.Log.Add($"drawn {key}"))) : null));
        foreach (string way in s_ways)
        {
            r.Ask(r.Box.List.RowOf(3), way).Choose("Tell");
        }

        r.Log.Should().Equal("drawn 3", "drawn 3", "drawn 3");
    });

    [Theory]
    [InlineData("Win", PlatformKind.Windows)]
    [InlineData("Mac", PlatformKind.MacOS)]
    public void Where_the_system_has_menus_it_shows_them_and_the_skin_draws_none(string skin, PlatformKind platform) => TestWindow.Run(() =>
    {
        using var r = new Rig(skin: skin, platform: platform, shows: true);
        int nodes = UI.LiveCounts.Nodes;
        foreach (string way in s_ways)
        {
            r.Ask(r.Box.List.RowOf(3), way).Ask(r.Board, way);
        }

        r.W.Host.Menus.Select(static m => m.Menu.Title).Should().Equal("Item 3", "Board", "Item 3", "Board", "Item 3", "Board");
        r.Open.Should().Be(0);
        UI.LiveCounts.Nodes.Should().Be(nodes);
    });

    [Fact]
    public void Where_the_system_asks_for_menus_itself_none_is_drawn() => TestWindow.Run(() =>
    {
        using var r = new Rig(skin: "Ios", platform: PlatformKind.IOS);
        r.W.Host.TakesHolds = true;
        foreach (string way in s_ways)
        {
            r.Ask(r.Box.List.RowOf(3), way).Open.Should().Be(0);
            r.Ask(r.Board, way).Open.Should().Be(0);
        }

        foreach (var node in new[] { r.Box.List.RowOf(3), r.Board })
        {
            node.Focus();
            r.W.Key(Key.Menu);
            r.Settle().Open.Should().Be(0);
        }
    });

    [Fact]
    public void Without_a_skins_root_none_opens_and_the_key_goes_on() => TestWindow.Run(() =>
    {
        using var r = new Rig(skin: null);
        int nodes = UI.LiveCounts.Nodes;
        foreach (string way in s_ways)
        {
            r.Ask(r.Box.List.RowOf(3), way).Ask(r.Board, way);
        }

        r.Open.Should().Be(0);
        r.Box.List.Selected.Should().Equal(3);
        r.W.Focused.Should().Be(r.Board);
        UI.LiveCounts.Nodes.Should().Be(nodes);
        r.W.Window.Dispatch(new KeyDownEvent(Key.Menu, Modifiers.None, false)).Should().BeFalse();
    });

    [Theory]
    [InlineData("Escape")]
    [InlineData("an item")]
    [InlineData("a press outside")]
    public void Nothing_is_left_of_it_once_it_has_closed(string by) => TestWindow.Run(() =>
    {
        using var r = new Rig();
        void Once()
        {
            r.Ask(r.Box.List.RowOf(3), "press");
            switch (by)
            {
                case "Escape": r.W.Key(Key.Escape); break;
                case "an item": r.Choose("Tell"); break;
                default: r.W.Click(r.Field); break;
            }

            r.Settle();
            r.Open.Should().Be(0);
        }

        Once();
        var store = r.Page.Store;
        var before = (Reactive.LiveCounts, UI.LiveCounts, store.WatchCount, r.Page.ChildNodes.Count());
        for (int i = 0; i < 5; i++)
        {
            Once();
        }

        (Reactive.LiveCounts, UI.LiveCounts, store.WatchCount, r.Page.ChildNodes.Count()).Should().Be(before);
    });

    [Fact]
    public void What_draws_it_can_go_while_it_is_open_and_so_can_the_window() => TestWindow.Run(() =>
    {
        var counts = (Reactive.LiveCounts, UI.LiveCounts);
        var page = Signal(1);
        using (var w = new TestWindow(() => Div().SizeFull().Show(() => page.Value, static n => Adw.Root(Div().SizeFull()).Child(
            Div().W(100).H(50).NativeContextMenu(new NativeMenu("", NativeMenuItem.Run($"Tell {n}", static () => { })))))))
        {
            w.Host.ShowsMenus = false;
            w.Draw().Click(new Point(20, 20), MouseButton.Right).Advance(Settled);
            w.Get(Role.MenuItem, "Tell 1");
            page.Value = 2;
            w.Draw().Advance(Settled);
            w.Query(Role.Menu).Should().BeNull();
            w.Click(new Point(20, 20), MouseButton.Right).Advance(Settled);
            w.Get(Role.MenuItem, "Tell 2");
        }

        (Reactive.LiveCounts, UI.LiveCounts).Should().Be(counts);
    });

    [Fact]
    public void Nothing_is_left_of_it_once_the_popover_it_opened_in_has_gone() => TestWindow.Run(() =>
    {
        var popover = new Popover();
        var shows = Signal(true);
        using var w = new TestWindow(() => Adw.Root(Div().SizeFull()).Show(() => shows.Value, () => Div().Child(
            popover.Trigger(Div().W(80).H(20).Label("Open")).FollowedBy(popover.Portal(() => popover.Positioner(Div()).Child(popover.Popup(
                Div().W(100).H(50).Label("Card").NativeContextMenu(new NativeMenu("", NativeMenuItem.Run("Tell", static () => { }))))))))));
        w.Host.ShowsMenus = false;
        w.Draw();
        void Once(bool asks, bool hides = true)
        {
            w.Click(w.Get(Role.Button, "Open")).Advance(Settled);
            if (asks)
            {
                w.Click(w.Get(Role.Dialog), MouseButton.Right).Advance(Settled);
                w.Get(Role.MenuItem, "Tell");
            }

            if (hides)
            {
                popover.Hide();
            }
            else
            {
                shows.Value = false;
            }

            w.Advance(Settled).Draw();
            w.Query(Role.Menu).Should().BeNull();
            popover.Hide();
            shows.Value = true;
            w.Advance(Settled).Draw();
        }

        foreach (bool hides in new[] { true, false })
        {
            Once(asks: true, hides);
            Once(asks: false, hides);
            var before = (Reactive.LiveCounts, UI.LiveCounts);
            Once(asks: true, hides);
            Once(asks: false, hides);
            (Reactive.LiveCounts, UI.LiveCounts).Should().Be(before);
        }
    });

    [Fact]
    public void Once_what_draws_them_has_gone_none_is_drawn_in_its_place() => TestWindow.Run(() =>
    {
        var skinned = Signal(true);
        Node card = default, root = default;
        using var w = new TestWindow(() => Div().SizeFull().Show(() => skinned.Value,
            () => (root = Adw.Root(Div().SizeFull())).Child(Card()), () => Div().SizeFull().Child(Div().SizeFull().Child(Div().SizeFull().Child(Card())))));
        Node Card() => card = Div().W(100).H(50).NativeContextMenu(new NativeMenu("", NativeMenuItem.Run("Tell", static () => { })));
        w.Host.ShowsMenus = false;
        w.Draw();
        foreach (bool now in new[] { true, false, true, false })
        {
            skinned.Value = now;
            w.Draw().Click(new Point(20, 20), MouseButton.Right).Advance(Settled);
            w.QueryAll(Role.Menu).Should().HaveCount(now ? 1 : 0);
            (card.Store.MenuDrawerAround(card.Id) is not null).Should().Be(now);
            (card.Store.MenuDrawerAround(root.Id) is not null).Should().Be(now, "another node may have its id");
            w.Key(Key.Escape).Advance(Settled);
        }
    });

    [Fact]
    public void A_list_that_replaces_its_children_keeps_the_menu_and_lets_it_go() => TestWindow.Run(() =>
    {
        var cards = Signal<int[]>([1, 2, 3]);
        Node root = default;
        using var w = new TestWindow(() => root = Adw.Root(Div().SizeFull().FlexCol()).For(() => cards.Value,
            static n => Div().W(100).H(50).FlexNone().NativeContextMenu(new NativeMenu("", NativeMenuItem.Run($"Tell {n}", static () => { })))));
        w.Host.ShowsMenus = false;
        w.Draw().Click(new Point(20, 70), MouseButton.Right).Advance(Settled);
        cards.Value = [4, 2, 1, 5];
        w.Draw();
        w.Get(Role.MenuItem, "Tell 2");
        w.Key(Key.Escape).Advance(Settled);
        cards.Value = [2, 1];
        w.Draw();
        root.ChildNodes.Should().HaveCount(2);
    });

    [Fact]
    public void The_inner_of_two_draws_it_with_the_contexts_it_was_made_in() => TestWindow.Run(() =>
    {
        var name = new Context<string>("none");
        var drawn = new List<string>();
        Node card = default;
        Action<DrawnMenu> draw = asked =>
        {
            string seen = name.Value;
            var menu = new ContextMenu<NativeMenuItem>(asked.Items);
            asked.Place(menu.Popover(() =>
            {
                drawn.Add($"{seen} {name.Value} {asked.Pointer} {asked.At} {asked.Items.Count}");
                return Div().W(50).H(20);
            }));
            menu.ShowAt(asked.At, asked.Pointer);
        };
        using var w = new TestWindow(() => Provide(name, "outer", () => Div().SizeFull().FlexCol().DrawsMenus(draw).Children(
            Provide(name, "inner", () => Div().W(100).H(50).DrawsMenus(static _ => { }).DrawsMenus(draw).Child(
                card = Div().SizeFull().Focusable().NativeContextMenu(new NativeMenu("", NativeMenuItem.Run("Tell", static () => { }))))),
            Div().W(100).H(50).NativeContextMenu(new NativeMenu("", NativeMenuItem.Run("Tell", static () => { }), NativeMenuItem.Run("More", static () => { }))))));
        w.Host.ShowsMenus = false;
        w.Draw().Click(new Point(20, 20), MouseButton.Right).Key(Key.Escape).Advance(Settled);
        w.Click(new Point(20, 70), MouseButton.Right).Key(Key.Escape).Advance(Settled);
        w.Click(card).Key(Key.Menu).Advance(Settled);
        drawn.Should().Equal($"inner inner Mouse {new Point(20, 20)} 1", $"outer outer Mouse {new Point(20, 70)} 2", $"inner inner Keyboard {new Point(0, 50)} 1");
    });

    [Fact]
    public void What_opens_no_menu_leaves_nothing_and_the_press_goes_on() => TestWindow.Run(() =>
    {
        int asked = 0;
        Node card = default;
        string does = "nothing";
        using var w = new TestWindow(() => Div().SizeFull().DrawsMenus(menu =>
        {
            asked++;
            switch (does)
            {
                case "places it": menu.Place(new ContextMenu<NativeMenuItem>(menu.Items).Popover(static () => Div())); break;
                case "throws": menu.Place(new ContextMenu<NativeMenuItem>(menu.Items).Popover(static () => Div())); throw new InvalidOperationException("no menu today");
                case "places a box": menu.Place(Div()); break;
                case "places it twice": menu.Place(new ContextMenu<NativeMenuItem>(menu.Items).Popover(static () => Div())); menu.Place(new ContextMenu<NativeMenuItem>(menu.Items).Popover(static () => Div())); break;
                default: break;
            }
        }).Child(card = Div().W(100).H(50).Focusable().NativeContextMenu(new NativeMenu("", NativeMenuItem.Run("Tell", static () => { })))));
        w.Host.ShowsMenus = false;
        w.Draw().Click(card).Click(card, MouseButton.Right).Draw();
        var counts = (Reactive.LiveCounts, UI.LiveCounts);
        foreach (string what in new[] { "nothing", "places it" })
        {
            does = what;
            w.Window.Dispatch(new KeyDownEvent(Key.Menu, Modifiers.None, false)).Should().BeFalse();
            w.Draw();
            (Reactive.LiveCounts, UI.LiveCounts).Should().Be(counts);
        }

        foreach (var (what, message) in new[] { ("throws", "no menu today"), ("places a box", "Iodine: Only a popup's portal*"), ("places it twice", "Iodine: A drawn menu is placed once*") })
        {
            does = what;
            w.Invoking(static w => w.Click(new Point(20, 20), MouseButton.Right)).Should().Throw<Exception>().WithMessage(message);
            w.Release(MouseButton.Right).Draw();
            (Reactive.LiveCounts, UI.LiveCounts).Should().Be(counts);
        }

        asked.Should().Be(6);
    });

    [Fact]
    public void Text_draws_no_menus_and_only_a_context_menu_opens_at_a_point() => TestWindow.Run(() =>
    {
        FluentActions.Invoking(static () => Text("Hello").DrawsMenus(static _ => { })).Should().Throw<ArgumentException>().WithMessage("Iodine: Text can't draw menus*");
        FluentActions.Invoking(static () => new Menu<string>(new ListCollection<string, string>(static () => [], static t => t)).ShowAt(default, PointerKind.Mouse))
            .Should().Throw<InvalidOperationException>().WithMessage("Iodine: Only a context menu*");
    });

    [Fact]
    public void A_row_holds_nothing_until_its_menu_opens() => TestWindow.Run(() =>
    {
        using var r = new Rig();
        var store = r.Page.Store;
        Node a = r.Box.List.RowOf(3), b = r.Box.List.RowOf(4);
        store.MenuOf(a.Id).Should().BeNull();
        r.Ask(a, "press");
        store.MenuOf(a.Id).Should().NotBeNull();
        store.MenuOf(b.Id).Should().BeNull();
    });
}
