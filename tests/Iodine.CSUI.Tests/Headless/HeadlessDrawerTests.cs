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

    static Point Shift(Node n) => n.Store.EffectsRef(n.Id).Transform is { } t ? new Point(t.Matrix.M31, t.Matrix.M32) : default;

    sealed class App
    {
        public Node Trigger, Behind, Popup, Handle, Button, Content, Area, InnerTrigger, InnerPopup, InnerHandle, Indent;
        public int ButtonClicks;
    }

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

    [Fact]
    public void A_drawer_opens_modal_focused_on_itself_and_slides_in_from_its_edge() => TestWindow.Run(() =>
    {
        var d = new Drawer();
        using var w = DrawerWindow(d, out var a);
        w.Click(a.Trigger);
        d.Open.Should().BeTrue();
        var dialog = w.Get(Role.Dialog, "Filters");
        dialog.Has(AccessStates.Modal).Should().BeTrue();
        dialog.Has(AccessStates.Focused).Should().BeTrue();
        w.Query(Role.Button, "Behind").Should().BeNull();
        d.Height.Should().Be(300);
        w.Advance(Ms(50));
        Shift(a.Popup).Should().Be(default(Point));
        d.Progress.Should().Be(1f);
        d.Status.Should().Be(TransitionStatus.None);

        w.Key(Key.Escape);
        d.Open.Should().BeFalse();
        Shift(a.Popup).Should().Be(new Point(0, 300));
        d.Progress.Should().Be(0f);
        FocusedName(w).Should().Be("Open");
    });

    [Fact]
    public void Swiping_past_half_its_height_closes_it_and_less_lets_it_spring_back() => TestWindow.Run(() =>
    {
        var reasons = new List<ChangeReason>();
        var d = new Drawer { OnChange = (bool _, ref ChangeDetails e) => reasons.Add(e.Reason) };
        using var w = DrawerWindow(d, out var a);
        w.Click(a.Trigger).Advance(Ms(50));

        Swipe(w, Handle, new Point(640, 620), 10, 50, release: false);
        d.Swiping.Should().BeTrue();
        d.SwipeMovement.Should().Be(new Point(0, 100));
        Shift(a.Popup).Should().Be(new Point(0, 100));
        ((a.Popup.States & (NodeStates.Dragging | NodeStates.Instant)) == (NodeStates.Dragging | NodeStates.Instant)).Should().BeTrue();
        d.Progress.Should().BeApproximately(1 - 100 / 300f, MathF.Pow(10, -3));
        Lift(w, new Point(640, 620));
        d.Open.Should().BeTrue();
        d.Swiping.Should().BeFalse();
        Shift(a.Popup).Should().Be(default(Point));
        (a.Popup.States & NodeStates.Dragging).Should().Be(NodeStates.None);

        Swipe(w, Handle, new Point(640, 720), 20, 50);
        d.Open.Should().BeFalse();
        d.Reason.Should().Be(ChangeReason.Swipe);
        reasons[^1].Should().Be(ChangeReason.Swipe);
        d.SwipeStrength.Should().Be(1f);
        Shift(a.Popup).Should().Be(new Point(0, 300));
    });

    [Fact]
    public void A_flick_closes_it_and_says_how_hard_unless_it_turned_back() => TestWindow.Run(() =>
    {
        var d = new Drawer();
        using var w = DrawerWindow(d, out var a);
        w.Click(a.Trigger).Advance(Ms(50));
        Swipe(w, Handle, new Point(640, 580), 3, 10);
        d.Open.Should().BeFalse();
        d.Reason.Should().Be(ChangeReason.Swipe);
        d.SwipeStrength.Should().BeInRange(0.1f, 0.3f);
        w.Advance(Ms(100));
        d.SwipeStrength.Should().Be(1f);

        w.Click(a.Trigger).Advance(Ms(50));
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
        Swipe(w, Handle, new Point(640, 420), 10, 50, release: false);
        d.SwipeMovement.Should().Be(new Point(0, -10));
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

        Swipe(w, button, new Point(button.X, button.Y + 200), 20, 50);
        d.Open.Should().BeTrue();
        Swipe(w, content, new Point(content.X, content.Y + 150), 15, 50);
        d.Open.Should().BeTrue();

        Swipe(w, button, new Point(button.X, button.Y + 50), 5, 50, PointerKind.Touch, release: false);
        d.Swiping.Should().BeTrue();
        Move(w, new Point(button.X, button.Y + 50), button, 5, 50, PointerKind.Touch);
        Lift(w, button, PointerKind.Touch);
        d.Open.Should().BeTrue();
        a.ButtonClicks.Should().Be(0);
        w.Click(a.Button);
        a.ButtonClicks.Should().Be(1);

        Swipe(w, Handle, new Point(700, 522), 6, 50, PointerKind.Touch, release: false);
        d.Swiping.Should().BeFalse();
        Lift(w, new Point(700, 522), PointerKind.Touch);

        Swipe(w, content, new Point(content.X, content.Y + 200), 20, 50, PointerKind.Touch);
        d.Open.Should().BeFalse();
    });

    [Fact]
    public void A_drawer_at_the_right_edge_swipes_right() => TestWindow.Run(() =>
    {
        var d = new Drawer { SwipeDirection = SwipeDirection.Right };
        using var w = DrawerWindow(d, out var a, right: true);
        w.Click(a.Trigger).Advance(Ms(50));
        d.Height.Should().Be(320);
        Swipe(w, new Point(1100, 20), new Point(1200, 20), 10, 50, release: false);
        d.SwipeMovement.Should().Be(new Point(100, 0));
        Shift(a.Popup).Should().Be(new Point(100, 0));
        Lift(w, new Point(1200, 20));
        d.Open.Should().BeTrue();
        Swipe(w, new Point(1000, 20), new Point(1200, 20), 20, 50);
        d.Open.Should().BeFalse();
        Shift(a.Popup).Should().Be(new Point(320, 0));
    });

    [Fact]
    public void Snap_points_hold_it_part_open_and_a_swipe_ends_at_the_nearest() => TestWindow.Run(() =>
    {
        var changes = new List<float>();
        var d = new Drawer
        {
            SnapPoints = [0.25f, 0.5f, 1f],
            OnSnapPointChange = (float p, ref ChangeDetails e) => { if (e.Reason == ChangeReason.Swipe) { changes.Add(p); } },
        };
        using var w = DrawerWindow(d, out var a, tall: true);
        w.Click(a.Trigger).Advance(Ms(50));
        d.SnapPoint.Should().Be(0.25f);
        d.SnapOffset.Should().Be(400);
        Shift(a.Popup).Should().Be(new Point(0, 400));

        Swipe(w, new Point(640, 620), new Point(640, 420), 20, 50);
        d.SnapPoint.Should().Be(0.5f);
        Shift(a.Popup).Should().Be(new Point(0, 200));
        changes.Should().Equal([0.5f]);

        Swipe(w, new Point(640, 420), new Point(640, 340), 2, 10);
        d.SnapPoint.Should().Be(1f);
        Shift(a.Popup).Should().Be(default(Point));

        Swipe(w, new Point(640, 220), new Point(640, 740), 52, 50);
        d.Open.Should().BeFalse();
        d.Reason.Should().Be(ChangeReason.Swipe);
        w.Advance(Ms(100));
        d.SnapPoint.Should().Be(0.25f);
    });

    [Fact]
    public void Sequential_snap_points_move_one_step_whatever_the_flick() => TestWindow.Run(() =>
    {
        var d = new Drawer { SnapPoints = [0.25f, 0.5f, 1f], SnapToSequentialPoints = true };
        using var w = DrawerWindow(d, out var a, tall: true);
        w.Click(a.Trigger).Advance(Ms(50));
        Swipe(w, new Point(640, 620), new Point(640, 580), 2, 10);
        d.SnapPoint.Should().Be(0.5f);
        Swipe(w, new Point(640, 420), new Point(640, 380), 2, 10);
        d.SnapPoint.Should().Be(1f);
        Swipe(w, new Point(640, 220), new Point(640, 260), 2, 10);
        d.SnapPoint.Should().Be(0.5f);
        d.Open.Should().BeTrue();
        d.SnapTo(0.25f);
        d.SnapPoint.Should().Be(0.25f);
        Swipe(w, new Point(640, 620), new Point(640, 660), 2, 10);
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

    [Fact]
    public void What_stands_in_the_swipe_area_is_read_out() => TestWindow.Run(() =>
    {
        var d = new Drawer();
        using var w = new TestWindow(() => Div().SizeFull().Child(d.SwipeArea(Div().Fixed().Left(0).Right(0).Bottom(0).H(60)).Children(
            Text("Now playing"),
            d.Trigger(Div().Size(44)).Child(Text("Queue")),
            d.Portal(() => d.Popup(Div().Size(200))))));
        w.GetByText("Now playing");
        w.Click(w.Get(Role.Button, "Queue"));
        d.Open.Should().BeTrue();
    });

    [Fact]
    public void The_swipe_area_pulls_it_open_under_the_pointer() => TestWindow.Run(() =>
    {
        var d = new Drawer();
        using var w = DrawerWindow(d, out var a, area: true);
        w.Query(Role.Button, "Filters").Should().BeNull();
        Swipe(w, new Point(640, 790), new Point(640, 540), 25, 40, release: false);
        d.Open.Should().BeTrue();
        d.Reason.Should().Be(ChangeReason.Swipe);
        ((a.Area.States & NodeStates.Dragging) != 0).Should().BeTrue();
        Shift(a.Popup).Should().Be(new Point(0, 50));
        Lift(w, new Point(640, 540));
        w.Advance(Ms(50));
        d.Open.Should().BeTrue();
        Shift(a.Popup).Should().Be(default(Point));
        ((a.Area.States & NodeStates.Open) != 0).Should().BeTrue();
        (a.Area.States & NodeStates.Dragging).Should().Be(NodeStates.None);

        w.Key(Key.Escape).Advance(Ms(50));
        Swipe(w, new Point(640, 790), new Point(640, 740), 10, 100);
        d.Open.Should().BeFalse();
        Swipe(w, new Point(640, 790), new Point(640, 740), 5, 10);
        d.Open.Should().BeTrue();
    });

    [Fact]
    public void Every_drawer_further_back_is_told_the_frontmost_ones_height() => TestWindow.Run(() =>
    {
        var back = new Drawer();
        var middle = new Drawer();
        var front = new Drawer();
        Node openMiddle = default, openFront = default;
        using var w = new TestWindow(() => Div().SizeFull().P(20).Children(
            back.Trigger(Div().W(80).H(30).Label("Open")),
            back.Portal(() => back.Popup(Div().Fixed().Left(0).Top(400).W(1280).H(400).Children(
                back.Title(Text("Back")),
                middle.Trigger(openMiddle = Div().W(80).H(30).Label("Middle")),
                middle.Portal(() => middle.Popup(Div().Fixed().Left(0).Top(500).W(1280).H(300).Children(
                    middle.Title(Text("Middle")),
                    front.Trigger(openFront = Div().W(80).H(30).Label("Front")),
                    front.Portal(() => front.Popup(Div().Fixed().Left(0).Top(650).W(1280).H(150).Child(
                        front.Title(Text("Front")))))))))))));
        w.Click(w.Get(Role.Button, "Open")).Advance(Ms(50));
        w.Click(openMiddle).Advance(Ms(50));
        back.FrontmostHeight.Should().Be(300);
        w.Click(openFront).Advance(Ms(50));
        middle.FrontmostHeight.Should().Be(150);
        back.FrontmostHeight.Should().Be(150);
        front.FrontmostHeight.Should().Be(0);

        front.Hide();
        w.Advance(Ms(50));
        middle.FrontmostHeight.Should().Be(0);
        back.FrontmostHeight.Should().Be(300);
    });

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

        Swipe(w, new Point(640, 520), new Point(640, 600), 8, 50, release: false);
        d.Swiping.Should().BeFalse();
        Lift(w, new Point(640, 600));

        Swipe(w, new Point(640, 620), new Point(640, 640), 4, 50, release: false);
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
        Move(w, new Point(640, 670), new Point(640, 700), 3, 50);
        Lift(w, new Point(640, 700));
        w.Advance(Ms(50));
        provider.Open.Should().BeFalse();
        provider.Progress.Should().Be(0f);
        (a.Indent.States & (NodeStates.Open | NodeStates.Dragging)).Should().Be(NodeStates.None);
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Theory]
        [InlineData("swipe"), InlineData("snap")]
        public void Swiping_a_drawer_allocates_nothing(string scenario) => TestWindow.Run(() =>
        {
            bool snap = scenario == "snap";
            var d = snap ? new Drawer { SnapPoints = [0.25f, 0.5f] } : new Drawer();
            using var w = DrawerWindow(d, out var a, tall: snap);
            w.Click(a.Trigger).Advance(Ms(50));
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

    [Fact]
    public void A_drawer_with_a_spring_goes_on_as_fast_as_it_was_let_go_and_leaves_once_it_is_out() => TestWindow.Run(() =>
    {
        var done = new List<bool>();
        var d = new Drawer { Spring = new(200, 28), SnapPoints = [1, 2], SnapHeight = static p => p == 1 ? 100 : 300, OnChangeComplete = done.Add, Resistance = static o => o < 0 ? o / 2 : o };
        using var w = DrawerWindow(d, out var app);
        w.Click(app.Trigger).Draw();
        d.Position.Should().Be(300, "it comes from under the edge");
        w.Advance(Ms(16)).Advance(Ms(100)).Draw();
        d.Position.Should().BeInRange(201, 299);
        Shift(app.Popup).Y.Should().Be(d.Position);
        w.Advance(TimeSpan.FromSeconds(2)).Draw();
        (d.Position, done.Count).Should().Be((200, 1));

        Swipe(w, new(600, 720), new(600, 480), 10, 160, PointerKind.Touch, release: false);
        d.Position.Should().BeApproximately(-20, 0.01f, "past fully open it gives half as much");
        Lift(w, new(600, 480), PointerKind.Touch);
        w.Advance(TimeSpan.FromSeconds(2)).Draw();
        (d.Position, d.SnapPoint).Should().Be((0, 2));

        Swipe(w, new(600, 520), new(600, 560), 4, 64, PointerKind.Touch, release: false);
        float let = d.Position;
        Lift(w, new(600, 560), PointerKind.Touch);
        w.Advance(Ms(16)).Draw();
        d.Position.Should().BeGreaterThan(let, "it doesn't turn at once");
        w.Advance(TimeSpan.FromSeconds(2)).Draw();

        d.Hide();
        w.Draw().Advance(Ms(16)).Advance(Ms(60)).Draw();
        app.Popup.IsAlive.Should().BeTrue("it is on its way out");
        for (int i = 0; i < 60; i++)
        {
            w.Advance(Ms(16)).Draw();
        }

        app.Popup.IsAlive.Should().BeFalse();
        done.Should().Equal(true, false);
    });
}
