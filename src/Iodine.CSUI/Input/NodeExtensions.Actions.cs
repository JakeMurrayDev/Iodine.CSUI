namespace Iodine.CSUI;

public static partial class NodeExtensions
{
    /// <summary>
    /// Dispatches <paramref name="action"/> from a node up to the root of its window, to the nearest handler for its type
    /// (<see cref="OnAction{T}(Node, Action{T})"/>).
    /// </summary>
    /// <typeparam name="T">The type of the action.</typeparam>
    /// <param name="node">The node to start looking for a handler at. It need not have focus.</param>
    /// <param name="action">The action.</param>
    /// <returns><see langword="true"/> if a handler ran; otherwise, <see langword="false"/>, as for a node in no window.</returns>
    public static bool DispatchAction<T>(this Node node, T action) where T : class =>
        node.Store.WindowOf(node.Store.Check(node)) is { } window && window.DispatchAction(node, action);

    /// <summary>Returns whether an action of type <typeparamref name="T"/> dispatched from a node would find a handler now.</summary>
    /// <remarks>Read in a binding, it follows what the handlers' own conditions read. It doesn't follow handlers that come and go.</remarks>
    /// <typeparam name="T">The type of the action.</typeparam>
    /// <param name="node">The node to start looking for a handler at.</param>
    /// <returns><see langword="true"/> if a handler would run; otherwise, <see langword="false"/>, as for a node in no window.</returns>
    public static bool CanDispatch<T>(this Node node) where T : class =>
        node.Store.WindowOf(node.Store.Check(node)) is { } window && window.CanDispatch(TypeKey<T>.Id, node);
}
