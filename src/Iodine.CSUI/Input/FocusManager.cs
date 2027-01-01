namespace Iodine.CSUI;

/// <summary>
/// A window's focus: the node that has it and the nodes it is within, which carry the focus states; the nodes that had
/// it lately, which a popup gives focus back to when its own target is gone; letting go of a node that was freed or that
/// a list put aside; and the order Tab moves in.
/// </summary>
/// <remarks>
/// The store tells it when the focused node is freed (<see cref="IFreeWatcher"/>), and a virtual list when a row
/// holding focus is put aside (<see cref="Leaving"/>). Focus moves off either at the next frame or the next input, so
/// nothing is polled. The window says where input came from, and is told when focus moves, to end a held key, restart
/// the caret, and update text input and the accessibility tree.
/// </remarks>
internal sealed class FocusManager : IFreeWatcher
{
    const int WithinPath = 64;
    const int Recent = 16;

    readonly SignalWindow _window;
    readonly UiStore _store;
    readonly int[] _withinIds = new int[WithinPath], _withinGens = new int[WithinPath];
    readonly int[] _recentIds = new int[Recent], _recentGens = new int[Recent];
    Node _focused;
    bool _visible, _freed;
    int _leaving, _withinCount, _recentNext, _recentCount;

    internal FocusManager(SignalWindow window, UiStore store)
    {
        _window = window;
        _store = store;
    }

    /// <summary>Gets the node with focus.</summary>
    /// <value>The focused node, or <see langword="default"/> when none has focus.</value>
    internal Node Focused => _focused.IsAlive ? _focused : default;

    /// <summary>Gets the handle focus was last given, alive or not, for the window's invariant check.</summary>
    internal Node Held => _focused;

    /// <summary>Gets whether focus shows: it came from the keyboard, or is on a text field.</summary>
    internal bool Visible => _visible && _focused.IsAlive;

    /// <summary>Gets or sets whether the last input was a key rather than the pointer, so focus moved now shows.</summary>
    internal bool FromKeyboard { get; set; }

    /// <summary>
    /// Move focus to <paramref name="n"/> (or nowhere, for <c>default</c>), telling both nodes. Focus shows as
    /// visible when it came from the keyboard, or lands on a text field.
    /// </summary>
    internal void Set(Node n)
    {
        _leaving = 0;
        if (!n.IsAlive || !_window.Contains(n.Id) || !_store.CanHoldFocus(n.Id))
        {
            n = default;
        }

        var old = Focused;
        bool visible = n.IsAlive && (FromKeyboard || (_store.Ui[n.Id].Flags & UiFlags.Editor) != 0);
        if (n == old)
        {
            Hold(n);
            _visible = visible;
            if (n.IsAlive)
            {
                _store.SetState(n.Id, NodeStates.FocusVisible, visible);
                _store.ShowRing(n.Id, visible);
            }
            return;
        }
        if (old.IsAlive)
        {
            Remember(old);
        }

        Hold(n);
        _visible = visible;
        _window.FocusLeaving();
        using (Reactive.BatchScope())
        {
            Span<int> path = stackalloc int[WithinPath];
            int count = 0;
            if (n.IsAlive)
            {
                count = StatesOn(n, visible, path);
            }

            var tree = _store.Tree;
            for (int i = 0; i < count; i++)
            {
                _withinIds[i] = path[i];
                _withinGens[i] = tree.Generation(path[i]);
            }

            _withinCount = count;

            if (old.IsAlive)
            {
                StatesOff(old, path[..count], count == WithinPath ? n.Id : 0);
            }

            if (old.IsAlive)
            {
                _store.FocusChanged(old.Id, focused: false);
            }

            if (n.IsAlive && n == _focused)
            {
                _store.FocusChanged(n.Id, focused: true);
            }

            if (n == _focused)
            {
                _store.WindowFocus(_window, n);
            }
        }
        _window.FocusMoved();
        if (old.IsAlive)
        {
            _store.Tree.MarkChanged(old.Id, ChangeMarks.States);
        }

        if (n.IsAlive)
        {
            _store.Tree.MarkChanged(n.Id, ChangeMarks.States);
        }
    }

    /// <summary>Forgets focus without telling any node, as the window does when its tree is freed or built again.</summary>
    internal void Reset()
    {
        Hold(default);
        _withinCount = 0;
        _leaving = 0;
    }

    /// <summary>Holds <paramref name="n"/> as the focused node, watching it so the store says when it is freed.</summary>
    void Hold(Node n)
    {
        if (_focused == n)
        {
            return;
        }

        if (_focused != default)
        {
            _store.Unwatch(_focused, this);
        }

        _focused = n;
        _freed = false;
        if (n.IsAlive)
        {
            _store.Watch(n, this);
        }
    }

    void IFreeWatcher.Freed(Node node)
    {
        if (node == _focused)
        {
            _freed = true;
            _window.RequestFrame();
        }
    }

    /// <summary>Notes a node that is losing focus, newest last, keeping the last <see cref="Recent"/>.</summary>
    void Remember(Node n)
    {
        _recentIds[_recentNext] = n.Id;
        _recentGens[_recentNext] = n.Gen;
        _recentNext = (_recentNext + 1) % Recent;
        _recentCount = Math.Min(_recentCount + 1, Recent);
    }

    /// <summary>
    /// Returns the node that most recently had focus and still can take it: alive, in the window, not disabled, not
    /// the focused node and not inside <paramref name="outside"/>. A popup returns focus here when its trigger is gone.
    /// </summary>
    internal Node RecentFocus(Node outside)
    {
        var tree = _store.Tree;
        for (int k = 1; k <= _recentCount; k++)
        {
            int at = (_recentNext - k + Recent) % Recent;
            int id = _recentIds[at];
            if (id == _focused.Id || !tree.IsLive(id, _recentGens[at]) || !_window.Contains(id) || !_store.CanFocus(id))
            {
                continue;
            }

            if (outside.IsAlive && _store.Within(id, outside.Id))
            {
                continue;
            }

            return new Node(_store, id, _recentGens[at]);
        }

        return default;
    }

    /// <summary>
    /// <paramref name="id"/> is about to leave the window or show something else (a virtual list's row put aside or
    /// given another item): if focus is inside it, focus lets go of it once the lists are settled, unless something
    /// asks for focus first, as a list does to follow its focused item into the row now showing it. Otherwise keys and
    /// text would go on to a node a reused row shows another item in.
    /// </summary>
    internal void Leaving(int id)
    {
        var held = _focused;
        if (!held.IsAlive)
        {
            return;
        }

        var tree = _store.Tree;
        for (int a = held.Id; a != 0; a = tree.Parent(a))
        {
            if (a == id)
            {
                _leaving = id;
                _window.RequestFrame();
                return;
            }
        }
    }

    /// <summary>The focused node is given focus anew: it stays there, though a list said that its row goes (see <see cref="Leaving"/>).</summary>
    internal void Stay() => _leaving = 0;

    /// <summary>
    /// Gives focus to a node that asked for it before it was in the window, or lets go of focus on a node that was freed, or
    /// inside a row a list put aside (see <see cref="Leaving"/>), giving it to the nearest node it was within that can hold
    /// it, or to none: keys and text would otherwise go to a node no one sees. A window focus handler, which hears first that
    /// nothing has it, may give it to another. Returns whether focus moved.
    /// </summary>
    internal bool Settle()
    {
        if (_window.TakePendingFocus())
        {
            return true;
        }

        int leaving = _leaving;
        bool freed = _freed;
        _leaving = 0;
        _freed = false;
        var held = _focused;
        if (held == default)
        {
            return false;
        }

        if (leaving != 0 && held.IsAlive)
        {
            var tree = _store.Tree;
            for (int a = held.Id; a != 0; a = tree.Parent(a))
            {
                if (a == leaving)
                {
                    MoveOut(held, leaving);
                    return true;
                }
            }
        }

        if (freed)
        {
            MoveOut(held, 0);
            return true;
        }

        return false;
    }

    void MoveOut(Node held, int leaving)
    {
        var tree = _store.Tree;
        Node next = default;
        int i = 0;
        if (leaving != 0)
        {
            while (i < _withinCount && _withinIds[i] != leaving)
            {
                i++;
            }

            i++;
        }

        for (; i < _withinCount; i++)
        {
            int id = _withinIds[i];
            if (id != held.Id && tree.IsLive(id, _withinGens[i]) && _window.Contains(id) && _store.CanFocus(id))
            {
                next = new Node(_store, id, _withinGens[i]);
                break;
            }
        }

        using (Reactive.BatchScope())
        {
            for (int k = 0; k < _withinCount; k++)
            {
                if (tree.IsLive(_withinIds[k], _withinGens[k]))
                {
                    _store.SetState(_withinIds[k], NodeStates.FocusWithin, false);
                }
            }

            _withinCount = 0;
            Hold(default);
            _visible = false;
            _window.FocusLeaving();
            if (held.IsAlive)
            {
                _store.SetState(held.Id, NodeStates.Focused, false);
                _store.SetState(held.Id, NodeStates.FocusVisible, false);
                _store.ShowRing(held.Id, false);
                _store.FocusChanged(held.Id, focused: false);
                tree.MarkChanged(held.Id, ChangeMarks.States);
            }

            _store.WindowFocus(_window, default);
        }

        _window.FocusMoved();
        if (next.IsAlive && _focused == default)
        {
            Set(next);
        }
    }

    int StatesOn(Node n, bool visible, Span<int> path)
    {
        _store.SetState(n.Id, NodeStates.Focused, true);
        _store.SetState(n.Id, NodeStates.FocusVisible, visible);
        _store.ShowRing(n.Id, visible);
        var tree = _store.Tree;
        int root = _window.RootId;
        int count = 0;
        for (int a = n.Id; a != 0; a = a == root ? 0 : tree.Parent(a))
        {
            _store.SetState(a, NodeStates.FocusWithin, true);
            if (count < path.Length)
            {
                path[count++] = a;
            }
        }
        return count;
    }

    void StatesOff(Node n, ReadOnlySpan<int> path, int deep)
    {
        _store.SetState(n.Id, NodeStates.Focused, false);
        _store.SetState(n.Id, NodeStates.FocusVisible, false);
        _store.ShowRing(n.Id, false);
        var tree = _store.Tree;
        int root = _window.RootId;
        for (int a = n.Id; a != 0; a = a == root ? 0 : tree.Parent(a))
        {
            if (path.Contains(a) || deep != 0 && _store.Within(deep, a))
            {
                return;
            }

            _store.SetState(a, NodeStates.FocusWithin, false);
        }
    }

    /// <summary>
    /// Tab and Shift+Tab: the next or previous focusable node in tree order, skipping hidden subtrees,
    /// wrapping at either end. Walks the whole tree, which a key press can afford.
    /// </summary>
    internal void MoveByTab(bool backward)
    {
        int target = TabTarget(Focused.IsAlive ? Focused.Id : 0, backward);
        if (target != 0)
        {
            var node = _store.NodeOf(target);
            Set(node);
            _window.RequestScrollIntoView(node, ScrollAlign.Nearest, animate: false, byUser: true);
        }
    }

    /// <summary>
    /// The stop Tab (or Shift+Tab) goes to from <paramref name="current"/> (0 for none): the next or previous in Tab
    /// order, round past either end, within the modal layer that keeps Tab to itself; 0 when there is none.
    /// </summary>
    internal int TabTarget(int current, bool backward)
    {
        int first = 0, last = 0, before = 0, after = 0;
        bool seen = false;
        int windowRoot = _window.RootId;
        int root = _store.HasModals && _store.ModalLayer(windowRoot, ModalMode.TrapFocus, out _) is var layer and not 0
            && (current == 0 || _store.OverModalAround(current) == 0) ? layer : windowRoot;
        bool allControls = PlatformConventions.Current.KeyboardReach == KeyboardReach.AllControls;
        if (_store.HasTabMoves)
        {
            var scan = new TabScan { Current = current, AllControls = allControls };
            ScanTabOrder(root, root, ref scan);
            (first, last, before, after, seen) = (scan.First, scan.Last, scan.Before, scan.After, scan.Seen);
        }
        else
        {
            var walk = new TabScan { Current = current };
            if (allControls)
            {
                WalkTabOrder<EveryControl>(root, ref walk);
            }
            else
            {
                WalkTabOrder<TextAndLists>(root, ref walk);
            }

            (first, last, before, after, seen) = (walk.First, walk.Last, walk.Before, walk.After, walk.Seen);
        }

        return !seen ? (backward ? last : first)
            : backward ? (before != 0 ? before : last)
            : (after != 0 ? after : first);
    }

    void WalkTabOrder<TReach>(int root, ref TabScan s)
        where TReach : struct, ITabReach
    {
        var tree = _store.Tree;
        for (int id = root; id != 0;)
        {
            var flags = _store.Ui[id].Flags;
            bool hidden = tree.StyleOf(id).Hidden || _store.PassesBy(id, flags);
            bool disabled = (flags & UiFlags.Disabled) != 0;
            bool stop = (flags & (UiFlags.Focusable | UiFlags.NotTabStop)) == UiFlags.Focusable
                && (!disabled || (flags & UiFlags.FocusableDisabled) != 0)
                && TReach.Reaches(this, id, flags) && (!_store.HasFronts || !_store.IsInertWithin(id, root));
            if (!hidden && id == s.Current)
            {
                s.Seen = true;
            }
            else if (!hidden && stop)
            {
                if (s.First == 0)
                {
                    s.First = id;
                }

                s.Last = id;
                if (!s.Seen)
                {
                    s.Before = id;
                }
                else if (s.After == 0)
                {
                    s.After = id;
                }
            }
            int next = hidden || disabled ? 0 : tree.FirstChild(id);
            if (next == 0)
            {
                int n = id;
                while (n != root && tree.NextSibling(n) == 0)
                {
                    n = tree.Parent(n);
                }

                next = n == root ? 0 : tree.NextSibling(n);
            }
            id = next;
        }
    }

    interface ITabReach
    {
        static abstract bool Reaches(FocusManager focus, int id, UiFlags flags);
    }

    struct EveryControl : ITabReach
    {
        public static bool Reaches(FocusManager focus, int id, UiFlags flags) => true;
    }

    struct TextAndLists : ITabReach
    {
        public static bool Reaches(FocusManager focus, int id, UiFlags flags) => focus.ReachedInTextAndLists(id, flags);
    }

    struct TabScan
    {
        public int Current, First, Last, Before, After;
        public bool Seen, AllControls;
    }

    bool ReachedInTextAndLists(int id, UiFlags flags) =>
        (flags & UiFlags.Editor) != 0
        || _store.AccessOf(id)?.Role is Role.TextField or Role.TextArea or Role.SearchBox or Role.PasswordField or Role.ComboBox
            or Role.List or Role.ListBox or Role.Tree or Role.Table or Role.Grid;

    void ScanTabOrder(int id, int root, ref TabScan s)
    {
        var tree = _store.Tree;
        var flags = _store.Ui[id].Flags;
        bool hidden = tree.StyleOf(id).Hidden || _store.PassesBy(id, flags);
        bool disabled = (flags & UiFlags.Disabled) != 0;
        bool stop = (flags & (UiFlags.Focusable | UiFlags.NotTabStop)) == UiFlags.Focusable
            && (!disabled || (flags & UiFlags.FocusableDisabled) != 0)
            && (s.AllControls || ReachedInTextAndLists(id, flags)) && (!_store.HasFronts || !_store.IsInertWithin(id, root));
        if (!hidden && id == s.Current)
        {
            s.Seen = true;
        }
        else if (!hidden && stop)
        {
            if (s.First == 0)
            {
                s.First = id;
            }

            s.Last = id;
            if (!s.Seen)
            {
                s.Before = id;
            }
            else if (s.After == 0)
            {
                s.After = id;
            }
        }
        if (!hidden && !disabled)
        {
            for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
            {
                if (!_store.TabMoved(c, root))
                {
                    ScanTabOrder(c, root, ref s);
                }
            }
        }

        for (int from = 0, moved; (moved = _store.TabMovedAfter(id, ref from)) != 0;)
        {
            if (_store.TabMoved(moved, root) && _store.TabOpenAbove(moved, root))
            {
                ScanTabOrder(moved, root, ref s);
            }
        }
    }
}
