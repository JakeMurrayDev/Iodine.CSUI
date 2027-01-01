using System.Text;

using Iodine.CSUI.Purser.Model;
using Iodine.CSUI.Purser.Views;
using Iodine.CSUI.Skins.Windows;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Purser;

/// <summary>Opens the form for a new transaction.</summary>
sealed record QuickEntry;

/// <summary>Goes to the ledger's search field.</summary>
sealed record FindTransaction;

/// <summary>Goes to a page.</summary>
sealed record ShowPage(Page Page);

enum Page
{
    Overview,
    Transactions,
    Holdings,
    Rules,
}

/// <summary>A household's money: what there is, every transaction, what is held, and the rules that sort it.</summary>
sealed class PurserApp
{
    /// <summary>The message about the last change. Each change takes its place, as only the last can be undone from it.</summary>
    const string LastChange = "last-change";

    readonly Func<string, Task<string?>> _choosePath;
    readonly LedgerPage _ledger;
    readonly QuickEntryDialog _quickEntry;

    /// <param name="book">The accounts.</param>
    /// <param name="today">The day it is.</param>
    /// <param name="choosePath">Asks where to save a file of that name, and gives null when nowhere.</param>
    public PurserApp(Book book, DateOnly today, Func<string, Task<string?>> choosePath)
    {
        (Book, Today, _choosePath) = (book, today, choosePath);
        _ledger = new LedgerPage(this);
        _quickEntry = new QuickEntryDialog(this);
        book.Undone += name => Toasts.Add(new ToastOptions { Id = LastChange, Title = "Undone", Description = name, Type = "info", Action = new ToastAction("Redo", () => Book.History.Redo()) });
        book.Redone += _ => Changed();
    }

    public Book Book { get; }

    public DateOnly Today { get; }

    public LedgerPage Ledger => _ledger;

    public Signal<Page> Page { get; } = Signal(Purser.Page.Overview);

    public Toasts Toasts { get; } = new();

    public static Keymap Keys => new Keymap()
        .Bind("secondary-n", new QuickEntry())
        .Bind("secondary-f", new FindTransaction())
        .Bind("secondary-1", new ShowPage(Purser.Page.Overview))
        .Bind("secondary-2", new ShowPage(Purser.Page.Transactions))
        .Bind("secondary-3", new ShowPage(Purser.Page.Holdings))
        .Bind("secondary-4", new ShowPage(Purser.Page.Rules))
        .Bind("delete", new Edit.Delete(), "ledger");

    /// <summary>Builds the window's content.</summary>
    /// <param name="titleBar">The window's title bar, or null for none.</param>
    public Node Build(Func<Node>? titleBar = null)
    {
        var root = Win.Root(Div().FlexCol());
        if (titleBar is not null)
        {
            root.Child(titleBar());
        }

        return root.Children(Pages(), _quickEntry.Build(), Win.Toasts(Toasts))
            .OnAction<QuickEntry>(_ => _quickEntry.Show())
            .OnAction<FindTransaction>(_ =>
            {
                Page.Value = Purser.Page.Transactions;
                _ledger.Find();
            })
            .OnAction<ShowPage>(to => Page.Value = to.Page)
            .Undoes(Book.History);
    }

    /// <summary>The pages under their titles. Each is built as it first shows, and kept with all it holds.</summary>
    Node Pages() => Win.SelectorBar(Page,
    [
        (Purser.Page.Overview, "Overview", () => new OverviewPage(this).Build()),
        (Purser.Page.Transactions, "Transactions", _ledger.Build),
        (Purser.Page.Holdings, "Holdings", () => new HoldingsPage(Book).Build()),
        (Purser.Page.Rules, "Rules", () => new RulesPage(this).Build()),
    ], "Pages", titles => Div().FlexRow().ItemsCenter().Px(12).Py(6).Gap(12).BorderB(1).BorderColor(static t => t.Border).Children(
        titles.Flex1(),
        Win.ToolTip(Win.Button("New transaction", WinButtonStyle.Accent, icon: Look.Plus).OnClick(_ => _quickEntry.Show()), "Add a transaction", new QuickEntry()))).Flex1().MinH(0);

    /// <summary>Shows a message that goes away by itself.</summary>
    public void Say(string title, string? more = null, string type = "success") => Toasts.Add(new ToastOptions { Title = title, Description = more ?? "", Type = type });

    /// <summary>Says what was just done to the book, with a way to undo it.</summary>
    public void Changed(string? more = null)
    {
        if (Untrack(() => Book.History.LastChange) is { } change)
        {
            Toasts.Add(new ToastOptions { Id = LastChange, Title = change.Name, Description = more ?? "", Type = "success", Action = new ToastAction("Undo", () => Book.History.Undo(change)) });
        }
    }

    public void Add(Transaction made)
    {
        Book.Add(made);
        Changed(_ledger.Reveal(made.Id) ? null : "The ledger’s filters hide it");
    }

    /// <summary>Saves transactions as a table other programs read, where the person chooses.</summary>
    public async void Export(IReadOnlyList<Transaction> chosen)
    {
        string many = chosen.Count == 1 ? "1 transaction" : $"{chosen.Count:N0} transactions";
        string? path;
        try
        {
            path = await _choosePath("Transactions.csv");
        }
        catch (Exception e)
        {
            Say("The export failed", e.Message, "error");
            return;
        }

        if (path is null)
        {
            return;
        }

        try
        {
            await Toasts.Promise(Background(() => File.WriteAllText(path, Csv(chosen))), new ToastPromiseOptions
            {
                Loading = new ToastOptions { Title = $"Exporting {many}" },
                Success = new ToastOptions { Title = $"{many} exported", Description = Path.GetFileName(path) },
                Error = static e => new ToastOptions { Title = "The export failed", Description = e.Message, Type = "error" },
            });
        }
        catch (Exception)
        {
            // the message says so
        }
    }

    public static string Csv(IEnumerable<Transaction> transactions)
    {
        var text = new StringBuilder("Date,Payee,Category,Account,Amount,Memo,Tags\r\n");
        foreach (var t in transactions)
        {
            string category = t.IsSplit ? string.Join("; ", t.Splits.Select(static s => $"{s.Category} {Money.Typed(s.Amount)}")) : t.Category;
            text.AppendJoin(',', new[] { t.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), t.Payee, category, t.Account, Money.Typed(t.Amount), t.Memo, string.Join("; ", t.Tags) }.Select(Quoted)).Append("\r\n");
        }

        return text.ToString();
    }

    /// <remarks>A spreadsheet would run a cell that starts as a formula does, so text that does is led by an apostrophe.</remarks>
    static string Quoted(string cell)
    {
        if (cell.Length > 0 && cell[0] is '=' or '+' or '@' or '-' && !decimal.TryParse(cell, System.Globalization.CultureInfo.InvariantCulture, out _))
        {
            cell = "'" + cell;
        }

        return cell.AsSpan().ContainsAny(",\"\r\n") ? $"\"{cell.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : cell;
    }
}
