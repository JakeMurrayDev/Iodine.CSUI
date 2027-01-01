using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public sealed class TableEditingTests
{
    static PeopleTable Show(bool virtualRows = false)
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        return new PeopleTable(virtualRows, editable: true);
    }

    static TableCell<int> At(int key, string column) => new(key, column);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_double_press_edits_a_cell_in_its_place_and_Enter_keeps_it(bool virtualRows) => TestWindow.Run(() =>
    {
        using var t = Show(virtualRows);
        t.Built.Should().Be(0);
        t.Window.DoubleClick(t.Cell(3, 1)).Draw();
        t.Table.EditedCell.Should().Be(At(3, "name"));
        t.Built.Should().Be(1);
        t.Acted.Should().BeEmpty();
        var field = t.Field!;
        field.Value.Should().Be("Person 3");
        t.Window.Focused.Should().Be(field.Node);
        var (over, cell) = (field.Node.WindowBounds().Box, t.Cell(3, 1).WindowBounds().Box);
        over.X.Should().Be(cell.X);
        over.Width.Should().Be(cell.Width);
        (over.Y + over.Height / 2).Should().BeApproximately(cell.Y + cell.Height / 2, 0.6f);
        t.Window.Type("Ann").Key(Key.Enter).Draw();
        t.Table.EditedCell.Should().BeNull();
        t.Field.Should().BeNull();
        t[3].Name.Should().Be("Ann");
        t.Ended.Should().Equal(new TableCellEdit<int>(3, "name", true, null));
        t.Window.Focused.Should().Be(t.Table.List.RowOf(3));
        t.Table.Selection.ToImmutableArray().Should().Equal(3);
        t.Window.Key(Key.Enter);
        t.Acted.Should().Equal(3);
        t.Window.DoubleClick(t.Cell(5, 2)).Draw();
        t.Acted.Should().Equal(3, 5);
        t.Table.EditedCell.Should().BeNull();
    });

    [Fact]
    public void A_second_touch_edits_too() => TestWindow.Run(() =>
    {
        using var t = Show();
        PlatformConventions.Current = PlatformConventions.Android;
        t.Window.PointerKind = PointerKind.Touch;
        t.Window.DoubleClick(t.Cell(3, 1)).Draw();
        t.Table.EditedCell.Should().Be(At(3, "name"));
        t.Window.Focused.Should().Be(t.Field!.Node);
    });

    [Theory]
    [InlineData(Key.F2)]
    [InlineData(Key.Enter)]
    public void F2_or_Enter_on_a_cell_edits_it_and_gives_it_focus_back(Key key) => TestWindow.Run(() =>
    {
        using var t = Show();
        t.Table.FocusCell(3, "sum");
        t.Window.Draw().Key(key).Draw();
        t.Table.EditedCell.Should().Be(At(3, "sum"));
        t.Window.Type("12").Key(Key.Escape).Draw();
        t.Table.EditedCell.Should().BeNull();
        t[3].Sum.Should().Be(3);
        t.Ended.Should().Equal(new TableCellEdit<int>(3, "sum", false, null));
        t.Window.Focused.Should().Be(t.Cell(3, 3));
        t.Window.Key(key).Draw().Type("12").Key(Key.Enter).Draw();
        t[3].Sum.Should().Be(12);
        t.Table.FocusedCell.Should().Be(At(3, "sum"));
        t.Window.Focused.Should().Be(t.Cell(3, 3));
    });

    [Fact]
    public void F2_on_a_row_edits_its_first_cell_that_can_be() => TestWindow.Run(() =>
    {
        using var t = Show();
        t.Window.Click(t.Cell(3, 2)).Key(Key.F2).Draw();
        t.Table.EditedCell.Should().Be(At(3, "name"));
        t.Window.Key(Key.Escape).Draw();
        t.Window.Focused.Should().Be(t.Table.List.RowOf(3));
        t.Table.FocusCell(3, "note");
        t.Window.Draw().Key(Key.F2).Draw();
        t.Table.EditedCell.Should().BeNull();
        t.Table.FocusCell(4, "sum");
        t.Window.Draw().Key(Key.Enter).Draw();
        t.Table.EditedCell.Should().BeNull();
        t.Acted.Should().Equal(4);
    });

    [Fact]
    public void What_cant_be_kept_is_refused_with_a_message_and_the_editor_stays() => TestWindow.Run(() =>
    {
        using var t = Show();
        t.Table.BeginEdit(3, "name").Should().BeTrue();
        t.Window.Draw().Key(Key.Backspace);
        t.Table.EditProblem.Should().BeNull();
        t.Window.Key(Key.Enter).Draw();
        t.Table.EditedCell.Should().Be(At(3, "name"));
        t.Table.EditProblem.Should().Be("Enter a name");
        t.Window.GetByText("Enter a name").Live.Should().Be(LiveRegion.Polite);
        t.Window.Focused.Should().Be(t.Field!.Node);
        t.Window.Tab();
        t.Table.EditedCell.Should().Be(At(3, "name"));
        t.Table.CommitEdit().Should().BeFalse();
        t.Window.Type("Bo").Key(Key.Enter).Draw();
        t[3].Name.Should().Be("Bo");
        t.Ended.Should().Equal(new TableCellEdit<int>(3, "name", true, null));
        t.Table.EditProblem.Should().BeNull();
    });

    [Fact]
    public void A_problem_shows_as_it_is_typed_where_the_editor_says_so() => TestWindow.Run(() =>
    {
        using var t = Show();
        t.Table.BeginEdit(3, "sum");
        t.Window.Draw().Type("x");
        t.Table.EditProblem.Should().Be("Enter a number");
        t.Window.Draw().GetByText("Enter a number");
        t.Window.Key(Key.Backspace).Type("7").Draw();
        t.Table.EditProblem.Should().BeNull();
        t.Window.Snapshot().Should().NotContain("Enter a number");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_press_elsewhere_keeps_what_is_valid_and_does_what_it_does(bool virtualRows) => TestWindow.Run(() =>
    {
        using var t = Show(virtualRows);
        t.Window.DoubleClick(t.Cell(3, 3)).Draw().Type("50");
        t.Window.Click(t.Cell(6, 1)).Draw();
        t[3].Sum.Should().Be(50);
        t.Table.EditedCell.Should().BeNull();
        t.Table.Selection.ToImmutableArray().Should().Equal(6);
        t.Window.Focused.Should().Be(t.Table.List.RowOf(6));

        t.Window.DoubleClick(t.Cell(3, 3)).Draw().Type("x");
        t.Window.Click(t.Above).Draw();
        t[3].Sum.Should().Be(50);
        t.Table.EditedCell.Should().BeNull();
        t.Ended[^1].Should().Be(new TableCellEdit<int>(3, "sum", false, "Enter a number"));
        t.Window.Focused.Should().Be(t.Above);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_press_on_another_row_chooses_it_though_keeping_sorts_the_rows_anew(bool virtualRows) => TestWindow.Run(() =>
    {
        using var t = Show(virtualRows);
        var sorted = Memo<IReadOnlyList<PeopleTable.Person>>(() => [.. t.People.Value.OrderBy(static p => p.Sum)]);
        t.Window.DoubleClick(t.Cell(3, 3)).Draw().Type("50");
        bool once = false;
        var owner = Reactive.Root(o =>
        {
            Effect(() =>
            {
                if (t.People.Value.Any(static p => p.Id == 3 && p.Sum == 50) && !once)
                {
                    once = true;
                    t.People.Value = sorted.Value;
                }
            });
            return o;
        });
        t.Window.Click(t.Cell(6, 1)).Draw();
        once.Should().BeTrue();
        t.Table.Selection.ToImmutableArray().Should().Equal(6);
        t.Window.Draw().Focused.Should().Be(t.Table.List.RowOf(6));
        owner.Dispose();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Tab_keeps_and_goes_on_to_the_next_cell_that_can_be_edited(bool virtualRows) => TestWindow.Run(() =>
    {
        using var t = Show(virtualRows);
        t.Window.DoubleClick(t.Cell(3, 1)).Draw().Type("Ann").Tab().Draw();
        t[3].Name.Should().Be("Ann");
        t.Table.EditedCell.Should().Be(At(3, "sum"));
        t.Field!.Value.Should().Be("3");
        t.Window.Focused.Should().Be(t.Field!.Node);
        t.Field!.Node.WindowBounds().Box.X.Should().Be(t.Cell(3, 3).WindowBounds().Box.X);
        t.Window.Tab().Draw();
        t.Table.EditedCell.Should().Be(At(4, "name"));
        t.Window.Tab().Draw();
        t.Table.EditedCell.Should().Be(At(5, "name"), "row 4's sum can't be edited");
        t.Window.Tab(backward: true).Draw().Tab(backward: true).Draw();
        t.Table.EditedCell.Should().Be(At(3, "sum"));
        t.Window.Focused.Should().Be(t.Field!.Node);
        t.Window.Key(Key.Escape).Draw();
        t.Window.Focused.Should().Be(t.Cell(3, 3));
        t.Ended.Should().HaveCount(6);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Tab_goes_on_past_the_rows_in_view_and_ends_at_the_last(bool virtualRows) => TestWindow.Run(() =>
    {
        using var t = Show(virtualRows);
        t.Table.BeginEdit(9, "sum").Should().BeTrue();
        t.Window.Draw();
        for (int i = 10; i < 16; i++)
        {
            t.Window.Tab().Draw();
            t.Table.EditedCell.Should().Be(At(i, "name"));
            t.Window.Focused.Should().Be(t.Field!.Node);
            t.Field!.Value.Should().Be($"Person {i}");
            t.Field!.Node.IsShowing().Should().BeTrue();
            t.Window.Tab().Draw();
            t.Table.EditedCell.Should().Be(At(i, "sum"));
        }

        t.Window.Key(Key.Escape).Draw();
        t.Table.BeginEdit(100, "sum");
        t.Window.Draw().Draw().Tab().Draw();
        t.Table.EditedCell.Should().BeNull();
        t.Window.Focused.Should().Be(t.Table.List.RowOf(100), "the app began it, not the keys on the cell");
    });

    [Theory]
    [InlineData(false, "77")]
    [InlineData(true, "77")]
    [InlineData(true, "x")]
    public void An_editor_whose_row_scrolls_away_closes_and_never_shows_on_another(bool virtualRows, string typed) => TestWindow.Run(() =>
    {
        using var t = Show(virtualRows);
        t.Window.DoubleClick(t.Cell(3, 3)).Draw().Type(typed);
        float at = t.Field!.Node.WindowBounds().Box.Y;
        t.Window.Wheel(new Point(5, 100), 20).Draw();
        t.Table.EditedCell.Should().Be(At(3, "sum"));
        t.Field!.Node.WindowBounds().Box.Y.Should().BeApproximately(at - 20, 0.1f);
        t.Window.Wheel(new Point(5, 100), 300).Draw();
        t.Table.EditedCell.Should().BeNull();
        t.Field.Should().BeNull();
        t[3].Sum.Should().Be(typed == "x" ? 3 : 77);
        t.Ended.Should().Equal(new TableCellEdit<int>(3, "sum", typed != "x", typed == "x" ? "Enter a number" : null));
        float top = t.Table.List.RowOf(20).WindowPosition.Y;
        t.Window.Draw().Draw();
        t.Table.List.RowOf(20).WindowPosition.Y.Should().Be(top, "focus coming back scrolls nothing");
        t.Window.Key(Key.Down).Draw();
        t.Table.List.IsFocused(4).Should().BeTrue();
        t.Window.Focused.Should().Be(t.Table.List.RowOf(4));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_edit_ends_with_its_row_and_with_its_column(bool virtualRows) => TestWindow.Run(() =>
    {
        using var t = Show(virtualRows);
        t.Table.Editable("note", id => new TableCellEditor(TextField("note").Label("Editor"), static () => null));
        t.Table.BeginEdit(3, "sum");
        t.Window.Draw().Type("77");
        t.People.Value = [.. t.People.Value.Where(static p => p.Id != 3)];
        t.Window.Draw().Draw();
        t.Table.EditedCell.Should().BeNull();
        t.Field.Should().BeNull();
        t.Ended.Should().Equal(new TableCellEdit<int>(3, "sum", false, null));
        t.Table.List.TryGetKey(t.Window.Focused, out int on).Should().BeTrue();
        on.Should().Be(4);

        t.Table.BeginEdit(5, "note").Should().BeTrue();
        t.Window.Draw();
        t.NoteHidden.Value = true;
        t.Window.Draw().Draw();
        t.Table.EditedCell.Should().BeNull();
        t.Window.Focused.Should().Be(t.Table.List.RowOf(5));
        t.Table.BeginEdit(5, "note").Should().BeFalse();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_app_begins_one_edit_at_a_time(bool virtualRows) => TestWindow.Run(() =>
    {
        using var t = Show(virtualRows);
        t.Window.Click(t.Above);
        t.Table.BeginEdit(70, "name").Should().BeTrue();
        t.Window.Draw().Draw();
        t.Window.Focused.Should().Be(t.Field!.Node);
        t.Field!.Value.Should().Be("Person 70");
        t.Field!.Node.WindowBounds().Box.Y.Should().BeLessThan(t.Cell(70, 1).WindowBounds().Box.Bottom);
        t.Window.Type("!");
        t.Table.BeginEdit(70, "name").Should().BeTrue();
        t.Built.Should().Be(1);
        t.Table.BeginEdit(69, "sum").Should().BeTrue();
        t.Window.Draw();
        t[70].Name.Should().Be("!");
        t.Window.QueryAll(Role.TextField, "Editor").Should().HaveCount(1);
        t.Window.Type("x");
        t.Table.BeginEdit(70, "name").Should().BeFalse();
        t.Table.EditedCell.Should().Be(At(69, "sum"));
        t.Table.CancelEdit();
        t.Window.Draw();
        t.Table.EditedCell.Should().BeNull();
        t.Window.Focused.Should().Be(t.Table.List.RowOf(69));
        t.Table.BeginEdit(90, "name").Should().BeFalse();
        t.Table.BeginEdit(4, "sum").Should().BeFalse();
        t.Table.BeginEdit(5, "box").Should().BeFalse();
        t.Table.CommitEdit().Should().BeFalse();
    });

    [Fact]
    public void The_lists_keys_are_the_editors_while_it_edits() => TestWindow.Run(() =>
    {
        using var t = Show();
        t.Window.DoubleClick(t.Cell(3, 1)).Draw();
        foreach (var key in new[] { Key.Up, Key.Down, Key.PageDown, Key.Home, Key.Left, Key.Right, Key.Space })
        {
            t.Window.Key(key);
        }

        t.Window.Key(Key.A, Modifiers.Control);
        t.Table.EditedCell.Should().Be(At(3, "name"));
        t.Window.Focused.Should().Be(t.Field!.Node);
        t.Table.Selection.ToImmutableArray().Should().Equal(3);
        t.Table.List.IsFocused(3).Should().BeTrue();
    });
}
