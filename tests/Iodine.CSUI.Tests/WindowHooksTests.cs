using Iodine.CSUI;
using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// What popups build on: boxes placed in the window whatever holds them, where a node is drawn as a signal, input heard
/// from anywhere in the window, a description taken from other text, nodes the pointer passes through, and changes told
/// to skip their transitions.
/// </summary>
public class WindowHooksTests
{
    static readonly Size Window = new(400, 300);

    // ---------------------------------------------------------------- fixed boxes

    [Fact]
    public void A_fixed_box_sits_at_its_insets_in_the_window_whatever_holds_or_scrolls_it() => TestWindow.Run(() =>
    {
        int clicks = 0;
        Node scroll = default, pinned = default, after = default, corner = default;
        using var w = new TestWindow(() => Div().SizeFull().P(20).Children(
            scroll = Div().W(200).H(100).OverflowYScroll().Children(
                Div().H(30).FlexNone(),
                pinned = Div().Fixed().Top(40).Left(150).W(30).H(20).OnClick(_ => clicks++),
                after = Div().H(500).FlexNone()),
            corner = Div().Fixed().Right(10).Bottom(10).W(20).H(20)), Window);
        Assert.Equal(new Point(150, 40), pinned.WindowPosition);
        Assert.Equal(new Point(20, 50), after.WindowPosition);           // it takes no room among its siblings
        Assert.Equal(new Point(370, 270), corner.WindowPosition);        // from the window's far edges

        w.Wheel(scroll, 60);
        Assert.Equal(new Point(20, -10), after.WindowPosition);
        Assert.Equal(new Point(150, 40), pinned.WindowPosition);         // the view scrolled; it didn't move
        w.Click(new Point(160, 50));
        Assert.Equal(1, clicks);
    });

    [Fact]
    public void A_fixed_box_inside_another_is_read_out_where_it_is_drawn_after_the_outer_moves() => TestWindow.Run(() =>
    {
        var at = Signal(new Point(20, 20));
        Node inner = default;
        using var w = new TestWindow(() =>
        {
            var outer = Div().Fixed().W(100).H(100).Role(Role.Group).Label("Outer");
            outer.Bind(() => at.Value, (n, p) => { n.StyleRef.Inset.Left = p.X; n.StyleRef.Inset.Top = p.Y; });
            return Div().SizeFull().Child(outer.Child(inner = Div().Fixed().Top(200).Left(220).W(40).H(20).Label("Inner")
                .OnClick(_ => { })));
        }, Window);
        Assert.Equal(new Bounds(220, 200, 40, 20), w.Get(Role.Button, "Inner").Bounds);
        at.Value = new Point(60, 70);
        w.Draw();
        Assert.Equal(new Bounds(60, 70, 100, 100), w.Get(Role.Group, "Outer").Bounds);
        Assert.Equal(new Bounds(220, 200, 40, 20), w.Get(Role.Button, "Inner").Bounds);
        Assert.Equal(new Point(220, 200), inner.WindowPosition);
    });

    [Fact]
    public void A_box_made_fixed_after_it_was_drawn_is_drawn_and_pressed_where_the_window_puts_it() => TestWindow.Run(() =>
    {
        var pinned = Signal(false);
        int clicks = 0;
        Node box = default;
        using var w = new TestWindow(() =>
        {
            box = Div().Top(40).Left(150).W(30).H(20).OnClick(_ => clicks++);
            box.Bind(() => pinned.Value, (n, on) => n.StyleRef.Position = on ? Position.Fixed : Position.Relative);
            return Div().SizeFull().P(20).Child(Div().W(300).H(200).Child(box));   // held 20 px in from the window
        }, Window);
        Assert.Equal(new Point(20, 20), box.WindowPosition);
        pinned.Value = true;
        w.Draw();
        Assert.Equal(new Point(150, 40), box.WindowPosition);
        w.Click(new Point(155, 45));                                     // drawn, and so hit, where it is now
        Assert.Equal(1, clicks);
        pinned.Value = false;
        w.Draw();
        Assert.Equal(new Point(20, 20), box.WindowPosition);
        w.Click(new Point(25, 25));
        Assert.Equal(2, clicks);
    });

    [Fact]
    public void Fixed_boxes_in_two_windows_of_one_store_keep_to_their_own_window() => TestWindow.Run(() =>
    {
        var wide = Signal(10f);
        Node a = default, b = default;
        Node App(out Node corner) => Div().SizeFull().Children(
            Div().H(10).Bind(() => wide.Value, (n, x) => n.StyleRef.Width = x),
            corner = Div().Fixed().Right(10).Bottom(10).W(20).H(20));
        using var small = new TestWindow(() => App(out a), new Size(400, 300));
        using var large = new TestWindow(() => App(out b), new Size(800, 600));
        for (int i = 0; i < 3; i++)
        {
            wide.Value += 10;   // both windows lay out again, one after the other
            small.Draw();
            large.Draw();
            Assert.Equal(new Point(370, 270), a.WindowPosition);
            Assert.Equal(new Point(770, 570), b.WindowPosition);
        }
    });

    // ---------------------------------------------------------------- where a node is drawn

    [Fact]
    public void A_binding_reading_where_a_node_is_drawn_runs_again_when_its_view_scrolls() => TestWindow.Run(() =>
    {
        var seen = new List<WindowBounds>();
        Node scroll = default, item = default;
        using var w = new TestWindow(() => Div().SizeFull().P(20).Child(
            scroll = Div().W(200).H(100).OverflowYScroll().Children(
                Div().H(60).FlexNone(), item = Div().H(40).FlexNone(), Div().H(400).FlexNone())), Window);
        item.Bind(() => item.WindowBounds(), (_, b) => seen.Add(b));
        w.Draw();
        Assert.Equal(new WindowBounds(new Bounds(20, 80, 200, 40), new Bounds(20, 20, 200, 100), Window), seen[^1]);
        Assert.False(seen[^1].IsHidden);

        w.Wheel(scroll, 50);
        Assert.Equal(new Bounds(20, 30, 200, 40), seen[^1].Box);       // in the frame that scrolled, before paint
        Assert.Equal(new Point(20, 30), item.WindowPosition);
        w.Wheel(scroll, 100);
        Assert.True(seen[^1].IsHidden);                                  // scrolled out of its view
    });

    // ---------------------------------------------------------------- input from anywhere

    [Fact]
    public void Window_pointer_handlers_hear_every_press_after_the_nodes_under_it_newest_first() => TestWindow.Run(() =>
    {
        var heard = new List<string>();
        int clicks = 0;
        var on = Signal(true);
        Node button = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(
            button = Div().W(100).H(100).OnClick(_ => clicks++),
            Div().W(10).H(10).OnWindowPointer(e =>
            {
                if (e.Phase != PointerPhase.Move) heard.Add($"old {e.Phase} {(e.Target == button ? "button" : "other")} {clicks}");
            }),
            Div().Show(() => on.Value, () => Div().W(10).H(10).OnWindowPointer(e =>
            {
                if (e.Phase != PointerPhase.Move) heard.Add($"new {e.Phase}");
            }))), Window);
        w.Click(button);
        Assert.Equal(["new Down", "old Down button 0", "new Up", "old Up button 1"], heard);

        heard.Clear();
        on.Value = false;
        w.Draw().Click(new Point(300, 200));
        Assert.Equal(["old Down other 1", "old Up other 1"], heard);     // a handler goes with its node

        heard.Clear();
        w.Window.Dispatch(new PointerLeaveEvent());
        Assert.Equal(["old Leave other 1"], heard);
    });

    [Fact]
    public void Window_key_handlers_hear_keys_nothing_took_newest_first_until_one_takes_it() => TestWindow.Run(() =>
    {
        var heard = new List<string>();
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().Children(
            field = Div().W(50).H(20).Focusable().OnKeyDown(k => k.Key == Key.A),
            Div().OnWindowKeyDown(k => { heard.Add($"old {k.Key}"); return true; })
                .OnWindowKeyDown(k => { heard.Add($"new {k.Key}"); return k.Key == Key.Escape; })), Window);
        field.Focus();
        w.Draw();
        w.Key(Key.A).Key(Key.Escape).Key(Key.B);
        Assert.Equal(["new Escape", "new B", "old B"], heard);
    });

    [Fact]
    public void Window_focus_handlers_hear_where_focus_went_and_whether_the_keyboard_moved_it() => TestWindow.Run(() =>
    {
        var heard = new List<string>();
        Node a = default, box = default, inner = default, plain = default;
        using var w = new TestWindow(() => Div().SizeFull().Children(
            a = Div().W(50).H(20).Focusable().Label("A"),
            box = Div().Children(plain = Div().W(10).H(10), inner = Div().W(50).H(20).Focusable().Label("Inner")),
            Div().OnWindowFocus(n => heard.Add($"{(n == a ? "a" : n == inner ? "inner" : "?")} {n.IsFocusVisible()}"))), Window);
        w.Click(a);
        w.Tab();
        Assert.Equal(["a False", "inner True"], heard);

        Assert.True(box.Contains(inner));
        Assert.True(box.Contains(box));
        Assert.False(box.Contains(a));
        Assert.False(plain.FocusFirst());                                // nothing to focus in it
        w.Click(a);
        Assert.True(box.FocusFirst());
        Assert.Equal(inner, a.FocusedInWindow());
        Assert.True(a.IsInWindow());
        Assert.False(Div().IsInWindow());                                // built, never attached
    });

    // ---------------------------------------------------------------- described by, passing the pointer

    [Fact]
    public void A_node_described_by_other_text_reads_it_and_follows_it() => TestWindow.Run(() =>
    {
        var text = Signal("Anyone with the link can view it.");
        using var w = new TestWindow(() =>
        {
            Node desc;
            return Div().SizeFull().Child(Div().Role(Role.Dialog).Label("Share").Description("ignored")
                .Child(desc = Text(() => text.Value)).DescribedBy(desc));
        }, Window);
        Assert.Equal("Anyone with the link can view it.", w.Get(Role.Dialog, "Share").Description);
        text.Value = "Only you can view it.";
        w.Draw();
        Assert.Equal("Only you can view it.", w.Get(Role.Dialog, "Share").Description);
    });

    [Fact]
    public void The_pointer_passes_through_a_node_and_the_overlays_it_holds_while_it_says_so() => TestWindow.Run(() =>
    {
        int under = 0, over = 0;
        var pass = Signal(true);
        using var w = new TestWindow(() => Div().SizeFull().Children(
            Div().W(100).H(100).OnClick(_ => under++),
            Div().Absolute().Top(0).Left(0).W(100).H(100).PointerPassThrough(() => pass.Value).OnClick(_ => over++)
                .Child(Div().W(50).H(50).Overlay().OnClick(_ => over++))), Window);
        w.Click(new Point(20, 20)).Click(new Point(80, 80));
        Assert.Equal((2, 0), (under, over));
        pass.Value = false;
        w.Draw().Click(new Point(20, 20)).Click(new Point(80, 80));
        Assert.Equal(2, under);
        Assert.True(over >= 2);
    });

    // ---------------------------------------------------------------- instant

    [Fact]
    public void A_node_holding_instant_jumps_where_it_would_have_moved() => TestWindow.Run(() =>
    {
        var open = Signal(true);
        var instant = Signal(false);
        Node box = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(box = Div().W(100).H(100)
            .When(NodeStates.Open, s => s.H(200)).Transition(StyleProps.Height, 100, Easing.Linear)
            .State(NodeStates.Open | NodeStates.Instant,
                () => (open.Value ? NodeStates.Open : 0) | (instant.Value ? NodeStates.Instant : 0))), Window);
        w.Draw();
        Assert.Equal(200, box.Layout.Height);
        open.Value = false;
        w.Advance(TimeSpan.FromMilliseconds(50));
        Assert.InRange(box.Layout.Height, 101, 199);                     // moving
        using (Reactive.BatchScope())
        {
            open.Value = true;
            instant.Value = true;
        }
        w.Draw();
        Assert.Equal(200, box.Layout.Height);                            // there at once
    });

    // ---------------------------------------------------------------- what toasts build on

    [Fact]
    public void Next_tab_stop_says_where_Tab_would_go_round_the_ends_and_inside_a_modal_layer() => TestWindow.Run(() =>
    {
        Node a = default, b = default, c = default, skipped = default, loose = default;
        using var w = new TestWindow(() => Div().SizeFull().Children(
            a = Div().W(20).H(20).Focusable(),
            skipped = Div().W(20).H(20).Focusable().TabStop(false),
            b = Div().W(20).H(20).Focusable(),
            Div().Hidden(true).Child(Div().W(20).H(20).Focusable()),
            c = Div().W(20).H(20).Focusable()), Window);
        Assert.Equal(b, a.NextTabStop());
        Assert.Equal(a, c.NextTabStop());                                // round past the end
        Assert.Equal(c, a.NextTabStop(backward: true));
        Assert.Equal(b, skipped.NextTabStop());                          // from a node Tab passes over
        Assert.Equal(c, b.NextTabStop());                                // over the hidden one
        loose = Div().Focusable();
        Assert.False(loose.NextTabStop().IsAlive);                       // in no window
    });

    [Fact]
    public void Window_active_handlers_hear_the_window_come_and_go_once_each_way() => TestWindow.Run(() =>
    {
        var heard = new List<bool>();
        Node box = default;
        using var w = new TestWindow(() => box = Div().SizeFull().OnWindowActive(heard.Add), Window);
        Assert.True(box.IsWindowActive());
        w.Window.Dispatch(new WindowFocusEvent(false));
        w.Window.Dispatch(new WindowFocusEvent(false));
        Assert.False(box.IsWindowActive());
        w.Window.Dispatch(new WindowFocusEvent(true));
        Assert.Equal([false, true], heard);
    });

    [Fact]
    public void A_bound_hidden_takes_a_node_out_of_the_accessibility_tree_and_back_and_announce_reaches_its_window() => TestWindow.Run(() =>
    {
        var hidden = Signal(true);
        var said = new List<(string, LiveRegion)>();
        Node button = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(button = Div().W(40).H(20).Label("Close").OnClick(_ => { })
            .AccessibilityHidden(() => hidden.Value)), Window);
        w.Window.Announced += (m, p) => said.Add((m, p));
        Assert.Null(w.Query(Role.Button, "Close"));
        hidden.Value = false;
        Assert.NotNull(w.Query(Role.Button, "Close"));
        hidden.Value = true;
        Assert.Null(w.Query(Role.Button, "Close"));
        button.Announce("Saved");
        button.Announce("Lost", LiveRegion.Assertive);
        Assert.Equal([("Saved", LiveRegion.Polite), ("Lost", LiveRegion.Assertive)], said);
    });
}
