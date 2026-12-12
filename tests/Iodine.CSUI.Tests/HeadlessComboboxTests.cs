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
        public Node Label, Group, Input, Trigger, Clear, Positioner, Popup, List, Empty, After;
        public readonly Dictionary<string, Node> Options = new();
    }

    static TestWindow Window<T>(ComboboxBase<T> box, out App app, IEnumerable<string>? names = null, Func<string, T>? value = null,
        Func<string, Func<bool>?>? disabled = null, Func<Node>? chips = null, bool keepMounted = false)
    {
        var a = app = new App();
        value ??= s => (T)(object)s;
        var list = (names ?? Fruits).ToArray();
        Node Option(string name) =>
            a.Options[name] = box.Item(value(name), disabled?.Invoke(name)).Root(Div().W(200).H(24).Px(8).Child(Text(name)));
        return new TestWindow(() => Div().SizeFull().P(40).FlexCol().Gap(16).ItemsStart().Children(
            a.Label = box.Label(Div().Child(Text("Fruit"))),
            a.Group = box.InputGroup(Div().W(260).H(32).FlexRow().ItemsCenter().Gap(4).Px(4).Children(
                chips?.Invoke() ?? Div(),
                a.Input = box.Input(TextField()).Flex1().H(24),
                a.Clear = box.Clear(Div().W(20).H(20).Child(Text("×"))),
                a.Trigger = box.Trigger(Div().W(20).H(20).Child(Text("▾"))))),
            box.Portal(() => a.Positioner = box.Positioner(Div()).Child(
                a.Popup = box.Popup(Div().W(220).P(4).FlexCol().Children(
                    a.Empty = box.Empty(Div().H(24).Child(Text("No fruit"))),
                    a.List = box.List(Div().MaxH(400).FlexCol().Children(list.Select(Option).ToArray()))))), keepMounted),
            a.After = Div().W(60).H(30).Focusable().Label("After")));
    }

    static string[] Listed(TestWindow w) => w.Get(Role.ListBox, "Fruit").QueryAll(Role.Option).Select(o => o.Name).ToArray();

    static AccessNode Box(TestWindow w) => w.Get(Role.ComboBox, "Fruit");

    // ---------------------------------------------------------------- the field

    [Fact]
    public void The_field_is_a_combo_box_named_by_its_label_showing_the_chosen_value() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>("Cherry");
        using var w = Window(box, out var a);
        var combo = Box(w);
        combo.Popup.Should().Be(AccessPopup.ListBox);
        combo.Has(AccessStates.Collapsed).Should().BeTrue();
        combo.Value.Should().Be("Cherry");
        box.InputValue.Should().Be("Cherry");
        box.Open.Should().BeFalse();
        w.Tree.Query(Role.ListBox).Should().BeNull();
        w.Click(a.Label);                                          // the label focuses the field
        w.Window.Focused.Should().Be(a.Input);
    });

    [Fact]
    public void Typing_opens_the_list_narrowed_to_the_matches_focus_staying_in_the_field() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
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
        Listed(w).Should().Equal(Fruits);                           // an empty query shows them all
    });

    [Fact]
    public void Matching_ignores_case_accents_spaces_and_punctuation() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("CAFEAU");
        Listed(w).Should().Equal(["Café au lait"]);
        w.Key("secondary-a").Key(Key.Backspace).Type("x");
        Listed(w).Should().BeEmpty();
        a.Empty.Style.Hidden.Should().BeFalse();                        // nothing matches: the empty part shows
        w.Get(Role.Status).Children[0].Name.Should().Be("No fruit");   // a live region reads what it holds
    });

    [Fact]
    public void Down_opens_the_list_on_the_first_option_and_the_arrows_move_a_highlight_the_field_announces() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Key(Key.Down);
        box.Open.Should().BeTrue();
        box.Reason.Should().Be(ChangeReason.ListNavigation);
        box.Highlighted.Should().Be(a.Options["Apple"]);
        w.Window.Focused.Should().Be(a.Input);                   // focus stays in the field
        (Box(w).ActiveDescendant?.Name).Should().Be("Apple");
        a.Options["Apple"].States.HasFlag(NodeStates.Highlighted).Should().BeTrue();
        w.Key(Key.Down);
        (Box(w).ActiveDescendant?.Name).Should().Be("Apricot");
        a.Options["Apple"].States.HasFlag(NodeStates.Highlighted).Should().BeFalse();
        w.Key(Key.Up).Key(Key.Up);                                // past the first: back to the field, nothing highlighted
        box.Highlighted.IsAlive.Should().BeFalse();
        Box(w).ActiveDescendant.Should().BeNull();
        w.Key(Key.Up);                                            // then round to the last
        box.Highlighted.Should().Be(a.Options["Date"]);
    });

    [Fact]
    public void Up_on_the_closed_field_opens_the_list_on_the_last_option() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Key(Key.Up);
        box.Highlighted.Should().Be(a.Options["Date"]);
    });

    [Fact]
    public void Enter_chooses_the_highlighted_option_fills_the_field_and_closes() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("b").Key(Key.Down).Key(Key.Enter);
        box.Value.Should().Be("Banana");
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
        var box = new Combobox<string?>();
        bool heard = false;
        using var w = new TestWindow(() => Div().OnKeyDown(k => heard = k.Key == Key.Enter).Children(
            box.InputGroup(Div().Child(box.Input(TextField()).W(200).H(24))),
            box.Portal(() => box.Positioner(Div()).Child(box.Popup(Div().Child(box.List(Div().Children(
                box.Item("Apple").Root(Div().H(20).Child(Text("Apple")))))))))));
        w.Click(w.Get(Role.ComboBox)).Type("a");
        box.Open.Should().BeTrue();
        w.Key(Key.Enter);
        box.Open.Should().BeFalse();
        box.Value.Should().BeNull();
        heard.Should().BeTrue();
    });

    [Fact]
    public void Clicking_an_option_chooses_it_and_leaves_focus_in_the_field() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
        using var w = Window(box, out var a);
        w.Click(a.Input);
        box.Open.Should().BeTrue();
        box.Reason.Should().Be(ChangeReason.InputPress);
        w.Click(a.Options["Cherry"]);
        box.Value.Should().Be("Cherry");
        box.InputValue.Should().Be("Cherry");
        box.Open.Should().BeFalse();
        w.Window.Focused.Should().Be(a.Input);
    });

    [Fact]
    public void Escape_closes_without_choosing_and_the_field_shows_the_chosen_value_again() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>("Date");
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Key("secondary-a").Type("ch");
        Listed(w).Should().Equal(["Cherry"]);
        w.Key(Key.Escape);
        box.Open.Should().BeFalse();
        box.Reason.Should().Be(ChangeReason.EscapeKey);
        w.Advance(Ms(300));
        box.Value.Should().Be("Date");
        box.InputValue.Should().Be("Date");                      // the query is dropped once the list has closed
    });

    [Fact]
    public void Escape_on_the_closed_field_clears_the_text_and_the_value() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>("Date");
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Key(Key.Escape);
        box.Value.Should().BeNull();
        box.InputValue.Should().Be("");
    });

    [Fact]
    public void Emptying_the_field_chooses_nothing() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>("Date");
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Key("secondary-a").Key(Key.Backspace);
        box.Value.Should().BeNull();
    });

    [Fact]
    public void Reopened_after_a_choice_the_list_shows_every_option_and_Down_starts_at_the_chosen_one() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>("Cherry");
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Key(Key.Down);
        Listed(w).Should().Equal(Fruits);                           // the text only mirrors the choice: no narrowing
        box.Highlighted.Should().Be(a.Options["Cherry"]);
        w.Get(Role.Option, "Cherry").Has(AccessStates.Selected).Should().BeTrue();
    });

    [Fact]
    public void The_pointer_highlights_the_option_it_moves_onto_and_leaving_the_list_clears_it() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
        using var w = Window(box, out var a);
        w.Click(a.Input);
        w.Hover(a.Options["Banana"]);
        box.Highlighted.Should().Be(a.Options["Banana"]);
        w.Hover(new Point(700, 500));
        box.Highlighted.IsAlive.Should().BeFalse();
    });

    [Fact]
    public void A_group_hides_while_none_of_its_options_match() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
        Node fruits = default, veg = default, input = default;
        using var w = new TestWindow(() => Div().Children(
            box.InputGroup(Div().Child(input = box.Input(TextField()).W(200).H(24))),
            box.Portal(() => box.Positioner(Div()).Child(box.Popup(Div().Child(box.List(Div().Children(
                fruits = box.Group(Div().Child(box.Item("Apple").Root(Div().H(20).Child(Text("Apple"))))),
                veg = box.Group(Div().Child(box.Item("Leek").Root(Div().H(20).Child(Text("Leek")))))))))))));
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
        var box = new Combobox<string?>();
        using var w = Window(box, out var a);
        w.Click(a.Input);
        box.Open.Should().BeTrue();
        w.Tab();
        box.Open.Should().BeFalse();
        box.Reason.Should().Be(ChangeReason.FocusOut);
        w.Window.Focused.Should().Be(a.After);                  // the trigger and clear button are no Tab stops
    });

    [Fact]
    public void A_press_outside_closes_and_the_trigger_toggles_leaving_focus_in_the_field() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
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
        var box = new Combobox<string?>();
        using var w = Window(box, out var a);
        var g = a.Group.WindowPosition;
        w.Click(new Point(g.X + 2, g.Y + 2));
        w.Window.Focused.Should().Be(a.Input);
        box.Open.Should().BeTrue();
    });

    [Fact]
    public void The_clear_button_shows_while_there_is_something_to_clear_and_clears_it() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>("Banana");
        using var w = Window(box, out var a);
        a.Clear.Style.Hidden.Should().BeFalse();
        w.Click(a.Clear);
        box.Value.Should().BeNull();
        box.InputValue.Should().Be("");
        a.Clear.Style.Hidden.Should().BeTrue();
        w.Window.Focused.Should().Be(a.Input);
    });

    [Fact]
    public void Auto_highlight_highlights_the_first_match_as_the_user_types() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?> { AutoHighlight = true };
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("c");
        box.Highlighted.Should().Be(a.Options["Apricot"]);      // "c" is in apriCot: the first match in order
        w.Type("h");
        box.Highlighted.Should().Be(a.Options["Cherry"]);
        w.Key(Key.Enter);
        box.Value.Should().Be("Cherry");
    });

    [Fact]
    public void A_refused_choice_keeps_the_list_open_with_the_query() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?> { OnChange = (string? v, ref ChangeDetails d) => d.Cancel() };
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("ba").Key(Key.Down).Key(Key.Enter);
        box.Value.Should().BeNull();
        box.Open.Should().BeTrue();
        box.InputValue.Should().Be("ba");
    });

    [Fact]
    public void Read_only_it_opens_and_browses_but_takes_no_typing_or_choice() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>("Apple") { ReadOnly = () => true };
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("x");
        box.InputValue.Should().Be("Apple");
        w.Key(Key.Down).Key(Key.Down);
        box.Highlighted.Should().Be(a.Options["Apricot"]);
        w.Key(Key.Enter);
        box.Value.Should().Be("Apple");
        Box(w).Has(AccessStates.ReadOnly).Should().BeTrue();
    });

    [Fact]
    public void Disabled_nothing_opens_it() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?> { Disabled = () => true };
        using var w = Window(box, out var a);
        w.Click(a.Trigger).Click(a.Input);
        box.Open.Should().BeFalse();
        Box(w).Has(AccessStates.Disabled).Should().BeTrue();
    });

    [Fact]
    public void A_disabled_option_can_be_highlighted_and_chooses_nothing() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
        using var w = Window(box, out var a, disabled: n => n == "Apple" ? () => true : null);
        a.Input.Focus();
        w.Draw();
        w.Key(Key.Down);
        box.Highlighted.Should().Be(a.Options["Apple"]);
        w.Key(Key.Enter);
        box.Value.Should().BeNull();
    });

    [Fact]
    public void The_list_scrolls_the_highlight_into_view_and_back_to_the_top_as_the_user_types() => TestWindow.Run(() =>
    {
        var names = Enumerable.Range(1, 40).Select(i => $"Item {i:00}").ToArray();
        var box = new Combobox<string?>();
        using var w = Window(box, out var a, names);
        a.Input.Focus();
        w.Draw();
        w.Key(Key.Up);                                            // the last, far below
        w.Draw();
        (a.List.ScrollOffset.Y > 0).Should().BeTrue();
        w.Type("i");
        w.Draw();
        a.List.ScrollOffset.Y.Should().Be(0);
    });

    // ---------------------------------------------------------------- several values

    [Fact]
    public void Several_values_toggle_in_an_open_list_and_show_as_chips() => TestWindow.Run(() =>
    {
        var values = Signal(ImmutableArray<string>.Empty);
        var box = new Combobox<string>(values);
        Node chips = default;
        using var w = Window(box, out var a, chips: () => chips = box.Chips(Div().FlexRow().For<string>(() => values.Value, v =>
            box.Chip(Div().H(20).Px(4).Children(Text(v), box.ChipRemove(Div().W(12).H(12).Label("Remove " + v), v)), v))));
        w.Click(a.Input);
        w.Click(a.Options["Banana"]).Click(a.Options["Date"]);
        box.Values.ToArray().Should().Equal(["Banana", "Date"]);
        box.Open.Should().BeTrue();                                     // several values: the list stays
        (w.Get(Role.ListBox, "Fruit").Has(AccessStates.None) && w.Get(Role.ListBox, "Fruit").Multiselectable).Should().BeTrue();
        w.Get(Role.Option, "Date").Has(AccessStates.Selected).Should().BeTrue();
        w.Click(a.Options["Banana"]);
        box.Values.ToArray().Should().Equal(["Date"]);
        w.Click(a.Options["Apple"]);
        w.Get(Role.Toolbar).QueryAll(Role.Button).Count.Should().Be(2);
        w.Click(w.Get(Role.Button, "Remove Date"));                // a chip's remove button
        box.Values.ToArray().Should().Equal(["Apple"]);
        w.Window.Focused.Should().Be(a.Input);
    });

    [Fact]
    public void Backspace_in_the_empty_field_takes_the_last_value_off_and_Left_moves_to_the_chips() => TestWindow.Run(() =>
    {
        var values = Signal(ImmutableArray.Create("Apple", "Cherry", "Date"));
        var box = new Combobox<string>(values);
        var made = new Dictionary<string, Node>();
        using var w = Window(box, out var a, chips: () => box.Chips(Div().FlexRow().For<string>(() => values.Value, v =>
            made[v] = box.Chip(Div().H(20).Px(4).Child(Text(v)), v))));
        a.Input.Focus();
        w.Draw();
        w.Key(Key.Backspace);
        box.Values.ToArray().Should().Equal(["Apple", "Cherry"]);
        w.Key(Key.Left);
        w.Window.Focused.Should().Be(made["Cherry"]);
        w.Key(Key.Left);
        w.Window.Focused.Should().Be(made["Apple"]);
        w.Key(Key.Delete);                                         // the chip's value goes; focus to the field, there being none before
        box.Values.ToArray().Should().Equal(["Cherry"]);
        w.Window.Focused.Should().Be(a.Input);
    });

    [Fact]
    public void With_several_values_the_query_clears_once_the_list_closes() => TestWindow.Run(() =>
    {
        var box = new Combobox<string>(Signal(ImmutableArray<string>.Empty));
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("ap").Key(Key.Down).Key(Key.Enter);                 // filtering, the field outside: choosing closes it
        box.Values.ToArray().Should().Equal(["Apple"]);
        box.Open.Should().BeFalse();
        w.Advance(Ms(300));
        box.InputValue.Should().Be("");
    });

    // ---------------------------------------------------------------- the field inside the popup

    [Fact]
    public void With_the_field_in_the_popup_the_trigger_is_the_combo_box_and_focus_goes_in_and_back() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
        Node trigger = default, input = default;
        var options = new Dictionary<string, Node>();
        using var w = new TestWindow(() => Div().P(40).FlexCol().Gap(10).ItemsStart().Children(
            box.Label(Div().Child(Text("Fruit"))),
            trigger = box.Trigger(Div().W(160).H(30).Child(box.ValueText(Div(), placeholder: "Pick"))),
            box.Portal(() => box.Positioner(Div()).Child(box.Popup(Div().W(200).FlexCol().Children(
                input = box.Input(TextField()).H(24),
                box.List(Div().FlexCol().Children(Fruits.Select(f =>
                    options[f] = box.Item(f).Root(Div().H(20).Child(Text(f)))).ToArray()))))))));
        (w.Get(Role.ComboBox, "Fruit").Value ?? "").Should().Be("");   // the placeholder shows, and is no value
        trigger.TextContent().Should().Be("Pick");
        w.Click(trigger);
        box.Open.Should().BeTrue();
        w.Advance(Ms(50));
        w.Window.Focused.Should().Be(input);                     // focus moves to the field in the popup
        w.Type("ch").Key(Key.Down).Key(Key.Enter);
        box.Value.Should().Be("Cherry");
        box.Open.Should().BeFalse();
        w.Advance(Ms(300));
        w.Window.Focused.Should().Be(trigger);                   // and back to the trigger
        w.Get(Role.ComboBox, "Fruit").Value.Should().Be("Cherry");
        w.Click(trigger);
        w.Advance(Ms(50));
        box.InputValue.Should().Be("");                          // the popup's field opens empty
        w.Get(Role.ListBox).QueryAll(Role.Option).Select(o => o.Name).ToArray().Should().Equal(Fruits);
    });

    // ---------------------------------------------------------------- autocomplete

    [Fact]
    public void An_autocomplete_opens_as_the_user_types_not_on_a_press_and_Enter_fills_the_text() => TestWindow.Run(() =>
    {
        var ac = new Autocomplete<string>();
        using var w = Window(ac, out var a);
        w.Click(a.Input);
        ac.Open.Should().BeFalse();                                     // pressing the field doesn't open it
        w.Type("ba");
        ac.Open.Should().BeTrue();
        Listed(w).Should().Equal(["Banana"]);
        ac.Highlighted.IsAlive.Should().BeFalse();
        w.Get(Role.Option, "Banana").Has(AccessStates.Selected).Should().BeFalse();   // nothing is ever chosen
        w.Key(Key.Down).Key(Key.Enter);
        ac.Value.Should().Be("Banana");
        ac.Open.Should().BeFalse();
        w.Advance(Ms(300));
        ac.Value.Should().Be("Banana");                          // closing never changes the text
    });

    [Fact]
    public void An_autocompletes_text_is_whatever_was_typed_and_Escape_closed_clears_it() => TestWindow.Run(() =>
    {
        var ac = new Autocomplete<string>();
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
    public void In_both_mode_the_field_completes_with_the_option_the_keyboard_highlights() => TestWindow.Run(() =>
    {
        var ac = new Autocomplete<string> { Mode = AutocompleteMode.Both };
        using var w = Window(ac, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("ap").Key(Key.Down);
        ac.Shown.Should().Be("Apple");
        a.Input.Text.Should().Be("Apple");
        ac.Value.Should().Be("ap");                              // the value is still what was typed
        Listed(w).Should().Equal(["Apple", "Apricot"]);             // narrowed by what was typed, not the completion
        w.Key(Key.Down);
        a.Input.Text.Should().Be("Apricot");
        w.Hover(a.Options["Apple"]);
        a.Input.Text.Should().Be("Apricot");                     // the pointer doesn't complete
        w.Key(Key.Down).Key(Key.Down);                             // past the end: back to what was typed
        ac.Highlighted.IsAlive.Should().BeFalse();
        a.Input.Text.Should().Be("ap");
        w.Key(Key.Down).Type("s");                                 // typing edits the completion
        ac.Value.Should().Be("Apples");
    });

    [Fact]
    public void In_none_mode_the_list_shows_every_option_whatever_is_typed() => TestWindow.Run(() =>
    {
        var ac = new Autocomplete<string> { Mode = AutocompleteMode.None };
        using var w = Window(ac, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("zz");
        Listed(w).Should().Equal(Fruits);
        w.Key(Key.Down);
        a.Input.Text.Should().Be("zz");                          // and doesn't complete
    });

    [Fact]
    public void Always_highlighted_the_first_option_is_highlighted_whenever_none_is() => TestWindow.Run(() =>
    {
        var ac = new Autocomplete<string> { AlwaysHighlight = true };
        using var w = Window(ac, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("a");
        ac.Highlighted.Should().Be(a.Options["Apple"]);
        w.Hover(a.Options["Banana"]).Hover(new Point(700, 500));
        ac.Highlighted.Should().Be(a.Options["Apple"]);          // cleared by the pointer leaving: back on the first
        w.Key(Key.Down).Key(Key.Down).Key(Key.Down).Key(Key.Down);
        ac.Highlighted.IsAlive.Should().BeTrue();                       // no stop between the ends: it wraps
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {

        // ---------------------------------------------------------------- the filter

        [Fact]
        public void The_text_filter_ignores_case_accents_width_spaces_and_punctuation_and_allocates_nothing()
        {
            var f = TextFilter.Invariant;
            f.Contains("Café au lait", "cafe").Should().BeTrue();
            f.Contains("New York", "newyork").Should().BeTrue();
            f.Contains("ｆｏｏ bar", "FOO").Should().BeTrue();
            f.Contains("Ångström", "angstrom").Should().BeTrue();
            f.Contains("x²", "x2").Should().BeTrue();
            f.Contains("C++", "c++").Should().BeTrue();                    // symbols count
            f.Contains("C", "c++").Should().BeFalse();
            f.Contains("anything", "").Should().BeTrue();
            f.Contains("Straße", "strasse").Should().BeTrue();             // as a collator reads them at base strength
            f.Contains("Strasse", "straße").Should().BeTrue();
            f.Contains("Œuvre complète", "oeuvre").Should().BeTrue();
            f.Contains("Łódź", "lodz").Should().BeTrue();
            f.Contains("Ørsted", "orsted").Should().BeTrue();
            f.Contains("ﬁle", "file").Should().BeTrue();
            f.Contains("Chapter Ⅻ", "xii").Should().BeTrue();
            f.Contains("カタカナ", "かたかな").Should().BeTrue();
            f.Contains("ｶﾀｶﾅ", "カタカナ").Should().BeTrue();
            f.Contains("a < b", "ab").Should().BeFalse();                  // symbols count, as for Base UI's collator
            TextFilter.MaxFoldedLength(1).Should().Be(3);
            Span<char> into = stackalloc char[3];
            into[..f.Fold("ﬃ", into)].ToString().Should().Be("ffi");
            f.StartsWith("Ελλάδα", "ελλα").Should().BeTrue();
            f.EndsWith("Δρόμος", "ΜΟΣ").Should().BeTrue();
            f.StartsWith("Banana", "nana").Should().BeFalse();
            for (int c = 0; c < 0x80; c++)                             // ASCII as its table reads it
            {
                char ch = (char)c;
                string expected = char.IsAsciiLetterOrDigit(ch) ? char.ToLowerInvariant(ch).ToString() : "$+<=>^`|~".Contains(ch) ? ch.ToString() : "";
                into[..f.Fold(ch.ToString(), into)].ToString().Should().Be(expected);
            }
            Allocation.Measure(i => f.Contains("Café au lait", (i & 1) == 0 ? "cafe" : "LAIT"), 0, 1000).Should().Be(0);
        }

        // ---------------------------------------------------------------- allocation

        [Theory]
        [InlineData("type")]
        [InlineData("arrows")]
        [InlineData("hover")]
        [InlineData("choose")]
        public void Typing_moving_and_choosing_allocate_nothing_once_warm(string scenario) => TestWindow.Run(() =>
        {
            var names = Fruits.Concat(Enumerable.Range(1, 24).Select(i => $"Option {i}")).ToArray();
            var box = new Combobox<string?>();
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
            // Typing makes the text's one string per edit, as an input does: "a" each time, the shared empty one after.
            long budget = scenario == "type" ? 20 * 24 : 0;
            long bytes = Allocation.Steady(step, 40, 40, budget);
            (bytes <= budget).Should().BeTrue($"{scenario}: {bytes} bytes over 40 steps");
        });
    }
}
