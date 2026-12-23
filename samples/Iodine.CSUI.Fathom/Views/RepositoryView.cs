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
sealed record Place(string Key, string Title, PlaceKind Kind, Ref? Ref = null, IReadOnlyList<Place>? Children = null);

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
    const string ChangesKey = "changes", HistoryKey = "history";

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
        var selection = new SelectionModel<string> { OnChange = Go };
        _tree = new Tree<Place, string>(items, selection);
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
        .Bind("secondary-shift-c", new CopyHash())
        .Bind("secondary-c", new Edit.Copy());

    public Node Build()
    {
        var changes = _workspace.Changes;
        var history = _workspace.History;
        history.Follow();
        changes.Follow();
        Effect(() =>
        {
            var page = _workspace.Page.Value;
            Untrack(() => Mark(page));
        });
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
            Div().Flex1().MinH(0).FlexCol().Hidden(() => _workspace.Page.Value != Page.History).Child(HistoryView.Build(_workspace, _table, _commitFiles)),
            Div().Flex1().MinH(0).FlexCol().Hidden(() => _workspace.Page.Value != Page.Changes).Child(ChangesView.Build(_workspace, _changedFiles, _unstaged)));
        return Mac.Root(Div().SizeFull().FlexCol())
            .OnAction<ShowPage>(to => _workspace.Page.Value = to.Page)
            .OnAction<FindCommit>(_ => Find())
            .OnAction<ReadAgain>(_ => _workspace.Refresh())
            .OnAction<CommitStaged>(_ => changes.Commit())
            .OnAction<StageChosen>(_ => changes.StageChosen())
            .OnAction<UnstageChosen>(_ => changes.UnstageChosen())
            .OnAction<DiscardChosen>(_ => changes.AskToDiscard())
            .OnAction<CopyHash>(_ => _workspace.Copy(Untrack(() => history.Selected)))
            .Children(
                Mac.SplitView(
                    Div().Flex1().MinH(0).FlexCol().Bg(static t => t.Surface).Children(
                        Div().H(52).FlexNone().WindowDrag(),
                        Mac.Sidebar(_tree, Item).Flex1().H(Length.Auto).MinH(0).Pt(0).Bg(Rgba.Transparent).Label("Repository")),
                    content,
                    _sidebar, 150, 420, "Sidebar's width"),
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
                Text(_workspace.Repository.Name).SemiBold().TextSize(15).NoWrap().Truncate(),
                Look.Line(() => Where(_workspace)).TextSize(11).TextColor(static t => t.TextMuted)),
            Div().Flex1(),
            // made only while it turns: a hidden one would still wake the window
            Div().Size(16).FlexNone().Show(() => history.Reading.Value || history.Searching.Value, static () => Mac.Spinner(MacControlSize.Small, "Reading")),
            Mac.ToolbarButton(bar, Icons.Refresh, "Read Again", _workspace.Refresh),
            _search = Mac.SearchField(history.Query, "Search Commits").W(220).Hidden(() => _workspace.Page.Value != Page.History));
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
        if (workspace.Page.Value == Page.Changes)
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
        _workspace.Page.Value = Page.History;
        After(TimeSpan.Zero, () => _search.FocusFirst());
    }

    // ---- the sidebar ----

    static IReadOnlyList<Place> PlacesOf(RepositoryState state)
    {
        List<Place> places = [new(ChangesKey, "Changes", PlaceKind.Changes), new(HistoryKey, "History", PlaceKind.History)];
        void Add(string key, string title, PlaceKind kind, RefKind of)
        {
            Place[] found = [.. state.Refs.Where(r => r.Kind == of).Select(r => new Place(r.FullName, r.Name, kind, r))];
            if (found.Length > 0)
            {
                places.Add(new Place(key, title, PlaceKind.Heading, null, found));
            }
        }

        Add("branches", "Branches", PlaceKind.Branch, RefKind.Branch);
        Add("remotes", "Remotes", PlaceKind.Remote, RefKind.Remote);
        Add("tags", "Tags", PlaceKind.Tag, RefKind.Tag);
        return places;
    }

    Node Item(VirtualRow<Place> row)
    {
        Node Icon(SvgDocument icon, PlaceKind kind) => Svg(icon).Size(16).FlexNone().Hidden(() => row.Item.Kind != kind);
        bool Current() => row.Item is { Kind: PlaceKind.Branch } p && p.Title == _workspace.State.Value.Branch;
        return Div().Flex1().MinW(0).FlexRow().ItemsCenter().Gap(6).Children(
            Icon(Icons.Changes, PlaceKind.Changes),
            Icon(Icons.History, PlaceKind.History),
            Icon(Icons.Branch, PlaceKind.Branch),
            Icon(Icons.Remote, PlaceKind.Remote),
            Icon(Icons.Tag, PlaceKind.Tag),
            Look.Line(() => row.Item.Title).Flex1(),
            Text("✓").FlexNone().Label("Checked out").Hidden(() => !Current()),
            Text(b => b.Append(_workspace.Changes.Count, "N0")).FlexNone().TextSize(11).Opacity(0.7f)
                .Hidden(() => row.Item.Kind != PlaceKind.Changes || _workspace.Changes.Count == 0));
    }

    /// <summary>Follows what is chosen in the sidebar. A heading can't be.</summary>
    void Go(ReadOnlySpan<string> keys, ref ChangeDetails details)
    {
        if (details.Reason == ChangeReason.None || keys.Length == 0)
        {
            return;
        }

        int i = _tree.Items.IndexOf(keys[0]);
        if (i < 0 || _tree.Items.ItemAt(i) is not { Kind: not PlaceKind.Heading } place)
        {
            details.Cancel();
            return;
        }

        _workspace.Page.Value = place.Kind == PlaceKind.Changes ? Page.Changes : Page.History;
        if (place.Ref is { } name)
        {
            _workspace.History.GoTo(name.Hash);
        }
    }

    /// <summary>Marks the page shown, unless a name on it is chosen.</summary>
    void Mark(Page page)
    {
        bool onChanges = _tree.Selection.IsSelected(ChangesKey);
        if (page == Page.Changes ? !onChanges : onChanges || _tree.Selection.IsEmpty)
        {
            var details = new ChangeDetails(ChangeReason.None);
            _tree.Selection.Set([page == Page.Changes ? ChangesKey : HistoryKey], ref details);
        }
    }
}
