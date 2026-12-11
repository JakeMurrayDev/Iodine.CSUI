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
        public Node Label, Group, Input, Trigger, Clear, Positioner, Popup, List, Empty, After, Chips;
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
        Assert.Equal(AccessPopup.ListBox, combo.Popup);
        Assert.True(combo.Has(AccessStates.Collapsed));
        Assert.Equal("Cherry", combo.Value);
        Assert.Equal("Cherry", box.InputValue);
        Assert.False(box.Open);
        Assert.Null(w.Tree.Query(Role.ListBox));
        w.Click(a.Label);                                          // the label focuses the field
        Assert.Equal(a.Input, w.Window.Focused);
    });

    [Fact]
    public void Typing_opens_the_list_narrowed_to_the_matches_focus_staying_in_the_field() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("ap");
        Assert.True(box.Open);
        Assert.Equal(ChangeReason.InputChange, box.Reason);
        Assert.Equal(["Apple", "Apricot"], Listed(w));
        Assert.Equal(2, box.Matches);
        Assert.Equal(a.Input, w.Window.Focused);
        Assert.True(a.Options["Banana"].Style.Hidden);
        Assert.True(a.Empty.Style.Hidden);
        Assert.True(Box(w).Has(AccessStates.Expanded));
        w.Type("r");
        Assert.Equal(["Apricot"], Listed(w));
        w.Key(Key.Backspace).Key(Key.Backspace).Key(Key.Backspace);
        Assert.Equal(Fruits, Listed(w));                           // an empty query shows them all
    });

    [Fact]
    public void Matching_ignores_case_accents_spaces_and_punctuation() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("CAFEAU");
        Assert.Equal(["Café au lait"], Listed(w));
        w.Key("secondary-a").Key(Key.Backspace).Type("x");
        Assert.Empty(Listed(w));
        Assert.False(a.Empty.Style.Hidden);                        // nothing matches: the empty part shows
        Assert.Equal("No fruit", w.Get(Role.Status).Children[0].Name);   // a live region reads what it holds
    });

    [Fact]
    public void Down_opens_the_list_on_the_first_option_and_the_arrows_move_a_highlight_the_field_announces() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Key(Key.Down);
        Assert.True(box.Open);
        Assert.Equal(ChangeReason.ListNavigation, box.Reason);
        Assert.Equal(a.Options["Apple"], box.Highlighted);
        Assert.Equal(a.Input, w.Window.Focused);                   // focus stays in the field
        Assert.Equal("Apple", Box(w).ActiveDescendant?.Name);
        Assert.True(a.Options["Apple"].States.HasFlag(NodeStates.Highlighted));
        w.Key(Key.Down);
        Assert.Equal("Apricot", Box(w).ActiveDescendant?.Name);
        Assert.False(a.Options["Apple"].States.HasFlag(NodeStates.Highlighted));
        w.Key(Key.Up).Key(Key.Up);                                // past the first: back to the field, nothing highlighted
        Assert.False(box.Highlighted.IsAlive);
        Assert.Null(Box(w).ActiveDescendant);
        w.Key(Key.Up);                                            // then round to the last
        Assert.Equal(a.Options["Date"], box.Highlighted);
    });

    [Fact]
    public void Up_on_the_closed_field_opens_the_list_on_the_last_option() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Key(Key.Up);
        Assert.Equal(a.Options["Date"], box.Highlighted);
    });

    [Fact]
    public void Enter_chooses_the_highlighted_option_fills_the_field_and_closes() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("b").Key(Key.Down).Key(Key.Enter);
        Assert.Equal("Banana", box.Value);
        Assert.Equal("Banana", box.InputValue);
        Assert.False(box.Open);
        Assert.Equal(ChangeReason.ItemPress, box.Reason);
        Assert.Equal(a.Input, w.Window.Focused);
        w.Advance(Ms(300));
        Assert.Equal("Banana", Box(w).Value);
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
        Assert.True(box.Open);
        w.Key(Key.Enter);
        Assert.False(box.Open);
        Assert.Null(box.Value);
        Assert.True(heard);
    });

    [Fact]
    public void Clicking_an_option_chooses_it_and_leaves_focus_in_the_field() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
        using var w = Window(box, out var a);
        w.Click(a.Input);
        Assert.True(box.Open);
        Assert.Equal(ChangeReason.InputPress, box.Reason);
        w.Click(a.Options["Cherry"]);
        Assert.Equal("Cherry", box.Value);
        Assert.Equal("Cherry", box.InputValue);
        Assert.False(box.Open);
        Assert.Equal(a.Input, w.Window.Focused);
    });

    [Fact]
    public void Escape_closes_without_choosing_and_the_field_shows_the_chosen_value_again() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>("Date");
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Key("secondary-a").Type("ch");
        Assert.Equal(["Cherry"], Listed(w));
        w.Key(Key.Escape);
        Assert.False(box.Open);
        Assert.Equal(ChangeReason.EscapeKey, box.Reason);
        w.Advance(Ms(300));
        Assert.Equal("Date", box.Value);
        Assert.Equal("Date", box.InputValue);                      // the query is dropped once the list has closed
    });

    [Fact]
    public void Escape_on_the_closed_field_clears_the_text_and_the_value() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>("Date");
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Key(Key.Escape);
        Assert.Null(box.Value);
        Assert.Equal("", box.InputValue);
    });

    [Fact]
    public void Emptying_the_field_chooses_nothing() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>("Date");
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Key("secondary-a").Key(Key.Backspace);
        Assert.Null(box.Value);
    });

    [Fact]
    public void Reopened_after_a_choice_the_list_shows_every_option_and_Down_starts_at_the_chosen_one() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>("Cherry");
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Key(Key.Down);
        Assert.Equal(Fruits, Listed(w));                           // the text only mirrors the choice: no narrowing
        Assert.Equal(a.Options["Cherry"], box.Highlighted);
        Assert.True(w.Get(Role.Option, "Cherry").Has(AccessStates.Selected));
    });

    [Fact]
    public void The_pointer_highlights_the_option_it_moves_onto_and_leaving_the_list_clears_it() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
        using var w = Window(box, out var a);
        w.Click(a.Input);
        w.Hover(a.Options["Banana"]);
        Assert.Equal(a.Options["Banana"], box.Highlighted);
        w.Hover(new Point(700, 500));
        Assert.False(box.Highlighted.IsAlive);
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
        Assert.True(fruits.Style.Hidden);
        Assert.False(veg.Style.Hidden);
        w.Key(Key.Down);
        Assert.Equal("Leek", w.Get(Role.ComboBox).ActiveDescendant?.Name);
    });

    [Fact]
    public void Tab_out_of_the_field_closes_the_list() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
        using var w = Window(box, out var a);
        w.Click(a.Input);
        Assert.True(box.Open);
        w.Tab();
        Assert.False(box.Open);
        Assert.Equal(ChangeReason.FocusOut, box.Reason);
        Assert.Equal(a.After, w.Window.Focused);                  // the trigger and clear button are no Tab stops
    });

    [Fact]
    public void A_press_outside_closes_and_the_trigger_toggles_leaving_focus_in_the_field() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
        using var w = Window(box, out var a);
        w.Click(a.Trigger);
        Assert.True(box.Open);
        Assert.Equal(ChangeReason.TriggerPress, box.Reason);
        Assert.Equal(a.Input, w.Window.Focused);
        w.Click(a.Trigger);
        Assert.False(box.Open);
        w.Click(a.Input);
        Assert.True(box.Open);
        w.Click(new Point(700, 500));
        Assert.False(box.Open);
        Assert.Equal(ChangeReason.OutsidePress, box.Reason);
    });

    [Fact]
    public void A_press_on_the_groups_padding_focuses_the_field_and_opens_the_list() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
        using var w = Window(box, out var a);
        var g = a.Group.WindowPosition;
        w.Click(new Point(g.X + 2, g.Y + 2));
        Assert.Equal(a.Input, w.Window.Focused);
        Assert.True(box.Open);
    });

    [Fact]
    public void The_clear_button_shows_while_there_is_something_to_clear_and_clears_it() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>("Banana");
        using var w = Window(box, out var a);
        Assert.False(a.Clear.Style.Hidden);
        w.Click(a.Clear);
        Assert.Null(box.Value);
        Assert.Equal("", box.InputValue);
        Assert.True(a.Clear.Style.Hidden);
        Assert.Equal(a.Input, w.Window.Focused);
    });

    [Fact]
    public void Auto_highlight_highlights_the_first_match_as_the_user_types() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?> { AutoHighlight = true };
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("c");
        Assert.Equal(a.Options["Apricot"], box.Highlighted);      // "c" is in apriCot: the first match in order
        w.Type("h");
        Assert.Equal(a.Options["Cherry"], box.Highlighted);
        w.Key(Key.Enter);
        Assert.Equal("Cherry", box.Value);
    });

    [Fact]
    public void A_refused_choice_keeps_the_list_open_with_the_query() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?> { OnChange = (string? v, ref ChangeDetails d) => d.Cancel() };
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("ba").Key(Key.Down).Key(Key.Enter);
        Assert.Null(box.Value);
        Assert.True(box.Open);
        Assert.Equal("ba", box.InputValue);
    });

    [Fact]
    public void Read_only_it_opens_and_browses_but_takes_no_typing_or_choice() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>("Apple") { ReadOnly = () => true };
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("x");
        Assert.Equal("Apple", box.InputValue);
        w.Key(Key.Down).Key(Key.Down);
        Assert.Equal(a.Options["Apricot"], box.Highlighted);
        w.Key(Key.Enter);
        Assert.Equal("Apple", box.Value);
        Assert.True(Box(w).Has(AccessStates.ReadOnly));
    });

    [Fact]
    public void Disabled_nothing_opens_it() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?> { Disabled = () => true };
        using var w = Window(box, out var a);
        w.Click(a.Trigger).Click(a.Input);
        Assert.False(box.Open);
        Assert.True(Box(w).Has(AccessStates.Disabled));
    });

    [Fact]
    public void A_disabled_option_can_be_highlighted_and_chooses_nothing() => TestWindow.Run(() =>
    {
        var box = new Combobox<string?>();
        using var w = Window(box, out var a, disabled: n => n == "Apple" ? () => true : null);
        a.Input.Focus();
        w.Draw();
        w.Key(Key.Down);
        Assert.Equal(a.Options["Apple"], box.Highlighted);
        w.Key(Key.Enter);
        Assert.Null(box.Value);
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
        Assert.True(a.List.ScrollOffset.Y > 0);
        w.Type("i");
        w.Draw();
        Assert.Equal(0, a.List.ScrollOffset.Y);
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
        Assert.Equal(["Banana", "Date"], box.Values.ToArray());
        Assert.True(box.Open);                                     // several values: the list stays
        Assert.True(w.Get(Role.ListBox, "Fruit").Has(AccessStates.None) && w.Get(Role.ListBox, "Fruit").Multiselectable);
        Assert.True(w.Get(Role.Option, "Date").Has(AccessStates.Selected));
        w.Click(a.Options["Banana"]);
        Assert.Equal(["Date"], box.Values.ToArray());
        w.Click(a.Options["Apple"]);
        Assert.Equal(2, w.Get(Role.Toolbar).QueryAll(Role.Button).Count);
        w.Click(w.Get(Role.Button, "Remove Date"));                // a chip's remove button
        Assert.Equal(["Apple"], box.Values.ToArray());
        Assert.Equal(a.Input, w.Window.Focused);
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
        Assert.Equal(["Apple", "Cherry"], box.Values.ToArray());
        w.Key(Key.Left);
        Assert.Equal(made["Cherry"], w.Window.Focused);
        w.Key(Key.Left);
        Assert.Equal(made["Apple"], w.Window.Focused);
        w.Key(Key.Delete);                                         // the chip's value goes; focus to the field, there being none before
        Assert.Equal(["Cherry"], box.Values.ToArray());
        Assert.Equal(a.Input, w.Window.Focused);
    });

    [Fact]
    public void With_several_values_the_query_clears_once_the_list_closes() => TestWindow.Run(() =>
    {
        var box = new Combobox<string>(Signal(ImmutableArray<string>.Empty));
        using var w = Window(box, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("ap").Key(Key.Down).Key(Key.Enter);                 // filtering, the field outside: choosing closes it
        Assert.Equal(["Apple"], box.Values.ToArray());
        Assert.False(box.Open);
        w.Advance(Ms(300));
        Assert.Equal("", box.InputValue);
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
        Assert.Equal("", w.Get(Role.ComboBox, "Fruit").Value ?? "");   // the placeholder shows, and is no value
        Assert.Equal("Pick", trigger.TextContent());
        w.Click(trigger);
        Assert.True(box.Open);
        w.Advance(Ms(50));
        Assert.Equal(input, w.Window.Focused);                     // focus moves to the field in the popup
        w.Type("ch").Key(Key.Down).Key(Key.Enter);
        Assert.Equal("Cherry", box.Value);
        Assert.False(box.Open);
        w.Advance(Ms(300));
        Assert.Equal(trigger, w.Window.Focused);                   // and back to the trigger
        Assert.Equal("Cherry", w.Get(Role.ComboBox, "Fruit").Value);
        w.Click(trigger);
        w.Advance(Ms(50));
        Assert.Equal("", box.InputValue);                          // the popup's field opens empty
        Assert.Equal(Fruits, w.Get(Role.ListBox).QueryAll(Role.Option).Select(o => o.Name).ToArray());
    });

    // ---------------------------------------------------------------- autocomplete

    [Fact]
    public void An_autocomplete_opens_as_the_user_types_not_on_a_press_and_Enter_fills_the_text() => TestWindow.Run(() =>
    {
        var ac = new Autocomplete<string>();
        using var w = Window(ac, out var a);
        w.Click(a.Input);
        Assert.False(ac.Open);                                     // pressing the field doesn't open it
        w.Type("ba");
        Assert.True(ac.Open);
        Assert.Equal(["Banana"], Listed(w));
        Assert.False(ac.Highlighted.IsAlive);
        Assert.False(w.Get(Role.Option, "Banana").Has(AccessStates.Selected));   // nothing is ever chosen
        w.Key(Key.Down).Key(Key.Enter);
        Assert.Equal("Banana", ac.Value);
        Assert.False(ac.Open);
        w.Advance(Ms(300));
        Assert.Equal("Banana", ac.Value);                          // closing never changes the text
    });

    [Fact]
    public void An_autocompletes_text_is_whatever_was_typed_and_Escape_closed_clears_it() => TestWindow.Run(() =>
    {
        var ac = new Autocomplete<string>();
        using var w = Window(ac, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("kiwi");
        Assert.Equal("kiwi", ac.Value);
        Assert.Empty(Listed(w));
        w.Key(Key.Escape);
        Assert.False(ac.Open);
        Assert.Equal("kiwi", ac.Value);
        w.Advance(Ms(300));
        Assert.Equal("kiwi", ac.Value);
        w.Key(Key.Escape);
        Assert.Equal("", ac.Value);
    });

    [Fact]
    public void In_both_mode_the_field_completes_with_the_option_the_keyboard_highlights() => TestWindow.Run(() =>
    {
        var ac = new Autocomplete<string> { Mode = AutocompleteMode.Both };
        using var w = Window(ac, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("ap").Key(Key.Down);
        Assert.Equal("Apple", ac.Shown);
        Assert.Equal("Apple", a.Input.Text);
        Assert.Equal("ap", ac.Value);                              // the value is still what was typed
        Assert.Equal(["Apple", "Apricot"], Listed(w));             // narrowed by what was typed, not the completion
        w.Key(Key.Down);
        Assert.Equal("Apricot", a.Input.Text);
        w.Hover(a.Options["Apple"]);
        Assert.Equal("Apricot", a.Input.Text);                     // the pointer doesn't complete
        w.Key(Key.Down).Key(Key.Down);                             // past the end: back to what was typed
        Assert.False(ac.Highlighted.IsAlive);
        Assert.Equal("ap", a.Input.Text);
        w.Key(Key.Down).Type("s");                                 // typing edits the completion
        Assert.Equal("Apples", ac.Value);
    });

    [Fact]
    public void In_none_mode_the_list_shows_every_option_whatever_is_typed() => TestWindow.Run(() =>
    {
        var ac = new Autocomplete<string> { Mode = AutocompleteMode.None };
        using var w = Window(ac, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("zz");
        Assert.Equal(Fruits, Listed(w));
        w.Key(Key.Down);
        Assert.Equal("zz", a.Input.Text);                          // and doesn't complete
    });

    [Fact]
    public void Always_highlighted_the_first_option_is_highlighted_whenever_none_is() => TestWindow.Run(() =>
    {
        var ac = new Autocomplete<string> { AlwaysHighlight = true };
        using var w = Window(ac, out var a);
        a.Input.Focus();
        w.Draw();
        w.Type("a");
        Assert.Equal(a.Options["Apple"], ac.Highlighted);
        w.Hover(a.Options["Banana"]).Hover(new Point(700, 500));
        Assert.Equal(a.Options["Apple"], ac.Highlighted);          // cleared by the pointer leaving: back on the first
        w.Key(Key.Down).Key(Key.Down).Key(Key.Down).Key(Key.Down);
        Assert.True(ac.Highlighted.IsAlive);                       // no stop between the ends: it wraps
    });

    // ---------------------------------------------------------------- the filter

    [Fact]
    public void The_text_filter_ignores_case_accents_width_spaces_and_punctuation_and_allocates_nothing()
    {
        var f = TextFilter.Invariant;
        Assert.True(f.Contains("Café au lait", "cafe"));
        Assert.True(f.Contains("New York", "newyork"));
        Assert.True(f.Contains("ｆｏｏ bar", "FOO"));
        Assert.True(f.Contains("Ångström", "angstrom"));
        Assert.True(f.Contains("x²", "x2"));
        Assert.True(f.Contains("C++", "c++"));                    // symbols count
        Assert.False(f.Contains("C", "c++"));
        Assert.True(f.Contains("anything", ""));
        Assert.True(f.Contains("Straße", "strasse"));             // as a collator reads them at base strength
        Assert.True(f.Contains("Strasse", "straße"));
        Assert.True(f.Contains("Œuvre complète", "oeuvre"));
        Assert.True(f.Contains("Łódź", "lodz"));
        Assert.True(f.Contains("Ørsted", "orsted"));
        Assert.True(f.Contains("ﬁle", "file"));
        Assert.True(f.Contains("Chapter Ⅻ", "xii"));
        Assert.True(f.Contains("カタカナ", "かたかな"));
        Assert.True(f.Contains("ｶﾀｶﾅ", "カタカナ"));
        Assert.False(f.Contains("a < b", "ab"));                  // symbols count, as for Base UI's collator
        Assert.Equal(3, TextFilter.MaxFoldedLength(1));
        Span<char> into = stackalloc char[3];
        Assert.Equal("ffi", into[..f.Fold("ﬃ", into)].ToString());
        Assert.True(f.StartsWith("Ελλάδα", "ελλα"));
        Assert.True(f.EndsWith("Δρόμος", "ΜΟΣ"));
        Assert.False(f.StartsWith("Banana", "nana"));
        for (int c = 0; c < 0x80; c++)                             // ASCII as its table reads it
        {
            char ch = (char)c;
            string expected = char.IsAsciiLetterOrDigit(ch) ? char.ToLowerInvariant(ch).ToString() : "$+<=>^`|~".Contains(ch) ? ch.ToString() : "";
            Assert.Equal(expected, into[..f.Fold(ch.ToString(), into)].ToString());
        }
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) f.Contains("Café au lait", (i & 1) == 0 ? "cafe" : "LAIT");
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - a0);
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
        if (scenario is "arrows" or "hover") w.Key(Key.Down).Advance(Ms(300));
        Action<int> step = scenario switch
        {
            "type" => i => { if ((i & 1) == 0) w.Type("a"); else w.Key(Key.Backspace); },
            "arrows" => i => w.Key((i & 8) == 0 ? Key.Down : Key.Up),
            "hover" => i => w.Hover((i & 1) == 0 ? a.Options["Apple"] : a.Options["Cherry"]),
            _ => i => { w.Key(Key.Down).Advance(Ms(17)); w.Key(Key.Enter).Advance(Ms(300)); },
        };
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int n = 0;
        while (n < 40 || System.Diagnostics.Stopwatch.GetElapsedTime(start) < TimeSpan.FromMilliseconds(400)) step(n++);
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = n; i < n + 40; i++) step(i);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - a0;
        // Typing makes the text's one string per edit, as an input does: "a" each time, the shared empty one after.
        long budget = scenario == "type" ? 20 * 24 : 0;
        Assert.True(bytes <= budget, $"{scenario}: {bytes} bytes over 40 steps");
    });
}
