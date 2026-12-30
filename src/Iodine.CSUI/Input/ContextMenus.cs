namespace Iodine.CSUI;

public static partial class NodeExtensions
{
    /// <summary>Gives the node a context menu that the system draws.</summary>
    /// <remarks>
    /// On iOS holding a finger on the node lifts a picture of it and opens the menu beside it, as does a secondary click with an
    /// iPad's pointer. On macOS and Windows a right click opens it, or the menu key on Windows. Linux has no such menus, so an
    /// app that runs there draws its own, with a context menu of the headless package.
    /// <para>
    /// The menu's actions go from this node, not from the focused one. Its keyboard shortcuts aren't shown, and standard items
    /// (<see cref="NativeMenuItem.Standard"/>), which belong to the menu bar, are left out.
    /// </para>
    /// <para>
    /// One hold has one meaning: the innermost node under the finger that does something with it decides, whether by a native
    /// menu, by <see cref="Node.OnLongPress"/>, which a drawn context menu uses, or by a drag. On one node the menu goes with
    /// <see cref="DragOut{T}"/>, as in the system's own apps: the hold opens the menu, and moving on from there drags.
    /// </para>
    /// </remarks>
    /// <param name="node">The node.</param>
    /// <param name="menu">The menu. Its title, if it has one, stands above the items on iOS.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node NativeContextMenu(this Node node, NativeMenu menu) => node.NativeContextMenu(() => menu);

    /// <summary>Gives the node a context menu that the system draws, made each time it opens.</summary>
    /// <remarks><inheritdoc cref="NativeContextMenu(Node, NativeMenu)" path="/remarks"/></remarks>
    /// <param name="node">The node.</param>
    /// <param name="menu">Makes the menu as it opens, or gives <see langword="null"/> for none now.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node NativeContextMenu(this Node node, Func<NativeMenu?> menu)
    {
        node.Store.InputRef(node).Menu = menu;
        node.Store.HasNodeMenu = true;
        return node;
    }
}
