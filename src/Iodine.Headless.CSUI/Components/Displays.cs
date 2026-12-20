using Iodine.CSUI;

using H = Iodine.Headless.CSUI;

namespace Iodine.Headless.CSUI.Components;

/// <summary>Declares a progress bar and connects its parts to the nearest root.</summary>
public static class Progress
{
    static readonly Context<H.Progress?> Scope = new();

    /// <summary>Gets the nearest progress bar being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Progress? Current => Scope.Value;

    static H.Progress Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Progress parts inside a matching Progress.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="value">Reads the value to show.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<double?> value, Func<Node> build) => Root(new H.Progress(value), build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Progress component, Func<Node> build) => component.Root(UI.Provide(Scope, component, build));

    /// <inheritdoc cref="H.Progress.Track"/>
    public static Node Track(Node node) => Required.Track(node);

    /// <inheritdoc cref="H.Progress.Indicator"/>
    public static Node Indicator(Node node) => Required.Indicator(node);

    /// <inheritdoc cref="H.Progress.Value"/>
    public static Node Value(Func<string, double?, string>? render = null) => Required.Value(render);

    /// <inheritdoc cref="H.Progress.Label"/>
    public static Node Label(Node node) => Required.Label(node);
}

/// <summary>Declares a meter and connects its parts to the nearest root.</summary>
public static class Meter
{
    static readonly Context<H.Meter?> Scope = new();

    /// <summary>Gets the nearest meter being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Meter? Current => Scope.Value;

    static H.Meter Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Meter parts inside a matching Meter.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="value">Reads the value to show.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="format">How to display the value.</param>
    /// <param name="valueText">How to describe the value to assistive technology.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<double> value, Func<Node> build, Func<double, string>? format = null,
        Func<string, double, string>? valueText = null) =>
        Root(new H.Meter(value) { Format = format, ValueText = valueText }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Meter component, Func<Node> build) => component.Root(UI.Provide(Scope, component, build));

    /// <inheritdoc cref="H.Meter.Track"/>
    public static Node Track(Node node) => Required.Track(node);

    /// <inheritdoc cref="H.Meter.Indicator"/>
    public static Node Indicator(Node node) => Required.Indicator(node);

    /// <inheritdoc cref="H.Meter.Value"/>
    public static Node Value(Func<string, double, string>? render = null) => Required.Value(render);

    /// <inheritdoc cref="H.Meter.Label"/>
    public static Node Label(Node node) => Required.Label(node);
}

/// <summary>Declares an avatar and connects its parts to the nearest root.</summary>
public static class Avatar
{
    static readonly Context<H.Avatar?> Scope = new();

    /// <summary>Gets the nearest avatar being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Avatar? Current => Scope.Value;

    static H.Avatar Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Avatar parts inside a matching Avatar.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build) => Root(new H.Avatar(), build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Avatar component, Func<Node> build) => component.Root(UI.Provide(Scope, component, build));

    /// <inheritdoc cref="H.Avatar.Image"/>
    public static Node Image(Node into, Func<string?> path, Func<string?>? alt = null, ImageFit fit = ImageFit.Cover,
        bool keepMounted = false, Action<ImageLoadingStatus>? onStatusChange = null, Func<string, CancellationToken, Task<ImageData>>? load = null) =>
        Required.Image(into, path, alt, fit, keepMounted, onStatusChange, load);

    /// <inheritdoc cref="H.Avatar.ImageFrom"/>
    public static Node ImageFrom(Node into, Func<ImageData?> image, Func<string?>? alt = null,
        ImageFit fit = ImageFit.Cover, bool keepMounted = false) =>
        Required.ImageFrom(into, image, alt, fit, keepMounted);

    /// <inheritdoc cref="H.Avatar.Fallback"/>
    public static Node Fallback(Node into, Func<Node> build, TimeSpan delay = default) => Required.Fallback(into, build, delay);
}

/// <summary>Declares a scroll area and connects its parts to the nearest root.</summary>
public static class ScrollArea
{
    static readonly Context<H.ScrollArea?> Scope = new();

    /// <summary>Gets the nearest scroll area being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.ScrollArea? Current => Scope.Value;

    static H.ScrollArea Required => Current
        ?? throw new InvalidOperationException("Iodine: Build ScrollArea parts inside a matching ScrollArea.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build) => Root(new H.ScrollArea(), build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.ScrollArea component, Func<Node> build) => component.Root(UI.Provide(Scope, component, build));

    /// <inheritdoc cref="H.ScrollArea.Viewport"/>
    public static Node Viewport(Node node) => Required.Viewport(node);

    /// <inheritdoc cref="H.ScrollArea.Content"/>
    public static Node Content(Node node) => Required.Content(node);

    /// <inheritdoc cref="H.ScrollArea.Scrollbar"/>
    public static Node Scrollbar(Node node, Orientation orientation = Orientation.Vertical, bool keepMounted = false) =>
        Required.Scrollbar(node, orientation, keepMounted);

    /// <inheritdoc cref="H.ScrollArea.Thumb"/>
    public static Node Thumb(Node node, Orientation orientation = Orientation.Vertical) => Required.Thumb(node, orientation);

    /// <inheritdoc cref="H.ScrollArea.Corner"/>
    public static Node Corner(Node node) => Required.Corner(node);
}
