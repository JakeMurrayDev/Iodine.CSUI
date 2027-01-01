using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A dialog beside the button that opens it, for content to act on: a share sheet, a filter, a color picker. Pressing a
/// trigger opens and closes it; it can also open on hover.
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
/// <remarks>
/// Opened by a press it takes focus (its first Tab stop, else itself) and gives it back to the trigger as it closes. It
/// closes on Escape, a click outside, focus moving out, or a <see cref="Close"/> part. Tab moves from the trigger into it
/// and on out of it, as it sits after the trigger.
/// </remarks>
public sealed class Popover
{
    readonly Popup _store;
    Signal<ActivationDirection>? _direction;
    PopupViewport? _viewport;
    Func<bool>? _backdropPassThrough;

    /// <summary>Initializes a new instance of the <see cref="Popover"/> class.</summary>
    /// <param name="open">Whether the popover starts open.</param>
    /// <remarks>The popover keeps its own state.</remarks>
    public Popover(bool open = false) : this(Signal(open)) { }

    /// <summary>Initializes a new instance of the <see cref="Popover"/> class.</summary>
    /// <param name="open">The signal that holds whether the popover is open; the popover reads and sets it.</param>
    public Popover(Signal<bool> open) => _store = new Popup(open)
    {
        HoverDelay = TimeSpan.FromMilliseconds(300),
        TakesFocus = true,
        ClosesOnClickOutside = true,
        PatientClick = true,
    };

    /// <summary>Gets or initializes the handler asked before the popover opens or closes, with why.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>Canceling the details keeps the popover as it is.</remarks>
    public ChangeHandler<bool>? OnChange { get => _store.OnChange; init => _store.OnChange = value; }

    /// <summary>Gets or initializes the handler called once the popover has finished opening or closing, its transitions done.</summary>
    /// <value>The handler, given whether the popover opened, or <see langword="null"/> for none.</value>
    public Action<bool>? OnChangeComplete { get => _store.Completed; init => _store.Completed = value; }

    /// <summary>Gets or initializes the function that says where focus goes as the popover opens.</summary>
    /// <value>
    /// A function given what opened the popover (<see langword="null"/> for code) that returns the node to focus, or
    /// <c>default</c> to leave focus where it is; or <see langword="null"/> for the default.
    /// </value>
    /// <remarks>
    /// By default focus goes to the popover's first Tab stop, else the popup. A popover opened by hover takes no focus,
    /// whatever this says.
    /// </remarks>
    public Func<PointerKind?, Node>? InitialFocus { get => _store.InitialFocusTo; init => _store.InitialFocusTo = value; }

    /// <summary>Gets or initializes the function that says where focus goes as the popover closes.</summary>
    /// <value>
    /// A function given what closed the popover (<see langword="null"/> for code) that returns the node to focus, or
    /// <c>default</c> when it has moved focus itself; or <see langword="null"/> for the default.
    /// </value>
    /// <remarks>
    /// By default focus goes back to the trigger. If the node returned can't take focus, what had focus last outside the
    /// popover gets it. A press outside that lands on something focusable keeps focus there.
    /// </remarks>
    public Func<PointerKind?, Node>? FinalFocus { get => _store.FinalFocusTo; init => _store.FinalFocusTo = value; }

    /// <summary>Gets or initializes how the popover holds the window while pressed open.</summary>
    /// <value>
    /// <see cref="PopupModal.None"/>, not at all; <see cref="PopupModal.TrapFocus"/>, Tab keeping to it and assistive
    /// technology finding only it; or <see cref="PopupModal.Modal"/>, the pointer reaching nothing but it and its trigger
    /// (the views behind don't scroll, and a press elsewhere closes it), Tab keeping to it too once it has a
    /// <see cref="Close"/> part to leave by. The default is <see cref="PopupModal.None"/>.
    /// </value>
    /// <remarks>Opened by hover it is never modal. Its trigger stays in the pointer's reach, to be pressed again.</remarks>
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
            _store.Reach = () => _store.ActiveTrigger;
        }
    }

    ModalMode Layer() => _store.Reason == ChangeReason.TriggerHover ? ModalMode.None : _store.Modality switch
    {
        PopupModal.Modal => ModalMode.BlockPointer | (_store.CloseParts > 0 ? ModalMode.TrapFocus | ModalMode.HideOthers : ModalMode.None),
        PopupModal.TrapFocus => ModalMode.TrapFocus | ModalMode.HideOthers,
        _ => ModalMode.None,
    };

    /// <summary>Gets a value indicating whether the popover is open, read as a signal.</summary>
    /// <value><see langword="true"/> if the popover is open; otherwise, <see langword="false"/>.</value>
    public bool Open => _store.Open;

    /// <summary>Gets the trigger the popover is open on, or was last open on while it closes, read as a signal.</summary>
    /// <value>The trigger, or <c>default</c> if it was opened without one.</value>
    public Node ActiveTrigger => _store.ActiveTrigger;

    /// <summary>Gets where the popup is in opening or closing, read as a signal.</summary>
    /// <value>The popup's transition status.</value>
    public TransitionStatus Status => _store.Status;

    /// <summary>Gets why the popover opened or closed without its transition, if it did, read as a signal.</summary>
    /// <value>Why the transition was skipped, or <see cref="PopupInstant.None"/> if it wasn't.</value>
    public PopupInstant Instant => _store.Instant;

    /// <summary>Gets what last opened or closed the popover, read as a signal.</summary>
    /// <value>The reason for the last change.</value>
    public ChangeReason Reason => _store.Reason;

    /// <summary>Gets a value indicating whether a press on its trigger opened the popover, or kept it open, read as a signal.</summary>
    /// <value><see langword="true"/> if the popover is open by a press; otherwise, <see langword="false"/>.</value>
    /// <remarks>Use it for a trigger's pressed look.</remarks>
    public bool PressedOpen => _store.Open && _store.Reason == ChangeReason.TriggerPress;

    /// <summary>Gets where the popover was placed, read as a signal.</summary>
    /// <value>The side and alignment it took, the room it has, its arrow and its transform origin.</value>
    public AnchorPlacement Placement => _store.Placement;

    /// <summary>Gets its trigger's box in the window, as last placed against, read as a signal.</summary>
    /// <value>The trigger's box in window coordinates.</value>
    public Bounds AnchorBounds => _store.AnchorBox;

    /// <summary>Makes a node a trigger: a button that opens the popover, closes it, or moves it here from another trigger.</summary>
    /// <param name="node">The trigger.</param>
    /// <param name="openOnHover">Whether the pointer resting on the trigger opens the popover too.</param>
    /// <param name="delay">How long the pointer rests before a hover opens it, or <see langword="null"/> for 300 ms.</param>
    /// <param name="closeDelay">How long after the pointer leaves a hover opening closes, or <see langword="null"/> for the default.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the trigger is disabled, or <see langword="null"/> if it never is.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The trigger says it opens a dialog, and is expanded to assistive technology while the popover is open on it,
    /// controlling the popup then and holding
    /// <see cref="NodeStates.Open"/> then. A hover opening closes as the pointer leaves, unless it was pressed open; a
    /// press within 500 ms of a hover opening keeps it open, as pressed.
    /// </remarks>
    public Node Trigger(Node node, bool openOnHover = false, TimeSpan? delay = null, TimeSpan? closeDelay = null,
        Func<bool>? disabled = null)
    {
        var t = _store.AddTrigger(node);
        t.OpensOnHover = openOnHover;
        t.Delay = delay;
        t.CloseDelay = closeDelay;
        t.Disabled = disabled;
        node.Role(Role.Button).HasPopup(AccessPopup.Dialog).Expanded(() => _store.OpenOn(t)).Controls(() => _store.SurfaceFor(t))
            .OnClick(e => _store.Press(t, in e));
        return Parts.Button(node, disabled, focusableWhenDisabled: false, inGroup: false);
    }

    /// <summary>Makes the node where the popover lives in the tree: it takes no space and holds what a function builds while the popover is open or closing.</summary>
    /// <param name="build">The function that builds the popover's content.</param>
    /// <param name="keepMounted">Whether the content is built once and hidden while closed.</param>
    /// <returns>The portal node.</returns>
    /// <remarks>Place it just after the trigger, so Tab goes from the trigger into it.</remarks>
    public Node Portal(Func<Node> build, bool keepMounted = false) => _store.Portal(build, keepMounted);

    /// <summary>Makes a node the box placed beside the trigger, kept in the window and drawn above everything.</summary>
    /// <param name="node">The positioner.</param>
    /// <param name="options">Where to place it, or <see langword="null"/> for below the trigger.</param>
    /// <returns>The node.</returns>
    /// <remarks>It holds <see cref="NodeStates.Open"/> and <see cref="NodeStates.Instant"/>, and lets the pointer through while closing.</remarks>
    public Node Positioner(Node node, PositionerOptions? options = null) => _store.Positioner(node, options);

    /// <summary>Makes a node the popover's surface: a dialog to assistive technology, focusable but not a Tab stop.</summary>
    /// <param name="node">The popup.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It is named by its <see cref="Title"/> and described by its <see cref="Description"/>. It holds Open, Instant,
    /// Starting and Ending, and leaves the tree once its transitions end.
    /// </remarks>
    public Node Popup(Node node)
    {
        _viewport?.Popup(node);
        return _store.Surface(node, Role.Dialog);
    }


    /// <summary>
    /// Makes a node the box the popover's content shows in, built by <paramref name="content"/> for the trigger it is open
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

    /// <summary>Gets which way the trigger the popover last moved to lies from the one it left, read as a signal.</summary>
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

    /// <summary>Makes a node a backdrop: it covers the window under the popover while it shows, a press on it being a press outside.</summary>
    /// <param name="node">The backdrop.</param>
    /// <returns>The node.</returns>
    /// <remarks>It lets the pointer through while the popover was opened by hover. It holds Open, Starting and Ending.</remarks>
    public Node Backdrop(Node node) => _store.Backdrop(node, _backdropPassThrough ??= () => _store.Reason == ChangeReason.TriggerHover);

    /// <summary>Makes a node the popover's heading: it names the popup to assistive technology.</summary>
    /// <param name="node">The title.</param>
    /// <returns>The node.</returns>
    public Node Title(Node node) => _store.Title(node.Heading(2));

    /// <summary>Makes a node the popover's description: assistive technology reads it after the name.</summary>
    /// <param name="node">The description.</param>
    /// <returns>The node.</returns>
    public Node Description(Node node) => _store.Description(node);

    /// <summary>Makes a node a button that closes the popover.</summary>
    /// <param name="node">The button.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the button is disabled, or <see langword="null"/> if it never is.</param>
    /// <returns>The node.</returns>
    public Node Close(Node node, Func<bool>? disabled = null)
    {
        _store.Close(node);
        return Parts.Button(node, disabled, focusableWhenDisabled: false, inGroup: false);
    }

    /// <summary>Opens the popover from code, beside any node: it takes focus as when pressed.</summary>
    /// <param name="trigger">The node to open beside: one of its triggers, or any other.</param>
    /// <remarks>
    /// It is how a popover opens at something other than a click on its trigger. An editor over a table's cells needs one
    /// popover, and no trigger:
    /// <code>
    /// var editor = new Popover();
    /// cell.OnClick(e =&gt; { if (e.ClickCount == 2) { edited.Value = row; editor.Show(cell); } });
    /// </code>
    /// The node is as a trigger while the popover is open on it, and focus goes back to it. If the node is freed, or its row
    /// of a virtual list is put aside or given another item, the popover closes, with <see cref="ChangeReason.Missing"/>.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="trigger"/> has been freed.</exception>
    public void Show(Node trigger = default) => _store.Show(trigger);

    /// <summary>Closes the popover from code.</summary>
    public void Hide() => _store.Hide();
}
