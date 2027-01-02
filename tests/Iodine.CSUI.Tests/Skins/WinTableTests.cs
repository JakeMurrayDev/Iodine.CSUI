using Iodine.CSUI;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The Windows skin's table: its columns, its check boxes, scrolling sideways, and editing a cell in place, with a row for each item and with rows for those in view.</summary>
public sealed class WinTableTests
{
    sealed record Payment(int Id, string Payee, string Category, string Memo, int Amount)
    {
        public string Name => $"{Payee}, {Amount}";
    }

    sealed class Ledger : IDisposable
    {
        public readonly Signal<IReadOnlyList<Payment>> Payments = Signal<IReadOnlyList<Payment>>(
            [.. Enumerable.Range(1, 200).Select(static i => new Payment(i, $"Shop {i}", "Food", $"Memo {i}", i))]);
        public readonly Signal<bool> MemoHidden = Signal(false);
        public readonly Table<int> Table;
        public readonly TestWindow Window;
        public readonly Node Root;

        public Ledger(bool virtualRows, float width = 700, TextDirection direction = TextDirection.LeftToRight)
        {
            PlatformConventions.Current = PlatformConventions.Windows;
            var rows = new ListCollection<Payment, int>(() => Payments.Value, static p => p.Id, static p => p.Payee);
            var categories = new ListCollection<string, string>(static () => ["Food", "Fuel", "Rent"], static c => c, static c => c);
            Table = new Table<int>(rows, new SelectionModel<int>(SelectionMode.Multiple));
            var options = new WinTableOptions<Payment>
            {
                Label = "Payments",
                RowName = static (text, p) => text.Append(p.Name),
                SelectionBoxes = true,
                Empty = static () => Text("No payments"),
            };
            Node root = default;
            Window = new TestWindow(() => Provide(ReadingDirection, direction, () => Win.Root(Div().SizeFull().FlexCol().ItemsStart().Child(root = (virtualRows
                ? Win.Table(Table, () => rows.Items, static p => p.Id, [
                    new WinRowColumn<Payment>("Payee", static r => Text(() => r.Item.Payee), 100, "payee", Fills: true),
                    new WinRowColumn<Payment>("Category", static r => Text(() => r.Item.Category), 132) { Id = "category", ShowsFrom = 470, Editor = p => Category(p, categories) },
                    new WinRowColumn<Payment>("Memo", static r => Text(() => r.Item.Memo), 120) { Id = "memo", Hidden = () => MemoHidden.Value, Header = static () => Div().Size(10) },
                    new WinRowColumn<Payment>("Amount", static r => Text(() => $"{r.Item.Amount}"), 108, "amount")
                        { Align = Alignment.End, Editor = Amount, CanEdit = static p => p.Id != 4 },
                ], options)
                : Win.Table(Table, rows, [
                    new WinColumn<Payment>("Payee", static p => Text(p.Payee), 100, "payee", Fills: true),
                    new WinColumn<Payment>("Category", static p => Text(p.Category), 132) { Id = "category", ShowsFrom = 470, Editor = p => Category(p, categories) },
                    new WinColumn<Payment>("Memo", static p => Text(p.Memo), 120) { Id = "memo", Hidden = () => MemoHidden.Value, Header = static () => Div().Size(10) },
                    new WinColumn<Payment>("Amount", static p => Text($"{p.Amount}"), 108, "amount")
                        { Align = Alignment.End, Editor = Amount, CanEdit = static p => p.Id != 4 },
                ], options)).W(width).H(300)))));
            Root = root;
        }

        void Change(Payment to) => Payments.Value = [.. Payments.Peek().Select(p => p.Id == to.Id ? to : p)];

        TableCellEditor Category(Payment p, ListCollection<string, string> categories)
        {
            var draft = Signal(p.Category);
            return new TableCellEditor(Win.EditableComboBox(categories, draft, "Category"), () =>
            {
                Change(p with { Category = draft.Value });
                return null;
            }) { Problem = () => categories.IndexOf(draft.Value) < 0 ? "No such category" : null, MinWidth = 180 };
        }

        TableCellEditor Amount(Payment p)
        {
            var draft = Signal($"{p.Amount}");
            return new TableCellEditor(Win.TextBox(draft).Label("Amount"), () =>
            {
                if (!int.TryParse(draft.Value, out int amount))
                {
                    return "Enter a number";
                }

                Change(p with { Amount = amount });
                return null;
            });
        }

        public Payment this[int id] => Payments.Value.First(p => p.Id == id);

        public Node Row(int key) => Table.List.RowOf(key);

        public AccessNode Cell(int key, int at) => Window.QueryAll(Role.Cell).Concat(Window.QueryAll(Role.RowHeader))
            .Where(n => Row(key).Contains(n.Node)).OrderBy(static n => n.Bounds.X).ElementAt(at);

        public AccessNode Title(string name) => Window.Get(Role.ColumnHeader, name);

        public void Dispose() => Window.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Cells_line_up_under_their_titles_and_numbers_under_theirs_at_the_end(bool virtualRows) => TestWindow.Run(() =>
    {
        using var l = new Ledger(virtualRows);
        foreach (float scale in new[] { 1, 1.25f })
        {
            Preferences.TextScale = scale;
            l.Window.Draw().Draw();
            l.Cell(1, 1).Bounds.X.Should().Be(l.Title("Payee").Bounds.X);
            l.Cell(1, 2).Bounds.X.Should().Be(l.Title("Category").Bounds.X);
            l.Cell(1, 2).Bounds.Width.Should().Be(132 * scale).And.Be(l.Title("Category").Bounds.Width);
            (l.Cell(1, 3).Bounds.X, l.Title("Memo").Bounds.Width).Should().Be((l.Title("Memo").Bounds.X, 120 * scale));
            var (title, cell) = (l.Title("Amount").Node, l.Cell(1, 4).Node);
            title.WindowBounds().Box.Right.Should().Be(cell.WindowBounds().Box.Right);
            title.ChildNodes.Last().WindowBounds().Box.Right.Should().Be(cell.WindowBounds().Box.Right - 12).And.Be(cell.FirstChild.WindowBounds().Box.Right);
        }

        l.Window.Click(l.Title("Amount"));
        l.Table.Sort.Value.Should().Be(new SortDescriptor("amount", SortDirection.Ascending));
        var words = l.Title("Amount").Node.ChildNodes.Last().WindowBounds().Box;
        words.Right.Should().Be(l.Cell(1, 4).Node.WindowBounds().Box.Right - 12, "the mark of the sort goes before the words");
        l.Table.DirectionOf("amount").Should().Be(SortDirection.Ascending);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_column_hides_as_the_app_says_or_as_the_table_narrows(bool virtualRows) => TestWindow.Run(() =>
    {
        using var l = new Ledger(virtualRows);
        int Cells() => l.Window.QueryAll(Role.Cell).Count(n => l.Row(2).Contains(n.Node)) + 1;
        Cells().Should().Be(5);
        l.MemoHidden.Value = true;
        l.Window.Draw();
        Cells().Should().Be(4);
        l.Window.Query(Role.ColumnHeader, "Memo").Should().BeNull();
        l.Root.W(469);
        l.Window.Draw();
        l.Window.Query(Role.ColumnHeader, "Category").Should().BeNull();
        Cells().Should().Be(3);
        l.Root.W(470);
        l.Window.Draw();
        Cells().Should().Be(4);
        Preferences.TextScale = 1.5f;
        l.Window.Draw();
        Cells().Should().Be(3);
        l.Root.W(705);
        l.Window.Draw();
        Cells().Should().Be(4);
        l.Cell(2, 3).Bounds.X.Should().Be(l.Title("Amount").Bounds.X);
    });

    [Theory]
    [InlineData(false, TextDirection.LeftToRight)]
    [InlineData(true, TextDirection.LeftToRight)]
    [InlineData(true, TextDirection.RightToLeft)]
    public void Columns_that_dont_fit_scroll_sideways_with_their_header(bool virtualRows, TextDirection direction) => TestWindow.Run(() =>
    {
        using var l = new Ledger(virtualRows, width: 300, direction);
        bool rtl = direction == TextDirection.RightToLeft;
        bool InView(AccessNode n) => n.Node.WindowBounds() is var b && b.Box.X >= l.Root.WindowBounds().Box.X - 0.01f && b.Box.Right <= l.Root.WindowBounds().Box.Right + 0.01f;
        void Lined()
        {
            l.Cell(5, rtl ? 0 : 3).Node.WindowBounds().Box.X.Should().Be(l.Title("Amount").Node.WindowBounds().Box.X);
            l.Window.Get(Role.RowHeader, "Shop 5").Node.WindowBounds().Box.X.Should().Be(l.Title("Payee").Node.WindowBounds().Box.X);
        }

        Lined();
        InView(l.Title("Amount")).Should().BeFalse();
        l.Window.Wheel(l.Row(3), 0, rtl ? -500 : 500).Draw();
        InView(l.Title("Amount")).Should().BeTrue();
        InView(l.Title("Payee")).Should().BeFalse();
        Lined();
        l.Window.Wheel(l.Row(3), 40).Draw();
        Lined();
        InView(l.Title("Amount")).Should().BeTrue("scrolling down leaves it where it is sideways");
        l.Title("Payee").Node.Focus();
        l.Window.Tab(backward: true).Tab().Draw();
        l.Window.Focused.Should().Be(l.Title("Payee").Node);
        InView(l.Title("Payee")).Should().BeTrue("Tab brings a title into view");
        Lined();
        l.Table.FocusCell(5, "amount");
        l.Window.Draw().Draw();
        InView(l.Title("Amount")).Should().BeTrue();
        Lined();
        l.Window.Wheel(l.Title("Amount"), 0, rtl ? 500 : -500).Draw();
        InView(l.Title("Payee")).Should().BeTrue();
        Lined();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Check_boxes_choose_rows_and_are_named_by_them(bool virtualRows) => TestWindow.Run(() =>
    {
        using var l = new Ledger(virtualRows);
        var box = l.Window.Get(Role.CheckBox, "Shop 3, 3");
        (box.Bounds.Width, box.Bounds.Height, box.Bounds.X - l.Root.WindowBounds().Box.X).Should().Be((20, 20, 14));
        l.Cell(3, 1).Bounds.X.Should().Be(44);
        l.Window.Click(box).Click(l.Window.Get(Role.CheckBox, "Shop 5, 5"));
        l.Table.List.Selected.Should().Equal(3, 5);
        box.Node.Style.Background.Should().Be(Themes.Current.Accent);
        l.Window.Click(l.Row(7));
        l.Table.List.Selected.Should().Equal(7);
        l.Window.Get(Role.Row, "Shop 7, 7").Node.Should().Be(l.Row(7));
        l.Window.Click(l.Window.Get(Role.CheckBox, "Select all"));
        l.Table.List.Selected.All.Should().BeTrue();
        l.Payments.Value = [];
        l.Window.Draw().GetByText("No payments");
        l.Table.List.Selected.Count.Should().Be(0);
        l.Payments.Value = [new Payment(9, "Baker", "Food", "", 9)];
        l.Window.Draw().Snapshot().Should().NotContain("No payments");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Choosing_rows_with_their_boxes_restyles_them_in_place(bool virtualRows) => TestWindow.Run(() =>
    {
        using var l = new Ledger(virtualRows);
        l.Window.Click(l.Row(2)).Key(Key.Down).Advance(TimeSpan.FromMilliseconds(400));
        using var profile = l.Window.Window.StartFrameProfile();
        l.Window.Key(Key.Down);
        profile[0].LayoutPasses.Should().Be(0);
        profile[0].Outcome.Should().Be(virtualRows ? FrameOutcome.Repainted : FrameOutcome.Restyled, "a virtual list scrolls to the row, which repaints it");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_cell_is_edited_over_its_row_with_a_text_box(bool virtualRows) => TestWindow.Run(() =>
    {
        using var l = new Ledger(virtualRows);
        var cell = l.Cell(3, 4).Node.WindowBounds().Box;
        cell.Height.Should().Be(32, "a cell is as high as its row");
        l.Window.DoubleClick(new Point(cell.X + 6, cell.Y + 2)).Draw();
        l.Table.EditedCell.Should().Be(new TableCell<int>(3, "amount"));
        var field = l.Window.Get(Role.TextField, "Amount");
        field.Node.WindowBounds().Box.Should().Be(cell);
        l.Window.Type("x").Key(Key.Enter).Draw();
        var problem = l.Window.GetByText("Enter a number").Node.WindowBounds().Box;
        problem.Y.Should().BeGreaterThanOrEqualTo(cell.Bottom);
        l.Window.Get(Role.TextField, "Amount").Has(AccessStates.Invalid).Should().BeTrue();
        field.Node.WindowBounds().Box.Should().Be(cell, "the message goes under the box, which stays");
        l.Window.Key(Key.Backspace).Type("42").Key(Key.Enter).Draw();
        l[3].Amount.Should().Be(42);
        l.Window.Focused.Should().Be(l.Row(3));
        l.Window.Key(Key.F2).Draw();
        l.Table.EditedCell.Should().Be(new TableCell<int>(3, "category"));
        l.Root.W(400);
        l.Window.Draw().Draw();
        l.Table.EditedCell.Should().BeNull("its column hid");
        l.Window.Key(Key.F2).Draw();
        l.Table.EditedCell.Should().Be(new TableCell<int>(3, "amount"));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_was_entered_in_a_cell_is_kept_as_the_window_closes(bool virtualRows) => TestWindow.Run(() =>
    {
        var l = new Ledger(virtualRows);
        l.Table.BeginEdit(3, "amount").Should().BeTrue();
        l.Window.Draw().Type("42");
        l.Dispose();
        l[3].Amount.Should().Be(42);
        l.Table.EditedCell.Should().BeNull();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_cell_is_edited_with_a_combo_box_whose_list_opens_over_the_rows(bool virtualRows) => TestWindow.Run(() =>
    {
        using var l = new Ledger(virtualRows);
        l.Table.FocusCell(3, "category");
        l.Window.Key(Key.Enter).Draw();
        var field = l.Window.Focused;
        field.IsTextEditor().Should().BeTrue();
        l.Window.Key(Key.Down).Draw();
        l.Window.Click(l.Window.Get(Role.Option, "Rent")).Draw();
        l.Table.EditedCell.Should().Be(new TableCell<int>(3, "category"), "choosing from the list is part of the edit");
        l.Window.Key(Key.Enter).Draw();
        l.Table.EditedCell.Should().BeNull();
        l[3].Category.Should().Be("Rent");
        l.Table.FocusedCell.Should().Be(new TableCell<int>(3, "category"));

        l.Window.Key(Key.F2).Draw().Type("Fux").Draw().Key(Key.Enter).Draw();
        l.Table.EditProblem.Should().Be("No such category", "Enter closes the list and tries to keep what was typed");
        l.Window.Key(Key.Backspace).Type("e").Draw().Key(Key.Escape).Draw();
        l.Table.EditedCell.Should().Be(new TableCell<int>(3, "category"), "Escape closes the list first");
        l.Window.Key(Key.Enter).Draw();
        l.Table.EditedCell.Should().BeNull();
        l[3].Category.Should().Be("Fuel");

        l.Window.Key(Key.F2).Draw().Type("Rent").Draw().Tab().Draw();
        l[3].Category.Should().Be("Rent");
        l.Table.EditedCell.Should().Be(new TableCell<int>(3, "amount"));
        l.Window.Key(Key.Escape).Draw();
        l.Table.Selection.IsEmpty.Should().BeTrue();
        l.Window.Snapshot().Should().NotContain("Option");
    });
}
