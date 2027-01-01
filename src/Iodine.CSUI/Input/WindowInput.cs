namespace Iodine.CSUI;

/// <summary>
/// Specifies which part of a press, or of the pointer's moves, a <see cref="WindowPointerEvent"/> is.
/// </summary>
public enum PointerPhase : byte
{
    /// <summary>Specifies that a button went down.</summary>
    Down,
    /// <summary>Specifies that the pointer moved, a button held or not.</summary>
    Move,
    /// <summary>Specifies that a button came up.</summary>
    Up,
    /// <summary>Specifies that the pointer left the window.</summary>
    Leave,
}

/// <summary>Represents what the pointer did anywhere in a window (<see cref="WindowInput.OnWindowPointer"/>).</summary>
/// <param name="Phase">Which part of a press, or of the pointer's moves, the event is.</param>
/// <param name="Position">Where the pointer is, in window coordinates.</param>
/// <param name="Target">The innermost node under the pointer; <see langword="default"/> over nothing, and for
/// <see cref="PointerPhase.Leave"/>.</param>
/// <param name="Button">The button that went down or came up.</param>
/// <param name="Modifiers">The modifier keys held.</param>
/// <param name="Pointer">The kind of pointer: a mouse, a touch or a pen.</param>
public readonly record struct WindowPointerEvent(PointerPhase Phase, Point Position, Node Target, MouseButton Button = MouseButton.Left,
    Modifiers Modifiers = Modifiers.None, PointerKind Pointer = PointerKind.Mouse)
{
    /// <summary>
    /// Gets or initializes the modal layer that kept the pointer from what is under it
    /// (<see cref="ModalMode.BlockPointer"/>), when one did.
    /// </summary>
    /// <value>The layer's node, or <see langword="default"/> when no layer blocked the pointer. When it is set,
    /// <see cref="Target"/> is <see langword="default"/>.</value>
    /// <remarks>
    /// A modal dialog closes on a press its own layer blocked, not on one a menu opened inside it blocked.
    /// </remarks>
    public Node BlockedBy { get; init; }

    /// <summary>Gets or initializes which pointer it was, so that several fingers can be told apart.</summary>
    /// <value>0 for the mouse, a pen, and the one touch a platform reports as a pointer; 1 and up for the fingers of a platform that tracks each touch. The default is 0.</value>
    /// <remarks>What follows a press through its moves to its release checks that each is of the pointer that pressed.</remarks>
    public byte PointerId { get; init; }

    /// <summary>Gets or initializes a value indicating whether the platform took the touch back, for <see cref="PointerPhase.Up"/>.</summary>
    /// <value><see langword="true"/> if the press ended without being let go (<see cref="MouseUpEvent.IsCanceled"/>); otherwise, <see langword="false"/>. The default is <see langword="false"/>.</value>
    /// <remarks>End what the press began, and do none of what letting go would do.</remarks>
    public bool IsCanceled { get; init; }
}

/// <summary>
/// Provides input a node hears from anywhere in its window, not only from what is under the pointer or holds focus.
/// </summary>
/// <remarks>
/// A popup uses it: it closes on a press outside it and on Escape wherever focus is, and follows the pointer on its way
/// to it.
/// </remarks>
public static class WindowInput
{
    /// <summary>
    /// Hears every press, move and release of the pointer in the node's window, and its leaving the window, for as long
    /// as the node is alive.
    /// </summary>
    /// <param name="node">The node that hears.</param>
    /// <param name="handler">Called with each event.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Handlers run after the nodes under the pointer have had the event, the newest of them first. A popup tells from
    /// <see cref="WindowPointerEvent.Target"/> whether a press is outside it (<see cref="Contains"/>). A press on a
    /// window scrollbar is not reported.
    /// </remarks>
    public static Node OnWindowPointer(this Node node, Action<WindowPointerEvent> handler)
    {
        node.Store.AddWindowPointer(node, handler);
        return node;
    }

    /// <summary>
    /// Hears the keys pressed in the node's window that nothing on the way up from the focused node took, for as long
    /// as the node is alive.
    /// </summary>
    /// <param name="node">The node that hears.</param>
    /// <param name="handler">Called with each key; returns <see langword="true"/> if it took the key.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Keys come here after the focused node's key handlers and key bindings, the newest of these handlers first, until
    /// one returns <see langword="true"/>. Tab, and Enter and Space on a button, come after these. A popup closes on
    /// Escape this way wherever focus is.
    /// </remarks>
    public static Node OnWindowKeyDown(this Node node, Func<KeyDownEvent, bool> handler)
    {
        node.Store.AddWindowKey(node, handler);
        return node;
    }

    /// <summary>
    /// Hears a double tap on a pen's side and a squeeze of it while the node's window is in front, for as long as the
    /// node is alive.
    /// </summary>
    /// <param name="node">The node that hears.</param>
    /// <param name="handler">Called with each gesture; returns <see langword="true"/> if it took it.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The hand makes them away from the screen, so they go to no node under the pen: the newest of these handlers has
    /// them first, until one returns <see langword="true"/>. Do what <see cref="PenGestureEvent.Action"/> says, as
    /// <see cref="PenGesturePhase.Ended"/> comes. Only iOS sends them, for an Apple Pencil that has them.
    /// </remarks>
    public static Node OnPenGesture(this Node node, Func<PenGestureEvent, bool> handler)
    {
        node.Store.AddPenGesture(node, handler);
        return node;
    }

    /// <summary>Hears focus move anywhere in the node's window, for as long as the node is alive.</summary>
    /// <param name="node">The node that hears.</param>
    /// <param name="handler">Called after focus moves, with the node that now holds it, or <see langword="default"/>
    /// when nothing does.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The newest of these handlers runs first. A popup closes when focus leaves it this way. When the node that holds focus
    /// is freed, they hear first that nothing does, and may focus what came in its place; if none does, focus goes to the
    /// nearest node around it that can have it.
    /// </remarks>
    public static Node OnWindowFocus(this Node node, Action<Node> handler)
    {
        node.Store.AddWindowFocus(node, handler);
        return node;
    }

    /// <summary>
    /// Hears that something in the node is to be scrolled into view, by Tab, an arrow key, a screen reader or
    /// <see cref="Node.ScrollIntoView"/>, for as long as the node is alive.
    /// </summary>
    /// <param name="node">The node that hears.</param>
    /// <param name="handler">Called with the node that is to show, before any view scrolls to it.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The newest of these handlers runs first. It is for what hides a part of its content in another way than by
    /// scrolling: a sheet that stands half open opens further when Tab reaches what is under its edge. The handler can ask for
    /// something else to show, such as the header of a section: that isn't told to it again, only to the others.
    /// </remarks>
    public static Node OnScrollIntoView(this Node node, Action<Node> handler)
    {
        node.Store.AddShows(node, handler);
        return node;
    }

    /// <summary>
    /// Hears the node's window become the active one, the one the keyboard goes to, or stop being it, for as long as
    /// the node is alive.
    /// </summary>
    /// <param name="node">The node that hears.</param>
    /// <param name="handler">Called with <see langword="true"/> when the window becomes active and
    /// <see langword="false"/> when it stops being active.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The newest of these handlers runs first. Toasts wait this way while the app is in the background.
    /// </remarks>
    public static Node OnWindowActive(this Node node, Action<bool> handler)
    {
        node.Store.AddWindowActive(node, handler);
        return node;
    }

    /// <summary>Returns whether the node's window is the active one, the one the keyboard goes to.</summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> if the node's window is active; <see langword="false"/> if it is not, or the
    /// node is in no window.</returns>
    public static bool IsWindowActive(this Node node) => node.Store.WindowIsActive(node.Store.Check(node));

    /// <summary>
    /// Returns where Tab, or Shift+Tab, would put focus from <paramref name="node"/>, as the window walks it.
    /// </summary>
    /// <param name="node">The node to start from.</param>
    /// <param name="backward"><see langword="true"/> for Shift+Tab; <see langword="false"/> for Tab.</param>
    /// <returns>The next stop in Tab order, round past either end, within the modal layer that keeps Tab to itself;
    /// <see langword="default"/> when there is none or the node is in no window.</returns>
    /// <remarks>A part that sends Tab somewhere else at its edges asks this first.</remarks>
    public static Node NextTabStop(this Node node, bool backward = false) => node.Store.NextTabStop(node.Store.Check(node), backward);

    /// <summary>
    /// Returns whether the node holds focus that came from the keyboard (Tab, an arrow key, an assistive technology),
    /// not from a press.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> if the node holds focus from the keyboard; otherwise,
    /// <see langword="false"/>.</returns>
    /// <remarks>
    /// It is what the node's <see cref="NodeStates.FocusVisible"/> state says, for nodes with no state styles too. A
    /// tooltip opens on such focus only.
    /// </remarks>
    public static bool IsFocusVisible(this Node node) => node.Store.IsFocusVisible(node.Store.Check(node));

    /// <summary>Returns whether <paramref name="other"/> is <paramref name="node"/> or inside it in the tree.</summary>
    /// <param name="node">The node that may hold the other.</param>
    /// <param name="other">The node to look for.</param>
    /// <returns><see langword="true"/> if <paramref name="other"/> is <paramref name="node"/> or one of its
    /// descendants; otherwise, <see langword="false"/>.</returns>
    /// <remarks>It looks at the tree, not at where nodes are drawn.</remarks>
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

    /// <summary>Focuses the first Tab stop inside the node, in Tab order, as Tab would reach it.</summary>
    /// <param name="node">The node to look inside.</param>
    /// <returns><see langword="true"/> if a stop was focused; <see langword="false"/>, focusing nothing, when there is
    /// none.</returns>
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
    /// Lets Tab and Shift+Tab reach the stops inside the node right after <paramref name="anchor"/> and what it holds,
    /// rather than where the node sits in the tree.
    /// </summary>
    /// <param name="node">The node whose stops move in Tab order.</param>
    /// <param name="anchor">The node they come after, or <see langword="default"/> to put them back where the node
    /// sits.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A popup several triggers share, built in one place, comes next after the trigger it is open on this way. Only
    /// the Tab order changes; the tree, layout and the order assistive technology reads in stay as they are. An anchor
    /// that Tab doesn't walk through (inside a hidden box, or outside a modal layer that keeps Tab to itself) leaves
    /// the node where it sits.
    /// </remarks>
    public static Node TabOrderAfter(this Node node, Node anchor)
    {
        node.Store.SetTabAfter(node.Store.Check(node), anchor);
        return node;
    }

    /// <summary>
    /// Makes the node and what it holds inert: still drawn and laid out, but the pointer passes through them, Tab
    /// passes them by, and assistive technology doesn't hear them, as HTML's <c>inert</c> does.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="on"><see langword="true"/> to make it inert; <see langword="false"/> to undo it.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// <para>It is for something on its way out that lies over what is coming in, such as a panel fading as the next one
    /// shows.</para>
    /// <para>A popup built in it that is open stays in reach, since it shows over the window and not in the node. One in a popup
    /// that closes, or on a screen of a stack that leaves, goes with that.</para>
    /// </remarks>
    public static Node Inert(this Node node, bool on = true)
    {
        node.Store.Declare(node, Declared.Inert);
        node.Store.SetInert(node, on);
        return node;
    }

    /// <summary>
    /// Makes the node inert while <paramref name="on"/> says so, as <see cref="Inert(Node, bool)"/> does.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="on">Computes whether the node is inert.</param>
    /// <returns>The node.</returns>
    public static Node Inert(this Node node, Func<bool> on)
    {
        node.Store.Declare(node, Declared.Inert, on, static (n, v) => n.Store.SetInert(n, v));
        return node;
    }

    /// <summary>The same, with the popups built in the node.</summary>
    internal static Node InertWithPopups(this Node node, Func<bool> on)
    {
        node.Store.Declare(node, Declared.Inert, on, static (n, v) => n.Store.SetInert(n, v, withPopups: true));
        return node;
    }

    /// <summary>
    /// Returns whether the node is in a window's tree now: built and attached, so that it can take focus and be laid
    /// out.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> if the node is alive and in a window; otherwise,
    /// <see langword="false"/>.</returns>
    public static bool IsInWindow(this Node node) => node.IsAlive && node.Store.InWindow(node.Id);

    /// <summary>
    /// Returns whether a person can get to the node now: it is in a window, and neither hidden, disabled nor inert, nor in
    /// something that is, nor shut out by a dialog.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> if the person can get to the node; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// Ask it in a handler from <see cref="OnWindowKeyDown"/>, which hears keys whatever covers the node: a page's shortcut
    /// isn't meant for it while a sheet lies over it, or another tab shows.
    /// </remarks>
    public static bool IsInReach(this Node node) => node.IsAlive && node.Store.InReachOfPerson(node.Id);

    /// <summary>
    /// Returns whether Escape closes something the node is in: a popup or dialog that is open, or a dialog or window with a
    /// button marked by <see cref="Node.CancelButton"/>.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> if Escape closes something around the node; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// Keys reach the node that has focus before what it is in. A control with a use of its own for Escape, such as clearing
    /// what was typed, asks this as it hears the key and leaves it alone when the answer is yes, so that one Escape closes the
    /// popup and the person's choices stay. Combo boxes and lists do. What closes on its own inside the control, such as an open
    /// list of suggestions, still goes first.
    /// </remarks>
    public static bool EscapeClosesAround(this Node node) => node.IsAlive && node.Store.EscapeClosesAround(node.Id);

    /// <summary>Returns the node that holds focus in <paramref name="node"/>'s window.</summary>
    /// <param name="node">A node in the window.</param>
    /// <returns>The focused node; <see langword="default"/> when none is or the node is in no window.</returns>
    public static Node FocusedInWindow(this Node node) => node.Store.FocusedIn(node.Store.Check(node));

    /// <summary>
    /// Returns whether a press on the node does something of its own: it takes clicks or presses, holds text to edit or
    /// select, or takes focus.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> if the node takes presses of its own; otherwise,
    /// <see langword="false"/>.</returns>
    /// <remarks>A drawer doesn't start a mouse swipe on such a node.</remarks>
    public static bool IsInteractive(this Node node)
    {
        var store = node.Store;
        int id = store.Check(node);
        return (store.Ui[id].Flags & (UiFlags.Focusable | UiFlags.Editor | UiFlags.Selectable)) != 0
            || store.HasClick(id) || store.MouseDownHandler(id) != null;
    }

    /// <summary>
    /// Lets the press going on in the node's window click nothing when it is let go, because it became something else,
    /// such as a drawer swiped by it.
    /// </summary>
    /// <param name="node">A node in the window. Where several fingers press, it is the presses on this node that click nothing; if none is, every press in the window.</param>
    /// <remarks>The nodes the press went through still hear the button come up.</remarks>
    public static void CancelClick(this Node node) => node.Store.CancelClick(node.Store.Check(node));
}

internal sealed partial class UiStore
{
    readonly List<(Node Node, Action<WindowPointerEvent> Handler)> _windowPointers = new();
    readonly List<(Node Node, Func<KeyDownEvent, bool> Handler)> _windowKeys = new();
    readonly List<(Node Node, Func<PenGestureEvent, bool> Handler)> _penGestures = new();
    int _pointersSweepAt = SweepFloor, _pensSweepAt = SweepFloor, _keysSweepAt = SweepFloor, _focusSweepAt = SweepFloor, _showsSweepAt = SweepFloor, _activeSweepAt = SweepFloor;

    /// <summary>
    /// The window-wide handlers of nodes that have gone are dropped as events go past them, but a kind of event that
    /// never comes again would leave them, and with them all their handlers hold, such as a closed window's model. So
    /// adding one also drops the gone ones once a list has doubled since it last did, and closing a window or trimming
    /// drops them all: a list holds at most about twice the handlers of the nodes alive.
    /// </summary>
    const int SweepFloor = 16;

    static void Add<T>(List<(Node Node, T Handler)> list, ref int sweepAt, Node node, T handler)
    {
        if (list.Count >= sweepAt)
        {
            Sweep(list, ref sweepAt);
        }

        list.Add((node, handler));
    }

    static void Sweep<T>(List<(Node Node, T Handler)> list, ref int sweepAt)
    {
        int kept = 0;
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Node.IsAlive)
            {
                list[kept++] = list[i];
            }
        }

        list.RemoveRange(kept, list.Count - kept);
        sweepAt = Math.Max(SweepFloor, kept * 2);
    }

    /// <summary>How many window-wide handlers are held, of every kind, gone nodes' included.</summary>
    internal int WindowHandlerCount => _windowPointers.Count + _windowKeys.Count + _penGestures.Count + _windowFocus.Count + _shows.Count + _windowActive.Count;

    /// <summary>Drop the window-wide handlers of every node that has gone.</summary>
    internal void SweepWindowHandlers()
    {
        Sweep(_windowPointers, ref _pointersSweepAt);
        Sweep(_windowKeys, ref _keysSweepAt);
        Sweep(_penGestures, ref _pensSweepAt);
        Sweep(_windowFocus, ref _focusSweepAt);
        Sweep(_shows, ref _showsSweepAt);
        Sweep(_windowActive, ref _activeSweepAt);
    }

    internal void AddWindowPointer(Node node, Action<WindowPointerEvent> handler)
    {
        Check(node);
        Add(_windowPointers, ref _pointersSweepAt, node, handler);
    }

    internal void AddWindowKey(Node node, Func<KeyDownEvent, bool> handler)
    {
        Check(node);
        Add(_windowKeys, ref _keysSweepAt, node, handler);
    }

    internal bool HasPenGestures => _penGestures.Count != 0;

    internal void AddPenGesture(Node node, Func<PenGestureEvent, bool> handler)
    {
        Check(node);
        Add(_penGestures, ref _pensSweepAt, node, handler);
    }

    readonly List<(Node Node, Action<Node> Handler)> _windowFocus = new();

    internal void AddWindowFocus(Node node, Action<Node> handler)
    {
        Check(node);
        Add(_windowFocus, ref _focusSweepAt, node, handler);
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

    readonly List<(Node Node, Action<Node> Handler)> _shows = new();

    /// <summary>The handlers of <see cref="_shows"/> that run now, one called from the other.</summary>
    readonly List<(Node Node, Action<Node> Handler)> _showing = new();

    internal void AddShows(Node node, Action<Node> handler)
    {
        Check(node);
        Add(_shows, ref _showsSweepAt, node, handler);
    }

    /// <summary><paramref name="shown"/> is to be scrolled into view: tell the nodes around it that listen, newest first.</summary>
    /// <remarks>What a handler asks to show itself isn't told to it again, only to the others.</remarks>
    internal void WillShow(SignalWindow window, Node shown)
    {
        for (int i = _shows.Count - 1; i >= 0; i--)
        {
            if (i >= _shows.Count)
            {
                continue;
            }

            var (node, handler) = _shows[i];
            if (!node.IsAlive) { _shows.RemoveAt(i); continue; }
            if (!node.Contains(shown) || _showing.Contains((node, handler)))
            {
                continue;
            }

            _showing.Add((node, handler));
            try
            {
                window.RunWindowFocus(node, handler, shown);
            }
            finally
            {
                _showing.RemoveAt(_showing.Count - 1);
            }
        }
    }

    readonly List<(Node Node, Action<bool> Handler)> _windowActive = new();

    internal bool HasWindowActive => _windowActive.Count != 0;

    internal void AddWindowActive(Node node, Action<bool> handler)
    {
        Check(node);
        Add(_windowActive, ref _activeSweepAt, node, handler);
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

    internal bool HasWindowPointers => _windowPointers.Count != 0 || HasTips;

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

    /// <summary>Offer a gesture on a pen to the window's handlers of them, newest first, until one takes it.</summary>
    internal bool PenGesture(SignalWindow window, in PenGestureEvent e)
    {
        for (int i = _penGestures.Count - 1; i >= 0; i--)
        {
            if (i >= _penGestures.Count)
            {
                continue;
            }

            var (node, handler) = _penGestures[i];
            if (!node.IsAlive) { _penGestures.RemoveAt(i); continue; }
            if (window.Holds(node.Id) && window.RunPenGesture(node, handler, e))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether <paramref name="a"/> comes before <paramref name="b"/> in the tree, a node before what it holds.</summary>
    internal bool Precedes(int a, int b)
    {
        int up = Depth(a), over = Depth(b), x = a, y = b;
        bool shallower = up < over;
        for (; up > over; up--)
        {
            x = Tree.Parent(x);
        }

        for (; over > up; over--)
        {
            y = Tree.Parent(y);
        }

        if (x == y)
        {
            return shallower;
        }

        while (Tree.Parent(x) != Tree.Parent(y))
        {
            x = Tree.Parent(x);
            y = Tree.Parent(y);
        }

        for (int next = Tree.NextSibling(x); next != 0; next = Tree.NextSibling(next))
        {
            if (next == y)
            {
                return true;
            }
        }

        return false;

        int Depth(int id)
        {
            int depth = 0;
            for (; id != 0; id = Tree.Parent(id))
            {
                depth++;
            }

            return depth;
        }
    }

    Dictionary<int, (Node Host, Popup Popup)>? _popups;

    /// <summary><paramref name="host"/> holds the parts of <paramref name="popup"/>.</summary>
    internal void HoldPopup(Node host, Popup popup) => (_popups ??= new())[host.Id] = (host, popup);

    internal void FocusPopupInFrame(Node host, Popup popup)
    {
        if (_windows.TryGetValue(RootOf(host.Id), out var window))
        {
            window.PendingPopupFocus = popup;
        }
    }

    internal void DropPopup(Node host)
    {
        if (_popups!.TryGetValue(host.Id, out var held) && held.Host == host)
        {
            _popups.Remove(host.Id);
        }
    }

    /// <summary>Whether a node is in a popup that is open, or in a dialog or window with a button Escape presses.</summary>
    internal bool EscapeClosesAround(int id)
    {
        int top = id;
        for (int n = id; n != 0; n = Tree.Parent(n))
        {
            if (_popups is not null && _popups.TryGetValue(n, out var held) && held.Host.IsAlive && held.Popup.IsOpenNow)
            {
                return true;
            }

            top = n;
        }

        return _windows.TryGetValue(top, out var window) && DialogButtonIn(window.DialogScope(), DialogButtonRole.Cancel) != 0;
    }

    /// <summary>
    /// Whether <paramref name="id"/> is <paramref name="top"/>, inside it, or in a popup opened from inside it: a select's list
    /// belongs to the select, though it sits beside it in the tree.
    /// </summary>
    internal bool BelongsTo(int id, int top)
    {
        for (int hops = 0; id != 0 && hops < 64; hops++)
        {
            Node opener = default;
            for (; id != 0; id = Tree.Parent(id))
            {
                if (id == top)
                {
                    return true;
                }

                if (_popups is not null && _popups.TryGetValue(id, out var held) && held.Host.IsAlive && held.Popup.ActiveTriggerNow is { IsAlive: true } trigger)
                {
                    opener = trigger;
                    break;
                }
            }

            id = opener.IsAlive ? opener.Id : 0;
        }

        return false;
    }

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

    internal bool TabOpenAbove(int id, int root)
    {
        bool front = IsInFront(id);
        for (int n = Tree.Parent(id); n != 0 && n != root; n = Tree.Parent(n))
        {
            if (Tree.StyleOf(n).Hidden || (Ui[n].Flags & UiFlags.Disabled) != 0 || CutsOff(n, ref front))
            {
                return false;
            }
        }

        return true;
    }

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

    /// <summary>Whether a walk down the tree has nothing to look for in an inert node: no popup built in it shows.</summary>
    internal bool PassesBy(int id, UiFlags flags) => IsInert(id, flags) && !HasFrontIn(id);

    /// <summary>The first Tab stop in <paramref name="top"/>'s subtree, in tree order, skipping hidden and disabled subtrees; 0 when none.</summary>
    internal int FirstTabStop(int top)
    {
        var tree = Tree;
        for (int id = top; id != 0;)
        {
            var flags = Ui[id].Flags;
            bool hidden = tree.StyleOf(id).Hidden || PassesBy(id, flags);
            bool disabled = (flags & UiFlags.Disabled) != 0;
            if (!hidden && (flags & (UiFlags.Focusable | UiFlags.NotTabStop)) == UiFlags.Focusable
                && (!disabled || (flags & UiFlags.FocusableDisabled) != 0) && (!HasFronts || !IsInertWithin(id, top)))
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

    internal bool InReachOfPerson(int id) => _windows.TryGetValue(RootOf(id), out var window) && InReach(id, window.DialogScope());

    internal bool InWindow(int id) => _windows.ContainsKey(RootOf(id));

    /// <summary><paramref name="id"/> is about to leave its window or show something else: focus inside it moves out first.</summary>
    internal void Leaving(int id)
    {
        if (_windows.Count > 0 && _windows.TryGetValue(RootOf(id), out var window))
        {
            window.Leaving(id);
        }

        AnchorsLeaving(id);
    }

    /// <summary><paramref name="id"/> is hidden, or may be: focus inside it moves out, if it doesn't show by the next frame or input.</summary>
    internal void Hides(int id)
    {
        foreach (var (_, window) in _windows)
        {
            window.Focus.Hides(id);
        }
    }

    /// <summary>Whether focus is inside <paramref name="id"/>, or Tab goes on from inside it: what removes many nodes asks first.</summary>
    internal bool FocusMinds(int id)
    {
        foreach (var (_, window) in _windows)
        {
            if (window.Focus.Minds(id))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary><paramref name="id"/> is about to be removed for good, before anything it holds is disposed: what has focus inside it hears that it lost it.</summary>
    /// <param name="id">The node.</param>
    /// <param name="first">The first of the run of siblings removed up to it, or 0 for the node alone.</param>
    internal void Removing(int id, int first = 0)
    {
        foreach (var (_, window) in _windows)
        {
            if (window.Focus.Removing(id, first != 0 ? first : id))
            {
                return;
            }
        }
    }

    HashSet<(int Id, int Gen)>? _outside;
    Signal<int>? _joined;

    /// <summary>
    /// The keymap of the window a node is in, or the thread's default. What follows it before the node is in a window, as a
    /// binding does that is made while its part is built, reads it again once the node is in one.
    /// </summary>
    internal Keymap KeymapOf(int id)
    {
        if (_windows.TryGetValue(RootOf(id), out var window))
        {
            return window.Keymap;
        }

        if (Graph.Listener != 0)
        {
            _ = (_joined ??= new Signal<int>(0)).Value;
            (_outside ??= []).Add((id, Tree.Generation(id)));
        }

        return Keymap.Default;
    }

    /// <summary>Has what read a keymap for a node outside every window read it again, once one of those nodes is in a window. Returns whether one is.</summary>
    internal bool TellJoined()
    {
        if (_outside is not { Count: > 0 } outside)
        {
            return false;
        }

        bool joined = false;
        foreach (var (id, gen) in outside)
        {
            if (!Tree.IsLive(id, gen))
            {
                outside.Remove((id, gen));
            }
            else if (_windows.ContainsKey(RootOf(id)))
            {
                joined = true;
                break;
            }
        }

        if (joined)
        {
            outside.Clear();
            _joined!.Value = _joined.Peek() + 1;
        }

        return joined;
    }

    internal Node FocusedIn(int id) => _windows.TryGetValue(RootOf(id), out var window) ? window.Focused : default;

    /// <summary>Takes focus away in <paramref name="id"/>'s window.</summary>
    internal void ClearFocusIn(int id)
    {
        if (_windows.TryGetValue(RootOf(id), out var window))
        {
            window.ClearFocus();
        }
    }

    /// <summary>The node that most recently had focus in <paramref name="id"/>'s window and still can, outside <paramref name="outside"/>.</summary>
    internal Node RecentFocusIn(int id, Node outside) =>
        _windows.TryGetValue(RootOf(id), out var window) ? window.RecentFocus(outside) : default;

    internal Node HandlerNodeIn(int id) => _windows.TryGetValue(RootOf(id), out var window) ? window.HandlerNode : default;

    internal Node PressTargetIn(int id) => _windows.TryGetValue(RootOf(id), out var window) ? window.PressTarget : default;

    internal void CancelClick(int id)
    {
        if (_windows.TryGetValue(RootOf(id), out var window))
        {
            window.CancelClick(id);
        }
    }
}
