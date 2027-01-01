using System.Runtime.InteropServices;

using Iodine.CSUI.Purser.Model;
using Iodine.CSUI.Skins.Windows;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Purser.Views;

/// <summary>The transactions: what narrows them, the table with its bulk actions, and the one chosen beside it.</summary>
sealed class LedgerPage
{
    readonly PurserApp _app;
    readonly Memo<IReadOnlyList<Transaction>> _visible;
    readonly Memo<(decimal In, decimal Out)> _sums;
    readonly List<Transaction> _found = [];
    readonly TransactionOrder _order = new();
    readonly ListCollection<string, string> _categories = new(static () => Categories.All, static c => c, static c => c);
    readonly Menu<string> _categorize;
    readonly Signal<float> _inspector = Signal(320f);

    /// <summary>The search box. It is made before the page is, as the shortcut to it can come first.</summary>
    readonly Node _search;

    public LedgerPage(PurserApp app)
    {
        _app = app;
        Filter = new Filter(app.Today);
        _search = Win.SearchBox(Filter.Search, "Search transactions").WFull();
        _visible = Memo<IReadOnlyList<Transaction>>(() =>
        {
            _found.Clear();
            Filter.Of(app.Book.All, _found);
            CollectionsMarshal.AsSpan(_found).Sort(_order.By(Sort.Value));
            return [.. _found];
        });
        _sums = Memo(() =>
        {
            var (money, spent) = (0m, 0m);
            var shown = _visible.Value;
            for (int i = 0; i < shown.Count; i++)
            {
                _ = shown[i].Amount > 0 ? money += shown[i].Amount : spent -= shown[i].Amount;
            }

            return (money, spent);
        });
        Rows = new ListCollection<Transaction, int>(() => _visible.Value, static t => t.Id, static t => t.Payee);
        Chosen = Rows.Selected(Selection);
        Table = new Table<int>(Rows, Selection, Sort)
        {
            OnEditEnd = edit =>
            {
                if (edit.Problem is { } why)
                {
                    _app.Say($"The {edit.Column} wasn’t changed", why, "warning");
                }
            },
        };
        _categorize = new Menu<string>(_categories) { OnAction = (category, _) => Categorize(category) };
    }

    public Filter Filter { get; }

    public Signal<SortDescriptor?> Sort { get; } = Signal<SortDescriptor?>(new SortDescriptor("date", SortDirection.Descending));

    public SelectionModel<int> Selection { get; } = new(SelectionMode.Multiple);

    public ListCollection<Transaction, int> Rows { get; }

    public Table<int> Table { get; }

    /// <summary>The transactions shown, in order.</summary>
    public IReadOnlyList<Transaction> Visible => _visible.Value;

    /// <summary>The transactions chosen that show, which are what the bulk actions act on.</summary>
    public SelectedItems<Transaction, int> Chosen { get; }

    public Node Build() => Div().FlexRow().Flex1().MinH(0).Children(
        new FilterPane(Filter).Build(_search),
        Win.Splitter(Div().FlexCol().Children(Bar(), TableView()), new Inspector(_app, this).Build(),
            _inspector, 260, 520, "Details’ width", sizesSecond: true, leastOther: 440).Flex1());

    /// <summary>Moves focus to the search box, once the page shows.</summary>
    public void Find() => _search.Focus();

    /// <summary>Chooses one transaction and scrolls to it.</summary>
    /// <returns>Whether it shows, rather than being filtered out.</returns>
    public bool Reveal(int id)
    {
        var byCode = new ChangeDetails(ChangeReason.ImperativeAction);
        Selection.Replace(id, ref byCode);
        Table.List.SetCurrent(id);
        return Rows.IndexOf(id) >= 0;
    }

    public void DeleteChosen()
    {
        var gone = Chosen.ToImmutableArray();
        if (gone.Length > 0 && _app.Book.Delete(gone.Length == 1 ? $"{gone[0].Payee} deleted" : $"{gone.Length:N0} transactions deleted", gone))
        {
            _app.Changed();
        }
    }

    void Categorize(string category)
    {
        var plain = Chosen.ToImmutableArray().RemoveAll(static t => t.IsSplit);
        int split = Chosen.Count - plain.Length;
        string what = plain.Length == 1 ? $"{plain[0].Payee} is now {category}" : $"{plain.Length:N0} transactions are now {category}";
        if (_app.Book.Edit(what, plain.Select(t => t with { Category = category })))
        {
            _app.Changed(split == 0 ? null : $"{split:N0} split between categories left as they were");
        }
        else if (plain.IsEmpty)
        {
            _app.Say("Nothing changed", "What is selected is split between categories already.", "warning");
        }
    }

    /// <summary>The line over the table: what shows, or what can be done to what is chosen.</summary>
    Node Bar() => Div().FlexRow().ItemsCenter().MinH(52).FlexNone().Ps(16).Pe(12).BorderB(1).BorderColor(static t => t.Border)
        .Show(() => Chosen.Count > 0, BulkBar, Summary);

    Node Summary() => Div().FlexRow().FlexWrap().ItemsCenter().Flex1().Gap(16).Children(
        Text(text => text.Append($"{_visible.Value.Count:N0} {(_visible.Value.Count == 1 ? "transaction" : "transactions")}")).SemiBold().Live(),
        Look.Muted(Text(text => text.Append("In ").Plain(_sums.Value.In))),
        Look.Muted(Text(text => text.Append("Out ").Plain(_sums.Value.Out))));

    Node BulkBar()
    {
        var tools = new Toolbar();
        return Div().FlexRow().FlexWrap().ItemsCenter().Flex1().Gap(12).Py(8).Children(
            Text(text => text.Append($"{Chosen.Count:N0} selected")).SemiBold().Live(),
            Look.Muted(Text(text => text.Signed(Total()))).NoWrap().Truncate().Flex1().MinW(0),
            tools.Root(Div().FlexRow().FlexWrap().ItemsCenter().Gap(8).Label("Selected transactions")).Children(
                Win.DropDownButton("Categorize", _categorize, () => [.. Categories.All.Select(c => Win.MenuFlyoutItem(_categorize, c))]),
                tools.Button(Win.Button("Export", icon: Look.Save)).OnClick(_ => _app.Export(Chosen.ToImmutableArray())),
                tools.Button(Win.Button("Delete", icon: Look.Bin)).OnClick(_ => FromBar(DeleteChosen)),
                tools.Button(Win.Button("Clear", WinButtonStyle.Subtle)).OnClick(_ => FromBar(ClearChosen))));
    }

    /// <summary>What the transactions chosen come to.</summary>
    public decimal Total()
    {
        decimal total = 0;
        for (int i = 0; i < Chosen.Count; i++)
        {
            total += Chosen[i].Amount;
        }

        return total;
    }

    /// <summary>Does something that takes this bar away, and goes back to the table.</summary>
    void FromBar(Action act)
    {
        act();
        Table.List.Focus();
    }

    void ClearChosen()
    {
        var byCode = new ChangeDetails(ChangeReason.ClearPress);
        Selection.Clear(ref byCode);
    }

    /// <remarks>The details show the memo and the category too, so those columns go first where the table is narrow.</remarks>
    Node TableView() => Win.Table(Table, () => _visible.Value, static t => t.Id,
    [
        new("Date", static row => Text(text => text.Day(row.Item.Date)).NoWrap(), 104, "date"),
        new("Payee", static row => Text(() => row.Item.Payee).NoWrap().Truncate(), 60, "payee", Fills: true),
        new("Category", static row => Look.Muted(Text(text => _ = row.Item.IsSplit ? text.Append($"Split in {row.Item.Splits.Count}") : text.Append(row.Item.Category))).NoWrap().Truncate(), 132, "category")
        {
            ShowsFrom = 470, Editor = EditCategory, CanEdit = static t => !t.IsSplit,
        },
        new("Memo", static row => Look.Muted(Text(() => row.Item.Memo)).NoWrap().Truncate(), 60, "memo", Fills: true) { ShowsFrom = 600, Editor = EditMemo },
        new("Amount", static row => Look.Tinted(Text(text => text.Signed(row.Item.Amount)), () => row.Item.Amount), 108, "amount")
        {
            Align = Alignment.End, Editor = EditAmount, CanEdit = static t => !t.IsSplit,
        },
    ], new WinTableOptions<Transaction>
    {
        Label = "Transactions", SelectionBoxes = true, Empty = Nothing, RowName = static (text, t) => text.Append(t.Payee).Append(", ").Day(t.Date).Append(", ").Signed(t.Amount),
    }).Flex1().MinH(0).Me(8).KeyContext("ledger").OnAction<Edit.Delete>(_ => DeleteChosen());

    Node Nothing() => Div().FlexCol().ItemsCenter().Gap(12).Children(
        Win.TextBlock("No transactions match", WinTextStyle.BodyStrong),
        Win.Button("Clear the filters").OnClick(_ => Filter.Clear()));

    TableCellEditor EditCategory(Transaction t)
    {
        var draft = Signal(t.Category);
        return new TableCellEditor(Win.EditableComboBox(_categories, draft, "Category"), () => Keep(t.Id, "category", now => now with { Category = Categories.Named(draft.Peek())! }))
        {
            MinWidth = 180, Problem = () => Categories.Named(draft.Value) is null ? $"There is no category “{draft.Value.Trim()}”" : null,
        };
    }

    TableCellEditor EditMemo(Transaction t)
    {
        var draft = Signal(t.Memo);
        return new TableCellEditor(Win.TextBox(draft).Label("Memo"), () => Keep(t.Id, "memo", now => now with { Memo = draft.Peek().Trim() }))
        {
            MinWidth = 180, Problem = () => draft.Value.Length > Categories.LongestMemo ? $"Use {Categories.LongestMemo} characters at most" : null,
        };
    }

    TableCellEditor EditAmount(Transaction t)
    {
        var draft = Signal<decimal?>(t.Amount);
        var amount = Money.Field(draft);
        return new TableCellEditor(Win.NumberBox(amount).Label("Amount"), () => Keep(t.Id, "amount", now => now with { Amount = draft.Peek()!.Value }))
        {
            MinWidth = 180, Problem = () => Money.Problem(amount),
        };
    }

    string? Keep(int id, string what, Func<Transaction, Transaction> changed)
    {
        if (_app.Book.ById.TryGet(id, out var t) && _app.Book.Edit($"{t.Payee}: {what} changed", changed(t)))
        {
            _app.Changed();
        }

        return null;
    }
}
