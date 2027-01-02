using System.Collections.Immutable;
using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public sealed class BuildingBlocksTests
{
    static readonly string[] Fruits = ["Apple", "Banana", "Cherry", "Date", "Elderberry", "Fig", "Grape"];

    sealed record Fruit(int Id, string Name, bool Off = false);

    static ListCollection<Fruit, int> Collection(IReadOnlyList<Fruit> items) =>
        new(() => items, static f => f.Id, static f => f.Name, static f => f.Off);

    static List<Fruit> Items(params string[] names) => names.Select((n, i) => new Fruit(i + 1, n)).ToList();

    static Node ListApp(SelectableList<int> list, IReadOnlyList<Fruit> items, Node? before = null, Node? after = null) =>
        Div().FlexCol().Children(
            before ?? Div().H(20).Focusable().Label("Before"),
            list.Root(Div().H(140).OverflowYScroll().FlexCol().Label("Fruit").Children(
                items.Select(f => list.Row(Div().H(20).Child(Text(f.Name)), f.Id)).ToArray())),
            after ?? Div().H(20).Focusable().Label("After"));

    [Fact]
    public void Presets_follow_their_platforms() => TestWindow.Run(() =>
    {
        PlatformConventions.MacOS.ButtonOrder.Should().Be(ButtonOrder.AffirmativeLast);
        PlatformConventions.Windows.ButtonOrder.Should().Be(ButtonOrder.AffirmativeFirst);
        PlatformConventions.MacOS.AccessKeys.Should().BeFalse();
        PlatformConventions.Windows.AccessKeys.Should().BeTrue();
        PlatformConventions.MacOS.ToggleModifier.Should().Be(Modifiers.Super);
        PlatformConventions.Windows.ToggleModifier.Should().Be(Modifiers.Control);
        PlatformConventions.Windows.ContextMenuOnRelease.Should().BeTrue();
        PlatformConventions.IOS.ListSelection.Should().Be(SelectionBehavior.Toggle);
        PlatformConventions.For(PlatformKind.Linux).Should().BeSameAs(PlatformConventions.Linux);
    });

    [Fact]
    public void Tab_reaches_only_text_and_lists_where_the_platform_says_so() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.MacOS;
        var field = Signal("");
        using var w = new TestWindow(() => Div().FlexCol().Children(
            Div().OnClick(_ => { }).Child(Text("One")),
            TextField(field, "Name"),
            Div().OnClick(_ => { }).Child(Text("Two")),
            Div().Role(Role.List).Focusable().Label("Items")));
        w.Tab();
        w.Focused.Should().Be(w.Get(Role.TextField).Node);
        w.Tab();
        w.Focused.Should().Be(w.Get(Role.List, "Items").Node);

        PlatformConventions.Current = PlatformConventions.MacOS with { KeyboardReach = KeyboardReach.AllControls };
        w.Tab();
        w.Focused.Should().Be(w.Get(Role.Button, "One").Node);
    });

    [Fact]
    public void Enter_presses_the_default_button_and_Escape_the_cancel_button() => TestWindow.Run(() =>
    {
        int saved = 0, cancelled = 0;
        var name = Signal("");
        using var w = new TestWindow(() => Div().FlexCol().Children(
            TextField(name, "Name"),
            DialogButtons(
                Div().OnClick(_ => saved++).Child(Text("Save")),
                Div().OnClick(_ => cancelled++).Child(Text("Cancel")))));
        w.Click(w.Get(Role.TextField)).Type("Ada").Key(Key.Enter);
        saved.Should().Be(1);
        w.Key(Key.Escape);
        cancelled.Should().Be(1);
        name.Value.Should().Be("Ada");
    });

    [Fact]
    public void The_default_button_of_a_modal_layer_wins_over_the_window() => TestWindow.Run(() =>
    {
        int page = 0, dialog = 0;
        var open = Signal(true);
        using var w = new TestWindow(() => Div().Children(
            Div().OnClick(_ => page++).DefaultButton().Child(Text("Page")),
            Div().Modal(() => open.Value ? ModalMode.TrapFocus : ModalMode.None).Children(
                Div().H(20).Focusable().Label("Inside"),
                Div().OnClick(_ => dialog++).DefaultButton().Child(Text("OK")))));
        w.Click(w.Get(Role.Group, "Inside")).Key(Key.Enter);
        dialog.Should().Be(1);
        page.Should().Be(0);
        open.Value = false;
        w.Draw().Key(Key.Enter);
        page.Should().Be(1);
    });

    [Theory]
    [InlineData(PlatformKind.Windows, ButtonOrder.AffirmativeFirst)]
    [InlineData(PlatformKind.MacOS, ButtonOrder.AffirmativeLast)]
    public void Dialog_buttons_follow_the_platform_order(PlatformKind platform, ButtonOrder order) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.For(platform);
        using var w = new TestWindow(() => DialogButtons(
            Div().OnClick(_ => { }).Child(Text("Save")),
            Div().OnClick(_ => { }).Child(Text("Cancel")),
            Div().OnClick(_ => { }).Child(Text("Don't Save"))));
        var names = w.Window.Accessibility().Root.QueryAll(Role.Button).Select(b => b.Name).ToArray();
        names.Should().Equal(order == ButtonOrder.AffirmativeFirst
            ? ["Save", "Don't Save", "Cancel"]
            : ["Don't Save", "Cancel", "Save"]);
    });

    [Fact]
    public void Alt_and_a_letter_press_the_node_with_that_access_key_where_the_platform_uses_them() => TestWindow.Run(() =>
    {
        int saved = 0;
        var name = Signal("");
        bool shown = false;
        using var w = new TestWindow(() => Div().FlexCol().Children(
            TextField(name, "Name").AccessKey('n'),
            Div().OnClick(_ => saved++).AccessKey('s').Child(Text("Save"))));
        w.Window.AccessKeysShown.Should().BeFalse();
        Effect(() => shown = w.Window.AccessKeysShown);

        PlatformConventions.Current = PlatformConventions.MacOS;
        w.Key(Key.S, Modifiers.Alt);
        saved.Should().Be(0);

        PlatformConventions.Current = PlatformConventions.Windows;
        w.Window.Dispatch(new KeyDownEvent(Key.AltLeft, Modifiers.Alt));
        shown.Should().BeTrue();
        w.Key(Key.S, Modifiers.Alt);
        saved.Should().Be(1);
        w.Key(Key.N, Modifiers.Alt);
        w.Focused.Should().Be(w.Get(Role.TextField).Node);
        w.Window.Dispatch(new KeyUpEvent(Key.AltLeft, Modifiers.None));
        shown.Should().BeFalse();
    });

    [Fact]
    public void A_key_set_reruns_only_what_reads_the_keys_that_changed() => TestWindow.Run(() =>
    {
        var set = new KeySet<int>();
        int a = 0, b = 0;
        using var root = new RootScope();
        Effect(() => { _ = set.Contains(1); a++; });
        Effect(() => { _ = set.Contains(2); b++; });
        set.Add(1);
        (a, b).Should().Be((2, 1));
        set.Set([2, 3]);
        (a, b).Should().Be((3, 2));
        set.Set([2, 3]);
        (a, b).Should().Be((3, 2));
        set.ToImmutableArray().Should().Equal(2, 3);
        set.Toggle(2).Should().BeFalse();
        (a, b).Should().Be((3, 3));
    });

    [Fact]
    public void A_selection_replaces_toggles_extends_and_asks_first() => TestWindow.Run(() =>
    {
        var items = Collection(Items(Fruits));
        int asked = 0;
        var sel = new SelectionModel<int>(SelectionMode.Multiple)
        {
            OnChange = (keys, ref d) =>
            {
                asked++;
                if (keys.Length > 5)
                {
                    d.Cancel();
                }
            },
        };
        var d = default(ChangeDetails);
        sel.Replace(2, ref d).Should().BeTrue();
        sel.ExtendTo(4, items, ref d).Should().BeTrue();
        sel.ToImmutableArray().Should().Equal(2, 3, 4);
        sel.ExtendTo(1, items, ref d).Should().BeTrue();
        sel.ToImmutableArray().Should().Equal(1, 2);
        sel.Toggle(5, ref d).Should().BeTrue();
        sel.ToImmutableArray().Should().Equal(1, 2, 5);
        d = default;
        sel.SelectAll(items, ref d).Should().BeFalse();
        d.IsCanceled.Should().BeTrue();
        sel.Count.Should().Be(3);
        asked.Should().Be(5);
    });

    [Fact]
    public void A_selection_that_disallows_empty_keeps_its_last_item() => TestWindow.Run(() =>
    {
        var sel = new SelectionModel<int>(SelectionMode.Single) { DisallowEmpty = true };
        var d = default(ChangeDetails);
        sel.Replace(3, ref d);
        sel.Toggle(3, ref d).Should().BeFalse();
        sel.Clear(ref d).Should().BeFalse();
        sel.IsSelected(3).Should().BeTrue();
        sel.Toggle(4, ref d).Should().BeTrue();
        sel.ToImmutableArray().Should().Equal(4);
    });

    [Fact]
    public void Arrows_move_and_select_and_Tab_enters_on_the_selected_row() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        var items = Items(Fruits);
        var list = new SelectableList<int>(Collection(items));
        using var w = new TestWindow(() => ListApp(list, items));
        w.Tab().Tab();
        w.Focused.Should().Be(w.Get(Role.Option, "Apple").Node);
        w.Key(Key.Down).Key(Key.Down);
        w.Focused.Should().Be(w.Get(Role.Option, "Cherry").Node);
        list.Selection.ToImmutableArray().Should().Equal(3);
        w.Get(Role.Option, "Cherry").States.Should().HaveFlag(AccessStates.Selected);

        w.Key(Key.Down, Modifiers.Control);
        list.Selection.ToImmutableArray().Should().Equal(3);
        w.Key(Key.Space, Modifiers.Control);
        list.Selection.ToImmutableArray().Should().Equal(4);
        w.Key(Key.Space, Modifiers.Control);
        list.Selection.ToImmutableArray().Should().BeEmpty();

        w.Key(Key.End);
        w.Focused.Should().Be(w.Get(Role.Option, "Grape").Node);
        w.Tab();
        w.Focused.Should().Be(w.Get(Role.Group, "After").Node);
        w.Tab(backward: true);
        w.Focused.Should().Be(w.Get(Role.Option, "Grape").Node);
        w.Tab(backward: true);
        w.Focused.Should().Be(w.Get(Role.Group, "Before").Node);
    });

    [Fact]
    public void The_Tab_stop_follows_focus_and_falls_back_to_the_selection_when_focus_is_let_go() => TestWindow.Run(() =>
    {
        var items = Items(Fruits);
        var list = new SelectableList<int>(Collection(items)) { SelectOnFocus = false };
        using var w = new TestWindow(() => ListApp(list, items));
        w.Click(w.Get(Role.Option, "Banana")).Key(Key.Down).Key(Key.Down);
        w.Focused.Should().Be(w.Get(Role.Option, "Date").Node);
        w.Tab().Tab(backward: true);
        w.Focused.Should().Be(w.Get(Role.Option, "Date").Node);
        list.ClearFocus();
        w.Tab().Tab(backward: true);
        w.Focused.Should().Be(w.Get(Role.Option, "Banana").Node);
    });

    [Fact]
    public void A_virtual_lists_Tab_stop_stays_with_its_key_as_rows_are_reused() => TestWindow.Run(() =>
    {
        var items = Enumerable.Range(1, 1_000).Select(i => new Fruit(i, $"Item {i}")).ToList();
        var list = new SelectableList<int>(Collection(items));
        VirtualList<Fruit> view = null!;
        using var w = new TestWindow(() =>
        {
            view = VirtualList<Fruit>(() => items, 20, row => list.Row(Div().H(20).Child(Text(() => row.Item.Name)), row, static f => f.Id));
            list.Layout = view;
            return Div().FlexCol().Children(
                Div().H(20).Focusable().Label("Before"),
                list.Root(view.Node).H(200).Label("Items"),
                Div().H(20).Focusable().Label("After"));
        });
        list.SetCurrent(3);
        w.Draw();
        w.Click(w.Get(Role.Group, "Before")).Tab();
        w.Focused.Should().Be(w.Get(Role.Option, "Item 3").Node);
        w.Tab();
        w.Focused.Should().Be(w.Get(Role.Group, "After").Node);
        view.ScrollToIndex(500);
        w.Draw();
        list.RowOf(3).IsAlive.Should().BeFalse();
        w.Tab(backward: true).Draw();
        w.Focused.Should().Be(list.RowOf(3));
        w.Get(Role.Option, "Item 3").Node.Should().Be(list.RowOf(3));
    });

    [Fact]
    public void Shift_extends_the_toggle_modifier_adds_and_select_all_takes_every_enabled_row() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        var items = Items(Fruits);
        items[5] = items[5] with { Off = true };
        var list = new SelectableList<int>(Collection(items), new SelectionModel<int>(SelectionMode.Multiple));
        using var w = new TestWindow(() => ListApp(list, items));
        w.Click(w.Get(Role.Option, "Banana"));
        w.Key(Key.Down, Modifiers.Shift).Key(Key.Down, Modifiers.Shift);
        list.Selection.ToImmutableArray().Should().Equal(2, 3, 4);
        w.Click(w.Get(Role.Option, "Grape"), modifiers: Modifiers.Control);
        list.Selection.ToImmutableArray().Should().Equal(2, 3, 4, 7);
        w.Click(w.Get(Role.Option, "Apple"), modifiers: Modifiers.Shift);
        list.Selection.ToImmutableArray().Should().Equal(1, 2, 3, 4, 5, 7);
        w.Key(Key.A, Modifiers.Control);
        list.Selection.Count.Should().Be(6);
        list.Selection.IsSelected(6).Should().BeFalse();
        w.Key(Key.Escape);
        list.Selection.IsEmpty.Should().BeTrue();
        w.Window.Accessibility().Get(Role.ListBox, "Fruit").Multiselectable.Should().BeTrue();
    });

    [Fact]
    public void Typing_moves_to_the_item_whose_text_starts_with_it() => TestWindow.Run(() =>
    {
        var items = Items(Fruits);
        var list = new SelectableList<int>(Collection(items));
        using var w = new TestWindow(() => ListApp(list, items));
        w.Click(w.Get(Role.Option, "Apple")).Type("el");
        w.Focused.Should().Be(w.Get(Role.Option, "Elderberry").Node);
        list.Selection.ToImmutableArray().Should().Equal(5);
    });

    [Fact]
    public void Enter_and_a_double_press_act_on_an_item() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        var items = Items(Fruits);
        var acted = new List<int>();
        var list = new SelectableList<int>(Collection(items)) { OnAction = acted.Add };
        using var w = new TestWindow(() => ListApp(list, items));
        w.Click(w.Get(Role.Option, "Date")).Key(Key.Enter);
        w.Click(w.Get(Role.Option, "Fig"), count: 2);
        acted.Should().Equal(4, 6);
    });

    [Fact]
    public void A_virtual_list_reaches_rows_it_has_not_made_and_pages_by_its_layout() => TestWindow.Run(() =>
    {
        var items = Enumerable.Range(1, 10_000).Select(i => new Fruit(i, $"Item {i}")).ToList();
        var list = new SelectableList<int>(Collection(items));
        using var w = new TestWindow(() =>
        {
            var view = VirtualList<Fruit>(() => items, 20, row => list.Row(Div().H(20).Child(Text(() => row.Item.Name)), row, static f => f.Id));
            list.Layout = view;
            return Div().FlexCol().Children(list.Root(view.Node).H(200).Label("Items"));
        });
        w.Click(w.Get(Role.Option, "Item 1"));
        w.Key(Key.End).Draw();
        w.Focused.Should().Be(w.Get(Role.Option, "Item 10000").Node);
        list.Selection.ToImmutableArray().Should().Equal(10_000);
        w.Key(Key.Home).Draw().Key(Key.PageDown).Draw();
        list.FocusedIndex.Should().BeInRange(9, 11);
        w.Focused.Should().Be(list.RowOf(list.Collection.KeyAt(list.FocusedIndex)));
    });

    [Fact]
    public void Under_virtual_focus_the_container_keeps_focus_and_names_the_highlighted_row() => TestWindow.Run(() =>
    {
        var items = Items(Fruits);
        var list = new SelectableList<int>(Collection(items)) { UsesVirtualFocus = true };
        using var w = new TestWindow(() => ListApp(list, items));
        var box = w.Get(Role.ListBox, "Fruit");
        box.Node.Focus();
        w.Draw().Key(Key.Down).Key(Key.Down);
        w.Focused.Should().Be(box.Node);
        w.Window.Accessibility().Get(Role.ListBox, "Fruit").ActiveDescendant!.Name.Should().Be("Banana");
        w.Hover(w.Get(Role.Option, "Date"));
        list.FocusedIndex.Should().Be(3);
        w.Get(Role.Option, "Date").Node.States.Should().HaveFlag(NodeStates.Highlighted);
        w.Click(w.Get(Role.Option, "Date"));
        w.Focused.Should().Be(box.Node);
        list.Selection.ToImmutableArray().Should().Equal(4);
    });

    [Fact]
    public void A_list_told_to_highlight_its_focused_row_moves_the_highlight_with_its_focus_at_once_and_keeps_it_while_focus_is_elsewhere() => TestWindow.Run(() =>
    {
        var items = Items(Fruits);
        var plain = new SelectableList<int>(Collection(items));
        var list = new SelectableList<int>(Collection(items)) { HighlightFocused = true };
        using var w = new TestWindow(() => Div().FlexRow().Children(ListApp(plain, items), ListApp(list, items)));
        static bool Lit(SelectableList<int> l, int key) => l.RowOf(key).States.HasFlag(NodeStates.Highlighted);
        w.Click(plain.RowOf(2)).Key(Key.Down);
        items.Where(f => Lit(plain, f.Id)).Should().BeEmpty();
        using (Reactive.BatchScope())
        {
            list.SetCurrent(2);
            Lit(list, 2).Should().BeTrue();
        }

        list.SetCurrent(4);
        Lit(list, 2).Should().BeFalse();
        Lit(list, 4).Should().BeTrue();
        w.Click(list.RowOf(5));
        Lit(list, 4).Should().BeFalse();
        Lit(list, 5).Should().BeTrue();
        w.Click(plain.RowOf(1));
        Lit(list, 5).Should().BeTrue();
        list.ClearFocus();
        items.Where(f => Lit(list, f.Id)).Should().BeEmpty();
    });

    [Fact]
    public void A_virtual_lists_highlight_stays_with_its_key_as_rows_are_reused() => TestWindow.Run(() =>
    {
        var items = Enumerable.Range(1, 1_000).Select(i => new Fruit(i, $"Item {i}")).ToList();
        var list = new SelectableList<int>(Collection(items)) { UsesVirtualFocus = true };
        VirtualList<Fruit> view = null!;
        using var w = new TestWindow(() =>
        {
            view = VirtualList<Fruit>(() => items, 20, row => list.Row(Div().H(20).Child(Text(() => row.Item.Name)), row, static f => f.Id));
            list.Layout = view;
            return Div().FlexCol().Children(list.Root(view.Node).H(200).Label("Items"));
        });
        IEnumerable<string> Lit() => w.Get(Role.ListBox, "Items").QueryAll(Role.Option)
            .Where(static o => o.Node.States.HasFlag(NodeStates.Highlighted)).Select(static o => o.Name!);
        list.SetCurrent(3);
        w.Draw();
        var row = list.RowOf(3);
        Lit().Should().Equal("Item 3");
        view.ScrollToIndex(500);
        w.Draw();
        list.RowOf(3).IsAlive.Should().BeFalse();
        row.States.HasFlag(NodeStates.Highlighted).Should().BeFalse();
        Lit().Should().BeEmpty();
        view.ScrollToIndex(0);
        w.Draw();
        Lit().Should().Equal("Item 3");
    });

    [Fact]
    public void Choosing_comes_as_the_press_lets_go_and_on_Enter_Space_and_an_assistive_click_but_never_for_a_disabled_row() => TestWindow.Run(() =>
    {
        var items = Items(Fruits);
        items[2] = items[2] with { Off = true };
        var chosen = new List<(int Key, ChangeReason Reason, PointerKind? Pointer)>();
        var list = new SelectableList<int>(Collection(items))
        {
            SelectOnFocus = false,
            OnChoose = (key, d) => chosen.Add((key, d.Reason, d.Pointer)),
        };
        using var w = new TestWindow(() => ListApp(list, items));
        w.Press(w.Get(Role.Option, "Banana"));
        w.Focused.Should().Be(w.Get(Role.Option, "Banana").Node);
        chosen.Should().BeEmpty();
        w.Release();
        chosen.Should().Equal((2, ChangeReason.ItemPress, PointerKind.Mouse));
        w.Key(Key.Down);
        w.Focused.Should().Be(w.Get(Role.Option, "Date").Node);
        w.Key(Key.Enter).Key(Key.Space);
        chosen.Skip(1).Should().Equal((4, ChangeReason.ItemPress, PointerKind.Keyboard), (4, ChangeReason.ItemPress, PointerKind.Keyboard));
        w.Click(w.Get(Role.Option, "Cherry"));
        chosen.Should().HaveCount(3);
        w.Do(w.Get(Role.Option, "Fig"), AccessAction.Click);
        chosen[^1].Key.Should().Be(6);
        list.Selection.IsEmpty.Should().BeTrue();
    });

    [Fact]
    public void A_node_inside_a_row_finds_the_rows_key() => TestWindow.Run(() =>
    {
        var items = Items(Fruits);
        var list = new SelectableList<int>(Collection(items));
        Node inner = default, outside = default;
        using var w = new TestWindow(() => Div().FlexCol().Children(
            list.Root(Div().FlexCol().Label("Fruit").Children(
                list.Row(Div().H(20).Child(inner = Div().Child(Text("Apple"))), 1),
                list.Row(Div().H(20).Child(Text("Banana")), 2))),
            outside = Div().H(20).Child(Text("Elsewhere"))));
        list.TryGetKey(inner, out var key).Should().BeTrue();
        key.Should().Be(1);
        list.TryGetKey(list.RowOf(2), out key).Should().BeTrue();
        key.Should().Be(2);
        list.TryGetKey(outside, out _).Should().BeFalse();
    });

    [Fact]
    public void A_container_holding_focus_keeps_it_and_the_arrows_go_to_the_first_row_or_the_last() => TestWindow.Run(() =>
    {
        var items = Items(Fruits);
        var list = new SelectableList<int>(Collection(items)) { RootHoldsFocus = true, SelectOnFocus = false };
        using var w = new TestWindow(() => ListApp(list, items));
        var box = w.Get(Role.ListBox, "Fruit").Node;
        box.Focus();
        w.Draw();
        w.Focused.Should().Be(box);
        list.FocusedIndex.Should().Be(-1);
        w.Key(Key.Down);
        w.Focused.Should().Be(w.Get(Role.Option, "Apple").Node);
        box.Focus();
        list.ClearFocus();
        w.Draw().Key(Key.Up);
        w.Focused.Should().Be(w.Get(Role.Option, "Grape").Node);

        var plain = new SelectableList<int>(Collection(items));
        using var w2 = new TestWindow(() => ListApp(plain, items));
        w2.Get(Role.ListBox, "Fruit").Node.Focus();
        w2.Draw();
        w2.Focused.Should().Be(w2.Get(Role.Option, "Apple").Node);
    });

    [Fact]
    public void Typing_passed_in_from_another_node_moves_the_lists_focus_and_leaves_real_focus_there() => TestWindow.Run(() =>
    {
        var items = Items(Fruits);
        var list = new SelectableList<int>(Collection(items)) { SelectOnFocus = false };
        var quiet = new SelectableList<int>(Collection(items)) { TypeToSelect = false };
        Node field = default;
        using var w = new TestWindow(() => ListApp(list, items,
            before: field = Div().H(20).Focusable().Label("Field").OnTextInput(t => list.HandleText(in t))));
        field.Focus();
        w.Draw().Type("ch");
        list.TryGetFocused(out var key).Should().BeTrue();
        key.Should().Be(3);
        w.Focused.Should().Be(field);
        quiet.HandleText(new TextInputEvent(new System.Text.Rune('a'))).Should().BeFalse();
    });

    [Fact]
    public void A_horizontal_list_reads_Left_and_Right_by_its_direction() => TestWindow.Run(() =>
    {
        var items = Items("Apple", "Banana", "Cherry");
        Node Strip(SelectableList<int> l, string label) => l.Root(Div().FlexRow().Label(label).Children(
            items.Select(f => l.Row(Div().W(60).H(20).Child(Text(f.Name)), f.Id)).ToArray()));
        var ltr = new SelectableList<int>(Collection(items)) { Orientation = Orientation.Horizontal };
        var rtl = new SelectableList<int>(Collection(items)) { Orientation = Orientation.Horizontal, Direction = TextDirection.RightToLeft };
        SelectableList<int>? provided = null;
        using var w = new TestWindow(() => Div().FlexCol().Children(
            Strip(ltr, "Left to right"),
            Strip(rtl, "Right to left"),
            Provide(ReadingDirection, TextDirection.RightToLeft, () =>
                Strip(provided = new SelectableList<int>(Collection(items)) { Orientation = Orientation.Horizontal }, "Provided"))));
        rtl.Direction.Should().Be(TextDirection.RightToLeft);
        provided!.Direction.Should().Be(TextDirection.RightToLeft);
        ltr.Direction.Should().Be(TextDirection.LeftToRight);

        w.Click(ltr.RowOf(1)).Key(Key.Right);
        ltr.FocusedIndex.Should().Be(1);
        w.Key(Key.Down);
        ltr.FocusedIndex.Should().Be(1);
        w.Click(rtl.RowOf(1)).Key(Key.Left);
        rtl.FocusedIndex.Should().Be(1);
        w.Key(Key.Right);
        rtl.FocusedIndex.Should().Be(0);
    });

    [Fact]
    public void Focusing_a_key_without_revealing_it_leaves_the_scroll_where_it_is() => TestWindow.Run(() =>
    {
        var items = Enumerable.Range(1, 30).Select(i => new Fruit(i, $"Item {i}")).ToList();
        var list = new SelectableList<int>(Collection(items));
        using var w = new TestWindow(() => ListApp(list, items));
        var box = w.Get(Role.ListBox, "Fruit").Node;
        w.Click(w.Get(Role.Option, "Item 1"));
        list.SetCurrent(25, reveal: false);
        w.Draw();
        list.FocusedIndex.Should().Be(24);
        w.Focused.Should().Be(list.RowOf(25));
        box.ScrollOffset.Y.Should().Be(0);
        list.SetCurrent(25);
        w.Draw();
        box.ScrollOffset.Y.Should().BeGreaterThan(0);
    });

    [Fact]
    public void A_click_from_assistive_technology_selects_a_row_and_focus_given_to_a_row_moves_the_list() => TestWindow.Run(() =>
    {
        var items = Items(Fruits);
        var list = new SelectableList<int>(Collection(items));
        using var w = new TestWindow(() => ListApp(list, items));
        w.Do(w.Get(Role.Option, "Cherry"), AccessAction.Click);
        list.Selection.ToImmutableArray().Should().Equal(3);
        list.FocusedIndex.Should().Be(2);
        w.Get(Role.Option, "Elderberry").Node.Focus();
        list.FocusedIndex.Should().Be(4);
        w.Get(Role.Group, "Before").Node.Focus();
        w.Get(Role.ListBox, "Fruit").Node.Focus();
        w.Focused.Should().Be(w.Get(Role.Option, "Elderberry").Node);
        w.Tab(backward: true).Tab();
        w.Focused.Should().Be(w.Get(Role.Option, "Elderberry").Node);
        list.Selection.ToImmutableArray().Should().Equal(3);
    });

    [Fact]
    public void A_tree_shows_the_children_of_expanded_items() => TestWindow.Run(() =>
    {
        var tree = new Dictionary<string, string[]>
        {
            ["Fruit"] = ["Apple", "Pear"],
            ["Pear"] = ["Conference"],
            ["Vegetables"] = ["Leek"],
        };
        var roots = Signal<IReadOnlyList<string>>(new[] { "Fruit", "Vegetables" });
        var c = new TreeCollection<string, string>(() => roots.Value, n => tree.GetValueOrDefault(n), static n => n, static n => n);
        int count = 0;
        using var scope = new RootScope();
        Effect(() => count = c.Count);
        count.Should().Be(2);
        c.Expanded.Add("Fruit");
        count.Should().Be(4);
        c.Expanded.Add("Pear");
        Enumerable.Range(0, c.Count).Select(c.KeyAt).Should().Equal("Fruit", "Apple", "Pear", "Conference", "Vegetables");
        c.LevelAt(3).Should().Be(2);
        c.ParentAt(3).Should().Be(2);
        c.HasChildrenAt(1).Should().BeFalse();
        c.Expanded.Remove("Fruit");
        Enumerable.Range(0, c.Count).Select(c.KeyAt).Should().Equal("Fruit", "Vegetables");
    });

    sealed class RootScope : IDisposable
    {
        readonly Owner _owner = Reactive.Root(static o => o);

        public void Dispose() => _owner.Dispose();
    }

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Theory]
        [InlineData("arrows")]
        [InlineData("virtual")]
        [InlineData("extend")]
        public void Moving_and_selecting_allocate_nothing_once_warm(string scenario) => TestWindow.Run(() =>
        {
            PlatformConventions.Current = PlatformConventions.Windows;
            var items = Enumerable.Range(1, 1_000).Select(i => new Fruit(i, $"Item {i}")).ToList();
            var list = new SelectableList<int>(Collection(items),
                new SelectionModel<int>(scenario == "extend" ? SelectionMode.Multiple : SelectionMode.Single))
            {
                UsesVirtualFocus = scenario == "virtual",
            };
            using var w = new TestWindow(() =>
            {
                var view = VirtualList<Fruit>(() => items, 20, row => list.Row(Div().H(20).Child(Text(() => row.Item.Name)), row, static f => f.Id));
                list.Layout = view;
                return Div().FlexCol().Children(list.Root(view.Node).H(200).Label("Items"));
            });
            w.Click(w.Get(Role.Option, "Item 1"));
            Action<int> step = scenario == "extend"
                ? i => w.Key((i & 4) == 0 ? Key.Down : Key.Up, Modifiers.Shift)
                : i => w.Key((i & 8) == 0 ? Key.Down : Key.Up);
            long bytes = Allocation.Steady(step, 40, 40);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 40 steps");
        });
    }
}
