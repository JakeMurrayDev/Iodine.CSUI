namespace Iodine.CSUI;

/// <summary>Remembers what had focus, by its item where it is in a list's row, which may show another item by the time it is asked for.</summary>
/// <remarks>
/// A <see cref="Popup"/> keeps what had focus before it in one of these. Use one of your own in a part that takes focus by itself and acts
/// on what had it before, as a menu bar does.
/// </remarks>
public sealed class FocusMemory
{
    Node _node;
    ItemInList? _item;
    bool _inList;

    /// <summary>Initializes a new instance of the <see cref="FocusMemory"/> class.</summary>
    /// <remarks>It remembers nothing until <see cref="Note"/> is called.</remarks>
    public FocusMemory()
    {
    }

    /// <summary>Gets the node remembered, as it is now.</summary>
    /// <value>
    /// The node. Where it was in a row of a <see cref="SelectableList{TKey}"/> that shows another item now, or none, the row that shows the
    /// item it was of, or the list while no row does. The default node, if nothing is remembered, the node was freed or the item isn't in the
    /// list any more.
    /// </value>
    public Node Node => !_inList ? _node.IsAlive ? _node : default : _item!.Shows(_node) ? _node : _item.Now;

    /// <summary>Gets a value indicating whether the node was in the row of an item that isn't in the list any more.</summary>
    /// <value><see langword="true"/> if the item has gone and the list hasn't; otherwise, <see langword="false"/>.</value>
    /// <remarks>What is about the item has nothing left to act on then. The list itself may have made another item the current one.</remarks>
    public bool ItemHasGone => _inList && _item!.HasGone;

    /// <summary>The node to give focus back to: the list, once the item has gone from it, which gives focus to the item in its place.</summary>
    internal Node Returns => ItemHasGone ? _item!.List : Node;

    /// <summary>Remembers a node, in place of the one before.</summary>
    /// <param name="node">The node that has focus, or the default node for none.</param>
    public void Note(Node node)
    {
        _node = node;
        var item = node.IsAlive ? node.Store.ItemAround(node, _item) : null;
        _inList = item is not null;
        if (item is not null)
        {
            _item = item;
        }
        else
        {
            _item?.Forget();
        }
    }

    /// <summary>Forgets the node.</summary>
    public void Clear() => Note(default);
}

/// <summary>An item of a list, which goes on being it while the list's rows show other items.</summary>
internal abstract class ItemInList
{
    /// <summary>The row that shows the item now, or the list while none does; or no node, once the item has gone.</summary>
    public abstract Node Now { get; }

    /// <summary>The list's container.</summary>
    public abstract Node List { get; }

    /// <summary>Whether the item isn't in the list any more, while the list is there.</summary>
    public abstract bool HasGone { get; }

    /// <summary>Whether a node is in the row that shows the item, in view or not.</summary>
    public abstract bool Shows(Node node);

    /// <summary>Lets go of the list and the item, to be another one's.</summary>
    public abstract void Forget();
}
