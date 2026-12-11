using System.Diagnostics;
using Iodine.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// Why a popup opened, closed or moved without its usual transition. Its parts hold <see cref="NodeStates.Instant"/>
/// while it is anything but <see cref="None"/>, so their styles can leave transitions off.
/// </summary>
public enum PopupInstant : byte
{
    /// <summary>An ordinary open or close: transitions play.</summary>
    None,
    /// <summary>A tooltip opened at once because one in its group had just shown, or closed because another in its group opened.</summary>
    Delay,
    /// <summary>It opened because its trigger took focus from the keyboard, or (a popover) closed as focus left it.</summary>
    Focus,
    /// <summary>It was dismissed: Escape, or a press on its trigger.</summary>
    Dismiss,
    /// <summary>A popover opened or closed from the keyboard: Enter or Space on its trigger.</summary>
    Click,
    /// <summary>
    /// A menu of a menubar opened or closed as another of the bar's took its place, or as focus moved between them:
    /// the bar's menus swap without playing their transitions.
    /// </summary>
    Group,
}

/// <summary>
/// Where a popup's positioner goes against its trigger (<see cref="Anchoring"/> does the placing): the side and alignment
/// it asks for, the gaps, and what it does when the window has no room there. Make one with <c>new()</c>, so its defaults
/// apply: <c>new PositionerOptions { Side = Side.Right, SideOffset = 8 }</c>.
/// </summary>
public record struct PositionerOptions()
{
    /// <summary>The side of the trigger to go on; null for the popup's own default (top for a tooltip, bottom otherwise).</summary>
    public Side? Side { get; init; }
    /// <summary>Where along that side; null for the popup's own default (the start for a submenu, else centred).</summary>
    public Alignment? Align { get; init; }
    /// <summary>The gap between trigger and popup, in pixels.</summary>
    public float SideOffset { get; init; }
    /// <summary>The shift along the side, in pixels: toward the end for <see cref="Alignment.Start"/> and centre, toward the start for end.</summary>
    public float AlignOffset { get; init; }
    /// <summary>The gap worked out from the sizes and the side chosen; wins over <see cref="SideOffset"/>.</summary>
    public OffsetFunction? SideOffsetBy { get; init; }
    /// <summary>The shift worked out from the sizes and the side chosen; wins over <see cref="AlignOffset"/>.</summary>
    public OffsetFunction? AlignOffsetBy { get; init; }
    /// <summary>How far from the window's edges the popup keeps.</summary>
    public Edges CollisionPadding { get; init; } = Edges.All(5);
    /// <summary>
    /// What the popup does when its side or alignment doesn't fit: flip, shift or nothing. Null for the popup's own
    /// default: flipping both for most, and for a menu flipping its side and sliding along it.
    /// </summary>
    public CollisionAvoidance? CollisionAvoidance { get; init; }
    /// <summary>Keep the popup in the window when it is shifted, even once its trigger has scrolled away.</summary>
    public bool Sticky { get; init; }
    /// <summary>How close the arrow may come to the popup's corners.</summary>
    public float ArrowPadding { get; init; } = 5;
    /// <summary>
    /// Follow the trigger as views scroll and layouts move it (the default). Off, the popup stays where it opened until
    /// its own size or the window's changes.
    /// </summary>
    public bool TrackAnchor { get; init; } = true;
    /// <summary>Draw order among overlays: higher above lower, then in tree order.</summary>
    public int Layer { get; init; } = 1000;
}

/// <summary>How a dialog or popover holds its window while it is open.</summary>
public enum PopupModal : byte
{
    /// <summary>Not at all: the rest of the window works as usual, and focus moving out of a dialog closes it.</summary>
    None,
    /// <summary>
    /// Tab keeps to it and assistive technology finds only it, but the pointer still reaches the rest of the window: a
    /// press there closes it.
    /// </summary>
    TrapFocus,
    /// <summary>
    /// Tab keeps to it, assistive technology finds only it, and the pointer reaches nothing else: the views behind
    /// don't scroll, and a press outside it lands on its backdrop.
    /// </summary>
    Modal,
}

// Which family a popup store serves: what opens it, what closes it and what it does with focus differ.
internal enum PopupKind : byte { Tooltip, Popover, PreviewCard, Dialog, Menu, Navigation }

// One trigger of a popup: its node and what it was given.
internal sealed class PopupTrigger(Node node)
{
    public readonly Node Node = node;
    public Func<bool>? Disabled;
    public TimeSpan? Delay, CloseDelay;
    public bool OpensOnHover = true, CloseOnClick = true;

    public bool IsDisabled
    {
        get
        {
            if (Disabled is null) return false;
            using (UntrackScope()) return Disabled();
        }
    }
}

/// <summary>
/// What a tooltip, popover and preview card share: whether it is open and which trigger it is open on, the timers that
/// open and close it on hover and focus, the corridor the pointer may cross from trigger to popup, presses outside and
/// Escape, focus moving in and back (popover), and the placement beside the trigger. Its window input is heard through
/// the portal node, which lives as long as the popup is in the tree.
/// </summary>
internal sealed class PopupStore
{
    static readonly TimeSpan PatientClick = TimeSpan.FromMilliseconds(500), Intent = TimeSpan.FromMilliseconds(40);
    const float SlowSpeed = 0.1f, Buffer = 0.5f;   // px per ms; px

    readonly PopupKind _kind;
    readonly Signal<bool> _open;
    readonly Signal<PopupTrigger?> _active = Signal<PopupTrigger?>(null);
    readonly Signal<ChangeReason> _reason = Signal(ChangeReason.None);
    readonly Signal<PopupInstant> _instant = Signal(PopupInstant.None);
    readonly Signal<AnchorPlacement> _placement = Signal(default(AnchorPlacement));
    readonly Signal<Bounds> _anchor = Signal(default(Bounds));
    readonly Signal<Node> _popupNode = Signal(default(Node));
    readonly Signal<Bounds> _point = Signal(default(Bounds));   // a context menu's anchor: where it was asked for
    readonly Presence _presence;
    readonly List<PopupTrigger> _triggers = new();
    readonly Ticker _openTimer, _closeTimer, _intentTimer, _stickTimer;
    bool _focusWanted;   // a press opened it: focus moves in once the popup is laid out
    Node _positioner, _arrow, _title, _description, _host, _backdrop, _viewport;
    Node _focusBefore;   // what held focus as it opened: a dialog opened from code gives focus back to it

    // Dialogs opened from dialogs: the one this was built inside, and how deep the open ones under this one go.
    static readonly Context<PopupStore?> ParentDialog = new(null);
    PopupStore? _parent, _nestedFrom;
    readonly Signal<int> _nested = Signal(0);
    readonly Signal<int> _closeParts = Signal(0);   // close parts in the popup: a modal popover traps focus with one
    readonly Signal<bool> _swiping = Signal(false); // a drawer being swiped: its parts follow the pointer, transitions off
    bool _childDown;     // a dialog under this one heard the press first: it is that one's

    // Input as last heard: what the pointer is over, where it was, and what is pending.
    PopupTrigger? _hovered, _seen, _pending, _focused, _focusBlock;
    ChangeReason _pendingReason;
    bool _overPopup, _popupSeen, _moveBlocked, _outsideDown, _stick = true;
    PointerKind _pointer = PointerKind.Mouse;
    PointerKind? _openMethod;
    Point _lastMove;

    // The safe-polygon corridor from the trigger the pointer left to the popup.
    bool _polygon, _landed, _hasLast;
    Point _leave, _last;
    long _lastAt;

    public PopupStore(PopupKind kind, Signal<bool> open)
    {
        _kind = kind;
        _open = open;
        _presence = new Presence(() => Open) { Completed = Done };
        _openTimer = Ticker(OpenTick);
        _closeTimer = Ticker(CloseTick);
        _intentTimer = Ticker(PolygonClose);
        _stickTimer = Ticker(() => _stick = false);
    }

    // ------------------------------------------------------------------ settings

    public Func<bool>? Disabled;
    public ChangeHandler<bool>? OnChange;
    public Action<bool>? Completed;
    public TooltipGroup? Group;
    /// <summary>The pointer may cross from trigger to popup and stay on it (tooltip: unless told not to).</summary>
    public bool Hoverable = true;
    /// <summary>How it holds the window while open (dialog, popover).</summary>
    public PopupModal Modality;
    /// <summary>A press outside closes it (dialog).</summary>
    public bool PointerDismissal = true;
    /// <summary>An alert dialog: only Escape, a close part, its trigger or code close it.</summary>
    public bool Alert;
    /// <summary>Where focus goes as it opens, given how it was opened (null: from code); default leaves focus where it is.</summary>
    public Func<PointerKind?, Node>? InitialFocusTo;
    /// <summary>Where focus goes as it closes, given how it was closed (null: from code); default leaves focus where it is.</summary>
    public Func<PointerKind?, Node>? FinalFocusTo;
    /// <summary>Draw order among overlays (dialog).</summary>
    public int Layer = 1000;
    /// <summary>Whether the hover delay is a rest time, restarted as the pointer moves (a menu's own trigger), or not (a submenu's).</summary>
    public bool HoverRest = true;
    /// <summary>Placement where the positioner's options leave it to the popup (a submenu goes beside its item, at the start).</summary>
    public Side? SideDefault;
    public Alignment AlignDefault = Alignment.Center;
    public CollisionAvoidance CollisionDefault;
    /// <summary>What its modal layer holds while it is open, when the family decides (a menu), and what stays in the pointer's reach.</summary>
    public Func<ModalMode>? ModalLayer;
    public Func<Node>? Reach;
    /// <summary>A menu of a menubar: swapping between the bar's menus plays no transitions.</summary>
    public bool Grouped;
    /// <summary>Placed against a point (a context menu's, set by <see cref="AnchorAt"/>) rather than a trigger.</summary>
    public bool AnchorsToPoint;
    /// <summary>Opened by hover, it closes as the pointer leaves (a menubar's menus don't).</summary>
    public bool HoverCloses = true;
    /// <summary>A press outside doesn't close it, for now (a context menu just opened by a long press).</summary>
    public bool IgnoreOutsidePress;
    /// <summary>Focus moving to a node this says yes to isn't leaving (a navigation menu's whole root).</summary>
    public Func<Node, bool>? Inside;
    /// <summary>
    /// Where the pointer heads from a hover-opened trigger when there is no positioner (a navigation menu's viewport in
    /// place): the corridor runs to it, on the side it mostly lies, and keeps the triggers crossed on the way from taking over.
    /// </summary>
    public Node CorridorTarget;

    // What the corridor runs to: the positioner, or the target standing in for it.
    Node CorridorTo => _positioner.IsAlive ? _positioner : CorridorTarget;

    Side DefaultSide => SideDefault ?? (_kind == PopupKind.Tooltip ? Side.Top : Side.Bottom);
    bool RestDelay => _kind != PopupKind.PreviewCard && (_kind != PopupKind.Menu || HoverRest);   // the hover delay is a rest time
    bool FocusOpens => _kind is PopupKind.Tooltip or PopupKind.PreviewCard;   // keyboard focus on a trigger opens it
    bool ManagesFocus => _kind is PopupKind.Popover or PopupKind.Dialog or PopupKind.Menu or PopupKind.Navigation;   // focus moves in, back, and leaving closes
    bool Intentional => _kind is PopupKind.Popover or PopupKind.Navigation;   // a mouse closes it by clicking outside, not pressing
    bool Patient => _kind is PopupKind.Popover or PopupKind.Navigation || _kind == PopupKind.Menu && !Grouped;   // a press soon after a hover opening keeps it

    // ------------------------------------------------------------------ state

    bool IsDisabled
    {
        get
        {
            if (Disabled is null) return false;
            using (UntrackScope()) return Disabled();
        }
    }

    /// <summary>Whether it is open: asked for, and not disabled. Read as a signal.</summary>
    public bool Open => _open.Value && !(Disabled?.Invoke() ?? false);

    bool OpenNow
    {
        get { using (UntrackScope()) return Open; }
    }

    /// <summary>Whether it is open, read without subscribing.</summary>
    public bool IsOpenNow => OpenNow;

    /// <summary>A drawer is being swiped: its parts hold Dragging and Instant. Read as a signal.</summary>
    public bool Swiping
    {
        get => _swiping.Value;
        set => _swiping.Value = value;
    }

    /// <summary>Place it against <paramref name="box"/> in window coordinates (a context menu: the pointer, a 0×0 box).</summary>
    public void AnchorAt(Bounds box) => _point.Value = box;

    /// <summary>The pointer is on its way from the trigger it left to the popup, crossing the corridor between them.</summary>
    public bool InCorridor => _polygon;

    /// <summary>The positioner part, while it is built.</summary>
    public Node PositionerNode => _positioner;

    /// <summary>The portal node, which hears the window's input for it.</summary>
    public Node Host => _host;

    /// <summary>What held focus as it opened.</summary>
    public Node FocusBefore => _focusBefore;

    /// <summary>The popup part, while it is built.</summary>
    public Node PopupNode => _popupNode.Peek();

    /// <summary>Called once it has finished opening or closing, before <see cref="Completed"/>: for the family's own state.</summary>
    public Action<bool>? Settled;

    public TransitionStatus Status => _presence.Status;
    public bool Mounted => _presence.Mounted;
    public ChangeReason Reason => _reason.Value;
    public PopupInstant Instant => _instant.Value;
    public AnchorPlacement Placement => _placement.Value;
    public Bounds AnchorBox => _anchor.Value;

    /// <summary>The trigger it is open on, or was last: a lone trigger when it was opened with none. Read as a signal.</summary>
    public Node ActiveTrigger => ActiveEntry()?.Node ?? default;

    PopupTrigger? ActiveEntry()
    {
        var a = _active.Value;
        if (a is not null) return a;
        // Opened with no trigger (from code, or open when made): a lone trigger stands for it.
        return _open.Value && _triggers.Count == 1 ? _triggers[0] : null;
    }

    PopupTrigger? ActiveNow
    {
        get { using (UntrackScope()) return ActiveEntry(); }
    }

    /// <summary>Whether it is open on <paramref name="t"/>. Read as a signal.</summary>
    public bool OpenOn(PopupTrigger t) => Open && ActiveEntry() == t;

    /// <summary>Whether it is open on <paramref name="t"/>, read without subscribing.</summary>
    public bool OpenOnNow(PopupTrigger t)
    {
        using (UntrackScope()) return Open && ActiveEntry() == t;
    }

    /// <summary>The trigger it is open on, read without subscribing.</summary>
    public Node ActiveTriggerNow => ActiveNow?.Node ?? default;

    /// <summary>What last opened or closed it, read without subscribing.</summary>
    public ChangeReason ReasonNow
    {
        get { using (UntrackScope()) return _reason.Value; }
    }

    /// <summary>Opened by hover, and a press now would keep it open (within 500 ms of opening).</summary>
    public bool Sticky => HoverOpened && _stick;

    /// <summary>Opened by hover, read without subscribing.</summary>
    public bool HoverOpenedNow => HoverOpened;

    /// <summary>Drop a hover or focus opening that is pending: a press decides instead.</summary>
    public void StopTimers()
    {
        _openTimer.Stop();
        _pending = null;
    }

    NodeStates PartStates() => (Open ? NodeStates.Open : 0) | (_instant.Value != PopupInstant.None || _swiping.Value ? NodeStates.Instant : 0);

    // ------------------------------------------------------------------ changes

    /// <summary>
    /// Ask to open (on <paramref name="details"/>' trigger) or close: <see cref="OnChange"/> hears it first and can cancel.
    /// Opening when open on another trigger moves it there. <paramref name="again"/> asks even when nothing would change
    /// (a patient click making a hover-opened popover a pressed one).
    /// </summary>
    public bool Request(bool open, ref ChangeDetails details, bool again = false)
    {
        bool was = OpenNow;
        PopupTrigger? to = open ? Find(details.Trigger) : null;
        if (open && IsDisabled) return false;
        if (!again && open == was && (!open || to == ActiveNow)) return false;
        OnChange?.Invoke(open, ref details);
        if (details.IsCanceled) return false;
        Apply(open, to, in details, was);
        return true;
    }

    public bool Request(bool open, ChangeDetails details, bool again = false) => Request(open, ref details, again);

    void Apply(bool open, PopupTrigger? to, in ChangeDetails d, bool was)
    {
        _openTimer.Stop();
        _closeTimer.Stop();
        _pending = null;
        ChangeReason openedBy;
        using (UntrackScope()) openedBy = _reason.Value;
        if (!open)
        {
            _polygon = false;
            _intentTimer.Stop();
            _stickTimer.Stop();
        }
        bool fromGroup = Group is { } g && open && g.InstantPhase && _kind == PopupKind.Tooltip;
        using (BatchScope())
        {
            if (open)
            {
                _active.Value = to;
                if (!was)
                {
                    _openMethod = d.Pointer;
                    _focusBefore = _host.IsAlive ? _host.FocusedInWindow() : default;
                }
            }
            _instant.Value = fromGroup ? PopupInstant.Delay : NextInstant(open, in d);
            _reason.Value = d.Reason;
            _open.Value = open;
        }
        if (open)
        {
            if (d.Reason == ChangeReason.TriggerHover && Patient)
            {
                _stick = true;
                _stickTimer.Start(PatientClick);
            }
            // Focus moves in now if the popup is built and showing, else once it has been laid out (see Popup).
            if (ManagesFocus && d.Reason != ChangeReason.TriggerHover && (!was || openedBy == ChangeReason.TriggerHover))
                _focusWanted = !InitialFocus();
            Group?.Opened(this);
        }
        else if (was)
        {
            ReturnFocus(openedBy, in d);
            Group?.Closed(this);
        }
    }

    PopupInstant NextInstant(bool open, in ChangeDetails d)
    {
        PopupInstant now;
        using (UntrackScope()) now = _instant.Value;
        if (_kind == PopupKind.Dialog) return PopupInstant.None;   // a dialog's transitions always play
        if (_kind == PopupKind.Menu)
        {
            // A menubar's menus swap at once as the pointer or the keyboard moves along the bar.
            if (Grouped && d.Reason is ChangeReason.TriggerFocus or ChangeReason.FocusOut or ChangeReason.TriggerHover
                    or ChangeReason.ListNavigation or ChangeReason.SiblingOpen)
                return PopupInstant.Group;
            return d.Reason switch
            {
                ChangeReason.TriggerPress or ChangeReason.ItemPress when d.Pointer == PointerKind.Keyboard => PopupInstant.Click,
                ChangeReason.EscapeKey or ChangeReason.None when !open => PopupInstant.Dismiss,
                _ => PopupInstant.None,
            };
        }
        if (_kind is PopupKind.Popover or PopupKind.Navigation)
            return d.Reason switch
            {
                ChangeReason.TriggerPress when d.Pointer == PointerKind.Keyboard => PopupInstant.Click,
                ChangeReason.EscapeKey when !open => PopupInstant.Dismiss,
                ChangeReason.FocusOut => PopupInstant.Focus,
                _ => PopupInstant.None,
            };
        return d.Reason switch
        {
            ChangeReason.TriggerFocus when open => PopupInstant.Focus,
            ChangeReason.TriggerPress or ChangeReason.EscapeKey when !open => PopupInstant.Dismiss,
            ChangeReason.TriggerHover => PopupInstant.None,
            _ => now == PopupInstant.Delay ? PopupInstant.None : now,
        };
    }

    // Another tooltip of its group opened: close at once, as part of that.
    internal void CloseForGroup()
    {
        var d = new ChangeDetails(ChangeReason.None);
        if (!Request(false, ref d)) return;
        _instant.Value = PopupInstant.Delay;
    }

    // Disabled while open: close, as the app sees it (it already reads as closed).
    void FollowDisabled()
    {
        if (Disabled is not { } disabled || !disabled()) return;
        using (UntrackScope())
        {
            if (!_open.Value) return;
            var d = new ChangeDetails(ChangeReason.Disabled);
            OnChange?.Invoke(false, ref d);
            if (d.IsCanceled) return;
            _openTimer.Stop();
            _closeTimer.Stop();
            _polygon = false;
            using (BatchScope())
            {
                _reason.Value = ChangeReason.Disabled;
                _open.Value = false;
            }
            Group?.Closed(this);
        }
    }

    void Done(bool opened)
    {
        if (!opened)
        {
            _stick = true;
            _active.Value = null;
            _anchor.Value = default;
        }
        Settled?.Invoke(opened);
        Completed?.Invoke(opened);
    }

    /// <summary>Close from code, as the app's own action.</summary>
    public void Hide() => Request(false, new ChangeDetails(ChangeReason.ImperativeAction));

    /// <summary>Open from code on <paramref name="trigger"/> (one of its triggers, or default for none).</summary>
    public void Show(Node trigger)
    {
        if (trigger != default && Find(trigger) is null) throw new ArgumentException("Not a trigger of this popup.", nameof(trigger));
        Request(true, new ChangeDetails(ChangeReason.ImperativeAction, trigger: trigger));
    }

    // ------------------------------------------------------------------ triggers

    PopupTrigger? Find(Node node)
    {
        if (node == default) return null;
        foreach (var t in _triggers)
            if (t.Node == node) return t;
        return null;
    }

    // The registered trigger at or around node, if any (a press on a trigger's label is a press on it).
    PopupTrigger? TriggerAround(Node node)
    {
        if (!node.IsAlive) return null;
        foreach (var t in _triggers)
            if (t.Node.IsAlive && t.Node.Contains(node)) return t;
        return null;
    }

    public PopupTrigger Register(Node node)
    {
        _triggers.RemoveAll(static t => !t.Node.IsAlive);
        var t = new PopupTrigger(node);
        _triggers.Add(t);
        node.OnHover(on =>
        {
            if (on) _hovered = t;
            else if (_hovered == t) _hovered = null;
        });
        node.State(NodeStates.Open, () => OpenOn(t));
        return t;
    }

    TimeSpan OpenDelay(PopupTrigger t) => _kind switch
    {
        PopupKind.Tooltip => Group is { InstantPhase: true } ? TimeSpan.Zero
            : t.Delay ?? Group?.Delay ?? TimeSpan.FromMilliseconds(600),
        PopupKind.Popover => t.Delay ?? TimeSpan.FromMilliseconds(300),
        PopupKind.Menu => t.Delay ?? TimeSpan.FromMilliseconds(100),
        // Once its popup is built, a navigation menu opens and moves at once: the rest is for the first opening.
        PopupKind.Navigation => _presence.Mounted ? TimeSpan.Zero : t.Delay ?? TimeSpan.FromMilliseconds(50),
        _ => t.Delay ?? TimeSpan.FromMilliseconds(600),
    };

    TimeSpan CloseDelay(PopupTrigger t) => _pointer == PointerKind.Touch ? TimeSpan.Zero : _kind switch
    {
        PopupKind.Tooltip => t.CloseDelay ?? Group?.CloseDelay ?? TimeSpan.Zero,
        PopupKind.Popover or PopupKind.Menu => t.CloseDelay ?? TimeSpan.Zero,
        PopupKind.Navigation => t.CloseDelay ?? TimeSpan.FromMilliseconds(50),
        _ => t.CloseDelay ?? TimeSpan.FromMilliseconds(300),
    };

    // The delay leaving the popup closes after: the active trigger's own, without a group's.
    TimeSpan PopupCloseDelay() => _pointer == PointerKind.Touch ? TimeSpan.Zero
        : ActiveNow?.CloseDelay ?? _kind switch
        {
            PopupKind.PreviewCard => TimeSpan.FromMilliseconds(300),
            PopupKind.Navigation => TimeSpan.FromMilliseconds(50),
            _ => TimeSpan.Zero,
        };

    static bool MouseLike(PointerKind k) => k is PointerKind.Mouse or PointerKind.Pen;

    bool HoverOpened
    {
        get { using (UntrackScope()) return _reason.Value == ChangeReason.TriggerHover; }
    }

    void StartOpen(PopupTrigger t, TimeSpan delay, ChangeReason reason)
    {
        _pending = t;
        _pendingReason = reason;
        _openTimer.Start(delay);
    }

    void OpenTick()
    {
        var t = _pending;
        _pending = null;
        if (t is null || !t.Node.IsAlive || t.IsDisabled || OpenNow) return;
        if (_pendingReason == ChangeReason.TriggerHover ? _seen != t : _focused != t || _focusBlock == t) return;
        Request(true, new ChangeDetails(_pendingReason, _pendingReason == ChangeReason.TriggerHover ? _pointer : PointerKind.Keyboard, trigger: t.Node));
    }

    void ScheduleClose(TimeSpan delay)
    {
        if (delay <= TimeSpan.Zero) CloseTick();
        else _closeTimer.Start(delay);
    }

    void CloseTick()
    {
        if (OpenNow && HoverOpened) Request(false, new ChangeDetails(ChangeReason.TriggerHover, _pointer));
    }

    // ------------------------------------------------------------------ window input, heard through the portal

    public void Pointer(WindowPointerEvent e)
    {
        if (e.Phase != PointerPhase.Leave) _pointer = e.Pointer;
        switch (e.Phase)
        {
            case PointerPhase.Down: Down(in e); break;
            case PointerPhase.Up: Up(in e); break;
            default: Move(in e); break;
        }
    }

    void Move(in WindowPointerEvent e)
    {
        if (_hovered is { } h && !h.Node.IsAlive) _hovered = null;
        var now = e.Phase == PointerPhase.Leave ? null : _hovered;
        bool polygonRan = false;
        if (now != _seen)
        {
            var was = _seen;
            _seen = now;
            if (was is not null) polygonRan = TriggerLeave(was, in e);
            if (now is not null) TriggerEnter(now, in e);
        }
        else if (now is not null && e.Phase == PointerPhase.Move) TriggerMove(now, in e);
        bool inPopup = _overPopup && _positioner.IsAlive && e.Phase != PointerPhase.Leave;
        if (inPopup != _popupSeen)
        {
            _popupSeen = inPopup;
            if (inPopup) _closeTimer.Stop();
            else if (!_polygon) PopupLeave();
        }
        if (_polygon && !polygonRan) PolygonMove(in e, leave: false);
        _lastMove = e.Position;
    }

    void TriggerEnter(PopupTrigger t, in WindowPointerEvent e)
    {
        _moveBlocked = false;
        if (!t.OpensOnHover || t.IsDisabled || !MouseLike(e.Pointer)) return;
        // On its way to a navigation menu's popup the pointer may cross the other triggers: they wait for the corridor
        // to decide (where Base UI stops the pointer reaching them at all).
        if (_kind == PopupKind.Navigation && _polygon && OpenNow && ActiveNow != t) return;
        _polygon = false;
        _intentTimer.Stop();
        _closeTimer.Stop();
        if (OpenNow)
        {
            if (ActiveNow != t) Request(true, new ChangeDetails(ChangeReason.TriggerHover, e.Pointer, e.Modifiers, t.Node));
            return;
        }
        // Back onto a trigger while it closes from the pointer leaving: open again at once.
        if (_presence.Status == TransitionStatus.Ending && HoverOpened)
        {
            Request(true, new ChangeDetails(ChangeReason.TriggerHover, e.Pointer, e.Modifiers, t.Node));
            return;
        }
        var delay = OpenDelay(t);
        if (delay <= TimeSpan.Zero) Request(true, new ChangeDetails(ChangeReason.TriggerHover, e.Pointer, e.Modifiers, t.Node));
        else StartOpen(t, delay, ChangeReason.TriggerHover);
    }

    // A move over a closed trigger restarts the rest timer, unless it is a jitter of under 2 px².
    void TriggerMove(PopupTrigger t, in WindowPointerEvent e)
    {
        if (!RestDelay || _moveBlocked || !t.OpensOnHover || !MouseLike(e.Pointer) || OpenNow || t.IsDisabled) return;
        if (_openTimer.IsRunning && _pending == t)
        {
            float dx = e.Position.X - _lastMove.X, dy = e.Position.Y - _lastMove.Y;
            if (dx * dx + dy * dy < 2) return;
        }
        var delay = OpenDelay(t);
        if (delay > TimeSpan.Zero) StartOpen(t, delay, ChangeReason.TriggerHover);
    }

    // Returns whether the corridor was started (and so already heard this move).
    bool TriggerLeave(PopupTrigger t, in WindowPointerEvent e)
    {
        if (_pending == t && _pendingReason == ChangeReason.TriggerHover)
        {
            _openTimer.Stop();
            _pending = null;
        }
        _moveBlocked = false;
        if (_focusBlock == t) _focusBlock = null;
        // Only a popup the pointer opened closes as it leaves; a closed one only drops what was pending. One that doesn't
        // close that way still has its corridor, where it runs to a target in place.
        if (!OpenNow || ActiveNow != t || !HoverOpened || !HoverCloses && !CorridorTarget.IsAlive) return false;
        // Handed to another trigger; a navigation menu's corridor decides first, as the pointer may be crossing it on the way.
        if (_kind != PopupKind.Navigation && _hovered is { } next && next != t && next.OpensOnHover && !next.IsDisabled) return false;
        if (Hoverable && CorridorTo.IsAlive && e.Phase == PointerPhase.Move)
        {
            _polygon = true;
            _landed = false;
            _hasLast = false;
            _leave = e.Position;
            _intentTimer.Stop();
            PolygonMove(in e, leave: true);
            return true;
        }
        ScheduleClose(CloseDelay(t));
        return false;
    }

    void PopupLeave()
    {
        if (!Hoverable || !OpenNow || !HoverOpened || !HoverCloses) return;
        if (_hovered is { } t && t.OpensOnHover && !t.IsDisabled) return;
        ScheduleClose(PopupCloseDelay());
    }

    void Down(in WindowPointerEvent e)
    {
        _outsideDown = false;
        if (TriggerAround(e.Target) is { } t)
        {
            TriggerPress(t);
            return;   // a press on a trigger is never outside
        }
        if (_kind == PopupKind.Dialog)
        {
            DialogDown(in e);
            return;
        }
        if (!OpenNow || IgnoreOutsidePress) return;
        if (_positioner.IsAlive && _positioner.Contains(e.Target)) return;
        if (Intentional && e.Pointer != PointerKind.Touch)
        {
            _outsideDown = e.Button == MouseButton.Left;   // closes on the release: a click, not a press
            return;
        }
        Request(false, new ChangeDetails(ChangeReason.OutsidePress, e.Pointer, e.Modifiers));
    }

    void Up(in WindowPointerEvent e)
    {
        if (!_outsideDown) return;
        _outsideDown = false;
        if (!OpenNow || e.Button != MouseButton.Left || TriggerAround(e.Target) is not null) return;
        if (_kind == PopupKind.Dialog ? !DismissedBy(in e) : _positioner.IsAlive && _positioner.Contains(e.Target)) return;
        Request(false, new ChangeDetails(ChangeReason.OutsidePress, e.Pointer, e.Modifiers));
    }

    // A dialog hears a press after the dialogs opened from it (their handlers are newer): while one is open, the press is
    // that one's, and only the dialog on top closes. A trap-focus dialog, and any on touch, closes as the press goes down;
    // the others on the click, so a press that began while it was closed (the one that opened it) never closes it.
    void DialogDown(in WindowPointerEvent e)
    {
        bool under = _childDown;
        _childDown = false;
        if (!OpenNow) return;
        if (_parent is { } parent) parent._childDown = true;
        if (under || e.Button != MouseButton.Left || !DismissedBy(in e)) return;
        if (Modality == PopupModal.TrapFocus || e.Pointer == PointerKind.Touch)
            Request(false, new ChangeDetails(ChangeReason.OutsidePress, e.Pointer, e.Modifiers));
        else _outsideDown = true;
    }

    // Whether a press closes the dialog: one outside its popup, or for a modal dialog one on its own backdrop only: the
    // sheet its layer lays over the window, its backdrop part, or a box that holds the popup (its viewport).
    bool DismissedBy(in WindowPointerEvent e)
    {
        if (!PointerDismissal || Alert) return false;
        var popup = _popupNode.Peek();
        if (popup.IsAlive && popup.Contains(e.Target)) return false;
        if (Modality != PopupModal.Modal) return true;
        if (!e.Target.IsAlive) return e.BlockedBy == _host;
        return _backdrop.IsAlive && _backdrop.Contains(e.Target) || _host.Contains(e.Target) && popup.IsAlive && e.Target.Contains(popup);
    }

    // A tooltip closes when its trigger is pressed, and a press before it opens cancels the open.
    void TriggerPress(PopupTrigger t)
    {
        if (_kind != PopupKind.Tooltip || !t.CloseOnClick) return;
        if (OpenNow)
        {
            if (ActiveNow == t) Request(false, new ChangeDetails(ChangeReason.TriggerPress, _pointer, trigger: t.Node));
            return;
        }
        _openTimer.Stop();
        _pending = null;
        _moveBlocked = true;
        _focusBlock = t;
    }

    public bool Key(KeyDownEvent k)
    {
        if (k.Key != Iodine.CSUI.Key.Escape || !OpenNow) return false;
        var d = ChangeDetails.From(k, ChangeReason.EscapeKey);
        Request(false, ref d);
        if (!d.IsCanceled && _kind != PopupKind.Popover)
        {
            if (_focused is { } f) _focusBlock = f;   // Escape leaves focus on the trigger: that doesn't open it again
        }
        return !d.IsPropagationAllowed;
    }

    public void Focus(Node focused)
    {
        var prev = _focused;
        var now = Find(focused);
        _focused = now;
        if (prev is not null && prev != now) TriggerBlur(prev, focused, now);
        if (now is not null && now != prev) TriggerFocus(now, focused, prev);
        if (ManagesFocus) FocusOut(focused);
    }

    void TriggerBlur(PopupTrigger t, Node to, PopupTrigger? next)
    {
        if (_focusBlock == t) _focusBlock = null;
        if (_pending == t && _pendingReason == ChangeReason.TriggerFocus)
        {
            _openTimer.Stop();
            _pending = null;
        }
        if (!FocusOpens || !OpenNow || ActiveNow != t) return;
        // Focus let go by a press on nothing that takes it: the press itself closes it, as a press outside.
        if (!to.IsAlive) return;
        if (_positioner.IsAlive && _positioner.Contains(to)) return;   // into the popup
        if (next is not null && !next.IsDisabled) return;                           // handed to another trigger
        Request(false, new ChangeDetails(ChangeReason.TriggerFocus, PointerKind.Keyboard));
    }

    void TriggerFocus(PopupTrigger t, Node node, PopupTrigger? prev)
    {
        if (!FocusOpens || t.IsDisabled || _focusBlock == t) return;
        if (OpenNow)
        {
            if (ActiveNow != t && prev is not null) Request(true, new ChangeDetails(ChangeReason.TriggerFocus, PointerKind.Keyboard, trigger: t.Node));
            return;
        }
        if (!node.IsFocusVisible()) return;   // a press focused it: only the keyboard's focus opens
        var delay = _kind == PopupKind.PreviewCard ? OpenDelay(t) : TimeSpan.Zero;
        if (delay <= TimeSpan.Zero) Request(true, new ChangeDetails(ChangeReason.TriggerFocus, PointerKind.Keyboard, trigger: t.Node));
        else StartOpen(t, delay, ChangeReason.TriggerFocus);
    }

    // A popover that took focus closes when focus moves to something outside it and its triggers, or when the keyboard
    // moves it on to another of its triggers (Tab out of the popup). A press on another trigger moves it there instead.
    void FocusOut(Node to)
    {
        // A navigation menu closes as focus leaves, however it opened; the others opened by hover never took focus.
        if (!to.IsAlive || !OpenNow || HoverOpened && _kind != PopupKind.Navigation) return;
        if (Inside is { } inside && inside(to)) return;
        if (_kind == PopupKind.Dialog && (Modality != PopupModal.None || Alert)) return;   // focus can't leave, or may
        if (Surface.IsAlive && Surface.Contains(to)) return;
        if (TriggerAround(to) is { } t && (t == ActiveNow || !to.IsFocusVisible())) return;
        Request(false, new ChangeDetails(ChangeReason.FocusOut));
    }

    // What holds the popup and its parts: the positioner, or a dialog's portal.
    Node Surface => _kind == PopupKind.Dialog ? _host : _positioner;

    // Returns false when the popup isn't in a window and showing yet, to try again once it has been laid out.
    bool InitialFocus()
    {
        var popup = _popupNode.Peek();
        if (!OpenNow) return true;
        if (!popup.IsInWindow() || Surface.IsAlive && Surface.Style.Hidden) return false;
        var focused = popup.FocusedInWindow();
        if (focused.IsAlive && popup.Contains(focused)) return true;
        if (InitialFocusTo is { } pick)
        {
            var to = pick(_openMethod);
            if (to.IsAlive) to.Focus();
            return true;
        }
        if (_openMethod == PointerKind.Touch || !popup.FocusFirst()) popup.Focus();
        return true;
    }

    // Closing a popup that took focus gives it back: to its trigger, or (a dialog opened from code) to what held it before,
    // unless focus has gone somewhere else already.
    void ReturnFocus(ChangeReason openedBy, in ChangeDetails closed)
    {
        _focusWanted = false;
        if (!ManagesFocus || closed.Reason is ChangeReason.FocusOut or ChangeReason.TriggerHover) return;
        if (_kind is PopupKind.Menu or PopupKind.Navigation)
        {
            // A press elsewhere, or a drag let go outside, leaves focus where the pointer put it; a submenu giving way
            // to its sibling leaves it on the sibling. A menu the pointer opened gives focus back only if it took it.
            if (closed.Reason is ChangeReason.OutsidePress or ChangeReason.CancelOpen or ChangeReason.SiblingOpen) return;
        }
        else if (openedBy == ChangeReason.TriggerHover) return;
        Node to;
        if (FinalFocusTo is { } pick) to = pick(closed.Pointer);
        else
        {
            to = ActiveNow?.Node ?? default;
            if (!to.IsAlive && _kind is PopupKind.Dialog or PopupKind.Menu) to = _focusBefore;
        }
        _focusBefore = default;
        if (!to.IsAlive) return;
        var focused = to.FocusedInWindow();
        if (focused.IsAlive && focused != to && !(Surface.IsAlive && Surface.Contains(focused))) return;
        to.Focus();
    }

    // ------------------------------------------------------------------ the safe polygon (floating-ui's safePolygon)

    void PolygonMove(in WindowPointerEvent e, bool leave)
    {
        _intentTimer.Stop();
        var trigger = ActiveNow?.Node ?? default;
        var to = CorridorTo;
        if (!to.IsAlive || !trigger.IsAlive)
        {
            _polygon = false;
            return;
        }
        var c = e.Position;
        if (to.Contains(e.Target))
        {
            _landed = true;
            return;   // on the popup (or went straight there from the trigger)
        }
        if (e.Phase == PointerPhase.Leave)
        {
            PolygonClose();
            return;
        }
        var refRect = trigger.WindowBounds().Box;
        var rect = to.WindowBounds().Box;
        var side = _positioner.IsAlive ? _placement.Peek().PhysicalSide : SideToward(refRect, rect);
        float x = _leave.X, y = _leave.Y;
        bool fromRight = x > rect.Right - rect.Width / 2, fromBottom = y > rect.Bottom - rect.Height / 2;
        bool wider = rect.Width > refRect.Width, taller = rect.Height > refRect.Height;
        var narrow = wider ? refRect : rect;
        var shorter = taller ? refRect : rect;
        float left = narrow.X, right = narrow.Right, top = shorter.Y, bottom = shorter.Bottom;
        // Leaving by the trigger's side away from the popup closes.
        if ((side == Side.Top && y >= refRect.Bottom - 1) || (side == Side.Bottom && y <= refRect.Y + 1)
            || (side == Side.Left && x >= refRect.Right - 1) || (side == Side.Right && x <= refRect.X + 1))
        {
            PolygonClose();
            return;
        }
        // The rectangular trough between the two keeps it open.
        Quad trough = side switch
        {
            Side.Top => new(new(left, refRect.Y + 1), new(left, rect.Bottom - 1), new(right, rect.Bottom - 1), new(right, refRect.Y + 1)),
            Side.Bottom => new(new(left, rect.Y + 1), new(left, refRect.Bottom - 1), new(right, refRect.Bottom - 1), new(right, rect.Y + 1)),
            Side.Left => new(new(rect.Right - 1, bottom), new(rect.Right - 1, top), new(refRect.X + 1, top), new(refRect.X + 1, bottom)),
            _ => new(new(refRect.Right - 1, bottom), new(refRect.Right - 1, top), new(rect.X + 1, top), new(rect.X + 1, bottom)),
        };
        if (trough.Contains(c)) return;
        if (_landed && !(c.X >= refRect.X && c.X <= refRect.Right && c.Y >= refRect.Y && c.Y <= refRect.Bottom))
        {
            PolygonClose();
            return;
        }
        if (!leave && MovingSlowly(c))
        {
            PolygonClose();
            return;
        }
        if (!Corridor(side, x, y, fromRight, fromBottom, wider, taller, rect).Contains(c)) PolygonClose();
        else if (!_landed) _intentTimer.Start(Intent);
    }

    // The quadrilateral from the leave point to the popup's far edge.
    static Quad Corridor(Side side, float x, float y, bool fromRight, bool fromBottom, bool wider, bool taller, Bounds rect)
    {
        switch (side)
        {
            case Side.Top:
            case Side.Bottom:
            {
                float p1 = wider ? x + Buffer / 2 : fromRight ? x + Buffer * 4 : x - Buffer * 4;
                float p2 = wider ? x - Buffer / 2 : fromRight ? x + Buffer * 4 : x - Buffer * 4;
                bool top = side == Side.Top;
                float py = top ? y + Buffer + 1 : y - Buffer;
                float near = top ? rect.Bottom - Buffer : rect.Y + Buffer, far = top ? rect.Y : rect.Bottom;
                return new(new(p1, py), new(p2, py),
                    new(rect.X, fromRight ? near : wider ? near : far),
                    new(rect.Right, fromRight ? (wider ? near : far) : near));
            }
            default:
            {
                float p1 = taller ? y + Buffer / 2 : fromBottom ? y + Buffer * 4 : y - Buffer * 4;
                float p2 = taller ? y - Buffer / 2 : fromBottom ? y + Buffer * 4 : y - Buffer * 4;
                bool left = side == Side.Left;
                float px = left ? x + Buffer + 1 : x - Buffer;
                float near = left ? rect.Right - Buffer : rect.X + Buffer, far = left ? rect.X : rect.Right;
                var a = new Point(fromBottom ? near : taller ? near : far, rect.Y);
                var b = new Point(fromBottom ? (taller ? near : far) : near, rect.Bottom);
                return left ? new(a, b, new(px, p1), new(px, p2)) : new(new(px, p1), new(px, p2), a, b);
            }
        }
    }

    bool MovingSlowly(Point c)
    {
        long now = Dispatcher.Current.Now;
        double ms = (now - _lastAt) * 1000.0 / Stopwatch.Frequency;
        if (!_hasLast || ms <= 0)
        {
            _hasLast = true;
            _last = c;
            _lastAt = now;
            return false;
        }
        float dx = c.X - _last.X, dy = c.Y - _last.Y;
        _last = c;
        _lastAt = now;
        double limit = ms * SlowSpeed;
        return dx * dx + dy * dy < limit * limit;
    }

    void PolygonClose()
    {
        _intentTimer.Stop();
        if (!_polygon) return;
        _polygon = false;
        // A navigation menu's pointer that stopped on another trigger on the way: it moves there, as if just entered.
        if (_kind == PopupKind.Navigation && OpenNow && _hovered is { } next && next != ActiveNow && next.OpensOnHover
            && !next.IsDisabled && next.Node.IsAlive)
        {
            Request(true, new ChangeDetails(ChangeReason.TriggerHover, _pointer, trigger: next.Node));
            return;
        }
        if (OpenNow && HoverOpened && HoverCloses && ActiveNow is { } t) ScheduleClose(CloseDelay(t));
    }

    // The side a target in place lies on from the trigger: the larger of the distances between their centres.
    static Side SideToward(Bounds from, Bounds to)
    {
        float dx = to.X + to.Width / 2 - (from.X + from.Width / 2), dy = to.Y + to.Height / 2 - (from.Y + from.Height / 2);
        if (MathF.Abs(dx) >= MathF.Abs(dy)) return dx >= 0 ? Side.Right : Side.Left;
        return dy >= 0 ? Side.Bottom : Side.Top;
    }

    readonly record struct Quad(Point A, Point B, Point C, Point D)
    {
        // Even-odd crossing test over the edges, as floating-ui's isPointInPolygon.
        public bool Contains(Point p)
        {
            bool inside = false;
            Edge(A, D, p, ref inside);
            Edge(B, A, p, ref inside);
            Edge(C, B, p, ref inside);
            Edge(D, C, p, ref inside);
            return inside;
        }

        static void Edge(Point i, Point j, Point p, ref bool inside)
        {
            if ((i.Y >= p.Y) != (j.Y >= p.Y) && p.X <= (j.X - i.X) * (p.Y - i.Y) / (j.Y - i.Y) + i.X) inside = !inside;
        }
    }

    // ------------------------------------------------------------------ parts

    /// <summary>A trigger press for a popover: open, close, move to this trigger, or keep a hover-opened one open.</summary>
    public void Press(PopupTrigger t, in ClickEvent click)
    {
        if (t.IsDisabled) return;
        var d = ChangeDetails.From(click, ChangeReason.TriggerPress, t.Node);
        bool open = OpenNow;
        _openTimer.Stop();
        _pending = null;
        if (!open || ActiveNow != t) Request(true, ref d);
        else if (HoverOpened && _stick) Request(true, ref d, again: true);   // a patient click: keep it, now pressed open
        else Request(false, ref d);
    }

    /// <summary>A popover's close part was pressed: close, naming the trigger it was open on.</summary>
    public void ClosePress(in ClickEvent click)
    {
        var d = new ChangeDetails(ChangeReason.ClosePress, click.Pointer, click.Modifiers, ActiveNow?.Node ?? default);
        if (OpenNow) Request(false, ref d);
        else OnChange?.Invoke(false, ref d);   // closed already: heard, and nothing changes
    }

    public Node Portal(Func<Node> build, bool keepMounted)
    {
        var host = Div().Fixed();
        _host = host;
        host.OnWindowPointer(Pointer).OnWindowKeyDown(Key).OnWindowFocus(Focus);
        if (Disabled is not null) Effect(FollowDisabled);   // made here, once the init properties are set
        if (_kind == PopupKind.Dialog)
        {
            // Built inside another dialog's popup: that one is its parent, and counts it while it is open.
            _parent = ParentDialog.Value;
            if (_parent is { } parent) Effect(() => parent.NestedOpened(this, Open ? 1 + _nested.Value : 0));
            // One overlay holds backdrop, viewport and popup, drawn in that order above the window; the pointer passes
            // through all of it as it closes.
            host.Overlay(Layer, snapToWindow: false);
            host.Hidden(() => !_presence.Mounted);
            host.PointerPassThrough(() => !Open);
            var content = build;
            build = () => Provide(ParentDialog, this, content);
        }
        if (Modality != PopupModal.None || ModalLayer is not null)
            host.Modal(LayerMode, Reach ?? (_kind == PopupKind.Popover ? () => ActiveTrigger : null));
        if (keepMounted) host.Child(build());
        else host.Show(() => _presence.Mounted, build);
        return host;
    }

    // What its modal layer holds now: nothing while closed. A modal popover holds focus only with a close part to leave
    // by, and nothing while opened by hover; its trigger stays in the pointer's reach, to be pressed again.
    ModalMode LayerMode()
    {
        if (!Open) return ModalMode.None;
        if (ModalLayer is { } layer) return layer();
        if (_kind == PopupKind.Popover && _reason.Value == ChangeReason.TriggerHover) return ModalMode.None;
        return Modality switch
        {
            PopupModal.Modal when _kind == PopupKind.Popover =>
                ModalMode.BlockPointer | (_closeParts.Value > 0 ? ModalMode.TrapFocus | ModalMode.HideOthers : ModalMode.None),
            PopupModal.Modal => ModalMode.Modal,
            PopupModal.TrapFocus => ModalMode.TrapFocus | ModalMode.HideOthers,
            _ => ModalMode.None,
        };
    }

    // A dialog opened from this one opened (to depth, counting those open under it) or closed (0).
    void NestedOpened(PopupStore child, int depth)
    {
        if (depth > 0)
        {
            _nestedFrom = child;
            _nested.Value = depth;
        }
        else if (_nestedFrom == child)
        {
            _nestedFrom = null;
            _nested.Value = 0;
        }
    }

    /// <summary>Whether it was built inside another dialog's popup.</summary>
    public bool Nested => _parent is not null;

    /// <summary>How many dialogs are open under it, one opened from the next. Read as a signal.</summary>
    public int NestedOpen => _nested.Value;

    NodeStates NestStates() => (_parent is not null ? NodeStates.Nested : 0) | (_nested.Value > 0 ? NodeStates.NestedOpen : 0);

    public Node Positioner(Node node, PositionerOptions? options)
    {
        var o = options ?? new PositionerOptions();
        bool rtl = Primitives.Direction.Value == TextDirection.RightToLeft;
        _positioner = node;
        node.Fixed().Overlay(o.Layer);
        node.Hidden(() => !_presence.Mounted);
        node.PointerPassThrough(() => !Open || !Hoverable);
        node.OnHover(on => _overPopup = on);
        node.State(NodeStates.Open | NodeStates.Instant, PartStates);
        node.Bind(() => Place(node, in o, rtl), (n, placed) =>
        {
            ref var s = ref n.StyleRef;
            s.Inset.Left = placed.At.Position.X;
            s.Inset.Top = placed.At.Position.Y;
            using (BatchScope())
            {
                _placement.Value = placed.At;
                _anchor.Value = placed.Anchor;
            }
        });
        return node;
    }

    (AnchorPlacement At, Bounds Anchor) Place(Node positioner, in PositionerOptions o, bool rtl)
    {
        var size = positioner.BoundsIn(positioner);
        WindowBounds anchor;
        if (AnchorsToPoint)
        {
            var at = _point.Value;
            anchor = new WindowBounds(at, Bounds.Infinite, positioner.WindowBounds().Window);
        }
        else
        {
            var trigger = ActiveEntry()?.Node ?? default;
            if (!trigger.IsAlive) return (_placement.Peek(), _anchor.Peek());   // its trigger is gone: stay where it was
            anchor = trigger.WindowBounds();
        }
        // Not tracking: the trigger's box as it was when this opened.
        if (!o.TrackAnchor && _anchor.Peek() is { Width: > 0 } kept) anchor = anchor with { Box = kept };
        var arrow = _arrow.IsAlive ? _arrow.BoundsIn(_arrow) : default;
        var q = new AnchorRequest(anchor.Box, new Size(size.Width, size.Height), new Bounds(0, 0, anchor.Window.Width, anchor.Window.Height))
        {
            AnchorClip = anchor.Clip,
            Side = o.Side ?? DefaultSide,
            Align = o.Align ?? AlignDefault,
            SideOffset = o.SideOffset,
            AlignOffset = o.AlignOffset,
            SideOffsetBy = o.SideOffsetBy,
            AlignOffsetBy = o.AlignOffsetBy,
            CollisionPadding = o.CollisionPadding,
            Collision = o.CollisionAvoidance ?? CollisionDefault,
            Sticky = o.Sticky,
            Rtl = rtl,
            Arrow = _arrow.IsAlive ? new Size(arrow.Width, arrow.Height) : null,
            ArrowPadding = o.ArrowPadding,
        };
        return (Anchoring.Place(in q), anchor.Box);
    }

    public Node Popup(Node node, Role role)
    {
        _popupNode.Value = node;
        node.Focusable().TabStop(false);
        if (role != Role.Unknown) node.Role(role);
        node.State(NodeStates.Open | NodeStates.Instant, PartStates);
        if (_title.IsAlive) node.LabelledBy(_title);
        if (_description.IsAlive) node.DescribedBy(_description);
        if (_kind == PopupKind.Dialog)
        {
            node.State(NodeStates.Nested | NodeStates.NestedOpen | NodeStates.Dragging,
                () => NestStates() | (_swiping.Value ? NodeStates.Dragging : 0));
            node.AccessibilityModal(() => Modality != PopupModal.None && Open);
            using (UntrackScope()) if (Open) _focusWanted = true;   // built open: focus moves in once it is laid out
        }
        if (ManagesFocus)
            node.Bind(() => node.BoundsIn(node), (_, _) =>
            {
                if (_focusWanted && InitialFocus()) _focusWanted = false;
            });
        OnCleanup(() => { if (_popupNode.Peek() == node) _popupNode.Value = default; });
        return _presence.Part(node);
    }

    public Node Arrow(Node node)
    {
        _arrow = node;
        node.Absolute().AccessibilityHidden();
        node.State(NodeStates.Open | NodeStates.Instant, PartStates);
        node.Bind(() => _placement.Value, static (n, p) =>
        {
            ref var s = ref n.StyleRef;
            bool across = p.PhysicalSide is Side.Top or Side.Bottom;
            s.Inset.Left = across ? p.ArrowOffset : float.NaN;
            s.Inset.Top = across ? float.NaN : p.ArrowOffset;
        });
        return node;
    }

    /// <summary>
    /// A surface under the popup (shown while it is), the pointer passing through it when <paramref name="passThrough"/>
    /// says so. A nested dialog's is left out unless <paramref name="always"/>: the one under it already covers the window.
    /// </summary>
    public Node Backdrop(Node node, Func<bool>? passThrough, bool always = false)
    {
        _backdrop = node;
        node.Fixed().Left(0).Top(0).Right(0).Bottom(0);
        if (_kind == PopupKind.Dialog) node.Hidden(() => !_presence.Mounted || _parent is not null && !always);
        else node.Overlay(999).Hidden(() => !_presence.Mounted);
        if (passThrough is not null) node.PointerPassThrough(passThrough);
        node.State(CoverMask, CoverStates);
        return node;
    }

    /// <summary>A box over the whole window that holds a dialog's popup: to place it, and to scroll it when it is taller than the window.</summary>
    public Node Viewport(Node node)
    {
        _viewport = node;
        node.Fixed().Left(0).Top(0).Right(0).Bottom(0);
        node.State(CoverMask, CoverStates);
        return node;
    }

    const NodeStates CoverMask = NodeStates.Open | NodeStates.Starting | NodeStates.Ending | NodeStates.Nested
        | NodeStates.NestedOpen | NodeStates.Dragging | NodeStates.Instant;

    NodeStates CoverStates() => (Open ? NodeStates.Open : 0) | NestStates()
        | (_swiping.Value ? NodeStates.Dragging | NodeStates.Instant : 0) | _presence.Status switch
    {
        TransitionStatus.Starting => NodeStates.Starting,
        TransitionStatus.Ending => NodeStates.Ending,
        _ => NodeStates.None,
    };

    /// <summary>A close part: counted while it is in the popup (a modal popover traps focus only with one).</summary>
    public Node Close(Node node)
    {
        node.OnClick(e => ClosePress(in e));
        using (UntrackScope()) _closeParts.Value++;
        OnCleanup(() => _closeParts.Value--);
        return node;
    }

    public Node Title(Node node)
    {
        _title = node;
        if (_popupNode.Peek() is { IsAlive: true } popup) popup.LabelledBy(node);
        return node;
    }

    public Node Description(Node node)
    {
        _description = node;
        if (_popupNode.Peek() is { IsAlive: true } popup) popup.DescribedBy(node);
        return node;
    }
}

/// <summary>
/// Tooltips that show one after another without waiting: once one of the group has shown, moving to another's trigger
/// shows it at once, without its transition, while one is open and for <see cref="Timeout"/> after the last closes. Give
/// the same group to the tooltips of a toolbar: <c>new Tooltip { Group = toolbarTips }</c>.
/// </summary>
public sealed class TooltipGroup
{
    readonly Ticker _timer;
    PopupStore? _open;
    bool _warm;

    public TooltipGroup() => _timer = Ticker(() => _warm = false);

    /// <summary>How long the pointer rests on a trigger before its tooltip shows, for triggers that don't say. 600 ms if neither does.</summary>
    public TimeSpan? Delay { get; init; }

    /// <summary>How long after the pointer leaves a trigger its tooltip closes, for triggers that don't say. At once if neither does.</summary>
    public TimeSpan? CloseDelay { get; init; }

    /// <summary>How long after the group's last tooltip closes another still shows at once. 400 ms.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMilliseconds(400);

    /// <summary>Whether a tooltip of the group shows at once now.</summary>
    internal bool InstantPhase => _open is not null || _warm;

    internal void Opened(PopupStore store)
    {
        _timer.Stop();
        _warm = false;
        var was = _open;
        _open = store;
        if (was is not null && was != store) was.CloseForGroup();
    }

    internal void Closed(PopupStore store)
    {
        if (_open != store) return;
        _open = null;
        _warm = true;
        _timer.Start(Timeout);
    }
}
