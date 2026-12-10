using System.Text;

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
        _ => "none",
    };

    [Fact]
    public void Patterns_match_each_case_with_its_fields()
    {
        Assert.Equal("move 3,4", Describe(new MouseMoveEvent(new Point(3, 4))));
        Assert.Equal("down Right", Describe(new MouseDownEvent(default, MouseButton.Right)));
        Assert.Equal("double Left", Describe(new MouseDownEvent(default, MouseButton.Left, ClickCount: 2)));
        Assert.Equal("up Middle", Describe(new MouseUpEvent(default, MouseButton.Middle)));
        Assert.Equal("scroll -56", Describe(new ScrollWheelEvent(default, new Point(0, -56))));
        Assert.Equal("enter", Describe(new KeyDownEvent(Key.Enter)));
        Assert.Equal("key A Shift, Control repeat", Describe(new KeyDownEvent(Key.A, Modifiers.Shift | Modifiers.Control, IsRepeat: true)));
        Assert.Equal("release Escape", Describe(new KeyUpEvent(Key.Escape)));
        Assert.Equal("text 😀", Describe(new TextInputEvent(new Rune(0x1F600))));
        Assert.Equal("compose にほ [1+1]", Describe(new CompositionEvent("にほ", 1, 1)));
        Assert.Equal("composition ended", Describe(new CompositionEvent("")));
        Assert.Equal("left", Describe(new PointerLeaveEvent()));
        Assert.Equal("activated", Describe(new WindowFocusEvent(true)));
        Assert.Equal("deactivated", Describe(new WindowFocusEvent(false)));
        Assert.Equal("dropped /tmp/a.txt at 7,8", Describe(new FileDropEvent(new Point(7, 8), "/tmp/a.txt")));
        Assert.Equal("none", Describe(default));
    }

    [Fact]
    public void Each_case_round_trips_and_only_its_own_TryGetValue_succeeds()
    {
        InputEvent e = new KeyDownEvent(Key.Z, Modifiers.Alt);
        Assert.Equal(InputKind.KeyDown, e.Kind);
        Assert.True(e.HasValue);
        Assert.True(e.TryGetValue(out KeyDownEvent k));
        Assert.Equal(new KeyDownEvent(Key.Z, Modifiers.Alt), k);
        Assert.False(e.TryGetValue(out KeyUpEvent _));
        Assert.False(e.TryGetValue(out MouseMoveEvent _));
        Assert.False(e.TryGetValue(out TextInputEvent _));
        Assert.False(e.IsPointer);

        InputEvent wheel = new ScrollWheelEvent(new Point(1, 2), new Point(3, 4), Modifiers.Shift);
        Assert.True(wheel.IsPointer);
        Assert.Equal(new Point(1, 2), wheel.Position);
        Assert.Equal(Modifiers.Shift, wheel.Modifiers);
        Assert.True(wheel.TryGetValue(out ScrollWheelEvent s));
        Assert.Equal(new ScrollWheelEvent(new Point(1, 2), new Point(3, 4), Modifiers.Shift), s);

        Assert.False(default(InputEvent).HasValue);
        Assert.Null(default(InputEvent).Value);

        InputEvent c = new CompositionEvent("abc", 2, 1);
        Assert.Equal(InputKind.Composition, c.Kind);
        Assert.True(c.TryGetValue(out CompositionEvent ce));
        Assert.Equal(new CompositionEvent("abc", 2, 1), ce);
        Assert.False(c.TryGetValue(out FileDropEvent _));
        Assert.True(c == new CompositionEvent(new string("abc".AsSpan()), 2, 1));   // text compares by value
        Assert.True(c != new CompositionEvent("abd", 2, 1));

        InputEvent drop = new FileDropEvent(new Point(1, 2), "/x");
        Assert.Equal(new Point(1, 2), drop.Position);
        Assert.False(drop.IsPointer);
        Assert.True(drop.TryGetValue(out FileDropEvent fd));
        Assert.Equal("/x", fd.Path);
        Assert.False(drop.TryGetValue(out CompositionEvent _));

        InputEvent text = new TextDropEvent(new Point(3, 4), "hello");
        Assert.True(text.TryGetValue(out TextDropEvent td) && td == new TextDropEvent(new Point(3, 4), "hello"));
        Assert.False(text.TryGetValue(out FileDropEvent _));
        Assert.True(text != (InputEvent)new FileDropEvent(new Point(3, 4), "hello"));
        InputEvent over = new DropHoverEvent(new Point(5, 6)), gone = new DropHoverEvent(default, Ended: true);
        Assert.True(over.TryGetValue(out DropHoverEvent h) && !h.Ended && h.Position == new Point(5, 6));
        Assert.True(gone.TryGetValue(out DropHoverEvent g) && g.Ended);
        Assert.Equal(InputKind.DropHover, gone.Kind);
        Assert.False(over.IsPointer);
    }

    [Fact]
    public void Equality_compares_cases_and_fields_without_boxing()
    {
        InputEvent a = new MouseDownEvent(new Point(5, 6), MouseButton.Left, Modifiers.None, 2);
        InputEvent b = new MouseDownEvent(new Point(5, 6), MouseButton.Left, Modifiers.None, 2);
        InputEvent c = new MouseUpEvent(new Point(5, 6), MouseButton.Left);
        Assert.True(a == b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.True(a != c);
        Assert.True(EqualityComparer<InputEvent>.Default.Equals(a, b));   // IEquatable: the comparer does not box
    }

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
                if (comparer.Equals(e, events[(i + 1) % events.Length])) sum++;
            }
            return sum;
        }
        for (int i = 0; i < 50; i++) Run();
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        Run();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - a0);
    }

    [Fact]
    public void The_union_contract_is_the_runtimes_on_net11_and_the_polyfill_before()
    {
        var union = typeof(InputEvent).GetInterfaces().Single(i => i.FullName == "System.Runtime.CompilerServices.IUnion");
        var attribute = typeof(InputEvent).GetCustomAttributes(false).Single(a => a.GetType().FullName == "System.Runtime.CompilerServices.UnionAttribute");
#if NET11_0_OR_GREATER
        Assert.Same(typeof(object).Assembly, union.Assembly);
        Assert.Same(typeof(object).Assembly, attribute.GetType().Assembly);
#else
        Assert.Same(typeof(InputEvent).Assembly, union.Assembly);   // internal polyfill
        Assert.False(union.IsPublic);
#endif
    }
}
