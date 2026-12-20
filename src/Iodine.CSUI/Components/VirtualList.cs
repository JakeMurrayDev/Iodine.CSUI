using C = Iodine.CSUI;

namespace Iodine.CSUI.Components;

/// <summary>Builds virtual rows whose parts read the nearest row, including after the row is reused.</summary>
/// <typeparam name="T">The type of the items.</typeparam>
public static class VirtualList<T>
{
    /// <summary>Gets the row being built.</summary>
    /// <value>The nearest row, or null outside a matching list. Read its item and index in bindings.</value>
    public static VirtualRow<T>? Current => ListScope.Row.Value as VirtualRow<T>;

    /// <summary>Builds a virtual list with a scope for each reusable row.</summary>
    /// <param name="items">Reads the items.</param>
    /// <param name="itemSize">The estimated size of a row along the scrolling axis.</param>
    /// <param name="build">Builds a row once, with <see cref="Current"/> available to its parts.</param>
    /// <param name="overscan">The extra rows to keep at each end.</param>
    /// <param name="orientation">The scrolling axis.</param>
    /// <returns>The list.</returns>
    public static C.VirtualList<T> Root(Func<IReadOnlyList<T>> items, float itemSize, Func<Node> build, int overscan = 4,
        Orientation orientation = Orientation.Vertical) =>
        UI.VirtualList(items, itemSize, row => UI.Provide(ListScope.Row, row, build), overscan, orientation);

    /// <summary>Returns a signal that follows the current row's item as the list scrolls.</summary>
    /// <typeparam name="TKey">The type of the key.</typeparam>
    /// <typeparam name="TValue">The type of the value saved for an item.</typeparam>
    /// <param name="state">The state to read and write.</param>
    /// <returns>The signal for this row.</returns>
    public static Signal<TValue> State<TKey, TValue>(RowState<T, TKey, TValue> state) where TKey : notnull =>
        state.For(Required);

    /// <summary>Gets the row a virtual item needs.</summary>
    /// <value>The current row.</value>
    /// <exception cref="InvalidOperationException">No matching row is being built.</exception>
    public static VirtualRow<T> Required => Current
        ?? throw new InvalidOperationException("Iodine: Build virtual items inside a matching VirtualList.Root row.");
}
