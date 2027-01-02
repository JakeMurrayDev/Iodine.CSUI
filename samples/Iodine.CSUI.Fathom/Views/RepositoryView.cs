using Iodine.CSUI.Skins.Mac;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Fathom;

sealed record ShowPage(Page Page);
sealed record FindCommit;
sealed record ReadAgain;
sealed record CommitStaged;
sealed record StageChosen;
sealed record UnstageChosen;
sealed record DiscardChosen;
sealed record CopyHash;

/// <summary>A place the sidebar leads to, or a heading over some.</summary>
sealed record Place(string Key, string Title, PlaceKind Kind, IReadOnlyList<Place>? Children = null);

enum PlaceKind : byte
{
    Heading,
    Changes,
    History,
    Branch,
    Remote,
    Tag,
}

/// <summary>A window's content: the sidebar with the repository's names, and the history or the changes beside it.</summary>
sealed class RepositoryView
{
    readonly Workspace _workspace;
    readonly Signal<float> _sidebar = Signal(210f), _table = Signal(330f), _commitFiles = Signal(340f), _changedFiles = Signal(320f), _unstaged = Signal(260f);
    readonly Tree<Place, string> _tree;
    Node _search;

    public RepositoryView(Workspace workspace)
    {
        _workspace = workspace;
        var places = Memo(() => PlacesOf(workspace.State.Value));
        var items = new TreeCollection<Place, string>(() => places.Value, static p => p.Children, static p => p.Key, static p => p.Title);
        items.Expanded.Add("branches");
        items.Expanded.Add("remotes");
        _tree = new Tree<Place, string>(items, workspace.Place);
    }

    public static Keymap Keys() => new Keymap()
        .Bind("secondary-1", new ShowPage(Page.Changes))
        .Bind("secondary-2", new ShowPage(Page.History))
        .Bind("secondary-f", new FindCommit())
        .Bind("secondary-r", new ReadAgain())
        .Bind("secondary-enter", new CommitStaged())
        .Bind("secondary-shift-s", new StageChosen())
        .Bind("secondary-shift-u", new UnstageChosen())
        .Bind("secondary-backspace", new DiscardChosen())
        .Bind("secondary-shift-c", new CopyHash());

    /// <summary>Builds what the window shows.</summary>
    /// <param name="window">The window, for its title bar, or <see langword="null"/> in a test.</param>
    public Node Build(PlatformWindow? window = null)
    {
        var changes = _workspace.Changes;
        var history = _workspace.History;
        history.Follow();
        changes.Follow();
        // what is said stays while the alert goes away
        var trouble = Signal(false);
        var said = Signal("");
        Effect(() =>
        {
            if (_workspace.Problem.Value is { } problem)
            {
                said.Value = problem;
            }

            trouble.Value = _workspace.Problem.Value is not null;
        });
        Effect(() =>
        {
            if (!trouble.Value)
            {
                _workspace.Problem.Value = null;
            }
        });

        var content = Div().Flex1().MinH(0).FlexCol().Bg(static t => t.Background).Children(
            Bar(),
            Div().Flex1().MinH(0).FlexCol().Hidden(() => _workspace.Page != Page.History).Child(HistoryView.Build(_workspace, _table, _commitFiles)),
            Div().Flex1().MinH(0).FlexCol().Hidden(() => _workspace.Page != Page.Changes).Child(ChangesView.Build(_workspace, _changedFiles, _unstaged)));
        return Mac.Root(Div().SizeFull().FlexCol())
            .OnAction<ShowPage>(to => _workspace.Show(to.Page))
            .OnAction<FindCommit>(_ => Find())
            .OnAction<ReadAgain>(_ => _workspace.Refresh())
            .OnAction<CommitStaged>(_ => changes.Commit(), () => changes.CanCommit)
            .OnAction<StageChosen>(_ => changes.StageChosen(), () => changes.Unstaged.AllChosen.Count > 0)
            .OnAction<UnstageChosen>(_ => changes.UnstageChosen(), () => changes.Staged.AllChosen.Count > 0)
            .OnAction<DiscardChosen>(_ => changes.AskToDiscard(), () => changes.CanDiscardChosen)
            .OnAction<CopyHash>(_ => _workspace.Copy(history.Selected), () => history.Selected is not null)
            .Children(
                Mac.SplitView(
                    Div().Flex1().MinH(0).FlexCol().Bg(static t => t.Surface).Children(
                        Mac.TitleBar(window),
                        Mac.Sidebar(_tree, Item, static p => Icon(p.Kind)).Flex1().H(Length.Auto).MinH(0).Pt(0).Bg(Rgba.Transparent).Label("Repository")),
                    content,
                    _sidebar, 150, 420, "Sidebar's width", leastOther: Math.Max(ChangesView.LeastWidth, HistoryView.LeastWidth)),
                Mac.Alert(trouble, "Git couldn't do that", () => said.Value, [new MacAlertButton("OK", MacButtonRole.Default)]),
                Mac.Alert(changes.Asking, "Discard the changes?", () => What(changes.Discarding),
                [
                    new MacAlertButton("Discard", MacButtonRole.Destructive, changes.Discard),
                    new MacAlertButton("Cancel", MacButtonRole.Cancel),
                ]));
    }

    static string What(IReadOnlyList<FileChange> files) => files.Count == 1
        ? $"What was changed in {files[0].Name} and isn't staged will be lost. This can't be undone."
        : $"What was changed in {files.Count:N0} files and isn't staged will be lost. This can't be undone.";

    Node Bar()
    {
        var bar = new Toolbar();
        var history = _workspace.History;
        return Mac.Toolbar(
            bar,
            Div().FlexCol().MinW(0).Children(
                Text(_workspace.Repository.Name).SemiBold().TextSize(15).Truncate(),
                Look.Line(() => Where(_workspace)).TextSize(11).TextColor(static t => t.TextMuted)),
            Div().Flex1(),
            Div().Size(16).FlexNone().Child(Mac.Spinner(MacControlSize.Small, "Reading").Hidden(() => !history.Reading.Value && !history.Searching.Value)),
            Mac.ToolbarButton(bar, Icons.Refresh, "Read Again", _workspace.Refresh),
            _search = Mac.SearchField(history.Query, "Search Commits").W(220).Hidden(() => _workspace.Page != Page.History));
    }

    static string Where(Workspace workspace)
    {
        if (!workspace.Opened.Value)
        {
            return "Reading…";
        }

        string place = workspace.State.Value switch
        {
            { Branch: { } branch } => branch,
            { Head: { } head } => "at " + head[..8],
            _ => "no commits yet",
        };
        if (workspace.Page == Page.Changes)
        {
            int changed = workspace.Changes.Count;
            return $"{place} · {(changed == 0 ? "no changes" : changed == 1 ? "1 file changed" : $"{changed:N0} files changed")}";
        }

        var history = workspace.History;
        return history.Query.Value.Trim().Length > 0
            ? $"{place} · {history.Rows.Count:N0} of {history.Read:N0} commits"
            : $"{place} · {history.Read:N0} commits";
    }

    void Find()
    {
        _workspace.Show(Page.History);
        _search.Focus();
    }

    // ---- the sidebar ----

    static IReadOnlyList<Place> PlacesOf(RepositoryState state)
    {
        List<Place> places = [new(Workspace.ChangesKey, "Changes", PlaceKind.Changes), new(Workspace.HistoryKey, "History", PlaceKind.History)];
        void Add(string key, string title, PlaceKind kind, RefKind of)
        {
            Place[] found = [.. state.Refs.Where(r => r.Kind == of).Select(r => new Place(r.FullName, r.Name, kind))];
            if (found.Length > 0)
            {
                places.Add(new Place(key, title, PlaceKind.Heading, found));
            }
        }

        Add("branches", "Branches", PlaceKind.Branch, RefKind.Branch);
        Add("remotes", "Remotes", PlaceKind.Remote, RefKind.Remote);
        Add("tags", "Tags", PlaceKind.Tag, RefKind.Tag);
        return places;
    }

    static SvgDocument? Icon(PlaceKind kind) => kind switch
    {
        PlaceKind.Changes => Icons.Changes,
        PlaceKind.History => Icons.History,
        PlaceKind.Branch => Icons.Branch,
        PlaceKind.Remote => Icons.Remote,
        PlaceKind.Tag => Icons.Tag,
        _ => null,
    };

    Node Item(VirtualRow<Place> row)
    {
        bool Current() => row.Item is { Kind: PlaceKind.Branch } p && p.Title == _workspace.State.Value.Branch;
        return Div().Flex1().MinW(0).FlexRow().ItemsCenter().Gap(6).Children(
            Look.Line(() => row.Item.Title).Flex1(),
            Text("✓").FlexNone().Label("Checked out").Hidden(() => !Current()),
            Text(b => b.Append(_workspace.Changes.Count, "N0")).FlexNone().TextSize(11).Opacity(0.7f)
                .Hidden(() => row.Item.Kind != PlaceKind.Changes || _workspace.Changes.Count == 0));
    }
}
