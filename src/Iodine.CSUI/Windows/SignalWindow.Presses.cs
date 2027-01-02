namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    /// <summary>
    /// One pointer's press, from the button going down, or the finger landing, until it comes up: the nodes it went through,
    /// the drag it may become, and where the pointer is. Each finger has its own, so each presses, clicks and drags as if it
    /// were alone. A window makes a pointer's record at its first press and keeps it for the next, so a finger landing on a
    /// warm window allocates nothing.
    /// </summary>
    sealed class PointerPress
    {
        public PointerPress(SignalWindow window, byte id)
        {
            Id = id;
            Held = () => window.Held(this);
        }

        public readonly byte Id;
        public PointerKind Pointer;

        /// <summary>Whether a finger's rules go for the press, as they do for a pen's on a tablet.</summary>
        public bool Touches => PlatformConventions.Current.Touches(Pointer);

        /// <summary>Whether another pointer may have a part in this one's drag: two fingers may, and a finger and a pen don't.</summary>
        public bool Joins(PointerPress other) => Touches && Pointer == other.Pointer;

        /// <summary>What a pen says with the event being delivered, which a pan hears too.</summary>
        public PenInput? Pen;

        /// <summary>The button held, or <see cref="NoButton"/> while the pointer presses nothing.</summary>
        public MouseButton Button = NoButton;

        /// <summary>The enabled nodes the press went through, outermost first, which hear it end.</summary>
        public readonly List<(int Id, int Gen)> Path = new();

        /// <summary>The nodes that show the press.</summary>
        public readonly List<(int Id, int Gen)> Active = new();

        /// <summary>The click count, or 0, which no real press has, once the press can click nothing.</summary>
        public int Clicks;

        /// <summary>The node that hears the pointer's moves wherever it goes.</summary>
        public Node Capture;

        /// <summary>The innermost node the pointer came down on, whatever became of the press.</summary>
        public Node Target;

        /// <summary>Where the pointer is.</summary>
        public Point At;

        /// <summary>The press whose drag this finger has joined, landing in what another finger was dragging already.</summary>
        public PointerPress? Joined;

        public DragContest Contest = new();

        /// <summary>What the long press timer runs, made once.</summary>
        public readonly Action Held;

        public bool IsDown => Button != NoButton;

        /// <summary>Whether the pointer drags something, which hears its moves whatever it passes over.</summary>
        public bool Dragging => Joined != null || Contest.Owner.Kind is not (DragKind.None or DragKind.Held);
    }

    /// <summary>The pointers' records by their numbers, made as each first presses.</summary>
    PointerPress?[]? _presses;

    ReadOnlySpan<PointerPress?> Presses => _presses;

    /// <summary>The pointer whose left button is down as the secondary one, or <see cref="NoPointer"/>.</summary>
    int _secondary = NoPointer;

    const int NoPointer = -1;

    /// <summary>
    /// A press as it is meant: with Control held, the left button is the secondary one on Apple's platforms, so the press opens
    /// a menu and neither clicks, selects nor moves the focus. AppKit leaves this to each view. For the mouse in a Mac's window
    /// SDL has done it (<see cref="IOpenWindow.JudgesClicks"/>), and a left button there is one: judged again by the keys held now,
    /// a click followed at once by a shortcut with Control would turn into a right click. This is for a pen, and every other host.
    /// </summary>
    MouseDownEvent Meant(in MouseDownEvent d)
    {
        if (d.Button != MouseButton.Left)
        {
            return d;
        }

        var conventions = PlatformConventions.Current;
        if ((d.Modifiers & Modifiers.Control) == 0 || !conventions.Platform.IsApple() || conventions.Touches(d.Pointer)
            || (d.Pointer == PointerKind.Mouse && _host is IOpenWindow { JudgesClicks: true }))
        {
            _secondary = _secondary == d.PointerId ? NoPointer : _secondary;
            return d;
        }

        _secondary = d.PointerId;
        return d with { Button = MouseButton.Right };
    }

    /// <summary>The left button coming up is the one that went down, whether or not Control is still held.</summary>
    MouseUpEvent Meant(in MouseUpEvent u)
    {
        if (u.Button != MouseButton.Left || u.PointerId != _secondary)
        {
            return u;
        }

        _secondary = NoPointer;
        return u with { Button = MouseButton.Right };
    }

    /// <summary>A pointer's record, or null if it has pressed nothing yet.</summary>
    PointerPress? PressOf(byte pointer) => _presses is { } all && pointer < all.Length ? all[pointer] : null;

    PointerPress PressFor(byte pointer)
    {
        if (_presses is not { } all || pointer >= all.Length)
        {
            Array.Resize(ref _presses, pointer + 1);
        }

        return _presses[pointer] ??= new PointerPress(this, pointer);
    }

    /// <summary>Whether the pointer that hovers scrolls a view or carries something: what it passes over meanwhile isn't hovered.</summary>
    bool HoverWaits => PressOf(0) is { Contest.Owner.Kind: DragKind.Scroll or DragKind.Source };

    /// <summary>The node that holds the mouse, for its shape and the inspector.</summary>
    Node HeldNode => PressOf(0) is { Capture.IsAlive: true } p ? p.Capture : default;

    void ClearPressed()
    {
        foreach (var p in Presses)
        {
            if (p != null)
            {
                ClearPressed(p);
            }
        }
    }

    /// <summary>The nodes a press shows on stop showing it, but for those another finger still presses.</summary>
    void ClearPressed(PointerPress p)
    {
        for (int i = p.Active.Count - 1; i >= 0; i--)
        {
            var node = p.Active[i];
            p.Active.RemoveAt(i);
            Unpress(node);
        }
    }

    void Unpress((int Id, int Gen) node)
    {
        if (!_store.Tree.IsLive(node.Id, node.Gen))
        {
            return;
        }

        foreach (var other in Presses)
        {
            if (other != null && other.Active.Contains(node))
            {
                return;
            }
        }

        _store.SetState(node.Id, NodeStates.Active, false);
        PressGlass(node.Id, down: false, default);
    }

    /// <summary>Forget every press without telling anybody, as the tree they went through is freed.</summary>
    void DropPresses()
    {
        foreach (var p in Presses)
        {
            Drop(p);
        }

        Drop(_gestures?.Trackpad);
        _gestures?.ForgetFingers();
    }

    static void Drop(PointerPress? p)
    {
        if (p == null)
        {
            return;
        }

        p.Contest.Clear();
        p.Path.Clear();
        p.Active.Clear();
        (p.Button, p.Clicks, p.Capture, p.Target, p.Joined, p.Pen) = (NoButton, 0, default, default, null, null);
    }

    /// <summary>
    /// The presses on a node became something else (a swipe), or every press, if none is on it: letting go clicks nothing.
    /// </summary>
    internal void CancelClick(int id)
    {
        bool found = false;
        foreach (var p in Presses)
        {
            if (p is { IsDown: true, Target.IsAlive: true } && _store.Within(p.Target.Id, id))
            {
                found = true;
                p.Clicks = 0;
                ClearPressed(p);
            }
        }

        if (found)
        {
            return;
        }

        foreach (var p in Presses)
        {
            if (p != null)
            {
                p.Clicks = 0;
                ClearPressed(p);
            }
        }
    }

    /// <summary>
    /// A finger landed: where another is dragging the node it landed in, or a node around it, it has a part in that drag and
    /// presses nothing. A pen has no part in a finger's drag, nor a finger in a pen's: the hand that writes rests on the screen.
    /// </summary>
    bool JoinDrag(PointerPress p)
    {
        for (int i = _path.Count - 1; i >= 0; i--)
        {
            if (At(_path, i) is { IsAlive: true } n && DragOn(n.Id, p) is { } lead)
            {
                Join(p, lead);
                return true;
            }
        }

        return false;
    }

    /// <summary>The finger whose drag <paramref name="id"/> has, other than <paramref name="but"/>.</summary>
    PointerPress? DragOn(int id, PointerPress but)
    {
        foreach (var q in Presses)
        {
            if (q != null && q != but && q.Joins(but) && q.Contest.Owner.Kind is DragKind.Pan or DragKind.Source or DragKind.Scroll or DragKind.Text
                && q.Contest.Owner.Node.IsAlive && q.Contest.Owner.Node.Id == id)
            {
                return q;
            }
        }

        return null;
    }

    /// <summary>
    /// A finger joins another's drag. A view follows the middle of the fingers on it, which jumps as one lands or lifts: the
    /// drag is counted from as far away, so neither the view nor its speed jumps with it.
    /// </summary>
    void Join(PointerPress p, PointerPress lead)
    {
        p.Contest.Clear();
        p.Clicks = 0;
        var before = Middle(lead);
        p.Joined = lead;
        lead.Contest.Shift(Middle(lead) - before);
    }

    /// <summary>
    /// A finger lifts from a drag it has with others. The view it scrolled goes on with those left, whichever of them began
    /// it; a node that pans follows its first finger alone, so its pan ends with that one. Returns whether the finger had no
    /// more to end than its part.
    /// </summary>
    bool LeaveDrag(PointerPress p)
    {
        if (p.Joined is { } lead)
        {
            var before = Middle(lead);
            lead.Contest.Sample(EventTime, before);
            p.Joined = null;
            lead.Contest.Shift(Middle(lead) - before);
            return true;
        }

        PointerPress? next = null;
        var middle = Middle(p);
        bool scrolls = p.Contest.Scrolls;
        foreach (var q in Presses)
        {
            if (q == null || q.Joined != p)
            {
                continue;
            }

            if (!scrolls)
            {
                q.Joined = null;
            }
            else if (next == null)
            {
                next = q;
                q.Joined = null;
            }
            else
            {
                q.Joined = next;
            }
        }

        if (next == null)
        {
            return false;
        }

        p.Contest.Sample(EventTime, middle);
        (p.Contest, next.Contest) = (next.Contest, p.Contest);
        next.Contest.Shift(Middle(next) - middle);
        HandOverStretches(p, next);
        return true;
    }

    /// <summary>Where a drag is: the middle of the fingers scrolling a view, or the one pointer that drags anything else.</summary>
    Point Middle(PointerPress lead)
    {
        if (!lead.Contest.Scrolls)
        {
            return lead.At;
        }

        Point sum = lead.At;
        int count = 1;
        foreach (var q in Presses)
        {
            if (q != null && q.Joined == lead)
            {
                sum += q.At;
                count++;
            }
        }

        return count == 1 ? sum : new Point(sum.X / count, sum.Y / count);
    }

    /// <summary>
    /// A finger came down on a view that was coasting or springing back: it stops the view where it is, and presses nothing.
    /// </summary>
    bool CatchViews(PointerPress p)
    {
        bool caught = false;
        for (int i = 0; i < _path.Count; i++)
        {
            if (At(_path, i) is { IsAlive: true } n)
            {
                caught |= _motionField?.StopFling(n.Id) ?? false;
                caught |= HoldStretch(n.Id, p);
            }
        }

        return caught;
    }

    /// <summary>
    /// A finger lifted as a tap: focus goes to what it tapped, or nowhere, and a field's caret to where it tapped. A mouse
    /// does both as its button goes down, but until a finger lifts it may be about to scroll, and a field that took focus
    /// then would bring up the keyboard under every scroll that began on one. Text that a host edits itself takes its taps from
    /// the host.
    /// </summary>
    void Tapped(PointerPress p, in MouseUpEvent u)
    {
        var by = u.Position - p.Contest.Start;
        bool still = MathF.Max(MathF.Abs(by.X), MathF.Abs(by.Y)) <= HoldSlop;
        var focus = FocusableAt(out bool keep);
        var hosted = _textClient?.Node ?? default;
        if (!keep && (focus.IsAlive ? _store.IsDisabled(focus.Id) || p.Path.Contains((focus.Id, focus.Gen)) && (still || _store.HasClick(focus.Id)) : still))
        {
            SetPointerFocus(focus);
        }

        if (!still || focus.IsAlive && hosted == focus && _windowHost!.CoversText)
        {
            return;
        }

        if (focus.IsAlive && hosted == focus)
        {
            _windowHost!.TextTapped();
        }

        for (int i = _path.Count - 1; i >= 0; i--)
        {
            var n = At(_path, i);
            if (n.IsAlive && p.Path.Contains((n.Id, n.Gen)) && !_store.IsDisabled(n.Id) && TextPressed(n, focus, u.Position, p.Clicks, u.Modifiers))
            {
                ReleaseTextDrag(n.Id);
                return;
            }
        }
    }

    /// <summary>
    /// What a press at the hit path moves focus to: the innermost node that takes it, unless one inside it keeps focus where it
    /// is, as a screen that leaves does, and so does a control in a list's row that takes presses and not focus.
    /// </summary>
    Node FocusableAt(out bool keep)
    {
        keep = false;
        var part = RowPart.None;
        for (int i = _path.Count - 1; i >= 0; i--)
        {
            var n = At(_path, i);
            if (!n.IsAlive)
            {
                continue;
            }

            var flags = _store.Ui[n.Id].Flags;
            if ((flags & UiFlags.KeepsFocus) != 0 || _store.IsInert(n.Id, flags))
            {
                keep = true;
                return default;
            }

            if ((flags & UiFlags.Focusable) != 0)
            {
                keep = part == RowPart.Control && _store.IsRow(n);
                return keep ? default : n;
            }

            if (part == RowPart.None)
            {
                part = _store.RowPartOf(n.Id);
            }
        }

        return default;
    }

    /// <summary>Give a press to a field or selectable text, which places its caret or selects. Returns whether the node is one.</summary>
    bool TextPressed(Node n, Node focus, Point at, int clicks, Modifiers modifiers)
    {
        var flags = _store.Ui[n.Id].Flags;
        if ((flags & UiFlags.Editor) != 0)
        {
            _store.EditorPointerDown(n.Id, at, clicks, extend: (modifiers & Modifiers.Shift) != 0);
            ResetBlink();
            return true;
        }

        if ((flags & UiFlags.Selectable) == 0 || focus.IsAlive && focus != n)
        {
            return false;
        }

        _store.SelectablePointerDown(n.Id, at, clicks, extend: (modifiers & Modifiers.Shift) != 0);
        return true;
    }
}
