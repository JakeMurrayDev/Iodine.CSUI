using Iodine.CSUI;

using H = Iodine.Headless.CSUI;

namespace Iodine.Headless.CSUI.Components;

/// <summary>Declares tabs whose parts belong to the nearest root, including panels built later.</summary>
/// <remarks>
/// <code>
/// Tabs.Root(() => Div().Children(
///     Tabs.List(Div().FlexRow().Children(Tabs.Tab(Text("One"), 1), Tabs.Tab(Text("Two"), 2))),
///     Tabs.Panel(Div(), 1, () => Text("First")),
///     Tabs.Panel(Div(), 2, () => Text("Second"))));
/// </code>
/// </remarks>
public static class Tabs
{
    static readonly Context<ITabParts?> Scope = new();

    static ITabParts Parts => Scope.Value ?? throw new InvalidOperationException("Iodine: Build tab parts inside Tabs.Root.");

    /// <summary>Gets the tabs being built.</summary>
    /// <typeparam name="T">The type of the tab values.</typeparam>
    /// <returns>The nearest tabs, or <see langword="null"/> outside tabs or if their values have another type.</returns>
    public static H.Tabs<T>? Current<T>() => Scope.Value as H.Tabs<T>;

    /// <summary>Builds integer tabs with the first enabled tab selected.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The root node.</returns>
    public static Node Root(Func<Node> build) => Root<int>(build);

    /// <summary>Builds tabs with the first enabled tab selected.</summary>
    /// <typeparam name="T">The type of the tab values.</typeparam>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The root node.</returns>
    public static Node Root<T>(Func<Node> build) => Root(new H.Tabs<T>(), build);

    /// <summary>Builds tabs with an initial selection.</summary>
    /// <typeparam name="T">The type of the tab values.</typeparam>
    /// <param name="value">The initially selected value.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The root node.</returns>
    public static Node Root<T>(T value, Func<Node> build) => Root(new H.Tabs<T>(value), build);

    /// <inheritdoc cref="Root{T}(Signal{T}, Func{Node}, Orientation, bool, bool, ChangeHandler{T})"/>
    public static Node Root<T>(Signal<T> value, Func<Node> build) => Root(new H.Tabs<T>(value), build);

    /// <summary>Builds tabs that read and update a selection signal.</summary>
    /// <typeparam name="T">The type of the tab values.</typeparam>
    /// <param name="value">The selected value.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="orientation">The axis of the list.</param>
    /// <param name="activateOnFocus">Whether moving focus selects the tab.</param>
    /// <param name="loop">Whether the arrow keys wrap.</param>
    /// <param name="onChange">The handler asked before a selection changes.</param>
    /// <returns>The root node.</returns>
    public static Node Root<T>(Signal<T> value, Func<Node> build, Orientation orientation = Orientation.Horizontal,
        bool activateOnFocus = false, bool loop = true, ChangeHandler<T>? onChange = null) =>
        Root(new H.Tabs<T>(value) { Orientation = orientation, ActivateOnFocus = activateOnFocus, Loop = loop, OnChange = onChange }, build);

    /// <summary>Builds the parts of an existing set of tabs.</summary>
    /// <typeparam name="T">The type of the tab values.</typeparam>
    /// <param name="tabs">The tabs with their options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The root node.</returns>
    public static Node Root<T>(H.Tabs<T> tabs, Func<Node> build) => tabs.Root(UI.Provide(Scope, tabs, build));

    /// <inheritdoc cref="H.Tabs{T}.List"/>
    public static Node List(Node node) => Parts.List(node);

    /// <summary>Makes a tab in the nearest set of tabs.</summary>
    /// <typeparam name="T">The type of the tab values.</typeparam>
    /// <param name="node">The tab button.</param>
    /// <param name="value">The value that selects this tab.</param>
    /// <param name="disabled">Whether the tab is disabled.</param>
    /// <returns>The tab button.</returns>
    public static Node Tab<T>(Node node, T value, Func<bool>? disabled = null) => Require<T>().Tab(node, value, disabled);

    /// <inheritdoc cref="H.Tabs{T}.Indicator"/>
    public static Node Indicator(Node node) => Parts.Indicator(node);

    /// <summary>Builds a panel for a tab in the nearest set of tabs, when <paramref name="mount"/> says.</summary>
    /// <typeparam name="T">The type of the tab values.</typeparam>
    /// <param name="into">The container.</param>
    /// <param name="value">The value that shows this panel.</param>
    /// <param name="build">Builds the panel.</param>
    /// <param name="mount">When the panel is built, and whether it stays while another tab is selected.</param>
    /// <returns>The container.</returns>
    public static Node Panel<T>(Node into, T value, Func<Node> build, H.PanelMount mount = H.PanelMount.WhileSelected) =>
        Require<T>().Panel(into, value, build, mount);

    static H.Tabs<T> Require<T>() => Parts as H.Tabs<T>
        ?? throw new InvalidOperationException("Iodine: The tab value must have the same type as the nearest Tabs.Root.");
}

internal interface ITabParts
{
    Node List(Node node);
    Node Indicator(Node node);
}
