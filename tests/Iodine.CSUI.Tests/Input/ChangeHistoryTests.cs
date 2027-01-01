using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// An app's own undo: changes made, taken back and made again, named and grouped, what a limit and a failure do to them, and
/// which node and which keys reach them beside a text field with steps of its own.
/// </summary>
[Collection(AllocationBudgets.Name)]
public class ChangeHistoryTests
{
    /// <summary>A list of words with a history of what was added to it.</summary>
    sealed class Words
    {
        public readonly Signal<string> Text = Signal("");

        public readonly ChangeHistory History;

        public Words(int limit = 200) => History = new ChangeHistory { Limit = limit };

        public void Add(string word) => History.Do($"Add {word}", () => Text.Value += word, () => Text.Value = Text.Peek()[..^word.Length]);
    }

    [Fact]
    public void Changes_are_taken_back_newest_first_and_made_again_in_order() => TestWindow.Run(() =>
    {
        var w = new Words();
        w.History.Undo().Should().BeFalse();
        w.History.Redo().Should().BeFalse();
        foreach (string word in new[] { "a", "b", "c" })
        {
            w.Add(word);
        }

        w.Text.Value.Should().Be("abc");
        w.History.Undo().Should().BeTrue();
        w.History.Undo().Should().BeTrue();
        w.Text.Value.Should().Be("a");
        (w.History.NextUndo, w.History.NextRedo).Should().Be(("Add a", "Add b"));
        w.History.Redo().Should().BeTrue();
        w.Text.Value.Should().Be("ab");
        w.Add("d");
        (w.History.CanRedo, w.History.NextRedo).Should().Be((false, null), "what was taken back is gone once something else is done");
        w.History.Undo();
        w.History.Undo();
        w.History.Undo();
        w.Text.Value.Should().Be("");
        (w.History.CanUndo, w.History.NextUndo).Should().Be((false, null));
    });

    [Fact]
    public void A_change_already_made_is_kept_without_being_made_again() => TestWindow.Run(() =>
    {
        var size = Signal(10);
        var history = new ChangeHistory();
        size.Value = 30;
        history.Add("Resize", () => size.Value = 30, () => size.Value = 10);
        size.Value.Should().Be(30);
        history.Undo();
        size.Value.Should().Be(10);
        history.Redo();
        size.Value.Should().Be(30);
    });

    [Fact]
    public void Bindings_hear_what_can_be_undone_and_each_step_once() => TestWindow.Run(() =>
    {
        var words = new Words();
        List<string> said = [];
        int drawn = 0;
        using var w = new TestWindow(() => Div().Children(
            Text(() => words.History.NextUndo is { } name ? "Undo " + name : "Nothing to undo"),
            Div().Bind(() => (words.Text.Value, words.History.CanUndo, words.History.CanRedo), (_, t) => { drawn++; said.Add(t.ToString()); })));
        w.GetByText("Nothing to undo").Should().NotBeNull();
        words.Add("a");
        w.Draw().GetByText("Undo Add a").Should().NotBeNull();
        words.History.Undo();
        w.Draw().GetByText("Nothing to undo").Should().NotBeNull();
        drawn.Should().Be(3);
        said.Should().Equal("(, False, False)", "(a, True, False)", "(, False, True)");
    });

    [Fact]
    public void A_group_is_one_step_under_its_own_name() => TestWindow.Run(() =>
    {
        var w = new Words();
        w.Add("x");
        using (w.History.Group("Import"))
        {
            w.Add("a");
            using (w.History.Group("Inner"))
            {
                w.Add("b");
            }

            w.Add("c");
            w.History.Invoking(h => h.Undo()).Should().Throw<InvalidOperationException>().WithMessage("Iodine: *");
        }

        w.History.NextUndo.Should().Be("Import");
        w.History.Undo();
        w.Text.Value.Should().Be("x");
        w.History.NextRedo.Should().Be("Import");
        w.History.Redo();
        w.Text.Value.Should().Be("xabc");
        using (w.History.Group("Nothing"))
        {
        }

        w.History.NextUndo.Should().Be("Import");
    });

    [Fact]
    public void A_group_cut_short_keeps_what_was_done() => TestWindow.Run(() =>
    {
        var w = new Words();
        var import = () =>
        {
            using (w.History.Group("Import"))
            {
                w.Add("a");
                throw new FormatException();
            }
        };
        import.Should().Throw<FormatException>();
        w.History.NextUndo.Should().Be("Import");
        w.History.Undo();
        w.Text.Value.Should().Be("");
    });

    [Fact]
    public void Only_the_newest_steps_are_kept() => TestWindow.Run(() =>
    {
        var w = new Words(limit: 3);
        foreach (char c in "abcde")
        {
            w.Add(c.ToString());
        }

        while (w.History.Undo())
        {
        }

        w.Text.Value.Should().Be("ab");
        while (w.History.Redo())
        {
        }

        w.Text.Value.Should().Be("abcde");
        w.History.Clear();
        (w.History.CanUndo, w.History.CanRedo).Should().Be((false, false));
        FluentActions.Invoking(static () => new ChangeHistory { Limit = 0 }).Should().Throw<ArgumentOutOfRangeException>();
    });

    [Fact]
    public void Undoing_may_call_what_makes_changes() => TestWindow.Run(() =>
    {
        var on = Signal(false);
        var history = new ChangeHistory();
        void Set(bool to) => history.Do(to ? "Turn on" : "Turn off", () => on.Value = to, () => Set(!to));
        Set(true);
        history.Undo();
        on.Value.Should().BeFalse();
        (history.CanUndo, history.NextRedo).Should().Be((false, "Turn on"));
        history.Redo();
        on.Value.Should().BeTrue();
        history.Do("Both", () => Set(false), () => Set(true));
        history.NextUndo.Should().Be("Both");
        history.Undo();
        (on.Value, history.NextUndo).Should().Be((true, "Turn on"), "a change made by another is part of it");
    });

    [Fact]
    public void A_change_that_fails_leaves_the_history_as_it_was() => TestWindow.Run(() =>
    {
        var w = new Words();
        bool fails = true;
        void Maybe()
        {
            if (fails)
            {
                throw new FormatException();
            }
        }

        w.Add("a");
        w.History.Invoking(h => h.Do("Fail", Maybe, Maybe)).Should().Throw<FormatException>();
        w.History.NextUndo.Should().Be("Add a");
        w.History.Add("Stuck", Maybe, Maybe);
        w.History.Invoking(h => h.Undo()).Should().Throw<FormatException>();
        (w.History.NextUndo, w.History.CanRedo).Should().Be(("Stuck", false));
        fails = false;
        w.History.Undo().Should().BeTrue();
        fails = true;
        w.History.Invoking(h => h.Redo()).Should().Throw<FormatException>();
        (w.History.NextUndo, w.History.NextRedo).Should().Be(("Add a", "Stuck"));
        w.History.Undo().Should().BeTrue();
        w.Text.Value.Should().Be("");
    });

    [Fact]
    public void Clearing_in_the_middle_of_a_step_leaves_nothing() => TestWindow.Run(() =>
    {
        var history = new ChangeHistory();
        history.Add("One", static () => { }, static () => { });
        history.Add("Close the book", static () => { }, history.Clear);
        history.Undo().Should().BeTrue();
        (history.CanUndo, history.CanRedo).Should().Be((false, false));
        history.Undo().Should().BeFalse();
    });

    [Fact]
    public void The_app_hears_what_was_undone_however_it_was_asked_for() => TestWindow.Run(() =>
    {
        List<string> said = [];
        ChangeHistory history = null!;
        history = new ChangeHistory
        {
            OnUndo = name => said.Add($"undone {name}, next {history.NextRedo}"),
            OnRedo = name => said.Add($"redone {name}, next {history.NextUndo}"),
        };
        using var w = new TestWindow(() => Div().Undoes(history).Child(Div().Role(Role.Button).Label("Go").Focusable()));
        history.Add("Move", static () => { }, static () => { });
        history.Undo();
        w.Get(Role.Button).Node.Focus();
        w.Key("secondary-shift-z");
        said.Should().Equal("undone Move, next Move", "redone Move, next Move");
    });

    [Fact]
    public void A_node_answers_the_keys_and_the_actions_only_while_there_is_something_to_undo() => TestWindow.Run(() =>
    {
        var words = new Words();
        List<Key> passed = [];
        using var w = new TestWindow(() => Div().OnKeyDown(k => { passed.Add(k.Key); return false; }).Child(
            Div().Undoes(words.History).Child(Div().Role(Role.Button).Label("Go").Focusable())));
        w.Get(Role.Button).Node.Focus();
        (w.Window.CanDispatch<Edit.Undo>(), w.Window.CanDispatch<Edit.Redo>()).Should().Be((false, false));
        w.Key("secondary-z");
        passed.Should().Equal(Key.Z);
        words.Add("a");
        words.Add("b");
        (w.Window.CanDispatch<Edit.Undo>(), w.Window.CanDispatch<Edit.Redo>()).Should().Be((true, false));
        w.Key("secondary-z");
        words.Text.Value.Should().Be("a");
        w.Window.CanDispatch<Edit.Redo>().Should().BeTrue();
        w.Key("secondary-shift-z");
        words.Text.Value.Should().Be("ab");
        w.Window.DispatchAction(new Edit.Undo()).Should().BeTrue();
        words.Text.Value.Should().Be("a");
        passed.Should().Equal(Key.Z);

        w.Window.Keymap = new Keymap().Bind("secondary-z", new Edit.Undo());
        w.Key("secondary-z");
        words.Text.Value.Should().Be("", "a binding and the node's own keys take one step between them");
        w.Window.DispatchAction(new Edit.Undo()).Should().BeFalse();
    });

    [Fact]
    public void A_text_field_keeps_undo_for_itself_while_it_has_steps() => TestWindow.Run(() =>
    {
        var words = new Words();
        var note = Signal("");
        using var w = new TestWindow(() => Div().Undoes(words.History).Child(TextField(note).Label("Note")));
        words.Add("a");
        words.Add("b");
        var field = w.Get(Role.TextField).Node;
        field.Focus();
        w.Key("secondary-z");
        words.Text.Value.Should().Be("a", "nothing was typed in the field");

        w.Type("hi");
        w.Key("secondary-z");
        (note.Value, words.Text.Value).Should().Be(("", "a"));
        w.Window.CanDispatch<Edit.Undo>().Should().BeFalse();
        w.Key("secondary-z");
        w.Window.DispatchAction(new Edit.Undo()).Should().BeFalse();
        words.Text.Value.Should().Be("a", "one key too many in a field changes nothing out of it");
        w.Key("secondary-shift-z");
        (note.Value, words.Text.Value).Should().Be(("hi", "a"));
        w.Key("secondary-shift-z");
        words.Text.Value.Should().Be("a");

        note.Value = "";
        w.Draw().Key("secondary-z");
        words.Text.Value.Should().Be("", "text set by the app leaves the field no steps");
    });

    [Fact]
    public void A_change_is_taken_back_by_itself_only_while_it_is_the_last() => TestWindow.Run(() =>
    {
        var w = new Words();
        List<string?> heard = [];
        Effect(() => heard.Add(w.History.LastChange?.Name));
        w.Add("a");
        var first = w.History.LastChange!.Value;
        w.Add("a");
        var second = w.History.LastChange!.Value;
        (first.Name, second.Name).Should().Be(("Add a", "Add a"));
        second.Should().NotBe(first, "they are two changes, whatever their names");
        heard.Should().Equal([null, "Add a", "Add a"], "it is read as a signal");

        w.History.Undo(first).Should().BeFalse();
        w.Text.Value.Should().Be("aa");
        w.History.Undo(second).Should().BeTrue();
        w.Text.Value.Should().Be("a");
        w.History.Undo(second).Should().BeFalse("it was taken back already");
        w.Text.Value.Should().Be("a");
        w.History.Redo();
        w.History.Undo(first).Should().BeFalse();
        w.History.Undo(second).Should().BeTrue("made again, it is the same change");
        w.History.Undo(first).Should().BeTrue();
        w.Text.Value.Should().BeEmpty();
        w.History.LastChange.Should().BeNull();
        w.History.Undo(default).Should().BeFalse();
        default(ChangeHistory.Change).Name.Should().BeEmpty();

        var other = new Words();
        other.Add("a");
        other.History.Undo(first).Should().BeFalse("it is another history's");
        other.Text.Value.Should().Be("a");
    });

    [Fact]
    public void A_group_is_one_change_to_take_back() => TestWindow.Run(() =>
    {
        var w = new Words();
        w.Add("a");
        var before = w.History.LastChange!.Value;
        using (w.History.Group("Add two"))
        {
            w.Add("b");
            w.History.LastChange.Should().Be(before, "the group isn't done");
            w.Add("c");
        }

        var group = w.History.LastChange!.Value;
        group.Name.Should().Be("Add two");
        w.History.Undo(before).Should().BeFalse();
        w.History.Undo(group).Should().BeTrue();
        w.Text.Value.Should().Be("a");
        w.History.LastChange.Should().Be(before);
    });

    /// <summary>A message's button takes focus from a field, whose draft is then a newer change.</summary>
    [Fact]
    public void A_messages_button_leaves_the_draft_its_press_committed() => TestWindow.Run(() =>
    {
        var history = new ChangeHistory();
        var (name, count) = (Signal("Rent"), Signal(1));
        ChangeHistory.Change made = default;
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            field = TextField().Commits(() => name.Value, t =>
            {
                string was = name.Peek();
                history.Do("Rename", () => name.Value = t, () => name.Value = was);
            }),
            Div().H(20).Role(Role.Button).Label("Undo").Focusable().OnClick(_ => history.Undo(made))));
        history.Do("Count", () => count.Value = 2, () => count.Value = 1);
        made = history.LastChange!.Value;
        field.Focus();
        w.Type("!");
        w.Click(w.Get(Role.Button, "Undo"));
        (name.Value, count.Value, history.NextUndo).Should().Be(("Rent!", 2, "Rename"));
        history.Undo();
        w.Click(w.Get(Role.Button, "Undo"));
        (name.Value, count.Value, history.NextUndo).Should().Be(("Rent", 1, null), "it is the last again");
    });

    /// <summary>What undoing sets off is part of it, though it comes after: here a row goes, and the field in it keeps its draft.</summary>
    [Theory]
    [InlineData("by itself"), InlineData("in a batch"), InlineData("by its key")]
    public void A_draft_committed_as_undoing_takes_its_field_away_leaves_what_can_be_redone(string how) => TestWindow.Run(() =>
    {
        var history = new ChangeHistory();
        var names = Signal<IReadOnlyList<string>>(["One"]);
        Node field = default;
        List<string> told = [];
        using var w = new TestWindow(() => Div().SizeFull().Undoes(history).For(() => Enumerable.Range(0, names.Value.Count).ToArray(), i => Div().Child(
            field = TextField().Commits(() => i < names.Value.Count ? names.Value[i] : "", t => history.Do("Rename", () => told.Add(t), () => told.Add("undo " + t))))));
        history.Do("Add", () => names.Value = ["One", "Two"], () => names.Value = ["One"]);
        field.Focus();
        w.Type("!");
        if (how == "by itself")
        {
            history.Undo();
        }
        else if (how == "in a batch")
        {
            Batch(() => history.Undo());
        }
        else
        {
            w.Key("secondary-z");
            field.Text.Should().Be("Two", "the field's own steps go first");
            w.Window.ClearFocus();
            field.Focus();
            field.Store.SetText(field, "Two?");
            w.Window.DispatchAction(new Edit.Undo());
        }

        w.Draw();
        told.Should().Equal(how == "by its key" ? "Two?" : "Two!");
        (history.NextUndo, history.NextRedo).Should().Be((null, "Add"));
        history.Redo().Should().BeTrue();
        names.Value.Should().Equal("One", "Two");
        history.Do("Rename", () => { }, () => { });
        history.NextUndo.Should().Be("Rename", "a change made after is a step again");
    });

    [Fact]
    public void Keeping_a_change_and_taking_it_back_allocates_nothing_itself() => TestWindow.Run(() =>
    {
        var on = Signal(false);
        var history = new ChangeHistory();
        Action make = () => on.Value = true, undo = () => on.Value = false;
        using var w = new TestWindow(() => Div().Child(Div().Size(20).Hidden(() => on.Value)));
        w.CheckAllocations(_ =>
        {
            history.Do("Turn on", make, undo);
            history.Undo(history.LastChange!.Value);
        });
    });

    [Fact]
    public void An_action_goes_past_a_handler_that_is_off() => TestWindow.Run(() =>
    {
        var on = Signal(false);
        List<string> heard = [];
        using var w = new TestWindow(() => Div().OnAction<Edit.Delete>(_ => heard.Add("outer")).Child(
            Div().OnAction<Edit.Delete>(_ => heard.Add("inner"), () => on.Value).Child(Div().Role(Role.Button).Focusable())));
        w.Get(Role.Button).Node.Focus();
        w.Window.DispatchAction(new Edit.Delete()).Should().BeTrue();
        on.Value = true;
        w.Window.DispatchAction(new Edit.Delete()).Should().BeTrue();
        heard.Should().Equal("outer", "inner");
    });

    [Fact]
    public void Undoing_and_redoing_by_key_allocates_nothing() => TestWindow.Run(() =>
    {
        var width = Signal(20f);
        var history = new ChangeHistory();
        using var w = new TestWindow(() => Div().Undoes(history).Child(Div().Role(Role.Button).Focusable().H(20).W(() => width.Value)));
        w.Get(Role.Button).Node.Focus();
        history.Do("Widen", () => width.Value = 40, () => width.Value = 20);
        w.CheckAllocations(i => w.Key(Key.Z, i % 2 == 0 ? ModifierKeys.Primary : ModifierKeys.Primary | Modifiers.Shift));
    });
}
