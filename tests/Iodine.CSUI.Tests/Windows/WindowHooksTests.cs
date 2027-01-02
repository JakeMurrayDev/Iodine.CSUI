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
        pinned.WindowPosition.Should().Be(new Point(150, 40));
        after.WindowPosition.Should().Be(new Point(20, 50));
        corner.WindowPosition.Should().Be(new Point(370, 270));

        w.Wheel(scroll, 60);
        after.WindowPosition.Should().Be(new Point(20, -10));
        pinned.WindowPosition.Should().Be(new Point(150, 40));
        w.Click(new Point(160, 50));
        clicks.Should().Be(1);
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
        w.Get(Role.Button, "Inner").Bounds.Should().Be(new Bounds(220, 200, 40, 20));
        at.Value = new Point(60, 70);
        w.Draw();
        w.Get(Role.Group, "Outer").Bounds.Should().Be(new Bounds(60, 70, 100, 100));
        w.Get(Role.Button, "Inner").Bounds.Should().Be(new Bounds(220, 200, 40, 20));
        inner.WindowPosition.Should().Be(new Point(220, 200));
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
            return Div().SizeFull().P(20).Child(Div().W(300).H(200).Child(box));
        }, Window);
        box.WindowPosition.Should().Be(new Point(20, 20));
        pinned.Value = true;
        w.Draw();
        box.WindowPosition.Should().Be(new Point(150, 40));
        w.Click(new Point(155, 45));
        clicks.Should().Be(1);
        pinned.Value = false;
        w.Draw();
        box.WindowPosition.Should().Be(new Point(20, 20));
        w.Click(new Point(25, 25));
        clicks.Should().Be(2);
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
            wide.Value += 10;
            small.Draw();
            large.Draw();
            a.WindowPosition.Should().Be(new Point(370, 270));
            b.WindowPosition.Should().Be(new Point(770, 570));
        }
    });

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
        seen[^1].Should().Be(new WindowBounds(new Bounds(20, 80, 200, 40), new Bounds(20, 20, 200, 100), Window));
        seen[^1].IsHidden.Should().BeFalse();

        w.Wheel(scroll, 50);
        seen[^1].Box.Should().Be(new Bounds(20, 30, 200, 40));
        item.WindowPosition.Should().Be(new Point(20, 30));
        w.Wheel(scroll, 100);
        seen[^1].IsHidden.Should().BeTrue();
    });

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
                if (e.Phase != PointerPhase.Move)
                {
                    heard.Add($"old {e.Phase} {(e.Target == button ? "button" : "other")} {clicks}");
                }
            }),
            Div().Show(() => on.Value, () => Div().W(10).H(10).OnWindowPointer(e =>
            {
                if (e.Phase != PointerPhase.Move)
                {
                    heard.Add($"new {e.Phase}");
                }
            }))), Window);
        w.Click(button);
        heard.Should().Equal(["new Down", "old Down button 0", "new Up", "old Up button 1"]);

        heard.Clear();
        on.Value = false;
        w.Draw().Click(new Point(300, 200));
        heard.Should().Equal(["old Down other 1", "old Up other 1"]);

        heard.Clear();
        w.Window.Dispatch(new PointerLeaveEvent());
        heard.Should().Equal(["old Leave other 1"]);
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
        heard.Should().Equal(["new Escape", "new B", "old B"]);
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
        heard.Should().Equal(["a False", "inner True"]);

        box.Contains(inner).Should().BeTrue();
        box.Contains(box).Should().BeTrue();
        box.Contains(a).Should().BeFalse();
        plain.FocusFirst().Should().BeFalse();
        w.Click(a);
        box.FocusFirst().Should().BeTrue();
        a.FocusedInWindow().Should().Be(inner);
        a.IsInWindow().Should().BeTrue();
        Div().IsInWindow().Should().BeFalse();
    });

    [Fact]
    public void A_node_that_loses_focus_as_it_goes_cannot_take_it_back_and_says_so() => TestWindow.Run(() =>
    {
        var shown = Signal(true);
        var could = new List<bool>();
        Node other = default, going = default;
        using var w = new TestWindow(() => Div().Children(
            other = Div().W(10).H(10).Focusable(),
            Div().Show(() => shown.Value, () => going = Div().W(10).H(10).Focusable().OnFocus(f =>
            {
                if (!f)
                {
                    could.Add(going.CanFocus);
                }
            }))), Window);
        going.Focus();
        other.Focus();
        going.Focus();
        shown.Value = false;
        w.Draw();
        could.Should().Equal(true, false);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_window_focus_handler_can_give_the_focus_of_a_node_that_went_to_another(bool gives) => TestWindow.Run(() =>
    {
        var editing = Signal(false);
        Node place = default, page = default;
        using var w = new TestWindow(() => page = Div().Focusable().Children(
            Div().W(10).H(10).Focusable(),
            place = Div().Show(() => editing.Value, static () => Div().W(10).H(10).Focusable().Label("Done"), static () => Div().W(10).H(10).Focusable().Label("Edit"))
                .OnWindowFocus(n =>
                {
                    if (gives && !n.IsAlive)
                    {
                        place.FocusFirst().Should().BeTrue("what came is there already");
                    }
                })), Window);
        place.FocusFirst();
        w.Draw();
        editing.Value = true;
        w.Draw();
        w.Draw();
        (w.Focused == page, place.Contains(w.Focused)).Should().Be((!gives, gives));
    });

    [Fact]
    public void What_holds_a_node_that_is_to_be_shown_hears_of_it_before_a_view_scrolls() => TestWindow.Run(() =>
    {
        var heard = new List<string>();
        Node view = default, first = default, last = default, other = default;
        string Name(Node n) => n == first ? "first" : n == last ? "last" : "?";
        var here = Signal(true);
        using var w = new TestWindow(() => Div().Children(
            Div().OnScrollIntoView(n => heard.Add($"outer {Name(n)}")).Show(() => here.Value, () =>
                view = Div().W(80).H(60).OverflowYScroll().OnScrollIntoView(n => heard.Add($"view {Name(n)} at {view.ScrollOffset.Y}")).Children(
                    first = Div().H(40).FlexNone().Focusable().Label("First"),
                    Div().H(300).FlexNone(),
                    last = Div().H(40).FlexNone().Focusable().Label("Last"))),
            other = Div().W(10).H(10).OnScrollIntoView(_ => heard.Add("other"))), Window);
        w.Key(Key.Tab);
        w.Key(Key.Tab);
        heard.Should().Equal("view first at 0", "outer first", "view last at 0", "outer last");
        view.ScrollOffset.Y.Should().Be(320);

        heard.Clear();
        first.ScrollIntoView();
        other.ScrollIntoView();
        last.ScrollIntoView();
        heard.Should().Equal("view first at 320", "outer first", "other", "view last at 320", "outer last");

        here.Value = false;
        w.Draw();
        other.ScrollIntoView();
        heard.Should().HaveCount(6);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_a_handler_asks_to_show_itself_isnt_told_to_it_again(bool throws) => TestWindow.Run(() =>
    {
        var heard = new List<string>();
        Node view = default, header = default, row = default;
        bool gives = throws;
        using var w = new TestWindow(() => Div().Children(
            Div().OnScrollIntoView(n => heard.Add(n == header ? "outer header" : "outer row")).Child(
                view = Div().W(80).H(60).OverflowYScroll().FlexCol().OnScrollIntoView(n =>
                {
                    heard.Add(n == header ? "view header" : "view row");
                    header.ScrollIntoView(ScrollAlign.Start);
                    if (gives)
                    {
                        gives = false;
                        throw new InvalidOperationException("the app's");
                    }
                }).Children(Div().H(300).FlexNone(), header = Div().H(20).FlexNone(), row = Div().H(20).FlexNone(), Div().H(300).FlexNone()))), Window);
        w.Draw();
        if (throws)
        {
            Action shows = () => { row.ScrollIntoView(); w.Draw(); };
            shows.Should().Throw<Exception>();
            heard.Clear();
        }

        row.ScrollIntoView();
        heard.Should().Equal("view row", "outer header", "outer row");
        w.Draw();
        view.ScrollOffset.Y.Should().Be(300);
    });

    [Fact]
    public void A_person_can_get_to_what_nothing_hides_shuts_out_or_makes_inert() => TestWindow.Run(() =>
    {
        var (hidden, inert, disabled, dialog) = (Signal(false), Signal(false), Signal(false), Signal(false));
        Node box = default, inside = default;
        using var w = new TestWindow(() => Div().Children(
            Div().Hidden(() => hidden.Value).Child(Div().Inert(() => inert.Value).Child(Div().Disabled(() => disabled.Value).Child(box = Div().Size(20)))),
            Div().Modal(() => dialog.Value ? ModalMode.TrapFocus | ModalMode.BlockPointer : ModalMode.None).Child(inside = Div().Size(20))), Window);
        (box.IsInReach(), inside.IsInReach()).Should().Be((true, true));
        foreach (var way in new[] { hidden, inert, disabled, dialog })
        {
            way.Value = true;
            w.Draw();
            (box.IsInReach(), inside.IsInReach()).Should().Be((false, true));
            way.Value = false;
            w.Draw();
            box.IsInReach().Should().BeTrue();
        }

        Div().IsInReach().Should().BeFalse("it is in no window");
        default(Node).IsInReach().Should().BeFalse();
    });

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
        w.Get(Role.Dialog, "Share").Description.Should().Be("Anyone with the link can view it.");
        text.Value = "Only you can view it.";
        w.Draw();
        w.Get(Role.Dialog, "Share").Description.Should().Be("Only you can view it.");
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
        ((under, over)).Should().Be((2, 0));
        pass.Value = false;
        w.Draw().Click(new Point(20, 20)).Click(new Point(80, 80));
        under.Should().Be(2);
        (over >= 2).Should().BeTrue();
    });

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
        box.Layout.Height.Should().Be(200);
        open.Value = false;
        w.Advance(TimeSpan.FromMilliseconds(50));
        box.Layout.Height.Should().BeInRange(101, 199);
        using (Reactive.BatchScope())
        {
            open.Value = true;
            instant.Value = true;
        }
        w.Draw();
        box.Layout.Height.Should().Be(200);
    });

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
        a.NextTabStop().Should().Be(b);
        c.NextTabStop().Should().Be(a);
        a.NextTabStop(backward: true).Should().Be(c);
        skipped.NextTabStop().Should().Be(b);
        b.NextTabStop().Should().Be(c);
        loose = Div().Focusable();
        loose.NextTabStop().IsAlive.Should().BeFalse();
    });

    [Fact]
    public void Window_active_handlers_hear_the_window_come_and_go_once_each_way() => TestWindow.Run(() =>
    {
        var heard = new List<bool>();
        Node box = default;
        using var w = new TestWindow(() => box = Div().SizeFull().OnWindowActive(heard.Add), Window);
        box.IsWindowActive().Should().BeTrue();
        w.Window.Dispatch(new WindowFocusEvent(false));
        w.Window.Dispatch(new WindowFocusEvent(false));
        box.IsWindowActive().Should().BeFalse();
        w.Window.Dispatch(new WindowFocusEvent(true));
        heard.Should().Equal([false, true]);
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
        w.Query(Role.Button, "Close").Should().BeNull();
        hidden.Value = false;
        w.Query(Role.Button, "Close").Should().NotBeNull();
        hidden.Value = true;
        w.Query(Role.Button, "Close").Should().BeNull();
        button.Announce("Saved");
        button.Announce("Lost", LiveRegion.Assertive);
        said.Should().Equal([("Saved", LiveRegion.Polite), ("Lost", LiveRegion.Assertive)]);
    });
}
