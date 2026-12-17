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
    public void Selected_rows_are_emphasized_while_the_list_has_focus_in_the_active_window() => TestWindow.Run(() =>
    {
        var fruit = new ListCollection<Fruit, int>(static () => Fruits, static f => f.Id, static f => f.Name);
        var box = new ListBox<int>(fruit, new SelectionModel<int>(SelectionMode.Multiple));
        using var w = new TestWindow(() => Div().FlexCol().Children(
            box.Root(Div().FlexCol().Label("Fruit").For(() => fruit.Items, f => box.Item(Div().H(20).Child(Text(f.Name)), f.Id))),
            Div().Focusable().Label("Elsewhere").Role(Role.Button)));
        w.Click(w.Get(Role.Option, "Apple")).Key(Key.Down, Modifiers.Shift);
        var rows = w.QueryAll(Role.Option).Select(static o => o.Node).ToArray();
        NodeStates[] Looks() => rows.Select(static r => r.States & (NodeStates.Selected | NodeStates.Emphasized)).ToArray();
        const NodeStates Both = NodeStates.Selected | NodeStates.Emphasized;
        Looks().Should().Equal(Both, Both, NodeStates.None, NodeStates.None);
        w.Window.Dispatch(new WindowFocusEvent(false));
        w.Draw();
        Looks().Should().Equal(NodeStates.Selected, NodeStates.Selected, NodeStates.None, NodeStates.None);
        w.Window.Dispatch(new WindowFocusEvent(true));
        w.Draw();
        Looks().Should().Equal(Both, Both, NodeStates.None, NodeStates.None);
        w.Click(w.Get(Role.Button, "Elsewhere"));
        Looks().Should().Equal(NodeStates.Selected, NodeStates.Selected, NodeStates.None, NodeStates.None);
        w.Click(w.Get(Role.Option, "Date"));
        Looks().Should().Equal(NodeStates.None, NodeStates.None, NodeStates.None, Both);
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

    [Fact]
    public void A_sortable_header_says_its_order_after_what_the_app_says_of_it() => TestWindow.Run(() =>
    {
        var table = new Table<int>(new ListCollection<Fruit, int>(() => Fruits, static f => f.Id, static f => f.Name));
        var note = Signal("Weighed on Monday.");
        Node told = default;
        using var w = new TestWindow(() => Div().Children(
            told = Text("As sold"),
            table.Root(Div().FlexCol().Label("Fruit table").Children(
                table.Header(Div().FlexRow().Children(
                    table.Column(Div().W(60).Child(Text("Before")).Description("From the market"), "before", sortable: true),
                    table.Column(Div().W(60).Child(Text("After")), "after", sortable: true).Description(() => note.Value),
                    table.Column(Div().W(60).Child(Text("Told")), "told", sortable: true).DescribedBy(told),
                    table.Column(Div().W(60).Child(Text("Bare")), "bare", sortable: true)))))));
        string? Said(string name) => w.Get(Role.ColumnHeader, name).Description;

        Said("Before").Should().Be("From the market");
        Said("After").Should().Be("Weighed on Monday.");
        Said("Told").Should().Be("As sold");
        Said("Bare").Should().BeNull();

        w.Click(w.Get(Role.ColumnHeader, "Before"));
        Said("Before").Should().Be("From the market, sorted ascending");
        w.Click(w.Get(Role.ColumnHeader, "After"));
        Said("Before").Should().Be("From the market");
        Said("After").Should().Be("Weighed on Monday. sorted ascending");
        note.Value = "Weighed today";
        w.Draw();
        Said("After").Should().Be("Weighed today, sorted ascending");
        note.Value = "";
        w.Draw();
        Said("After").Should().Be("sorted ascending");
        w.Click(w.Get(Role.ColumnHeader, "Told")).Click(w.Get(Role.ColumnHeader, "Told"));
        Said("Told").Should().Be("As sold, sorted descending");
        string once = Said("Told")!;
        w.Click(w.Get(Role.ColumnHeader, "Bare"));
        w.Click(w.Get(Role.ColumnHeader, "Told"));
        Said("Told").Should().Be("As sold, sorted ascending").And.NotBe(once);
    });

    sealed record Produce(int Id, string Name, string Color);

    static readonly Produce[] Basket =
        [new(1, "Apple", "Red"), new(2, "Banana", "Yellow"), new(3, "Cherry", "Crimson"), new(4, "Date", "Brown")];

    sealed class TableApp
    {
        public readonly Dictionary<string, Node> Cells = new();
        public readonly Dictionary<int, Node> Rows = new();
        public Node After;
    }

    static Table<int> ProduceTable() =>
        new(new ListCollection<Produce, int>(() => Basket, static p => p.Id, static p => p.Name));

    static Node ProduceGrid(Table<int> table, TableApp a) => Div().FlexCol().Children(
        table.Root(Div().FlexCol().Label("Produce").Children(
            table.Header(Div().FlexRow().Children(
                table.Column(Div().W(40).Child(Text("Id")), "id"),
                table.Column(Div().W(100).Child(Text("Name")), "name"),
                table.Column(Div().W(100).Child(Text("Color")), "color"))),
            Div().FlexCol().For(() => Basket, p => a.Rows[p.Id] = table.Row(Div().H(20).FlexRow().Children(
                a.Cells[p.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)] = table.RowHeader(Div().W(40).Child(Text(p.Id))),
                a.Cells[p.Name] = table.Cell(Div().W(100).Child(Text(p.Name))),
                Div().W(100).Child(a.Cells[p.Color] = table.Cell(Div().Child(Text(p.Color))))), p.Id)))),
        a.After = Div().W(60).H(20).Focusable().Label("After"));

    static (Role Role, string Name) Focus(TestWindow w) => (w.Tree.Focus?.Role ?? Role.Unknown, w.Tree.Focus?.Name ?? "");

    [Fact]
    public void A_tables_rows_go_into_their_cells_Right_to_the_first_and_Left_to_the_last() => TestWindow.Run(() =>
    {
        var table = ProduceTable();
        var a = new TableApp();
        using var w = new TestWindow(() => ProduceGrid(table, a));
        w.Click(a.Rows[1]);
        w.Window.Focused.Should().Be(a.Rows[1]);
        w.Key(Key.Right);
        Focus(w).Should().Be((Role.RowHeader, "1"));
        w.Key(Key.Right);
        Focus(w).Should().Be((Role.Cell, "Apple"));
        w.Key(Key.Right);
        Focus(w).Should().Be((Role.Cell, "Red"));
        w.Key(Key.Right);
        w.Window.Focused.Should().Be(a.Rows[1]);
        w.Key(Key.Left);
        Focus(w).Should().Be((Role.Cell, "Red"));
        w.Key(Key.Left).Key(Key.Left);
        Focus(w).Should().Be((Role.RowHeader, "1"));
        w.Key(Key.Left);
        w.Window.Focused.Should().Be(a.Rows[1]);
        table.Selection.ToImmutableArray().Should().Equal(1);
    });

    [Fact]
    public void In_a_cell_Home_and_End_go_to_the_rows_ends_and_the_rows_keys_keep_the_column() => TestWindow.Run(() =>
    {
        var table = ProduceTable();
        var a = new TableApp();
        using var w = new TestWindow(() => ProduceGrid(table, a));
        w.Click(a.Rows[1]).Key(Key.Right).Key(Key.Right);
        Focus(w).Should().Be((Role.Cell, "Apple"));
        w.Key(Key.Down);
        Focus(w).Should().Be((Role.Cell, "Banana"));
        table.Selection.ToImmutableArray().Should().Equal(2);
        w.Key(Key.Down).Key(Key.Up);
        Focus(w).Should().Be((Role.Cell, "Banana"));
        w.Key(Key.End);
        Focus(w).Should().Be((Role.Cell, "Yellow"));
        w.Key(Key.Down);
        Focus(w).Should().Be((Role.Cell, "Crimson"));
        w.Key(Key.Home);
        Focus(w).Should().Be((Role.RowHeader, "3"));
        w.Key(Key.PageDown);
        Focus(w).Should().Be((Role.RowHeader, "4"));
        w.Key(Key.PageUp);
        Focus(w).Should().Be((Role.RowHeader, "1"));
        table.Selection.ToImmutableArray().Should().Equal(1);
    });

    [Fact]
    public void Right_to_left_a_tables_Left_and_Right_trade_places() => TestWindow.Run(() =>
    {
        var table = ProduceTable();
        var a = new TableApp();
        using var w = new TestWindow(() => Provide(ReadingDirection, TextDirection.RightToLeft, () => ProduceGrid(table, a)));
        w.Click(a.Rows[2]).Key(Key.Left);
        Focus(w).Should().Be((Role.RowHeader, "2"));
        w.Key(Key.Left);
        Focus(w).Should().Be((Role.Cell, "Banana"));
        w.Key(Key.Right).Key(Key.Right);
        w.Window.Focused.Should().Be(a.Rows[2]);
        w.Key(Key.Right);
        Focus(w).Should().Be((Role.Cell, "Yellow"));
    });

    [Fact]
    public void A_press_on_a_cell_focuses_its_row_and_Tab_leaves_the_table_from_a_cell() => TestWindow.Run(() =>
    {
        var table = ProduceTable();
        var a = new TableApp();
        using var w = new TestWindow(() => ProduceGrid(table, a));
        w.Click(a.Cells["Cherry"]);
        w.Window.Focused.Should().Be(a.Rows[3]);
        table.Selection.ToImmutableArray().Should().Equal(3);
        w.Key(Key.Left);
        Focus(w).Should().Be((Role.Cell, "Crimson"));
        w.Click(a.Cells["Date"]);
        w.Window.Focused.Should().Be(a.Rows[4]);
        a.Cells["Crimson"].CanFocus.Should().BeFalse();
        w.Key(Key.Right).Tab();
        w.Window.Focused.Should().Be(a.After);
        w.Tab(backward: true);
        w.Window.Focused.Should().Be(a.Rows[4]);
    });
}
