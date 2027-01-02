namespace Iodine.CSUI;

public static partial class NodeExtensions
{
    /// <summary>
    /// Keeps a node that takes no room, such as a popup's portal, just after this one: wherever this node is put, the other
    /// goes with it.
    /// </summary>
    /// <remarks>
    /// <para>A method that gives a node a popup can then return that node itself, and it grows, shrinks and fills its
    /// parent as it did without one:</para>
    /// <code>
    /// static Node Hinted(Node button, Popup hint) =&gt; button.FollowedBy(hint.Portal(() =&gt; …));
    ///
    /// Div().FlexRow().Children(Hinted(Button("Save"), hint).Flex1(), Button("Cancel"));
    /// </code>
    /// <para>Just after the node is where a popup belongs: Tab goes from the trigger into it, a screen reader finds it
    /// there, and keys and actions in it reach the nodes around the trigger. What follows a part of a text goes after the
    /// whole text. It is freed with the node. A second one goes after the first.</para>
    /// </remarks>
    /// <param name="node">The node to follow.</param>
    /// <param name="follower">The node that follows it, which is in no parent yet, and is fixed or absolute.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="follower"/> takes room in a layout.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="follower"/> has a parent.</exception>
    public static Node FollowedBy(this Node node, Node follower)
    {
        node.Store.Follow(node, follower);
        return node;
    }
}
