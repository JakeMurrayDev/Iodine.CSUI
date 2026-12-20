using Iodine.CSUI;

using H = Iodine.Headless.CSUI;

namespace Iodine.Headless.CSUI.Components;

/// <summary>Declares a toolbar and connects its parts to the nearest root.</summary>
public static class Toolbar
{
    static readonly Context<H.Toolbar?> Scope = new();

    /// <summary>Gets the nearest toolbar being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Toolbar? Current => Scope.Value;

    static H.Toolbar Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Toolbar parts inside a matching Toolbar.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="orientation">The axis along which the controls run.</param>
    /// <param name="loop">Whether the arrow keys wrap.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Orientation orientation = Orientation.Horizontal, bool loop = true) =>
        Root(new H.Toolbar { Orientation = orientation, Loop = loop }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Toolbar component, Func<Node> build) => component.Root(UI.Provide(Scope, component, build));

    /// <inheritdoc cref="H.Toolbar.Button"/>
    public static Node Button(Node node, Func<bool>? disabled = null, bool focusableWhenDisabled = true) =>
        Required.Button(node, disabled, focusableWhenDisabled);

    /// <inheritdoc cref="H.Toolbar.Link"/>
    public static Node Link(Node node) => Required.Link(node);

    /// <inheritdoc cref="H.Toolbar.Input"/>
    public static Node Input(Node field, Func<bool>? disabled = null, bool focusableWhenDisabled = true) =>
        Required.Input(field, disabled, focusableWhenDisabled);

    /// <inheritdoc cref="H.Toolbar.Separator"/>
    public static Node Separator(Node node, Orientation? orientation = null) => Required.Separator(node, orientation);

    /// <summary>Builds a group of controls in this toolbar.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="disabled">Whether the group is disabled.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Group(Func<Node> build, Func<bool>? disabled = null) => ToolbarGroup.Root(Required.Group(disabled), build);
}

/// <summary>Declares a menubar and connects its parts to the nearest root.</summary>
public static class Menubar
{
    static readonly Context<H.Menubar?> Scope = new();

    /// <summary>Gets the nearest menubar being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Menubar? Current => Scope.Value;

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="orientation">The axis along which the controls run.</param>
    /// <param name="loop">Whether the arrow keys wrap.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Orientation orientation = Orientation.Horizontal, bool loop = true) =>
        Root(new H.Menubar { Orientation = orientation, Loop = loop }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Menubar component, Func<Node> build) => component.Root(UI.Provide(Scope, component, build));
}

/// <summary>Declares a navigation menu and connects its parts to the nearest root.</summary>
public static class NavigationMenu
{
    static readonly Context<H.NavigationMenu?> Scope = new();

    /// <summary>Gets the nearest navigation menu being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.NavigationMenu? Current => Scope.Value;

    static H.NavigationMenu Required => Current
        ?? throw new InvalidOperationException("Iodine: Build NavigationMenu parts inside a matching NavigationMenu.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="orientation">The axis along which the controls run.</param>
    /// <param name="parent">The enclosing navigation menu, if any.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Orientation orientation = Orientation.Horizontal, H.NavigationMenu? parent = null) =>
        Root(new H.NavigationMenu { Orientation = orientation, Parent = parent }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.NavigationMenu component, Func<Node> build) => component.Root(UI.Provide(Scope, component, build));

    /// <inheritdoc cref="H.NavigationMenu.List"/>
    public static Node List(Node node) => Required.List(node);

    /// <inheritdoc cref="H.NavigationMenu.Link"/>
    public static Node Link(Node node, Action<ClickEvent>? onClick = null, Func<bool>? active = null, bool closeOnClick = false) =>
        Required.Link(node, onClick, active, closeOnClick);

    /// <inheritdoc cref="H.NavigationMenu.Portal"/>
    public static Node Portal(Func<Node> build, bool keepMounted = false) => Required.Portal(build, keepMounted);

    /// <inheritdoc cref="H.NavigationMenu.Positioner"/>
    public static Node Positioner(Node node, PositionerOptions? options = null) => Required.Positioner(node, options);

    /// <inheritdoc cref="H.NavigationMenu.Popup"/>
    public static Node Popup(Node node) => Required.Popup(node);

    /// <inheritdoc cref="H.NavigationMenu.Viewport"/>
    public static Node Viewport(Node node) => Required.Viewport(node);

    /// <inheritdoc cref="H.NavigationMenu.Arrow"/>
    public static Node Arrow(Node node) => Required.Arrow(node);

    /// <inheritdoc cref="H.NavigationMenu.Backdrop"/>
    public static Node Backdrop(Node node) => Required.Backdrop(node);

    /// <summary>Builds an item and its trigger in this navigation menu.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="content">Builds the panel, or null for a link.</param>
    /// <param name="keepMounted">Whether the panel stays mounted while hidden.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Item(Func<Node> build, Func<Node>? content = null, bool keepMounted = false) =>
        NavigationMenuItem.Root(Required.Item(content, keepMounted), build);
}

/// <summary>Declares a navigation item and connects its parts to the nearest root.</summary>
public static class NavigationMenuItem
{
    static readonly Context<H.NavigationMenuItem?> Scope = new();

    /// <summary>Gets the nearest navigation item being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.NavigationMenuItem? Current => Scope.Value;

    static H.NavigationMenuItem Required => Current
        ?? throw new InvalidOperationException("Iodine: Build NavigationMenuItem parts inside a matching NavigationMenuItem.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.NavigationMenuItem component, Func<Node> build) =>
        component.Root(UI.Provide(Scope, component, build));

    /// <inheritdoc cref="H.NavigationMenuItem.Trigger"/>
    public static Node Trigger(Node node, Func<bool>? disabled = null) => Required.Trigger(node, disabled);

    /// <inheritdoc cref="H.NavigationMenuItem.Icon"/>
    public static Node Icon(Node node) => Required.Icon(node);
}

/// <summary>Declares a toolbar group and connects its parts to the nearest root.</summary>
public static class ToolbarGroup
{
    static readonly Context<H.ToolbarGroup?> Scope = new();

    /// <summary>Gets the nearest toolbar group being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.ToolbarGroup? Current => Scope.Value;

    static H.ToolbarGroup Required => Current
        ?? throw new InvalidOperationException("Iodine: Build ToolbarGroup parts inside a matching ToolbarGroup.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.ToolbarGroup component, Func<Node> build) => component.Root(UI.Provide(Scope, component, build));

    /// <inheritdoc cref="H.ToolbarGroup.Button"/>
    public static Node Button(Node node, Func<bool>? disabled = null, bool focusableWhenDisabled = true) =>
        Required.Button(node, disabled, focusableWhenDisabled);

    /// <inheritdoc cref="H.ToolbarGroup.Input"/>
    public static Node Input(Node field, Func<bool>? disabled = null, bool focusableWhenDisabled = true) =>
        Required.Input(field, disabled, focusableWhenDisabled);
}
