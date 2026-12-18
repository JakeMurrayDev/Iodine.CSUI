using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Menus, context menus and menubars driven as a person would: pressing and dragging, the arrow keys and typing, hovering
/// into submenus, and what assistive technology hears.
/// </summary>
public class HeadlessMenuTests
{
    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    static string FocusedName(TestWindow w) => w.Tree.Focus?.Name ?? "";

    static readonly string[] Edit = ["Cut", "Copy", "Paste", "Delete", "Word wrap", "100%", "200%"];
    static readonly string[] EditAndShare = [.. Edit, "Share"];

    static ListCollection<string, string> Keys(params string[] names) => new(() => names, n => n, n => n);

    static ListCollection<string, string> Keys(Func<string, bool> disabled, params string[] names) =>
        new(() => names, n => n, n => n, disabled);

    static ListCollection<string, string> EditKeys(bool share = false, Func<bool>? deleteDisabled = null) =>
        Keys(n => n == "Delete" && deleteDisabled is { } off && off(), share ? EditAndShare : Edit);

    static string? Highlighted(MenuBase<string> menu) => menu.TryGetHighlighted(out var key) ? key : null;

    sealed class MenuApp
    {
        public Node Before, Trigger, After, Popup, Cut, Copy, Paste, Delete, Share, Email, Link, Wrap;
        public readonly List<string> Chosen = new();
        public readonly Signal<bool> Wrapped = Signal(false);
        public readonly Signal<string> Zoom = Signal("100%");
        public int AfterClicks;

        public void Act(string key, ChangeDetails details) => Chosen.Add(key);
    }

    static Node Item(string text) => Div().W(140).H(24).Child(Text(text));

    static Menu<string> EditMenu(MenuApp a, bool share = false, Func<bool>? deleteDisabled = null) =>
        new(EditKeys(share, deleteDisabled)) { OnAction = a.Act };

    static Menu<string> ShareMenu(MenuApp a, Menu<string> parent, bool closeParentOnEscape = false) =>
        new(Keys("Email", "Copy link")) { Parent = parent, OnAction = a.Act, CloseParentOnEscape = closeParentOnEscape };

    static TestWindow MenuWindow(Menu<string> menu, MenuApp a, Menu<string>? share = null, bool openOnHover = false,
        bool keepMounted = false) =>
        new(() => Div().SizeFull().P(100).FlexRow().Gap(20).ItemsStart().Children(
            a.Before = Div().W(60).H(30).Focusable().Label("Before"),
            menu.Trigger(a.Trigger = Div().W(80).H(30).Label("Edit"), openOnHover: openOnHover),
            menu.Popover(() => a.Popup = Div().W(160).P(8).FlexCol().Children(
                a.Cut = menu.Item(Item("Cut"), "Cut"),
                a.Copy = menu.Item(Item("Copy"), "Copy"),
                a.Paste = menu.Item(Item("Paste"), "Paste"),
                a.Delete = menu.Item(Item("Delete"), "Delete"),
                menu.Separator(Div().H(1)),
                a.Wrap = menu.CheckboxItem(Item("Word wrap"), "Word wrap", a.Wrapped),
                Zoom(menu, a.Zoom),
                share is null ? Div() : (a.Share = share.Trigger(menu.Item(Item("Share"), "Share"))),
                share is null ? Div() : share.Popover(() => Div().W(140).P(8).FlexCol().Children(
                    a.Email = share.Item(Item("Email"), "Email"),
                    a.Link = share.Item(Item("Copy link"), "Copy link")))),
                keepMounted: keepMounted),
            a.After = Div().W(60).H(30).Label("After").OnClick(_ => a.AfterClicks++)));

    static Node Zoom(Menu<string> menu, Signal<string> value, ChangeHandler<string>? onChange = null)
    {
        var zoom = menu.RadioGroup(value, onChange);
        return menu.Group(zoom.Root(Div().FlexCol().Children(
            zoom.Item(Item("100%"), "100%", "100%"),
            zoom.Item(Item("200%"), "200%", "200%"))));
    }

    [Fact]
    public void Pressing_the_trigger_opens_the_menu_below_it_holding_focus_with_nothing_highlighted() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = EditMenu(a);
        using var w = MenuWindow(menu, a);
        var button = w.Get(Role.Button, "Edit");
        button.Popup.Should().Be(AccessPopup.Menu);
        button.Has(AccessStates.Collapsed).Should().BeTrue();
        button.Controls.Should().BeNull();
        w.Click(a.Trigger);
        menu.Open.Should().BeTrue();
        menu.Reason.Should().Be(ChangeReason.TriggerPress);
        w.Get(Role.Button, "Edit").Has(AccessStates.Expanded).Should().BeTrue();
        var list = w.Get(Role.Menu, "Edit");
        w.Get(Role.Button, "Edit").Controls!.Node.Should().Be(list.Node);
        list.Children[0].Role.Should().Be(Role.MenuItem);
        FocusedName(w).Should().Be("Edit");
        w.Tree.Focus!.Role.Should().Be(Role.Menu);
        Highlighted(menu).Should().BeNull();
        a.Popup.WindowPosition.Y.Should().Be(a.Trigger.WindowPosition.Y + 30);
    });

    [Fact]
    public void The_menu_opens_as_the_button_goes_down_and_its_release_on_the_trigger_leaves_it_open() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = EditMenu(a);
        using var w = MenuWindow(menu, a);
        w.Press(a.Trigger);
        menu.Open.Should().BeTrue();
        w.Advance(Ms(400)).Release();
        menu.Open.Should().BeTrue();
        w.Click(a.Trigger);
        menu.Open.Should().BeFalse();
        FocusedName(w).Should().Be("Edit");
    });

    [Fact]
    public void Down_opens_on_the_first_item_and_Up_on_the_last_from_the_trigger() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = EditMenu(a);
        using var w = MenuWindow(menu, a);
        a.Trigger.Focus();
        w.Draw().Key(Key.Down);
        menu.Open.Should().BeTrue();
        menu.Reason.Should().Be(ChangeReason.ListNavigation);
        FocusedName(w).Should().Be("Cut");
        Highlighted(menu).Should().Be("Cut");
        menu.IsHighlighted("Cut").Should().BeTrue();
        ((a.Cut.States & NodeStates.Highlighted) != 0).Should().BeTrue();
        w.Key(Key.Escape);
        menu.Open.Should().BeFalse();
        FocusedName(w).Should().Be("Edit");
        w.Key(Key.Up);
        FocusedName(w).Should().Be("200%");
        w.Key(Key.Escape).Key(Key.Enter);
        FocusedName(w).Should().Be("Cut");
        menu.Instant.Should().Be(PopupInstant.Click);
    });

    [Fact]
    public void The_arrows_move_through_the_items_passing_over_disabled_ones_and_wrapping() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = EditMenu(a, deleteDisabled: () => true);
        using var w = MenuWindow(menu, a);
        a.Trigger.Focus();
        w.Draw().Key(Key.Down).Key(Key.Down).Key(Key.Down);
        FocusedName(w).Should().Be("Paste");
        w.Get(Role.MenuItem, "Delete").Has(AccessStates.Disabled).Should().BeTrue();
        w.Key(Key.Down);
        FocusedName(w).Should().Be("Word wrap");
        w.Key(Key.Up);
        FocusedName(w).Should().Be("Paste");
        w.Hover(a.Delete);
        Highlighted(menu).Should().Be("Paste");
        w.Hover(a.Copy).Hover(a.Delete);
        Highlighted(menu).Should().BeNull();
        w.Click(a.Delete);
        menu.Open.Should().BeTrue();
        a.Chosen.Should().BeEmpty();
        w.Key(Key.End);
        FocusedName(w).Should().Be("200%");
        w.Key(Key.Down);
        FocusedName(w).Should().Be("Cut");
        w.Key(Key.Up).Key(Key.Home);
        FocusedName(w).Should().Be("Cut");
        w.Key(Key.Left).Key(Key.Right);
        FocusedName(w).Should().Be("Cut");
    });

    [Fact]
    public void A_disabled_first_item_is_passed_over_by_the_opening_highlight_and_by_Home() => TestWindow.Run(() =>
    {
        var cutOff = Signal(true);
        var menu = new Menu<string>(Keys(n => n == "Cut" && cutOff.Value, "Cut", "Copy"));
        Node trigger = default;
        using var w = new TestWindow(() => Div().P(50).Children(
            menu.Trigger(trigger = Div().W(80).H(30).Label("Edit")),
            menu.Popover(() => Div().FlexCol().Children(
                menu.Item(Item("Cut"), "Cut"),
                menu.Item(Item("Copy"), "Copy")))));
        trigger.Focus();
        w.Draw().Key(Key.Down);
        FocusedName(w).Should().Be("Copy");
        w.Key(Key.Home);
        FocusedName(w).Should().Be("Copy");
        cutOff.Value = false;
        w.Draw().Key(Key.Home);
        FocusedName(w).Should().Be("Cut");
    });

    [Fact]
    public void A_menu_disabled_while_open_closes_and_wont_open() => TestWindow.Run(() =>
    {
        var off = Signal(false);
        var a = new MenuApp();
        var menu = new Menu<string>(EditKeys()) { OnAction = a.Act, Disabled = () => off.Value };
        using var w = MenuWindow(menu, a);
        w.Click(a.Trigger);
        menu.Open.Should().BeTrue();
        off.Value = true;
        w.Draw();
        menu.Open.Should().BeFalse();
        menu.Reason.Should().Be(ChangeReason.Disabled);
        w.Click(a.Trigger);
        menu.Open.Should().BeFalse();
        a.Trigger.Focus();
        w.Draw().Key(Key.Down);
        menu.Open.Should().BeFalse();
    });

    [Fact]
    public void Enter_or_Space_on_an_item_chooses_it_closes_the_menu_and_gives_focus_back() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = EditMenu(a);
        using var w = MenuWindow(menu, a);
        a.Trigger.Focus();
        w.Draw().Key(Key.Down).Key(Key.Down).Key(Key.Enter);
        a.Chosen.Should().Equal(["Copy"]);
        menu.Open.Should().BeFalse();
        menu.Reason.Should().Be(ChangeReason.ItemPress);
        FocusedName(w).Should().Be("Edit");
        w.Key(Key.Down).Key(Key.Space);
        a.Chosen.Should().Equal(["Copy", "Cut"]);
        menu.Open.Should().BeFalse();
    });

    [Fact]
    public void A_click_on_an_item_chooses_it() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = EditMenu(a);
        using var w = MenuWindow(menu, a);
        w.Click(a.Trigger).Advance(Ms(50)).Click(a.Paste);
        a.Chosen.Should().Equal(["Paste"]);
        menu.Open.Should().BeFalse();
    });

    [Fact]
    public void Held_from_the_trigger_and_let_go_over_an_item_chooses_it_in_one_gesture() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = EditMenu(a);
        using var w = MenuWindow(menu, a);
        w.Press(a.Trigger).Advance(Ms(250)).Hover(a.Copy);
        Highlighted(menu).Should().Be("Copy");
        w.Release();
        a.Chosen.Should().Equal(["Copy"]);
        menu.Open.Should().BeFalse();
    });

    [Fact]
    public void Dragging_from_the_trigger_into_the_menu_chooses_on_a_page_that_scrolls_by_dragging() => TestWindow.Run(() =>
    {
        var chosen = new List<string>();
        var menu = new Menu<string>(new ListCollection<string, string>(static () => ["Cut", "Copy"], static s => s, static s => s)) { OnAction = (key, _) => chosen.Add(key) };
        Node page = default, trigger = default, copy = default;
        using var w = new TestWindow(() => page = Div().SizeFull().FlexCol().ItemsStart().OverflowYScroll().DragScroll().Children(
            menu.Trigger(trigger = Div().W(80).H(30).FlexNone().Label("Edit")),
            menu.Popover(() => menu.List(Div().W(100).FlexCol().Children(menu.Item(Div().H(24), "Cut"), copy = menu.Item(Div().H(24), "Copy")))),
            Div().H(3000).FlexNone()));
        w.Press(trigger).Advance(Ms(250)).Hover(copy).Release();
        (string.Join(',', chosen), menu.Open, page.ScrollOffset.Y).Should().Be(("Copy", false, 0));
    });

    [Fact]
    public void Let_go_over_an_item_too_soon_it_is_a_click_on_the_trigger_and_chooses_nothing() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = EditMenu(a);
        using var w = MenuWindow(menu, a);
        w.Press(a.Trigger).Advance(Ms(50)).Hover(a.Copy).Release();
        a.Chosen.Should().BeEmpty();
        menu.Open.Should().BeTrue();
    });

    [Fact]
    public void Held_from_the_trigger_and_let_go_outside_closes_it() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = EditMenu(a);
        using var w = MenuWindow(menu, a);
        w.Press(a.Trigger).Advance(Ms(250)).Hover(new Point(700, 500)).Release();
        menu.Open.Should().BeFalse();
        menu.Reason.Should().Be(ChangeReason.CancelOpen);
    });

    [Fact]
    public void A_checkbox_item_turns_over_and_the_menu_stays_open() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = EditMenu(a);
        using var w = MenuWindow(menu, a);
        w.Click(a.Trigger).Click(a.Wrap);
        a.Wrapped.Value.Should().BeTrue();
        menu.Open.Should().BeTrue();
        var item = w.Get(Role.MenuItemCheckBox, "Word wrap");
        item.Has(AccessStates.Checked).Should().BeTrue();
        ((a.Wrap.States & NodeStates.Checked) != 0).Should().BeTrue();
        w.Click(a.Wrap);
        a.Wrapped.Value.Should().BeFalse();
        w.Get(Role.MenuItemCheckBox, "Word wrap").Has(AccessStates.Checked).Should().BeFalse();
    });

    [Fact]
    public void A_checkbox_item_change_can_be_cancelled() => TestWindow.Run(() =>
    {
        var on = Signal(false);
        var heard = new List<bool>();
        var menu = new Menu<string>(Keys("Ruler"));
        Node trigger = default, item = default;
        using var w = new TestWindow(() => Div().P(50).Children(
            menu.Trigger(trigger = Div().W(80).H(30).Label("View")),
            menu.Popover(() => Div().FlexCol().Child(
                item = menu.CheckboxItem(Item("Ruler"), "Ruler", on, (next, ref d) =>
                {
                    heard.Add(next);
                    d.Cancel();
                })))));
        w.Click(trigger).Click(item);
        heard.Should().Equal([true]);
        on.Value.Should().BeFalse();
    });

    [Fact]
    public void A_radio_item_becomes_the_groups_value_and_asks_again_when_chosen_already() => TestWindow.Run(() =>
    {
        var zoom = Signal("100%");
        var heard = new List<string>();
        var menu = new Menu<string>(Keys("100%", "200%"));
        Node trigger = default;
        using var w = new TestWindow(() => Div().P(50).Children(
            menu.Trigger(trigger = Div().W(80).H(30).Label("View")),
            menu.Popover(() => Div().FlexCol().Child(
                Zoom(menu, zoom, (v, ref d) => heard.Add(v))))));
        w.Click(trigger);
        var big = w.Get(Role.MenuItemRadio, "200%");
        w.Get(Role.MenuItemRadio, "100%").Has(AccessStates.Checked).Should().BeTrue();
        w.Click(big);
        zoom.Value.Should().Be("200%");
        menu.Open.Should().BeTrue();
        w.Get(Role.MenuItemRadio, "200%").Has(AccessStates.Checked).Should().BeTrue();
        w.Get(Role.MenuItemRadio, "100%").Has(AccessStates.Checked).Should().BeFalse();
        w.Click(big);
        heard.Should().Equal(["200%", "200%"]);
    });

    [Fact]
    public void An_item_told_not_to_close_leaves_the_menu_open() => TestWindow.Run(() =>
    {
        int n = 0;
        var menu = new Menu<string>(Keys("Add one")) { OnAction = (_, _) => n++ };
        Node trigger = default, item = default;
        using var w = new TestWindow(() => Div().P(50).Children(
            menu.Trigger(trigger = Div().W(80).H(30).Label("Count")),
            menu.Popover(() => Div().FlexCol().Child(
                item = menu.Item(Item("Add one"), "Add one", closeOnClick: false)))));
        w.Click(trigger).Click(item).Click(item);
        n.Should().Be(2);
        menu.Open.Should().BeTrue();
    });

    [Fact]
    public void The_pointer_highlights_the_item_under_it_and_moving_off_the_items_lets_go() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = EditMenu(a);
        using var w = MenuWindow(menu, a);
        w.Click(a.Trigger).Hover(a.Paste);
        Highlighted(menu).Should().Be("Paste");
        FocusedName(w).Should().Be("Paste");
        ((a.Paste.States & NodeStates.Highlighted) != 0).Should().BeTrue();
        w.Hover(a.Copy);
        Highlighted(menu).Should().Be("Copy");
        ((a.Paste.States & NodeStates.Highlighted) != 0).Should().BeFalse();
        var p = a.Popup.WindowPosition;
        w.Hover(new Point(p.X + 2, p.Y + 2));
        Highlighted(menu).Should().BeNull();
        w.Tree.Focus!.Role.Should().Be(Role.Menu);
    });

    [Fact]
    public void A_press_outside_closes_it_without_reaching_what_is_behind() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = EditMenu(a);
        using var w = MenuWindow(menu, a);
        w.Click(a.Trigger).Click(a.After);
        menu.Open.Should().BeFalse();
        menu.Reason.Should().Be(ChangeReason.OutsidePress);
        a.AfterClicks.Should().Be(0);
        w.Click(a.After);
        a.AfterClicks.Should().Be(1);
    });

    [Fact]
    public void A_menu_that_isnt_modal_lets_the_press_through() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = new Menu<string>(EditKeys()) { OnAction = a.Act, Modal = false };
        using var w = MenuWindow(menu, a);
        w.Click(a.Trigger).Click(a.After);
        menu.Open.Should().BeFalse();
        a.AfterClicks.Should().Be(1);
    });

    [Fact]
    public void Opened_by_hover_it_leaves_focus_on_the_trigger_and_the_arrows_reach_into_it() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = EditMenu(a);
        using var w = MenuWindow(menu, a, openOnHover: true);
        a.Trigger.Focus();
        w.Draw().Hover(a.Trigger).Advance(Ms(150));
        menu.Open.Should().BeTrue();
        menu.Reason.Should().Be(ChangeReason.TriggerHover);
        FocusedName(w).Should().Be("Edit");
        w.Key(Key.Down);
        FocusedName(w).Should().Be("Cut");
        w.Click(a.After);
        a.AfterClicks.Should().Be(1);
    });

    [Fact]
    public void A_press_soon_after_a_hover_opened_it_keeps_it_open() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = EditMenu(a);
        using var w = MenuWindow(menu, a, openOnHover: true);
        w.Hover(a.Trigger).Advance(Ms(150));
        menu.Open.Should().BeTrue();
        w.Advance(Ms(100)).Click(a.Trigger);
        menu.Open.Should().BeTrue();
        menu.Reason.Should().Be(ChangeReason.TriggerPress);
        w.Hover(new Point(700, 500)).Advance(Ms(300));
        menu.Open.Should().BeTrue();
    });

    [Fact]
    public void A_menu_a_hover_opened_stays_once_a_submenu_opens_from_it_or_it_is_pressed() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = EditMenu(a, share: true);
        var share = ShareMenu(a, menu);
        using var w = MenuWindow(menu, a, share, openOnHover: true);
        w.Hover(a.Trigger).Advance(Ms(150));
        menu.Open.Should().BeTrue();
        w.Hover(a.Share).Advance(Ms(150));
        share.Open.Should().BeTrue();
        w.Hover(a.Email).Hover(new Point(700, 500)).Advance(Ms(500));
        menu.Open.Should().BeTrue();
        w.Click(new Point(700, 500));
        menu.Open.Should().BeFalse();

        w.Hover(a.Trigger).Advance(Ms(150));
        menu.Open.Should().BeTrue();
        w.Hover(a.Popup).Click(new Point(a.Popup.WindowPosition.X + 4, a.Popup.WindowPosition.Y + 4));
        w.Hover(new Point(700, 500)).Advance(Ms(500));
        menu.Open.Should().BeTrue();
        w.Key(Key.Escape);
        menu.Open.Should().BeFalse();

        w.Hover(a.Trigger).Advance(Ms(150));
        menu.Open.Should().BeTrue();
        w.Hover(new Point(700, 500)).Advance(Ms(500));
        menu.Open.Should().BeFalse();
    });

    [Theory]
    [InlineData(160, false)]
    [InlineData(390, true)]
    public void Opened_by_touch_it_holds_the_window_only_while_about_as_wide_as_it(int width, bool holds) => TestWindow.Run(() =>
    {
        var menu = new Menu<string>(Keys("Cut", "Copy"));
        Node trigger = default, after = default;
        int afterClicks = 0;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().Children(
            menu.Trigger(trigger = Div().W(80).H(30).Label("Edit")),
            menu.Popover(() => Div().W(width).FlexCol().Children(menu.Item(Item("Cut"), "Cut"), menu.Item(Item("Copy"), "Copy"))),
            Div().H(200),
            after = Div().W(60).H(30).Label("After").OnClick(_ => afterClicks++)), new Size(400, 400));
        w.PointerKind = PointerKind.Touch;
        w.Click(trigger).Draw();
        menu.Open.Should().BeTrue();
        w.Click(after);
        menu.Open.Should().BeFalse();
        afterClicks.Should().Be(holds ? 0 : 1);
    });

    [Fact]
    public void Typing_highlights_the_next_item_starting_with_the_letters() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = EditMenu(a);
        using var w = MenuWindow(menu, a);
        a.Trigger.Focus();
        w.Draw().Key(Key.Down).Type("p");
        FocusedName(w).Should().Be("Paste");
        w.Advance(Ms(1100)).Type("c");
        FocusedName(w).Should().Be("Cut");
        w.Advance(Ms(1100)).Type("c");
        FocusedName(w).Should().Be("Copy");
        w.Advance(Ms(1100)).Type("wo");
        FocusedName(w).Should().Be("Word wrap");
        w.Type(" w");
        FocusedName(w).Should().Be("Word wrap");
        a.Wrapped.Value.Should().BeFalse();
    });

    [Fact]
    public void Tab_leaves_the_menu_closing_it_and_Shift_Tab_goes_back_to_the_trigger() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = new Menu<string>(EditKeys()) { OnAction = a.Act, Modal = false };
        using var w = MenuWindow(menu, a);
        a.Trigger.Focus();
        w.Draw().Key(Key.Down).Tab();
        menu.Open.Should().BeFalse();
        menu.Reason.Should().Be(ChangeReason.FocusOut);
        FocusedName(w).Should().NotBe("Edit");
        a.Trigger.Focus();
        w.Draw().Key(Key.Down).Tab(backward: true);
        menu.Open.Should().BeFalse();
        FocusedName(w).Should().Be("Edit");
    });

    [Fact]
    public void Resting_on_a_submenus_item_opens_it_beside_it_and_focus_stays() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = EditMenu(a, share: true);
        var share = ShareMenu(a, menu);
        using var w = MenuWindow(menu, a, share);
        share.Nested.Should().BeTrue();
        w.Click(a.Trigger).Hover(a.Share);
        share.Open.Should().BeFalse();
        w.Advance(Ms(120));
        share.Open.Should().BeTrue();
        FocusedName(w).Should().Be("Share");
        w.Get(Role.MenuItem, "Share").Popup.Should().Be(AccessPopup.Menu);
        w.Get(Role.MenuItem, "Share").Has(AccessStates.Expanded).Should().BeTrue();
        (a.Email.WindowPosition.X > a.Share.WindowPosition.X + 100).Should().BeTrue();
        w.Hover(a.Email);
        FocusedName(w).Should().Be("Email");
        Highlighted(menu).Should().Be("Share");
        Highlighted(share).Should().Be("Email");
        a.Share.States.HasFlag(NodeStates.Highlighted).Should().BeTrue();
        a.Email.States.HasFlag(NodeStates.Highlighted).Should().BeTrue();
        w.Click(a.Email);
        a.Chosen.Should().Equal(["Email"]);
        share.Open.Should().BeFalse();
        menu.Open.Should().BeFalse();
        FocusedName(w).Should().Be("Edit");
    });

    [Fact]
    public void Right_opens_a_submenu_on_its_first_item_and_Left_closes_it_back_to_its_item() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = EditMenu(a, share: true);
        var share = ShareMenu(a, menu);
        using var w = MenuWindow(menu, a, share);
        a.Trigger.Focus();
        w.Draw().Key(Key.Up);
        FocusedName(w).Should().Be("Share");
        share.Open.Should().BeFalse();
        w.Key(Key.Right);
        share.Open.Should().BeTrue();
        FocusedName(w).Should().Be("Email");
        a.Share.States.HasFlag(NodeStates.Highlighted).Should().BeTrue();
        a.Email.States.HasFlag(NodeStates.Highlighted).Should().BeTrue();
        w.Key(Key.Down);
        FocusedName(w).Should().Be("Copy link");
        a.Share.States.HasFlag(NodeStates.Highlighted).Should().BeTrue();
        a.Email.States.HasFlag(NodeStates.Highlighted).Should().BeFalse();
        w.Key(Key.Down);
        FocusedName(w).Should().Be("Email");
        w.Key(Key.Left);
        share.Open.Should().BeFalse();
        menu.Open.Should().BeTrue();
        FocusedName(w).Should().Be("Share");
        a.Share.States.HasFlag(NodeStates.Highlighted).Should().BeTrue();
        w.Key(Key.Enter);
        share.Open.Should().BeTrue();
        FocusedName(w).Should().Be("Email");
        w.Key(Key.Escape);
        share.Open.Should().BeFalse();
        menu.Open.Should().BeTrue();
        FocusedName(w).Should().Be("Share");
        w.Key(Key.Escape);
        menu.Open.Should().BeFalse();
        FocusedName(w).Should().Be("Edit");
    });

    [Fact]
    public void Moving_onto_another_item_closes_a_submenu_the_pointer_opened() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = EditMenu(a, share: true);
        var share = ShareMenu(a, menu);
        using var w = MenuWindow(menu, a, share);
        w.Click(a.Trigger).Hover(a.Share).Advance(Ms(120));
        share.Open.Should().BeTrue();
        w.Hover(a.Paste).Advance(Ms(50));
        share.Open.Should().BeFalse();
        FocusedName(w).Should().Be("Paste");
    });

    [Fact]
    public void Escape_closes_the_parent_too_when_told_to() => TestWindow.Run(() =>
    {
        var a = new MenuApp();
        var menu = EditMenu(a, share: true);
        var share = ShareMenu(a, menu, closeParentOnEscape: true);
        using var w = MenuWindow(menu, a, share);
        a.Trigger.Focus();
        w.Draw().Key(Key.Up).Key(Key.Right);
        share.Open.Should().BeTrue();
        w.Key(Key.Escape);
        share.Open.Should().BeFalse();
        menu.Open.Should().BeFalse();
        FocusedName(w).Should().Be("Edit");
    });

    sealed class ContextApp
    {
        public Node Area, Inner, Field, Popup, Open, Rename, Remove, After;
        public readonly List<string> Chosen = new();

        public void Act(string key, ChangeDetails details) => Chosen.Add(key);
    }

    static ContextMenu<string> CardMenu(ContextApp a) => new(Keys("Open", "Rename", "Remove")) { OnAction = a.Act };

    static TestWindow ContextWindow(ContextMenu<string> menu, ContextApp a, ContextMenu<string>? inner = null,
        bool keepMounted = false) =>
        new(() => Div().SizeFull().P(20).FlexCol().Gap(10).Children(
            menu.Trigger(a.Area = Div().W(400).H(300).P(20).Children(
                a.Field = Div().W(80).H(30).Focusable().Label("Card"),
                inner is null ? Div() : inner.Trigger(a.Inner = Div().W(100).H(60).Label("Inner")))),
            menu.Popover(() => a.Popup = Div().W(140).FlexCol().Children(
                a.Open = menu.Item(Item("Open"), "Open"),
                a.Rename = menu.Item(Item("Rename"), "Rename"),
                a.Remove = menu.Item(Item("Remove"), "Remove")), keepMounted: keepMounted),
            inner is null ? Div() : inner.Popover(() => Div().W(100).FlexCol()
                .Child(inner.Item(Item("Inner item"), "Inner item"))),
            a.After = Div().W(60).H(30).Focusable().Label("After")));

    static void Touch(TestWindow w, Point p, bool down)
    {
        w.Window.Dispatch(down
            ? new MouseDownEvent(p, MouseButton.Left, Modifiers.None, 1, PointerKind.Touch)
            : new MouseUpEvent(p, MouseButton.Left, Modifiers.None, PointerKind.Touch));
        w.Draw();
    }

    static void WithRelease(bool onRelease, Action test) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Current with { ContextMenuOnRelease = onRelease };
        test();
    });

    static void Here(Action test) => test();

    [Fact]
    public void A_right_press_opens_the_context_menu_at_the_pointer_and_holds_the_window() => WithRelease(false, () =>
        Here(() =>
        {
            var a = new ContextApp();
            var menu = CardMenu(a);
            using var w = ContextWindow(menu, a);
            var at = new Point(300, 200);
            w.Press(at, MouseButton.Right);
            menu.Open.Should().BeTrue();
            menu.Reason.Should().Be(ChangeReason.TriggerPress);
            a.Popup.WindowPosition.Should().Be(new Point(at.X + 2, at.Y - 5));
            w.Tree.Focus!.Role.Should().Be(Role.Menu);
            Highlighted(menu).Should().BeNull();
            w.Release(MouseButton.Right);
            menu.Open.Should().BeTrue();
            ((a.Area.States & NodeStates.Open) != 0).Should().BeTrue();
            w.Query(Role.Button, "After").Should().BeNull();
            w.Click(a.Rename);
            a.Chosen.Should().Equal(["Rename"]);
            menu.Open.Should().BeFalse();
        }));

    [Fact]
    public void Held_from_the_right_press_and_let_go_over_an_item_chooses_it() => WithRelease(false, () =>
        Here(() =>
        {
            var a = new ContextApp();
            var menu = CardMenu(a);
            using var w = ContextWindow(menu, a);
            w.Press(new Point(300, 200), MouseButton.Right).Hover(a.Remove).Release(MouseButton.Right);
            a.Chosen.Should().Equal(["Remove"]);
            menu.Open.Should().BeFalse();
        }));

    [Fact]
    public void Held_half_a_second_and_let_go_outside_it_closes_but_sooner_it_stays() => WithRelease(false, () =>
        Here(() =>
        {
            var a = new ContextApp();
            var menu = CardMenu(a);
            using var w = ContextWindow(menu, a);
            w.Press(new Point(300, 200), MouseButton.Right).Hover(new Point(100, 100)).Release(MouseButton.Right);
            menu.Open.Should().BeTrue();
            w.Key(Key.Escape);
            menu.Open.Should().BeFalse();
            w.Press(new Point(300, 200), MouseButton.Right).Advance(Ms(600)).Hover(new Point(100, 100)).Release(MouseButton.Right);
            menu.Open.Should().BeFalse();
            menu.Reason.Should().Be(ChangeReason.CancelOpen);
        }));

    [Fact]
    public void Opening_as_the_button_comes_up_its_release_chooses_nothing() => WithRelease(true, () =>
        Here(() =>
        {
            var a = new ContextApp();
            var menu = CardMenu(a);
            using var w = ContextWindow(menu, a);
            w.Press(new Point(300, 200), MouseButton.Right);
            menu.Open.Should().BeFalse();
            w.Release(MouseButton.Right);
            menu.Open.Should().BeTrue();
            a.Popup.WindowPosition.Should().Be(new Point(302, 195));
            a.Chosen.Should().BeEmpty();
        }));

    [Fact]
    public void A_right_press_elsewhere_while_open_closes_it() => WithRelease(false, () =>
        Here(() =>
        {
            var a = new ContextApp();
            var menu = CardMenu(a);
            using var w = ContextWindow(menu, a);
            w.Click(new Point(300, 200), MouseButton.Right);
            menu.Open.Should().BeTrue();
            w.Click(new Point(100, 280));
            menu.Open.Should().BeFalse();
            menu.Reason.Should().Be(ChangeReason.OutsidePress);
        }));

    [Fact]
    public void Shift_F10_opens_it_under_what_holds_focus_on_its_first_item_and_Escape_gives_focus_back() => TestWindow.Run(() =>
    {
        var a = new ContextApp();
        var menu = CardMenu(a);
        using var w = ContextWindow(menu, a);
        a.Field.Focus();
        w.Draw().Key(Key.F10, Modifiers.Shift);
        menu.Open.Should().BeTrue();
        FocusedName(w).Should().Be("Open");
        var box = a.Field.WindowBounds().Box;
        a.Popup.WindowPosition.Should().Be(new Point(box.X, box.Y + box.Height));
        w.Key(Key.Escape);
        menu.Open.Should().BeFalse();
        FocusedName(w).Should().Be("Card");
    });

    [Fact]
    public void Tab_keeps_to_the_context_menu_and_Shift_Tab_leaves_it() => TestWindow.Run(() =>
    {
        var a = new ContextApp();
        var menu = CardMenu(a);
        using var w = ContextWindow(menu, a);
        a.Field.Focus();
        w.Draw().Key(Key.F10, Modifiers.Shift).Tab();
        menu.Open.Should().BeTrue();
        a.Popup.Contains(a.Popup.FocusedInWindow()).Should().BeTrue();
        w.Tab(backward: true);
        menu.Open.Should().BeFalse();
        menu.Reason.Should().Be(ChangeReason.FocusOut);
        FocusedName(w).Should().Be("Card");
    });

    [Fact]
    public void A_finger_held_still_half_a_second_opens_it_and_lifting_it_keeps_it_open() => TestWindow.Run(() =>
    {
        var a = new ContextApp();
        var menu = CardMenu(a);
        using var w = ContextWindow(menu, a);
        var at = new Point(300, 200);
        Touch(w, at, down: true);
        w.Advance(Ms(450));
        menu.Open.Should().BeFalse();
        w.Advance(Ms(100));
        menu.Open.Should().BeTrue();
        (menu.Reason == ChangeReason.TriggerPress ? PointerKind.Touch : PointerKind.Mouse).Should().Be(PointerKind.Touch);
        a.Popup.WindowPosition.Should().Be(new Point(at.X + 2, at.Y + 10 - 5));
        Touch(w, at, down: false);
        menu.Open.Should().BeTrue();
        Touch(w, new Point(100, 280), down: true);
        Touch(w, new Point(100, 280), down: false);
        menu.Open.Should().BeTrue();
        w.Advance(Ms(600));
        Touch(w, new Point(100, 280), down: true);
        menu.Open.Should().BeFalse();
    });

    [Fact]
    public void A_finger_that_moves_is_scrolling_not_asking_for_the_menu() => TestWindow.Run(() =>
    {
        var a = new ContextApp();
        var menu = CardMenu(a);
        using var w = ContextWindow(menu, a);
        Touch(w, new Point(300, 200), down: true);
        w.Window.Dispatch(new MouseMoveEvent(new Point(300, 215), Modifiers.None, PointerKind.Touch));
        w.Draw().Advance(Ms(600));
        menu.Open.Should().BeFalse();
    });

    [Fact]
    public void An_inner_area_takes_the_press_and_the_outer_menu_stays_closed() => WithRelease(false, () =>
        Here(() =>
        {
            var a = new ContextApp();
            var outer = CardMenu(a);
            var inner = new ContextMenu<string>(Keys("Inner item")) { OnAction = a.Act };
            using var w = ContextWindow(outer, a, inner);
            w.Click(a.Inner, MouseButton.Right);
            inner.Open.Should().BeTrue();
            outer.Open.Should().BeFalse();
            w.Key(Key.Escape).Click(new Point(300, 250), MouseButton.Right);
            outer.Open.Should().BeTrue();
            inner.Open.Should().BeFalse();
        }));

    sealed class BarApp
    {
        public Node Bar, File, Edit, View, New, Save, Undo, Redo, Zoom, After;
        public readonly List<string> Chosen = new();

        public void Act(string key, ChangeDetails details) => Chosen.Add(key);
    }

    static Menu<string> BarMenu(Menubar bar, BarApp a, params string[] names) => new(Keys(names)) { Bar = bar, OnAction = a.Act };

    static (Menu<string> File, Menu<string> Edit, Menu<string> View) BarMenus(Menubar bar, BarApp a) =>
        (BarMenu(bar, a, "New", "Save"), BarMenu(bar, a, "Undo", "Redo"), BarMenu(bar, a, "Zoom"));

    static TestWindow BarWindow(Menubar bar, Menu<string> file, Menu<string> edit, Menu<string> view, BarApp a,
        bool keepMounted = false)
    {
        static Node Entry(Menu<string> m, string text) => m.Item(Item(text), text);
        return new TestWindow(() => Div().SizeFull().P(20).FlexCol().Gap(10).Children(
            a.Bar = bar.Root(Div().FlexRow().Gap(4).Children(
                file.Trigger(a.File = Div().W(60).H(24).Label("File")),
                file.Popover(() => Div().W(140).FlexCol().Children(
                    a.New = Entry(file, "New"), a.Save = Entry(file, "Save")), keepMounted: keepMounted),
                edit.Trigger(a.Edit = Div().W(60).H(24).Label("Edit")),
                edit.Popover(() => Div().W(140).FlexCol().Children(
                    a.Undo = Entry(edit, "Undo"), a.Redo = Entry(edit, "Redo")), keepMounted: keepMounted),
                view.Trigger(a.View = Div().W(60).H(24).Label("View")),
                view.Popover(() => Div().W(140).FlexCol().Children(
                    a.Zoom = Entry(view, "Zoom")), keepMounted: keepMounted))),
            a.After = Div().W(60).H(30).Focusable().Label("After")));
    }

    [Fact]
    public void A_menubar_is_one_Tab_stop_whose_triggers_are_menu_items_opening_menus() => TestWindow.Run(() =>
    {
        var bar = new Menubar();
        var a = new BarApp();
        var (file, edit, view) = BarMenus(bar, a);
        using var w = BarWindow(bar, file, edit, view, a);
        var root = w.Get(Role.MenuBar);
        root.Has(AccessStates.Horizontal).Should().BeTrue();
        var items = root.QueryAll(Role.MenuItem);
        items.Select(i => i.Name).Should().Equal(["File", "Edit", "View"]);
        items.Should().AllSatisfy(i => i.Popup.Should().Be(AccessPopup.Menu));
        w.Tab();
        FocusedName(w).Should().Be("File");
        w.Key(Key.Right);
        FocusedName(w).Should().Be("Edit");
        edit.Open.Should().BeFalse();
        w.Tab();
        FocusedName(w).Should().Be("After");
        w.Tab(backward: true);
        FocusedName(w).Should().Be("Edit");
    });

    [Fact]
    public void With_one_menu_open_the_pointer_onto_another_trigger_opens_that_one_at_once() => TestWindow.Run(() =>
    {
        var bar = new Menubar();
        var a = new BarApp();
        var (file, edit, view) = BarMenus(bar, a);
        using var w = BarWindow(bar, file, edit, view, a);
        w.Hover(a.Edit).Advance(Ms(300));
        edit.Open.Should().BeFalse();
        w.Click(a.File);
        file.Open.Should().BeTrue();
        bar.HasOpenMenu.Should().BeTrue();
        w.Hover(a.Edit);
        file.Open.Should().BeFalse();
        edit.Open.Should().BeTrue();
        edit.Instant.Should().Be(PopupInstant.Group);
        file.Instant.Should().Be(PopupInstant.Group);
        FocusedName(w).Should().Be("Edit");
        w.Hover(a.Undo);
        FocusedName(w).Should().Be("Undo");
        w.Hover(a.Edit);
        edit.Open.Should().BeTrue();
        w.Click(a.Edit);
        edit.Open.Should().BeFalse();
    });

    [Fact]
    public void The_arrows_along_the_bar_go_from_menu_to_menu() => TestWindow.Run(() =>
    {
        var bar = new Menubar();
        var a = new BarApp();
        var (file, edit, view) = BarMenus(bar, a);
        using var w = BarWindow(bar, file, edit, view, a);
        a.File.Focus();
        w.Draw().Key(Key.Down);
        file.Open.Should().BeTrue();
        FocusedName(w).Should().Be("New");
        w.Key(Key.Right);
        file.Open.Should().BeFalse();
        edit.Open.Should().BeTrue();
        FocusedName(w).Should().Be("Undo");
        w.Key(Key.Right).Key(Key.Right);
        file.Open.Should().BeTrue();
        FocusedName(w).Should().Be("New");
        w.Key(Key.Left);
        view.Open.Should().BeTrue();
        FocusedName(w).Should().Be("Zoom");
        w.Key(Key.Escape);
        view.Open.Should().BeFalse();
        FocusedName(w).Should().Be("View");
        w.Key(Key.Left).Key(Key.Up);
        edit.Open.Should().BeTrue();
        FocusedName(w).Should().Be("Redo");
    });

    [Fact]
    public void With_a_menu_open_the_keyboard_moving_along_the_triggers_opens_each_in_turn() => TestWindow.Run(() =>
    {
        var bar = new Menubar();
        var a = new BarApp();
        var (file, edit, view) = BarMenus(bar, a);
        using var w = BarWindow(bar, file, edit, view, a);
        w.Click(a.File).Hover(a.Edit);
        edit.Open.Should().BeTrue();
        w.Key(Key.Right);
        FocusedName(w).Should().Be("View");
        view.Open.Should().BeTrue();
        edit.Open.Should().BeFalse();
        view.Reason.Should().Be(ChangeReason.TriggerFocus);
        view.Instant.Should().Be(PopupInstant.Group);
        w.Key(Key.Down);
        FocusedName(w).Should().Be("Zoom");
    });

    [Fact]
    public void A_menu_that_refuses_to_close_keeps_the_other_from_opening() => TestWindow.Run(() =>
    {
        var bar = new Menubar();
        var a = new BarApp();
        var file = new Menu<string>(Keys("New", "Save"))
        {
            Bar = bar,
            OnChange = (open, ref d) =>
            {
                if (!open && d.Reason == ChangeReason.SiblingOpen)
                {
                    d.Cancel();
                }
            },
        };
        Menu<string> edit = BarMenu(bar, a, "Undo", "Redo"), view = BarMenu(bar, a, "Zoom");
        using var w = BarWindow(bar, file, edit, view, a);
        w.Click(a.File).Hover(a.Edit);
        file.Open.Should().BeTrue();
        edit.Open.Should().BeFalse();
    });

    [Fact]
    public void The_open_menus_trigger_closes_it_on_the_click_and_a_press_outside_closes_it() => TestWindow.Run(() =>
    {
        var bar = new Menubar();
        var a = new BarApp();
        var (file, edit, view) = BarMenus(bar, a);
        using var w = BarWindow(bar, file, edit, view, a);
        w.Click(a.File).Hover(a.View);
        view.Open.Should().BeTrue();
        w.Press(a.View);
        view.Open.Should().BeTrue();
        w.Release();
        view.Open.Should().BeFalse();
        view.Reason.Should().Be(ChangeReason.TriggerPress);
        w.Click(a.View);
        view.Open.Should().BeTrue();
        w.Click(new Point(500, 500));
        view.Open.Should().BeFalse();
        view.Reason.Should().Be(ChangeReason.OutsidePress);
    });

    [Fact]
    public void A_disabled_bar_opens_nothing() => TestWindow.Run(() =>
    {
        var off = Signal(true);
        var bar = new Menubar { Disabled = () => off.Value };
        var a = new BarApp();
        var (file, edit, view) = BarMenus(bar, a);
        using var w = BarWindow(bar, file, edit, view, a);
        w.Click(a.File);
        file.Open.Should().BeFalse();
        off.Value = false;
        w.Draw().Click(a.File);
        file.Open.Should().BeTrue();
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Theory]
        [InlineData("open")]
        [InlineData("arrows")]
        [InlineData("hover")]
        public void Opening_moving_and_closing_allocate_nothing_once_warm(string scenario) => TestWindow.Run(() =>
        {
            var a = new MenuApp();
            var menu = EditMenu(a);
            using var w = MenuWindow(menu, a, keepMounted: true);
            if (scenario != "open")
            {
                w.Click(a.Trigger);
            }

            Action<int> step = scenario switch
            {
                "open" => i => { w.Click(a.Trigger).Advance(Ms(17)); w.Key(Key.Escape).Advance(Ms(17)); }
                ,
                "arrows" => i => w.Key((i & 4) == 0 ? Key.Down : Key.Up),
                _ => i => w.Hover((i & 1) == 0 ? a.Cut : a.Paste),
            };
            long bytes = Allocation.Steady(step, 40, 40);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 40 steps");
        });

        [Theory]
        [InlineData("context")]
        [InlineData("bar")]
        public void A_context_menu_and_a_bars_switching_allocate_nothing_once_warm(string scenario) => WithRelease(false, () =>
            Here(() =>
            {
                Action<int> step;
                TestWindow w;
                if (scenario == "context")
                {
                    var c = new ContextApp();
                    var menu = CardMenu(c);
                    w = ContextWindow(menu, c, keepMounted: true);
                    step = i => { w.Click(new Point(300 + (i & 3), 200), MouseButton.Right).Advance(Ms(17)); w.Key(Key.Escape).Advance(Ms(17)); };
                }
                else
                {
                    var bar = new Menubar();
                    var b = new BarApp();
                    var (file, edit, view) = BarMenus(bar, b);
                    w = BarWindow(bar, file, edit, view, b, keepMounted: true);
                    w.Click(b.File);
                    step = i => w.Hover((i & 1) == 0 ? b.Edit : b.File).Advance(Ms(17));
                }
                using (w)
                {
                    long bytes = Allocation.Steady(step, 40, 40);
                    (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 40 steps");
                }
            }));
    }
}
