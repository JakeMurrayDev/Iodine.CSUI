using Iodine.CSUI;

using H = Iodine.Headless.CSUI;

namespace Iodine.Headless.CSUI.Components;

/// <summary>Declares a button on a node.</summary>
public static class Button
{
    /// <summary>Makes the node a button.</summary>
    /// <param name="node">The button.</param>
    /// <param name="disabled">Whether the button is disabled.</param>
    /// <param name="focusableWhenDisabled">Whether the disabled button keeps its Tab stop.</param>
    /// <returns>The button.</returns>
    public static Node Root(Node node, Func<bool>? disabled = null, bool focusableWhenDisabled = false) =>
        new H.Button { Disabled = disabled, FocusableWhenDisabled = focusableWhenDisabled }.Root(node);
}

/// <summary>Declares a toggle button.</summary>
public static class Toggle
{
    /// <summary>Makes a node a toggle.</summary>
    /// <param name="node">The toggle.</param>
    /// <param name="pressed">The signal that holds whether it is pressed, initially off by default.</param>
    /// <param name="disabled">Whether the toggle is disabled.</param>
    /// <param name="onChange">The handler asked before a change.</param>
    /// <returns>The toggle.</returns>
    public static Node Root(Node node, Signal<bool>? pressed = null, Func<bool>? disabled = null, ChangeHandler<bool>? onChange = null) =>
        new H.Toggle(pressed ?? UI.Signal(false)) { Disabled = disabled, OnChange = onChange }.Root(node);
}

/// <summary>Declares a text input.</summary>
public static class Input
{
    /// <summary>Connects a text field or area to the value it edits.</summary>
    /// <param name="field">The field or area.</param>
    /// <param name="value">The signal that holds the text, initially empty by default.</param>
    /// <param name="disabled">Whether the field is disabled.</param>
    /// <param name="onChange">The handler asked before an edit.</param>
    /// <returns>The field or area.</returns>
    public static Node Root(Node field, Signal<string>? value = null, Func<bool>? disabled = null, ChangeHandler<string>? onChange = null) =>
        new H.Input(value ?? UI.Signal("")) { Disabled = disabled, OnChange = onChange }.Root(field);
}

/// <summary>Declares a separator.</summary>
public static class Separator
{
    /// <inheritdoc cref="H.Separator.Root"/>
    public static Node Root(Node node, Orientation orientation = Orientation.Horizontal) => H.Separator.Root(node, orientation);
}
