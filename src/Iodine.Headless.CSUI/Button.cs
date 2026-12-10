using Iodine.CSUI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A button: a node that does something when pressed. Enter presses it on key down and Space on key up, as a native
/// button does, and a disabled one takes no presses. <see cref="FocusableWhenDisabled"/> keeps it in the Tab order
/// while disabled, so focus doesn't jump away from a button that is busy for a moment.
/// <code>
/// new Button { Disabled = () => saving.Value, FocusableWhenDisabled = true }
///     .Root(Div().P(8).Child(Text("Save")).OnClick(_ => Save()));
/// </code>
/// </summary>
public sealed class Button
{
    /// <summary>Whether the button is disabled: it takes no presses, and its <see cref="NodeStates.Disabled"/> styles apply. Read as a signal.</summary>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Whether it stays focusable and in the Tab order while disabled. Off by default.</summary>
    public bool FocusableWhenDisabled { get; init; }

    /// <summary>Make <paramref name="node"/> the button. Give it a click handler for what it does.</summary>
    public Node Root(Node node)
    {
        node.Role(Role.Button).Focusable();
        return ButtonBehavior.Apply(node, Disabled, FocusableWhenDisabled, inComposite: false);
    }
}
