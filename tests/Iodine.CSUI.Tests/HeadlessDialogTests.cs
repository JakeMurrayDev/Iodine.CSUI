using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Dialogs, alert dialogs and modal popovers driven as a person would: what a modal layer does to focus, the pointer and
/// assistive technology, how each kind closes, and dialogs opened from dialogs.
/// </summary>
public class HeadlessDialogTests
{
    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    static string FocusedName(TestWindow w) => w.Tree.Focus?.Name ?? "";

    sealed class App
    {
        public Node Trigger, Behind, Page, Backdrop, Viewport, Popup, First, Last;
        public Node InnerTrigger, InnerBackdrop, InnerPopup, InnerFirst, MenuTrigger, MenuItem;
        public int BehindClicks;
    }

    // A page that scrolls, holding the trigger, a button and the dialog's portal. The popup sits in a viewport over the
    // window (centred: 490..790 across, about 330..470 down), or without one at (490, 300), the window's other presses
    // then landing on the dialog's modal layer.
    static TestWindow DialogWindow(Dialog dlg, out App app, bool viewport = true, bool backdrop = false,
        Dialog? inner = null, bool innerBackdrop = false, Popover? menu = null)
    {
        var a = app = new App();
        Node Popup() => a.Popup = dlg.Popup((viewport ? Div() : Div().Fixed().Left(490).Top(300)).W(300).P(10).FlexCol().Gap(4).Children(
            dlg.Title(Text("Edit profile")),
            dlg.Description(Text("Changes are saved when you press Save.")),
            a.First = Div().W(60).H(20).Label("Name").OnClick(_ => { }),
            inner is null ? Div() : inner.Trigger(a.InnerTrigger = Div().W(60).H(20).Label("More")),
            inner is null ? Div() : inner.Portal(() => Div().Children(
                a.InnerBackdrop = inner.Backdrop(Div(), forceRender: innerBackdrop),
                a.InnerPopup = inner.Popup(Div().Fixed().Left(540).Top(350).W(200).P(10).FlexCol().Gap(4).Children(
                    inner.Title(Text("More options")),
                    a.InnerFirst = Div().W(60).H(20).Label("Deep").OnClick(_ => { }),
                    inner.Close(Div().W(60).H(20).Label("Back")))))),
            menu is null ? Div() : menu.Trigger(a.MenuTrigger = Div().W(60).H(20).Label("Menu")),
            menu is null ? Div() : menu.Portal(() => menu.Positioner(Div()).Child(menu.Popup(Div().W(100).P(4).Children(
                menu.Title(Text("Menu")),
                a.MenuItem = Div().W(60).H(20).Label("Item").OnClick(_ => { }))))),
            a.Last = dlg.Close(Div().W(60).H(20).Label("Save"))));
        return new TestWindow(() => Div().SizeFull().Child(
            a.Page = Div().SizeFull().OverflowYScroll().Child(Div().H(3000).P(20).FlexCol().Gap(10).ItemsStart().Children(
                dlg.Trigger(a.Trigger = Div().W(80).H(30).Label("Edit")),
                a.Behind = Div().W(80).H(30).Label("Behind").OnClick(_ => a.BehindClicks++).When(NodeStates.Hover, Shade),
                dlg.Portal(() => Div().Children(
                    backdrop ? a.Backdrop = dlg.Backdrop(Div()) : Div(),
                    viewport ? a.Viewport = dlg.Viewport(Div().ItemsCenter().JustifyCenter().Child(Popup())) : Popup()))))));
    }

    static readonly Point Away = new(1000, 700);   // outside the popup, over nothing of the page's but its view

    // A hover style, so the window keeps the node's Hover state.
    static void Shade(StyleScope s) => s.Bg(Rgba.Hex(0xEEEEEE));

    // ---------------------------------------------------------------- modal

    [Fact]
    public void A_modal_dialog_takes_focus_keeps_Tab_and_shows_assistive_technology_only_itself() => TestWindow.Run(() =>
    {
        var dlg = new Dialog();
        using var w = DialogWindow(dlg, out var a);
        Assert.NotNull(w.Query(Role.Button, "Behind"));
        w.Click(a.Trigger);
        Assert.True(dlg.Open);
        Assert.Equal("Name", FocusedName(w));                            // its first Tab stop
        var dialog = w.Get(Role.Dialog, "Edit profile");
        Assert.True(dialog.Has(AccessStates.Modal));
        Assert.Equal("Changes are saved when you press Save.", dialog.Description);
        Assert.Null(w.Query(Role.Button, "Behind"));                     // the rest of the window is hidden
        Assert.Null(w.Query(Role.Button, "Edit"));
        Assert.Empty(w.Window.AccessMissed());

        w.Tab();
        Assert.Equal("Save", FocusedName(w));
        w.Tab();
        Assert.Equal("Name", FocusedName(w));                            // round again, never out
        w.Tab(backward: true);
        Assert.Equal("Save", FocusedName(w));

        w.Key(Key.Escape);
        Assert.False(dlg.Open);
        Assert.Equal(ChangeReason.EscapeKey, dlg.Reason);
        Assert.Equal("Edit", FocusedName(w));                            // back to its trigger
        Assert.NotNull(w.Query(Role.Button, "Behind"));                  // shown again as it starts closing
        Assert.False(w.Get(Role.Dialog, "Edit profile").Has(AccessStates.Modal));
        Assert.Empty(w.Window.AccessMissed());
    });

    [Fact]
    public void The_pointer_reaches_nothing_behind_a_modal_dialog_and_a_click_there_closes_it() => TestWindow.Run(() =>
    {
        var dlg = new Dialog();
        using var w = DialogWindow(dlg, out var a, viewport: false);
        w.Click(a.Trigger);
        w.Hover(a.Behind);
        Assert.Equal(NodeStates.None, a.Behind.States & NodeStates.Hover);   // not hovered through the layer
        w.Wheel(Away, 200);
        Assert.Equal(0, a.Page.ScrollOffset.Y);                          // the view behind doesn't scroll
        w.Wheel(a.Popup, 200);
        Assert.Equal(0, a.Page.ScrollOffset.Y);                          // nor does the wheel go out through the dialog
        w.Press(a.Behind);
        Assert.True(dlg.Open);                                           // a click, not a press, closes it
        w.Release();
        Assert.False(dlg.Open);
        Assert.Equal(ChangeReason.OutsidePress, dlg.Reason);
        Assert.Equal(0, a.BehindClicks);                                 // the button behind never heard it
        Assert.Equal("Edit", FocusedName(w));

        w.Advance(Ms(100)).Click(a.Trigger);
        w.Press(a.First).Hover(Away).Release();
        Assert.True(dlg.Open);                                           // a press that began inside
        w.Click(a.Popup);
        Assert.True(dlg.Open);
        w.Key(Key.Escape).Advance(Ms(100));
        w.Hover(a.Behind);
        Assert.NotEqual(NodeStates.None, a.Behind.States & NodeStates.Hover);   // the layer is gone
        w.Click(a.Behind);
        Assert.Equal(1, a.BehindClicks);
    });

    [Fact]
    public void A_modal_dialog_closes_on_its_viewport_or_backdrop() => TestWindow.Run(() =>
    {
        var dlg = new Dialog();
        using (var w = DialogWindow(dlg, out var a))
        {
            w.Click(a.Trigger);
            w.Click(Away);                                               // on the viewport, outside the popup
            Assert.False(dlg.Open);
            Assert.Equal(ChangeReason.OutsidePress, dlg.Reason);
        }
        var second = new Dialog();
        using (var w = DialogWindow(second, out var a, viewport: false, backdrop: true))
        {
            w.Click(a.Trigger);
            Assert.True((a.Backdrop.States & NodeStates.Open) != 0);
            w.Click(Away);                                               // on the backdrop
            Assert.False(second.Open);
        }
    });

    [Fact]
    public void A_press_outside_leaves_it_open_when_pointer_dismissal_is_off() => TestWindow.Run(() =>
    {
        var dlg = new Dialog { DisablePointerDismissal = true };
        using var w = DialogWindow(dlg, out var a);
        w.Click(a.Trigger).Click(Away);
        Assert.True(dlg.Open);
        w.Click(a.Last);
        Assert.False(dlg.Open);
        Assert.Equal(ChangeReason.ClosePress, dlg.Reason);
    });

    [Fact]
    public void A_dialog_opened_from_code_gives_focus_back_to_what_held_it() => TestWindow.Run(() =>
    {
        var dlg = new Dialog();
        using var w = DialogWindow(dlg, out var a);
        w.Click(a.Behind);
        Assert.Equal("Behind", FocusedName(w));
        dlg.Show();
        w.Draw();
        Assert.Equal("Name", FocusedName(w));
        dlg.Hide();
        w.Draw();
        Assert.Equal("Behind", FocusedName(w));
        Assert.Equal(ChangeReason.ImperativeAction, dlg.Reason);
    });

    [Fact]
    public void A_dialog_built_open_takes_focus_once_it_is_laid_out() => TestWindow.Run(() =>
    {
        var dlg = new Dialog(open: true);
        using var w = DialogWindow(dlg, out var a);
        Assert.Equal("Name", FocusedName(w));
        Assert.Null(w.Query(Role.Button, "Behind"));
    });

    [Fact]
    public void Initial_and_final_focus_go_where_they_are_told() => TestWindow.Run(() =>
    {
        App a = null!;
        PointerKind? opened = PointerKind.Pen, closed = PointerKind.Pen;
        var dlg = new Dialog
        {
            InitialFocus = how => { opened = how; return a.Last; },
            FinalFocus = how => { closed = how; return a.Behind; },
        };
        using var w = DialogWindow(dlg, out a);
        w.Click(a.Trigger);
        Assert.Equal(PointerKind.Mouse, opened);
        Assert.Equal("Save", FocusedName(w));
        w.Key(Key.Escape);
        Assert.Equal(PointerKind.Keyboard, closed);
        Assert.Equal("Behind", FocusedName(w));
    });

    // ---------------------------------------------------------------- other regimes

    [Fact]
    public void A_trap_focus_dialog_keeps_Tab_but_lets_the_pointer_through_and_closes_as_a_press_goes_down() => TestWindow.Run(() =>
    {
        var dlg = new Dialog { Modal = PopupModal.TrapFocus };
        using var w = DialogWindow(dlg, out var a, viewport: false);
        w.Click(a.Trigger);
        Assert.Null(w.Query(Role.Button, "Behind"));                     // hidden from assistive technology
        w.Tab().Tab();
        Assert.Equal("Name", FocusedName(w));
        w.Hover(a.Behind);
        Assert.NotEqual(NodeStates.None, a.Behind.States & NodeStates.Hover);
        w.Press(a.Behind);
        Assert.False(dlg.Open);                                          // on the press
        w.Release();
        Assert.Equal(1, a.BehindClicks);                                 // and the press reached the button
    });

    [Fact]
    public void A_dialog_that_is_not_modal_closes_as_focus_leaves_or_on_a_click_outside() => TestWindow.Run(() =>
    {
        var dlg = new Dialog { Modal = PopupModal.None };
        using var w = DialogWindow(dlg, out var a, viewport: false);
        w.Click(a.Trigger);
        Assert.NotNull(w.Query(Role.Button, "Behind"));
        Assert.False(w.Get(Role.Dialog, "Edit profile").Has(AccessStates.Modal));
        w.Tab(backward: true);
        Assert.Equal("Behind", FocusedName(w));
        Assert.False(dlg.Open);                                          // Shift+Tab went out of it
        Assert.Equal(ChangeReason.FocusOut, dlg.Reason);

        w.Advance(Ms(100)).Click(a.Trigger);
        w.Press(Away);
        Assert.True(dlg.Open);
        w.Release();
        Assert.False(dlg.Open);
        Assert.Equal(ChangeReason.OutsidePress, dlg.Reason);
        w.Advance(Ms(100)).Click(a.Trigger).Click(a.Trigger);
        Assert.False(dlg.Open);                                          // its trigger closes it too
        Assert.Equal(ChangeReason.TriggerPress, dlg.Reason);
    });

    [Fact]
    public void An_alert_dialog_is_closed_only_by_an_answer_Escape_or_code() => TestWindow.Run(() =>
    {
        var alert = new AlertDialog();
        Node trigger = default, cancel = default, discard = default;
        int discarded = 0;
        using var w = new TestWindow(() => Div().SizeFull().P(20).Children(
            trigger = alert.Trigger(Div().W(80).H(30).Label("Discard")),
            alert.Portal(() => alert.Viewport(Div().ItemsCenter().JustifyCenter().Child(
                alert.Popup(Div().W(300).P(10).FlexCol().Gap(4).Children(
                    alert.Title(Text("Discard draft?")),
                    alert.Description(Text("You can't undo this.")),
                    cancel = alert.Close(Div().W(60).H(20).Label("Cancel")),
                    discard = alert.Close(Div().W(60).H(20).Label("Discard draft").OnClick(_ => discarded++)))))))));
        w.Click(trigger);
        var node = w.Get(Role.AlertDialog, "Discard draft?");
        Assert.True(node.Has(AccessStates.Modal));
        Assert.Contains("role: AlertDialog", w.Window.AccessKitUpdate(full: true));
        Assert.Equal("Cancel", FocusedName(w));
        w.Click(Away);
        Assert.True(alert.Open);                                         // never on a press outside
        w.Click(discard);
        Assert.False(alert.Open);
        Assert.Equal(1, discarded);
        w.Advance(Ms(100)).Click(trigger).Key(Key.Escape);
        Assert.False(alert.Open);
        Assert.Equal("Discard", FocusedName(w));
    });

    // ---------------------------------------------------------------- nested

    [Fact]
    public void A_dialog_opened_from_a_dialog_is_on_top_and_closes_first() => TestWindow.Run(() =>
    {
        var dlg = new Dialog();
        var inner = new Dialog();
        using var w = DialogWindow(dlg, out var a, viewport: false, backdrop: true, inner: inner);
        w.Click(a.Trigger).Click(a.InnerTrigger);
        Assert.True(inner.Open);
        Assert.True(inner.Nested);
        Assert.False(dlg.Nested);
        Assert.Equal(1, dlg.NestedOpen);
        Assert.NotEqual(NodeStates.None, a.Popup.States & NodeStates.NestedOpen);
        Assert.NotEqual(NodeStates.None, a.InnerPopup.States & NodeStates.Nested);
        Assert.True(a.InnerBackdrop.Style.Hidden);                       // the one under it covers the window already
        Assert.Equal("Deep", FocusedName(w));
        Assert.Null(w.Query(Role.Button, "Save"));                       // only the top dialog shows
        w.Tab().Tab();
        Assert.Equal("Deep", FocusedName(w));                            // Tab keeps to the top dialog

        w.Key(Key.Escape);
        Assert.False(inner.Open);
        Assert.True(dlg.Open);                                           // Escape closed only the top one
        Assert.Equal(0, dlg.NestedOpen);
        Assert.Equal("More", FocusedName(w));

        w.Click(a.InnerTrigger).Click(Away);
        Assert.False(inner.Open);                                        // a press outside both closes the top one
        Assert.True(dlg.Open);
        w.Click(Away);
        Assert.False(dlg.Open);
    });

    [Fact]
    public void A_nested_dialog_shows_its_backdrop_when_asked() => TestWindow.Run(() =>
    {
        var dlg = new Dialog();
        var inner = new Dialog();
        using var w = DialogWindow(dlg, out var a, viewport: false, inner: inner, innerBackdrop: true);
        w.Click(a.Trigger).Click(a.InnerTrigger);
        Assert.False(a.InnerBackdrop.Style.Hidden);
    });

    [Fact]
    public void A_press_a_modal_menu_inside_a_dialog_blocks_closes_the_menu_not_the_dialog() => TestWindow.Run(() =>
    {
        var dlg = new Dialog();
        var menu = new Popover { Modal = PopupModal.Modal };
        using var w = DialogWindow(dlg, out var a, viewport: false, menu: menu);
        w.Click(a.Trigger).Click(a.MenuTrigger);
        Assert.True(menu.Open);
        w.Click(a.First);                                                // in the dialog, but behind the menu's layer
        Assert.False(menu.Open);
        Assert.True(dlg.Open);
        w.Click(a.MenuTrigger).Click(Away);                              // behind both
        Assert.False(menu.Open);
        Assert.True(dlg.Open);
        w.Click(Away);
        Assert.False(dlg.Open);
    });

    // ---------------------------------------------------------------- modal popover

    [Fact]
    public void A_modal_popover_keeps_the_pointer_to_itself_and_its_trigger() => TestWindow.Run(() =>
    {
        var pop = new Popover { Modal = PopupModal.Modal };
        Node trigger = default, before = default, popup = default, copy = default, done = default;
        int clicks = 0;
        using var w = new TestWindow(() => Div().SizeFull().P(100).FlexRow().Gap(20).ItemsStart().Children(
            before = Div().W(60).H(30).Label("Before").OnClick(_ => clicks++).When(NodeStates.Hover, Shade),
            pop.Trigger(trigger = Div().W(80).H(30).Label("Share").When(NodeStates.Hover, Shade)),
            pop.Portal(() => pop.Positioner(Div()).Child(popup = pop.Popup(Div().W(200).P(10).FlexCol().Gap(4).Children(
                pop.Title(Text("Share this page")),
                copy = Div().W(60).H(20).Label("Copy").OnClick(_ => { }),
                done = pop.Close(Div().W(60).H(20).Label("Done"))))))));
        w.Click(trigger);
        Assert.Equal("Copy", FocusedName(w));
        w.Tab().Tab();
        Assert.Equal("Copy", FocusedName(w));                            // with a close part, Tab keeps to it
        w.Hover(before);
        Assert.Equal(NodeStates.None, before.States & NodeStates.Hover);
        w.Hover(trigger);
        Assert.NotEqual(NodeStates.None, trigger.States & NodeStates.Hover);   // its trigger is still in reach
        w.Click(trigger);
        Assert.False(pop.Open);
        Assert.Equal(ChangeReason.TriggerPress, pop.Reason);
        w.Advance(Ms(100)).Click(trigger).Click(before);
        Assert.False(pop.Open);
        Assert.Equal(ChangeReason.OutsidePress, pop.Reason);
        Assert.Equal(0, clicks);
    });

    [Fact]
    public void A_modal_popover_with_no_close_part_lets_Tab_leave_and_a_hover_opened_one_is_not_modal() => TestWindow.Run(() =>
    {
        var pop = new Popover { Modal = PopupModal.Modal };
        Node trigger = default, before = default, after = default;
        using var w = new TestWindow(() => Div().SizeFull().P(100).FlexRow().Gap(20).ItemsStart().Children(
            before = Div().W(60).H(30).Label("Before").OnClick(_ => { }).When(NodeStates.Hover, Shade),
            pop.Trigger(trigger = Div().W(80).H(30).Label("Share"), openOnHover: true),
            pop.Portal(() => pop.Positioner(Div()).Child(pop.Popup(Div().W(200).P(10).Children(
                pop.Title(Text("Share this page")),
                Div().W(60).H(20).Label("Copy").OnClick(_ => { }))))),
            after = Div().W(60).H(30).Label("After").OnClick(_ => { })));
        w.Hover(trigger).Advance(Ms(400));
        Assert.True(pop.Open);
        Assert.Equal(ChangeReason.TriggerHover, pop.Reason);
        w.Hover(before);
        Assert.NotEqual(NodeStates.None, before.States & NodeStates.Hover);   // not modal while hover-opened
        w.Advance(Ms(100)).Click(trigger);
        Assert.True(pop.Open);
        Assert.Equal("Copy", FocusedName(w));
        w.Tab();
        Assert.False(pop.Open);                                          // no close part: Tab leaves, and closes it
    });

    // ---------------------------------------------------------------- keys

    [Fact]
    public void Arrow_keys_in_a_dialog_opened_from_a_toolbar_stay_out_of_the_toolbar() => TestWindow.Run(() =>
    {
        var bar = new Toolbar();
        var dlg = new Dialog();
        Node bold = default, open = default, field = default, italic = default;
        using var w = new TestWindow(() => Div().SizeFull().P(20).Child(bar.Root(Div().FlexRow().Gap(4).Children(
            bold = bar.Button(Div().W(60).H(30).Label("Bold").OnClick(_ => { })),
            open = bar.Button(dlg.Trigger(Div().W(60).H(30).Label("Link"))),
            dlg.Portal(() => dlg.Viewport(Div().ItemsCenter().JustifyCenter().Child(dlg.Popup(Div().W(200).P(10).Children(
                dlg.Title(Text("Insert link")),
                field = Div().W(60).H(20).Label("Address").OnClick(_ => { }),
                dlg.Close(Div().W(60).H(20).Label("Insert"))))))),
            italic = bar.Button(Div().W(60).H(30).Label("Italic").OnClick(_ => { }))))));
        w.Click(open);
        Assert.Equal("Address", FocusedName(w));
        w.Key(Key.Right).Key(Key.End);
        Assert.Equal("Address", FocusedName(w));                         // the toolbar didn't take them
        Assert.True(dlg.Open);
        w.Key(Key.Escape);
        Assert.Equal("Link", FocusedName(w));
        w.Key(Key.Right);
        Assert.Equal("Italic", FocusedName(w));                          // on its own items it still does
    });

    // ---------------------------------------------------------------- allocation

    /// <summary>
    /// Tab going round an open modal dialog, the pointer moving and pressing over the window it blocks, and a dialog
    /// kept mounted opened and closed allocate nothing once warm: frames included.
    /// </summary>
    [Theory]
    [InlineData("tab"), InlineData("blocked"), InlineData("open")]
    public void Tabbing_pointing_and_opening_a_modal_dialog_allocates_nothing(string scenario) => TestWindow.Run(() =>
    {
        var dlg = new Dialog();
        Node trigger = default, behind = default, popup = default;
        using var w = new TestWindow(() => Div().SizeFull().P(20).FlexCol().Gap(10).ItemsStart().Children(
            trigger = dlg.Trigger(Div().W(80).H(30).Label("Edit")),
            behind = Div().W(80).H(30).Label("Behind").OnClick(_ => { }),
            dlg.Portal(() => Div().Children(
                dlg.Backdrop(Div().Bg(Rgba.Hex(0x000000))),
                dlg.Viewport(Div().ItemsCenter().JustifyCenter().Child(popup = dlg.Popup(Div().W(300).P(10).FlexCol().Gap(4).Children(
                    dlg.Title(Text("Edit profile")),
                    Div().W(60).H(20).Label("Name").OnClick(_ => { }),
                    Div().W(60).H(20).Label("Email").OnClick(_ => { }),
                    dlg.Close(Div().W(60).H(20).Label("Save"))))))), keepMounted: true)));
        if (scenario != "open") w.Click(trigger);
        var c = ((Target)behind).Point;
        Action<int> step = scenario switch
        {
            "tab" => i => { w.Tab((i & 1) == 0); w.Advance(Ms(17)); },
            "blocked" => i => { w.Hover(new Point(c.X + (i & 3), c.Y)); w.Wheel(behind, (i & 1) == 0 ? 20 : -20); w.Advance(Ms(17)); },
            _ => i => { w.Click(trigger).Advance(Ms(17)); w.Key(Key.Escape).Advance(Ms(17)); },
        };
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int n = 0;
        while (n < 40 || System.Diagnostics.Stopwatch.GetElapsedTime(start) < TimeSpan.FromMilliseconds(400)) step(n++);
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = n; i < n + 40; i++) step(i);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - a0;
        Assert.True(bytes == 0, $"{scenario}: {bytes} bytes over 40 steps");
    });
}
