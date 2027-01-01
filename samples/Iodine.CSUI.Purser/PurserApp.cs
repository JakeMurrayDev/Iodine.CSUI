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

/// <summary>Closes what is open over the page, and changes nothing.</summary>
sealed record Leave;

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
    readonly Dictionary<Page, Node> _tabs = [];

    /// <param name="book">The accounts.</param>
    /// <param name="today">The day it is.</param>
    /// <param name="choosePath">Asks where to save a file of that name, and gives null when nowhere.</param>
    public PurserApp(Book book, DateOnly today, Func<string, Task<string?>> choosePath)
    {
        (Book, Today, _choosePath) = (book, today, choosePath);
        _ledger = new LedgerPage(this);
        _quickEntry = new QuickEntryDialog(this);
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
        .Bind("secondary-z", new Edit.Undo())
        .Bind("secondary-y", new Edit.Redo())
        .Bind("secondary-shift-z", new Edit.Redo())
        .Bind("delete", new Edit.Delete(), "ledger")
        // a key bound goes before a node's own: a combo box uses up an Escape to clear its text, and a list to clear its selection
        .Bind("escape", new Leave(), CellEditor.Context)
        .Bind("escape", new Leave(), FilterPane.TagsContext);

    /// <summary>Builds the window's content.</summary>
    /// <param name="titleBar">The window's title bar, or null for none.</param>
    public Node Build(Func<Node>? titleBar = null)
    {
        var root = Win.Root(Div().FlexCol());
        if (titleBar is not null)
        {
            root.Child(titleBar());
        }

        return root.Children(Pages(), _quickEntry.Build(), Toaster.Build(Toasts))
            .OnAction<QuickEntry>(_ => _quickEntry.Show())
            .OnAction<FindTransaction>(_ =>
            {
                GoTo(Purser.Page.Transactions);
                _ledger.Find();
            })
            .OnAction<ShowPage>(to => GoTo(to.Page))
            .OnAction<Edit.Undo>(_ => Undo())
            .OnAction<Edit.Redo>(_ => Redo());
    }

    /// <summary>Goes to a page other than by a press on its tab, and gives focus to the tab.</summary>
    /// <remarks>Otherwise focus would stay in the page left: a node keeps it when it is hidden, and what is typed still goes there.</remarks>
    public void GoTo(Page page)
    {
        if (Page.Peek() != page)
        {
            Page.Value = page;
            _tabs[page].Focus();
        }
    }

    /// <summary>The pages under their tabs. They are kept while another shows, with all they hold.</summary>
    /// <remarks>
    /// The skin's <c>SelectorBar</c> over pages gives a page no height to fill, and no room beside the tabs. A page kept stays
    /// in the layout for the frame after another is chosen, pushing that one down, so each is also hidden here at once.
    /// </remarks>
    Node Pages()
    {
        var tabs = new Tabs<Page>(Page);
        var body = Div().FlexCol().Flex1().MinH(0);
        foreach (var (page, build) in new (Page, Func<Node>)[]
        {
            (Purser.Page.Overview, () => new OverviewPage(this).Build()),
            (Purser.Page.Transactions, _ledger.Build),
            (Purser.Page.Holdings, () => new HoldingsPage(Book).Build()),
            (Purser.Page.Rules, () => new RulesPage(this).Build()),
        })
        {
            tabs.Panel(body, page, () => Div().FlexCol().Flex1().MinH(0).Hidden(() => Page.Value != page).Child(build()), keepMounted: true);
        }

        return tabs.Root(Div().FlexCol().Flex1().MinH(0)).Children(
            Div().FlexRow().ItemsCenter().FlexNone().Px(12).Py(6).Gap(12).BorderB(1).BorderColor(static t => t.Border).Children(
                tabs.List(Div().FlexRow().Flex1().Label("Pages")).Children([.. Enum.GetValues<Page>().Select(p => _tabs[p] = tabs.Tab(TabLook(p), p))]),
                Win.ToolTip(_quickEntry.Trigger(Win.Button("New transaction", WinButtonStyle.Accent, icon: Look.Plus)), "Ctrl+N")),
            body);
    }

    Node TabLook(Page page) => Div().FlexCol().ItemsCenter().MinH(36).Px(12).Pt(9).Pb(4).Gap(4).Rounded(4)
        .Hover(static s => s.Bg(static t => t.SurfaceRaised))
        .Children(Text(page.ToString()).NoWrap(), Div().W(18).H(3).Rounded(1.5f).Bg(static t => t.Accent).Opacity(() => Page.Value == page ? 1 : 0));

    /// <summary>Shows a message that goes away by itself.</summary>
    public void Say(string title, string? more = null, string type = "success") => Toasts.Add(new ToastOptions { Title = title, Description = more ?? "", Type = type });

    /// <summary>Says what was just done to the book, with a way to undo it.</summary>
    public void Changed(string? more = null)
    {
        if (Book.LastChange is { } change)
        {
            Toasts.Add(new ToastOptions { Id = LastChange, Title = change.What, Description = more ?? "", Type = "success", Action = new ToastAction("Undo", Undo) });
        }
    }

    public void Add(Transaction made)
    {
        Book.Add(made);
        Changed(_ledger.Reveal(made.Id) ? null : "The ledger’s filters hide it");
    }

    void Undo()
    {
        if (Book.Undo() is { } change)
        {
            Toasts.Add(new ToastOptions { Id = LastChange, Title = "Undone", Description = change.What, Type = "info", Action = new ToastAction("Redo", Redo) });
        }
    }

    void Redo()
    {
        if (Book.Redo() is not null)
        {
            Changed();
        }
    }

    /// <summary>Saves transactions as a table other programs read, where the person chooses.</summary>
    public async void Export(IReadOnlyList<Transaction> chosen)
    {
        if (await _choosePath("Transactions.csv") is not { } path)
        {
            return;
        }

        string many = chosen.Count == 1 ? "1 transaction" : $"{chosen.Count:N0} transactions";
        try
        {
            await Toasts.Promise(Background(() => Write(path, Csv(chosen))), new ToastPromiseOptions<string>
            {
                Loading = $"Exporting {many}",
                Success = file => new ToastOptions { Title = $"{many} exported", Description = file },
                Error = static e => new ToastOptions { Title = "The export failed", Description = e.Message, Type = "error" },
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // the message says so
        }
    }

    /// <remarks>A toast follows a task only for a value, so this gives the file's name.</remarks>
    static string Write(string path, string text)
    {
        File.WriteAllText(path, text);
        return Path.GetFileName(path);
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
