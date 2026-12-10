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

    // ---------------------------------------------------------------- placement

    static AnchorPlacement Place(Bounds anchor, Size popup, Side side = Side.Bottom, Alignment align = Alignment.Center,
        float sideOffset = 0, bool rtl = false, Size? window = null, Size? arrow = null, Bounds? clip = null)
    {
        var w = window ?? new Size(800, 600);
        var q = new AnchorRequest(anchor, popup, new Bounds(0, 0, w.Width, w.Height))
        {
            Side = side, Align = align, SideOffset = sideOffset, Rtl = rtl, Arrow = arrow,
            AnchorClip = clip ?? Bounds.Infinite,
        };
        return Anchoring.Place(in q);
    }

    [Fact]
    public void A_popup_below_its_anchor_is_centred_on_it() =>
        Assert.Equal(new Point(10, 36), Place(new Bounds(0, 0, 72, 36), new Size(52, 24)).Position);

    [Fact]
    public void Each_side_and_alignment_puts_the_popup_against_that_edge()
    {
        var anchor = new Bounds(300, 200, 100, 40);
        var popup = new Size(60, 30);
        Assert.Equal(new Point(320, 170), Place(anchor, popup, Side.Top).Position);
        Assert.Equal(new Point(240, 205), Place(anchor, popup, Side.Left).Position);
        Assert.Equal(new Point(400, 205), Place(anchor, popup, Side.Right).Position);
        Assert.Equal(new Point(300, 240), Place(anchor, popup, align: Alignment.Start).Position);
        Assert.Equal(new Point(340, 240), Place(anchor, popup, align: Alignment.End).Position);
        Assert.Equal(new Point(320, 248), Place(anchor, popup, sideOffset: 8).Position);
    }

    [Fact]
    public void Right_to_left_swaps_start_and_end_and_the_inline_sides()
    {
        var anchor = new Bounds(300, 200, 100, 40);
        var popup = new Size(60, 30);
        Assert.Equal(new Point(340, 240), Place(anchor, popup, align: Alignment.Start, rtl: true).Position);
        var inlineStart = Place(anchor, popup, Side.InlineStart, rtl: true);
        Assert.Equal(Side.Right, inlineStart.PhysicalSide);
        Assert.Equal(Side.InlineStart, inlineStart.Side);
        Assert.Equal(Side.Left, Place(anchor, popup, Side.InlineStart).PhysicalSide);
    }

    [Fact]
    public void With_no_room_below_it_flips_above_and_with_none_beside_it_shifts_in()
    {
        var flipped = Place(new Bounds(300, 560, 100, 30), new Size(60, 60));
        Assert.Equal(Side.Top, flipped.Side);
        Assert.Equal(500, flipped.Position.Y);
        var shifted = Place(new Bounds(0, 100, 20, 20), new Size(100, 30));
        Assert.Equal(5, shifted.Position.X);                     // the collision padding from the window's edge
        Assert.Equal(Side.Bottom, shifted.Side);
    }

    [Fact]
    public void The_arrow_points_at_the_anchor_centre_and_says_when_it_cannot()
    {
        var centred = Place(new Bounds(300, 200, 100, 40), new Size(60, 30), arrow: new Size(10, 5));
        Assert.Equal(25, centred.ArrowOffset);                    // (60 - 10) / 2
        Assert.False(centred.ArrowUncentered);
        var corner = Place(new Bounds(0, 200, 4, 40), new Size(100, 30), arrow: new Size(10, 5));
        Assert.True(corner.ArrowUncentered);
        Assert.Equal(5, corner.ArrowOffset);                      // held off the corner by the arrow padding
    }

    [Fact]
    public void An_anchor_scrolled_out_of_its_clip_is_hidden()
    {
        var anchor = new Bounds(300, 200, 100, 40);
        Assert.False(Place(anchor, new Size(60, 30), clip: new Bounds(0, 0, 800, 600)).AnchorHidden);
        Assert.True(Place(anchor, new Size(60, 30), clip: new Bounds(0, 300, 800, 300)).AnchorHidden);
    }

    // ---------------------------------------------------------------- tooltip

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
    public void A_tooltip_shows_once_the_pointer_rests_on_its_trigger_above_it() => TestWindow.Run(() =>
    {
        var tip = new Tooltip();
        using var w = TooltipWindow(tip, out var a);
        w.Hover(a.Trigger);
        w.Advance(Ms(500));
        Assert.False(tip.Open);
        w.Advance(Ms(150));
        Assert.True(tip.Open);
        Assert.Equal(a.Trigger, tip.ActiveTrigger);
        Assert.True((a.Trigger.States & NodeStates.Open) != 0);
        Assert.True(a.Popup.IsAlive);
        var trigger = a.Trigger.WindowPosition;
        var at = a.Positioner.WindowPosition;
        Assert.Equal(Side.Top, tip.Placement.Side);
        Assert.Equal(trigger.Y - 40, at.Y);                          // just above it
        Assert.Equal(trigger.X + 40 - 60, at.X);                     // centred on it
    });

    [Fact]
    public void Moving_over_the_trigger_starts_the_rest_again_but_a_jitter_does_not() => TestWindow.Run(() =>
    {
        var tip = new Tooltip();
        using var w = TooltipWindow(tip, out var a);
        var c = ((Target)a.Trigger).Point;
        w.Hover(c).Advance(Ms(400));
        w.Hover(new Point(c.X + 5, c.Y)).Advance(Ms(400));
        Assert.False(tip.Open);                                       // moved: 600 ms from the move
        w.Hover(new Point(c.X + 5.5f, c.Y + 0.5f)).Advance(Ms(250));
        Assert.True(tip.Open);                                        // a jitter under 2 px² didn't restart it
    });

    [Fact]
    public void Leaving_before_it_shows_cancels_it_without_a_close() => TestWindow.Run(() =>
    {
        var heard = new List<(bool, ChangeReason)>();
        var tip = new Tooltip { OnChange = (open, ref d) => heard.Add((open, d.Reason)) };
        using var w = TooltipWindow(tip, out var a);
        w.Hover(a.Trigger).Advance(Ms(300)).Hover(a.Far).Advance(Ms(800));
        Assert.False(tip.Open);
        Assert.Empty(heard);
    });

    [Fact]
    public void Leaving_away_from_the_popup_closes_it_and_crossing_to_it_keeps_it_open() => TestWindow.Run(() =>
    {
        var heard = new List<(bool, ChangeReason)>();
        var tip = new Tooltip { OnChange = (open, ref d) => heard.Add((open, d.Reason)) };
        using var w = TooltipWindow(tip, out var a);
        w.Hover(a.Trigger).Advance(Ms(650));
        Assert.True(tip.Open);
        var c = ((Target)a.Trigger).Point;
        var box = a.Trigger.Layout;
        w.Hover(new Point(c.X, c.Y + box.Height / 2 + 4));            // out of the bottom, away from the popup above
        Assert.False(tip.Open);
        Assert.Equal([(true, ChangeReason.TriggerHover), (false, ChangeReason.TriggerHover)], heard);

        w.Advance(Ms(300)).Hover(a.Trigger).Advance(Ms(650));
        Assert.True(tip.Open);
        float top = a.Trigger.WindowPosition.Y;
        w.Hover(new Point(c.X, top - 1));                              // out of the top, toward the popup
        Assert.True(tip.Open);
        w.Hover(new Point(c.X, top - 20));                             // onto it
        Assert.True(tip.Open);
        w.Advance(Ms(200));
        Assert.True(tip.Open);
        w.Hover(a.Far);                                                // off it, well away
        Assert.False(tip.Open);
    });

    [Fact]
    public void Stalling_in_the_corridor_before_reaching_the_popup_closes_it() => TestWindow.Run(() =>
    {
        var tip = new Tooltip { };
        using var w = TooltipWindow(tip, out var a, options: new() { SideOffset = 30 });
        w.Hover(a.Trigger).Advance(Ms(650));
        var c = ((Target)a.Trigger).Point;
        float top = a.Trigger.WindowPosition.Y;
        w.Hover(new Point(c.X, top - 1));                              // into the trough between them
        w.Advance(Ms(100));
        Assert.True(tip.Open);                                         // the trough keeps it open however long
        w.Hover(new Point(c.X + 50, top - 28));                       // out of the trough, inside the corridor
        Assert.True(tip.Open);
        w.Advance(Ms(60));
        Assert.False(tip.Open);                                        // 40 ms without landing
    });

    [Fact]
    public void A_tooltip_that_is_not_hoverable_closes_as_the_pointer_leaves_and_lets_it_through() => TestWindow.Run(() =>
    {
        var tip = new Tooltip { HoverablePopup = false };
        using var w = TooltipWindow(tip, out var a);
        w.Hover(a.Trigger).Advance(Ms(650));
        Assert.True(tip.Open);
        w.Hover(new Point(((Target)a.Trigger).Point.X, a.Trigger.WindowPosition.Y - 1));
        Assert.False(tip.Open);
    });

    [Fact]
    public void Keyboard_focus_shows_it_at_once_and_focus_leaving_closes_it() => TestWindow.Run(() =>
    {
        var tip = new Tooltip();
        using var w = TooltipWindow(tip, out var a);
        w.Click(a.Field);                                              // focus before the trigger
        w.Tab();
        Assert.Equal("Save", FocusedName(w));
        Assert.True(tip.Open);
        Assert.Equal(PopupInstant.Focus, tip.Instant);
        w.Tab(backward: true);
        Assert.False(tip.Open);
        Assert.Equal(ChangeReason.TriggerFocus, tip.Reason);
    });

    [Fact]
    public void A_press_focusing_the_trigger_does_not_show_it_and_cancels_a_pending_rest() => TestWindow.Run(() =>
    {
        var tip = new Tooltip();
        using var w = TooltipWindow(tip, out var a);
        w.Hover(a.Trigger).Advance(Ms(300)).Click(a.Trigger).Advance(Ms(800));
        Assert.Equal("Save", FocusedName(w));
        Assert.False(tip.Open);
        w.Hover(new Point(((Target)a.Trigger).Point.X + 4, ((Target)a.Trigger).Point.Y)).Advance(Ms(800));
        Assert.False(tip.Open);                                        // moves after the press don't open it
        w.Hover(a.Far).Hover(a.Trigger).Advance(Ms(650));
        Assert.True(tip.Open);                                         // until the pointer comes back
    });

    [Fact]
    public void Escape_a_press_outside_and_a_press_on_the_trigger_close_it() => TestWindow.Run(() =>
    {
        var tip = new Tooltip();
        using var w = TooltipWindow(tip, out var a);
        w.Click(a.Field).Tab();
        Assert.True(tip.Open);
        w.Key(Key.Escape);
        Assert.False(tip.Open);
        Assert.Equal(PopupInstant.Dismiss, tip.Instant);
        Assert.Equal("Save", FocusedName(w));                         // focus stays, and doesn't open it again

        w.Hover(a.Far).Hover(a.Trigger).Advance(Ms(650));
        Assert.True(tip.Open);
        w.Press(a.Trigger);
        Assert.False(tip.Open);
        Assert.Equal(ChangeReason.TriggerPress, tip.Reason);
        w.Release();

        tip.Show(a.Trigger);                                           // not by hover, so moving away keeps it
        w.Click(new Point(5, 5));
        Assert.False(tip.Open);
        Assert.Equal(ChangeReason.OutsidePress, tip.Reason);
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
        Assert.False(tip.Open);
        Assert.Equal(TransitionStatus.Ending, tip.Status);
        Assert.True(popup.IsAlive);
        w.Advance(Ms(30)).Hover(trigger);
        Assert.True(tip.Open);                                         // back on it while it closed: at once
        w.Hover(far).Advance(Ms(200));
        Assert.False(popup.IsAlive);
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
        Assert.True(tip.Open);
        w.Key(Key.Escape);
        Assert.Equal(PopupInstant.Dismiss, tip.Instant);
        Assert.True((popup.States & NodeStates.Instant) != 0);
        w.Advance(Ms(34));
        Assert.False(popup.IsAlive);                                   // two frames, not the 100 ms fade
        Assert.Equal(TransitionStatus.None, tip.Status);
    });

    [Fact]
    public void A_group_shows_the_next_tooltip_at_once_and_closes_the_last() => TestWindow.Run(() =>
    {
        var group = new TooltipGroup();
        var first = new Tooltip { Group = group };
        var second = new Tooltip { Group = group };
        using var w = TooltipWindow(first, out var a, second);
        w.Hover(a.Trigger).Advance(Ms(650));
        Assert.True(first.Open);
        Assert.Equal(PopupInstant.None, first.Instant);
        w.Hover(a.Other);
        Assert.True(second.Open);                                      // no wait
        Assert.Equal(PopupInstant.Delay, second.Instant);
        Assert.False(first.Open);
        Assert.Equal(ChangeReason.None, first.Reason);
        Assert.Equal(PopupInstant.Delay, first.Instant);

        w.Hover(a.Far).Advance(Ms(100)).Hover(a.Trigger);
        Assert.True(first.Open);                                       // within the group's 400 ms
        w.Hover(a.Far).Advance(Ms(500)).Hover(a.Trigger).Advance(Ms(100));
        Assert.False(first.Open);                                      // past it: the whole delay again
    });

    [Fact]
    public void A_disabled_tooltip_never_shows_and_closes_when_disabled_while_open() => TestWindow.Run(() =>
    {
        var off = Signal(false);
        var tip = new Tooltip { Disabled = () => off.Value };
        using var w = TooltipWindow(tip, out var a);
        w.Hover(a.Trigger).Advance(Ms(650));
        Assert.True(tip.Open);
        off.Set(true);
        w.Draw();
        Assert.False(tip.Open);
        Assert.Equal(ChangeReason.Disabled, tip.Reason);
        w.Hover(a.Far).Hover(a.Trigger).Advance(Ms(650));
        Assert.False(tip.Open);
    });

    [Fact]
    public void A_handler_can_refuse_to_open_it() => TestWindow.Run(() =>
    {
        var tip = new Tooltip { OnChange = (open, ref d) => { if (open) d.Cancel(); } };
        using var w = TooltipWindow(tip, out var a);
        w.Hover(a.Trigger).Advance(Ms(650));
        Assert.False(tip.Open);
        Assert.False(a.Popup.IsAlive);
    });

    [Fact]
    public void Touch_never_shows_a_tooltip() => TestWindow.Run(() =>
    {
        var tip = new Tooltip();
        using var w = TooltipWindow(tip, out var a);
        w.Window.Dispatch(new MouseMoveEvent(((Target)a.Trigger).Point, Pointer: PointerKind.Touch));
        w.Advance(Ms(800));
        Assert.False(tip.Open);
    });

    // ---------------------------------------------------------------- popover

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
        Assert.True(w.Get(Role.Button, "Share").Has(AccessStates.Collapsed));
        w.Click(a.Trigger);
        Assert.True(pop.Open);
        Assert.True(pop.PressedOpen);
        Assert.True(w.Get(Role.Button, "Share").Has(AccessStates.Expanded));
        Assert.True(w.Get(Role.Button, "Send").Has(AccessStates.Collapsed));
        var dialog = w.Get(Role.Dialog, "Share this page");
        Assert.Equal("Anyone with the link can view it.", dialog.Description);
        Assert.Equal("Copy", FocusedName(w));                          // its first Tab stop
        Assert.Equal(a.Trigger.WindowPosition.Y + 30, a.Positioner.WindowPosition.Y);
        Assert.True((a.Trigger.States & NodeStates.Open) != 0);
        Assert.False((a.Other.States & NodeStates.Open) != 0);
    });

    [Fact]
    public void Pressing_the_trigger_again_or_Escape_closes_it_and_focus_goes_back() => TestWindow.Run(() =>
    {
        var pop = new Popover();
        using var w = PopoverWindow(pop, out var a);
        w.Click(a.Trigger);
        Assert.Equal("Copy", FocusedName(w));
        w.Key(Key.Escape);
        Assert.False(pop.Open);
        Assert.Equal(PopupInstant.Dismiss, pop.Instant);
        Assert.Equal("Share", FocusedName(w));
        w.Key(Key.Enter);
        Assert.True(pop.Open);
        Assert.Equal(PopupInstant.Click, pop.Instant);                 // from the keyboard
        w.Click(a.Trigger);
        Assert.False(pop.Open);
        Assert.Equal(ChangeReason.TriggerPress, pop.Reason);
        Assert.Equal("Share", FocusedName(w));
    });

    [Fact]
    public void A_popover_built_on_every_open_leaves_nothing_behind_once_closed() => TestWindow.Run(() =>
    {
        var pop = new Popover();
        using var w = PopoverWindow(pop, out var a);
        for (int i = 0; i < 100; i++)
        {
            w.Click(a.Trigger);
            Assert.True(a.Positioner.IsAlive);
            w.Key(Key.Escape).Advance(Ms(50));
            Assert.False(a.Positioner.IsAlive);
        }
        // The layout tree drops the fixed boxes it placed once they are freed: the count stays near what is open.
        Assert.InRange(a.Trigger.Store.Tree.FixedTracked, 0, 18);
    });

    [Fact]
    public void A_click_outside_closes_it_but_a_press_that_ends_inside_does_not() => TestWindow.Run(() =>
    {
        var pop = new Popover();
        using var w = PopoverWindow(pop, out var a);
        w.Click(a.Trigger);
        w.Press(new Point(5, 700));
        Assert.True(pop.Open);                                         // a click, not a press, closes it
        w.Release();
        Assert.False(pop.Open);
        Assert.Equal(ChangeReason.OutsidePress, pop.Reason);
        Assert.Equal("Share", FocusedName(w));

        w.Click(a.Trigger);
        w.Press(a.First).Hover(new Point(5, 700)).Release();
        Assert.True(pop.Open);                                         // dragged out from inside
        w.Click(a.Popup);
        Assert.True(pop.Open);
    });

    [Fact]
    public void Tab_goes_from_the_trigger_through_the_popup_and_out_of_it_closes_it() => TestWindow.Run(() =>
    {
        var pop = new Popover();
        using var w = PopoverWindow(pop, out var a);
        w.Click(a.Trigger);
        w.Tab(backward: true);
        Assert.Equal("Share", FocusedName(w));
        Assert.True(pop.Open);                                         // back to its trigger: still open
        w.Tab();
        Assert.Equal("Copy", FocusedName(w));
        w.Tab();
        Assert.Equal("Done", FocusedName(w));
        w.Tab();
        Assert.False(pop.Open);
        Assert.Equal(ChangeReason.FocusOut, pop.Reason);
        Assert.Equal("Send", FocusedName(w));                         // focus went on, not back
    });

    [Fact]
    public void The_close_part_closes_it_naming_its_trigger() => TestWindow.Run(() =>
    {
        Node trigger = default;
        var pop = new Popover { OnChange = (open, ref d) => { if (!open) trigger = d.Trigger; } };
        using var w = PopoverWindow(pop, out var a);
        w.Click(a.Trigger);
        w.Click(w.Get(Role.Button, "Done"));
        Assert.False(pop.Open);
        Assert.Equal(ChangeReason.ClosePress, pop.Reason);
        Assert.Equal(a.Trigger, trigger);
        Assert.Equal("Share", FocusedName(w));
    });

    [Fact]
    public void Pressing_another_trigger_moves_it_there_without_closing() => TestWindow.Run(() =>
    {
        var heard = new List<bool>();
        var pop = new Popover { OnChange = (open, ref d) => heard.Add(open) };
        using var w = PopoverWindow(pop, out var a);
        w.Click(a.Trigger);
        w.Click(a.Other);
        Assert.True(pop.Open);
        Assert.Equal(a.Other, pop.ActiveTrigger);
        Assert.Equal([true, true], heard);
        Assert.True(w.Get(Role.Button, "Send").Has(AccessStates.Expanded));
        Assert.True(w.Get(Role.Button, "Share").Has(AccessStates.Collapsed));
        Assert.Equal(a.Other.WindowPosition.Y + 30, a.Positioner.WindowPosition.Y);
        Assert.InRange(a.Positioner.WindowPosition.X, a.Other.WindowPosition.X - 61, a.Other.WindowPosition.X - 59);
    });

    [Fact]
    public void Hover_opens_it_without_focus_and_a_patient_click_keeps_it_open_as_pressed() => TestWindow.Run(() =>
    {
        var pop = new Popover();
        using var w = PopoverWindow(pop, out var a, openOnHover: true);
        w.Click(a.Before);
        w.Hover(a.Trigger).Advance(Ms(350));
        Assert.True(pop.Open);
        Assert.False(pop.PressedOpen);
        Assert.Equal("Before", FocusedName(w));                       // hover-opened: focus stays
        w.Advance(Ms(100)).Click(a.Trigger);
        Assert.True(pop.Open);                                         // within 500 ms of opening: kept, now pressed
        Assert.True(pop.PressedOpen);
        Assert.Equal("Copy", FocusedName(w));
        w.Hover(new Point(5, 700)).Advance(Ms(100));
        Assert.True(pop.Open);                                         // pressed open: leaving doesn't close it

        w.Key(Key.Escape).Hover(a.Before).Hover(a.Trigger).Advance(Ms(350));
        Assert.True(pop.Open);
        w.Advance(Ms(600)).Click(a.Trigger);
        Assert.False(pop.Open);                                        // past 500 ms: a click closes it
    });

    [Fact]
    public void Escape_closes_only_the_innermost_popover() => TestWindow.Run(() =>
    {
        var inner = new Popover();
        var pop = new Popover();
        using var w = PopoverWindow(pop, out var a, inner: inner);
        w.Click(a.Trigger);
        w.Click(w.Get(Role.Button, "More"));
        Assert.True(inner.Open);
        Assert.True(pop.Open);
        Assert.Equal("Deep", FocusedName(w));
        w.Click(w.Get(Role.Button, "Deep"));
        Assert.True(pop.Open, $"{pop.Reason}");                        // a press in the inner popup is inside the outer
        w.Key(Key.Escape);
        Assert.False(inner.Open);
        Assert.True(pop.Open);
        Assert.Equal("More", FocusedName(w));
        w.Key(Key.Escape);
        Assert.False(pop.Open);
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
        Assert.Equal(1280, backdrop.Layout.Width);
        Assert.True((backdrop.States & NodeStates.Open) != 0);
        w.Click(new Point(600, 600));
        Assert.False(pop.Open);
    });

    // ---------------------------------------------------------------- preview card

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
        Assert.False(card.Open);
        w.Advance(Ms(100));
        Assert.True(card.Open);
        Assert.Equal(Side.Bottom, card.Placement.Side);
        w.Click(link);
        Assert.True(card.Open);                                        // presses are the link's own
        w.Hover(far).Advance(Ms(250));
        Assert.True(card.Open);
        w.Advance(Ms(100));
        Assert.False(card.Open);

        w.Hover(link).Advance(Ms(650));
        var c = ((Target)link).Point;
        w.Hover(new Point(c.X, link.WindowPosition.Y + link.Layout.Height + 2));   // into the gap toward the card
        w.Hover(popup).Advance(Ms(500));
        Assert.True(card.Open);                                        // the pointer reached the card
        w.Hover(far).Advance(Ms(350));
        Assert.False(card.Open);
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
        Assert.False(card.Open);
        w.Advance(Ms(350));
        Assert.True(card.Open);
        Assert.Equal(PopupInstant.Focus, card.Instant);
        w.Tab(backward: true);
        Assert.False(card.Open);
    });

    // ---------------------------------------------------------------- allocation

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
        if (scenario == "scroll") w.Click(button);
        Action<int> step = scenario switch
        {
            "tooltip" => i => { w.Hover(new Point(c.X + (i & 3), c.Y)).Advance(Ms(650)); w.Hover(far).Advance(Ms(17)); },
            "corridor" => i =>
            {
                w.Hover(new Point(c.X + (i & 1), c.Y)).Advance(Ms(650));
                w.Hover(new Point(c.X, top - 1)).Hover(new Point(c.X, top - 20)).Advance(Ms(17));
                w.Hover(far).Advance(Ms(17));
            },
            "popover" => i => { w.Click(button).Advance(Ms(17)); w.Key(Key.Escape).Advance(Ms(17)); },
            _ => i => { w.Wheel(view, (i & 1) == 0 ? 30 : -30); w.Advance(Ms(17)); },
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
