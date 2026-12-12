using Iodine.CSUI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// Puts <see cref="NodeStates.Highlighted"/> on the row of a list's focused key as focus moves, rather than binding it on
/// every row, so a popup built as it opens keeps no binding or state for each row until one is highlighted.
/// </summary>
/// <typeparam name="TKey">The type of the list's keys.</typeparam>
/// <param name="list">The list whose focus the highlight follows.</param>
internal sealed class FocusHighlight<TKey>(SelectableList<TKey> list)
    where TKey : notnull
{
    Node _lit;
    Action? _follow;

    /// <summary>Follows focus until the scope it is called in ends: a popup's build, closed with it.</summary>
    public void Follow() => Reactive.Effect(_follow ??= Sync);

    /// <summary>Lights a row as it is made, when its key has focus.</summary>
    /// <param name="row">The row.</param>
    /// <param name="key">The row's key.</param>
    public void Made(Node row, TKey key)
    {
        using (Reactive.UntrackScope())
        {
            if (list.TryGetFocused(out var focused) && EqualityComparer<TKey>.Default.Equals(focused, key))
            {
                Light(row);
            }
        }
    }

    void Sync() => Light(list.TryGetFocused(out var key) ? list.RowOf(key) : default);

    void Light(Node row)
    {
        if (row == _lit)
        {
            return;
        }

        if (_lit.IsAlive)
        {
            _lit.State(NodeStates.Highlighted, false);
        }

        _lit = row;
        if (row.IsAlive)
        {
            row.State(NodeStates.Highlighted, true);
        }
    }
}
