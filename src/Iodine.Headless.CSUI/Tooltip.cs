using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A hint beside a control: it shows once the pointer rests on a trigger (the platform's tooltip delay) or the trigger takes focus from the
/// keyboard, and closes as the pointer leaves, focus leaves, on Escape, on a press outside or on the trigger. Touch never
/// opens it, and it never moves focus, so put nothing in it that a person must reach: give the trigger a name that says
/// the same (<see cref="NodeExtensions.Label(Node, string)"/>), and use a <see cref="Popover"/> for content to act on.
/// <para>The popup is built while open (and while its exit transition runs) into a <see cref="Portal"/>, placed in the
/// tree after its trigger; the <see cref="Positioner"/> holds it beside the trigger, flipping and shifting to stay in the
/// window. The pointer may cross from trigger to popup, unless <see cref="HoverablePopup"/> is off.</para>
/// <code>
/// var tip = new Tooltip();
/// Div().Children(
///     tip.Trigger(Div().OnClick(_ => Save()).Label("Save").Child(Icon(Icons.Save))),
///     tip.Portal(() => tip.Positioner(Div(), new() { SideOffset = 6 }).Child(
///         tip.Popup(Div().P(6).Rounded(4).Bg(t => t.Text).Child(Text("Save (⌘S)"))))));
/// </code>
/// </summary>
public sealed class Tooltip
{
    readonly Popup _store;

    /// <summary>A tooltip that keeps its own state, starting open or not.</summary>
    public Tooltip(bool open = false) : this(Signal(open)) { }

    /// <summary>A tooltip whose state is <paramref name="open"/>: it reads and sets that signal.</summary>
    public Tooltip(Signal<bool> open) => _store = new Popup(open)
    {
        DefaultSide = Side.Top,
        OpensOnFocus = true,
        Instants = PopupInstants.Hint,
        HoverDelay = PlatformConventions.Current.TooltipDelay,
    };

    /// <summary>The group it shows at once with: see <see cref="TooltipGroup"/>.</summary>
    public TooltipGroup? Group { get => (TooltipGroup?)_store.Group; init => _store.Group = value; }

    /// <summary>Whether it is off: it reads as closed, closes if open, and its triggers don't open it. Read as a signal.</summary>
    public Func<bool>? Disabled { get => _store.Disabled; init => _store.Disabled = value; }

    /// <summary>
    /// Whether the pointer may leave the trigger for the popup and stay on it (on by default): it keeps the popup open
    /// while crossing the corridor between them. Off, leaving the trigger closes it, and the popup lets the pointer through.
    /// </summary>
    public bool HoverablePopup { get => _store.Hoverable; init => _store.Hoverable = value; }

    /// <summary>Asked before it opens or closes, with why. Cancel to keep it as it is.</summary>
    public ChangeHandler<bool>? OnChange { get => _store.OnChange; init => _store.OnChange = value; }

    /// <summary>Called once it has finished opening or closing, its transitions done, with whether it opened.</summary>
    public Action<bool>? OnChangeComplete { get => _store.Completed; init => _store.Completed = value; }

    /// <summary>Whether it is open. Read as a signal.</summary>
    public bool Open => _store.Open;

    /// <summary>The trigger it is open on, or was last open on while it closes. Read as a signal.</summary>
    public Node ActiveTrigger => _store.ActiveTrigger;

    /// <summary>Where the popup is in opening or closing. Read as a signal.</summary>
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
    /// Make <paramref name="node"/> a trigger: resting the pointer on it shows the tooltip after <paramref name="delay"/>
    /// (the group's, else the platform's tooltip delay), keyboard focus at once, and the pointer leaving closes it after
    /// <paramref name="closeDelay"/> (the group's, else at once). A press on it closes the tooltip, or stops it showing,
    /// unless <paramref name="closeOnClick"/> is off. It holds <see cref="NodeStates.Open"/> while the tooltip is open on
    /// it. Nothing else about it changes: it keeps its role, and gets no relationship to the popup.
    /// </summary>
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

    /// <summary>
    /// Where the popup lives in the tree: a node taking no space that holds what <paramref name="build"/> makes while the
    /// tooltip is open or closing. Place it just after the trigger. <paramref name="keepMounted"/> builds it once and hides
    /// it while closed.
    /// </summary>
    public Node Portal(Func<Node> build, bool keepMounted = false) => _store.Portal(build, keepMounted);

    /// <summary>
    /// Make <paramref name="node"/> the box placed beside the trigger: above it unless <paramref name="options"/> say
    /// otherwise, kept in the window, drawn above everything. It holds <see cref="NodeStates.Open"/> and
    /// <see cref="NodeStates.Instant"/>.
    /// </summary>
    public Node Positioner(Node node, PositionerOptions? options = null) => _store.Positioner(node, options);

    /// <summary>
    /// Make <paramref name="node"/> the tooltip's surface: it holds Open, Instant, and Starting and Ending as it opens and
    /// closes, and it leaves the tree once its transitions end.
    /// </summary>
    public Node Popup(Node node) => _store.Surface(node, Role.Unknown);

    /// <summary>
    /// Make <paramref name="node"/> an arrow pointing at the trigger: placed along the popup's edge facing it (set how far
    /// it sticks out on the other axis, by <see cref="AnchorPlacement.PhysicalSide"/>), hidden from assistive technology.
    /// </summary>
    public Node Arrow(Node node) => _store.Arrow(node);

    /// <summary>Show it from code, on <paramref name="trigger"/> (one of its triggers).</summary>
    public void Show(Node trigger = default) => _store.Show(trigger);

    /// <summary>Close it from code.</summary>
    public void Hide() => _store.Hide();
}

/// <summary>
/// Tooltips that show one after another without waiting: once one of the group has shown, moving to another's trigger
/// shows it at once, without its transition, while one is open and for <see cref="PopupGroup.Timeout"/> after the last
/// closes. Give the same group to the tooltips of a toolbar: <c>new Tooltip { Group = toolbarTips }</c>.
/// </summary>
public sealed class TooltipGroup : PopupGroup;
