using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The popups placed against a trigger: where the placing puts them, and tooltips, popovers and preview cards driven as
/// a person would, by the pointer, the keyboard and focus.
/// </summary>
public class HeadlessPopupTests
{
    static readonly TimeSpan Ms100 = TimeSpan.FromMilliseconds(100);
    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    static string FocusedName(TestWindow w) => w.Tree.Focus?.Name ?? "";

    static AnchorPlacement Place(Bounds anchor, Size popup, Side side = Side.Bottom, Alignment align = Alignment.Center,
        float sideOffset = 0, bool rtl = false, Size? window = null, Size? arrow = null, Bounds? clip = null)
    {
        var w = window ?? new Size(800, 600);
        var q = new AnchorRequest(anchor, popup, new Bounds(0, 0, w.Width, w.Height))
        {
            Side = side,
            Align = align,
            SideOffset = sideOffset,
            Rtl = rtl,
            Arrow = arrow,
            AnchorClip = clip ?? Bounds.Infinite,
        };
        return Anchoring.Place(in q);
    }

    [Theory]
    [InlineData("popover", "Inside")]
    [InlineData("menu", "Open")]
    [InlineData("filtered menu", "Find")]
    [InlineData("dialog", "Inside")]
    [InlineData("alert", "Inside")]
    [InlineData("drawer", "Drawer")]
    public void A_popup_opened_by_its_signal_takes_focus_and_gives_it_back_as_one_opened_by_a_press_does(string kind, string first) => TestWindow.Run(() =>
    {
        var open = Signal(false);
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(field = Div().W(40).H(20).Focusable().Label("Field")).Child(Parts()));
        field.Focus();
        for (int time = 0; time < 2; time++)
        {
            open.Value = true;
            w.Advance(Ms(500));
            FocusedName(w).Should().Be(first, $"{kind} opened, time {time}");
            open.Value = false;
            w.Advance(Ms(500));
            FocusedName(w).Should().Be("Field", $"{kind} closed, time {time}");
        }

        Node Parts()
        {
            Node Inside() => Div().W(40).H(20).Focusable().Label("Inside");
            switch (kind)
            {
                case "popover":
                    var pop = new Popover(open);
                    return Div().Children(pop.Trigger(Text("Open")), pop.Portal(() => pop.Positioner(Div().Child(pop.Popup(Div().Child(Inside()))))));
                case "menu" or "filtered menu":
                    var items = new ListCollection<string, string>(static () => ["First", "Second"], static i => i, static i => i);
                    var menu = new Menu<string>(items, open) { Filter = kind == "menu" ? null : new MenuFilter() };
                    return Div().Children(menu.Trigger(Text("Open")), menu.Popover(() => Div().Children(
                        kind == "menu" ? Div() : menu.Input(TextField().Label("Find")),
                        menu.List(Div().Children(menu.Item(Text("First"), "First"), menu.Item(Text("Second"), "Second"))))));
                case "dialog":
                    var dialog = new Dialog(open);
                    return dialog.Portal(() => dialog.Popup(Div().Child(Inside())));
                case "alert":
                    var alert = new AlertDialog(open);
                    return alert.Portal(() => alert.Popup(Div().Child(Inside())));
                default:
                    var drawer = new Drawer(open);
                    return drawer.Portal(() => drawer.Popup(Div().Label("Drawer").Child(Inside())));
            }
        }
    });

    [Fact]
    public void A_popup_below_its_anchor_is_centred_on_it() =>
        Place(new Bounds(0, 0, 72, 36), new Size(52, 24)).Position.Should().Be(new Point(10, 36));

    [Fact]
    public void Each_side_and_alignment_puts_the_popup_against_that_edge()
    {
        var anchor = new Bounds(300, 200, 100, 40);
        var popup = new Size(60, 30);
        Place(anchor, popup, Side.Top).Position.Should().Be(new Point(320, 170));
        Place(anchor, popup, Side.Left).Position.Should().Be(new Point(240, 205));
        Place(anchor, popup, Side.Right).Position.Should().Be(new Point(400, 205));
        Place(anchor, popup, align: Alignment.Start).Position.Should().Be(new Point(300, 240));
        Place(anchor, popup, align: Alignment.End).Position.Should().Be(new Point(340, 240));
        Place(anchor, popup, sideOffset: 8).Position.Should().Be(new Point(320, 248));
    }

    [Fact]
    public void Right_to_left_swaps_start_and_end_and_the_inline_sides()
    {
        var anchor = new Bounds(300, 200, 100, 40);
        var popup = new Size(60, 30);
        Place(anchor, popup, align: Alignment.Start, rtl: true).Position.Should().Be(new Point(340, 240));
        var inlineStart = Place(anchor, popup, Side.InlineStart, rtl: true);
        inlineStart.PhysicalSide.Should().Be(Side.Right);
        inlineStart.Side.Should().Be(Side.InlineStart);
        Place(anchor, popup, Side.InlineStart).PhysicalSide.Should().Be(Side.Left);
    }

    [Fact]
    public void With_no_room_below_it_flips_above_and_with_none_beside_it_shifts_in()
    {
        var flipped = Place(new Bounds(300, 560, 100, 30), new Size(60, 60));
        flipped.Side.Should().Be(Side.Top);
        flipped.Position.Y.Should().Be(500);
        var shifted = Place(new Bounds(0, 100, 20, 20), new Size(100, 30));
        shifted.Position.X.Should().Be(5);
        shifted.Side.Should().Be(Side.Bottom);
    }

    /// <summary>A pane from (200, 100) to (500, 300) with a trigger at its bottom right corner, and a popover kept inside it.</summary>
    static TestWindow PaneWindow(Popover pop, Signal<float> width, out Func<Bounds> placed, bool bounded = true)
    {
        Node pane = default, box = default;
        var w = new TestWindow(() =>
        {
            pane = Div().Absolute().Left(200).Top(100).W(() => width.Value).H(200);
            return Div().SizeFull().Children(
                pane,
                Div().Absolute().Left(400).Top(260).Child(pop.Trigger(Div().W(80).H(30).Label("Share").Focusable())),
                pop.Portal(() => box = pop.Positioner(Div(), new() { CollisionBoundary = bounded ? pane : default })
                    .Child(pop.Popup(Div().W(120).H(60)))));
        });
        placed = () => box.WindowBounds().Box;
        return w;
    }

    [Fact]
    public void A_popup_keeps_within_the_node_it_is_told_to() => TestWindow.Run(() =>
    {
        var width = Signal(300f);
        var free = new Popover();
        using (var w = PaneWindow(free, width, out var at, bounded: false))
        {
            w.Click(w.Get(Role.Button, "Share")).Advance(Ms(50));
            at().Should().Be(new Bounds(380, 290, 120, 60), "the window has room below, reaching past the pane");
        }

        var pop = new Popover();
        using (var w = PaneWindow(pop, width, out var at))
        {
            w.Click(w.Get(Role.Button, "Share")).Advance(Ms(50));
            at().Should().Be(new Bounds(375, 200, 120, 60), "it flips above and shifts to keep 5 px inside the pane's right edge");
            pop.Placement.Side.Should().Be(Side.Top);
            pop.Placement.Available.Height.Should().Be(155, "its room runs from the pane's top edge to the trigger");

            width.Value = 290;
            w.Draw();
            at().X.Should().Be(365, "it follows the pane as it is laid out again");

            width.Value = 0;
            w.Draw();
            at().Should().Be(new Bounds(380, 290, 120, 60), "a pane with nothing to show leaves the whole window");
        }
    });

    [Fact]
    public void The_arrow_points_at_the_anchor_centre_and_says_when_it_cannot()
    {
        var centred = Place(new Bounds(300, 200, 100, 40), new Size(60, 30), arrow: new Size(10, 5));
        centred.ArrowOffset.Should().Be(25);
        centred.ArrowUncentered.Should().BeFalse();
        var corner = Place(new Bounds(0, 200, 4, 40), new Size(100, 30), arrow: new Size(10, 5));
        corner.ArrowUncentered.Should().BeTrue();
        corner.ArrowOffset.Should().Be(5);
    }

    [Fact]
    public void An_anchor_scrolled_out_of_its_clip_is_hidden()
    {
        var anchor = new Bounds(300, 200, 100, 40);
        Place(anchor, new Size(60, 30), clip: new Bounds(0, 0, 800, 600)).AnchorHidden.Should().BeFalse();
        Place(anchor, new Size(60, 30), clip: new Bounds(0, 300, 800, 300)).AnchorHidden.Should().BeTrue();
    }

    sealed class TipApp
    {
        public Node Trigger, Other, Popup, Positioner, Far, Field;
    }

    static TestWindow TooltipWindow(Tooltip tip, out TipApp app, Tooltip? second = null, PositionerOptions? options = null)
    {
        var a = app = new TipApp();
        return new TestWindow(() => Div().SizeFull().P(200).FlexRow().Gap(40).ItemsStart().Children(
            a.Field = Div().W(60).H(30).Focusable().Label("Before"),
            tip.Trigger(a.Trigger = Div().W(80).H(30).Label("Save").Focusable()),
            tip.Portal(() => a.Positioner = tip.Positioner(Div(), options).Child(
                a.Popup = tip.Popup(Div().W(120).H(40).Child(Text("Save the file"))))),
            second is null ? Div() : second.Trigger(a.Other = Div().W(80).H(30).Label("Open").Focusable()),
            second is null ? Div() : second.Portal(() => second.Positioner(Div()).Child(second.Popup(Div().W(100).H(30)))),
            Div().W(300), a.Far = Div().W(40).H(40).Label("Far")));
    }

    [Fact]
    public void A_tooltip_tracking_the_cursor_shows_where_the_pointer_rests_and_follows_it() => TestWindow.Run(() =>
    {
        var tip = new Tooltip { TrackCursorAxis = CursorAxis.X };
        using var w = TooltipWindow(tip, out var a);
        w.Hover(new Point(310, 210)).Hover(new Point(325, 212));
        w.Advance(Ms(700));
        tip.Open.Should().BeTrue();
        tip.AnchorBounds.Should().Be(new Bounds(325, 200, 0, 30));
        a.Positioner.WindowBounds().Box.X.Should().Be(265);
        ((a.Positioner.States & NodeStates.Instant) != 0).Should().BeTrue();

        w.Hover(new Point(370, 220));
        tip.AnchorBounds.Should().Be(new Bounds(370, 200, 0, 30));
        a.Positioner.WindowBounds().Box.X.Should().Be(310);

        tip.Hide();
        w.Advance(Ms(50)).Hover(a.Far).Advance(Ms(50));
        w.Click(a.Field).Tab();
        tip.Open.Should().BeTrue();
        tip.AnchorBounds.Should().Be(new Bounds(300, 200, 80, 30));
    });

    [Fact]
    public void A_tooltip_tracking_the_cursor_on_both_axes_sits_at_the_pointer_out_of_its_reach() => TestWindow.Run(() =>
    {
        var tip = new Tooltip { TrackCursorAxis = CursorAxis.Both };
        var down = new Tooltip { TrackCursorAxis = CursorAxis.Y };
        using var w = TooltipWindow(tip, out var a);
        w.Hover(new Point(330, 215)).Advance(Ms(700));
        tip.Open.Should().BeTrue();
        tip.AnchorBounds.Should().Be(new Bounds(330, 215, 0, 0));
        var box = a.Positioner.WindowBounds().Box;
        w.Hover(new Point(box.X + box.Width / 2, box.Y + box.Height / 2));
        tip.Open.Should().BeFalse();

        using var v = TooltipWindow(down, out var b);
        v.Hover(new Point(330, 205)).Hover(new Point(331, 222)).Advance(Ms(700));
        down.Open.Should().BeTrue();
        down.AnchorBounds.Should().Be(new Bounds(300, 222, 80, 0));
    });

    [Fact]
    public void A_tooltip_shows_once_the_pointer_rests_on_its_trigger_above_it() => TestWindow.Run(() =>
    {
        var tip = new Tooltip();
        using var w = TooltipWindow(tip, out var a);
        w.Hover(a.Trigger);
        w.Advance(Ms(500));
        tip.Open.Should().BeFalse();
        w.Advance(Ms(150));
        tip.Open.Should().BeTrue();
        tip.ActiveTrigger.Should().Be(a.Trigger);
        ((a.Trigger.States & NodeStates.Open) != 0).Should().BeTrue();
        a.Popup.IsAlive.Should().BeTrue();
        var trigger = a.Trigger.WindowPosition;
        var at = a.Positioner.WindowPosition;
        tip.Placement.Side.Should().Be(Side.Top);
        at.Y.Should().Be(trigger.Y - 40);
        at.X.Should().Be(trigger.X + 40 - 60);
    });

    [Fact]
    public void Moving_over_the_trigger_starts_the_rest_again_but_a_jitter_does_not() => TestWindow.Run(() =>
    {
        var tip = new Tooltip();
        using var w = TooltipWindow(tip, out var a);
        var c = ((Target)a.Trigger).Point;
        w.Hover(c).Advance(Ms(400));
        w.Hover(new Point(c.X + 5, c.Y)).Advance(Ms(400));
        tip.Open.Should().BeFalse();
        w.Hover(new Point(c.X + 5.5f, c.Y + 0.5f)).Advance(Ms(250));
        tip.Open.Should().BeTrue();
    });

    [Fact]
    public void A_tooltip_closes_once_its_trigger_is_hidden_and_opens_on_it_again_later() => TestWindow.Run(() =>
    {
        var heard = new List<(bool, ChangeReason)>();
        var tip = new Tooltip { OnChange = (open, ref d) => heard.Add((open, d.Reason)) };
        using var w = TooltipWindow(tip, out var a);
        for (int i = 0; i < 2; i++)
        {
            a.Trigger.Hidden(false);
            w.Draw().Hover(a.Far).Hover(a.Trigger).Advance(Ms(1200));
            tip.Open.Should().BeTrue();
            a.Trigger.Hidden(true);
            w.Draw().Draw();
            tip.Open.Should().BeFalse();
        }

        heard.Should().Equal((true, ChangeReason.TriggerHover), (false, ChangeReason.AnchorHidden), (true, ChangeReason.TriggerHover), (false, ChangeReason.AnchorHidden));
    });

    [Fact]
    public void Leaving_before_it_shows_cancels_it_without_a_close() => TestWindow.Run(() =>
    {
        var heard = new List<(bool, ChangeReason)>();
        var tip = new Tooltip { OnChange = (open, ref d) => heard.Add((open, d.Reason)) };
        using var w = TooltipWindow(tip, out var a);
        w.Hover(a.Trigger).Advance(Ms(300)).Hover(a.Far).Advance(Ms(800));
        tip.Open.Should().BeFalse();
        heard.Should().BeEmpty();
    });

    [Fact]
    public void Leaving_away_from_the_popup_closes_it_and_crossing_to_it_keeps_it_open() => TestWindow.Run(() =>
    {
        var heard = new List<(bool, ChangeReason)>();
        var tip = new Tooltip { OnChange = (open, ref d) => heard.Add((open, d.Reason)) };
        using var w = TooltipWindow(tip, out var a);
        w.Hover(a.Trigger).Advance(Ms(650));
        tip.Open.Should().BeTrue();
        var c = ((Target)a.Trigger).Point;
        var box = a.Trigger.Layout;
        w.Hover(new Point(c.X, c.Y + box.Height / 2 + 4));
        tip.Open.Should().BeFalse();
        heard.Should().Equal([(true, ChangeReason.TriggerHover), (false, ChangeReason.TriggerHover)]);

        w.Advance(Ms(300)).Hover(a.Trigger).Advance(Ms(650));
        tip.Open.Should().BeTrue();
        float top = a.Trigger.WindowPosition.Y;
        w.Hover(new Point(c.X, top - 1));
        tip.Open.Should().BeTrue();
        w.Hover(new Point(c.X, top - 20));
        tip.Open.Should().BeTrue();
        w.Advance(Ms(200));
        tip.Open.Should().BeTrue();
        w.Hover(a.Far);
        tip.Open.Should().BeFalse();
    });

    [Fact]
    public void Stalling_in_the_corridor_before_reaching_the_popup_closes_it() => TestWindow.Run(() =>
    {
        var tip = new Tooltip { };
        using var w = TooltipWindow(tip, out var a, options: new() { SideOffset = 30 });
        w.Hover(a.Trigger).Advance(Ms(650));
        var c = ((Target)a.Trigger).Point;
        float top = a.Trigger.WindowPosition.Y;
        w.Hover(new Point(c.X, top - 1));
        w.Advance(Ms(100));
        tip.Open.Should().BeTrue();
        w.Hover(new Point(c.X + 50, top - 28));
        tip.Open.Should().BeTrue();
        w.Advance(Ms(60));
        tip.Open.Should().BeFalse();
    });

    [Fact]
    public void A_tooltip_that_is_not_hoverable_closes_as_the_pointer_leaves_and_lets_it_through() => TestWindow.Run(() =>
    {
        var tip = new Tooltip { HoverablePopup = false };
        using var w = TooltipWindow(tip, out var a);
        w.Hover(a.Trigger).Advance(Ms(650));
        tip.Open.Should().BeTrue();
        w.Hover(new Point(((Target)a.Trigger).Point.X, a.Trigger.WindowPosition.Y - 1));
        tip.Open.Should().BeFalse();
    });

    [Fact]
    public void Keyboard_focus_shows_it_at_once_and_focus_leaving_closes_it() => TestWindow.Run(() =>
    {
        var tip = new Tooltip();
        using var w = TooltipWindow(tip, out var a);
        w.Click(a.Field);
        w.Tab();
        FocusedName(w).Should().Be("Save");
        tip.Open.Should().BeTrue();
        tip.Instant.Should().Be(PopupInstant.Focus);
        w.Tab(backward: true);
        tip.Open.Should().BeFalse();
        tip.Reason.Should().Be(ChangeReason.TriggerFocus);
    });

    [Fact]
    public void A_press_focusing_the_trigger_does_not_show_it_and_cancels_a_pending_rest() => TestWindow.Run(() =>
    {
        var tip = new Tooltip();
        using var w = TooltipWindow(tip, out var a);
        w.Hover(a.Trigger).Advance(Ms(300)).Click(a.Trigger).Advance(Ms(800));
        FocusedName(w).Should().Be("Save");
        tip.Open.Should().BeFalse();
        w.Hover(new Point(((Target)a.Trigger).Point.X + 4, ((Target)a.Trigger).Point.Y)).Advance(Ms(800));
        tip.Open.Should().BeFalse();
        w.Hover(a.Far).Hover(a.Trigger).Advance(Ms(650));
        tip.Open.Should().BeTrue();
    });

    [Fact]
    public void Escape_a_press_outside_and_a_press_on_the_trigger_close_it() => TestWindow.Run(() =>
    {
        var tip = new Tooltip();
        using var w = TooltipWindow(tip, out var a);
        w.Click(a.Field).Tab();
        tip.Open.Should().BeTrue();
        w.Key(Key.Escape);
        tip.Open.Should().BeFalse();
        tip.Instant.Should().Be(PopupInstant.Dismiss);
        FocusedName(w).Should().Be("Save");

        w.Hover(a.Far).Hover(a.Trigger).Advance(Ms(650));
        tip.Open.Should().BeTrue();
        w.Press(a.Trigger);
        tip.Open.Should().BeFalse();
        tip.Reason.Should().Be(ChangeReason.TriggerPress);
        w.Release();

        tip.Show(a.Trigger);
        w.Click(new Point(5, 5));
        tip.Open.Should().BeFalse();
        tip.Reason.Should().Be(ChangeReason.OutsidePress);
    });

    [Fact]
    public void Enter_or_Space_on_its_trigger_close_it_and_still_press_the_trigger() => TestWindow.Run(() =>
    {
        var tip = new Tooltip();
        int pressed = 0;
        using var w = TooltipWindow(tip, out var a);
        a.Trigger.OnClick(_ => pressed++);
        w.Click(a.Field).Tab();
        tip.Open.Should().BeTrue();
        w.Key(Key.Enter);
        tip.Open.Should().BeFalse();
        tip.Reason.Should().Be(ChangeReason.TriggerPress);
        pressed.Should().Be(1);
        w.Key(Key.Enter);
        tip.Open.Should().BeFalse();
        pressed.Should().Be(2);
        w.Tab(backward: true).Tab();
        tip.Open.Should().BeTrue();
        w.Key(Key.Space);
        tip.Open.Should().BeFalse();
        var keep = new Tooltip();
        Node before = default;
        using var w2 = new TestWindow(() => Div().SizeFull().P(100).FlexRow().Children(
            before = Div().W(60).H(30).Focusable().Label("Before"),
            keep.Trigger(Div().W(80).H(30).Label("Save").Focusable().OnClick(_ => { }), closeOnClick: false),
            keep.Portal(() => keep.Positioner(Div()).Child(keep.Popup(Div().W(100).H(30))))));
        w2.Click(before).Tab();
        keep.Open.Should().BeTrue();
        w2.Key(Key.Enter);
        keep.Open.Should().BeTrue();
    });

    [Fact]
    public void Its_exit_lets_it_reopen_at_once_and_it_leaves_the_tree_once_it_has_closed() => TestWindow.Run(() =>
    {
        var tip = new Tooltip();
        Node popup = default, trigger = default, far = default;
        using var w = new TestWindow(() => Div().SizeFull().P(200).FlexRow().Children(
            trigger = tip.Trigger(Div().W(80).H(30).Label("Save")),
            tip.Portal(() => tip.Positioner(Div()).Child(popup = tip.Popup(Div().W(100).H(30)
                .When(NodeStates.Ending, s => s.H(0)).Transition(StyleProps.Height, 100, Easing.Linear)))),
            Div().W(300), far = Div().W(40).H(40)));
        w.Hover(trigger).Advance(Ms(650));
        w.Hover(far);
        tip.Open.Should().BeFalse();
        tip.Status.Should().Be(TransitionStatus.Ending);
        popup.IsAlive.Should().BeTrue();
        w.Advance(Ms(30)).Hover(trigger);
        tip.Open.Should().BeTrue();
        w.Hover(far).Advance(Ms(200));
        popup.IsAlive.Should().BeFalse();
    });

    [Fact]
    public void Closed_with_Escape_it_skips_its_exit_transition() => TestWindow.Run(() =>
    {
        var tip = new Tooltip();
        Node popup = default, trigger = default;
        using var w = new TestWindow(() => Div().SizeFull().P(200).FlexRow().Children(
            trigger = tip.Trigger(Div().W(80).H(30).Focusable().Label("Save")),
            tip.Portal(() => tip.Positioner(Div()).Child(popup = tip.Popup(Div().W(100).H(30)
                .When(NodeStates.Ending, s => s.H(0)).Transition(StyleProps.Height, 100, Easing.Linear))))));
        w.Hover(trigger).Advance(Ms(650));
        tip.Open.Should().BeTrue();
        w.Key(Key.Escape);
        tip.Instant.Should().Be(PopupInstant.Dismiss);
        ((popup.States & NodeStates.Instant) != 0).Should().BeTrue();
        w.Advance(Ms(34));
        popup.IsAlive.Should().BeFalse();
        tip.Status.Should().Be(TransitionStatus.None);
    });

    [Fact]
    public void A_group_shows_the_next_tooltip_at_once_and_closes_the_last() => TestWindow.Run(() =>
    {
        var group = new TooltipGroup();
        var first = new Tooltip { Group = group };
        var second = new Tooltip { Group = group };
        using var w = TooltipWindow(first, out var a, second);
        w.Hover(a.Trigger).Advance(Ms(650));
        first.Open.Should().BeTrue();
        first.Instant.Should().Be(PopupInstant.None);
        w.Hover(a.Other);
        second.Open.Should().BeTrue();
        second.Instant.Should().Be(PopupInstant.Delay);
        first.Open.Should().BeFalse();
        first.Reason.Should().Be(ChangeReason.None);
        first.Instant.Should().Be(PopupInstant.Delay);

        w.Hover(a.Far).Advance(Ms(100)).Hover(a.Trigger);
        first.Open.Should().BeTrue();
        w.Hover(a.Far).Advance(Ms(500)).Hover(a.Trigger).Advance(Ms(100));
        first.Open.Should().BeFalse();
    });

    [Fact]
    public void A_disabled_tooltip_never_shows_and_closes_when_disabled_while_open() => TestWindow.Run(() =>
    {
        var off = Signal(false);
        var tip = new Tooltip { Disabled = () => off.Value };
        using var w = TooltipWindow(tip, out var a);
        w.Hover(a.Trigger).Advance(Ms(650));
        tip.Open.Should().BeTrue();
        off.Set(true);
        w.Draw();
        tip.Open.Should().BeFalse();
        tip.Reason.Should().Be(ChangeReason.Disabled);
        w.Hover(a.Far).Hover(a.Trigger).Advance(Ms(650));
        tip.Open.Should().BeFalse();
    });

    [Fact]
    public void A_handler_can_refuse_to_open_it() => TestWindow.Run(() =>
    {
        var tip = new Tooltip { OnChange = (open, ref d) => { if (open) { d.Cancel(); } } };
        using var w = TooltipWindow(tip, out var a);
        w.Hover(a.Trigger).Advance(Ms(650));
        tip.Open.Should().BeFalse();
        a.Popup.IsAlive.Should().BeFalse();
    });

    [Fact]
    public void Touch_never_shows_a_tooltip() => TestWindow.Run(() =>
    {
        var tip = new Tooltip();
        using var w = TooltipWindow(tip, out var a);
        w.Window.Dispatch(new MouseMoveEvent(((Target)a.Trigger).Point, Pointer: PointerKind.Touch));
        w.Advance(Ms(800));
        tip.Open.Should().BeFalse();
    });

    sealed class PopApp
    {
        public Node Trigger, Other, Popup, Positioner, First, After, Before;
    }

    static TestWindow PopoverWindow(Popover pop, out PopApp app, bool openOnHover = false, Popover? inner = null)
    {
        var a = app = new PopApp();
        return new TestWindow(() => Div().SizeFull().P(100).FlexRow().Gap(20).ItemsStart().Children(
            a.Before = Div().W(60).H(30).Focusable().Label("Before"),
            pop.Trigger(a.Trigger = Div().W(80).H(30).Label("Share"), openOnHover: openOnHover),
            pop.Portal(() => a.Positioner = pop.Positioner(Div()).Child(
                a.Popup = pop.Popup(Div().W(200).P(10).FlexCol().Gap(4).Children(
                    pop.Title(Text("Share this page")),
                    pop.Description(Text("Anyone with the link can view it.")),
                    a.First = Div().W(60).H(20).Label("Copy").OnClick(_ => { }),
                    inner is null ? Div() : inner.Trigger(Div().W(60).H(20).Label("More")),
                    inner is null ? Div() : inner.Portal(() => inner.Positioner(Div()).Child(inner.Popup(Div().W(80).H(30)
                        .Child(Div().W(40).H(20).Label("Deep").OnClick(_ => { }))))),
                    pop.Close(Div().W(60).H(20).Label("Done")))))),
            pop.Trigger(a.Other = Div().W(80).H(30).Label("Send")),
            a.After = Div().W(60).H(30).Focusable().Label("After")));
    }

    [Fact]
    public void Pressing_the_trigger_opens_a_dialog_below_it_and_moves_focus_in() => TestWindow.Run(() =>
    {
        var pop = new Popover();
        using var w = PopoverWindow(pop, out var a);
        w.Get(Role.Button, "Share").Has(AccessStates.Collapsed).Should().BeTrue();
        w.Get(Role.Button, "Share").Popup.Should().Be(AccessPopup.Dialog);
        w.Click(a.Trigger);
        pop.Open.Should().BeTrue();
        pop.PressedOpen.Should().BeTrue();
        w.Get(Role.Button, "Share").Has(AccessStates.Expanded).Should().BeTrue();
        w.Get(Role.Button, "Send").Has(AccessStates.Collapsed).Should().BeTrue();
        var dialog = w.Get(Role.Dialog, "Share this page");
        dialog.Description.Should().Be("Anyone with the link can view it.");
        w.Get(Role.Button, "Share").Controls!.Node.Should().Be(dialog.Node);
        w.Get(Role.Button, "Send").Controls.Should().BeNull();
        if (AccessKit.Available)
        {
            w.Window.AccessKitUpdate(full: true).Should().Contain("controls: [#");
        }

        FocusedName(w).Should().Be("Copy");
        a.Positioner.WindowPosition.Y.Should().Be(a.Trigger.WindowPosition.Y + 30);
        ((a.Trigger.States & NodeStates.Open) != 0).Should().BeTrue();
        ((a.Other.States & NodeStates.Open) != 0).Should().BeFalse();
    });

    [Fact]
    public void Pressing_the_trigger_again_or_Escape_closes_it_and_focus_goes_back() => TestWindow.Run(() =>
    {
        var pop = new Popover();
        using var w = PopoverWindow(pop, out var a);
        w.Click(a.Trigger);
        FocusedName(w).Should().Be("Copy");
        w.Key(Key.Escape);
        pop.Open.Should().BeFalse();
        pop.Instant.Should().Be(PopupInstant.Dismiss);
        FocusedName(w).Should().Be("Share");
        w.Key(Key.Enter);
        pop.Open.Should().BeTrue();
        pop.Instant.Should().Be(PopupInstant.Click);
        w.Click(a.Trigger);
        pop.Open.Should().BeFalse();
        pop.Reason.Should().Be(ChangeReason.TriggerPress);
        FocusedName(w).Should().Be("Share");
    });

    [Fact]
    public void Its_focus_options_say_where_focus_goes_as_it_opens_and_closes() => TestWindow.Run(() =>
    {
        PopApp a = null!;
        var opened = new List<PointerKind?>();
        var closed = new List<PointerKind?>();
        var pop = new Popover
        {
            InitialFocus = how => { opened.Add(how); return a.Popup; },
            FinalFocus = how => { closed.Add(how); return a.After; },
        };
        using var w = PopoverWindow(pop, out a);
        w.Click(a.Trigger);
        w.Focused.Should().Be(a.Popup);
        opened.Should().Equal([PointerKind.Mouse]);
        w.Key(Key.Escape);
        pop.Open.Should().BeFalse();
        w.Focused.Should().Be(a.After);
        closed.Should().Equal([PointerKind.Keyboard]);
        var stay = new Popover { InitialFocus = _ => default };
        using var w2 = PopoverWindow(stay, out var b);
        w2.Click(b.Trigger);
        stay.Open.Should().BeTrue();
        w2.Focused.Should().Be(b.Trigger);
    });

    [Fact]
    public void Escape_while_an_input_method_composes_in_it_leaves_it_open() => TestWindow.Run(() =>
    {
        var pop = new Popover();
        Node trigger = default, field = default;
        using var w = new TestWindow(() => Div().SizeFull().P(100).Children(
            pop.Trigger(trigger = Div().W(80).H(30).Label("Find")),
            pop.Portal(() => pop.Positioner(Div()).Child(pop.Popup(Div().W(200).P(10).Child(field = TextField().W(150)))))));
        w.Click(trigger);
        w.Focused.Should().Be(field);
        w.Window.Dispatch(new CompositionEvent("か", 1, 0));
        w.Key(Key.Escape);
        pop.Open.Should().BeTrue();
        w.Window.Dispatch(new CompositionEvent(""));
        w.Key(Key.Escape);
        pop.Open.Should().BeFalse();
    });

    [Fact]
    public void A_popover_built_on_every_open_leaves_nothing_behind_once_closed() => TestWindow.Run(() =>
    {
        var pop = new Popover();
        using var w = PopoverWindow(pop, out var a);
        for (int i = 0; i < 100; i++)
        {
            w.Click(a.Trigger);
            a.Positioner.IsAlive.Should().BeTrue();
            w.Key(Key.Escape).Advance(Ms(50));
            a.Positioner.IsAlive.Should().BeFalse();
        }
        a.Trigger.Store.Tree.FixedTracked.Should().BeInRange(0, 18);
    });

    [Fact]
    public void A_click_outside_closes_it_but_a_press_that_ends_inside_does_not() => TestWindow.Run(() =>
    {
        var pop = new Popover();
        using var w = PopoverWindow(pop, out var a);
        w.Click(a.Trigger);
        w.Press(new Point(5, 700));
        pop.Open.Should().BeTrue();
        w.Release();
        pop.Open.Should().BeFalse();
        pop.Reason.Should().Be(ChangeReason.OutsidePress);
        FocusedName(w).Should().Be("Share");

        w.Click(a.Trigger);
        w.Press(a.First).Hover(new Point(5, 700)).Release();
        pop.Open.Should().BeTrue();
        w.Click(a.Popup);
        pop.Open.Should().BeTrue();
    });

    [Fact]
    public void Tab_goes_from_the_trigger_through_the_popup_and_out_of_it_closes_it() => TestWindow.Run(() =>
    {
        var pop = new Popover();
        using var w = PopoverWindow(pop, out var a);
        w.Click(a.Trigger);
        w.Tab(backward: true);
        FocusedName(w).Should().Be("Share");
        pop.Open.Should().BeTrue();
        w.Tab();
        FocusedName(w).Should().Be("Copy");
        w.Tab();
        FocusedName(w).Should().Be("Done");
        w.Tab();
        pop.Open.Should().BeFalse();
        pop.Reason.Should().Be(ChangeReason.FocusOut);
        FocusedName(w).Should().Be("Send");
    });

    [Fact]
    public void The_close_part_closes_it_naming_its_trigger() => TestWindow.Run(() =>
    {
        Node trigger = default;
        var pop = new Popover { OnChange = (open, ref d) => { if (!open) { trigger = d.Trigger; } } };
        using var w = PopoverWindow(pop, out var a);
        w.Click(a.Trigger);
        w.Click(w.Get(Role.Button, "Done"));
        pop.Open.Should().BeFalse();
        pop.Reason.Should().Be(ChangeReason.ClosePress);
        trigger.Should().Be(a.Trigger);
        FocusedName(w).Should().Be("Share");
    });

    [Fact]
    public void Pressing_another_trigger_moves_it_there_without_closing() => TestWindow.Run(() =>
    {
        var heard = new List<bool>();
        var pop = new Popover { OnChange = (open, ref d) => heard.Add(open) };
        using var w = PopoverWindow(pop, out var a);
        w.Click(a.Trigger);
        w.Click(a.Other);
        pop.Open.Should().BeTrue();
        pop.ActiveTrigger.Should().Be(a.Other);
        heard.Should().Equal([true, true]);
        w.Get(Role.Button, "Send").Has(AccessStates.Expanded).Should().BeTrue();
        w.Get(Role.Button, "Share").Has(AccessStates.Collapsed).Should().BeTrue();
        a.Positioner.WindowPosition.Y.Should().Be(a.Other.WindowPosition.Y + 30);
        a.Positioner.WindowPosition.X.Should().BeInRange(a.Other.WindowPosition.X - 61, a.Other.WindowPosition.X - 59);
    });

    [Fact]
    public void Hover_opens_it_without_focus_and_a_patient_click_keeps_it_open_as_pressed() => TestWindow.Run(() =>
    {
        var pop = new Popover();
        using var w = PopoverWindow(pop, out var a, openOnHover: true);
        w.Click(a.Before);
        w.Hover(a.Trigger).Advance(Ms(350));
        pop.Open.Should().BeTrue();
        pop.PressedOpen.Should().BeFalse();
        FocusedName(w).Should().Be("Before");
        w.Advance(Ms(100)).Click(a.Trigger);
        pop.Open.Should().BeTrue();
        pop.PressedOpen.Should().BeTrue();
        FocusedName(w).Should().Be("Copy");
        w.Hover(new Point(5, 700)).Advance(Ms(100));
        pop.Open.Should().BeTrue();

        w.Key(Key.Escape).Hover(a.Before).Hover(a.Trigger).Advance(Ms(350));
        pop.Open.Should().BeTrue();
        w.Advance(Ms(600)).Click(a.Trigger);
        pop.Open.Should().BeFalse();
    });

    [Fact]
    public void Escape_closes_only_the_innermost_popover() => TestWindow.Run(() =>
    {
        var inner = new Popover();
        var pop = new Popover();
        using var w = PopoverWindow(pop, out var a, inner: inner);
        w.Click(a.Trigger);
        w.Click(w.Get(Role.Button, "More"));
        inner.Open.Should().BeTrue();
        pop.Open.Should().BeTrue();
        FocusedName(w).Should().Be("Deep");
        w.Click(w.Get(Role.Button, "Deep"));
        pop.Open.Should().BeTrue($"{pop.Reason}");
        w.Key(Key.Escape);
        inner.Open.Should().BeFalse();
        pop.Open.Should().BeTrue();
        FocusedName(w).Should().Be("More");
        w.Key(Key.Escape);
        pop.Open.Should().BeFalse();
    });

    [Fact]
    public void A_backdrop_shows_with_it_and_a_press_on_it_closes_it() => TestWindow.Run(() =>
    {
        var pop = new Popover();
        Node trigger = default, backdrop = default;
        using var w = new TestWindow(() => Div().SizeFull().P(100).Children(
            trigger = pop.Trigger(Div().W(80).H(30).Label("Share")),
            pop.Portal(() => Div().Children(
                backdrop = pop.Backdrop(Div()),
                pop.Positioner(Div()).Child(pop.Popup(Div().W(100).H(50)))))));
        w.Click(trigger);
        backdrop.Layout.Width.Should().Be(1280);
        ((backdrop.States & NodeStates.Open) != 0).Should().BeTrue();
        w.Click(new Point(600, 600));
        pop.Open.Should().BeFalse();
    });

    [Fact]
    public void A_popover_viewport_moves_from_one_triggers_content_to_the_next() => TestWindow.Run(() =>
    {
        var pop = new Popover();
        Node share = default, edit = default, positioner = default, popup = default, viewport = default;
        var built = new List<string>();
        var contents = new List<Node>();
        using var w = new TestWindow(() => Div().SizeFull().P(100).FlexRow().Gap(200).ItemsStart().Children(
            share = pop.Trigger(Div().W(80).H(30).Label("Share")),
            edit = pop.Trigger(Div().W(80).H(30).Label("Edit")),
            pop.Portal(() => positioner = pop.Positioner(Div()).Child(
                popup = pop.Popup(Div().Transition(StyleProps.Width | StyleProps.Height, 100, Easing.Linear).Child(
                    viewport = pop.Viewport(Div(), t =>
                    {
                        bool isShare = t == share;
                        built.Add(isShare ? "share" : "edit");
                        var content = isShare ? Div().W(300).H(120).Label("Share options") : Div().W(200).H(80).Label("Edit options");
                        contents.Add(content);
                        return content;
                    })))))));
        w.Click(share).Advance(Ms(20));
        built.Should().Equal(["share"]);
        pop.ActivationDirection.Should().Be(ActivationDirection.None);
        popup.Layout.Width.Should().Be(300);
        viewport.ChildNodes.Count().Should().Be(1);

        w.Click(edit);
        pop.Open.Should().BeTrue();
        built.Should().Equal(["share", "edit"]);
        pop.ActivationDirection.Should().Be(ActivationDirection.Right);
        viewport.ChildNodes.Count().Should().Be(2);
        var leaving = viewport.ChildNodes.ElementAt(0);
        var entering = viewport.ChildNodes.ElementAt(1);
        leaving.Should().Be(contents[0]);
        entering.Should().Be(contents[1]);
        ((leaving.States & NodeStates.Ending) != 0).Should().BeTrue();
        leaving.Style.Position.Should().Be(Position.Absolute);
        leaving.Layout.Width.Should().Be(300);
        ((entering.States & NodeStates.Starting) != 0).Should().BeTrue();
        w.Query(Role.Unknown, "Share options").Should().BeNull();
        popup.Layout.Width.Should().Be(300);
        positioner.Layout.Width.Should().Be(200);
        w.Advance(Ms(67));
        popup.Layout.Width.Should().BeInRange(201, 299);
        w.Advance(Ms(100));
        popup.Layout.Width.Should().Be(200);
        popup.Layout.Height.Should().Be(80);
        popup.Style.Width.Kind.Should().Be(LengthKind.Auto);
        viewport.ChildNodes.Count().Should().Be(1);
        ((viewport.ChildNodes.ElementAt(0).States & NodeStates.Starting) != 0).Should().BeFalse();
        entering.Style.Width.Should().Be(Length.Px(200));
        entering.Style.Position.Should().NotBe(Position.Absolute);

        w.Click(share);
        pop.ActivationDirection.Should().Be(ActivationDirection.Left);
        w.Key(Key.Escape).Advance(Ms(50));
        pop.Open.Should().BeFalse();
        w.Click(edit).Advance(Ms(20));
        pop.ActivationDirection.Should().Be(ActivationDirection.None);
        viewport.ChildNodes.Count().Should().Be(1);
    });

    [Fact]
    public void A_popover_opened_on_hover_moves_its_viewport_to_the_trigger_the_pointer_moves_to() => TestWindow.Run(() =>
    {
        var pop = new Popover();
        Node account = default, help = default, viewport = default, shortcuts = default;
        using var w = new TestWindow(() => Div().SizeFull().P(100).FlexRow().Gap(8).ItemsStart().Children(
            account = pop.Trigger(Div().W(80).H(30).Label("Account"), openOnHover: true),
            help = pop.Trigger(Div().W(80).H(30).Label("Help"), openOnHover: true),
            pop.Portal(() => pop.Positioner(Div()).Child(
                pop.Popup(Div().Transition(StyleProps.Width | StyleProps.Height, 100, Easing.Linear).Child(
                    viewport = pop.Viewport(Div(), t => t == account
                        ? Div().W(240).H(100).Label("Signed in")
                        : (shortcuts = Div().W(160).H(60).Label("Shortcuts")))))))));
        w.Hover(account).Advance(Ms(700));
        pop.Open.Should().BeTrue();
        pop.ActiveTrigger.Should().Be(account);

        w.Hover(help);
        pop.Open.Should().BeTrue();
        pop.ActiveTrigger.Should().Be(help);
        pop.ActivationDirection.Should().Be(ActivationDirection.Right);
        viewport.ChildNodes.Count().Should().Be(2);
        var entering = viewport.ChildNodes.ElementAt(1);
        entering.Should().Be(shortcuts);
        ((entering.States & NodeStates.Starting) != 0).Should().BeTrue();
        w.Advance(Ms(200));
        viewport.ChildNodes.Count().Should().Be(1);
        pop.Open.Should().BeTrue();
        ((entering.States & NodeStates.Starting) != 0).Should().BeFalse();
    });

    [Fact]
    public void A_preview_card_opens_after_its_delay_and_closes_after_its_close_delay() => TestWindow.Run(() =>
    {
        var card = new PreviewCard();
        Node link = default, far = default, popup = default;
        using var w = new TestWindow(() => Div().SizeFull().P(100).FlexRow().ItemsStart().Children(
            link = card.Trigger(Text("@iodine").Role(Role.Link).OnClick(_ => { })),
            card.Portal(() => card.Positioner(Div(), new() { SideOffset = 8 }).Child(popup = card.Popup(Div().W(200).H(80)))),
            Div().W(400), far = Div().W(40).H(40)));
        w.Hover(link).Advance(Ms(550));
        card.Open.Should().BeFalse();
        w.Advance(Ms(100));
        card.Open.Should().BeTrue();
        card.Placement.Side.Should().Be(Side.Bottom);
        w.Click(link);
        card.Open.Should().BeTrue();
        w.Hover(far).Advance(Ms(250));
        card.Open.Should().BeTrue();
        w.Advance(Ms(100));
        card.Open.Should().BeFalse();

        w.Hover(link).Advance(Ms(650));
        var c = ((Target)link).Point;
        w.Hover(new Point(c.X, link.WindowPosition.Y + link.Layout.Height + 2));
        w.Hover(popup).Advance(Ms(500));
        card.Open.Should().BeTrue();
        w.Hover(far).Advance(Ms(350));
        card.Open.Should().BeFalse();
    });

    [Fact]
    public void A_preview_card_on_a_link_broken_over_lines_sits_against_the_line_the_pointer_rested_on() => TestWindow.Run(() =>
    {
        var card = new PreviewCard();
        Node link = default, far = default, before = default;
        using var w = new TestWindow(() => Div().SizeFull().P(100).FlexCol().Gap(20).ItemsStart().Children(
            before = Div().W(40).H(20).Focusable().Label("Before"),
            Text("Read about ", link = card.Trigger(Text("the framework that draws every frame on the GPU").Underline().Role(Role.Link)
                .Focusable().OnClick(_ => { })), " and more.").W(220),
            card.Portal(() => card.Positioner(Div()).Child(card.Popup(Div().W(200).H(80)))),
            far = Div().Fixed().Left(1000).Top(600).W(40).H(40)));
        w.Draw();
        var lines = new Bounds[8];
        int n = link.Store.LinesOf(link, link.WindowBounds().Box, lines);
        n.Should().BeGreaterThanOrEqualTo(2);
        var first = lines[0];
        var last = lines[n - 1];

        w.Hover(new Point(last.X + 4, last.Y + last.Height / 2)).Advance(Ms(650));
        card.Open.Should().BeTrue();
        card.AnchorBounds.Should().Be(last);
        w.Hover(new Point(first.X + 4, first.Y + first.Height / 2));
        card.AnchorBounds.Should().Be(last);

        w.Hover(far).Advance(Ms(400));
        card.Open.Should().BeFalse();
        w.Hover(new Point(first.X + 4, first.Y + first.Height / 2)).Advance(Ms(650));
        card.Open.Should().BeTrue();
        card.AnchorBounds.Should().Be(first);

        w.Hover(far).Advance(Ms(400));
        card.Hide();
        w.Advance(Ms(50));
        w.Click(before).Tab().Advance(Ms(650));
        card.Open.Should().BeTrue();
        card.AnchorBounds.Should().Be(new Bounds(last.X, first.Y, last.Width, last.Bottom - first.Y));
    });

    [Fact]
    public void Keyboard_focus_opens_a_preview_card_after_its_delay() => TestWindow.Run(() =>
    {
        var card = new PreviewCard();
        Node before = default;
        using var w = new TestWindow(() => Div().SizeFull().P(100).FlexRow().Children(
            before = Div().W(40).H(20).Focusable().Label("Before"),
            card.Trigger(Text("@iodine").Role(Role.Link).OnClick(_ => { })),
            card.Portal(() => card.Positioner(Div()).Child(card.Popup(Div().W(200).H(80))))));
        w.Click(before).Tab().Advance(Ms(300));
        card.Open.Should().BeFalse();
        w.Advance(Ms(350));
        card.Open.Should().BeTrue();
        card.Instant.Should().Be(PopupInstant.Focus);
        w.Tab(backward: true);
        card.Open.Should().BeFalse();
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        /// <summary>
        /// A tooltip opening on rest and closing on leave, the pointer crossing to it and back, a popover pressed open and shut,
        /// and a view scrolled while it follows its trigger allocate nothing once warm: frames included.
        /// </summary>
        [Theory]
        [InlineData("tooltip"), InlineData("corridor"), InlineData("popover"), InlineData("scroll")]
        public void Hovering_pressing_and_scrolling_popups_allocates_nothing(string scenario) => TestWindow.Run(() =>
        {
            var tip = new Tooltip();
            var pop = new Popover();
            Node trigger = default, far = default, button = default, view = default;
            using var w = new TestWindow(() => Div().SizeFull().P(200).FlexRow().Gap(40).ItemsStart().Children(
                trigger = tip.Trigger(Div().W(80).H(30).Label("Save")),
                tip.Portal(() => tip.Positioner(Div(), new() { SideOffset = 4 }).Child(tip.Popup(Div().W(120).H(40))), keepMounted: true),
                view = Div().W(200).H(200).OverflowYScroll().Child(Div().H(1000).Pt(100).Children(
                    button = pop.Trigger(Div().W(80).H(30).Label("Share")),
                    pop.Portal(() => pop.Positioner(Div()).Child(pop.Popup(Div().W(150).H(60)
                        .Child(Div().W(40).H(20).Label("Copy").OnClick(_ => { })))), keepMounted: true))),
                Div().W(100), far = Div().W(40).H(40)));
            var c = ((Target)trigger).Point;
            float top = trigger.WindowPosition.Y;
            if (scenario == "scroll")
            {
                w.Click(button);
            }

            Action<int> step = scenario switch
            {
                "tooltip" => i => { w.Hover(new Point(c.X + (i & 3), c.Y)).Advance(Ms(650)); w.Hover(far).Advance(Ms(17)); }
                ,
                "corridor" => i =>
                {
                    w.Hover(new Point(c.X + (i & 1), c.Y)).Advance(Ms(650));
                    w.Hover(new Point(c.X, top - 1)).Hover(new Point(c.X, top - 20)).Advance(Ms(17));
                    w.Hover(far).Advance(Ms(17));
                }
                ,
                "popover" => i => { w.Click(button).Advance(Ms(17)); w.Key(Key.Escape).Advance(Ms(17)); }
                ,
                _ => i => { w.Wheel(view, (i & 1) == 0 ? 30 : -30); w.Advance(Ms(17)); }
                ,
            };
            long bytes = Allocation.Steady(step, 40, 40);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 40 steps");
        });
    }
}
