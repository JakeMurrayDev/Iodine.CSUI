using System.Text;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tracker;

public sealed partial class TrackerApp
{
    Memo<IReadOnlyList<Issue>> _visible;
    SelectableList<int>? _list;
    VirtualList<Issue>? _rows;
    string _renameFrom = "";

    /// <summary>Gets the issues the inbox lists: filtered, then sorted, from the store as it is now.</summary>
    /// <remarks>It belongs to the window's root, made as the window is, so every view can read it while the window lives.</remarks>
    public Memo<IReadOnlyList<Issue>> Visible => _visible;

    Memo<IReadOnlyList<Issue>> MakeVisible() => Memo<IReadOnlyList<Issue>>(() =>
    {
        _ = Store.Version;
        string filter = Filter.Value.Trim();
        var status = StatusFilter.Value;
        var sort = Sort.Value;
        var list = new List<Issue>(Store.ById.Count);
        foreach (var issue in Store.ById)
        {
            if (issue is not null && (status is null || issue.Status == status) && (filter.Length == 0 || Matches(issue, filter)))
            {
                list.Add(issue);
            }
        }

        list.Sort(Order(sort));
        return list;
    });

    /// <summary>Gets the inbox's list: its selection, focus and keys.</summary>
    public SelectableList<int> List => _list!;

    /// <summary>Gets the inbox's rows.</summary>
    public VirtualList<Issue> Rows => _rows!;

    static bool Matches(Issue issue, string filter) =>
        issue.Title.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || issue.Key.Equals(filter, StringComparison.OrdinalIgnoreCase)
        || issue.Labels.Contains(filter, StringComparer.OrdinalIgnoreCase);

    static Comparison<Issue> Order(SortBy sort) => sort switch
    {
        SortBy.Priority => static (a, b) => b.Priority != a.Priority ? b.Priority.CompareTo(a.Priority) : b.Updated != a.Updated ? b.Updated.CompareTo(a.Updated) : a.Id.CompareTo(b.Id),
        SortBy.Title => static (a, b) => string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase) is var c and not 0 ? c : a.Id.CompareTo(b.Id),
        SortBy.Key => static (a, b) => a.Id.CompareTo(b.Id),
        _ => static (a, b) => b.Updated != a.Updated ? b.Updated.CompareTo(a.Updated) : a.Id.CompareTo(b.Id),
    };

    Node Inbox()
    {
        _list = new SelectableList<int>(new ListCollection<Issue, int>(() => Visible.Value, static i => i.Id, static i => i.Title), Selection)
        {
            OnAction = StartRename,
        };
        _rows = VirtualList(() => Visible.Value, 36, Row, overscan: 6);
        _list.Layout = _rows;
        return Div().Flex1().MinH(0).Flex().Children(
            _list.Root(_rows.Node).Flex1().MinW(0).Label("Issues")
                .OnKeyDown(InboxKey)
                .OnAction<Edit.Copy>(_ => Copy())
                .OnAction<Edit.Paste>(_ => Paste())
                .Show(() => Visible.Value.Count == 0, () => Look.Muted(Text("No issue matches")).P(24)),
            Div().W(480).FlexNone().BorderL(1).BorderColor(static t => t.Border).OverflowHidden()
                .Child(Kit.Rebuild(() => (Shown, Selection.Count, _elsewhere.Value.Contains(Shown)), k => k switch
                {
                    (0, 0, _) => Look.Muted(Text($"Select an issue to see it here. Shift and {(OperatingSystem.IsMacOS() ? "⌘" : "Ctrl")} pick several.")).P(24),
                    (0, _, _) => Several(),
                    (_, _, true) => OpenElsewhere(k.Item1),
                    _ => IssueEditor.Build(this, k.Item1, standalone: false),
                })));
    }

    /// <summary>How much larger than usual text may be for a row to show its labels too: past it their room goes to the title.</summary>
    const float MostForLabels = 1.4f;

    Node Row(VirtualRow<Issue> row) => _list!.Row(
        Div().MinH(36).Px(12).Flex().ItemsCenter().Gap(10).BorderB(1).BorderColor(static t => t.Border)
            .When(NodeStates.Selected, static s => s.Bg(static t => t.Selection))
            .When(NodeStates.Highlighted, static s => s.BorderColor(static t => t.Accent))
            .Label(() => Describe(row.Item))
            .Children(
                Look.Muted(Text(() => row.Item.Key).FontMono().TextXs()).Column(78),
                Div().Flex1().MinW(0).Show(() => Renaming.Value == row.Item.Id, () => RenameField(row.Item), () => Text(() => TitleOf(row.Item)).LineClamp(1)),
                Text(() => Drafts.IsDirty(row.Item.Id) ? "●" : "").TextColor(static t => t.Accent).W(10).FlexNone(),
                Look.Muted(Text(() => string.Join(" · ", row.Item.Labels))).TextXs().LineClamp(1).Column(150).Hidden(static () => Preferences.TextScale > MostForLabels),
                Text(() => Names.Of(row.Item.Priority)).TextXs().Column(76),
                Text(() => Names.Of(row.Item.Status)).TextXs().Column(76)),
        row, static i => i.Id);

    string TitleOf(Issue issue) => Drafts.Find(issue.Id)?.Title.Value.Trim() is { Length: > 0 } title ? title : issue.Title;

    string Describe(Issue issue)
    {
        var text = new StringBuilder();
        text.Append(issue.Key).Append(", ").Append(TitleOf(issue)).Append(", ").Append(Names.Of(issue.Status)).Append(", ").Append(Names.Of(issue.Priority));
        if (Drafts.IsDirty(issue.Id))
        {
            text.Append(", not saved");
        }

        return text.ToString();
    }

    bool InboxKey(KeyDownEvent k)
    {
        var secondary = PlatformConventions.Current.ToggleModifier;
        if (k.Key == Key.F2 && k.Modifiers == Modifiers.None && List.TryGetFocused(out int id))
        {
            StartRename(id);
            return true;
        }

        if (k.Key is Key.Backspace or Key.Delete && k.Modifiers == secondary)
        {
            AskToDelete();
            return true;
        }

        return false;
    }

    /// <summary>Renames an issue in its row: Enter keeps the new title as a draft, Escape puts the old one back.</summary>
    public void StartRename(int id)
    {
        if (Store.Peek(id) is not { } issue)
        {
            return;
        }

        _renameFrom = Drafts.For(issue).Title.Peek();
        Renaming.Value = id;
    }

    Node RenameField(Issue issue)
    {
        var draft = Drafts.For(issue);
        var field = Look.Field(TextField(draft.Title)).WFull().MinH(26).Label("Title of " + issue.Key);
        After(TimeSpan.Zero, () =>
        {
            if (field.IsAlive)
            {
                field.Focus();
            }
        });
        return field.OnKeyDown(k =>
        {
            if (k.Key == Key.Enter)
            {
                EndRename(issue.Id, keep: true);
                return true;
            }

            if (k.Key == Key.Escape)
            {
                EndRename(issue.Id, keep: false);
                return true;
            }

            return false;
        }).OnFocus(focused =>
        {
            if (!focused && Renaming.Peek() == issue.Id)
            {
                Renaming.Value = 0;
            }
        });
    }

    void EndRename(int id, bool keep)
    {
        if (!keep && Drafts.Find(id) is { } draft)
        {
            draft.Title.Value = _renameFrom;
        }

        Renaming.Value = 0;
        List.SetCurrent(id);
    }

    Node Several() =>
        Div().FlexCol().Gap(12).P(20).Children(
            Text(() => $"{Selection.Count} issues selected").SemiBold(),
            Look.Muted(Text("Set their status, copy them, or delete them.")),
            Div().Flex().FlexWrap().Gap(6).Children([.. Names.Statuses.Select(s => Look.Button(Names.Of(s), () => SetStatus(Selection.ToImmutableArray(), s)))]),
            Div().Flex().Gap(6).Children(
                Look.Button("Copy", Copy),
                Look.Danger(Div()).Focusable().Label("Delete…").OnClick(_ => AskToDelete()).Child(Text("Delete…"))));

    Node OpenElsewhere(int id) =>
        Div().FlexCol().Gap(12).P(20).Children(
            Text(() => $"{Store[id]?.Key} is open in its own window").SemiBold(),
            Look.Muted(Text("Edit it there; its changes stay a draft here until saved.")),
            Look.Button("Show its window", () => OpenWindow(id)));

    /// <summary>Sets the status of several issues at once, saving each now.</summary>
    public void SetStatus(IReadOnlyList<int> ids, IssueStatus status)
    {
        var changed = new List<Issue>();
        foreach (int id in ids)
        {
            if (Store.Peek(id) is { } issue && issue.Status != status)
            {
                changed.Add(issue with { Status = status, Updated = DateTime.UtcNow.Ticks });
            }
        }

        Store.PutAll(changed);
        foreach (var issue in changed)
        {
            Rebase(issue);
        }
    }

    /// <summary>A change saved from elsewhere (the board, a bulk edit) moves a draft's base along, keeping the draft's own changes.</summary>
    void Rebase(Issue saved)
    {
        if (Drafts.Find(saved.Id) is not { } draft)
        {
            return;
        }

        var before = draft.Base;
        draft.Saved(saved);
        if (draft.Status.Peek() == before.Status)
        {
            draft.Status.Value = saved.Status;
        }
    }

    /// <summary>Puts the selected issues on the clipboard: as lines of text, and as an HTML list.</summary>
    public void Copy()
    {
        var issues = Visible.Peek().Where(i => Selection.IsSelected(i.Id)).ToList();
        if (issues.Count == 0)
        {
            return;
        }

        Window.Clipboard.Set(
            new ClipboardItem("text/plain", Encoding.UTF8.GetBytes(IssueStore.AsText(issues))),
            new ClipboardItem("text/html", Encoding.UTF8.GetBytes(IssueStore.AsHtml(issues))));
        _status.Value = issues.Count == 1 ? $"Copied {issues[0].Key}" : $"Copied {issues.Count} issues";
    }

    /// <summary>Makes an issue of each line of text on the clipboard, and selects them.</summary>
    public void Paste()
    {
        if (Window.Clipboard.GetText() is not { } text)
        {
            return;
        }

        var made = new List<Issue>();
        foreach (var line in text.Split('\n'))
        {
            string title = line.Trim();
            int tab = title.IndexOf('\t');
            if (tab >= 0 && title.StartsWith("TRK-", StringComparison.Ordinal))
            {
                title = title[(tab + 1)..].Trim();
            }

            if (title.Length == 0)
            {
                continue;
            }

            var issue = Store.New(title.Length > 120 ? title[..120] : title);
            Store.Put(issue);
            made.Add(issue);
        }

        if (made.Count == 0)
        {
            return;
        }

        var details = new ChangeDetails(ChangeReason.None);
        Selection.Set([.. made.Select(i => i.Id)], ref details);
        _status.Value = made.Count == 1 ? $"Made {made[0].Key} from the clipboard" : $"Made {made.Count} issues from the clipboard";
    }
}

/// <summary>Builds a node again whenever a key changes.</summary>
static class Kit
{
    public static Node Rebuild<T>(Func<T> key, Func<T, Node> build) where T : notnull => Div().SizeFull().For<T>(() => [key()], build);
}
