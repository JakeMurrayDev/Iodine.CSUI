using Iodine.CSUI;

using H = Iodine.Headless.CSUI;

namespace Iodine.Headless.CSUI.Components;

/// <summary>Declares a switch and connects its parts to the nearest root.</summary>
public static class Switch
{
    static readonly Context<H.Switch?> Scope = new();

    /// <summary>Gets the nearest switch being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Switch? Current => Scope.Value;

    static H.Switch Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Switch parts inside a matching Switch.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="value">The signal to use, or null for the default state.</param>
    /// <param name="onChange">The handler asked before a change.</param>
    /// <param name="disabled">Whether the switch is disabled.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Signal<bool>? value = null, ChangeHandler<bool>? onChange = null,
        Func<bool>? disabled = null) =>
        Root(new H.Switch(value ?? UI.Signal(false)) { OnChange = onChange, Disabled = disabled }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Switch component, Func<Node> build) => component.Root(UI.Provide(Scope, component, build));

    /// <inheritdoc cref="H.Switch.Thumb"/>
    public static Node Thumb(Node node) => Required.Thumb(node);

    /// <inheritdoc cref="H.Switch.Label"/>
    public static Node Label(Node node) => Required.Label(node);
}

/// <summary>Declares a check box and connects its parts to the nearest root.</summary>
public static class Checkbox
{
    static readonly Context<H.Checkbox?> Scope = new();

    /// <summary>Gets the nearest check box being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Checkbox? Current => Scope.Value;

    static H.Checkbox Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Checkbox parts inside a matching Checkbox.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="value">The signal to use, or null for the default state.</param>
    /// <param name="onChange">The handler asked before a change.</param>
    /// <param name="required">Whether the box must be checked.</param>
    /// <param name="indeterminate">Whether the box shows a mixed state.</param>
    /// <param name="readOnly">Whether checking is read-only.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Signal<bool>? value = null, ChangeHandler<bool>? onChange = null,
        Func<bool>? required = null, Func<bool>? indeterminate = null, Func<bool>? readOnly = null) =>
        Root(new H.Checkbox(value ?? UI.Signal(false))
        {
            OnChange = onChange, Required = required, Indeterminate = indeterminate, ReadOnly = readOnly,
        }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Checkbox component, Func<Node> build) => component.Root(UI.Provide(Scope, component, build));

    /// <inheritdoc cref="H.Checkbox.Indicator"/>
    public static Node Indicator(Node into, Func<Node> build, bool keepMounted = false) =>
        Required.Indicator(into, build, keepMounted);

    /// <inheritdoc cref="H.Checkbox.Label"/>
    public static Node Label(Node node) => Required.Label(node);
}

/// <summary>Declares a collapsible and connects its parts to the nearest root.</summary>
public static class Collapsible
{
    static readonly Context<H.Collapsible?> Scope = new();

    /// <summary>Gets the nearest collapsible being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Collapsible? Current => Scope.Value;

    static H.Collapsible Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Collapsible parts inside a matching Collapsible.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="open">The signal to use, or null for the default state.</param>
    /// <param name="onChange">The handler asked before a change.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Signal<bool>? open = null, ChangeHandler<bool>? onChange = null) =>
        Root(new H.Collapsible(open ?? UI.Signal(false)) { OnChange = onChange }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Collapsible component, Func<Node> build) => component.Root(UI.Provide(Scope, component, build));

    /// <inheritdoc cref="H.Collapsible.Trigger"/>
    public static Node Trigger(Node node, Func<bool>? disabled = null) => Required.Trigger(node, disabled);

    /// <inheritdoc cref="H.Collapsible.Panel"/>
    public static Node Panel(Node into, Func<Node> build, bool keepMounted = false) => Required.Panel(into, build, keepMounted);
}

/// <summary>Declares a number field and connects its parts to the nearest root.</summary>
public static class NumberField
{
    static readonly Context<H.NumberFieldBase?> Scope = new();

    /// <summary>Gets the nearest field for a number being built, of either kind.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.NumberFieldBase? Current => Scope.Value;

    static H.NumberFieldBase Required => Current
        ?? throw new InvalidOperationException("Iodine: Build NumberField and DecimalField parts inside a matching NumberField.Root or DecimalField.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="value">The signal to use, or null for the default state.</param>
    /// <param name="onChange">The handler asked before a change.</param>
    /// <param name="min">The lower bound.</param>
    /// <param name="max">The upper bound.</param>
    /// <param name="step">The normal step.</param>
    /// <param name="smallStep">The fine step.</param>
    /// <param name="largeStep">The coarse step.</param>
    /// <param name="snapOnStep">Whether to snap to step multiples.</param>
    /// <param name="allowWheelScrub">Whether the wheel changes the focused field.</param>
    /// <param name="format">The number format.</param>
    /// <param name="onCommit">The handler for a committed value.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Signal<double?>? value = null, ChangeHandler<double?>? onChange = null,
        double? min = null, double? max = null, double step = 1, double smallStep = 0.1, double largeStep = 10,
        bool snapOnStep = false, bool allowWheelScrub = false, H.NumberFormat? format = null,
        CommitHandler<double?>? onCommit = null) =>
        Root(new H.NumberField(value ?? UI.Signal<double?>(null))
        {
            OnChange = onChange, Min = min, Max = max, Step = step, SmallStep = smallStep, LargeStep = largeStep,
            SnapOnStep = snapOnStep, AllowWheelScrub = allowWheelScrub, Format = format ?? H.NumberFormat.Decimal, OnCommit = onCommit,
        }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.NumberFieldBase component, Func<Node> build) => component.Root(UI.Provide(Scope, component, build));

    /// <inheritdoc cref="H.NumberFieldBase.Group"/>
    public static Node Group(Node node) => Required.Group(node);

    /// <inheritdoc cref="H.NumberFieldBase.Input"/>
    public static Node Input(Node field) => Required.Input(field);

    /// <inheritdoc cref="H.NumberFieldBase.Increment"/>
    public static Node Increment(Node node) => Required.Increment(node);

    /// <inheritdoc cref="H.NumberFieldBase.Decrement"/>
    public static Node Decrement(Node node) => Required.Decrement(node);

    /// <inheritdoc cref="H.NumberFieldBase.ScrubArea"/>
    public static Node ScrubArea(Node node, Orientation direction = Orientation.Horizontal, float pixelSensitivity = 2) =>
        Required.ScrubArea(node, direction, pixelSensitivity);
}

/// <summary>Declares a field for a decimal number and connects its parts to the nearest root.</summary>
/// <remarks>Its parts are <see cref="NumberField"/>'s too, so that one function builds the look of both.</remarks>
public static class DecimalField
{
    /// <summary>Gets the nearest field for a number being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.NumberFieldBase? Current => NumberField.Current;

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="value">The signal to use, or null for the default state.</param>
    /// <param name="onChange">The handler asked before a change.</param>
    /// <param name="min">The lower bound.</param>
    /// <param name="max">The upper bound.</param>
    /// <param name="step">The normal step.</param>
    /// <param name="smallStep">The fine step.</param>
    /// <param name="largeStep">The coarse step.</param>
    /// <param name="snapOnStep">Whether to snap to step multiples.</param>
    /// <param name="allowWheelScrub">Whether the wheel changes the focused field.</param>
    /// <param name="format">The number format.</param>
    /// <param name="onCommit">The handler for a committed value.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Signal<decimal?>? value = null, ChangeHandler<decimal?>? onChange = null,
        decimal? min = null, decimal? max = null, decimal step = 1, decimal smallStep = 0.1m, decimal largeStep = 10,
        bool snapOnStep = false, bool allowWheelScrub = false, H.NumberFormat? format = null,
        CommitHandler<decimal?>? onCommit = null) =>
        Root(new H.DecimalField(value ?? UI.Signal<decimal?>(null))
        {
            OnChange = onChange, Min = min, Max = max, Step = step, SmallStep = smallStep, LargeStep = largeStep,
            SnapOnStep = snapOnStep, AllowWheelScrub = allowWheelScrub, Format = format ?? H.NumberFormat.Decimal, OnCommit = onCommit,
        }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.DecimalField component, Func<Node> build) => NumberField.Root(component, build);

    /// <inheritdoc cref="H.NumberFieldBase.Group"/>
    public static Node Group(Node node) => NumberField.Group(node);

    /// <inheritdoc cref="H.NumberFieldBase.Input"/>
    public static Node Input(Node field) => NumberField.Input(field);

    /// <inheritdoc cref="H.NumberFieldBase.Increment"/>
    public static Node Increment(Node node) => NumberField.Increment(node);

    /// <inheritdoc cref="H.NumberFieldBase.Decrement"/>
    public static Node Decrement(Node node) => NumberField.Decrement(node);

    /// <inheritdoc cref="H.NumberFieldBase.ScrubArea"/>
    public static Node ScrubArea(Node node, Orientation direction = Orientation.Horizontal, float pixelSensitivity = 2) =>
        NumberField.ScrubArea(node, direction, pixelSensitivity);
}

/// <summary>Declares a slider and connects its parts to the nearest root.</summary>
public static class Slider
{
    static readonly Context<H.Slider?> Scope = new();

    /// <summary>Gets the nearest slider being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Slider? Current => Scope.Value;

    static H.Slider Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Slider parts inside a matching Slider.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="value">The signal to use, or null for the default state.</param>
    /// <param name="onChange">The handler asked before a change.</param>
    /// <param name="min">The lower bound.</param>
    /// <param name="max">The upper bound.</param>
    /// <param name="step">The normal step.</param>
    /// <param name="largeStep">The coarse step, or null for a tenth of the range in whole steps.</param>
    /// <param name="orientation">The axis of the slider.</param>
    /// <param name="endValue">The second thumb for a range slider.</param>
    /// <param name="collision">How thumbs move when they meet.</param>
    /// <param name="minStepsBetweenValues">The minimum gap in steps.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Signal<double>? value = null, ChangeHandler<ReadOnlySpan<double>>? onChange = null,
        double min = 0, double max = 100, double step = 1, double? largeStep = null,
        Orientation orientation = Orientation.Horizontal, Signal<double>? endValue = null,
        H.ThumbCollision collision = H.ThumbCollision.Push, int minStepsBetweenValues = 0) =>
        Root(new H.Slider(endValue is null ? new[] { value ?? UI.Signal(0d) } : [value ?? UI.Signal(0d), endValue])
        {
            OnChange = onChange, Min = min, Max = max, Step = step, LargeStep = largeStep ?? H.Slider.TenthOf(min, max, step), Orientation = orientation,
            Collision = collision, MinStepsBetweenValues = minStepsBetweenValues,
        }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Slider component, Func<Node> build) => component.Root(UI.Provide(Scope, component, build));

    /// <inheritdoc cref="H.Slider.Label"/>
    public static Node Label(Node node) => Required.Label(node);

    /// <inheritdoc cref="H.Slider.ValueText"/>
    public static Node ValueText() => Required.ValueText();

    /// <inheritdoc cref="H.Slider.Control"/>
    public static Node Control(Node node) => Required.Control(node);

    /// <inheritdoc cref="H.Slider.Track"/>
    public static Node Track(Node node) => Required.Track(node);

    /// <inheritdoc cref="H.Slider.Indicator"/>
    public static Node Indicator(Node node) => Required.Indicator(node);

    /// <inheritdoc cref="H.Slider.Thumb"/>
    public static Node Thumb(Node node, int index = -1, Func<bool>? disabled = null) => Required.Thumb(node, index, disabled);
}

/// <summary>Declares a splitter and connects its panes and divider to the nearest root.</summary>
public static class Splitter
{
    static readonly Context<H.Splitter?> Scope = new();

    /// <summary>Gets the nearest splitter being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Splitter? Current => Scope.Value;

    static H.Splitter Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Splitter parts inside a matching Splitter.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="size">The signal holding the sized pane's width, or its height, in pixels.</param>
    /// <param name="min">The least size of that pane.</param>
    /// <param name="max">The greatest size of that pane.</param>
    /// <param name="minRest">The least size of the other pane.</param>
    /// <param name="usual">The size a double click goes back to, or null for the one the signal holds now.</param>
    /// <param name="orientation">Which way the panes follow each other.</param>
    /// <param name="sizesSecond">Whether the pane sized comes after the divider.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Signal<float> size, float min = 0, float max = float.PositiveInfinity, float minRest = 0,
        float? usual = null, Orientation orientation = Orientation.Horizontal, bool sizesSecond = false) =>
        Root(new H.Splitter(size)
        {
            Min = min, Max = max, MinRest = minRest, Usual = usual ?? size.Peek(), Orientation = orientation, SizesSecond = sizesSecond,
        }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Splitter component, Func<Node> build) => component.Root(UI.Provide(Scope, component, build));

    /// <inheritdoc cref="H.Splitter.Pane"/>
    public static Node Pane(Node node) => Required.Pane(node);

    /// <inheritdoc cref="H.Splitter.Rest"/>
    public static Node Rest(Node node) => Required.Rest(node);

    /// <inheritdoc cref="H.Splitter.Handle"/>
    public static Node Handle(Node node) => Required.Handle(node);
}

/// <summary>Declares a wheel and connects its rows to the nearest root.</summary>
public static class Wheel
{
    static readonly Context<H.Wheel?> Scope = new();

    /// <summary>Gets the nearest wheel being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Wheel? Current => Scope.Value;

    static H.Wheel Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Wheel parts inside a matching Wheel.Root.");

    /// <summary>Builds a root and provides it to the rows built inside.</summary>
    /// <param name="row">The signal that holds the number of the chosen row, from 0.</param>
    /// <param name="count">A function that gives how many rows there are, read as a signal.</param>
    /// <param name="build">Builds the root node and its rows.</param>
    /// <param name="rowText">A function from a row's number to its text, or <see langword="null"/> to say the number.</param>
    /// <param name="rowHeight">How high a row is, in logical pixels.</param>
    /// <param name="loops">Whether the first row comes after the last.</param>
    /// <param name="onChange">The handler asked before another row is chosen.</param>
    /// <param name="disabled">A function that says whether the wheel is disabled.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Signal<int> row, Func<int> count, Func<Node> build, Func<int, string>? rowText = null, float rowHeight = 32,
        bool loops = false, ChangeHandler<int>? onChange = null, Func<bool>? disabled = null) =>
        Root(new H.Wheel(row, count) { RowText = rowText, RowHeight = rowHeight, Loops = loops, OnChange = onChange, Disabled = disabled }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its rows.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Wheel component, Func<Node> build) => component.Root(UI.Provide(Scope, component, build));

    /// <inheritdoc cref="H.Wheel.Rows"/>
    public static Node Rows(Node into, int shown, Func<H.WheelRow, Node> build) => Required.Rows(into, shown, build);
}

/// <summary>Declares a one-time code field and connects its parts to the nearest root.</summary>
public static class OtpField
{
    static readonly Context<H.OtpField?> Scope = new();

    /// <summary>Gets the nearest one-time code field being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.OtpField? Current => Scope.Value;

    static H.OtpField Required => Current
        ?? throw new InvalidOperationException("Iodine: Build OtpField parts inside a matching OtpField.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="length">The number of slots.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="value">The code, or null to start empty.</param>
    /// <param name="validation">Which characters the field accepts.</param>
    /// <param name="normalize">How to normalize input.</param>
    /// <param name="onChange">The handler asked before a change.</param>
    /// <param name="onComplete">The handler for a completed code.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(int length, Func<Node> build, Signal<string>? value = null,
        H.OtpValidation validation = H.OtpValidation.Numeric, Func<string, string>? normalize = null,
        ChangeHandler<string>? onChange = null, CommitHandler<string>? onComplete = null) =>
        Root(new H.OtpField(length, value ?? UI.Signal(""))
        {
            Validation = validation, Normalize = normalize, OnChange = onChange, OnComplete = onComplete,
        }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.OtpField component, Func<Node> build) => component.Root(UI.Provide(Scope, component, build));

    /// <inheritdoc cref="H.OtpField.Label"/>
    public static Node Label(Node node) => Required.Label(node);

    /// <inheritdoc cref="H.OtpField.Input"/>
    public static Node Input(Node field) => Required.Input(field);
}
