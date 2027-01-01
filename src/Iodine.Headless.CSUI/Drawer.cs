using System.Diagnostics;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>Specifies the way a drawer is swiped to close it: the edge of the window it sits against, as <see cref="Down"/> for a sheet at the bottom.</summary>
public enum SwipeDirection : byte
{
    /// <summary>Specifies a drawer that sits at the bottom and is swiped down to close.</summary>
    Down,

    /// <summary>Specifies a drawer that sits at the top and is swiped up to close.</summary>
    Up,

    /// <summary>Specifies a drawer that sits at the left and is swiped left to close.</summary>
    Left,

    /// <summary>Specifies a drawer that sits at the right and is swiped right to close.</summary>
    Right,
}

/// <summary>
/// A dialog that slides in from an edge of the window and follows the pointer back out: a sheet of actions, a filter
/// panel, a menu on a phone.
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
/// <remarks>
/// <para>It is a <see cref="Dialog"/> in all else (modal by default, focus held, Escape closes the one on top), and its
/// popup can be swiped toward its edge (<see cref="SwipeDirection"/>) to close it: a flick (0.5 px/ms or faster, unless
/// the swipe turned back 10 px), or a drag past half its size. Pulled the other way it resists, moving by the square root
/// of the distance. A sheet that swipes up or down can rest at <see cref="SnapPoints"/>, part open; a
/// <see cref="SwipeArea"/> at the edge pulls it open.</para>
/// <para>The popup is moved along its axis by the drawer (a transform: off its edge while it opens and closes, with the
/// pointer while swiped), so a transition on <see cref="StyleProps.Transform"/> animates it. While it is swiped its parts
/// hold <see cref="NodeStates.Dragging"/> and <see cref="NodeStates.Instant"/>, and follow the pointer at once. With a
/// <see cref="Spring"/> the drawer moves it itself, on from the speed the finger let go at, and what goes along with it
/// can follow <see cref="Position"/> frame by frame.</para>
/// </remarks>
public sealed class Drawer
{
    const float ReverseCancel = 10, FlickSpeed = 0.5f, PullSpeed = 0.1f, PullFallback = 40,
        NestedSwipe = 10, MaxProjectedSpeed = 4, Projection = 300, MinGestureMs = 50;

    static readonly Context<Drawer?> ParentDrawer = new(null);

    readonly Popup _store;
    readonly Signal<float?> _snap = Signal<float?>(null);
    readonly Signal<float> _move = Signal(0f), _strength = Signal(1f), _front = Signal(0f), _pulled = Signal(-1f);

    /// <summary>How much of the drawer the pointer has showing, and with a spring how large the drawer was when last laid out.</summary>
    readonly Signal<float> _held = Signal(0f), _laidOut = Signal(0f);
    readonly Signal<bool> _nestedSwiping = Signal(false);
    float[] _points = [];
    float? _defaultSnap;
    Node _popup, _content, _swipeArea;
    Drawer? _parent, _frontFrom;
    DrawerProvider? _provider;

    bool _tracking, _fromArea, _reversed;
    PointerKind _pointer;
    byte _finger;
    Point _start;
    long _startAt;
    float _maxAlong, _speed;

    /// <summary>
    /// How the pointer's way counts: from <see cref="_from"/>, where it had the drawer when it had gone <see cref="_fromAlong"/>, in
    /// a drawer of <see cref="_heldSize"/>. <see cref="_give"/> is what the resistance made of that place, <see cref="_stretch"/>
    /// how far past fully open it has the drawer, and <see cref="_shifted"/> how far a drawer that got another size went by itself:
    /// a smaller one took some of the pointer's way back.
    /// </summary>
    float _from, _fromAlong, _along, _heldSize, _give, _stretch, _shifted;

    /// <summary>How much of the drawer its spring shows, for the drawer's life, and how far past fully open the spring set out.</summary>
    Animated<float>? _shown;
    float _past;

    /// <summary>Initializes a new instance of the <see cref="Drawer"/> class.</summary>
    /// <param name="open">Whether the drawer starts open.</param>
    /// <remarks>The drawer keeps its own state.</remarks>
    public Drawer(bool open = false) : this(Signal(open)) { }

    /// <summary>Initializes a new instance of the <see cref="Drawer"/> class.</summary>
    /// <param name="open">The signal that holds whether the drawer is open; the drawer reads and sets it.</param>
    public Drawer(Signal<bool> open)
    {
        _store = Dialog.OverWindow(open);
        _store.Settled = Settled;
    }

    /// <summary>Gets or initializes the handler asked before the drawer opens or closes, with why.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>A swipe gives <see cref="ChangeReason.Swipe"/>. Canceling the details keeps the drawer as it is.</remarks>
    public ChangeHandler<bool>? OnChange { get => _store.OnChange; init => _store.OnChange = value; }

    /// <summary>Gets or initializes the handler called once the drawer has finished opening or closing, its transitions done.</summary>
    /// <value>The handler, given whether the drawer opened, or <see langword="null"/> for none.</value>
    public Action<bool>? OnChangeComplete { get => _store.Completed; init => _store.Completed = value; }

    /// <summary>Gets or initializes how the drawer holds the window while open.</summary>
    /// <value>How it holds the window, as for <see cref="Dialog.Modal"/>. The default is <see cref="PopupModal.Modal"/>.</value>
    public PopupModal Modal { get => _store.Modality; init => _store.Modality = value; }

    /// <summary>Gets or initializes a value indicating whether a press outside leaves the drawer open.</summary>
    /// <value>
    /// <see langword="true"/> if only Escape, a swipe, a <see cref="Close(Node, Func{bool})"/> part, its trigger or code close it; otherwise,
    /// <see langword="false"/>.
    /// </value>
    public bool DisablePointerDismissal { get => !_store.PointerDismissal; init => _store.PointerDismissal = !value; }

    /// <summary>Gets or initializes the function that says where focus goes as the drawer opens.</summary>
    /// <value>
    /// A function given what opened the drawer (<see langword="null"/> for code or a swipe) that returns the node to
    /// focus, or <see langword="null"/> for the popup itself.
    /// </value>
    public Func<PointerKind?, Node>? InitialFocus { get => _store.InitialFocusTo; init => _store.InitialFocusTo = value; }

    /// <summary>Gets or initializes the function that says where focus goes as the drawer closes.</summary>
    /// <value>A function given what closed it, as for <see cref="Dialog.FinalFocus"/>, or <see langword="null"/> for the default.</value>
    public Func<PointerKind?, Node>? FinalFocus { get => _store.FinalFocusTo; init => _store.FinalFocusTo = value; }

    /// <summary>Gets or initializes the drawer's draw order among overlays.</summary>
    /// <value>The layer: higher draws above lower, then tree order decides.</value>
    public int Layer { get => _store.Layer; init => _store.Layer = value; }

    /// <summary>Gets or initializes the way the drawer is swiped to close: the edge it sits against.</summary>
    /// <value>The swipe direction. The default is <see cref="SwipeDirection.Down"/>.</value>
    public SwipeDirection SwipeDirection { get; init; }

    /// <summary>Gets or initializes how far open a drawer swiped up or down can rest.</summary>
    /// <value>
    /// The points, smallest first: each a fraction of the window's height (1 or less) or pixels (more than 1). The
    /// default is none.
    /// </value>
    /// <remarks>
    /// A swipe ends at the nearest, or closes the drawer when closed is nearer; a flick carries it further. Points within
    /// a pixel of another count once. While the on-screen keyboard is up, a drawer at the bottom shows that much more at each.
    /// </remarks>
    public IReadOnlyList<float>? SnapPoints
    {
        get => _points;
        init => _points = value is null ? [] : [.. value];
    }

    /// <summary>Gets or initializes the function that says how much of the drawer shows at a snap point.</summary>
    /// <value>
    /// A function given one of <see cref="SnapPoints"/> that returns pixels, read as a signal; <see langword="null"/>, the
    /// default, for what the point itself says. With it the points are only names: a height can go by the window's insets.
    /// NaN shows all of the drawer.
    /// </value>
    public Func<float, float>? SnapHeight { get; init; }

    /// <summary>Gets or initializes the snap point the drawer opens at.</summary>
    /// <value>One of <see cref="SnapPoints"/>, or <see langword="null"/> for the first.</value>
    public float? DefaultSnapPoint
    {
        get => _defaultSnap;
        init => _defaultSnap = value;
    }

    /// <summary>Gets or initializes the handler asked before a swipe, or code, moves the drawer to another snap point.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>Canceling the details keeps the drawer where it was.</remarks>
    public ChangeHandler<float>? OnSnapPointChange { get; init; }

    /// <summary>Gets or initializes a value indicating whether a swipe moves the drawer one snap point at a time, however hard the flick.</summary>
    /// <value><see langword="true"/> if a swipe moves one snap point at a time; otherwise, <see langword="false"/>.</value>
    public bool SnapToSequentialPoints { get; init; }

    /// <summary>Gets or initializes the spring that moves the drawer when no pointer does: in and out, and between snap points.</summary>
    /// <value>The spring, or <see langword="null"/>, the default, for a drawer that a transition on its popup moves.</value>
    /// <remarks>
    /// Give the popup no transition on <see cref="StyleProps.Transform"/> then. A drawer that closes stays until the spring
    /// is at rest. The spring never takes the drawer past fully open, where nothing is under it, however fast it was thrown.
    /// </remarks>
    public SpringOptions? Spring
    {
        get;
        init
        {
            field = value;
            _shown = value is null ? null : Animated(0f);
        }
    }

    /// <summary>Gets or initializes the function that says where the drawer is for where a pointer pulls it.</summary>
    /// <value>
    /// A function given how far from fully open the pointer would have it, in pixels toward its edge and less than 0 past
    /// fully open, that returns how far it is; <see langword="null"/>, the default, to follow the pointer toward the edge and
    /// give the other way by the square root of the distance. An answer that is no number leaves the drawer where it was.
    /// </value>
    public Func<float, float>? Resistance { get; init; }

    /// <summary>Gets how far from fully open the drawer is drawn, along its axis, read as a signal.</summary>
    /// <value>
    /// The distance in pixels toward its edge: its size when it is off it. With a <see cref="Spring"/> it changes at each
    /// frame of a move, and what reads it may be built before the drawer is, or outside it.
    /// </value>
    public float Position => _shown is { } shown ? MathF.Max(_past, _laidOut.Value - shown.Value) : Offset();

    bool Vertical => SwipeDirection is SwipeDirection.Down or SwipeDirection.Up;
    Orientation Axis => Vertical ? Orientation.Vertical : Orientation.Horizontal;
    bool Snaps => _points.Length > 0 && Vertical;

    float Sign => SwipeDirection is SwipeDirection.Down or SwipeDirection.Right ? 1 : -1;

    /// <summary>Gets a value indicating whether the drawer is open, read as a signal.</summary>
    /// <value><see langword="true"/> if the drawer is open; otherwise, <see langword="false"/>.</value>
    public bool Open => _store.Open;

    /// <summary>Gets the trigger the drawer is open on, or was last open on while it closes, read as a signal.</summary>
    /// <value>The trigger, or <c>default</c> if it was opened without one.</value>
    public Node ActiveTrigger => _store.ActiveTrigger;

    /// <summary>Gets where the popup is in opening or closing, read as a signal.</summary>
    /// <value>The popup's transition status.</value>
    public TransitionStatus Status => _store.Status;

    /// <summary>Gets what last opened or closed the drawer, read as a signal.</summary>
    /// <value>The reason for the last change.</value>
    public ChangeReason Reason => _store.Reason;

    /// <summary>Gets a value indicating whether the drawer was built inside another dialog's or drawer's popup, and so opens above that one.</summary>
    /// <value><see langword="true"/> if the drawer is nested; otherwise, <see langword="false"/>.</value>
    public bool Nested => _store.Nested;

    /// <summary>Gets how many dialogs and drawers are open above this one, each opened from the one under it, read as a signal.</summary>
    /// <value>The number of nested dialogs and drawers open above it.</value>
    public int NestedOpen => _store.NestedOpen;

    /// <summary>Gets a value indicating whether the pointer is swiping the drawer now, read as a signal.</summary>
    /// <value><see langword="true"/> if the drawer is being swiped; otherwise, <see langword="false"/>.</value>
    public bool Swiping => _store.Dragging;

    /// <summary>Gets how far the pointer has moved the drawer from where it rests, along its axis, read as a signal.</summary>
    /// <value>The movement in pixels, zero on the other axis.</value>
    public Point SwipeMovement
    {
        get
        {
            float m = (_store.Dragging && !_fromArea ? Offset() - SnapOffset : _move.Value) * Sign;
            return Vertical ? new Point(0, m) : new Point(m, 0);
        }
    }

    /// <summary>Gets the snap point the drawer rests at, read as a signal.</summary>
    /// <value>The snap point, or <see langword="null"/> if it has none.</value>
    public float? SnapPoint => Snaps ? _snap.Value ?? _defaultSnap ?? _points[0] : null;

    /// <summary>Gets how far toward its edge the snap point it rests at leaves the drawer, read as a signal.</summary>
    /// <value>The distance in pixels, or 0 without snap points.</value>
    public float SnapOffset => SnapOffsetFor(Size());

    /// <summary>Gets how hard the swipe that closed the drawer was, to shorten a closing transition, read as a signal.</summary>
    /// <value>From 0.1 (a hard flick: close fast) to 1 (let go slowly, or not swiped).</value>
    /// <remarks>It is the time the rest of the way takes at the swipe's speed, 80 to 360 ms, as 0.1 to 1.</remarks>
    public float SwipeStrength => _strength.Value;

    /// <summary>Gets how far open the drawer is, for a backdrop that fades as it is swiped, read as a signal.</summary>
    /// <value>
    /// From 0 (off its edge) to 1 (fully open). With a <see cref="Spring"/> it goes with <see cref="Position"/>, frame by
    /// frame; without one it is where the drawer is going, for a transition to follow.
    /// </value>
    public float Progress
    {
        get
        {
            float size = _shown is null ? Size() : _laidOut.Value;
            return size <= 0 ? (Open ? 1 : 0) : Math.Clamp(1 - Position / size, 0, 1);
        }
    }

    /// <summary>Gets the popup's size along its axis, read as a signal.</summary>
    /// <value>The size in pixels: its height for a drawer swiped up or down.</value>
    public float Height => Size();

    /// <summary>Gets the size of the frontmost drawer open above this one, along its axis, read as a signal.</summary>
    /// <value>The size in pixels, or 0 if none is open above it.</value>
    /// <remarks>The frontmost is the last of the drawers opened one from the next, however many there are, so every
    /// drawer further back is told the same size.</remarks>
    public float FrontmostHeight => _front.Value;

    /// <summary>Gets a value indicating whether a drawer open above this one is being swiped by 10 px or more, read as a signal.</summary>
    /// <value><see langword="true"/> if a drawer above it is being swiped; otherwise, <see langword="false"/>.</value>
    public bool NestedSwiping => _nestedSwiping.Value;

    /// <summary>Makes a node a trigger: a button that opens the drawer.</summary>
    /// <param name="node">The trigger.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the trigger is disabled, or <see langword="null"/> if it never is.</param>
    /// <returns>The node.</returns>
    /// <remarks>It works as <see cref="Dialog.Trigger"/> does.</remarks>
    public Node Trigger(Node node, Func<bool>? disabled = null) => DialogParts.Trigger(_store, node, disabled);

    /// <summary>Makes the node where the drawer lives in the tree.</summary>
    /// <param name="build">The function that builds the drawer's content.</param>
    /// <param name="keepMounted">Whether the content is built once and hidden while closed.</param>
    /// <returns>The portal node.</returns>
    /// <remarks>
    /// It works as <see cref="Dialog.Portal"/> does. One built inside another drawer's popup is nested in it; one built
    /// under a <see cref="DrawerProvider"/> tells it when it opens.
    /// </remarks>
    public Node Portal(Func<Node> build, bool keepMounted = false)
    {
        _parent = ParentDrawer.Value;
        _provider = DrawerProvider.Current.Value;
        var host = _store.Portal(() => Provide(ParentDrawer, this, build), keepMounted);
        host.OnWindowPointer(Pointer);
        if (_provider is { } provider)
        {
            provider.Add(this);
            OnCleanup(() => provider.Remove(this));
        }
        return host;
    }

    /// <summary>Makes a node a backdrop over the whole window, under the popup.</summary>
    /// <param name="node">The backdrop.</param>
    /// <param name="forceRender">Whether a nested drawer draws its backdrop too.</param>
    /// <returns>The node.</returns>
    /// <remarks>It works as <see cref="Dialog.Backdrop"/> does.</remarks>
    public Node Backdrop(Node node, bool forceRender = false) => _store.Backdrop(node, null, forceRender);

    /// <summary>Makes a node a box over the whole window to hold the popup.</summary>
    /// <param name="node">The viewport.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It works as <see cref="Dialog.Viewport"/> does, but reaches the window's edges on a phone too, since the
    /// <see cref="Popup"/> keeps its own content clear.
    /// </remarks>
    public Node Viewport(Node node) => _store.Viewport(node.DefaultSafeArea(SafeAreaEdges.None));

    /// <summary>Makes a node the drawer's surface: a dialog to assistive technology, focused as it opens, moved along its axis by the drawer, and swiped by the pointer.</summary>
    /// <param name="node">The popup.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A mouse or pen swipes it only from a part of it that takes no presses of its own (not a button, field or text, nor
    /// its <see cref="Content"/>); a finger, from anywhere, once it has moved 4 px, mostly along the axis. A view in it that scrolls
    /// by dragging scrolls first, and the finger swipes the drawer once that is at its end. It holds Open, Starting,
    /// Ending, Nested, NestedOpen, and Dragging and Instant while swiped. Its box reaches the edge it sits against, and its
    /// padding keeps its content clear of the window's insets at that edge and the two beside it, and of the on-screen
    /// keyboard, unless it says otherwise with <see cref="NodeExtensions.SafeArea"/>.
    /// </remarks>
    public Node Popup(Node node)
    {
        _popup = node;
        node.DefaultSafeArea(SwipeDirection switch
        {
            SwipeDirection.Up => SafeAreaEdges.Top | SafeAreaEdges.Horizontal,
            SwipeDirection.Left => SafeAreaEdges.Left | SafeAreaEdges.Vertical | SafeAreaEdges.Keyboard,
            SwipeDirection.Right => SafeAreaEdges.Right | SafeAreaEdges.Vertical | SafeAreaEdges.Keyboard,
            _ => SafeAreaEdges.Bottom | SafeAreaEdges.Horizontal | SafeAreaEdges.Keyboard,
        });
        _store.InitialFocusTo ??= _ => _popup;
        var part = _store.Surface(node, Role.Dialog);
        node.OnPan(e => Swipe(e, fromArea: false), Axis);
        if (Spring is { } spring && _shown is { } shown)
        {
            Springs(spring, shown);
        }

        node.Bind(() => Position, (n, offset) =>
        {
            float d = offset * Sign;
            n.Transform(Vertical ? Transform.Translate(0, d) : Transform.Translate(d, 0));
        });
        node.Bind(() => _pulled.Value >= 0 || _store.Dragging ? (float?)null : _store.Open ? SnapOffsetFor(Size()) : Size(), (n, rests) =>
            n.TransformGoal(rests * Sign is { } d ? Vertical ? Transform.Translate(0, d) : Transform.Translate(d, 0) : null));
        if (_parent is { } parent)
        {
            node.Bind(() => Open ? (_front.Value is var front and > 0 ? front : Size()) : 0f, (_, size) => parent.FrontOpened(this, size));
        }

        return part;
    }

    /// <summary>Makes a node the drawer's heading: it names the popup to assistive technology.</summary>
    /// <param name="node">The title.</param>
    /// <returns>The node.</returns>
    public Node Title(Node node) => _store.Title(node.Heading(2));

    /// <summary>Makes a node the drawer's description: assistive technology reads it after the name.</summary>
    /// <param name="node">The description.</param>
    /// <returns>The node.</returns>
    public Node Description(Node node) => _store.Description(node);

    /// <summary>Makes a node a button that closes the drawer.</summary>
    /// <param name="node">The button.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the button is disabled, or <see langword="null"/> if it never is.</param>
    /// <returns>The node.</returns>
    public Node Close(Node node, Func<bool>? disabled = null) => DialogParts.Close(_store, node, disabled);

    /// <summary>Makes a node a button that does something first, and closes the drawer if that says so.</summary>
    /// <param name="node">The button.</param>
    /// <param name="closing">Does what the press asks, and returns whether the drawer closes. It can wait, as for a server.
    /// Its token is cancelled when the person closes the drawer another way first.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the button is disabled, or <see langword="null"/> if it never is.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The drawer stays while it waits, and the button is disabled then and keeps focus. An error it ends with goes to the
    /// nearest error boundary around the button, and the drawer stays.
    /// </remarks>
    public Node Answer(Node node, Func<CancellationToken, ValueTask<bool>> closing, Func<bool>? disabled = null) =>
        _store.Answer(node, closing, disabled);

    /// <summary>Makes a node the button that submits the form in the drawer, and closes the drawer once it has been submitted.</summary>
    /// <param name="node">The button. Enter presses it from anywhere in the drawer where nothing else takes Enter.</param>
    /// <param name="closing">What to do once the form has been submitted, which returns whether the drawer closes; or <see langword="null"/> to only close.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the button is disabled, or <see langword="null"/> if it never is.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The button stands anywhere in the popup, inside the form or not. The drawer stays while a field is wrong and while
    /// the submit runs, when the button is disabled and keeps focus. The person closing the drawer meanwhile cancels the
    /// submit. Without a form in the drawer, the button closes it.
    /// </remarks>
    public Node Submit(Node node, Func<CancellationToken, ValueTask<bool>>? closing = null, Func<bool>? disabled = null) =>
        _store.Submit(node.DefaultButton(), closing, disabled);

    /// <summary>Gets a value indicating whether the drawer waits to close, read as a signal.</summary>
    /// <value><see langword="true"/> while what a button does first runs, or the submit of its form; otherwise, <see langword="false"/>.</value>
    public bool Waiting => _store.Waiting;

    /// <summary>Makes a node the drawer's content, inside the popup: a mouse or pen dragging in it selects text or scrolls, rather than swiping the drawer.</summary>
    /// <param name="node">The content.</param>
    /// <returns>The node.</returns>
    /// <remarks>A finger still swipes it.</remarks>
    public Node Content(Node node)
    {
        _content = node;
        return node;
    }

    /// <summary>Makes a node a strip at the drawer's edge that pulls it open: dragged away from the edge, it opens the drawer under the pointer.</summary>
    /// <param name="node">The swipe area.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Let go past half the drawer's size (40 px before the drawer has a size), or flicked, the drawer stays open. Place
    /// the strip at that edge yourself. Assistive technology opens the drawer by its trigger, which may stand in the
    /// strip. The strip holds Open, and Dragging while it pulls.
    /// </remarks>
    public Node SwipeArea(Node node)
    {
        _swipeArea = node;
        node.OnPan(e => Swipe(e, fromArea: true), Axis);
        node.State(NodeStates.Open | NodeStates.Dragging, () =>
            (Open ? NodeStates.Open : 0) | (_pulled.Value >= 0 ? NodeStates.Dragging : 0));
        return node;
    }

    /// <summary>Opens the drawer from code.</summary>
    /// <param name="trigger">The node it opens from, which gets focus back as it closes: one of its triggers, or any other;
    /// <c>default</c> for what has focus now.</param>
    /// <remarks>It stays open if that node goes, as a row does that a list takes away: focus then goes back to what had it before.</remarks>
    public void Show(Node trigger = default) => _store.Show(trigger);

    /// <summary>Closes the drawer from code.</summary>
    public void Hide() => _store.Hide();

    /// <summary>Moves the drawer to a snap point from code.</summary>
    /// <param name="point">One of <see cref="SnapPoints"/>.</param>
    /// <remarks><see cref="OnSnapPointChange"/> is asked first, and can cancel.</remarks>
    public void SnapTo(float point) => SetSnap(point, new ChangeDetails(ChangeReason.ImperativeAction));

    float Size()
    {
        if (!_popup.IsAlive)
        {
            return 0;
        }

        var box = _popup.BoundsIn(_popup);
        return Vertical ? box.Height : box.Width;
    }

    /// <summary>The window's height, and how much of it the on-screen keyboard covers where the drawer sits.</summary>
    (float Height, float Keyboard) Window()
    {
        var at = _popup.IsAlive ? _popup.WindowBounds() : default;
        return (at.Window.Height, SwipeDirection == SwipeDirection.Down ? at.Insets.Keyboard : 0);
    }

    float Offset()
    {
        float size = Size();
        float pulled = _pulled.Value;
        if (pulled >= 0)
        {
            return MathF.Max(0, size - pulled);
        }

        if (IsOut())
        {
            return size;
        }

        return _store.Dragging ? HeldOffset(size) : SnapOffsetFor(size);
    }

    /// <summary>
    /// Where the pointer has a drawer that may have another size by now: as much of it shows as did, but no more than there is,
    /// so that it stays on its edge.
    /// </summary>
    float HeldOffset(float size) => MathF.Max(-_stretch, size - _held.Value);

    /// <summary>Whether the drawer belongs off its edge.</summary>
    bool IsOut() => !_store.Open || _store.Status is TransitionStatus.Starting or TransitionStatus.Ending;

    /// <summary>
    /// Follows where the drawer belongs with a spring, or at once while a pointer has it. At rest it goes at once with its box
    /// and the window too; on its way it goes on from what shows of it, to the new end.
    /// </summary>
    void Springs(SpringOptions spring, Animated<float> shown)
    {
        const float atRest = 0.5f;
        spring = spring with { Precision = Math.Max(spring.Precision, atRest) };
        _store.Moves = () => shown.IsAnimating;
        OnCleanup(() => shown.Set(0));
        float size = 0, window = 0;
        (bool, bool, float?) place = default;
        Effect(() =>
        {
            float sizeNow = Size(), windowNow = Window().Height, to = sizeNow - Offset();
            bool held = _store.Dragging && _store.Open;
            var placeNow = (held, IsOut(), SnapPoint);
            bool first = size == 0, resized = sizeNow != size || windowNow != window, moved = placeNow != place;
            float speed = _speed;
            (size, window, place, _speed) = (sizeNow, windowNow, placeNow, 0);
            if (size > 0)
            {
                _laidOut.Value = size;
            }

            if (first || held || Preferences.ReduceMotion || resized && !moved && !shown.IsAnimating)
            {
                shown.Set(to);
                _past = MathF.Min(0, size - to);
            }
            else if (speed != 0)
            {
                float left = MathF.Max(0, size - shown.Peek());
                shown.SpringOn(to, MathF.Min(-speed, left * Reach(spring)), spring);
            }
            else
            {
                shown.SpringTo(to, spring);
            }
        });
    }

    /// <summary>The fastest a spring that doesn't bounce may set out and not pass its end, in pixels a second for each pixel left.</summary>
    static float Reach(SpringOptions spring)
    {
        float half = spring.Damping / (2 * spring.Mass);
        return half + MathF.Sqrt(MathF.Max(0, half * half - spring.Stiffness / spring.Mass));
    }

    float SnapOffsetFor(float size)
    {
        if (!Snaps)
        {
            return 0;
        }

        float point = _snap.Value ?? _defaultSnap ?? _points[0];
        return OffsetAt(point, size, Window());
    }

    float OffsetAt(float point, float size, (float Height, float Keyboard) window)
    {
        float shown = (SnapHeight is { } height ? height(point) : point <= 1 ? point * window.Height : point) + window.Keyboard;
        return float.IsNaN(shown) ? 0 : size - Math.Clamp(shown, 0, size);
    }

    bool SetSnap(float point, ChangeDetails details)
    {
        float? now;
        using (UntrackScope())
        {
            now = SnapPoint;
        }

        if (now == point)
        {
            return false;
        }

        OnSnapPointChange?.Invoke(point, ref details);
        if (details.IsCanceled)
        {
            return false;
        }

        _snap.Value = point;
        return true;
    }

    void Settled(bool opened)
    {
        if (opened)
        {
            return;
        }

        if (!_fromArea)
        {
            Cancel();
        }

        using (BatchScope())
        {
            _move.Value = 0;
            _strength.Value = 1;
            _snap.Value = null;
        }
    }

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

    void Pointer(WindowPointerEvent e)
    {
        switch (e.Phase)
        {
            case PointerPhase.Down when !_tracking || e.PointerId == _finger: Down(in e); break;
            case PointerPhase.Up when e.PointerId == _finger: _tracking = false; break;
        }
    }

    bool Swipe(PanEvent e, bool fromArea)
    {
        if (!_tracking || fromArea != _fromArea || e.PointerId != _finger)
        {
            return false;
        }

        if (!_store.IsOpenNow && !fromArea)
        {
            Cancel();
            return true;
        }

        switch (e.Phase)
        {
            case PanPhase.Began when !StartSwipe(in e): return false;
            case PanPhase.Began or PanPhase.Changed: Move(in e); break;
            case PanPhase.Ended: Up(in e); break;
            default: Cancel(); break;
        }

        return true;
    }

    void Down(in WindowPointerEvent e)
    {
        Cancel();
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

        if (!Pointers.Taps(e.Pointer) && MouseStaysOff(e.Target))
        {
            return;
        }

        Begin(in e, fromArea: false);
    }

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
        _finger = e.PointerId;
        _start = e.Position;
        _startAt = Dispatcher.Current.Now;
        _maxAlong = _speed = 0;
        _reversed = false;
    }

    /// <summary>Takes the drawer from where it is drawn, which on its way is not where it rests.</summary>
    void Grab()
    {
        using (UntrackScope())
        {
            _heldSize = Size();
            (_along, _shifted) = (0, 0);
            CountFrom(Position);
            Hold(_from);
        }
    }

    /// <summary>The pointer has the drawer at <paramref name="offset"/> now, and moves it on from there.</summary>
    void CountFrom(float offset)
    {
        (_from, _fromAlong) = (offset, _along);
        _give = offset - Resist(offset);
        if (!float.IsFinite(_give))
        {
            _give = 0;
        }
    }

    void Hold(float offset)
    {
        _stretch = MathF.Max(0, -offset);
        _held.Value = _heldSize - offset;
    }

    /// <summary>Where the pointer would have the drawer if nothing resisted.</summary>
    float Wanted => _from + _along - _fromAlong;

    /// <summary>The drawer has another size than when the pointer last moved it: from here on it goes from where it shows now.</summary>
    void Resized(float size)
    {
        if (size == _heldSize)
        {
            return;
        }

        float at = HeldOffset(size), was = Wanted;
        _heldSize = size;
        if (at >= 0)
        {
            _shifted += at - was;
            CountFrom(at);
            Hold(at);
        }
    }

    float Resist(float offset) => Resistance is { } resistance ? resistance(offset) : offset < 0 ? -MathF.Sqrt(-offset) : offset;

    float Along(Point p) => (Vertical ? p.Y - _start.Y : p.X - _start.X) * Sign;

    static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    void Move(in PanEvent e)
    {
        float along = Along(e.Position);
        if (_fromArea)
        {
            _pulled.Value = MathF.Max(0, -along);
            return;
        }

        Resized(SizeNow());
        _along = along;
        float offset = Resist(Wanted) + _give;
        if (float.IsFinite(offset))
        {
            Hold(offset);
            _move.Value = offset - SnapOffsetNow();
        }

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

    bool StartSwipe(in PanEvent e)
    {
        if (_fromArea)
        {
            if (-Along(e.Position) < 1)
            {
                return false;
            }

            _pulled.Value = 0;
            if (!_store.Request(true, new ChangeDetails(ChangeReason.Swipe, e.Pointer, e.Modifiers)))
            {
                _pulled.Value = -1;
                _tracking = false;
                return false;
            }
        }

        Grab();
        _store.Dragging = true;
        Haptics.Expect(e.Pointer, Haptic.LightImpact);
        return true;
    }

    void Up(in PanEvent e)
    {
        _tracking = false;
        float along = Along(e.Position);
        float speed = (Vertical ? e.Velocity.Y : e.Velocity.X) * Sign / 1000;
        float overall = along / (float)Math.Max(Ms(Dispatcher.Current.Now - _startAt), MinGestureMs);
        float size = SizeNow();
        if (!_fromArea)
        {
            Resized(size);
            _along = along;
        }

        _speed = speed * 1000;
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
                Snap(along + MathF.Min(0, _shifted), speed, size, in e);
            }
            else
            {
                Released(along + MathF.Min(0, _shifted), speed, size, in e);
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

    void Released(float along, float speed, float size, in PanEvent e)
    {
        bool close = !_reversed && speed >= FlickSpeed || along > MathF.Max(0.5f * size, 10);
        if (close && Close(size - along, speed, in e))
        {
            return;
        }

        _move.Value = 0;
    }

    void Pulled(float pulled, float speed, float size, in PanEvent e)
    {
        _pulled.Value = -1;
        bool keep = pulled >= (size > 0 ? 0.5f * size : PullFallback) || speed >= PullSpeed;
        if (!keep)
        {
            _store.Request(false, new ChangeDetails(ChangeReason.Swipe, e.Pointer, e.Modifiers));
        }
        else
        {
            Haptics.Answer(e.Pointer, Haptic.LightImpact);
        }
    }

    void Snap(float along, float speed, float size, in PanEvent e)
    {
        using var untracked = UntrackScope();
        var window = Window();
        float at = Wanted, from = at - along;
        float projected = at + (MathF.Abs(speed) >= FlickSpeed ? Math.Clamp(speed, -MaxProjectedSpeed, MaxProjectedSpeed) * Projection : 0);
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
            if (MathF.Abs(offsets[i] - from) < MathF.Abs(offsets[current] - from))
            {
                current = i;
            }
        }
        int best = -1;
        bool closable = !SnapToSequentialPoints || NearestClosed(offsets, count, current);
        float bestDistance = closable && !OnlyGrew(offsets[..count], size, projected) ? MathF.Abs(size - projected) : float.PositiveInfinity;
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
            if (SetSnap(_points[which[best]], new ChangeDetails(ChangeReason.Swipe, e.Pointer, e.Modifiers)))
            {
                Haptics.Answer(e.Pointer, Haptic.LightImpact);
            }
        }

        _move.Value = 0;
    }

    /// <summary>
    /// Whether a drawer that grew while it was held is nearer to closed only by that: at the size it had, the pointer left it
    /// nearer to a snap point.
    /// </summary>
    bool OnlyGrew(ReadOnlySpan<float> offsets, float size, float projected)
    {
        foreach (float o in offsets)
        {
            if (o < _shifted && MathF.Abs(projected - _shifted) < MathF.Abs(size - projected))
            {
                return true;
            }
        }

        return false;
    }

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
                return false;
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

    bool Close(float remaining, float speed, in PanEvent e)
    {
        float strength = speed <= 0.2f ? 1 : 0.1f + 0.9f * (Math.Clamp(MathF.Max(remaining, 0) / speed, 80, 360) - 80) / 280;
        _strength.Value = strength;
        if (_store.Request(false, new ChangeDetails(ChangeReason.Swipe, e.Pointer, e.Modifiers)))
        {
            Haptics.Answer(e.Pointer, Haptic.LightImpact);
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

    /// <summary>Initializes a new instance of the <see cref="DrawerProvider"/> class.</summary>
    public DrawerProvider()
    {
    }

    /// <summary>Builds content with this provider above it: the drawers built in it report to it.</summary>
    /// <param name="content">The function that builds the content.</param>
    /// <returns>The node <paramref name="content"/> built.</returns>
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

    /// <summary>Gets a value indicating whether a drawer built under the provider is open, read as a signal.</summary>
    /// <value><see langword="true"/> if a drawer is open; otherwise, <see langword="false"/>.</value>
    public bool Open => Frontmost() is not null;

    /// <summary>Gets how far open the drawer built under the provider is, for the app to step back as it opens, read as a signal.</summary>
    /// <value>From 0 (closed) to 1 (fully open), as <see cref="Drawer.Progress"/>.</value>
    public float Progress => Frontmost()?.Progress ?? 0;

    /// <summary>Gets a value indicating whether a drawer built under the provider is being swiped, read as a signal.</summary>
    /// <value><see langword="true"/> if a drawer is being swiped; otherwise, <see langword="false"/>.</value>
    public bool Swiping => Frontmost()?.Swiping ?? false;

    /// <summary>Makes a node the app's content that steps back while a drawer is open.</summary>
    /// <param name="node">The app's content.</param>
    /// <returns>The node.</returns>
    /// <remarks>It holds Open, and Dragging and Instant while a drawer is swiped.</remarks>
    public Node Indent(Node node) => node.State(NodeStates.Open | NodeStates.Dragging | NodeStates.Instant, States);

    /// <summary>Makes a node what shows round the app as it steps back.</summary>
    /// <param name="node">The background.</param>
    /// <returns>The node.</returns>
    /// <remarks>It holds Open, and Dragging and Instant while a drawer is swiped.</remarks>
    public Node IndentBackground(Node node) => node.State(NodeStates.Open | NodeStates.Dragging | NodeStates.Instant, States);

    NodeStates States()
    {
        var d = Frontmost();
        return d is null ? NodeStates.None : NodeStates.Open | (d.Swiping ? NodeStates.Dragging | NodeStates.Instant : 0);
    }
}
