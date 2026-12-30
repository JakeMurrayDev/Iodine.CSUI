using System.Runtime.CompilerServices;
using System.Text;

using Iodine.CSUI.Testing;

namespace Iodine.CSUI.Tests;

/// <summary>
/// <see cref="InputEvent"/> is a hand-written union: a struct marked <c>[Union]</c> with one
/// <c>TryGetValue</c> per case. The compiler's union patterns call those, so matching an event never boxes
/// it, where a <c>union</c> declaration keeps its case in an <c>object</c> and boxes every struct case.
/// </summary>
public class InputEventTests
{
    static string Describe(InputEvent e) => e switch
    {
        MouseMoveEvent m => $"move {m.Position.X},{m.Position.Y}",
        MouseDownEvent { ClickCount: 2 } d => $"double {d.Button}",
        MouseDownEvent d => $"down {d.Button}",
        MouseUpEvent u => $"up {u.Button}",
        ScrollWheelEvent s => $"scroll {s.Delta.Y}",
        KeyDownEvent { Key: Key.Enter, IsRepeat: false } => "enter",
        KeyDownEvent k => $"key {k.Key} {k.Modifiers}" + (k.IsRepeat ? " repeat" : ""),
        KeyUpEvent k => $"release {k.Key}",
        TextInputEvent t => $"text {t.Text}",
        CompositionEvent { Text.Length: 0 } => "composition ended",
        CompositionEvent c => $"compose {c.Text} [{c.SelectionStart}+{c.SelectionLength}]",
        PointerLeaveEvent => "left",
        WindowFocusEvent { Focused: true } => "activated",
        WindowFocusEvent => "deactivated",
        FileDropEvent f => $"dropped {f.Path} at {f.Position.X},{f.Position.Y}",
        PinchEvent { Phase: PinchPhase.Changed } p => $"pinch {p.Scale}",
        PinchEvent p => $"pinch {p.Phase}",
        _ => "none",
    };

    [Fact]
    public void Patterns_match_each_case_with_its_fields()
    {
        Describe(new MouseMoveEvent(new Point(3, 4))).Should().Be("move 3,4");
        Describe(new MouseDownEvent(default, MouseButton.Right)).Should().Be("down Right");
        Describe(new MouseDownEvent(default, MouseButton.Left, ClickCount: 2)).Should().Be("double Left");
        Describe(new MouseUpEvent(default, MouseButton.Middle)).Should().Be("up Middle");
        Describe(new ScrollWheelEvent(default, new Point(0, -56))).Should().Be("scroll -56");
        Describe(new KeyDownEvent(Key.Enter)).Should().Be("enter");
        Describe(new KeyDownEvent(Key.A, Modifiers.Shift | Modifiers.Control, IsRepeat: true)).Should().Be("key A Shift, Control repeat");
        Describe(new KeyUpEvent(Key.Escape)).Should().Be("release Escape");
        Describe(new TextInputEvent(new Rune(0x1F600))).Should().Be("text 😀");
        Describe(new CompositionEvent("にほ", 1, 1)).Should().Be("compose にほ [1+1]");
        Describe(new CompositionEvent("")).Should().Be("composition ended");
        Describe(new PointerLeaveEvent()).Should().Be("left");
        Describe(new WindowFocusEvent(true)).Should().Be("activated");
        Describe(new WindowFocusEvent(false)).Should().Be("deactivated");
        Describe(new FileDropEvent(new Point(7, 8), "/tmp/a.txt")).Should().Be("dropped /tmp/a.txt at 7,8");
        Describe(new PinchEvent(default, 1.25f, PinchPhase.Changed)).Should().Be("pinch 1.25");
        Describe(new PinchEvent(default, 1, PinchPhase.Ended)).Should().Be("pinch Ended");
        Describe(default).Should().Be("none");
    }

    [Fact]
    public void Each_case_round_trips_and_only_its_own_TryGetValue_succeeds()
    {
        InputEvent e = new KeyDownEvent(Key.Z, Modifiers.Alt);
        e.Kind.Should().Be(InputKind.KeyDown);
        e.HasValue.Should().BeTrue();
        e.TryGetValue(out KeyDownEvent k).Should().BeTrue();
        k.Should().Be(new KeyDownEvent(Key.Z, Modifiers.Alt));
        e.TryGetValue(out KeyUpEvent _).Should().BeFalse();
        e.TryGetValue(out MouseMoveEvent _).Should().BeFalse();
        e.TryGetValue(out TextInputEvent _).Should().BeFalse();
        e.IsPointer.Should().BeFalse();

        InputEvent wheel = new ScrollWheelEvent(new Point(1, 2), new Point(3, 4), Modifiers.Shift);
        wheel.IsPointer.Should().BeTrue();
        wheel.Position.Should().Be(new Point(1, 2));
        wheel.Modifiers.Should().Be(Modifiers.Shift);
        wheel.TryGetValue(out ScrollWheelEvent s).Should().BeTrue();
        s.Should().Be(new ScrollWheelEvent(new Point(1, 2), new Point(3, 4), Modifiers.Shift));

        default(InputEvent).HasValue.Should().BeFalse();
        default(InputEvent).Value.Should().BeNull();

        InputEvent c = new CompositionEvent("abc", 2, 1);
        c.Kind.Should().Be(InputKind.Composition);
        c.TryGetValue(out CompositionEvent ce).Should().BeTrue();
        ce.Should().Be(new CompositionEvent("abc", 2, 1));
        c.TryGetValue(out FileDropEvent _).Should().BeFalse();
        (c == new CompositionEvent(new string("abc".AsSpan()), 2, 1)).Should().BeTrue();
        (c != new CompositionEvent("abd", 2, 1)).Should().BeTrue();

        InputEvent drop = new FileDropEvent(new Point(1, 2), "/x");
        drop.Position.Should().Be(new Point(1, 2));
        drop.IsPointer.Should().BeFalse();
        drop.TryGetValue(out FileDropEvent fd).Should().BeTrue();
        fd.Path.Should().Be("/x");
        drop.TryGetValue(out CompositionEvent _).Should().BeFalse();

        InputEvent text = new TextDropEvent(new Point(3, 4), "hello");
        (text.TryGetValue(out TextDropEvent td) && td == new TextDropEvent(new Point(3, 4), "hello")).Should().BeTrue();
        text.TryGetValue(out FileDropEvent _).Should().BeFalse();
        (text != (InputEvent)new FileDropEvent(new Point(3, 4), "hello")).Should().BeTrue();
        InputEvent over = new DropHoverEvent(new Point(5, 6)), gone = new DropHoverEvent(default, Ended: true);
        (over.TryGetValue(out DropHoverEvent h) && !h.Ended && h.Position == new Point(5, 6)).Should().BeTrue();
        (gone.TryGetValue(out DropHoverEvent g) && g.Ended).Should().BeTrue();
        gone.Kind.Should().Be(InputKind.DropHover);
        over.IsPointer.Should().BeFalse();

        InputEvent momentum = new ScrollWheelEvent(new Point(1, 2), new Point(0, -4), Precise: true) { Phase = ScrollPhase.Momentum };
        (momentum.TryGetValue(out ScrollWheelEvent m) && m.Phase == ScrollPhase.Momentum && m.Precise && m.Delta == new Point(0, -4)).Should().BeTrue();
        (momentum != (InputEvent)new ScrollWheelEvent(new Point(1, 2), new Point(0, -4), Precise: true)).Should().BeTrue("the phase is part of the event");
        var lifted = new ScrollWheelEvent(new Point(1, 2), default, Modifiers.Shift, Precise: true) { Phase = ScrollPhase.Ended, Velocity = new Point(3, -900) };
        ((InputEvent)lifted is ScrollWheelEvent back && back == lifted).Should().BeTrue("the speed the fingers lift at goes with the event");
        InputEvent pinch = new PinchEvent(new Point(7, 8), 0.9f, PinchPhase.Changed, Modifiers.Super);
        pinch.Kind.Should().Be(InputKind.Pinch);
        pinch.IsPointer.Should().BeTrue();
        pinch.Position.Should().Be(new Point(7, 8));
        (pinch.TryGetValue(out PinchEvent p) && p == new PinchEvent(new Point(7, 8), 0.9f, PinchPhase.Changed, Modifiers.Super)).Should().BeTrue();
        pinch.TryGetValue(out ScrollWheelEvent _).Should().BeFalse();
        InputEvent moved = new MouseMoveEvent(new Point(1, 2), Modifiers.None, PointerKind.Touch) { PointerId = 3 };
        InputEvent down = new MouseDownEvent(new Point(1, 2), MouseButton.Left, Modifiers.None, 2, PointerKind.Touch) { PointerId = 255 };
        InputEvent up = new MouseUpEvent(new Point(1, 2), MouseButton.Left, Modifiers.None, PointerKind.Touch) { PointerId = 1, IsCanceled = true };
        (moved.PointerId, down.PointerId, up.PointerId, wheel.PointerId).Should().Be((3, 255, 1, 0));
        (moved.TryGetValue(out MouseMoveEvent mm) && mm.PointerId == 3 && mm.Pointer == PointerKind.Touch).Should().BeTrue();
        (down.TryGetValue(out MouseDownEvent md) && md.PointerId == 255 && md.ClickCount == 2).Should().BeTrue();
        (up.TryGetValue(out MouseUpEvent mu) && mu.PointerId == 1 && mu.IsCanceled).Should().BeTrue();
        (up != (InputEvent)new MouseUpEvent(new Point(1, 2), MouseButton.Left, Modifiers.None, PointerKind.Touch) { PointerId = 1 }).Should().BeTrue();
        (up != (InputEvent)new MouseUpEvent(new Point(1, 2), MouseButton.Left, Modifiers.None, PointerKind.Touch) { PointerId = 2, IsCanceled = true }).Should().BeTrue();
        Unsafe.SizeOf<InputEvent>().Should().Be(40, "the new cases ride in fields the union has");
    }

    [Fact]
    public void Equality_compares_cases_and_fields_without_boxing()
    {
        InputEvent a = new MouseDownEvent(new Point(5, 6), MouseButton.Left, Modifiers.None, 2);
        InputEvent b = new MouseDownEvent(new Point(5, 6), MouseButton.Left, Modifiers.None, 2);
        InputEvent c = new MouseUpEvent(new Point(5, 6), MouseButton.Left);
        (a == b).Should().BeTrue();
        b.GetHashCode().Should().Be(a.GetHashCode());
        (a != c).Should().BeTrue();
        EqualityComparer<InputEvent>.Default.Equals(a, b).Should().BeTrue();
    }

    [Fact]
    public void The_union_contract_is_the_runtimes_on_net11_and_the_polyfill_before()
    {
        var union = typeof(InputEvent).GetInterfaces().Single(i => i.FullName == "System.Runtime.CompilerServices.IUnion");
        var attribute = typeof(InputEvent).GetCustomAttributes(false).Single(a => a.GetType().FullName == "System.Runtime.CompilerServices.UnionAttribute");
#if NET11_0_OR_GREATER
        union.Assembly.Should().BeSameAs(typeof(object).Assembly);
        attribute.GetType().Assembly.Should().BeSameAs(typeof(object).Assembly);
#else
        union.Assembly.Should().BeSameAs(typeof(InputEvent).Assembly);
        union.IsPublic.Should().BeFalse();
#endif
    }

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Fact]
        public void Matching_and_comparing_events_allocates_nothing()
        {
            var events = new InputEvent[]
            {
                new MouseMoveEvent(new Point(1, 1)), new MouseDownEvent(default, MouseButton.Left),
                new MouseUpEvent(default, MouseButton.Left), new ScrollWheelEvent(default, new Point(0, 1)),
                new KeyDownEvent(Key.Tab), new KeyUpEvent(Key.Tab), new TextInputEvent(new Rune('x')),
                new CompositionEvent("ka", 2), new PointerLeaveEvent(), new WindowFocusEvent(false),
            };
            int Run()
            {
                int sum = 0;
                var comparer = EqualityComparer<InputEvent>.Default;
                for (int i = 0; i < 1000; i++)
                {
                    var e = events[i % events.Length];
                    sum += e switch
                    {
                        MouseMoveEvent m => (int)m.Position.X,
                        MouseDownEvent d => d.ClickCount,
                        MouseUpEvent => 3,
                        ScrollWheelEvent s => (int)s.Delta.Y,
                        KeyDownEvent { Key: Key.Tab } => 5,
                        KeyUpEvent k => (int)k.Key,
                        TextInputEvent t => t.Text.Value,
                        CompositionEvent c => c.Text.Length,
                        PointerLeaveEvent => 7,
                        WindowFocusEvent { Focused: false } => 9,
                        _ => 0,
                    };
                    if (comparer.Equals(e, events[(i + 1) % events.Length]))
                    {
                        sum++;
                    }
                }
                return sum;
            }
            for (int i = 0; i < 50; i++)
            {
                Run();
            }

            Allocation.Measure(_ => Run(), 50, 1).Should().Be(0);
        }
    }
}
