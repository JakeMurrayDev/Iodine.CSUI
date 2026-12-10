namespace Iodine.CSUI;

// Laid-out boxes that bindings read as signals (NodeLayout.BoundsIn): kept per node and ancestor, written after each
// layout that moves or resizes the node within the ancestor, and dropped when either is gone.
internal sealed partial class UiStore
{
    sealed class LayoutWatch(Node node, Node ancestor, Bounds now)
    {
        public readonly Node Node = node, Ancestor = ancestor;
        public readonly Signal<Bounds> Bounds = UI.Signal(now);
    }

    Dictionary<(Node, Node), LayoutWatch>? _watches;
    readonly List<LayoutWatch> _watchList = new();

    internal bool HasLayoutWatches => _watchList.Count != 0;

    internal Bounds WatchBounds(Node node, Node ancestor)
    {
        var key = (node, ancestor);
        if (!(_watches ??= new()).TryGetValue(key, out var w))
        {
            w = new LayoutWatch(node, ancestor, BoundsWithin(Check(node), ancestor.IsAlive ? Check(ancestor) : 0));
            _watches[key] = w;
            _watchList.Add(w);
        }
        return w.Bounds.Value;
    }

    /// <summary>The node's box, offset by its ancestors' up to <paramref name="ancestor"/> (the window when 0 or not an ancestor).</summary>
    internal Bounds BoundsWithin(int id, int ancestor)
    {
        var box = Tree.Box(id);
        float x = 0, y = 0;
        for (int n = id; n != 0 && n != ancestor; n = Tree.Parent(n))
        {
            var b = Tree.Box(n);
            x += b.X;
            y += b.Y;
        }
        return new Bounds(x, y, box.Width, box.Height);
    }

    /// <summary>
    /// After a layout: write each watched box that changed, which runs the bindings that read it. Returns whether any
    /// changed, so the window can lay out again for what they did.
    /// </summary>
    internal bool UpdateLayoutWatches()
    {
        bool changed = false;
        for (int i = _watchList.Count - 1; i >= 0; i--)
        {
            var w = _watchList[i];
            if (!w.Node.IsAlive || (w.Ancestor != default && !w.Ancestor.IsAlive))
            {
                _watches!.Remove((w.Node, w.Ancestor));
                _watchList.RemoveAt(i);
                continue;
            }
            var now = BoundsWithin(w.Node.Id, w.Ancestor.IsAlive ? w.Ancestor.Id : 0);
            if (now == w.Bounds.Peek()) continue;
            w.Bounds.Value = now;
            changed = true;
        }
        return changed;
    }
}

public static class NodeLayout
{
    /// <summary>
    /// Where <paramref name="node"/> was laid out, relative to <paramref name="ancestor"/>'s border box (the window's
    /// when it is <c>default</c>), read as a signal: a binding that reads it runs again when a layout moves or resizes
    /// the node within the ancestor, such as a tab list's indicator following the selected tab. The window lays out
    /// again in the same frame for what that binding changes, so it is never a frame behind. Scrolling doesn't move
    /// it: the box is where the node sits in the ancestor's content.
    /// </summary>
    public static Bounds BoundsIn(this Node node, Node ancestor = default) => node.Store.WatchBounds(node, ancestor);
}
