using Iodine.CSUI;

using H = Iodine.Headless.CSUI;

namespace Iodine.Headless.CSUI.Components;

/// <summary>Declares a dialog and connects its parts to the nearest root.</summary>
public static class Dialog
{
    static readonly Context<H.Dialog?> Scope = new();

    /// <summary>Gets the nearest dialog being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Dialog? Current => Scope.Value;

    static H.Dialog Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Dialog parts inside a matching Dialog.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="open">The signal to use, or null for the default state.</param>
    /// <param name="onChange">The handler asked before a change.</param>
    /// <param name="modal">The focus and pointer restrictions.</param>
    /// <param name="disablePointerDismissal">Whether to ignore presses outside the dialog.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Signal<bool>? open = null, ChangeHandler<bool>? onChange = null,
        PopupModal modal = PopupModal.Modal, bool disablePointerDismissal = false) =>
        Root(new H.Dialog(open ?? UI.Signal(false))
        {
            OnChange = onChange, Modal = modal, DisablePointerDismissal = disablePointerDismissal,
        }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Dialog component, Func<Node> build) => UI.Provide(Scope, component, build);

    /// <inheritdoc cref="H.Dialog.Trigger"/>
    public static Node Trigger(Node node, Func<bool>? disabled = null) => Required.Trigger(node, disabled);

    /// <inheritdoc cref="H.Dialog.Portal"/>
    public static Node Portal(Func<Node> build, bool keepMounted = false) => Required.Portal(build, keepMounted);

    /// <inheritdoc cref="H.Dialog.Backdrop"/>
    public static Node Backdrop(Node node, bool forceRender = false) => Required.Backdrop(node, forceRender);

    /// <inheritdoc cref="H.Dialog.Viewport"/>
    public static Node Viewport(Node node) => Required.Viewport(node);

    /// <inheritdoc cref="H.Dialog.Popup"/>
    public static Node Popup(Node node) => Required.Popup(node);

    /// <inheritdoc cref="H.Dialog.Title"/>
    public static Node Title(Node node) => Required.Title(node);

    /// <inheritdoc cref="H.Dialog.Description"/>
    public static Node Description(Node node) => Required.Description(node);

    /// <inheritdoc cref="H.Dialog.Close"/>
    public static Node Close(Node node, Func<bool>? disabled = null) => Required.Close(node, disabled);

    /// <inheritdoc cref="H.Dialog.Answer"/>
    public static Node Answer(Node node, Func<CancellationToken, ValueTask<bool>> closing, Func<bool>? disabled = null) =>
        Required.Answer(node, closing, disabled);

    /// <inheritdoc cref="H.Dialog.Submit"/>
    public static Node Submit(Node node, Func<CancellationToken, ValueTask<bool>>? closing = null, Func<bool>? disabled = null) =>
        Required.Submit(node, closing, disabled);
}

/// <summary>Declares an alert dialog and connects its parts to the nearest root.</summary>
public static class AlertDialog
{
    static readonly Context<H.AlertDialog?> Scope = new();

    /// <summary>Gets the nearest alert dialog being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.AlertDialog? Current => Scope.Value;

    static H.AlertDialog Required => Current
        ?? throw new InvalidOperationException("Iodine: Build AlertDialog parts inside a matching AlertDialog.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="open">The signal to use, or null for the default state.</param>
    /// <param name="onChange">The handler asked before a change.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Signal<bool>? open = null, ChangeHandler<bool>? onChange = null) =>
        Root(new H.AlertDialog(open ?? UI.Signal(false)) { OnChange = onChange }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.AlertDialog component, Func<Node> build) => UI.Provide(Scope, component, build);

    /// <inheritdoc cref="H.AlertDialog.Trigger"/>
    public static Node Trigger(Node node, Func<bool>? disabled = null) => Required.Trigger(node, disabled);

    /// <inheritdoc cref="H.AlertDialog.Portal"/>
    public static Node Portal(Func<Node> build, bool keepMounted = false) => Required.Portal(build, keepMounted);

    /// <inheritdoc cref="H.AlertDialog.Backdrop"/>
    public static Node Backdrop(Node node, bool forceRender = false) => Required.Backdrop(node, forceRender);

    /// <inheritdoc cref="H.AlertDialog.Viewport"/>
    public static Node Viewport(Node node) => Required.Viewport(node);

    /// <inheritdoc cref="H.AlertDialog.Popup"/>
    public static Node Popup(Node node) => Required.Popup(node);

    /// <inheritdoc cref="H.AlertDialog.Title"/>
    public static Node Title(Node node) => Required.Title(node);

    /// <inheritdoc cref="H.AlertDialog.Description"/>
    public static Node Description(Node node) => Required.Description(node);

    /// <inheritdoc cref="H.AlertDialog.Close"/>
    public static Node Close(Node node, Func<bool>? disabled = null) => Required.Close(node, disabled);

    /// <inheritdoc cref="H.AlertDialog.Answer"/>
    public static Node Answer(Node node, Func<CancellationToken, ValueTask<bool>> closing, Func<bool>? disabled = null) =>
        Required.Answer(node, closing, disabled);
}

/// <summary>Declares a popover and connects its parts to the nearest root.</summary>
public static class Popover
{
    static readonly Context<H.Popover?> Scope = new();

    /// <summary>Gets the nearest popover being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Popover? Current => Scope.Value;

    static H.Popover Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Popover parts inside a matching Popover.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="open">The signal to use, or null for the default state.</param>
    /// <param name="onChange">The handler asked before a change.</param>
    /// <param name="modal">The focus and pointer restrictions.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Signal<bool>? open = null, ChangeHandler<bool>? onChange = null,
        PopupModal modal = PopupModal.None) =>
        Root(new H.Popover(open ?? UI.Signal(false)) { OnChange = onChange, Modal = modal }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Popover component, Func<Node> build) => UI.Provide(Scope, component, build);

    /// <inheritdoc cref="H.Popover.Trigger"/>
    public static Node Trigger(Node node, bool openOnHover = false, TimeSpan? delay = null,
        TimeSpan? closeDelay = null, Func<bool>? disabled = null) =>
        Required.Trigger(node, openOnHover, delay, closeDelay, disabled);

    /// <inheritdoc cref="H.Popover.Portal"/>
    public static Node Portal(Func<Node> build, bool keepMounted = false) => Required.Portal(build, keepMounted);

    /// <inheritdoc cref="H.Popover.Positioner"/>
    public static Node Positioner(Node node, PositionerOptions? options = null) => Required.Positioner(node, options);

    /// <inheritdoc cref="H.Popover.Popup"/>
    public static Node Popup(Node node) => Required.Popup(node);

    /// <inheritdoc cref="H.Popover.Viewport"/>
    public static Node Viewport(Node node, Func<Node, Node> content) => Required.Viewport(node, content);

    /// <inheritdoc cref="H.Popover.Arrow"/>
    public static Node Arrow(Node node) => Required.Arrow(node);

    /// <inheritdoc cref="H.Popover.Backdrop"/>
    public static Node Backdrop(Node node) => Required.Backdrop(node);

    /// <inheritdoc cref="H.Popover.Title"/>
    public static Node Title(Node node) => Required.Title(node);

    /// <inheritdoc cref="H.Popover.Description"/>
    public static Node Description(Node node) => Required.Description(node);

    /// <inheritdoc cref="H.Popover.Close"/>
    public static Node Close(Node node, Func<bool>? disabled = null) => Required.Close(node, disabled);
}

/// <summary>Declares a tooltip and connects its parts to the nearest root.</summary>
public static class Tooltip
{
    static readonly Context<H.Tooltip?> Scope = new();

    /// <summary>Gets the nearest tooltip being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Tooltip? Current => Scope.Value;

    static H.Tooltip Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Tooltip parts inside a matching Tooltip.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="open">The signal to use, or null for the default state.</param>
    /// <param name="onChange">The handler asked before a change.</param>
    /// <param name="group">The group sharing the opening delay.</param>
    /// <param name="trackCursorAxis">The axes on which to follow the pointer.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Signal<bool>? open = null, ChangeHandler<bool>? onChange = null,
        H.TooltipGroup? group = null, CursorAxis trackCursorAxis = CursorAxis.None) =>
        Root(new H.Tooltip(open ?? UI.Signal(false))
        {
            OnChange = onChange, Group = group, TrackCursorAxis = trackCursorAxis,
        }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Tooltip component, Func<Node> build) => UI.Provide(Scope, component, build);

    /// <inheritdoc cref="H.Tooltip.Trigger"/>
    public static Node Trigger(Node node, TimeSpan? delay = null, TimeSpan? closeDelay = null,
        bool closeOnClick = true, Func<bool>? disabled = null) =>
        Required.Trigger(node, delay, closeDelay, closeOnClick, disabled);

    /// <inheritdoc cref="H.Tooltip.Portal"/>
    public static Node Portal(Func<Node> build, bool keepMounted = false) => Required.Portal(build, keepMounted);

    /// <inheritdoc cref="H.Tooltip.Positioner"/>
    public static Node Positioner(Node node, PositionerOptions? options = null) => Required.Positioner(node, options);

    /// <inheritdoc cref="H.Tooltip.Popup"/>
    public static Node Popup(Node node) => Required.Popup(node);

    /// <inheritdoc cref="H.Tooltip.Viewport"/>
    public static Node Viewport(Node node, Func<Node, Node> content) => Required.Viewport(node, content);

    /// <inheritdoc cref="H.Tooltip.Arrow"/>
    public static Node Arrow(Node node) => Required.Arrow(node);
}

/// <summary>Declares a preview card and connects its parts to the nearest root.</summary>
public static class PreviewCard
{
    static readonly Context<H.PreviewCard?> Scope = new();

    /// <summary>Gets the nearest preview card being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.PreviewCard? Current => Scope.Value;

    static H.PreviewCard Required => Current
        ?? throw new InvalidOperationException("Iodine: Build PreviewCard parts inside a matching PreviewCard.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="open">The signal to use, or null for the default state.</param>
    /// <param name="onChange">The handler asked before a change.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Signal<bool>? open = null, ChangeHandler<bool>? onChange = null) =>
        Root(new H.PreviewCard(open ?? UI.Signal(false)) { OnChange = onChange }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.PreviewCard component, Func<Node> build) => UI.Provide(Scope, component, build);

    /// <inheritdoc cref="H.PreviewCard.Trigger"/>
    public static Node Trigger(Node node, TimeSpan? delay = null, TimeSpan? closeDelay = null) =>
        Required.Trigger(node, delay, closeDelay);

    /// <inheritdoc cref="H.PreviewCard.Portal"/>
    public static Node Portal(Func<Node> build, bool keepMounted = false) => Required.Portal(build, keepMounted);

    /// <inheritdoc cref="H.PreviewCard.Positioner"/>
    public static Node Positioner(Node node, PositionerOptions? options = null) => Required.Positioner(node, options);

    /// <inheritdoc cref="H.PreviewCard.Popup"/>
    public static Node Popup(Node node) => Required.Popup(node);

    /// <inheritdoc cref="H.PreviewCard.Viewport"/>
    public static Node Viewport(Node node, Func<Node, Node> content) => Required.Viewport(node, content);

    /// <inheritdoc cref="H.PreviewCard.Arrow"/>
    public static Node Arrow(Node node) => Required.Arrow(node);

    /// <inheritdoc cref="H.PreviewCard.Backdrop"/>
    public static Node Backdrop(Node node) => Required.Backdrop(node);
}

/// <summary>Declares a drawer and connects its parts to the nearest root.</summary>
public static class Drawer
{
    static readonly Context<H.Drawer?> Scope = new();

    /// <summary>Gets the nearest drawer being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Drawer? Current => Scope.Value;

    static H.Drawer Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Drawer parts inside a matching Drawer.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="open">The signal to use, or null for the default state.</param>
    /// <param name="onChange">The handler asked before a change.</param>
    /// <param name="swipeDirection">The direction that closes the drawer.</param>
    /// <param name="snapPoints">The positions where the drawer can rest.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Signal<bool>? open = null, ChangeHandler<bool>? onChange = null,
        SwipeDirection swipeDirection = SwipeDirection.Down, IReadOnlyList<float>? snapPoints = null) =>
        Root(new H.Drawer(open ?? UI.Signal(false))
        {
            OnChange = onChange, SwipeDirection = swipeDirection, SnapPoints = snapPoints,
        }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Drawer component, Func<Node> build) => UI.Provide(Scope, component, build);

    /// <inheritdoc cref="H.Drawer.Trigger"/>
    public static Node Trigger(Node node, Func<bool>? disabled = null) => Required.Trigger(node, disabled);

    /// <inheritdoc cref="H.Drawer.Portal"/>
    public static Node Portal(Func<Node> build, bool keepMounted = false) => Required.Portal(build, keepMounted);

    /// <inheritdoc cref="H.Drawer.Backdrop"/>
    public static Node Backdrop(Node node, bool forceRender = false) => Required.Backdrop(node, forceRender);

    /// <inheritdoc cref="H.Drawer.Viewport"/>
    public static Node Viewport(Node node) => Required.Viewport(node);

    /// <inheritdoc cref="H.Drawer.Popup"/>
    public static Node Popup(Node node) => Required.Popup(node);

    /// <inheritdoc cref="H.Drawer.Title"/>
    public static Node Title(Node node) => Required.Title(node);

    /// <inheritdoc cref="H.Drawer.Description"/>
    public static Node Description(Node node) => Required.Description(node);

    /// <inheritdoc cref="H.Drawer.Close(Node, Func{bool})"/>
    public static Node Close(Node node, Func<bool>? disabled = null) => Required.Close(node, disabled);

    /// <inheritdoc cref="H.Drawer.Answer"/>
    public static Node Answer(Node node, Func<CancellationToken, ValueTask<bool>> closing, Func<bool>? disabled = null) =>
        Required.Answer(node, closing, disabled);

    /// <inheritdoc cref="H.Drawer.Submit"/>
    public static Node Submit(Node node, Func<CancellationToken, ValueTask<bool>>? closing = null, Func<bool>? disabled = null) =>
        Required.Submit(node, closing, disabled);

    /// <inheritdoc cref="H.Drawer.Content"/>
    public static Node Content(Node node) => Required.Content(node);

    /// <inheritdoc cref="H.Drawer.SwipeArea"/>
    public static Node SwipeArea(Node node) => Required.SwipeArea(node);
}

/// <summary>Declares a drawer provider and connects its parts to the nearest root.</summary>
public static class DrawerProvider
{
    /// <summary>Gets the nearest drawer provider being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.DrawerProvider? Current => H.DrawerProvider.Current.Value;

    static H.DrawerProvider Required => Current
        ?? throw new InvalidOperationException("Iodine: Build DrawerProvider parts inside a matching DrawerProvider.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build) => new H.DrawerProvider().Root(build);

    /// <inheritdoc cref="H.DrawerProvider.Indent"/>
    public static Node Indent(Node node) => Required.Indent(node);

    /// <inheritdoc cref="H.DrawerProvider.IndentBackground"/>
    public static Node IndentBackground(Node node) => Required.IndentBackground(node);
}
