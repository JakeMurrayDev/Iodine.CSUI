using C = Iodine.CSUI;

namespace Iodine.CSUI.Components;

/// <summary>Declares a form and connects its parts to the nearest root.</summary>
public static class Form
{
    /// <summary>Gets the nearest form being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static C.Form? Current => C.Form.Current;

    static C.Form Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Form parts inside a matching Form.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="node">The node holding the content.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="onSubmit">The action to run after successful validation.</param>
    /// <param name="timing">When to show validation messages.</param>
    /// <param name="errorFocus">Where focus goes on a failed submit.</param>
    /// <param name="onReset">Restores the initial values.</param>
    /// <returns>The node holding the content.</returns>
    public static Node Root(Node node, Func<Node> build, Func<CancellationToken, ValueTask>? onSubmit = null,
        FormValidationTiming timing = FormValidationTiming.OnSubmit, FormErrorFocus errorFocus = FormErrorFocus.Summary, Action? onReset = null) =>
        new C.Form { OnSubmit = onSubmit, Timing = timing, ErrorFocus = errorFocus, OnReset = onReset }.Root(node, build);

    /// <inheritdoc cref="C.Form.SubmitButton"/>
    public static Node SubmitButton(Node node) => Required.SubmitButton(node);

    /// <inheritdoc cref="C.Form.ErrorSummary"/>
    public static Node ErrorSummary(Node node) => Required.ErrorSummary(node);

    /// <inheritdoc cref="C.Form.ErrorSummaryTitle"/>
    public static Node ErrorSummaryTitle(Node node) => Required.ErrorSummaryTitle(node);

    /// <inheritdoc cref="C.Form.ErrorLink"/>
    public static Node ErrorLink(Node node, FormError error) => Required.ErrorLink(node, error);
}

/// <summary>Declares a form group and connects its parts to the nearest root.</summary>
public static class FormGroup
{
    /// <summary>Gets the nearest form group being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static C.FormGroup? Current => C.FormGroup.Current;

    static C.FormGroup Required => Current
        ?? throw new InvalidOperationException("Iodine: Build FormGroup parts inside a matching FormGroup.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="node">The node holding the content.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="reveal">Shows the fields before focusing one.</param>
    /// <returns>The node holding the content.</returns>
    public static Node Root(Node node, Func<Node> build, Action? reveal = null) =>
        new C.FormGroup { Reveal = reveal }.Root(node, build);

    /// <inheritdoc cref="C.FormGroup.Legend"/>
    public static Node Legend(Node node) => Required.Legend(node);

    /// <inheritdoc cref="C.FormGroup.Description"/>
    public static Node Description(Node node) => Required.Description(node);
}

/// <summary>Declares a field and connects its parts to the nearest root.</summary>
public static class FormField
{
    static readonly Context<C.FormField?> Scope = new();

    /// <summary>Gets the nearest field being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static C.FormField? Current => Scope.Value;

    static C.FormField Required => Current
        ?? throw new InvalidOperationException("Iodine: Build FormField parts inside a matching FormField.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="name">The name validators report messages for.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="required">Whether a value is required.</param>
    /// <param name="validate">Checks the value and returns its first error, if any.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(string name, Func<Node> build, bool required = false, Func<string?>? validate = null) =>
        UI.Provide(Scope, new C.FormField(name) { Required = required, Validate = validate }, build);

    /// <inheritdoc cref="C.FormField.Control{T}"/>
    public static Node Control<T>(Node node, Func<T> value) => Required.Control(node, value);

    /// <inheritdoc cref="C.FormField.Label"/>
    public static Node Label(Node node) => Required.Label(node);

    /// <inheritdoc cref="C.FormField.Description"/>
    public static Node Description(Node node) => Required.Description(node);

    /// <inheritdoc cref="C.FormField.ErrorText"/>
    public static Node ErrorText(Node node) => Required.ErrorText(node);
}
