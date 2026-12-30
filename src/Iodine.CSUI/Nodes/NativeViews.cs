namespace Iodine.CSUI;

/// <summary>Provides what tells whether a window can show the system's own views, as <see cref="UI.NativeView"/> does.</summary>
public static class NativeViews
{
    /// <summary>Gets a value indicating whether a node can show a view of the system's own here.</summary>
    /// <value><see langword="true"/> on iOS, iPadOS and macOS; <see langword="false"/> on Windows and Linux.</value>
    public static bool Supported => NativeItem.IsSupported;
}

public static partial class UI
{
    /// <summary>Makes a node that shows a view of the system's own, such as a map, a web view or a video player.</summary>
    /// <param name="view">The handle of the <c>UIView</c>, or on macOS of the <c>NSView</c>.</param>
    /// <returns>The new node.</returns>
    /// <remarks>
    /// <para>The view goes where the node does, in the same frame: its place, size, rounded corners, opacity and transform are
    /// the node's, and what clips the node clips it. What is drawn before the node lies under the view, and what is drawn after
    /// it above. It takes the pointer itself wherever nothing else that takes it lies above; with
    /// <see cref="NodeDrawing.PointerPassThrough(Node, bool)"/> it takes none.</para>
    /// <para>A view that does nothing with touches, such as a label, leaves them to the window, so the page still scrolls from
    /// it. While the view or something in it has the keyboard, keys go to it, except shortcuts with ⌘, which the window hears
    /// too.</para>
    /// <para>The node takes the size the view asks for unless the style gives it one, which a map or a web view needs.
    /// It keeps the view until the node is gone, so release your own reference once the node is made. The view belongs to one
    /// node at a time.</para>
    /// <para>On iOS a screen reader finds the view itself, and calls it by the node's label if the view has no name of its own.
    /// On macOS it finds the node.</para>
    /// <para>The framework's own blurs and glass can't read what a view shows. Glass that <see cref="GlassDrawing.Automatic"/>
    /// leaves to the framework becomes the system's over such a view, where the system has it.</para>
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="view"/> is zero.</exception>
    /// <exception cref="PlatformNotSupportedException">Windows here can't show such views: <see cref="NativeViews.Supported"/> is <see langword="false"/>.</exception>
    public static Node NativeView(nint view)
    {
        if (!NativeViews.Supported)
        {
            throw new PlatformNotSupportedException("Iodine: Only windows on iOS, iPadOS and macOS can show a view of the system's own.");
        }

        return view != 0 ? HostView(NativeItem.Hosting(view)) : throw new ArgumentException("Iodine: The view's handle is zero.", nameof(view));
    }

    internal static Node HostView(NativeItem item)
    {
        var store = UiStore.Current;
        var node = store.NewContent(new NodeContent { Kind = ContentKind.Native, Native = item });
        store.NativeNodes.Add(node);
        return node;
    }
}

internal sealed partial class UiStore
{
    /// <summary>The nodes that show views of the system's own.</summary>
    internal readonly List<Node> NativeNodes = [];

    void ForgetNative(int id)
    {
        for (int i = NativeNodes.Count - 1; i >= 0; i--)
        {
            if (NativeNodes[i].Id == id)
            {
                NativeNodes.RemoveAt(i);
            }
        }
    }
}
