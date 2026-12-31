using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Several fingers at once, each pressing on its own; what they drag together; a pinch by two; and what a finger does
/// otherwise than a mouse: it hovers nothing, taps move focus as they lift, and views stretch and coast under it.
/// </summary>
public class TouchTests
{
    static readonly TimeSpan Step = TimeSpan.FromMilliseconds(10);

    static readonly Rgba Mark = Rgba.Hex(0xFF0000);

    static Node Page(out Node page, params Node[] top) =>
        page = Div().SizeFull().FlexCol().OverflowYScroll().DragScroll().Children([.. top, Div().H(3000).FlexNone()]);

    static Point By(Node n, float x, float y)
    {
        var box = n.WindowBounds().Box;
        return new(box.X + box.Width / 2 + x, box.Y + box.Height / 2 + y);
    }

    static float MarkTop(TestWindow w)
    {
        var scene = w.Window.Scene;
        for (int i = 0; i < scene.QuadCount; i++)
        {
            if (scene.SortedQuads[i].Background == Mark)
            {
                return scene.SortedQuads[i].Bounds.Y / 2;
            }
        }

        return float.NaN;
    }

    /// <summary>Moves a finger down the window by a distance every 10 ms.</summary>
    static Point Slide(TestWindow w, byte finger, Point from, float dy, int steps = 8, float dx = 0)
    {
        for (int i = 0; i < steps; i++)
        {
            from += new Point(dx, dy);
            w.Advance(Step).TouchMove(finger, from);
        }

        return from;
    }

    [Theory]
    [InlineData(PointerKind.Touch, false, true)]
    [InlineData(PointerKind.Mouse, false, false)]
    [InlineData(PointerKind.Mouse, true, true)]
    public void A_finger_scrolls_any_view_and_a_mouse_one_that_asks_for_it(PointerKind pointer, bool asks, bool scrolls) => TestWindow.Run(() =>
    {
        Node view = default;
        using var w = new TestWindow(() => view = Div().SizeFull().FlexCol().OverflowYScroll().Child(Div().H(3000).FlexNone())) { PointerKind = pointer };
        view.DragScroll(asks);
        w.Draw().Drag(By(view, 0, 0), By(view, 0, -60));
        view.ScrollOffset.Y.Should().Be(scrolls ? 60 : 0);
    });

    [Fact]
    public void Each_finger_presses_and_clicks_on_its_own_and_handlers_hear_which() => TestWindow.Run(() =>
    {
        var heard = new List<string>();
        Node a = default, b = default;
        Node Button(string name) => Div().Size(100).Active(static s => s.Opacity(0.5f))
            .OnMouseDown(e => heard.Add($"{name} down {e.PointerId}"))
            .OnMouseUp(e => heard.Add($"{name} up {e.PointerId}{(e.IsCanceled ? " canceled" : "")}"))
            .OnClick(e => heard.Add($"{name} click {e.PointerId} x{e.ClickCount}"));
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(a = Button("a"), b = Button("b")));

        w.TouchDown(1, a).TouchDown(2, b, count: 2);
        (a.States & NodeStates.Active, b.States & NodeStates.Active).Should().Be((NodeStates.Active, NodeStates.Active));
        w.TouchUp(1);
        (a.States & NodeStates.Active, b.States & NodeStates.Active).Should().Be((default(NodeStates), NodeStates.Active));
        w.TouchUp(2);
        heard.Should().Equal(["a down 1", "b down 2", "a up 1", "a click 1 x1", "b up 2", "b click 2 x2"]);

        heard.Clear();
        w.TouchDown(1, a).TouchDown(2, a).TouchUp(1);
        (a.States & NodeStates.Active).Should().Be(NodeStates.Active, "the other finger is still on it");
        w.TouchUp(2);
        (a.States & NodeStates.Active).Should().Be(default(NodeStates));
        heard.Should().Equal(["a down 1", "a down 2", "a up 1", "a click 1 x1", "a up 2", "a click 2 x1"]);
    });

    [Fact]
    public void A_finger_scrolls_while_another_holds_a_button_which_still_clicks() => TestWindow.Run(() =>
    {
        int clicks = 0;
        Node page = default, button = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(
            Page(out page).Flex1(),
            button = Div().Size(100).FlexNone().OnClick(_ => clicks++)));

        w.TouchDown(1, button).TouchDown(2, new Point(200, 400)).TouchMove(2, new Point(200, 340)).TouchMove(2, new Point(200, 300));
        page.ScrollOffset.Y.Should().Be(100);
        w.TouchUp(1);
        clicks.Should().Be(1);
        w.TouchMove(2, new Point(200, 290)).TouchUp(2);
        page.ScrollOffset.Y.Should().Be(110);
        clicks.Should().Be(1);
    });

    [Fact]
    public void Two_views_scroll_under_a_finger_each_and_coast_each_at_its_own_speed() => TestWindow.Run(() =>
    {
        Node left = default, right = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(Page(out left).Flex1(), Page(out right).Flex1()));
        Point a = By(left, 0, 200), b = By(right, 0, 200);
        w.TouchDown(1, a).TouchDown(2, b);
        for (int i = 0; i < 8; i++)
        {
            a += new Point(0, -20);
            b += new Point(0, -5);
            w.Advance(Step).TouchMove(1, a).TouchMove(2, b);
        }

        (left.ScrollOffset.Y, right.ScrollOffset.Y).Should().Be((160, 40));
        w.TouchUp(1).TouchUp(2).Advance(TimeSpan.FromSeconds(4));
        float far = left.ScrollOffset.Y - 160, near = right.ScrollOffset.Y - 40;
        near.Should().BeGreaterThan(50);
        (far / near).Should().BeInRange(3.5f, 4.5f);
    });

    [Fact]
    public void Another_button_ends_only_its_own_pointers_press() => TestWindow.Run(() =>
    {
        int clicks = 0;
        Node a = default, b = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(
            a = Div().Size(100).OnClick(_ => clicks++), b = Div().Size(100).OnClick(_ => clicks += 10)));

        w.TouchDown(1, a).Press(b).Press(b, MouseButton.Right).Release(MouseButton.Right).Release();
        clicks.Should().Be(0, "the right button ended the left one's press");
        w.TouchUp(1);
        clicks.Should().Be(1);
    });

    [Fact]
    public void A_touch_the_platform_takes_back_clicks_nothing_and_ends_what_it_had_become() => TestWindow.Run(() =>
    {
        var heard = new List<string>();
        Node page = default, button = default, pad = default;
        using var w = new TestWindow(() => Page(out page,
            button = Div().Size(100).FlexNone().OnMouseUp(e => heard.Add(e.IsCanceled ? "canceled" : "up")).OnClick(_ => heard.Add("click")).Active(static s => s.Opacity(0.5f)),
            pad = Div().Size(100).FlexNone().OnPan(e => { heard.Add($"{e.Phase} {e.PointerId}"); return true; }, Orientation.Horizontal)));

        w.TouchDown(1, button).TouchUp(1, canceled: true);
        heard.Should().Equal("canceled");
        (button.States & NodeStates.Active).Should().Be(default(NodeStates));

        heard.Clear();
        w.TouchDown(3, pad).TouchMove(3, By(pad, 20, 0)).TouchUp(3, canceled: true);
        heard.Should().Equal("Began 3", "Canceled 3");

        var at = new Point(400, 500);
        w.TouchDown(1, at);
        Slide(w, 1, at, -20);
        float scrolled = page.ScrollOffset.Y;
        scrolled.Should().Be(160);
        w.TouchUp(1, canceled: true).Advance(TimeSpan.FromSeconds(1));
        page.ScrollOffset.Y.Should().Be(scrolled, "it doesn't coast");
    });

    [Fact]
    public void Watching_the_window_says_which_pointer_and_whether_it_was_taken_back() => TestWindow.Run(() =>
    {
        var heard = new List<string>();
        using var w = new TestWindow(() => Div().SizeFull().OnWindowPointer(e => heard.Add($"{e.Phase} {e.PointerId} {e.IsCanceled}")));
        w.TouchDown(1, new Point(10, 10)).TouchDown(2, new Point(50, 50)).TouchMove(2, new Point(60, 50)).TouchUp(2, canceled: true).TouchUp(1).Hover(new Point(5, 5));
        heard.Should().Equal("Down 1 False", "Down 2 False", "Move 2 False", "Up 2 True", "Up 1 False", "Move 0 False");
    });

    [Fact]
    public void Disabling_a_node_and_the_window_losing_focus_end_every_fingers_press() => TestWindow.Run(() =>
    {
        int clicks = 0;
        var off = Signal(false);
        var ups = new List<string>();
        Node a = default, b = default;
        Node Button(string name) => Div().Size(100).Active(static s => s.Opacity(0.5f)).OnClick(_ => clicks++).OnMouseUp(e => ups.Add($"{name}{e.PointerId} {e.IsCanceled}"));
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(a = Button("a").Disabled(() => off.Value), b = Button("b")));

        w.TouchDown(1, a).TouchDown(2, a).TouchDown(3, b);
        off.Value = true;
        w.Draw();
        (a.States & NodeStates.Active, b.States & NodeStates.Active).Should().Be((default(NodeStates), NodeStates.Active));
        w.TouchUp(1).TouchUp(2);
        clicks.Should().Be(0);

        off.Value = false;
        ups.Clear();
        w.Draw().TouchDown(1, a);
        w.Window.Dispatch(new WindowFocusEvent(false));
        ups.Should().BeEquivalentTo("a1 True", "b3 True");
        (a.States & NodeStates.Active, b.States & NodeStates.Active).Should().Be((default(NodeStates), default(NodeStates)));
        w.TouchUp(1).TouchUp(3);
        clicks.Should().Be(0);
    });

    [Fact]
    public void Each_finger_counts_its_own_long_press() => TestWindow.Run(() =>
    {
        var held = new List<string>();
        Node a = default, b = default;
        Node Pad(string name) => Div().Size(100).OnLongPress(e => { held.Add($"{name}{e.PointerId}"); return true; });
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(a = Pad("a"), b = Pad("b")));

        w.TouchDown(1, a).Advance(TimeSpan.FromMilliseconds(300)).TouchDown(2, b).Advance(TimeSpan.FromMilliseconds(250));
        held.Should().Equal("a1");
        w.Advance(TimeSpan.FromMilliseconds(300));
        held.Should().Equal("a1", "b2");
        w.TouchUp(1).TouchUp(2);
    });

    [Fact]
    public void Fingers_that_scroll_one_view_move_it_by_their_middle_and_it_coasts_when_the_last_lifts() => TestWindow.Run(() =>
    {
        int clicks = 0;
        Node page = default;
        using var w = new TestWindow(() => Page(out page, Div().H(1000).FlexNone().OnClick(_ => clicks++)));
        Point a = new(300, 600), b = new(500, 500);
        w.TouchDown(1, a);
        a = Slide(w, 1, a, -10);
        page.ScrollOffset.Y.Should().Be(80);

        w.TouchDown(2, b);
        page.ScrollOffset.Y.Should().Be(80, "a finger landing moves nothing");
        w.TouchMove(2, b += new Point(0, -20));
        page.ScrollOffset.Y.Should().Be(90, "the middle of the two went half as far");
        w.TouchMove(1, a += new Point(0, -20));
        page.ScrollOffset.Y.Should().Be(100);

        w.TouchUp(1);
        page.ScrollOffset.Y.Should().Be(100, "nor does one lifting, though it began the scroll");
        w.TouchMove(2, b += new Point(0, -20));
        page.ScrollOffset.Y.Should().Be(120);

        w.TouchDown(1, new Point(100, 100)).Advance(TimeSpan.FromMilliseconds(200)).TouchUp(1).Advance(TimeSpan.FromMilliseconds(200));
        page.ScrollOffset.Y.Should().Be(120, "one is still down");
        Slide(w, 2, b, -10);
        w.TouchUp(2);
        page.ScrollOffset.Y.Should().Be(200);
        w.Advance(TimeSpan.FromSeconds(1));
        page.ScrollOffset.Y.Should().BeGreaterThan(300);
        clicks.Should().Be(0);
    });

    [Fact]
    public void A_view_keeps_its_speed_as_a_finger_joins_or_leaves_it() => TestWindow.Run(() =>
    {
        float Coasted(bool joined)
        {
            Node page = default;
            using var w = new TestWindow(() => Page(out page));
            var at = new Point(300, 700);
            w.TouchDown(1, at);
            at = Slide(w, 1, at, -10, 10);
            if (joined)
            {
                w.TouchDown(2, new Point(600, 100)).TouchUp(2);
            }

            Slide(w, 1, at, -10, 2);
            float from = page.ScrollOffset.Y;
            from.Should().Be(120);
            w.TouchUp(1).Advance(TimeSpan.FromSeconds(4));
            return page.ScrollOffset.Y - from;
        }

        Coasted(joined: true).Should().BeApproximately(Coasted(joined: false), 2);
    });

    [Fact]
    public void A_pan_follows_the_finger_that_began_it_and_one_that_joins_presses_nothing() => TestWindow.Run(() =>
    {
        var heard = new List<string>();
        int clicks = 0;
        Node card = default, button = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(
            card = Div().Size(300).OnPan(e => { heard.Add($"{e.Phase} {e.PointerId} {e.Moved.X}"); return true; })
                .Child(button = Div().Size(80).OnClick(_ => clicks++))));

        w.TouchDown(1, By(card, 60, 60)).TouchMove(1, By(card, 70, 60));
        w.TouchDown(2, button).TouchMove(2, By(button, 40, 0));
        heard.Should().Equal("Began 1 10");
        w.TouchUp(2);
        clicks.Should().Be(0);
        w.TouchDown(2, button).TouchMove(1, By(card, 80, 60)).TouchUp(1);
        heard.Should().Equal("Began 1 10", "Changed 1 20", "Ended 1 20");
        w.TouchMove(2, By(button, 40, 0)).TouchUp(2);
        heard.Should().HaveCount(3, "the finger left has no part in anything");
        clicks.Should().Be(0);
    });

    [Fact]
    public void A_finger_that_begins_to_drag_what_another_drags_joins_it() => TestWindow.Run(() =>
    {
        Node page = default;
        using var w = new TestWindow(() => Page(out page));
        w.TouchDown(1, new Point(300, 600)).TouchDown(2, new Point(500, 600)).TouchMove(1, new Point(300, 560));
        page.ScrollOffset.Y.Should().Be(40);
        w.TouchMove(2, new Point(500, 590));
        page.ScrollOffset.Y.Should().Be(40, "it was down before the scroll began, and joins it where it is");
        w.TouchMove(2, new Point(500, 560));
        page.ScrollOffset.Y.Should().Be(55);
        w.TouchUp(1).TouchUp(2);
    });

    [Fact]
    public void A_mouse_and_a_finger_dont_drag_one_view_together() => TestWindow.Run(() =>
    {
        Node page = default;
        using var w = new TestWindow(() => Page(out page));
        w.TouchDown(1, new Point(300, 600)).TouchMove(1, new Point(300, 560));
        w.Press(new Point(500, 600)).Hover(new Point(500, 500));
        page.ScrollOffset.Y.Should().Be(40);
        w.Release().TouchUp(1);
    });

    [Fact]
    public void Only_one_thing_is_carried_at_a_time() => TestWindow.Run(() =>
    {
        Node a = default, b = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(
            a = Div().Size(100).Draggable(static () => "a"), b = Div().Size(100).Draggable(static () => "b")));

        w.TouchDown(1, a).TouchMove(1, By(a, 0, 30));
        w.Window.DragPayload.Should().Be("a");
        w.TouchDown(2, b).TouchMove(2, By(b, 40, 40)).TouchUp(2);
        w.Window.DragPayload.Should().Be("a");
        w.TouchUp(1);
        w.Window.IsDragging.Should().BeFalse();
    });

    [Fact]
    public void Two_fingers_moving_apart_pinch_the_innermost_node_that_takes_it() => TestWindow.Run(() =>
    {
        var heard = new List<(string Who, PinchPhase Phase, float Scale, Point At)>();
        bool takes = false;
        int clicks = 0;
        Node inner = default;
        using var w = new TestWindow(() => Div().SizeFull()
            .OnPinch(e => { heard.Add(("outer", e.Phase, e.Scale, e.Position)); return true; })
            .Child(inner = Div().Size(400).OnClick(_ => clicks++)
                .OnPinch(e => { heard.Add(("inner", e.Phase, e.Scale, e.LocalPosition)); return takes; })));

        w.TouchDown(1, new Point(100, 200)).TouchDown(2, new Point(200, 200));
        w.TouchMove(1, new Point(95, 200)).TouchMove(2, new Point(203, 200));
        heard.Should().BeEmpty("8 px may be fingers settling");
        w.TouchMove(2, new Point(205, 200));
        heard.Should().Equal(("inner", PinchPhase.Began, 1, new Point(150, 200)), ("outer", PinchPhase.Began, 1, new Point(150, 200)));
        w.TouchMove(2, new Point(260, 200));
        heard[^1].Should().Be(("outer", PinchPhase.Changed, 1.5f, new Point(177.5f, 200)));
        w.TouchUp(2);
        heard[^1].Phase.Should().Be(PinchPhase.Ended);
        w.TouchUp(1);
        clicks.Should().Be(0);

        takes = true;
        heard.Clear();
        w.TouchPinch(inner, 1.5f, 0.5f);
        heard.Select(static h => h.Who).Distinct().Should().Equal("inner");
        heard.Aggregate(1f, static (scale, h) => scale * h.Scale).Should().BeInRange(0.55f, 0.65f, "50 of the 125 px they were apart as it began, with one finger moved");
        clicks.Should().Be(0);
    });

    [Fact]
    public void Two_fingers_moving_together_scroll_and_a_node_that_hears_pinches_hears_none() => TestWindow.Run(() =>
    {
        int pinches = 0;
        Node page = default;
        using var w = new TestWindow(() => Page(out page).OnPinch(_ => { pinches++; return true; }));
        Point a = new(300, 600), b = new(400, 600);
        w.TouchDown(1, a).TouchDown(2, b);
        for (int i = 0; i < 6; i++)
        {
            w.TouchMove(1, a += new Point(0, -10)).TouchMove(2, b += new Point(0, -10));
        }

        page.ScrollOffset.Y.Should().BeApproximately(60, 1);
        pinches.Should().Be(0);
        w.TouchMove(2, new Point(600, b.Y));
        pinches.Should().Be(0, "it was decided");
        w.TouchUp(1).TouchUp(2);
    });

    [Fact]
    public void A_pinch_ends_a_scroll_going_on_without_coasting_and_the_finger_left_scrolls_afresh() => TestWindow.Run(() =>
    {
        var phases = new List<PinchPhase>();
        int clicks = 0;
        Node page = default;
        using var w = new TestWindow(() => Page(out page, Div().H(2000).FlexNone().OnClick(_ => clicks++)).OnPinch(e => { phases.Add(e.Phase); return true; }));
        var a = new Point(300, 700);
        w.TouchDown(1, a);
        a = Slide(w, 1, a, -10);
        page.ScrollOffset.Y.Should().Be(80);

        w.TouchDown(2, new Point(500, 620)).TouchMove(2, new Point(530, 620));
        phases.Should().Equal(PinchPhase.Began);
        w.Advance(TimeSpan.FromMilliseconds(300));
        page.ScrollOffset.Y.Should().Be(80);
        w.TouchMove(1, a += new Point(-50, 0));
        page.ScrollOffset.Y.Should().Be(80, "a pinch scrolls nothing");
        phases.Should().Equal(PinchPhase.Began, PinchPhase.Changed);

        w.TouchUp(2);
        phases[^1].Should().Be(PinchPhase.Ended);
        w.TouchMove(1, a + new Point(0, -30));
        page.ScrollOffset.Y.Should().Be(110);
        w.TouchUp(1);
        phases.Should().HaveCount(3);
        clicks.Should().Be(0);
    });

    [Fact]
    public void A_pinch_nobody_takes_changes_nothing() => TestWindow.Run(() =>
    {
        Node page = default;
        int asked = 0;
        using var w = new TestWindow(() => Page(out page).OnPinch(_ => { asked++; return false; }));
        w.TouchDown(1, new Point(300, 500)).TouchDown(2, new Point(300, 600)).TouchMove(2, new Point(300, 580));
        asked.Should().Be(1);
        page.ScrollOffset.Y.Should().Be(20, "the finger scrolls as if no one had been asked");
        w.TouchMove(2, new Point(300, 560)).TouchUp(2).TouchUp(1);
        asked.Should().Be(1);
        page.ScrollOffset.Y.Should().Be(40);
    });

    [Fact]
    public void A_pinch_holds_off_a_long_press_and_a_trackpads_isnt_heard_meanwhile() => TestWindow.Run(() =>
    {
        int holds = 0;
        var heard = new List<PinchPhase>();
        Node pad = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(pad = Div().Size(400)
            .OnLongPress(_ => { holds++; return true; }).OnPinch(e => { heard.Add(e.Phase); return true; })));

        w.TouchDown(1, By(pad, -50, 0)).TouchDown(2, By(pad, 50, 0)).Advance(TimeSpan.FromSeconds(1));
        holds.Should().Be(0);
        w.TouchMove(2, By(pad, 100, 0));
        heard.Should().Equal(PinchPhase.Began);
        w.Window.Dispatch(new PinchEvent(pad.MiddleInWindow, 1, PinchPhase.Began));
        w.Window.Dispatch(new PinchEvent(pad.MiddleInWindow, 1, PinchPhase.Ended));
        heard.Should().Equal(PinchPhase.Began);
        w.Window.Dispatch(new WindowFocusEvent(false));
        heard.Should().Equal(PinchPhase.Began, PinchPhase.Ended);
        w.TouchUp(1).TouchUp(2);
        w.Pinch(pad, 1.2f);
        heard.Should().HaveCount(5, "a trackpad pinches as before");
    });

    [Fact]
    public void A_finger_hovers_nothing_and_leaves_nothing_hovered() => TestWindow.Run(() =>
    {
        var over = new List<bool>();
        Node a = default, b = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(
            a = Div().Size(100).Hover(static s => s.Opacity(0.5f)).OnHover(over.Add).OnMouseMove(static _ => { }),
            b = Div().Size(100)));

        w.TouchDown(1, a).TouchMove(1, By(a, 10, 0));
        (a.States & NodeStates.Hover).Should().Be(default(NodeStates));
        w.TouchUp(1);
        over.Should().BeEmpty();

        w.Hover(a);
        over.Should().Equal(true);
        w.TouchDown(1, b);
        over.Should().Equal([true, false], "the mouse's hover ends as a finger lands");
        w.TouchUp(1).Hover(a);
        over.Should().Equal(true, false, true);
    });

    [Fact]
    public void A_tap_moves_focus_as_it_lifts_and_a_scroll_leaves_it() => TestWindow.Run(() =>
    {
        Node page = default, field = default, button = default;
        using var w = new TestWindow(() => Page(out page,
            field = TextField("some words here").W(300).FlexNone(), button = Div().Size(100).FlexNone().Focusable()));

        w.TouchDown(1, field);
        w.Focused.IsAlive.Should().BeFalse("it may be about to scroll");
        w.TouchMove(1, By(field, 0, -50));
        page.ScrollOffset.Y.Should().Be(50, "a field doesn't keep the page from scrolling");
        w.TouchUp(1);
        w.Focused.IsAlive.Should().BeFalse();
        page.ScrollOffset = default;

        w.Draw().TouchDown(1, field).TouchUp(1);
        w.Focused.Should().Be(field);
        w.Host.TextInput.Should().BeTrue();

        w.TouchDown(1, new Point(500, 500)).TouchMove(1, new Point(500, 460)).TouchUp(1);
        w.Focused.Should().Be(field, "scrolling elsewhere leaves it");
        w.TouchDown(1, button);
        w.Focused.Should().Be(field);
        w.TouchUp(1);
        w.Focused.Should().Be(button);
        w.TouchDown(1, new Point(500, 500)).TouchUp(1);
        w.Focused.IsAlive.Should().BeFalse("a tap on nothing clears it");
        w.TouchDown(1, field).TouchUp(1, canceled: true);
        w.Focused.IsAlive.Should().BeFalse();
    });

    [Fact]
    public void A_tap_puts_the_caret_and_two_and_three_select_a_word_and_the_line() => TestWindow.Run(() =>
    {
        Node field = default, text = default;
        using var w = new TestWindow(() => Div().SizeFull().P(20).FlexCol().ItemsStart().Children(
            field = TextField("some words here").W(300), text = Text("other words there").Selectable()));
        var start = new Point(field.WindowBounds().Box.X + 60, field.MiddleInWindow.Y);

        var was = field.Selection;
        w.TouchDown(1, start).TouchMove(1, start + new Point(30, 0));
        field.Selection.Should().Be(was, "a finger selects nothing by moving");
        w.TouchMove(1, start).TouchUp(1);
        var (anchor, caret) = field.Selection;
        caret.Should().BeInRange(5, 10).And.Be(anchor);

        w.TouchDown(1, start, count: 2).TouchUp(1);
        field.Selection.Should().Be((5, 10));
        w.TouchDown(1, start, count: 3).TouchUp(1);
        field.Selection.Should().Be((0, 15));

        w.TouchDown(1, new Point(text.WindowBounds().Box.X + 5, text.MiddleInWindow.Y), count: 2).TouchUp(1);
        text.Selection.Should().Be((0, 5));
    });

    [Fact]
    public void A_text_area_scrolls_under_a_finger_first_and_then_the_page_around_it() => TestWindow.Run(() =>
    {
        Node page = default, area = default;
        using var w = new TestWindow(() => Page(out page,
            area = TextArea(string.Join('\n', Enumerable.Range(0, 12)), rows: 4).W(300).H(80).FlexNone()));
        area.Select(0, 0);
        w.Draw().TouchDown(1, area).TouchUp(1);
        var before = area.Selection;
        w.Host.TextInput.Should().BeTrue();

        w.TouchDown(1, area).TouchMove(1, By(area, 0, -30));
        page.ScrollOffset.Y.Should().Be(0, "the text has more below");
        w.TouchMove(1, By(area, 0, -2000)).TouchUp(1);
        page.ScrollOffset.Y.Should().Be(0);
        area.Selection.Should().Be(before);
        w.TouchDown(1, area).TouchMove(1, By(area, 0, -30)).TouchUp(1);
        page.ScrollOffset.Y.Should().Be(30, "it is at its end");
    });

    [Theory]
    [InlineData(PlatformKind.IOS)]
    [InlineData(PlatformKind.Windows)]
    public void Pulled_past_its_end_by_a_finger_a_view_stretches_where_the_platforms_do(PlatformKind platform) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.For(platform);
        bool elastic = platform == PlatformKind.IOS;
        Node page = default;
        using var w = new TestWindow(() => Page(out page, Div().H(20).FlexNone().Bg(Mark)));
        w.TouchDown(1, new Point(300, 100)).TouchMove(1, new Point(300, 200));
        page.ScrollOffset.Y.Should().Be(0);
        float pulled = MarkTop(w);
        if (!elastic)
        {
            pulled.Should().Be(0);
            w.TouchMove(1, new Point(300, 180));
            page.ScrollOffset.Y.Should().Be(0, "it counts from where the finger landed");
            w.TouchUp(1);
            return;
        }

        pulled.Should().BeInRange(45, 60, "100 px of pull show as a little over half");
        w.Advance(TimeSpan.FromSeconds(1));
        MarkTop(w).Should().Be(pulled, "the finger holds it");
        w.TouchMove(1, new Point(300, 300));
        MarkTop(w).Should().BeGreaterThan(pulled).And.BeLessThan(2 * pulled);
        w.TouchMove(1, new Point(300, 100));
        MarkTop(w).Should().Be(0, "it goes back with the finger");
        w.TouchMove(1, new Point(300, 60));
        page.ScrollOffset.Y.Should().Be(40);
        w.TouchMove(1, new Point(300, 200)).TouchUp(1).Advance(TimeSpan.FromMilliseconds(600));
        MarkTop(w).Should().Be(0, "and springs back once let go");
        page.ScrollOffset.Y.Should().Be(0);
    });

    [Fact]
    public void Room_made_above_what_a_view_shows_moves_nothing_and_a_stretch_takes_what_the_offset_cant() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.IOS;
        Node page = default;
        var room = Signal(0f);
        var past = new List<float>();
        using var w = new TestWindow(() => Page(out page, Div().H(20).FlexNone().Bg(Mark)).Pt(() => room.Value));
        var by = new List<PointerKind?>();
        Effect(() => past.Add(page.ScrollState().Past.Y));
        Effect(() => by.Add(page.ScrollState().PulledBy));
        void Room(float now)
        {
            page.KeepShown(now - room.Peek());
            room.Value = now;
        }

        w.TouchDown(1, new Point(300, 100)).TouchMove(1, new Point(300, 260));
        float pulled = MarkTop(w);
        past[^1].Should().BeApproximately(-pulled, 0.51f, "it is told as it is pulled");
        by[^1].Should().Be(PointerKind.Touch);
        Room(60);
        w.Draw();
        MarkTop(w).Should().BeApproximately(pulled, 0.51f, "nothing moves under the finger");
        w.TouchMove(1, new Point(300, 270));
        MarkTop(w).Should().BeInRange(pulled + 3, pulled + 10, "and the finger pulls it on from there");
        w.TouchUp(1).Advance(TimeSpan.FromMilliseconds(16)).Draw();
        (by[^1], past[^1] < 0).Should().Be((null, true), "it is on its way back by itself");
        w.Advance(TimeSpan.FromSeconds(1));
        MarkTop(w).Should().Be(60, "it springs back to its start, which is the room now");
        past[^1].Should().Be(0);

        Room(0);
        w.Draw();
        MarkTop(w).Should().BeGreaterThan(50, "taken away, the room is what the view is stretched by");
        page.ScrollOffset.Y.Should().Be(0);
        w.Advance(TimeSpan.FromSeconds(1));
        MarkTop(w).Should().Be(0);

        page.ScrollOffset = new Point(0, 15);
        w.Draw();
        Room(60);
        w.Draw();
        (MarkTop(w), page.ScrollOffset.Y).Should().Be((-15, 75));
        Room(0);
        w.Draw();
        (MarkTop(w), page.ScrollOffset.Y).Should().Be((-15, 15), "scrolled on, the offset takes all of it");
        past[^1].Should().Be(0);

        w.TouchDown(1, new Point(300, 200)).TouchMove(1, new Point(300, 160));
        page.ScrollOffset.Y.Should().Be(55);
        Room(60);
        w.TouchMove(1, new Point(300, 150));
        page.ScrollOffset.Y.Should().Be(125, "a drag goes on from the new place");
        w.TouchUp(1);
    });

    [Fact]
    public void Room_taken_from_a_short_page_pulled_up_past_its_end_moves_nothing() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.IOS;
        Node page = default;
        var room = Signal(60f);
        using var w = new TestWindow(() => page = Div().SizeFull().FlexCol().OverflowYScroll().AlwaysStretches().Pt(() => room.Value).Child(Div().H(20).FlexNone().Bg(Mark)));
        w.TouchDown(1, new Point(300, 500)).TouchMove(1, new Point(300, 480)).TouchMove(1, new Point(300, 450)).Draw();
        float at = MarkTop(w);
        at.Should().BeInRange(20, 40);
        page.KeepShown(-60);
        room.Value = 0;
        w.Draw();
        MarkTop(w).Should().BeApproximately(at, 0.51f);
        w.TouchMove(1, new Point(300, 449));
        MarkTop(w).Should().BeInRange(at - 1.5f, at, "the finger drags it on from there");
        w.TouchUp(1).Advance(TimeSpan.FromSeconds(1));
        MarkTop(w).Should().Be(0);
    });

    [Theory]
    [InlineData(PlatformKind.Windows)]
    [InlineData(PlatformKind.Linux)]
    public void Room_taken_from_a_view_with_firm_ends_stretches_nothing(PlatformKind platform) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.For(platform);
        Node page = default;
        var room = Signal(60f);
        using var w = new TestWindow(() => Page(out page, Div().H(20).FlexNone().Bg(Mark)).Pt(() => room.Value));
        w.Draw();
        MarkTop(w).Should().Be(60);
        page.KeepShown(-60);
        room.Value = 0;
        w.Draw();
        (page.ScrollState().Past, MarkTop(w)).Should().Be((default(Point), 0f));
    });

    [Fact]
    public void Room_made_under_a_trackpads_pull_waits_with_it_for_the_fingers_to_lift() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.MacOS;
        Node page = default;
        var room = Signal(0f);
        using var w = new TestWindow(() => Page(out page, Div().H(20).FlexNone().Bg(Mark)).Pt(() => room.Value));
        w.Draw();
        for (int i = 0; i < 10; i++)
        {
            w.Window.Dispatch(new ScrollWheelEvent(new Point(300, 300), new Point(0, 20), Precise: true));
            w.Advance(TimeSpan.FromMilliseconds(8)).Draw();
        }

        float at = MarkTop(w);
        at.Should().BeGreaterThan(60);
        page.KeepShown(60);
        room.Value = 60;
        w.Draw().Advance(TimeSpan.FromMilliseconds(32)).Draw();
        MarkTop(w).Should().BeApproximately(at, 0.6f, "a trackpad says nothing while its fingers rest");
        w.Advance(TimeSpan.FromMilliseconds(100)).Advance(TimeSpan.FromSeconds(1)).Draw();
        MarkTop(w).Should().Be(60);
    });

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Room_that_comes_and_goes_at_any_moment_of_a_scroll_moves_nothing(int seed) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.IOS;
        var random = new Random(seed);
        for (int round = 0; round < 40; round++)
        {
            Node page = default;
            var room = Signal(0f);
            float rest = random.Next(3) switch { 0 => 100, 1 => 900, _ => 3000 };
            using var w = new TestWindow(() => page = Div().SizeFull().FlexCol().OverflowYScroll().AlwaysStretches().Pt(() => room.Value)
                .Children(Div().H(20).FlexNone().Bg(Mark), Div().H(rest).FlexNone()));
            float? finger = null;
            for (int step = 0; step < 25; step++)
            {
                w.Draw();
                switch (random.Next(5))
                {
                    case 0 when finger is null:
                        finger = 400;
                        w.TouchDown(1, new Point(300, 400));
                        break;
                    case 0:
                        finger = null;
                        w.TouchUp(1);
                        break;
                    case 1 or 2 when finger is { } y:
                        finger = Math.Clamp(y + random.Next(-160, 200), 20, 780);
                        w.TouchMove(1, new Point(300, finger.Value));
                        break;
                    case 3:
                        w.Advance(TimeSpan.FromMilliseconds(random.Next(8, 120)));
                        break;
                    case 4:
                        float was = MarkTop(w), past = page.ScrollState().Past.Y, now = random.Next(4) * 40, by = now - room.Peek();
                        bool fits = past <= 0 && page.ScrollOffset.Y + past + by <= Math.Max(0, 20 + rest + now - 800);
                        page.KeepShown(by);
                        room.Value = now;
                        w.Draw();
                        if (fits && !float.IsNaN(was))
                        {
                            MarkTop(w).Should().BeApproximately(was, 1, "round {0}, step {1}: {2} of room, {3} past", round, step, by, past);
                        }

                        break;
                }
            }
        }
    });

    [Fact]
    public void A_finger_that_catches_a_view_on_its_way_back_pulls_it() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.IOS;
        Node page = default;
        using var w = new TestWindow(() => Page(out page));
        var by = new List<PointerKind?>();
        Effect(() => by.Add(page.ScrollState().PulledBy));
        w.TouchDown(1, new Point(300, 100)).TouchMove(1, new Point(300, 300)).TouchUp(1).Advance(TimeSpan.FromMilliseconds(16)).Draw();
        by[^1].Should().BeNull();
        w.TouchDown(1, new Point(300, 100)).Draw();
        by[^1].Should().Be(PointerKind.Touch);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_view_that_always_stretches_gives_way_though_all_it_holds_fits(bool elastic) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = TestWindow.Conventions with { ElasticScroll = elastic };
        Node view = default;
        int panned = 0;
        using var w = new TestWindow(() => Div().SizeFull().Child(view = Div().SizeFull().OverflowYScroll().Child(Div().H(20).Bg(Mark))));
        void Pull(float to, float x = 0) => w.TouchDown(1, new Point(300, 200)).TouchMove(1, new Point(300 + x / 2, 200 + to / 2)).TouchMove(1, new Point(300 + x, 200 + to)).Draw();
        Pull(100);
        MarkTop(w).Should().Be(0, "it has nothing to scroll");
        w.TouchUp(1);

        view.AlwaysStretches();
        Pull(100);
        MarkTop(w).Should().BeInRange(elastic ? 30 : 0, elastic ? 70 : 0);
        w.TouchUp(1).Advance(TimeSpan.FromSeconds(1)).Draw();
        MarkTop(w).Should().Be(0);
        Pull(0, 100);
        MarkTop(w).Should().Be(0, "it only goes the way it scrolls");
        w.TouchUp(1);

        view.Parent.OnPan(e =>
        {
            panned += e.Phase == PanPhase.Changed ? 1 : 0;
            return true;
        });
        w.Draw();
        Pull(100);
        (MarkTop(w), panned > 0).Should().Be((0, true), "a node that wants the drag has it first");
        w.TouchUp(1);
    });

    [Fact]
    public void A_mouse_that_drags_a_view_past_its_end_doesnt_stretch_it() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = TestWindow.Conventions with { ElasticScroll = true };
        Node page = default;
        using var w = new TestWindow(() => Page(out page, Div().H(20).FlexNone().Bg(Mark)));
        w.Press(new Point(300, 100)).Hover(new Point(300, 200));
        MarkTop(w).Should().Be(0);
        w.Release();
    });

    [Fact]
    public void A_view_let_go_coasts_as_far_as_the_platforms_do_and_bounces_at_its_end() => TestWindow.Run(() =>
    {
        float Coasts(PlatformConventions conventions, bool finger)
        {
            PlatformConventions.Current = conventions;
            Node page = default;
            using var w = new TestWindow(() => Page(out page));
            var at = new Point(300, 700);
            if (finger)
            {
                w.TouchDown(1, at);
                Slide(w, 1, at, -10);
                w.TouchUp(1);
            }
            else
            {
                w.Press(at);
                for (int i = 0; i < 8; i++)
                {
                    w.Advance(Step).Hover(at += new Point(0, -10));
                }

                w.Release();
            }

            return w.Advance(TimeSpan.FromSeconds(6)) is not null ? page.ScrollOffset.Y - 80 : 0;
        }

        Coasts(PlatformConventions.IOS, finger: true).Should().BeApproximately((1000 - 20) * 0.4995f, 15, "UIScrollView's normal rate");
        Coasts(PlatformConventions.IOS, finger: false).Should().BeApproximately((1000 - 20) * 0.325f, 15);
        Coasts(PlatformConventions.Windows, finger: true).Should().BeApproximately((1000 - 20) * 0.325f, 15);

        PlatformConventions.Current = PlatformConventions.IOS;
        Node page = default;
        using var w = new TestWindow(() => Page(out page, Div().H(20).FlexNone().Bg(Mark)));
        page.ScrollOffset = new Point(0, 150);
        w.Draw().TouchDown(1, new Point(300, 100));
        Slide(w, 1, new Point(300, 100), 10);
        w.TouchUp(1);
        float furthest = 0;
        for (int i = 0; i < 40; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(16));
            furthest = MathF.Max(furthest, float.IsNaN(MarkTop(w)) ? 0 : MarkTop(w));
        }

        page.ScrollOffset.Y.Should().Be(0);
        furthest.Should().BeInRange(5, 100, "it goes on past the end for a moment");
        w.Advance(TimeSpan.FromSeconds(1));
        MarkTop(w).Should().Be(0);
    });

    [Fact]
    public void A_finger_landing_on_a_view_that_coasts_stops_it_and_clicks_nothing() => TestWindow.Run(() =>
    {
        int clicks = 0, holds = 0;
        Node page = default;
        using var w = new TestWindow(() => Page(out page, Div().H(2900).FlexNone().OnClick(_ => clicks++).OnLongPress(_ => { holds++; return true; })));
        w.TouchDown(1, new Point(300, 700));
        Slide(w, 1, new Point(300, 700), -20);
        w.TouchUp(1).Advance(TimeSpan.FromMilliseconds(100)).TouchDown(1, new Point(300, 500));
        float at = page.ScrollOffset.Y;
        at.Should().BeGreaterThan(200);
        w.Advance(TimeSpan.FromSeconds(1));
        page.ScrollOffset.Y.Should().Be(at);
        w.TouchUp(1);
        (clicks, holds).Should().Be((0, 0));

        w.TouchDown(1, new Point(300, 500));
        Slide(w, 1, new Point(300, 500), -20);
        w.TouchUp(1).Advance(TimeSpan.FromMilliseconds(100)).TouchDown(1, new Point(300, 500));
        at = page.ScrollOffset.Y;
        w.TouchMove(1, new Point(300, 460));
        page.ScrollOffset.Y.Should().Be(at + 40, "and takes it on from there");
        w.TouchUp(1);
        w.TouchDown(1, new Point(300, 500)).TouchUp(1);
        clicks.Should().Be(1);
    });

    [Fact]
    public void A_finger_catches_a_view_as_it_springs_back() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.IOS;
        int clicks = 0;
        Node page = default;
        using var w = new TestWindow(() => Page(out page, Div().H(20).FlexNone().Bg(Mark), Div().H(2000).FlexNone().OnClick(_ => clicks++)));
        w.TouchDown(1, new Point(300, 100)).TouchMove(1, new Point(300, 300)).TouchUp(1).Advance(TimeSpan.FromMilliseconds(50));
        w.TouchDown(1, new Point(300, 400));
        float caught = MarkTop(w);
        caught.Should().BeGreaterThan(5);
        w.Advance(TimeSpan.FromSeconds(1));
        MarkTop(w).Should().Be(caught);
        w.TouchMove(1, new Point(300, 420));
        MarkTop(w).Should().BeGreaterThan(caught);
        w.TouchUp(1).Advance(TimeSpan.FromSeconds(1));
        MarkTop(w).Should().Be(0);
        clicks.Should().Be(0);
    });

    /// <summary>Flings a view that holds a mark at its top to that end, and waits until it shows stretched.</summary>
    static float Bounce(TestWindow w, Node page)
    {
        page.ScrollOffset = new Point(0, 150);
        w.Draw().TouchDown(1, new Point(300, 100));
        Slide(w, 1, new Point(300, 100), 10);
        w.TouchUp(1);
        for (int i = 0; i < 40 && !(MarkTop(w) > 5); i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(16));
        }

        return MarkTop(w);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_view_caught_as_it_bounces_goes_on_back_when_what_is_around_it_has_the_drag(bool canceled) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.IOS;
        var phases = new List<PanPhase>();
        Node page = default;
        using var w = new TestWindow(() => Div().SizeFull().OnPan(e => { phases.Add(e.Phase); return true; }, Orientation.Vertical)
            .Child(Page(out page, Div().H(20).FlexNone().Bg(Mark))));
        Bounce(w, page).Should().BeGreaterThan(5);
        w.TouchDown(1, new Point(300, 300)).TouchMove(1, new Point(300, 340));
        phases.Should().Equal(PanPhase.Began);
        w.TouchUp(1, canceled).Advance(TimeSpan.FromSeconds(1));
        MarkTop(w).Should().Be(0);
        w.Window.HoldsStretched.Should().BeFalse();
    });

    [Fact]
    public void A_view_rebuilt_while_a_finger_pulls_it_shows_where_it_is() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.IOS;
        var version = Signal(0);
        Node page = default;
        using var w = new TestWindow(() => Div().SizeFull()
            .Show(() => version.Value % 2 == 0, () => Page(out page, Div().H(20).FlexNone().Bg(Mark)), () => Page(out page, Div().H(20).FlexNone().Bg(Mark))));
        w.TouchDown(1, new Point(300, 100)).TouchMove(1, new Point(300, 200));
        MarkTop(w).Should().BeGreaterThan(5);
        for (int i = 0; i < 6; i++)
        {
            version.Value++;
            w.Draw();
            MarkTop(w).Should().Be(0, "nobody pulls the new one");
            if (i == 1)
            {
                w.TouchUp(1);
                w.Window.HoldsStretched.Should().BeFalse();
            }
        }

        w.TouchDown(1, new Point(300, 100)).TouchMove(1, new Point(300, 200)).TouchUp(1).Advance(TimeSpan.FromSeconds(1));
        MarkTop(w).Should().Be(0, "it springs back as any other");
    });

    [Fact]
    public void A_second_finger_takes_a_caught_view_on_from_where_it_shows() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.IOS;
        Node page = default;
        using var w = new TestWindow(() => Page(out page, Div().H(20).FlexNone().Bg(Mark)));
        w.TouchDown(1, new Point(300, 100)).TouchMove(1, new Point(300, 300)).TouchUp(1).Advance(TimeSpan.FromMilliseconds(50));
        w.TouchDown(1, new Point(300, 400));
        float caught = MarkTop(w);
        caught.Should().BeGreaterThan(20);
        w.TouchDown(2, new Point(500, 400)).TouchMove(2, new Point(500, 410));
        MarkTop(w).Should().BeGreaterThan(caught).And.BeLessThan(caught + 10);
        w.TouchUp(1);
        MarkTop(w).Should().BeGreaterThan(caught, "the second finger has it now");
        w.TouchUp(2).Advance(TimeSpan.FromSeconds(1));
        MarkTop(w).Should().Be(0);
    });

    [Fact]
    public void Fingers_that_leave_a_scroll_to_pinch_leave_the_view_where_it_is_and_the_rest_scroll_on() => TestWindow.Run(() =>
    {
        int pinches = 0;
        Node page = default;
        using var w = new TestWindow(() => Page(out page, Div().H(300).FlexNone(), Div().H(500).FlexNone().OnPinch(_ => { pinches++; return true; })));
        w.TouchDown(1, new Point(300, 250)).TouchMove(1, new Point(300, 200));
        page.ScrollOffset.Y.Should().Be(50);
        w.TouchDown(2, new Point(300, 400)).TouchDown(3, new Point(400, 400)).TouchMove(2, new Point(280, 400)).TouchMove(3, new Point(420, 400));
        pinches.Should().BeGreaterThan(0);
        w.TouchMove(1, new Point(300, 190));
        page.ScrollOffset.Y.Should().Be(60);
        w.TouchUp(1).TouchUp(2).TouchUp(3).Advance(TimeSpan.FromSeconds(2));

        page.ScrollOffset = default;
        pinches = 0;
        w.Draw().TouchDown(1, new Point(300, 500)).TouchMove(1, new Point(300, 450)).TouchDown(2, new Point(400, 100)).TouchDown(3, new Point(400, 450));
        page.ScrollOffset.Y.Should().Be(50);
        w.TouchMove(1, new Point(280, 450)).TouchMove(3, new Point(420, 450));
        pinches.Should().BeGreaterThan(0);
        page.ScrollOffset.Y.Should().Be(50);
        w.TouchMove(2, new Point(400, 90));
        page.ScrollOffset.Y.Should().Be(60, "the finger left has the scroll that another began");
        w.TouchUp(1).TouchUp(2).TouchUp(3);
    });

    [Fact]
    public void A_scrollbar_the_mouse_holds_doesnt_follow_a_finger() => TestWindow.Run(() =>
    {
        Node view = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(
            view = Div().W(200).H(100).OverflowYScroll().Child(Div().H(1000).FlexNone()), Div().Size(400)));
        w.Wheel(By(view, 0, 0), 10);
        w.Press(By(view, 94, -40)).Hover(By(view, 94, 0));
        float at = view.ScrollOffset.Y;
        at.Should().BeGreaterThan(100);
        w.TouchDown(1, new Point(400, 300)).TouchMove(1, new Point(400, 350));
        view.ScrollOffset.Y.Should().Be(at);
        w.Hover(By(view, 94, 10));
        view.ScrollOffset.Y.Should().BeGreaterThan(at);
        w.TouchUp(1).Release();
    });

    [Fact]
    public void A_handler_that_throws_as_the_window_loses_focus_leaves_no_other_finger_pressing() => TestWindow.Run(() =>
    {
        int clicks = 0;
        Node a = default, b = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(
            a = Div().Size(100).Active(static s => s.Opacity(0.5f)).OnMouseUp(static _ => throw new InvalidOperationException("Up.")),
            b = Div().Size(100).Active(static s => s.Opacity(0.5f)).OnClick(_ => clicks++)));
        w.TouchDown(1, a).TouchDown(2, b);
        var blur = () => w.Window.Dispatch(new WindowFocusEvent(false));
        blur.Should().Throw<InvalidOperationException>().WithMessage("Up.");
        (a.States & NodeStates.Active, b.States & NodeStates.Active).Should().Be((default(NodeStates), default(NodeStates)));
        w.TouchUp(1).TouchUp(2);
        clicks.Should().Be(0);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_finger_whose_drag_was_canceled_does_nothing_to_what_another_carries_next(bool canceled) => TestWindow.Run(() =>
    {
        var dropped = new List<string>();
        Node a = default, b = default, target = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(
            a = Div().Size(100).Draggable(static () => "a"), b = Div().Size(100).Draggable(static () => "b"),
            target = Div().Size(100).OnDrop<string>((what, _) => dropped.Add(what))));
        w.TouchDown(1, a).TouchMove(1, By(a, 0, 30));
        w.Window.CancelDrag();
        w.TouchDown(2, b).TouchMove(2, By(b, 0, 30));
        w.Window.DragPayload.Should().Be("b");
        w.TouchMove(1, target);
        w.Window.DropTarget.IsAlive.Should().BeFalse("b isn't over it");
        w.TouchUp(1, canceled);
        w.Window.DragPayload.Should().Be("b");
        dropped.Should().BeEmpty();
        w.TouchMove(2, target).TouchUp(2);
        dropped.Should().Equal("b");
    });

    [Fact]
    public void A_speed_is_measured_from_when_the_moves_happened() => TestWindow.Run(() =>
    {
        float Coasts(bool said)
        {
            Node page = default;
            using var w = new TestWindow(() => Page(out page));
            var d = w.Dispatcher;
            var at = new Point(300, 700);
            w.TouchDown(1, at);
            long start = d.Now;
            for (int i = 1; i <= 8; i++)
            {
                if (i % 4 == 0)
                {
                    w.Advance(TimeSpan.FromMilliseconds(40));
                }

                using var _ = InputTime.At(said ? start + i * Dispatcher.Ticks(Step) : 0);
                w.Window.Dispatch(new MouseMoveEvent(at += new Point(0, -10), Modifiers.None, PointerKind.Touch) { PointerId = 1 });
            }

            using (InputTime.At(said ? start + 8 * Dispatcher.Ticks(Step) : 0))
            {
                w.TouchMove(1, at).TouchUp(1);
            }

            InputTime.Now.Should().Be(0);
            w.Advance(TimeSpan.FromSeconds(6));
            return page.ScrollOffset.Y - 80;
        }

        Coasts(said: true).Should().BeApproximately((1000 - 20) * PlatformConventions.Current.TouchFlingSeconds, 15);
        Coasts(said: false).Should().NotBeInRange(280, 340, "four moves came at once, then four more");
    });

    [Fact]
    public void Taps_soon_and_near_count_up_and_anything_else_starts_again()
    {
        static long At(int ms) => 1_000_000 + Dispatcher.Ticks(TimeSpan.FromMilliseconds(ms));
        Point p = new(100, 100), near = new(120, 90), far = new(150, 100);

        var taps = new TapCounter();
        taps.Down(1, p, At(0)).Should().Be(1);
        taps.Up(1, p, At(60));
        taps.Down(1, near, At(300)).Should().Be(2);
        taps.Up(1, near, At(360));
        taps.Down(2, near, At(600)).Should().Be(3, "whichever finger it is");
        taps.Up(2, near, At(660));
        taps.Down(1, far + new Point(20, 0), At(700)).Should().Be(1, "too far");
        taps.Up(1, far + new Point(20, 0), At(760));
        taps.Down(1, far, At(1200)).Should().Be(1, "too late");

        taps.Up(1, far + new Point(0, 30), At(1260));
        taps.Down(1, far, At(1300)).Should().Be(1, "the one before dragged");
        taps.Up(1, far, At(1310), canceled: true);
        taps.Down(1, far, At(1320)).Should().Be(1, "the one before was taken back");

        taps.Down(2, far, At(1330)).Should().Be(1, "two at once are no double tap");
        taps.Up(1, far, At(1340));
        taps.Up(2, far, At(1350));
        taps.Down(1, far, At(1360)).Should().Be(1);
        taps.Up(1, far, At(1370));
        taps.Down(1, far, At(1380)).Should().Be(2);
    }

    sealed class Spy
    {
        public Node Node;
        public string Name = "";
        public readonly int[] Down = new int[5];
        public int Pan = -1, Clicks;
        public bool Pinching;
    }

    public static TheoryData<int> Seeds() => FuzzSeeds.Range(16);

    /// <summary>
    /// Random nests of nodes that pan, scroll, pinch, can be picked up, click and take long presses, under three fingers and
    /// a mouse that come, move and go as they like, touches taken back, nodes disabled and the window losing focus.
    /// </summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void However_many_pointers_press_each_press_ends_once_and_each_drag_is_heard_out(int seed) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = seed % 2 == 0 ? PlatformConventions.IOS : PlatformConventions.Windows;
        var rng = new Random(seed);
        var spies = new List<Spy>();
        var off = new List<Signal<bool>>();
        string log = "";

        Node Nest(int depth)
        {
            var spy = new Spy { Name = $"n{spies.Count}" };
            spies.Add(spy);
            var disabled = Signal(false);
            off.Add(disabled);
            int size = 120 + 60 * depth;
            var n = spy.Node = Div().Size(size).FlexNone().Disabled(() => disabled.Value).Active(static s => s.Opacity(0.9f))
                .OnMouseDown(e => (++spy.Down[e.PointerId]).Should().Be(1, $"{spy.Name}:{log}"))
                .OnMouseUp(e => (--spy.Down[e.PointerId]).Should().Be(0, $"{spy.Name}:{log}"));
            Orientation? along = rng.Next(3) switch { 0 => null, 1 => Orientation.Horizontal, _ => Orientation.Vertical };
            int kind = rng.Next(6);
            if (kind is 0 or 1)
            {
                n.OnPan(
                    e =>
                    {
                        if (e.Phase == PanPhase.Began)
                        {
                            spy.Pan.Should().Be(-1, log);
                            spy.Pan = rng.Next(3) == 0 ? -1 : e.PointerId;
                            return spy.Pan >= 0;
                        }

                        spy.Pan.Should().Be(e.PointerId, log);
                        spy.Pan = e.Phase == PanPhase.Changed ? spy.Pan : -1;
                        return true;
                    },
                    along);
            }
            else if (kind is 2 or 3)
            {
                n.DragScroll();
                n = along switch { Orientation.Horizontal => n.OverflowXScroll(), Orientation.Vertical => n.OverflowYScroll(), _ => n.OverflowScroll() };
            }
            else if (kind == 4)
            {
                n.Draggable(() => spy.Name);
            }

            if (rng.Next(2) == 0)
            {
                n.OnPinch(e =>
                {
                    spy.Pinching.Should().Be(e.Phase != PinchPhase.Began, log);
                    spy.Pinching = e.Phase == PinchPhase.Changed || e.Phase == PinchPhase.Began && rng.Next(3) > 0;
                    return spy.Pinching;
                });
            }

            if (rng.Next(3) == 0)
            {
                n.OnClick(_ => spy.Clicks++);
            }

            if (rng.Next(4) == 0)
            {
                bool takes = rng.Next(2) == 0;
                n.OnLongPress(_ => takes);
            }

            var inner = depth > 0 ? Nest(depth - 1) : default;
            if (kind is 2 or 3)
            {
                n.Child(Div().Size(size * 2).FlexNone().Children(inner.IsAlive ? [inner] : []));
            }
            else if (inner.IsAlive)
            {
                n.Child(inner);
            }

            return n;
        }

        using var w = new TestWindow(() => Div().SizeFull().Child(Nest(4)), new Size(500, 500));
        var at = new Point?[4];
        int downs = 0;
        for (int step = 0; step < FuzzSeeds.Steps(1200); step++)
        {
            byte id = (byte)rng.Next(4);
            var kind = id == 0 ? PointerKind.Mouse : PointerKind.Touch;
            var to = at[id] is { } was && rng.Next(5) > 0 ? was + new Point(rng.Next(-9, 10), rng.Next(-9, 10)) : new Point(rng.Next(420), rng.Next(420));
            switch (rng.Next(12))
            {
                case 0 or 1 or 2 when at[id] is null:
                    log += $"\ndown {id} {to}";
                    w.Window.Dispatch(new MouseDownEvent(to, MouseButton.Left, Modifiers.None, 1, kind) { PointerId = id });
                    at[id] = to;
                    downs++;
                    break;
                case 3 or 4 when at[id] is { } lifts:
                    bool canceled = id > 0 && rng.Next(4) == 0;
                    log += $"\nup {id} {canceled}";
                    w.Window.Dispatch(new MouseUpEvent(lifts, MouseButton.Left, Modifiers.None, kind) { PointerId = id, IsCanceled = canceled });
                    at[id] = null;
                    foreach (var s in spies)
                    {
                        s.Down[id].Should().Be(0, $"{s.Name}:{log}");
                        s.Pan.Should().NotBe(id, $"{s.Name}:{log}");
                    }

                    break;
                case 5:
                    log += "\nwait";
                    w.Advance(TimeSpan.FromMilliseconds(rng.Next(400)));
                    break;
                case 6 when rng.Next(12) == 0:
                    log += "\nblur";
                    w.Window.Dispatch(new WindowFocusEvent(false));
                    w.Window.Dispatch(new WindowFocusEvent(true));
                    Array.Clear(at);
                    break;
                case 7 when rng.Next(4) == 0 && !spies.Exists(static s => s.Pinching):
                    int i = rng.Next(off.Count);
                    off[i].Value = !off[i].Peek();
                    log += $"\ndisable {i} {off[i].Peek()}";
                    break;
                default:
                    if (at[id] is null && id > 0)
                    {
                        break;
                    }

                    log += $"\nmove {id} {to}";
                    w.Window.Dispatch(new MouseMoveEvent(to, Modifiers.None, kind) { PointerId = id });
                    at[id] = at[id] is null ? null : to;
                    break;
            }

            w.Draw();
            spies.Count(static s => s.Pinching).Should().BeLessThan(2, log);
            if (Array.TrueForAll(at, static p => p is null))
            {
                foreach (var s in spies)
                {
                    s.Down.Should().AllBeEquivalentTo(0, $"{s.Name}:{log}");
                    (s.Pan, s.Pinching, s.Node.States & NodeStates.Active).Should().Be((-1, false, default(NodeStates)), $"{s.Name}:{log}");
                }

                (w.Window.IsDragging, w.Window.HoldsStretched).Should().Be((false, false), log);
                log = "";
            }
        }

        downs.Should().BeGreaterThan(50);
    });
}
