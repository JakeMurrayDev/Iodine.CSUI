using System.Collections.Immutable;

using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Combo boxes and autocompletes driven as a person would: typing to narrow the list, the arrow keys moving a highlight
/// while focus stays in the field, choosing, closing, several values with chips, the field inside the popup, and what
/// assistive technology hears.
/// </summary>
public class HeadlessComboboxTests
{
    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    static readonly string[] Fruits = ["Apple", "Apricot", "Banana", "Café au lait", "Cherry", "Date"];

    sealed class App
    {
        public Node Label, Group, Input, Trigger, Clear, Popup, List, Empty, After;
        public readonly Dictionary<string, Node> Options = new();
    }

    static ListCollection<string, string> Options(IEnumerable<string>? names = null, Func<string, bool>? disabled = null)
    {
        var list = (names ?? Fruits).ToArray();
        return new ListCollection<string, string>(() => list, static s => s, static s => s, disabled);
    }

    static SelectionModel<string> Model(SelectionMode mode, params string[] keys)
    {
        var model = new SelectionModel<string>(mode);
        var d = new ChangeDetails(ChangeReason.None);
        model.Set(keys, ref d);
        return model;
    }

    static Combobox<string> Make(string? chosen = null, IEnumerable<string>? names = null, Func<string, bool>? disabled = null) =>
        new(Options(names, disabled), chosen is null ? null : Model(SelectionMode.Single, chosen));

    static string? Value(ComboboxBase<string> box) => box.Selection.TryGetFirst(out var key) ? key : null;

    static string? Highlighted(ComboboxBase<string> box) => box.TryGetHighlighted(out var key) ? key : null;

    static string[] Values(ComboboxBase<string> box) => box.Selection.ToImmutableArray().ToArray();

    static TestWindow Window(ComboboxBase<string> box, out App app, IEnumerable<string>? names = null,
        Func<Node>? chips = null, bool keepMounted = false)
    {
        var a = app = new App();
        var list = (names ?? Fruits).ToArray();
        Node Option(string name) => a.Options[name] = box.Item(Div().W(200).H(24).Px(8).Child(Text(name)), name);
        return new TestWindow(() => Div().SizeFull().P(40).FlexCol().Gap(16).ItemsStart().Children(
            a.Label = box.Label(Div().Child(Text("Fruit"))),
            a.Group = box.InputGroup(Div().W(260).H(32).FlexRow().ItemsCenter().Gap(4).Px(4).Children(
                chips?.Invoke() ?? Div(),
                a.Input = box.Input(TextField()).Flex1().H(24),
                a.Clear = box.Clear(Div().W(20).H(20).Child(Text("×"))),
                a.Trigger = box.Trigger(Div().W(20).H(20).Child(Text("▾"))))),
            box.Popover(() => a.Popup = Div().W(220).P(4).FlexCol().Children(
                a.Empty = box.Empty(Div().H(24).Child(Text("No fruit"))),
                a.List = box.List(Div().MaxH(400).FlexCol().Children(list.Select(Option).ToArray()))), keepMounted: keepMounted),
            a.After = Div().W(60).H(30).Focusable().Label("After")));
    }

    static string[] Listed(TestWindow w) => w.Get(Role.ListBox, "Fruit").QueryAll(Role.Option).Select(o => o.Name).ToArray();

    static AccessNode Box(TestWindow w) => w.Get(Role.ComboBox, "Fruit");

    [Fact]
    public void A_limit_shows_only_the_first_matches_typed_or_not() => TestWindow.Run(() =>
    {
        var box = new Combobox<string>(Options()) { Limit = 2 };
        using var w = Window(box, out var a);
        w.Click(a.Input).Key(Key.Down);
        box.Open.Should().BeTrue();
        Listed(w).Should().Equal("Apple", "Apricot");
        w.Type("a");
        Listed(w).Should().Equal("Apple", "Apricot");
        w.Type("n");
        Listed(w).Should().Equal("Banana");
        box.Filtered.Limit = 0;
        w.Draw();
        Listed(w).Should().BeEmpty();
        box.Filtered.Limit = -1;
        w.Key(Key.Backspace).Draw();
        Listed(w).Should().Equal("Apple", "Apricot", "Banana", "Café au lait", "Date");
    });

    [Fact]
    public void The_field_is_a_combo_box_named_by_its_label_showing_the_chosen_value() => TestWindow.Run(() =>
    {
        var box = Make("Cherry");
        using var w = Window(box, out var a);
        var combo = Box(w);
        combo.Popup.Should().Be(AccessPopup.ListBox);
        combo.Has(AccessStates.Collapsed).Should().BeTrue();
        combo.Value.Should().Be("Cherry");
        box.InputValue.Should().Be("Cherry");
        box.Open.Should().BeFalse();
        w.Tree.Query(Role.ListBox).Should().BeNull();
        combo.Controls.Should().BeNull();
        w.Click(a.Label);
        w.Window.Focused.Should().Be(a.Input);
        w.Key(Key.Down);
        box.Open.Should().BeTrue();
        Box(w).Controls!.Node.Should().Be(w.Get(Role.ListBox).Node);
    });

    [Fact]
    public void Pressing_the_lists_own_edge_leaves_the_field_focused_and_the_list_open() => TestWindow.Run(() =>
    {
        var box = Make();
        using var w = Window(box, out var a);
        w.Click(a.Input);
        w.Type("a").Draw();
        box.Open.Should().BeTrue();
        var edge = a.Popup.WindowBounds().Box;
        w.Click(new Point(edge.X + 2, edge.Y + 2)).Draw();
        (box.Open, w.Window.Focused == a.Input).Should().Be((true, true));
        w.Type("p").Draw();
        box.InputValue.Should().Be("ap");
    });

    [Fact]
    public void Typing_opens_the_list_narrowed_to_the_matches_focus_staying_in_the_field() => TestWindow.Run(() =>
    {
        var box = Make();
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("ap");
        box.Open.Should().BeTrue();
        box.Reason.Should().Be(ChangeReason.InputChange);
        Listed(w).Should().Equal(["Apple", "Apricot"]);
        box.Matches.Should().Be(2);
        w.Window.Focused.Should().Be(a.Input);
        a.Options["Banana"].Style.Hidden.Should().BeTrue();
        a.Empty.Style.Hidden.Should().BeTrue();
        Box(w).Has(AccessStates.Expanded).Should().BeTrue();
        w.Type("r");
        Listed(w).Should().Equal(["Apricot"]);
        w.Key(Key.Backspace).Key(Key.Backspace).Key(Key.Backspace);
        Listed(w).Should().Equal(Fruits);
    });

    [Fact]
    public void Matching_ignores_case_accents_spaces_and_punctuation() => TestWindow.Run(() =>
    {
        var box = Make();
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("CAFEAU");
        Listed(w).Should().Equal(["Café au lait"]);
        w.Key("secondary-a").Key(Key.Backspace).Type("x");
        Listed(w).Should().BeEmpty();
        a.Empty.Style.Hidden.Should().BeFalse();
        w.Get(Role.Status).Children[0].Name.Should().Be("No fruit");
    });

    [Fact]
    public void Down_opens_the_list_on_the_first_option_and_the_arrows_move_a_highlight_the_field_announces() => TestWindow.Run(() =>
    {
        var box = Make();
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Key(Key.Down);
        box.Open.Should().BeTrue();
        box.Reason.Should().Be(ChangeReason.ListNavigation);
        Highlighted(box).Should().Be("Apple");
        w.Window.Focused.Should().Be(a.Input);
        (Box(w).ActiveDescendant?.Name).Should().Be("Apple");
        a.Options["Apple"].States.HasFlag(NodeStates.Highlighted).Should().BeTrue();
        w.Key(Key.Down);
        (Box(w).ActiveDescendant?.Name).Should().Be("Apricot");
        a.Options["Apple"].States.HasFlag(NodeStates.Highlighted).Should().BeFalse();
        w.Key(Key.Up).Key(Key.Up);
        box.TryGetHighlighted(out _).Should().BeFalse();
        Box(w).ActiveDescendant.Should().BeNull();
        w.Key(Key.Up);
        Highlighted(box).Should().Be("Date");
    });

    [Fact]
    public void Up_on_the_closed_field_opens_the_list_on_the_last_option() => TestWindow.Run(() =>
    {
        var box = Make();
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Key(Key.Up);
        Highlighted(box).Should().Be("Date");
    });

    [Fact]
    public void Enter_chooses_the_highlighted_option_fills_the_field_and_closes() => TestWindow.Run(() =>
    {
        var box = Make();
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("b").Key(Key.Down).Key(Key.Enter);
        Value(box).Should().Be("Banana");
        box.InputValue.Should().Be("Banana");
        box.Open.Should().BeFalse();
        box.Reason.Should().Be(ChangeReason.ItemPress);
        w.Window.Focused.Should().Be(a.Input);
        w.Advance(Ms(300));
        Box(w).Value.Should().Be("Banana");
    });

    [Fact]
    public void Enter_with_nothing_highlighted_closes_and_goes_on() => TestWindow.Run(() =>
    {
        var box = new Combobox<string>(Options(["Apple"]));
        bool heard = false;
        using var w = new TestWindow(() => Div().OnKeyDown(k => heard = k.Key == Key.Enter).Children(
            box.InputGroup(Div().Child(box.Input(TextField()).W(200).H(24))),
            box.Popover(() => Div().Child(box.List(Div().Children(
                box.Item(Div().H(20).Child(Text("Apple")), "Apple")))))));
        w.Click(w.Get(Role.ComboBox)).Type("a");
        box.Open.Should().BeTrue();
        w.Key(Key.Enter);
        box.Open.Should().BeFalse();
        Value(box).Should().BeNull();
        heard.Should().BeTrue();
    });

    [Fact]
    public void Clicking_an_option_chooses_it_and_leaves_focus_in_the_field() => TestWindow.Run(() =>
    {
        var box = Make();
        using var w = Window(box, out var a);
        w.Click(a.Input);
        box.Open.Should().BeTrue();
        box.Reason.Should().Be(ChangeReason.InputPress);
        w.Click(a.Options["Cherry"]);
        Value(box).Should().Be("Cherry");
        box.InputValue.Should().Be("Cherry");
        box.Open.Should().BeFalse();
        w.Window.Focused.Should().Be(a.Input);
    });

    [Fact]
    public void Escape_closes_without_choosing_and_the_field_shows_the_chosen_value_again() => TestWindow.Run(() =>
    {
        var box = Make("Date");
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Key("secondary-a").Type("ch");
        Listed(w).Should().Equal(["Cherry"]);
        w.Key(Key.Escape);
        box.Open.Should().BeFalse();
        box.Reason.Should().Be(ChangeReason.EscapeKey);
        w.Advance(Ms(300));
        Value(box).Should().Be("Date");
        box.InputValue.Should().Be("Date");
    });

    [Fact]
    public void Escape_on_the_closed_field_clears_the_text_and_the_value() => TestWindow.Run(() =>
    {
        var box = Make("Date");
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Key(Key.Escape);
        Value(box).Should().BeNull();
        box.InputValue.Should().Be("");
    });

    [Fact]
    public void Emptying_the_field_chooses_nothing() => TestWindow.Run(() =>
    {
        var box = Make("Date");
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Key("secondary-a").Key(Key.Backspace);
        Value(box).Should().BeNull();
    });

    [Fact]
    public void Reopened_after_a_choice_the_list_shows_every_option_and_Down_starts_at_the_chosen_one() => TestWindow.Run(() =>
    {
        var box = Make("Cherry");
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Key(Key.Down);
        Listed(w).Should().Equal(Fruits);
        Highlighted(box).Should().Be("Cherry");
        w.Get(Role.Option, "Cherry").Has(AccessStates.Selected).Should().BeTrue();
    });

    [Fact]
    public void The_pointer_highlights_the_option_it_moves_onto_and_leaving_the_list_clears_it() => TestWindow.Run(() =>
    {
        var box = Make();
        using var w = Window(box, out var a);
        w.Click(a.Input);
        w.Hover(a.Options["Banana"]);
        Highlighted(box).Should().Be("Banana");
        w.Hover(new Point(700, 500));
        box.TryGetHighlighted(out _).Should().BeFalse();
    });

    [Fact]
    public void A_group_hides_while_none_of_its_options_match() => TestWindow.Run(() =>
    {
        var box = new Combobox<string>(Options(["Apple", "Leek"]));
        Node fruits = default, veg = default, input = default;
        using var w = new TestWindow(() => Div().Children(
            box.InputGroup(Div().Child(input = box.Input(TextField()).W(200).H(24))),
            box.Popover(() => Div().Child(box.List(Div().Children(
                fruits = box.Group(Div().Child(box.Item(Div().H(20).Child(Text("Apple")), "Apple"))),
                veg = box.Group(Div().Child(box.Item(Div().H(20).Child(Text("Leek")), "Leek")))))))));
        input.Focus();
        w.Draw();
        w.Type("lee");
        fruits.Style.Hidden.Should().BeTrue();
        veg.Style.Hidden.Should().BeFalse();
        w.Key(Key.Down);
        (w.Get(Role.ComboBox).ActiveDescendant?.Name).Should().Be("Leek");
    });

    [Fact]
    public void Tab_out_of_the_field_closes_the_list() => TestWindow.Run(() =>
    {
        var box = Make();
        using var w = Window(box, out var a);
        w.Click(a.Input);
        box.Open.Should().BeTrue();
        w.Tab();
        box.Open.Should().BeFalse();
        box.Reason.Should().Be(ChangeReason.FocusOut);
        w.Window.Focused.Should().Be(a.After);
    });

    [Fact]
    public void A_press_outside_closes_and_the_trigger_toggles_leaving_focus_in_the_field() => TestWindow.Run(() =>
    {
        var box = Make();
        using var w = Window(box, out var a);
        w.Click(a.Trigger);
        box.Open.Should().BeTrue();
        box.Reason.Should().Be(ChangeReason.TriggerPress);
        w.Window.Focused.Should().Be(a.Input);
        w.Click(a.Trigger);
        box.Open.Should().BeFalse();
        w.Click(a.Input);
        box.Open.Should().BeTrue();
        w.Click(new Point(700, 500));
        box.Open.Should().BeFalse();
        box.Reason.Should().Be(ChangeReason.OutsidePress);
    });

    [Fact]
    public void A_press_on_the_groups_padding_focuses_the_field_and_opens_the_list() => TestWindow.Run(() =>
    {
        var box = Make();
        using var w = Window(box, out var a);
        var g = a.Group.WindowPosition;
        w.Click(new Point(g.X + 2, g.Y + 2));
        w.Window.Focused.Should().Be(a.Input);
        box.Open.Should().BeTrue();
    });

    [Fact]
    public void The_clear_button_shows_while_there_is_something_to_clear_and_clears_it() => TestWindow.Run(() =>
    {
        var box = Make("Banana");
        using var w = Window(box, out var a);
        a.Clear.Style.Hidden.Should().BeFalse();
        w.Click(a.Clear);
        Value(box).Should().BeNull();
        box.InputValue.Should().Be("");
        a.Clear.Style.Hidden.Should().BeTrue();
        w.Window.Focused.Should().Be(a.Input);
    });

    [Fact]
    public void Auto_highlight_highlights_the_first_match_as_the_user_types() => TestWindow.Run(() =>
    {
        var box = new Combobox<string>(Options()) { AutoHighlight = true };
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("c");
        Highlighted(box).Should().Be("Apricot");
        w.Type("h");
        Highlighted(box).Should().Be("Cherry");
        w.Key(Key.Enter);
        Value(box).Should().Be("Cherry");
    });

    [Fact]
    public void A_refused_choice_keeps_the_list_open_with_the_query() => TestWindow.Run(() =>
    {
        var box = new Combobox<string>(Options(), new SelectionModel<string> { OnChange = (ReadOnlySpan<string> _, ref ChangeDetails d) => d.Cancel() });
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("ba").Key(Key.Down).Key(Key.Enter);
        Value(box).Should().BeNull();
        box.Open.Should().BeTrue();
        box.InputValue.Should().Be("ba");
    });

    [Fact]
    public void Read_only_it_opens_and_browses_but_takes_no_typing_or_choice() => TestWindow.Run(() =>
    {
        var box = new Combobox<string>(Options(), Model(SelectionMode.Single, "Apple")) { ReadOnly = () => true };
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("x");
        box.InputValue.Should().Be("Apple");
        w.Key(Key.Down).Key(Key.Down);
        Highlighted(box).Should().Be("Apricot");
        w.Key(Key.Enter);
        Value(box).Should().Be("Apple");
        Box(w).Has(AccessStates.ReadOnly).Should().BeTrue();
    });

    [Fact]
    public void Disabled_nothing_opens_it() => TestWindow.Run(() =>
    {
        var box = new Combobox<string>(Options()) { Disabled = () => true };
        using var w = Window(box, out var a);
        w.Click(a.Trigger).Click(a.Input);
        box.Open.Should().BeFalse();
        Box(w).Has(AccessStates.Disabled).Should().BeTrue();
    });

    [Fact]
    public void A_disabled_option_is_passed_by_the_keys_and_the_pointer_and_chooses_nothing() => TestWindow.Run(() =>
    {
        var box = Make(disabled: n => n == "Apple");
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Key(Key.Down);
        Highlighted(box).Should().Be("Apricot");
        w.Get(Role.Option, "Apple").Has(AccessStates.Disabled).Should().BeTrue();
        w.Key(Key.Up);
        box.TryGetHighlighted(out _).Should().BeFalse();
        w.Hover(a.Options["Apple"]);
        box.TryGetHighlighted(out _).Should().BeFalse();
        w.Click(a.Options["Apple"]);
        Value(box).Should().BeNull();
        box.Open.Should().BeTrue();
    });

    [Fact]
    public void The_list_scrolls_the_highlight_into_view_and_back_to_the_top_as_the_user_types() => TestWindow.Run(() =>
    {
        var names = Enumerable.Range(1, 40).Select(i => $"Item {i:00}").ToArray();
        var box = Make(names: names);
        using var w = Window(box, out var a, names);
        a.Input.Focus();
        w.Draw();
        w.Key(Key.Up);
        w.Draw();
        (a.List.ScrollOffset.Y > 0).Should().BeTrue();
        w.Type("i");
        w.Draw();
        a.List.ScrollOffset.Y.Should().Be(0);
    });

    [Fact]
    public void Several_values_toggle_in_an_open_list_and_show_as_chips() => TestWindow.Run(() =>
    {
        var box = new Combobox<string>(Options(), new SelectionModel<string>(SelectionMode.Multiple));
        Node chips = default;
        using var w = Window(box, out var a, chips: () => chips = box.Chips(Div().FlexRow().For<string>(() => box.Selection.ToImmutableArray(), v =>
            box.Chip(Div().H(20).Px(4).Children(Text(v), box.ChipRemove(Div().W(12).H(12).Label("Remove " + v), v)), v))));
        w.Click(a.Input);
        w.Click(a.Options["Banana"]).Click(a.Options["Date"]);
        Values(box).Should().Equal(["Banana", "Date"]);
        box.Open.Should().BeTrue();
        (w.Get(Role.ListBox, "Fruit").Has(AccessStates.None) && w.Get(Role.ListBox, "Fruit").Multiselectable).Should().BeTrue();
        w.Get(Role.Option, "Date").Has(AccessStates.Selected).Should().BeTrue();
        w.Click(a.Options["Banana"]);
        Values(box).Should().Equal(["Date"]);
        w.Click(a.Options["Apple"]);
        w.Get(Role.Toolbar).QueryAll(Role.Button).Count.Should().Be(2);
        w.Click(w.Get(Role.Button, "Remove Date"));
        Values(box).Should().Equal(["Apple"]);
        w.Window.Focused.Should().Be(a.Input);
    });

    [Fact]
    public void Backspace_in_the_empty_field_takes_the_last_value_off_and_Left_moves_to_the_chips() => TestWindow.Run(() =>
    {
        var box = new Combobox<string>(Options(), Model(SelectionMode.Multiple, "Apple", "Cherry", "Date"));
        var made = new Dictionary<string, Node>();
        using var w = Window(box, out var a, chips: () => box.Chips(Div().FlexRow().For<string>(() => box.Selection.ToImmutableArray(), v =>
            made[v] = box.Chip(Div().H(20).Px(4).Child(Text(v)), v))));
        a.Input.Focus();
        w.Draw();
        w.Key(Key.Backspace);
        Values(box).Should().Equal(["Apple", "Cherry"]);
        w.Key(Key.Left);
        w.Window.Focused.Should().Be(made["Cherry"]);
        w.Key(Key.Left);
        w.Window.Focused.Should().Be(made["Apple"]);
        w.Key(Key.Delete);
        Values(box).Should().Equal(["Cherry"]);
        w.Window.Focused.Should().Be(a.Input);
    });

    [Fact]
    public void With_several_values_the_query_clears_once_the_list_closes() => TestWindow.Run(() =>
    {
        var box = new Combobox<string>(Options(), new SelectionModel<string>(SelectionMode.Multiple));
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("ap").Key(Key.Down).Key(Key.Enter);
        Values(box).Should().Equal(["Apple"]);
        box.Open.Should().BeFalse();
        w.Advance(Ms(300));
        box.InputValue.Should().Be("");
    });

    [Fact]
    public void With_the_field_in_the_popup_the_trigger_is_the_combo_box_and_focus_goes_in_and_back() => TestWindow.Run(() =>
    {
        var box = new Combobox<string>(Options());
        Node trigger = default, input = default;
        var options = new Dictionary<string, Node>();
        using var w = new TestWindow(() => Div().P(40).FlexCol().Gap(10).ItemsStart().Children(
            box.Label(Div().Child(Text("Fruit"))),
            trigger = box.Trigger(Div().W(160).H(30).Child(box.ValueText(Div(), placeholder: "Pick"))),
            box.Popover(() => Div().W(200).FlexCol().Children(
                input = box.Input(TextField()).H(24),
                box.List(Div().FlexCol().Children(Fruits.Select(f =>
                    options[f] = box.Item(Div().H(20).Child(Text(f)), f)).ToArray()))))));
        (w.Get(Role.ComboBox, "Fruit").Value ?? "").Should().Be("");
        trigger.TextContent().Should().Be("Pick");
        w.Click(trigger);
        box.Open.Should().BeTrue();
        w.Advance(Ms(50));
        w.Window.Focused.Should().Be(input);
        w.Get(Role.Dialog).Name.Should().Be("Fruit");
        w.Type("ch").Key(Key.Down).Key(Key.Enter);
        Value(box).Should().Be("Cherry");
        box.Open.Should().BeFalse();
        w.Advance(Ms(300));
        w.Window.Focused.Should().Be(trigger);
        w.Get(Role.ComboBox, "Fruit").Value.Should().Be("Cherry");
        w.Click(trigger);
        w.Advance(Ms(50));
        box.InputValue.Should().Be("");
        w.Get(Role.ListBox).QueryAll(Role.Option).Select(o => o.Name).ToArray().Should().Equal(Fruits);
    });

    [Fact]
    public void An_autocomplete_opens_as_the_user_types_not_on_a_press_and_Enter_fills_the_text() => TestWindow.Run(() =>
    {
        var ac = new Autocomplete<string>(Options());
        using var w = Window(ac, out var a);
        w.Click(a.Input);
        ac.Open.Should().BeFalse();
        w.Type("ba");
        ac.Open.Should().BeTrue();
        Listed(w).Should().Equal(["Banana"]);
        ac.TryGetHighlighted(out _).Should().BeFalse();
        w.Get(Role.Option, "Banana").Has(AccessStates.Selected).Should().BeFalse();
        w.Key(Key.Down).Key(Key.Enter);
        ac.Value.Should().Be("Banana");
        ac.Open.Should().BeFalse();
        w.Advance(Ms(300));
        ac.Value.Should().Be("Banana");
    });

    [Fact]
    public void An_autocompletes_text_is_whatever_was_typed_and_Escape_closed_clears_it() => TestWindow.Run(() =>
    {
        var ac = new Autocomplete<string>(Options());
        using var w = Window(ac, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("kiwi");
        ac.Value.Should().Be("kiwi");
        Listed(w).Should().BeEmpty();
        w.Key(Key.Escape);
        ac.Open.Should().BeFalse();
        ac.Value.Should().Be("kiwi");
        w.Advance(Ms(300));
        ac.Value.Should().Be("kiwi");
        w.Key(Key.Escape);
        ac.Value.Should().Be("");
    });

    [Fact]
    public void In_both_mode_the_field_completes_what_is_typed_and_shows_the_option_the_arrows_highlight() => TestWindow.Run(() =>
    {
        var ac = new Autocomplete<string>(Options()) { Mode = AutocompleteMode.Both };
        using var w = Window(ac, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("ap");
        ac.Value.Should().Be("Apple");
        ac.Shown.Should().Be("Apple");
        a.Input.Text.Should().Be("Apple");
        Listed(w).Should().Equal(["Apple", "Apricot"]);
        w.Key(Key.Down);
        ac.Shown.Should().Be("Apricot");
        ac.Value.Should().Be("Apple");
        a.Input.Text.Should().Be("Apricot");
        w.Hover(a.Options["Apple"]);
        a.Input.Text.Should().Be("Apricot");
        w.Key(Key.Down).Key(Key.Down);
        ac.TryGetHighlighted(out _).Should().BeFalse();
        a.Input.Text.Should().Be("Apple");
        w.Key(Key.Down).Type("s");
        ac.Value.Should().Be("Apples");
    });

    [Fact]
    public void In_none_mode_the_list_shows_every_option_whatever_is_typed() => TestWindow.Run(() =>
    {
        var ac = new Autocomplete<string>(Options()) { Mode = AutocompleteMode.None };
        using var w = Window(ac, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("zz");
        Listed(w).Should().Equal(Fruits);
        w.Key(Key.Down);
        a.Input.Text.Should().Be("zz");
    });

    [Fact]
    public void A_mode_that_doesnt_narrow_holds_from_the_start_when_the_field_starts_with_text() => TestWindow.Run(() =>
    {
        foreach (var mode in new[] { AutocompleteMode.None, AutocompleteMode.Inline })
        {
            var ac = new Autocomplete<string>(Options(), "zz") { Mode = mode };
            using var w = Window(ac, out var a);
            a.Input.Focus();
            w.Draw();
            w.Key(Key.Down);
            Listed(w).Should().Equal(Fruits, mode.ToString());
        }
    });

    [Fact]
    public void Always_highlighted_the_first_option_is_highlighted_whenever_none_is() => TestWindow.Run(() =>
    {
        var ac = new Autocomplete<string>(Options()) { AlwaysHighlight = true };
        using var w = Window(ac, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("a");
        Highlighted(ac).Should().Be("Apple");
        w.Hover(a.Options["Banana"]).Hover(new Point(700, 500));
        Highlighted(ac).Should().Be("Apple");
        w.Key(Key.Down).Key(Key.Down).Key(Key.Down).Key(Key.Down);
        ac.TryGetHighlighted(out _).Should().BeTrue();
    });

    [Fact]
    public void Each_move_of_the_highlight_is_heard_with_what_moved_it() => TestWindow.Run(() =>
    {
        var heard = new List<PointerKind?>();
        var box = new Combobox<string>(Options()) { OnHighlightChange = by => heard.Add(by) };
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Key(Key.Down);
        w.Hover(a.Options["Cherry"]);
        w.Key(Key.Escape).Advance(Ms(300));
        heard.Should().Equal([PointerKind.Keyboard, PointerKind.Mouse, null]);
    });

    [Fact]
    public void Options_in_a_virtual_list_filter_by_the_collections_text_and_are_reached_before_their_rows_are_made() => TestWindow.Run(() =>
    {
        var ids = Enumerable.Range(1, 2_000).ToArray();
        var items = new ListCollection<int, int>(() => ids, static i => i, static i => $"Row{i:D4}");
        var box = new Combobox<int>(items);
        Node input = default;
        using var w = new TestWindow(() => Div().SizeFull().P(40).FlexCol().Gap(10).ItemsStart().Children(
            box.Label(Div().Child(Text("Row"))),
            box.InputGroup(Div().W(260).H(32).Child(input = box.Input(TextField()).W(200).H(24))),
            box.Popover(() =>
            {
                var view = VirtualList<int>(() => box.Filtered.Keys, 24,
                    row => box.Item(Div().H(24).Child(Text(() => $"#{row.Item}")), row, static i => i));
                box.Layout = view;
                return Div().W(220).FlexCol().Child(box.List(view.Node.H(240)));
            })));
        input.Focus();
        w.Draw();
        w.Key(Key.Up).Draw();
        box.IsHighlighted(2000).Should().BeTrue();
        (w.Get(Role.ComboBox, "Row").ActiveDescendant?.Name).Should().Be("#2000");
        w.Type("row15").Draw();
        box.Matches.Should().Be(100);
        w.Get(Role.ListBox, "Row").QueryAll(Role.Option).Select(o => o.Name).First().Should().Be("#1500");
        w.Key(Key.Down).Draw();
        box.IsHighlighted(1500).Should().BeTrue();
        w.Key(Key.Up).Key(Key.Up).Draw();
        box.IsHighlighted(1599).Should().BeTrue();
        (w.Get(Role.ComboBox, "Row").ActiveDescendant?.Name).Should().Be("#1599");
        w.Key(Key.Enter).Draw();
        box.Selection.TryGetFirst(out var chosen).Should().BeTrue();
        chosen.Should().Be(1599);
        box.InputValue.Should().Be("Row1599");
        box.Open.Should().BeFalse();
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Fact]
        public void The_text_filter_ignores_case_accents_width_spaces_and_punctuation_and_allocates_nothing()
        {
            var f = TextFilter.Invariant;
            f.Contains("Café au lait", "cafe").Should().BeTrue();
            f.Contains("New York", "newyork").Should().BeTrue();
            f.Contains("ｆｏｏ bar", "FOO").Should().BeTrue();
            f.Contains("Ångström", "angstrom").Should().BeTrue();
            f.Contains("x²", "x2").Should().BeTrue();
            f.Contains("C++", "c++").Should().BeTrue();
            f.Contains("C", "c++").Should().BeFalse();
            f.Contains("anything", "").Should().BeTrue();
            f.Contains("Straße", "strasse").Should().BeTrue();
            f.Contains("Strasse", "straße").Should().BeTrue();
            f.Contains("Œuvre complète", "oeuvre").Should().BeTrue();
            f.Contains("Łódź", "lodz").Should().BeTrue();
            f.Contains("Ørsted", "orsted").Should().BeTrue();
            f.Contains("ﬁle", "file").Should().BeTrue();
            f.Contains("Chapter Ⅻ", "xii").Should().BeTrue();
            f.Contains("カタカナ", "かたかな").Should().BeTrue();
            f.Contains("ｶﾀｶﾅ", "カタカナ").Should().BeTrue();
            f.Contains("a < b", "ab").Should().BeFalse();
            TextFilter.MaxFoldedLength(1).Should().Be(3);
            Span<char> into = stackalloc char[3];
            into[..f.Fold("ﬃ", into)].ToString().Should().Be("ffi");
            f.StartsWith("Ελλάδα", "ελλα").Should().BeTrue();
            f.EndsWith("Δρόμος", "ΜΟΣ").Should().BeTrue();
            f.StartsWith("Banana", "nana").Should().BeFalse();
            for (int c = 0; c < 0x80; c++)
            {
                char ch = (char)c;
                string expected = char.IsAsciiLetterOrDigit(ch) ? char.ToLowerInvariant(ch).ToString() : "$+<=>^`|~".Contains(ch) ? ch.ToString() : "";
                into[..f.Fold(ch.ToString(), into)].ToString().Should().Be(expected);
            }
            Allocation.Measure(i => f.Contains("Café au lait", (i & 1) == 0 ? "cafe" : "LAIT"), 0, 1000).Should().Be(0);
        }

        [Theory]
        [InlineData("type")]
        [InlineData("arrows")]
        [InlineData("hover")]
        [InlineData("choose")]
        public void Typing_moving_and_choosing_allocate_nothing_once_warm(string scenario) => TestWindow.Run(() =>
        {
            var names = Fruits.Concat(Enumerable.Range(1, 24).Select(i => $"Option {i}")).ToArray();
            var box = new Combobox<string>(Options(names));
            using var w = Window(box, out var a, names, keepMounted: true);
            a.Input.Focus();
            w.Draw();
            if (scenario is "arrows" or "hover")
            {
                w.Key(Key.Down).Advance(Ms(300));
            }

            Action<int> step = scenario switch
            {
                "type" => i =>
                {
                    if ((i & 1) == 0)
                    {
                        w.Type("a");
                    }
                    else
                    {
                        w.Key(Key.Backspace);
                    }
                }
                ,
                "arrows" => i => w.Key((i & 8) == 0 ? Key.Down : Key.Up),
                "hover" => i => w.Hover((i & 1) == 0 ? a.Options["Apple"] : a.Options["Cherry"]),
                _ => i => { w.Key(Key.Down).Advance(Ms(17)); w.Key(Key.Enter).Advance(Ms(300)); }
                ,
            };
            long budget = scenario == "type" ? 20 * 24 : 0;
            long bytes = Allocation.Steady(step, 40, 40, budget);
            (bytes <= budget).Should().BeTrue($"{scenario}: {bytes} bytes over 40 steps");
        });
    }
}
