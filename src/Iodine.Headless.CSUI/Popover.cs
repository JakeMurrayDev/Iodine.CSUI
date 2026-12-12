using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A dialog beside the button that opens it, for content to act on: a share sheet, a filter, a colour picker. Pressing a
/// trigger opens and closes it; it can also open on hover. Opened by a press it takes focus (its first Tab stop, else
/// itself) and gives it back to the trigger as it closes; it closes on Escape, a click outside, focus moving out, or a
/// <see cref="Close"/> part. Tab moves from the trigger into it and on out of it, as it sits after the trigger.
/// <code>
/// var share = new Popover();
/// Div().Children(
///     share.Trigger(Div().Child(Text("Share"))),
///     share.Portal(() => share.Positioner(Div(), new() { SideOffset = 8 }).Child(
///         share.Popup(Div().P(12).Children(
///             share.Title(Text("Share this page")),
///             share.Description(Text("Anyone with the link can view it.")),
///             share.Close(Div().Child(Text("Done"))))))));
/// </code>
/// </summary>
public sealed class Popover
{
    readonly Popup _store;

    /// <summary>A popover that keeps its own state, starting open or not.</summary>
    public Popover(bool open = false) : this(Signal(open)) { }

    /// <summary>A popover whose state is <paramref name="open"/>: it reads and sets that signal.</summary>
    public Popover(Signal<bool> open) => _store = new Popup(open)
    {
        HoverDelay = TimeSpan.FromMilliseconds(300),
        TakesFocus = true,
        ClosesOnClickOutside = true,
        PatientClick = true,
    };

    /// <summary>Asked before it opens or closes, with why. Cancel to keep it as it is.</summary>
    public ChangeHandler<bool>? OnChange { get => _store.OnChange; init => _store.OnChange = value; }

    /// <summary>Called once it has finished opening or closing, its transitions done, with whether it opened.</summary>
    public Action<bool>? OnChangeComplete { get => _store.Completed; init => _store.Completed = value; }

    /// <summary>
    /// How it holds the window while pressed open: not at all (the default); <see cref="PopupModal.TrapFocus"/>, Tab
    /// keeping to it and assistive technology finding only it; or <see cref="PopupModal.Modal"/>, the pointer reaching
    /// nothing but it and its trigger (the views behind don't scroll, and a press elsewhere closes it), Tab keeping to
    /// it too once it has a <see cref="Close"/> part to leave by. Opened by hover it is never modal.
    /// </summary>
    public PopupModal Modal
    {
        get => _store.Modality;
        init
        {
            _store.Modality = value;
            if (value == PopupModal.None)
            {
                return;
            }

            _store.ModalLayer = Layer;
            _store.Reach = () => _store.ActiveTrigger;   // its trigger stays in the pointer's reach, to be pressed again
        }
    }

    // What its layer holds: nothing while opened by hover. Modal, it holds the pointer, and focus and assistive
    // technology only with a close part to leave by.
    ModalMode Layer() => _store.Reason == ChangeReason.TriggerHover ? ModalMode.None : _store.Modality switch
    {
        PopupModal.Modal => ModalMode.BlockPointer | (_store.CloseParts > 0 ? ModalMode.TrapFocus | ModalMode.HideOthers : ModalMode.None),
        PopupModal.TrapFocus => ModalMode.TrapFocus | ModalMode.HideOthers,
        _ => ModalMode.None,
    };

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

    /// <summary>Whether a press on its trigger opened it, or kept it open: a trigger's pressed look. Read as a signal.</summary>
    public bool PressedOpen => _store.Open && _store.Reason == ChangeReason.TriggerPress;

    /// <summary>Where it was placed: the side and alignment it took, the room it has, its arrow and transform origin. Read as a signal.</summary>
    public AnchorPlacement Placement => _store.Placement;

    /// <summary>Its trigger's box in the window, as last placed against. Read as a signal.</summary>
    public Bounds AnchorBounds => _store.AnchorBox;

    /// <summary>
    /// Make <paramref name="node"/> a trigger: a button that opens the popover, closes it, or moves it here from another
    /// trigger, expanded to assistive technology while it is open on it, holding <see cref="NodeStates.Open"/> then. With
    /// <paramref name="openOnHover"/> the pointer resting on it for <paramref name="delay"/> (300 ms) opens it too, and
    /// leaving closes it after <paramref name="closeDelay"/>, unless it was pressed open; a press within 500 ms of a hover
    /// opening keeps it open, as pressed.
    /// </summary>
    public Node Trigger(Node node, bool openOnHover = false, TimeSpan? delay = null, TimeSpan? closeDelay = null,
        Func<bool>? disabled = null)
    {
        var t = _store.AddTrigger(node);
        t.OpensOnHover = openOnHover;
        t.Delay = delay;
        t.CloseDelay = closeDelay;
        t.Disabled = disabled;
        node.Role(Role.Button).Expanded(() => _store.OpenOn(t)).OnClick(e => _store.Press(t, in e));
        return Parts.Button(node, disabled, focusableWhenDisabled: false, inGroup: false);
    }

    /// <summary>
    /// Where the popover lives in the tree: a node taking no space that holds what <paramref name="build"/> makes while it
    /// is open or closing. Place it just after the trigger, so Tab goes from the trigger into it. <paramref name="keepMounted"/>
    /// builds it once and hides it while closed.
    /// </summary>
    public Node Portal(Func<Node> build, bool keepMounted = false) => _store.Portal(build, keepMounted);

    /// <summary>
    /// Make <paramref name="node"/> the box placed beside the trigger: below it unless <paramref name="options"/> say
    /// otherwise, kept in the window, drawn above everything. It holds <see cref="NodeStates.Open"/> and
    /// <see cref="NodeStates.Instant"/>, and lets the pointer through while closing.
    /// </summary>
    public Node Positioner(Node node, PositionerOptions? options = null) => _store.Positioner(node, options);

    /// <summary>
    /// Make <paramref name="node"/> the popover's surface: a dialog to assistive technology, named by its
    /// <see cref="Title"/> and described by its <see cref="Description"/>, focusable but not a Tab stop, holding Open,
    /// Instant, Starting and Ending; it leaves the tree once its transitions end.
    /// </summary>
    public Node Popup(Node node) => _store.Surface(node, Role.Dialog);

    /// <summary>Make <paramref name="node"/> an arrow pointing at the trigger (see <see cref="Tooltip.Arrow"/>).</summary>
    public Node Arrow(Node node) => _store.Arrow(node);

    /// <summary>
    /// Make <paramref name="node"/> a backdrop: it covers the window under the popover while it shows, a press on it being a
    /// press outside. It lets the pointer through while the popover was opened by hover. Holds Open, Starting and Ending.
    /// </summary>
    public Node Backdrop(Node node) => _store.Backdrop(node, () => _store.Reason == ChangeReason.TriggerHover);

    /// <summary>Make <paramref name="node"/> the popover's heading: it names the popup to assistive technology.</summary>
    public Node Title(Node node) => _store.Title(node.Heading(2));

    /// <summary>Make <paramref name="node"/> the popover's description: assistive technology reads it after the name.</summary>
    public Node Description(Node node) => _store.Description(node);

    /// <summary>Make <paramref name="node"/> a button that closes the popover.</summary>
    public Node Close(Node node, Func<bool>? disabled = null)
    {
        _store.Close(node);
        return Parts.Button(node, disabled, focusableWhenDisabled: false, inGroup: false);
    }

    /// <summary>Open it from code, on <paramref name="trigger"/> (one of its triggers): it takes focus as when pressed.</summary>
    public void Show(Node trigger = default) => _store.Show(trigger);

    /// <summary>Close it from code.</summary>
    public void Hide() => _store.Hide();
}
