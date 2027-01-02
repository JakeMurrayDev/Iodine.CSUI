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
    public readonly Signal<bool> Shown = Signal(true);
    public readonly List<int> Acted = [];
    public readonly List<TableCellEdit<int>> Ended = [];
    public Action<TableCellEdit<int>>? OnEnd;
    public readonly ListCollection<Person, int> Rows;
    public readonly Table<int> Table;
    public readonly TestWindow Window;
    public readonly bool Virtual;
    public Node Above, AllBox;
    public int Built;
    readonly bool _editable;

    public PeopleTable(bool virtualRows = false, bool editable = false, SelectionModel<int>? selection = null)
    {
        (Virtual, _editable) = (virtualRows, editable);
        Rows = new ListCollection<Person, int>(() => People.Value, static p => p.Id, static p => p.Name, static p => p.Id == 90);
        Table = new Table<int>(Rows, selection ?? new SelectionModel<int>(SelectionMode.Multiple)) 
        {
            OnAction = Acted.Add,
            OnEditEnd = e =>
            {
                Ended.Add(e);
                OnEnd?.Invoke(e);
            },
        };
        if (editable)
        {
            Table.Editable("name", id => Editor(id, static p => p.Name, static (p, t) => p with { Name = t }, static t => t.Length == 0 ? "Enter a name" : null));
            Table.Editable("sum", id => Editor(id, static p => $"{p.Sum}", static (p, t) => p with { Sum = int.Parse(t) },
                static t => int.TryParse(t, out _) ? null : "Enter a number", live: true), id => id != 4);
        }

        Window = new TestWindow(Page);
    }

    /// <summary>What the window shows. The table goes and comes back with <see cref="Shown"/>, as on a page of an app that keeps it.</summary>
    public Node Page() => Div().FlexCol().Child(Above = Div().H(20).Focusable().Label("Above")).Show(() => Shown.Value, Build);

    Node Build()
    {
        Node body;
        if (Virtual)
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
        if (_editable)
        {
            root.Child(Table.Editor(static () => Div(), () => Text(() => Table.EditProblem ?? "")));
        }

        return Table.Root(root.Label("People"));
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_cell_waiting_for_its_row_lets_go_as_focus_goes_elsewhere(bool pressesNothing) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        using var t = new PeopleTable(virtualRows: true);
        void Press()
        {
            if (pressesNothing)
            {
                t.Window.Click(new Point(700, 500));
            }
            else
            {
                t.Window.Click(t.Above);
            }
        }

        var to = pressesNothing ? default : t.Above;
        t.Table.FocusCell(70, "sum").Should().BeTrue();
        Press();
        t.Window.Draw().Draw().Focused.Should().Be(to);

        t.Table.FocusCell(3, "sum");
        t.Window.Draw().Draw().Focused.Should().Be(t.Cell(3, 3));
        t.People.Value = [.. t.People.Value.OrderBy(static p => p.Id == 3 ? 1000 : p.Id)];
        t.Window.Draw().Draw();
        Press();
        t.Window.Draw().Focused.Should().Be(to);
        for (int i = 0; i < 12; i++)
        {
            t.Window.Wheel(new Point(200, 150), 200).Draw();
        }

        t.Table.List.RowOf(3).IsAlive.Should().BeTrue();
        t.Window.Draw().Focused.Should().Be(to);
        t.Table.FocusedCell.Should().BeNull();
    });

    [Fact]
    public void A_cell_waiting_for_its_row_lets_go_as_a_control_in_the_header_takes_focus() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        using var t = new PeopleTable(virtualRows: true);
        t.Table.FocusCell(70, "sum").Should().BeTrue();
        t.AllBox.Focus();
        t.Window.Draw().Draw();
        t.Table.List.RowOf(70).IsAlive.Should().BeTrue();
        t.Window.Focused.Should().Be(t.AllBox);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_keys_keep_the_column_in_a_row_that_is_yet_to_be_made(bool virtualRows) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        using var t = new PeopleTable(virtualRows);
        int At(string column = "sum")
        {
            t.Window.Draw().Draw();
            var cell = t.Table.FocusedCell;
            cell.Should().NotBeNull();
            cell!.Value.Column.Should().Be(column);
            t.Window.Focused.Should().Be(t.Cell(cell.Value.Key, column == "sum" ? 3 : 1));
            t.Window.Focused.IsShowing().Should().BeTrue();
            return cell.Value.Key;
        }

        t.Table.FocusCell(3, "sum");
        int last = At();
        foreach (var key in new[] { Key.PageDown, Key.PageDown, Key.PageDown, Key.PageUp, Key.PageUp, Key.PageDown, Key.Down })
        {
            t.Window.Key(key);
            int now = At();
            now.Should().Match(n => key == Key.PageUp ? n < last : n > last);
            last = now;
        }

        t.Table.FocusCell(3, "sum");
        At();
        t.Window.Wheel(new Point(200, 150), 900).Draw().Key(Key.Down);
        At().Should().Be(4);
        t.Window.Wheel(new Point(200, 150), 900).Draw().Key(Key.PageDown).Key(Key.PageDown);
        At().Should().BeGreaterThan(20);
        t.Table.FocusCell(60, "name").Should().BeTrue();
        t.Window.Key(Key.Down);
        At("name").Should().Be(61);
        t.Table.FocusCell(100, "sum");
        At();
        t.Window.Key(Key.PageDown);
        At().Should().Be(100);
    });

    [Theory]
    [InlineData(false, 6)]
    [InlineData(true, 6)]
    [InlineData(false, 40)]
    [InlineData(true, 40)]
    public void Focus_stays_on_a_cell_of_the_last_row_as_another_goes(bool virtualRows, int rows) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        using var t = new PeopleTable(virtualRows);
        t.People.Value = [.. t.People.Value.Take(rows)];
        t.Table.List.Focus(rows - 1);
        t.Window.Draw().Draw();
        t.Table.FocusCell(rows, "sum");
        t.Window.Draw().Draw();
        foreach (int gone in new[] { rows - 1, 2, rows - 2 })
        {
            t.People.Value = [.. t.People.Value.Where(p => p.Id != gone)];
            t.Window.Draw().Draw();
            t.Table.FocusedCell.Should().Be(new TableCell<int>(rows, "sum"));
            t.Window.Focused.Should().Be(t.Cell(rows, 3));
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_cell_whose_column_was_hidden_takes_no_focus_back(bool virtualRows) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        using var t = new PeopleTable(virtualRows);
        t.Table.FocusCell(3, "note");
        t.Window.Draw().Focused.Should().Be(t.Cell(3, 2));
        t.NoteHidden.Value = true;
        t.Window.Draw().Draw().Focused.Should().Be(t.Table.List.RowOf(3));
        t.Window.Click(new Point(700, 500)).Focused.IsAlive.Should().BeFalse();
        t.NoteHidden.Value = false;
        t.Window.Draw();
        t.People.Value = [.. t.People.Peek().Select(static p => p.Id == 3 ? p with { Sum = 1000 } : p)];
        t.Window.Draw().Draw().Focused.IsAlive.Should().BeFalse();
        t.Table.FocusedCell.Should().BeNull();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Another_row_made_current_in_the_frame_that_builds_the_focused_one_anew_has_focus(bool virtualRows) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        using var t = new PeopleTable(virtualRows);
        foreach (bool cell in new[] { false, true })
        {
            if (cell)
            {
                t.Table.FocusCell(5, "sum").Should().BeTrue();
            }
            else
            {
                t.Table.List.Focus(5).Should().BeTrue();
            }

            t.Window.Draw();
            t.People.Value = [.. t.People.Peek().Select(static p => p.Id == 5 ? p with { Sum = p.Sum + 1 } : p)];
            t.Table.List.SetCurrent(8);
            t.Window.Draw().Draw().Focused.Should().Be(t.Table.List.RowOf(8));
            t.Table.List.IsFocused(8).Should().BeTrue();
        }
    });

    [Fact]
    public void A_window_that_closes_as_an_edit_begins_ends_it() => TestWindow.Run(() =>
    {
        List<TableCellEdit<int>> ended = [];
        IReadOnlyList<PeopleTable.Person> people = [new(1, "Ann", "", 1)];
        Table<int>? table = null;
        var w = new TestWindow(() =>
        {
            table = new Table<int>(new ListCollection<PeopleTable.Person, int>(() => people, static p => p.Id)) { OnEditEnd = ended.Add };
            table.Editable("name", static _ => new TableCellEditor(TextField(Signal("")).Label("Editor"), static () => null));
            return table.Root(Div().FlexCol().Children(
                Div().FlexCol().For(() => people, p => table.Row(Div().H(20).FlexRow().Child(table.Cell(Div().W(100), "name").Child(Text(p.Name))), p.Id)),
                table.Editor(static () => Div(), static () => Text(""))));
        });
        using (BatchScope())
        {
            table!.BeginEdit(1, "name").Should().BeTrue();
            w.Dispose();
        }

        ended.Should().Equal(new TableCellEdit<int>(1, "name", false, null));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_window_that_closes_saves_the_cell_being_edited_and_leaves_nothing_behind(bool virtualRows) => TestWindow.Run(() =>
    {
        List<(int, int, int)> left = [];
        for (int round = 0; round < 3; round++)
        {
            var t = new PeopleTable(virtualRows, editable: true);
            t.Table.BeginEdit(2, "name").Should().BeTrue();
            t.Window.Draw();
            t.Window.Key("secondary-a").Type("Bea");
            t.Dispose();
            t.Ended.Should().Equal(new TableCellEdit<int>(2, "name", true, null));
            t.People.Peek()[1].Name.Should().Be("Bea");
            left.Add(Reactive.LiveCounts);
        }

        left.Should().AllBeEquivalentTo(left[0], "the index read as the window closed would keep the people in memory");
    });

    [Fact]
    public void A_window_that_closes_saves_the_cell_being_edited_though_its_rows_are_the_windows_own() => TestWindow.Run(() =>
    {
        var people = Signal<IReadOnlyList<PeopleTable.Person>>([new(1, "Ann", "", 1)]);
        Table<int>? table = null;
        var w = new TestWindow(() =>
        {
            var rows = new ListCollection<PeopleTable.Person, int>(() => people.Value, static p => p.Id);
            table = new Table<int>(rows);
            table.Editable("name", id =>
            {
                var draft = Signal("");
                return new TableCellEditor(TextField(draft).Label("Editor"), () =>
                {
                    rows.TryGet(id, out var person).Should().BeTrue();
                    people.Value = [person! with { Name = draft.Value }];
                    return null;
                });
            });
            return Div().Show(static () => true, () => table.Root(Div().FlexCol().Children(
                Div().FlexCol().For(() => people.Value, p => table.Row(Div().H(20).FlexRow().Child(table.Cell(Div().W(100), "name").Child(Text(p.Name))), p.Id)),
                table.Editor(static () => Div(), static () => Text("")))));
        });
        table!.BeginEdit(1, "name").Should().BeTrue();
        w.Draw().Type("Bea");
        w.Dispose();
        people.Value[0].Name.Should().Be("Bea");
    });
}
