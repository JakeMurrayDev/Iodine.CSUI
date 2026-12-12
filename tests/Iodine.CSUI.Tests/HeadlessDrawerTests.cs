using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Drawers swiped as a person would, with the mouse and with a finger, at a pace the test sets: what closes one and
/// what lets it spring back, snap points, the swipe area that pulls one open, drawers opened from drawers, and the
/// provider the app steps back with.
/// </summary>
public class HeadlessDrawerTests
{
    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    static string FocusedName(TestWindow w) => w.Tree.Focus?.Name ?? "";

    // Where the popup is drawn, moved from where it was laid out.
    static Point Shift(Node n) => n.Store.EffectsRef(n.Id).Transform is { } t ? new Point(t.Matrix.M31, t.Matrix.M32) : default;

    sealed class App
    {
        public Node Trigger, Behind, Popup, Handle, Button, Content, Area, InnerTrigger, InnerPopup, InnerHandle, Indent;
        public int ButtonClicks;
    }

    // A page with the trigger and the drawer: a sheet across the bottom (500..800 down, 1280 wide), its handle along its
    // top (500..540), a button under it (at 20..100 across, 550..580) and content (600..700). Or one at the right edge
    // (960..1280 across), or a tall one (200..800) for snap points.
    static TestWindow DrawerWindow(Drawer d, out App app, Drawer? inner = null, bool area = false,
        DrawerProvider? provider = null, bool right = false, bool tall = false)
    {
        var a = app = new App();
        Node Sheet() => right ? Div().Fixed().Left(960).Top(0).W(320).H(800)
            : tall ? Div().Fixed().Left(0).Top(200).W(1280).H(600)
            : Div().Fixed().Left(0).Top(500).W(1280).H(300);
        Node Page() => Div().SizeFull().P(20).FlexCol().Gap(10).ItemsStart().Children(
            d.Trigger(a.Trigger = Div().W(80).H(30).Label("Open")),
            a.Behind = Div().W(80).H(30).Label("Behind").OnClick(_ => { }),
            area ? a.Area = d.SwipeArea(Div().Fixed().Left(0).Top(780).W(1280).H(20)) : Div(),
            d.Portal(() => Div().Children(
                d.Backdrop(Div()),
                a.Popup = d.Popup(Sheet().FlexCol().Children(
                    a.Handle = Div().H(40).W(1280),
                    d.Title(Text("Filters")),
                    Div().H(10),
                    Div().FlexRow().Children(Div().W(20), a.Button = Div().W(80).H(30).Label("Apply").OnClick(_ => a.ButtonClicks++)),
                    Div().H(20),
                    a.Content = d.Content(Div().H(100).Child(Text("Results"))),
                    inner is null ? Div() : inner.Trigger(a.InnerTrigger = Div().W(80).H(30).Label("More")),
                    inner is null ? Div() : inner.Portal(() => Div().Child(
                        a.InnerPopup = inner.Popup(Div().Fixed().Left(0).Top(600).W(1280).H(200).Children(
                            a.InnerHandle = Div().H(40).W(1280),
                            inner.Title(Text("More filters")),
                            inner.Close(Div().W(80).H(30).Label("Back")))))))))));
        return new TestWindow(() => provider is null ? Page()
            : provider.Root(() => provider.Indent(a.Indent = Div().SizeFull().Child(Page()))));
    }

    // Press at from, move to `to` in `steps` moves `ms` apart, and let go at once (or not).
    static TestWindow Swipe(TestWindow w, Point from, Point to, int steps, int ms, PointerKind pointer = PointerKind.Mouse,
        bool release = true)
    {
        if (pointer != PointerKind.Touch)
        {
            w.Hover(from);
        }

        w.Window.Dispatch(new MouseDownEvent(from, MouseButton.Left, Pointer: pointer));
        w.Draw();
        Move(w, from, to, steps, ms, pointer);
        if (release)
        {
            Lift(w, to, pointer);
        }

        return w;
    }

    // Move the pointer, held or not, from `from` to `to` in `steps` moves `ms` apart.
    static TestWindow Move(TestWindow w, Point from, Point to, int steps, int ms, PointerKind pointer = PointerKind.Mouse)
    {
        for (int i = 1; i <= steps; i++)
        {
            w.Advance(Ms(ms));
            float t = i / (float)steps;
            w.Window.Dispatch(new MouseMoveEvent(new Point(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t), Pointer: pointer));
            w.Draw();
        }
        return w;
    }

    static TestWindow Lift(TestWindow w, Point at, PointerKind pointer = PointerKind.Mouse)
    {
        w.Window.Dispatch(new MouseUpEvent(at, MouseButton.Left, Pointer: pointer));
        return w.Draw();
    }

    static readonly Point Handle = new(640, 520);

    // ---------------------------------------------------------------- opening

    [Fact]
    public void A_drawer_opens_modal_focused_on_itself_and_slides_in_from_its_edge() => TestWindow.Run(() =>
    {
        var d = new Drawer();
        using var w = DrawerWindow(d, out var a);
        w.Click(a.Trigger);
        d.Open.Should().BeTrue();
        var dialog = w.Get(Role.Dialog, "Filters");
        dialog.Has(AccessStates.Modal).Should().BeTrue();
        dialog.Has(AccessStates.Focused).Should().BeTrue();             // the popup itself, not its first button
        w.Query(Role.Button, "Behind").Should().BeNull();
        d.Height.Should().Be(300);
        w.Advance(Ms(50));
        Shift(a.Popup).Should().Be(default(Point));                     // in place once it has opened
        d.Progress.Should().Be(1f);
        d.Status.Should().Be(TransitionStatus.None);

        w.Key(Key.Escape);
        d.Open.Should().BeFalse();
        Shift(a.Popup).Should().Be(new Point(0, 300));           // back off the bottom edge while it closes
        d.Progress.Should().Be(0f);
        FocusedName(w).Should().Be("Open");
    });

    // ---------------------------------------------------------------- swiping

    [Fact]
    public void Swiping_past_half_its_height_closes_it_and_less_lets_it_spring_back() => TestWindow.Run(() =>
    {
        var reasons = new List<ChangeReason>();
        var d = new Drawer { OnChange = (bool _, ref ChangeDetails e) => reasons.Add(e.Reason) };
        using var w = DrawerWindow(d, out var a);
        w.Click(a.Trigger).Advance(Ms(50));

        // 100 px at 0.2 px/ms, held: it follows the pointer, Dragging and Instant.
        Swipe(w, Handle, new Point(640, 620), 10, 50, release: false);
        d.Swiping.Should().BeTrue();
        d.SwipeMovement.Should().Be(new Point(0, 100));
        Shift(a.Popup).Should().Be(new Point(0, 100));
        ((a.Popup.States & (NodeStates.Dragging | NodeStates.Instant)) == (NodeStates.Dragging | NodeStates.Instant)).Should().BeTrue();
        d.Progress.Should().BeApproximately(1 - 100 / 300f, MathF.Pow(10, -3));
        Lift(w, new Point(640, 620));
        d.Open.Should().BeTrue();                                       // a third of the way: back it goes
        d.Swiping.Should().BeFalse();
        Shift(a.Popup).Should().Be(default(Point));
        (a.Popup.States & NodeStates.Dragging).Should().Be(NodeStates.None);

        Swipe(w, Handle, new Point(640, 720), 20, 50);             // 200 px, slowly
        d.Open.Should().BeFalse();
        d.Reason.Should().Be(ChangeReason.Swipe);
        reasons[^1].Should().Be(ChangeReason.Swipe);
        d.SwipeStrength.Should().Be(1f);                         // let go slowly: the whole closing transition
        Shift(a.Popup).Should().Be(new Point(0, 300));
    });

    [Fact]
    public void A_flick_closes_it_and_says_how_hard_unless_it_turned_back() => TestWindow.Run(() =>
    {
        var d = new Drawer();
        using var w = DrawerWindow(d, out var a);
        w.Click(a.Trigger).Advance(Ms(50));
        Swipe(w, Handle, new Point(640, 580), 3, 10);              // 60 px at 2 px/ms
        d.Open.Should().BeFalse();
        d.Reason.Should().Be(ChangeReason.Swipe);
        d.SwipeStrength.Should().BeInRange(0.1f, 0.3f);               // 240 px left at 2 px/ms: 120 ms of 80..360
        w.Advance(Ms(100));
        d.SwipeStrength.Should().Be(1f);                         // closed: ready for the next

        w.Click(a.Trigger).Advance(Ms(50));
        // Down 60, back up 15, then a quick 5 down: turned back by 10 px or more, the flick doesn't count.
        Swipe(w, Handle, new Point(640, 580), 3, 10, release: false);
        Move(w, new Point(640, 580), new Point(640, 565), 3, 10);
        w.Advance(Ms(10));
        w.Window.Dispatch(new MouseMoveEvent(new Point(640, 570)));
        Lift(w, new Point(640, 570));
        d.Open.Should().BeTrue();
    });

    [Fact]
    public void Pulled_the_other_way_it_resists() => TestWindow.Run(() =>
    {
        var d = new Drawer();
        using var w = DrawerWindow(d, out var a);
        w.Click(a.Trigger).Advance(Ms(50));
        Swipe(w, Handle, new Point(640, 420), 10, 50, release: false);   // 100 px up
        d.SwipeMovement.Should().Be(new Point(0, -10));                 // the root of it
        Shift(a.Popup).Should().Be(new Point(0, -10));
        Lift(w, new Point(640, 420));
        d.Open.Should().BeTrue();
        Shift(a.Popup).Should().Be(default(Point));
    });

    [Fact]
    public void A_mouse_swipes_only_from_what_takes_no_presses_and_a_finger_from_anywhere() => TestWindow.Run(() =>
    {
        var d = new Drawer();
        using var w = DrawerWindow(d, out var a);
        w.Click(a.Trigger).Advance(Ms(50));
        var button = ((Target)a.Button).Point;
        var content = ((Target)a.Content).Point;

        Swipe(w, button, new Point(button.X, button.Y + 200), 20, 50);   // from the button: no swipe
        d.Open.Should().BeTrue();
        Swipe(w, content, new Point(content.X, content.Y + 150), 15, 50); // from the content: no swipe
        d.Open.Should().BeTrue();

        // A finger on the button swipes; brought back and lifted over it, it doesn't click it.
        Swipe(w, button, new Point(button.X, button.Y + 50), 5, 50, PointerKind.Touch, release: false);
        d.Swiping.Should().BeTrue();
        Move(w, new Point(button.X, button.Y + 50), button, 5, 50, PointerKind.Touch);
        Lift(w, button, PointerKind.Touch);
        d.Open.Should().BeTrue();
        a.ButtonClicks.Should().Be(0);
        w.Click(a.Button);
        a.ButtonClicks.Should().Be(1);                                 // a plain press still does

        // Across the axis, a finger scrolls or does nothing: it isn't a swipe.
        Swipe(w, Handle, new Point(700, 522), 6, 50, PointerKind.Touch, release: false);
        d.Swiping.Should().BeFalse();
        Lift(w, new Point(700, 522), PointerKind.Touch);

        Swipe(w, content, new Point(content.X, content.Y + 200), 20, 50, PointerKind.Touch);
        d.Open.Should().BeFalse();                                            // from the content too
    });

    [Fact]
    public void A_drawer_at_the_right_edge_swipes_right() => TestWindow.Run(() =>
    {
        var d = new Drawer { SwipeDirection = SwipeDirection.Right };
        using var w = DrawerWindow(d, out var a, right: true);
        w.Click(a.Trigger).Advance(Ms(50));
        d.Height.Should().Be(320);                                      // its size along its axis
        Swipe(w, new Point(1100, 20), new Point(1200, 20), 10, 50, release: false);
        d.SwipeMovement.Should().Be(new Point(100, 0));
        Shift(a.Popup).Should().Be(new Point(100, 0));
        Lift(w, new Point(1200, 20));
        d.Open.Should().BeTrue();
        Swipe(w, new Point(1000, 20), new Point(1200, 20), 20, 50);
        d.Open.Should().BeFalse();
        Shift(a.Popup).Should().Be(new Point(320, 0));
    });

    // ---------------------------------------------------------------- snap points

    [Fact]
    public void Snap_points_hold_it_part_open_and_a_swipe_ends_at_the_nearest() => TestWindow.Run(() =>
    {
        var changes = new List<float>();
        var d = new Drawer
        {
            SnapPoints = [0.25f, 0.5f, 1f],                              // 200, 400 and all 600 px of it shown
            OnSnapPointChange = (float p, ref ChangeDetails e) => { if (e.Reason == ChangeReason.Swipe) { changes.Add(p); } },
        };
        using var w = DrawerWindow(d, out var a, tall: true);
        w.Click(a.Trigger).Advance(Ms(50));
        d.SnapPoint.Should().Be(0.25f);
        d.SnapOffset.Should().Be(400);
        Shift(a.Popup).Should().Be(new Point(0, 400));

        Swipe(w, new Point(640, 620), new Point(640, 420), 20, 50);      // up 200, slowly: to 0.5
        d.SnapPoint.Should().Be(0.5f);
        Shift(a.Popup).Should().Be(new Point(0, 200));
        changes.Should().Equal([0.5f]);

        Swipe(w, new Point(640, 420), new Point(640, 340), 2, 10);       // a flick up carries it to the top
        d.SnapPoint.Should().Be(1f);
        Shift(a.Popup).Should().Be(default(Point));

        Swipe(w, new Point(640, 220), new Point(640, 740), 52, 50);      // down 520: nearer closed than 0.25
        d.Open.Should().BeFalse();
        d.Reason.Should().Be(ChangeReason.Swipe);
        w.Advance(Ms(100));
        d.SnapPoint.Should().Be(0.25f);                                 // closed: it opens at the first again
    });

    [Fact]
    public void Sequential_snap_points_move_one_step_whatever_the_flick() => TestWindow.Run(() =>
    {
        var d = new Drawer { SnapPoints = [0.25f, 0.5f, 1f], SnapToSequentialPoints = true };
        using var w = DrawerWindow(d, out var a, tall: true);
        w.Click(a.Trigger).Advance(Ms(50));
        Swipe(w, new Point(640, 620), new Point(640, 580), 2, 10);       // a hard flick up
        d.SnapPoint.Should().Be(0.5f);
        Swipe(w, new Point(640, 420), new Point(640, 380), 2, 10);
        d.SnapPoint.Should().Be(1f);
        Swipe(w, new Point(640, 220), new Point(640, 260), 2, 10);       // and down from the top: one step, not closed
        d.SnapPoint.Should().Be(0.5f);
        d.Open.Should().BeTrue();
        d.SnapTo(0.25f);
        d.SnapPoint.Should().Be(0.25f);
        Swipe(w, new Point(640, 620), new Point(640, 660), 2, 10);       // from the lowest, closed is next
        d.Open.Should().BeFalse();
    });

    [Fact]
    public void A_snap_point_change_can_be_refused() => TestWindow.Run(() =>
    {
        var d = new Drawer { SnapPoints = [0.25f, 0.5f], OnSnapPointChange = (float _, ref ChangeDetails e) => e.Cancel() };
        using var w = DrawerWindow(d, out var a, tall: true);
        w.Click(a.Trigger).Advance(Ms(50));
        Swipe(w, new Point(640, 620), new Point(640, 420), 20, 50);
        d.SnapPoint.Should().Be(0.25f);
        Shift(a.Popup).Should().Be(new Point(0, 400));
    });

    // ---------------------------------------------------------------- the swipe area

    [Fact]
    public void The_swipe_area_pulls_it_open_under_the_pointer() => TestWindow.Run(() =>
    {
        var d = new Drawer();
        using var w = DrawerWindow(d, out var a, area: true);
        w.Query(Role.Button, "Filters").Should().BeNull();
        Swipe(w, new Point(640, 790), new Point(640, 540), 25, 40, release: false);   // up 250
        d.Open.Should().BeTrue();
        d.Reason.Should().Be(ChangeReason.Swipe);
        ((a.Area.States & NodeStates.Dragging) != 0).Should().BeTrue();
        Shift(a.Popup).Should().Be(new Point(0, 50));               // its top under the pointer
        Lift(w, new Point(640, 540));
        w.Advance(Ms(50));
        d.Open.Should().BeTrue();                                          // past half its height: it stays
        Shift(a.Popup).Should().Be(default(Point));
        ((a.Area.States & NodeStates.Open) != 0).Should().BeTrue();
        (a.Area.States & NodeStates.Dragging).Should().Be(NodeStates.None);

        w.Key(Key.Escape).Advance(Ms(50));
        Swipe(w, new Point(640, 790), new Point(640, 740), 10, 100);  // 50 px at 0.05 px/ms: back it goes
        d.Open.Should().BeFalse();
        Swipe(w, new Point(640, 790), new Point(640, 740), 5, 10);    // a quick 50 px: open
        d.Open.Should().BeTrue();
    });

    // ---------------------------------------------------------------- nested

    [Fact]
    public void A_drawer_opened_from_a_drawer_tells_it_its_height_and_its_swipe() => TestWindow.Run(() =>
    {
        var inner = new Drawer();
        var d = new Drawer();
        using var w = DrawerWindow(d, out var a, inner: inner);
        w.Click(a.Trigger).Advance(Ms(50));
        w.Click(a.InnerTrigger).Advance(Ms(50));
        inner.Open.Should().BeTrue();
        inner.Nested.Should().BeTrue();
        d.NestedOpen.Should().Be(1);
        d.FrontmostHeight.Should().Be(200);
        ((a.Popup.States & NodeStates.NestedOpen) != 0).Should().BeTrue();

        // Only the one on top swipes: pressing the one under it (its layer blocks it anyway) moves nothing.
        Swipe(w, new Point(640, 520), new Point(640, 600), 8, 50, release: false);
        d.Swiping.Should().BeFalse();
        Lift(w, new Point(640, 600));

        Swipe(w, new Point(640, 620), new Point(640, 640), 4, 50, release: false);   // the inner one, 20 px
        inner.Swiping.Should().BeTrue();
        d.NestedSwiping.Should().BeTrue();
        d.Swiping.Should().BeFalse();
        Move(w, new Point(640, 640), new Point(640, 760), 12, 50);
        Lift(w, new Point(640, 760));
        inner.Open.Should().BeFalse();
        d.Open.Should().BeTrue();
        d.NestedSwiping.Should().BeFalse();
        d.FrontmostHeight.Should().Be(0);
        w.Advance(Ms(50));
        d.NestedOpen.Should().Be(0);
    });

    // ---------------------------------------------------------------- provider

    [Fact]
    public void The_provider_lets_the_app_step_back_while_a_drawer_is_open() => TestWindow.Run(() =>
    {
        var provider = new DrawerProvider();
        var d = new Drawer();
        using var w = DrawerWindow(d, out var a, provider: provider);
        provider.Open.Should().BeFalse();
        (a.Indent.States & NodeStates.Open).Should().Be(NodeStates.None);
        w.Click(a.Trigger).Advance(Ms(50));
        provider.Open.Should().BeTrue();
        provider.Progress.Should().Be(1f);
        ((a.Indent.States & NodeStates.Open) != 0).Should().BeTrue();
        Swipe(w, Handle, new Point(640, 670), 15, 50, release: false);
        provider.Swiping.Should().BeTrue();
        provider.Progress.Should().BeApproximately(0.5f, MathF.Pow(10, -3));
        ((a.Indent.States & NodeStates.Dragging) != 0).Should().BeTrue();
        Move(w, new Point(640, 670), new Point(640, 700), 3, 50);       // past half
        Lift(w, new Point(640, 700));
        w.Advance(Ms(50));
        provider.Open.Should().BeFalse();
        provider.Progress.Should().Be(0f);
        (a.Indent.States & (NodeStates.Open | NodeStates.Dragging)).Should().Be(NodeStates.None);
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {

        // ---------------------------------------------------------------- allocation

        [Theory]
        [InlineData("swipe"), InlineData("snap")]
        public void Swiping_a_drawer_allocates_nothing(string scenario) => TestWindow.Run(() =>
        {
            bool snap = scenario == "snap";
            var d = snap ? new Drawer { SnapPoints = [0.25f, 0.5f] } : new Drawer();
            using var w = DrawerWindow(d, out var a, tall: snap);
            w.Click(a.Trigger).Advance(Ms(50));
            // Swipe 100 px and let it spring back; with snap points, up to the next and down again.
            Action<int> step = snap
                ? i => Swipe(w, (i & 1) == 0 ? new Point(640, 620) : new Point(640, 420), (i & 1) == 0 ? new Point(640, 420) : new Point(640, 620), 10, 50)
                : _ => Swipe(w, Handle, new Point(640, 620), 10, 50);
            int n = Allocation.WarmUp(step, 20);
            if ((n & 1) != 0)
            {
                step(n++);
            }

            d.Open.Should().BeTrue();
            long bytes = Allocation.Measure(step, n, 20);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 20 swipes");
        });
    }
}
