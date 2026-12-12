using Iodine.CSUI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A button: a node that does something when pressed. Enter presses it on key down and Space on key up, as a native
/// button does, and a disabled one takes no presses.
/// <code>
/// new Button { Disabled = () => saving.Value, FocusableWhenDisabled = true }
///     .Root(Div().P(8).Child(Text("Save")).OnClick(_ => Save()));
/// </code>
/// </summary>
/// <remarks>
/// <see cref="FocusableWhenDisabled"/> keeps it in the Tab order while disabled, so focus doesn't jump away from a
/// button that is busy for a moment.
/// </remarks>
public sealed class Button
{
    /// <summary>Initializes a new instance of the <see cref="Button"/> class.</summary>
    public Button()
    {
    }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the button is disabled.</summary>
    /// <value>A function returning <see langword="true"/> while the button is disabled, or <see langword="null"/> if it never is.</value>
    /// <remarks>A disabled button takes no presses, and its <see cref="NodeStates.Disabled"/> styles apply.</remarks>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Gets or initializes a value indicating whether the button stays focusable and in the Tab order while disabled.</summary>
    /// <value><see langword="true"/> if it stays focusable while disabled; otherwise, <see langword="false"/>. The default is <see langword="false"/>.</value>
    public bool FocusableWhenDisabled { get; init; }

    /// <summary>Makes a node the button. Give it a click handler for what it does.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node)
    {
        node.Role(Role.Button).Focusable();
        return Parts.Button(node, Disabled, FocusableWhenDisabled, inGroup: false);
    }
}
