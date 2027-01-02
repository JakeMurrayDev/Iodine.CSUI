using Iodine.CSUI;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Bench;

static partial class SkinsBench
{
    sealed record Payment(int Id, string Payee, string Category, int Amount);

    /// <summary>A Windows table of 10,000 rows, with its columns alone and with check boxes, columns that hide, a header that is a node, and cells to edit.</summary>
    static void WindowsTables(AddRow add)
    {
        const int Count = 10_000;
        var all = Enumerable.Range(0, Count).Select(static i => new Payment(i, $"Shop {i}", i % 2 == 0 ? "Food" : "Fuel", i)).ToArray();
        foreach (bool features in new[] { false, true })
        {
            string named = features ? "a Windows table of 10,000 with check boxes, hiding and editing" : "a Windows table of 10,000";
            TestWindow.Run(() =>
            {
                PlatformConventions.Current = PlatformConventions.Windows;
                var rows = new ListCollection<Payment, int>(() => all, static p => p.Id, static p => p.Payee);
                var table = new Table<int>(rows, new SelectionModel<int>(SelectionMode.Multiple));
                var columns = PaymentColumns(features);
                using var w = new TestWindow(() => Win.Root(Div().SizeFull().FlexCol().Child(
                    Win.Table(table, () => rows.Items, static p => p.Id, columns, new WinTableOptions<Payment> { SelectionBoxes = features }).W(700).H(400))));
                int i = 0;
                var first = table.List.RowOf(1);
                var view = first.Parent;
                w.Click(first);
                add($"arrow key moves {named}", Micro.Time(() => w.Key(i++ % 1000 < 500 ? Key.Down : Key.Up), 4000), "selection and focus moved, the list scrolled as the row leaves the view, frame");
                add($"the pointer moves over {named}", Micro.Time(() => w.Hover(new Point(100, 60 + i++ % 8 * 36)), 4000), "two rows restyled, frame");
                add($"scrolling {named} by 97 px", Micro.Time(() => { view.ScrollOffset = new Point(0, i++ % 400 * 97); w.Draw(); }, 4000), "three rows given other items, frame");
                Action choose = () =>
                {
                    var details = default(ChangeDetails);
                    table.Selection.SelectAll(rows, ref details);
                    w.Draw();
                    table.Selection.Clear(ref details);
                    w.Draw();
                };
                add($"every row of {named} selected, and none", Micro.Time(choose, 100, warmup: 20), "two frames");
            });
        }

        TestWindow.Run(() =>
        {
            var rows = new ListCollection<Payment, int>(() => all, static p => p.Id, static p => p.Payee);
            var table = new Table<int>(rows, new SelectionModel<int>(SelectionMode.Multiple));
            var columns = PaymentColumns(features: true);
            using var w = new TestWindow(() => Win.Root(Div().SizeFull().FlexCol().Child(
                Win.Table(table, () => rows.Items, static p => p.Id, columns, new WinTableOptions<Payment>()).W(700).H(400))));
            w.Click(table.List.RowOf(1));
            table.FocusCell(1, "category");
            w.Draw();
            Action edit = () => w.Key(Key.Enter).Key(Key.Escape);
            add("a cell of a Windows table edited with Enter and left with Escape", Micro.Time(edit, 400, warmup: 40), "popup and text box built and removed, focus in and back", budget: 12_000);
        });
    }

    static WinRowColumn<Payment>[] PaymentColumns(bool features)
    {
        Func<VirtualRow<Payment>, Node> payee = static r => Text(() => r.Item.Payee), category = static r => Text(() => r.Item.Category),
            amount = static r => Text(t => t.Append(r.Item.Amount));
        return !features
            ? [new("Payee", payee, 200, "payee", Fills: true), new("Category", category, 200), new("Amount", amount, 100, "amount")]
            :
            [
                new("Payee", payee, 200, "payee", Fills: true),
                new("Category", category, 200) { Id = "category", ShowsFrom = 400, Editor = static p => new TableCellEditor(Win.TextBox(Signal(p.Category)), static () => null) },
                new("Amount", amount, 100, "amount") { Align = Alignment.End, Hidden = static () => false, Header = static () => Text("Amount") },
            ];
    }
}
