using System.Diagnostics;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI;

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

/// <summary>
/// Which way a popup decides, as it opens or closes, whether to do so without its transition (<see cref="Popup.Instant"/>):
/// given whether it is opening, why, and the instant it has now. <see cref="PopupInstants"/> has the usual rules.
/// </summary>
public delegate PopupInstant PopupInstantRule(bool open, in ChangeDetails details, PopupInstant now);

/// <summary>The usual rules for when a popup opens or closes without its transition.</summary>
public static class PopupInstants
{
    /// <summary>Never: its transitions always play (a dialog).</summary>
    public static readonly PopupInstantRule Never = static (bool _, in ChangeDetails _, PopupInstant _) => PopupInstant.None;

    /// <summary>
    /// A hint (a tooltip, a preview card): opened by keyboard focus, or closed by a press or Escape, it skips its
    /// transition; a hover plays it; anything else keeps the instant it has, unless that came from its group.
    /// </summary>
    public static readonly PopupInstantRule Hint = static (bool open, in ChangeDetails d, PopupInstant now) => d.Reason switch
    {
        ChangeReason.TriggerFocus when open => PopupInstant.Focus,
        ChangeReason.TriggerPress or ChangeReason.EscapeKey when !open => PopupInstant.Dismiss,
        ChangeReason.TriggerHover => PopupInstant.None,
        _ => now == PopupInstant.Delay ? PopupInstant.None : now,
    };

    /// <summary>
    /// Something pressed open (a popover, the default): Enter or Space on its trigger, Escape and focus leaving skip the
    /// transition; the pointer plays it.
    /// </summary>
    public static readonly PopupInstantRule Press = static (bool open, in ChangeDetails d, PopupInstant _) => d.Reason switch
    {
        ChangeReason.TriggerPress when d.Pointer == PointerKind.Keyboard => PopupInstant.Click,
        ChangeReason.EscapeKey when !open => PopupInstant.Dismiss,
        ChangeReason.FocusOut => PopupInstant.Focus,
        _ => PopupInstant.None,
    };

    /// <summary>A menu: opened or chosen from the keyboard, or closed by Escape or from code, it skips its transition.</summary>
    public static readonly PopupInstantRule Menu = static (bool open, in ChangeDetails d, PopupInstant _) => d.Reason switch
    {
        ChangeReason.TriggerPress or ChangeReason.ItemPress when d.Pointer == PointerKind.Keyboard => PopupInstant.Click,
        ChangeReason.EscapeKey or ChangeReason.None when !open => PopupInstant.Dismiss,
        _ => PopupInstant.None,
    };

    /// <summary>
    /// A menu of a bar: as <see cref="Menu"/>, and swapping with the bar's other menus, as the pointer or the keyboard
    /// moves along the bar, it skips its transition.
    /// </summary>
    public static readonly PopupInstantRule MenuInBar = static (bool open, in ChangeDetails d, PopupInstant now) =>
        d.Reason is ChangeReason.TriggerFocus or ChangeReason.FocusOut or ChangeReason.TriggerHover
            or ChangeReason.ListNavigation or ChangeReason.SiblingOpen
            ? PopupInstant.Group : Menu(open, in d, now);
}

/// <summary>Which closings of a popup that took focus give focus back to its trigger.</summary>
public enum PopupFocusReturn : byte
{
    /// <summary>Any but one the pointer opened (it never took focus) or focus leaving (it went where it was going).</summary>
    UnlessOpenedByHover,
    /// <summary>
    /// Any but a press elsewhere, a cancelled open or another popup taking its place, which leave focus where the
    /// pointer put it, or focus leaving (a menu: one hover opened may still have taken focus by the keys).
    /// </summary>
    UnlessClosedByPointer,
}

/// <summary>
/// One trigger of a <see cref="Popup"/>, made by <see cref="Popup.AddTrigger"/>: its node, and how it opens the popup.
/// </summary>
public sealed class PopupTrigger
{
    internal PopupTrigger(Node node) => Node = node;

    /// <summary>The trigger's node.</summary>
    public Node Node { get; }

    /// <summary>Whether it opens nothing now: read when it would open the popup.</summary>
    public Func<bool>? Disabled { get; set; }

    /// <summary>How long the pointer rests on it before the popup opens; null for the group's, else the popup's.</summary>
    public TimeSpan? Delay { get; set; }

    /// <summary>How long after the pointer leaves it the popup closes; null for the group's, else the popup's.</summary>
    public TimeSpan? CloseDelay { get; set; }

    /// <summary>Whether the pointer resting on it opens the popup. Off by default.</summary>
    public bool OpensOnHover { get; set; }

    /// <summary>Whether a press on it closes the popup open on it, and keeps one about to open from opening (a tooltip's).</summary>
    public bool ClosesOnPress { get; set; }

    /// <summary>Whether it opens nothing now, read without subscribing.</summary>
    public bool IsDisabled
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
}

/// <summary>
/// Something that opens over the window, beside the trigger that opened it or over the whole window: a tooltip, a
/// popover, a menu, a dialog. It keeps whether it is open and on which trigger, asking <see cref="OnChange"/> first;
/// opens and closes on hover and keyboard focus after a rest; keeps open while the pointer crosses the corridor from
/// trigger to popup; closes on Escape, a press outside and focus leaving; moves focus in and gives it back; places its
/// positioner beside the trigger and follows it as views scroll; and holds the window while modal. How it does each
/// is set by its options; the families of <c>Iodine.Headless.CSUI</c> are made of it.
/// <para>
/// Give it its parts' nodes: <see cref="AddTrigger"/> for each trigger, then <see cref="Portal"/> where it is built,
/// holding a <see cref="Positioner"/> (beside the trigger) and its <see cref="Surface"/>, and if wanted an
/// <see cref="Arrow"/>, <see cref="Backdrop"/>, <see cref="Title"/>, <see cref="Description"/> and <see cref="Close"/>.
/// It hears the window's input through the portal node, which lives as long as the popup is in the tree.
/// </para>
/// </summary>
public sealed class Popup
{
    static readonly TimeSpan PatientTime = TimeSpan.FromMilliseconds(500), Intent = TimeSpan.FromMilliseconds(40);
    const float SlowSpeed = 0.1f, Buffer = 0.5f;   // px per ms; px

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

    // Popups over the window opened from others: the one this was built inside, and how deep the open ones under it go.
    static readonly Context<Popup?> ParentDialog = new(null);
    Popup? _parent, _nestedFrom;
    readonly Signal<int> _nested = Signal(0);
    readonly Signal<int> _closeParts = Signal(0);   // close parts in the popup: a modal popover traps focus with one
    readonly Signal<bool> _dragging = Signal(false); // a drawer being swiped: its parts follow the pointer, transitions off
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

    /// <summary>A popup whose state is <paramref name="open"/>: it reads and sets that signal.</summary>
    public Popup(Signal<bool> open)
    {
        _open = open;
        _presence = new Presence(() => Open) { Completed = Done };
        _openTimer = Ticker(OpenTick);
        _closeTimer = Ticker(CloseTick);
        _intentTimer = Ticker(PolygonClose);
        _stickTimer = Ticker(() => _stick = false);
    }

    // ------------------------------------------------------------------ settings

    /// <summary>Whether it stays closed now: read as a signal, and it closes if this turns true while it is open.</summary>
    public Func<bool>? Disabled { get; set; }

    /// <summary>Asked before it opens, moves to another trigger or closes, with why. Cancel to keep it as it is.</summary>
    public ChangeHandler<bool>? OnChange { get; set; }

    /// <summary>Called once it has finished opening or closing, its transitions done, with whether it opened.</summary>
    public Action<bool>? Completed { get; set; }

    /// <summary>Called just before <see cref="Completed"/>: for the code that builds a family of popups, keeping its own state.</summary>
    public Action<bool>? Settled { get; set; }

    /// <summary>Popups that show one after another without waiting (tooltips): see <see cref="PopupGroup"/>.</summary>
    public PopupGroup? Group { get; set; }

    // ---- placing

    /// <summary>
    /// Whether it opens beside its trigger, placed by its <see cref="Positioner"/> (on by default), or over the whole
    /// window, as a dialog does: its portal is then an overlay holding its backdrop, viewport and surface in that order;
    /// one built inside another's surface is nested in it; a press closes it only on its backdrop or outside its surface;
    /// and focus leaving a modal one doesn't close it.
    /// </summary>
    public bool Anchored { get; set; } = true;

    /// <summary>Placed against a point (<see cref="AnchorAt"/>, a context menu's) rather than its trigger.</summary>
    public bool AnchorsToPoint { get; set; }

    /// <summary>
    /// Places the positioner itself, in place of anchoring it beside the trigger: return where its corner goes in the
    /// window, or null to anchor it as usual. It runs in the positioner's placing binding, so what it reads places it
    /// again in the same frame when it changes. A select lays its list over its trigger this way.
    /// </summary>
    public Func<Node, AnchorPlacement?>? Placing { get; set; }

    /// <summary>The side of the trigger it goes on where the positioner's options don't say. Below by default.</summary>
    public Side DefaultSide { get; set; } = Side.Bottom;

    /// <summary>Where along that side it goes where the positioner's options don't say. Centred by default.</summary>
    public Alignment DefaultAlign { get; set; } = Alignment.Center;

    /// <summary>What it does when the window has no room, where the positioner's options don't say.</summary>
    public CollisionAvoidance DefaultCollisionAvoidance { get; set; }

    /// <summary>Draw order among overlays, for one over the window (<see cref="Anchored"/> off).</summary>
    public int Layer { get; set; } = 1000;

    // ---- hover

    /// <summary>How long the pointer rests on a trigger before it opens, for triggers that don't say. 600 ms.</summary>
    public TimeSpan HoverDelay { get; set; } = TimeSpan.FromMilliseconds(600);

    /// <summary>How long after the pointer leaves trigger and popup it closes, for triggers that don't say. At once.</summary>
    public TimeSpan HoverCloseDelay { get; set; }

    /// <summary>
    /// Whether the hover delay is a rest, started again as the pointer moves over the trigger (on by default), or a
    /// wait from when it arrived (a preview card's, a submenu's).
    /// </summary>
    public bool HoverRest { get; set; } = true;

    /// <summary>The pointer may cross from trigger to popup and stay on it. On by default.</summary>
    public bool Hoverable { get; set; } = true;

    /// <summary>Opened by hover, it closes as the pointer leaves (on by default; a menubar's menus don't).</summary>
    public bool HoverCloses { get; set; } = true;

    /// <summary>
    /// Once it shows, the pointer on another trigger moves it there at once, but one the pointer crosses on its way to
    /// the popup waits for the corridor: given up with the pointer on a trigger, it moves there (a navigation menu).
    /// </summary>
    public bool CrossedTriggersWait { get; set; }

    /// <summary>While it is still showing, closing or not, the pointer on a trigger opens it at once (a navigation menu).</summary>
    public bool OpensAtOnceWhileShown { get; set; }

    /// <summary>A press on its trigger soon after the pointer opened it (500 ms) keeps it open, now pressed open.</summary>
    public bool PatientClick { get; set; }

    // ---- focus

    /// <summary>A trigger taking focus from the keyboard opens it (a tooltip's, a preview card's).</summary>
    public bool OpensOnFocus { get; set; }

    /// <summary>With <see cref="OpensOnFocus"/>, it opens after the trigger's hover delay rather than at once (a preview card).</summary>
    public bool FocusOpenWaits { get; set; }

    /// <summary>
    /// Whether it takes focus: opened other than by hover it moves focus in (its first Tab stop, else its surface, or
    /// <see cref="InitialFocusTo"/>), closing gives it back (<see cref="FocusReturn"/>), and focus leaving it closes it.
    /// </summary>
    public bool TakesFocus { get; set; }

    /// <summary>Where focus goes as it opens, given how it was opened (null: from code).</summary>
    public Func<PointerKind?, Node>? InitialFocusTo { get; set; }

    /// <summary>Where focus goes as it closes, given how it was closed (null: from code); by default its trigger.</summary>
    public Func<PointerKind?, Node>? FinalFocusTo { get; set; }

    /// <summary>Which closings give focus back. By default all but one the pointer opened.</summary>
    public PopupFocusReturn FocusReturn { get; set; }

    /// <summary>With no trigger to give focus back to, give it to what held it as it opened (a dialog, a menu).</summary>
    public bool FocusBackToPrevious { get; set; }

    /// <summary>Focus moving out closes it however it opened, the pointer included (a navigation menu).</summary>
    public bool FocusOutAlwaysCloses { get; set; }

    /// <summary>Focus moving to a node this says yes to isn't leaving (a navigation menu's whole root).</summary>
    public Func<Node, bool>? Inside { get; set; }

    // ---- closing

    /// <summary>
    /// Whether a mouse closes it by a click outside, down and up both (a popover's, as it holds work), or as the press
    /// outside goes down (the default). Touch always closes it as the press goes down.
    /// </summary>
    public bool ClosesOnClickOutside { get; set; }

    /// <summary>A press outside, or on its backdrop, closes it. On by default.</summary>
    public bool PointerDismissal { get; set; } = true;

    /// <summary>A press outside doesn't close it, for now (a context menu just opened by a long press).</summary>
    public bool IgnoreOutsidePress { get; set; }

    /// <summary>Only Escape, a close part, its trigger or code close it (an alert dialog).</summary>
    public bool Alert { get; set; }

    /// <summary>Which of its openings and closings skip their transition. <see cref="PopupInstants.Press"/> by default.</summary>
    public PopupInstantRule Instants { get; set; } = PopupInstants.Press;

    // ---- holding the window

    /// <summary>How it holds the window while it is open.</summary>
    public PopupModal Modality { get; set; }

    /// <summary>What its modal layer holds while it is open, where that isn't fixed by <see cref="Modality"/>.</summary>
    public Func<ModalMode>? ModalLayer { get; set; }

    /// <summary>What stays in the pointer's reach while its layer holds the pointer (its trigger, to press it again).</summary>
    public Func<Node>? Reach { get; set; }

    /// <summary>
    /// Where the pointer heads from a hover-opened trigger when there is no positioner (a navigation menu's viewport in
    /// place): the corridor runs to it, on the side it mostly lies, and keeps the triggers crossed on the way from taking over.
    /// </summary>
    public Node CorridorTarget { get; set; }

    // What the corridor runs to: the positioner, or the target standing in for it.
    Node CorridorTo => _positioner.IsAlive ? _positioner : CorridorTarget;

    // ------------------------------------------------------------------ state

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

    /// <summary>Whether it is open: asked for, and not disabled. Read as a signal.</summary>
    public bool Open => _open.Value && !(Disabled?.Invoke() ?? false);

    bool OpenNow
    {
        get
        {
            using (UntrackScope())
            {
                return Open;
            }
        }
    }

    /// <summary>Whether it is open, read without subscribing.</summary>
    public bool IsOpenNow => OpenNow;

    /// <summary>What opened it last: the kind of pointer, or the keyboard, of the request that opened it.</summary>
    public PointerKind? OpenMethod => _openMethod;

    /// <summary>
    /// Whether its surface is being dragged (a drawer swiped): its parts hold <see cref="NodeStates.Dragging"/> and
    /// <see cref="NodeStates.Instant"/>, so they follow the pointer at once. Read as a signal.
    /// </summary>
    public bool Dragging
    {
        get => _dragging.Value;
        set => _dragging.Value = value;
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

    /// <summary>The surface part, while it is built.</summary>
    public Node SurfaceNode => _popupNode.Peek();

    /// <summary>How many close parts are in it now. Read as a signal.</summary>
    public int CloseParts => _closeParts.Value;

    /// <summary>Where it is in opening or closing. Read as a signal.</summary>
    public TransitionStatus Status => _presence.Status;

    /// <summary>Whether its parts are in the tree: open, or closing until their transitions have run. Read as a signal.</summary>
    public bool Mounted => _presence.Mounted;

    /// <summary>What last opened or closed it. Read as a signal.</summary>
    public ChangeReason Reason => _reason.Value;

    /// <summary>Why it opened or closed without its transition, if it did (see <see cref="Instants"/>). Read as a signal.</summary>
    public PopupInstant Instant => _instant.Value;

    /// <summary>Where its positioner was placed: the side and alignment it landed on, the space there, the arrow's offset. Read as a signal.</summary>
    public AnchorPlacement Placement => _placement.Value;

    /// <summary>Its trigger's box in the window, as it was last placed against. Read as a signal.</summary>
    public Bounds AnchorBox => _anchor.Value;

    /// <summary>The trigger it is open on, or was last: a lone trigger when it was opened with none. Read as a signal.</summary>
    public Node ActiveTrigger => ActiveEntry()?.Node ?? default;

    PopupTrigger? ActiveEntry()
    {
        var a = _active.Value;
        if (a is not null)
        {
            return a;
        }
        // Opened with no trigger (from code, or open when made): a lone trigger stands for it.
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

    /// <summary>Whether it is open on <paramref name="t"/>. Read as a signal.</summary>
    public bool OpenOn(PopupTrigger t) => Open && ActiveEntry() == t;

    /// <summary>Whether it is open on <paramref name="t"/>, read without subscribing.</summary>
    public bool OpenOnNow(PopupTrigger t)
    {
        using (UntrackScope())
        {
            return Open && ActiveEntry() == t;
        }
    }

    /// <summary>The trigger it is open on, read without subscribing.</summary>
    public Node ActiveTriggerNow => ActiveNow?.Node ?? default;

    /// <summary>What last opened or closed it, read without subscribing.</summary>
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

    NodeStates PartStates() => (Open ? NodeStates.Open : 0) | (_instant.Value != PopupInstant.None || _dragging.Value ? NodeStates.Instant : 0);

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

    public bool Request(bool open, ChangeDetails details, bool again = false) => Request(open, ref details, again);

    void Apply(bool open, PopupTrigger? to, in ChangeDetails d, bool was)
    {
        _openTimer.Stop();
        _closeTimer.Stop();
        _pending = null;
        ChangeReason openedBy;
        using (UntrackScope())
        {
            openedBy = _reason.Value;
        }

        if (!open)
        {
            _polygon = false;
            _intentTimer.Stop();
            _stickTimer.Stop();
        }
        bool fromGroup = Group is { } g && open && g.InstantPhase;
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
            if (d.Reason == ChangeReason.TriggerHover && PatientClick)
            {
                _stick = true;
                _stickTimer.Start(PatientTime);
            }
            // Focus moves in now if the popup is built and showing, else once it has been laid out (see Popup).
            if (TakesFocus && d.Reason != ChangeReason.TriggerHover && (!was || openedBy == ChangeReason.TriggerHover))
            {
                _focusWanted = !InitialFocus();
            }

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
        using (UntrackScope())
        {
            now = _instant.Value;
        }

        return Instants(open, in d, now);
    }

    // Another popup of its group opened: close at once, as part of that.
    internal void CloseForGroup()
    {
        var d = new ChangeDetails(ChangeReason.None);
        if (!Request(false, ref d))
        {
            return;
        }

        _instant.Value = PopupInstant.Delay;
    }

    // Disabled while open: close, as the app sees it (it already reads as closed).
    void FollowDisabled()
    {
        if (Disabled is not { } disabled || !disabled())
        {
            return;
        }

        using (UntrackScope())
        {
            if (!_open.Value)
            {
                return;
            }

            var d = new ChangeDetails(ChangeReason.Disabled);
            OnChange?.Invoke(false, ref d);
            if (d.IsCanceled)
            {
                return;
            }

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
        if (trigger != default && Find(trigger) is null)
        {
            throw new ArgumentException("Iodine: Not a trigger of this popup.", nameof(trigger));
        }

        Request(true, new ChangeDetails(ChangeReason.ImperativeAction, trigger: trigger));
    }

    // ------------------------------------------------------------------ triggers

    PopupTrigger? Find(Node node)
    {
        if (node == default)
        {
            return null;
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

    // The registered trigger at or around node, if any (a press on a trigger's label is a press on it).
    PopupTrigger? TriggerAround(Node node)
    {
        if (!node.IsAlive)
        {
            return null;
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

    /// <summary>
    /// Make <paramref name="node"/> a trigger: it holds <see cref="NodeStates.Open"/> while the popup is open on it, and
    /// opens it as the returned trigger's settings say (on hover, on keyboard focus); a press calls <see cref="Press"/>.
    /// </summary>
    public PopupTrigger AddTrigger(Node node)
    {
        _triggers.RemoveAll(static t => !t.Node.IsAlive);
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

    TimeSpan OpenDelay(PopupTrigger t) =>
        Group is { InstantPhase: true } || OpensAtOnceWhileShown && _presence.Mounted ? TimeSpan.Zero
            : t.Delay ?? Group?.Delay ?? HoverDelay;

    // The delay leaving a trigger closes after: its own, its group's, or the popup's.
    TimeSpan CloseDelay(PopupTrigger t) => _pointer == PointerKind.Touch ? TimeSpan.Zero
        : t.CloseDelay ?? Group?.CloseDelay ?? HoverCloseDelay;

    // The delay leaving the popup closes after: the active trigger's own, without a group's.
    TimeSpan PopupCloseDelay() => _pointer == PointerKind.Touch ? TimeSpan.Zero : ActiveNow?.CloseDelay ?? HoverCloseDelay;

    static bool MouseLike(PointerKind k) => k is PointerKind.Mouse or PointerKind.Pen;

    bool HoverOpened
    {
        get
        {
            using (UntrackScope())
            {
                return _reason.Value == ChangeReason.TriggerHover;
            }
        }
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
        if (t is null || !t.Node.IsAlive || t.IsDisabled || OpenNow)
        {
            return;
        }

        if (_pendingReason == ChangeReason.TriggerHover ? _seen != t : _focused != t || _focusBlock == t)
        {
            return;
        }

        Request(true, new ChangeDetails(_pendingReason, _pendingReason == ChangeReason.TriggerHover ? _pointer : PointerKind.Keyboard, trigger: t.Node));
    }

    void ScheduleClose(TimeSpan delay)
    {
        if (delay <= TimeSpan.Zero)
        {
            CloseTick();
        }
        else
        {
            _closeTimer.Start(delay);
        }
    }

    void CloseTick()
    {
        if (OpenNow && HoverOpened)
        {
            Request(false, new ChangeDetails(ChangeReason.TriggerHover, _pointer));
        }
    }

    // ------------------------------------------------------------------ window input, heard through the portal

    /// <summary>
    /// What the pointer does anywhere in the window, as the portal hears it: give it from another node that hears for the
    /// popup when it has no portal of its own (a navigation menu's viewport in place).
    /// </summary>
    public void Pointer(WindowPointerEvent e)
    {
        if (e.Phase != PointerPhase.Leave)
        {
            _pointer = e.Pointer;
        }

        switch (e.Phase)
        {
            case PointerPhase.Down: Down(in e); break;
            case PointerPhase.Up: Up(in e); break;
            default: Move(in e); break;
        }
    }

    void Move(in WindowPointerEvent e)
    {
        if (_hovered is { } h && !h.Node.IsAlive)
        {
            _hovered = null;
        }

        var now = e.Phase == PointerPhase.Leave ? null : _hovered;
        bool polygonRan = false;
        if (now != _seen)
        {
            var was = _seen;
            _seen = now;
            if (was is not null)
            {
                polygonRan = TriggerLeave(was, in e);
            }

            if (now is not null)
            {
                TriggerEnter(now, in e);
            }
        }
        else if (now is not null && e.Phase == PointerPhase.Move)
        {
            TriggerMove(now, in e);
        }

        bool inPopup = _overPopup && _positioner.IsAlive && e.Phase != PointerPhase.Leave;
        if (inPopup != _popupSeen)
        {
            _popupSeen = inPopup;
            if (inPopup)
            {
                _closeTimer.Stop();
            }
            else if (!_polygon)
            {
                PopupLeave();
            }
        }
        if (_polygon && !polygonRan)
        {
            PolygonMove(in e, leave: false);
        }

        _lastMove = e.Position;
    }

    void TriggerEnter(PopupTrigger t, in WindowPointerEvent e)
    {
        _moveBlocked = false;
        if (!t.OpensOnHover || t.IsDisabled || !MouseLike(e.Pointer))
        {
            return;
        }
        // On its way to the popup the pointer may cross the other triggers: they wait for the corridor to decide.
        if (CrossedTriggersWait && _polygon && OpenNow && ActiveNow != t)
        {
            return;
        }

        _polygon = false;
        _intentTimer.Stop();
        _closeTimer.Stop();
        if (OpenNow)
        {
            if (ActiveNow != t)
            {
                Request(true, new ChangeDetails(ChangeReason.TriggerHover, e.Pointer, e.Modifiers, t.Node));
            }

            return;
        }
        // Back onto a trigger while it closes from the pointer leaving: open again at once.
        if (_presence.Status == TransitionStatus.Ending && HoverOpened)
        {
            Request(true, new ChangeDetails(ChangeReason.TriggerHover, e.Pointer, e.Modifiers, t.Node));
            return;
        }
        var delay = OpenDelay(t);
        if (delay <= TimeSpan.Zero)
        {
            Request(true, new ChangeDetails(ChangeReason.TriggerHover, e.Pointer, e.Modifiers, t.Node));
        }
        else
        {
            StartOpen(t, delay, ChangeReason.TriggerHover);
        }
    }

    // A move over a closed trigger restarts the rest timer, unless it is a jitter of under 2 px².
    void TriggerMove(PopupTrigger t, in WindowPointerEvent e)
    {
        if (!HoverRest || _moveBlocked || !t.OpensOnHover || !MouseLike(e.Pointer) || OpenNow || t.IsDisabled)
        {
            return;
        }

        if (_openTimer.IsRunning && _pending == t)
        {
            float dx = e.Position.X - _lastMove.X, dy = e.Position.Y - _lastMove.Y;
            if (dx * dx + dy * dy < 2)
            {
                return;
            }
        }
        var delay = OpenDelay(t);
        if (delay > TimeSpan.Zero)
        {
            StartOpen(t, delay, ChangeReason.TriggerHover);
        }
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
        if (_focusBlock == t)
        {
            _focusBlock = null;
        }
        // Only a popup the pointer opened closes as it leaves; a closed one only drops what was pending. One that doesn't
        // close that way still has its corridor, where it runs to a target in place.
        if (!OpenNow || ActiveNow != t || !HoverOpened || !HoverCloses && !CorridorTarget.IsAlive)
        {
            return false;
        }
        // Handed to another trigger; unless the corridor decides first, as the pointer may be crossing it on the way.
        if (!CrossedTriggersWait && _hovered is { } next && next != t && next.OpensOnHover && !next.IsDisabled)
        {
            return false;
        }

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
        if (!Hoverable || !OpenNow || !HoverOpened || !HoverCloses)
        {
            return;
        }

        if (_hovered is { } t && t.OpensOnHover && !t.IsDisabled)
        {
            return;
        }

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
        if (!Anchored)
        {
            DialogDown(in e);
            return;
        }
        if (!OpenNow || IgnoreOutsidePress)
        {
            return;
        }

        if (_positioner.IsAlive && _positioner.Contains(e.Target))
        {
            return;
        }

        if (ClosesOnClickOutside && e.Pointer != PointerKind.Touch)
        {
            _outsideDown = e.Button == MouseButton.Left;   // closes on the release: a click, not a press
            return;
        }
        Request(false, new ChangeDetails(ChangeReason.OutsidePress, e.Pointer, e.Modifiers));
    }

    void Up(in WindowPointerEvent e)
    {
        if (!_outsideDown)
        {
            return;
        }

        _outsideDown = false;
        if (!OpenNow || e.Button != MouseButton.Left || TriggerAround(e.Target) is not null)
        {
            return;
        }

        if (!Anchored ? !DismissedBy(in e) : _positioner.IsAlive && _positioner.Contains(e.Target))
        {
            return;
        }

        Request(false, new ChangeDetails(ChangeReason.OutsidePress, e.Pointer, e.Modifiers));
    }

    // A dialog hears a press after the dialogs opened from it (their handlers are newer): while one is open, the press is
    // that one's, and only the dialog on top closes. A trap-focus dialog, and any on touch, closes as the press goes down;
    // the others on the click, so a press that began while it was closed (the one that opened it) never closes it.
    void DialogDown(in WindowPointerEvent e)
    {
        bool under = _childDown;
        _childDown = false;
        if (!OpenNow)
        {
            return;
        }

        if (_parent is { } parent)
        {
            parent._childDown = true;
        }

        if (under || e.Button != MouseButton.Left || !DismissedBy(in e))
        {
            return;
        }

        if (Modality == PopupModal.TrapFocus || e.Pointer == PointerKind.Touch)
        {
            Request(false, new ChangeDetails(ChangeReason.OutsidePress, e.Pointer, e.Modifiers));
        }
        else
        {
            _outsideDown = true;
        }
    }

    // Whether a press closes the dialog: one outside its popup, or for a modal dialog one on its own backdrop only: the
    // sheet its layer lays over the window, its backdrop part, or a box that holds the popup (its viewport).
    bool DismissedBy(in WindowPointerEvent e)
    {
        if (!PointerDismissal || Alert)
        {
            return false;
        }

        var popup = _popupNode.Peek();
        if (popup.IsAlive && popup.Contains(e.Target))
        {
            return false;
        }

        if (Modality != PopupModal.Modal)
        {
            return true;
        }

        if (!e.Target.IsAlive)
        {
            return e.BlockedBy == _host;
        }

        return _backdrop.IsAlive && _backdrop.Contains(e.Target) || _host.Contains(e.Target) && popup.IsAlive && e.Target.Contains(popup);
    }

    // A trigger that says so closes it when pressed (a tooltip's), and a press before it opens cancels the open.
    void TriggerPress(PopupTrigger t)
    {
        if (!t.ClosesOnPress)
        {
            return;
        }

        if (OpenNow)
        {
            if (ActiveNow == t)
            {
                Request(false, new ChangeDetails(ChangeReason.TriggerPress, _pointer, trigger: t.Node));
            }

            return;
        }
        _openTimer.Stop();
        _pending = null;
        _moveBlocked = true;
        _focusBlock = t;
    }

    bool Key(KeyDownEvent k)
    {
        if (k.Key != Iodine.CSUI.Key.Escape || !OpenNow)
        {
            return false;
        }

        var d = ChangeDetails.From(k, ChangeReason.EscapeKey);
        Request(false, ref d);
        // Escape leaves focus on the trigger: that doesn't open it again.
        if (!d.IsCanceled && _focused is { } f)
        {
            _focusBlock = f;
        }

        return !d.IsPropagationAllowed;
    }

    void Focus(Node focused)
    {
        var prev = _focused;
        var now = Find(focused);
        _focused = now;
        if (prev is not null && prev != now)
        {
            TriggerBlur(prev, focused, now);
        }

        if (now is not null && now != prev)
        {
            TriggerFocus(now, focused, prev);
        }

        if (TakesFocus)
        {
            FocusOut(focused);
        }
    }

    void TriggerBlur(PopupTrigger t, Node to, PopupTrigger? next)
    {
        if (_focusBlock == t)
        {
            _focusBlock = null;
        }

        if (_pending == t && _pendingReason == ChangeReason.TriggerFocus)
        {
            _openTimer.Stop();
            _pending = null;
        }
        if (!OpensOnFocus || !OpenNow || ActiveNow != t)
        {
            return;
        }
        // Focus let go by a press on nothing that takes it: the press itself closes it, as a press outside.
        if (!to.IsAlive)
        {
            return;
        }

        if (_positioner.IsAlive && _positioner.Contains(to))
        {
            return;   // into the popup
        }

        if (next is not null && !next.IsDisabled)
        {
            return;                           // handed to another trigger
        }

        Request(false, new ChangeDetails(ChangeReason.TriggerFocus, PointerKind.Keyboard));
    }

    void TriggerFocus(PopupTrigger t, Node node, PopupTrigger? prev)
    {
        if (!OpensOnFocus || t.IsDisabled || _focusBlock == t)
        {
            return;
        }

        if (OpenNow)
        {
            if (ActiveNow != t && prev is not null)
            {
                Request(true, new ChangeDetails(ChangeReason.TriggerFocus, PointerKind.Keyboard, trigger: t.Node));
            }

            return;
        }
        if (!node.IsFocusVisible())
        {
            return;   // a press focused it: only the keyboard's focus opens
        }

        var delay = FocusOpenWaits ? OpenDelay(t) : TimeSpan.Zero;
        if (delay <= TimeSpan.Zero)
        {
            Request(true, new ChangeDetails(ChangeReason.TriggerFocus, PointerKind.Keyboard, trigger: t.Node));
        }
        else
        {
            StartOpen(t, delay, ChangeReason.TriggerFocus);
        }
    }

    // A popover that took focus closes when focus moves to something outside it and its triggers, or when the keyboard
    // moves it on to another of its triggers (Tab out of the popup). A press on another trigger moves it there instead.
    void FocusOut(Node to)
    {
        // One opened by hover never took focus, unless it says it closes as focus leaves however it opened.
        if (!to.IsAlive || !OpenNow || HoverOpened && !FocusOutAlwaysCloses)
        {
            return;
        }

        if (Inside is { } inside && inside(to))
        {
            return;
        }

        if (!Anchored && (Modality != PopupModal.None || Alert))
        {
            return;   // focus can't leave, or may
        }

        if (Holder.IsAlive && Holder.Contains(to))
        {
            return;
        }

        if (TriggerAround(to) is { } t && (t == ActiveNow || !to.IsFocusVisible()))
        {
            return;
        }

        Request(false, new ChangeDetails(ChangeReason.FocusOut));
    }

    // What holds the popup and its parts: the positioner, or the portal of one over the window.
    Node Holder => Anchored ? _positioner : _host;

    // Returns false when the popup isn't in a window and showing yet, to try again once it has been laid out.
    bool InitialFocus()
    {
        var popup = _popupNode.Peek();
        if (!OpenNow)
        {
            return true;
        }

        if (!popup.IsInWindow() || Holder.IsAlive && Holder.Style.Hidden)
        {
            return false;
        }

        var focused = popup.FocusedInWindow();
        if (focused.IsAlive && popup.Contains(focused))
        {
            return true;
        }

        if (InitialFocusTo is { } pick)
        {
            var to = pick(_openMethod);
            if (to.IsAlive)
            {
                to.Focus();
            }

            return true;
        }
        if (_openMethod == PointerKind.Touch || !popup.FocusFirst())
        {
            popup.Focus();
        }

        return true;
    }

    // Closing a popup that took focus gives it back: to its trigger, or (a dialog opened from code) to what held it before,
    // unless focus has gone somewhere else already.
    void ReturnFocus(ChangeReason openedBy, in ChangeDetails closed)
    {
        _focusWanted = false;
        if (!TakesFocus || closed.Reason is ChangeReason.FocusOut or ChangeReason.TriggerHover)
        {
            return;
        }

        if (FocusReturn == PopupFocusReturn.UnlessClosedByPointer)
        {
            // A press elsewhere, or a drag let go outside, leaves focus where the pointer put it; a submenu giving way
            // to its sibling leaves it on the sibling. A menu the pointer opened gives focus back only if it took it.
            if (closed.Reason is ChangeReason.OutsidePress or ChangeReason.CancelOpen or ChangeReason.SiblingOpen)
            {
                return;
            }
        }
        else if (openedBy == ChangeReason.TriggerHover)
        {
            return;
        }

        Node to;
        if (FinalFocusTo is { } pick)
        {
            to = pick(closed.Pointer);
        }
        else
        {
            to = ActiveNow?.Node ?? default;
            if (!to.IsAlive && FocusBackToPrevious)
            {
                to = _focusBefore;
            }
        }
        _focusBefore = default;
        if (!to.IsAlive)
        {
            return;
        }

        var focused = to.FocusedInWindow();
        if (focused.IsAlive && focused != to && !(Holder.IsAlive && Holder.Contains(focused)))
        {
            return;
        }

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
        if (trough.Contains(c))
        {
            return;
        }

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
        if (!Corridor(side, x, y, fromRight, fromBottom, wider, taller, rect).Contains(c))
        {
            PolygonClose();
        }
        else if (!_landed)
        {
            _intentTimer.Start(Intent);
        }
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
        if (!_polygon)
        {
            return;
        }

        _polygon = false;
        // The pointer stopped on another trigger on the way: it moves there, as if just entered.
        if (CrossedTriggersWait && OpenNow && _hovered is { } next && next != ActiveNow && next.OpensOnHover
            && !next.IsDisabled && next.Node.IsAlive)
        {
            Request(true, new ChangeDetails(ChangeReason.TriggerHover, _pointer, trigger: next.Node));
            return;
        }
        if (OpenNow && HoverOpened && HoverCloses && ActiveNow is { } t)
        {
            ScheduleClose(CloseDelay(t));
        }
    }

    // The side a target in place lies on from the trigger: the larger of the distances between their centres.
    static Side SideToward(Bounds from, Bounds to)
    {
        float dx = to.X + to.Width / 2 - (from.X + from.Width / 2), dy = to.Y + to.Height / 2 - (from.Y + from.Height / 2);
        if (MathF.Abs(dx) >= MathF.Abs(dy))
        {
            return dx >= 0 ? Side.Right : Side.Left;
        }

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
            if ((i.Y >= p.Y) != (j.Y >= p.Y) && p.X <= (j.X - i.X) * (p.Y - i.Y) / (j.Y - i.Y) + i.X)
            {
                inside = !inside;
            }
        }
    }

    // ------------------------------------------------------------------ parts

    /// <summary>
    /// A press on trigger <paramref name="t"/>: open the popup on it, move it there from another trigger, close it, or
    /// keep one the pointer just opened open (<see cref="PatientClick"/>).
    /// </summary>
    public void Press(PopupTrigger t, in ClickEvent click)
    {
        if (t.IsDisabled)
        {
            return;
        }

        var d = ChangeDetails.From(click, ChangeReason.TriggerPress, t.Node);
        bool open = OpenNow;
        _openTimer.Stop();
        _pending = null;
        if (!open || ActiveNow != t)
        {
            Request(true, ref d);
        }
        else if (HoverOpened && _stick)
        {
            Request(true, ref d, again: true);   // a patient click: keep it, now pressed open
        }
        else
        {
            Request(false, ref d);
        }
    }

    /// <summary>A close part was pressed: close, naming the trigger it was open on.</summary>
    public void ClosePress(in ClickEvent click)
    {
        var d = new ChangeDetails(ChangeReason.ClosePress, click.Pointer, click.Modifiers, ActiveNow?.Node ?? default);
        if (OpenNow)
        {
            Request(false, ref d);
        }
        else
        {
            OnChange?.Invoke(false, ref d);   // closed already: heard, and nothing changes
        }
    }

    /// <summary>
    /// The node that holds the popup's parts, built by <paramref name="build"/> while it shows or closes (or once and
    /// kept, with <paramref name="keepMounted"/>). It takes no space where it is: put it just after the trigger, so Tab
    /// goes from the trigger into the popup and a screen reader finds it there. It hears the window's input for the popup.
    /// </summary>
    public Node Portal(Func<Node> build, bool keepMounted = false)
    {
        var host = Div().Fixed();
        _host = host;
        host.OnWindowPointer(Pointer).OnWindowKeyDown(Key).OnWindowFocus(Focus);
        if (Disabled is not null)
        {
            Effect(FollowDisabled);   // made here, once the init properties are set
        }

        if (!Anchored)
        {
            // Built inside another such popup's surface: that one is its parent, and counts it while it is open.
            _parent = ParentDialog.Value;
            if (_parent is { } parent)
            {
                Effect(() => parent.NestedOpened(this, Open ? 1 + _nested.Value : 0));
            }
            // One overlay holds backdrop, viewport and popup, drawn in that order above the window; the pointer passes
            // through all of it as it closes.
            host.Overlay(Layer, snapToWindow: false);
            host.Hidden(() => !_presence.Mounted);
            host.PointerPassThrough(() => !Open);
            var content = build;
            build = () => Provide(ParentDialog, this, content);
        }
        if (Modality != PopupModal.None || ModalLayer is not null)
        {
            host.Modal(LayerMode, Reach);
        }

        if (keepMounted)
        {
            host.Child(build());
        }
        else
        {
            host.Show(() => _presence.Mounted || _kept.Value, build);
        }

        return host;
    }

    readonly Signal<bool> _kept = Signal(false);

    /// <summary>
    /// Build the popup's content now, if it isn't built, and keep it from then on, hidden while closed, as
    /// <c>keepMounted</c> does: a select does this as its trigger takes focus, so typing on the closed trigger finds the
    /// options' labels.
    /// </summary>
    public void KeepMounted() => _kept.Value = true;

    // What its modal layer holds now: nothing while closed.
    ModalMode LayerMode()
    {
        if (!Open)
        {
            return ModalMode.None;
        }

        if (ModalLayer is { } layer)
        {
            return layer();
        }

        return Modality switch
        {
            PopupModal.Modal => ModalMode.Modal,
            PopupModal.TrapFocus => ModalMode.TrapFocus | ModalMode.HideOthers,
            _ => ModalMode.None,
        };
    }

    // A popup over the window opened from this one opened (to depth, counting those open under it) or closed (0).
    void NestedOpened(Popup child, int depth)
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

    /// <summary>
    /// The box placed beside the trigger, holding the surface: fixed against the window, drawn above everything, and
    /// placed by <see cref="Anchoring"/> as <paramref name="options"/> say, again in the same frame whenever the trigger
    /// moves or its own size changes.
    /// </summary>
    public Node Positioner(Node node, PositionerOptions? options = null)
    {
        var o = options ?? new PositionerOptions();
        bool rtl = ReadingDirection.Value == TextDirection.RightToLeft;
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
        if (Placing?.Invoke(positioner) is { } placed)
        {
            return (placed, ActiveEntry()?.Node is { IsAlive: true } t ? t.WindowBounds().Box : _anchor.Peek());
        }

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
            if (!trigger.IsAlive)
            {
                return (_placement.Peek(), _anchor.Peek());   // its trigger is gone: stay where it was
            }

            anchor = trigger.WindowBounds();
        }
        // Not tracking: the trigger's box as it was when this opened.
        if (!o.TrackAnchor && _anchor.Peek() is { Width: > 0 } kept)
        {
            anchor = anchor with { Box = kept };
        }

        var arrow = _arrow.IsAlive ? _arrow.BoundsIn(_arrow) : default;
        var q = new AnchorRequest(anchor.Box, new Size(size.Width, size.Height), new Bounds(0, 0, anchor.Window.Width, anchor.Window.Height))
        {
            AnchorClip = anchor.Clip,
            Side = o.Side ?? DefaultSide,
            Align = o.Align ?? DefaultAlign,
            SideOffset = o.SideOffset,
            AlignOffset = o.AlignOffset,
            SideOffsetBy = o.SideOffsetBy,
            AlignOffsetBy = o.AlignOffsetBy,
            CollisionPadding = o.CollisionPadding,
            Collision = o.CollisionAvoidance ?? DefaultCollisionAvoidance,
            Sticky = o.Sticky,
            Rtl = rtl,
            Arrow = _arrow.IsAlive ? new Size(arrow.Width, arrow.Height) : null,
            ArrowPadding = o.ArrowPadding,
        };
        return (Anchoring.Place(in q), anchor.Box);
    }

    /// <summary>
    /// The popup's own box, what it shows, said to assistive technology as <paramref name="role"/> (none for
    /// <see cref="Role.Unknown"/>) and named by its <see cref="Title"/>. It takes focus without being a Tab stop, holds
    /// <see cref="NodeStates.Starting"/> and <see cref="NodeStates.Ending"/> as it opens and closes, and leaves the tree
    /// once its transitions have run.
    /// </summary>
    public Node Surface(Node node, Role role)
    {
        _popupNode.Value = node;
        node.Focusable().TabStop(false);
        if (role != Role.Unknown)
        {
            node.Role(role);
        }

        node.State(NodeStates.Open | NodeStates.Instant, PartStates);
        if (_title.IsAlive)
        {
            node.LabelledBy(_title);
        }

        if (_description.IsAlive)
        {
            node.DescribedBy(_description);
        }

        if (!Anchored)
        {
            node.State(NodeStates.Nested | NodeStates.NestedOpen | NodeStates.Dragging,
                () => NestStates() | (_dragging.Value ? NodeStates.Dragging : 0));
            node.AccessibilityModal(() => Modality != PopupModal.None && Open);
            using (UntrackScope())
            {
                if (Open)
                {
                    _focusWanted = true;   // built open: focus moves in once it is laid out
                }
            }
        }
        if (TakesFocus)
        {
            node.Bind(() => node.BoundsIn(node), (_, _) =>
            {
                if (_focusWanted && InitialFocus())
                {
                    _focusWanted = false;
                }
            });
        }

        OnCleanup(() => { if (_popupNode.Peek() == node) { _popupNode.Value = default; } });
        return _presence.Part(node);
    }

    /// <summary>A part placed along the side the popup landed on, across from the trigger's middle as far as it can be.</summary>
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
    /// A box over the window under the popup (shown while it is), the pointer passing through it when
    /// <paramref name="passThrough"/> says so. A nested popup's over the window is left out unless <paramref name="always"/>:
    /// the one under it already covers the window.
    /// </summary>
    public Node Backdrop(Node node, Func<bool>? passThrough = null, bool always = false)
    {
        _backdrop = node;
        node.Fixed().Left(0).Top(0).Right(0).Bottom(0);
        if (!Anchored)
        {
            node.Hidden(() => !_presence.Mounted || _parent is not null && !always);
        }
        else
        {
            node.Overlay(999).Hidden(() => !_presence.Mounted);
        }

        if (passThrough is not null)
        {
            node.PointerPassThrough(passThrough);
        }

        node.State(CoverMask, CoverStates);
        return node;
    }

    /// <summary>A box over the whole window that holds the surface of a popup over the window: to place it, and to scroll it when it is taller than the window.</summary>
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
        | (_dragging.Value ? NodeStates.Dragging | NodeStates.Instant : 0) | _presence.Status switch
        {
            TransitionStatus.Starting => NodeStates.Starting,
            TransitionStatus.Ending => NodeStates.Ending,
            _ => NodeStates.None,
        };

    /// <summary>A part that closes the popup when pressed: counted while it is in the popup (<see cref="CloseParts"/>).</summary>
    public Node Close(Node node)
    {
        node.OnClick(e => ClosePress(in e));
        using (UntrackScope())
        {
            _closeParts.Value++;
        }

        OnCleanup(() => _closeParts.Value--);
        return node;
    }

    /// <summary>The part whose text names the surface for assistive technology.</summary>
    public Node Title(Node node)
    {
        _title = node;
        if (_popupNode.Peek() is { IsAlive: true } popup)
        {
            popup.LabelledBy(node);
        }

        return node;
    }

    /// <summary>The part whose text describes the surface for assistive technology.</summary>
    public Node Description(Node node)
    {
        _description = node;
        if (_popupNode.Peek() is { IsAlive: true } popup)
        {
            popup.DescribedBy(node);
        }

        return node;
    }
}

/// <summary>
/// Popups that show one after another without waiting, as tooltips do: once one of the group has shown, moving to
/// another's trigger shows it at once, without its transition (<see cref="PopupInstant.Delay"/>), and closes the one
/// that was open, while one is open and for <see cref="Timeout"/> after the last closes.
/// </summary>
public class PopupGroup
{
    readonly Ticker _timer;
    Popup? _open;
    bool _warm;

    /// <summary>A group with nothing open yet. Make it where its popups are made: its timer belongs to the owner there.</summary>
    public PopupGroup() => _timer = Ticker(() => _warm = false);

    /// <summary>How long the pointer rests on a trigger before its popup shows, for triggers that don't say; null for the popup's.</summary>
    public TimeSpan? Delay { get; init; }

    /// <summary>How long after the pointer leaves a trigger its popup closes, for triggers that don't say; null for the popup's.</summary>
    public TimeSpan? CloseDelay { get; init; }

    /// <summary>How long after the group's last popup closes another still shows at once. 400 ms.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMilliseconds(400);

    /// <summary>Whether a popup of the group shows at once now.</summary>
    internal bool InstantPhase => _open is not null || _warm;

    internal void Opened(Popup store)
    {
        _timer.Stop();
        _warm = false;
        var was = _open;
        _open = store;
        if (was is not null && was != store)
        {
            was.CloseForGroup();
        }
    }

    internal void Closed(Popup store)
    {
        if (_open != store)
        {
            return;
        }

        _open = null;
        _warm = true;
        _timer.Start(Timeout);
    }
}
