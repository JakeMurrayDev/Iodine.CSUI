using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A panel that opens and closes under a trigger: details under a heading, advanced options. Pressing the trigger, or
/// Enter (on key down) or Space (on key up) while it has focus, asks <see cref="OnChange"/>, then opens or closes it.
/// While it opens and closes the panel's height is held at what its content measures, so a transition from and to 0
/// in its <see cref="NodeStates.Starting"/> and <see cref="NodeStates.Ending"/> styles slides it; once open it is auto
/// again and follows its content.
/// <code>
/// var details = new Collapsible();
/// details.Root(Div().Children(
///     details.Trigger(Div().Child(Text("Details"))),
///     details.Panel(Div(), () => Div().OverflowHidden().Child(Text("…"))
///         .When(NodeStates.Starting, s => s.H(0)).When(NodeStates.Ending, s => s.H(0))
///         .Transition(StyleProps.Height, 200))));
/// </code>
/// </summary>
public sealed class Collapsible
{
    readonly Signal<bool> _open;
    readonly PanelMotion _motion;

    /// <summary>A collapsible that keeps its own state, starting open or not.</summary>
    public Collapsible(bool open = false) : this(Signal(open)) { }

    /// <summary>A collapsible whose state is <paramref name="open"/>: it reads and sets that signal.</summary>
    public Collapsible(Signal<bool> open)
    {
        _open = open;
        _motion = new PanelMotion(() => _open.Value);
    }

    /// <summary>Whether it is open. Read as a signal.</summary>
    public bool Open => _open.Value;

    /// <summary>Whether its triggers take no presses. An open panel stays open. Read as a signal.</summary>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Asked before it opens or closes, with the state it would take. Cancel to keep it.</summary>
    public ChangeHandler<bool>? OnChange { get; init; }

    /// <summary>Where the panel is in opening or closing. Read as a signal.</summary>
    public TransitionStatus Status => _motion.Status;

    /// <summary>The panel's size while it is held for an animation, else NaN in both. Read as a signal.</summary>
    public Size PanelSize => _motion.Held;

    /// <summary>Make <paramref name="node"/> the collapsible's root: it holds <see cref="NodeStates.Open"/>, and Starting and Ending as the panel moves.</summary>
    public Node Root(Node node) => node.State(NodeStates.Open | NodeStates.Starting | NodeStates.Ending, () => _motion.States(Open));

    /// <summary>
    /// Make <paramref name="node"/> a trigger: a button that opens and closes the panel, expanded or collapsed to
    /// assistive technology, holding <see cref="NodeStates.Open"/> while open. Its own <paramref name="disabled"/>
    /// replaces the collapsible's for it.
    /// </summary>
    public Node Trigger(Node node, Func<bool>? disabled = null)
    {
        var off = disabled ?? Disabled;
        node.Role(Role.Button).Expanded(() => Open).OnClick(e => Press(ChangeDetails.From(e, ChangeReason.TriggerPress, node), off));
        return Parts.Button(node, off, focusableWhenDisabled: false, inGroup: false);
    }

    /// <summary>
    /// Add the panel to <paramref name="into"/>: built from <paramref name="build"/> when it opens and removed once it
    /// has closed and its transitions have finished. <paramref name="keepMounted"/> builds it once and hides it while
    /// closed. Returns <paramref name="into"/>.
    /// </summary>
    public Node Panel(Node into, Func<Node> build, bool keepMounted = false) => _motion.Panel(into, build, keepMounted, Role.Unknown);

    /// <summary>Open or close it from code, as a press does: <see cref="OnChange"/> is asked, and can cancel.</summary>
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

// What a collapsible panel does as it opens and closes, for Collapsible and each accordion item: a Presence whose
// Ending waits a frame, and the panel's size held in pixels from just before it moves until it has moved, so a
// transition to or from 0 has two numbers to go between. Opening measures the content once the first frame has laid it
// out; closing holds the size the panel has. Neither follows content that changes while held.
sealed class PanelMotion
{
    readonly Func<bool> _open;
    readonly Presence _presence;
    readonly Signal<Size> _held = Signal(new Size(float.NaN, float.NaN));
    Node _panel;
    TransitionStatus _was;

    public PanelMotion(Func<bool> open)
    {
        _open = open;
        _presence = new Presence(open) { DeferEnding = true, Completed = _ => _held.Value = new Size(float.NaN, float.NaN) };
        _was = _presence.Status;
        Effect(Follow);
    }

    public TransitionStatus Status => _presence.Status;
    public bool Mounted => _presence.Mounted;
    public Size Held => _held.Value;

    public NodeStates States(bool open) => (open ? NodeStates.Open : 0) | _presence.Status switch
    {
        TransitionStatus.Starting => NodeStates.Starting,
        TransitionStatus.Ending => NodeStates.Ending,
        _ => NodeStates.None,
    };

    // Holds the size at the moments it moves: as Starting comes off (the content laid out once, under the starting
    // styles), as it reopens while closing (from where it is), and as it starts to close.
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
                Hold(new Size(float.NaN, float.NaN));   // a close undone before it began
            }
            else if (!open && status != TransitionStatus.Ending && was != TransitionStatus.Ending && _presence.Mounted)
            {
                var box = _panel.Layout;
                Hold(new Size(box.Width, box.Height));
            }
        }
    }

    void Hold(Size size) => _held.Value = size;

    public Node Panel(Node into, Func<Node> build, bool keepMounted, Role role)
    {
        Node Make()
        {
            var node = build();
            _panel = node;
            node.MeasureContent();
            if (role != Role.Unknown)
            {
                node.Role(role);
            }
            // Only a panel as high as its content is held: one given a height moves between that and 0 by itself.
            if (node.Style.Height.Kind == LengthKind.Auto)
            {
                node.Bind(() => _held.Value.Height, static (n, h) => n.StyleRef.Height = float.IsNaN(h) ? Length.Auto : Length.Px(h));
            }

            node.State(NodeStates.Open, () => _open() ? NodeStates.Open : NodeStates.None);
            return _presence.Part(node);
        }
        if (keepMounted)
        {
            into.Child(Make().Hidden(() => !_presence.Mounted));
        }
        else
        {
            into.Show(() => _presence.Mounted, Make);
        }

        return into;
    }
}
