using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>What a node inside a list's row is to the row, for presses, focus and keys.</summary>
internal enum RowPart : byte
{
    /// <summary>It doesn't say: a node that takes focus or hears clicks is a control, and any other is as what is around it.</summary>
    None,

    /// <summary>A part of the row: what is pressed there presses the row.</summary>
    Row,

    /// <summary>A control of its own, which keeps its presses and keys from the row.</summary>
    Control,

    /// <summary>The row's selection box, which turns the row's selection on and off.</summary>
    Box,

    /// <summary>It is in a popup that opens from inside the list, such as a row's menu, and no part of the list.</summary>
    Apart,
}

/// <summary>Provides the mark that says whose a press inside a list's row is.</summary>
public static class RowParts
{
    /// <summary>Says whether a press on the node, inside a row of a <see cref="SelectableList{TKey}"/>, is the row's.</summary>
    /// <param name="node">The node, inside the row.</param>
    /// <param name="presses"><see langword="true"/> if a press on it selects the row, as one on the row's text does;
    /// <see langword="false"/> if the press is the node's own.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Without it, a node in a row that takes focus or has a click handler is a control: its presses are its own, and neither
    /// select the row nor give it focus, and so are the keys it uses. All else is a part of the row, a table's cells
    /// (<see cref="Role.Cell"/>, <see cref="Role.RowHeader"/>) among it even when they hear clicks, but for what is in a
    /// popup that opens from inside it, which is no part of the list. Mark a node that hears
    /// clicks for some other reason with <see langword="true"/>, and one that does something with a press without hearing
    /// clicks, such as a handle dragged by <see cref="Node.OnMouseDown"/>, with <see langword="false"/>. What is inside the
    /// node is as the node, but for the controls and the marks in it.
    /// </remarks>
    public static Node PressesRow(this Node node, bool presses = true)
    {
        node.Store.InputRef(node).RowPart = presses ? RowPart.Row : RowPart.Control;
        return node;
    }
}

/// <summary>What knows which nodes are the rows of a list.</summary>
internal interface IRowHolder
{
    bool IsRow(Node node);

    /// <summary>The item whose row a node is in, or null for none, in <paramref name="spare"/> if that can hold it.</summary>
    ItemInList? ItemAround(Node node, ItemInList? spare);
}

internal sealed partial class UiStore
{
    Dictionary<Node, IRowHolder>? _rowHolders;

    /// <summary><paramref name="root"/> is the container of the rows <paramref name="holder"/> knows.</summary>
    internal void HoldRows(Node root, IRowHolder holder) => (_rowHolders ??= new())[root] = holder;

    internal void DropRows(Node root) => _rowHolders!.Remove(root);

    /// <summary>The lists shown, by their containers. There is one at least, as a list asks it.</summary>
    internal IRowMenus? RowMenusOf(Node root) => _rowHolders is not null && _rowHolders.TryGetValue(root, out var holder) ? holder as IRowMenus : null;

    internal Dictionary<Node, IRowHolder>.ValueCollection RowHolders => _rowHolders!.Values;

    /// <summary>What a node says it is to the row it is in, or a popup's place in the tree, or a control if it takes focus or hears clicks and is no cell.</summary>
    internal RowPart RowPartOf(int id)
    {
        var flags = Ui[id].Flags;
        ref var input = ref InputOf(id);
        if (!Unsafe.IsNullRef(ref input) && input.RowPart != RowPart.None)
        {
            return input.RowPart;
        }

        if (_popups is not null && _popups.ContainsKey(id))
        {
            return RowPart.Apart;
        }

        return (flags & (UiFlags.Click | UiFlags.Focusable)) == 0 ? RowPart.None
            : AccessOf(id)?.Role is Role.Cell or Role.RowHeader ? RowPart.Row
            : RowPart.Control;
    }

    /// <summary>Whether a node is the row of a list that knows it.</summary>
    internal bool IsRow(Node node)
    {
        if (_rowHolders is not { Count: > 0 } holders)
        {
            return false;
        }

        for (var n = node.Parent; n.IsAlive; n = n.Parent)
        {
            if (holders.TryGetValue(n, out var holder) && holder.IsRow(node))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The item of the innermost list that a node is in a row of, or null for none.</summary>
    internal ItemInList? ItemAround(Node node, ItemInList? spare)
    {
        if (_rowHolders is not { Count: > 0 } holders)
        {
            return null;
        }

        for (var n = node.Parent; n.IsAlive; n = n.Parent)
        {
            if (holders.TryGetValue(n, out var holder) && holder.ItemAround(node, spare) is { } item)
            {
                return item;
            }
        }

        return null;
    }
}
