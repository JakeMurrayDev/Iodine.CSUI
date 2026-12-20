using Iodine.CSUI;

using H = Iodine.Headless.CSUI;

namespace Iodine.Headless.CSUI.Components;

/// <summary>Declares a stack of notifications. Each toast's parts read the toast its viewport is building.</summary>
public static class Toast
{
    static readonly Context<(H.Toasts? Manager, H.Toast? Item)> Scope = new();

    /// <summary>Gets the notification manager provided around this part of the tree.</summary>
    /// <value>The nearest manager, or <see langword="null"/> outside a provider.</value>
    public static H.Toasts? Manager => Scope.Value.Manager;

    /// <summary>Gets the notification being built by the nearest viewport.</summary>
    /// <value>The notification, or <see langword="null"/> outside a notification.</value>
    public static H.Toast? Current => Scope.Value.Item;

    static (H.Toasts Manager, H.Toast Item) Parts => Scope.Value is ({ } manager, { } item)
        ? (manager, item)
        : throw new InvalidOperationException("Iodine: Build toast parts inside Toast.Viewport.");

    /// <summary>Provides a manager for notifications, including the viewport that shows them.</summary>
    /// <param name="build">Builds the content.</param>
    /// <param name="manager">The manager, or null to create one.</param>
    /// <returns>The content.</returns>
    public static Node Provider(Func<Node> build, H.Toasts? manager = null) =>
        UI.Provide(Scope, (manager ?? new H.Toasts(), null), build);

    /// <summary>Makes a node the region where the notifications appear.</summary>
    /// <param name="node">The region.</param>
    /// <param name="build">Builds one notification, with its parts.</param>
    /// <returns>The region.</returns>
    public static Node Viewport(Node node, Func<Node> build)
    {
        var manager = Manager ?? throw new InvalidOperationException("Iodine: Build Toast.Viewport inside Toast.Provider.");
        return manager.Viewport(node, item => UI.Provide(Scope, (manager, item), build));
    }

    /// <summary>Makes a node the notification being built.</summary>
    /// <param name="node">The notification.</param>
    /// <param name="swipe">The directions a swipe closes it in.</param>
    /// <returns>The notification.</returns>
    public static Node Root(Node node, SwipeDirection[]? swipe = null)
    {
        var (manager, item) = Parts;
        return manager.Root(item, node, swipe);
    }

    /// <inheritdoc cref="H.Toasts.Content"/>
    public static Node Content(Node node)
    {
        var (manager, item) = Parts;
        return manager.Content(item, node);
    }

    /// <inheritdoc cref="H.Toasts.Title"/>
    public static Node Title(Node? node = null)
    {
        var (manager, item) = Parts;
        return manager.Title(item, node);
    }

    /// <inheritdoc cref="H.Toasts.Description"/>
    public static Node Description(Node? node = null)
    {
        var (manager, item) = Parts;
        return manager.Description(item, node);
    }

    /// <inheritdoc cref="H.Toasts.Action"/>
    public static Node Action(Node? node = null)
    {
        var (manager, item) = Parts;
        return manager.Action(item, node);
    }

    /// <inheritdoc cref="H.Toasts.Close(H.Toast, Node)"/>
    public static Node Close(Node node)
    {
        var (manager, item) = Parts;
        return manager.Close(item, node);
    }

    /// <inheritdoc cref="H.Toasts.Positioner"/>
    public static Node Positioner(Node node, PositionerOptions? options = null)
    {
        var (manager, item) = Parts;
        return manager.Positioner(item, node, options);
    }

    /// <inheritdoc cref="H.Toasts.Arrow"/>
    public static Node Arrow(Node node)
    {
        var (manager, item) = Parts;
        return manager.Arrow(item, node);
    }
}
