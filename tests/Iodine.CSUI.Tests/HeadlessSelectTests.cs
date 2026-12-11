using System.Collections.Immutable;
using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Selects driven as a person would: pressing and dragging, the arrow keys and typing, the list lying over its trigger
/// and growing as it scrolls, several values, and what assistive technology hears.
/// </summary>
public class HeadlessSelectTests
{
    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    static string FocusedName(TestWindow w) => w.Tree.Focus?.Name ?? "";

    static readonly string[] Fruits = ["Apple", "Banana", "Cherry", "Date", "Elderberry"];

    sealed class App
    {
        public Node Label, Trigger, Value, Positioner, Popup, List, Up, Down, After;
        public readonly Dictionary<string, Node> Options = new(), Texts = new();
    }

    static TestWindow Window<T>(Select<T> select, out App app, IEnumerable<string>? names = null, float top = 200,
        Func<string, T>? value = null, Func<string, Func<bool>?>? disabled = null, float rowHeight = 24)
    {
        var a = app = new App();
        value ??= s => (T)(object)s;
        var list = (names ?? Fruits).ToArray();
        Node Option(string name)
        {
            var item = select.Item(value(name), disabled?.Invoke(name));
            var text = item.Text(Div().Child(Text(name)));
            a.Texts[name] = text;
            return a.Options[name] = item.Root(Div().W(140).H(rowHeight).Px(8).FlexRow().ItemsCenter().Child(text));
        }
        return new TestWindow(() => Div().SizeFull().Pt(top).Pl(100).FlexCol().Gap(20).ItemsStart().Children(
            a.Label = select.Label(Div().Child(Text("Fruit"))),
            select.Trigger(a.Trigger = Div().W(160).H(30).Px(10).FlexRow().ItemsCenter().Children(
                a.Value = select.ValueText(Div(), placeholder: "Pick a fruit"))),
            select.Portal(() => a.Positioner = select.Positioner(Div()).Child(
                a.Popup = select.Popup(Div().W(180).P(4).FlexCol().Children(
                    a.Up = select.ScrollUpArrow(Div().H(12)),
                    a.List = select.List(Div().MaxH(600).FlexCol().Children(list.Select(Option).ToArray())),
                    a.Down = select.ScrollDownArrow(Div().H(12)))))),
            a.After = Div().W(60).H(30).Focusable().Label("After")));
    }

    static float CenterY(Node n) => n.WindowPosition.Y + n.BoundsIn().Height / 2;

    // ---------------------------------------------------------------- the trigger

    [Fact]
    public void The_closed_trigger_is_a_combo_box_named_by_its_label_showing_the_placeholder() => TestWindow.Run(() =>
    {
        var select = new Select<string?>();
        using var w = Window(select, out var a);
        var box = w.Get(Role.ComboBox, "Fruit");
        Assert.Equal(AccessPopup.ListBox, box.Popup);
        Assert.True(box.Has(AccessStates.Collapsed));
        Assert.Equal("Pick a fruit", box.Value);
        Assert.False(a.Trigger.States.HasFlag(NodeStates.Filled));
        w.Click(a.Label);                                               // the label focuses the trigger, and opens nothing
        Assert.Equal(a.Trigger, w.Window.Focused);
        Assert.False(select.Open);
    });

    [Fact]
    public void Pressing_the_trigger_lays_the_list_over_it_the_chosen_option_on_the_value_text() => TestWindow.Run(() =>
    {
        var select = new Select<string?>("Cherry");
        using var w = Window(select, out var a);
        Assert.Equal("Cherry", w.Get(Role.ComboBox, "Fruit").Value);
        Assert.True(a.Trigger.States.HasFlag(NodeStates.Filled));
        w.Click(a.Trigger);
        Assert.True(select.Open);
        Assert.True(select.Aligned);
        Assert.Equal(ChangeReason.TriggerPress, select.Reason);
        Assert.True(w.Get(Role.ComboBox, "Fruit").Has(AccessStates.Expanded));
        var listBox = w.Get(Role.ListBox, "Fruit");
        Assert.Equal(5, listBox.QueryAll(Role.Option).Count);
        Assert.True(w.Get(Role.Option, "Cherry").Has(AccessStates.Selected));
        Assert.Equal("Cherry", FocusedName(w));                         // focus on the chosen option
        Assert.True(a.Options["Cherry"].States.HasFlag(NodeStates.Highlighted));
        Assert.InRange(CenterY(a.Texts["Cherry"]) - CenterY(a.Value), -0.5f, 0.5f);
        Assert.InRange(a.Texts["Cherry"].WindowPosition.X - a.Value.WindowPosition.X, -0.5f, 0.5f);
    });

    [Fact]
    public void Choosing_an_option_sets_the_value_closes_the_list_and_gives_focus_back() => TestWindow.Run(() =>
    {
        var heard = new List<(string? Value, ChangeReason Reason)>();
        var select = new Select<string?>() { OnChange = (string? v, ref ChangeDetails d) => heard.Add((v, d.Reason)) };
        using var w = Window(select, out var a);
        w.Click(a.Trigger);
        Assert.Equal("Apple", FocusedName(w));                          // over the trigger, nothing chosen: the first
        w.Click(a.Options["Banana"]);
        Assert.Equal("Banana", select.Value);
        Assert.Equal(("Banana", ChangeReason.ItemPress), heard.Single());
        Assert.False(select.Open);
        Assert.Equal(a.Trigger, w.Window.Focused);
        Assert.Equal("Banana", w.Get(Role.ComboBox, "Fruit").Value);
    });

    [Fact]
    public void A_change_refused_leaves_the_value_and_still_closes_the_list() => TestWindow.Run(() =>
    {
        var select = new Select<string?>("Apple") { OnChange = (string? _, ref ChangeDetails d) => d.Cancel() };
        using var w = Window(select, out var a);
        w.Click(a.Trigger).Advance(Ms(500)).Click(a.Options["Date"]);
        Assert.Equal("Apple", select.Value);
        Assert.False(select.Open);
    });

    // ---------------------------------------------------------------- pressing and dragging

    [Fact]
    public void Letting_go_of_the_opening_press_over_an_option_chooses_it_only_after_a_moment_or_a_drag() => TestWindow.Run(() =>
    {
        var select = new Select<string?>("Apple");
        using var w = Window(select, out var a);
        // The list opens over the trigger, Apple under the pointer: let go at once, nothing is chosen.
        w.Press(a.Trigger);
        Assert.True(select.Open);
        w.Hover(a.Options["Apple"]).Release();
        Assert.True(select.Open);
        Assert.Equal("Apple", select.Value);
        w.Key(Key.Escape);
        // Held a moment, then let go over Cherry: chosen.
        w.Press(a.Trigger).Advance(Ms(450)).Hover(a.Options["Cherry"]).Release();
        Assert.Equal("Cherry", select.Value);
        Assert.False(select.Open);
        // Dragged at once onto another option: chosen without waiting.
        w.Press(a.Trigger).Hover(a.Options["Elderberry"]).Release();
        Assert.Equal("Elderberry", select.Value);
    });

    [Fact]
    public void Letting_go_of_the_opening_press_outside_closes_the_list_and_on_the_trigger_keeps_it() => TestWindow.Run(() =>
    {
        var select = new Select<string?>() { AlignItemWithTrigger = false };
        using var w = Window(select, out var a);
        w.Press(a.Trigger).Release();
        Assert.True(select.Open);
        w.Key(Key.Escape);
        w.Press(a.Trigger).Hover(new Point(900, 700)).Release();
        Assert.False(select.Open);
        Assert.Equal(ChangeReason.CancelOpen, select.Reason);
    });

    // ---------------------------------------------------------------- keys

    [Fact]
    public void The_arrows_open_the_list_on_the_chosen_option_and_move_through_it_without_wrapping() => TestWindow.Run(() =>
    {
        var select = new Select<string?>();
        using var w = Window(select, out var a);
        a.Trigger.Focus();
        w.Key(Key.Down);
        Assert.True(select.Open);
        Assert.Equal(ChangeReason.ListNavigation, select.Reason);
        Assert.Equal("Apple", FocusedName(w));                          // nothing chosen: the first
        w.Key(Key.Up);
        Assert.Equal("Apple", FocusedName(w));                          // no wrapping
        w.Key(Key.End);
        Assert.Equal("Elderberry", FocusedName(w));
        w.Key(Key.Down);
        Assert.Equal("Elderberry", FocusedName(w));
        w.Key(Key.Up).Key(Key.Enter);
        Assert.Equal("Date", select.Value);
        Assert.False(select.Open);
        Assert.Equal(a.Trigger, w.Window.Focused);
        w.Key(Key.Up);                                                  // reopens on the chosen option
        Assert.Equal("Date", FocusedName(w));
        w.Key(Key.Escape);
        Assert.False(select.Open);
        Assert.Equal("Date", select.Value);
        var fresh = new Select<string?>();
        using var w2 = Window(fresh, out var b);
        b.Trigger.Focus();
        w2.Key(Key.Up);
        Assert.Equal("Elderberry", FocusedName(w2));                    // Up, nothing chosen: the last
    });

    [Fact]
    public void Enter_and_Space_on_the_trigger_open_it_and_Space_on_an_option_chooses_it() => TestWindow.Run(() =>
    {
        var select = new Select<string?>("Banana");
        using var w = Window(select, out var a);
        a.Trigger.Focus();
        w.Key(Key.Enter);
        Assert.True(select.Open);
        Assert.Equal("Banana", FocusedName(w));
        w.Key(Key.Down).Key(Key.Space);
        Assert.Equal("Cherry", select.Value);
        Assert.False(select.Open);
        w.Key(Key.Space);
        Assert.True(select.Open);
        Assert.Equal("Cherry", FocusedName(w));
    });

    [Fact]
    public void Typing_on_the_closed_trigger_chooses_the_option_it_matches_without_opening() => TestWindow.Run(() =>
    {
        var select = new Select<string?>();
        using var w = Window(select, out var a);
        w.Tab();                                                        // the trigger takes focus: the options are built
        Assert.Equal(a.Trigger, w.Window.Focused);
        w.Type("c");
        Assert.Equal("Cherry", select.Value);
        Assert.False(select.Open);
        w.Advance(Ms(800)).Type("b");
        Assert.Equal("Banana", select.Value);
        Assert.Equal("Banana", w.Get(Role.ComboBox, "Fruit").Value);
    });

    [Fact]
    public void Typing_in_the_open_list_moves_the_highlight_and_Space_goes_on_the_word() => TestWindow.Run(() =>
    {
        var select = new Select<string?>();
        using var w = Window(select, out var a, ["Apple", "Black berry", "Blueberry", "Cherry"]);
        a.Trigger.Focus();
        w.Key(Key.Down).Type("bl");
        Assert.Equal("Black berry", FocusedName(w));
        w.Type("u");
        Assert.Equal("Blueberry", FocusedName(w));
        Assert.True(select.Open);
        Assert.Null(select.Value);
    });

    [Fact]
    public void Shift_Tab_closes_the_list_back_on_the_trigger_and_Tab_closes_it_going_on() => TestWindow.Run(() =>
    {
        var select = new Select<string?>("Apple");
        using var w = Window(select, out var a);
        w.Click(a.Trigger);
        w.Key(Key.Tab, Modifiers.Shift);
        Assert.False(select.Open);
        Assert.Equal(a.Trigger, w.Window.Focused);
        w.Click(a.Trigger).Key(Key.Tab);
        Assert.False(select.Open);
        Assert.Equal("Apple", select.Value);
    });

    // ---------------------------------------------------------------- several values, read-only, disabled

    [Fact]
    public void A_select_of_several_values_turns_options_on_and_off_and_stays_open() => TestWindow.Run(() =>
    {
        var values = Signal(ImmutableArray<string>.Empty);
        var select = new Select<string>(values);
        using var w = Window(select, out var a);
        w.Click(a.Trigger).Advance(Ms(500));
        Assert.True(w.Get(Role.ListBox, "Fruit").Multiselectable);
        w.Click(a.Options["Cherry"]).Click(a.Options["Apple"]);
        Assert.Equal(["Cherry", "Apple"], values.Value);
        Assert.True(select.Open);
        Assert.Equal("Cherry, Apple", w.Get(Role.ComboBox, "Fruit").Value);
        w.Click(a.Options["Cherry"]);
        Assert.Equal(["Apple"], values.Value);
        w.Key(Key.Escape).Key(Key.Down);
        Assert.Equal("Apple", FocusedName(w));                          // opens on the first chosen
    });

    [Fact]
    public void A_read_only_select_opens_and_browses_but_chooses_nothing() => TestWindow.Run(() =>
    {
        var select = new Select<string?>("Apple") { ReadOnly = () => true };
        using var w = Window(select, out var a);
        Assert.True(w.Get(Role.ComboBox, "Fruit").Has(AccessStates.ReadOnly));
        a.Trigger.Focus();
        w.Type("c");
        Assert.Equal("Apple", select.Value);                            // no typing on the closed trigger
        w.Key(Key.Down).Key(Key.Down).Key(Key.Enter);
        Assert.Equal("Apple", select.Value);
        Assert.False(select.Open);                                      // the list still closes
    });

    [Fact]
    public void A_disabled_select_opens_by_nothing_and_a_disabled_option_is_passed_by_typing_and_chooses_nothing() => TestWindow.Run(() =>
    {
        var off = Signal(true);
        var select = new Select<string?>() { Disabled = () => off.Value };
        using var w = Window(select, out var a, disabled: n => n == "Banana" ? () => true : null);
        Assert.True(w.Get(Role.ComboBox, "Fruit").Has(AccessStates.Disabled));
        w.Click(a.Trigger);
        Assert.False(select.Open);
        off.Value = false;
        w.Click(a.Trigger).Advance(Ms(500));
        Assert.True(w.Get(Role.Option, "Banana").Has(AccessStates.Disabled));
        w.Click(a.Options["Banana"]);
        Assert.Null(select.Value);
        Assert.True(select.Open);
        w.Key(Key.Home).Type("b");                                      // Banana is disabled: no match
        Assert.Equal("Apple", FocusedName(w));
        w.Key(Key.Home).Key(Key.Down);                                  // the arrows stop on it
        Assert.Equal("Banana", FocusedName(w));
    });

    // ---------------------------------------------------------------- placing

    [Fact]
    public void Without_room_over_the_trigger_or_asked_not_to_the_list_opens_below_it() => TestWindow.Run(() =>
    {
        var low = new Select<string?>("Cherry");
        using (var w = Window(low, out var a, top: 715))                 // the trigger under 20 px from the window's bottom
        {
            w.Click(a.Trigger);
            Assert.True(low.Open);
            Assert.False(low.Aligned);
            Assert.True(a.Positioner.WindowPosition.Y + a.Positioner.BoundsIn().Height <= a.Trigger.WindowPosition.Y + 0.5f);
        }
        var below = new Select<string?>("Cherry") { AlignItemWithTrigger = false };
        using (var w = Window(below, out var a))
        {
            w.Click(a.Trigger);
            Assert.False(below.Aligned);
            Assert.Equal(a.Trigger.WindowPosition.Y + 30, a.Positioner.WindowPosition.Y);
        }
    });

    [Fact]
    public void The_list_over_the_trigger_grows_as_it_scrolls_before_it_scrolls() => TestWindow.Run(() =>
    {
        var names = Enumerable.Range(1, 60).Select(i => $"Option {i}").ToArray();
        var select = new Select<string?>("Option 1");
        using var w = Window(select, out var a, names, top: 300);
        w.Click(a.Trigger);
        Assert.True(select.Aligned);
        float top0 = a.Positioner.WindowPosition.Y;
        Assert.Equal(0, a.List.ScrollOffset.Y);
        Assert.InRange(CenterY(a.Texts["Option 1"]) - CenterY(a.Value), -0.5f, 0.5f);
        float bottom = a.Positioner.WindowPosition.Y + a.Positioner.BoundsIn().Height;
        Assert.InRange(bottom, 800 - 10 - 0.5f, 800 - 10 + 0.5f);       // down to the window's margin
        w.Wheel(a.List, 50);
        Assert.Equal(top0 - 50, a.Positioner.WindowPosition.Y, 0.5f);    // it grew upward, the options moving with it
        Assert.Equal(0, a.List.ScrollOffset.Y);
        w.Wheel(a.List, 1000);
        Assert.Equal(10, a.Positioner.WindowPosition.Y, 0.5f);            // as tall as the window lets it
        Assert.True(a.List.ScrollOffset.Y > 0);                          // and what was left scrolled
        w.Wheel(a.List, 100);
        Assert.Equal(10, a.Positioner.WindowPosition.Y, 0.5f);
    });

    [Fact]
    public void The_keys_reaching_an_option_out_of_view_grow_the_list_to_show_it() => TestWindow.Run(() =>
    {
        var names = Enumerable.Range(1, 60).Select(i => $"Option {i}").ToArray();
        var select = new Select<string?>("Option 30");
        using var w = Window(select, out var a, names, top: 380);
        w.Click(a.Trigger);
        Assert.True(select.Aligned);
        Assert.Equal(10, a.Positioner.WindowPosition.Y, 0.5f);           // the options above reach past the window
        w.Key(Key.End);
        Assert.Equal("Option 60", FocusedName(w));
        var last = a.Options["Option 60"];
        Assert.True(last.WindowPosition.Y + 24 <= 800 - 10 + 0.5f);
    });

    [Fact]
    public void A_scroll_arrow_shows_while_the_list_can_scroll_and_resting_on_it_scrolls() => TestWindow.Run(() =>
    {
        var names = Enumerable.Range(1, 60).Select(i => $"Option {i}").ToArray();
        var select = new Select<string?>() { AlignItemWithTrigger = false };
        using var w = Window(select, out var a, names, top: 100);
        w.Click(a.Trigger);
        Assert.True(a.Up.Style.Hidden);
        Assert.False(a.Down.Style.Hidden);
        w.Hover(a.Down).Advance(Ms(200));
        Assert.True(a.List.ScrollOffset.Y >= 24 * 4);
        Assert.False(a.Up.Style.Hidden);
        Assert.False(select.Highlighted.IsAlive);
    });

    [Fact]
    public void The_pointer_highlights_the_option_it_is_over_unless_told_not_to() => TestWindow.Run(() =>
    {
        var select = new Select<string?>() { AlignItemWithTrigger = false };
        using var w = Window(select, out var a);
        w.Click(a.Trigger);
        Assert.Equal("Fruit", FocusedName(w));                          // below the trigger, nothing chosen: the list
        w.Hover(a.Options["Date"]);
        Assert.Equal(a.Options["Date"], select.Highlighted);
        Assert.Equal("Date", FocusedName(w));
        w.Hover(a.Popup.WindowPosition + new Point(2, 2));               // off the options, onto the list
        Assert.False(select.Highlighted.IsAlive);
        var still = new Select<string?>() { AlignItemWithTrigger = false, HighlightOnHover = false };
        using var w2 = Window(still, out var b);
        w2.Click(b.Trigger).Hover(b.Options["Date"]);
        Assert.False(still.Highlighted.IsAlive);
    });

    [Fact]
    public void Values_of_any_type_show_by_the_text_given_for_them() => TestWindow.Run(() =>
    {
        var size = new Select<int>(12) { ItemLabel = v => $"{v} pt" };
        using var w = Window(size, out var a, ["10", "12", "14"], value: int.Parse);
        Assert.Equal("12 pt", w.Get(Role.ComboBox, "Fruit").Value);      // before the options are built
        w.Click(a.Trigger).Click(a.Options["14"]);
        Assert.Equal(14, size.Value);
        Assert.Equal("14 pt", w.Get(Role.ComboBox, "Fruit").Value);
    });

    [Fact]
    public void A_touch_opens_the_list_below_the_trigger_with_no_scroll_arrows() => TestWindow.Run(() =>
    {
        var names = Enumerable.Range(1, 60).Select(i => $"Option {i}").ToArray();
        var select = new Select<string?>("Option 30");
        using var w = Window(select, out var a, names, top: 100);
        var p = new Point(a.Trigger.WindowPosition.X + 20, a.Trigger.WindowPosition.Y + 10);
        w.Window.Dispatch(new MouseDownEvent(p, MouseButton.Left, Pointer: PointerKind.Touch));
        w.Window.Dispatch(new MouseUpEvent(p, MouseButton.Left, Pointer: PointerKind.Touch));
        w.Draw();
        Assert.True(select.Open);
        Assert.False(select.Aligned);
        Assert.Equal(a.Trigger.WindowPosition.Y + 30, a.Positioner.WindowPosition.Y);
        Assert.True(a.Up.Style.Hidden);
        Assert.True(a.Down.Style.Hidden);
        Assert.Equal("Option 30", FocusedName(w));
    });

    [Fact]
    public void Choosing_several_values_leaves_the_list_where_it_opened() => TestWindow.Run(() =>
    {
        var values = Signal(ImmutableArray.Create("Cherry"));
        var select = new Select<string>(values);
        using var w = Window(select, out var a);
        w.Click(a.Trigger).Advance(Ms(500));
        Assert.True(select.Aligned);
        var at = a.Positioner.WindowPosition;
        Assert.InRange(CenterY(a.Texts["Cherry"]) - CenterY(a.Value), -0.5f, 0.5f);
        w.Click(a.Options["Apple"]);                                    // now first chosen in tree order
        Assert.Equal(at, a.Positioner.WindowPosition);
    });

    [Fact]
    public void Groups_are_named_by_their_labels_which_are_not_read_again() => TestWindow.Run(() =>
    {
        var select = new Select<string?>("Kale");
        Node trigger = default;
        Node Option(string v) => select.Item(v).Root(Div().H(24).Child(Text(v)));
        Node Group(string name, params string[] values)
        {
            var label = select.GroupLabel(Div().Child(Text(name)));
            return select.Group(Div().FlexCol().Children([label, .. values.Select(Option)]), label);
        }
        using var w = new TestWindow(() => Div().SizeFull().P(200).Children(
            select.Label(Div().Child(Text("Produce"))),
            select.Trigger(trigger = Div().W(160).H(30).Child(select.ValueText(Div()))),
            select.Portal(() => select.Positioner(Div()).Child(select.Popup(Div().W(180).FlexCol().Children(
                Group("Fruit", "Apple", "Pear"), select.Separator(Div().H(1)), Group("Vegetables", "Kale", "Leek")))))));
        w.Click(trigger);
        var list = w.Get(Role.ListBox, "Produce");
        var groups = list.QueryAll(Role.Group);
        Assert.Equal(["Fruit", "Vegetables"], groups.Select(g => g.Name));
        Assert.Equal(["Kale", "Leek"], groups[1].QueryAll(Role.Option).Select(o => o.Name));
        Assert.Null(list.Query(Role.Label, "Fruit"));
        Assert.Equal("Kale", FocusedName(w));
        w.Key(Key.Home);
        Assert.Equal("Apple", FocusedName(w));
    });

    [Fact]
    public void An_options_text_changed_while_closed_is_what_typing_matches_next() => TestWindow.Run(() =>
    {
        var name = Signal("Banana");
        var select = new Select<string?>();
        Node trigger = default;
        Node Option(string v, Node text) => select.Item(v).Root(Div().H(24).Child(text));
        using var w = new TestWindow(() => Div().SizeFull().P(200).Children(
            select.Trigger(trigger = Div().W(160).H(30).Label("Fruit").Child(select.ValueText(Div()))),
            select.Portal(() => select.Positioner(Div()).Child(select.Popup(Div().W(180).FlexCol().Children(
                Option("a", Text("Apple")), Option("b", Text(name)), Option("c", Text("Cherry"))))))));
        trigger.Focus();
        w.Key(Key.Down).Type("b");
        Assert.Equal("Banana", FocusedName(w));
        w.Key(Key.Escape);
        name.Value = "Lime";
        w.Advance(Ms(800)).Key(Key.Down).Type("l");
        Assert.Equal("Lime", FocusedName(w));
    });

    // ---------------------------------------------------------------- allocation

    [Theory]
    [InlineData("open")]
    [InlineData("arrows")]
    [InlineData("hover")]
    [InlineData("choose")]
    [InlineData("type")]
    [InlineData("wheel")]
    public void Opening_moving_choosing_and_scrolling_allocate_nothing_once_warm(string scenario) => TestWindow.Run(() =>
    {
        var names = Enumerable.Range(1, 60).Select(i => $"Option {i}").ToArray();
        var select = new Select<string?>("Option 30");
        using var w = Window(select, out var a, scenario == "wheel" ? names : Fruits.Concat(names.Take(10)), top: 380);
        a.Trigger.Focus();
        w.Draw();
        if (scenario is "arrows" or "hover" or "wheel") w.Click(a.Trigger).Advance(Ms(500));
        if (scenario == "type") w.Key(Key.Escape);
        Action<int> step = scenario switch
        {
            "open" => i => { w.Click(a.Trigger).Advance(Ms(17)); w.Key(Key.Escape).Advance(Ms(17)); },
            "arrows" => i => w.Key((i & 4) == 0 ? Key.Down : Key.Up),
            "hover" => i => w.Hover((i & 1) == 0 ? a.Options["Apple"] : a.Options["Cherry"]),
            "choose" => i => { w.Click(a.Trigger).Advance(Ms(500)); w.Click(a.Options[(i & 1) == 0 ? "Banana" : "Date"]).Advance(Ms(17)); },
            "type" => i => w.Type((i & 1) == 0 ? "b" : "d").Advance(Ms(800)),
            _ => i => w.Wheel(a.List, (i & 2) == 0 ? 30 : -30),
        };
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int n = 0;
        while (n < 40 || System.Diagnostics.Stopwatch.GetElapsedTime(start) < TimeSpan.FromMilliseconds(400)) step(n++);
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = n; i < n + 40; i++) step(i);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - a0;
        Assert.True(bytes == 0, $"{scenario}: {bytes} bytes over 40 steps");
    });
}
