using System.Globalization;

using Iodine.CSUI.Purser.Model;
using Iodine.CSUI.Skins.Windows;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Purser.Views;

/// <summary>The transactions: what narrows them, the table with its bulk actions, and the one chosen beside it.</summary>
sealed class LedgerPage
{
    const float RowHeight = 36, BoxWidth = 42;

    readonly PurserApp _app;
    readonly Memo<IReadOnlyList<Transaction>> _visible;
    readonly Memo<IReadOnlyList<Transaction>> _chosen;
    readonly CellEditor _editor;
    readonly Menu<string> _categorize;
    readonly Signal<float> _inspector = Signal(320f);
    Node _search, _table;

    /// <summary>Whether the press being handled came down on a row's check box.</summary>
    bool _onBox;

    public LedgerPage(PurserApp app)
    {
        _app = app;
        Filter = new Filter(app.Today);
        _visible = Memo<IReadOnlyList<Transaction>>(() => Sorted(Filter.Of(app.Book.All), Sort.Value));
        Rows = new ListCollection<Transaction, int>(() => _visible.Value, static t => t.Id, static t => t.Payee);
        Selection = new SelectionModel<int>(SelectionMode.Multiple)
        {
            // a press on a check box is the box's own, unless Shift or Ctrl makes it the list's
            OnChange = (_, ref details) =>
            {
                if (_onBox && details.Reason == ChangeReason.ItemPress)
                {
                    details.Cancel();
                }
            },
        };
        _chosen = Memo<IReadOnlyList<Transaction>>(() =>
        {
            // the selection keeps the keys of rows that were filtered out or deleted, which no action should reach
            var found = new List<Transaction>();
            foreach (int id in Selection.ToImmutableArray())
            {
                if (Rows.TryGet(id, out var t))
                {
                    found.Add(t);
                }
            }

            return found;
        });
        Table = new Table<int>(Rows, Selection, Sort);
        _editor = new CellEditor(app, id => Table.List.RowOf(id));
        _categorize = new Menu<string>(new ListCollection<string, string>(static () => Categories.All, static c => c, static c => c))
        {
            OnAction = (category, _) => Categorize(category),
        };
    }

    public Filter Filter { get; }

    public Signal<SortDescriptor?> Sort { get; } = Signal<SortDescriptor?>(new SortDescriptor("date", SortDirection.Descending));

    public SelectionModel<int> Selection { get; }

    public ListCollection<Transaction, int> Rows { get; }

    public Table<int> Table { get; }

    /// <summary>The transactions shown, in order.</summary>
    public IReadOnlyList<Transaction> Visible => _visible.Value;

    /// <summary>The transactions chosen that show, which are what the bulk actions act on.</summary>
    public IReadOnlyList<Transaction> Chosen => _chosen.Value;

    public Node Build() => Div().FlexRow().Flex1().MinH(0).Children(
        new FilterPane(Filter).Build(out _search),
        Div().FlexCol().Flex1().MinW(440).Children(Bar(), TableView(), _editor.Build()),
        Look.Splitter("Details’ width", _inspector, 260, 520),
        new Inspector(_app, this).Build().W(() => _inspector.Value).MinW(240).FlexShrink(1));

    /// <summary>Moves focus to the search field.</summary>
    public void Find() => _search.FocusFirst();

    /// <summary>Chooses one transaction and scrolls to it.</summary>
    /// <returns>Whether it shows, rather than being filtered out.</returns>
    public bool Reveal(int id)
    {
        var byCode = new ChangeDetails(ChangeReason.ImperativeAction);
        Selection.Replace(id, ref byCode);
        int at = Rows.IndexOf(id);
        if (at >= 0)
        {
            Table.Layout?.ScrollToIndex(at);
        }

        return at >= 0;
    }

    public void DeleteChosen()
    {
        var gone = Chosen;
        if (gone.Count > 0)
        {
            _app.Book.Delete(gone.Count == 1 ? $"{gone[0].Payee} deleted" : $"{gone.Count:N0} transactions deleted", gone);
            _app.Changed();
        }
    }

    void Categorize(string category)
    {
        var (split, plain) = (Chosen.Count(static t => t.IsSplit), Chosen.Where(static t => !t.IsSplit).ToList());
        string what = plain.Count == 1 ? $"{plain[0].Payee} is now {category}" : $"{plain.Count:N0} transactions are now {category}";
        if (plain.Count > 0)
        {
            _app.Book.Edit(what, plain.Select(t => t with { Category = category }));
            _app.Changed(split == 0 ? null : $"{split:N0} split between categories left as they were");
        }
        else if (split > 0)
        {
            _app.Say("Nothing changed", "What is selected is split between categories already.", "warning");
        }
    }

    static IReadOnlyList<Transaction> Sorted(IEnumerable<Transaction> found, SortDescriptor? sort)
    {
        IOrderedEnumerable<Transaction> ordered = sort?.Column switch
        {
            "payee" => By(static t => t.Payee, StringComparer.OrdinalIgnoreCase),
            "category" => By(static t => t.Category, StringComparer.OrdinalIgnoreCase),
            "memo" => By(static t => t.Memo, StringComparer.OrdinalIgnoreCase),
            "amount" => By(static t => t.Amount, Comparer<decimal>.Default),
            _ => By(static t => t.Date, Comparer<DateOnly>.Default),
        };
        return [.. ordered.ThenByDescending(static t => t.Date).ThenByDescending(static t => t.Id)];

        IOrderedEnumerable<Transaction> By<TKey>(Func<Transaction, TKey> key, IComparer<TKey> order) =>
            sort?.Direction == SortDirection.Descending ? found.OrderByDescending(key, order) : found.OrderBy(key, order);
    }

    /// <summary>The line over the table: what shows, or what can be done to what is chosen.</summary>
    Node Bar() => Div().FlexRow().ItemsCenter().MinH(52).FlexNone().Ps(16).Pe(12).BorderB(1).BorderColor(static t => t.Border)
        .Show(() => _chosen.Value.Count > 0, BulkBar, Summary);

    Node Summary() => Div().FlexRow().FlexWrap().ItemsCenter().Flex1().Gap(16).Children(
        Text(() => _visible.Value.Count == 1 ? "1 transaction" : $"{_visible.Value.Count:N0} transactions").SemiBold().Live(),
        Look.Muted(Text(() => $"In {Money.Plain(_visible.Value.Where(static t => t.Amount > 0).Sum(static t => t.Amount))}")),
        Look.Muted(Text(() => $"Out {Money.Plain(-_visible.Value.Where(static t => t.Amount < 0).Sum(static t => t.Amount))}")));

    Node BulkBar()
    {
        var tools = new Toolbar();
        return Div().FlexRow().FlexWrap().ItemsCenter().Flex1().Gap(12).Py(8).Children(
            Text(() => $"{_chosen.Value.Count:N0} selected").SemiBold().Live(),
            Look.Muted(Text(() => Money.Signed(_chosen.Value.Sum(static t => t.Amount))).NoWrap().Truncate()).Flex1().MinW(0),
            tools.Root(Div().FlexRow().FlexWrap().ItemsCenter().Gap(8).Label("Selected transactions")).Children(
                Win.DropDownButton("Categorize", _categorize, () => [.. Categories.All.Select(c => Win.MenuFlyoutItem(_categorize, c))]),
                tools.Button(Win.Button("Export", icon: Look.Save)).OnClick(_ => _app.Export(Chosen)),
                tools.Button(Win.Button("Delete", icon: Look.Bin)).OnClick(_ => FromBar(DeleteChosen)),
                tools.Button(Win.Button("Clear", WinButtonStyle.Subtle)).OnClick(_ => FromBar(ClearChosen))));
    }

    /// <summary>Does something that takes this bar away, and gives focus to the row where the first one chosen was.</summary>
    void FromBar(Action act)
    {
        int at = Rows.IndexOf(Chosen[0].Id);
        act();
        if (Rows.Count > 0)
        {
            // the first makes it the list's current row, which the second gives the keyboard to. A row scrolled out of sight isn't
            // made until the next frame, and the table passes focus on to it then
            int key = Rows.KeyAt(Math.Min(at, Rows.Count - 1));
            Table.List.SetCurrent(key);
            var row = Table.List.RowOf(key);
            (row.IsAlive ? row : _table).Focus();
        }
    }

    void ClearChosen()
    {
        var byCode = new ChangeDetails(ChangeReason.ClearPress);
        Selection.Clear(ref byCode);
    }

    /// <remarks>
    /// The skin's own table takes titles that are text and nothing else, so it can't hold a check box for every row or a title
    /// over the end of a column of numbers, and a cell it makes can't hear keys. This is the headless table under it.
    /// </remarks>
    Node TableView()
    {
        var rows = VirtualList(() => _visible.Value, RowHeight, Row);
        Table.Layout = rows;
        Node body = rows;
        _table = Div().Flex1().MinH(0).Me(8).FlexCol().OverflowHidden().Label("Transactions").KeyContext("ledger").OnMouseDown(_ => _onBox = false);
        return Table.Root(_table)
            .OnAction<Edit.Delete>(_ => DeleteChosen())
            .Children(Header(), Div().FlexCol().Flex1().MinH(0).Child(body.Flex1()).Show(() => _visible.Value.Count == 0, Nothing));
    }

    /// <summary>
    /// Whether the table has room for its memos, and then for its categories, as large as the person's text is. The details
    /// show both, so they go first.
    /// </summary>
    bool FitsMemo => Fits(600);

    bool FitsCategory => Fits(470);

    bool Fits(float width) => _table.BoundsIn().Width >= width * Preferences.TextSizeOf(14) / 14;

    Node Nothing() => Div().Absolute().Start(0).End(0).Top(0).Bottom(0).FlexCol().ItemsCenter().JustifyCenter().Gap(12).Children(
        Win.TextBlock("No transactions match", WinTextStyle.BodyStrong),
        Win.Button("Clear the filters").OnClick(_ => Filter.Clear()));

    Node Header()
    {
        bool? All() => _chosen.Value.Count == 0 ? false : _chosen.Value.Count == _visible.Value.Count ? true : null;
        return Table.Header(Div().FlexRow().ItemsCenter().MinH(34).FlexNone().Mx(4).Ps(12).Pe(8).BorderB(1).BorderColor(static t => t.Border)
            .TextSize(12).TextColor(static t => t.TextMuted)).Children(
            Table.Column(Div().W(BoxWidth).FlexNone(), "chosen").Child(Look.Box(All, static () => "Select every transaction shown").OnClick(_ => ChooseAll(All() != true))),
            Title("Date", "date", 104), Title("Payee", "payee", 0), Title("Category", "category", 132).Hidden(() => !FitsCategory), Title("Memo", "memo", 0).Hidden(() => !FitsMemo), Title("Amount", "amount", 108, end: true));
    }

    void ChooseAll(bool on)
    {
        var byBox = new ChangeDetails(ChangeReason.ItemPress);
        _onBox = false;
        _ = on ? Selection.SelectAll(Rows, ref byBox) : Selection.Clear(ref byBox);
    }

    Node Title(string name, string id, float width, bool end = false)
    {
        var title = Table.Column(Sized(Div().MinH(34).FlexRow().ItemsCenter().Gap(6), width, end), id, sortable: true)
            .Hover(static s => s.TextColor(static t => t.Text));
        return title.Children(
            Text(name).NoWrap().Truncate().MinW(0),
            Look.Icon(Look.Up, 10).Hidden(() => Table.DirectionOf(id) != SortDirection.Ascending),
            Look.Icon(Look.Down, 10).Hidden(() => Table.DirectionOf(id) != SortDirection.Descending));
    }

    /// <summary>A cell as wide as its column, which grows with the text, or one that shares what is left.</summary>
    static Node Sized(Node cell, float width, bool end)
    {
        cell.Pe(12).OverflowHidden();
        _ = width == 0 ? cell.Flex1().MinW(60) : Look.Wide(cell, width);
        return end ? cell.JustifyEnd() : cell;
    }

    Node Row(VirtualRow<Transaction> row)
    {
        var look = Div().FlexRow().ItemsCenter().MinH(RowHeight - 4).Mx(4).My(2).Ps(12).Pe(8).Rounded(4).HitOutset(4, 2)
            .Hover(static s => s.Bg(static t => t.SurfaceRaised))
            .When(NodeStates.Selected, static s => s.Bg(static t => t.Accent.WithAlpha(t.IsDark ? 0.22f : 0.12f)))
            .Label(() => Says(row.Item));
        var category = Editable(row, Cell.Category, 132, Look.Muted(Text(() => row.Item.IsSplit ? $"Split in {row.Item.Splits.Length}" : row.Item.Category))).Hidden(() => !FitsCategory);
        var amount = Editable(row, Cell.Amount, 108, Look.Tinted(Text(() => Money.Signed(row.Item.Amount)), () => row.Item.Amount));
        look.Children(
            Table.Cell(Div().W(BoxWidth).FlexNone()).Child(RowBox(row)),
            Table.RowHeader(Sized(Div().FlexRow(), 104, end: false)).Child(Text(() => row.Item.Date.ToString("d MMM yyyy", CultureInfo.InvariantCulture)).NoWrap()),
            Table.Cell(Sized(Div().FlexRow(), 0, end: false)).Child(Text(() => row.Item.Payee).NoWrap().Truncate().MinW(0)),
            category,
            Editable(row, Cell.Memo, 0, Look.Muted(Text(() => row.Item.Memo))).Hidden(() => !FitsMemo),
            amount);
        return Table.Row(look, row, static t => t.Id).OnKeyDown(k => k is { Key: Key.F2, Modifiers: Modifiers.None }
            && (FitsCategory ? Start(category, row.Item, Cell.Category) : Start(amount, row.Item, Cell.Amount)));
    }

    static string Says(Transaction t) => $"{t.Payee}, {DateRange.Day(t.Date)}, {Money.Signed(t.Amount)}";

    /// <summary>The check box at a row's start. A press on it turns its row over, and leaves the others as they are.</summary>
    Node RowBox(VirtualRow<Transaction> row) => Look.Box(() => Selection.IsSelected(row.Item.Id), () => $"Select {Says(row.Item)}")
        .OnMouseDown(e => _onBox = (e.Modifiers & (Modifiers.Shift | PlatformConventions.Current.ToggleModifier)) == 0)
        .OnClick(e =>
        {
            if ((e.Modifiers & (Modifiers.Shift | PlatformConventions.Current.ToggleModifier)) == 0)
            {
                _onBox = false;
                var byBox = new ChangeDetails(ChangeReason.ItemPress, e.Pointer, e.Modifiers);
                Selection.Toggle(row.Item.Id, ref byBox);
            }
        })
        .TabStop(false);

    /// <summary>A cell that a double click, Enter or F2 edits.</summary>
    Node Editable(VirtualRow<Transaction> row, Cell field, float width, Node text)
    {
        var cell = Table.Cell(Sized(Div().FlexRow().ItemsCenter().MinH(RowHeight - 4), width, end: field == Cell.Amount)).Child(text.NoWrap().Truncate().MinW(0));
        _editor.Over(cell);
        return cell
            .OnClick(e =>
            {
                if (e.ClickCount == 2)
                {
                    Start(cell, row.Item, field);
                }
            })
            .Focusable(false)
            .OnKeyDown(k => k is { Key: Key.F2 or Key.Enter, Modifiers: Modifiers.None } && Start(cell, row.Item, field));
    }

    bool Start(Node over, Transaction t, Cell field)
    {
        _editor.Edit(over, t, field);
        return true;
    }
}
