using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Menus the app draws whose items dispatch actions, or are those of a native menu.</summary>
public class NativeMenuItemsTests
{
    sealed record Copy;
    sealed record Rename;
    sealed record Open(string Name);

    static readonly string[] s_keys = ["Copy", "Rename"];

    static ContextMenu<string> Menu() => new(new ListCollection<string, string>(static () => s_keys, static s => s, static s => s));

    static Node Row(string text) => Div().H(30).Child(Text(text));

    static Node Box(string label) => Div().W(100).H(60).FlexNone().Focusable().Label(label).Role(Role.Group);

    /// <summary>A context menu over an area, whose rows are those of its items.</summary>
    static Node Over(Node area, NativeMenuItems items)
    {
        var menu = new ContextMenu<NativeMenuItem>(items);
        return Div().Children(menu.Trigger(area), menu.Popover(() => Rows(menu, items)));
    }

    static Node Rows(MenuBase<NativeMenuItem> menu, NativeMenuItems items) =>
        Div().W(120).Child(Div().Show(() => items.Items, _ => Div().Children([.. items.Items.Select((item, i) => RowOf(menu, items, item, i))])));

    static Node RowOf(MenuBase<NativeMenuItem> menu, NativeMenuItems items, NativeMenuItem item, int i)
    {
        var row = Div().H(30).Child(Text(() => items.IndexOf(item) is >= 0 and var at ? items.TextAt(at)! : ""));
        if (items.SubmenuAt(i) is not { } inner)
        {
            return menu.Item(row, item);
        }

        var submenu = new Menu<NativeMenuItem>(inner) { Parent = menu };
        return Div().Children(submenu.Trigger(menu.Item(row, item, closeOnClick: false)), submenu.Popover(() => Rows(submenu, inner)));
    }

    static string[] Shown(TestWindow w) => [.. w.QueryAll(Role.MenuItem).Select(static i => i.Name ?? "")];

    static bool Disabled(TestWindow w, string name) => (w.Get(Role.MenuItem, name).States & AccessStates.Disabled) != 0;

    [Fact]
    public void An_item_dispatches_its_action_from_the_area_or_from_what_has_focus_in_it() => TestWindow.Run(() =>
    {
        var log = new List<string>();
        Node inside = default, elsewhere = default, area = default;
        var menu = Menu();
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().OnAction<Copy>(_ => log.Add("window")).Children(
            menu.Trigger(area = Div().W(300).H(100).FlexNone().OnAction<Copy>(_ => log.Add("area")).Child(
                Div().OnAction<Copy>(_ => log.Add("inside")).Child(inside = Box("Inside")))),
            menu.Popover(() => Div().Children(menu.ActionItem(Row("Copy"), "Copy", new Copy()), menu.ActionItem(Row("Rename"), "Rename", new Rename()))),
            Div().OnAction<Copy>(_ => log.Add("elsewhere")).Child(elsewhere = Box("Elsewhere"))));

        foreach (var focused in new[] { inside, elsewhere })
        {
            focused.Focus();
            w.Click(new Point(250, 50), MouseButton.Right);
            Disabled(w, "Copy").Should().BeFalse();
            Disabled(w, "Rename").Should().BeTrue("nothing handles it");
            w.Click(w.Get(Role.MenuItem, "Rename"));
            w.Click(w.Get(Role.MenuItem, "Copy"));
            w.Draw();
            w.Query(Role.MenuItem, "Copy").Should().BeNull();
            w.Focused.Should().Be(focused);
        }

        log.Should().Equal("inside", "area");
    });

    [Fact]
    public void Arrow_keys_pass_an_item_whose_action_finds_no_handler_and_follow_the_handlers_condition() => TestWindow.Run(() =>
    {
        var can = new Signal<bool>(false);
        int copied = 0;
        var menu = Menu();
        using var w = new TestWindow(() => Div().SizeFull().OnAction<Copy>(_ => copied++, () => can.Value).OnAction<Rename>(static _ => { }).Children(
            menu.Trigger(Box("Area")),
            menu.Popover(() => Div().Children(menu.ActionItem(Row("Copy"), "Copy", new Copy()), menu.ActionItem(Row("Rename"), "Rename", new Rename())))));

        w.Click(new Point(50, 30), MouseButton.Right).Key("down");
        w.Get(Role.MenuItem, "Rename").Node.Should().Be(w.Focused);
        can.Value = true;
        w.Draw();
        Disabled(w, "Copy").Should().BeFalse();
        w.Key("up").Key("enter");
        copied.Should().Be(1);
    });

    [Fact]
    public void An_item_shows_the_keys_of_its_action_as_the_menu_is_built() => TestWindow.Run(() =>
    {
        KeyBinding? shown = null;
        var menu = Menu();
        using var w = new TestWindow(() => Div().SizeFull().OnAction<Copy>(static _ => { }).Children(
            menu.Trigger(Box("Area")),
            menu.Popover(() =>
            {
                shown = menu.BindingFor(new Copy());
                return Div().Child(menu.ActionItem(Row("Copy"), "Copy", new Copy()));
            })));
        w.Window.Keymap = new Keymap().Bind("ctrl-j", new Copy());

        w.Click(new Point(50, 30), MouseButton.Right);
        shown!.Keystrokes.Should().Equal(Keystroke.Parse("ctrl-j"));
    });

    [Theory]
    [InlineData("plain", false)]
    [InlineData("plain", true)]
    [InlineData("check", false)]
    [InlineData("check", true)]
    [InlineData("radio", false)]
    [InlineData("radio", true)]
    [InlineData("virtual", false)]
    public void An_item_made_without_its_action_is_not_disabled_by_it(string now, bool whileOpen) => TestWindow.Run(() =>
    {
        var kind = Signal("action");
        var on = Signal(false);
        var chosen = Signal("");
        int acted = 0;
        ListCollection<string, string> items = new(static () => s_keys, static s => s, static s => s);
        ContextMenu<string> menu = new(items) { OnAction = (_, _) => acted++ };
        using var w = new TestWindow(() => Div().SizeFull().Children(
            menu.Trigger(Box("Area")),
            menu.Popover(() => whileOpen ? Div().W(120).For<string>(() => [kind.Value], Make) : Div().W(120).Child(Make(kind.Peek())))));

        Node Make(string k) => k switch
        {
            "action" => menu.ActionItem(Row("Copy"), "Copy", new Copy()),
            "check" => menu.CheckboxItem(Row("Copy"), "Copy", on, closeOnClick: true),
            "radio" => Div().Child(menu.RadioGroup(chosen) is var group ? group.Root(Div()).Child(group.Item(Row("Copy"), "Copy", "Copy", closeOnClick: true)) : default),
            "virtual" => Div().H(60).Child(VirtualList(static () => s_keys, 30, row => menu.Item(Div().H(30).Child(Text(() => row.Item)), row, static s => s)).H(60)),
            _ => menu.Item(Row("Copy"), "Copy"),
        };

        w.Click(new Point(50, 30), MouseButton.Right);
        Disabled(w, "Copy").Should().BeTrue("nothing handles it");
        if (!whileOpen)
        {
            w.Key("escape").Advance(TimeSpan.FromSeconds(1));
        }

        kind.Value = now;
        w.Draw();
        if (!whileOpen)
        {
            w.Click(new Point(50, 30), MouseButton.Right).Draw();
        }

        var item = w.Get(now switch { "check" => Role.MenuItemCheckBox, "radio" => Role.MenuItemRadio, _ => Role.MenuItem }, "Copy");
        item.States.Should().NotHaveFlag(AccessStates.Disabled);
        w.Click(item);
        (acted, on.Value, chosen.Value).Should().Be(now switch { "check" => (0, true, ""), "radio" => (0, false, "Copy"), _ => (1, false, "") });
    });

    [Fact]
    public void A_drawn_menu_shows_the_items_of_a_native_one_without_needless_lines() => TestWindow.Run(() =>
    {
        NativeMenuItems items = new(new NativeMenu("",
            NativeMenuItem.Separator(),
            NativeMenuItem.Run("One", static () => { }),
            NativeMenuItem.Separator(),
            NativeMenuItem.Standard(MenuRole.Quit),
            NativeMenuItem.Separator(),
            NativeMenuItem.Of(new NativeMenu("Empty", NativeMenuItem.Separator())),
            NativeMenuItem.Of(new NativeMenu("More", NativeMenuItem.Run("Inside", static () => { }))),
            NativeMenuItem.Run("Two", static () => { }).Destructive().Checked(static () => true),
            NativeMenuItem.Separator()));
        using var w = new TestWindow(() => Div().SizeFull().Child(Over(Box("Area"), items)));

        items.Count.Should().Be(0);
        w.Click(new Point(50, 30), MouseButton.Right);
        Enumerable.Range(0, items.Count).Select(i => (items.TextAt(i), items.HasLineBefore(i))).Should().Equal(("One", false), ("More", true), ("Two", false));
        Shown(w).Should().Equal("One", "More");
        var two = w.Get(Role.MenuItemCheckBox, "Two");
        (two.States.HasFlag(AccessStates.Checked), items.IsDestructive(2), items.IsCheckable(0)).Should().Be((true, true, false));
    });

    [Fact]
    public void A_menu_in_the_window_has_the_standard_items_its_platform_can_do() => TestWindow.Run(() =>
    {
        NativeMenuItems items = new(NativeMenuBar.Window());
        var menu = new Menu<NativeMenuItem>(items);
        Node button = default;
        using var w = new TestWindow(() => Div().SizeFull().Children(button = menu.Trigger(Box("Window")), menu.Popover(() => Rows(menu, items))));
        w.Click(button);
        Shown(w).Should().Contain("Minimize").And.NotContain("Bring All to Front");
    });

    [Fact]
    public void Choosing_an_item_runs_it_dispatches_its_action_or_presses_its_keys_where_focus_was() => TestWindow.Run(() =>
    {
        var log = new List<string>();
        Node field = default, area = default;
        var text = new Signal<string>("words");
        NativeMenuItems items = new(new NativeMenu("",
            NativeMenuItem.Run("Run", () => log.Add("run")),
            NativeMenuItem.For("Open", new Open("a")),
            NativeMenuItem.Press("Copy", "secondary-c"),
            NativeMenuItem.Run("Off", () => log.Add("off")).Enabled(static () => false)));
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            field = TextField(text).W(200),
            Over(area = Box("Area").OnAction<Open>(o => log.Add("open " + o.Name)), items)));

        foreach (bool byKey in new[] { false, true })
        {
            foreach (string name in new[] { "Run", "Open", "Copy" })
            {
                field.Focus();
                w.Key("secondary-a");
                w.Click(area, MouseButton.Right);
                Disabled(w, "Off").Should().BeTrue();
                if (byKey)
                {
                    while (w.Get(Role.MenuItem, name).Node != w.Focused)
                    {
                        w.Key("down");
                    }

                    w.Key("enter");
                }
                else
                {
                    w.Click(w.Get(Role.MenuItem, name));
                }

                w.Draw();
                w.Query(Role.MenuItem, name).Should().BeNull();
                w.Focused.Should().Be(field);
            }

            w.Host.ClipboardText.Should().Be("words");
            w.Host.ClipboardText = "";
        }

        log.Should().Equal("run", "open a", "run", "open a");
    });

    [Fact]
    public void A_menu_made_as_it_opens_shows_what_it_is_then_and_nothing_if_there_is_none() => TestWindow.Run(() =>
    {
        NativeMenu? now = null;
        int made = 0;
        Node area = default;
        NativeMenuItems items = new(() => { made++; return now; });
        using var w = new TestWindow(() => Div().SizeFull().Child(Over(area = Box("Area"), items)));

        w.Click(area, MouseButton.Right);
        Shown(w).Should().BeEmpty();
        w.Query(Role.Menu).Should().BeNull();
        now = new NativeMenu("", NativeMenuItem.Run("First", static () => { }));
        w.Click(area, MouseButton.Right);
        Shown(w).Should().Equal("First");
        w.Key("escape").Draw();
        now = new NativeMenu("", NativeMenuItem.Run("Second", static () => { }), NativeMenuItem.Run("Third", static () => { }));
        w.Click(area, MouseButton.Right);
        Shown(w).Should().Equal("Second", "Third");
        made.Should().Be(3);
    });

    [Fact]
    public void What_an_item_says_follows_its_signals_while_the_menu_is_open_and_stays_while_it_closes() => TestWindow.Run(() =>
    {
        var on = new Signal<bool>(false);
        Node area = default;
        NativeMenuItems items = new(new NativeMenu("",
            NativeMenuItem.Run("Pin", static () => { }).Checked(() => on.Value).Enabled(() => !on.Value).Label(() => on.Value ? "Unpin" : "Pin")));
        var menu = new ContextMenu<NativeMenuItem>(items);
        using var w = new TestWindow(() => Div().SizeFull().Children(menu.Trigger(area = Box("Area")),
            menu.Popover(() => Rows(menu, items).Transition(StyleProps.Opacity, TimeSpan.FromMilliseconds(200)).When(NodeStates.Ending, static s => s.Opacity(0)))));

        w.Click(area, MouseButton.Right).Advance(TimeSpan.FromSeconds(1));
        on.Value = true;
        w.Draw();
        var item = w.Get(Role.MenuItemCheckBox, "Unpin");
        item.States.Should().HaveFlag(AccessStates.Checked).And.HaveFlag(AccessStates.Disabled);

        w.Click(new Point(700, 500)).Advance(TimeSpan.FromMilliseconds(50));
        on.Value = false;
        w.Draw();
        menu.Status.Should().Be(TransitionStatus.Ending);
        (items.TextAt(0), items.IsDisabled(0), items.IsChecked(0)).Should().Be(("Unpin", true, true));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Opened_again_before_it_has_closed_a_menu_shows_its_new_items(bool bySignal) => TestWindow.Run(() =>
    {
        string name = "a";
        Node area = default;
        var open = new Signal<bool>(false);
        NativeMenuItems items = new(() => new NativeMenu("", NativeMenuItem.Run("Open " + name, static () => { })));
        var menu = new ContextMenu<NativeMenuItem>(items, open);
        using var w = new TestWindow(() => Div().SizeFull().Children(menu.Trigger(area = Box("Area")),
            menu.Popover(() => Rows(menu, items).Transition(StyleProps.Opacity, TimeSpan.FromMilliseconds(200)).When(NodeStates.Ending, static s => s.Opacity(0)))));

        w.Click(area, MouseButton.Right).Advance(TimeSpan.FromSeconds(1));
        name = "b";
        w.Click(new Point(700, 500)).Advance(TimeSpan.FromMilliseconds(50));
        menu.Status.Should().Be(TransitionStatus.Ending);
        if (bySignal)
        {
            open.Value = true;
        }
        else
        {
            w.Click(area, MouseButton.Right);
        }

        w.Advance(TimeSpan.FromSeconds(1));
        Shown(w).Should().Equal("Open b");
        w.Key("down");
        w.Get(Role.MenuItem, "Open b").Node.Should().Be(w.Focused);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_menu_opened_by_its_signal_makes_its_items_too(bool keepMounted) => TestWindow.Run(() =>
    {
        var open = new Signal<bool>(false);
        int made = 0;
        NativeMenuItems items = new(() => ++made == 3 ? null : new NativeMenu("", NativeMenuItem.Run("Item " + made, static () => { })));
        var menu = new ContextMenu<NativeMenuItem>(items, open);
        using var w = new TestWindow(() => Div().SizeFull().Children(menu.Trigger(Box("Area")), menu.Popover(() => Rows(menu, items), keepMounted: keepMounted)));
        for (int i = 1; i <= 2; i++)
        {
            open.Value = true;
            w.Draw();
            Shown(w).Should().Equal("Item " + i);
            made.Should().Be(i);
            open.Value = false;
            w.Draw();
        }

        open.Value = true;
        w.Draw();
        open.Value.Should().BeFalse("there is nothing to show");
        Shown(w).Should().BeEmpty();
    });

    [Fact]
    public void A_submenu_made_as_it_opens_is_made_then_and_acts_from_the_area() => TestWindow.Run(() =>
    {
        var log = new List<string>();
        int made = 0;
        Node area = default;
        NativeMenuItems items = new(new NativeMenu("",
            NativeMenuItem.Of("Open Recent", () => { made++; return new NativeMenu("", NativeMenuItem.For("Repo " + made, new Open("repo " + made))); }),
            NativeMenuItem.Of("None", static () => null)));
        using var w = new TestWindow(() => Div().SizeFull().Child(Over(area = Box("Area").OnAction<Open>(o => log.Add(o.Name)), items)));

        for (int i = 1; i <= 2; i++)
        {
            w.Click(area, MouseButton.Right);
            made.Should().Be(i - 1);
            w.Key("down").Key("right").Draw();
            made.Should().Be(i);
            Shown(w).Should().Equal("Open Recent", "Repo " + i, "None");
            w.Key("enter").Draw();
            Shown(w).Should().BeEmpty();
        }

        log.Should().Equal("repo 1", "repo 2");
        w.Click(area, MouseButton.Right).Key("up").Key("right").Draw();
        Shown(w).Should().Equal(["Open Recent", "None"], "an empty submenu stays closed");
    });

    [Fact]
    public void A_bars_menus_act_on_what_had_focus_before_the_bar() => TestWindow.Run(() =>
    {
        var log = new List<string>();
        Node field = default, file = default, edit = default;
        var bar = new Menubar();
        NativeMenuItems files = new(new NativeMenu("File", NativeMenuItem.For("Open", new Open("file"))));
        NativeMenuItems edits = new(new NativeMenu("Edit", NativeMenuItem.For("Rename", new Rename())));
        var first = new Menu<NativeMenuItem>(files) { Bar = bar };
        var second = new Menu<NativeMenuItem>(edits) { Bar = bar };
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            bar.Root(Div().FlexRow()).Children(
                file = first.Trigger(Box("File")), first.Popover(() => Rows(first, files)),
                edit = second.Trigger(Box("Edit")), second.Popover(() => Rows(second, edits))),
            Div().OnAction<Rename>(_ => log.Add("rename")).Child(field = Box("Field"))));

        field.Focus();
        w.Click(file);
        Disabled(w, "Open").Should().BeTrue("nothing around the field opens");
        w.Hover(edit).Advance(TimeSpan.FromSeconds(1));
        Shown(w).Should().Contain("Rename").And.NotContain("Open");
        Disabled(w, "Rename").Should().BeFalse();
        w.Click(w.Get(Role.MenuItem, "Rename"));
        log.Should().Equal("rename");
    });

    [Fact]
    public void A_bars_menus_act_on_nothing_that_lost_focus() => TestWindow.Run(() =>
    {
        var log = new List<string>();
        Node field = default, file = default;
        var bar = new Menubar();
        NativeMenuItems files = new(new NativeMenu("File", NativeMenuItem.For("Rename", new Rename())));
        var menu = new Menu<NativeMenuItem>(files) { Bar = bar };
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().OnAction<Rename>(_ => log.Add("window")).Children(
            bar.Root(Div().FlexRow()).Children(file = menu.Trigger(Box("File")), menu.Popover(() => Rows(menu, files))),
            Div().OnAction<Rename>(_ => log.Add("field")).Child(field = Box("Field"))));

        void Choose() => w.Click(file).Click(w.Get(Role.MenuItem, "Rename")).Draw();

        field.Focus();
        Choose();
        Choose();
        log.Should().Equal(["field", "field"], "the bar had focus between, and gives it to nobody else");
        field.Focus();
        w.Window.ClearFocus();
        Choose();
        log[^1].Should().Be("window");
        field.Focus();
        Choose();
        log[^1].Should().Be("field");
        w.Window.ClearFocus();
        Choose();
        log[^1].Should().Be("window", "the bar had focus and lost it");
        field.Focus();
        w.Click(file).Click(new Point(400, 300)).Draw();
        w.Focused.IsAlive.Should().BeFalse();
        Choose();
        log[^1].Should().Be("window", "a press outside leaves focus nowhere");
    });

    [Fact]
    public void Opening_again_and_again_keeps_nothing_of_the_items_before() => TestWindow.Run(() =>
    {
        Node area = default;
        NativeMenuItems items = new(static () => new NativeMenu("", NativeMenuItem.Of(new NativeMenu("More", NativeMenuItem.Run("Inside", static () => { })))));
        var menu = new ContextMenu<NativeMenuItem>(items);
        using var w = new TestWindow(() => Div().SizeFull().Children(menu.Trigger(area = Box("Area")), menu.Popover(() => Rows(menu, items))));
        var gone = new List<WeakReference>();
        for (int i = 0; i < 40; i++)
        {
            w.Click(area, MouseButton.Right).Key("down").Key("right").Draw();
            gone.Add(new WeakReference(items.KeyAt(0)));
            gone.Add(new WeakReference(items.SubmenuAt(0)));
            w.Key("escape").Key("escape").Draw();
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        gone.Count(static r => r.IsAlive).Should().BeLessThan(20, "only the last few are held");
    });

    [Fact]
    public void Moving_through_a_menu_of_native_items_allocates_nothing() => TestWindow.Run(() =>
    {
        var on = new Signal<bool>(false);
        Node area = default;
        NativeMenuItems items = new(new NativeMenu("",
            NativeMenuItem.For("Open", new Open("a")),
            NativeMenuItem.For("Rename", new Rename()),
            NativeMenuItem.Press("Copy", "secondary-c"),
            NativeMenuItem.Run("Pin", static () => { }).Checked(() => on.Value)));
        using var w = new TestWindow(() => Div().SizeFull().Child(Over(area = Box("Area").OnAction<Open>(static _ => { }), items)));
        w.Click(area, MouseButton.Right);
        w.CheckAllocations(_ => w.Window.Dispatch(new KeyDownEvent(Key.Down, Modifiers.None)));
    });
}
