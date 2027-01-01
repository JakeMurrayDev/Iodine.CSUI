using C = Iodine.CSUI;

namespace Iodine.CSUI.Components;

/// <summary>Declares a composite group and connects its parts to the nearest root.</summary>
public static class Composite
{
    static readonly Context<C.Composite?> Scope = new();

    /// <summary>Gets the nearest composite group being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static C.Composite? Current => Scope.Value;

    static C.Composite Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Composite parts inside a matching Composite.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="orientation">The axis the keys move along, or null for both.</param>
    /// <param name="loop">Whether the arrow keys wrap.</param>
    /// <param name="homeAndEnd">Whether Home and End move to the first and last items.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Orientation? orientation = null, bool loop = true, bool homeAndEnd = false) =>
        Root(new C.Composite { Orientation = orientation, Loop = loop, HomeAndEnd = homeAndEnd }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(C.Composite component, Func<Node> build) => component.Root(UI.Provide(Scope, component, build));

    /// <inheritdoc cref="C.Composite.Item"/>
    public static Node Item(Node node, Func<bool>? disabled = null, bool focusableWhenDisabled = false, Func<bool>? active = null) =>
        Required.Item(node, disabled, focusableWhenDisabled, active);
}

/// <summary>Declares a virtual focus list and connects its parts to the nearest root.</summary>
public static class VirtualFocus
{
    static readonly Context<C.VirtualFocus?> Scope = new();

    /// <summary>Gets the nearest virtual focus list being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static C.VirtualFocus? Current => Scope.Value;

    static C.VirtualFocus Required => Current
        ?? throw new InvalidOperationException("Iodine: Build VirtualFocus parts inside a matching VirtualFocus.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build) => Root(new C.VirtualFocus(), build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(C.VirtualFocus component, Func<Node> build) => component.Root(UI.Provide(Scope, component, build));

    /// <inheritdoc cref="C.VirtualFocus.Item"/>
    public static Node Item(Node node) => Required.Item(node);

    /// <inheritdoc cref="C.VirtualFocus.Control"/>
    public static Node Control(Node node) => Required.Control(node);
}

/// <summary>Declares a selectable list and connects its parts to the nearest root.</summary>
/// <typeparam name="TKey">The type of the keys.</typeparam>
public static class SelectableList<TKey> where TKey : notnull
{
    /// <summary>Gets the nearest selectable list being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static C.SelectableList<TKey>? Current => ListScope.Key.Value as C.SelectableList<TKey>;

    static C.SelectableList<TKey> Required => Current
        ?? throw new InvalidOperationException("Iodine: Build SelectableList parts inside a matching SelectableList.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="items">The items in the list.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="selection">The selection, or null for single selection.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(IKeyedCollection<TKey> items, Func<Node> build, SelectionModel<TKey>? selection = null) =>
        Root(new C.SelectableList<TKey>(items, selection), build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(C.SelectableList<TKey> component, Func<Node> build) =>
        component.Root(UI.Provide(ListScope.Key, component, build));

    /// <inheritdoc cref="C.SelectableList{TKey}.Control"/>
    public static Node Control(Node node) => Required.Control(node);

    /// <inheritdoc cref="C.SelectableList{TKey}.Row(Node, TKey)"/>
    public static Node Row(Node node, TKey key) => Required.Row(node, key);

    /// <summary>Connects the row being built by a virtual list to its selection.</summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="node">The row.</param>
    /// <param name="key">Reads the key of an item.</param>
    /// <returns>The row.</returns>
    public static Node Row<T>(Node node, Func<T, TKey> key) => Required.Row(node, VirtualList<T>.Required, key);

    /// <inheritdoc cref="C.SelectableList{TKey}.Row(Node, Func{TKey})"/>
    public static Node Row(Node node, Func<TKey> key) => Required.Row(node, key);
}

/// <summary>Declares a popup and connects its parts to the nearest root.</summary>
public static class Popup
{
    static readonly Context<C.Popup?> Scope = new();

    /// <summary>Gets the nearest popup being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static C.Popup? Current => Scope.Value;

    static C.Popup Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Popup parts inside a matching Popup.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="open">The signal the component reads and updates.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="anchored">Whether the popup sits beside its trigger.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Signal<bool> open, Func<Node> build, bool anchored = true) =>
        Root(new C.Popup(open) { Anchored = anchored }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(C.Popup component, Func<Node> build) => UI.Provide(Scope, component, build);

    /// <inheritdoc cref="C.Popup.AddTrigger"/>
    public static PopupTrigger AddTrigger(Node node) => Required.AddTrigger(node);

    /// <inheritdoc cref="C.Popup.Portal"/>
    public static Node Portal(Func<Node> build, bool keepMounted = false) => Required.Portal(build, keepMounted);

    /// <inheritdoc cref="C.Popup.Positioner"/>
    public static Node Positioner(Node node, PositionerOptions? options = null) => Required.Positioner(node, options);

    /// <inheritdoc cref="C.Popup.Surface"/>
    public static Node Surface(Node node, Role role) => Required.Surface(node, role);

    /// <inheritdoc cref="C.Popup.Popover"/>
    public static Node Popover(Node node, Role role, PositionerOptions? options = null) => Required.Popover(node, role, options);

    /// <inheritdoc cref="C.Popup.Arrow"/>
    public static Node Arrow(Node node) => Required.Arrow(node);

    /// <inheritdoc cref="C.Popup.Backdrop"/>
    public static Node Backdrop(Node node, Func<bool>? passThrough = null, bool always = false) =>
        Required.Backdrop(node, passThrough, always);

    /// <inheritdoc cref="C.Popup.Viewport"/>
    public static Node Viewport(Node node) => Required.Viewport(node);

    /// <inheritdoc cref="C.Popup.Close"/>
    public static Node Close(Node node) => Required.Close(node);

    /// <inheritdoc cref="C.Popup.Answer"/>
    public static Node Answer(Node node, Func<CancellationToken, ValueTask<bool>> closing, Func<bool>? disabled = null) =>
        Required.Answer(node, closing, disabled);

    /// <inheritdoc cref="C.Popup.Submit"/>
    public static Node Submit(Node node, Func<CancellationToken, ValueTask<bool>>? closing = null, Func<bool>? disabled = null) =>
        Required.Submit(node, closing, disabled);

    /// <inheritdoc cref="C.Popup.Title"/>
    public static Node Title(Node node) => Required.Title(node);

    /// <inheritdoc cref="C.Popup.Description"/>
    public static Node Description(Node node) => Required.Description(node);
}

/// <summary>Declares a presence and connects its parts to the nearest root.</summary>
public static class Presence
{
    static readonly Context<C.Presence?> Scope = new();

    /// <summary>Gets the nearest presence being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static C.Presence? Current => Scope.Value;

    static C.Presence Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Presence parts inside a matching Presence.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="open">Reads whether the parts should be shown.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<bool> open, Func<Node> build) => Root(new C.Presence(open), build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(C.Presence component, Func<Node> build) => UI.Provide(Scope, component, build);

    /// <inheritdoc cref="C.Presence.Part"/>
    public static Node Part(Node node) => Required.Part(node);
}

internal static class ListScope
{
    internal static readonly Context<object?> Key = new();
    internal static readonly Context<object?> Row = new();
}
