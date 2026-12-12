using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A control that turns a setting on or off at once: Wi-Fi, dark mode. Pressing it, or pressing Enter or Space while it
/// has focus, asks <see cref="OnChange"/> with the other value, then takes it unless the handler cancels. Its node
/// carries <see cref="NodeStates.Checked"/> while on, and a screen reader hears a switch that is on or off.
/// <code>
/// var wifi = new Switch(true);
/// Div().FlexRow().Gap(8).Children(
///     wifi.Root(Div().W(36).H(20).Child(wifi.Thumb(Div().W(16).H(16)))),
///     wifi.Label(Text("Wi-Fi")));
/// </code>
/// </summary>
public sealed class Switch
{
    readonly Signal<bool> _checked;
    Node _root, _label;

    /// <summary>A switch that keeps its own value, starting at <paramref name="checked"/>.</summary>
    public Switch(bool @checked = false) : this(Signal(@checked)) { }

    /// <summary>A switch whose value is <paramref name="checked"/>: it reads and sets that signal.</summary>
    public Switch(Signal<bool> @checked) => _checked = @checked;

    /// <summary>Whether it is on. Read as a signal.</summary>
    public bool Checked => _checked.Value;

    /// <summary>Whether it is disabled: it takes no presses or keys, and Tab passes it by. Read as a signal.</summary>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Whether it is read-only: it keeps its value but can still take focus. Read as a signal.</summary>
    public Func<bool>? ReadOnly { get; init; }

    /// <summary>Whether it must be on for its form to submit; said to assistive technology. Read as a signal.</summary>
    public Func<bool>? Required { get; init; }

    /// <summary>Asked before it changes, with the value it would take. Cancel to keep it as it is.</summary>
    public ChangeHandler<bool>? OnChange { get; init; }

    /// <summary>Make <paramref name="node"/> the switch.</summary>
    public Node Root(Node node)
    {
        _root = node;
        node.Role(Role.Switch).Checked(() => Checked).OnClick(e => Press(ChangeDetails.From(e)));
        if (ReadOnly is not null || Required is not null)
        {
            node.State(NodeStates.ReadOnly | NodeStates.Required, () => Parts.Flags(ReadOnly, Required));
        }

        Parts.Button(node, Disabled, focusableWhenDisabled: false, inGroup: false);
        if (_label.IsAlive)
        {
            node.LabelledBy(_label);
        }

        return node;
    }

    /// <summary>Make <paramref name="node"/> the part that slides: it has the switch's states, for its styles.</summary>
    public Node Thumb(Node node) => Parts.Mirror(node, PartStates, Disabled);

    /// <summary>Make <paramref name="node"/> the switch's label: pressing it presses the switch, and its text names it.</summary>
    public Node Label(Node node) => _label = Parts.Label(node, () => _root, Press);

    /// <summary>Turn it over from code, as a press does: <see cref="OnChange"/> is asked, and can cancel.</summary>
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
        }
    }
}
