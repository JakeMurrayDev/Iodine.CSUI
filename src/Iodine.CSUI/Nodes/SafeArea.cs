using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Specifies the edges of its window a node keeps its content clear of (see <see cref="NodeExtensions.SafeArea"/>).</summary>
[Flags]
public enum SafeAreaEdges : byte
{
    /// <summary>Specifies no edge: the node's content goes under whatever the system draws over the window.</summary>
    None = 0,

    /// <summary>Specifies the top edge: a phone's status bar and notch.</summary>
    Top = 1,

    /// <summary>Specifies the right edge: the notch and the round corners of a phone held sideways.</summary>
    Right = 2,

    /// <summary>Specifies the bottom edge: a phone's home indicator.</summary>
    Bottom = 4,

    /// <summary>Specifies the left edge: the notch and the round corners of a phone held sideways.</summary>
    Left = 8,

    /// <summary>
    /// Specifies the on-screen keyboard, which rises from the bottom edge. Together with <see cref="Bottom"/>, the node keeps
    /// clear of whichever reaches further.
    /// </summary>
    Keyboard = 16,

    /// <summary>
    /// Specifies the window's corners, for a row along its top or bottom: with <see cref="Left"/> or <see cref="Right"/>, the
    /// node keeps clear on that side of a round corner of the screen, and of an iPad window's buttons.
    /// </summary>
    RowCorners = 32,

    /// <summary>
    /// Specifies the window's corners, for a column down its side: with <see cref="Top"/> or <see cref="Bottom"/>, the node
    /// keeps clear of them by starting lower or ending higher. The window's root does.
    /// </summary>
    ColumnCorners = 64,

    /// <summary>Specifies the left and right edges.</summary>
    Horizontal = Left | Right,

    /// <summary>Specifies the top and bottom edges, without the keyboard.</summary>
    Vertical = Top | Bottom,

    /// <summary>Specifies every edge, and the keyboard. The corners are for the node to say, as it depends on its shape which way it clears them.</summary>
    All = Horizontal | Vertical | Keyboard,
}

/// <summary>Specifies how a node keeps clear of the edges of its window (see <see cref="NodeExtensions.SafeArea"/>).</summary>
public enum SafeAreaMode : byte
{
    /// <summary>Specifies more padding: the node's box and background reach the edge, and its content stays clear of it.</summary>
    Padding,

    /// <summary>
    /// Specifies more distance: a node fixed to the window moves in from the edges it is placed from, as a floating button
    /// does.
    /// </summary>
    /// <remarks>
    /// The insets are added to the node's <c>Left</c>, <c>Top</c>, <c>Right</c> and <c>Bottom</c>, those it has. A node that isn't
    /// fixed is placed by what holds it, and stays where it is.
    /// </remarks>
    Offset,
}

internal sealed partial class UiStore
{
    struct SafeAreaUse
    {
        public SafeAreaEdges Edges;
        public SafeAreaMode Mode;

        /// <summary>The edges were given, by the node or as its default.</summary>
        public bool Said;

        /// <summary>What bars of the app's cover on top of the system's.</summary>
        public Edges More;

        /// <summary>What the window's insets come to for the node: what its style has more of than it and its states ask for.</summary>
        public Edges Added;

        /// <summary>The padding the node and its states ask for, without <see cref="Added"/>. Taking that off again would round.</summary>
        public Edges Own;
    }

    /// <summary>
    /// The nodes that say which edges of their window they keep clear of. A root says nothing until its window has insets, so
    /// a desktop app has none.
    /// </summary>
    Dictionary<int, SafeAreaUse>? _safeAreas;

    /// <summary>A window has had insets: until then nothing is added to any node.</summary>
    bool _insetsSeen;

    /// <summary>A window's insets changed since the nodes were last looked at, or a node waits to be put in a window.</summary>
    bool _safeAreasStale;

    /// <summary>How many nodes have something added to their style.</summary>
    int _safeAreasAdded;

    internal void SetSafeArea(Node n, SafeAreaEdges edges, SafeAreaMode mode)
    {
        int id = Check(n);
        ref var use = ref CollectionsMarshal.GetValueRefOrAddDefault(_safeAreas ??= new(), id, out _);
        if (use.Mode != mode && !use.Added.IsZero)
        {
            QueueState(id, _states[id]);
        }

        (use.Edges, use.Mode, use.Said) = (edges, mode, true);
        FollowInsets(id);
    }

    /// <summary>What a node keeps clear of besides the window's insets, which a desktop window may have none of.</summary>
    internal void SetMoreSafeArea(Node n, Edges more)
    {
        int id = Check(n);
        ref var use = ref CollectionsMarshal.GetValueRefOrAddDefault(_safeAreas ??= new(), id, out _);
        if (use.More != more)
        {
            use.More = more;
            _insetsSeen = true;
            FollowInsets(id);
        }
    }

    /// <summary>Which edges a node keeps clear of unless something else says, before or after.</summary>
    internal void SetDefaultSafeArea(Node n, SafeAreaEdges edges, SafeAreaMode mode)
    {
        int id = Check(n);
        ref var use = ref CollectionsMarshal.GetValueRefOrAddDefault(_safeAreas ??= new(), id, out _);
        if (!use.Said)
        {
            (use.Edges, use.Mode, use.Said) = (edges, mode, true);
            FollowInsets(id);
        }
    }

    /// <summary>
    /// The window of <paramref name="root"/> has other insets than before. The root keeps clear of them all unless the app
    /// said otherwise, and the bindings reading where nodes are in their window are told.
    /// </summary>
    internal void InsetsChanged(Node root)
    {
        _insetsSeen = _safeAreasStale = true;
        SetDefaultSafeArea(root, SafeAreaEdges.All | SafeAreaEdges.ColumnCorners, SafeAreaMode.Padding);
        if (_windowWatchList.Count != 0)
        {
            UpdateWindowWatches();
        }
    }

    /// <summary>Whether <see cref="FollowInsets()"/> has something to look at.</summary>
    internal bool SafeAreasStale => _safeAreasStale && _insetsSeen;

    /// <summary>Have each node that keeps clear of its window's edges follow what the insets are now, before its style is worked out.</summary>
    internal void FollowInsets()
    {
        _safeAreasStale = false;
        foreach (int id in _safeAreas!.Keys)
        {
            FollowInsets(id);
        }
    }

    /// <summary>
    /// Work out what a node adds to its style, and queue it if that changed: what sticks in it does so elsewhere, though no box
    /// may move. A node in no window keeps what it had, and is looked at again until it is in one.
    /// </summary>
    void FollowInsets(int id)
    {
        if (!_insetsSeen)
        {
            return;
        }

        if (FindWindow(id) is not { } window)
        {
            _safeAreasStale = true;
            return;
        }

        ref var use = ref CollectionsMarshal.GetValueRefOrNullRef(_safeAreas!, id);
        var added = Covered(use.Edges, use.More, window.InsetsNow);
        if (added == use.Added)
        {
            return;
        }

        _safeAreasAdded += (added.IsZero ? 0 : 1) - (use.Added.IsZero ? 0 : 1);
        use.Added = added;
        Tree.MarkMoved(id, MoveMarks.Scrolled);
        var ss = StatesOf(id);
        ss.AddsSafeArea = !added.IsZero;
        QueueState(id, ss);
    }

    static Edges Covered(SafeAreaEdges edges, in Edges more, in WindowInsets insets)
    {
        var safe = insets.SafeArea;
        if ((edges & SafeAreaEdges.RowCorners) != 0)
        {
            var row = insets.RowCorners;
            safe = safe with { Left = MathF.Max(safe.Left, row.Left), Right = MathF.Max(safe.Right, row.Right) };
        }

        if ((edges & SafeAreaEdges.ColumnCorners) != 0)
        {
            var column = insets.ColumnCorners;
            safe = safe with { Top = MathF.Max(safe.Top, column.Top), Bottom = MathF.Max(safe.Bottom, column.Bottom) };
        }

        float bottom = (edges & SafeAreaEdges.Bottom) != 0 ? safe.Bottom : 0, keyboard = (edges & SafeAreaEdges.Keyboard) != 0 ? insets.Keyboard : 0;
        return new Edges(
            ((edges & SafeAreaEdges.Top) != 0 ? MathF.Max(0, safe.Top) : 0) + more.Top,
            ((edges & SafeAreaEdges.Right) != 0 ? MathF.Max(0, safe.Right) : 0) + more.Right,
            MathF.Max(MathF.Max(0, bottom) + more.Bottom, keyboard),
            ((edges & SafeAreaEdges.Left) != 0 ? MathF.Max(0, safe.Left) : 0) + more.Left);
    }

    /// <summary>Add what the node keeps clear of to its style, worked out from its own and its states'.</summary>
    void AddSafeArea(int id, ref Style st)
    {
        ref var use = ref CollectionsMarshal.GetValueRefOrNullRef(_safeAreas!, id);
        if (use.Mode == SafeAreaMode.Padding)
        {
            use.Own = st.Padding;
            st.Padding = Plus(st.Padding, use.Added);
        }
        else if (st.Position == Position.Fixed)
        {
            st.Inset = Plus(st.Inset, use.Added);
        }
    }

    static Edges Plus(Edges a, Edges b) => new(a.Top + b.Top, a.Right + b.Right, a.Bottom + b.Bottom, a.Left + b.Left);

    /// <summary>How much of a node's padding is there to keep its content clear of its window's edges.</summary>
    internal Edges SafePaddingOf(int id) =>
        _safeAreasAdded != 0 && _safeAreas!.TryGetValue(id, out var use) && use.Mode == SafeAreaMode.Padding ? use.Added : default;

    /// <summary>The padding a node and its states ask for: <paramref name="shown"/>, its style's, without what keeps it clear.</summary>
    internal Edges OwnPadding(int id, Edges shown) =>
        _safeAreasAdded != 0 && _safeAreas!.TryGetValue(id, out var use) && use.Mode == SafeAreaMode.Padding && !use.Added.IsZero ? use.Own : shown;

    /// <summary>What shows of a scroll view inside its border, as sticky nodes and its scrollbars see it: less what its padding keeps clear of.</summary>
    internal Bounds ClearOf(int id, Bounds inner)
    {
        var safe = SafePaddingOf(id);
        return safe.IsZero ? inner : new Bounds(inner.X + safe.Left, inner.Y + safe.Top,
            MathF.Max(0, inner.Width - safe.Horizontal), MathF.Max(0, inner.Height - safe.Vertical));
    }

    /// <summary>The same for a view that was told of bars of the app's; any other is as it was.</summary>
    internal Bounds ClearOfBars(int id, Bounds inner) =>
        _safeAreasAdded != 0 && _safeAreas!.TryGetValue(id, out var use) && !use.More.IsZero ? ClearOf(id, inner) : inner;

    /// <summary>
    /// Whether a node is a bar that takes the presses on it though it does nothing with them: it keeps clear of an edge, whether
    /// or not the window has insets there, and it is drawn as something, which a person wouldn't expect to press through. Its
    /// hitbox says that it is a bar, for all that isn't a press to go through it.
    /// </summary>
    internal bool IsFilledBar(int id, in UiRecord ui, in Style st) =>
        _safeAreas is not null && (Painter.HasQuad(in st, BackgroundOf(in ui, in st), hovered: false) || (ui.Flags & UiFlags.Effects) != 0 && (GlassOf(id) is not null || BackdropOf(id) > 0))
        && KeepsClear(id);

    /// <summary>Whether a node was told to keep clear of any edge, or of bars of the app's.</summary>
    internal bool KeepsClear(int id) => _safeAreas is not null && _safeAreas.TryGetValue(id, out var use) && (use.Edges != SafeAreaEdges.None || !use.More.IsZero);

    void FreeSafeArea(int id)
    {
        if (_safeAreas!.Remove(id, out var use) && !use.Added.IsZero)
        {
            _safeAreasAdded--;
        }
    }

    /// <summary>For a frame's checks: what is added to the nodes that keep clear is what is counted, and each knows it.</summary>
    void ValidateSafeAreas()
    {
        int added = 0;
        if (_safeAreas is not null)
        {
            foreach (var (id, use) in _safeAreas)
            {
                bool adds = !use.Added.IsZero;
                added += adds ? 1 : 0;
                if (adds != ((Ui[id].Flags & UiFlags.StateStyled) != 0 && _states[id].AddsSafeArea))
                {
                    throw new InvalidOperationException($"Iodine: node {id} keeps clear of its window's edges and its style doesn't say so.");
                }
            }
        }

        if (added != _safeAreasAdded)
        {
            throw new InvalidOperationException($"Iodine: {added} nodes keep clear of their window's edges, and {_safeAreasAdded} are counted.");
        }
    }
}

public static partial class NodeExtensions
{
    /// <summary>
    /// Keeps the node's content clear of what the system covers of the window: a phone's status bar, notch and home indicator,
    /// and its on-screen keyboard.
    /// </summary>
    /// <param name="node">The node, whose box reaches the edges of the window it keeps clear of.</param>
    /// <param name="edges">The edges to keep clear of; every edge and the keyboard by default.</param>
    /// <param name="mode">Whether to add to the node's padding, the default, or to the distances a fixed node is placed at.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// <para>The window's root does this from the start, for every edge, the keyboard and <see cref="SafeAreaEdges.ColumnCorners"/>,
    /// so its background covers the whole window and its content is clear. An app that places the insets itself turns that off with
    /// <c>.SafeArea(SafeAreaEdges.None)</c> on the root, and calls this on the nodes at the edges: a bar at the top with
    /// <see cref="SafeAreaEdges.Top"/>, <see cref="SafeAreaEdges.Horizontal"/> and <see cref="SafeAreaEdges.RowCorners"/>, a list
    /// with <see cref="SafeAreaEdges.Bottom"/> and <see cref="SafeAreaEdges.Keyboard"/>.</para>
    /// <para>The insets are added to whatever padding the node has, set before or after, bound or not, and follow the window's
    /// as they change, as while a keyboard slides in. A state style that sets padding sets the node's own, and the insets are
    /// added to that too. A transition on the padding moves the node's own: the insets show at once.
    /// <see cref="Node.Style"/> gives the two together.</para>
    /// <para>It adds the window's insets wherever the node is, so call it on a node that reaches the edge and not on what is
    /// inside another that already keeps clear. On a scroll container the padding scrolls with the content, which shows
    /// under the bars on its way. Calling it again replaces the edges. On a desktop the insets are 0, and it adds nothing.</para>
    /// <para>A node that keeps clear and is drawn as something, by a fill, a border, glass or a blur, is taken for a bar: it keeps
    /// the presses on it, with a handler or without, while its opacity isn't 0. A clear one lets them through to what it lies over.
    /// The wheel, what is dropped and a drag of the window go through both.</para>
    /// </remarks>
    public static Node SafeArea(this Node node, SafeAreaEdges edges = SafeAreaEdges.All, SafeAreaMode mode = SafeAreaMode.Padding)
    {
        node.Store.SetSafeArea(node, edges, mode);
        return node;
    }

    /// <summary>Keeps the node clear as <see cref="SafeArea"/> does unless the app says, for a component that is given its nodes.</summary>
    /// <param name="node">The node.</param>
    /// <param name="edges">The edges to keep clear of; every edge and the keyboard by default.</param>
    /// <param name="mode">Whether to add to the node's padding, the default, or to the distances a fixed node is placed at.</param>
    /// <returns>The node.</returns>
    /// <remarks>It gives way to a <see cref="SafeArea"/> on the node, before or after it, and to a default given before it.</remarks>
    public static Node DefaultSafeArea(this Node node, SafeAreaEdges edges = SafeAreaEdges.All, SafeAreaMode mode = SafeAreaMode.Padding)
    {
        node.Store.SetDefaultSafeArea(node, edges, mode);
        return node;
    }

    /// <summary>Keeps the node's content clear of bars of the app's too, that lie over it as the system's do.</summary>
    /// <param name="node">The node, which may call <see cref="SafeArea"/> as well.</param>
    /// <param name="more">What the app's bars cover on each side, beyond what the system covers.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// <para>It adds to what <see cref="SafeArea"/> adds, and is all there is where the system covers nothing. For a scroll
    /// view it is more than padding: its scrollbars stay between the bars, what sticks does so beside them, page keys move by what
    /// shows between them, and what is scrolled into view comes out from under them.</para>
    /// <para>What an on-screen keyboard covers is not added: it lies over a bar at the bottom.</para>
    /// </remarks>
    public static Node MoreSafeArea(this Node node, Edges more)
    {
        node.Store.Declare(node, Declared.MoreSafeArea);
        node.Store.SetMoreSafeArea(node, more);
        return node;
    }

    /// <summary>Keeps the node's content clear of bars of the app's too, as high as they are now.</summary>
    /// <param name="node">The node, which may call <see cref="SafeArea"/> as well.</param>
    /// <param name="more">A function that gives what the app's bars cover on each side, read as a signal.</param>
    /// <returns>The node.</returns>
    /// <inheritdoc cref="MoreSafeArea(Node, Edges)" path="/remarks"/>
    public static Node MoreSafeArea(this Node node, Func<Edges> more)
    {
        node.Store.Declare(node, Declared.MoreSafeArea, more, static (n, e) => n.Store.SetMoreSafeArea(n, e));
        return node;
    }
}
