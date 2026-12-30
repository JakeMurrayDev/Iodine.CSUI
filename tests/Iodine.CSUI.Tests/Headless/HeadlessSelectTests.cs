using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Selects driven as a person would: pressing and dragging, the arrow keys and typing, the list lying over its trigger
/// and growing as it scrolls, several values, options in a virtual list, and what assistive technology hears.
/// </summary>
public class HeadlessSelectTests
{
    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    static string FocusedName(TestWindow w) => w.Tree.Focus?.Name ?? "";

    static readonly string[] Fruits = ["Apple", "Banana", "Cherry", "Date", "Elderberry"];

    sealed class App
    {
        public Node Label, Trigger, Value, Popup, List, Up, Down, After, Pane;
        public readonly Dictionary<string, Node> Options = new(), Texts = new();
    }

    static ListCollection<string, string> Options(IEnumerable<string>? names = null, Func<string, bool>? disabled = null)
    {
        var list = (names ?? Fruits).ToArray();
        return new ListCollection<string, string>(() => list, static s => s, static s => s, disabled);
    }

    static SelectionModel<string> Chosen(params string[] keys) => Model(SelectionMode.Single, keys);

    static SelectionModel<string> Model(SelectionMode mode, string[] keys, ChangeHandler<ReadOnlySpan<string>>? onChange = null)
    {
        var model = new SelectionModel<string>(mode) { OnChange = onChange };
        var d = new ChangeDetails(ChangeReason.None);
        model.Set(keys, ref d);
        return model;
    }

    static Select<string> Make(string? chosen = null, IEnumerable<string>? names = null, Func<string, bool>? disabled = null) =>
        new(Options(names, disabled), chosen is null ? null : Chosen(chosen));

    static string? Value<TKey>(Select<TKey> select)
        where TKey : notnull => select.Selection.TryGetFirst(out var key) ? key.ToString() : null;

    static TestWindow Window<TKey>(Select<TKey> select, out App app, IEnumerable<string>? names = null, float top = 200,
        Func<string, TKey>? key = null, float rowHeight = 24, Bounds? within = null)
        where TKey : notnull
    {
        var a = app = new App();
        key ??= s => (TKey)(object)s;
        var list = (names ?? Fruits).ToArray();
        Node Option(string name)
        {
            var text = select.ItemText(Div().Child(Text(name)));
            a.Texts[name] = text;
            return a.Options[name] = select.Item(Div().W(140).H(rowHeight).Px(8).FlexRow().ItemsCenter().Child(text), key(name));
        }
        return new TestWindow(() => Div().SizeFull().Pt(top).Pl(100).FlexCol().Gap(20).ItemsStart().Children(
            a.Pane = within is { } b ? Div().Absolute().Left(b.X).Top(b.Y).W(b.Width).H(b.Height) : Div().Absolute(),
            a.Label = select.Label(Div().Child(Text("Fruit"))),
            select.Trigger(a.Trigger = Div().W(160).H(30).Px(10).FlexRow().ItemsCenter().Children(
                a.Value = select.ValueText(Div(), placeholder: "Pick a fruit"))),
            select.Popover(() => a.Popup = Div().W(180).P(4).FlexCol().Children(
                a.Up = select.ScrollUpArrow(Div().Absolute().Top(4).Left(4).Right(4).H(12)),
                a.List = select.List(Div().MaxH(600).FlexCol().Children(list.Select(Option).ToArray())),
                a.Down = select.ScrollDownArrow(Div().Absolute().Bottom(4).Left(4).Right(4).H(12))),
                within is null ? null : new() { CollisionBoundary = a.Pane }),
            a.After = Div().W(60).H(30).Focusable().Label("After")));
    }

    [Fact]
    public void Dragging_from_the_trigger_into_the_list_chooses_on_a_page_that_scrolls_by_dragging() => TestWindow.Run(() =>
    {
        var select = new Select<string>(Options()) { AlignItemWithTrigger = false };
        Node page = default, trigger = default;
        var options = new Dictionary<string, Node>();
        using var w = new TestWindow(() => page = Div().SizeFull().FlexCol().ItemsStart().OverflowYScroll().DragScroll().Children(
            select.Trigger(trigger = Div().W(160).H(30).FlexNone().Child(select.ValueText(Div()))),
            select.Popover(() => Div().W(180).Child(select.List(Div().FlexCol().Children([.. Fruits.Select(f => options[f] = select.Item(Div().H(24).Child(Text(f)), f))])))),
            Div().H(3000).FlexNone()));
        w.Press(trigger);
        select.Open.Should().BeTrue();
        w.Hover(options["Cherry"]).Advance(TimeSpan.FromMilliseconds(500)).Release();
        (Value(select), page.ScrollOffset.Y).Should().Be(("Cherry", 0));
    });

    static float CenterY(Node n) => n.WindowPosition.Y + n.BoundsIn().Height / 2;

    [Fact]
    public void The_closed_trigger_is_a_combo_box_named_by_its_label_showing_the_placeholder() => TestWindow.Run(() =>
    {
        var select = Make();
        using var w = Window(select, out var a);
        var box = w.Get(Role.ComboBox, "Fruit");
        box.Popup.Should().Be(AccessPopup.ListBox);
        box.Has(AccessStates.Collapsed).Should().BeTrue();
        box.Value.Should().Be("Pick a fruit");
        a.Trigger.States.HasFlag(NodeStates.Filled).Should().BeFalse();
        w.Click(a.Label);
        w.Window.Focused.Should().Be(a.Trigger);
        select.Open.Should().BeFalse();
        box.Controls.Should().BeNull();
        w.Key(Key.Down);
        select.Open.Should().BeTrue();
        w.Get(Role.ComboBox, "Fruit").Controls!.Node.Should().Be(w.Get(Role.ListBox).Node);
    });

    [Fact]
    public void A_screen_reader_is_told_what_a_trigger_says_though_it_edits_no_text()
    {
        if (!AccessKit.Available)
        {
            throw Xunit.Sdk.SkipException.ForSkip("AccessKit's native library isn't shipped for this platform yet");
        }

        TestWindow.Run(() =>
        {
            using var w = Window(Make("Fig"), out var a);
            w.Window.AccessKitUpdate(full: true).Should().Contain("role: ComboBox").And.Contain("value: \"Fig\"");
            w.Click(a.Label);
            w.Window.AccessKitUpdate(full: false).Should().Contain("focus: #");
        });
    }

    [Fact]
    public void A_label_that_changes_renames_everything_it_names() => TestWindow.Run(() =>
    {
        var label = Signal("Fruit");
        var select = Make();
        Node popup = default, trigger = default;
        using var w = new TestWindow(() => Div().P(40).FlexCol().ItemsStart().Children(
            select.Label(Div().Child(Text(() => label.Value))),
            trigger = select.Trigger(Div().W(160).H(30).Child(select.ValueText(Div(), placeholder: "Pick"))),
            select.Popover(() => popup = Div().W(180).Child(select.List(Div().FlexCol().Children([.. Fruits.Select(f => select.Item(Div().H(24).Child(Text(f)), f))]))))));
        w.Get(Role.ComboBox).Name.Should().Be("Fruit");
        w.Click(trigger);
        string[] Names() => [w.Get(Role.ComboBox).Name, w.Get(Role.ListBox).Name, w.Tree.All.Single(n => n.Node == popup).Name];
        Names().Should().Equal("Fruit", "Fruit", "Fruit");
        label.Value = "Obst";
        w.Draw();
        Names().Should().Equal("Obst", "Obst", "Obst");
        w.Key(Key.Escape).Advance(TimeSpan.FromSeconds(1));
        select.Open.Should().BeFalse();
        label.Value = "Prutas";
        w.Draw();
        w.Get(Role.ComboBox).Name.Should().Be("Prutas");
    });

    [Fact]
    public void A_picker_named_only_on_its_trigger_names_its_box_by_that_name_not_by_what_is_chosen() => TestWindow.Run(() =>
    {
        var name = Signal("Fruit");
        var select = Make("Cherry");
        Node popup = default, trigger = default;
        using var w = new TestWindow(() => Div().P(40).FlexCol().ItemsStart().Children(
            trigger = select.Trigger(Div().W(160).H(30).Label(() => name.Value).Child(select.ValueText(Div()))),
            select.Popover(() => popup = Div().W(180).Child(select.List(Div().FlexCol().Children([.. Fruits.Select(f => select.Item(Div().H(24).Child(Text(f)), f))]))))));
        w.Click(trigger);
        string Box() => w.Tree.All.Single(n => n.Node == popup).Name;
        Box().Should().Be("Fruit");
        w.Get(Role.ListBox).Name.Should().Be("Fruit");
        name.Value = "Obst";
        w.Draw();
        w.Get(Role.ComboBox).Name.Should().Be("Obst");
        Box().Should().Be("Obst");
        w.Get(Role.ListBox).Name.Should().Be("Obst");
    });

    [Fact]
    public void The_box_around_the_list_is_named_as_the_list_is() => TestWindow.Run(() =>
    {
        using var w = Window(Make(), out var a);
        w.Click(a.Trigger);
        w.Get(Role.ListBox).Name.Should().Be("Fruit");
        w.Tree.All.Single(n => n.Node == a.Popup).Name.Should().Be("Fruit");
    });

    [Fact]
    public void Pressing_the_trigger_lays_the_list_over_it_the_chosen_option_on_the_value_text() => TestWindow.Run(() =>
    {
        var select = Make("Cherry");
        using var w = Window(select, out var a);
        w.Get(Role.ComboBox, "Fruit").Value.Should().Be("Cherry");
        a.Trigger.States.HasFlag(NodeStates.Filled).Should().BeTrue();
        w.Click(a.Trigger);
        select.Open.Should().BeTrue();
        select.Aligned.Should().BeTrue();
        select.Reason.Should().Be(ChangeReason.TriggerPress);
        w.Get(Role.ComboBox, "Fruit").Has(AccessStates.Expanded).Should().BeTrue();
        var listBox = w.Get(Role.ListBox, "Fruit");
        listBox.QueryAll(Role.Option).Count.Should().Be(5);
        w.Get(Role.Option, "Cherry").Has(AccessStates.Selected).Should().BeTrue();
        FocusedName(w).Should().Be("Cherry");
        a.Options["Cherry"].States.HasFlag(NodeStates.Highlighted).Should().BeTrue();
        (CenterY(a.Texts["Cherry"]) - CenterY(a.Value)).Should().BeInRange(-0.5f, 0.5f);
        (a.Texts["Cherry"].WindowPosition.X - a.Value.WindowPosition.X).Should().BeInRange(-0.5f, 0.5f);
    });

    [Fact]
    public void Choosing_an_option_sets_the_value_closes_the_list_and_gives_focus_back() => TestWindow.Run(() =>
    {
        var heard = new List<(string? Value, ChangeReason Reason)>();
        var select = new Select<string>(Options(), Model(SelectionMode.Single, [],
            (ReadOnlySpan<string> keys, ref ChangeDetails d) => heard.Add((keys.Length > 0 ? keys[0] : null, d.Reason))));
        using var w = Window(select, out var a);
        w.Click(a.Trigger);
        FocusedName(w).Should().Be("Apple");
        w.Click(a.Options["Banana"]);
        Value(select).Should().Be("Banana");
        heard.Single().Should().Be(("Banana", ChangeReason.ItemPress));
        select.Open.Should().BeFalse();
        w.Window.Focused.Should().Be(a.Trigger);
        w.Get(Role.ComboBox, "Fruit").Value.Should().Be("Banana");
    });

    [Fact]
    public void A_change_refused_leaves_the_value_and_still_closes_the_list() => TestWindow.Run(() =>
    {
        bool refuse = false;
        var select = new Select<string>(Options(), Model(SelectionMode.Single, ["Apple"],
            (ReadOnlySpan<string> _, ref ChangeDetails d) =>
            {
                if (refuse)
                {
                    d.Cancel();
                }
            }));
        refuse = true;
        using var w = Window(select, out var a);
        w.Click(a.Trigger).Advance(Ms(500)).Click(a.Options["Date"]);
        Value(select).Should().Be("Apple");
        select.Open.Should().BeFalse();
    });

    [Fact]
    public void Letting_go_of_the_opening_press_over_an_option_chooses_it_only_after_a_moment_or_a_drag() => TestWindow.Run(() =>
    {
        var select = Make("Apple");
        using var w = Window(select, out var a);
        w.Press(a.Trigger);
        select.Open.Should().BeTrue();
        w.Hover(a.Options["Apple"]).Release();
        select.Open.Should().BeTrue();
        Value(select).Should().Be("Apple");
        w.Key(Key.Escape);
        w.Press(a.Trigger).Advance(Ms(450)).Hover(a.Options["Cherry"]).Release();
        Value(select).Should().Be("Cherry");
        select.Open.Should().BeFalse();
        w.Press(a.Trigger).Hover(a.Options["Elderberry"]).Release();
        Value(select).Should().Be("Elderberry");
    });

    [Fact]
    public void Letting_go_of_the_opening_press_outside_closes_the_list_and_on_the_trigger_keeps_it() => TestWindow.Run(() =>
    {
        var select = new Select<string>(Options()) { AlignItemWithTrigger = false };
        using var w = Window(select, out var a);
        w.Press(a.Trigger).Release();
        select.Open.Should().BeTrue();
        w.Key(Key.Escape);
        w.Press(a.Trigger).Hover(new Point(900, 700)).Release();
        select.Open.Should().BeFalse();
        select.Reason.Should().Be(ChangeReason.CancelOpen);
    });

    [Fact]
    public void A_field_label_names_the_controlled_list_unless_the_app_names_it() => TestWindow.Run(() =>
    {
        var label = Signal("Fruit");
        var select = Make("Cherry");
        using var w = new TestWindow(() => new Form().Root(Div(), () =>
        {
            var field = new FormField("fruit");
            return Div().FlexCol().P(40).Children(
                field.Label(Text(() => label.Value)),
                field.Control(select.Trigger(Div().W(160).H(30).Child(select.ValueText(Div()))), () => Value(select) ?? ""),
                select.Popover(() => Div().W(180).Child(select.List(Div().FlexCol().Children(
                    [.. Fruits.Select(f => select.Item(Div().H(24).Child(Text(f)), f))])))));
        }));
        w.Click(w.Get(Role.ComboBox, "Fruit"));
        var list = w.Get(Role.ListBox, "Fruit").Node;
        w.Get(Role.ComboBox).Controls!.Node.Should().Be(list);
        label.Value = "Obst";
        w.Draw();
        w.Get(Role.ListBox).Name.Should().Be("Obst");
        list.Label("Choices");
        w.Draw();
        w.Get(Role.ListBox).Name.Should().Be("Choices");
    });

    [Fact]
    public void A_styled_popup_accepts_the_next_key_on_the_first_frame_after_reopening() => TestWindow.Run(() =>
    {
        var select = Make();
        using var w = new TestWindow(() => Div().FlexCol().P(40).Children(
            select.Trigger(Div().Label("Fruit").W(160).H(30).Child(select.ValueText(Div()))),
            select.Popover(() => Div().W(180).FlexCol().When(NodeStates.Open, s => s.Bg(t => t.Surface)).Children(
                [.. Fruits.Select(f => select.Item(Div().H(24).Child(Text(f)), f))]))));
        var trigger = w.Get(Role.ComboBox).Node;
        trigger.Focus();
        w.Key(Key.Down).Key(Key.Escape);
        Settle(w);
        w.Key(Key.Down).Key(Key.End);
        FocusedName(w).Should().Be("Elderberry");
    });

    static TestWindow NumberPicker(bool recycle, bool align, Func<Length> height)
    {
        string[] names = [.. Enumerable.Range(1, 48).Select(i => $"Option {i}")];
        var select = new Select<string>(Options(names)) { AlignItemWithTrigger = align };
        Node Row() => Div().MinH(height).FlexRow().ItemsCenter();
        Node List()
        {
            if (!recycle)
            {
                return select.List(Div().H(240).FlexCol().Children(
                    [.. names.Select(s => select.Item(Row().FlexNone().Child(select.ItemText(Text(s))), s))]));
            }

            var view = VirtualList<string>(() => names, 28, row =>
                select.Item(Row().Child(select.ItemText(Text(() => row.Item))), row, static s => s));
            select.Layout = view;
            return select.List(view.Node.H(240));
        }

        return new TestWindow(() => Div().FlexCol().P(100).Children(
            select.Trigger(Div().Label("Number").W(160).H(36).Child(select.ValueText(Div(), "Pick"))),
            select.Popover(() => Div().W(160).Child(List()))), new Size(760, 600), 1);
    }

    static void Settle(TestWindow w) => w.Draw().Advance(Ms(500)).Draw();

    [Fact]
    public void A_virtual_picker_can_align_by_the_row_when_there_is_no_item_text_part() => TestWindow.Run(() =>
    {
        var select = Make("Cherry");
        using var w = new TestWindow(() => Div().FlexCol().P(200).Children(
            select.Trigger(Div().Label("Fruit").W(160).H(36).FlexRow().ItemsCenter().Child(select.ValueText(Div()))),
            select.Popover(() =>
            {
                var view = VirtualList<string>(() => Fruits, 28, row =>
                    select.Item(Div().H(28).Child(Text(() => row.Item)), row, static s => s));
                select.Layout = view;
                return Div().W(160).Child(select.List(view.Node.H(140)));
            })));
        w.Get(Role.ComboBox).Node.Focus();
        w.Key(Key.Down);
        Settle(w);
        select.Aligned.Should().BeTrue();
        FocusedName(w).Should().Be("Cherry");
        CenterY(w.Get(Role.Option, "Cherry").Node).Should().BeApproximately(CenterY(w.Get(Role.ComboBox).Node), 1);
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Reopening_after_escape_or_selection_focuses_the_option_at_the_same_size(bool recycle, bool align) => TestWindow.Run(() =>
    {
        using var w = NumberPicker(recycle, align, static () => 28);
        var trigger = w.Get(Role.ComboBox).Node;
        trigger.Focus();
        w.Key(Key.Down);
        Settle(w);
        FocusedName(w).Should().Be("Option 1");
        w.Key(Key.Escape);
        Settle(w);
        trigger.IsFocused.Should().BeTrue();
        w.Query(Role.ListBox).Should().BeNull();
        w.Key(Key.Down);
        Settle(w);
        FocusedName(w).Should().Be("Option 1");
        w.Key(Key.End).Key(Key.Enter);
        Settle(w);
        trigger.IsFocused.Should().BeTrue();
        w.Get(Role.ComboBox).Value.Should().Be("Option 48");
        w.Key(Key.Down);
        Settle(w);
        FocusedName(w).Should().Be("Option 48");
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Taller_rows_keep_the_highlight_visible_and_still_allow_scrolling_away(bool recycle, bool align) => TestWindow.Run(() =>
    {
        var height = Signal(28f);
        using var w = NumberPicker(recycle, align, () => height.Value);
        w.Click(w.Get(Role.ComboBox)).Key(Key.End);
        Settle(w);
        void CheckHighlight()
        {
            FocusedName(w).Should().Be("Option 48");
            var row = w.Get(Role.Option, "Option 48").Bounds;
            var box = w.Get(Role.ListBox).Bounds;
            row.Y.Should().BeGreaterThanOrEqualTo(box.Y - 1);
            row.Bottom.Should().BeLessThanOrEqualTo(box.Bottom + 1);
        }
        CheckHighlight();
        height.Value = 48;
        Settle(w);
        CheckHighlight();
        var list = w.Get(Role.ListBox).Node;
        float before = list.ScrollOffset.Y;
        w.Wheel(list, -144);
        Settle(w);
        list.ScrollOffset.Y.Should().BeLessThan(before);
        height.Value = 52;
        Settle(w);
        list.ScrollOffset.Y.Should().BeLessThan(list.ScrollState().Range.Height - 1);
        w.Key(Key.Up).Key(Key.End);
        Settle(w);
        CheckHighlight();
    });

    [Fact]
    public void The_arrows_open_the_list_on_the_chosen_option_and_move_through_it_without_wrapping() => TestWindow.Run(() =>
    {
        var select = Make();
        using var w = Window(select, out var a);
        a.Trigger.Focus();
        w.Key(Key.Down);
        select.Open.Should().BeTrue();
        select.Reason.Should().Be(ChangeReason.ListNavigation);
        FocusedName(w).Should().Be("Apple");
        w.Key(Key.Up);
        FocusedName(w).Should().Be("Apple");
        w.Key(Key.End);
        FocusedName(w).Should().Be("Elderberry");
        w.Key(Key.Down);
        FocusedName(w).Should().Be("Elderberry");
        w.Key(Key.Up).Key(Key.Enter);
        Value(select).Should().Be("Date");
        select.Open.Should().BeFalse();
        w.Window.Focused.Should().Be(a.Trigger);
        w.Key(Key.Up);
        FocusedName(w).Should().Be("Date");
        w.Key(Key.Escape);
        select.Open.Should().BeFalse();
        Value(select).Should().Be("Date");
        var fresh = Make();
        using var w2 = Window(fresh, out var b);
        b.Trigger.Focus();
        w2.Key(Key.Up);
        FocusedName(w2).Should().Be("Elderberry");
    });

    [Fact]
    public void Enter_and_Space_on_the_trigger_open_it_and_Space_on_an_option_chooses_it() => TestWindow.Run(() =>
    {
        var select = Make("Banana");
        using var w = Window(select, out var a);
        a.Trigger.Focus();
        w.Key(Key.Enter);
        select.Open.Should().BeTrue();
        FocusedName(w).Should().Be("Banana");
        w.Key(Key.Down).Key(Key.Space);
        Value(select).Should().Be("Cherry");
        select.Open.Should().BeFalse();
        w.Key(Key.Space);
        select.Open.Should().BeTrue();
        FocusedName(w).Should().Be("Cherry");
    });

    [Fact]
    public void Typing_on_the_closed_trigger_chooses_the_option_it_matches_without_opening() => TestWindow.Run(() =>
    {
        var select = Make();
        using var w = Window(select, out var a);
        w.Tab();
        w.Window.Focused.Should().Be(a.Trigger);
        w.Type("c");
        Value(select).Should().Be("Cherry");
        select.Open.Should().BeFalse();
        w.Advance(Ms(1100)).Type("b");
        Value(select).Should().Be("Banana");
        w.Get(Role.ComboBox, "Fruit").Value.Should().Be("Banana");
    });

    [Fact]
    public void Typing_in_the_open_list_moves_the_highlight_and_Space_goes_on_the_word() => TestWindow.Run(() =>
    {
        string[] names = ["Apple", "Black berry", "Blueberry", "Cherry"];
        var select = Make(names: names);
        using var w = Window(select, out var a, names);
        a.Trigger.Focus();
        w.Key(Key.Down).Type("bl");
        FocusedName(w).Should().Be("Black berry");
        w.Type("u");
        FocusedName(w).Should().Be("Blueberry");
        select.Open.Should().BeTrue();
        Value(select).Should().BeNull();
    });

    [Fact]
    public void Shift_Tab_closes_the_list_back_on_the_trigger_and_Tab_closes_it_going_on() => TestWindow.Run(() =>
    {
        var select = Make("Apple");
        using var w = Window(select, out var a);
        w.Click(a.Trigger);
        w.Key(Key.Tab, Modifiers.Shift);
        select.Open.Should().BeFalse();
        w.Window.Focused.Should().Be(a.Trigger);
        w.Click(a.Trigger).Key(Key.Tab);
        select.Open.Should().BeFalse();
        Value(select).Should().Be("Apple");
    });

    [Fact]
    public void A_select_of_several_values_turns_options_on_and_off_and_stays_open() => TestWindow.Run(() =>
    {
        var select = new Select<string>(Options(), new SelectionModel<string>(SelectionMode.Multiple));
        using var w = Window(select, out var a);
        w.Click(a.Trigger).Advance(Ms(500));
        w.Get(Role.ListBox, "Fruit").Multiselectable.Should().BeTrue();
        w.Click(a.Options["Cherry"]).Click(a.Options["Apple"]);
        select.Selection.ToImmutableArray().Should().Equal(["Cherry", "Apple"]);
        select.Open.Should().BeTrue();
        w.Get(Role.ComboBox, "Fruit").Value.Should().Be("Cherry, Apple");
        w.Click(a.Options["Cherry"]);
        select.Selection.ToImmutableArray().Should().Equal(["Apple"]);
        w.Key(Key.Escape).Key(Key.Down);
        FocusedName(w).Should().Be("Apple");
    });

    [Fact]
    public void A_read_only_select_opens_and_browses_but_chooses_nothing() => TestWindow.Run(() =>
    {
        var select = new Select<string>(Options(), Chosen("Apple")) { ReadOnly = () => true };
        using var w = Window(select, out var a);
        w.Get(Role.ComboBox, "Fruit").Has(AccessStates.ReadOnly).Should().BeTrue();
        a.Trigger.Focus();
        w.Type("c");
        Value(select).Should().Be("Apple");
        w.Key(Key.Down).Key(Key.Down).Key(Key.Enter);
        Value(select).Should().Be("Apple");
        select.Open.Should().BeFalse();
    });

    [Fact]
    public void A_disabled_select_opens_by_nothing_and_a_disabled_option_is_passed_by_the_keys_and_chooses_nothing() => TestWindow.Run(() =>
    {
        var off = Signal(true);
        var select = new Select<string>(Options(disabled: n => n == "Banana")) { Disabled = () => off.Value };
        using var w = Window(select, out var a);
        w.Get(Role.ComboBox, "Fruit").Has(AccessStates.Disabled).Should().BeTrue();
        w.Click(a.Trigger);
        select.Open.Should().BeFalse();
        off.Value = false;
        w.Click(a.Trigger).Advance(Ms(500));
        w.Get(Role.Option, "Banana").Has(AccessStates.Disabled).Should().BeTrue();
        w.Click(a.Options["Banana"]);
        Value(select).Should().BeNull();
        select.Open.Should().BeTrue();
        w.Key(Key.Home).Type("b");
        FocusedName(w).Should().Be("Apple");
        w.Key(Key.Home).Key(Key.Down);
        FocusedName(w).Should().Be("Cherry");
    });

    [Fact]
    public void Without_room_over_the_trigger_or_asked_not_to_the_list_opens_below_it() => TestWindow.Run(() =>
    {
        var low = Make("Cherry");
        using (var w = Window(low, out var a, top: 715))
        {
            w.Click(a.Trigger);
            low.Open.Should().BeTrue();
            low.Aligned.Should().BeFalse();
            (a.Popup.WindowPosition.Y + a.Popup.BoundsIn().Height <= a.Trigger.WindowPosition.Y + 0.5f).Should().BeTrue();
        }
        var below = new Select<string>(Options(), Chosen("Cherry")) { AlignItemWithTrigger = false };
        using (var w = Window(below, out var a))
        {
            w.Click(a.Trigger);
            below.Aligned.Should().BeFalse();
            a.Popup.WindowPosition.Y.Should().Be(a.Trigger.WindowPosition.Y + 30);
        }
    });

    [Fact]
    public void The_list_over_the_trigger_grows_as_it_scrolls_before_it_scrolls() => TestWindow.Run(() =>
    {
        var names = Enumerable.Range(1, 60).Select(i => $"Option {i}").ToArray();
        var select = Make("Option 1", names);
        using var w = Window(select, out var a, names, top: 300);
        w.Click(a.Trigger);
        select.Aligned.Should().BeTrue();
        float top0 = a.Popup.WindowPosition.Y;
        a.List.ScrollOffset.Y.Should().Be(0);
        (CenterY(a.Texts["Option 1"]) - CenterY(a.Value)).Should().BeInRange(-0.5f, 0.5f);
        float bottom = a.Popup.WindowPosition.Y + a.Popup.BoundsIn().Height;
        bottom.Should().BeInRange(800 - 10 - 0.5f, 800 - 10 + 0.5f);
        w.Wheel(a.List, 50);
        a.Popup.WindowPosition.Y.Should().BeApproximately(top0 - 50, 0.5f);
        a.List.ScrollOffset.Y.Should().Be(0);
        w.Wheel(a.List, 1000);
        a.Popup.WindowPosition.Y.Should().BeApproximately(10, 0.5f);
        (a.List.ScrollOffset.Y > 0).Should().BeTrue();
        w.Wheel(a.List, 100);
        a.Popup.WindowPosition.Y.Should().BeApproximately(10, 0.5f);
    });

    [Fact]
    public void The_list_over_the_trigger_keeps_within_the_node_it_is_told_to() => TestWindow.Run(() =>
    {
        var names = Enumerable.Range(1, 60).Select(i => $"Option {i}").ToArray();
        var select = Make("Option 30", names);
        using (var w = Window(select, out var a, names, top: 380, within: new Bounds(90, 200, 240, 400)))
        {
            w.Click(a.Trigger);
            select.Aligned.Should().BeTrue();
            (CenterY(a.Texts["Option 30"]) - CenterY(a.Value)).Should().BeInRange(-0.5f, 0.5f);
            Box().Y.Should().BeApproximately(210, 0.5f);
            Box().Bottom.Should().BeApproximately(590, 0.5f);
            w.Wheel(a.List, 1000);
            Box().Y.Should().BeApproximately(210, 0.5f);
            Box().Bottom.Should().BeApproximately(590, 0.5f);

            Bounds Box() => a.Popup.WindowBounds().Box;
        }

        var edge = Make("Cherry");
        using (var w = Window(edge, out var a, top: 200, within: new Bounds(90, 100, 240, 160)))
        {
            w.Click(a.Trigger);
            edge.Aligned.Should().BeFalse("the trigger is too near the bottom of its pane");
        }
    });

    [Fact]
    public void The_keys_reaching_an_option_out_of_view_grow_the_list_to_show_it() => TestWindow.Run(() =>
    {
        var names = Enumerable.Range(1, 60).Select(i => $"Option {i}").ToArray();
        var select = Make("Option 30", names);
        using var w = Window(select, out var a, names, top: 380);
        w.Click(a.Trigger);
        select.Aligned.Should().BeTrue();
        a.Popup.WindowPosition.Y.Should().BeApproximately(10, 0.5f);
        w.Key(Key.End);
        FocusedName(w).Should().Be("Option 60");
        var last = a.Options["Option 60"];
        (last.WindowPosition.Y + 24 <= 800 - 10 + 0.5f).Should().BeTrue();
    });

    [Fact]
    public void A_scroll_arrow_shows_while_the_list_can_scroll_and_resting_on_it_scrolls() => TestWindow.Run(() =>
    {
        var names = Enumerable.Range(1, 60).Select(i => $"Option {i}").ToArray();
        var select = new Select<string>(Options(names)) { AlignItemWithTrigger = false };
        using var w = Window(select, out var a, names, top: 100);
        w.Click(a.Trigger);
        a.Up.Style.Hidden.Should().BeTrue();
        a.Down.Style.Hidden.Should().BeFalse();
        w.Hover(a.Down).Advance(Ms(200));
        (a.List.ScrollOffset.Y >= 24 * 4).Should().BeTrue();
        a.Up.Style.Hidden.Should().BeFalse();
        select.TryGetHighlighted(out _).Should().BeFalse();
    });

    [Fact]
    public void The_pointer_highlights_the_option_it_is_over_unless_told_not_to() => TestWindow.Run(() =>
    {
        var select = new Select<string>(Options()) { AlignItemWithTrigger = false };
        using var w = Window(select, out var a);
        w.Click(a.Trigger);
        FocusedName(w).Should().Be("Fruit");
        w.Hover(a.Options["Date"]);
        select.TryGetHighlighted(out var key).Should().BeTrue();
        key.Should().Be("Date");
        select.IsHighlighted("Date").Should().BeTrue();
        FocusedName(w).Should().Be("Date");
        w.Hover(a.Popup.WindowPosition + new Point(2, 2));
        select.TryGetHighlighted(out _).Should().BeFalse();
        var still = new Select<string>(Options()) { AlignItemWithTrigger = false, HighlightOnHover = false };
        using var w2 = Window(still, out var b);
        w2.Click(b.Trigger).Hover(b.Options["Date"]);
        still.TryGetHighlighted(out _).Should().BeFalse();
    });

    [Fact]
    public void Keys_of_any_type_show_by_the_text_the_collection_gives_them() => TestWindow.Run(() =>
    {
        int[] sizes = [10, 12, 14];
        var model = new SelectionModel<int>();
        var d = new ChangeDetails(ChangeReason.None);
        model.Replace(12, ref d);
        var size = new Select<int>(new ListCollection<int, int>(() => sizes, static v => v, static v => $"{v} pt"), model);
        using var w = Window(size, out var a, ["10", "12", "14"], key: int.Parse);
        w.Get(Role.ComboBox, "Fruit").Value.Should().Be("12 pt");
        w.Click(a.Trigger).Click(a.Options["14"]);
        size.Selection.TryGetFirst(out var chosen).Should().BeTrue();
        chosen.Should().Be(14);
        w.Get(Role.ComboBox, "Fruit").Value.Should().Be("14 pt");
    });

    [Fact]
    public void A_touch_opens_the_list_below_the_trigger_with_no_scroll_arrows() => TestWindow.Run(() =>
    {
        var names = Enumerable.Range(1, 60).Select(i => $"Option {i}").ToArray();
        var select = Make("Option 30", names);
        using var w = Window(select, out var a, names, top: 100);
        var p = new Point(a.Trigger.WindowPosition.X + 20, a.Trigger.WindowPosition.Y + 10);
        w.Window.Dispatch(new MouseDownEvent(p, MouseButton.Left, Pointer: PointerKind.Touch));
        w.Window.Dispatch(new MouseUpEvent(p, MouseButton.Left, Pointer: PointerKind.Touch));
        w.Draw();
        select.Open.Should().BeTrue();
        select.Aligned.Should().BeFalse();
        a.Popup.WindowPosition.Y.Should().Be(a.Trigger.WindowPosition.Y + 30);
        a.Up.Style.Hidden.Should().BeTrue();
        a.Down.Style.Hidden.Should().BeTrue();
        FocusedName(w).Should().Be("Option 30");
    });

    [Fact]
    public void A_list_a_touch_opened_narrower_than_the_window_leaves_the_page_to_the_finger() => TestWindow.Run(() =>
    {
        var select = Make("Cherry");
        using var w = Window(select, out var a, within: new Bounds(500, 500, 60, 30));
        int pressed = 0;
        a.Pane.OnClick(_ => pressed++);
        w.PointerKind = PointerKind.Touch;
        w.Click(a.Trigger).Draw();
        select.Open.Should().BeTrue();
        w.Click(a.Pane);
        select.Open.Should().BeFalse();
        pressed.Should().Be(1);

        w.PointerKind = PointerKind.Mouse;
        w.Click(a.Trigger).Advance(Ms(500));
        select.Open.Should().BeTrue();
        w.Click(a.Pane);
        select.Open.Should().BeFalse();
        pressed.Should().Be(1);
    });

    [Fact]
    public void Choosing_several_values_leaves_the_list_where_it_opened() => TestWindow.Run(() =>
    {
        var select = new Select<string>(Options(), Model(SelectionMode.Multiple, ["Cherry"]));
        using var w = Window(select, out var a);
        w.Click(a.Trigger).Advance(Ms(500));
        select.Aligned.Should().BeTrue();
        var at = a.Popup.WindowPosition;
        (CenterY(a.Texts["Cherry"]) - CenterY(a.Value)).Should().BeInRange(-0.5f, 0.5f);
        w.Click(a.Options["Apple"]);
        a.Popup.WindowPosition.Should().Be(at);
    });

    [Fact]
    public void Groups_are_named_by_their_labels_which_are_not_read_again() => TestWindow.Run(() =>
    {
        var select = new Select<string>(Options(["Apple", "Pear", "Kale", "Leek"]), Chosen("Kale"));
        Node trigger = default;
        Node Option(string v) => select.Item(Div().H(24).Child(Text(v)), v);
        Node Group(string name, params string[] values)
        {
            var label = select.GroupLabel(Div().Child(Text(name)));
            return select.Group(Div().FlexCol().Children([label, .. values.Select(Option)]), label);
        }
        using var w = new TestWindow(() => Div().SizeFull().P(200).Children(
            select.Label(Div().Child(Text("Produce"))),
            select.Trigger(trigger = Div().W(160).H(30).Child(select.ValueText(Div()))),
            select.Popover(() => Div().W(180).FlexCol().Children(
                Group("Fruit", "Apple", "Pear"), select.Separator(Div().H(1)), Group("Vegetables", "Kale", "Leek")))));
        w.Click(trigger);
        var list = w.Get(Role.ListBox, "Produce");
        var groups = list.QueryAll(Role.Group);
        groups.Select(g => g.Name).Should().Equal(["Fruit", "Vegetables"]);
        groups[1].QueryAll(Role.Option).Select(o => o.Name).Should().Equal(["Kale", "Leek"]);
        list.Query(Role.Label, "Fruit").Should().BeNull();
        FocusedName(w).Should().Be("Kale");
        w.Key(Key.Home);
        FocusedName(w).Should().Be("Apple");
    });

    [Fact]
    public void Typing_matches_the_collections_text_as_it_is_now() => TestWindow.Run(() =>
    {
        var name = Signal("Banana");
        string[] keys = ["a", "b", "c"];
        var items = new ListCollection<string, string>(() => keys, static k => k, k => k switch
        {
            "a" => "Apple",
            "b" => name.Value,
            _ => "Cherry",
        });
        var select = new Select<string>(items);
        Node trigger = default;
        using var w = new TestWindow(() => Div().SizeFull().P(200).Children(
            select.Trigger(trigger = Div().W(160).H(30).Label("Fruit").Child(select.ValueText(Div()))),
            select.Popover(() => Div().W(180).FlexCol().Children(
                keys.Select(k => select.Item(Div().H(24).Label(k).Child(Text(() => items.TextAt(items.IndexOf(k)) ?? "")), k)).ToArray()))));
        trigger.Focus();
        w.Key(Key.Down).Type("b");
        select.TryGetHighlighted(out var key).Should().BeTrue();
        key.Should().Be("b");
        w.Key(Key.Escape);
        name.Value = "Lime";
        w.Advance(Ms(800)).Key(Key.Down).Type("l");
        select.TryGetHighlighted(out key).Should().BeTrue();
        key.Should().Be("b");
        w.Key(Key.Escape).Advance(Ms(800)).Type("c");
        Value(select).Should().Be("c");
        w.Get(Role.ComboBox, "Fruit").Value.Should().Be("Cherry");
    });

    [Fact]
    public void Options_in_a_virtual_list_are_reached_by_the_keys_and_by_typing_before_their_rows_are_made() => TestWindow.Run(() =>
    {
        var names = Enumerable.Range(1, 2_000).Select(i => $"Row{i:D4}").ToArray();
        var select = new Select<string>(Options(names)) { AlignItemWithTrigger = false };
        Node trigger = default;
        VirtualList<string> view = null!;
        using var w = new TestWindow(() => Div().SizeFull().P(100).Children(
            select.Label(Div().Child(Text("Row"))),
            select.Trigger(trigger = Div().W(160).H(30).Child(select.ValueText(Div()))),
            select.Popover(() =>
            {
                view = VirtualList<string>(() => names, 24, row => select.Item(Div().H(24).Child(Text(() => row.Item)), row, static s => s));
                select.Layout = view;
                return Div().W(180).FlexCol().Child(select.List(view.Node.H(240)));
            })));
        IEnumerable<string> Lit() => w.Get(Role.ListBox, "Row").QueryAll(Role.Option)
            .Where(static o => o.Node.States.HasFlag(NodeStates.Highlighted)).Select(static o => o.Name!);
        trigger.Focus();
        w.Key(Key.Down).Draw();
        FocusedName(w).Should().Be("Row0001");
        Lit().Should().Equal("Row0001");
        w.Key(Key.End).Draw();
        FocusedName(w).Should().Be("Row2000");
        select.IsHighlighted("Row2000").Should().BeTrue();
        Lit().Should().Equal("Row2000");
        w.Key(Key.Home).Draw();
        Lit().Should().Equal("Row0001");
        w.Type("row15").Draw();
        FocusedName(w).Should().Be("Row1500");
        w.Key(Key.Enter).Draw();
        Value(select).Should().Be("Row1500");
        select.Open.Should().BeFalse();
        w.Get(Role.ComboBox, "Row").Value.Should().Be("Row1500");
        w.Key(Key.Down).Draw();
        FocusedName(w).Should().Be("Row1500");
        w.Key(Key.Escape).Advance(Ms(1100)).Type("row0007").Draw();
        Value(select).Should().Be("Row0007");
        select.Open.Should().BeFalse();
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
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
            var shown = (scenario == "wheel" ? names : Fruits.Concat(names.Take(10))).ToArray();
            var select = Make("Option 30", shown);
            using var w = Window(select, out var a, shown, top: 380);
            a.Trigger.Focus();
            w.Draw();
            if (scenario is "arrows" or "hover" or "wheel")
            {
                w.Click(a.Trigger).Advance(Ms(500));
            }

            if (scenario == "type")
            {
                w.Key(Key.Escape);
            }

            Action<int> step = scenario switch
            {
                "open" => i => { w.Click(a.Trigger).Advance(Ms(17)); w.Key(Key.Escape).Advance(Ms(17)); }
                ,
                "arrows" => i => w.Key((i & 4) == 0 ? Key.Down : Key.Up),
                "hover" => i => w.Hover((i & 1) == 0 ? a.Options["Apple"] : a.Options["Cherry"]),
                "choose" => i => { w.Click(a.Trigger).Advance(Ms(500)); w.Click(a.Options[(i & 1) == 0 ? "Banana" : "Date"]).Advance(Ms(17)); }
                ,
                "type" => i => w.Type((i & 1) == 0 ? "b" : "d").Advance(Ms(1100)),
                _ => i => w.Wheel(a.List, (i & 2) == 0 ? 30 : -30),
            };
            long bytes = Allocation.Steady(step, 40, 40);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 40 steps");
        });
    }
}
