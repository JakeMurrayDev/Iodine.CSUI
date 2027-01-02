using System.Collections.Immutable;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tracker;

public sealed record NewIssue;
public sealed record SaveIssue;
public sealed record OpenInWindow;
public sealed record ShowView(TrackerView View);
public sealed record FocusFilter;

public enum TrackerView : byte { Inbox, Board }

/// <summary>A window showing one issue, as the host made it: the app asks it to come forward or to close.</summary>
public interface IIssueWindow
{
    void Focus();

    void Close();
}

/// <summary>
/// The tracker's main window: the inbox of every issue, sorted, filtered and selected by keys or pointer, beside the
/// issue chosen; a board of the current cycle; and what keeps unsaved work from being lost: drafts per issue, a
/// question before closing over them, and saves that can be cancelled while they are under way.
/// </summary>
/// <remarks>
/// The host gives it what only the host can do: close the app, and open an issue in a window of its own. The real app
/// opens platform windows; a test opens test windows on the same thread.
/// </remarks>
public sealed partial class TrackerApp : IDisposable
{
    readonly Action _close;
    readonly Func<TrackerApp, int, IIssueWindow>? _open;
    readonly Dictionary<int, IIssueWindow> _windows = [];
    readonly Dictionary<int, CancellationTokenSource> _saves = [];
    readonly HashSet<Action> _captures = [];
    readonly Signal<ImmutableHashSet<int>> _elsewhere = new(ImmutableHashSet<int>.Empty);
    readonly Signal<int> _closingOver = new(0);
    readonly Signal<string> _status = new("");
    readonly AlertDialog _confirmClose;
    readonly AlertDialog _confirmDelete;
    readonly Dialog _newIssue;
    ImmutableArray<int> _deleting = [];

    public TrackerApp(IRenderHost host, IssueStore store, Action close, Func<TrackerApp, int, IIssueWindow>? openWindow = null)
        : this(root => SignalWindow.Mount(host, root), store, close, openWindow)
    {
    }

    /// <param name="show">Shows what the function given to it builds, in a window or a host of the caller's.</param>
    /// <param name="store">The issues.</param>
    /// <param name="close">Ends the app.</param>
    /// <param name="openWindow">Opens an issue in a window of its own, if the host can.</param>
    public TrackerApp(Func<Func<Node>, SignalWindow> show, IssueStore store, Action close, Func<TrackerApp, int, IIssueWindow>? openWindow)
    {
        Store = store;
        _close = close;
        _open = openWindow;
        _confirmClose = new AlertDialog();
        _confirmDelete = new AlertDialog();
        _newIssue = new Dialog();
        Selection = new SelectionModel<int>(SelectionMode.Multiple);
        Window = show(Root);
        Window.Keymap = Keys(new Keymap())
            .Bind("secondary-n", new NewIssue())
            .Bind("secondary-shift-o", new OpenInWindow())
            .Bind("secondary-1", new ShowView(TrackerView.Inbox))
            .Bind("secondary-2", new ShowView(TrackerView.Board))
            .Bind("secondary-f", new FocusFilter())
            .Bind("secondary-c", new Edit.Copy())
            .Bind("secondary-v", new Edit.Paste());
    }

    /// <summary>The keys every window of the app shares.</summary>
    public static Keymap Keys(Keymap keymap) => keymap.Bind("secondary-s", new SaveIssue());

    public IssueStore Store { get; }

    public DraftSet Drafts { get; } = new();

    public SignalWindow Window { get; }

    public SelectionModel<int> Selection { get; }

    public Signal<TrackerView> View { get; } = new(TrackerView.Inbox);

    public Signal<string> Filter { get; } = new("");

    public Signal<SortBy> Sort { get; } = new(SortBy.Updated);

    public Signal<IssueStatus?> StatusFilter { get; } = new(null);

    /// <summary>Gets the id of the issue whose title is being renamed in its row, or 0.</summary>
    public Signal<int> Renaming { get; } = new(0);

    /// <summary>Gets whether the app has closed: every window, and the host told to end.</summary>
    public bool Closed { get; private set; }

    /// <summary>Gets the ids of the issues open in windows of their own.</summary>
    public ImmutableHashSet<int> Elsewhere => _elsewhere.Value;

    /// <summary>Gets the issue the detail shows: the one selected, if only one is.</summary>
    public int Shown => Selection.Count == 1 && Selection.TryGetFirst(out int id) ? id : 0;

    public void Dispose()
    {
        foreach (var cancel in _saves.Values)
        {
            cancel.Cancel();
        }

        Window.Dispose();
    }

    // ---- saving, and not losing what isn't saved ----

    /// <summary>Lets an editor report what only it knows (its formats) before the app reads the drafts.</summary>
    public IDisposable OnCapture(Action capture)
    {
        _captures.Add(capture);
        return new Registration(() => _captures.Remove(capture));
    }

    void Capture()
    {
        foreach (var capture in _captures.ToArray())
        {
            capture();
        }
    }

    /// <summary>Saves an issue's draft, after the store's latency; false if there was nothing to save or the save was cancelled.</summary>
    public async Task<bool> Save(int id)
    {
        Capture();
        var draft = Drafts.Find(id);
        if (draft is null || draft.Saving.Peek() || !draft.PeekDirty())
        {
            return false;
        }

        var issue = draft.ToIssue();
        var cancel = new CancellationTokenSource();
        _saves[id] = cancel;
        draft.Saving.Value = true;
        _status.Value = $"Saving {issue.Key}…";
        try
        {
            await Store.PutAsync(issue, cancel.Token);
            draft.Saved(issue);
            _status.Value = $"Saved {issue.Key}";
            return true;
        }
        catch (OperationCanceledException)
        {
            _status.Value = $"Didn't save {issue.Key}: cancelled";
            return false;
        }
        finally
        {
            _saves.Remove(id);
            draft.Saving.Value = false;
            cancel.Dispose();
        }
    }

    void SaveShown()
    {
        if (Shown != 0)
        {
            SaveLater(Shown);
        }
    }

    /// <summary>Starts saving an issue's draft, for handlers that don't wait for it.</summary>
    public void SaveLater(int id) => _ = Save(id);

    /// <summary>Cancels a save under way: nothing is written, and the draft keeps its changes.</summary>
    public void CancelSave(int id)
    {
        if (_saves.TryGetValue(id, out var cancel))
        {
            cancel.Cancel();
        }
    }

    /// <summary>Puts an issue's draft back to the issue as saved.</summary>
    public void Revert(int id)
    {
        CancelSave(id);
        Drafts.Find(id)?.Reset();
        _status.Value = "";
    }

    /// <summary>
    /// The user asked to close the main window or quit. With nothing unsaved the app closes; otherwise it asks, and
    /// its answer saves, discards or cancels, which keeps the app open with every draft as it was.
    /// </summary>
    public void RequestClose()
    {
        if (Closed || _confirmClose.Open)
        {
            return;
        }

        Capture();
        var dirty = Drafts.Dirty();
        if (dirty.Count == 0)
        {
            Finish();
            return;
        }

        _closingOver.Value = dirty.Count;
        _confirmClose.Show();
    }

    /// <summary>Gets whether the app is asking whether to save before closing.</summary>
    public bool AskingToClose => _confirmClose.Open;

    /// <summary>Gets whether the app is asking whether to delete.</summary>
    public bool AskingToDelete => _confirmDelete.Open;

    async Task SaveAllAndClose()
    {
        _confirmClose.Hide();
        foreach (var draft in Drafts.Dirty())
        {
            if (!await Save(draft.Id))
            {
                return;
            }
        }

        Finish();
    }

    void DiscardAndClose()
    {
        _confirmClose.Hide();
        Finish();
    }

    void Finish()
    {
        Closed = true;
        foreach (var cancel in _saves.Values)
        {
            cancel.Cancel();
        }

        foreach (var window in _windows.Values.ToArray())
        {
            window.Close();
        }

        _close();
    }

    // ---- windows of their own ----

    /// <summary>Opens an issue in a window of its own, or brings that window forward.</summary>
    public void OpenWindow(int id)
    {
        if (_open is null || Store.Peek(id) is null)
        {
            return;
        }

        if (_windows.TryGetValue(id, out var open))
        {
            open.Focus();
            return;
        }

        _windows[id] = _open(this, id);
        _elsewhere.Value = _elsewhere.Peek().Add(id);
    }

    /// <summary>Closes an issue's own window, if it has one: its draft stays.</summary>
    public void CloseWindowOf(int id)
    {
        if (_windows.TryGetValue(id, out var window))
        {
            window.Close();
        }
    }

    /// <summary>The host's word that an issue's window has closed: the main window shows the issue again, draft and all.</summary>
    public void WindowClosed(int id)
    {
        _windows.Remove(id);
        _elsewhere.Value = _elsewhere.Peek().Remove(id);
    }

    // ---- the window ----

    Node Root()
    {
        _visible = MakeVisible();
        Effect(() =>
        {
            int shown = Shown;
            var elsewhere = _elsewhere.Value;
            Untrack(() => Drafts.DropClean(id => id == shown || elsewhere.Contains(id) || id == Renaming.Peek()));
        });

        return Div().SizeFull().FlexCol().Bg(static t => t.Background).TextColor(static t => t.Text).TextSm()
            .OnAction<NewIssue>(_ => _newIssue.Show())
            .OnAction<SaveIssue>(_ => SaveShown())
            .OnAction<OpenInWindow>(_ => OpenWindow(Shown))
            .OnAction<ShowView>(a => View.Value = a.View)
            .OnAction<FocusFilter>(_ => _filterField.Focus())
            .Children(
                Header(),
                Div().Flex1().MinH(0).Flex().Show(() => View.Value == TrackerView.Inbox, Inbox, Board),
                StatusBar(),
                NewIssueDialog(),
                DeleteDialog(),
                CloseDialog());
    }

    Node _filterField;

    Node Header()
    {
        _filterField = Look.Field(TextField(Filter, "Filter by title, key or label")).W(260).Role(Role.SearchBox).Label("Filter");
        return Div().Flex().FlexWrap().ItemsCenter().GapX(12).GapY(8).FlexNone().Px(16).Py(10).BorderB(1).BorderColor(static t => t.Border).Role(Role.Toolbar).Label("Tracker")
            .Children(
                Text("Tracker").TextLg().SemiBold(),
                Look.Segmented("View", View, [TrackerView.Inbox, TrackerView.Board], static v => v == TrackerView.Inbox ? "Inbox" : "Board"),
                _filterField,
                Look.Segmented<IssueStatus?>("Status", StatusFilter, [null, .. Names.Statuses], static s => s is { } v ? Names.Of(v) : "All"),
                Look.Segmented("Sort", Sort, [SortBy.Updated, SortBy.Priority, SortBy.Title, SortBy.Key], Names.Of),
                Div().Flex1(),
                Look.Primary("New issue", () => _newIssue.Show()));
    }

    Node StatusBar() =>
        Div().Flex().ItemsCenter().Gap(16).Px(16).MinH(28).BorderT(1).BorderColor(static t => t.Border).TextXs().Role(Role.Status).Live()
            .Children(
                Look.Muted(Text(b => b.Append(Visible.Value.Count.ToString("N0")).Append(" of ").Append(Store.Live.ToString("N0")).Append(" issues"))),
                Look.Muted(Text(() => Selection.Count > 1 ? $"{Selection.Count} selected" : "")),
                Text(() => _status.Value),
                Div().Flex1(),
                Look.Muted(Text(() => Drafts.CountDirty() is var n and > 0 ? $"{n} unsaved" : "All saved")));

    Node CloseDialog() => _confirmClose.Portal(() => Div().Children(
        _confirmClose.Backdrop(Look.Backdrop(Div())),
        _confirmClose.Viewport(Look.Centered(Div()).Child(_confirmClose.Popup(Look.DialogBox(Div()).Children(
            _confirmClose.Title(Text(() => _closingOver.Value == 1 ? "Save the issue you changed before closing?" : $"Save the {_closingOver.Value} issues you changed before closing?").SemiBold()),
            _confirmClose.Description(Look.Muted(Text("Changes you don't save are lost."))),
            Div().Flex().Gap(8).JustifyEnd().Children(
                Look.Button("Don't Save", DiscardAndClose),
                _confirmClose.Close(Look.ButtonBox(Div()).Focusable().Label("Cancel").Child(Text("Cancel"))),
                Look.Primary("Save", () => _ = SaveAllAndClose()))))))));

    Node DeleteDialog() => _confirmDelete.Portal(() => Div().Children(
        _confirmDelete.Backdrop(Look.Backdrop(Div())),
        _confirmDelete.Viewport(Look.Centered(Div()).Child(_confirmDelete.Popup(Look.DialogBox(Div()).W(380).Children(
            _confirmDelete.Title(Text(() => _deleteCount.Value == 1 ? "Delete this issue?" : $"Delete {_deleteCount.Value} issues?").SemiBold()),
            _confirmDelete.Description(Look.Muted(Text("Their drafts go too. You can't undo this."))),
            Div().Flex().Gap(8).JustifyEnd().Children(
                _confirmDelete.Close(Look.ButtonBox(Div()).Focusable().Label("Cancel").Child(Text("Cancel"))),
                _confirmDelete.Close(Look.Danger(Div()).Focusable().Label("Delete").OnClick(_ => DeleteNow()).Child(Text("Delete"))))))))));

    readonly Signal<int> _deleteCount = new(0);

    /// <summary>Asks before deleting the selected issues.</summary>
    public void AskToDelete()
    {
        _deleting = Selection.ToImmutableArray();
        if (_deleting.Length == 0)
        {
            return;
        }

        _deleteCount.Value = _deleting.Length;
        _confirmDelete.Show();
    }

    void DeleteNow()
    {
        var ids = _deleting;
        _deleting = [];
        using var batch = BatchScope();
        foreach (int id in ids)
        {
            CancelSave(id);
            Drafts.Drop(id);
            if (_windows.TryGetValue(id, out var window))
            {
                window.Close();
            }
        }

        Store.Delete(ids);
        var none = new ChangeDetails(ChangeReason.None);
        Selection.Clear(ref none);
        _status.Value = ids.Length == 1 ? "Deleted 1 issue" : $"Deleted {ids.Length} issues";
    }

    sealed class Registration(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }
}
