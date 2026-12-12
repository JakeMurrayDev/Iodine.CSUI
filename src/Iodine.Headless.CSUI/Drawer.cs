using System.Diagnostics;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>The way a drawer is swiped to close it: the edge of the window it sits against, as <see cref="Down"/> for a sheet at the bottom.</summary>
public enum SwipeDirection : byte
{
    /// <summary>It sits at the bottom and is swiped down to close.</summary>
    Down,
    /// <summary>It sits at the top and is swiped up to close.</summary>
    Up,
    /// <summary>It sits at the left and is swiped left to close.</summary>
    Left,
    /// <summary>It sits at the right and is swiped right to close.</summary>
    Right,
}

/// <summary>
/// A dialog that slides in from an edge of the window and follows the pointer back out: a sheet of actions, a filter
/// panel, a menu on a phone. It is a <see cref="Dialog"/> in all else (modal by default, focus held, Escape closes the one
/// on top), and its popup can be swiped toward its edge (<see cref="SwipeDirection"/>) to close it: a flick, or a drag past
/// half its size. Pulled the other way it resists. A sheet that swipes up or down can rest at <see cref="SnapPoints"/>,
/// part open; a <see cref="SwipeArea"/> at the edge pulls it open. The popup is moved along its axis by the drawer (a
/// transform: off its edge while it opens and closes, with the pointer while swiped), so a transition on
/// <see cref="StyleProps.Transform"/> animates it; while it is swiped its parts hold <see cref="NodeStates.Dragging"/> and
/// <see cref="NodeStates.Instant"/>, and follow the pointer at once.
/// <code>
/// var sheet = new Drawer();
/// Div().Children(
///     sheet.Trigger(Div().Child(Text("Filters"))),
///     sheet.Portal(() => Div().Children(
///         sheet.Backdrop(Div().Bg(t => t.Overlay).Opacity(() => sheet.Progress)),
///         sheet.Popup(Div().Fixed().Left(0).Right(0).Bottom(0).P(24)
///             .Transition(StyleProps.Transform, 300, Easing.EaseOut).Children(
///                 sheet.Title(Text("Filters")),
///                 sheet.Close(Div().Child(Text("Done")))))));
/// </code>
/// </summary>
public sealed class Drawer
{
    // Pixels and pixels per millisecond.
    const float Slop = 6, Bias = 2, ReverseCancel = 10, FlickSpeed = 0.5f, PullSpeed = 0.1f, PullFallback = 40,
        NestedSwipe = 10, MaxProjectedSpeed = 4, Projection = 300, MinSampleMs = 4, MinGestureMs = 50, FreshSampleMs = 80;

    static readonly Context<Drawer?> ParentDrawer = new(null);

    readonly Popup _store;
    readonly Signal<float?> _snap = Signal<float?>(null);
    readonly Signal<float> _move = Signal(0f), _strength = Signal(1f), _front = Signal(0f), _pulled = Signal(-1f);
    readonly Signal<bool> _nestedSwiping = Signal(false);
    float[] _points = [];
    float? _defaultSnap;
    Node _popup, _content, _swipeArea;
    Drawer? _parent, _frontFrom;
    DrawerProvider? _provider;

    // The gesture: where it began and was last heard, and what it has done.
    bool _tracking, _fromArea, _reversed;
    PointerKind _pointer;
    Point _start;
    long _startAt, _lastAt;
    float _lastAlong, _velocity, _maxAlong, _baseOffset;

    /// <summary>A drawer that keeps its own state, starting open or not.</summary>
    public Drawer(bool open = false) : this(Signal(open)) { }

    /// <summary>A drawer whose state is <paramref name="open"/>: it reads and sets that signal.</summary>
    public Drawer(Signal<bool> open)
    {
        _store = Dialog.OverWindow(open);
        _store.Settled = Settled;
    }

    /// <summary>Asked before it opens or closes, with why (<see cref="ChangeReason.Swipe"/> for a swipe). Cancel to keep it as it is.</summary>
    public ChangeHandler<bool>? OnChange { get => _store.OnChange; init => _store.OnChange = value; }

    /// <summary>Called once it has finished opening or closing, its transitions done, with whether it opened.</summary>
    public Action<bool>? OnChangeComplete { get => _store.Completed; init => _store.Completed = value; }

    /// <summary>How it holds the window while open (see <see cref="Dialog.Modal"/>): <see cref="PopupModal.Modal"/> by default.</summary>
    public PopupModal Modal { get => _store.Modality; init => _store.Modality = value; }

    /// <summary>A press outside leaves it open: Escape, a swipe, a <see cref="Close"/> part, its trigger or code close it.</summary>
    public bool DisablePointerDismissal { get => !_store.PointerDismissal; init => _store.PointerDismissal = !value; }

    /// <summary>Where focus goes as it opens, given what opened it (null: code or a swipe): by default the popup itself.</summary>
    public Func<PointerKind?, Node>? InitialFocus { get => _store.InitialFocusTo; init => _store.InitialFocusTo = value; }

    /// <summary>Where focus goes as it closes (see <see cref="Dialog.FinalFocus"/>).</summary>
    public Func<PointerKind?, Node>? FinalFocus { get => _store.FinalFocusTo; init => _store.FinalFocusTo = value; }

    /// <summary>Draw order among overlays: higher above lower, then in tree order.</summary>
    public int Layer { get => _store.Layer; init => _store.Layer = value; }

    /// <summary>The way it is swiped to close: the edge it sits against. Down by default.</summary>
    public SwipeDirection SwipeDirection { get; init; }

    /// <summary>
    /// How far open it can rest, for a drawer swiped up or down: each a fraction of the window's height (1 or less) or
    /// pixels (more than 1), smallest first. A swipe ends at the nearest, or closes it when closed is nearer; a flick
    /// carries it further. Points within a pixel of another count once.
    /// </summary>
    public IReadOnlyList<float>? SnapPoints
    {
        get => _points;
        init => _points = value is null ? [] : [.. value];
    }

    /// <summary>The snap point it opens at: the first by default.</summary>
    public float? DefaultSnapPoint
    {
        get => _defaultSnap;
        init => _defaultSnap = value;
    }

    /// <summary>Asked before a swipe (or code) moves it to another snap point. Cancel to keep it where it was.</summary>
    public ChangeHandler<float>? OnSnapPointChange { get; init; }

    /// <summary>A swipe moves it one snap point at a time, however hard the flick.</summary>
    public bool SnapToSequentialPoints { get; init; }

    bool Vertical => SwipeDirection is SwipeDirection.Down or SwipeDirection.Up;
    bool Snaps => _points.Length > 0 && Vertical;

    // The way closing moves it: +1 down or right, -1 up or left.
    float Sign => SwipeDirection is SwipeDirection.Down or SwipeDirection.Right ? 1 : -1;

    /// <summary>Whether it is open. Read as a signal.</summary>
    public bool Open => _store.Open;

    /// <summary>The trigger it is open on, or was last open on while it closes. Read as a signal.</summary>
    public Node ActiveTrigger => _store.ActiveTrigger;

    /// <summary>Where the popup is in opening or closing. Read as a signal.</summary>
    public TransitionStatus Status => _store.Status;

    /// <summary>What last opened or closed it. Read as a signal.</summary>
    public ChangeReason Reason => _store.Reason;

    /// <summary>Whether it was built inside another dialog's or drawer's popup, and so opens above that one.</summary>
    public bool Nested => _store.Nested;

    /// <summary>How many dialogs and drawers are open above it, each opened from the one under it. Read as a signal.</summary>
    public int NestedOpen => _store.NestedOpen;

    /// <summary>Whether the pointer is swiping it now. Read as a signal.</summary>
    public bool Swiping => _store.Dragging;

    /// <summary>How far the pointer has moved it from where it rests, in pixels, along its axis. Read as a signal.</summary>
    public Point SwipeMovement
    {
        get
        {
            float m = _move.Value * Sign;
            return Vertical ? new Point(0, m) : new Point(m, 0);
        }
    }

    /// <summary>The snap point it rests at, if it has snap points. Read as a signal.</summary>
    public float? SnapPoint => Snaps ? _snap.Value ?? _defaultSnap ?? _points[0] : null;

    /// <summary>How far toward its edge the snap point it rests at leaves it, in pixels. Read as a signal.</summary>
    public float SnapOffset => SnapOffsetFor(Size());

    /// <summary>
    /// How hard the swipe that closed it was, from 0.1 (a hard flick: close fast) to 1 (let go slowly, or not swiped): to
    /// shorten a closing transition. Read as a signal.
    /// </summary>
    public float SwipeStrength => _strength.Value;

    /// <summary>How far open it is, from 0 (off its edge) to 1 (fully open): for a backdrop that fades as it is swiped. Read as a signal.</summary>
    public float Progress
    {
        get
        {
            float size = Size();
            return size <= 0 ? (Open ? 1 : 0) : Math.Clamp(1 - Offset() / size, 0, 1);
        }
    }

    /// <summary>The popup's size along its axis: its height for a drawer swiped up or down. Read as a signal.</summary>
    public float Height => Size();

    /// <summary>The size of the frontmost drawer open above this one, along its axis, or 0. Read as a signal.</summary>
    public float FrontmostHeight => _front.Value;

    /// <summary>Whether a drawer open above this one is being swiped (by 10 px or more). Read as a signal.</summary>
    public bool NestedSwiping => _nestedSwiping.Value;

    // ------------------------------------------------------------------ parts

    /// <summary>Make <paramref name="node"/> a trigger: a button that opens the drawer (see <see cref="Dialog.Trigger"/>).</summary>
    public Node Trigger(Node node, Func<bool>? disabled = null) => DialogParts.Trigger(_store, node, disabled);

    /// <summary>
    /// Where the drawer lives in the tree (see <see cref="Dialog.Portal"/>). One built inside another drawer's popup is
    /// nested in it; one built under a <see cref="DrawerProvider"/> tells it when it opens.
    /// </summary>
    public Node Portal(Func<Node> build, bool keepMounted = false)
    {
        _parent = ParentDrawer.Value;
        _provider = DrawerProvider.Current.Value;
        var host = _store.Portal(() => Provide(ParentDrawer, this, build), keepMounted);
        // Newer than the popup's own handler: the swipe hears the pointer first.
        host.OnWindowPointer(Pointer);
        if (_provider is { } provider)
        {
            provider.Add(this);
            OnCleanup(() => provider.Remove(this));
        }
        return host;
    }

    /// <summary>Make <paramref name="node"/> a backdrop over the whole window, under the popup (see <see cref="Dialog.Backdrop"/>).</summary>
    public Node Backdrop(Node node, bool forceRender = false) => _store.Backdrop(node, null, forceRender);

    /// <summary>Make <paramref name="node"/> a box over the whole window to hold the popup (see <see cref="Dialog.Viewport"/>).</summary>
    public Node Viewport(Node node) => _store.Viewport(node);

    /// <summary>
    /// Make <paramref name="node"/> the drawer's surface: a dialog to assistive technology, focused as it opens, moved
    /// along its axis by the drawer, and swiped by the pointer. A mouse or pen swipes it only from a part of it that takes
    /// no presses of its own (not a button, field or text, nor its <see cref="Content"/>); a finger, from anywhere. Holds
    /// Open, Starting, Ending, Nested, NestedOpen, and Dragging and Instant while swiped.
    /// </summary>
    public Node Popup(Node node)
    {
        _popup = node;
        _store.InitialFocusTo ??= _ => _popup;
        var part = _store.Surface(node, Role.Dialog);
        node.Bind(Offset, (n, offset) =>
        {
            float d = offset * Sign;
            n.Transform(Vertical ? Transform.Translate(0, d) : Transform.Translate(d, 0));
        });
        if (_parent is { } parent)
        {
            node.Bind(() => Open ? Size() : 0f, (_, size) => parent.FrontOpened(this, size));
        }

        return part;
    }

    /// <summary>Make <paramref name="node"/> the drawer's heading: it names the popup to assistive technology.</summary>
    public Node Title(Node node) => _store.Title(node.Heading(2));

    /// <summary>Make <paramref name="node"/> the drawer's description: assistive technology reads it after the name.</summary>
    public Node Description(Node node) => _store.Description(node);

    /// <summary>Make <paramref name="node"/> a button that closes the drawer.</summary>
    public Node Close(Node node, Func<bool>? disabled = null) => DialogParts.Close(_store, node, disabled);

    /// <summary>
    /// Make <paramref name="node"/> the drawer's content, inside the popup: a mouse or pen dragging in it selects text or
    /// scrolls, rather than swiping the drawer. A finger still swipes it.
    /// </summary>
    public Node Content(Node node)
    {
        _content = node;
        return node;
    }

    /// <summary>
    /// Make <paramref name="node"/> a strip at the drawer's edge that pulls it open: dragged away from the edge, it opens
    /// the drawer under the pointer, and let go past half the drawer's size (or flicked) leaves it open. Place it at that
    /// edge yourself. Hidden from assistive technology, which opens the drawer by its trigger. Holds Open, and Dragging
    /// while it pulls.
    /// </summary>
    public Node SwipeArea(Node node)
    {
        _swipeArea = node;
        node.AccessibilityHidden();
        node.State(NodeStates.Open | NodeStates.Dragging, () =>
            (Open ? NodeStates.Open : 0) | (_pulled.Value >= 0 ? NodeStates.Dragging : 0));
        return node;
    }

    /// <summary>Open it from code, on <paramref name="trigger"/> (one of its triggers, or none).</summary>
    public void Show(Node trigger = default) => _store.Show(trigger);

    /// <summary>Close it from code.</summary>
    public void Hide() => _store.Hide();

    /// <summary>Move it to snap point <paramref name="point"/> (one of <see cref="SnapPoints"/>) from code.</summary>
    public void SnapTo(float point) => SetSnap(point, new ChangeDetails(ChangeReason.ImperativeAction));

    // ------------------------------------------------------------------ where it is

    float Size()
    {
        if (!_popup.IsAlive)
        {
            return 0;
        }

        var box = _popup.BoundsIn(_popup);
        return Vertical ? box.Height : box.Width;
    }

    float WindowHeight() => _popup.IsAlive ? _popup.WindowBounds().Window.Height : 0;

    // How far toward its edge it is drawn: off it while opening or closing, under the pointer while pulled open or swiped.
    float Offset()
    {
        float size = Size();
        float pulled = _pulled.Value;
        if (pulled >= 0)
        {
            return MathF.Max(0, size - pulled);
        }

        if (!_store.Open || _store.Status is TransitionStatus.Starting or TransitionStatus.Ending)
        {
            return size;
        }

        return SnapOffsetFor(size) + _move.Value;
    }

    float SnapOffsetFor(float size)
    {
        if (!Snaps)
        {
            return 0;
        }

        float point = _snap.Value ?? _defaultSnap ?? _points[0];
        return OffsetAt(point, size, WindowHeight());
    }

    static float OffsetAt(float point, float size, float window)
    {
        float shown = point <= 1 ? point * window : point;
        return MathF.Max(0, size - MathF.Min(shown, size));
    }

    void SetSnap(float point, ChangeDetails details)
    {
        float? now;
        using (UntrackScope())
        {
            now = SnapPoint;
        }

        if (now == point)
        {
            return;
        }

        OnSnapPointChange?.Invoke(point, ref details);
        if (details.IsCanceled)
        {
            return;
        }

        _snap.Value = point;
    }

    void Settled(bool opened)
    {
        if (opened)
        {
            return;
        }

        using (BatchScope())
        {
            _move.Value = 0;
            _strength.Value = 1;
            _snap.Value = null;
        }
    }

    // A drawer opened from this one opened (its size) or closed (0).
    void FrontOpened(Drawer child, float size)
    {
        if (size > 0)
        {
            _frontFrom = child;
            _front.Value = size;
        }
        else if (_frontFrom == child)
        {
            _frontFrom = null;
            _front.Value = 0;
            _nestedSwiping.Value = false;
        }
    }

    // ------------------------------------------------------------------ the swipe

    void Pointer(WindowPointerEvent e)
    {
        switch (e.Phase)
        {
            case PointerPhase.Down: Down(in e); break;
            case PointerPhase.Move when _tracking: Move(in e); break;
            case PointerPhase.Up when _tracking: Up(in e); break;
            case PointerPhase.Leave when _tracking: Cancel(); break;
        }
    }

    void Down(in WindowPointerEvent e)
    {
        Cancel();   // a press while one is held (its release missed, or a second finger) ends that swipe first
        if (e.Button != MouseButton.Left)
        {
            return;
        }

        bool open = _store.IsOpenNow;
        if (!open && _swipeArea.IsAlive && _swipeArea.Contains(e.Target))
        {
            Begin(in e, fromArea: true);
            return;
        }
        // Only the drawer on top swipes, and only from its popup.
        if (!open || _popup is not { IsAlive: true } popup || !popup.Contains(e.Target))
        {
            return;
        }

        using (UntrackScope())
        {
            if (_store.Status == TransitionStatus.Ending || _store.NestedOpen > 0)
            {
                return;
            }
        }

        if (e.Pointer != PointerKind.Touch && MouseStaysOff(e.Target))
        {
            return;
        }

        Begin(in e, fromArea: false);
    }

    // A mouse or pen pressing what takes presses of its own, or the content, isn't swiping.
    bool MouseStaysOff(Node target)
    {
        if (_content.IsAlive && _content.Contains(target))
        {
            return true;
        }

        for (var n = target; n.IsAlive && n != _popup; n = n.Parent)
        {
            if (n.IsInteractive())
            {
                return true;
            }
        }

        return false;
    }

    void Begin(in WindowPointerEvent e, bool fromArea)
    {
        _tracking = true;
        _fromArea = fromArea;
        _pointer = e.Pointer;
        _start = e.Position;
        _startAt = _lastAt = Dispatcher.Current.Now;
        _lastAlong = _velocity = _maxAlong = 0;
        _reversed = false;
        using (UntrackScope())
        {
            _baseOffset = SnapOffsetFor(Size()) + _move.Value;
        }
    }

    // How far the pointer has gone from where it pressed toward closing (positive), and across.
    float Along(Point p) => (Vertical ? p.Y - _start.Y : p.X - _start.X) * Sign;
    float Across(Point p) => Vertical ? p.X - _start.X : p.Y - _start.Y;

    static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    void Move(in WindowPointerEvent e)
    {
        float along = Along(e.Position);
        long now = Dispatcher.Current.Now;
        _velocity = (along - _lastAlong) / (float)Math.Max(Ms(now - _lastAt), MinSampleMs);
        _lastAlong = along;
        _lastAt = now;
        if (!_store.Dragging && !StartSwipe(in e, along))
        {
            return;
        }

        if (_fromArea)
        {
            _pulled.Value = MathF.Max(0, -along);
            return;
        }
        // Toward open past fully open, it resists: it moves by the root of how far the pointer went.
        float offset = _baseOffset + along;
        float shown = offset < 0 ? -MathF.Sqrt(-offset) : offset;
        _move.Value = shown - SnapOffsetNow();
        _maxAlong = MathF.Max(_maxAlong, along);
        _reversed = _maxAlong - along >= ReverseCancel;
        if (_parent is { } parent)
        {
            parent._nestedSwiping.Value = MathF.Abs(along) >= NestedSwipe;
        }
    }

    float SnapOffsetNow()
    {
        using (UntrackScope())
        {
            return SnapOffsetFor(Size());
        }
    }

    // Whether the pointer has moved enough, and the right way, to swipe: a finger must go 6 px, mostly along the axis.
    bool StartSwipe(in WindowPointerEvent e, float along)
    {
        float dx = e.Position.X - _start.X, dy = e.Position.Y - _start.Y;
        if (_pointer == PointerKind.Touch)
        {
            if (dx * dx + dy * dy < Slop * Slop)
            {
                return false;
            }

            if (MathF.Abs(along) + Bias < MathF.Abs(Across(e.Position)))
            {
                _tracking = false;   // across the axis: not a swipe
                return false;
            }
        }
        else if (dx == 0 && dy == 0)
        {
            return false;
        }

        if (_fromArea)
        {
            if (-along < 1)
            {
                return false;   // pulled toward opening by a pixel opens it
            }

            _pulled.Value = 0;
            if (!_store.Request(true, new ChangeDetails(ChangeReason.Swipe, e.Pointer, e.Modifiers)))
            {
                _pulled.Value = -1;
                _tracking = false;
                return false;
            }
            _swipeArea.CancelClick();
        }
        else
        {
            _popup.CancelClick();
        }

        _store.Dragging = true;
        return true;
    }

    void Up(in WindowPointerEvent e)
    {
        bool swiping = _store.Dragging;
        _tracking = false;
        if (!swiping)
        {
            return;
        }

        float along = Along(e.Position);
        long now = Dispatcher.Current.Now;
        // The last sample's speed, if it is recent; the gesture's own (over 50 ms at least) for a pull.
        float speed = Ms(now - _lastAt) <= FreshSampleMs ? _velocity : 0;
        float overall = along / (float)Math.Max(Ms(now - _startAt), MinGestureMs);
        float size = SizeNow();
        using (BatchScope())
        {
            _store.Dragging = false;
            if (_parent is { } parent)
            {
                parent._nestedSwiping.Value = false;
            }

            if (_fromArea)
            {
                Pulled(-along, MathF.Max(-speed, -overall), size, in e);
            }
            else if (Snaps)
            {
                Snap(along, speed, size, in e);
            }
            else
            {
                Released(along, speed, size, in e);
            }
        }
    }

    float SizeNow()
    {
        using (UntrackScope())
        {
            return Size();
        }
    }

    // Let go after a swipe: closed by a flick toward its edge (unless it turned back 10 px) or past half its size.
    void Released(float along, float speed, float size, in WindowPointerEvent e)
    {
        bool close = !_reversed && speed >= FlickSpeed || along > MathF.Max(0.5f * size, 10);
        if (close && Close(size - along, speed, in e))
        {
            return;
        }

        _move.Value = 0;
    }

    // Let go after a pull from the swipe area: open if pulled past half its size (40 px before it has one) or flicked open.
    void Pulled(float pulled, float speed, float size, in WindowPointerEvent e)
    {
        _pulled.Value = -1;
        bool keep = pulled >= (size > 0 ? 0.5f * size : PullFallback) || speed >= PullSpeed;
        if (!keep)
        {
            _store.Request(false, new ChangeDetails(ChangeReason.Swipe, e.Pointer, e.Modifiers));
        }
    }

    // Let go with snap points: where the swipe was heading, carried on by a flick, picks the nearest point, or closed.
    void Snap(float along, float speed, float size, in WindowPointerEvent e)
    {
        float window;
        using (UntrackScope())
        {
            window = WindowHeight();
        }

        float at = _baseOffset + along;
        float projected = at + (MathF.Abs(speed) >= FlickSpeed ? Math.Clamp(speed, -MaxProjectedSpeed, MaxProjectedSpeed) * Projection : 0);
        // The points as offsets, nearest to fully open last, one of each within a pixel (the last kept).
        Span<float> offsets = stackalloc float[_points.Length];
        Span<int> which = stackalloc int[_points.Length];
        int count = 0;
        for (int i = 0; i < _points.Length; i++)
        {
            float o = OffsetAt(_points[i], size, window);
            int same = -1;
            for (int j = 0; j < count; j++)
            {
                if (MathF.Abs(offsets[j] - o) < 1)
                {
                    same = j;
                }
            }

            if (same >= 0) { offsets[same] = o; which[same] = i; }
            else { offsets[count] = o; which[count++] = i; }
        }
        int current = 0;
        for (int i = 1; i < count; i++)
        {
            if (MathF.Abs(offsets[i] - _baseOffset) < MathF.Abs(offsets[current] - _baseOffset))
            {
                current = i;
            }
        }
        // Closed, one step on from the point nearest it, unless the points are taken one at a time from further up.
        int best = -1;
        bool closable = !SnapToSequentialPoints || NearestClosed(offsets, count, current);
        float bestDistance = closable ? MathF.Abs(size - projected) : float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            if (SnapToSequentialPoints && !Neighbour(offsets, count, current, i))
            {
                continue;
            }

            float d = MathF.Abs(offsets[i] - projected);
            if (d < bestDistance) { best = i; bestDistance = d; }
        }
        if (best < 0 && Close(size - at, speed, in e))
        {
            return;
        }

        if (best >= 0)
        {
            SetSnap(_points[which[best]], new ChangeDetails(ChangeReason.Swipe, e.Pointer, e.Modifiers));
        }

        _move.Value = 0;
    }

    // Whether point i is the current one or next to it, by offset.
    static bool Neighbour(Span<float> offsets, int count, int current, int i)
    {
        if (i == current)
        {
            return true;
        }

        float c = offsets[current], o = offsets[i];
        for (int j = 0; j < count; j++)
        {
            if (j != current && j != i && (offsets[j] - c) * (offsets[j] - o) < 0)
            {
                return false;   // one lies between
            }
        }

        return true;
    }

    static bool NearestClosed(Span<float> offsets, int count, int current)
    {
        for (int j = 0; j < count; j++)
        {
            if (offsets[j] > offsets[current])
            {
                return false;
            }
        }

        return true;
    }

    bool Close(float remaining, float speed, in WindowPointerEvent e)
    {
        // How hard it was flicked: the time the rest of the way takes at that speed, 80 to 360 ms, as 0.1 to 1.
        float strength = speed <= 0.2f ? 1 : 0.1f + 0.9f * (Math.Clamp(MathF.Max(remaining, 0) / speed, 80, 360) - 80) / 280;
        _strength.Value = strength;
        if (_store.Request(false, new ChangeDetails(ChangeReason.Swipe, e.Pointer, e.Modifiers)))
        {
            return true;
        }

        _strength.Value = 1;
        return false;
    }

    void Cancel()
    {
        _tracking = false;
        if (!_store.Dragging)
        {
            return;
        }

        using (BatchScope())
        {
            _store.Dragging = false;
            if (_parent is { } parent)
            {
                parent._nestedSwiping.Value = false;
            }

            _move.Value = 0;
            if (_fromArea)
            {
                _pulled.Value = -1;
                _store.Request(false, new ChangeDetails(ChangeReason.Swipe, _pointer));
            }
        }
    }
}

/// <summary>
/// What the drawers built under it share with the app around them: whether one is open, and how far, so the app can step
/// back behind it (an <see cref="Indent"/> scaled down, its <see cref="IndentBackground"/> showing round it).
/// <code>
/// var drawers = new DrawerProvider();
/// drawers.Root(() => Div().Children(
///     drawers.IndentBackground(Div().Fixed().Left(0).Top(0).Right(0).Bottom(0).Bg(Rgba.Hex(0x000000))),
///     drawers.Indent(Div().SizeFull().Bg(t => t.Background)
///         .Transform(() => Transform.Scale(1 - 0.05f * drawers.Progress))
///         .Children(App()))));
/// </code>
/// </summary>
public sealed class DrawerProvider
{
    internal static readonly Context<DrawerProvider?> Current = new(null);

    readonly List<Drawer> _drawers = new();
    readonly Signal<int> _version = Signal(0);

    /// <summary>Build <paramref name="content"/> with this provider above it: the drawers built in it report to it.</summary>
    public Node Root(Func<Node> content) => Provide(Current, this, content);

    internal void Add(Drawer drawer)
    {
        if (_drawers.Contains(drawer))
        {
            return;
        }

        _drawers.Add(drawer);
        using (UntrackScope())
        {
            _version.Value++;
        }
    }

    internal void Remove(Drawer drawer)
    {
        if (!_drawers.Remove(drawer))
        {
            return;
        }

        using (UntrackScope())
        {
            _version.Value++;
        }
    }

    Drawer? Frontmost()
    {
        _ = _version.Value;
        Drawer? open = null;
        foreach (var d in _drawers)
        {
            if (d.Open && !d.Nested)
            {
                open = d;
            }
        }

        return open;
    }

    /// <summary>Whether a drawer built under it is open. Read as a signal.</summary>
    public bool Open => Frontmost() is not null;

    /// <summary>How far open the drawer built under it is, 0 to 1: for the app to step back as it opens. Read as a signal.</summary>
    public float Progress => Frontmost()?.Progress ?? 0;

    /// <summary>Whether a drawer built under it is being swiped. Read as a signal.</summary>
    public bool Swiping => Frontmost()?.Swiping ?? false;

    /// <summary>Make <paramref name="node"/> the app's content that steps back while a drawer is open: holds Open, and Dragging and Instant while one is swiped.</summary>
    public Node Indent(Node node) => node.State(NodeStates.Open | NodeStates.Dragging | NodeStates.Instant, States);

    /// <summary>Make <paramref name="node"/> what shows round the app as it steps back: holds Open, and Dragging and Instant while a drawer is swiped.</summary>
    public Node IndentBackground(Node node) => node.State(NodeStates.Open | NodeStates.Dragging | NodeStates.Instant, States);

    NodeStates States()
    {
        var d = Frontmost();
        return d is null ? NodeStates.None : NodeStates.Open | (d.Swiping ? NodeStates.Dragging | NodeStates.Instant : 0);
    }
}
