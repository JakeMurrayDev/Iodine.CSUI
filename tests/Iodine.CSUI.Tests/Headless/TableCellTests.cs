using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A table of people with a check box, a name, a note and a sum for each, whose cells can be edited.</summary>
sealed class PeopleTable : IDisposable
{
    public sealed record Person(int Id, string Name, string Note, int Sum);

    public readonly Signal<IReadOnlyList<Person>> People = Signal<IReadOnlyList<Person>>(
        [.. Enumerable.Range(1, 100).Select(static i => new Person(i, $"Person {i}", $"Note {i}", i))]);
    public readonly Signal<bool> NoteHidden = Signal(false);
    public readonly List<int> Acted = [];
    public readonly List<TableCellEdit<int>> Ended = [];
    public readonly ListCollection<Person, int> Rows;
    public readonly Table<int> Table;
    public readonly TestWindow Window;
    public readonly bool Virtual;
    public Node Above, AllBox;
    public int Built;

    public PeopleTable(bool virtualRows = false, bool editable = false, SelectionModel<int>? selection = null)
    {
        Virtual = virtualRows;
        Rows = new ListCollection<Person, int>(() => People.Value, static p => p.Id, static p => p.Name, static p => p.Id == 90);
        Table = new Table<int>(Rows, selection ?? new SelectionModel<int>(SelectionMode.Multiple)) { OnAction = Acted.Add, OnEditEnd = Ended.Add };
        if (editable)
        {
            Table.Editable("name", id => Editor(id, static p => p.Name, static (p, t) => p with { Name = t }, static t => t.Length == 0 ? "Enter a name" : null));
            Table.Editable("sum", id => Editor(id, static p => $"{p.Sum}", static (p, t) => p with { Sum = int.Parse(t) },
                static t => int.TryParse(t, out _) ? null : "Enter a number", live: true), id => id != 4);
        }

        Window = new TestWindow(() =>
        {
            Node body;
            if (virtualRows)
            {
                var view = VirtualList<Person>(() => People.Value, 20, row => Table.Row(Cells(
                    Table.SelectionBox(Div().Size(16), row, static p => p.Id), () => row.Item.Name, () => row.Item.Note, () => $"{row.Item.Sum}"), row, static p => p.Id));
                Table.Layout = view;
                body = view;
            }
            else
            {
                body = Div().FlexCol().OverflowYScroll().For(() => People.Value, p => Table.Row(Cells(
                    Table.SelectionBox(Div().Size(16), p.Id), () => p.Name, () => p.Note, () => $"{p.Sum}"), p.Id));
            }

            var root = Div().W(500).FlexCol().Children(
                Table.Header(Div().FlexRow().H(20)).Children(
                    Table.Column(Div().W(30), "box").Child(AllBox = Table.SelectAllBox(Div().Size(16))),
                    Table.Column(Div().W(100), "name").Child(Text("Name"))),
                body.H(200));
            if (editable)
            {
                root.Child(Table.Editor(static () => Div(), () => Text(() => Table.EditProblem ?? "")));
            }

            return Div().FlexCol().Children(Above = Div().H(20).Focusable().Label("Above"), Table.Root(root.Label("People")));
        });
    }

    Node Cells(Node box, Func<string> name, Func<string> note, Func<string> sum) => Div().H(20).FlexNone().FlexRow().Children(
        Table.Cell(Div().W(30), "box").Child(box),
        Table.RowHeader(Div().W(100), "name").Child(Text(name)),
        Table.Cell(Div().W(100), "note").Child(Text(note)).Hidden(() => NoteHidden.Value),
        Table.Cell(Div().W(100), "sum").Child(Text(sum)));

    TableCellEditor Editor(int id, Func<Person, string> read, Func<Person, string, Person> write, Func<string, string?> check, bool live = false)
    {
        Built++;
        Rows.TryGet(id, out var person);
        var draft = Signal(read(person));
        return new TableCellEditor(TextField(draft).Label("Editor"), () =>
        {
            if (check(draft.Value) is { } problem)
            {
                return problem;
            }

            People.Value = [.. People.Peek().Select(p => p.Id == id ? write(p, draft.Value) : p)];
            return null;
        }) { Problem = live ? () => check(draft.Value) : null };
    }

    public Person this[int id] => Rows.TryGet(id, out var p) ? p : throw new KeyNotFoundException();

    public Node Cell(int key, int at)
    {
        var cell = Table.List.RowOf(key).FirstChild;
        for (; at > 0; at--)
        {
            cell = cell.NextSibling;
        }

        return cell;
    }

    public AccessNode? Field => Window.Query(Role.TextField, "Editor");

    public void Dispose() => Window.Dispose();
}

public sealed class TableCellTests
{
    static bool? Checked(AccessNode box) => (box.States & AccessStates.Mixed) != 0 ? null : (box.States & AccessStates.Checked) != 0;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_cell_is_given_focus_by_its_row_and_column_and_read_back(bool virtualRows) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        using var t = new PeopleTable(virtualRows);
        TableCell<int>? read = null;
        var owner = Reactive.Root(o =>
        {
            Effect(() => read = t.Table.FocusedCell);
            return o;
        });
        t.Window.Click(t.Above);
        t.Table.FocusCell(3, "sum").Should().BeTrue();
        t.Window.Draw().Focused.Should().Be(t.Cell(3, 3));
        read.Should().Be(new TableCell<int>(3, "sum"));
        t.Table.FocusCell(70, "name").Should().BeTrue();
        t.Window.Draw().Draw();
        t.Window.Focused.Should().Be(t.Cell(70, 1));
        t.Window.Focused.IsShowing().Should().BeTrue();
        read.Should().Be(new TableCell<int>(70, "name"));
        t.Window.Key(Key.Right);
        read.Should().Be(new TableCell<int>(70, "note"));
        t.Window.Key(Key.Down);
        read.Should().Be(new TableCell<int>(71, "note"));
        t.Window.Click(t.Above);
        read.Should().BeNull();
        t.Table.FocusCell(71, "nothing").Should().BeFalse();
        t.Window.Focused.Should().Be(t.Table.List.RowOf(71));
        t.Table.FocusCell(90, "name").Should().BeFalse();
        t.Table.FocusCell(900, "name").Should().BeFalse();
        owner.Dispose();
    });

    [Fact]
    public void The_keys_pass_over_a_hidden_column() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        using var t = new PeopleTable();
        t.NoteHidden.Value = true;
        t.Window.Draw();
        t.Table.FocusCell(3, "note").Should().BeFalse();
        t.Table.FocusCell(3, "name").Should().BeTrue();
        t.Window.Key(Key.Right);
        t.Table.FocusedCell.Should().Be(new TableCell<int>(3, "sum"));
        t.Window.Key(Key.Right);
        t.Window.Focused.Should().Be(t.Table.List.RowOf(3));
    });

    [Fact]
    public void A_press_on_the_cell_with_focus_still_selects_its_row() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        using var t = new PeopleTable();
        t.Table.FocusCell(3, "name");
        t.Window.Draw().Click(t.Cell(3, 1));
        t.Table.Selection.ToImmutableArray().Should().Equal(3);
        t.Window.Focused.Should().Be(t.Table.List.RowOf(3));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_rows_box_turns_that_row_over_and_leaves_the_others(bool virtualRows) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        using var t = new PeopleTable(virtualRows);
        foreach (var pointer in new[] { PointerKind.Mouse, PointerKind.Touch })
        {
            PlatformConventions.Current = pointer == PointerKind.Touch ? PlatformConventions.Android : PlatformConventions.Windows;
            t.Window.PointerKind = pointer;
            var none = default(ChangeDetails);
            t.Table.Selection.Clear(ref none);
            t.Window.Click(t.Cell(2, 0).FirstChild).Click(t.Cell(5, 0).FirstChild);
            t.Table.Selection.ToImmutableArray().Should().Equal(2, 5);
            t.Window.Focused.Should().Be(t.Table.List.RowOf(5));
            t.Window.Click(t.Cell(2, 0).FirstChild);
            t.Table.Selection.ToImmutableArray().Should().Equal(5);
            t.Window.Click(t.Cell(8, 0).FirstChild).Click(t.Cell(10, 0).FirstChild, modifiers: Modifiers.Shift);
            t.Table.List.Selected.Should().Equal(5, 8, 9, 10);
            t.Window.DoubleClick(t.Cell(3, 0).FirstChild);
            t.Table.List.Selected.Should().Equal(5, 8, 9, 10);
        }

        t.Acted.Should().BeEmpty();
        var box = t.Window.QueryAll(Role.CheckBox, "Select").First(n => n.Node == t.Cell(5, 0).FirstChild);
        Checked(box).Should().BeTrue();
        t.Window.Do(box, AccessAction.Click);
        t.Table.List.Selected.Should().Equal(8, 9, 10);
    });

    [Fact]
    public void The_keys_come_to_a_rows_box_and_Space_presses_it() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        using var t = new PeopleTable();
        t.Window.Click(t.Cell(2, 1)).Key(Key.Right);
        t.Window.Focused.Should().Be(t.Cell(2, 0).FirstChild);
        t.Table.FocusedCell.Should().Be(new TableCell<int>(2, "box"));
        t.Window.Key(Key.Space);
        t.Table.Selection.IsEmpty.Should().BeTrue();
        t.Window.Key(Key.Space).Key(Key.Down, Modifiers.Control).Key(Key.Space);
        t.Window.Focused.Should().Be(t.Cell(3, 0).FirstChild);
        t.Table.List.Selected.Should().Equal(2, 3);
        t.Window.Key(Key.Right);
        t.Table.FocusedCell.Should().Be(new TableCell<int>(3, "name"));
        t.Window.Tab();
        t.Table.List.RowOf(3).Contains(t.Window.Focused).Should().BeFalse();
    });

    [Fact]
    public void The_box_over_the_rows_says_all_some_or_none_of_those_shown() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        using var t = new PeopleTable();
        t.People.Value = [.. t.People.Value.Take(4)];
        t.Window.Draw();
        bool? All() => Checked(t.Window.Get(Role.CheckBox, "Select all"));
        All().Should().BeFalse();
        t.Window.Click(t.Cell(2, 0).FirstChild);
        All().Should().BeNull();
        t.Window.Click(t.AllBox);
        t.Table.List.Selected.Should().Equal(1, 2, 3, 4);
        All().Should().BeTrue();
        t.People.Value = [.. t.People.Value.Take(2)];
        t.Window.Draw();
        All().Should().BeTrue();
        t.Window.Click(t.AllBox);
        t.Table.List.Selected.Should().BeEmpty();
        t.AllBox.Focus();
        t.Window.Key(Key.Space);
        t.Table.List.Selected.Should().Equal(1, 2);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_box_over_the_rows_leaves_those_filtered_out_as_they_were(bool virtualRows) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        using var t = new PeopleTable(virtualRows);
        var all = t.People.Value;
        void Show(Func<PeopleTable.Person, bool> which)
        {
            t.People.Value = [.. all.Where(which)];
            t.Window.Draw();
        }

        bool? All() => Checked(t.Window.Get(Role.CheckBox, "Select all"));
        t.Window.Click(t.Cell(6, 0).FirstChild).Click(t.Cell(7, 0).FirstChild);
        Show(static p => p.Id <= 5);
        All().Should().BeFalse();
        t.Window.Click(t.AllBox);
        All().Should().BeTrue();
        Show(static _ => true);
        t.Table.List.Selected.Should().Equal(1, 2, 3, 4, 5, 6, 7);
        All().Should().BeNull();
        t.Window.Click(t.AllBox);
        All().Should().BeTrue();
        Show(static p => p.Id is 2 or 3 or 90);
        t.Window.Click(t.AllBox);
        t.Table.List.Selected.Should().BeEmpty();
        All().Should().BeFalse();
        t.Window.Click(t.Cell(3, 0).FirstChild, modifiers: Modifiers.Shift);
        t.Table.List.Selected.Should().Equal([3], "no row is left to extend from");
        Show(static _ => true);
        t.Table.List.Selected.Should().HaveCount(98).And.NotContain(2).And.NotContain(90);
        All().Should().BeNull();
    });

    [Fact]
    public void A_list_box_has_the_boxes_too() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        string[] names = ["Apple", "Banana", "Cherry"];
        var box = new ListBox<string>(new ListCollection<string, string>(() => names, static n => n, static n => n), new SelectionModel<string>(SelectionMode.Multiple));
        Node all = default;
        using var w = new TestWindow(() => Div().FlexCol().Children(
            all = box.SelectAllBox(Div().Size(16)),
            box.Root(Div().FlexCol().For(() => names, n => box.Item(Div().H(24).W(200).FlexRow().Children(box.SelectionBox(Div().Size(16), n), Text(n)), n)))));
        w.Click(box.List.RowOf("Banana").FirstChild).Click(box.List.RowOf("Cherry").FirstChild);
        box.List.Selected.Should().Equal("Banana", "Cherry");
        Checked(w.Get(Role.CheckBox, "Select all")).Should().BeNull();
        w.Click(all);
        box.List.Selected.Should().Equal(names);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Focus_stays_where_it_is_as_the_items_change(bool virtualRows) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        using var t = new PeopleTable(virtualRows);
        void Change(int id) => t.People.Value = [.. t.People.Peek().Select(p => p.Id == id ? p with { Sum = p.Sum + 1000 } : p)];
        t.Window.Click(t.Cell(3, 1));
        Change(3);
        t.Window.Draw().Draw().Focused.Should().Be(t.Table.List.RowOf(3));
        t.Table.FocusCell(3, "sum");
        Change(3);
        t.Window.Draw().Draw().Focused.Should().Be(t.Cell(3, 3));
        t.Table.FocusedCell.Should().Be(new TableCell<int>(3, "sum"));
        t.People.Value = [.. t.People.Value.Where(static p => p.Id != 2)];
        t.Window.Draw().Draw().Focused.Should().Be(t.Cell(3, 3));
        t.People.Value = [.. t.People.Value.OrderBy(static p => p.Id == 3 ? 6 : p.Id)];
        t.Window.Draw().Draw().Focused.Should().Be(t.Cell(3, 3));
        t.Table.FocusCell(3, "box");
        Change(3);
        t.Window.Draw().Draw().Focused.Should().Be(t.Cell(3, 0).FirstChild);
        t.People.Value = [.. t.People.Value.Where(static p => p.Id != 3)];
        t.Window.Draw().Draw().Focused.Should().Be(t.Table.List.RowOf(6));
        t.Window.Click(t.Above);
        Change(6);
        t.Window.Draw().Draw().Focused.Should().Be(t.Above);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Focus_let_go_of_a_cell_does_not_come_back_as_its_row_changes(bool virtualRows) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        using var t = new PeopleTable(virtualRows);
        t.Table.FocusCell(3, "sum");
        t.Window.Draw().Focused.Should().Be(t.Cell(3, 3));
        t.Window.Window.ClearFocus();
        t.Window.Draw().Focused.IsAlive.Should().BeFalse();
        t.People.Value = [.. t.People.Peek().Select(static p => p.Id == 3 ? p with { Sum = p.Sum + 1000 } : p)];
        t.Window.Draw().Draw().Focused.IsAlive.Should().BeFalse();
        t.Table.FocusedCell.Should().BeNull();
    });
}
