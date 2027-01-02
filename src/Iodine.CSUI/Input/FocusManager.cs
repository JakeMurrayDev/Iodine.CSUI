using System.Runtime.ExceptionServices;

namespace Iodine.CSUI;

/// <summary>
/// A window's focus: the node that has it and the nodes it is within, which carry the focus states; the nodes that had
/// it lately, which a popup gives focus back to when its own target is gone; letting go of a node that is hidden, removed
/// or put aside by a list, and where Tab goes on from then; and the order Tab moves in.
/// </summary>
/// <remarks>
/// The store tells it when a node it is within may be hidden (<see cref="Hides"/>), is about to be removed
/// (<see cref="Removing"/>) or was freed (<see cref="IFreeWatcher"/>), and a virtual list when a row holding focus is put
/// aside (<see cref="Leaving"/>). Focus moves on at the next frame or the next input, so nothing is polled, and what the app
/// does with focus meanwhile stands. The window says where input came from, and is told when focus moves, to end a held key,
/// restart the caret, and update text input and the accessibility tree.
/// </remarks>
internal sealed class FocusManager : IFreeWatcher
{
    const int WithinPath = 64;
    const int Recent = 16;

    /// <summary>A place in Tab's order where nothing has focus, for Tab to go on from.</summary>
    /// <param name="At">The hidden node that had focus, or the one before what was removed.</param>
    /// <param name="After">Whether the place is after <paramref name="At"/> and what it holds, rather than at it.</param>
    /// <param name="In">What held it. The place is at its start when <paramref name="At"/> is none or is gone.</param>
    readonly record struct TabPlace(Node At, bool After, Node In);

    readonly SignalWindow _window;
    readonly UiStore _store;
    readonly int[] _withinIds = new int[WithinPath], _withinGens = new int[WithinPath];
    readonly int[] _recentIds = new int[Recent], _recentGens = new int[Recent];
    Node _focused;
    TabPlace _place, _leavingPlace;
    ExceptionDispatchInfo? _failed;
    bool _visible, _freed, _removed, _hidden;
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

    /// <summary>Gets whether focus is being given to what is around the node that had it and went, which nobody asked for.</summary>
    internal bool IsMovingOut { get; private set; }

    /// <summary>
    /// Move focus to <paramref name="n"/> (or nowhere, for <c>default</c>), telling both nodes. Focus shows as
    /// visible when it came from the keyboard, or lands on a text field. What is going, and hears now that it lost focus,
    /// can't have it back. An error from what they do is thrown once focus has moved, unless a boundary takes it.
    /// </summary>
    internal void Set(Node n)
    {
        if (n.IsAlive && _store.IsGoing(n.Id))
        {
            return;
        }

        _leaving = 0;
        _place = default;
        if (!n.IsAlive || !_window.Contains(n.Id) || !_store.CanHoldFocus(n.Id))
        {
            n = default;
        }

        var old = Focused;
        bool visible = n.IsAlive && (FromKeyboard || (_store.Ui[n.Id].Flags & UiFlags.Editor) != 0);
        if (n == old && !_removed && !_freed)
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
        _removed = _hidden = false;
        _window.FocusLeaving();
        ExceptionDispatchInfo? failed = null;
        using (Reactive.BatchScope())
        {
            Span<int> path = stackalloc int[WithinPath];
            int count = 0;
            if (n.IsAlive)
            {
                count = StatesOn(n, visible, path);
            }

            var tree = _store.Tree;
            if (!old.IsAlive)
            {
                LeaveWithin(path[..count], count == WithinPath ? n.Id : 0);
            }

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
                Tell(old, focused: false, ref failed);
            }

            if (n.IsAlive && n == _focused)
            {
                Tell(n, focused: true, ref failed);
            }

            if (n == _focused)
            {
                _store.TellFocus(_window, n);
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

        failed?.Throw();
    }

    /// <summary>
    /// Tells a node that it has focus, or lost it. An error from its handler goes to the boundary around the node, or else is
    /// the first to throw once focus has moved, so that no node is left out and keys go where focus shows.
    /// </summary>
    void Tell(Node n, bool focused, ref ExceptionDispatchInfo? failed)
    {
        try { _store.FocusChanged(n.Id, focused); }
        catch (Exception error)
        {
            if (!_store.RouteHandlerError(n, error))
            {
                failed ??= ExceptionDispatchInfo.Capture(error);
            }
        }
    }

    /// <summary>Forgets focus without telling any node, as the window does when its tree is freed or built again.</summary>
    internal void Reset()
    {
        Hold(default);
        _withinCount = 0;
        _leaving = 0;
        _removed = _hidden = false;
        _place = default;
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

        if (_store.Within(held.Id, id))
        {
            _leaving = id;
            _leavingPlace = PlaceOf(id, id);
            _window.RequestFrame();
        }
    }

    /// <summary>The focused node is given focus anew: it stays there, though a list said that its row goes (see <see cref="Leaving"/>).</summary>
    internal void Stay() => _leaving = 0;

    /// <summary>
    /// <paramref name="id"/> is hidden now, or may be: if focus is inside it and it still doesn't show when focus is next
    /// settled, focus moves out. Focus given to something already hidden stays, since that is about to show.
    /// </summary>
    internal void Hides(int id)
    {
        if (_focused != default && IsWithin(id))
        {
            _hidden = true;
        }
    }

    /// <summary>Whether focus is inside <paramref name="id"/>, or the place Tab goes on from is.</summary>
    internal bool Minds(int id) => _focused.IsAlive && IsWithin(id) || IsIn(_place.At, id) || IsIn(_place.In, id);

    /// <summary>
    /// <paramref name="id"/> is about to be removed, and all it holds disposed. If focus is inside it, what has it hears now
    /// that it lost it, while what its handler reads still works. Where focus goes is settled later (<see cref="Settle"/>),
    /// so that what the app gives it to meanwhile has it. If Tab goes on from inside it, it goes on from its place. Returns
    /// whether focus was inside it, which it is in no other window then.
    /// </summary>
    /// <param name="id">The node to be removed.</param>
    /// <param name="first">The first of the run of siblings removed with it, which it is the last of so far.</param>
    internal bool Removing(int id, int first)
    {
        var held = _focused;
        if (!held.IsAlive || !IsWithin(id))
        {
            if (IsIn(_place.At, id) || IsIn(_place.In, id))
            {
                _place = PlaceOf(id, first);
            }

            return false;
        }

        _place = _store.Tree.Parent(id) == 0 && _leaving == id ? _leavingPlace : PlaceOf(id, first);
        _removed = true;
        _window.RequestFrame();
        Release(held, id);
        return true;
    }

    /// <summary>A node with focus stopped taking it, and nothing has it now: Tab goes on from there.</summary>
    internal void GoOnFrom(Node n)
    {
        if (n.IsAlive && _focused == default)
        {
            _place = new TabPlace(n, After: false, ParentOf(n.Id));
        }
    }

    /// <summary>Whether focus is on <paramref name="id"/> or inside it.</summary>
    bool IsWithin(int id) =>
        _withinIds.AsSpan(0, _withinCount).Contains(id) || _withinCount == WithinPath && _focused.IsAlive && _store.Within(_focused.Id, id);

    bool IsIn(Node n, int id) => n.IsAlive && _store.Within(n.Id, id);

    Node ParentOf(int id) => _store.Tree.Parent(id) is var parent and not 0 ? _store.NodeOf(parent) : default;

    /// <summary>The place of <paramref name="id"/>, which leaves with its siblings from <paramref name="first"/> on.</summary>
    TabPlace PlaceOf(int id, int first)
    {
        var tree = _store.Tree;
        int parent = tree.Parent(id), before = 0;
        if (parent == 0)
        {
            return new TabPlace(default, After: false, NearestHolding());
        }

        for (int c = tree.FirstChild(parent); c != 0 && c != first; c = tree.NextSibling(c))
        {
            before = c;
        }

        return new TabPlace(before != 0 ? _store.NodeOf(before) : default, After: true, _store.NodeOf(parent));
    }

    /// <summary>The nearest node focus was within that is still in the window.</summary>
    Node NearestHolding()
    {
        for (int i = 0; i < _withinCount; i++)
        {
            if (_store.Tree.IsLive(_withinIds[i], _withinGens[i]) && _window.Contains(_withinIds[i]))
            {
                return new Node(_store, _withinIds[i], _withinGens[i]);
            }
        }

        return default;
    }

    /// <summary>
    /// Gives focus to a node that asked for it before it was in the window, or moves it on from a node that no longer shows
    /// (see <see cref="Hides"/>), was removed or freed, or is inside a row a list put aside (see <see cref="Leaving"/>),
    /// giving it to the nearest node it was within that can hold it, or to none: keys and text would otherwise go to a node no
    /// one sees. A window focus handler, which hears first that nothing has it, may give it to another. Returns whether focus
    /// moved. An error from what heard that it lost focus, which no boundary took, is thrown here, when focus is settled.
    /// </summary>
    internal bool Settle()
    {
        bool moved = _window.TakePendingFocus() || MoveOn();
        if (_failed is { } failed)
        {
            _failed = null;
            failed.Throw();
        }

        return moved;
    }

    bool MoveOn()
    {
        int leaving = _leaving;
        bool freed = _freed, removed = _removed, hidden = _hidden;
        _leaving = 0;
        _freed = _removed = _hidden = false;
        var held = _focused;
        if (removed)
        {
            MoveOut(default, 0, _place);
            return true;
        }

        if (held == default)
        {
            return false;
        }

        if (freed)
        {
            MoveOut(held, 0, new TabPlace(default, After: false, NearestHolding()));
            return true;
        }

        if (leaving != 0 && _store.Within(held.Id, leaving))
        {
            MoveOut(held, leaving, _leavingPlace);
            return true;
        }

        if (hidden && _store.HiddenAround(held.Id) is var top and not 0)
        {
            MoveOut(held, top, new TabPlace(held, After: false, ParentOf(held.Id)), top);
            return true;
        }

        return false;
    }

    /// <param name="held">What has focus still, or had it, or none if it heard already that it lost it.</param>
    /// <param name="leaving">What goes, for focus to go to something around it, or 0 if all that went is freed.</param>
    /// <param name="place">Where Tab goes on from.</param>
    /// <param name="going">What <paramref name="held"/> can't take focus back into as it hears that it lost it, or 0.</param>
    void MoveOut(Node held, int leaving, TabPlace place, int going = 0)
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

        _place = place;
        using (Reactive.BatchScope())
        {
            LeaveWithin([], 0);
            _withinCount = 0;
            if (held.IsAlive)
            {
                Release(held, going);
            }
            else
            {
                Hold(default);
                _visible = false;
                _window.FocusLeaving();
            }

            if (_focused == default)
            {
                _store.TellFocus(_window, default);
            }
        }

        _window.FocusMoved();
        if (next.IsAlive && _focused == default && _store.CanFocus(next.Id))
        {
            place = _place;
            IsMovingOut = true;
            try { Set(next); }
            finally { IsMovingOut = false; }

            if (_focused == next)
            {
                _place = place;
            }
        }
    }

    /// <summary>
    /// Takes focus off <paramref name="held"/>, which hears of it. Its handler runs as one of an event's does, whatever goes on
    /// now, and an error from it goes to the boundary around, or is kept until focus is settled: what goes on is finished first.
    /// </summary>
    /// <param name="held">The node that has focus.</param>
    /// <param name="going">What is going and can't have focus back: the node, or one around it. 0 if it can.</param>
    void Release(Node held, int going)
    {
        Hold(default);
        _visible = false;
        _window.FocusLeaving();
        _store.SetState(held.Id, NodeStates.Focused, false);
        _store.SetState(held.Id, NodeStates.FocusVisible, false);
        _store.ShowRing(held.Id, false);
        var around = going != 0 ? _store.NodeOf(going) : held;
        int was = _store.Going;
        _store.Going = going;
        var graph = _store.Graph;
        var before = graph.BeginWatch(0, default);
        try { _store.FocusChanged(held.Id, focused: false); }
        catch (Exception error)
        {
            if (!_store.RouteHandlerError(around, error))
            {
                _failed ??= ExceptionDispatchInfo.Capture(error);
            }
        }
        finally
        {
            graph.EndWatch(0, before);
            _store.Going = was;
        }

        if (held.IsAlive)
        {
            _store.Tree.MarkChanged(held.Id, ChangeMarks.States);
        }
    }

    /// <summary>What focus was within isn't any more, but for the nodes of <paramref name="path"/> and, of a <paramref name="deep"/> one, those around it.</summary>
    void LeaveWithin(ReadOnlySpan<int> path, int deep)
    {
        for (int k = 0; k < _withinCount; k++)
        {
            int id = _withinIds[k];
            if (_store.Tree.IsLive(id, _withinGens[k]) && !path.Contains(id) && (deep == 0 || !_store.Within(deep, id)))
            {
                _store.SetState(id, NodeStates.FocusWithin, false);
            }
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
    /// <remarks>
    /// When what had focus is gone, it goes on from there, though what is around it may have focus now. If that is where it
    /// would go, it goes on from that instead.
    /// </remarks>
    internal void MoveByTab(bool backward)
    {
        int current = Focused.IsAlive ? Focused.Id : 0;
        int target = NextInOrder(_place) is var next and not 0 ? TabTarget(0, backward, next, _place.In.Id) : 0;
        if (target == 0 || target == current)
        {
            target = TabTarget(current, backward);
        }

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
    internal int TabTarget(int current, bool backward) => TabTarget(current, backward, 0, current);

    /// <param name="current">The stop it goes from, or 0 to go from a place.</param>
    /// <param name="backward">Whether it goes back.</param>
    /// <param name="from">The node the place is just before, or -1 for the end.</param>
    /// <param name="around">A node by the place, to tell which layer it is in, or 0 for none.</param>
    int TabTarget(int current, bool backward, int from, int around)
    {
        int first = 0, last = 0, before = 0, after = 0;
        bool seen = false;
        int windowRoot = _window.RootId;
        int root = _store.HasModals && _store.ModalLayer(windowRoot, ModalMode.TrapFocus, out _) is var layer and not 0
            && (around == 0 || _store.OverModalAround(around) == 0) ? layer : windowRoot;
        bool allControls = PlatformConventions.Current.KeyboardReach == KeyboardReach.AllControls;
        if (_store.HasTabMoves)
        {
            var scan = new TabScan { Current = current, From = from, AllControls = allControls };
            ScanTabOrder(root, root, ref scan);
            (first, last, before, after, seen) = (scan.First, scan.Last, scan.Before, scan.After, scan.Seen);
        }
        else
        {
            var walk = new TabScan { Current = current, From = from };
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

    /// <summary>
    /// The node a place comes just before in tree order, or what is hidden, disabled or passed by around it, which the walk
    /// doesn't go into: -1 at the end of the tree, 0 if the place is gone.
    /// </summary>
    int NextInOrder(in TabPlace place)
    {
        var tree = _store.Tree;
        int next;
        if (place.At.IsAlive && _window.Contains(place.At.Id))
        {
            next = place.After ? PastSubtree(place.At.Id) : place.At.Id;
        }
        else if (place.In.IsAlive && _window.Contains(place.In.Id))
        {
            next = tree.FirstChild(place.In.Id) is var child and not 0 ? child : PastSubtree(place.In.Id);
        }
        else
        {
            return 0;
        }

        for (int a = next > 0 ? tree.Parent(next) : 0; a != 0; a = tree.Parent(a))
        {
            var flags = _store.Ui[a].Flags;
            if (tree.StyleOf(a).Hidden || (flags & UiFlags.Disabled) != 0 || _store.PassesBy(a, flags))
            {
                next = a;
            }
        }

        return next;

        int PastSubtree(int id)
        {
            while (id != 0 && tree.NextSibling(id) == 0)
            {
                id = tree.Parent(id);
            }

            return id == 0 ? -1 : tree.NextSibling(id);
        }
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
            s.Seen |= id == s.From;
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
        public int Current, From, First, Last, Before, After;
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
                s.Seen |= c == s.From;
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
