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
        hint.Open.Should().BeFalse();
        w.Advance(Ms(100));
        hint.Open.Should().BeTrue();
        hint.Reason.Should().Be(ChangeReason.TriggerHover);
        hint.ActiveTrigger.Should().Be(trigger);
        ((trigger.States & NodeStates.Open) != 0).Should().BeTrue();
        hint.Placement.Side.Should().Be(Side.Top);
        positioner.WindowPosition.Y.Should().Be(trigger.WindowPosition.Y - 20);
        w.Hover(far);
        hint.Open.Should().BeFalse();
        w.Advance(Ms(50));
        hint.Mounted.Should().BeFalse();
        w.Tab();
        hint.Open.Should().BeTrue();
        hint.Instant.Should().Be(PopupInstant.Focus);
        w.Key(Key.Escape);
        hint.Open.Should().BeFalse();
        hint.Instant.Should().Be(PopupInstant.Dismiss);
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
        panel.Open.Should().BeTrue();
        panel.Placement.Side.Should().Be(Side.Bottom);
        FocusedName(w).Should().Be("First");
        w.Tree.Get(Role.Dialog).Name.Should().Be("Options");
        panel.CloseParts.Should().Be(1);
        w.Key(Key.Escape);
        panel.Open.Should().BeFalse();
        panel.Instant.Should().Be(PopupInstant.Dismiss);
        FocusedName(w).Should().Be("Options");
        w.Click(a.Trigger).Press(a.Elsewhere);
        panel.Open.Should().BeTrue();
        w.Release();
        panel.Open.Should().BeFalse();
        w.Click(a.Trigger).Advance(Ms(20)).Click(w.Get(Role.Button, "Done"));
        panel.Open.Should().BeFalse();
        heard.Should().Equal([(true, ChangeReason.TriggerPress), (false, ChangeReason.EscapeKey), (true, ChangeReason.TriggerPress),
             (false, ChangeReason.OutsidePress), (true, ChangeReason.TriggerPress), (false, ChangeReason.ClosePress)]);
    });

    [Fact]
    public void A_pending_open_does_not_take_focus_after_dismissal_or_a_focus_move() => TestWindow.Run(() =>
    {
        var panel = new Popup(Signal(false)) { TakesFocus = true };
        using var w = PanelWindow(panel, out var a);
        panel.KeepMounted();
        a.Trigger.Focus();
        a.Elsewhere.Focusable();
        w.Draw();
        panel.Show(a.Trigger);
        panel.Hide();
        a.Elsewhere.Focus();
        w.Draw().Advance(Ms(500)).Draw();
        panel.Open.Should().BeFalse();
        a.Elsewhere.IsFocused.Should().BeTrue();
        a.Trigger.Focus();
        panel.Show(a.Trigger);
        a.Elsewhere.Focus();
        w.Draw().Advance(Ms(500)).Draw();
        panel.Open.Should().BeFalse();
        a.Elsewhere.IsFocused.Should().BeTrue();
    });

    [Fact]
    public void A_change_it_cancels_never_happens() => TestWindow.Run(() =>
    {
        var panel = new Popup(Signal(false)) { TakesFocus = true, OnChange = (open, ref d) => { if (!open) { d.Cancel(); } } };
        using var w = PanelWindow(panel, out var a);
        w.Click(a.Trigger).Key(Key.Escape).Click(a.Elsewhere);
        panel.Open.Should().BeTrue();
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
        dialog.Open.Should().BeTrue();
        FocusedName(w).Should().Be("Name");
        w.Tab().Tab();
        FocusedName(w).Should().Be("Name");
        w.Tree.QueryAll(Role.Dialog).Should().ContainSingle();
        w.Tree.Query(Role.Button, "Behind").Should().BeNull();
        w.Click(first);
        dialog.Open.Should().BeTrue();
        w.Click(behind);
        behindClicks.Should().Be(0);
        dialog.Open.Should().BeFalse();
        dialog.Instant.Should().Be(PopupInstant.None);
        FocusedName(w).Should().Be("Edit");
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
        plain.Should().Be(0);
        w.Window.Dispatch(new KeyUpEvent(Key.Space));
        plain.Should().Be(1);
        b.Focus();
        w.Draw();
        w.Window.Dispatch(new KeyDownEvent(Key.Space));
        early.Should().Be(1);
        w.Window.Dispatch(new KeyDownEvent(Key.Space, IsRepeat: true));
        w.Window.Dispatch(new KeyUpEvent(Key.Space));
        early.Should().Be(1);
        w.Key(Key.Enter);
        early.Should().Be(2);
        b.PressOnKeyDown(false);
        w.Window.Dispatch(new KeyDownEvent(Key.Space));
        early.Should().Be(2);
        w.Window.Dispatch(new KeyUpEvent(Key.Space));
        early.Should().Be(3);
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
        group!.Direction.Should().Be(TextDirection.RightToLeft);
        first.Focus();
        w.Draw().Key(Key.Left);
        FocusedName(w).Should().Be("Two");
        w.Key(Key.Right);
        FocusedName(w).Should().Be("One");
        w.Tab();
        FocusedName(w).Should().NotBe("Two");
    });

    [Fact]
    public void A_popups_own_name_wins_whenever_it_is_given() => TestWindow.Run(() =>
    {
        foreach (int way in new[] { 0, 1, 2, 3 })
        {
            var popup = new Popup(Signal(false));
            Node trigger = default, box = default, caption = default;
            using var w = new TestWindow(() => Div().P(40).FlexCol().ItemsStart().Children(
                caption = Text("From a caption"),
                trigger = popup.AddTrigger(Div().W(80).H(30).Child(Text("Colors"))).Node,
                popup.Portal(() =>
                {
                    var node = Div().W(100).H(50);
                    node = way == 1 ? node.Label("Given before") : node;
                    box = popup.Popover(node, Role.Dialog);
                    return way switch { 2 => box.Label("Given after"), 3 => box.LabelledBy(caption), _ => box };
                })));
            popup.Show(trigger);
            w.Draw();
            w.Tree.All.Single(n => n.Node == box).Name.Should().Be(way switch { 0 => "Colors", 1 => "Given before", 2 => "Given after", _ => "From a caption" });
        }
    });
}
