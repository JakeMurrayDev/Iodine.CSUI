namespace Iodine.CSUI;

/// <summary>Provides whether a node is one that text is typed in.</summary>
public static class TextEditors
{
    /// <summary>Returns a value indicating whether the node is a text field or a text area, which takes what is typed and has a <see cref="Node.Selection"/>.</summary>
    /// <param name="node">The node, such as the one that has focus.</param>
    /// <returns><see langword="true"/> if text is typed in the node; otherwise, <see langword="false"/>, as for selectable text.</returns>
    public static bool IsTextEditor(this Node node) => node.IsAlive && (node.Store.Ui[node.Id].Flags & UiFlags.Editor) != 0;
}
