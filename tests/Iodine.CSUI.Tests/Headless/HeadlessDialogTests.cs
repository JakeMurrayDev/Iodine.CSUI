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

    static readonly Point Away = new(1000, 700);

    static void Shade(StyleScope s) => s.Bg(Rgba.Hex(0xEEEEEE));

    [Fact]
    public void A_modal_dialog_takes_focus_keeps_Tab_and_shows_assistive_technology_only_itself() => TestWindow.Run(() =>
    {
        var dlg = new Dialog();
        using var w = DialogWindow(dlg, out var a);
        w.Query(Role.Button, "Behind").Should().NotBeNull();
        w.Get(Role.Button, "Edit").Popup.Should().Be(AccessPopup.Dialog);
        w.Click(a.Trigger);
        dlg.Open.Should().BeTrue();
        FocusedName(w).Should().Be("Name");
        var dialog = w.Get(Role.Dialog, "Edit profile");
        dialog.Has(AccessStates.Modal).Should().BeTrue();
        dialog.Description.Should().Be("Changes are saved when you press Save.");
        w.Query(Role.Button, "Behind").Should().BeNull();
        w.Query(Role.Button, "Edit").Should().BeNull();
        w.Window.AccessMissed().Should().BeEmpty();

        w.Tab();
        FocusedName(w).Should().Be("Save");
        w.Tab();
        FocusedName(w).Should().Be("Name");
        w.Tab(backward: true);
        FocusedName(w).Should().Be("Save");

        w.Key(Key.Escape);
        dlg.Open.Should().BeFalse();
        dlg.Reason.Should().Be(ChangeReason.EscapeKey);
        FocusedName(w).Should().Be("Edit");
        w.Query(Role.Button, "Behind").Should().NotBeNull();
        w.Query(Role.Dialog, "Edit profile").Should().BeNull("it isn't heard as it goes");
        w.Window.AccessMissed().Should().BeEmpty();
    });

    public static TheoryData<string, string> Answers()
    {
        var data = new TheoryData<string, string>();
        foreach (string popup in new[] { "dialog", "alert", "popover", "menu" })
        {
            foreach (string how in new[] { "Return", "Escape", "Space", "a click", "a screen reader" })
            {
                data.Add(popup, how);
            }
        }

        return data;
    }

    /// <summary>While a popup fades, its buttons are still drawn. Whatever a person does then, it was answered already.</summary>
    [Theory]
    [MemberData(nameof(Answers))]
    public void A_popup_that_closes_is_answered_once(string popup, string how) => TestWindow.Run(() =>
    {
        int pays = 0, cancels = 0;
        var open = Signal(false);
        Node Buttons(Func<Node, Node> close) => Div().FlexCol().Children(
            close(Div().W(60).H(20).Label("Pay").DefaultButton().OnClick(_ => pays++)),
            close(Div().W(60).H(20).Label("Cancel").CancelButton().OnClick(_ => cancels++)));
        static Node Fades(Node surface, Func<TransitionStatus> status) =>
            surface.Opacity(() => status() is TransitionStatus.None ? 1 : 0).Transition(StyleProps.Opacity, 300);
        Node Build()
        {
            switch (popup)
            {
                case "dialog":
                    var dialog = new Dialog(open);
                    return dialog.Portal(() => Fades(dialog.Popup(Buttons(n => dialog.Close(n))), () => dialog.Status));
                case "alert":
                    var alert = new AlertDialog(open);
                    return alert.Portal(() => Fades(alert.Popup(Buttons(n => alert.Close(n))), () => alert.Status));
                case "popover":
                    var popover = new Popover(open);
                    return Div().Children(popover.Trigger(Div().Size(20)),
                        popover.Portal(() => popover.Positioner(Div()).Child(Fades(popover.Popup(Buttons(n => popover.Close(n))), () => popover.Status))));
                default:
                    string[] titles = ["Pay", "Cancel"];
                    var menu = new Menu<string>(new ListCollection<string, string>(() => titles, static t => t, static t => t), open)
                    {
                        OnAction = (key, _) => { if (key == "Pay") { pays++; } else { cancels++; } },
                    };
                    return Div().Children(menu.Trigger(Div().Size(20)), menu.Popover(() => Fades(Div().FlexCol().Children(
                        menu.Item(Div().W(60).H(20).Label("Pay"), "Pay"), menu.Item(Div().W(60).H(20).Label("Cancel"), "Cancel")), () => menu.Status)));
            }
        }

        using var w = new TestWindow(() => Div().SizeFull().Child(Build()));
        open.Value = true;
        w.Advance(Ms(1000));
        var pay = w.Get(popup == "menu" ? Role.MenuItem : Role.Button, "Pay");
        pay.Node.Focus();
        for (int i = 0; i < 3; i++)
        {
            switch (how)
            {
                case "Return": w.Key(Key.Enter); break;
                case "Escape": w.Key(Key.Escape); break;
                case "Space": w.Key(Key.Space); break;
                case "a click": w.Click(pay); break;
                default: w.Window.DoAccessAction(pay.Node, AccessAction.Click); break;
            }

            if (i == 0)
            {
                open.Value.Should().BeFalse();
                (pays + cancels).Should().Be(how == "Escape" ? 0 : 1);
            }
            else if (i == 1)
            {
                w.Advance(Ms(100));
                (pay.Node.IsAlive || popup is "popover" or "menu").Should().BeTrue("it still fades, but for one that a key closes at once");
            }

            open.Value = false;
        }

        w.Advance(Ms(1000));
        (pays + cancels).Should().Be(how == "Escape" ? 0 : 1);
    });

    [Fact]
    public void The_pointer_reaches_nothing_behind_a_modal_dialog_and_a_click_there_closes_it() => TestWindow.Run(() =>
    {
        var dlg = new Dialog();
        using var w = DialogWindow(dlg, out var a, viewport: false);
        w.Click(a.Trigger);
        w.Hover(a.Behind);
        (a.Behind.States & NodeStates.Hover).Should().Be(NodeStates.None);
        w.Wheel(Away, 200);
        a.Page.ScrollOffset.Y.Should().Be(0);
        w.Wheel(a.Popup, 200);
        a.Page.ScrollOffset.Y.Should().Be(0);
        w.Press(a.Behind);
        dlg.Open.Should().BeTrue();
        w.Release();
        dlg.Open.Should().BeFalse();
        dlg.Reason.Should().Be(ChangeReason.OutsidePress);
        a.BehindClicks.Should().Be(0);
        FocusedName(w).Should().Be("Edit");

        w.Advance(Ms(100)).Click(a.Trigger);
        w.Press(a.First).Hover(Away).Release();
        dlg.Open.Should().BeTrue();
        w.Click(a.Popup);
        dlg.Open.Should().BeTrue();
        w.Key(Key.Escape).Advance(Ms(100));
        w.Hover(a.Behind);
        (a.Behind.States & NodeStates.Hover).Should().NotBe(NodeStates.None);
        w.Click(a.Behind);
        a.BehindClicks.Should().Be(1);
    });

    [Fact]
    public void A_modal_dialog_closes_on_its_viewport_or_backdrop() => TestWindow.Run(() =>
    {
        var dlg = new Dialog();
        using (var w = DialogWindow(dlg, out var a))
        {
            w.Click(a.Trigger);
            w.Click(Away);
            dlg.Open.Should().BeFalse();
            dlg.Reason.Should().Be(ChangeReason.OutsidePress);
        }
        var second = new Dialog();
        using (var w = DialogWindow(second, out var a, viewport: false, backdrop: true))
        {
            w.Click(a.Trigger);
            ((a.Backdrop.States & NodeStates.Open) != 0).Should().BeTrue();
            w.Click(Away);
            second.Open.Should().BeFalse();
        }
    });

    [Fact]
    public void A_press_outside_leaves_it_open_when_pointer_dismissal_is_off() => TestWindow.Run(() =>
    {
        var dlg = new Dialog { DisablePointerDismissal = true };
        using var w = DialogWindow(dlg, out var a);
        w.Click(a.Trigger).Click(Away);
        dlg.Open.Should().BeTrue();
        w.Click(a.Last);
        dlg.Open.Should().BeFalse();
        dlg.Reason.Should().Be(ChangeReason.ClosePress);
    });

    [Fact]
    public void A_dialog_opened_from_code_gives_focus_back_to_what_held_it() => TestWindow.Run(() =>
    {
        var dlg = new Dialog();
        using var w = DialogWindow(dlg, out var a);
        w.Click(a.Behind);
        FocusedName(w).Should().Be("Behind");
        dlg.Show();
        w.Draw();
        FocusedName(w).Should().Be("Name");
        dlg.Hide();
        w.Draw();
        FocusedName(w).Should().Be("Behind");
        dlg.Reason.Should().Be(ChangeReason.ImperativeAction);
    });

    [Fact]
    public void A_dialog_built_open_takes_focus_once_it_is_laid_out() => TestWindow.Run(() =>
    {
        var dlg = new Dialog(open: true);
        using var w = DialogWindow(dlg, out var a);
        FocusedName(w).Should().Be("Name");
        w.Query(Role.Button, "Behind").Should().BeNull();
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
        opened.Should().Be(PointerKind.Mouse);
        FocusedName(w).Should().Be("Save");
        w.Key(Key.Escape);
        closed.Should().Be(PointerKind.Keyboard);
        FocusedName(w).Should().Be("Behind");
    });

    [Fact]
    public void A_trap_focus_dialog_keeps_Tab_but_lets_the_pointer_through_and_closes_as_a_press_goes_down() => TestWindow.Run(() =>
    {
        var dlg = new Dialog { Modal = PopupModal.TrapFocus };
        using var w = DialogWindow(dlg, out var a, viewport: false);
        w.Click(a.Trigger);
        w.Query(Role.Button, "Behind").Should().BeNull();
        w.Tab().Tab();
        FocusedName(w).Should().Be("Name");
        w.Hover(a.Behind);
        (a.Behind.States & NodeStates.Hover).Should().NotBe(NodeStates.None);
        w.Press(a.Behind);
        dlg.Open.Should().BeFalse();
        w.Release();
        a.BehindClicks.Should().Be(1);
    });

    [Fact]
    public void A_dialog_that_is_not_modal_closes_as_focus_leaves_or_on_a_click_outside() => TestWindow.Run(() =>
    {
        var dlg = new Dialog { Modal = PopupModal.None };
        using var w = DialogWindow(dlg, out var a, viewport: false);
        w.Click(a.Trigger);
        w.Query(Role.Button, "Behind").Should().NotBeNull();
        w.Get(Role.Dialog, "Edit profile").Has(AccessStates.Modal).Should().BeFalse();
        w.Tab(backward: true);
        FocusedName(w).Should().Be("Behind");
        dlg.Open.Should().BeFalse();
        dlg.Reason.Should().Be(ChangeReason.FocusOut);

        w.Advance(Ms(100)).Click(a.Trigger);
        w.Press(Away);
        dlg.Open.Should().BeTrue();
        w.Release();
        dlg.Open.Should().BeFalse();
        dlg.Reason.Should().Be(ChangeReason.OutsidePress);
        w.Advance(Ms(100)).Click(a.Trigger).Click(a.Trigger);
        dlg.Open.Should().BeFalse();
        dlg.Reason.Should().Be(ChangeReason.TriggerPress);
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
        node.Has(AccessStates.Modal).Should().BeTrue();
        if (AccessKit.Available)
        {
            w.Window.AccessKitUpdate(full: true).Should().Contain("role: AlertDialog");
        }
        FocusedName(w).Should().Be("Cancel");
        w.Click(Away);
        alert.Open.Should().BeTrue();
        w.Click(discard);
        alert.Open.Should().BeFalse();
        discarded.Should().Be(1);
        w.Advance(Ms(100)).Click(trigger).Key(Key.Escape);
        alert.Open.Should().BeFalse();
        FocusedName(w).Should().Be("Discard");
    });

    [Fact]
    public void A_dialog_opened_from_a_dialog_is_on_top_and_closes_first() => TestWindow.Run(() =>
    {
        var dlg = new Dialog();
        var inner = new Dialog();
        using var w = DialogWindow(dlg, out var a, viewport: false, backdrop: true, inner: inner);
        w.Click(a.Trigger).Click(a.InnerTrigger);
        inner.Open.Should().BeTrue();
        inner.Nested.Should().BeTrue();
        dlg.Nested.Should().BeFalse();
        dlg.NestedOpen.Should().Be(1);
        (a.Popup.States & NodeStates.NestedOpen).Should().NotBe(NodeStates.None);
        (a.InnerPopup.States & NodeStates.Nested).Should().NotBe(NodeStates.None);
        a.InnerBackdrop.Style.Hidden.Should().BeTrue();
        FocusedName(w).Should().Be("Deep");
        w.Query(Role.Button, "Save").Should().BeNull();
        w.Tab().Tab();
        FocusedName(w).Should().Be("Deep");

        w.Key(Key.Escape);
        inner.Open.Should().BeFalse();
        dlg.Open.Should().BeTrue();
        dlg.NestedOpen.Should().Be(0);
        FocusedName(w).Should().Be("More");

        w.Click(a.InnerTrigger).Click(Away);
        inner.Open.Should().BeFalse();
        dlg.Open.Should().BeTrue();
        w.Click(Away);
        dlg.Open.Should().BeFalse();
    });

    [Fact]
    public void A_nested_dialog_closes_with_its_parent() => TestWindow.Run(() =>
    {
        var dlg = new Dialog();
        var reasons = new List<ChangeReason>();
        var inner = new Dialog { OnChange = (bool open, ref ChangeDetails d) => { if (!open) { reasons.Add(d.Reason); } } };
        using var w = DialogWindow(dlg, out var a, viewport: false, inner: inner);
        w.Click(a.Trigger).Click(a.InnerTrigger);
        inner.Open.Should().BeTrue();
        dlg.Hide();
        w.Draw();
        dlg.Open.Should().BeFalse();
        inner.Open.Should().BeFalse();
        reasons.Should().ContainSingle();
        w.Advance(Ms(50));
        w.Click(a.Trigger);
        dlg.Open.Should().BeTrue();
        inner.Open.Should().BeFalse();
        dlg.NestedOpen.Should().Be(0);
    });

    [Fact]
    public void A_nested_dialog_shows_its_backdrop_when_asked() => TestWindow.Run(() =>
    {
        var dlg = new Dialog();
        var inner = new Dialog();
        using var w = DialogWindow(dlg, out var a, viewport: false, inner: inner, innerBackdrop: true);
        w.Click(a.Trigger).Click(a.InnerTrigger);
        a.InnerBackdrop.Style.Hidden.Should().BeFalse();
    });

    [Fact]
    public void A_press_a_modal_menu_inside_a_dialog_blocks_closes_the_menu_not_the_dialog() => TestWindow.Run(() =>
    {
        var dlg = new Dialog();
        var menu = new Popover { Modal = PopupModal.Modal };
        using var w = DialogWindow(dlg, out var a, viewport: false, menu: menu);
        w.Click(a.Trigger).Click(a.MenuTrigger);
        menu.Open.Should().BeTrue();
        w.Click(a.First);
        menu.Open.Should().BeFalse();
        dlg.Open.Should().BeTrue();
        w.Click(a.MenuTrigger).Click(Away);
        menu.Open.Should().BeFalse();
        dlg.Open.Should().BeTrue();
        w.Click(Away);
        dlg.Open.Should().BeFalse();
    });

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
        FocusedName(w).Should().Be("Copy");
        w.Tab().Tab();
        FocusedName(w).Should().Be("Copy");
        w.Hover(before);
        (before.States & NodeStates.Hover).Should().Be(NodeStates.None);
        w.Hover(trigger);
        (trigger.States & NodeStates.Hover).Should().NotBe(NodeStates.None);
        w.Click(trigger);
        pop.Open.Should().BeFalse();
        pop.Reason.Should().Be(ChangeReason.TriggerPress);
        w.Advance(Ms(100)).Click(trigger).Click(before);
        pop.Open.Should().BeFalse();
        pop.Reason.Should().Be(ChangeReason.OutsidePress);
        clicks.Should().Be(0);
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
        pop.Open.Should().BeTrue();
        pop.Reason.Should().Be(ChangeReason.TriggerHover);
        w.Hover(before);
        (before.States & NodeStates.Hover).Should().NotBe(NodeStates.None);
        w.Advance(Ms(100)).Click(trigger);
        pop.Open.Should().BeTrue();
        FocusedName(w).Should().Be("Copy");
        w.Tab();
        pop.Open.Should().BeFalse();
    });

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
        FocusedName(w).Should().Be("Address");
        w.Key(Key.Right).Key(Key.End);
        FocusedName(w).Should().Be("Address");
        dlg.Open.Should().BeTrue();
        w.Key(Key.Escape);
        FocusedName(w).Should().Be("Link");
        w.Key(Key.Right);
        FocusedName(w).Should().Be("Italic");
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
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
            if (scenario != "open")
            {
                w.Click(trigger);
            }

            var c = ((Target)behind).Point;
            Action<int> step = scenario switch
            {
                "tab" => i => { w.Tab((i & 1) == 0); w.Advance(Ms(17)); }
                ,
                "blocked" => i => { w.Hover(new Point(c.X + (i & 3), c.Y)); w.Wheel(behind, (i & 1) == 0 ? 20 : -20); w.Advance(Ms(17)); }
                ,
                _ => i => { w.Click(trigger).Advance(Ms(17)); w.Key(Key.Escape).Advance(Ms(17)); }
                ,
            };
            long bytes = Allocation.Steady(step, 40, 40);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 40 steps");
        });
    }
}
