using System.Diagnostics;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI;

/// <summary>Specifies why a popup opened, closed or moved without its usual transition.</summary>
/// <remarks>
/// Its parts hold <see cref="NodeStates.Instant"/> while it is anything but <see cref="None"/>, so their styles can
/// leave transitions off.
/// </remarks>
public enum PopupInstant : byte
{
    /// <summary>Specifies an ordinary open or close: transitions play.</summary>
    None,
    /// <summary>
    /// Specifies a tooltip opened at once because one in its group had just shown, or closed because another in its
    /// group opened.
    /// </summary>
    Delay,
    /// <summary>
    /// Specifies a popup opened because its trigger took focus from the keyboard, or a popover closed as focus left it.
    /// </summary>
    Focus,
    /// <summary>Specifies a popup dismissed by Escape or by a press on its trigger.</summary>
    Dismiss,
    /// <summary>Specifies a popover opened or closed from the keyboard: Enter or Space on its trigger.</summary>
    Click,
    /// <summary>
    /// Specifies a menu of a menubar opened or closed as another of the bar's took its place, or as focus moved between
    /// them.
    /// </summary>
    /// <remarks>The bar's menus swap without playing their transitions.</remarks>
    Group,
}

/// <summary>
/// Represents where a popup's positioner goes against its trigger: the side and alignment it asks for, the gaps, and
/// what it does when the window has no room there.
/// </summary>
/// <remarks>
/// <see cref="Anchoring"/> does the placing. Make one with <c>new()</c>, so that its defaults apply:
/// <c>new PositionerOptions { Side = Side.Right, SideOffset = 8 }</c>.
/// </remarks>
public record struct PositionerOptions()
{
    /// <summary>Gets or initializes the side of the trigger to go on.</summary>
    /// <value>The side, or <see langword="null"/> for the popup's own default: top for a tooltip, bottom
    /// otherwise.</value>
    public Side? Side { get; init; }

    /// <summary>Gets or initializes where along that side the popup goes.</summary>
    /// <value>The alignment, or <see langword="null"/> for the popup's own default: the start for a submenu, else
    /// centred.</value>
    public Alignment? Align { get; init; }

    /// <summary>Gets or initializes the gap between trigger and popup.</summary>
    /// <value>The gap, in logical pixels.</value>
    public float SideOffset { get; init; }

    /// <summary>Gets or initializes the shift along the side.</summary>
    /// <value>The shift, in logical pixels: toward the end for <see cref="Alignment.Start"/> and centre, toward the
    /// start for end.</value>
    public float AlignOffset { get; init; }

    /// <summary>Gets or initializes a function that works out the gap from the sizes and the side chosen.</summary>
    /// <value>The function, or <see langword="null"/> for none. It wins over <see cref="SideOffset"/>.</value>
    public OffsetFunction? SideOffsetBy { get; init; }

    /// <summary>Gets or initializes a function that works out the shift from the sizes and the side chosen.</summary>
    /// <value>The function, or <see langword="null"/> for none. It wins over <see cref="AlignOffset"/>.</value>
    public OffsetFunction? AlignOffsetBy { get; init; }

    /// <summary>Gets or initializes how far from the window's edges the popup keeps.</summary>
    /// <value>The padding on each side; 5 logical pixels by default.</value>
    public Edges CollisionPadding { get; init; } = Edges.All(5);

    /// <summary>
    /// Gets or initializes what the popup does when its side or alignment doesn't fit: flip, shift or nothing.
    /// </summary>
    /// <value>The avoidance, or <see langword="null"/> for the popup's own default: flipping both for most, and for a
    /// menu flipping its side and sliding along it.</value>
    public CollisionAvoidance? CollisionAvoidance { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether the popup stays in the window when it is shifted, even once its
    /// trigger has scrolled away.
    /// </summary>
    /// <value><see langword="true"/> to keep it in the window; otherwise, <see langword="false"/>.</value>
    public bool Sticky { get; init; }

    /// <summary>Gets or initializes how close the arrow may come to the popup's corners.</summary>
    /// <value>The padding, in logical pixels; 5 by default.</value>
    public float ArrowPadding { get; init; } = 5;

    /// <summary>
    /// Gets or initializes a value indicating whether the popup follows the trigger as views scroll and layouts move
    /// it.
    /// </summary>
    /// <value><see langword="true"/>, the default, to follow it; <see langword="false"/> to stay where it opened until
    /// its own size or the window's changes.</value>
    public bool TrackAnchor { get; init; } = true;

    /// <summary>Gets or initializes the popup's draw order among overlays.</summary>
    /// <value>The layer: higher above lower, then in tree order; 1000 by default.</value>
    public int Layer { get; init; } = 1000;
}

/// <summary>Specifies how a dialog or popover holds its window while it is open.</summary>
public enum PopupModal : byte
{
    /// <summary>
    /// Specifies no hold: the rest of the window works as usual, and focus moving out of a dialog closes it.
    /// </summary>
    None,
    /// <summary>
    /// Specifies that Tab keeps to the popup and assistive technology finds only it, but the pointer still reaches the
    /// rest of the window: a press there closes it.
    /// </summary>
    TrapFocus,
    /// <summary>
    /// Specifies that Tab keeps to the popup, assistive technology finds only it, and the pointer reaches nothing else:
    /// the views behind don't scroll, and a press outside it lands on its backdrop.
    /// </summary>
    Modal,
}

/// <summary>
/// Represents the rule by which a popup decides, as it opens or closes, whether to do so without its transition
/// (<see cref="Popup.Instant"/>).
/// </summary>
/// <param name="open"><see langword="true"/> if the popup is opening; <see langword="false"/> if it is closing.</param>
/// <param name="details">Why it is opening or closing.</param>
/// <param name="now">The instant it has now.</param>
/// <returns>The instant it opens or closes with; <see cref="PopupInstant.None"/> to play its transitions.</returns>
/// <remarks><see cref="PopupInstants"/> has the usual rules.</remarks>
public delegate PopupInstant PopupInstantRule(bool open, in ChangeDetails details, PopupInstant now);

/// <summary>Provides the usual rules for when a popup opens or closes without its transition.</summary>
public static class PopupInstants
{
    /// <summary>Represents the rule of a popup whose transitions always play, such as a dialog.</summary>
    public static readonly PopupInstantRule Never = static (bool _, in ChangeDetails _, PopupInstant _) => PopupInstant.None;

    /// <summary>Represents the rule of a hint, such as a tooltip or a preview card.</summary>
    /// <remarks>
    /// Opened by keyboard focus, or closed by a press or Escape, it skips its transition; a hover plays it; anything
    /// else keeps the instant it has, unless that came from its group.
    /// </remarks>
    public static readonly PopupInstantRule Hint = static (bool open, in ChangeDetails d, PopupInstant now) => d.Reason switch
    {
        ChangeReason.TriggerFocus when open => PopupInstant.Focus,
        ChangeReason.TriggerPress or ChangeReason.EscapeKey when !open => PopupInstant.Dismiss,
        ChangeReason.TriggerHover => PopupInstant.None,
        _ => now == PopupInstant.Delay ? PopupInstant.None : now,
    };

    /// <summary>Represents the rule of something pressed open, such as a popover; the default.</summary>
    /// <remarks>
    /// Enter or Space on its trigger, Escape and focus leaving skip the transition; the pointer plays it.
    /// </remarks>
    public static readonly PopupInstantRule Press = static (bool open, in ChangeDetails d, PopupInstant _) => d.Reason switch
    {
        ChangeReason.TriggerPress when d.Pointer == PointerKind.Keyboard => PopupInstant.Click,
        ChangeReason.EscapeKey when !open => PopupInstant.Dismiss,
        ChangeReason.FocusOut => PopupInstant.Focus,
        _ => PopupInstant.None,
    };

    /// <summary>
    /// Represents the rule of a menu: opened or chosen from the keyboard, or closed by Escape or from code, it skips
    /// its transition.
    /// </summary>
    public static readonly PopupInstantRule Menu = static (bool open, in ChangeDetails d, PopupInstant _) => d.Reason switch
    {
        ChangeReason.TriggerPress or ChangeReason.ItemPress when d.Pointer == PointerKind.Keyboard => PopupInstant.Click,
        ChangeReason.EscapeKey or ChangeReason.None when !open => PopupInstant.Dismiss,
        _ => PopupInstant.None,
    };

    /// <summary>
    /// Represents the rule of a menu of a bar: as <see cref="Menu"/>, and swapping with the bar's other menus, as the
    /// pointer or the keyboard moves along the bar, it skips its transition.
    /// </summary>
    public static readonly PopupInstantRule MenuInBar = static (bool open, in ChangeDetails d, PopupInstant now) =>
        d.Reason is ChangeReason.TriggerFocus or ChangeReason.FocusOut or ChangeReason.TriggerHover
            or ChangeReason.ListNavigation or ChangeReason.SiblingOpen
            ? PopupInstant.Group : Menu(open, in d, now);
}

/// <summary>Specifies which closings of a popup that took focus give focus back to its trigger.</summary>
public enum PopupFocusReturn : byte
{
    /// <summary>
    /// Specifies any closing but of one the pointer opened, which never took focus, or by focus leaving, which went
    /// where it was going.
    /// </summary>
    UnlessOpenedByHover,
    /// <summary>
    /// Specifies any closing but by a press elsewhere, a cancelled open or another popup taking its place, which leave
    /// focus where the pointer put it, or by focus leaving.
    /// </summary>
    /// <remarks>A menu uses it: one hover opened may still have taken focus by the keys.</remarks>
    UnlessClosedByPointer,
}

/// <summary>
/// Represents one trigger of a <see cref="Popup"/>, made by <see cref="Popup.AddTrigger"/>: its node, and how it opens
/// the popup.
/// </summary>
public sealed class PopupTrigger
{
    internal PopupTrigger(Node node) => Node = node;

    /// <summary>Gets the trigger's node.</summary>
    /// <value>The node.</value>
    public Node Node { get; }

    /// <summary>Gets or sets whether the trigger opens nothing now.</summary>
    /// <value>A function read when the trigger would open the popup, or <see langword="null"/> for a trigger that is
    /// never disabled.</value>
    public Func<bool>? Disabled { get; set; }

    /// <summary>Gets or sets how long the pointer rests on the trigger before the popup opens.</summary>
    /// <value>The delay, or <see langword="null"/> for the group's, else the popup's.</value>
    public TimeSpan? Delay { get; set; }

    /// <summary>Gets or sets how long after the pointer leaves the trigger the popup closes.</summary>
    /// <value>The delay, or <see langword="null"/> for the group's, else the popup's.</value>
    public TimeSpan? CloseDelay { get; set; }

    /// <summary>Gets or sets a value indicating whether the pointer resting on the trigger opens the popup.</summary>
    /// <value><see langword="true"/> if hover opens it; otherwise, <see langword="false"/>, the default.</value>
    public bool OpensOnHover { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a press on the trigger closes the popup open on it, and keeps one about
    /// to open from opening, as a tooltip's does.
    /// </summary>
    /// <value><see langword="true"/> if a press closes the popup; otherwise, <see langword="false"/>.</value>
    public bool ClosesOnPress { get; set; }

    /// <summary>Gets a value indicating whether the trigger opens nothing now, read without subscribing.</summary>
    /// <value><see langword="true"/> if <see cref="Disabled"/> says so; otherwise, <see langword="false"/>.</value>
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
public sealed class Popup : IFreeWatcher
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
    readonly Presence _presence;
    readonly List<PopupTrigger> _triggers = new();
    readonly Ticker _openTimer, _closeTimer, _intentTimer, _stickTimer;
    bool _focusWanted;
    Node _positioner, _arrow, _title, _description, _host, _backdrop, _viewport;
    Node _focusBefore;

    static readonly Context<Popup?> ParentDialog = new(null);
    Popup? _parent, _nestedFrom;
    readonly Signal<int> _nested = Signal(0);
    readonly Signal<int> _closeParts = Signal(0);
    readonly Signal<bool> _dragging = Signal(false);
    bool _childDown;

    PopupTrigger? _hovered, _seen, _pending, _focused, _focusBlock;
    ChangeReason _pendingReason;
    bool _overPopup, _popupSeen, _moveBlocked, _outsideDown, _stick = true;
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
        _presence = new Presence(() => Open) { Completed = Done };
        _openTimer = Ticker(OpenTick);
        _closeTimer = Ticker(CloseTick);
        _intentTimer = Ticker(PolygonClose);
        _stickTimer = Ticker(() => _stick = false);
    }

    /// <summary>Gets or sets whether the popup stays closed now.</summary>
    /// <value>A function read as a signal, or <see langword="null"/> for a popup that is never disabled. The popup
    /// closes if it turns <see langword="true"/> while it is open.</value>
    public Func<bool>? Disabled { get; set; }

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

    /// <summary>Gets or sets a value indicating whether a popup hover opened closes as the pointer leaves.</summary>
    /// <value><see langword="true"/>, the default, to close it; <see langword="false"/> to keep it, as a menubar's
    /// menus do.</value>
    public bool HoverCloses { get; set; } = true;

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
    /// <value>The node, or <see langword="default"/> for none.</value>
    public Node FocusBefore => _focusBefore;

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

    NodeStates PartStates() => (Open ? NodeStates.Open : 0) | (_instant.Value != PopupInstant.None || _dragging.Value ? NodeStates.Instant : 0);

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

    void IFreeWatcher.Freed(Node node)
    {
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

            var openedBy = _reason.Value;
            _openTimer.Stop();
            _closeTimer.Stop();
            _polygon = false;
            using (BatchScope())
            {
                _reason.Value = ChangeReason.Disabled;
                _open.Value = false;
            }
            ReturnFocus(openedBy, in d);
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

    /// <summary>Closes the popup from code, as the app's own action.</summary>
    public void Hide() => Request(false, new ChangeDetails(ChangeReason.ImperativeAction));

    /// <summary>Opens the popup from code on <paramref name="trigger"/>.</summary>
    /// <param name="trigger">One of its triggers, or <see langword="default"/> for none.</param>
    public void Show(Node trigger)
    {
        if (trigger != default && Find(trigger) is null)
        {
            throw new ArgumentException("Iodine: Not a trigger of this popup.", nameof(trigger));
        }

        Request(true, new ChangeDetails(ChangeReason.ImperativeAction, trigger: trigger));
    }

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

    /// <summary>Makes <paramref name="node"/> a trigger of the popup.</summary>
    /// <param name="node">The trigger's node.</param>
    /// <returns>The trigger, whose settings say how it opens the popup: on hover, on keyboard focus.</returns>
    /// <remarks>
    /// The node holds <see cref="NodeStates.Open"/> while the popup is open on it, and a press on it calls
    /// <see cref="Press"/>.
    /// </remarks>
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

    TimeSpan CloseDelay(PopupTrigger t) => _pointer == PointerKind.Touch ? TimeSpan.Zero
        : t.CloseDelay ?? Group?.CloseDelay ?? HoverCloseDelay;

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

    /// <summary>Gives the popup what the pointer does anywhere in the window, as the portal hears it.</summary>
    /// <param name="e">The pointer event.</param>
    /// <remarks>
    /// Another node that hears for the popup calls this when the popup has no portal of its own, such as a navigation
    /// menu's viewport in place.
    /// </remarks>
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
        if (!OpenNow || ActiveNow != t || !HoverOpened || !HoverCloses && !CorridorTarget.IsAlive)
        {
            return false;
        }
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
            return;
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
            _outsideDown = e.Button == MouseButton.Left;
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
        if (!to.IsAlive)
        {
            return;
        }

        if (_positioner.IsAlive && _positioner.Contains(to))
        {
            return;
        }

        if (next is not null && !next.IsDisabled)
        {
            return;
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
            return;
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

    void FocusOut(Node to)
    {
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
            return;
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

    Node Holder => Anchored ? _positioner : _host;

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

    void ReturnFocus(ChangeReason openedBy, in ChangeDetails closed)
    {
        _focusWanted = false;
        if (!TakesFocus || closed.Reason is ChangeReason.FocusOut or ChangeReason.TriggerHover)
        {
            return;
        }

        if (FocusReturn == PopupFocusReturn.UnlessClosedByPointer)
        {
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
            if (!CanTakeFocus(to) && FocusBackToPrevious)
            {
                to = _focusBefore;
            }
        }
        _focusBefore = default;
        if (!CanTakeFocus(to))
        {
            to = FocusAfterTriggerGone();
        }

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

    static bool CanTakeFocus(Node n) => n.IsAlive && n.Store.InWindow(n.Id) && n.Store.CanFocus(n.Id);

    /// <summary>
    /// Where focus goes when the node it would return to is gone or can't take it: the node that had focus most
    /// recently and still can, outside the popup, else the popup's nearest ancestor that can.
    /// </summary>
    Node FocusAfterTriggerGone()
    {
        var holder = Holder;
        var near = holder.IsAlive ? holder : _host;
        if (!near.IsAlive)
        {
            return default;
        }

        var recent = near.Store.RecentFocusIn(near.Id, holder);
        if (recent.IsAlive)
        {
            return recent;
        }

        for (var n = near.Parent; n.IsAlive; n = n.Parent)
        {
            if (n.Store.CanFocus(n.Id))
            {
                return n;
            }
        }

        return default;
    }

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
            return;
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
        if ((side == Side.Top && y >= refRect.Bottom - 1) || (side == Side.Bottom && y <= refRect.Y + 1)
            || (side == Side.Left && x >= refRect.Right - 1) || (side == Side.Right && x <= refRect.X + 1))
        {
            PolygonClose();
            return;
        }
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

    /// <summary>
    /// Handles a press on trigger <paramref name="t"/>: opens the popup on it, moves it there from another trigger,
    /// closes it, or keeps one the pointer just opened open (<see cref="PatientClick"/>).
    /// </summary>
    /// <param name="t">The trigger pressed.</param>
    /// <param name="click">The press.</param>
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
            Request(true, ref d, again: true);
        }
        else
        {
            Request(false, ref d);
        }
    }

    /// <summary>Handles a press on a close part: closes the popup, naming the trigger it was open on.</summary>
    /// <param name="click">The press.</param>
    public void ClosePress(in ClickEvent click)
    {
        var d = new ChangeDetails(ChangeReason.ClosePress, click.Pointer, click.Modifiers, ActiveNow?.Node ?? default);
        if (OpenNow)
        {
            Request(false, ref d);
        }
        else
        {
            OnChange?.Invoke(false, ref d);
        }
    }

    /// <summary>Makes the node that holds the popup's parts.</summary>
    /// <param name="build">Builds the parts, while the popup shows or closes.</param>
    /// <param name="keepMounted"><see langword="true"/> to build them once and keep them, hidden while closed.</param>
    /// <returns>The portal's node.</returns>
    /// <remarks>
    /// It takes no space where it is: put it just after the trigger, so that Tab goes from the trigger into the popup
    /// and a screen reader finds it there. It hears the window's input for the popup.
    /// </remarks>
    public Node Portal(Func<Node> build, bool keepMounted = false)
    {
        var host = Div().Fixed();
        _host = host;
        host.OnWindowPointer(Pointer).OnWindowKeyDown(Key).OnWindowFocus(Focus);
        if (Disabled is not null)
        {
            Effect(FollowDisabled);
        }

        if (!Anchored)
        {
            _parent = ParentDialog.Value;
            if (_parent is { } parent)
            {
                Effect(() => parent.NestedOpened(this, Open ? 1 + _nested.Value : 0));
            }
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
    /// Builds the popup's content now, if it isn't built, and keeps it from then on, hidden while closed, as
    /// <c>keepMounted</c> does.
    /// </summary>
    /// <remarks>
    /// A select does this as its trigger takes focus, so that typing on the closed trigger finds the options' labels.
    /// </remarks>
    public void KeepMounted() => _kept.Value = true;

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

    /// <summary>Gets a value indicating whether the popup was built inside another dialog's popup.</summary>
    /// <value><see langword="true"/> if it is nested; otherwise, <see langword="false"/>.</value>
    public bool Nested => _parent is not null;

    /// <summary>Gets how many dialogs are open under the popup, one opened from the next.</summary>
    /// <value>The number of dialogs open. Reading it inside a computation subscribes the computation.</value>
    public int NestedOpen => _nested.Value;

    NodeStates NestStates() => (_parent is not null ? NodeStates.Nested : 0) | (_nested.Value > 0 ? NodeStates.NestedOpen : 0);

    /// <summary>Makes <paramref name="node"/> the box placed beside the trigger, holding the surface.</summary>
    /// <param name="node">The positioner's node.</param>
    /// <param name="options">Where it goes against the trigger, or <see langword="null"/> for the popup's
    /// defaults.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It is fixed against the window, drawn above everything, and placed by <see cref="Anchoring"/> as
    /// <paramref name="options"/> say, again in the same frame whenever the trigger moves or its own size changes.
    /// </remarks>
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
                return (_placement.Peek(), _anchor.Peek());
            }

            anchor = trigger.WindowBounds();
        }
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

    /// <summary>Makes <paramref name="node"/> the popup's own box, what it shows.</summary>
    /// <param name="node">The surface's node.</param>
    /// <param name="role">The role said to assistive technology, or <see cref="Role.Unknown"/> for none.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It is named by its <see cref="Title"/>, takes focus without being a Tab stop, holds
    /// <see cref="NodeStates.Starting"/> and <see cref="NodeStates.Ending"/> as it opens and closes, and leaves the
    /// tree once its transitions have run.
    /// </remarks>
    public Node Surface(Node node, Role role) => MakeSurface(node, role, states: true);

    /// <summary>
    /// Makes <paramref name="node"/> the popup's one positioned box: placed beside the trigger as
    /// <see cref="Positioner"/> places it, and what the popup shows, as <see cref="Surface(Node, Role)"/> is.
    /// </summary>
    /// <param name="node">The popover's node.</param>
    /// <param name="role">The role said to assistive technology, or <see cref="Role.Unknown"/> for none.</param>
    /// <param name="options">Where it goes against the trigger, or <see langword="null"/> for the popup's
    /// defaults.</param>
    /// <returns>The node.</returns>
    /// <remarks>Put it in the <see cref="Portal"/>: a picker's or a menu's popup needs no other box.</remarks>
    public Node Popover(Node node, Role role, PositionerOptions? options = null)
    {
        Positioner(node, options);
        return MakeSurface(node, role, states: false);
    }

    Node MakeSurface(Node node, Role role, bool states)
    {
        _popupNode.Value = node;
        node.Store.Watch(node, this);
        node.Focusable().TabStop(false);
        if (role != Role.Unknown)
        {
            node.Role(role);
        }

        if (states)
        {
            node.State(NodeStates.Open | NodeStates.Instant, PartStates);
        }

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
                    _focusWanted = true;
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

    /// <summary>
    /// Makes <paramref name="node"/> a part placed along the side the popup landed on, across from the trigger's middle
    /// as far as it can be.
    /// </summary>
    /// <param name="node">The arrow's node.</param>
    /// <returns>The node.</returns>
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
    /// Makes <paramref name="node"/> a box over the window under the popup, shown while the popup is.
    /// </summary>
    /// <param name="node">The backdrop's node.</param>
    /// <param name="passThrough">Computes whether the pointer passes through it, or <see langword="null"/> for
    /// never.</param>
    /// <param name="always"><see langword="true"/> to draw a nested popup's backdrop over the window too; by default it
    /// is left out, as the one under it already covers the window.</param>
    /// <returns>The node.</returns>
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

    /// <summary>
    /// Makes <paramref name="node"/> a box over the whole window that holds the surface of a popup over the window, to
    /// place it, and to scroll it when it is taller than the window.
    /// </summary>
    /// <param name="node">The viewport's node.</param>
    /// <returns>The node.</returns>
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

    /// <summary>Makes <paramref name="node"/> a part that closes the popup when pressed.</summary>
    /// <param name="node">The close part's node.</param>
    /// <returns>The node.</returns>
    /// <remarks>It is counted in <see cref="CloseParts"/> while it is in the popup.</remarks>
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

    /// <summary>Makes <paramref name="node"/> the part whose text names the surface for assistive technology.</summary>
    /// <param name="node">The title's node.</param>
    /// <returns>The node.</returns>
    public Node Title(Node node)
    {
        _title = node;
        if (_popupNode.Peek() is { IsAlive: true } popup)
        {
            popup.LabelledBy(node);
        }

        return node;
    }

    /// <summary>
    /// Makes <paramref name="node"/> the part whose text describes the surface for assistive technology.
    /// </summary>
    /// <param name="node">The description's node.</param>
    /// <returns>The node.</returns>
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

/// <summary>Represents popups that show one after another without waiting, as tooltips do.</summary>
/// <remarks>
/// Once one of the group has shown, moving to another's trigger shows it at once, without its transition
/// (<see cref="PopupInstant.Delay"/>), and closes the one that was open, while one is open and for
/// <see cref="Timeout"/> after the last closes.
/// </remarks>
public class PopupGroup
{
    readonly Ticker _timer;
    Popup? _open;
    bool _warm;

    /// <summary>Initializes a new instance of the <see cref="PopupGroup"/> class.</summary>
    /// <remarks>
    /// The group starts with nothing open. Make it where its popups are made: its timer belongs to the owner there.
    /// </remarks>
    public PopupGroup() => _timer = Ticker(() => _warm = false);

    /// <summary>
    /// Gets or initializes how long the pointer rests on a trigger before its popup shows, for triggers that don't say.
    /// </summary>
    /// <value>The delay, or <see langword="null"/> for the popup's.</value>
    public TimeSpan? Delay { get; init; }

    /// <summary>
    /// Gets or initializes how long after the pointer leaves a trigger its popup closes, for triggers that don't say.
    /// </summary>
    /// <value>The delay, or <see langword="null"/> for the popup's.</value>
    public TimeSpan? CloseDelay { get; init; }

    /// <summary>Gets or initializes how long after the group's last popup closes another still shows at once.</summary>
    /// <value>The time; 400 milliseconds by default.</value>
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
