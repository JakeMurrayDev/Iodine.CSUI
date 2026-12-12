namespace Iodine.CSUI;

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

    sealed class WindowWatch(Node node, WindowBounds now)
    {
        public readonly Node Node = node;
        public readonly Signal<WindowBounds> Bounds = UI.Signal(now);
    }

    Dictionary<int, WindowWatch>? _windowWatches;
    readonly List<WindowWatch> _windowWatchList = new();

    internal bool HasLayoutWatches => _watchList.Count != 0 || _scrollWatchList.Count != 0 || _windowWatchList.Count != 0;

    internal WindowBounds WatchWindow(Node node)
    {
        int id = Check(node);
        if (!(_windowWatches ??= new()).TryGetValue(id, out var w) || w.Node != node)
        {
            if (w is not null)
            {
                _windowWatchList.Remove(w);
            }

            w = new WindowWatch(node, WindowBoundsOf(id));
            _windowWatches[id] = w;
            _windowWatchList.Add(w);
        }
        return w.Bounds.Value;
    }

    /// <summary>Where the node is drawn in its window, after scrolling, and the part of the window it can show in.</summary>
    internal WindowBounds WindowBoundsOf(int id)
    {
        var clip = Bounds.Infinite;
        var window = default(Size);
        var at = OriginIn(id, ref clip, ref window);
        ref readonly var box = ref Tree.Box(id);
        return new WindowBounds(new Bounds(at.X, at.Y, box.Width, box.Height), clip, window);
    }

    Point OriginIn(int id, ref Bounds clip, ref Size window)
    {
        ref readonly var box = ref Tree.Box(id);
        int p = Tree.Parent(id);
        if (p == 0)
        {
            window = new Size(box.Width, box.Height);
            clip = new Bounds(0, 0, box.Width, box.Height);
            return new Point(box.X, box.Y);
        }
        var parent = OriginIn(p, ref clip, ref window);
        ref readonly var st = ref Tree.StyleOf(id);
        bool overlay = (Ui[id].Flags & UiFlags.Effects) != 0 && EffectsOf(id).Overlay;
        if (st.Position == Position.Fixed || overlay)
        {
            clip = new Bounds(0, 0, window.Width, window.Height);
        }

        if (st.Position == Position.Fixed)
        {
            return new Point(box.X, box.Y);
        }

        ref readonly var ps = ref Tree.StyleOf(p);
        if (ps.ClipsContent)
        {
            ref readonly var pb = ref Tree.Box(p);
            clip = clip.Intersect(Painter.Inner(ps, new Bounds(parent.X, parent.Y, pb.Width, pb.Height)));
        }
        var shift = ScrollShift(p);
        return new Point(parent.X - shift.X + box.X, parent.Y - shift.Y + box.Y);
    }

    /// <summary>A view scrolled: what it holds moved in the window, so tell the bindings watching where nodes are drawn.</summary>
    void UpdateWindowWatches()
    {
        for (int i = _windowWatchList.Count - 1; i >= 0; i--)
        {
            var w = _windowWatchList[i];
            if (!w.Node.IsAlive)
            {
                if (_windowWatches!.TryGetValue(w.Node.Id, out var held) && held == w)
                {
                    _windowWatches.Remove(w.Node.Id);
                }

                _windowWatchList.RemoveAt(i);
                continue;
            }
            var now = WindowBoundsOf(w.Node.Id);
            if (now != w.Bounds.Peek())
            {
                w.Bounds.Value = now;
            }
        }
    }

    internal ScrollState WatchScroll(Node node)
    {
        int id = Check(node);
        if (!(_scrollWatches ??= new()).TryGetValue(id, out var w) || w.Node != node)
        {
            if (w is not null)
            {
                _scrollWatchList.Remove(w);
            }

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
        if (_windowWatchList.Count != 0)
        {
            UpdateWindowWatches();
        }

        if (_scrollWatches is null || !_scrollWatches.TryGetValue(id, out var w) || !w.Node.IsAlive || w.Node.Id != id)
        {
            return;
        }

        var now = ScrollStateOf(id, byUser);
        if (now.Offset == w.State.Peek().Offset)
        {
            return;
        }

        w.State.Value = now;
    }

    internal void SetOwnScrollbars(int id, bool own)
    {
        if (own)
        {
            (_ownBars ??= new()).Add(id);
        }
        else
        {
            _ownBars?.Remove(id);
        }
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
            if (Tree.StyleOf(n).Position == Position.Fixed)
            {
                break;
            }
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
            if (now == w.Bounds.Peek())
            {
                continue;
            }

            w.Bounds.Value = now;
            changed = true;
        }
        for (int i = _windowWatchList.Count - 1; i >= 0; i--)
        {
            var w = _windowWatchList[i];
            if (!w.Node.IsAlive)
            {
                if (_windowWatches!.TryGetValue(w.Node.Id, out var held) && held == w)
                {
                    _windowWatches.Remove(w.Node.Id);
                }

                _windowWatchList.RemoveAt(i);
                continue;
            }
            var now = WindowBoundsOf(w.Node.Id);
            if (now == w.Bounds.Peek())
            {
                continue;
            }

            w.Bounds.Value = now;
            changed = true;
        }
        for (int i = _scrollWatchList.Count - 1; i >= 0; i--)
        {
            var w = _scrollWatchList[i];
            if (!w.Node.IsAlive)
            {
                if (_scrollWatches!.TryGetValue(w.Node.Id, out var held) && held == w)
                {
                    _scrollWatches.Remove(w.Node.Id);
                }

                _scrollWatchList.RemoveAt(i);
                continue;
            }
            var now = ScrollStateOf(w.Node.Id, byUser: false);
            var was = w.State.Peek();
            if (now.Offset == was.Offset && now.Content == was.Content && now.View == was.View)
            {
                continue;
            }

            w.State.Value = now;
            changed = true;
        }
        return changed;
    }
}

/// <summary>Provides extension methods that read where nodes are laid out and drawn, as signals.</summary>
public static class NodeLayout
{
    /// <summary>Returns where a node was laid out relative to an ancestor's border box, read as a signal.</summary>
    /// <remarks>
    /// <para>
    /// A binding that reads it runs again when a layout moves or resizes the node within the ancestor, such as a tab
    /// list's indicator following the selected tab. The window lays out again in the same frame for what that binding
    /// changes, so it is never a frame behind.
    /// </para>
    /// <para>Scrolling doesn't move it: the box is where the node sits in the ancestor's content.</para>
    /// </remarks>
    /// <param name="node">The node.</param>
    /// <param name="ancestor">The ancestor, or <see langword="default"/> for the window.</param>
    /// <returns>The node's border box, relative to the ancestor's border box.</returns>
    public static Bounds BoundsIn(this Node node, Node ancestor = default) => node.Store.WatchBounds(node, ancestor);

    /// <summary>Returns a scroll view's offset, its content's size and its own, read as a signal.</summary>
    /// <remarks>
    /// A binding that reads it runs again when the view scrolls, and after a layout that resizes the view or its content,
    /// in the same frame, as with <see cref="BoundsIn"/>. <see cref="Iodine.CSUI.ScrollState.ByUser"/> says whether
    /// input moved it: a scrollbar of its own shows while its user scrolls, and not when code does.
    /// </remarks>
    /// <param name="view">The scroll view.</param>
    /// <returns>The view's scroll state.</returns>
    public static ScrollState ScrollState(this Node view) => view.Store.WatchScroll(view);

    /// <summary>Returns where a node is drawn in its window after the views around it have scrolled, read as a signal.</summary>
    /// <remarks>
    /// The result also holds the part of the window that the boxes around the node that clip (scroll views, boxes hiding
    /// their overflow) let it show in, and the window's size. A binding that reads it runs again when a layout or a
    /// scroll moves the node, or the window resizes, in the same frame, as with <see cref="BoundsIn"/>. A popup is
    /// placed beside its trigger with this.
    /// </remarks>
    /// <param name="node">The node.</param>
    /// <returns>Where the node is drawn, what it can show in, and the window's size.</returns>
    public static WindowBounds WindowBounds(this Node node) => node.Store.WatchWindow(node);
}

/// <summary>
/// Represents where a node is drawn in its window, as <see cref="NodeLayout.WindowBounds"/> reads it, in window
/// coordinates (logical pixels).
/// </summary>
/// <remarks>Transforms around the node are not applied.</remarks>
/// <param name="Box">The node's border box after scrolling.</param>
/// <param name="Clip">The part of the window the boxes around the node let it show in.</param>
/// <param name="Window">The window's size.</param>
public readonly record struct WindowBounds(Bounds Box, Bounds Clip, Size Window)
{
    /// <summary>Gets a value indicating whether none of the box shows.</summary>
    /// <value>
    /// <see langword="true"/> if the box lies wholly outside its clip, or was not laid out; otherwise,
    /// <see langword="false"/>.
    /// </value>
    public bool IsHidden => Box.Right <= Clip.X || Box.X >= Clip.Right || Box.Bottom <= Clip.Y || Box.Y >= Clip.Bottom
        || (Box.Width == 0 && Box.Height == 0 && Box.X == 0 && Box.Y == 0);
}

/// <summary>
/// Represents where a scroll view is scrolled to and over what, as <see cref="NodeLayout.ScrollState"/> reads it.
/// </summary>
/// <param name="Offset">The offset from the content's top left corner, clamped to the content as it shows.</param>
/// <param name="Content">The size of the content the view scrolls over, padding included.</param>
/// <param name="View">The view's own size, its border box.</param>
/// <param name="ByUser">
/// Whether the last move came from input (the wheel, a trackpad, a drag or fling, keys, the view's scrollbars, focus
/// moving by key) rather than from code or layout.
/// </param>
public readonly record struct ScrollState(Point Offset, Size Content, Size View, bool ByUser)
{
    /// <summary>Gets how far the view scrolls each way.</summary>
    /// <value>The content beyond the view on each axis; 0 on an axis where the content fits.</value>
    public Size Range => new(MathF.Max(0, Content.Width - View.Width), MathF.Max(0, Content.Height - View.Height));
}
