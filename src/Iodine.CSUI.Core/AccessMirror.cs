using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>What Android calls the ways a node changed (<c>CONTENT_CHANGE_TYPE_*</c>).</summary>
[Flags]
internal enum AccessChanges
{
    None = 0,

    /// <summary>What is in a live region.</summary>
    Subtree = 0x1,
    Text = 0x2,
    Description = 0x4,
    PaneTitle = 0x8,
    PaneAppeared = 0x10,
    PaneDisappeared = 0x20,
    State = 0x40,
    Error = 0x800,
    Enabled = 0x1000,
    Expanded = 0x4000,
}

/// <summary>A change that AccessKit doesn't tell Android of: which node, in which ways, and the words that go with it.</summary>
internal readonly record struct AccessChange(ulong Id, AccessChanges Ways, string? Text = null);

/// <summary>How many items a node holds, how they lie, and whether they are there to be selected: 0 for no, 1 for one of them and 2 for any number.</summary>
internal readonly record struct AccessGrid(int Rows, int Columns, bool HasLevels, int Selects);

/// <summary>Where a node is among the items it belongs to.</summary>
internal readonly record struct AccessPlace(int Row, int Column, bool IsHeader, bool IsSelected);

/// <summary>What assistive technology asks of the app, to be done on the app's thread.</summary>
internal readonly record struct AccessRequest(ulong Target)
{
    /// <summary>Gets AccessKit's action, unless another member says what to do.</summary>
    public byte Action { get; init; }

    public string? Text { get; init; }
    public double? Number { get; init; }

    /// <summary>Gets the name of the action, for one offered by name.</summary>
    public string? Name { get; init; }

    public AccessEdit? Edit { get; init; }

    /// <summary>Gets the selection asked for, for <see cref="AccessKit.ActionSetTextSelection"/>.</summary>
    public AccessKit.TextSelection Selection { get; init; }

    /// <summary>Gets a value indicating whether to leave what is open.</summary>
    public bool Escapes { get; init; }

    /// <summary>Gets a value indicating whether Android is told that the node was clicked, once the app has shown what that did.</summary>
    public bool Clicks { get; init; }
}

/// <summary>What of a text field's menu assistive technology may ask for.</summary>
internal enum AccessEdit : byte
{
    Copy,
    Cut,
    Paste,
}

/// <summary>
/// The tree as Android was last told it, kept on Android's main thread: there it is asked what shows, what is under a finger
/// and what can be done, and the app's thread isn't waited for.
/// </summary>
internal sealed class AccessMirror
{
    /// <summary>The first number for actions offered by name. Android's own are single bits, or resources of the system's.</summary>
    public const int FirstNamed = 0x0FF00001;

    readonly Dictionary<ulong, AccessFacts> _nodes = [];
    readonly Dictionary<ulong, ulong> _parents = [];
    Dictionary<ulong, string> _panes = [];

    /// <summary>What the nodes of live regions said that left as a dialog opened over them: they come back as it closes.</summary>
    readonly Dictionary<ulong, string?> _covered = [];
    float _scale = 1;

    /// <summary>Gets the id of the node with the keyboard's focus.</summary>
    public ulong Focus { get; private set; } = WindowAccessibility.RootId;

    public int Count => _nodes.Count;

    /// <summary>
    /// Gets a value indicating whether the last update changed something of a node that AccessKit has no word for, so says
    /// nothing of. Android keeps the nodes it asked for until it is told that the window changed.
    /// </summary>
    public bool ChangedUnsaid { get; private set; }

    /// <summary>Forgets the tree.</summary>
    public void Clear()
    {
        _nodes.Clear();
        _parents.Clear();
        _panes.Clear();
        _covered.Clear();
        Focus = WindowAccessibility.RootId;
    }

    public AccessFacts? Find(ulong id) => _nodes.GetValueOrDefault(id);

    public AccessFacts? ParentOf(ulong id) => _parents.TryGetValue(id, out ulong parent) ? Find(parent) : null;

    /// <summary>Takes an update in, and says what changed that AccessKit doesn't tell of.</summary>
    public List<AccessChange> Apply(AccessNews news)
    {
        var changes = new List<AccessChange>();
        bool first = _nodes.Count == 0, moved = news.IsFull;
        (Focus, _scale, ChangedUnsaid) = (news.Focus, news.Scale, false);
        List<AccessFacts> added = [];
        var there = first ? null : new HashSet<ulong>(_nodes.Keys);
        foreach (var now in news.Nodes)
        {
            ref var known = ref CollectionsMarshal.GetValueRefOrAddDefault(_nodes, now.Id, out _);
            var was = known;
            known = now;
            foreach (ulong kid in now.Kids)
            {
                _parents[kid] = now.Id;
            }

            moved |= was is null || !was.Kids.AsSpan().SequenceEqual(now.Kids);
            if (was is null)
            {
                added.Add(now);
            }
            else
            {
                ChangedUnsaid |= DiffersUnsaid(was, now);
                if (Compare(was, now) is { Ways: not AccessChanges.None } change)
                {
                    changes.Add(change);
                }
            }
        }

        if (moved)
        {
            Sweep();
        }

        for (int i = 0; i < changes.Count; i++)
        {
            if ((changes[i].Ways & (AccessChanges.Text | AccessChanges.Description | AccessChanges.State)) != 0 && LiveOf(changes[i].Id) != 0)
            {
                changes[i] = new AccessChange(changes[i].Id, AccessChanges.Subtree);
            }
        }

        foreach (var node in added)
        {
            bool saidIt = _covered.Remove(node.Id, out var said) && said == AccessWording.Read(node);
            if (!saidIt && there is not null && ParentOf(node.Id) is { } parent && there.Contains(parent.Id) && LiveOf(node.Id) != 0)
            {
                changes.Add(new AccessChange(node.Id, AccessChanges.Subtree));
            }
        }

        if (!AnyOver())
        {
            _covered.Clear();
        }

        FollowPanes(first ? null : changes);
        return changes;
    }

    static bool DiffersUnsaid(AccessFacts was, AccessFacts now) =>
        was.Is(AccessTraits.HasSelection) != now.Is(AccessTraits.HasSelection) || was.SetSize != now.SetSize || was.SetIndex != now.SetIndex
        || was.Live != now.Live || !was.Named.AsSpan().SequenceEqual(now.Named);

    static AccessChange Compare(AccessFacts was, AccessFacts now)
    {
        var ways = AccessChanges.None;
        string? text = null;
        if (AccessWording.Text(was) != AccessWording.Text(now))
        {
            ways |= AccessChanges.Text;
        }

        if (AccessWording.Label(was) != AccessWording.Label(now))
        {
            ways |= AccessChanges.Description;
            text = AccessWording.Label(now);
        }

        if (AccessWording.State(was) != AccessWording.State(now) && !now.Is(AccessTraits.HasRange))
        {
            ways |= AccessChanges.State;
        }

        if (AccessWording.Error(was) != AccessWording.Error(now) || was.Is(AccessTraits.Invalid) != now.Is(AccessTraits.Invalid))
        {
            ways |= AccessChanges.Error;
        }

        if (was.Is(AccessTraits.Disabled) != now.Is(AccessTraits.Disabled))
        {
            ways |= AccessChanges.Enabled;
        }

        const AccessTraits Open = AccessTraits.Expanded | AccessTraits.Collapsed;
        if ((was.Traits & Open) != (now.Traits & Open))
        {
            ways |= AccessChanges.Expanded;
        }

        return new AccessChange(now.Id, ways, text);
    }

    /// <summary>Whether a dialog or a menu is open.</summary>
    bool AnyOver()
    {
        foreach (var facts in _nodes.Values)
        {
            if (AccessWording.IsPane(facts.Role))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether what changes in a node is said, and how soon: as it says itself, or the nearest node around it that does.</summary>
    public byte LiveOf(ulong id)
    {
        for (var node = Find(id); node is not null; node = ParentOf(node.Id))
        {
            if (node.Live != 0)
            {
                return node.Live;
            }
        }

        return 0;
    }

    /// <summary>Forgets the nodes that are no longer in the tree.</summary>
    void Sweep()
    {
        var reached = new HashSet<ulong>();
        var next = new Stack<ulong>();
        next.Push(WindowAccessibility.RootId);
        while (next.TryPop(out ulong id))
        {
            if (Find(id) is { } facts && reached.Add(id))
            {
                foreach (ulong kid in facts.Kids)
                {
                    next.Push(kid);
                }
            }
        }

        foreach (var (id, facts) in _nodes)
        {
            if (!reached.Contains(id) && LiveOf(id) != 0)
            {
                _covered[id] = AccessWording.Read(facts);
            }
        }

        foreach (ulong id in _nodes.Keys)
        {
            if (!reached.Contains(id))
            {
                _nodes.Remove(id);
            }
        }

        foreach (var (id, parent) in _parents)
        {
            if (!reached.Contains(id) || !reached.Contains(parent))
            {
                _parents.Remove(id);
            }
        }
    }

    /// <summary>Tells of dialogs and menus that opened, closed or were given another name.</summary>
    void FollowPanes(List<AccessChange>? changes)
    {
        Dictionary<ulong, string> now = [];
        foreach (var (id, facts) in _nodes)
        {
            if (AccessWording.Pane(facts) is { } title)
            {
                now.Add(id, title);
                if (!_panes.TryGetValue(id, out var was))
                {
                    changes?.Add(new AccessChange(id, AccessChanges.PaneAppeared, title));
                }
                else if (was != title)
                {
                    changes?.Add(new AccessChange(id, AccessChanges.PaneTitle, title));
                }
            }
        }

        foreach (var (id, title) in _panes)
        {
            if (!now.ContainsKey(id))
            {
                changes?.Add(new AccessChange(WindowAccessibility.RootId, AccessChanges.PaneDisappeared, title));
            }
        }

        _panes = now;
    }

    /// <summary>The part of a node that shows, in the screen's pixels from the window's corner: what the views it is in leave of it. Empty if none does.</summary>
    public Bounds Shown(ulong id)
    {
        if (Find(id) is not { } facts)
        {
            return Bounds.Empty;
        }

        var shown = facts.Bounds;
        for (var over = ParentOf(id); over is not null; over = ParentOf(over.Id))
        {
            if (over.Is(AccessTraits.Clips) || over.Id == WindowAccessibility.RootId)
            {
                shown = shown.Intersect(over.Bounds);
            }
        }

        return shown.IsEmpty ? Bounds.Empty : Scaled(shown);
    }

    /// <summary>Where a node is, shown or not, in the screen's pixels from the window's corner.</summary>
    public Bounds BoundsOf(ulong id) => Find(id) is { } facts ? Scaled(facts.Bounds) : Bounds.Empty;

    Bounds Scaled(Bounds b) => new(b.X * _scale, b.Y * _scale, b.Width * _scale, b.Height * _scale);

    /// <summary>The node under a finger, or 0 if none is there. What is drawn over the nodes beside it is found first, wherever it is among them.</summary>
    /// <param name="at">The place, in the screen's pixels from the window's corner.</param>
    public ulong Under(Point at) => Find(WindowAccessibility.RootId) is { } root ? Under(root, new Point(at.X / _scale, at.Y / _scale)) ?? 0 : 0;

    ulong? Under(AccessFacts node, Point at)
    {
        bool inside = node.Bounds.Contains(at);
        if (!inside && node.Is(AccessTraits.Clips))
        {
            return null;
        }

        bool covered = false;
        for (int over = 1; over >= 0; over--)
        {
            for (int i = node.Kids.Length - 1; i >= 0; i--)
            {
                if (Find(node.Kids[i]) is not { } kid || (kid.Over is not null) != (over == 1))
                {
                    continue;
                }

                covered |= kid.Over is { } bar && bar.Contains(at);
                if (Under(kid, at) is { } found)
                {
                    return found;
                }
            }

            if (covered)
            {
                return 0;
            }
        }

        return inside && IsRead(node) ? node.Id : null;
    }

    /// <summary>Whether Android is given the node: AccessKit leaves out what has no role, unless it has the focus.</summary>
    public bool IsRead(AccessFacts node) => node.Role != AccessKit.RoleGenericContainer || node.Id == Focus;

    /// <summary>The nodes from the window down to one, that one included, as Android is given them.</summary>
    public List<ulong> PathTo(ulong id)
    {
        List<ulong> path = [];
        for (var node = Find(id); node is not null; node = ParentOf(node.Id))
        {
            if (IsRead(node))
            {
                path.Add(node.Id);
            }
        }

        path.Reverse();
        return path;
    }

    /// <summary>How many items a node holds, or <see langword="null"/> if it isn't a list, a table or the like.</summary>
    public AccessGrid? GridOf(AccessFacts node)
    {
        int selects = node.Is(AccessTraits.Multiselectable) ? 2 : AccessWording.IsSelection(node.Role) ? 1 : 0;
        if (AccessWording.IsTable(node.Role))
        {
            var rows = Items(node);
            int columns = 0;
            foreach (var row in rows)
            {
                columns = Math.Max(columns, row.Kids.Length);
            }

            return new AccessGrid(node.SetSize >= 0 ? node.SetSize : rows.Count, columns, false, selects);
        }

        if (!AccessWording.IsCollection(node.Role) && node.SetSize < 0)
        {
            return null;
        }

        int count = node.SetSize >= 0 ? node.SetSize : Items(node).Count;
        bool across = node.Is(AccessTraits.Horizontal) || node.Role == AccessKit.RoleTabList;
        return new AccessGrid(across ? 1 : count, across ? count : 1, node.Role == AccessKit.RoleTree, selects);
    }

    /// <summary>Where a node is in the list or table it belongs to, or <see langword="null"/> if it is an item of none.</summary>
    public AccessPlace? PlaceOf(AccessFacts node)
    {
        var row = node;
        var holder = ParentOf(node.Id);
        while (holder is not null && !AccessWording.IsCollection(holder.Role) && holder.SetSize < 0)
        {
            row = holder.Role == AccessKit.RoleRow ? holder : row;
            holder = ParentOf(holder.Id);
        }

        if (holder is null)
        {
            return null;
        }

        bool selected = node.Is(AccessTraits.Selected);
        if (AccessWording.IsTable(holder.Role))
        {
            int column = AccessWording.IsCell(node.Role) ? Array.IndexOf(row.Kids, node.Id) : -1;
            int at = row.SetIndex >= 0 ? row.SetIndex : Items(holder).IndexOf(row);
            return column < 0 || at < 0 ? null : new AccessPlace(at, column, AccessWording.IsHeader(node.Role), selected);
        }

        int index = node.SetIndex >= 0 ? node.SetIndex : holder.SetSize >= 0 ? -1 : Items(holder).IndexOf(node);
        return index < 0 ? null
            : GridOf(holder) is { Rows: 1, Columns: > 1 } ? new AccessPlace(0, index, false, selected) : new AccessPlace(index, 0, false, selected);
    }

    /// <summary>A list's items, in order: those of the groups in it too, but not those of a list in one of them. Without any that says it is one, whatever is in the list.</summary>
    List<AccessFacts> Items(AccessFacts holder)
    {
        List<AccessFacts> items = [];
        bool table = AccessWording.IsTable(holder.Role);
        Gather(holder);
        if (items.Count == 0)
        {
            foreach (ulong kid in holder.Kids)
            {
                if (Find(kid) is { } facts)
                {
                    items.Add(facts);
                }
            }
        }

        return items;

        void Gather(AccessFacts from)
        {
            foreach (ulong id in from.Kids)
            {
                if (Find(id) is not { } kid)
                {
                    continue;
                }

                if (table ? kid.Role == AccessKit.RoleRow : AccessWording.IsItem(kid.Role))
                {
                    items.Add(kid);
                }

                if (!AccessWording.IsCollection(kid.Role) && kid.Role != AccessKit.RoleRow)
                {
                    Gather(kid);
                }
            }
        }
    }

    /// <summary>The actions a node offers besides those AccessKit gives it, by Android's numbers.</summary>
    public List<int> Offered(AccessFacts f)
    {
        List<int> actions = [];
        if (f.Can(AccessKit.ActionSetValue))
        {
            actions.Add(AndroidActions.SetText);
        }

        foreach (int action in (ReadOnlySpan<int>)[AndroidActions.Copy, AndroidActions.Cut, AndroidActions.Paste, AndroidActions.Expand, AndroidActions.Collapse, AndroidActions.Dismiss, AndroidActions.ShowOnScreen,
            AndroidActions.ScrollUp, AndroidActions.ScrollDown, AndroidActions.ScrollLeft, AndroidActions.ScrollRight])
        {
            if (Ask(f, action) is not null)
            {
                actions.Add(action);
            }
        }

        return actions;
    }

    /// <summary>What one of Android's actions on a node asks of the app, or <see langword="null"/> if there is nothing to do.</summary>
    /// <param name="f">The node.</param>
    /// <param name="action">Android's number for the action.</param>
    /// <param name="text">The new text, for <see cref="AndroidActions.SetText"/>.</param>
    public AccessRequest? Ask(AccessFacts f, int action, string? text = null)
    {
        switch (action)
        {
            case AndroidActions.Click when f.Can(AccessKit.ActionClick):
                return new AccessRequest(f.Id) { Action = AccessKit.ActionClick, Clicks = true };
            case AndroidActions.Click or AndroidActions.Focus when f.Can(AccessKit.ActionFocus):
                return new AccessRequest(f.Id) { Action = AccessKit.ActionFocus, Clicks = action == AndroidActions.Click };
            case AndroidActions.SetText when f.Can(AccessKit.ActionSetValue):
                return new AccessRequest(f.Id) { Action = AccessKit.ActionSetValue, Text = text ?? "" };
            case AndroidActions.Copy when HoldsSelection(f):
                return new AccessRequest(f.Id) { Edit = AccessEdit.Copy };
            case AndroidActions.Cut when HoldsSelection(f) && f.Can(AccessKit.ActionSetValue):
                return new AccessRequest(f.Id) { Edit = AccessEdit.Cut };
            case AndroidActions.Paste when f.Is(AccessTraits.Editor) && f.Can(AccessKit.ActionSetValue):
                return new AccessRequest(f.Id) { Edit = AccessEdit.Paste };
            case AndroidActions.Expand when f.Is(AccessTraits.Collapsed):
                return Turn(f, AccessKit.ActionExpand);
            case AndroidActions.Collapse when f.Is(AccessTraits.Expanded):
                return Turn(f, AccessKit.ActionCollapse);
            case AndroidActions.Dismiss when AccessWording.IsPane(f.Role):
                return new AccessRequest(f.Id) { Escapes = true };
            case AndroidActions.ShowOnScreen when f.Can(AccessKit.ActionScrollIntoView) && Scrolls(f.Id) && Shown(f.Id) != BoundsOf(f.Id):
                return new AccessRequest(f.Id) { Action = AccessKit.ActionScrollIntoView };
            case AndroidActions.ScrollForward when f.Can(AccessKit.ActionIncrement):
                return new AccessRequest(f.Id) { Action = AccessKit.ActionIncrement };
            case AndroidActions.ScrollBackward when f.Can(AccessKit.ActionDecrement):
                return new AccessRequest(f.Id) { Action = AccessKit.ActionDecrement };
            case >= FirstNamed when action - FirstNamed < f.Named.Length:
                return new AccessRequest(f.Id) { Name = f.Named[action - FirstNamed] };
            default:
                return f.Scroll is { } s && Way(s, action) is { } way ? new AccessRequest(f.Id) { Action = way } : null;
        }
    }

    /// <summary>Whether there is something to copy. A password isn't.</summary>
    static bool HoldsSelection(AccessFacts f) => f.Is(AccessTraits.HasSelection) && !f.Is(AccessTraits.Disabled) && f.Role != AccessKit.RolePasswordInput;

    static AccessRequest? Turn(AccessFacts f, byte action) =>
        f.Can(action) ? new AccessRequest(f.Id) { Action = action }
        : f.Can(AccessKit.ActionClick) ? new AccessRequest(f.Id) { Action = AccessKit.ActionClick } : null;

    static byte? Way(AccessScroll s, int action) => action switch
    {
        AndroidActions.ScrollUp when s.Up => AccessKit.ActionScrollUp,
        AndroidActions.ScrollDown when s.Down => AccessKit.ActionScrollDown,
        AndroidActions.ScrollLeft when s.Left => AccessKit.ActionScrollLeft,
        AndroidActions.ScrollRight when s.Right => AccessKit.ActionScrollRight,
        AndroidActions.ScrollForward => s.Down ? AccessKit.ActionScrollDown
            : s.RightToLeft ? s.Left ? AccessKit.ActionScrollLeft : null : s.Right ? AccessKit.ActionScrollRight : null,
        AndroidActions.ScrollBackward => s.Up ? AccessKit.ActionScrollUp
            : s.RightToLeft ? s.Right ? AccessKit.ActionScrollRight : null : s.Left ? AccessKit.ActionScrollLeft : null,
        _ => null,
    };

    bool Scrolls(ulong id)
    {
        for (var over = ParentOf(id); over is not null; over = ParentOf(over.Id))
        {
            if (over.Scroll is not null)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>Android's numbers for actions (<c>AccessibilityNodeInfo.ACTION_*</c>, and <c>android.R.id.accessibilityAction*</c>).</summary>
internal static class AndroidActions
{
    public const int Focus = 0x1, Click = 0x10, AccessibilityFocus = 0x40, ClearAccessibilityFocus = 0x80, Next = 0x100, Previous = 0x200,
        ScrollForward = 0x1000, ScrollBackward = 0x2000, Copy = 0x4000, Paste = 0x8000, Cut = 0x10000, SetSelection = 0x20000,
        Expand = 0x40000, Collapse = 0x80000, Dismiss = 0x100000, SetText = 0x200000,
        ShowOnScreen = 0x01020036, ScrollUp = 0x01020038, ScrollLeft = 0x01020039, ScrollDown = 0x0102003A, ScrollRight = 0x0102003B;
}
