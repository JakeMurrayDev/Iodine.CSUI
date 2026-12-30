using Iodine.CSUI.Testing;

using static Iodine.CSUI.Tests.ScreenStackTests;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Going back with a finger, two on a trackpad, a key or a mouse's button, and what gets it first.</summary>
public class ScreenSwipeTests
{
    /// <summary>A finger that goes sideways from a place in steps of 10 ms, and stays down.</summary>
    static void Swipe(App a, Point from, float by, int steps = 10, float down = 0, PointerKind pointer = PointerKind.Touch)
    {
        a.Window.Window.Dispatch(new MouseDownEvent(from, MouseButton.Left, Pointer: pointer));
        a.Window.Draw();
        Move(a, from, 0, by, steps, down, pointer);
    }

    static void Move(App a, Point from, float start, float end, int steps = 10, float down = 0, PointerKind pointer = PointerKind.Touch)
    {
        for (int i = 1; i <= steps; i++)
        {
            a.Window.Advance(Ms(10));
            float t = i / (float)steps;
            a.Window.Window.Dispatch(new MouseMoveEvent(new Point(from.X + start + ((end - start) * t), from.Y + (down * t)), Pointer: pointer));
            a.Window.Draw();
        }
    }

    static void Lift(App a, Point at, PointerKind pointer = PointerKind.Touch, bool canceled = false)
    {
        a.Window.Window.Dispatch(new MouseUpEvent(at, MouseButton.Left, Pointer: pointer) { IsCanceled = canceled });
        a.Window.Draw();
    }

    static App Two(Func<Screen<string>, Node>? page = null, Action<ScreenStack<string>>? set = null)
    {
        var a = new App("A", "B").Show(page, set);
        a.Window.Draw();
        return a;
    }

    static readonly Point Edge = new(5, 400), Middle = new(150, 400);

    [Theory, InlineData(5), InlineData(150)]
    public void The_screen_follows_the_finger_with_the_one_beneath_and_goes_when_it_is_let_go_moving(float x) => OnPhone(() =>
    {
        var reasons = new List<ChangeReason>();
        var path = new ScreenPath<string>("A", "B") { OnChange = (_, ref d) => reasons.Add(d.Reason) };
        using var a = new App(path).Show();
        a.Window.Draw();
        Swipe(a, new(x, 400), 120);
        a.X("B").Should().BeApproximately(120, 0.01f);
        a.X("A").Should().BeApproximately(-0.3f * (400 - 120), 0.01f);
        a.Stack.IsSwiping.Should().BeTrue();
        a.Stack.Cover.Should().BeApproximately(0.7f, 0.001f);
        a.Stack.Arriving!.Value.Should().Be("A");
        a.Path.Current.Should().Be("B", "the path waits for the finger");
        reasons.Should().BeEmpty();
        Lift(a, new(x + 120, 400));
        a.Path.Current.Should().Be("A");
        reasons.Should().Equal(ChangeReason.Swipe);
        a.Stack.IsSwiping.Should().BeFalse();
        a.Settle();
        a.Stack.Front.Value.Should().Be("A");
        a.Dropped.Should().Equal("B");
        a.X("A").Should().Be(0);
    });

    [Fact]
    public void The_finger_moves_layers_and_lays_nothing_out() => OnPhone(() =>
    {
        using var a = Two();
        Swipe(a, Edge, 60);
        using var profile = a.Window.Window.StartFrameProfile(100);
        Move(a, Edge, 60, 300, steps: 20);
        for (int i = 0; i < profile.Count; i++)
        {
            (profile[i].LayoutPasses, profile[i].PaintPasses).Should().Be((0, 0), $"{profile[i].Reasons}");
        }
    });

    [Fact]
    public void Its_last_speed_decides_and_not_how_far_it_went() => OnPhone(() =>
    {
        using var a = Two();
        Swipe(a, Edge, 350);
        Move(a, Edge, 350, 330, steps: 10);
        Lift(a, new(335, 400));
        a.Stack.IsMoving.Should().BeTrue();
        a.Stack.Arriving!.Value.Should().Be("B");
        a.Settle();
        a.Path.Current.Should().Be("B");

        Swipe(a, Edge, 350);
        a.Window.Advance(Ms(300));
        a.Window.Window.Dispatch(new MouseMoveEvent(new(355, 400), Pointer: PointerKind.Touch));
        Lift(a, new(355, 400));
        a.Settle();
        a.Path.Current.Should().Be("B", "a finger at rest lets it come back");

        Swipe(a, Edge, 30, steps: 3);
        Lift(a, new(35, 400));
        a.Settle();
        a.Path.Current.Should().Be("A", "a flick is enough");
    });

    [Fact]
    public void A_swipe_that_is_taken_back_or_canceled_leaves_all_as_it_was() => OnPhone(() =>
    {
        using var a = Two();
        a.Window.Click(a.Window.Get(Role.TextField, "Field of B"));
        var field = a.Window.Focused;
        Swipe(a, Edge, 200);
        a.Window.Focused.Should().NotBe(field, "the keyboard goes away as the screen starts to leave");
        Lift(a, new(205, 400), canceled: true);
        a.Window.Focused.Should().Be(field);
        a.Settle();
        a.Path.Current.Should().Be("B");
        a.Stack.Front.State.Should().Be(ScreenState.Shown);
        a.Built.Should().Equal("B", "A");
        a.InTree.Should().Be(1);
        a.Window.Click(a.Window.Get(Role.Button, "Next of B"));
        a.Path.Current.Should().Be("B+", "it can be pressed again");
    });

    [Fact]
    public void A_refused_swipe_springs_back() => OnPhone(() =>
    {
        using var a = new App("A", "B");
        ChangeReason? asked = null;
        a.Show(s =>
        {
            s.OnLeaving = (Screen _, ref ChangeDetails d) => { asked = d.Reason; d.Cancel(); };
            return a.Plain(s);
        });
        a.Window.Draw();
        Swipe(a, Edge, 200);
        asked.Should().BeNull();
        Lift(a, new(205, 400));
        asked.Should().Be(ChangeReason.Swipe);
        a.Stack.IsMoving.Should().BeTrue();
        a.Settle();
        (a.Path.Current, a.Stack.Front.Value, a.X("B")).Should().Be(("B", "B", 0f));
    });

    [Fact]
    public void At_the_root_there_is_nothing_to_swipe_to() => OnPhone(() =>
    {
        using var a = new App("A").Show();
        a.Window.Draw();
        Swipe(a, Edge, 200);
        a.Stack.IsMoving.Should().BeFalse();
        Lift(a, new(205, 400));
        a.X("A").Should().Be(0);
    });

    [Fact]
    public void A_finger_that_sets_out_up_or_down_does_not_go_back_however_it_goes_on() => OnPhone(() =>
    {
        using var a = Two();
        Swipe(a, new(150, 200), 30, down: 200);
        Move(a, new(150, 400), 30, 300);
        a.Stack.IsMoving.Should().BeFalse();
        Lift(a, new(450, 400));
        a.Path.Current.Should().Be("B");
    });

    [Fact]
    public void The_mouse_does_not_swipe() => OnPhone(() =>
    {
        using var a = Two();
        Swipe(a, Edge, 200, pointer: PointerKind.Mouse);
        a.Stack.IsMoving.Should().BeFalse();
        Lift(a, new(205, 400), PointerKind.Mouse);
    });

    [Fact]
    public void What_takes_a_sideways_drag_goes_first_unless_the_finger_comes_from_the_edge() => OnPhone(() =>
    {
        var moved = new List<float>();
        using var a = Two(s => Div().SizeFull().FlexCol().Child(
            Div().H(800).OnPan(e => { moved.Add(e.Moved.X); return true; }, Orientation.Horizontal)));
        Swipe(a, Middle, 100);
        a.Stack.IsMoving.Should().BeFalse("a slider has it");
        moved.Should().HaveCount(10, "from the first move, as without a stack around it");
        Lift(a, new(250, 400));
        moved.Clear();
        Swipe(a, Edge, 100);
        a.Stack.IsSwiping.Should().BeTrue();
        moved.Should().BeEmpty();
        Lift(a, new(105, 400));
        a.Settle();
        a.Path.Current.Should().Be("A");
    });

    [Fact]
    public void A_sideways_list_scrolls_first_and_at_its_start_lets_the_swipe_through() => OnPhone(() =>
    {
        Node list = default;
        using var a = Two(s =>
        {
            var row = Div().W(400).H(800).OverflowXScroll().FlexRow().Child(Div().W(2000).H(100).FlexNone());
            list = s.Value == "B" ? row : list;
            return row;
        });
        list.ScrollOffset = new(300, 0);
        a.Window.Draw();
        Swipe(a, Middle, 100);
        a.Stack.IsMoving.Should().BeFalse();
        list.ScrollOffset.X.Should().Be(200);
        a.Window.Advance(Ms(200));
        Lift(a, new(250, 400));
        list.ScrollOffset = default;
        a.Window.Draw();
        Swipe(a, Middle, 100);
        a.Stack.IsSwiping.Should().BeTrue();
        Lift(a, new(250, 400), canceled: true);
    });

    [Fact]
    public void A_list_that_scrolls_down_leaves_sideways_swipes_to_the_stack() => OnPhone(() =>
    {
        using var a = Two();
        var view = a.Pages["B"].Store.ChildrenOf(a.Pages["B"]).Last();
        Swipe(a, Middle, 0, down: -100);
        view.ScrollOffset.Y.Should().Be(100);
        a.Window.Advance(Ms(300));
        Lift(a, new(150, 300));
        Swipe(a, Middle, 100, down: 20);
        a.Stack.IsSwiping.Should().BeTrue();
        view.ScrollOffset.Y.Should().Be(100);
        Lift(a, new(250, 420));
    });

    [Fact]
    public void Where_it_can_begin_is_the_apps_to_say() => OnPhone(() =>
    {
        using var a = Two(set: s => s.Swipe = BackSwipe.Edge);
        Swipe(a, Middle, 100);
        a.Stack.IsMoving.Should().BeFalse();
        Lift(a, new(250, 400));
        Swipe(a, Edge, 100);
        a.Stack.IsSwiping.Should().BeTrue();
        Lift(a, new(105, 400), canceled: true);
        a.Settle();
        a.Stack.Swipe = BackSwipe.None;
        Swipe(a, Edge, 100);
        a.Stack.IsMoving.Should().BeFalse();
        Lift(a, new(105, 400));
    });

    [Fact]
    public void From_right_to_left_it_goes_the_other_way() => OnPhone(() =>
    {
        var path = new ScreenPath<string>("A", "B");
        using var a = new App(path);
        ScreenStack<string> stack = null!;
        a.Window = new TestWindow(() => Provide(ReadingDirection, TextDirection.RightToLeft, () =>
            (stack = new ScreenStack<string>(path, s => a.Pages[s.Value] = Div().SizeFull())).Host(Div().SizeFull())), new Size(400, 800));
        a.Window.Draw();
        Swipe(a, new(200, 400), 100);
        stack.IsMoving.Should().BeFalse();
        Lift(a, new(300, 400));
        Swipe(a, new(395, 400), -100);
        a.X("B").Should().BeApproximately(-100, 0.01f);
        a.X("A").Should().BeApproximately(90, 0.01f);
        Lift(a, new(295, 400));
        path.Current.Should().Be("A");
    });

    [Fact]
    public void A_finger_catches_a_screen_on_its_way_in_or_out() => OnPhone(() =>
    {
        using var a = new App("A").Show();
        a.Path.Push("B");
        a.Window.Draw().Advance(Ms(100));
        float at = a.X("B");
        at.Should().BeGreaterThan(30);
        a.Window.Window.Dispatch(new MouseDownEvent(new(350, 400), MouseButton.Left, Pointer: PointerKind.Touch));
        a.Window.Window.Dispatch(new MouseMoveEvent(new(360, 400), Pointer: PointerKind.Touch));
        a.Window.Draw();
        a.Stack.IsSwiping.Should().BeTrue();
        a.X("B").Should().BeApproximately(at + 10, 0.1f);
        a.Window.Advance(Ms(300));
        a.X("B").Should().BeApproximately(at + 10, 0.1f, "the finger holds it");
        Lift(a, new(360, 400), canceled: true);
        a.Settle();
        a.Path.Current.Should().Be("B");
    });

    [Fact]
    public void A_path_that_changes_under_the_finger_ends_its_swipe() => OnPhone(() =>
    {
        using var a = Two();
        Swipe(a, Edge, 100);
        a.Path.Push("C");
        a.Window.Draw();
        a.Stack.IsSwiping.Should().BeFalse();
        Move(a, Edge, 100, 200);
        Lift(a, new(205, 400));
        a.Settle();
        a.Path.Current.Should().Be("C");
        a.Path.Pop();
        a.Settle();
        Swipe(a, Edge, 100);
        a.Path.Pop();
        a.Window.Draw();
        Lift(a, new(105, 400));
        a.Settle();
        a.Path.Current.Should().Be("A", "it went back once, and the finger adds nothing");
        a.InTree.Should().Be(1);
    });

    [Fact]
    public void An_inner_stack_goes_back_first_and_at_its_root_the_outer_one_does() => OnPhone(() =>
    {
        var inner = new ScreenPath<string>("x", "y");
        ScreenStack<string> within = null!;
        using var a = Two(s => s.Value == "A" ? Div().SizeFull()
            : (within = new ScreenStack<string>(inner, _ => Div().SizeFull())).Host(Div().SizeFull()));
        Swipe(a, Edge, 100);
        within.IsSwiping.Should().BeTrue();
        a.Stack.IsMoving.Should().BeFalse();
        Lift(a, new(105, 400));
        a.Window.Advance(TimeSpan.FromSeconds(1));
        inner.Current.Should().Be("x");
        Swipe(a, Edge, 100);
        within.IsMoving.Should().BeFalse();
        a.Stack.IsSwiping.Should().BeTrue();
        Lift(a, new(105, 400));
        a.Settle();
        a.Path.Current.Should().Be("A");
    });

    [Fact]
    public void Two_fingers_on_a_trackpad_swipe_back() => OnPhone(() =>
    {
        using var a = Two();
        bool Scroll(ScrollPhase phase, float dx, float dy = 0, float speed = 0)
        {
            bool took = a.Window.Window.Dispatch(new ScrollWheelEvent(Middle, new Point(dx, dy), Precise: true) { Phase = phase, Velocity = new Point(speed, 0) });
            a.Window.Draw();
            a.Window.Advance(Ms(8));
            return took;
        }

        Scroll(ScrollPhase.Began, 10).Should().BeTrue();
        Scroll(ScrollPhase.Changed, 90).Should().BeTrue();
        a.X("B").Should().BeApproximately(100, 0.01f);
        Scroll(ScrollPhase.Ended, 0, speed: -200).Should().BeTrue();
        a.Settle();
        a.Path.Current.Should().Be("B");
        Scroll(ScrollPhase.Began, 10);
        Scroll(ScrollPhase.Changed, 90);
        Scroll(ScrollPhase.Ended, 0, speed: 500);
        a.Path.Current.Should().Be("A");
        a.Settle();
        a.Path.Push("B");
        a.Settle();
        Scroll(ScrollPhase.Began, 0, -20);
        Scroll(ScrollPhase.Changed, 90, -5);
        a.Stack.IsMoving.Should().BeFalse("they scroll the page down");
        Scroll(ScrollPhase.Ended, 0);
    });

    [Theory, InlineData(PopupModal.None), InlineData(PopupModal.TrapFocus), InlineData(PopupModal.Modal)]
    public void A_finger_on_a_popup_that_a_screen_opened_does_not_move_the_screen(PopupModal modality) => OnPhone(() =>
    {
        var open = Signal(false);
        var popup = new Popup(open) { Anchored = false, TakesFocus = true, Modality = modality };
        using var a = Two(_ => Div().SizeFull().Child(popup.Portal(() => popup.Surface(Div().Fixed().Top(200).Left(0).H(300).W(400), Role.Dialog))));
        open.Value = true;
        a.Window.Draw();
        Swipe(a, Edge, 100);
        a.Stack.IsMoving.Should().BeFalse();
        Lift(a, new(105, 400));
        a.Path.Current.Should().Be("B");
    });
}
