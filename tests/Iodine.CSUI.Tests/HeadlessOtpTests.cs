using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The one-time-code field, driven as a person would: typing, pasting, erasing and moving between slots.</summary>
public class HeadlessOtpTests
{
    sealed class Code
    {
        public required OtpField Field;
        public required Node Root;
        public required Node After;
        public Node this[int i] => Field.Slots[i];
    }

    static (TestWindow W, Code C) Make(OtpField field)
    {
        Code? code = null;
        var w = new TestWindow(() =>
        {
            Node root = default, after = default;
            var tree = Div().SizeFull().Children(
                root = field.Root(Div().FlexRow().Gap(4).Children(
                    Enumerable.Range(0, field.Length).Select(_ => field.Input(TextField().W(24).H(24))).ToArray())),
                after = Div().W(24).H(24).Focusable());
            code = new Code { Field = field, Root = root, After = after };
            return tree;
        });
        return (w, code!);
    }

    [Fact]
    public void Typing_fills_a_slot_and_moves_on_and_filling_the_last_completes() => TestWindow.Run(() =>
    {
        var completed = new List<(string, ChangeReason)>();
        var changes = new List<(string, ChangeReason)>();
        var (w, c) = Make(new OtpField(4)
        {
            OnChange = (v, ref d) => changes.Add((v, d.Reason)),
            OnComplete = (v, in d) => completed.Add((v, d.Reason)),
        });
        using var _ = w;
        w.Click(c[0]).Type("1");
        c.Field.Value.Should().Be("1");
        c[0].Text.Should().Be("1");
        w.Focused.Should().Be(c[1]);
        w.Type("234");
        c.Field.Value.Should().Be("1234");
        changes[^1].Should().Be(("1234", ChangeReason.InputChange));
        completed.Should().Equal([("1234", ChangeReason.InputChange)]);
        w.Focused.Should().Be(c[3]);   // the last slot keeps focus, its character selected
        c[3].Selection.Should().Be((0, 1));
        c.Root.States.HasFlag(NodeStates.Complete).Should().BeTrue();
        c[2].States.HasFlag(NodeStates.Filled).Should().BeTrue();
        w.Type("9");   // over the last slot's character: changes it, but the code was already full
        c.Field.Value.Should().Be("1239");
        completed.Should().ContainSingle();
    });

    [Fact]
    public void A_paste_spreads_over_the_slots_from_the_one_pasted_into() => TestWindow.Run(() =>
    {
        var invalid = new List<(string, ChangeReason)>();
        var completed = new List<(string, ChangeReason)>();
        var (w, c) = Make(new OtpField(6)
        {
            OnInvalid = (raw, in d) => invalid.Add((raw.ToString(), d.Reason)),
            OnComplete = (v, in d) => completed.Add((v, d.Reason)),
        });
        using var _ = w;
        w.Click(c[0]);
        w.Host.ClipboardText = "12 34-56";
        w.Key("secondary-v");
        c.Field.Value.Should().Be("123456");
        invalid.Should().Equal([("12 34-56", ChangeReason.InputPaste)]);   // the dash was dropped; whitespace is not a refusal
        completed.Should().Equal([("123456", ChangeReason.InputPaste)]);
        w.Focused.Should().Be(c[5]);
        // Into a later slot: written over from there, the rest kept; a full code replaced by a paste completes again.
        w.Click(c[2]);
        w.Host.ClipboardText = "99";
        w.Key("secondary-v");
        c.Field.Value.Should().Be("129956");
        w.Focused.Should().Be(c[4]);
        completed[^1].Should().Be(("129956", ChangeReason.InputPaste));
        // Nothing the field takes: nothing changes.
        w.Host.ClipboardText = "ab";
        w.Key("secondary-v");
        c.Field.Value.Should().Be("129956");
        w.Focused.Should().Be(c[4]);
    });

    [Fact]
    public void Characters_the_field_does_not_take_are_reported_and_change_nothing() => TestWindow.Run(() =>
    {
        int changes = 0;
        var invalid = new List<string>();
        var (w, c) = Make(new OtpField(4, "12") { OnChange = (_, ref _) => changes++, OnInvalid = (raw, in _) => invalid.Add(raw.ToString()) });
        using var _ = w;
        w.Click(c[0]).Type("a");
        c.Field.Value.Should().Be("12");
        c[0].Text.Should().Be("1");
        w.Focused.Should().Be(c[0]);
        c[0].Selection.Should().Be((0, 1));   // still selected: the next key replaces it
        invalid.Should().Equal(["a"]);
        changes.Should().Be(0);
    });

    [Fact]
    public void Backspace_walks_back_Delete_stays_and_the_shortcut_clears() => TestWindow.Run(() =>
    {
        var reasons = new List<(string, ChangeReason)>();
        var (w, c) = Make(new OtpField(4, "123") { OnChange = (v, ref d) => reasons.Add((v, d.Reason)) });
        using var _ = w;
        w.Tab();
        w.Focused.Should().Be(c[3]);   // Tab enters at the first empty slot
        w.Key(Key.Backspace);            // from an empty slot: the character before goes
        c.Field.Value.Should().Be("12");
        w.Focused.Should().Be(c[2]);
        reasons[^1].Should().Be(("12", ChangeReason.Keyboard));
        w.Key(Key.Left).Key(Key.Backspace);   // from a filled slot: its own character goes, and focus moves back
        c.Field.Value.Should().Be("1");
        w.Focused.Should().Be(c[0]);
        w.Key(Key.Delete);   // its own character goes, focus stays
        c.Field.Value.Should().Be("");
        w.Focused.Should().Be(c[0]);
        int asked = reasons.Count;
        w.Key(Key.Backspace);   // nothing to erase: not asked
        reasons.Count.Should().Be(asked);
        w.Type("5678");
        w.Key(Key.Backspace, ModifierKeys.Primary);
        c.Field.Value.Should().Be("");
        w.Focused.Should().Be(c[0]);
    });

    [Fact]
    public void The_arrow_keys_move_between_slots_and_focus_past_the_first_empty_slot_goes_to_it() => TestWindow.Run(() =>
    {
        var (w, c) = Make(new OtpField(6, "123"));
        using var _ = w;
        w.Click(c[5]);
        w.Focused.Should().Be(c[3]);   // the code fills from the start
        w.Key(Key.Left);
        w.Focused.Should().Be(c[2]);
        c[2].Selection.Should().Be((0, 1));
        w.Key(Key.Right).Key(Key.Right);
        w.Focused.Should().Be(c[3]);   // no further than the first empty slot
        w.Key(Key.Home);
        w.Focused.Should().Be(c[0]);
        w.Key(Key.End);
        w.Focused.Should().Be(c[3]);
        w.Key(Key.Up);
        w.Focused.Should().Be(c[0]);
        w.Key(Key.Right, ModifierKeys.Primary);
        w.Focused.Should().Be(c[3]);
        w.Key(Key.Left, ModifierKeys.Primary);
        w.Focused.Should().Be(c[0]);
        c[4].Focus();
        w.Focused.Should().Be(c[3]);
    });

    [Fact]
    public void Right_to_left_swaps_the_arrows() => TestWindow.Run(() =>
    {
        var (w, c) = Make(new OtpField(4, "12") { Direction = TextDirection.RightToLeft });
        using var _ = w;
        w.Click(c[0]).Key(Key.Left);
        w.Focused.Should().Be(c[1]);
        w.Key(Key.Right);
        w.Focused.Should().Be(c[0]);
    });

    [Fact]
    public void The_field_is_one_Tab_stop() => TestWindow.Run(() =>
    {
        var (w, c) = Make(new OtpField(4, "1"));
        using var _ = w;
        w.Tab();
        w.Focused.Should().Be(c[1]);
        w.Key(Key.Left).Tab();
        w.Focused.Should().Be(c.After);   // leaves from any slot
        w.Tab(backward: true);
        w.Focused.Should().Be(c[1]);      // back at the first empty slot
    });

    [Fact]
    public void A_refused_change_leaves_the_code_and_focus() => TestWindow.Run(() =>
    {
        var (w, c) = Make(new OtpField(4, "12") { OnChange = (_, ref d) => d.Cancel() });
        using var _ = w;
        w.Click(c[2]).Type("3");
        c.Field.Value.Should().Be("12");
        c[2].Text.Should().Be("");
        w.Focused.Should().Be(c[2]);
        w.Key(Key.Backspace);
        c.Field.Value.Should().Be("12");
        w.Focused.Should().Be(c[2]);
    });

    [Fact]
    public void Typing_a_slots_own_character_moves_on_without_a_change() => TestWindow.Run(() =>
    {
        int changes = 0;
        var (w, c) = Make(new OtpField(4, "1234") { OnChange = (_, ref _) => changes++ });
        using var _ = w;
        w.Click(c[1]).Type("2");
        w.Focused.Should().Be(c[2]);
        changes.Should().Be(0);
        w.Click(c[3]).Type("4");
        w.Focused.Should().Be(c[3]);
    });

    [Fact]
    public void Normalize_has_the_last_say_and_letters_can_be_taken() => TestWindow.Run(() =>
    {
        var (w, c) = Make(new OtpField(4) { Validation = OtpValidation.Alpha, Normalize = s => s.ToUpperInvariant() });
        using var _ = w;
        w.Click(c[0]).Type("ab3c");
        c.Field.Value.Should().Be("ABC");
        var signal = Signal("x1 y-z9");
        var (w2, c2) = Make(new OtpField(3, signal) { Validation = OtpValidation.Alphanumeric });
        using var __ = w2;
        c2.Field.Value.Should().Be("x1y");   // a value set from code is shown normalized
        c2[2].Text.Should().Be("y");
    });

    [Fact]
    public void An_input_method_result_and_a_screen_reader_edit_go_through_the_field() => TestWindow.Run(() =>
    {
        var (w, c) = Make(new OtpField(4, "1"));
        using var _ = w;
        w.Click(c[0]);
        w.Window.Dispatch(new CompositionEvent("2", 1, 0));   // beginning over the selected character keeps it
        c.Field.Value.Should().Be("1");
        w.Window.Dispatch(new CompositionEvent(""));
        w.Window.Dispatch(new TextInputEvent(new System.Text.Rune('2')));
        c.Field.Value.Should().Be("2");
        w.Focused.Should().Be(c[1]);
        var slots = w.QueryAll(Role.TextField);
        slots.Count.Should().Be(4);
        w.Do(slots[1], AccessAction.SetValue, "34");
        c.Field.Value.Should().Be("234");
    });

    [Fact]
    public void Read_only_keeps_the_code_and_the_arrows_still_move() => TestWindow.Run(() =>
    {
        var (w, c) = Make(new OtpField(4, "12") { ReadOnly = () => true });
        using var _ = w;
        w.Click(c[1]).Type("5").Key(Key.Backspace).Key(Key.Delete);
        c.Field.Value.Should().Be("12");
        w.Key(Key.Left);
        w.Focused.Should().Be(c[0]);
        c.Root.States.HasFlag(NodeStates.ReadOnly).Should().BeTrue();
        var (w2, c2) = Make(new OtpField(4, "12") { Disabled = () => true });
        using var __ = w2;
        w2.Click(c2[0]).Type("5");
        c2[0].IsFocused.Should().BeFalse();
        c2.Field.Value.Should().Be("12");
    });

    [Fact]
    public void A_character_outside_the_basic_plane_fills_one_slot() => TestWindow.Run(() =>
    {
        var (w, c) = Make(new OtpField(3, "a😀b") { Validation = OtpValidation.None });
        using var _ = w;
        c[1].Text.Should().Be("😀");
        c.Root.States.HasFlag(NodeStates.Complete).Should().BeTrue();
        w.Click(c[1]).Key(Key.Delete);
        c.Field.Value.Should().Be("ab");
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {

        [Theory]
        [InlineData("arrows")]
        [InlineData("type")]
        public void Moving_and_typing_allocate_only_the_code(string scenario) => TestWindow.Run(() =>
        {
            var (w, c) = Make(new OtpField(6, "123456"));
            using var _ = w;
            w.Click(c[2]);
            Action<int> step = scenario == "arrows"
                ? i => w.Key(i % 2 == 0 ? Key.Right : Key.Left)
                : i => w.Type(i % 2 == 0 ? "7" : "3").Key(Key.Left);
            // Each typed character makes the code's string (6 characters: 40 B); nothing else.
            long budget = scenario == "arrows" ? 0 : 60 * 40;
            long bytes = Allocation.Steady(step, 60, 60, budget);
            (bytes <= budget).Should().BeTrue($"{scenario}: {bytes} bytes over 60 steps");
        });
    }
}
