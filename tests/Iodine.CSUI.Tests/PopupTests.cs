using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The framework's behaviour layer used on its own, as an app or a library would with no headless package: popups made
/// from <see cref="Popup"/> and its options (a hint on hover, a panel pressed open that takes focus and gives it back, a
/// modal popup over the window), a group the arrow keys move through, and Space pressing as it goes down.
/// </summary>
public class PopupTests
{
    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    static string FocusedName(TestWindow w) => w.Tree.Focus?.Name ?? "";

    [Fact]
    public void A_hint_shows_after_its_rest_above_its_trigger_and_goes_as_the_pointer_leaves() => TestWindow.Run(() =>
    {
        var hint = new Popup(Signal(false)) { DefaultSide = Side.Top, HoverDelay = Ms(300), OpensOnFocus = true, Instants = PopupInstants.Hint };
        Node trigger = default, far = default, positioner = default;
        Node Trigger(Node n)
        {
            hint.AddTrigger(n).OpensOnHover = true;
            return n;
        }
        using var w = new TestWindow(() => Div().SizeFull().P(100).FlexRow().Gap(40).ItemsStart().Children(
            trigger = Trigger(Div().W(80).H(30).Label("Help").Focusable()),
            hint.Portal(() => positioner = hint.Positioner(Div()).Child(hint.Surface(Div().W(100).H(20), Role.Unknown))),
            far = Div().W(40).H(40).Label("Far")));
        w.Hover(trigger).Advance(Ms(250));
        Assert.False(hint.Open);
        w.Advance(Ms(100));
        Assert.True(hint.Open);
        Assert.Equal(ChangeReason.TriggerHover, hint.Reason);
        Assert.Equal(trigger, hint.ActiveTrigger);
        Assert.True((trigger.States & NodeStates.Open) != 0);
        Assert.Equal(Side.Top, hint.Placement.Side);
        Assert.Equal(trigger.WindowPosition.Y - 20, positioner.WindowPosition.Y);   // just above it
        w.Hover(far);
        Assert.False(hint.Open);
        w.Advance(Ms(50));
        Assert.False(hint.Mounted);
        // Keyboard focus on the trigger opens it at once, skipping its transition; Escape closes it the same way.
        w.Tab();
        Assert.True(hint.Open);
        Assert.Equal(PopupInstant.Focus, hint.Instant);
        w.Key(Key.Escape);
        Assert.False(hint.Open);
        Assert.Equal(PopupInstant.Dismiss, hint.Instant);
    });

    sealed class PanelApp
    {
        public Node Trigger, First, Elsewhere;
    }

    static TestWindow PanelWindow(Popup panel, out PanelApp app)
    {
        var a = app = new PanelApp();
        Node Trigger(Node n)
        {
            var t = panel.AddTrigger(n);
            return n.OnClick(e => panel.Press(t, in e));
        }
        return new TestWindow(() => Div().SizeFull().P(100).FlexRow().Gap(10).ItemsStart().Children(
            a.Trigger = Trigger(Div().W(80).H(30).Label("Options")),
            panel.Portal(() => panel.Positioner(Div(), new PositionerOptions { SideOffset = 4 }).Child(
                panel.Surface(Div().W(160).P(8).FlexCol().Children(
                    panel.Title(Text("Options")),
                    a.First = Div().H(20).Label("First").OnClick(_ => { }),
                    Div().H(20).Label("Second").OnClick(_ => { }),
                    panel.Close(Div().H(20).Label("Done"))), Role.Dialog))),
            Div().W(300),
            a.Elsewhere = Div().W(40).H(40).Label("Elsewhere")));
    }

    [Fact]
    public void A_panel_pressed_open_takes_focus_and_gives_it_back_as_it_closes() => TestWindow.Run(() =>
    {
        var heard = new List<(bool, ChangeReason)>();
        var panel = new Popup(Signal(false))
        {
            TakesFocus = true,
            ClosesOnClickOutside = true,
            OnChange = (open, ref d) => heard.Add((open, d.Reason)),
        };
        using var w = PanelWindow(panel, out var a);
        w.Click(a.Trigger);
        Assert.True(panel.Open);
        Assert.Equal(Side.Bottom, panel.Placement.Side);
        Assert.Equal("First", FocusedName(w));                     // its first Tab stop
        Assert.Equal("Options", w.Tree.Get(Role.Dialog).Name);       // named by its title
        Assert.Equal(1, panel.CloseParts);
        w.Key(Key.Escape);
        Assert.False(panel.Open);
        Assert.Equal(PopupInstant.Dismiss, panel.Instant);
        Assert.Equal("Options", FocusedName(w));                    // back on its trigger
        // A click outside closes it, as the button comes up; so does its close part.
        w.Click(a.Trigger).Press(a.Elsewhere);
        Assert.True(panel.Open);
        w.Release();
        Assert.False(panel.Open);
        w.Click(a.Trigger).Advance(Ms(20)).Click(w.Get(Role.Button, "Done"));
        Assert.False(panel.Open);
        Assert.Equal(
            [(true, ChangeReason.TriggerPress), (false, ChangeReason.EscapeKey), (true, ChangeReason.TriggerPress),
             (false, ChangeReason.OutsidePress), (true, ChangeReason.TriggerPress), (false, ChangeReason.ClosePress)],
            heard);
    });

    [Fact]
    public void A_change_it_cancels_never_happens() => TestWindow.Run(() =>
    {
        var panel = new Popup(Signal(false)) { TakesFocus = true, OnChange = (open, ref d) => { if (!open) d.Cancel(); } };
        using var w = PanelWindow(panel, out var a);
        w.Click(a.Trigger).Key(Key.Escape).Click(a.Elsewhere);
        Assert.True(panel.Open);
    });

    [Fact]
    public void A_modal_popup_over_the_window_holds_focus_and_closes_only_on_its_backdrop() => TestWindow.Run(() =>
    {
        var dialog = new Popup(Signal(false))
        {
            Anchored = false,
            TakesFocus = true,
            Modality = PopupModal.Modal,
            Instants = PopupInstants.Never,
        };
        Node trigger = default, behind = default, first = default, backdrop = default;
        int behindClicks = 0;
        Node Trigger(Node n)
        {
            var t = dialog.AddTrigger(n);
            return n.OnClick(e => dialog.Press(t, in e));
        }
        using var w = new TestWindow(() => Div().SizeFull().P(20).FlexCol().Gap(10).ItemsStart().Children(
            trigger = Trigger(Div().W(80).H(30).Label("Edit")),
            behind = Div().W(80).H(30).Label("Behind").OnClick(_ => behindClicks++),
            dialog.Portal(() => Div().Children(
                backdrop = dialog.Backdrop(Div()),
                dialog.Viewport(Div().ItemsCenter().JustifyCenter().Child(
                    dialog.Surface(Div().W(200).P(10).FlexCol().Children(
                        first = Div().H(20).Label("Name").OnClick(_ => { }),
                        Div().H(20).Label("Save").OnClick(_ => { })), Role.Dialog)))))));
        w.Click(trigger);
        Assert.True(dialog.Open);
        Assert.Equal("Name", FocusedName(w));
        w.Tab().Tab();
        Assert.Equal("Name", FocusedName(w));                      // Tab goes round inside it
        Assert.Single(w.Tree.QueryAll(Role.Dialog));
        Assert.Null(w.Tree.Query(Role.Button, "Behind"));          // the rest of the window is hidden from assistive technology
        w.Click(first);
        Assert.True(dialog.Open);                                   // a press inside it
        w.Click(behind);                                            // lands on its backdrop, not the button behind
        Assert.Equal(0, behindClicks);
        Assert.False(dialog.Open);
        Assert.Equal(PopupInstant.None, dialog.Instant);            // its transitions always play
        Assert.Equal("Edit", FocusedName(w));
    });

    [Fact]
    public void Space_presses_a_node_as_it_goes_down_when_it_says_so() => TestWindow.Run(() =>
    {
        int plain = 0, early = 0;
        Node a = default, b = default;
        using var w = new TestWindow(() => Div().Children(
            a = Div().W(40).H(20).Label("Plain").OnClick(_ => plain++),
            b = Div().W(40).H(20).Label("Early").OnClick(_ => early++).PressOnKeyDown()));
        a.Focus();
        w.Draw();
        w.Window.Dispatch(new KeyDownEvent(Key.Space));
        Assert.Equal(0, plain);
        w.Window.Dispatch(new KeyUpEvent(Key.Space));
        Assert.Equal(1, plain);                                     // a button presses as Space comes up
        b.Focus();
        w.Draw();
        w.Window.Dispatch(new KeyDownEvent(Key.Space));
        Assert.Equal(1, early);                                     // this one as it goes down
        w.Window.Dispatch(new KeyDownEvent(Key.Space, IsRepeat: true));
        w.Window.Dispatch(new KeyUpEvent(Key.Space));
        Assert.Equal(1, early);                                     // once, and its release does nothing
        w.Key(Key.Enter);
        Assert.Equal(2, early);
        b.PressOnKeyDown(false);
        w.Window.Dispatch(new KeyDownEvent(Key.Space));
        Assert.Equal(2, early);
        w.Window.Dispatch(new KeyUpEvent(Key.Space));
        Assert.Equal(3, early);
    });

    [Fact]
    public void A_group_made_in_a_right_to_left_layout_swaps_its_arrows() => TestWindow.Run(() =>
    {
        Composite? group = null;
        Node first = default, second = default;
        using var w = new TestWindow(() => Provide(ReadingDirection, TextDirection.RightToLeft, () =>
        {
            group = new Composite { Orientation = Orientation.Horizontal };
            return group.Root(Div().FlexRow().Children(
                first = group.Item(Div().W(30).H(20).Label("One").OnClick(_ => { })),
                second = group.Item(Div().W(30).H(20).Label("Two").OnClick(_ => { }))));
        }));
        Assert.Equal(TextDirection.RightToLeft, group!.Direction);
        first.Focus();
        w.Draw().Key(Key.Left);
        Assert.Equal("Two", FocusedName(w));                       // Left moves forward when the layout reads right to left
        w.Key(Key.Right);
        Assert.Equal("One", FocusedName(w));
        w.Tab();
        Assert.NotEqual("Two", FocusedName(w));                    // one Tab stop: Tab leaves the group
    });
}
