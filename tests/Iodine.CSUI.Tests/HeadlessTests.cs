using System.Collections.Immutable;
using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The headless primitives' foundations, driven as a person would: the composite group's one Tab stop and arrow
/// keys, change details and cancelling, the button behaviour, enter and exit states, typeahead.
/// </summary>
public class HeadlessTests
{
    static readonly Rgba Red = new(1, 0, 0, 1), Blue = new(0, 0, 1, 1);

    static Node Item(string label) => Div().W(40).H(30).Label(label);

    static string FocusedLabel(TestWindow w) => w.Tree.Focus?.Name ?? "";

    // ---------------------------------------------------------------- toggle

    [Fact]
    public void A_toggle_turns_on_and_off_by_click_Enter_and_Space_and_its_handler_can_refuse() => TestWindow.Run(() =>
    {
        bool refuse = false;
        var asked = new List<(bool Value, ChangeReason Reason, PointerKind? Pointer)>();
        var bold = new Toggle { OnChange = (v, ref d) => { asked.Add((v, d.Reason, d.Pointer)); if (refuse) d.Cancel(); } };
        Node node = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(node = bold.Root(Item("Bold"))));
        Assert.False(w.Get(Role.Button, "Bold").Has(AccessStates.Checked));
        w.Click(w.Get(Role.Button, "Bold"));
        Assert.True(bold.Pressed);
        Assert.True(w.Get(Role.Button, "Bold").Has(AccessStates.Checked));
        Assert.True((node.States & NodeStates.Checked) != 0);
        w.Key(Key.Enter);
        Assert.False(bold.Pressed);
        w.Key(Key.Space);
        Assert.True(bold.Pressed);
        refuse = true;
        w.Click(w.Get(Role.Button, "Bold"));
        Assert.True(bold.Pressed);                         // refused: unchanged
        Assert.Equal(
            [(true, ChangeReason.None, PointerKind.Mouse), (false, ChangeReason.None, PointerKind.Keyboard),
             (true, ChangeReason.None, PointerKind.Keyboard), (false, ChangeReason.None, PointerKind.Mouse)],
            asked);
    });

    [Fact]
    public void A_disabled_toggle_takes_no_press_and_asks_nothing() => TestWindow.Run(() =>
    {
        var busy = Signal(true);
        int asked = 0;
        var pin = new Toggle { Disabled = () => busy.Value, OnChange = (_, ref _) => asked++ };
        using var w = new TestWindow(() => Div().SizeFull().Child(pin.Root(Item("Pin"))));
        Assert.True(w.Get(Role.Button, "Pin").Has(AccessStates.Disabled));
        w.Click(w.Get(Role.Button, "Pin")).Key(Key.Enter);
        Assert.Throws<InvalidOperationException>(() => w.Do(w.Get(Role.Button, "Pin"), AccessAction.Click));
        pin.Press();
        Assert.Equal(0, asked);
        Assert.False(pin.Pressed);
        busy.Value = false;
        w.Click(w.Get(Role.Button, "Pin"));
        Assert.True(pin.Pressed);
        Assert.Equal(1, asked);
    });

    // ---------------------------------------------------------------- toggle group and the composite

    enum Align { Left, Center, Right, Justify }

    static Node AlignBar(ToggleGroup<Align> g, Func<bool>? centerDisabled = null) => g.Root(Div().FlexRow().Children(
        g.Toggle(Align.Left).Root(Item("Left")),
        g.Toggle(Align.Center, centerDisabled).Root(Item("Center")),
        g.Toggle(Align.Right).Root(Item("Right")),
        g.Toggle(Align.Justify).Root(Item("Justify"))));

    [Fact]
    public void A_toggle_group_is_one_Tab_stop_that_the_arrow_keys_move_through() => TestWindow.Run(() =>
    {
        var g = new ToggleGroup<Align>(Align.Right);
        using var w = new TestWindow(() => Div().SizeFull().Children(
            Div().W(40).H(30).OnClick(_ => { }).Label("Before"),
            AlignBar(g),
            Div().W(40).H(30).OnClick(_ => { }).Label("After")));
        w.Tab();
        Assert.Equal("Before", FocusedLabel(w));
        w.Tab();
        Assert.Equal("Left", FocusedLabel(w));             // the first item, not the pressed one
        w.Tab();
        Assert.Equal("After", FocusedLabel(w));            // one stop: Tab leaves the group
        w.Tab(backward: true);
        Assert.Equal("Left", FocusedLabel(w));
        w.Key(Key.Right);
        Assert.Equal("Center", FocusedLabel(w));
        w.Key(Key.Down);                                   // the other axis: not handled
        Assert.Equal("Center", FocusedLabel(w));
        w.Key(Key.Right, Modifiers.Shift);                 // a modifier: not handled
        Assert.Equal("Center", FocusedLabel(w));
        w.Key(Key.End);
        Assert.Equal("Justify", FocusedLabel(w));
        w.Key(Key.Right);                                  // wraps
        Assert.Equal("Left", FocusedLabel(w));
        w.Key(Key.Left);
        Assert.Equal("Justify", FocusedLabel(w));
        w.Key(Key.Home);
        Assert.Equal("Left", FocusedLabel(w));
        // The item focused last is the stop: Tab away and back returns to it.
        w.Key(Key.Right).Key(Key.Right).Tab().Tab(backward: true);
        Assert.Equal("Right", FocusedLabel(w));
        // A click focuses the item it presses, which becomes the stop.
        w.Click(w.Get(Role.Button, "Center")).Tab().Tab(backward: true);
        Assert.Equal("Center", FocusedLabel(w));
    });

    [Fact]
    public void The_arrow_keys_pass_over_disabled_toggles_stop_at_the_ends_without_looping_and_swap_right_to_left() => TestWindow.Run(() =>
    {
        var off = Signal(true);
        var g = new ToggleGroup<Align> { Loop = false };
        ToggleGroup<Align>? rtl = null;
        using var w = new TestWindow(() => Div().SizeFull().Children(
            AlignBar(g, () => off.Value),
            Provide(Primitives.Direction, TextDirection.RightToLeft, () => AlignBar(rtl = new ToggleGroup<Align>()))));
        w.Tab();
        Assert.Equal("Left", FocusedLabel(w));
        w.Key(Key.Right);
        Assert.Equal("Right", FocusedLabel(w));            // Center is disabled
        w.Key(Key.Right).Key(Key.Right);
        Assert.Equal("Justify", FocusedLabel(w));          // no loop: stays at the end
        off.Value = false;
        w.Key(Key.Left).Key(Key.Left);
        Assert.Equal("Center", FocusedLabel(w));
        // Right to left: Left moves forward.
        w.Tab();
        Assert.Equal("Left", FocusedLabel(w));
        Assert.Equal(Iodine.CSUI.Orientation.Horizontal, rtl!.Orientation);
        w.Key(Key.Left);
        Assert.Equal("Center", FocusedLabel(w));
        Assert.Equal(2, w.QueryAll(Role.Button, "Center").Count);
    });

    [Fact]
    public void A_toggle_group_holds_one_value_or_several_and_either_handler_can_refuse() => TestWindow.Run(() =>
    {
        bool refuseGroup = false, refuseToggle = false;
        int groupAsked = 0;
        var one = new ToggleGroup<Align> { OnChange = (_, ref d) => { groupAsked++; if (refuseGroup) d.Cancel(); } };
        var many = new ToggleGroup<Align> { Multiple = true };
        using var w = new TestWindow(() => Div().SizeFull().Children(
            one.Root(Div().FlexRow().Children(
                one.Toggle(Align.Left).Root(Item("L1")),
                one.Toggle(Align.Right, onChange: (_, ref d) => { if (refuseToggle) d.Cancel(); }).Root(Item("R1")))),
            many.Root(Div().FlexRow().Children(
                many.Toggle(Align.Left).Root(Item("L2")),
                many.Toggle(Align.Right).Root(Item("R2"))))));
        w.Click(w.Get(Role.Button, "L1"));
        Assert.Equal([Align.Left], one.Value.Value);
        w.Click(w.Get(Role.Button, "R1"));
        Assert.Equal([Align.Right], one.Value.Value);      // pressing one lets go of the other
        Assert.False(w.Get(Role.Button, "L1").Has(AccessStates.Checked));
        w.Click(w.Get(Role.Button, "R1"));
        Assert.Empty(one.Value.Value);                     // and pressing the pressed one leaves none
        refuseToggle = true;
        w.Click(w.Get(Role.Button, "R1"));
        Assert.Empty(one.Value.Value);
        Assert.Equal(3, groupAsked);                       // the toggle refused: the group wasn't asked
        refuseToggle = false;
        refuseGroup = true;
        w.Click(w.Get(Role.Button, "R1"));
        Assert.Empty(one.Value.Value);
        Assert.Equal(4, groupAsked);

        w.Click(w.Get(Role.Button, "R2")).Click(w.Get(Role.Button, "L2"));
        Assert.Equal([Align.Right, Align.Left], many.Value.Value);
        w.Click(w.Get(Role.Button, "R2"));
        Assert.Equal([Align.Left], many.Value.Value);
    });

    [Fact]
    public void Space_presses_a_grouped_toggle_on_key_down_once_however_long_it_is_held() => TestWindow.Run(() =>
    {
        var g = new ToggleGroup<Align>();
        using var w = new TestWindow(() => Div().SizeFull().Child(AlignBar(g)));
        w.Tab();
        w.Window.Dispatch(new KeyDownEvent(Key.Space));
        Assert.Equal([Align.Left], g.Value.Value);         // on key down
        w.Window.Dispatch(new KeyDownEvent(Key.Space, IsRepeat: true));
        w.Window.Dispatch(new KeyUpEvent(Key.Space));
        Assert.Equal([Align.Left], g.Value.Value);         // not again on repeat or key up
        w.Key(Key.Enter);
        Assert.Empty(g.Value.Value);
    });

    [Fact]
    public void The_Tab_stop_moves_off_an_item_that_is_disabled_or_removed() => TestWindow.Run(() =>
    {
        var off = Signal(false);
        var show = Signal(true);
        var g = new ToggleGroup<Align>();
        using var w = new TestWindow(() => Div().SizeFull().Child(g.Root(Div().FlexRow().Children(
            Div().Show(() => show.Value, () => g.Toggle(Align.Left).Root(Item("Left"))),
            g.Toggle(Align.Center, () => off.Value).Root(Item("Center")),
            g.Toggle(Align.Right).Root(Item("Right"))))));
        w.Tab().Key(Key.Right);
        Assert.Equal("Center", FocusedLabel(w));
        w.Click(w.Get(Role.Button, "Center"));
        off.Value = true;                                  // the stop is disabled: the first that isn't takes over
        w.Window.SetFocus(default);
        w.Tab();
        Assert.Equal("Left", FocusedLabel(w));
        show.Value = false;                                // the stop is removed
        w.Window.SetFocus(default);
        w.Tab();
        Assert.Equal("Right", FocusedLabel(w));
    });

    /// <summary>
    /// Once warm, moving through a group with the arrow keys, and pressing its toggles with Enter and Space, allocate
    /// nothing: frames included. A one-value group's value is the toggle's own one-value array, made with the toggle.
    /// </summary>
    [Theory]
    [InlineData("arrows"), InlineData("enter"), InlineData("space"), InlineData("standalone")]
    public void Moving_through_a_group_and_pressing_its_toggles_allocates_nothing(string scenario) => TestWindow.Run(() =>
    {
        var g = new ToggleGroup<Align>();
        var alone = new Toggle();
        using var w = new TestWindow(() => Div().SizeFull().Children(
            AlignBar(g),
            alone.Root(Item("Alone").Bg(Blue).When(NodeStates.Checked, s => s.Bg(Red)))));
        w.Tab();
        if (scenario == "standalone") w.Tab();
        Action<int> step = scenario switch
        {
            "arrows" => i => w.Key(i % 7 < 4 ? Key.Right : Key.Left),
            "enter" => i => w.Key(i % 3 == 0 ? Key.Right : Key.Enter),
            "space" => i => w.Key(i % 3 == 0 ? Key.Right : Key.Space),
            _ => _ => w.Key(Key.Space),
        };
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int n = 0;
        while (n < 200 || System.Diagnostics.Stopwatch.GetElapsedTime(start) < TimeSpan.FromMilliseconds(400)) step(n++);
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = n; i < n + 300; i++) step(i);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - a0;
        Assert.True(bytes == 0, $"{scenario}: {bytes} bytes over 300 key presses");
    });

    // ---------------------------------------------------------------- button

    [Fact]
    public void A_button_focusable_when_disabled_keeps_its_Tab_stop_but_takes_no_press() => TestWindow.Run(() =>
    {
        var busy = Signal(false);
        int saved = 0;
        using var w = new TestWindow(() => Div().SizeFull().Children(
            new Button { Disabled = () => busy.Value, FocusableWhenDisabled = true }.Root(Item("Save").OnClick(_ => saved++)),
            new Button { Disabled = () => busy.Value }.Root(Item("Undo").OnClick(_ => { })),
            Div().W(40).H(30).OnClick(_ => { }).Label("After")));
        w.Tab();
        Assert.Equal("Save", FocusedLabel(w));
        busy.Value = true;
        Assert.Equal("Save", FocusedLabel(w));             // keeps focus while busy
        w.Key(Key.Enter).Key(Key.Space);
        Assert.Equal(0, saved);
        w.Tab();
        Assert.Equal("After", FocusedLabel(w));            // Undo is disabled and not focusable
        w.Tab(backward: true);
        Assert.Equal("Save", FocusedLabel(w));
        busy.Value = false;
        w.Key(Key.Enter);
        Assert.Equal(1, saved);
    });

    // ---------------------------------------------------------------- presence

    [Fact]
    public void Opening_shows_the_starting_state_for_one_frame_and_closing_keeps_the_part_until_it_has_animated_out() => TestWindow.Run(() =>
    {
        var open = Signal(false);
        var done = new List<bool>();
        Presence presence = null!;
        Node part = default;
        using var w = new TestWindow(() =>
        {
            presence = new Presence(() => open.Value) { Completed = done.Add };
            return Div().SizeFull().Show(() => presence.Mounted, () => part = presence.Part(Div().W(50).H(50).Bg(Blue)
                .When(NodeStates.Starting, s => s.Bg(Red)).When(NodeStates.Ending, s => s.Bg(Red))
                .Transition(StyleProps.Background, 100, Easing.Linear)));
        });
        Assert.False(presence.Mounted);
        open.Value = true;
        Assert.True(presence.Mounted);
        Assert.Equal(TransitionStatus.Starting, presence.Status);
        w.Draw();
        Assert.Equal(Red, part.Background);                // the first frame shows the starting style
        w.Advance(TimeSpan.FromMilliseconds(20));
        Assert.Equal(TransitionStatus.None, presence.Status);
        Assert.True(part.IsTransitioning());
        w.Advance(TimeSpan.FromMilliseconds(120));
        Assert.Equal(Blue, part.Background);
        Assert.Equal([true], done);

        open.Value = false;
        Assert.Equal(TransitionStatus.Ending, presence.Status);
        Assert.True(presence.Mounted);
        w.Advance(TimeSpan.FromMilliseconds(50));
        Assert.True(presence.Mounted);                     // still animating out
        Assert.True(part.IsAlive);
        w.Advance(TimeSpan.FromMilliseconds(100));
        Assert.False(presence.Mounted);
        Assert.False(part.IsAlive);
        Assert.Equal(TransitionStatus.None, presence.Status);
        Assert.Equal([true, false], done);
    });

    [Fact]
    public void Reopening_as_it_animates_out_keeps_the_part_and_an_initially_open_part_does_not_animate_in() => TestWindow.Run(() =>
    {
        var open = Signal(true);
        var done = new List<bool>();
        Presence presence = null!;
        Node part = default;
        using var w = new TestWindow(() =>
        {
            presence = new Presence(() => open.Value) { Completed = done.Add };
            return Div().SizeFull().Show(() => presence.Mounted, () => part = presence.Part(Div().W(50).H(50).Bg(Blue)
                .When(NodeStates.Ending, s => s.Bg(Red)).Transition(StyleProps.Background, 100, Easing.Linear)));
        });
        Assert.True(presence.Mounted);
        Assert.Equal(TransitionStatus.None, presence.Status);   // open from the start: no Starting
        w.Advance(TimeSpan.FromMilliseconds(20));
        Assert.Equal([true], done);
        var first = part;
        open.Value = false;
        w.Advance(TimeSpan.FromMilliseconds(40));
        open.Value = true;
        w.Advance(TimeSpan.FromMilliseconds(200));
        Assert.True(presence.Mounted);
        Assert.Equal(first, part);                         // the same node, turned back
        Assert.Equal(Blue, part.Background);
        Assert.Equal([true, true], done);                  // no close completed
    });

    // ---------------------------------------------------------------- typeahead

    [Fact]
    public void Typeahead_matches_a_prefix_cycles_one_letter_and_starts_over_after_a_pause() => TestWindow.Run(() =>
    {
        string[] labels = ["Apple", "Banana", "Blueberry", "Cherry", "Avocado"];
        int current = -1;
        var t = new Typeahead(() => labels.Length, i => labels[i]) { Current = () => current, Matched = i => current = i };
        void Type(string s) { foreach (var r in s.EnumerateRunes()) t.Text(new TextInputEvent(r)); }
        Type("b");
        Assert.Equal(1, current);
        Type("l");
        Assert.Equal(2, current);                          // "bl"
        Dispatcher.Current.AdvanceTime(TimeSpan.FromSeconds(1));
        Dispatcher.Current.RunDue();
        Assert.False(t.IsTyping);
        Type("a");
        Assert.Equal(4, current);                          // after the current item, wrapping
        Type("a");
        Assert.Equal(0, current);                          // the same letter again cycles
        Type("ax");
        Assert.False(t.IsTyping);                          // no match: let go
        string[] doubled = ["Aaron", "Abby", "Anna"];
        int at = -1;
        var u = new Typeahead(() => doubled.Length, i => doubled[i]) { Current = () => at, Matched = i => at = i };
        u.Text(new TextInputEvent(new System.Text.Rune('a')));
        u.Text(new TextInputEvent(new System.Text.Rune('a')));
        Assert.Equal(0, at);                               // "aa" adds up, as a label starts with a doubled letter
    });

    // ---------------------------------------------------------------- change details

    [Fact]
    public void Change_details_are_equal_by_value_and_record_a_cancel() => TestWindow.Run(() =>
    {
        var a = new ChangeDetails(ChangeReason.EscapeKey, PointerKind.Keyboard);
        var b = a;
        Assert.Equal(a, b);
        b.Cancel();
        Assert.True(b.IsCanceled);
        Assert.NotEqual(a, b);
        b.AllowPropagation();
        Assert.True(b.IsPropagationAllowed);
    });
}
