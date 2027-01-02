using Iodine.CSUI;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Completing while typing: what a text field does with a whole text given for what was typed, and how an autocomplete finds one among its options.</summary>
public class CompletionTests
{
    static readonly string[] s_categories = ["Groceries", "Rent", "Transport", "Travel", "Café and bar", "Transportation", "Savings"];

    static ListCollection<string, string> Titles(params string[] titles) => new(() => titles, static t => t, static t => t);

    public static TheoryData<string> Completing => ["Win", "Mac", "Inline", "Both"];

    static Node Build(string kind, IKeyedCollection<string> items, Signal<string> text)
    {
        if (kind == "Win")
        {
            return Win.EditableComboBox(items, text, header: "Category");
        }

        if (kind == "Mac")
        {
            return Mac.ComboBox(items, text, "Category", completes: true);
        }

        return Bare(new Autocomplete<string>(items, text) { Mode = kind == "Both" ? AutocompleteMode.Both : AutocompleteMode.Inline });
    }

    static Node Bare(Autocomplete<string> ac) => Div().FlexCol().Children(
        ac.Label(Text("Category")),
        ac.Input(TextField().W(200).H(30)),
        ac.Popover(() => Div().W(200).FlexCol().Children([.. Keys(ac.Items).Select(key => ac.Item(Div().H(24).FlexNone().Child(Text(key)), key))])));

    static IEnumerable<string> Keys(IKeyedCollection<string> items)
    {
        for (int i = 0; i < items.Count; i++)
        {
            yield return items.KeyAt(i);
        }
    }

    static TestWindow Window(string kind, Signal<string> text, params string[] titles) =>
        new(() => Div().SizeFull().P(20).FlexCol().Gap(10).ItemsStart().Children(
            Build(kind, Titles(titles.Length == 0 ? s_categories : titles), text), Div().W(80).H(24).Focusable().Role(Role.Button).Label("Next")), new Size(600, 500), 1);

    static Node Field(TestWindow w)
    {
        var field = w.Get(Role.ComboBox).Node;
        field.Focus();
        w.Draw();
        return field;
    }

    static (string Text, string Selected) Shown(Node field)
    {
        var (anchor, caret) = field.Selection;
        return (field.Text, field.Text[Math.Min(anchor, caret)..Math.Max(anchor, caret)]);
    }

    [Theory]
    [MemberData(nameof(Completing))]
    public void Typing_adds_the_rest_of_the_first_option_that_starts_so_and_selects_it(string kind) => TestWindow.Run(() =>
    {
        var text = Signal("");
        using var w = Window(kind, text);
        var field = Field(w);
        w.Type("t").Draw();
        Shown(field).Should().Be(("Transport", "ransport"));
        text.Value.Should().Be("Transport");
        w.Type("ra").Draw();
        Shown(field).Should().Be(("Transport", "nsport"));
        w.Type("v").Draw();
        Shown(field).Should().Be(("Travel", "el"));
        w.Type("x").Draw();
        Shown(field).Should().Be(("Travx", ""));
        text.Value.Should().Be("Travx");
    });

    [Theory]
    [MemberData(nameof(Completing))]
    public void The_option_keeps_its_own_spelling_whatever_case_and_accents_are_typed(string kind) => TestWindow.Run(() =>
    {
        var text = Signal("");
        using var w = Window(kind, text);
        var field = Field(w);
        w.Type("CAFE").Draw();
        Shown(field).Should().Be(("Café and bar", " and bar"));
        w.Type(" and bar").Draw();
        Shown(field).Should().Be(("Café and bar", ""));
    });

    [Theory]
    [MemberData(nameof(Completing))]
    public void An_option_typed_in_full_comes_before_a_longer_one(string kind) => TestWindow.Run(() =>
    {
        var text = Signal("");
        using var w = Window(kind, text, "Barbecue", "Bar");
        var field = Field(w);
        w.Type("ba").Draw();
        Shown(field).Should().Be(("Barbecue", "rbecue"));
        w.Type("r").Draw();
        Shown(field).Should().Be(("Bar", ""));
        w.Type("b").Draw();
        Shown(field).Should().Be(("Barbecue", "ecue"));
    });

    [Theory]
    [MemberData(nameof(Completing))]
    public void Erasing_takes_the_completion_off_and_makes_no_other(string kind) => TestWindow.Run(() =>
    {
        foreach (var key in (Key[])[Key.Backspace, Key.Delete])
        {
            var text = Signal("");
            using var w = Window(kind, text);
            var field = Field(w);
            w.Type("tra").Key(key).Draw();
            Shown(field).Should().Be(("Tra", ""));
            text.Value.Should().Be("Tra");
            w.Key(Key.Backspace).Draw();
            Shown(field).Should().Be(("Tr", ""));
            w.Type("a").Draw();
            Shown(field).Should().Be(("Transport", "nsport"));
        }
    });

    [Theory]
    [MemberData(nameof(Completing))]
    public void Nothing_is_completed_in_the_middle_by_a_paste_or_while_composing(string kind) => TestWindow.Run(() =>
    {
        var text = Signal("");
        using var w = Window(kind, text);
        var field = Field(w);
        w.Type("xx").Key(Key.Home).Type("t").Draw();
        Shown(field).Should().Be(("txx", ""));
        w.Key("secondary-a").Key("secondary-x").Draw();
        field.Text.Should().Be("");
        w.Type("tr").Key(Key.Backspace).Key("secondary-a").Key("secondary-c").Key(Key.Backspace).Draw();
        w.Key("secondary-v").Draw();
        Shown(field).Should().Be(("Tr", ""));
        w.Key(Key.Backspace).Key(Key.Backspace).Draw();
        w.Window.Dispatch(new CompositionEvent("tr", 2, 0));
        w.Draw();
        text.Value.Should().Be("");
        w.Window.Dispatch(new CompositionEvent("", 0, 0));
        w.Type("tr").Draw();
        Shown(field).Should().Be(("Transport", "ansport"));
    });

    [Theory]
    [MemberData(nameof(Completing))]
    public void Enter_and_leaving_keep_the_completed_text(string kind) => TestWindow.Run(() =>
    {
        var text = Signal("");
        using var w = Window(kind, text);
        var field = Field(w);
        w.Type("tra").Draw().Key(Key.Enter).Draw().Advance(TimeSpan.FromMilliseconds(600)).Draw();
        w.Query(Role.ListBox).Should().BeNull();
        text.Value.Should().Be("Transport");
        Shown(field).Should().Be(("Transport", ""));
        w.Type("s").Draw();
        text.Value.Should().Be("Transports");
        w.Key("secondary-a").Type("gro").Draw().Key(Key.Tab).Draw().Advance(TimeSpan.FromMilliseconds(600)).Draw();
        field.IsFocused.Should().BeFalse();
        text.Value.Should().Be("Groceries");
        field.Text.Should().Be("Groceries");
    });

    /// <summary>A text that was completed is the value already, as one typed in full is, so Enter submits the form around it.</summary>
    [Theory]
    [MemberData(nameof(Completing))]
    public void Enter_goes_on_past_a_completed_text_and_stays_with_an_option_the_arrows_chose(string kind) => TestWindow.Run(() =>
    {
        var text = Signal("");
        int heard = 0;
        using var w = new TestWindow(() => Div().SizeFull().P(20).Child(Build(kind, Titles(s_categories), text)).OnKeyDown(k => { heard += k.Key == Key.Enter ? 1 : 0; return false; }),
            new Size(600, 500), 1);
        var field = Field(w);
        w.Type("tra").Draw().Key(Key.Enter).Draw().Advance(TimeSpan.FromMilliseconds(600)).Draw();
        heard.Should().Be(1);
        w.Query(Role.ListBox).Should().BeNull();
        Shown(field).Should().Be(("Transport", ""));
        w.Key("secondary-a").Type("tra").Key(Key.Down).Draw().Key(Key.Enter).Draw();
        heard.Should().Be(1);
        text.Value.Should().Be("Travel");
    });

    /// <summary>What was typed in one go, with everything that was completed on the way, goes and comes back in one step.</summary>
    [Theory]
    [MemberData(nameof(Completing))]
    public void Undo_takes_back_what_was_typed_with_its_completions(string kind) => TestWindow.Run(() =>
    {
        var text = Signal("");
        using var w = Window(kind, text);
        var field = Field(w);
        w.Type("tra").Type("vx").Draw();
        field.Text.Should().Be("Travx");
        w.Key("secondary-z").Draw();
        Shown(field).Should().Be(("", ""));
        text.Value.Should().Be("");
        w.Key("secondary-shift-z").Draw();
        field.Text.Should().Be("Travx");
        w.Key("secondary-a").Type("re").Draw();
        Shown(field).Should().Be(("Rent", "nt"));
        w.Key("secondary-z").Draw();
        Shown(field).Should().Be(("Travx", "Travx"));
    });

    [Theory]
    [MemberData(nameof(Completing))]
    public void The_list_marks_the_option_completed_and_brings_it_into_view(string kind) => TestWindow.Run(() =>
    {
        var text = Signal("");
        using var w = Window(kind, text, [.. Enumerable.Range(0, 300).Select(static i => $"Option {i}"), "Transport"]);
        var field = Field(w);
        w.Type("tra").Draw().Advance(TimeSpan.FromMilliseconds(600)).Draw();
        var lit = w.QueryAll(Role.Option).Where(static o => o.Node.States.HasFlag(NodeStates.Highlighted)).ToArray();
        lit.Should().ContainSingle().Which.Name.Should().Be("Transport");
        var list = w.Get(Role.ListBox).Node.WindowBounds().Box;
        var row = lit[0].Node.WindowBounds().Box;
        row.Y.Should().BeGreaterThanOrEqualTo(list.Y - 0.5f);
        row.Bottom.Should().BeLessThanOrEqualTo(list.Bottom + 0.5f);
        w.Type("x").Draw();
        w.QueryAll(Role.Option).Where(static o => o.Node.States.HasFlag(NodeStates.Highlighted)).Should().BeEmpty();
        field.Text.Should().Be("Trax");
    });

    [Fact]
    public void Narrowing_goes_by_what_was_typed_and_not_by_what_was_added() => TestWindow.Run(() =>
    {
        var text = Signal("");
        using var w = Window("Both", text);
        var field = Field(w);
        w.Type("tra").Draw();
        Names(w).Should().Equal(["Transport", "Travel", "Transportation"]);
        w.Type("n").Draw();
        Names(w).Should().Equal(["Transport", "Transportation"]);
        w.Key(Key.Backspace).Key(Key.Backspace).Draw();
        field.Text.Should().Be("Tra");
        Names(w).Should().Equal(["Transport", "Travel", "Transportation"]);
        text.Value = "";
        w.Draw();
        Names(w).Should().HaveCount(s_categories.Length);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_match_highlighted_as_the_user_types_never_takes_the_place_of_what_is_typed(bool always) => TestWindow.Run(() =>
    {
        var ac = new Autocomplete<string>(Titles(s_categories)) { Mode = AutocompleteMode.Both, AutoHighlight = !always, AlwaysHighlight = always };
        using var w = new TestWindow(() => Div().SizeFull().P(20).Child(Bare(ac)), new Size(600, 500), 1);
        var field = Field(w);
        w.Type("po").Draw();
        Shown(field).Should().Be(("po", ""));
        w.Type("rt").Draw();
        Shown(field).Should().Be(("port", ""));
        ac.TryGetHighlighted(out string? lit).Should().BeTrue();
        lit.Should().Be("Transport");
        w.Key(Key.Enter).Draw();
        field.Text.Should().Be("Transport");
    });

    /// <summary>The option was kept by its index, which is another's once the items have changed: Enter then filled the field with that one.</summary>
    [Theory]
    [InlineData(AutocompleteMode.Inline, false)]
    [InlineData(AutocompleteMode.Both, false)]
    [InlineData(AutocompleteMode.Inline, true)]
    [InlineData(AutocompleteMode.Both, true)]
    public void The_option_completed_stays_the_one_marked_when_the_app_narrows_the_items_to_the_text(AutocompleteMode mode, bool asked) => TestWindow.Run(() =>
    {
        string[] all = ["Banana", "Apple", "Apple pie", "Avocado"];
        var text = Signal("");
        var found = Signal(all);
        string[] Find(string typed) => [.. all.Where(t => t.StartsWith(typed[..Math.Min(1, typed.Length)], StringComparison.OrdinalIgnoreCase))];
        var ac = new Autocomplete<string>(new ListCollection<string, string>(() => asked ? found.Value : Find(text.Value), static t => t, static t => t), text)
        {
            Mode = mode,
            Filters = false,
            OnInputChange = (typed, ref _) => found.Value = Find(typed),
        };
        using var w = new TestWindow(() => Div().SizeFull().P(20).Child(Div().FlexCol().Children(
            ac.Input(TextField().W(200).H(30)),
            ac.Popover(() => Div().W(200).FlexCol().For(() => ac.Filtered.Keys, key => ac.Item(Div().H(24).FlexNone().Child(Text(key)), key))))), new Size(600, 500), 1);
        var field = Field(w);
        w.Type("a").Draw();
        Shown(field).Should().Be(("Apple", "pple"));
        Names(w).Should().Equal("Apple", "Apple pie", "Avocado");
        w.QueryAll(Role.Option).Single(static o => o.Node.States.HasFlag(NodeStates.Highlighted)).Name.Should().Be("Apple");
        w.Key(Key.Enter).Draw();
        (field.Text, text.Value).Should().Be(("Apple", "Apple"));
    });

    /// <summary>The option the arrows had shown stayed in the field, and became the value as the field was left.</summary>
    [Theory]
    [InlineData(AutocompleteMode.Inline)]
    [InlineData(AutocompleteMode.Both)]
    [InlineData(AutocompleteMode.List)]
    public void Clearing_takes_the_option_the_arrows_show_off_too(AutocompleteMode mode) => TestWindow.Run(() =>
    {
        var text = Signal("");
        var ac = new Autocomplete<string>(Titles("Apple", "Apricot", "Banana"), text) { Mode = mode };
        Node clear = default;
        using var w = new TestWindow(() => Div().SizeFull().P(20).FlexCol().Gap(10).ItemsStart().Children(
            Div().FlexRow().Children(ac.Input(TextField().W(200).H(30)), clear = ac.Clear(Div().Size(30))),
            ac.Popover(() => Div().W(200).FlexCol().For(() => ac.Filtered.Keys, key => ac.Item(Div().H(24).FlexNone().Child(Text(key)), key))),
            Div().W(80).H(24).Focusable()), new Size(600, 500), 1);
        var field = Field(w);
        w.Type("a").Key(Key.Down).Key(Key.Down).Draw();
        field.Text.Should().NotBeEmpty();
        w.Click(clear).Draw();
        (field.Text, text.Value).Should().Be(("", ""));
        w.Tab().Advance(TimeSpan.FromMilliseconds(400));
        (field.Text, text.Value).Should().Be(("", ""));
    });

    [Fact]
    public void A_text_set_by_the_app_narrows_the_list_in_place_of_what_was_typed() => TestWindow.Run(() =>
    {
        var text = Signal("");
        using var w = Window("Both", text);
        Field(w);
        w.Type("tra").Draw();
        text.Value = "sav";
        w.Draw();
        Names(w).Should().Equal(["Savings"]);
    });

    static string?[] Names(TestWindow w) => [.. w.QueryAll(Role.Option).Select(static o => o.Name)];

    [Fact]
    public void A_disabled_option_completes_nothing_and_punctuation_is_kept_as_typed() => TestWindow.Run(() =>
    {
        string[] titles = ["Rent", "Repairs", "Self-employment"];
        var text = Signal("");
        using var w = new TestWindow(() => Div().SizeFull().P(20).Child(
            Win.EditableComboBox(new ListCollection<string, string>(() => titles, static t => t, static t => t, static t => t == "Rent"), text, header: "Category")), new Size(600, 500), 1);
        var field = Field(w);
        w.Type("re").Draw();
        Shown(field).Should().Be(("Repairs", "pairs"));
        w.Key("secondary-a").Type("self ").Draw();
        Shown(field).Should().Be(("Self ", ""));
        w.Key(Key.Backspace).Type("-").Draw();
        Shown(field).Should().Be(("Self-employment", "employment"));
    });

    [Theory]
    [InlineData("List")]
    [InlineData("None")]
    public void A_mode_that_doesnt_complete_leaves_what_is_typed(string mode) => TestWindow.Run(() =>
    {
        var text = Signal("");
        using var w = new TestWindow(() => Div().SizeFull().P(20).Child(
            Bare(new Autocomplete<string>(Titles(s_categories), text) { Mode = Enum.Parse<AutocompleteMode>(mode) })), new Size(600, 500), 1);
        var field = Field(w);
        w.Type("tra").Draw();
        Shown(field).Should().Be(("tra", ""));
    });

    [Theory]
    [MemberData(nameof(Completing))]
    public void Leaving_keeps_the_option_the_arrows_show_and_Escape_goes_back(string kind) => TestWindow.Run(() =>
    {
        var text = Signal("");
        using var w = Window(kind, text);
        var field = Field(w);
        w.Type("tra").Key(Key.Down).Draw();
        field.Text.Should().Be("Travel");
        text.Value.Should().Be("Transport");
        w.Key(Key.Escape).Draw().Advance(TimeSpan.FromMilliseconds(600)).Draw();
        field.Text.Should().Be("Transport");
        w.Key("secondary-a").Type("tra").Key(Key.Down).Draw().Key(Key.Tab).Draw().Advance(TimeSpan.FromMilliseconds(600)).Draw();
        field.Text.Should().Be("Travel");
        text.Value.Should().Be("Travel");
    });

    [Fact]
    public void The_app_is_asked_about_the_completed_text_and_then_about_what_was_typed() => TestWindow.Run(() =>
    {
        var asked = new List<string>();
        var ac = new Autocomplete<string>(Titles(s_categories))
        {
            Mode = AutocompleteMode.Inline,
            OnInputChange = (string next, ref ChangeDetails d) =>
            {
                asked.Add(next);
                if (next == "Transport")
                {
                    d.Cancel();
                }
            },
        };
        using var w = new TestWindow(() => Div().SizeFull().P(20).Child(Bare(ac)), new Size(600, 500), 1);
        var field = Field(w);
        w.Type("t").Draw();
        Shown(field).Should().Be(("t", ""));
        asked.Should().Equal(["Transport", "t"]);
        ac.Value.Should().Be("t");
        w.Key("secondary-a").Type("g").Draw();
        Shown(field).Should().Be(("Groceries", "roceries"));
        ac.Value.Should().Be("Groceries");
    });

    [Fact]
    public void A_field_completes_what_is_typed_at_its_end_with_the_text_a_function_gives() => TestWindow.Run(() =>
    {
        var text = Signal("");
        var heard = new List<string>();
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().P(20).Child(
            field = TextField(text).W(200).H(30).MaxLength(5).OnTextChange(span => heard.Add(span.ToString())).Completes(static typed => typed switch
            {
                "h" => "hours",
                "hours" => "hours and minutes",
                "d" => "d\nays",
                "w" => "",
                _ => null,
            })), new Size(600, 500), 1);
        field.Focus();
        w.Type("h").Draw();
        Shown(field).Should().Be(("hours", "ours"));
        text.Value.Should().Be("hours");
        heard.Should().Equal(["hours"]);
        w.Type("ours").Draw();
        Shown(field).Should().Be(("hours", ""));
        foreach (string plain in (string[])["d", "w"])
        {
            w.Key("secondary-a").Type(plain).Draw();
            Shown(field).Should().Be((plain, ""));
        }
    });

    [Fact]
    public void A_box_that_stands_for_a_field_has_the_field_complete() => TestWindow.Run(() =>
    {
        Node field = default, box = default;
        using var w = new TestWindow(() => Div().SizeFull().P(20).Child(
            box = Div().W(200).Child(field = TextField().H(30)).StandsFor(field).Completes(static typed => typed is "h" ? "hours" : null)), new Size(600, 500), 1);
        box.Focus();
        w.Type("h").Draw();
        Shown(field).Should().Be(("hours", "ours"));
    });

    [Fact]
    public void Only_a_field_of_one_line_that_shows_its_text_completes() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(static () =>
        {
            foreach (var build in (Func<Node>[])[static () => TextArea(), static () => SecureField(), static () => Div()])
            {
                ((Action)(() => build().Completes(static _ => null))).Should().Throw<ArgumentException>().WithMessage("Iodine: *");
            }

            return Div();
        }, new Size(100, 100), 1);
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Theory]
        [InlineData("Win")]
        [InlineData("Mac")]
        public void Completing_allocates_nothing_as_the_text_is_the_options_own(string kind) => TestWindow.Run(() =>
        {
            var text = Signal("");
            string[] titles = [.. Enumerable.Range(0, 10_000).Select(static i => $"Option {i}"), "Transport", "Groceries"];
            using var w = Window(kind, text, titles);
            var field = Field(w);
            bool own = true;
            Action<int> type = i =>
            {
                w.Key(Key.A, ModifierKeys.Primary).Type(i % 2 == 0 ? "tra" : "gro").Draw();
                own &= ReferenceEquals(text.Peek(), titles[i % 2 == 0 ? 10_000 : 10_001]);
            };
            int n = Allocation.WarmUp(type, 400);
            Allocation.Measure(type, n, 400).Should().Be(0);
            own.Should().BeTrue();
        });
    }
}
