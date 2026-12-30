namespace Iodine.CSUI;

/// <summary>Provides the system's share sheet for a node.</summary>
public static class Sharing
{
    /// <summary>Shows the system's share sheet, pointing at the node on an iPad and a Mac.</summary>
    /// <param name="node">The node, such as the button that was pressed.</param>
    /// <param name="items">What to share.</param>
    /// <returns>A task that completes on the UI thread once the person has shared it or closed the sheet.</returns>
    /// <remarks>Look at <see cref="ShareSheet.IsSupported"/> first: Windows and Linux have none.</remarks>
    /// <exception cref="ArgumentException"><paramref name="items"/> is empty.</exception>
    /// <exception cref="InvalidOperationException">The node is in no window on a screen, or this isn't the UI thread.</exception>
    /// <exception cref="PlatformNotSupportedException">The platform has no share sheet.</exception>
    /// <example>
    /// <code>
    /// if (ShareSheet.IsSupported)
    ///     await button.Share(ShareItem.Text("Look at this"), ShareItem.Link(page));
    /// </code>
    /// </example>
    public static Task<ShareResult> Share(this Node node, params ShareItem[] items)
    {
        var window = node.Store.WindowOf(node)?.Host as PlatformWindow;
        return ShareSheet.IsSupported && window is null
            ? throw new InvalidOperationException("Iodine: Share from a node that is in a window: the sheet points at it.")
            : ShareSheet.Show(items, window, node.PlaceInWindow());
    }

    /// <summary>Where a node shows in its window now, without subscribing: what is scrolled out of sight is left out.</summary>
    static Bounds PlaceInWindow(this Node node)
    {
        using (UI.UntrackScope())
        {
            var at = node.WindowBounds();
            var shown = at.Box.Intersect(at.Clip);
            return shown.IsEmpty ? at.Box : shown;
        }
    }
}
