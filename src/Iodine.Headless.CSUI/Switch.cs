using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A control that turns a setting on or off at once: Wi-Fi, dark mode. Pressing it, or pressing Enter or Space while it
/// has focus, asks <see cref="OnChange"/> with the other value, then takes it unless the handler cancels.
/// <code>
/// var wifi = new Switch(true);
/// Div().FlexRow().Gap(8).Children(
///     wifi.Root(Div().W(36).H(20).Child(wifi.Thumb(Div().W(16).H(16)))),
///     wifi.Label(Text("Wi-Fi")));
/// </code>
/// </summary>
/// <remarks>Its node carries <see cref="NodeStates.Checked"/> while on, and a screen reader hears a switch that is on
/// or off.</remarks>
public sealed class Switch
{
    readonly Signal<bool> _checked;
    Node _root, _label;

    /// <summary>Initializes a new instance of the <see cref="Switch"/> class.</summary>
    /// <param name="checked">Whether the switch starts on.</param>
    /// <remarks>The switch keeps its own value.</remarks>
    public Switch(bool @checked = false) : this(Signal(@checked)) { }

    /// <summary>Initializes a new instance of the <see cref="Switch"/> class.</summary>
    /// <param name="checked">The signal that holds whether the switch is on; the switch reads and sets it.</param>
    public Switch(Signal<bool> @checked) => _checked = @checked;

    /// <summary>Gets a value indicating whether the switch is on, read as a signal.</summary>
    /// <value><see langword="true"/> if the switch is on; otherwise, <see langword="false"/>.</value>
    public bool Checked => _checked.Value;

    /// <summary>Gets or initializes a function, read as a signal, that says whether the switch is disabled.</summary>
    /// <value>A function returning <see langword="true"/> while the switch is disabled, or <see langword="null"/> if it never is.</value>
    /// <remarks>A disabled switch takes no presses or keys, and Tab passes it by.</remarks>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the switch is read-only.</summary>
    /// <value>A function returning <see langword="true"/> while the switch is read-only, or <see langword="null"/> if it never is.</value>
    /// <remarks>A read-only switch keeps its value but can still take focus.</remarks>
    public Func<bool>? ReadOnly { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the switch must be on for its form to submit.</summary>
    /// <value>A function returning <see langword="true"/> while the switch is required, or <see langword="null"/> if it never is.</value>
    /// <remarks>It is said to assistive technology, and the switch and its parts hold <see cref="NodeStates.Required"/>.</remarks>
    public Func<bool>? Required { get; init; }

    /// <summary>Gets or initializes the handler asked before the switch changes, with the value it would take.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>Canceling the details keeps the switch as it is.</remarks>
    public ChangeHandler<bool>? OnChange { get; init; }

    /// <summary>Makes a node the switch.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node)
    {
        _root = node;
        node.Role(Role.Switch).Checked(() => Checked).OnClick(e => Press(ChangeDetails.From(e)));
        if (ReadOnly is not null || Required is not null)
        {
            node.State(NodeStates.ReadOnly | NodeStates.Required, () => Parts.Flags(ReadOnly, Required));
        }

        if (PlatformConventions.Current.TouchFeedback)
        {
            node.OnMouseDown(static e => Haptics.Expect(e.Pointer, Haptic.LightImpact));
        }

        Parts.Button(node, Disabled, focusableWhenDisabled: false, inGroup: false);
        if (_label.IsAlive)
        {
            node.LabelledBy(_label);
        }

        return node;
    }

    /// <summary>Makes a node the part that slides: it has the switch's states, for its styles.</summary>
    /// <param name="node">The thumb.</param>
    /// <returns>The node.</returns>
    public Node Thumb(Node node) => Parts.Mirror(node, PartStates, Disabled);

    /// <summary>Makes a node the switch's label: pressing it presses the switch, and its text names it.</summary>
    /// <param name="node">The label.</param>
    /// <returns>The node.</returns>
    public Node Label(Node node) => _label = Parts.Label(node, () => _root, Press);

    /// <summary>Turns the switch over from code, as a press does.</summary>
    /// <remarks><see cref="OnChange"/> is asked, and can cancel. A disabled or read-only switch doesn't change.</remarks>
    public void Toggle() => Press(new ChangeDetails(ChangeReason.None));

    NodeStates PartStates() => (Checked ? NodeStates.Checked : 0) | Parts.Flags(ReadOnly, Required);

    void Press(ChangeDetails details)
    {
        bool next;
        using (UntrackScope())
        {
            if ((Disabled is { } d && d()) || (ReadOnly is { } r && r()))
            {
                return;
            }

            next = !_checked.Value;
        }
        OnChange?.Invoke(next, ref details);
        if (!details.IsCanceled)
        {
            _checked.Set(next);
            Haptics.Answer(details.Pointer, Haptic.LightImpact);
        }
    }
}
