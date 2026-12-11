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
        Assert.Equal("1", c.Field.Value);
        Assert.Equal("1", c[0].Text);
        Assert.Equal(c[1], w.Focused);
        w.Type("234");
        Assert.Equal("1234", c.Field.Value);
        Assert.Equal(("1234", ChangeReason.InputChange), changes[^1]);
        Assert.Equal([("1234", ChangeReason.InputChange)], completed);
        Assert.Equal(c[3], w.Focused);   // the last slot keeps focus, its character selected
        Assert.Equal((0, 1), c[3].Selection);
        Assert.True(c.Root.States.HasFlag(NodeStates.Complete));
        Assert.True(c[2].States.HasFlag(NodeStates.Filled));
        w.Type("9");   // over the last slot's character: changes it, but the code was already full
        Assert.Equal("1239", c.Field.Value);
        Assert.Single(completed);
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
        Assert.Equal("123456", c.Field.Value);
        Assert.Equal([("12 34-56", ChangeReason.InputPaste)], invalid);   // the dash was dropped; whitespace is not a refusal
        Assert.Equal([("123456", ChangeReason.InputPaste)], completed);
        Assert.Equal(c[5], w.Focused);
        // Into a later slot: written over from there, the rest kept; a full code replaced by a paste completes again.
        w.Click(c[2]);
        w.Host.ClipboardText = "99";
        w.Key("secondary-v");
        Assert.Equal("129956", c.Field.Value);
        Assert.Equal(c[4], w.Focused);
        Assert.Equal(("129956", ChangeReason.InputPaste), completed[^1]);
        // Nothing the field takes: nothing changes.
        w.Host.ClipboardText = "ab";
        w.Key("secondary-v");
        Assert.Equal("129956", c.Field.Value);
        Assert.Equal(c[4], w.Focused);
    });

    [Fact]
    public void Characters_the_field_does_not_take_are_reported_and_change_nothing() => TestWindow.Run(() =>
    {
        int changes = 0;
        var invalid = new List<string>();
        var (w, c) = Make(new OtpField(4, "12") { OnChange = (_, ref _) => changes++, OnInvalid = (raw, in _) => invalid.Add(raw.ToString()) });
        using var _ = w;
        w.Click(c[0]).Type("a");
        Assert.Equal("12", c.Field.Value);
        Assert.Equal("1", c[0].Text);
        Assert.Equal(c[0], w.Focused);
        Assert.Equal((0, 1), c[0].Selection);   // still selected: the next key replaces it
        Assert.Equal(["a"], invalid);
        Assert.Equal(0, changes);
    });

    [Fact]
    public void Backspace_walks_back_Delete_stays_and_the_shortcut_clears() => TestWindow.Run(() =>
    {
        var reasons = new List<(string, ChangeReason)>();
        var (w, c) = Make(new OtpField(4, "123") { OnChange = (v, ref d) => reasons.Add((v, d.Reason)) });
        using var _ = w;
        w.Tab();
        Assert.Equal(c[3], w.Focused);   // Tab enters at the first empty slot
        w.Key(Key.Backspace);            // from an empty slot: the character before goes
        Assert.Equal("12", c.Field.Value);
        Assert.Equal(c[2], w.Focused);
        Assert.Equal(("12", ChangeReason.Keyboard), reasons[^1]);
        w.Key(Key.Left).Key(Key.Backspace);   // from a filled slot: its own character goes, and focus moves back
        Assert.Equal("1", c.Field.Value);
        Assert.Equal(c[0], w.Focused);
        w.Key(Key.Delete);   // its own character goes, focus stays
        Assert.Equal("", c.Field.Value);
        Assert.Equal(c[0], w.Focused);
        int asked = reasons.Count;
        w.Key(Key.Backspace);   // nothing to erase: not asked
        Assert.Equal(asked, reasons.Count);
        w.Type("5678");
        w.Key(Key.Backspace, ModifierKeys.Primary);
        Assert.Equal("", c.Field.Value);
        Assert.Equal(c[0], w.Focused);
    });

    [Fact]
    public void The_arrow_keys_move_between_slots_and_focus_past_the_first_empty_slot_goes_to_it() => TestWindow.Run(() =>
    {
        var (w, c) = Make(new OtpField(6, "123"));
        using var _ = w;
        w.Click(c[5]);
        Assert.Equal(c[3], w.Focused);   // the code fills from the start
        w.Key(Key.Left);
        Assert.Equal(c[2], w.Focused);
        Assert.Equal((0, 1), c[2].Selection);
        w.Key(Key.Right).Key(Key.Right);
        Assert.Equal(c[3], w.Focused);   // no further than the first empty slot
        w.Key(Key.Home);
        Assert.Equal(c[0], w.Focused);
        w.Key(Key.End);
        Assert.Equal(c[3], w.Focused);
        w.Key(Key.Up);
        Assert.Equal(c[0], w.Focused);
        w.Key(Key.Right, ModifierKeys.Primary);
        Assert.Equal(c[3], w.Focused);
        w.Key(Key.Left, ModifierKeys.Primary);
        Assert.Equal(c[0], w.Focused);
        c[4].Focus();
        Assert.Equal(c[3], w.Focused);
    });

    [Fact]
    public void Right_to_left_swaps_the_arrows() => TestWindow.Run(() =>
    {
        var (w, c) = Make(new OtpField(4, "12") { Direction = TextDirection.RightToLeft });
        using var _ = w;
        w.Click(c[0]).Key(Key.Left);
        Assert.Equal(c[1], w.Focused);
        w.Key(Key.Right);
        Assert.Equal(c[0], w.Focused);
    });

    [Fact]
    public void The_field_is_one_Tab_stop() => TestWindow.Run(() =>
    {
        var (w, c) = Make(new OtpField(4, "1"));
        using var _ = w;
        w.Tab();
        Assert.Equal(c[1], w.Focused);
        w.Key(Key.Left).Tab();
        Assert.Equal(c.After, w.Focused);   // leaves from any slot
        w.Tab(backward: true);
        Assert.Equal(c[1], w.Focused);      // back at the first empty slot
    });

    [Fact]
    public void A_refused_change_leaves_the_code_and_focus() => TestWindow.Run(() =>
    {
        var (w, c) = Make(new OtpField(4, "12") { OnChange = (_, ref d) => d.Cancel() });
        using var _ = w;
        w.Click(c[2]).Type("3");
        Assert.Equal("12", c.Field.Value);
        Assert.Equal("", c[2].Text);
        Assert.Equal(c[2], w.Focused);
        w.Key(Key.Backspace);
        Assert.Equal("12", c.Field.Value);
        Assert.Equal(c[2], w.Focused);
    });

    [Fact]
    public void Typing_a_slots_own_character_moves_on_without_a_change() => TestWindow.Run(() =>
    {
        int changes = 0;
        var (w, c) = Make(new OtpField(4, "1234") { OnChange = (_, ref _) => changes++ });
        using var _ = w;
        w.Click(c[1]).Type("2");
        Assert.Equal(c[2], w.Focused);
        Assert.Equal(0, changes);
        w.Click(c[3]).Type("4");
        Assert.Equal(c[3], w.Focused);
    });

    [Fact]
    public void Normalize_has_the_last_say_and_letters_can_be_taken() => TestWindow.Run(() =>
    {
        var (w, c) = Make(new OtpField(4) { Validation = OtpValidation.Alpha, Normalize = s => s.ToUpperInvariant() });
        using var _ = w;
        w.Click(c[0]).Type("ab3c");
        Assert.Equal("ABC", c.Field.Value);
        var signal = Signal("x1 y-z9");
        var (w2, c2) = Make(new OtpField(3, signal) { Validation = OtpValidation.Alphanumeric });
        using var __ = w2;
        Assert.Equal("x1y", c2.Field.Value);   // a value set from code is shown normalized
        Assert.Equal("y", c2[2].Text);
    });

    [Fact]
    public void An_input_method_result_and_a_screen_reader_edit_go_through_the_field() => TestWindow.Run(() =>
    {
        var (w, c) = Make(new OtpField(4, "1"));
        using var _ = w;
        w.Click(c[0]);
        w.Window.Dispatch(new CompositionEvent("2", 1, 0));   // beginning over the selected character keeps it
        Assert.Equal("1", c.Field.Value);
        w.Window.Dispatch(new CompositionEvent(""));
        w.Window.Dispatch(new TextInputEvent(new System.Text.Rune('2')));
        Assert.Equal("2", c.Field.Value);
        Assert.Equal(c[1], w.Focused);
        var slots = w.QueryAll(Role.TextField);
        Assert.Equal(4, slots.Count);
        w.Do(slots[1], AccessAction.SetValue, "34");
        Assert.Equal("234", c.Field.Value);
    });

    [Fact]
    public void Read_only_keeps_the_code_and_the_arrows_still_move() => TestWindow.Run(() =>
    {
        var (w, c) = Make(new OtpField(4, "12") { ReadOnly = () => true });
        using var _ = w;
        w.Click(c[1]).Type("5").Key(Key.Backspace).Key(Key.Delete);
        Assert.Equal("12", c.Field.Value);
        w.Key(Key.Left);
        Assert.Equal(c[0], w.Focused);
        Assert.True(c.Root.States.HasFlag(NodeStates.ReadOnly));
        var (w2, c2) = Make(new OtpField(4, "12") { Disabled = () => true });
        using var __ = w2;
        w2.Click(c2[0]).Type("5");
        Assert.False(c2[0].IsFocused);
        Assert.Equal("12", c2.Field.Value);
    });

    [Fact]
    public void A_character_outside_the_basic_plane_fills_one_slot() => TestWindow.Run(() =>
    {
        var (w, c) = Make(new OtpField(3, "a😀b") { Validation = OtpValidation.None });
        using var _ = w;
        Assert.Equal("😀", c[1].Text);
        Assert.True(c.Root.States.HasFlag(NodeStates.Complete));
        w.Click(c[1]).Key(Key.Delete);
        Assert.Equal("ab", c.Field.Value);
    });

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
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int n = 0;
        while (n < 60 || System.Diagnostics.Stopwatch.GetElapsedTime(start) < TimeSpan.FromMilliseconds(400)) step(n++);
        // Each typed character makes the code's string (6 characters: 40 B); nothing else. Under a loaded run the
        // runtime can still move a method to optimized code inside a window, allocating once: a steady cost shows in
        // every window, so the least of three is measured.
        long budget = scenario == "arrows" ? 0 : 60 * 40, bytes = long.MaxValue;
        for (int window = 0; window < 3 && bytes > budget; window++)
        {
            long a0 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = n; i < n + 60; i++) step(i);
            n += 60;
            bytes = Math.Min(bytes, GC.GetAllocatedBytesForCurrentThread() - a0);
        }
        Assert.True(bytes <= budget, $"{scenario}: {bytes} bytes over 60 steps");
    });
}
