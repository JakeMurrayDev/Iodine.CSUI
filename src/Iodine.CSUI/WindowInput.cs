namespace Iodine.CSUI;

/// <summary>Which part of a press, or of the pointer's moves, a <see cref="WindowPointerEvent"/> is.</summary>
public enum PointerPhase : byte
{
    /// <summary>A button went down.</summary>
    Down,
    /// <summary>The pointer moved, a button held or not.</summary>
    Move,
    /// <summary>A button came up.</summary>
    Up,
    /// <summary>The pointer left the window.</summary>
    Leave,
}

/// <summary>
/// What the pointer did anywhere in a window (<see cref="WindowInput.OnWindowPointer"/>): where, in window coordinates,
/// with which button, and the innermost node under it (<c>default</c> over nothing, and for <see cref="PointerPhase.Leave"/>).
/// </summary>
public readonly record struct WindowPointerEvent(PointerPhase Phase, Point Position, Node Target, MouseButton Button = MouseButton.Left,
    Modifiers Modifiers = Modifiers.None, PointerKind Pointer = PointerKind.Mouse)
{
    /// <summary>
    /// The modal layer that kept the pointer from what is under it (<see cref="ModalMode.BlockPointer"/>), when one did:
    /// <see cref="Target"/> is then <c>default</c>. A modal dialog closes on a press its own layer blocked, not on one
    /// a menu opened inside it blocked.
    /// </summary>
    public Node BlockedBy { get; init; }
}

/// <summary>
/// Input a node hears from anywhere in its window, not only from what is under the pointer or holds focus: for a popup,
/// which closes on a press outside it and on Escape wherever focus is, and follows the pointer on its way to it.
/// </summary>
public static class WindowInput
{
    /// <summary>
    /// Hear every press, move and release of the pointer in the node's window, and its leaving the window, for as long as
    /// the node is alive: after the nodes under the pointer have had it, the newest of these handlers first. A popup tells
    /// from <see cref="WindowPointerEvent.Target"/> whether a press is outside it (<see cref="Contains"/>). A press on a
    /// window scrollbar is not reported.
    /// </summary>
    public static Node OnWindowPointer(this Node node, Action<WindowPointerEvent> handler)
    {
        node.Store.AddWindowPointer(node, handler);
        return node;
    }

    /// <summary>
    /// Hear the keys pressed in the node's window that nothing on the way up from the focused node took (its key handlers
    /// and key bindings), for as long as the node is alive: the newest of these handlers first, until one returns true. Tab,
    /// and Enter and Space on a button, come after these. A popup closes on Escape this way wherever focus is.
    /// </summary>
    public static Node OnWindowKeyDown(this Node node, Func<KeyDownEvent, bool> handler)
    {
        node.Store.AddWindowKey(node, handler);
        return node;
    }

    /// <summary>
    /// Hear focus move anywhere in the node's window, for as long as the node is alive: called after it moves, with the
    /// node that now holds it (<c>default</c> when nothing does), the newest of these handlers first. A popup closes when
    /// focus leaves it this way.
    /// </summary>
    public static Node OnWindowFocus(this Node node, Action<Node> handler)
    {
        node.Store.AddWindowFocus(node, handler);
        return node;
    }

    /// <summary>
    /// Hear the node's window become the active one, the one the keyboard goes to (true), or stop being it (false), for
    /// as long as the node is alive, the newest of these handlers first. Toasts wait while the app is in the background.
    /// </summary>
    public static Node OnWindowActive(this Node node, Action<bool> handler)
    {
        node.Store.AddWindowActive(node, handler);
        return node;
    }

    /// <summary>Whether the node's window is the active one, the one the keyboard goes to; false for a node in no window.</summary>
    public static bool IsWindowActive(this Node node) => node.Store.WindowIsActive(node.Store.Check(node));

    /// <summary>
    /// Where Tab (or Shift+Tab, <paramref name="backward"/>) would put focus from <paramref name="node"/>: the next stop
    /// in Tab order, round past either end, within the modal layer that keeps Tab to itself, as the window walks it;
    /// <c>default</c> when there is none or the node is in no window. A part that sends Tab somewhere else at its edges
    /// asks this first.
    /// </summary>
    public static Node NextTabStop(this Node node, bool backward = false) => node.Store.NextTabStop(node.Store.Check(node), backward);

    /// <summary>
    /// Whether the node holds focus that came from the keyboard (Tab, an arrow key, an assistive technology), not from a
    /// press: what its <see cref="NodeStates.FocusVisible"/> state says, for nodes with no state styles too. A tooltip opens
    /// on such focus only.
    /// </summary>
    public static bool IsFocusVisible(this Node node) => node.Store.IsFocusVisible(node.Store.Check(node));

    /// <summary>Whether <paramref name="other"/> is <paramref name="node"/> or inside it in the tree (not where it is drawn).</summary>
    public static bool Contains(this Node node, Node other)
    {
        if (!node.IsAlive || !other.IsAlive || !ReferenceEquals(node.Store, other.Store))
        {
            return false;
        }

        var tree = node.Store.Tree;
        for (int n = other.Id; n != 0; n = tree.Parent(n))
        {
            if (n == node.Id)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Focus the first Tab stop inside the node, in Tab order, as Tab would reach it. Returns false, focusing nothing, when
    /// there is none.
    /// </summary>
    public static bool FocusFirst(this Node node)
    {
        int stop = node.Store.FirstTabStop(node.Store.Check(node));
        if (stop == 0)
        {
            return false;
        }

        node.Store.RequestFocus(node.Store.NodeOf(stop));
        return true;
    }

    /// <summary>
    /// Let Tab and Shift+Tab reach the stops inside the node right after <paramref name="anchor"/> and what it holds,
    /// rather than where the node sits in the tree: a popup several triggers share, built in one place, comes next after
    /// the trigger it is open on. <c>default</c> puts it back where it sits. Only the Tab order changes; the tree, layout
    /// and the order assistive technology reads in stay as they are. An anchor that Tab doesn't walk through (inside a
    /// hidden box, or outside a modal layer that keeps Tab to itself) leaves the node where it sits.
    /// </summary>
    public static Node TabOrderAfter(this Node node, Node anchor)
    {
        node.Store.SetTabAfter(node.Store.Check(node), anchor);
        return node;
    }

    /// <summary>
    /// Make the node and what it holds inert: still drawn and laid out, but the pointer passes through them, Tab passes
    /// them by, and assistive technology doesn't hear them, as HTML's <c>inert</c>. For something on its way out that
    /// lies over what is coming in, such as a panel fading as the next one shows.
    /// </summary>
    public static Node Inert(this Node node, bool on = true)
    {
        node.Store.SetInert(node, on);
        return node;
    }

    /// <summary>Make the node inert while <paramref name="on"/> says so (see <see cref="Inert(Node, bool)"/>).</summary>
    public static Node Inert(this Node node, Func<bool> on)
    {
        Reactive.Bind(node, on, static (n, v) => n.Store.SetInert(n, v));
        return node;
    }

    /// <summary>Whether the node is in a window's tree now: built and attached, so it can take focus and be laid out.</summary>
    public static bool IsInWindow(this Node node) => node.IsAlive && node.Store.InWindow(node.Id);

    /// <summary>The node that holds focus in <paramref name="node"/>'s window, <c>default</c> when none does or the node is in no window.</summary>
    public static Node FocusedInWindow(this Node node) => node.Store.FocusedIn(node.Store.Check(node));

    /// <summary>
    /// Whether a press on the node does something of its own: it takes clicks or presses, holds text to edit or select,
    /// or takes focus. A drawer doesn't start a mouse swipe on one.
    /// </summary>
    public static bool IsInteractive(this Node node)
    {
        var store = node.Store;
        int id = store.Check(node);
        return (store.Ui[id].Flags & (UiFlags.Focusable | UiFlags.Editor | UiFlags.Selectable)) != 0
            || store.Clicks[id] != null || store.MouseDownHandler(id) != null;
    }

    /// <summary>
    /// Let the press going on in the node's window click nothing when it is let go: it became something else, such as a
    /// drawer swiped by it. The nodes it went through still hear the button come up.
    /// </summary>
    public static void CancelClick(this Node node) => node.Store.CancelClick(node.Store.Check(node));
}

internal sealed partial class UiStore
{
    // The nodes hearing input from anywhere in their windows, oldest first. A dead node's entry goes as the list is walked.
    readonly List<(Node Node, Action<WindowPointerEvent> Handler)> _windowPointers = new();
    readonly List<(Node Node, Func<KeyDownEvent, bool> Handler)> _windowKeys = new();

    internal void AddWindowPointer(Node node, Action<WindowPointerEvent> handler)
    {
        Check(node);
        _windowPointers.Add((node, handler));
    }

    internal void AddWindowKey(Node node, Func<KeyDownEvent, bool> handler)
    {
        Check(node);
        _windowKeys.Add((node, handler));
    }

    readonly List<(Node Node, Action<Node> Handler)> _windowFocus = new();

    internal void AddWindowFocus(Node node, Action<Node> handler)
    {
        Check(node);
        _windowFocus.Add((node, handler));
    }

    /// <summary>Focus moved in <paramref name="window"/> to <paramref name="now"/>: tell its focus handlers, newest first.</summary>
    internal void WindowFocus(SignalWindow window, Node now)
    {
        for (int i = _windowFocus.Count - 1; i >= 0; i--)
        {
            if (i >= _windowFocus.Count)
            {
                continue;
            }

            var (node, handler) = _windowFocus[i];
            if (!node.IsAlive) { _windowFocus.RemoveAt(i); continue; }
            if (window.Holds(node.Id))
            {
                window.RunWindowFocus(node, handler, now);
            }
        }
    }

    readonly List<(Node Node, Action<bool> Handler)> _windowActive = new();

    internal bool HasWindowActive => _windowActive.Count != 0;

    internal void AddWindowActive(Node node, Action<bool> handler)
    {
        Check(node);
        _windowActive.Add((node, handler));
    }

    /// <summary><paramref name="window"/> became the active window, or stopped being it: tell its handlers, newest first.</summary>
    internal void WindowActive(SignalWindow window, bool active)
    {
        for (int i = _windowActive.Count - 1; i >= 0; i--)
        {
            if (i >= _windowActive.Count)
            {
                continue;
            }

            var (node, handler) = _windowActive[i];
            if (!node.IsAlive) { _windowActive.RemoveAt(i); continue; }
            if (window.Holds(node.Id))
            {
                window.RunWindowActive(node, handler, active);
            }
        }
    }

    internal bool WindowIsActive(int id) => _windows.TryGetValue(RootOf(id), out var window) && window.IsWindowFocused;

    internal Node NextTabStop(int id, bool backward) =>
        _windows.TryGetValue(RootOf(id), out var window) && window.TabTarget(id, backward) is var to and not 0 ? NodeOf(to) : default;

    internal bool IsFocusVisible(int id) =>
        _windows.TryGetValue(RootOf(id), out var window) && window.Focused.IsAlive && window.Focused.Id == id && window.FocusVisible;

    internal bool HasWindowPointers => _windowPointers.Count != 0;

    /// <summary>Tell the window's pointer handlers, newest first. Handlers added meanwhile hear the next event.</summary>
    internal void WindowPointer(SignalWindow window, in WindowPointerEvent e)
    {
        for (int i = _windowPointers.Count - 1; i >= 0; i--)
        {
            if (i >= _windowPointers.Count)
            {
                continue;
            }

            var (node, handler) = _windowPointers[i];
            if (!node.IsAlive) { _windowPointers.RemoveAt(i); continue; }
            if (window.Holds(node.Id))
            {
                window.RunWindowHandler(node, handler, e);
            }
        }
    }

    /// <summary>Offer a key no node took to the window's key handlers, newest first, until one takes it.</summary>
    internal bool WindowKey(SignalWindow window, in KeyDownEvent k)
    {
        for (int i = _windowKeys.Count - 1; i >= 0; i--)
        {
            if (i >= _windowKeys.Count)
            {
                continue;
            }

            var (node, handler) = _windowKeys[i];
            if (!node.IsAlive) { _windowKeys.RemoveAt(i); continue; }
            if (window.Holds(node.Id) && window.RunWindowKey(node, handler, k))
            {
                return true;
            }
        }
        return false;
    }

    // Subtrees Tab reaches after another node rather than where they sit (TabOrderAfter), with that node. Few, usually none.
    List<(int Id, Node Node, Node Anchor)>? _tabAfter;

    internal bool HasTabMoves => _tabAfter is { Count: > 0 };

    internal void SetTabAfter(int id, Node anchor)
    {
        if (_tabAfter is null && !anchor.IsAlive)
        {
            return;
        }

        _tabAfter ??= new();
        for (int i = _tabAfter.Count - 1; i >= 0; i--)
        {
            if (_tabAfter[i].Id == id || !_tabAfter[i].Node.IsAlive || !_tabAfter[i].Anchor.IsAlive)
            {
                _tabAfter.RemoveAt(i);
            }
        }

        if (anchor.IsAlive)
        {
            _tabAfter.Add((id, NodeOf(id), anchor));
        }
    }

    // Whether Tab walking from root reaches id's subtree after another node, not where it sits: it was moved, and it and
    // its anchor are alive and inside root, the anchor not inside the subtree itself nor in a box Tab passes over.
    internal bool TabMoved(int id, int root)
    {
        foreach (var (moved, node, anchor) in _tabAfter!)
        {
            if (moved == id && node.IsAlive && anchor.IsAlive && Inside(anchor.Id, root) && Inside(id, root)
                && !Inside(anchor.Id, id) && TabOpenAbove(anchor.Id, root))
            {
                return true;
            }
        }

        return false;
    }

    // Whether what holds id, up to root, lets Tab in: nothing hidden or disabled on the way. A moved subtree is walked
    // after its anchor only if Tab could have walked it where it sits.
    internal bool TabOpenAbove(int id, int root)
    {
        for (int n = Tree.Parent(id); n != 0 && n != root; n = Tree.Parent(n))
        {
            if (Tree.StyleOf(n).Hidden || (Ui[n].Flags & UiFlags.Disabled) != 0 || IsInert(n, Ui[n].Flags))
            {
                return false;
            }
        }

        return true;
    }

    // The subtree moved after anchor, the i-th found from `from` on (see TabMoved), or 0.
    internal int TabMovedAfter(int anchor, ref int from)
    {
        var moves = _tabAfter!;
        while (from < moves.Count)
        {
            var (id, node, at) = moves[from++];
            if (at.IsAlive && at.Id == anchor && node.IsAlive)
            {
                return id;
            }
        }
        return 0;
    }

    bool Inside(int id, int top)
    {
        for (int n = id; n != 0; n = Tree.Parent(n))
        {
            if (n == top)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The first Tab stop in <paramref name="top"/>'s subtree, in tree order, skipping hidden and disabled subtrees; 0 when none.</summary>
    internal int FirstTabStop(int top)
    {
        var tree = Tree;
        for (int id = top; id != 0;)
        {
            var flags = Ui[id].Flags;
            bool hidden = tree.StyleOf(id).Hidden || IsInert(id, flags);
            bool disabled = (flags & UiFlags.Disabled) != 0;
            if (!hidden && (flags & (UiFlags.Focusable | UiFlags.NotTabStop)) == UiFlags.Focusable
                && (!disabled || (flags & UiFlags.FocusableDisabled) != 0))
            {
                return id;
            }

            int next = hidden || disabled ? 0 : tree.FirstChild(id);
            if (next == 0)
            {
                int n = id;
                while (n != top && tree.NextSibling(n) == 0)
                {
                    n = tree.Parent(n);
                }

                next = n == top ? 0 : tree.NextSibling(n);
            }
            id = next;
        }
        return 0;
    }

    internal bool InWindow(int id) => _windows.ContainsKey(RootOf(id));

    internal Node FocusedIn(int id) => _windows.TryGetValue(RootOf(id), out var window) ? window.Focused : default;

    internal void CancelClick(int id)
    {
        if (_windows.TryGetValue(RootOf(id), out var window))
        {
            window.CancelClick();
        }
    }
}
