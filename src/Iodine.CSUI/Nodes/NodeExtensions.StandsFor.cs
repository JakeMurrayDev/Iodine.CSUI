namespace Iodine.CSUI;

public static partial class NodeExtensions
{
    /// <summary>
    /// Makes the node stand for a control, so that what an app does with the node reaches the control: a box that holds a
    /// field and its title stands for the field.
    /// </summary>
    /// <param name="node">The node an app is given, such as the box around the control.</param>
    /// <param name="control">The control, which may itself stand for another.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="control"/> is <paramref name="node"/>, or stands for it.</exception>
    /// <remarks>
    /// <para>The control takes the name and the description given to the node (<see cref="Label(Node, string)"/>,
    /// <see cref="LabelledBy"/>, <see cref="Description(Node, string)"/>, <see cref="DescribedBy(Node, Node)"/>), and the
    /// focus asked of it. <see cref="Node.CanFocus"/>, <see cref="Node.IsFocused"/> and <see cref="Node.OnFocus"/> tell of
    /// the control's.</para>
    /// <para>The states a form gives the node, such as <see cref="NodeStates.Invalid"/> and <see cref="NodeStates.Required"/>,
    /// and the look of <see cref="NodeStates.Disabled"/>, are the control's too, and those of each node between them that
    /// stands for it, so that whichever of them draws the border can show them. Assistive technology hears them from the
    /// control alone.</para>
    /// <para>Everything else, such as its size, its place and its key handlers, stays the node's own. A name that the control has
    /// from another node by now, such as a title over it, is taken to be there for want of a better one: a name the app
    /// gives wins over it.</para>
    /// </remarks>
    public static Node StandsFor(this Node node, Node control)
    {
        node.Store.SetStandsFor(node, control);
        return node;
    }
}
