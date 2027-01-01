using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public sealed class SelectedItemsTests
{
    sealed record Entry(int Id, string Name, bool Off = false);

    static readonly Entry[] Entries = [.. Enumerable.Range(1, 6).Select(static i => new Entry(i, $"Entry {i}"))];

    static void Turn(SelectionModel<int> selection, params int[] keys)
    {
        foreach (int key in keys)
        {
            var d = default(ChangeDetails);
            selection.Toggle(key, ref d);
        }
    }

    [Fact]
    public void The_selected_items_are_those_in_the_list_in_its_order() => TestWindow.Run(() =>
    {
        var shown = Signal<IReadOnlyList<Entry>>(Entries);
        var entries = new ListCollection<Entry, int>(() => shown.Value, static e => e.Id);
        var selection = new SelectionModel<int>(SelectionMode.Multiple);
        var selected = entries.Selected(selection);
        Turn(selection, 5, 2, 4);
        selected.Select(static e => e.Id).Should().Equal(2, 4, 5);
        shown.Value = [Entries[4], Entries[0], Entries[1]];
        selected.Select(static e => e.Id).Should().Equal(5, 2);
        selected.Count.Should().Be(2);
        selected[1].Name.Should().Be("Entry 2");
        selected.Keys.ToImmutableArray().Should().Equal(5, 2);
        selected.Keys.IndexAt(1).Should().Be(2);
        selection.Count.Should().Be(3);
        var before = selected.ToImmutableArray();
        shown.Value = [];
        selected.Count.Should().Be(0);
        before.Should().HaveCount(2);
    });

    [Theory]
    [InlineData(40)]
    [InlineData(100)]
    [InlineData(300)]
    public void Many_selected_items_come_in_the_lists_order_too(int count) => TestWindow.Run(() =>
    {
        int[] numbers = [.. Enumerable.Range(0, 500)];
        var all = new ListCollection<int, int>(() => numbers, static n => n);
        var selection = new SelectionModel<int>(SelectionMode.Multiple);
        var selected = all.Selected(selection);
        int[] keys = [.. Enumerable.Range(0, count).Select(static i => (i * 37) % 500), 900];
        var d = default(ChangeDetails);
        selection.Set(keys, ref d);
        selected.Should().Equal(keys.Where(static k => k < 500).Order());
        Array.Sort(keys);
        selection.Set(keys[1..], ref d);
        selected.Should().Equal(keys[1..^1]);
    });

    [Fact]
    public void All_is_true_for_every_enabled_item_null_for_some_and_false_for_none() => TestWindow.Run(() =>
    {
        var shown = Signal<IReadOnlyList<Entry>>([Entries[0], Entries[1] with { Off = true }, Entries[2]]);
        var entries = new ListCollection<Entry, int>(() => shown.Value, static e => e.Id, disabled: static e => e.Off);
        var selection = new SelectionModel<int>(SelectionMode.Multiple);
        var selected = new SelectedKeys<int>(selection, entries);
        selected.All.Should().BeFalse();
        Turn(selection, 1);
        selected.All.Should().BeNull();
        Turn(selection, 3);
        selected.All.Should().BeTrue();
        shown.Value = Entries;
        selected.All.Should().BeNull();
        shown.Value = [Entries[3]];
        selected.All.Should().BeFalse();
        shown.Value = [];
        selected.All.Should().BeFalse();
    });

    [Fact]
    public void They_are_found_again_only_when_the_selection_or_the_items_change() => TestWindow.Run(() =>
    {
        int keyed = 0;
        var shown = Signal<IReadOnlyList<Entry>>(Entries);
        var other = Signal(0);
        var entries = new ListCollection<Entry, int>(() => shown.Value, e => { keyed++; return e.Id; });
        var selection = new SelectionModel<int>(SelectionMode.Multiple);
        var selected = entries.Selected(selection);
        Turn(selection, 1, 2);
        int runs = 0, count = 0;
        using var w = new TestWindow(() => Div().Child(Text(() => $"{other.Value}")));
        var owner = Reactive.Root(o =>
        {
            Effect(() =>
            {
                runs++;
                count = selected.Count;
            });
            return o;
        });
        (runs, count).Should().Be((1, 2));
        other.Value++;
        int before = keyed;
        _ = (selected.Count, selected.Keys.Count, selected.Count);
        keyed.Should().Be(before);
        runs.Should().Be(1);
        Turn(selection, 3);
        (runs, count).Should().Be((2, 3));
        shown.Value = [Entries[0]];
        (runs, count).Should().Be((3, 1));
        owner.Dispose();
    });

    /// <summary>A component's rows are built before its root, so the first of them makes its list; what the list keeps must not go with that row.</summary>
    [Theory]
    [InlineData(Role.ListBox)]
    [InlineData(Role.Grid)]
    [InlineData(Role.Tree)]
    public void What_a_component_has_selected_outlives_the_row_that_read_it_first(Role role) => TestWindow.Run(() =>
    {
        var shown = Signal<IReadOnlyList<Entry>>(Entries);
        var entries = new ListCollection<Entry, int>(() => shown.Value, static e => e.Id);
        var selection = new SelectionModel<int>(SelectionMode.Multiple);
        SelectableList<int> list = null!;
        int count = -1;
        using var w = new TestWindow(() =>
        {
            Func<Node, int, Node> row;
            Func<Node, Node> root;
            switch (role)
            {
                case Role.ListBox:
                    var box = new ListBox<int>(entries, selection);
                    (row, root) = (box.Item, n => { list = box.List; return box.Root(n); });
                    break;
                case Role.Grid:
                    var table = new Table<int>(entries, selection);
                    (row, root) = (table.Row, n => { list = table.List; return table.Root(n); });
                    break;
                default:
                    var items = new TreeCollection<Entry, int>(() => shown.Value, static _ => [], static e => e.Id);
                    var tree = new Tree<Entry, int>(items, selection);
                    (row, root) = (tree.Item, n => { list = tree.List; return tree.Root(n); });
                    break;
            }

            var rows = Div().FlexCol().For(() => shown.Value, e => row(Div().H(20).Child(Text(() => list is null ? "" : $"{list.Selected.Count}")), e.Id));
            root(rows);
            Effect(() => count = list.Selected.Count);
            return rows;
        });
        Turn(selection, 1, 2);
        count.Should().Be(2);
        shown.Value = [.. Entries.Skip(1)];
        w.Draw();
        count.Should().Be(1);
        Turn(selection, 3);
        count.Should().Be(2);
        list.Selected.Should().Equal(2, 3);
    });
}
