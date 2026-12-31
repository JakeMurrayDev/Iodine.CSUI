namespace Iodine.CSUI;

/// <summary>
/// What bindings were told of where nodes are. A box that nothing reads any more, or that was read once from an event
/// handler, isn't kept up: it costs a layout nothing, and is looked at afresh when something reads it again.
/// </summary>
internal sealed partial class UiStore
{
    sealed class LayoutWatch(Node node, Node ancestor, Bounds now)
    {
        public Node Node = node, Ancestor = ancestor;
        public readonly Signal<Bounds> Bounds = UI.Signal(now);
    }

    Dictionary<(Node, Node), LayoutWatch>? _watches;
    readonly List<LayoutWatch> _watchList = new();
    readonly Stack<LayoutWatch> _spareWatches = new();

    sealed class ScrollWatch(Node node, ScrollState now)
    {
        public Node Node = node;
        public readonly Signal<ScrollState> State = UI.Signal(now);
    }

    Dictionary<int, ScrollWatch>? _scrollWatches;
    readonly List<ScrollWatch> _scrollWatchList = new();
    readonly Stack<ScrollWatch> _spareScrollWatches = new();
    HashSet<int>? _ownBars;

    sealed class WindowWatch(Node node, WindowBounds now)
    {
        public Node Node = node;
        public readonly Signal<WindowBounds> Bounds = UI.Signal(now);
        public readonly Signal<bool> Showing = UI.Signal(false);
        public Signal<ScreenColors>? Colors;

        public bool HasReaders => Bounds.HasReaders || Showing.HasReaders || Colors is { HasReaders: true };
    }

    Dictionary<int, WindowWatch>? _windowWatches;
    readonly List<WindowWatch> _windowWatchList = new();
    readonly Stack<WindowWatch> _spareWindowWatches = new();

    void TrimLayoutWatches()
    {
        _spareWatches.Clear();
        _spareWatches.TrimExcess();
        _spareWindowWatches.Clear();
        _spareWindowWatches.TrimExcess();
        _spareScrollWatches.Clear();
        _spareScrollWatches.TrimExcess();
    }

    void Recycle(LayoutWatch w)
    {
        if (!w.Bounds.HasReaders && _spareWatches.Count < 64)
        {
            w.Node = default;
            w.Ancestor = default;
            _spareWatches.Push(w);
        }
    }

    void Recycle(WindowWatch w)
    {
        if (!w.HasReaders && _spareWindowWatches.Count < 64)
        {
            w.Node = default;
            _spareWindowWatches.Push(w);
        }
    }

    void Recycle(ScrollWatch w)
    {
        if (!w.State.HasReaders && _spareScrollWatches.Count < 64)
        {
            w.Node = default;
            _spareScrollWatches.Push(w);
        }
    }

    internal bool HasLayoutWatches => _watchList.Count != 0 || _scrollWatchList.Count != 0 || _windowWatchList.Count != 0 || _textWatchList.Count != 0;

    internal WindowBounds WatchWindow(Node node)
    {
        int id = Check(node);
        if (_windowWatches is not null && _windowWatches.TryGetValue(id, out var w) && w.Node == node && w.Bounds.HasReaders)
        {
            return w.Bounds.Value;
        }

        var now = WindowBoundsOf(id);
        if (Graph.Listener == 0)
        {
            return now;
        }

        w = WindowWatchOf(node, now);
        w.Bounds.Renew(now);
        return w.Bounds.Value;
    }

    internal bool WatchShowing(Node node)
    {
        int id = Check(node);
        if (_windowWatches is not null && _windowWatches.TryGetValue(id, out var w) && w.Node == node && w.Showing.HasReaders)
        {
            return w.Showing.Value;
        }

        var at = WindowBoundsOf(id);
        bool now = Showing(id, at);
        if (Graph.Listener == 0)
        {
            return now;
        }

        w = WindowWatchOf(node, at);
        w.Showing.Renew(now);
        return w.Showing.Value;
    }

    internal ScreenColors WatchColors(Node node)
    {
        int id = Check(node);
        if (_windowWatches is not null && _windowWatches.TryGetValue(id, out var w) && w.Node == node && w.Colors is { HasReaders: true } told)
        {
            return told.Value;
        }

        var now = ColorsOf(id);
        if (Graph.Listener == 0)
        {
            return now;
        }

        var colors = WindowWatchOf(node, WindowBoundsOf(id)).Colors ??= UI.Signal(now);
        colors.Renew(now);
        return colors.Value;
    }

    /// <summary>What the screen of a node's window can show; sRGB's colors while the node isn't in one.</summary>
    ScreenColors ColorsOf(int id) => _windows.TryGetValue(RootOf(id), out var window) ? window.ColorsNow : ScreenColors.Standard;

    /// <summary>A window's screen can show other colors than it could: tell the bindings that read it.</summary>
    internal void ColorsChanged()
    {
        if (_windowWatchList.Count != 0)
        {
            UpdateWindowWatches();
        }
    }

    /// <summary>Whether any of a node drawn at <paramref name="at"/> shows: it is in a window, nothing hides it, and it isn't clipped away.</summary>
    bool Showing(int id, in WindowBounds at) => ShownRoot(id) is var root and not 0 && _windows.ContainsKey(root) && !at.IsHidden;

    /// <summary>What the bindings reading where a node is drawn, or whether it shows, were told: made for the first of them.</summary>
    WindowWatch WindowWatchOf(Node node, WindowBounds now)
    {
        int id = node.Id;
        if (!(_windowWatches ??= new()).TryGetValue(id, out var w) || w.Node != node)
        {
            if (w is not null)
            {
                _windowWatchList.Remove(w);
                Recycle(w);
            }

            if (_spareWindowWatches.TryPop(out var spare))
            {
                spare.Node = node;
                w = spare;
            }
            else
            {
                w = new WindowWatch(node, now);
            }

            _windowWatches[id] = w;
            _windowWatchList.Add(w);
        }

        return w;
    }

    /// <summary>Tells the bindings reading a place in the window what changed of it. Returns whether anything did.</summary>
    bool Tell(WindowWatch w)
    {
        if (!w.HasReaders)
        {
            return false;
        }

        bool changed = false;
        var now = WindowBoundsOf(w.Node.Id);
        if (w.Bounds.HasReaders && now != w.Bounds.Peek())
        {
            w.Bounds.Value = now;
            changed = true;
        }

        if (w.Showing.HasReaders && Showing(w.Node.Id, now) is var showing && showing != w.Showing.Peek())
        {
            w.Showing.Value = showing;
            changed = true;
        }

        if (w.Colors is { HasReaders: true } told && ColorsOf(w.Node.Id) is var colors && colors != told.Peek())
        {
            told.Value = colors;
            changed = true;
        }

        return changed;
    }

    /// <summary>Where the node is drawn in its window, after scrolling and through the transforms around it, and the part of the window it can show in.</summary>
    internal WindowBounds WindowBoundsOf(int id)
    {
        var place = PlaceOf(id);
        return new WindowBounds(place.Drawn, place.Clip, place.Window) { Insets = InsetsAround(id) };
    }

    /// <summary>
    /// Transforms changed with nothing laid out, which moves what they hold: tell the bindings watching where nodes are
    /// drawn. Returns whether any were told.
    /// </summary>
    internal bool UpdateTransformed()
    {
        if (!TransformsMoved)
        {
            return false;
        }

        TransformsMoved = false;
        if (_windowWatchList.Count == 0)
        {
            return false;
        }

        UpdateWindowWatches();
        return true;
    }

    /// <summary>A view scrolled: what it holds moved in the window, so tell the bindings watching where nodes are drawn.</summary>
    void UpdateWindowWatches()
    {
        using var _ = Reactive.BatchScope();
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
                Recycle(w);
                continue;
            }

            Tell(w);
        }
    }

    /// <summary>For a frame's checks: what each binding was told of a box, a place or a scroll view is what the frame shows.</summary>
    internal void ValidatePlaces(SignalWindow window)
    {
        if (Disagreement(window) is { } wrong)
        {
            throw new InvalidOperationException($"Iodine: a frame was drawn and what watches {wrong}.");
        }
    }

    /// <summary>
    /// The first box, place or scroll view of the window that the bindings watching it were told something else of than
    /// it is, in words that follow "what watches"; null when they know them all.
    /// </summary>
    internal string? Disagreement(SignalWindow window)
    {
        foreach (var w in _watchList)
        {
            if (w.Bounds.HasReaders && Here(w.Node) && (w.Ancestor == default || w.Ancestor.IsAlive)
                && Differs(w.Node, "box", w.Bounds.Peek(), BoundsWithin(w.Node.Id, w.Ancestor.IsAlive ? w.Ancestor.Id : 0)) is { } box)
            {
                return box;
            }
        }

        foreach (var w in _windowWatchList)
        {
            if (w.Bounds.HasReaders && Here(w.Node) && Differs(w.Node, "place in the window", w.Bounds.Peek(), WindowBoundsOf(w.Node.Id)) is { } place)
            {
                return place;
            }

            if (w.Showing.HasReaders && Here(w.Node) && Differs(w.Node, "showing", w.Showing.Peek(), Showing(w.Node.Id, WindowBoundsOf(w.Node.Id))) is { } showing)
            {
                return showing;
            }
        }

        foreach (var w in _scrollWatchList)
        {
            if (w.State.HasReaders && Here(w.Node))
            {
                var now = ScrollStateOf(w.Node.Id, byUser: false);
                var told = w.State.Peek();
                if (Differs(w.Node, "scroll state", (told.Offset, told.Content, told.View), (now.Offset, now.Content, now.View)) is { } scroll)
                {
                    return scroll;
                }
            }
        }

        return null;

        bool Here(Node node) => node.IsAlive && window.Contains(node.Id);

        string? Differs<T>(Node node, string what, T told, T now) where T : IEquatable<T> =>
            told.Equals(now) ? null : $"the {what} of {Called(node.Id)} was told {told}, not {now}";
    }

    /// <summary>A node in a message: its number, and the label it or the nearest node around it has.</summary>
    string Called(int id)
    {
        for (int n = id; n != 0; n = Tree.Parent(n))
        {
            if (AccessOf(n)?.Label is { Length: > 0 } label)
            {
                return n == id ? $"node {id} (\"{label}\")" : $"node {id} (in \"{label}\")";
            }
        }

        return $"node {id}";
    }

    internal ScrollState WatchScroll(Node node)
    {
        int id = Check(node);
        if (_scrollWatches is not null && _scrollWatches.TryGetValue(id, out var w) && w.Node == node && w.State.HasReaders)
        {
            return w.State.Value;
        }

        var now = ScrollStateOf(id, byUser: false);
        if (Graph.Listener == 0)
        {
            return now;
        }

        if (!(_scrollWatches ??= new()).TryGetValue(id, out w) || w.Node != node)
        {
            if (w is not null)
            {
                _scrollWatchList.Remove(w);
                Recycle(w);
            }

            if (_spareScrollWatches.TryPop(out var spare))
            {
                spare.Node = node;
                w = spare;
            }
            else
            {
                w = new ScrollWatch(node, now);
            }

            _scrollWatches[id] = w;
            _scrollWatchList.Add(w);
        }

        w.State.Renew(now);
        return w.State.Value;
    }

    /// <summary>A view's offset (clamped to its content, as paint shows it), its content's size and its own.</summary>
    ScrollState ScrollStateOf(int id, bool byUser)
    {
        ref readonly var box = ref Tree.Box(id);
        var content = WholeContent(id);
        return new ScrollState(WholeOffset(id, Tree.ClampScroll(id, ScrollOf(id))), content, new Size(box.Width, box.Height), byUser, Tree.IsRightToLeft(id))
        {
            Past = FindWindow(id)?.StretchShown(id) ?? default,
            PulledBy = FindWindow(id)?.StretchPulledBy(id),
        };
    }

    /// <summary>A view shows further past its end than before, or less far: tell a binding watching it.</summary>
    internal void ScrollStretched(int id)
    {
        if (_scrollWatches is not null && _scrollWatches.TryGetValue(id, out var w) && w.Node.IsAlive && w.Node.Id == id && w.State.HasReaders)
        {
            w.State.Value = ScrollStateOf(id, byUser: true);
        }
    }

    /// <summary>
    /// A view's offset was set, or a list counted its content anew: tell a binding watching it, now, with who moved it. An
    /// offset the app set on a view waiting to be laid out goes with the size it will have, so it is told after the layout
    /// (<see cref="UpdateLayoutWatches"/>). A hidden one waits for none.
    /// </summary>
    internal void ScrollMoved(int id, bool byUser)
    {
        if (_windowWatchList.Count != 0)
        {
            UpdateWindowWatches();
        }

        if (_scrollWatches is null || !_scrollWatches.TryGetValue(id, out var w) || !w.Node.IsAlive || w.Node.Id != id || !w.State.HasReaders
            || !byUser && !Tree.IsLayoutValid(id) && !Tree.IsLayoutValid(RootOf(id)))
        {
            return;
        }

        var now = ScrollStateOf(id, byUser);
        var was = w.State.Peek();
        if (now.Offset == was.Offset && now.Content == was.Content && now.Past == was.Past && now.PulledBy == was.PulledBy)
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
        if (_watches is not null && _watches.TryGetValue(key, out var w) && w.Bounds.HasReaders)
        {
            return w.Bounds.Value;
        }

        var now = BoundsWithin(Check(node), ancestor.IsAlive ? Check(ancestor) : 0);
        if (Graph.Listener == 0)
        {
            return now;
        }

        if (!(_watches ??= new()).TryGetValue(key, out w))
        {
            if (_spareWatches.TryPop(out var spare))
            {
                spare.Node = node;
                spare.Ancestor = ancestor;
                w = spare;
            }
            else
            {
                w = new LayoutWatch(node, ancestor, now);
            }

            _watches[key] = w;
            _watchList.Add(w);
        }

        w.Bounds.Renew(now);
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
        using var _ = Reactive.BatchScope();
        bool changed = UpdateTextWatches();
        for (int i = _watchList.Count - 1; i >= 0; i--)
        {
            var w = _watchList[i];
            if (!w.Node.IsAlive || (w.Ancestor != default && !w.Ancestor.IsAlive))
            {
                _watches!.Remove((w.Node, w.Ancestor));
                _watchList.RemoveAt(i);
                Recycle(w);
                continue;
            }
            if (!w.Bounds.HasReaders)
            {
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
                Recycle(w);
                continue;
            }

            changed |= Tell(w);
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
                Recycle(w);
                continue;
            }
            if (!w.State.HasReaders)
            {
                continue;
            }

            var now = ScrollStateOf(w.Node.Id, byUser: false);
            var was = w.State.Peek();
            if (now.Offset == was.Offset && now.Content == was.Content && now.View == was.View && now.Past == was.Past && now.PulledBy == was.PulledBy)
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
    /// <para>
    /// Decide from a box that what the binding writes doesn't change. One that narrows a box for being wide and widens it
    /// for being narrow never settles: the window stops after five more layouts, <see cref="SignalWindow.LayoutProblem"/>
    /// says which box, and a test using <c>TestWindow</c> fails.
    /// </para>
    /// <para>Scrolling doesn't move it: the box is where the node sits in the ancestor's content.</para>
    /// <para>A hidden node isn't laid out, so it keeps the size it had when it last showed.</para>
    /// </remarks>
    /// <param name="node">The node.</param>
    /// <param name="ancestor">The ancestor, or <see langword="default"/> for the window.</param>
    /// <returns>The node's border box, relative to the ancestor's border box.</returns>
    public static Bounds BoundsIn(this Node node, Node ancestor = default) => node.Store.WatchBounds(node, ancestor);

    /// <summary>Returns where a stretch of a node's text is, relative to an ancestor's border box, read as a signal.</summary>
    /// <remarks>
    /// <para>
    /// For what belongs with some words and isn't text: a toolbar over the selection, a comment in the margin, a mark behind
    /// them. A binding that reads it runs again when an edit, a format, a layout or the field's own scrolling moves the
    /// words, in the same frame, as with <see cref="BoundsIn"/>. Scrolling a view around the node doesn't move them.
    /// </para>
    /// <para>
    /// The box holds every line the stretch touches. Text an input method is composing isn't the field's yet, so offsets
    /// don't count it, but words after it are where they show. The offsets don't move with edits: keep them up to date with
    /// <see cref="UI.FilterEdits"/>, which hears each edit.
    /// </para>
    /// </remarks>
    /// <param name="node">A text node, or a text field or area.</param>
    /// <param name="start">The UTF-16 offset of the first character.</param>
    /// <param name="length">How many UTF-16 code units; 0 for the caret's place before the first.</param>
    /// <param name="ancestor">The ancestor, or <see langword="default"/> for the window.</param>
    /// <returns>The box, with no width for an empty stretch, and no size before the node is laid out.</returns>
    /// <exception cref="InvalidOperationException">The node holds no text.</exception>
    public static Bounds TextBounds(this Node node, int start, int length, Node ancestor = default) => node.Store.BoundsOfText(node, start, length, ancestor);

    /// <summary>Returns a scroll view's offset, its content's size and its own, read as a signal.</summary>
    /// <remarks>
    /// A binding that reads it runs again when the view scrolls, and after a layout that resizes the view or its content,
    /// in the same frame, as with <see cref="BoundsIn"/>. <see cref="Iodine.CSUI.ScrollState.ByUser"/> says whether
    /// input moved it: a scrollbar of its own shows while its user scrolls, and not when code does.
    /// </remarks>
    /// <param name="view">The scroll view.</param>
    /// <returns>The view's scroll state.</returns>
    public static ScrollState ScrollState(this Node view) => view.Store.WatchScroll(view);

    /// <summary>
    /// Returns where a node is drawn in its window, after the views around it have scrolled and through the transforms on
    /// it and around it, read as a signal.
    /// </summary>
    /// <remarks>
    /// A turned or skewed node gives the upright box around it.
    /// The result also holds the part of the window that the boxes around the node that clip (scroll views, boxes hiding
    /// their overflow) let it show in, the window's size, and what the system covers of it. A binding that reads it runs again
    /// when a layout, a scroll or a transform moves the node, the window resizes or its insets change, in the same frame, as
    /// with <see cref="BoundsIn"/>. A popup is placed beside its trigger with this. A hidden node isn't laid out, so it keeps the size it had when it last showed.
    /// </remarks>
    /// <param name="node">The node.</param>
    /// <returns>Where the node is drawn, what it can show in, and the window's size and insets.</returns>
    public static WindowBounds WindowBounds(this Node node) => node.Store.WatchWindow(node);

    /// <summary>
    /// Returns whether any of a node shows in its window, read as a signal: for what should rest while nobody can see it,
    /// such as a callback run every frame or a timer that turns something.
    /// </summary>
    /// <remarks>
    /// It doesn't while it or something around it is hidden, while it is scrolled or moved out of what the boxes around it
    /// let show, before its first layout, and while it isn't in a window. A binding that reads it runs again only when that
    /// changes, in the same frame. It says nothing of what other nodes or other windows cover, nor of a node's opacity.
    /// </remarks>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> if some of the node's box shows; otherwise, <see langword="false"/>.</returns>
    public static bool IsShowing(this Node node) => node.Store.WatchShowing(node);

    /// <summary>Returns what of a node's window's colors its screen can show now, read as a signal.</summary>
    /// <remarks>
    /// <para>It says whether colors beyond sRGB show, and how much brighter than white the screen can go at this moment, which
    /// changes with the screen's brightness, the device's heat and power, and the screen the window is on. A binding that
    /// reads it runs again when that changes, in the same frame.</para>
    /// <para>A color the screen can't show needs no care: it shows as the nearest one it can. Read this to choose another
    /// picture, or to say that a photo is shown brighter than white.</para>
    /// </remarks>
    /// <param name="node">The node.</param>
    /// <returns>
    /// The colors; <see cref="Iodine.CSUI.ScreenColors.Standard"/> in a window that didn't ask for more with
    /// <see cref="PlatformWindow.ColorRange"/>, and while the node isn't in a window.
    /// </returns>
    public static ScreenColors ScreenColors(this Node node) => node.Store.WatchColors(node);
}

/// <summary>
/// Represents where a node is drawn in its window, as <see cref="NodeLayout.WindowBounds"/> reads it, in window
/// coordinates (logical pixels).
/// </summary>
/// <param name="Box">The box around the node's border box as drawn, after scrolling and transforms.</param>
/// <param name="Clip">The part of the window the boxes around the node let it show in.</param>
/// <param name="Window">The window's size.</param>
public readonly record struct WindowBounds(Bounds Box, Bounds Clip, Size Window)
{
    /// <summary>Gets or initializes what the system covers of the window: a phone's bars, notch and home indicator, and its on-screen keyboard.</summary>
    /// <value>The window's insets; none on a desktop.</value>
    /// <remarks>
    /// For what places itself in the window, <c>Insets.ClearArea(Window)</c> is the part nothing covers. Content is kept clear
    /// with <see cref="NodeExtensions.SafeArea"/>.
    /// </remarks>
    public WindowInsets Insets { get; init; }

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
/// <param name="Offset">
/// The offset from where the content starts, clamped to the content as it shows: down from its top, and right from its
/// left edge. A view that reads from right to left starts at its right edge, so its X goes from 0 down to minus the
/// range's width.
/// </param>
/// <param name="Content">The size of the content the view scrolls over, padding included.</param>
/// <param name="View">The view's own size, its border box.</param>
/// <param name="ByUser">
/// Whether the last move came from input (the wheel, a trackpad, a drag or fling, keys, the view's scrollbars, focus
/// moving by key) rather than from code or layout.
/// </param>
/// <param name="RightToLeft">Whether the view reads from right to left, and so starts at its right edge.</param>
public readonly record struct ScrollState(Point Offset, Size Content, Size View, bool ByUser, bool RightToLeft = false)
{
    /// <summary>Gets how far the view scrolls each way.</summary>
    /// <value>The content beyond the view on each axis; 0 on an axis where the content fits.</value>
    public Size Range => new(MathF.Max(0, Content.Width - View.Width), MathF.Max(0, Content.Height - View.Height));

    /// <summary>Gets or initializes how far past its ends the view shows, pulled there by a finger or springing back.</summary>
    /// <value>Below 0 before its start and above 0 past its end; 0 while it isn't stretched, and always where views have firm ends.</value>
    public Point Past { get; init; }

    /// <summary>Gets or initializes what pulls the view past its end now, so that a pull is told from a fling that went too far.</summary>
    /// <value><see cref="PointerKind.Touch"/> for a finger that is still down and <see cref="PointerKind.Mouse"/> for a trackpad's scroll;
    /// <see langword="null"/> while the view springs back, and while it isn't stretched.</value>
    public PointerKind? PulledBy { get; init; }
}
