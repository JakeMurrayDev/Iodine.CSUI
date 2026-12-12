using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public sealed class HeadlessCollectionTests
{
    sealed record Fruit(int Id, string Name);

    sealed record Entry(string Path, string Name, Entry[]? Children = null);

    static readonly Fruit[] Fruits = new[] { "Apple", "Banana", "Cherry", "Date" }.Select((n, i) => new Fruit(i + 1, n)).ToArray();

    static readonly Entry[] Files =
    [
        new("/src", "src", [new("/src/App.cs", "App.cs"), new("/src/ui", "ui", [new("/src/ui/List.cs", "List.cs")])]),
        new("/README.md", "README.md"),
    ];

    [Fact]
    public void A_list_box_is_labelled_chooses_by_key_and_shows_its_empty_part_only_when_empty() => TestWindow.Run(() =>
    {
        var items = Signal<IReadOnlyList<Fruit>>(Fruits);
        var fruit = new ListCollection<Fruit, int>(() => items.Value, static f => f.Id, static f => f.Name);
        var box = new ListBox<int>(fruit, new SelectionModel<int>(SelectionMode.Multiple));
        using var w = new TestWindow(() => Div().FlexCol().Children(
            box.Label(Text("Fruit")),
            box.Root(Div().FlexCol().For(() => fruit.Items, f => box.Item(Div().H(20).Child(Text(f.Name)), f.Id))),
            box.Empty(Div().Child(Text("No fruit")))));
        w.Get(Role.ListBox, "Fruit").Multiselectable.Should().BeTrue();
        w.Query(Role.Label, "No fruit").Should().BeNull();
        w.Click(w.Get(Role.Option, "Banana")).Key(Key.Down, Modifiers.Shift);
        box.Selection.ToImmutableArray().Should().Equal(2, 3);
        items.Value = [];
        w.Draw();
        w.Get(Role.Label, "No fruit").Should().NotBeNull();
        w.QueryAll(Role.Option).Should().BeEmpty();
    });

    [Fact]
    public void Right_expands_and_enters_a_branch_and_Left_collapses_it_and_goes_up() => TestWindow.Run(() =>
    {
        var files = new TreeCollection<Entry, string>(() => Files, static e => e.Children, static e => e.Path, static e => e.Name);
        var tree = new Tree<Entry, string>(files);
        using var w = new TestWindow(() => Div().FlexCol().Children(
            tree.Root(Div().FlexCol().Label("Files").For(() => files.Items, e =>
                tree.Item(Div().H(20).FlexRow().Children(tree.Toggle(Div().W(12), e.Path), Text(e.Name)), e.Path)))));
        w.Click(w.Get(Role.TreeItem, "src"));
        w.Get(Role.TreeItem, "src").States.Should().HaveFlag(AccessStates.Collapsed);
        w.Get(Role.TreeItem, "README.md").States.Should().NotHaveFlag(AccessStates.Collapsed);
        w.Key(Key.Right);
        w.Get(Role.TreeItem, "src").States.Should().HaveFlag(AccessStates.Expanded);
        w.Get(Role.TreeItem, "App.cs").Should().NotBeNull();
        w.Key(Key.Right);
        w.Focused.Should().Be(w.Get(Role.TreeItem, "App.cs").Node);
        tree.Selection.ToImmutableArray().Should().Equal("/src/App.cs");
        w.Key(Key.Down).Key(Key.Right).Key(Key.Right);
        w.Focused.Should().Be(w.Get(Role.TreeItem, "List.cs").Node);
        w.Window.Accessibility().Get(Role.TreeItem, "List.cs").Level.Should().Be(3);
        w.Key(Key.Left);
        w.Focused.Should().Be(w.Get(Role.TreeItem, "ui").Node);
        w.Key(Key.Left);
        w.Query(Role.TreeItem, "List.cs").Should().BeNull();
        w.Key(Key.Left);
        w.Focused.Should().Be(w.Get(Role.TreeItem, "src").Node);
    });

    [Fact]
    public void A_trees_toggle_expands_without_taking_focus() => TestWindow.Run(() =>
    {
        var files = new TreeCollection<Entry, string>(() => Files, static e => e.Children, static e => e.Path, static e => e.Name);
        var tree = new Tree<Entry, string>(files);
        Node toggle = default;
        using var w = new TestWindow(() => Div().FlexCol().Children(
            Div().H(20).Focusable().Label("Before"),
            tree.Root(Div().FlexCol().Label("Files").For(() => files.Items, e =>
                tree.Item(Div().H(20).FlexRow().Children(
                    e.Path == "/src" ? toggle = tree.Toggle(Div().W(12).H(12), e.Path) : tree.Toggle(Div().W(12).H(12), e.Path),
                    Text(e.Name)), e.Path)))));
        w.Click(w.Get(Role.Group, "Before")).Click(toggle);
        files.IsExpanded("/src").Should().BeTrue();
        w.QueryAll(Role.TreeItem).Should().HaveCount(4);
    });

    [Fact]
    public void A_table_sorts_by_a_pressed_column_and_selects_rows() => TestWindow.Run(() =>
    {
        var table = new Table<int>(new ListCollection<Fruit, int>(() => Fruits, static f => f.Id, static f => f.Name));
        using var w = new TestWindow(() => Div().Child(table.Root(Div().FlexCol().Label("Fruit table").Children(
            table.Header(Div().FlexRow().Children(
                table.Column(Div().W(60).Child(Text("Id")), "id"),
                table.Column(Div().W(120).Child(Text("Name")), "name", sortable: true))),
            Div().FlexCol().For(() => Fruits, f => table.Row(Div().H(20).FlexRow().Children(
                table.RowHeader(Div().W(60).Child(Text(f.Id))),
                table.Cell(Div().W(120).Child(Text(f.Name)))), f.Id))))));
        var name = w.Get(Role.ColumnHeader, "Name");
        w.Click(name);
        table.Sort.Value.Should().Be(new SortDescriptor("name", SortDirection.Ascending));
        w.Click(name);
        table.DirectionOf("name").Should().Be(SortDirection.Descending);
        w.Get(Role.ColumnHeader, "Name").Description.Should().Be("sorted descending");
        w.Click(w.Get(Role.ColumnHeader, "Id"));
        table.Sort.Value.Should().Be(new SortDescriptor("name", SortDirection.Descending));

        w.Click(w.QueryAll(Role.Row)[2]).Key(Key.Down);
        table.Selection.ToImmutableArray().Should().Equal(3);
        w.Get(Role.Grid, "Fruit table").Should().NotBeNull();
        w.QueryAll(Role.RowHeader).Should().HaveCount(4);
    });
}
