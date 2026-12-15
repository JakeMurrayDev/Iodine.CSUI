using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Where focus goes when what had it goes away: a list's deleted row, a popup's deleted or disabled trigger, a virtual
/// list's row scrolled out of view.
/// </summary>
public class FocusRestoreTests
{
    sealed record Fruit(int Id, string Name);

    static Node Fruits(SelectableList<string> list, Signal<IReadOnlyList<string>> items) =>
        Div().FlexCol().Children(
            Div().H(20).Focusable().Label("Before"),
            list.Root(Div().H(140).FlexCol().Label("Fruit")).For(() => items.Value, s => list.Row(Div().H(20).Child(Text(s)), s)),
            Div().H(20).Focusable().Label("After"));

    [Fact]
    public void Deleting_the_focused_row_moves_focus_to_the_next_row_else_the_one_before() => TestWindow.Run(() =>
    {
        var items = Signal<IReadOnlyList<string>>(["Apple", "Banana", "Cherry", "Date"]);
        var list = new SelectableList<string>(new ListCollection<string, string>(() => items.Value, s => s, s => s));
        using var w = new TestWindow(() => Fruits(list, items));
        w.Click(w.Get(Role.Option, "Banana"));

        items.Value = ["Apple", "Cherry", "Date"];
        w.Draw();

        w.Focused.Should().Be(w.Get(Role.Option, "Cherry").Node, "the row after the deleted one takes its place");
        list.FocusedIndex.Should().Be(1);
        w.Key(Key.Down);
        w.Focused.Should().Be(w.Get(Role.Option, "Date").Node, "the arrow keys go on from there");

        items.Value = ["Apple", "Cherry"];
        w.Draw();
        w.Focused.Should().Be(w.Get(Role.Option, "Cherry").Node, "with no row after it, the one before");
        w.Tab();
        w.Focused.Should().Be(w.Get(Role.Group, "After").Node, "Tab leaves the list rather than starting over");
    });

    [Fact]
    public void Deleting_the_focused_row_passes_over_disabled_rows() => TestWindow.Run(() =>
    {
        var items = Signal<IReadOnlyList<string>>(["Apple", "Banana", "Cherry", "Date"]);
        var list = new SelectableList<string>(new ListCollection<string, string>(() => items.Value, s => s, s => s, s => s == "Cherry"));
        using var w = new TestWindow(() => Fruits(list, items));
        w.Click(w.Get(Role.Option, "Banana"));

        items.Value = ["Apple", "Cherry", "Date"];
        w.Draw();
        w.Focused.Should().Be(w.Get(Role.Option, "Date").Node);

        items.Value = ["Apple", "Cherry"];
        w.Draw();
        w.Focused.Should().Be(w.Get(Role.Option, "Apple").Node);
    });

    [Fact]
    public void Deleting_a_row_while_focus_is_elsewhere_moves_the_lists_focused_item_but_not_focus() => TestWindow.Run(() =>
    {
        var items = Signal<IReadOnlyList<string>>(["Apple", "Banana", "Cherry"]);
        var list = new SelectableList<string>(new ListCollection<string, string>(() => items.Value, s => s, s => s));
        using var w = new TestWindow(() => Fruits(list, items));
        w.Click(w.Get(Role.Option, "Banana"));
        w.Click(w.Get(Role.Group, "After"));

        items.Value = ["Apple", "Cherry"];
        w.Draw();

        w.Focused.Should().Be(w.Get(Role.Group, "After").Node);
        list.TryGetFocused(out var key).Should().BeTrue();
        key.Should().Be("Cherry");
        w.Tab(backward: true);
        w.Focused.Should().Be(w.Get(Role.Option, "Cherry").Node, "Tab comes back to the item that took the deleted one's place");
    });

    [Fact]
    public void A_dialog_whose_trigger_was_deleted_while_open_gives_focus_to_what_had_it_before() => TestWindow.Run(() =>
    {
        var rows = Signal<IReadOnlyList<string>>(["One", "Two"]);
        var dialog = new Dialog();
        using var w = new TestWindow(() => Div().FlexCol().Children(
            Div().H(20).Focusable().Label("Before"),
            Div().FlexCol().For(() => rows.Value, r => dialog.Trigger(Div().W(80).H(20).Label("Delete " + r))),
            dialog.Portal(() => dialog.Popup(Div().W(200).H(100).Children(
                Div().W(60).H(20).Label("Confirm").Focusable(),
                dialog.Close(Div().W(60).H(20).Label("Cancel")))))));
        w.Tab().Tab().Tab();
        w.Tree.Focus!.Name.Should().Be("Delete Two");
        w.Key(Key.Enter);
        dialog.Open.Should().BeTrue();

        rows.Value = ["One"];
        w.Draw();
        w.Key(Key.Escape);
        w.Advance(TimeSpan.FromMilliseconds(300));

        dialog.Open.Should().BeFalse();
        w.Tree.Focus!.Name.Should().Be("Delete One");
    });

    [Fact]
    public void A_menu_closed_because_it_was_disabled_gives_focus_back() => TestWindow.Run(() =>
    {
        var off = Signal(false);
        var menu = new Menu<string>(new ListCollection<string, string>(() => ["Cut", "Copy"], s => s, s => s)) { Disabled = () => off.Value };
        using var w = new TestWindow(() => Div().P(50).FlexRow().Children(
            Div().W(80).H(30).Focusable().Label("Before"),
            menu.Trigger(Div().W(80).H(30).Label("Edit")),
            menu.Popover(() => Div().W(160).FlexCol().Children(
                menu.Item(Div().H(20).Child(Text("Cut")), "Cut"),
                menu.Item(Div().H(20).Child(Text("Copy")), "Copy")))));
        w.Tab().Tab();
        w.Key(Key.Down);
        menu.Open.Should().BeTrue();
        w.Tree.Focus!.Name.Should().Be("Cut");

        off.Value = true;
        w.Draw();
        w.Advance(TimeSpan.FromMilliseconds(300));

        menu.Open.Should().BeFalse();
        w.Focused.IsAlive.Should().BeTrue("focus doesn't go nowhere");
        w.Tree.Focus!.Name.Should().Be("Before", "the disabled trigger can't take focus, so the node that had it before does");
    });

    [Fact]
    public void A_virtual_lists_focused_row_stays_when_scrolled_out_of_view_and_Down_steps_on_from_it() => TestWindow.Run(() =>
    {
        var items = Enumerable.Range(1, 1_000).Select(i => new Fruit(i, $"Item {i}")).ToList();
        var list = new SelectableList<int>(new ListCollection<Fruit, int>(() => items, static f => f.Id, static f => f.Name));
        VirtualList<Fruit> view = null!;
        using var w = new TestWindow(() =>
        {
            view = VirtualList<Fruit>(() => items, 20, row => list.Row(Div().H(20).Child(Text(() => row.Item.Name)), row, static f => f.Id));
            list.Layout = view;
            return Div().FlexCol().Children(list.Root(view.Node).H(200).Label("Items"), Div().H(20).Focusable().Label("After"));
        });
        w.Click(w.Get(Role.Option, "Item 3"));
        var row = w.Focused;

        view.ScrollToIndex(500);
        w.Draw();

        w.Focused.Should().Be(row, "the row keeps focus out of view");
        list.RowOf(3).Should().Be(row);
        w.Get(Role.Option, "Item 3").Node.Should().Be(row, "assistive technology still finds it");
        w.Key(Key.Down).Draw();
        w.Tree.Focus!.Name.Should().Be("Item 4", "Down steps from the kept row, not from the top");
        w.Focused.Should().Be(list.RowOf(4));
    });

    [Fact]
    public void A_kept_row_whose_item_is_deleted_lets_focus_go_to_the_next_item() => TestWindow.Run(() =>
    {
        var items = Signal<IReadOnlyList<Fruit>>(Enumerable.Range(1, 1_000).Select(i => new Fruit(i, $"Item {i}")).ToList());
        var list = new SelectableList<int>(new ListCollection<Fruit, int>(() => items.Value, static f => f.Id, static f => f.Name));
        VirtualList<Fruit> view = null!;
        using var w = new TestWindow(() =>
        {
            view = VirtualList(items, 20, row => list.Row(Div().H(20).Child(Text(() => row.Item.Name)), row, static f => f.Id));
            list.Layout = view;
            return Div().FlexCol().Children(list.Root(view.Node).H(200).Label("Items"));
        });
        w.Click(w.Get(Role.Option, "Item 3"));
        view.ScrollToIndex(500);
        w.Draw();

        items.Value = items.Value.Where(f => f.Id != 3).ToList();
        w.Draw().Draw();

        list.TryGetFocused(out var key).Should().BeTrue();
        key.Should().Be(4);
        w.Tree.Focus!.Name.Should().Be("Item 4");
    });

    [Fact]
    public void A_tree_whose_data_loops_shows_each_key_once() => TestWindow.Run(() =>
    {
        var children = new Dictionary<string, string[]> { ["a"] = ["b"], ["b"] = ["a"] };
        var tree = new TreeCollection<string, string>(() => ["a"], s => children[s], s => s);
        tree.Expanded.Add("a");
        tree.Expanded.Add("b");

        tree.Count.Should().Be(2);
        tree.KeyAt(0).Should().Be("a");
        tree.KeyAt(1).Should().Be("b");
    });

    [Fact]
    public void Focus_moves_on_when_a_layout_watch_removes_its_node() => TestWindow.Run(() =>
    {
        var width = Signal(100f);
        Node inside = default, group = default;
        int focused = 0;
        using var w = new TestWindow(() =>
        {
            var panel = group = Div().H(50).W(() => width.Value).Focusable().OnFocus(on => focused += on ? 1 : 0);
            return Div().Flex().Child(panel.Show(() => panel.BoundsIn(panel).Width >= 200,
                static () => Div().Size(10), () => inside = Div().Size(10).Focusable()));
        });
        inside.Focus();
        w.Draw();
        w.Focused.Should().Be(inside);

        width.Value = 300;
        w.Window.Draw();

        w.Window.CheckInvariants();
        inside.IsAlive.Should().BeFalse("the panel swaps its content in the frame that widens it");
        w.Focused.Should().Be(group, "the nearest node around what was removed takes focus, in that same frame");
        focused.Should().Be(1);
    });
}
