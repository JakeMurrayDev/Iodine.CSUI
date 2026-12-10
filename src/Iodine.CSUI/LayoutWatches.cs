namespace Iodine.CSUI;

// Laid-out boxes that bindings read as signals (NodeLayout.BoundsIn): kept per node and ancestor, written after each
// layout that moves or resizes the node within the ancestor, and dropped when either is gone. Scroll views' states
// (NodeLayout.ScrollState) likewise, per view, written after layout and whenever the view's offset is set.
internal sealed partial class UiStore
{
    sealed class LayoutWatch(Node node, Node ancestor, Bounds now)
    {
        public readonly Node Node = node, Ancestor = ancestor;
        public readonly Signal<Bounds> Bounds = UI.Signal(now);
    }

    Dictionary<(Node, Node), LayoutWatch>? _watches;
    readonly List<LayoutWatch> _watchList = new();

    sealed class ScrollWatch(Node node, ScrollState now)
    {
        public readonly Node Node = node;
        public readonly Signal<ScrollState> State = UI.Signal(now);
    }

    Dictionary<int, ScrollWatch>? _scrollWatches;
    readonly List<ScrollWatch> _scrollWatchList = new();
    HashSet<int>? _ownBars;

    internal bool HasLayoutWatches => _watchList.Count != 0 || _scrollWatchList.Count != 0;

    internal ScrollState WatchScroll(Node node)
    {
        int id = Check(node);
        if (!(_scrollWatches ??= new()).TryGetValue(id, out var w) || w.Node != node)
        {
            if (w is not null) _scrollWatchList.Remove(w);
            w = new ScrollWatch(node, ScrollStateOf(id, byUser: false));
            _scrollWatches[id] = w;
            _scrollWatchList.Add(w);
        }
        return w.State.Value;
    }

    /// <summary>A view's offset (clamped to its content, as paint shows it), its content's size and its own.</summary>
    ScrollState ScrollStateOf(int id, bool byUser)
    {
        ref readonly var box = ref Tree.Box(id);
        var content = Tree.ContentSize(id);
        var s = ScrollOf(id);
        var offset = new Point(Math.Clamp(s.X, 0, MathF.Max(0, content.Width - box.Width)), Math.Clamp(s.Y, 0, MathF.Max(0, content.Height - box.Height)));
        return new ScrollState(offset, content, new Size(box.Width, box.Height), byUser);
    }

    /// <summary>A view's offset was set: tell a binding watching it, now, with who moved it.</summary>
    internal void ScrollMoved(int id, bool byUser)
    {
        if (_scrollWatches is null || !_scrollWatches.TryGetValue(id, out var w) || !w.Node.IsAlive || w.Node.Id != id) return;
        var now = ScrollStateOf(id, byUser);
        if (now.Offset == w.State.Peek().Offset) return;
        w.State.Value = now;
    }

    internal void SetOwnScrollbars(int id, bool own)
    {
        if (own) (_ownBars ??= new()).Add(id);
        else _ownBars?.Remove(id);
    }

    internal bool HasOwnScrollbars(int id) => _ownBars is { Count: > 0 } bars && bars.Contains(id);

    internal void ForgetOwnScrollbars(int id) => _ownBars?.Remove(id);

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
        for (int i = _scrollWatchList.Count - 1; i >= 0; i--)
        {
            var w = _scrollWatchList[i];
            if (!w.Node.IsAlive)
            {
                if (_scrollWatches!.TryGetValue(w.Node.Id, out var held) && held == w) _scrollWatches.Remove(w.Node.Id);
                _scrollWatchList.RemoveAt(i);
                continue;
            }
            // What layout changed (sizes, or an offset clamped to content that shrank) was not the user's doing.
            var now = ScrollStateOf(w.Node.Id, byUser: false);
            var was = w.State.Peek();
            if (now.Offset == was.Offset && now.Content == was.Content && now.View == was.View) continue;
            w.State.Value = now;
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

    /// <summary>
    /// A scroll view's offset, its content's size and its own, read as a signal: a binding that reads it runs again when
    /// the view scrolls, and after a layout that resizes the view or its content (in the same frame, as
    /// <see cref="BoundsIn"/>). <see cref="ScrollState.ByUser"/> says whether input moved it: a scrollbar of its own
    /// shows while its user scrolls, and not when code does.
    /// </summary>
    public static ScrollState ScrollState(this Node view) => view.Store.WatchScroll(view);
}

/// <summary>
/// Where a scroll view is scrolled to and over what (<see cref="NodeLayout.ScrollState"/>): <see cref="Offset"/> from
/// its content's top left corner, clamped to the content as it shows; the <see cref="Content"/> it scrolls over, padding
/// included; and its own size, its border box (<see cref="View"/>). <see cref="ByUser"/>: the last move came from input
/// (wheel, trackpad, a drag or fling, keys, its scrollbars, focus moving by key), not from code or layout.
/// </summary>
public readonly record struct ScrollState(Point Offset, Size Content, Size View, bool ByUser)
{
    /// <summary>How far it scrolls each way: the content beyond the view (0 when it fits).</summary>
    public Size Range => new(MathF.Max(0, Content.Width - View.Width), MathF.Max(0, Content.Height - View.Height));
}
