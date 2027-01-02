using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>One function gives every row of a list its context menu, and a secondary press selects the row it opens for.</summary>
public sealed class RowMenuTests
{
    sealed class Screen : IDisposable
    {
        public readonly List<string> Made = [];
        public readonly List<(ChangeReason Reason, PointerKind? By)> Heard = [];
        public readonly SelectableList<int> List;
        public readonly TestWindow Window;
        public readonly Dictionary<int, Node> Buttons = [];
        public Node Elsewhere, Body;
        public bool Refuses;

        public Screen(PlatformKind platform = PlatformKind.Windows, bool virtualFocus = false, SelectionMode mode = SelectionMode.Multiple,
            SelectionBehavior? behavior = null, bool menus = true, Action<int, ChangeDetails>? onChoose = null, int count = 200, Action<Screen>? built = null)
        {
            PlatformConventions.Current = PlatformConventions.For(platform);
            int[] keys = [.. Enumerable.Range(1, count)];
            var rows = new ListCollection<int, int>(() => keys, static k => k, static k => $"Row {k}", static k => k == 5);
            List = new SelectableList<int>(rows, new SelectionModel<int>(mode)
            {
                Behavior = behavior,
                OnChange = (_, ref d) =>
                {
                    Heard.Add((d.Reason, d.Pointer));
                    if (Refuses)
                    {
                        d.Cancel();
                    }
                },
            })
            {
                UsesVirtualFocus = virtualFocus,
                OnChoose = onChoose,
                RowMenu = !menus ? null : key =>
                {
                    Made.Add($"{key} of {string.Join(",", List!.Selected)}");
                    return key == 7 ? null : new NativeMenu($"Row {key}", NativeMenuItem.Run("Delete", () => Made.Add($"deleted {string.Join(",", List.Selected)}")));
                },
            };
            Window = new TestWindow(() =>
            {
                var view = VirtualList<int>(() => rows.Items, 20, row =>
                {
                    Node button = Div().W(20).H(20).OnClick(_ => Made.Add($"pressed {row.Item}"));
                    Buttons[row.Item] = button;
                    return List.Row(Div().H(20).FlexRow().Children(Div().W(100).Child(Text(() => $"Row {row.Item}")), button), row, static k => k);
                });
                List.Layout = view;
                var page = Div().FlexCol().NativeContextMenu(new NativeMenu("Page", NativeMenuItem.Run("Reload", static () => { }))).Children(
                    Elsewhere = Div().H(20).Focusable(), Body = List.Root(view.Node.H(200).Label("Rows")));
                built?.Invoke(this);
                return page;
            });
            Window.Draw();
        }

        public int[] Selected => List.Selection.Keys.Keys.ToArray();

        public string Opened
        {
            get
            {
                string titles = string.Join(" ", Window.Host.Menus.Select(static m => m.Menu.Title));
                Window.Host.Menus.Clear();
                return titles;
            }
        }

        public void Dispose() => Window.Dispose();
    }

    [Theory]
    [InlineData(PlatformKind.Windows, false)]
    [InlineData(PlatformKind.MacOS, false)]
    [InlineData(PlatformKind.Linux, true)]
    public void A_secondary_press_selects_the_row_then_its_menu_opens(PlatformKind platform, bool virtualFocus) => TestWindow.Run(() =>
    {
        using var s = new Screen(platform, virtualFocus);
        s.Window.Click(s.Elsewhere).Click(s.List.RowOf(1));
        s.Heard.Clear();
        s.Window.Press(s.List.RowOf(3), MouseButton.Right);
        s.Selected.Should().Equal(3);
        s.List.FocusedIndex.Should().Be(2);
        s.Window.Focused.Should().Be(virtualFocus ? s.Body : s.List.RowOf(3));
        s.Window.Release(MouseButton.Right);
        s.Opened.Should().Be("Row 3");
        s.Made.Should().Equal("3 of 3");
        s.Heard.Should().Equal((ChangeReason.TriggerPress, PointerKind.Mouse));
    });

    [Fact]
    public void A_press_on_a_selected_row_keeps_them_all_selected_and_the_menu_acts_on_them() => TestWindow.Run(() =>
    {
        using var s = new Screen();
        s.Window.Click(s.List.RowOf(2)).Click(s.List.RowOf(4), modifiers: Modifiers.Shift);
        s.Window.Click(s.List.RowOf(3), MouseButton.Right);
        s.Selected.Should().Equal(2, 3, 4);
        s.List.FocusedIndex.Should().Be(2);
        s.Window.Host.Menus.Single().Menu.Items.Single().Run!();
        s.Made.Should().Equal("3 of 2,3,4", "deleted 2,3,4");

        s.Window.Click(s.List.RowOf(6), MouseButton.Right);
        s.Selected.Should().Equal(6);
    });

    [Fact]
    public void The_menu_is_the_rows_own_place_and_an_outer_menu_has_what_is_left() => TestWindow.Run(() =>
    {
        using var s = new Screen(count: 7);
        s.Window.Click(s.List.RowOf(3), MouseButton.Right);
        s.Window.Host.Menus.Single().Menu.Region.Should().Be(s.List.RowOf(3).WindowBounds().Box);
        _ = s.Opened;
        s.Window.Click(new Point(50, 210), MouseButton.Right);
        s.Opened.Should().Be("Page");
        s.Selected.Should().Equal(3);
        s.Window.Click(s.List.RowOf(5), MouseButton.Right);
        s.Opened.Should().Be("Page", "a disabled row has no menu of its own");
        s.Selected.Should().Equal(3);
        s.Window.Click(s.List.RowOf(7), MouseButton.Right);
        s.Opened.Should().BeEmpty("the row says it has none now");
    });

    [Fact]
    public void A_press_on_a_button_in_a_row_opens_the_rows_menu_and_doesnt_press_it() => TestWindow.Run(() =>
    {
        using var s = new Screen();
        s.Window.Click(s.Buttons[4], MouseButton.Right);
        s.Opened.Should().Be("Row 4");
        s.Selected.Should().Equal(4);
        s.Made.Should().Equal("4 of 4");
    });

    [Theory]
    [InlineData(Key.Menu, Modifiers.None, false)]
    [InlineData(Key.F10, Modifiers.Shift, false)]
    [InlineData(Key.Menu, Modifiers.None, true)]
    public void The_menu_key_opens_it_at_the_row_with_focus(Key key, Modifiers modifiers, bool virtualFocus) => TestWindow.Run(() =>
    {
        using var s = new Screen(virtualFocus: virtualFocus);
        s.Window.Click(s.List.RowOf(2)).Key(Key.Down, Modifiers.Control);
        s.Heard.Clear();
        s.Selected.Should().Equal(2);
        s.Window.Key(key, modifiers);
        s.Selected.Should().Equal(3);
        s.Heard.Should().Equal((ChangeReason.TriggerPress, PointerKind.Keyboard));
        var (menu, at) = s.Window.Host.Menus.Single();
        var box = s.List.RowOf(3).WindowBounds().Box;
        (menu.Title, at).Should().Be(("Row 3", new Point(box.X, box.Bottom)));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_menu_key_scrolls_to_a_row_out_of_view_and_opens_it_there(bool virtualFocus) => TestWindow.Run(() =>
    {
        using var s = new Screen(virtualFocus: virtualFocus);
        s.Window.Click(s.List.RowOf(3)).Hover(s.Elsewhere);
        s.Body.ScrollTo(new Point(0, 2000));
        s.Window.Draw();
        s.Window.Key(Key.Menu);
        s.Window.Host.Menus.Should().BeEmpty();
        s.Window.Advance(TimeSpan.FromMilliseconds(100));
        var (menu, at) = s.Window.Host.Menus.Single();
        var box = s.List.RowOf(3).WindowBounds().Box;
        (menu.Title, at).Should().Be(("Row 3", new Point(box.X, box.Bottom)));
        s.Window.Advance(TimeSpan.FromMilliseconds(100));
        s.Window.Host.Menus.Should().ContainSingle();
    });

    [Fact]
    public void A_button_that_comes_up_on_another_row_opens_that_ones_menu() => TestWindow.Run(() =>
    {
        using var s = new Screen();
        s.Window.Press(s.List.RowOf(2), MouseButton.Right).Hover(s.List.RowOf(4)).Release(MouseButton.Right);
        s.Opened.Should().Be("Row 4");
        s.Selected.Should().Equal(4);
    });

    [Fact]
    public void A_row_holds_a_menu_once_one_opens_there_and_from_the_start_only_where_the_system_asks_first() => TestWindow.Run(() =>
    {
        static int Holding(Screen s) => Enumerable.Range(1, 8).Count(k => s.List.RowOf(k).Store.MenuOf(s.List.RowOf(k).Id) is not null);
        using (var s = new Screen())
        {
            s.Window.Click(s.List.RowOf(1)).Key(Key.Down).Hover(s.List.RowOf(4));
            Holding(s).Should().Be(0);
            s.Window.Click(s.List.RowOf(3), MouseButton.Right);
            Holding(s).Should().Be(1);
        }

        using (var s = new Screen(PlatformKind.IOS))
        {
            Holding(s).Should().Be(8);
        }
    });

    [Fact]
    public void Focus_on_a_button_in_the_row_stays_there_as_the_menu_key_opens_the_rows_menu() => TestWindow.Run(() =>
    {
        using var s = new Screen();
        s.Buttons[3].Focus();
        s.Window.Key(Key.Menu);
        s.Opened.Should().Be("Row 3");
        s.Window.Focused.Should().Be(s.Buttons[3]);
        s.Selected.Should().Equal(3);
        s.Window.Click(s.Elsewhere).Key(Key.Menu);
        s.Opened.Should().Be("Page");
    });

    [Fact]
    public void Where_the_selection_is_refused_no_menu_opens() => TestWindow.Run(() =>
    {
        using var s = new Screen();
        s.Window.Click(s.List.RowOf(1));
        s.Refuses = true;
        s.Window.Click(s.List.RowOf(3), MouseButton.Right);
        s.Selected.Should().Equal(1);
        s.Opened.Should().BeEmpty();
        s.Made.Should().BeEmpty();
    });

    [Theory]
    [InlineData(PlatformKind.Windows)]
    [InlineData(PlatformKind.MacOS)]
    public void A_selection_refused_as_the_press_goes_down_isnt_asked_for_again_by_its_menu(PlatformKind platform) => TestWindow.Run(() =>
    {
        using var s = new Screen(platform) { Refuses = true };
        s.Window.Click(s.List.RowOf(3), MouseButton.Right);
        s.Heard.Should().ContainSingle();
        s.Opened.Should().BeEmpty();
        s.Window.Click(s.List.RowOf(3), MouseButton.Right);
        s.Heard.Should().HaveCount(2, "each press asks");
        s.List.Focus(3);
        s.Window.Key(Key.Menu);
        s.Heard.Should().HaveCount(3, "and so does the key");
        s.Window.Press(s.List.RowOf(2), MouseButton.Right);
        s.Refuses = false;
        s.Window.Hover(s.List.RowOf(4)).Release(MouseButton.Right);
        if (platform == PlatformKind.Windows)
        {
            s.Opened.Should().Be("Row 4", "what was refused was another row");
        }
    });

    sealed record Mail(int Id, bool Unread);

    sealed record Delete;

    /// <summary>Mails that are read once they are selected, as one replaced by another makes a row anew in a list with a row for each.</summary>
    sealed class Inbox : IDisposable
    {
        public readonly Signal<IReadOnlyList<Mail>> Mails = Signal<IReadOnlyList<Mail>>([.. Enumerable.Range(1, 30).Select(static i => new Mail(i, true))]);
        public readonly SelectableList<int> List;
        public readonly TestWindow Window;
        public readonly List<string> Ran = [];

        public Inbox(PlatformKind platform, bool rowsAsNeeded, bool action)
        {
            PlatformConventions.Current = PlatformConventions.For(platform);
            List = new SelectableList<int>(new ListCollection<Mail, int>(() => Mails.Value, static m => m.Id))
            {
                RowMenu = key => new NativeMenu($"Mail {key}", action ? NativeMenuItem.For("Delete", new Delete()) : NativeMenuItem.Run("Delete", () => Ran.Add($"{key}"))),
            };
            Window = new TestWindow(() =>
            {
                Node body;
                if (rowsAsNeeded)
                {
                    var view = VirtualList<Mail>(() => Mails.Value, 20, row => List.Row(Div().H(20).OnAction<Delete>(_ => Ran.Add($"{row.Item.Id}")), row, static m => m.Id));
                    List.Layout = view;
                    body = view;
                }
                else
                {
                    body = Div().FlexCol().OverflowYScroll().For(() => Mails.Value, m => List.Row(Div().H(20).FlexNone().OnAction<Delete>(_ => Ran.Add($"{m.Id}")), m.Id));
                }

                return Div().FlexCol().OnAction<Delete>(_ => Ran.Add("the page")).Child(List.Root(body.H(200)));
            });
            Window.Draw();
        }

        public void Read(int id) => Mails.Value = [.. Mails.Peek().Select(m => m.Id == id ? m with { Unread = false } : m)];

        public void Choose() => Window.Host.Menus.Single().Menu.Items.Single().Run!();

        public void Dispose() => Window.Dispose();
    }

    [Theory]
    [InlineData(PlatformKind.MacOS, false, false)]
    [InlineData(PlatformKind.MacOS, false, true)]
    [InlineData(PlatformKind.MacOS, true, false)]
    [InlineData(PlatformKind.Windows, false, false)]
    [InlineData(PlatformKind.Windows, false, true)]
    [InlineData(PlatformKind.Windows, true, true)]
    public void What_is_chosen_is_done_for_the_item_also_once_it_has_another_row(PlatformKind platform, bool rowsAsNeeded, bool action) => TestWindow.Run(() =>
    {
        using var s = new Inbox(platform, rowsAsNeeded, action);
        s.List.Selection.Count.Should().Be(0);
        s.Window.Press(s.List.RowOf(2), MouseButton.Right);
        s.Read(2);
        s.Window.Draw().Release(MouseButton.Right);
        s.Read(2);
        s.Mails.Value = [new Mail(40, true), .. s.Mails.Peek()];
        s.Window.Draw();
        s.Choose();
        s.Ran.Should().Equal("2");
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Once_the_item_has_gone_what_is_chosen_is_done_to_no_other(bool rowsAsNeeded, bool action) => TestWindow.Run(() =>
    {
        using var s = new Inbox(PlatformKind.Windows, rowsAsNeeded, action);
        s.Window.Click(s.List.RowOf(2), MouseButton.Right);
        s.Mails.Value = [.. s.Mails.Peek().Where(static m => m.Id != 2)];
        s.Window.Draw();
        s.Choose();
        s.Ran.Should().BeEmpty();
    });

    [Fact]
    public void While_no_row_shows_the_item_what_is_chosen_goes_from_the_list() => TestWindow.Run(() =>
    {
        using var s = new Inbox(PlatformKind.Windows, rowsAsNeeded: true, action: true);
        s.Window.Click(s.List.RowOf(2), MouseButton.Right);
        s.List.Focus(30);
        s.Window.Draw().Draw();
        s.List.RowOf(2).IsAlive.Should().BeFalse();
        s.Choose();
        s.Ran.Should().Equal("the page");
    });

    [Theory]
    [InlineData(PlatformKind.Windows)]
    [InlineData(PlatformKind.MacOS)]
    [InlineData(PlatformKind.IOS)]
    public void A_row_with_a_menu_of_its_own_keeps_it_on_every_platform(PlatformKind platform) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.For(platform);
        static NativeMenu Menu(string title) => new(title, NativeMenuItem.Run("Open", static () => { }));
        string[] names = ["one", "two", "three"];
        var list = new SelectableList<string>(new ListCollection<string, string>(() => names, static n => n)) { RowMenu = static k => Menu($"list {k}") };
        using var w = new TestWindow(() => list.Root(Div().FlexCol().Children(
            list.Row(Div().H(20), "one"),
            list.Row(Div().H(20), "two").NativeContextMenu(Menu("own, after")),
            list.Row(Div().H(20).NativeContextMenu(Menu("own, before")), "three"))));
        w.Draw();
        if (platform == PlatformKind.IOS)
        {
            w.Host.TakesHolds = true;
            names.Select(n => ((IWindowContent)w.Window).MenuAt(list.RowOf(n).MiddleInWindow)!.Title).Should().Equal("list one", "own, after", "own, before");
            return;
        }

        foreach (string name in names)
        {
            w.Click(list.RowOf(name), MouseButton.Right);
            list.Selection.IsSelected(name).Should().BeTrue();
            w.Key(Key.Menu);
        }

        w.Host.Menus.Select(static m => m.Menu.Title).Should().Equal("list one", "list one", "own, after", "own, after", "own, before", "own, before");
    });

    [Theory]
    [InlineData(false, "page")]
    [InlineData(true, "header")]
    public void The_menu_key_on_a_header_is_for_the_header(bool own, string opened) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        static NativeMenu Menu(string title) => new(title, NativeMenuItem.Run("Open", static () => { }));
        string[] names = ["one", "two"];
        var table = new Table<string>(new ListCollection<string, string>(() => names, static n => n)) { RowMenu = Menu };
        Node button = default;
        using var w = new TestWindow(() => Div().FlexCol().NativeContextMenu(Menu("page")).Child(table.Root(Div().FlexCol().Children([
            table.Header(Div().H(20).FlexRow().Child(button = table.Column(Div().W(80).H(20), "name", sortable: true))),
            .. names.Select(n => table.Row(Div().H(20).FlexRow().Child(table.Cell(Div().W(80).H(20), "name")), n))]))));
        if (own)
        {
            button.NativeContextMenu(Menu("header"));
        }

        w.Draw();
        w.Click(table.List.RowOf("two"));
        button.Focus();
        w.Draw().Key(Key.F10, Modifiers.Shift).Draw().Key(Key.Menu);
        w.Host.Menus.Select(static m => m.Menu.Title).Should().Equal(opened, opened);
        w.Focused.Should().Be(button);
        table.List.TrySelectForMenu(out _).Should().BeFalse("a menu the app draws isn't a row's there either");

        w.Host.Menus.Clear();
        table.List.Focus("two");
        w.Draw().Key(Key.Menu);
        w.Host.Menus.Single().Menu.Title.Should().Be("two");
    });

    [Fact]
    public void A_list_that_selects_nothing_still_has_menus_and_one_that_toggles_selects_the_row_alone() => TestWindow.Run(() =>
    {
        using (var s = new Screen(mode: SelectionMode.None))
        {
            s.Window.Click(s.List.RowOf(3), MouseButton.Right);
            s.Opened.Should().Be("Row 3");
            s.Selected.Should().BeEmpty();
        }

        using (var s = new Screen(onChoose: static (_, _) => { }))
        {
            s.Window.Click(s.List.RowOf(3), MouseButton.Right);
            s.Opened.Should().Be("Row 3");
            s.Selected.Should().BeEmpty();
        }

        using (var s = new Screen(behavior: SelectionBehavior.Toggle))
        {
            s.Window.Click(s.List.RowOf(1)).Click(s.List.RowOf(2)).Click(s.List.RowOf(3), MouseButton.Right);
            s.Selected.Should().Equal(3);
        }
    });

    [Fact]
    public void Where_the_system_asks_for_menus_nothing_is_selected_by_its_asking() => TestWindow.Run(() =>
    {
        using var s = new Screen(PlatformKind.IOS);
        s.Window.Host.TakesHolds = true;
        var at = s.List.RowOf(3).MiddleInWindow;
        ((IWindowContent)s.Window.Window).MenuAt(at)!.Title.Should().Be("Row 3");
        s.Window.Click(s.List.RowOf(3), MouseButton.Right).Key(Key.Menu);
        s.Selected.Should().BeEmpty();
        s.Window.Host.Menus.Should().BeEmpty();
    });

    [Fact]
    public void Without_a_row_menu_a_secondary_press_does_what_it_did() => TestWindow.Run(() =>
    {
        using var s = new Screen(menus: false);
        s.Window.Click(s.List.RowOf(1)).Click(s.List.RowOf(3), MouseButton.Right);
        s.Selected.Should().Equal(1);
        s.Opened.Should().Be("Page");
        s.Window.Key(Key.Menu);
        s.Opened.Should().Be("Page");
        s.List.RowOf(1).Store.MenuOf(s.List.RowOf(1).Id).Should().BeNull();
    });

    /// <summary>A menu drawn over a list, as the skins draw one: as it opens it is told nothing of what opened it.</summary>
    sealed class Drawn : IDisposable
    {
        public readonly Screen Of;
        public readonly List<string> Asked = [];
        readonly ContextMenu<string> _menu;

        public Drawn(PlatformKind platform, bool virtualFocus = false, bool around = false)
        {
            _menu = new ContextMenu<string>(new ListCollection<string, string>(static () => ["Delete"], static k => k))
            {
                OnChange = (open, ref d) =>
                {
                    if (!open)
                    {
                        return;
                    }

                    bool opens = Of!.List.TrySelectForMenu(out int row);
                    Asked.Add(opens ? $"{row} of {string.Join(",", Of.List.Selected)}" : "none");
                    if (!opens)
                    {
                        d.Cancel();
                    }
                },
            };
            Of = new Screen(platform, menus: false, virtualFocus: virtualFocus, built: s =>
            {
                _menu.Trigger(around ? s.Body.Parent : s.Body);
                s.Body.Parent.Child(_menu.Popover(() => _menu.Item(Div().W(80).H(20), "Delete")));
            });
        }

        public bool Open => _menu.Open;

        public void Close()
        {
            Of.Window.Key(Key.Escape);
            Of.Window.Draw();
            Open.Should().BeFalse();
        }

        public void Dispose() => Of.Dispose();
    }

    [Theory]
    [InlineData(PlatformKind.Linux)]
    [InlineData(PlatformKind.Windows)]
    [InlineData(PlatformKind.MacOS)]
    public void A_menu_drawn_over_the_list_finds_the_row_by_what_opened_it(PlatformKind platform) => TestWindow.Run(() =>
    {
        using var s = new Drawn(platform);
        var (w, list) = (s.Of.Window, s.Of.List);
        w.Click(list.RowOf(1)).Click(list.RowOf(3), MouseButton.Right);
        s.Open.Should().BeTrue();
        s.Close();
        w.Click(s.Of.Buttons[4], MouseButton.Right);
        s.Close();
        w.Click(list.RowOf(5), MouseButton.Right);
        s.Open.Should().BeFalse();

        w.Hover(list.RowOf(8)).Key(Key.Down);
        int focused = list.Collection.KeyAt(list.FocusedIndex);
        focused.Should().NotBe(8);
        w.Key(Key.F10, Modifiers.Shift);
        s.Open.Should().BeTrue();
        s.Asked.Should().Equal("3 of 3", "4 of 4", "none", $"{focused} of {focused}");
        s.Of.Selected.Should().Equal(focused);
        s.Close();

        w.Click(list.RowOf(2), MouseButton.Right);
        s.Asked[^1].Should().Be("2 of 2");
        s.Of.Heard[^1].Should().Be((ChangeReason.TriggerPress, PointerKind.Mouse));
    });

    [Fact]
    public void A_drawn_menus_row_takes_focus_so_that_its_actions_go_from_there() => TestWindow.Run(() =>
    {
        using var s = new Drawn(PlatformKind.Linux);
        s.Of.Window.Click(s.Of.List.RowOf(3), MouseButton.Right);
        s.Open.Should().BeTrue();
        s.Close();
        s.Of.Window.Focused.Should().Be(s.Of.List.RowOf(3));
    });

    [Theory]
    [InlineData(false, "none")]
    [InlineData(true, "1 of 1")]
    public void The_menu_key_beside_the_list_is_for_a_row_only_if_the_list_lends_the_field_its_highlight(bool virtualFocus, string asked) => TestWindow.Run(() =>
    {
        using var s = new Drawn(PlatformKind.Linux, virtualFocus, around: true);
        s.Of.List.SetCurrent(1);
        s.Of.Elsewhere.Focus();
        s.Of.Window.Draw();
        s.Of.Window.Key(Key.Menu);
        s.Asked.Should().Equal(asked);
    });

    [Fact]
    public void A_list_box_a_tree_and_a_table_pass_their_menus_on() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.MacOS;
        string[] names = ["one", "two"];
        static NativeMenu Menu(string key) => new(key, NativeMenuItem.Run("Open", static () => { }));
        var box = new ListBox<string>(new ListCollection<string, string>(() => names, static n => n)) { RowMenu = Menu };
        var tree = new Tree<string, string>(new TreeCollection<string, string>(() => names, static _ => null, static n => "t" + n)) { RowMenu = Menu };
        var table = new Table<string>(new ListCollection<string, string>(() => names, static n => "r" + n)) { RowMenu = Menu };
        Node cell = default;
        using var w = new TestWindow(() => Div().FlexCol().Children(
            box.Root(Div().FlexCol().Children([.. names.Select(n => box.Item(Div().H(20), n))])),
            tree.Root(Div().FlexCol().Children([.. names.Select(n => tree.Item(Div().H(20), "t" + n))])),
            table.Root(Div().FlexCol().Children([.. names.Select(n => table.Row(Div().H(20).FlexRow().Child(cell = table.Cell(Div().W(80).H(20), "name")), "r" + n))]))));
        w.Draw();
        w.Click(box.List.RowOf("two"), MouseButton.Right).Click(tree.List.RowOf("tone"), MouseButton.Right).Click(cell, MouseButton.Right);
        w.Host.Menus.Select(static m => m.Menu.Title).Should().Equal("two", "tone", "rtwo");
        table.Selection.IsSelected("rtwo").Should().BeTrue();

        w.Host.Menus.Clear();
        w.Key(Key.Right);
        table.FocusedCell!.Value.Key.Should().Be("rtwo");
        w.Key(Key.F10, Modifiers.Shift);
        var (menu, _) = w.Host.Menus.Single();
        (menu.Title, menu.Region).Should().Be(("rtwo", table.List.RowOf("rtwo").WindowBounds().Box));
        table.FocusedCell.Should().NotBeNull();
    });
}
