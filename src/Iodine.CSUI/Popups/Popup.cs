using static Iodine.CSUI.UI;

namespace Iodine.CSUI;

/// <summary>
/// Represents something that opens over the window, beside the trigger that opened it or over the whole window: a
/// tooltip, a popover, a menu, a dialog.
/// </summary>
/// <remarks>
/// <para>It keeps whether it is open and on which trigger, asking <see cref="OnChange"/> first; opens and closes on
/// hover and keyboard focus after a rest; keeps open while the pointer crosses the corridor from trigger to popup;
/// closes on Escape, a press outside and focus leaving; moves focus in and gives it back; places its positioner beside
/// the trigger and follows it as views scroll; and holds the window while modal. How it does each is set by its
/// options; the families of <c>Iodine.Headless.CSUI</c> are made of it.</para>
/// <para>Give it its parts' nodes: <see cref="AddTrigger"/> for each trigger, then <see cref="Portal"/> where it is
/// built, holding a <see cref="Positioner"/> (beside the trigger) and its <see cref="Surface"/>, and if wanted an
/// <see cref="Arrow"/>, <see cref="Backdrop"/>, <see cref="Title"/>, <see cref="Description"/> and <see cref="Close"/>.
/// It hears the window's input through the portal node, which lives as long as the popup is in the tree.</para>
/// </remarks>
public sealed partial class Popup : IFreeWatcher
{
    static readonly TimeSpan PatientTime = TimeSpan.FromMilliseconds(500), Intent = TimeSpan.FromMilliseconds(40);
    const float SlowSpeed = 0.1f, Buffer = 0.5f;

    readonly Signal<bool> _open;
    readonly Signal<PopupTrigger?> _active = Signal<PopupTrigger?>(null);
    readonly Signal<ChangeReason> _reason = Signal(ChangeReason.None);
    readonly Signal<PopupInstant> _instant = Signal(PopupInstant.None);
    readonly Signal<AnchorPlacement> _placement = Signal(default(AnchorPlacement));
    readonly Signal<Bounds> _anchor = Signal(default(Bounds));
    readonly Signal<Node> _popupNode = Signal(default(Node));
    readonly Signal<Bounds> _point = Signal(default(Bounds));
    readonly Signal<Point> _cursor = Signal(default(Point));
    readonly Signal<Point> _linePoint = Signal(new Point(float.NaN, float.NaN));
    Node _lineFor;
    int _line = -1;
    Bounds[]? _lines;
    readonly Presence _presence;
    readonly List<PopupTrigger> _triggers = new();
    readonly Ticker _openTimer, _closeTimer, _intentTimer, _stickTimer;
    bool _focusWanted, _followed, _anchorSeen;
    Signal<bool>? _anchorLost;
    Node _positioner, _arrow, _title, _description, _host, _backdrop, _viewport;
    readonly FocusMemory _before = new();
    Node _watched;

    static readonly Context<Popup?> ParentDialog = new(null), Innermost = new(null);
    Popup? _parent, _nestedFrom;
    readonly Signal<int> _nested = Signal(0);
    readonly Signal<int> _closeParts = Signal(0);
    readonly Signal<bool> _dragging = Signal(false);
    bool _childDown;
    PositionerOptions _posOptions;
    bool _posRtl;
    int _surfaceCount;
    Func<bool>? _notMounted, _closing, _passThrough, _isModal, _backdropHidden;
    Action<bool>? _onPopupHover;
    Func<NodeStates>? _partStates, _dialogStates, _coverStates;

    PopupTrigger? _hovered, _seen, _pending, _focused, _focusBlock;

    /// <summary>The node it was last shown on by code that is no trigger of its own.</summary>
    PopupTrigger? _shownOn;
    bool _anchorGone;
    int _sweepAt = SweepFloor;
    const int SweepFloor = 16;
    ChangeReason _pendingReason;
    bool _overPopup, _popupSeen, _moveBlocked, _outsideDown, _stick = true, _held;
    PointerKind _pointer = PointerKind.Mouse;
    PointerKind? _openMethod;
    Point _lastMove;

    bool _polygon, _landed, _hasLast;
    Point _leave, _last;
    long _lastAt;

    /// <summary>Initializes a new instance of the <see cref="Popup"/> class.</summary>
    /// <param name="open">The signal that holds whether the popup is open: the popup reads and sets it.</param>
    public Popup(Signal<bool> open)
    {
        _open = open;
        _followed = open.Peek();
        _presence = new Presence(() => Open) { Completed = Done, Moves = () => Moves is { } moves && moves() };
        _openTimer = Ticker(OpenTick);
        _closeTimer = Ticker(CloseTick);
        _intentTimer = Ticker(PolygonClose);
        _stickTimer = Ticker(() => _stick = false);
    }

    /// <summary>The window's tooltip, when this is its popup: it finds the triggers, and puts the parts beside each.</summary>
    internal WindowTips? Tips { get; init; }

    /// <summary>The node whose tooltip this popup is open on, read as a signal.</summary>
    internal TipTrigger? ActiveTip => _active.Value as TipTrigger;

    internal void Hovering(PopupTrigger? over) => _hovered = over;

    /// <summary>The native menu the popup was made to show, once: it goes as the popup has closed.</summary>
    internal DrawnMenu? Drawn { get; set; }

    /// <summary>Gets or sets whether the popup stays closed now.</summary>
    /// <value>A function read as a signal, or <see langword="null"/> for a popup that is never disabled. The popup
    /// closes if it turns <see langword="true"/> while it is open.</value>
    public Func<bool>? Disabled { get; set; }

    /// <summary>Gets or sets the function that says whether the popup still moves by other means than its transitions, such as a spring.</summary>
    /// <value>The function, asked at each frame, or <see langword="null"/>. A closing popup stays until it is <see langword="false"/>.</value>
    public Func<bool>? Moves { get; set; }

    /// <summary>
    /// Gets or sets the handler asked before the popup opens, moves to another trigger or closes, with why.
    /// </summary>
    /// <value>The handler, or <see langword="null"/>. It cancels the details to keep the popup as it is.</value>
    public ChangeHandler<bool>? OnChange { get; set; }

    /// <summary>
    /// Gets or sets the handler called once the popup has finished opening or closing, its transitions done.
    /// </summary>
    /// <value>The handler, given whether the popup opened, or <see langword="null"/>.</value>
    public Action<bool>? Completed { get; set; }

    /// <summary>Gets or sets the handler called just before <see cref="Completed"/>.</summary>
    /// <value>The handler, given whether the popup opened, or <see langword="null"/>. It is for the code that builds a
    /// family of popups and keeps its own state.</value>
    public Action<bool>? Settled { get; set; }

    /// <summary>
    /// Gets or sets the group of popups that show one after another without waiting, such as tooltips.
    /// </summary>
    /// <value>The group, or <see langword="null"/> for none.</value>
    public PopupGroup? Group { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the popup opens beside its trigger, placed by its
    /// <see cref="Positioner"/>, or over the whole window, as a dialog does.
    /// </summary>
    /// <value><see langword="true"/>, the default, to open beside the trigger; <see langword="false"/> to open over the
    /// window.</value>
    /// <remarks>
    /// Over the window, its portal is an overlay holding its backdrop, viewport and surface in that order; one built
    /// inside another's surface is nested in it; a press closes it only on its backdrop or outside its surface; and
    /// focus leaving a modal one doesn't close it.
    /// </remarks>
    public bool Anchored { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the popup is placed against a point (<see cref="AnchorAt"/>, a context
    /// menu's) rather than its trigger.
    /// </summary>
    /// <value><see langword="true"/> to place it against a point; otherwise, <see langword="false"/>.</value>
    public bool AnchorsToPoint { get; set; }

    /// <summary>
    /// Gets or sets a function that places the positioner itself, in place of anchoring it beside the trigger.
    /// </summary>
    /// <value>A function given the positioner that returns where its corner goes in the window, or
    /// <see langword="null"/> to anchor it as usual; or <see langword="null"/> for none.</value>
    /// <remarks>
    /// It runs in the positioner's placing binding, so what it reads places the positioner again in the same frame when
    /// it changes. A select lays its list over its trigger this way.
    /// </remarks>
    public Func<Node, AnchorPlacement?>? Placing { get; set; }

    /// <summary>
    /// Gets or sets the side of the trigger the popup goes on where the positioner's options don't say.
    /// </summary>
    /// <value>The side; <see cref="Side.Bottom"/> by default.</value>
    public Side DefaultSide { get; set; } = Side.Bottom;

    /// <summary>Gets or sets where along that side the popup goes where the positioner's options don't say.</summary>
    /// <value>The alignment; centred by default.</value>
    public Alignment DefaultAlign { get; set; } = Alignment.Center;

    /// <summary>
    /// Gets or sets what the popup does when the window has no room, where the positioner's options don't say.
    /// </summary>
    /// <value>The avoidance.</value>
    public CollisionAvoidance DefaultCollisionAvoidance { get; set; }

    /// <summary>
    /// Gets or sets the draw order among overlays of a popup over the window (<see cref="Anchored"/> off).
    /// </summary>
    /// <value>The layer; 1000 by default.</value>
    public int Layer { get; set; } = 1000;

    /// <summary>
    /// Gets or sets how long the pointer rests on a trigger before the popup opens, for triggers that don't say.
    /// </summary>
    /// <value>The delay; 600 milliseconds by default.</value>
    public TimeSpan HoverDelay { get; set; } = TimeSpan.FromMilliseconds(600);

    /// <summary>
    /// Gets or sets how long after the pointer leaves trigger and popup the popup closes, for triggers that don't say.
    /// </summary>
    /// <value>The delay; zero, at once, by default.</value>
    public TimeSpan HoverCloseDelay { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the hover delay is a rest, started again as the pointer moves over the
    /// trigger, or a wait from when it arrived.
    /// </summary>
    /// <value><see langword="true"/>, the default, for a rest; <see langword="false"/> for a wait, as a preview card's
    /// and a submenu's are.</value>
    public bool HoverRest { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the pointer may cross from trigger to popup and stay on it.
    /// </summary>
    /// <value><see langword="true"/>, the default, if the pointer may move onto the popup; otherwise,
    /// <see langword="false"/>.</value>
    public bool Hoverable { get; set; } = true;

    /// <summary>Gets or sets along which axes the popup follows the pointer over its trigger.</summary>
    /// <value>The axes; <see cref="CursorAxis.None"/>, the default, to sit against the whole trigger.</value>
    /// <remarks>
    /// The anchor is the trigger's box narrowed to the pointer along those axes: it is where the pointer rested as the
    /// popup opened, and follows the pointer while it is open and while it closes, until the pointer is on the popup.
    /// Opened from the keyboard, the popup sits against the whole trigger. Following both axes, the pointer can't reach
    /// the popup, as if <see cref="Hoverable"/> were off. The positioner holds <see cref="NodeStates.Instant"/>
    /// meanwhile, so a transition on its place doesn't trail the pointer.
    /// </remarks>
    public CursorAxis TrackCursor { get; set; }

    bool ReachesPopup => Hoverable && TrackCursor != CursorAxis.Both;

    /// <summary>
    /// Gets or sets a value indicating whether the popup sits against one line of a trigger that is a part of some text
    /// broken over several lines, such as a link, rather than the box around all of them.
    /// </summary>
    /// <value><see langword="true"/> to sit against one line; <see langword="false"/>, the default, for the whole box.</value>
    /// <remarks>
    /// The line is the one the pointer was last on before it opened, kept while it is open. Opened another way, it sits
    /// against the line on its side: the first line's above, the last line's below, the lines reaching furthest to either
    /// side beside them. A trigger on two lines that don't overlap, opened by the pointer on neither, sits against both.
    /// </remarks>
    public bool AnchorToLine { get; set; }

    /// <summary>Gets or sets a value indicating whether a popup hover opened closes as the pointer leaves.</summary>
    /// <value><see langword="true"/>, the default, to close it; <see langword="false"/> to keep it, as a menubar's
    /// menus do.</value>
    public bool HoverCloses { get; set; } = true;

    bool LeaveCloses => HoverCloses && !_held;

    /// <summary>Keeps a popup that hover opened from closing as the pointer leaves, until it next closes.</summary>
    /// <remarks>
    /// A menu holds itself so once a submenu opens from it, the pointer moves inside a submenu, or a press lands in it:
    /// the user has gone into it, and a pointer drifting off shouldn't take it away. Escape, a press outside and the
    /// trigger still close it. Nothing happens while it is closed.
    /// </remarks>
    public void HoldOpen()
    {
        if (OpenNow && !_held)
        {
            _held = true;
            StopClosing();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether, once the popup shows, a trigger the pointer crosses on its way to the
    /// popup waits for the corridor.
    /// </summary>
    /// <value><see langword="true"/> to let crossed triggers wait; otherwise, <see langword="false"/>.</value>
    /// <remarks>
    /// The pointer on another trigger moves the popup there at once, but one crossed on the way waits: if the corridor
    /// gives up with the pointer on a trigger, the popup moves there. A navigation menu does this.
    /// </remarks>
    public bool CrossedTriggersWait { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether, while the popup is still showing, closing or not, the pointer on a
    /// trigger opens it at once, as a navigation menu does.
    /// </summary>
    /// <value><see langword="true"/> to open at once while shown; otherwise, <see langword="false"/>.</value>
    public bool OpensAtOnceWhileShown { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a press on the trigger soon after the pointer opened the popup, within
    /// 500 milliseconds, keeps it open, now pressed open.
    /// </summary>
    /// <value><see langword="true"/> to keep it open; otherwise, <see langword="false"/>.</value>
    public bool PatientClick { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a trigger taking focus from the keyboard opens the popup, as a tooltip's
    /// and a preview card's do.
    /// </summary>
    /// <value><see langword="true"/> if keyboard focus opens it; otherwise, <see langword="false"/>.</value>
    public bool OpensOnFocus { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether, with <see cref="OpensOnFocus"/>, the popup opens after the trigger's
    /// hover delay rather than at once, as a preview card does.
    /// </summary>
    /// <value><see langword="true"/> to wait; otherwise, <see langword="false"/>.</value>
    public bool FocusOpenWaits { get; set; }

    /// <summary>Gets or sets a value indicating whether the popup takes focus.</summary>
    /// <value><see langword="true"/> if it takes focus; otherwise, <see langword="false"/>.</value>
    /// <remarks>
    /// Opened other than by hover, it moves focus in (to its first Tab stop, else its surface, or
    /// <see cref="InitialFocusTo"/>), closing gives focus back (<see cref="FocusReturn"/>), and focus leaving it closes
    /// it.
    /// </remarks>
    public bool TakesFocus { get; set; }

    /// <summary>Gets or sets where focus goes as the popup opens.</summary>
    /// <value>A function given how the popup was opened (<see langword="null"/> from code) that returns the node to
    /// focus, or <see langword="null"/> for the first Tab stop.</value>
    public Func<PointerKind?, Node>? InitialFocusTo { get; set; }

    /// <summary>Gets or sets where focus goes as the popup closes.</summary>
    /// <value>A function given how the popup was closed (<see langword="null"/> from code) that returns the node to
    /// focus, or <see langword="null"/> for its trigger.</value>
    /// <remarks>
    /// When that node is gone or can't take focus, a deleted row's trigger or a disabled one, focus goes to the node
    /// that had it most recently and still can, outside the popup; failing that, to the popup's nearest ancestor that
    /// can. The window remembers the last 16 nodes that had focus.
    /// </remarks>
    public Func<PointerKind?, Node>? FinalFocusTo { get; set; }

    /// <summary>Gets or sets which closings give focus back.</summary>
    /// <value>The closings; by default all but one the pointer opened.</value>
    public PopupFocusReturn FocusReturn { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether, with no trigger to give focus back to, the popup gives it to what held
    /// it as it opened, as a dialog and a menu do.
    /// </summary>
    /// <value><see langword="true"/> to give focus back to what held it; otherwise, <see langword="false"/>.</value>
    public bool FocusBackToPrevious { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether focus moving out closes the popup however it opened, the pointer
    /// included, as a navigation menu's does.
    /// </summary>
    /// <value><see langword="true"/> to close it whenever focus leaves; otherwise, <see langword="false"/>.</value>
    public bool FocusOutAlwaysCloses { get; set; }

    /// <summary>
    /// Gets or sets which nodes focus may move to without leaving the popup, such as a navigation menu's whole root.
    /// </summary>
    /// <value>A test of a node, or <see langword="null"/> for the popup's own parts only.</value>
    public Func<Node, bool>? Inside { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a mouse closes the popup by a click outside, down and up both, rather
    /// than as the press outside goes down.
    /// </summary>
    /// <value><see langword="true"/> to close on a click, as a popover does since it holds work;
    /// <see langword="false"/>, the default, to close as the press goes down.</value>
    /// <remarks>Touch always closes it as the press goes down.</remarks>
    public bool ClosesOnClickOutside { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the popup closes once what it is placed against is out of sight: scrolled out
    /// of the view it is in, hidden, or removed.
    /// </summary>
    /// <value><see langword="true"/> to close it then, for <see cref="ChangeReason.AnchorHidden"/>, as what belongs to one
    /// cell or row does; <see langword="false"/>, the default, to leave it open beside where that was.</value>
    /// <remarks>Set it before the <see cref="Portal"/> is built. A popup that opens with its anchor out of sight, or moves to one
    /// that is, waits for it to be seen first. With <see cref="Placing"/>, it goes by the
    /// <see cref="AnchorPlacement.AnchorHidden"/> that returns.</remarks>
    public bool ClosesWhenAnchorHidden { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a press outside, or on its backdrop, closes the popup.
    /// </summary>
    /// <value><see langword="true"/>, the default, if such a press closes it; otherwise,
    /// <see langword="false"/>.</value>
    public bool PointerDismissal { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether a press outside doesn't close the popup, for now, as for a context menu
    /// just opened by a long press.
    /// </summary>
    /// <value><see langword="true"/> to ignore presses outside; otherwise, <see langword="false"/>.</value>
    public bool IgnoreOutsidePress { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether only Escape, a close part, its trigger or code close the popup, as for
    /// an alert dialog.
    /// </summary>
    /// <value><see langword="true"/> to close only that way; otherwise, <see langword="false"/>.</value>
    public bool Alert { get; set; }

    /// <summary>Gets or sets the rule for which of the popup's openings and closings skip their transition.</summary>
    /// <value>The rule; <see cref="PopupInstants.Press"/> by default.</value>
    public PopupInstantRule Instants { get; set; } = PopupInstants.Press;

    /// <summary>Gets or sets how the popup holds the window while it is open.</summary>
    /// <value>The modality; <see cref="PopupModal.None"/> by default.</value>
    public PopupModal Modality { get; set; }

    /// <summary>
    /// Gets or sets what the popup's modal layer holds while it is open, where that isn't fixed by
    /// <see cref="Modality"/>.
    /// </summary>
    /// <value>A function read as a signal, or <see langword="null"/> to follow <see cref="Modality"/>.</value>
    public Func<ModalMode>? ModalLayer { get; set; }

    /// <summary>
    /// Gets or sets what stays in the pointer's reach while the popup's layer holds the pointer, such as its trigger,
    /// to press it again.
    /// </summary>
    /// <value>A function that returns the node, or <see langword="null"/> for none.</value>
    public Func<Node>? Reach { get; set; }

    /// <summary>
    /// Gets or sets where the pointer heads from a trigger hover opened when there is no positioner, such as a
    /// navigation menu's viewport in place.
    /// </summary>
    /// <value>The node, or <see langword="default"/> for none.</value>
    /// <remarks>
    /// The corridor runs to it, on the side it mostly lies, and keeps the triggers crossed on the way from taking over.
    /// </remarks>
    public Node CorridorTarget { get; set; }

    Node CorridorTo => _positioner.IsAlive ? _positioner : CorridorTarget;

    bool IsDisabled
    {
        get
        {
            if (Disabled is null)
            {
                return false;
            }

            using (UntrackScope())
            {
                return Disabled();
            }
        }
    }

    /// <summary>Gets a value indicating whether the popup is open: asked for, and not disabled.</summary>
    /// <value><see langword="true"/> if it is open; otherwise, <see langword="false"/>. Reading it inside a computation
    /// subscribes the computation.</value>
    public bool Open => _open.Value && !(Disabled?.Invoke() ?? false);

    bool OpenNow
    {
        get
        {
            if (!_open.Peek())
            {
                return false;
            }

            if (Disabled is not { } disabled)
            {
                return true;
            }

            using (UntrackScope())
            {
                return !disabled();
            }
        }
    }

    /// <summary>Gets a value indicating whether the popup is open, read without subscribing.</summary>
    /// <value><see langword="true"/> if it is open; otherwise, <see langword="false"/>.</value>
    public bool IsOpenNow => OpenNow;

    /// <summary>
    /// Gets what opened the popup last: the kind of pointer, or the keyboard, of the request that opened it.
    /// </summary>
    /// <value>The kind of pointer, or <see langword="null"/> for code.</value>
    public PointerKind? OpenMethod => _openMethod;

    /// <summary>
    /// Gets or sets a value indicating whether the popup's surface is being dragged, as a drawer is when swiped.
    /// </summary>
    /// <value><see langword="true"/> while it is dragged; otherwise, <see langword="false"/>. Reading it inside a
    /// computation subscribes the computation.</value>
    /// <remarks>
    /// While it is dragged, the popup's parts hold <see cref="NodeStates.Dragging"/> and
    /// <see cref="NodeStates.Instant"/>, so they follow the pointer at once.
    /// </remarks>
    public bool Dragging
    {
        get => _dragging.Value;
        set => _dragging.Value = value;
    }

    /// <summary>Places the popup against <paramref name="box"/> rather than its trigger.</summary>
    /// <param name="box">The box in window coordinates; for a context menu, the pointer as a 0×0 box.</param>
    public void AnchorAt(Bounds box) => _point.Value = box;

    /// <summary>
    /// Gets a value indicating whether the pointer is on its way from the trigger it left to the popup, crossing the
    /// corridor between them.
    /// </summary>
    /// <value><see langword="true"/> while the pointer crosses the corridor; otherwise,
    /// <see langword="false"/>.</value>
    public bool InCorridor => _polygon;

    /// <summary>Gets the positioner part, while it is built.</summary>
    /// <value>The positioner's node, or <see langword="default"/> when it isn't built.</value>
    public Node PositionerNode => _positioner;

    /// <summary>Gets the portal node, which hears the window's input for the popup.</summary>
    /// <value>The portal's node.</value>
    public Node Host => _host;

    /// <summary>Gets what held focus as the popup opened.</summary>
    /// <value>The node, or <see langword="default"/> for none. In a list's row it is the item that held focus: the row that shows it now,
    /// the list while none does, or <see langword="default"/> once it has gone.</value>
    public Node FocusBefore => _before.Node;

    /// <summary>Gets the surface part, while it is built.</summary>
    /// <value>The surface's node, or <see langword="default"/> when it isn't built.</value>
    public Node SurfaceNode => _popupNode.Peek();

    /// <summary>Gets how many close parts are in the popup now.</summary>
    /// <value>The number of close parts. Reading it inside a computation subscribes the computation.</value>
    public int CloseParts => _closeParts.Value;

    /// <summary>Gets where the popup is in opening or closing.</summary>
    /// <value>The status. Reading it inside a computation subscribes the computation.</value>
    public TransitionStatus Status => _presence.Status;

    /// <summary>
    /// Gets a value indicating whether the popup's parts are in the tree: open, or closing until their transitions have
    /// run.
    /// </summary>
    /// <value><see langword="true"/> while the parts are in the tree; otherwise, <see langword="false"/>. Reading it
    /// inside a computation subscribes the computation.</value>
    public bool Mounted => _presence.Mounted;

    /// <summary>Gets what last opened or closed the popup.</summary>
    /// <value>The reason. Reading it inside a computation subscribes the computation.</value>
    public ChangeReason Reason => _reason.Value;

    /// <summary>
    /// Gets why the popup opened or closed without its transition, if it did (see <see cref="Instants"/>).
    /// </summary>
    /// <value>The instant, or <see cref="PopupInstant.None"/>. Reading it inside a computation subscribes the
    /// computation.</value>
    public PopupInstant Instant => _instant.Value;

    /// <summary>
    /// Gets where the popup's positioner was placed: the side and alignment it landed on, the space there, the arrow's
    /// offset.
    /// </summary>
    /// <value>The placement. Reading it inside a computation subscribes the computation.</value>
    public AnchorPlacement Placement => _placement.Value;

    /// <summary>Gets a value indicating whether the popup, as last placed, is about as wide as its window.</summary>
    /// <value>
    /// <see langword="true"/> if it is at least the window's width less 20 pixels; otherwise, <see langword="false"/>,
    /// as it is before it is first placed.
    /// </value>
    /// <remarks>
    /// It is read as a signal, changing as the popup is placed. A menu or select opened by touch holds the window
    /// from the finger only then, so a narrow one leaves the page under it to scroll.
    /// </remarks>
    public bool SpansWindow
    {
        get
        {
            _ = _placement.Value;
            if (!_positioner.IsAlive)
            {
                return false;
            }

            var at = _positioner.WindowBounds();
            return at.Box.Width > 0 && at.Box.Width >= at.Window.Width - 20;
        }
    }

    /// <summary>Gets the trigger's box in the window, as the popup was last placed against it.</summary>
    /// <value>The box. Reading it inside a computation subscribes the computation.</value>
    public Bounds AnchorBox => _anchor.Value;

    /// <summary>Gets the trigger the popup is open on, or was last.</summary>
    /// <value>The trigger's node: a lone trigger when it was opened with none. Reading it inside a computation
    /// subscribes the computation.</value>
    public Node ActiveTrigger => ActiveEntry()?.Node ?? default;

    PopupTrigger? ActiveEntry()
    {
        var a = _active.Value;
        if (a is not null)
        {
            return a;
        }
        return _open.Value && _triggers.Count == 1 ? _triggers[0] : null;
    }

    PopupTrigger? ActiveNow
    {
        get
        {
            using (UntrackScope())
            {
                return ActiveEntry();
            }
        }
    }

    /// <summary>Returns whether the popup is open on <paramref name="t"/>.</summary>
    /// <param name="t">The trigger.</param>
    /// <returns><see langword="true"/> if the popup is open on the trigger; otherwise,
    /// <see langword="false"/>.</returns>
    /// <remarks>Reading it inside a computation subscribes the computation.</remarks>
    public bool OpenOn(PopupTrigger t) => Open && ActiveEntry() == t;

    /// <summary>Returns the surface while the popup is open on <paramref name="t"/>, for the trigger to say it controls it.</summary>
    /// <param name="t">The trigger.</param>
    /// <returns>The surface's node, or <see langword="default"/> while the popup is closed, open on another trigger, or not built.</returns>
    /// <remarks>
    /// Reading it inside a computation subscribes the computation:
    /// <c>trigger.Node.Controls(() =&gt; popup.SurfaceFor(trigger))</c>.
    /// </remarks>
    public Node SurfaceFor(PopupTrigger t) => OpenOn(t) ? _popupNode.Value : default;

    /// <summary>Returns whether the popup is open on <paramref name="t"/>, read without subscribing.</summary>
    /// <param name="t">The trigger.</param>
    /// <returns><see langword="true"/> if the popup is open on the trigger; otherwise,
    /// <see langword="false"/>.</returns>
    public bool OpenOnNow(PopupTrigger t)
    {
        using (UntrackScope())
        {
            return Open && ActiveEntry() == t;
        }
    }

    /// <summary>Gets the trigger the popup is open on, read without subscribing.</summary>
    /// <value>The trigger's node.</value>
    public Node ActiveTriggerNow => ActiveNow?.Node ?? default;

    /// <summary>Gets what last opened or closed the popup, read without subscribing.</summary>
    /// <value>The reason.</value>
    public ChangeReason ReasonNow
    {
        get
        {
            using (UntrackScope())
            {
                return _reason.Value;
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether the popup was opened by hover and a press now would keep it open, within 500
    /// milliseconds of opening.
    /// </summary>
    /// <value><see langword="true"/> if a press would keep it open; otherwise, <see langword="false"/>.</value>
    public bool Sticky => HoverOpened && _stick;

    /// <summary>Gets a value indicating whether the popup was opened by hover, read without subscribing.</summary>
    /// <value><see langword="true"/> if hover opened it; otherwise, <see langword="false"/>.</value>
    public bool HoverOpenedNow => HoverOpened;

    /// <summary>Drops a hover or focus opening that is pending, so that a press decides instead.</summary>
    public void StopTimers()
    {
        _openTimer.Stop();
        _pending = null;
    }

    NodeStates PartStates() => (Open ? NodeStates.Open : 0)
        | (_instant.Value != PopupInstant.None || _dragging.Value || TrackCursor != CursorAxis.None ? NodeStates.Instant : 0);

    /// <summary>Asks the popup to open, on the trigger <paramref name="details"/> names, or to close.</summary>
    /// <param name="open"><see langword="true"/> to open; <see langword="false"/> to close.</param>
    /// <param name="details">Why, from where and by what; <see cref="OnChange"/> hears them first and can cancel
    /// them.</param>
    /// <param name="again"><see langword="true"/> to ask even when nothing would change, as a patient click making a
    /// popover hover opened a pressed one does.</param>
    /// <returns><see langword="true"/> if the popup changed; <see langword="false"/> if nothing would change, it is
    /// disabled, or the change was cancelled.</returns>
    /// <remarks>Opening when open on another trigger moves it there.</remarks>
    public bool Request(bool open, ref ChangeDetails details, bool again = false)
    {
        bool was = open ? OpenNow : _open.Peek();
        PopupTrigger? to = open ? Find(details.Trigger) : null;
        if (open && IsDisabled)
        {
            return false;
        }

        if (!again && open == was && (!open || to == ActiveNow))
        {
            return false;
        }

        OnChange?.Invoke(open, ref details);
        if (details.IsCanceled)
        {
            return false;
        }

        Apply(open, to, in details, was);
        return true;
    }

    /// <summary>
    /// Asks the popup to open or close, as <see cref="Request(bool, ref ChangeDetails, bool)"/> does, with details
    /// passed by value.
    /// </summary>
    /// <param name="open"><see langword="true"/> to open; <see langword="false"/> to close.</param>
    /// <param name="details">Why, from where and by what.</param>
    /// <param name="again"><see langword="true"/> to ask even when nothing would change.</param>
    /// <returns><see langword="true"/> if the popup changed; otherwise, <see langword="false"/>.</returns>
    public bool Request(bool open, ChangeDetails details, bool again = false) => Request(open, ref details, again);

    void Apply(bool open, PopupTrigger? to, in ChangeDetails d, bool was)
    {
        if (!open && was && Tips is null)
        {
            bool asked = _open.Peek();
            CloseOpenedInside(d.Reason);
            if (asked && !_open.Peek())
            {
                return;
            }
        }

        _openTimer.Stop();
        _closeTimer.Stop();
        _pending = null;
        _anchorGone = false;
        if (open)
        {
            Tips?.Beside(to!.Node);
        }

        ChangeReason openedBy;
        using (UntrackScope())
        {
            openedBy = _reason.Value;
        }

        if (!open)
        {
            _polygon = false;
            _held = false;
            _intentTimer.Stop();
            _stickTimer.Stop();
            StopWaiting(d.Reason);
        }
        _followed = open;
        bool fromGroup = Group is { } g && open && g.InstantPhase;
        using (BatchScope())
        {
            if (open)
            {
                var before = ActiveNow;
                _active.Value = to;
                if (!was || ActiveNow != before)
                {
                    _anchorSeen = false;
                    if (_anchorLost is { } lost)
                    {
                        lost.Value = false;
                    }
                }

                if (!was)
                {
                    if (AnchorsToPoint && _host.IsAlive)
                    {
                        _host.Store.OpenedAtPoint++;
                    }

                    _openMethod = d.Pointer;
                    _before.Note(_host.IsAlive ? _host.FocusedInWindow() : default);
                }
            }
            _instant.Value = fromGroup ? PopupInstant.Delay : NextInstant(open, in d);
            _reason.Value = d.Reason;
            _open.Value = open;
        }
        if (open)
        {
            if (d.Reason == ChangeReason.TriggerHover && PatientClick)
            {
                _stick = true;
                _stickTimer.Start(PatientTime);
            }
            if (TakesFocus && d.Reason != ChangeReason.TriggerHover && (!was || openedBy == ChangeReason.TriggerHover))
            {
                _focusWanted = !InitialFocus();
                if (_focusWanted && _host.IsAlive)
                {
                    _host.Store.FocusPopupInFrame(_host, this);
                }
            }

            Group?.Opened(this);
            if (Anchored && !AnchorsToPoint && to is not null && (to == _shownOn || Tips is not null))
            {
                to.Node.Store.WatchAnchor(this);
            }
        }
        else if (was)
        {
            ReturnFocus(openedBy, in d);
            Group?.Closed(this);
        }
    }

    /// <summary>
    /// Follows the app writing the signal itself: the popup opens and closes as <see cref="Show"/> and <see cref="Hide"/>
    /// have it, so focus goes in and comes back.
    /// </summary>
    void FollowSignal()
    {
        bool open = _open.Value;
        if (open == _followed)
        {
            return;
        }

        using (UntrackScope())
        {
            Apply(open, null, new ChangeDetails(ChangeReason.ImperativeAction), was: !open);
        }
    }

    /// <summary>Notes, as <see cref="Placing"/> places the popup, whether what it is placed against shows: one not seen yet isn't lost.</summary>
    void NoteAnchor(bool hidden)
    {
        if (_anchorLost is { } lost && OpenNow)
        {
            _anchorSeen |= !hidden;
            lost.Value = hidden && _anchorSeen;
        }
    }

    void FollowAnchor()
    {
        if (!Open)
        {
            LeaveAnchor();
            return;
        }

        bool lost = _anchorLost!.Value;
        if (Placing is null && !AnchorsToPoint)
        {
            var trigger = ActiveTrigger;
            bool shows = trigger.IsAlive && trigger.IsShowing();
            if (trigger != _watched)
            {
                LeaveAnchor();
            }

            if (shows && _watched == default)
            {
                _watched = trigger;
                trigger.Store.Watch(trigger, this);
            }

            _anchorSeen |= shows;
            lost |= _anchorSeen && !shows;
        }

        if (lost)
        {
            using (UntrackScope())
            {
                Request(false, new ChangeDetails(ChangeReason.AnchorHidden));
            }
        }
    }

    void LeaveAnchor()
    {
        if (_watched.IsAlive)
        {
            _watched.Store.Unwatch(_watched, this);
        }

        _watched = default;
    }

    void ForgetAnchor()
    {
        LeaveAnchor();
        _anchorLost = null;
    }

    PopupInstant NextInstant(bool open, in ChangeDetails d)
    {
        PopupInstant now;
        using (UntrackScope())
        {
            now = _instant.Value;
        }

        return Instants(open, in d, now);
    }

    void IFreeWatcher.Freed(Node node)
    {
        if (node == _watched)
        {
            _watched = default;
            _anchorLost!.Value = true;
            return;
        }

        bool open;
        using (UntrackScope())
        {
            open = _open.Value;
        }

        if (open)
        {
            Group?.Closed(this);
        }
    }

    internal void CloseForGroup()
    {
        var d = new ChangeDetails(ChangeReason.None);
        if (!Request(false, ref d))
        {
            return;
        }

        _instant.Value = PopupInstant.Delay;
    }

    void FollowDisabled()
    {
        if (Disabled is not { } disabled || !disabled())
        {
            return;
        }

        using (UntrackScope())
        {
            Request(false, new ChangeDetails(ChangeReason.Disabled));
        }
    }

    void Done(bool opened)
    {
        if (!opened)
        {
            _stick = true;
            _active.Value = null;
            _anchor.Value = default;
            if (_host.IsAlive && (_shownOn is not null || Tips is not null))
            {
                _host.Store.UnwatchAnchor(this);
            }

            _shownOn = null;
            Tips?.Leave();
        }
        Settled?.Invoke(opened);
        Completed?.Invoke(opened);
        if (!opened)
        {
            Drawn?.Closed();
        }
    }

    /// <summary>Closes the popup from code, as the app's own action.</summary>
    public void Hide() => Request(false, new ChangeDetails(ChangeReason.ImperativeAction));

    /// <summary>Opens the popup from code, beside any node.</summary>
    /// <param name="trigger">The node to open beside: one of its triggers, or any other; <see langword="default"/> for
    /// none, as for a dialog.</param>
    /// <remarks>
    /// <para>It is how a popup opens at something other than a click on its trigger: a double click, a key, a chosen menu
    /// item.</para>
    /// <code>
    /// cell.OnClick(e =&gt; { if (e.ClickCount == 2) { editor.Show(cell); } });
    /// </code>
    /// <para>The node needs no <see cref="AddTrigger"/>, and is as a trigger while the popup is open on it: the popup goes
    /// beside it and follows it, a press on it is no press outside, and focus returns to it, or where it can't take
    /// focus, to what last had it. Showing it on another node moves it there. If the node is freed, or its row of a virtual
    /// list is put aside or given another item, a popup beside it closes, with <see cref="ChangeReason.Missing"/>; one over
    /// the window (<see cref="Anchored"/> off), as a dialog with what a person typed in it, stays.</para>
    /// <para>Shown beside a node in another popup, it belongs to that one, wherever its portal is: focus and presses in it
    /// don't close the other, which closes it as it closes. A modal dialog holds the window from all that isn't in it, so for a
    /// node in one the portal is built in the dialog.</para>
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="trigger"/> has been freed.</exception>
    public void Show(Node trigger)
    {
        var was = _shownOn;
        if (trigger != default)
        {
            if (!trigger.IsAlive)
            {
                throw new ArgumentException("Iodine: A popup can't open beside a node that has been freed.", nameof(trigger));
            }

            if (Find(trigger) is null)
            {
                _shownOn = new PopupTrigger(trigger);
            }
        }

        if (!Request(true, new ChangeDetails(ChangeReason.ImperativeAction, trigger: trigger)) && ActiveNow != _shownOn)
        {
            _shownOn = was;
        }
    }

    /// <summary>
    /// The node the popup was shown on by code is gone, or shows something else: the popup closes once what runs now is done,
    /// as its handler is the app's.
    /// </summary>
    internal void AnchorGone()
    {
        _anchorGone = true;
        _closeTimer.Start(TimeSpan.Zero);
    }

    /// <summary>The node the popup is open on, if it is one to close with; default once it isn't open there.</summary>
    internal Node WatchedAnchor => _host.IsAlive && OpenNow && ActiveNow is { } t && (t == _shownOn || Tips is not null) ? t.Node : default;

    PopupTrigger? Find(Node node)
    {
        if (node == default)
        {
            return null;
        }

        if (Tips is { } tips)
        {
            return tips.Find(node);
        }

        if (_shownOn is { } shown && shown.Node == node)
        {
            return shown;
        }

        foreach (var t in _triggers)
        {
            if (t.Node == node)
            {
                return t;
            }
        }

        return null;
    }

    PopupTrigger? TriggerAround(Node node)
    {
        if (!node.IsAlive)
        {
            return null;
        }

        if (Tips is { } tips)
        {
            return tips.Around(node);
        }

        if (_shownOn is { Node.IsAlive: true } shown && shown == ActiveNow && shown.Node.Contains(node))
        {
            return shown;
        }

        foreach (var t in _triggers)
        {
            if (t.Node.IsAlive && t.Node.Contains(node))
            {
                return t;
            }
        }

        return null;
    }

    /// <summary>Makes <paramref name="node"/> a trigger of the popup.</summary>
    /// <param name="node">The trigger's node.</param>
    /// <returns>The trigger, whose settings say how it opens the popup: on hover, on keyboard focus.</returns>
    /// <remarks>
    /// <para>The node holds <see cref="NodeStates.Open"/> while the popup is open on it. Nothing else opens it until the
    /// trigger says so: a click on the node does nothing by itself. Call <see cref="Press"/> from the node's own, which
    /// opens the popup, and closes it again:</para>
    /// <code>
    /// var trigger = popup.AddTrigger(button);
    /// button.OnClick(e =&gt; popup.Press(trigger, in e));
    /// </code>
    /// <para>To open the popup some other way, leave this out and call <see cref="Show"/> with the node.</para>
    /// </remarks>
    public PopupTrigger AddTrigger(Node node)
    {
        if (_triggers.Count < SweepFloor || _triggers.Count >= _sweepAt)
        {
            _triggers.RemoveAll(static t => !t.Node.IsAlive);
            _sweepAt = Math.Max(SweepFloor, _triggers.Count * 2);
        }

        var t = new PopupTrigger(node);
        _triggers.Add(t);
        node.OnHover(on =>
        {
            if (on)
            {
                _hovered = t;
            }
            else if (_hovered == t)
            {
                _hovered = null;
            }
        });
        node.State(NodeStates.Open, () => OpenOn(t));
        return t;
    }
}
