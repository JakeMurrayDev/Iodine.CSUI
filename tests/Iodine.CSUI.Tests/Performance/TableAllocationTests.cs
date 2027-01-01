using Iodine.CSUI;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// A table of 10,000 rows allocates nothing on a key, a wheel's step or a move of the pointer once warm: as it was before it had check
/// boxes, columns that hide and editing, and with all of them on.
/// </summary>
[Collection(AllocationBudgets.Name)]
public sealed class TableAllocationTests
{
    const int Rows = 10_000;

    sealed record Payment(int Id, string Payee, string Category, int Amount);

    static readonly Payment[] Payments = [.. Enumerable.Range(0, Rows).Select(static i => new Payment(i, $"Shop {i}", i % 2 == 0 ? "Food" : "Fuel", i))];

    static TestWindow Build(bool features, out Table<int> table)
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        var rows = new ListCollection<Payment, int>(static () => Payments, static p => p.Id, static p => p.Payee);
        var made = table = new Table<int>(rows, new SelectionModel<int>(SelectionMode.Multiple));
        return new TestWindow(() => Win.Root(Div().SizeFull().FlexCol().Child(Win.Table(made, () => rows.Items, static p => p.Id, Columns(features),
            !features ? new WinTableOptions<Payment>() : new WinTableOptions<Payment>
            {
                Label = "Payments",
                SelectionBoxes = true,
                Empty = static () => Text("No payments"),
            }).W(features ? 500 : 700).H(400))));
    }

    static ReadOnlySpan<WinRowColumn<Payment>> Columns(bool features)
    {
        Func<VirtualRow<Payment>, Node> payee = static r => Text(() => r.Item.Payee), category = static r => Text(() => r.Item.Category),
            amount = static r => Text(t => t.Append(r.Item.Amount));
        if (!features)
        {
            return new WinRowColumn<Payment>[] { new("Payee", payee, 200, Fills: true), new("Category", category, 200), new("Amount", amount, 200) };
        }

        return new WinRowColumn<Payment>[]
        {
            new("Payee", payee, 200, "payee", Fills: true),
            new("Category", category, 200) { ShowsFrom = 400, Editor = static p => new TableCellEditor(Win.TextBox(Signal(p.Category)), static () => null) },
            new("Amount", amount, 200, "amount") { Align = Alignment.End, Hidden = static () => false, Header = static () => Text("Amount") },
        };
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Arrow_keys_allocate_nothing(bool features) => TestWindow.Run(() =>
    {
        using var w = Build(features, out var table);
        w.Click(table.List.RowOf(1));
        w.CheckAllocations(i => w.Key(i % 1000 < 500 ? Key.Down : Key.Up), steps: 1000);
        w.CheckAllocations(i => w.Key(i % 2 == 0 ? Key.PageDown : Key.PageUp, i % 6 < 3 ? Modifiers.None : Modifiers.Control), steps: 200);
        w.CheckAllocations(i => w.Key(i % 2 == 0 ? Key.Right : Key.Left), steps: 200);
        w.Key(Key.Right);
        table.FocusedCell.Should().NotBeNull();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Scrolling_allocates_nothing(bool features) => TestWindow.Run(() =>
    {
        using var w = Build(features, out var table);
        var view = table.List.RowOf(1).Parent;
        w.CheckAllocations(i => view.ScrollOffset = new Point(view.ScrollOffset.X, i % 400 * 97), steps: 400);
        w.CheckAllocations(i => view.ScrollOffset = new Point(i % 40, 500), steps: 200);
        (view.ContentSize.Width > view.Layout.Width).Should().Be(features);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Hovering_allocates_nothing(bool features) => TestWindow.Run(() =>
    {
        using var w = Build(features, out _);
        w.CheckAllocations(i => w.Hover(new Point(8 + i * 7 % 480, 40 + i * 11 % 340)), steps: 300);
    });

    [Fact]
    public void Turning_a_row_over_by_its_box_allocates_nothing() => TestWindow.Run(() =>
    {
        using var w = Build(features: true, out var table);
        Node a = table.List.RowOf(1).FirstChild.FirstChild, b = table.List.RowOf(3).FirstChild.FirstChild;
        w.CheckAllocations(i => w.Click(i % 2 == 0 ? a : b), steps: 200);
        w.CheckAllocations(_ => w.Key(Key.Space), steps: 200);
    });
}
