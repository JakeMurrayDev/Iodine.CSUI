using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A panel that opens and closes under a trigger: details under a heading, advanced options. Pressing the trigger, or
/// Enter (on key down) or Space (on key up) while it has focus, asks <see cref="OnChange"/>, then opens or closes it.
/// <code>
/// var details = new Collapsible();
/// details.Root(Div().Children(
///     details.Trigger(Div().Child(Text("Details"))),
///     details.Panel(Div(), () => Div().OverflowHidden().Child(Text("…"))
///         .When(NodeStates.Starting, s => s.H(0)).When(NodeStates.Ending, s => s.H(0))
///         .Transition(StyleProps.Height, 200))));
/// </code>
/// </summary>
/// <remarks>
/// While it opens and closes, the panel's height is held at what its content measures, so a transition from and to 0
/// in its <see cref="NodeStates.Starting"/> and <see cref="NodeStates.Ending"/> styles slides it; once open it is auto
/// again and follows its content. Opening measures the content once the first frame has laid it out, and closing holds
/// the size the panel has; neither follows content that changes while held.
/// </remarks>
public sealed class Collapsible
{
    readonly Signal<bool> _open;
    readonly PanelMotion _motion;

    /// <summary>Initializes a new instance of the <see cref="Collapsible"/> class.</summary>
    /// <param name="open">Whether the panel starts open.</param>
    /// <remarks>The collapsible keeps its own state.</remarks>
    public Collapsible(bool open = false) : this(Signal(open)) { }

    /// <summary>Initializes a new instance of the <see cref="Collapsible"/> class.</summary>
    /// <param name="open">The signal that holds whether the panel is open; the collapsible reads and sets it.</param>
    public Collapsible(Signal<bool> open)
    {
        _open = open;
        _motion = new PanelMotion(() => _open.Value);
    }

    /// <summary>Gets a value indicating whether the panel is open, read as a signal.</summary>
    /// <value><see langword="true"/> if the panel is open; otherwise, <see langword="false"/>.</value>
    public bool Open => _open.Value;

    /// <summary>Gets or initializes a function, read as a signal, that says whether the triggers take no presses.</summary>
    /// <value>A function returning <see langword="true"/> while the collapsible is disabled, or <see langword="null"/> if it never is.</value>
    /// <remarks>An open panel stays open.</remarks>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Gets or initializes the handler asked before the panel opens or closes, with the state it would take.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>Canceling the details keeps the panel as it is.</remarks>
    public ChangeHandler<bool>? OnChange { get; init; }

    /// <summary>Gets where the panel is in opening or closing, read as a signal.</summary>
    /// <value>The panel's transition status.</value>
    public TransitionStatus Status => _motion.Status;

    /// <summary>Gets the panel's size while it is held for an animation, read as a signal.</summary>
    /// <value>The held size, or <see cref="float.NaN"/> in both dimensions while the panel isn't held.</value>
    public Size PanelSize => _motion.Held;

    /// <summary>Makes a node the collapsible's root.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    /// <remarks>The root holds <see cref="NodeStates.Open"/> while open, and <see cref="NodeStates.Starting"/> and
    /// <see cref="NodeStates.Ending"/> as the panel moves.</remarks>
    public Node Root(Node node) => node.State(NodeStates.Open | NodeStates.Starting | NodeStates.Ending, () => _motion.States(Open));

    /// <summary>Makes a node a trigger: a button that opens and closes the panel.</summary>
    /// <param name="node">The node.</param>
    /// <param name="disabled">A function, read as a signal, that says whether this trigger is disabled in place of <see cref="Disabled"/>, or <see langword="null"/> to use the collapsible's.</param>
    /// <returns>The node.</returns>
    /// <remarks>The trigger is expanded or collapsed to assistive technology, and controls the panel while it is open.</remarks>
    public Node Trigger(Node node, Func<bool>? disabled = null)
    {
        var off = disabled ?? Disabled;
        node.Role(Role.Button).Expanded(() => Open).Controls(() => _motion.Controlled).OnClick(e => Press(ChangeDetails.From(e, ChangeReason.TriggerPress, node), off));
        return Parts.Button(node, off, focusableWhenDisabled: false, inGroup: false);
    }

    /// <summary>Adds the panel to a node: built when it opens and removed once it has closed and its transitions have finished.</summary>
    /// <param name="into">The node to add the panel to.</param>
    /// <param name="build">The function that builds the panel.</param>
    /// <param name="keepMounted">Whether the panel is built once and hidden while closed.</param>
    /// <returns>The node the panel was added to.</returns>
    /// <remarks>Only a panel as high as its content has its height held while it moves: one given a height moves
    /// between that and 0 by itself. The panel holds <see cref="NodeStates.Open"/> while open.</remarks>
    public Node Panel(Node into, Func<Node> build, bool keepMounted = false) => _motion.Panel(into, build, keepMounted, Role.Unknown);

    /// <summary>Opens or closes the panel from code, as a press does.</summary>
    /// <remarks><see cref="OnChange"/> is asked, and can cancel. A disabled collapsible doesn't change.</remarks>
    public void Toggle() => Press(new ChangeDetails(ChangeReason.None), Disabled);

    void Press(ChangeDetails details, Func<bool>? disabled)
    {
        bool next;
        using (UntrackScope())
        {
            if (disabled is { } d && d())
            {
                return;
            }

            next = !_open.Value;
        }
        OnChange?.Invoke(next, ref details);
        if (!details.IsCanceled)
        {
            _open.Set(next);
        }
    }
}

sealed class PanelMotion
{
    readonly Func<bool> _open;
    readonly Presence _presence;
    readonly Signal<Size> _held = Signal(new Size(float.NaN, float.NaN));
    readonly Signal<Node> _shown = Signal<Node>(default);
    readonly LateStart _start;
    Node _panel;
    TransitionStatus _was;

    public PanelMotion(Func<bool> open)
    {
        _open = open;
        _presence = new Presence(open) { DeferEnding = true, Completed = _ => _held.Value = new Size(float.NaN, float.NaN) };
        _start = new LateStart(() =>
        {
            _was = _presence.Status;
            Effect(Follow);
        });
    }

    public TransitionStatus Status
    {
        get
        {
            _start.Ensure();
            return _presence.Status;
        }
    }

    public bool Mounted
    {
        get
        {
            _start.Ensure();
            return _presence.Mounted;
        }
    }

    public Size Held => _held.Value;

    public NodeStates States(bool open) => (open ? NodeStates.Open : 0) | Status switch
    {
        TransitionStatus.Starting => NodeStates.Starting,
        TransitionStatus.Ending => NodeStates.Ending,
        _ => NodeStates.None,
    };

    void Follow()
    {
        bool open = _open();
        var status = _presence.Status;
        using (UntrackScope())
        {
            var was = _was;
            _was = status;
            if (!_panel.IsAlive)
            {
                return;
            }

            if (open && was == TransitionStatus.Starting && status != TransitionStatus.Starting)
            {
                Hold(_panel.ContentSize);
            }
            else if (open && was == TransitionStatus.Ending)
            {
                Hold(_panel.ContentSize);
            }
            else if (open && status == TransitionStatus.None && was == TransitionStatus.None)
            {
                Hold(new Size(float.NaN, float.NaN));
            }
            else if (!open && status != TransitionStatus.Ending && was != TransitionStatus.Ending && _presence.Mounted)
            {
                var box = _panel.Layout;
                Hold(new Size(box.Width, box.Height));
            }
        }
    }

    void Hold(Size size) => _held.Value = size;

    public Node Controlled => _open() ? _shown.Value : default;

    public Node Panel(Node into, Func<Node> build, bool keepMounted, Role role)
    {
        _start.Ensure();
        Node Make()
        {
            var node = build();
            _panel = node;
            _shown.Value = node;
            node.MeasureContent();
            if (role != Role.Unknown)
            {
                node.Role(role);
            }
            if (node.Style.Height.Kind == LengthKind.Auto)
            {
                node.H(() => _held.Value.Height is var h && float.IsNaN(h) ? Length.Auto : Length.Px(h));
            }

            node.State(NodeStates.Open, () => _open() ? NodeStates.Open : NodeStates.None);
            return _presence.Part(node);
        }
        if (keepMounted)
        {
            into.Child(Make().PartHidden(() => !_presence.Mounted));
        }
        else
        {
            into.Show(() => _presence.Mounted, Make);
        }

        return into;
    }
}
