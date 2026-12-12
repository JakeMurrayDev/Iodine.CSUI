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
        var bold = new Toggle { OnChange = (v, ref d) => { asked.Add((v, d.Reason, d.Pointer)); if (refuse) { d.Cancel(); } } };
        Node node = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(node = bold.Root(Item("Bold"))));
        w.Get(Role.Button, "Bold").Has(AccessStates.Checked).Should().BeFalse();
        w.Click(w.Get(Role.Button, "Bold"));
        bold.Pressed.Should().BeTrue();
        w.Get(Role.Button, "Bold").Has(AccessStates.Checked).Should().BeTrue();
        ((node.States & NodeStates.Checked) != 0).Should().BeTrue();
        w.Key(Key.Enter);
        bold.Pressed.Should().BeFalse();
        w.Key(Key.Space);
        bold.Pressed.Should().BeTrue();
        refuse = true;
        w.Click(w.Get(Role.Button, "Bold"));
        bold.Pressed.Should().BeTrue();                         // refused: unchanged
        asked.Should().Equal([(true, ChangeReason.None, PointerKind.Mouse), (false, ChangeReason.None, PointerKind.Keyboard),
             (true, ChangeReason.None, PointerKind.Keyboard), (false, ChangeReason.None, PointerKind.Mouse)]);
    });

    [Fact]
    public void A_disabled_toggle_takes_no_press_and_asks_nothing() => TestWindow.Run(() =>
    {
        var busy = Signal(true);
        int asked = 0;
        var pin = new Toggle { Disabled = () => busy.Value, OnChange = (_, ref _) => asked++ };
        using var w = new TestWindow(() => Div().SizeFull().Child(pin.Root(Item("Pin"))));
        w.Get(Role.Button, "Pin").Has(AccessStates.Disabled).Should().BeTrue();
        w.Click(w.Get(Role.Button, "Pin")).Key(Key.Enter);
        FluentActions.Invoking(() => w.Do(w.Get(Role.Button, "Pin"), AccessAction.Click)).Should().ThrowExactly<InvalidOperationException>();
        pin.Press();
        asked.Should().Be(0);
        pin.Pressed.Should().BeFalse();
        busy.Value = false;
        w.Click(w.Get(Role.Button, "Pin"));
        pin.Pressed.Should().BeTrue();
        asked.Should().Be(1);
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
        FocusedLabel(w).Should().Be("Before");
        w.Tab();
        FocusedLabel(w).Should().Be("Left");             // the first item, not the pressed one
        w.Tab();
        FocusedLabel(w).Should().Be("After");            // one stop: Tab leaves the group
        w.Tab(backward: true);
        FocusedLabel(w).Should().Be("Left");
        w.Key(Key.Right);
        FocusedLabel(w).Should().Be("Center");
        w.Key(Key.Down);                                   // the other axis: not handled
        FocusedLabel(w).Should().Be("Center");
        w.Key(Key.Right, Modifiers.Shift);                 // a modifier: not handled
        FocusedLabel(w).Should().Be("Center");
        w.Key(Key.End);
        FocusedLabel(w).Should().Be("Justify");
        w.Key(Key.Right);                                  // wraps
        FocusedLabel(w).Should().Be("Left");
        w.Key(Key.Left);
        FocusedLabel(w).Should().Be("Justify");
        w.Key(Key.Home);
        FocusedLabel(w).Should().Be("Left");
        // The item focused last is the stop: Tab away and back returns to it.
        w.Key(Key.Right).Key(Key.Right).Tab().Tab(backward: true);
        FocusedLabel(w).Should().Be("Right");
        // A click focuses the item it presses, which becomes the stop.
        w.Click(w.Get(Role.Button, "Center")).Tab().Tab(backward: true);
        FocusedLabel(w).Should().Be("Center");
    });

    [Fact]
    public void The_arrow_keys_pass_over_disabled_toggles_stop_at_the_ends_without_looping_and_swap_right_to_left() => TestWindow.Run(() =>
    {
        var off = Signal(true);
        var g = new ToggleGroup<Align> { Loop = false };
        ToggleGroup<Align>? rtl = null;
        using var w = new TestWindow(() => Div().SizeFull().Children(
            AlignBar(g, () => off.Value),
            Provide(ReadingDirection, TextDirection.RightToLeft, () => AlignBar(rtl = new ToggleGroup<Align>()))));
        w.Tab();
        FocusedLabel(w).Should().Be("Left");
        w.Key(Key.Right);
        FocusedLabel(w).Should().Be("Right");            // Center is disabled
        w.Key(Key.Right).Key(Key.Right);
        FocusedLabel(w).Should().Be("Justify");          // no loop: stays at the end
        off.Value = false;
        w.Key(Key.Left).Key(Key.Left);
        FocusedLabel(w).Should().Be("Center");
        // Right to left: Left moves forward.
        w.Tab();
        FocusedLabel(w).Should().Be("Left");
        rtl!.Orientation.Should().Be(Iodine.CSUI.Orientation.Horizontal);
        w.Key(Key.Left);
        FocusedLabel(w).Should().Be("Center");
        w.QueryAll(Role.Button, "Center").Count.Should().Be(2);
    });

    [Fact]
    public void A_toggle_group_holds_one_value_or_several_and_either_handler_can_refuse() => TestWindow.Run(() =>
    {
        bool refuseGroup = false, refuseToggle = false;
        int groupAsked = 0;
        var one = new ToggleGroup<Align> { OnChange = (_, ref d) => { groupAsked++; if (refuseGroup) { d.Cancel(); } } };
        var many = new ToggleGroup<Align> { Multiple = true };
        using var w = new TestWindow(() => Div().SizeFull().Children(
            one.Root(Div().FlexRow().Children(
                one.Toggle(Align.Left).Root(Item("L1")),
                one.Toggle(Align.Right, onChange: (_, ref d) => { if (refuseToggle) { d.Cancel(); } }).Root(Item("R1")))),
            many.Root(Div().FlexRow().Children(
                many.Toggle(Align.Left).Root(Item("L2")),
                many.Toggle(Align.Right).Root(Item("R2"))))));
        w.Click(w.Get(Role.Button, "L1"));
        one.Value.Value.Should().Equal([Align.Left]);
        w.Click(w.Get(Role.Button, "R1"));
        one.Value.Value.Should().Equal([Align.Right]);      // pressing one lets go of the other
        w.Get(Role.Button, "L1").Has(AccessStates.Checked).Should().BeFalse();
        w.Click(w.Get(Role.Button, "R1"));
        one.Value.Value.Should().BeEmpty();                     // and pressing the pressed one leaves none
        refuseToggle = true;
        w.Click(w.Get(Role.Button, "R1"));
        one.Value.Value.Should().BeEmpty();
        groupAsked.Should().Be(3);                       // the toggle refused: the group wasn't asked
        refuseToggle = false;
        refuseGroup = true;
        w.Click(w.Get(Role.Button, "R1"));
        one.Value.Value.Should().BeEmpty();
        groupAsked.Should().Be(4);

        w.Click(w.Get(Role.Button, "R2")).Click(w.Get(Role.Button, "L2"));
        many.Value.Value.Should().Equal([Align.Right, Align.Left]);
        w.Click(w.Get(Role.Button, "R2"));
        many.Value.Value.Should().Equal([Align.Left]);
    });

    [Fact]
    public void Space_presses_a_grouped_toggle_on_key_down_once_however_long_it_is_held() => TestWindow.Run(() =>
    {
        var g = new ToggleGroup<Align>();
        using var w = new TestWindow(() => Div().SizeFull().Child(AlignBar(g)));
        w.Tab();
        w.Window.Dispatch(new KeyDownEvent(Key.Space));
        g.Value.Value.Should().Equal([Align.Left]);         // on key down
        w.Window.Dispatch(new KeyDownEvent(Key.Space, IsRepeat: true));
        w.Window.Dispatch(new KeyUpEvent(Key.Space));
        g.Value.Value.Should().Equal([Align.Left]);         // not again on repeat or key up
        w.Key(Key.Enter);
        g.Value.Value.Should().BeEmpty();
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
        FocusedLabel(w).Should().Be("Center");
        w.Click(w.Get(Role.Button, "Center"));
        off.Value = true;                                  // the stop is disabled: the first that isn't takes over
        w.Window.SetFocus(default);
        w.Tab();
        FocusedLabel(w).Should().Be("Left");
        show.Value = false;                                // the stop is removed
        w.Window.SetFocus(default);
        w.Tab();
        FocusedLabel(w).Should().Be("Right");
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
        FocusedLabel(w).Should().Be("Save");
        busy.Value = true;
        FocusedLabel(w).Should().Be("Save");             // keeps focus while busy
        w.Key(Key.Enter).Key(Key.Space);
        saved.Should().Be(0);
        w.Tab();
        FocusedLabel(w).Should().Be("After");            // Undo is disabled and not focusable
        w.Tab(backward: true);
        FocusedLabel(w).Should().Be("Save");
        busy.Value = false;
        w.Key(Key.Enter);
        saved.Should().Be(1);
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
        presence.Mounted.Should().BeFalse();
        open.Value = true;
        presence.Mounted.Should().BeTrue();
        presence.Status.Should().Be(TransitionStatus.Starting);
        w.Draw();
        part.Background.Should().Be(Red);                // the first frame shows the starting style
        w.Advance(TimeSpan.FromMilliseconds(20));
        presence.Status.Should().Be(TransitionStatus.None);
        part.IsTransitioning().Should().BeTrue();
        w.Advance(TimeSpan.FromMilliseconds(120));
        part.Background.Should().Be(Blue);
        done.Should().Equal([true]);

        open.Value = false;
        presence.Status.Should().Be(TransitionStatus.Ending);
        presence.Mounted.Should().BeTrue();
        w.Advance(TimeSpan.FromMilliseconds(50));
        presence.Mounted.Should().BeTrue();                     // still animating out
        part.IsAlive.Should().BeTrue();
        w.Advance(TimeSpan.FromMilliseconds(100));
        presence.Mounted.Should().BeFalse();
        part.IsAlive.Should().BeFalse();
        presence.Status.Should().Be(TransitionStatus.None);
        done.Should().Equal([true, false]);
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
        presence.Mounted.Should().BeTrue();
        presence.Status.Should().Be(TransitionStatus.None);   // open from the start: no Starting
        w.Advance(TimeSpan.FromMilliseconds(20));
        done.Should().Equal([true]);
        var first = part;
        open.Value = false;
        w.Advance(TimeSpan.FromMilliseconds(40));
        open.Value = true;
        w.Advance(TimeSpan.FromMilliseconds(200));
        presence.Mounted.Should().BeTrue();
        part.Should().Be(first);                         // the same node, turned back
        part.Background.Should().Be(Blue);
        done.Should().Equal([true, true]);                  // no close completed
    });

    // ---------------------------------------------------------------- typeahead

    [Fact]
    public void Typeahead_matches_a_prefix_cycles_one_letter_and_starts_over_after_a_pause() => TestWindow.Run(() =>
    {
        string[] labels = ["Apple", "Banana", "Blueberry", "Cherry", "Avocado"];
        int current = -1;
        var t = new Typeahead(() => labels.Length, i => labels[i]) { Current = () => current, Matched = i => current = i };
        void Type(string s) { foreach (var r in s.EnumerateRunes()) { t.Text(new TextInputEvent(r)); } }
        Type("b");
        current.Should().Be(1);
        Type("l");
        current.Should().Be(2);                          // "bl"
        Dispatcher.Current.AdvanceTime(TimeSpan.FromSeconds(1));
        Dispatcher.Current.RunDue();
        t.IsTyping.Should().BeFalse();
        Type("a");
        current.Should().Be(4);                          // after the current item, wrapping
        Type("a");
        current.Should().Be(0);                          // the same letter again cycles
        Type("ax");
        t.IsTyping.Should().BeFalse();                          // no match: let go
        string[] doubled = ["Aaron", "Abby", "Anna"];
        int at = -1;
        var u = new Typeahead(() => doubled.Length, i => doubled[i]) { Current = () => at, Matched = i => at = i };
        u.Text(new TextInputEvent(new System.Text.Rune('a')));
        u.Text(new TextInputEvent(new System.Text.Rune('a')));
        at.Should().Be(0);                               // "aa" adds up, as a label starts with a doubled letter
    });

    // ---------------------------------------------------------------- change details

    [Fact]
    public void Change_details_are_equal_by_value_and_record_a_cancel() => TestWindow.Run(() =>
    {
        var a = new ChangeDetails(ChangeReason.EscapeKey, PointerKind.Keyboard);
        var b = a;
        b.Should().Be(a);
        b.Cancel();
        b.IsCanceled.Should().BeTrue();
        b.Should().NotBe(a);
        b.AllowPropagation();
        b.IsPropagationAllowed.Should().BeTrue();
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {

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
            if (scenario == "standalone")
            {
                w.Tab();
            }

            Action<int> step = scenario switch
            {
                "arrows" => i => w.Key(i % 7 < 4 ? Key.Right : Key.Left),
                "enter" => i => w.Key(i % 3 == 0 ? Key.Right : Key.Enter),
                "space" => i => w.Key(i % 3 == 0 ? Key.Right : Key.Space),
                _ => _ => w.Key(Key.Space),
            };
            long bytes = Allocation.Steady(step, 200, 300);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 300 key presses");
        });
    }
}
