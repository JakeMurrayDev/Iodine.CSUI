using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A preview of what a link leads to, shown as the pointer rests on the link (600 ms) or the link takes focus from the
/// keyboard, and closed 300 ms after the pointer leaves link and card, on Escape, or a press outside.
/// <code>
/// var card = new PreviewCard();
/// Div().Children(
///     card.Trigger(Text("@iodine").Role(Role.Link).OnClick(_ => Open(url))),
///     card.Portal(() => card.Positioner(Div(), new() { SideOffset = 8 }).Child(
///         card.Popup(Div().P(12).W(260).Child(Text("A GPU-drawn UI framework for .NET."))))));
/// </code>
/// </summary>
/// <remarks>
/// The pointer may cross onto the card and stay. A link broken over lines has the card beside the line the pointer rested
/// on (<see cref="Popup.AnchorToLine"/>). Presses on the link are its own: the card neither opens nor closes on
/// them. It never moves focus, and gets no relationship to the link, so anything in it must be reachable where the link
/// goes.
/// </remarks>
public sealed class PreviewCard
{
    readonly Popup _store;
    Signal<ActivationDirection>? _direction;
    PopupViewport? _viewport;

    /// <summary>Initializes a new instance of the <see cref="PreviewCard"/> class.</summary>
    /// <param name="open">Whether the card starts open.</param>
    /// <remarks>The card keeps its own state.</remarks>
    public PreviewCard(bool open = false) : this(Signal(open)) { }

    /// <summary>Initializes a new instance of the <see cref="PreviewCard"/> class.</summary>
    /// <param name="open">The signal that holds whether the card is open; the card reads and sets it.</param>
    public PreviewCard(Signal<bool> open) => _store = new Popup(open)
    {
        HoverRest = false,
        HoverCloseDelay = TimeSpan.FromMilliseconds(300),
        OpensOnFocus = true,
        FocusOpenWaits = true,
        Instants = PopupInstants.Hint,
        ClosesWhenAnchorHidden = true,
        AnchorToLine = true,
    };

    /// <summary>Gets or initializes the handler asked before the card opens or closes, with why.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>Canceling the details keeps the card as it is.</remarks>
    public ChangeHandler<bool>? OnChange { get => _store.OnChange; init => _store.OnChange = value; }

    /// <summary>Gets or initializes the handler called once the card has finished opening or closing, its transitions done.</summary>
    /// <value>The handler, given whether the card opened, or <see langword="null"/> for none.</value>
    public Action<bool>? OnChangeComplete { get => _store.Completed; init => _store.Completed = value; }

    /// <summary>Gets a value indicating whether the card is open, read as a signal.</summary>
    /// <value><see langword="true"/> if the card is open; otherwise, <see langword="false"/>.</value>
    public bool Open => _store.Open;

    /// <summary>Gets the trigger the card is open on, or was last open on while it closes, read as a signal.</summary>
    /// <value>The trigger.</value>
    public Node ActiveTrigger => _store.ActiveTrigger;

    /// <summary>Gets where the card is in opening or closing, read as a signal.</summary>
    /// <value>The card's transition status.</value>
    public TransitionStatus Status => _store.Status;

    /// <summary>Gets why the card opened or closed without its transition, if it did, read as a signal.</summary>
    /// <value>Why the transition was skipped, or <see cref="PopupInstant.None"/> if it wasn't.</value>
    public PopupInstant Instant => _store.Instant;

    /// <summary>Gets what last opened or closed the card, read as a signal.</summary>
    /// <value>The reason for the last change.</value>
    public ChangeReason Reason => _store.Reason;

    /// <summary>Gets where the card was placed, read as a signal.</summary>
    /// <value>The side and alignment it took, the room it has, its arrow and its transform origin.</value>
    public AnchorPlacement Placement => _store.Placement;

    /// <summary>Gets its trigger's box in the window, as last placed against, read as a signal.</summary>
    /// <value>The trigger's box in window coordinates.</value>
    public Bounds AnchorBounds => _store.AnchorBox;

    /// <summary>Makes a node a trigger: the pointer on it, or keyboard focus, for a while opens the card on it.</summary>
    /// <param name="node">The trigger, usually a link.</param>
    /// <param name="delay">How long the pointer or focus stays before the card opens, or <see langword="null"/> for 600 ms.</param>
    /// <param name="closeDelay">How long after leaving the trigger the card closes, or <see langword="null"/> for 300 ms.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Leaving the trigger doesn't close the card while the pointer is on its way to it. The trigger holds
    /// <see cref="NodeStates.Open"/> while the card is open on it.
    /// </remarks>
    public Node Trigger(Node node, TimeSpan? delay = null, TimeSpan? closeDelay = null)
    {
        var t = _store.AddTrigger(node);
        t.OpensOnHover = true;
        t.Delay = delay;
        t.CloseDelay = closeDelay;
        return node;
    }

    /// <summary>Makes the node where the card lives in the tree: it takes no space and holds what a function builds while the card is open or closing.</summary>
    /// <param name="build">The function that builds the card's content.</param>
    /// <param name="keepMounted">Whether the content is built once and hidden while closed.</param>
    /// <returns>The portal node.</returns>
    /// <remarks>Place it just after the trigger.</remarks>
    public Node Portal(Func<Node> build, bool keepMounted = false) => _store.Portal(build, keepMounted);

    /// <summary>Makes a node the box placed beside the trigger.</summary>
    /// <param name="node">The positioner.</param>
    /// <param name="options">Where to place it, or <see langword="null"/> for below the trigger.</param>
    /// <returns>The node.</returns>
    public Node Positioner(Node node, PositionerOptions? options = null) => _store.Positioner(node, options);

    /// <summary>Makes a node the card's surface, focusable but not a Tab stop.</summary>
    /// <param name="node">The popup.</param>
    /// <returns>The node.</returns>
    /// <remarks>It holds Open, Instant, Starting and Ending.</remarks>
    public Node Popup(Node node)
    {
        _viewport?.Popup(node);
        return _store.Surface(node, Role.Unknown);
    }


    /// <summary>
    /// Makes a node the box the card's content shows in, built by <paramref name="content"/> for the trigger it is open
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

    /// <summary>Gets which way the trigger the card last moved to lies from the one it left, read as a signal.</summary>
    /// <value>
    /// <see cref="ActivationDirection.Left"/> or <see cref="ActivationDirection.Right"/> when their centers are more than
    /// 5 pixels apart across, otherwise <see cref="ActivationDirection.Up"/> or <see cref="ActivationDirection.Down"/>
    /// when more than 5 apart down; <see cref="ActivationDirection.None"/> when it opened afresh, or without a
    /// <see cref="Viewport"/>.
    /// </value>
    public ActivationDirection ActivationDirection => _direction?.Value ?? ActivationDirection.None;

    /// <summary>Makes a node an arrow pointing at the trigger.</summary>
    /// <param name="node">The arrow.</param>
    /// <returns>The node.</returns>
    /// <remarks>It works as <see cref="Tooltip.Arrow"/> does.</remarks>
    public Node Arrow(Node node) => _store.Arrow(node);

    /// <summary>Makes a node a backdrop under the card while it shows, only to look at: the pointer passes through it.</summary>
    /// <param name="node">The backdrop.</param>
    /// <returns>The node.</returns>
    public Node Backdrop(Node node) => _store.Backdrop(node, static () => true);

    /// <summary>Opens the card from code, beside any node.</summary>
    /// <param name="trigger">The node to open on, one of its triggers or any other: a card always opens on one.</param>
    /// <exception cref="ArgumentException"><paramref name="trigger"/> is <c>default</c>.</exception>
    public void Show(Node trigger)
    {
        if (trigger == default)
        {
            throw new ArgumentException("Iodine: A preview card opens on one of its triggers.", nameof(trigger));
        }

        _store.Show(trigger);
    }

    /// <summary>Closes the card from code.</summary>
    public void Hide() => _store.Hide();
}
