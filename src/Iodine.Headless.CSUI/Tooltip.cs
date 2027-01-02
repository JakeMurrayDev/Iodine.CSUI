using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A hint beside a control: it shows once the pointer rests on a trigger (the platform's tooltip delay) or the trigger
/// takes focus from the keyboard, and closes as the pointer leaves, focus leaves, on Escape, on a press outside or on the
/// trigger.
/// <code>
/// var tip = new Tooltip();
/// Div().Children(
///     tip.Trigger(Div().OnClick(_ => Save()).Label("Save").Child(Icon(Icons.Save))),
///     tip.Portal(() => tip.Positioner(Div(), new() { SideOffset = 6 }).Child(
///         tip.Popup(Div().P(6).Rounded(4).Bg(t => t.Text).Child(Text("Save (⌘S)"))))));
/// </code>
/// </summary>
/// <remarks>
/// <para>Touch never opens it, and it never moves focus, so put nothing in it that a person must reach: give the trigger
/// a name that says the same (<see cref="NodeExtensions.Label(Node, Func{string})"/>), and use a <see cref="Popover"/> for
/// content to act on.</para>
/// <para>The popup is built while open (and while its exit transition runs) into a <see cref="Portal"/>, placed in the
/// tree after its trigger; the <see cref="Positioner"/> holds it beside the trigger, flipping and shifting to stay in the
/// window. The pointer may cross from trigger to popup, unless <see cref="HoverablePopup"/> is off.</para>
/// </remarks>
public sealed class Tooltip
{
    readonly Popup _store;
    Signal<ActivationDirection>? _direction;
    PopupViewport? _viewport;

    /// <summary>Initializes a new instance of the <see cref="Tooltip"/> class.</summary>
    /// <param name="open">Whether the tooltip starts open.</param>
    /// <remarks>The tooltip keeps its own state.</remarks>
    public Tooltip(bool open = false) : this(Signal(open)) { }

    /// <summary>Initializes a new instance of the <see cref="Tooltip"/> class.</summary>
    /// <param name="open">The signal that holds whether the tooltip is open; the tooltip reads and sets it.</param>
    public Tooltip(Signal<bool> open) => _store = new Popup(open)
    {
        DefaultSide = Side.Top,
        OpensOnFocus = true,
        Instants = PopupInstants.Hint,
        ClosesWhenAnchorHidden = true,
        HoverDelay = PlatformConventions.Current.TooltipDelay,
    };

    /// <summary>Gets or initializes the group the tooltip shows at once with.</summary>
    /// <value>The group, or <see langword="null"/> for none.</value>
    /// <remarks>See <see cref="TooltipGroup"/>.</remarks>
    public TooltipGroup? Group { get => (TooltipGroup?)_store.Group; init => _store.Group = value; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the tooltip is off.</summary>
    /// <value>A function returning <see langword="true"/> while the tooltip is off, or <see langword="null"/> if it never is.</value>
    /// <remarks>While off, it reads as closed, closes if open, and its triggers don't open it.</remarks>
    public Func<bool>? Disabled { get => _store.Disabled; init => _store.Disabled = value; }

    /// <summary>Gets or initializes a value indicating whether the pointer may leave the trigger for the popup and stay on it.</summary>
    /// <value>
    /// <see langword="true"/> if the popup stays open while the pointer crosses the corridor between them; otherwise,
    /// <see langword="false"/>. The default is <see langword="true"/>.
    /// </value>
    /// <remarks>Off, leaving the trigger closes the tooltip, and the popup lets the pointer through.</remarks>
    public bool HoverablePopup { get => _store.Hoverable; init => _store.Hoverable = value; }

    /// <summary>Gets or initializes along which axes the tooltip follows the pointer over its trigger.</summary>
    /// <value>The axes; <see cref="CursorAxis.None"/>, the default, to sit against the whole trigger.</value>
    /// <remarks>
    /// It shows where the pointer rested and follows it while open, until the pointer is on the popup; opened from the
    /// keyboard it sits against the whole trigger. Following <see cref="CursorAxis.Both"/>, the pointer can't reach the
    /// popup. See <see cref="Popup.TrackCursor"/>.
    /// </remarks>
    public CursorAxis TrackCursorAxis { get => _store.TrackCursor; init => _store.TrackCursor = value; }

    /// <summary>Gets or initializes the handler asked before the tooltip opens or closes, with why.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>Canceling the details keeps the tooltip as it is.</remarks>
    public ChangeHandler<bool>? OnChange { get => _store.OnChange; init => _store.OnChange = value; }

    /// <summary>Gets or initializes the handler called once the tooltip has finished opening or closing, its transitions done.</summary>
    /// <value>The handler, given whether the tooltip opened, or <see langword="null"/> for none.</value>
    public Action<bool>? OnChangeComplete { get => _store.Completed; init => _store.Completed = value; }

    /// <summary>Gets a value indicating whether the tooltip is open, read as a signal.</summary>
    /// <value><see langword="true"/> if the tooltip is open; otherwise, <see langword="false"/>.</value>
    public bool Open => _store.Open;

    /// <summary>Gets the trigger the tooltip is open on, or was last open on while it closes, read as a signal.</summary>
    /// <value>The trigger, or <c>default</c> if it was opened without one.</value>
    public Node ActiveTrigger => _store.ActiveTrigger;

    /// <summary>Gets where the popup is in opening or closing, read as a signal.</summary>
    /// <value>The popup's transition status.</value>
    public TransitionStatus Status => _store.Status;

    /// <summary>Gets why the tooltip opened or closed without its transition, if it did, read as a signal.</summary>
    /// <value>Why the transition was skipped, or <see cref="PopupInstant.None"/> if it wasn't.</value>
    public PopupInstant Instant => _store.Instant;

    /// <summary>Gets what last opened or closed the tooltip, read as a signal.</summary>
    /// <value>The reason for the last change.</value>
    public ChangeReason Reason => _store.Reason;

    /// <summary>Gets where the tooltip was placed, read as a signal.</summary>
    /// <value>The side and alignment it took, the room it has, its arrow and its transform origin.</value>
    public AnchorPlacement Placement => _store.Placement;

    /// <summary>Gets its trigger's box in the window, as last placed against, read as a signal.</summary>
    /// <value>The trigger's box in window coordinates.</value>
    public Bounds AnchorBounds => _store.AnchorBox;

    /// <summary>Makes a node a trigger: resting the pointer on it shows the tooltip, and keyboard focus shows it at once.</summary>
    /// <param name="node">The trigger.</param>
    /// <param name="delay">How long the pointer rests before the tooltip shows, or <see langword="null"/> for the group's, else the platform's tooltip delay.</param>
    /// <param name="closeDelay">How long after the pointer leaves the tooltip closes, or <see langword="null"/> for the group's, else at once.</param>
    /// <param name="closeOnClick">Whether a press on the trigger, or Enter or Space while it has focus, closes the tooltip, or stops it showing.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the trigger opens nothing, or <see langword="null"/> for the tooltip's <see cref="Disabled"/>.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The trigger holds <see cref="NodeStates.Open"/> while the tooltip is open on it. Nothing else about it changes: it
    /// keeps its role, and gets no relationship to the popup.
    /// </remarks>
    public Node Trigger(Node node, TimeSpan? delay = null, TimeSpan? closeDelay = null, bool closeOnClick = true,
        Func<bool>? disabled = null)
    {
        var t = _store.AddTrigger(node);
        t.Delay = delay;
        t.CloseDelay = closeDelay;
        t.OpensOnHover = true;
        t.ClosesOnPress = closeOnClick;
        t.Disabled = disabled ?? Disabled;
        return node;
    }

    /// <summary>Makes the node where the popup lives in the tree: it takes no space and holds what a function builds while the tooltip is open or closing.</summary>
    /// <param name="build">The function that builds the tooltip's content.</param>
    /// <param name="keepMounted">Whether the content is built once and hidden while closed.</param>
    /// <returns>The portal node.</returns>
    /// <remarks>Place it just after the trigger.</remarks>
    public Node Portal(Func<Node> build, bool keepMounted = false) => _store.Portal(build, keepMounted);

    /// <summary>Makes a node the box placed beside the trigger, kept in the window and drawn above everything.</summary>
    /// <param name="node">The positioner.</param>
    /// <param name="options">Where to place it, or <see langword="null"/> for above the trigger.</param>
    /// <returns>The node.</returns>
    /// <remarks>It holds <see cref="NodeStates.Open"/> and <see cref="NodeStates.Instant"/>.</remarks>
    public Node Positioner(Node node, PositionerOptions? options = null) => _store.Positioner(node, options);

    /// <summary>Makes a node the tooltip's surface.</summary>
    /// <param name="node">The popup.</param>
    /// <returns>The node.</returns>
    /// <remarks>It holds Open, Instant, and Starting and Ending as it opens and closes, and it leaves the tree once its transitions end.</remarks>
    public Node Popup(Node node)
    {
        _viewport?.Popup(node);
        return _store.Surface(node, Role.Unknown);
    }


    /// <summary>
    /// Makes a node the box the tooltip's content shows in, built by <paramref name="content"/> for the trigger it is open
    /// on.
    /// </summary>
    /// <param name="node">The viewport.</param>
    /// <param name="content">Builds the content shown for a trigger, given the trigger.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// <para>Build it inside the popup's node, as the argument of <see cref="Popup"/>. Moving to another trigger while
    /// it shows, the content built for the last one stays, laid over the new one where it was, inert, with
    /// <see cref="NodeStates.Ending"/>, until its transitions have run; the new one holds <see cref="NodeStates.Starting"/>
    /// for its first frame. The popup is held at the size it had, then given the new content's, so a transition on its
    /// width and height moves between them (a width or height of its own is left alone), and the positioner takes the
    /// new size at once, keeping the popup to its edge nearest the trigger. <see cref="ActivationDirection"/> says which
    /// way the new trigger lies.</para>
    /// <para>Opened afresh, the content is built for its trigger with none of that.</para>
    /// </remarks>
    public Node Viewport(Node node, Func<Node, Node> content)
    {
        var viewport = PopupViewport.Make(_store, _direction ??= Signal(ActivationDirection.None), node, content);
        _viewport = viewport;
        OnCleanup(() => { if (_viewport == viewport) { _viewport = null; } });
        return node;
    }

    /// <summary>Gets which way the trigger the tooltip last moved to lies from the one it left, read as a signal.</summary>
    /// <value>
    /// <see cref="ActivationDirection.Left"/> or <see cref="ActivationDirection.Right"/> when their centers are more than
    /// 5 pixels apart across, otherwise <see cref="ActivationDirection.Up"/> or <see cref="ActivationDirection.Down"/>
    /// when more than 5 apart down; <see cref="ActivationDirection.None"/> when it opened afresh, or without a
    /// <see cref="Viewport"/>.
    /// </value>
    public ActivationDirection ActivationDirection => _direction?.Value ?? ActivationDirection.None;

    /// <summary>Makes a node an arrow pointing at the trigger, placed along the popup's edge facing it.</summary>
    /// <param name="node">The arrow.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Set how far it sticks out on the other axis by <see cref="AnchorPlacement.PhysicalSide"/>. It is hidden from
    /// assistive technology.
    /// </remarks>
    public Node Arrow(Node node) => _store.Arrow(node);

    /// <summary>Shows the tooltip from code, beside any node.</summary>
    /// <param name="trigger">The node to show it on: one of its triggers, or any other.</param>
    public void Show(Node trigger = default) => _store.Show(trigger);

    /// <summary>Closes the tooltip from code.</summary>
    public void Hide() => _store.Hide();
}

/// <summary>
/// Tooltips that show one after another without waiting. Give the same group to the tooltips of a toolbar:
/// <c>new Tooltip { Group = toolbarTips }</c>.
/// </summary>
/// <remarks>
/// Once one of the group has shown, moving to another's trigger shows it at once, without its transition, while one is
/// open and for <see cref="PopupGroup.Timeout"/> after the last closes.
/// </remarks>
public sealed class TooltipGroup : PopupGroup
{
    /// <summary>Initializes a new instance of the <see cref="TooltipGroup"/> class.</summary>
    /// <remarks>Make it where its tooltips are made: its timer belongs to the owner there.</remarks>
    public TooltipGroup()
    {
    }
}
