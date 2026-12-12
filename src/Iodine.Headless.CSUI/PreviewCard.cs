using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A preview of what a link leads to, shown as the pointer rests on the link (600 ms) or the link takes focus from the
/// keyboard, and closed 300 ms after the pointer leaves link and card, on Escape, or a press outside. The pointer may
/// cross onto the card and stay. Presses on the link are its own: the card neither opens nor closes on them. It never
/// moves focus, and gets no relationship to the link, so anything in it must be reachable where the link goes.
/// <code>
/// var card = new PreviewCard();
/// Div().Children(
///     card.Trigger(Text("@iodine").Role(Role.Link).OnClick(_ => Open(url))),
///     card.Portal(() => card.Positioner(Div(), new() { SideOffset = 8 }).Child(
///         card.Popup(Div().P(12).W(260).Child(Text("A GPU-drawn UI framework for .NET."))))));
/// </code>
/// </summary>
public sealed class PreviewCard
{
    readonly Popup _store;

    /// <summary>A preview card that keeps its own state, starting open or not.</summary>
    public PreviewCard(bool open = false) : this(Signal(open)) { }

    /// <summary>A preview card whose state is <paramref name="open"/>: it reads and sets that signal.</summary>
    public PreviewCard(Signal<bool> open) => _store = new Popup(open)
    {
        HoverRest = false,                                // the delay runs from when the pointer arrives
        HoverCloseDelay = TimeSpan.FromMilliseconds(300),
        OpensOnFocus = true,
        FocusOpenWaits = true,
        Instants = PopupInstants.Hint,
    };

    /// <summary>Asked before it opens or closes, with why. Cancel to keep it as it is.</summary>
    public ChangeHandler<bool>? OnChange { get => _store.OnChange; init => _store.OnChange = value; }

    /// <summary>Called once it has finished opening or closing, its transitions done, with whether it opened.</summary>
    public Action<bool>? OnChangeComplete { get => _store.Completed; init => _store.Completed = value; }

    /// <summary>Whether it is open. Read as a signal.</summary>
    public bool Open => _store.Open;

    /// <summary>The trigger it is open on, or was last open on while it closes. Read as a signal.</summary>
    public Node ActiveTrigger => _store.ActiveTrigger;

    /// <summary>Where the card is in opening or closing. Read as a signal.</summary>
    public TransitionStatus Status => _store.Status;

    /// <summary>Why it opened or closed without its transition, if it did. Read as a signal.</summary>
    public PopupInstant Instant => _store.Instant;

    /// <summary>What last opened or closed it. Read as a signal.</summary>
    public ChangeReason Reason => _store.Reason;

    /// <summary>Where it was placed: the side and alignment it took, the room it has, its arrow and transform origin. Read as a signal.</summary>
    public AnchorPlacement Placement => _store.Placement;

    /// <summary>Its trigger's box in the window, as last placed against. Read as a signal.</summary>
    public Bounds AnchorBounds => _store.AnchorBox;

    /// <summary>
    /// Make <paramref name="node"/> a trigger: the pointer on it for <paramref name="delay"/> (600 ms), or keyboard focus for
    /// as long, opens the card on it; leaving it closes the card after <paramref name="closeDelay"/> (300 ms), unless the
    /// pointer is on its way to the card. Holds <see cref="NodeStates.Open"/> while the card is open on it.
    /// </summary>
    public Node Trigger(Node node, TimeSpan? delay = null, TimeSpan? closeDelay = null)
    {
        var t = _store.AddTrigger(node);
        t.OpensOnHover = true;
        t.Delay = delay;
        t.CloseDelay = closeDelay;
        return node;
    }

    /// <summary>
    /// Where the card lives in the tree: a node taking no space that holds what <paramref name="build"/> makes while it is
    /// open or closing. Place it just after the trigger. <paramref name="keepMounted"/> builds it once and hides it while closed.
    /// </summary>
    public Node Portal(Func<Node> build, bool keepMounted = false) => _store.Portal(build, keepMounted);

    /// <summary>Make <paramref name="node"/> the box placed beside the trigger (below unless <paramref name="options"/> say otherwise).</summary>
    public Node Positioner(Node node, PositionerOptions? options = null) => _store.Positioner(node, options);

    /// <summary>Make <paramref name="node"/> the card's surface: Open, Instant, Starting and Ending; focusable but not a Tab stop.</summary>
    public Node Popup(Node node) => _store.Surface(node, Role.Unknown);

    /// <summary>Make <paramref name="node"/> an arrow pointing at the trigger (see <see cref="Tooltip.Arrow"/>).</summary>
    public Node Arrow(Node node) => _store.Arrow(node);

    /// <summary>Make <paramref name="node"/> a backdrop under the card while it shows: only to look at, the pointer passing through it.</summary>
    public Node Backdrop(Node node) => _store.Backdrop(node, static () => true);

    /// <summary>Open it from code on <paramref name="trigger"/>, one of its triggers: a card always opens on one.</summary>
    public void Show(Node trigger)
    {
        if (trigger == default)
        {
            throw new ArgumentException("Iodine: A preview card opens on one of its triggers.", nameof(trigger));
        }

        _store.Show(trigger);
    }

    /// <summary>Close it from code.</summary>
    public void Hide() => _store.Hide();
}
