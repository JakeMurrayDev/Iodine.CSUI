using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>Leaf content (text) that can size itself.</summary>
public interface IMeasurable
{
    /// <summary>Return the content size given the width available for it (may be +∞).</summary>
    Size Measure(float availableWidth);
}

/// <summary>Measures the leaves of a <see cref="LayoutTree"/> (one measurer per tree).</summary>
public interface ILeafMeasure
{
    /// <summary>The content size of leaf <paramref name="node"/>, given the width available to it (may be +∞).
    /// <paramref name="payload"/> is whatever the tree's owner stored with <see cref="LayoutTree.SetLeaf"/>.
    /// Runs in the middle of layout, which holds references into the tree's arrays: it must not add or free nodes.</summary>
    Size Measure(LayoutTree tree, int node, int payload, float availableWidth);

    /// <summary>
    /// Where leaf <paramref name="node"/> draws, relative to its border box, now that its border box is
    /// <paramref name="width"/> by <paramref name="height"/>. Asked once per final layout pass, and only by a
    /// tree that tracks ink. The default is the measured content at the content box; a measurer whose drawing
    /// can overhang that (glyphs) returns more.
    /// </summary>
    Bounds Ink(LayoutTree tree, int node, int payload, float width, float height)
    {
        ref readonly var st = ref tree.StyleOf(node);
        var m = Measure(tree, node, payload, width - st.Padding.Horizontal - st.BorderWidths.Horizontal);
        return new Bounds(st.Padding.Left + st.BorderWidths.Left, st.Padding.Top + st.BorderWidths.Top, m.Width, m.Height);
    }
}

/// <summary>A node's layout result in logical px, relative to its parent's border box.</summary>
public record struct LayoutBox
{
    public float X, Y, Width, Height;
    public readonly Bounds Local => new(X, Y, Width, Height);
}

/// <summary>What a change mark on a <see cref="LayoutTree"/> node says (<see cref="LayoutTree.MarkChanged"/>).</summary>
[Flags]
public enum ChangeMarks : byte
{
    None = 0,
    /// <summary>The node changed, perhaps in how it sits among its parent's children: its kind, its children, whether it shows.</summary>
    Changed = 1,
    /// <summary>The node, or something below it, has a mark.</summary>
    Below = 2,
    /// <summary>Only what the node says of itself changed, such as a state.</summary>
    States = 4,
    /// <summary>As <see cref="States"/>, for every node in it.</summary>
    StatesWithin = 8,
}

/// <summary>
/// Where a node's window position may have changed since a reader last took the marks (<see cref="LayoutTree.MarkMoved"/>).
/// </summary>
[Flags]
public enum MoveMarks : byte
{
    None = 0,
    /// <summary>Its box changed, or it joined a new parent: it and everything in it may be somewhere else.</summary>
    Moved = 1,
    /// <summary>Its scroll offset changed: everything in it is somewhere else, though it is not.</summary>
    Scrolled = 2,
    /// <summary>Something below the node has a mark.</summary>
    Below = 4,
}

/// <summary>
/// Layout nodes as records in one array, addressed by integer id (0 means none). Children are an
/// intrusive linked list, a node's style is an id into the shared <see cref="StyleTable"/>, and the
/// records hold no references, so a tree of any size is a handful of objects for the GC.
/// <list type="bullet">
/// <item>The GPUI prototype rebuilds its tree every frame: it calls <see cref="Clear"/> and allocates afresh.</item>
/// <item>The signals prototype keeps one tree and frees subtrees as they leave; freed ids are reused, and a
/// generation number per record lets handles detect that their node is gone.</item>
/// </list>
/// Results are stored relative to the parent, so a subtree whose inputs did not change can be skipped
/// and simply re-positioned.
/// </summary>
public sealed class LayoutTree
{
    [Flags]
    internal enum RecordFlags : byte
    {
        Live = 1, Leaf = 2, SizeValid = 4, LayoutValid = 8,
        Changed = 16, ChangedBelow = 32, States = 64, StatesWithin = 128,   // change marks, as ChangeMarks shifted 4
    }

    /// <summary>
    /// One node: 92 bytes. Every layout result is written to the node's <see cref="Box"/> as soon as it is
    /// computed, so the layout cache keeps only its key and reads its value from the box.
    /// </summary>
    internal struct Record
    {
        public int Gen;
        public RecordFlags Flags;
        public MoveMarks Moves;         // in the padding after Flags: the record stays 92 bytes
        public byte Earlier;            // how many of a container's earlier size results are valid (in the padding too)
        public int Parent, FirstChild, LastChild, NextSibling, ChildCount;
        public int Style;
        public int Payload;             // a leaf's, for its measurer; a container's first earlier size entry + 1, or 0
        public LayoutBox Box;
        public CacheKey SizeKey, LayoutKey;
        public float SizeW, SizeH;      // the size cache's value
    }

    internal Record[] Nodes = new Record[256];

    /// <summary>A size result and the constraints it was worked out for.</summary>
    internal struct SizeEntry
    {
        public CacheKey Key;
        public float W, H;
        public int Next;   // the container's next entry, or the next free one; -1 at the end
    }

    // The size results a container had before its latest one, a chain of entries its Payload starts and its Earlier
    // counts. A box asks a child sized by its content for its size under a few constraints a pass: its basis, its
    // cross size at that basis, each again under the few constraints the box itself is asked under. With one entry
    // each answer would put out the others, and a child that holds others would work them all out again for each,
    // doubling the work at every level of nesting. The constraints a container meets are few (up to eight in chains
    // that turn between rows and columns), so it keeps up to MaxEarlier more, and the work grows with the number of
    // boxes. A leaf works out only itself again, so it keeps one. A container's chain grows the first time it is
    // asked for more and is kept until it is freed: the entries are as many as its constraints, not the tree's nodes.
    internal const int MaxEarlier = 7;
    internal SizeEntry[] EarlierSizes = [];
    int _earlierTop, _earlierFree = -1, _earlierLive;

    internal int EarlierEntry()
    {
        int e = _earlierFree;
        if (e >= 0)
        {
            _earlierFree = EarlierSizes[e].Next;
        }
        else
        {
            if (_earlierTop == EarlierSizes.Length)
            {
                Array.Resize(ref EarlierSizes, Math.Max(64, EarlierSizes.Length * 2));
            }

            e = _earlierTop++;
        }
        EarlierSizes[e].Next = -1;
        _earlierLive++;
        return e;
    }

    void FreeEarlier(int first)
    {
        int last = first;
        _earlierLive--;
        while (EarlierSizes[last].Next >= 0) { last = EarlierSizes[last].Next; _earlierLive--; }
        EarlierSizes[last].Next = _earlierFree;
        _earlierFree = first;
    }

    /// <summary>Move the containers' earlier size entries to the front of a pool just big enough for them.</summary>
    void CompactEarlier()
    {
        if (_earlierLive == 0)
        {
            EarlierSizes = [];
            _earlierTop = 0;
            _earlierFree = -1;
            return;
        }
        if (_earlierTop == _earlierLive && EarlierSizes.Length <= Math.Max(64, _earlierLive * 2))
        {
            return;
        }

        var to = new SizeEntry[Math.Max(64, _earlierLive)];
        int top = 0;
        for (int id = 1; id < _top; id++)
        {
            ref var n = ref Nodes[id];
            if ((n.Flags & (RecordFlags.Live | RecordFlags.Leaf)) != RecordFlags.Live || n.Payload == 0)
            {
                continue;
            }

            int from = n.Payload - 1;
            n.Payload = top + 1;
            while (true)
            {
                to[top] = EarlierSizes[from];
                from = to[top].Next;
                to[top].Next = from >= 0 ? top + 1 : -1;
                top++;
                if (from < 0)
                {
                    break;
                }
            }
        }
        EarlierSizes = to;
        _earlierTop = top;
        _earlierFree = -1;
    }

    // In-flow content extent of scroll containers, and of the nodes that measure their content (MeasureContent).
    readonly Dictionary<int, Size> _content = new();
    int _top = 1, _live;

    // Free slots below _top, one bit each. Alloc takes the lowest, so live nodes stay packed at the front
    // of the arrays and a new subtree lands in ascending order: a paint or layout walk then reads memory
    // mostly forwards, which matters once the tree no longer fits in cache. (A LIFO free list hands back
    // slots in whatever order they were freed, scattering a new list's rows across the old ones' slots.)
    ulong[] _freeBits = new ulong[256 / 64];
    int _freeCount, _freeHint;   // _freeHint: no free bit lives in a word below this one

    public readonly StyleTable Styles = new();
    public ILeafMeasure? Measurer;

    // Flex items while a layout runs: each container takes a slice above its parent's and gives it back on
    // return, so nested layouts need no pool round trip (the shared pool finds its per-thread store each time).
    internal FlexLayout.Item[] FlexItems = new FlexLayout.Item[64];
    internal int FlexItemTop;

    // The tracks each grid hands the subgrid it is laying out, innermost last; reused, so nested grids allocate nothing.
    internal GridLayout.SubgridFrame[] SubgridFrames = [];
    internal int SubgridDepth;
    // Grids' scratch: items and tracks as stacks (a grid inside a grid takes more on top), and the cells
    // placement marks taken, which one placement uses at a time.
    internal GridLayout.Item[] GridItems = [];
    internal GridLayout.Track[] GridTrackStack = [];
    internal int GridItemTop, GridTrackTop;
    internal bool[] GridCells = [];
    internal int[] GridFit = [];

    /// <summary>
    /// Ink, indexed by node id: everywhere a subtree can draw, relative to its node's border box. That is
    /// its own box and shadow, the ink of children it does not clip, and for a leaf what its measurer's
    /// <see cref="ILeafMeasure.Ink"/> reports. A painter may skip a subtree whose ink misses the clip.
    /// Null unless <see cref="TrackInk"/> is set: a tree rebuilt every frame has nothing to skip ahead of.
    /// </summary>
    public Bounds[]? Ink;

    /// <summary>Keep <see cref="Ink"/> for every node from the next layout on.</summary>
    public bool TrackInk
    {
        get => Ink != null;
        set => Ink = value ? Ink ?? new Bounds[Nodes.Length] : null;
    }

    public int LiveCount => _live;
    public int Capacity => Nodes.Length;

    /// <summary>Bytes in the tree's per-node arrays, used or not.</summary>
    public long ReservedBytes =>
        (long)Nodes.Length * Unsafe.SizeOf<Record>() + _freeBits.Length * 8L + (Ink?.Length ?? 0) * (long)Unsafe.SizeOf<Bounds>()
        + EarlierSizes.Length * (long)Unsafe.SizeOf<SizeEntry>();

    // ------------------------------------------------------------------ lifetime

    public int Alloc()
    {
        int id;
        if (_freeCount != 0)
        {
            int w = _freeHint;
            while (_freeBits[w] == 0)
            {
                w++;
            }

            _freeHint = w;
            ulong bits = _freeBits[w];
            id = (w << 6) | BitOperations.TrailingZeroCount(bits);
            _freeBits[w] = bits & (bits - 1);
            _freeCount--;
        }
        else
        {
            if (_top == Nodes.Length)
            {
                Grow();
            }

            id = _top++;
        }
        ref var n = ref Nodes[id];
        int gen = Math.Max(1, n.Gen);   // Free bumped it; a slot never used starts at 1
        n = default;
        n.Gen = gen;
        n.Flags = RecordFlags.Live;
        n.Style = StyleTable.DefaultId;
        if (Ink != null)
        {
            Ink[id] = default;
        }

        _live++;
        return id;
    }

    /// <summary>Free one node and drop its style reference. Does not unlink it from its parent or free its children.</summary>
    public void Free(int id)
    {
        ref var n = ref Nodes[id];
        if (_content.Count != 0 && KeepsContent(Styles.Get(n.Style)))
        {
            _content.Remove(id);
        }

        Styles.Release(n.Style);
        if ((n.Flags & RecordFlags.Leaf) == 0 && n.Payload != 0)
        {
            FreeEarlier(n.Payload - 1);
        }

        int gen = n.Gen + 1;
        n = default;
        n.Gen = gen;
        if (--_live == 0)
        {
            // Empty: start again from the front. Slots keep their generations, so old handles stay stale.
            Array.Clear(_freeBits, 0, (_top + 63) >> 6);
            _freeCount = 0;
            _freeHint = 0;
            _top = 1;
            _earlierTop = 0;
            _earlierFree = -1;
            _earlierLive = 0;
            return;
        }
        _freeBits[id >> 6] |= 1UL << id;
        _freeCount++;
        if ((id >> 6) < _freeHint)
        {
            _freeHint = id >> 6;
        }
    }

    /// <summary>Free every node and style at once (for trees rebuilt every frame).</summary>
    public void Clear()
    {
        if (_freeCount != 0)
        {
            Array.Clear(_freeBits, 0, (_top + 63) >> 6);
        }

        _freeCount = 0;
        _freeHint = 0;
        _top = 1;
        _live = 0;
        _earlierTop = 0;
        _earlierFree = -1;
        _earlierLive = 0;
        _content.Clear();
        Styles.Clear();
    }

    /// <summary>Grow the arrays by half: a tree that stops growing leaves at most a third of its slots empty, not half.</summary>
    void Grow()
    {
        int old = Nodes.Length;
        int n = old + Math.Max(256, old / 2);
        n = (n + 63) & ~63;   // whole words of free bits
        Array.Resize(ref Nodes, n);
        Array.Resize(ref _freeBits, n / 64);
        if (Ink != null)
        {
            Array.Resize(ref Ink, n);
        }
        // Slots made again after a trim start at the highest generation a trimmed slot reached, so a
        // handle to a trimmed slot never matches the node that later takes it.
        if (_genFloor != 0)
        {
            for (int i = old; i < n; i++)
            {
                Nodes[i].Gen = _genFloor;
            }
        }
    }

    int _genFloor;

    /// <summary>
    /// Give back the slots above the highest live node, keeping <paramref name="headroom"/> more (and at
    /// least 256). Live nodes keep their ids, so every live handle stays valid; a handle to a slot given
    /// back stays stale. The arrays are large-object-heap sized for any real window, so growing them
    /// again costs a gen-2 collection's worth of budget: trim when a tree has shrunk for good, not
    /// between frames.
    /// </summary>
    public void TrimExcess(int headroom = 0)
    {
        int top = _top;
        while (top > 1 && (Nodes[top - 1].Flags & RecordFlags.Live) == 0)
        {
            top--;
        }
        // Free slots from top up stop being free slots and become never-used ones again.
        for (int id = top; id < _top; id++)
        {
            ref ulong word = ref _freeBits[id >> 6];
            ulong bit = 1UL << id;
            if ((word & bit) != 0) { word &= ~bit; _freeCount--; }
        }
        _top = top;
        if (_freeCount == 0)
        {
            _freeHint = 0;
        }

        _content.TrimExcess();
        CompactEarlier();

        int n = Math.Max(256, (top + headroom + 63) & ~63);
        if (n >= Nodes.Length)
        {
            return;
        }

        for (int id = n; id < Nodes.Length; id++)
        {
            _genFloor = Math.Max(_genFloor, Nodes[id].Gen);
        }

        Array.Resize(ref Nodes, n);
        Array.Resize(ref _freeBits, n / 64);
        if (Ink != null)
        {
            Array.Resize(ref Ink, n);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsLive(int id, int gen) => (uint)id < (uint)Nodes.Length && Nodes[id].Gen == gen && (Nodes[id].Flags & RecordFlags.Live) != 0;
    public int Generation(int id) => Nodes[id].Gen;

    // ------------------------------------------------------------------ structure

    public void AppendChild(int parent, int child)
    {
        ref var p = ref Nodes[parent];
        ref var c = ref Nodes[child];
        c.Parent = parent;
        c.NextSibling = 0;
        if (p.LastChild != 0)
        {
            Nodes[p.LastChild].NextSibling = child;
        }
        else
        {
            p.FirstChild = child;
        }

        p.LastChild = child;
        p.ChildCount++;
    }

    /// <summary>Empty the child list. The children themselves are left as they are, ready to be relinked or freed.</summary>
    public void RemoveAllChildren(int parent)
    {
        ref var p = ref Nodes[parent];
        p.FirstChild = p.LastChild = 0;
        p.ChildCount = 0;
    }

    public int Parent(int id) => Nodes[id].Parent;
    public int FirstChild(int id) => Nodes[id].FirstChild;
    public int NextSibling(int id) => Nodes[id].NextSibling;
    public int ChildCount(int id) => Nodes[id].ChildCount;

    /// <summary>Mark <paramref name="id"/> as a leaf measured by <see cref="Measurer"/>.</summary>
    public void SetLeaf(int id, int payload)
    {
        ref var n = ref Nodes[id];
        if ((n.Flags & RecordFlags.Leaf) == 0 && n.Payload != 0)
        {
            FreeEarlier(n.Payload - 1);
        }

        n.Earlier = 0;
        n.Flags |= RecordFlags.Leaf;
        n.Payload = payload;
    }

    public bool IsLeaf(int id) => (Nodes[id].Flags & RecordFlags.Leaf) != 0;

    // ------------------------------------------------------------------ style

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref readonly Style StyleOf(int id) => ref Styles.Get(Nodes[id].Style);
    public int StyleId(int id) => Nodes[id].Style;

    /// <summary>The node's style, made private to it first if it was shared. Does not invalidate layout.</summary>
    public ref Style MutableStyle(int id)
    {
        ref var n = ref Nodes[id];
        n.Style = Styles.MakeMutable(n.Style);
        return ref Unsafe.AsRef(in Styles.Get(n.Style));
    }

    /// <summary>Give the node a private copy of <paramref name="style"/> (no sharing; for frame-rebuilt trees).</summary>
    public void SetStyle(int id, in Style style)
    {
        ref var n = ref Nodes[id];
        int old = n.Style;
        n.Style = Styles.AddPrivate(in style);
        Styles.Release(old);
    }

    /// <summary>Share the node's style with every node whose style is identical.</summary>
    public void ShareStyle(int id)
    {
        ref var n = ref Nodes[id];
        n.Style = Styles.Intern(n.Style);
    }

    /// <summary>Rejoin the shared style this node's private copy came from, if they are identical again.</summary>
    public void ReshareStyle(int id)
    {
        ref var n = ref Nodes[id];
        n.Style = Styles.Reshare(n.Style);
    }

    // ------------------------------------------------------------------ results

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref readonly LayoutBox Box(int id) => ref Nodes[id].Box;

    /// <summary>What the tree's owner stored with <see cref="SetLeaf"/> for a leaf.</summary>
    public int Payload(int id) => Nodes[id].Payload;

    /// <summary>
    /// Extent of a node's in-flow content, relative to its border box, for scroll clamping. Kept only
    /// for scroll containers and nodes whose style has <see cref="Style.MeasureContent"/>; any other node reports its own size.
    /// </summary>
    public Size ContentSize(int id) =>
        _content.TryGetValue(id, out var s) ? s : new Size(Nodes[id].Box.Width, Nodes[id].Box.Height);

    internal void SetContentSize(int id, Size size) => _content[id] = size;

    /// <summary>Whether layout keeps the node's content extent: a scroll container, or a node that measures its content.</summary>
    // One test for both, as layout asks it of every container: Overflow.Scroll is the only value with bit 2, and a
    // measured node adds that bit.
    internal static bool KeepsContent(in Style st) => (((int)st.OverflowX | (int)st.OverflowY | (st.MeasureContent ? 2 : 0)) & 2) != 0;

    public static bool IsScrollContainer(in Style st) => st.OverflowX == Overflow.Scroll || st.OverflowY == Overflow.Scroll;

    /// <summary>Invalidate cached layout for this node and every ancestor, and leave it a <see cref="ChangeMarks.Changed"/> mark.</summary>
    public void MarkDirty(int id)
    {
        Nodes[id].Flags |= RecordFlags.Changed;
        for (int n = id; n != 0; n = Nodes[n].Parent)
        {
            Nodes[n].Flags = Nodes[n].Flags & ~(RecordFlags.SizeValid | RecordFlags.LayoutValid) | RecordFlags.ChangedBelow;
        }
    }

    /// <summary>
    /// Leave a change mark on the node, and a <see cref="ChangeMarks.Below"/> mark on it and every ancestor, for a
    /// reader that keeps something made from the tree and looks again only where it changed (a window's
    /// accessibility tree). <see cref="MarkDirty"/> leaves <see cref="ChangeMarks.Changed"/>; this is for changes
    /// layout does not see. Marks stay until taken.
    /// </summary>
    public void MarkChanged(int id, ChangeMarks how = ChangeMarks.Changed)
    {
        Nodes[id].Flags |= (RecordFlags)((int)(how & ~ChangeMarks.Below) << 4);
        for (int n = id; n != 0; n = Nodes[n].Parent)
        {
            Nodes[n].Flags |= RecordFlags.ChangedBelow;
        }
    }

    /// <summary>Whether the node or anything below it has a change mark.</summary>
    public bool HasChanges(int id) => (Nodes[id].Flags & RecordFlags.ChangedBelow) != 0;

    /// <summary>
    /// Leave a move mark on the node, and a <see cref="MoveMarks.Below"/> mark on every ancestor, for a reader
    /// that keeps window positions made from the tree (a window's accessibility tree). Layout leaves
    /// <see cref="MoveMarks.Moved"/> on every node whose box it changes; whatever changes a scroll offset leaves
    /// <see cref="MoveMarks.Scrolled"/>. Marks stay until taken.
    /// </summary>
    public void MarkMoved(int id, MoveMarks how = MoveMarks.Moved)
    {
        if (!TracksMoves)
        {
            return;
        }

        ref var m = ref Nodes[id].Moves;
        if ((m & how) == how)
        {
            return;   // marked so before: its ancestors have Below already
        }

        m |= how;
        MarkBelow(Nodes[id].Parent);
    }

    /// <summary>
    /// A node was linked under its parent (call after linking it). One that <paramref name="joined"/> a new parent is
    /// somewhere new. Either way, marks it was given while unlinked (a scroll offset set while it was built) reached no
    /// ancestor, so they are passed up from here.
    /// </summary>
    public void MarkLinked(int child, bool joined)
    {
        if (!TracksMoves)
        {
            return;
        }

        ref var c = ref Nodes[child];
        if (joined)
        {
            c.Moves |= MoveMarks.Moved;
        }

        if (c.Moves != MoveMarks.None)
        {
            MarkBelow(c.Parent);
        }
    }

    void MarkBelow(int id)
    {
        for (int n = id; n != 0 && (Nodes[n].Moves & MoveMarks.Below) == 0; n = Nodes[n].Parent)
        {
            Nodes[n].Moves |= MoveMarks.Below;
        }
    }

    /// <summary>
    /// Whether the tree keeps move marks: off until a reader of them asks (<see cref="TrackMoves"/>), so a tree nobody
    /// reads positions from writes its boxes without comparing them, and links children and scrolls without marking.
    /// </summary>
    public bool TracksMoves { get; private set; }

    /// <summary>The size of the window being laid out now: what fixed boxes are laid out against and placed in.</summary>
    public Size Viewport { get; private set; }

    // The fixed boxes laid out so far, by slot and generation, and the size each root was last laid out at. Made with
    // the first fixed box: a tree with none keeps neither. Freed boxes are dropped once they outnumber the live ones
    // (and whenever a window's size changes), so a popup built on every open keeps the set as small as the popups open.
    HashSet<(int Id, int Gen)>? _fixed;
    List<(int Root, Size Size)>? _viewports;
    Predicate<(int Id, int Gen)>? _isFreed;
    int _fixedKept;   // how many the set held after its last pruning

    /// <summary>
    /// Fixed boxes laid out for the first time since the owner last emptied this: a window gives them the paint path
    /// that places a box in the window, so the path every other node takes tests nothing for them.
    /// </summary>
    internal List<(int Id, int Gen)>? FixedPlaced;

    internal void NoteFixed(int id)
    {
        var key = (id, Nodes[id].Gen);
        var all = _fixed ??= new();
        if (!all.Add(key))
        {
            return;
        }

        (FixedPlaced ??= new()).Add(key);
        if (all.Count > 2 * _fixedKept + 16)
        {
            PruneFixed();
        }
    }

    /// <summary>How many fixed boxes the tree keeps track of, freed ones not yet dropped included.</summary>
    internal int FixedTracked => _fixed?.Count ?? 0;

    void PruneFixed()
    {
        _fixed!.RemoveWhere(_isFreed ??= f => (Nodes[f.Id].Flags & RecordFlags.Live) == 0 || Nodes[f.Id].Gen != f.Gen);
        _fixedKept = _fixed.Count;
    }

    /// <summary>
    /// Lay out <paramref name="root"/> at <paramref name="size"/>: when that root's size changed, the fixed boxes in it
    /// are laid out again, as the cached layout of the boxes around one would keep its old size (a box whose own size
    /// and space are unchanged is not laid out again). Each window of a store keeps its own size.
    /// </summary>
    internal void SetViewport(int root, Size size)
    {
        Viewport = size;
        if (_fixed is null)
        {
            return;
        }

        var sizes = _viewports ??= new();
        int i = 0;
        while (i < sizes.Count && sizes[i].Root != root)
        {
            i++;
        }

        if (i < sizes.Count && sizes[i].Size == size)
        {
            return;
        }

        if (i < sizes.Count)
        {
            sizes[i] = (root, size);
        }
        else
        {
            sizes.Add((root, size));
        }

        PruneFixed();
        foreach (var (id, _) in _fixed)
        {
            int top = id;
            while (Nodes[top].Parent != 0)
            {
                top = Nodes[top].Parent;
            }

            if (top == root)
            {
                MarkDirty(id);
            }
        }
    }

    /// <summary>Have layout leave move marks from now on. A reader asks before it first walks the tree, and walks it all then.</summary>
    public void TrackMoves() => TracksMoves = true;

    /// <summary>Whether the node or anything below it has a move mark.</summary>
    public bool HasMoves(int id) => Nodes[id].Moves != MoveMarks.None;

    /// <summary>The node's move marks, left in place.</summary>
    public MoveMarks Moves(int id) => Nodes[id].Moves;

    /// <summary>The node's move marks, cleared. A reader takes them top down, so it skips a subtree whose top has none.</summary>
    public MoveMarks TakeMoves(int id)
    {
        ref var m = ref Nodes[id].Moves;
        var marks = m;
        m = MoveMarks.None;
        return marks;
    }

    /// <summary>Clear the move marks of the node and of everything below it.</summary>
    public void ClearMoves(int id)
    {
        var marks = Nodes[id].Moves;
        Nodes[id].Moves = MoveMarks.None;
        if ((marks & MoveMarks.Below) == 0)
        {
            return;   // a view that only scrolled: nothing in it is marked
        }

        for (int c = Nodes[id].FirstChild; c != 0; c = Nodes[c].NextSibling)
        {
            if (Nodes[c].Moves != MoveMarks.None)
            {
                ClearMoves(c);
            }
        }
    }

    /// <summary>The node's change marks, cleared. A reader takes them top down, so it skips a subtree whose top has none.</summary>
    public ChangeMarks TakeChanges(int id)
    {
        ref var f = ref Nodes[id].Flags;
        var marks = (ChangeMarks)((int)f >> 4);
        f &= RecordFlags.Live | RecordFlags.Leaf | RecordFlags.SizeValid | RecordFlags.LayoutValid;
        return marks;
    }

    public bool IsLayoutValid(int id) => (Nodes[id].Flags & RecordFlags.LayoutValid) != 0;

    /// <summary>The constraints a cached result was computed for. Validity is in the record's flags.</summary>
    internal struct CacheKey(float kw, float kh, float aw, float ah)
    {
        public float KnownW = kw, KnownH = kh, AvailW = aw, AvailH = ah;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool Matches(float kw, float kh, float aw, float ah) =>
            Same(KnownW, kw) && Same(KnownH, kh) && Same(AvailW, aw) && Same(AvailH, ah);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static bool Same(float a, float b) => a == b || (float.IsNaN(a) && float.IsNaN(b));
    }
}

/// <summary>
/// A compact flexbox implementation with Taffy-style two run modes: "compute size" (no side effects) and
/// "perform layout" (writes child positions), each with a one-entry cache per node keyed by its
/// constraints. A container with <see cref="Display.Grid"/> is laid out by <see cref="GridLayout"/>.
/// Deliberate simplifications: automatic minimum size is the content size for auto-sized items (0 otherwise,
/// and 0 for an item with an aspect ratio), and grow/shrink is resolved in a single pass without re-freezing.
/// </summary>
public static class FlexLayout
{
    /// <summary>Lay out <paramref name="root"/> to exactly fill <paramref name="size"/>.</summary>
    public static void Compute(LayoutTree tree, int root, Size size)
    {
        tree.SetViewport(root, size);
        var (w, h) = Layout(tree, root, size.Width, size.Height, size.Width, size.Height, perform: true);
        Place(tree, tree.Nodes, root, 0, 0, w, h);
    }

    /// <summary>Write a node's whole box, marking it moved if that changes it and the tree tracks moves.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Place(LayoutTree t, LayoutTree.Record[] nodes, int id, float x, float y, float w, float h)
    {
        ref var b = ref nodes[id].Box;
        if (t.TracksMoves && (b.X != x || b.Y != y || b.Width != w || b.Height != h))
        {
            t.MarkMoved(id);
        }

        b.X = x; b.Y = y; b.Width = w; b.Height = h;
    }

    /// <summary>Write a node's size, marking it moved if that changes it and the tree tracks moves.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Resize(LayoutTree t, LayoutTree.Record[] nodes, int id, float w, float h)
    {
        ref var b = ref nodes[id].Box;
        if (t.TracksMoves && (b.Width != w || b.Height != h))
        {
            t.MarkMoved(id);
        }

        b.Width = w; b.Height = h;
    }

    /// <summary>Write a node's position, marking it moved if that changes it and the tree tracks moves.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Move(LayoutTree t, LayoutTree.Record[] nodes, int id, float x, float y)
    {
        ref var b = ref nodes[id].Box;
        if (t.TracksMoves && (b.X != x || b.Y != y))
        {
            t.MarkMoved(id);
        }

        b.X = x; b.Y = y;
    }

    /// <summary>
    /// Lay out a tree whose root takes its own size, from its style or its content, within <paramref name="available"/>
    /// (a popup, a drag preview). Returns that size.
    /// </summary>
    public static Size ComputeContent(LayoutTree tree, int root, Size available)
    {
        tree.SetViewport(root, available);
        var (w, h) = Layout(tree, root, float.NaN, float.NaN, available.Width, available.Height, perform: true);
        Place(tree, tree.Nodes, root, 0, 0, w, h);
        return new Size(w, h);
    }

    internal struct Item
    {
        public int Node;
        public float Basis, Min, Max, Main, Cross, KnownCross;
        public float Grow, Shrink;
        public float MarginMainStart, MarginMainEnd, MarginCrossStart, MarginCrossEnd;
        public Align Align;
        public bool DeferredStretch;
    }

    /// <summary>A flex line: items [Start, End), its cross size and its offset from the content box's cross start.</summary>
    struct Line
    {
        public int Start, End;
        public float Cross, Offset;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static float Clamp(float v, float min, float max)
    {
        if (v > max)
        {
            v = max;
        }

        if (v < min)
        {
            v = min;
        }

        return v;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static float ResolveOr(Length l, float parent, float fallback)
    {
        var r = l.Resolve(parent);
        return float.IsNaN(r) ? fallback : r;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static (float, float) Layout(LayoutTree t, int id, float kw, float kh, float aw, float ah, bool perform)
    {
        // The latest answer for the mode asked, here; all else in Work, so what most queries never need doesn't
        // weigh on the one call every query makes. A perform-layout result is in the box: every caller writes it
        // there as soon as it gets it.
        ref var n = ref t.Nodes[id];
        if (perform)
        {
            if ((n.Flags & LayoutTree.RecordFlags.LayoutValid) != 0 && n.LayoutKey.Matches(kw, kh, aw, ah))
            {
                return (n.Box.Width, n.Box.Height);
            }
        }
        else if ((n.Flags & LayoutTree.RecordFlags.SizeValid) != 0 && n.SizeKey.Matches(kw, kh, aw, ah))
        {
            return (n.SizeW, n.SizeH);
        }

        return Work(t, id, kw, kh, aw, ah, perform);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static (float, float) Work(LayoutTree t, int id, float kw, float kh, float aw, float ah, bool perform)
    {
        ref var n = ref t.Nodes[id];
        if (!perform)
        {
            // Asked for its size with both sizes known, any box answers them, held to its own limits: nothing to
            // work out and nothing to keep, so the entries stay for the constraints that cost something.
            if (!float.IsNaN(kw) && !float.IsNaN(kh))
            {
                ref readonly var st = ref t.StyleOf(id);
                return (Clamp(kw, ResolveOr(st.MinWidth, aw, 0), ResolveOr(st.MaxWidth, aw, float.PositiveInfinity)),
                    Clamp(kh, ResolveOr(st.MinHeight, ah, 0), ResolveOr(st.MaxHeight, ah, float.PositiveInfinity)));
            }
            if (n.Earlier != 0 && (n.Flags & LayoutTree.RecordFlags.SizeValid) != 0)
            {
                var pool = t.EarlierSizes;
                for (int i = n.Earlier, e = n.Payload - 1; i > 0; i--)
                {
                    ref var x = ref pool[e];
                    if (x.Key.Matches(kw, kh, aw, ah))
                    {
                        return (x.W, x.H);
                    }

                    e = x.Next;
                }
            }
            if ((n.Flags & LayoutTree.RecordFlags.LayoutValid) != 0 && n.LayoutKey.Matches(kw, kh, aw, ah))
            {
                return (n.Box.Width, n.Box.Height);
            }
        }

        var result = (n.Flags & LayoutTree.RecordFlags.Leaf) != 0 ? LayoutLeaf(t, id, kw, kh, aw, ah, perform)
            : t.StyleOf(id).Display == Display.Grid ? GridLayout.Layout(t, id, kw, kh, aw, ah, perform)
            : LayoutFlex(t, id, kw, kh, aw, ah, perform, useRatio: true);

        n = ref t.Nodes[id];
        if (perform)
        {
            n.LayoutKey = new LayoutTree.CacheKey(kw, kh, aw, ah);
            n.Flags |= LayoutTree.RecordFlags.LayoutValid;
        }
        else
        {
            // A container keeps the result it replaces among its earlier ones; with the cache cleared since, it has none.
            // (A leaf keeps none: it works out only itself again.)
            if ((n.Flags & LayoutTree.RecordFlags.Leaf) == 0)
            {
                if ((n.Flags & LayoutTree.RecordFlags.SizeValid) != 0)
                {
                    KeepEarlier(t, ref n);
                }
                else
                {
                    n.Earlier = 0;
                }
            }
            n.SizeKey = new LayoutTree.CacheKey(kw, kh, aw, ah);
            n.SizeW = result.Item1; n.SizeH = result.Item2;
            n.Flags |= LayoutTree.RecordFlags.SizeValid;
        }
        return result;
    }

    /// <summary>Keep a container's size result, about to be replaced, among its earlier ones: after those it has, or over the last when it has all it keeps.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void KeepEarlier(LayoutTree t, ref LayoutTree.Record n)
    {
        int at = Math.Min((int)n.Earlier, LayoutTree.MaxEarlier - 1);
        if (n.Payload == 0)
        {
            n.Payload = t.EarlierEntry() + 1;
        }

        int e = n.Payload - 1;
        for (int i = 0; i < at; i++)
        {
            int next = t.EarlierSizes[e].Next;
            if (next < 0)
            {
                next = t.EarlierEntry();   // may move the pool: link it after, in the one it is in
                t.EarlierSizes[e].Next = next;
            }
            e = next;
        }
        ref var x = ref t.EarlierSizes[e];
        x.Key = n.SizeKey; x.W = n.SizeW; x.H = n.SizeH;
        n.Earlier = (byte)(at + 1);
    }

    /// <summary>A node's own box and shadow, relative to its border box.</summary>
    internal static Bounds OwnInk(in Style st, float w, float h)
    {
        var own = new Bounds(0, 0, w, h);
        if (st.Shadow is not BoxShadow sh)
        {
            return own;
        }

        return own.Union(own.Offset(sh.Offset).Dilate(sh.Spread + sh.Blur * 3));
    }

    /// <summary>
    /// A box's own border-box size from its constraints and style, NaN where it depends on content: a known
    /// size wins, then the style's, then one worked out from the other through the aspect ratio.
    /// </summary>
    internal static void OwnSize(in Style st, float kw, float kh, float aw, float ah, bool useRatio, out float w, out float h)
    {
        w = float.IsNaN(kw) ? st.Width.Resolve(aw) : kw;
        h = float.IsNaN(kh) ? st.Height.Resolve(ah) : kh;
        if (useRatio && st.AspectRatio > 0)
        {
            if (float.IsNaN(h) && !float.IsNaN(w))
            {
                h = w / st.AspectRatio;
            }
            else if (float.IsNaN(w) && !float.IsNaN(h))
            {
                w = h * st.AspectRatio;
            }
        }
    }

    static (float, float) LayoutLeaf(LayoutTree t, int id, float kw, float kh, float aw, float ah, bool perform)
    {
        ref readonly var st = ref t.StyleOf(id);
        OwnSize(st, kw, kh, aw, ah, useRatio: true, out float w, out float h);
        float padW = st.Padding.Horizontal + st.BorderWidths.Horizontal;
        float padH = st.Padding.Vertical + st.BorderWidths.Vertical;
        if (float.IsNaN(w) || float.IsNaN(h))
        {
            var m = t.Measurer!.Measure(t, id, t.Nodes[id].Payload, float.IsNaN(w) ? aw - padW : w - padW);
            if (float.IsNaN(w))
            {
                w = m.Width + padW;
            }

            if (float.IsNaN(h))
            {
                h = st.AspectRatio > 0 ? w / st.AspectRatio : m.Height + padH;
            }
        }
        w = Clamp(w, ResolveOr(st.MinWidth, aw, 0), ResolveOr(st.MaxWidth, aw, float.PositiveInfinity));
        h = Clamp(h, ResolveOr(st.MinHeight, ah, 0), ResolveOr(st.MaxHeight, ah, float.PositiveInfinity));
        // Content can draw outside a box its parent sized (text squeezed narrower than its line still
        // draws the whole line), so the leaf's ink comes from its measurer, not from w and h.
        if (perform && t.Ink is { } ink)
        {
            ink[id] = OwnInk(st, w, h).Union(t.Measurer!.Ink(t, id, t.Nodes[id].Payload, w, h));
        }

        return (w, h);
    }

    static (float, float) LayoutFlex(LayoutTree t, int id, float kw, float kh, float aw, float ah, bool perform, bool useRatio)
    {
        var nodes = t.Nodes;
        ref readonly var st = ref t.StyleOf(id);
        bool row = st.Direction == FlexDirection.Row;
        bool wrap = st.Wrap != FlexWrap.NoWrap;

        // Own size (border box), possibly indefinite (NaN).
        OwnSize(st, kw, kh, aw, ah, useRatio, out float w, out float h);
        if (useRatio && st.AspectRatio > 0 && float.IsNaN(w) && float.IsNaN(h))
        {
            // Neither size is known: the content gives the width and the ratio the height.
            (w, _) = LayoutFlex(t, id, kw, kh, aw, ah, perform: false, useRatio: false);
            h = w / st.AspectRatio;
        }
        float minW = ResolveOr(st.MinWidth, aw, 0), maxW = ResolveOr(st.MaxWidth, aw, float.PositiveInfinity);
        float minH = ResolveOr(st.MinHeight, ah, 0), maxH = ResolveOr(st.MaxHeight, ah, float.PositiveInfinity);
        if (!float.IsNaN(w))
        {
            w = Clamp(w, minW, maxW);
        }

        if (!float.IsNaN(h))
        {
            h = Clamp(h, minH, maxH);
        }

        if (!perform && !float.IsNaN(w) && !float.IsNaN(h))
        {
            return (w, h);   // its style or ratio gives both
        }

        var pad = st.Padding;
        var bor = st.BorderWidths;
        float pbW = pad.Horizontal + bor.Horizontal, pbH = pad.Vertical + bor.Vertical;
        float innerW = float.IsNaN(w) ? float.NaN : MathF.Max(0, w - pbW);
        float innerH = float.IsNaN(h) ? float.NaN : MathF.Max(0, h - pbH);

        // Available space for children (inner), scroll axes are unbounded.
        float availInnerW = !float.IsNaN(innerW) ? innerW : aw - pbW;
        float availInnerH = !float.IsNaN(innerH) ? innerH : ah - pbH;
        // Items along a scroll axis aren't shrunk to fit; nor are a measured node's (MeasureContent).
        bool scrollMain = (((int)(row ? st.OverflowX : st.OverflowY) | (st.MeasureContent ? 2 : 0)) & 2) != 0;
        if (st.OverflowX == Overflow.Scroll)
        {
            availInnerW = float.PositiveInfinity;
        }

        if (st.OverflowY == Overflow.Scroll)
        {
            availInnerH = float.PositiveInfinity;
        }

        float innerMain = row ? innerW : innerH;
        float innerCross = row ? innerH : innerW;
        float availMain = row ? availInnerW : availInnerH;
        float availCross = row ? availInnerH : availInnerW;
        float mainGap = row ? st.ColumnGap : st.RowGap, crossGap = row ? st.RowGap : st.ColumnGap;

        int count = nodes[id].ChildCount;
        if (count == 0)
        {
            return LayoutChildless(t, id, st, row, w, h, innerMain, innerCross, minW, maxW, minH, maxH, perform);
        }

        int itemTop = t.FlexItemTop;
        if (itemTop + count > t.FlexItems.Length)
        {
            Array.Resize(ref t.FlexItems, Math.Max(itemTop + count, t.FlexItems.Length * 2));   // ancestors keep the slices they hold
        }

        Span<Item> items = t.FlexItems.AsSpan(itemTop, count);
        t.FlexItemTop = itemTop + count;
        Line[]? rentedLines = null;
        int ni = 0;
        try
        {
            // Items at their hypothetical main sizes, with margins: the one line's length when there is one line.
            float hypothetical = 0;
            for (int c = nodes[id].FirstChild; c != 0; c = nodes[c].NextSibling)
            {
                ref readonly var cs = ref t.StyleOf(c);
                if (cs.Hidden || cs.Position != Position.Relative)
                {
                    continue;
                }

                ref var it = ref items[ni++];
                it.Node = c;
                var m = cs.Margin;
                it.MarginMainStart = row ? m.Left : m.Top;
                it.MarginMainEnd = row ? m.Right : m.Bottom;
                it.MarginCrossStart = row ? m.Top : m.Left;
                it.MarginCrossEnd = row ? m.Bottom : m.Right;
                float marginCross = it.MarginCrossStart + it.MarginCrossEnd;
                it.Align = cs.AlignSelf ?? st.AlignItems;

                // A stretched item's cross size is the line's: the container's own when there is one line,
                // known only once the lines are when they may be several.
                float crossDef = (row ? cs.Height : cs.Width).Resolve(innerCross);
                bool autoStretch = float.IsNaN(crossDef) && it.Align == Align.Stretch;
                float stretch = autoStretch && !wrap && !float.IsNaN(innerCross) ? MathF.Max(0, innerCross - marginCross) : float.NaN;
                it.KnownCross = !float.IsNaN(crossDef) ? crossDef : stretch;
                it.DeferredStretch = autoStretch && (wrap || float.IsNaN(innerCross));

                float mainDef = (row ? cs.Width : cs.Height).Resolve(innerMain);
                float basisDef = cs.FlexBasis.Resolve(innerMain);
                bool contentBased = false;
                float basis;
                if (!float.IsNaN(basisDef))
                {
                    basis = basisDef;
                }
                else if (!float.IsNaN(mainDef))
                {
                    basis = mainDef;
                }
                else
                {
                    float cAvailW = (row ? availMain : availCross) - (row ? it.MarginMainStart + it.MarginMainEnd : marginCross);
                    float cAvailH = (row ? availCross : availMain) - (row ? marginCross : it.MarginMainStart + it.MarginMainEnd);
                    var (cw, ch) = Layout(t, c, row ? float.NaN : it.KnownCross, row ? it.KnownCross : float.NaN, cAvailW, cAvailH, false);
                    basis = row ? cw : ch;
                    contentBased = true;
                }

                var minL = row ? cs.MinWidth : cs.MinHeight;
                bool visibleMain = (row ? cs.OverflowX : cs.OverflowY) == Overflow.Visible;
                it.Min = minL.IsAuto ? (contentBased && visibleMain && cs.AspectRatio <= 0 ? basis : 0) : ResolveOr(minL, innerMain, 0);
                it.Max = ResolveOr(row ? cs.MaxWidth : cs.MaxHeight, innerMain, float.PositiveInfinity);
                it.Basis = basis;
                it.Main = Clamp(basis, it.Min, it.Max);
                it.Grow = cs.FlexGrow;
                it.Shrink = cs.FlexShrink;
                hypothetical += it.Main + it.MarginMainStart + it.MarginMainEnd;
            }
            if (ni > 1)
            {
                hypothetical += mainGap * (ni - 1);
            }

            // Break into lines: where the next item would pass the container's main size (or, while that is
            // unknown, its maximum or the space available). One line unless wrapping.
            float lineLimit = !float.IsNaN(innerMain) ? innerMain
                : row ? MathF.Min(maxW - pbW, availMain) : MathF.Min(maxH - pbH, availMain);
            int lineCount = 1;
            var single = new Line { Start = 0, End = ni };
            Span<Line> lines = wrap && ni > 1 ? (rentedLines = ArrayPool<Line>.Shared.Rent(ni)) : new Span<Line>(ref single);
            lines[0] = single;
            if (wrap && ni > 1 && float.IsFinite(lineLimit))
            {
                float run = 0;
                lineCount = 0;
                int start = 0;
                for (int i = 0; i < ni; i++)
                {
                    ref var it = ref items[i];
                    float outer = it.Main + it.MarginMainStart + it.MarginMainEnd;
                    if (i > start && run + mainGap + outer > lineLimit + 0.001f)
                    {
                        lines[lineCount++] = new Line { Start = start, End = i };
                        start = i;
                        run = outer;
                    }
                    else
                    {
                        run += (i > start ? mainGap : 0) + outer;
                    }
                }
                lines[lineCount++] = new Line { Start = start, End = ni };
            }
            bool multi = wrap;

            // Resolve the container's main size if content-based: its longest line.
            if (float.IsNaN(innerMain))
            {
                float longest = lineCount == 1 ? hypothetical : 0;
                if (lineCount > 1)
                {
                    for (int l = 0; l < lineCount; l++)
                    {
                        longest = MathF.Max(longest, HypotheticalMain(items, lines[l], mainGap));
                    }
                }

                float min = row ? minW - pbW : minH - pbH, max = row ? maxW - pbW : maxH - pbH;
                innerMain = Clamp(longest, MathF.Max(0, min), max);
            }

            // Grow / shrink each line (single pass).
            if (lineCount == 1)
            {
                Flex(items, lines[0], innerMain - hypothetical, scrollMain);
            }
            else
            {
                for (int l = 0; l < lineCount; l++)
                {
                    Flex(items, lines[l], innerMain - HypotheticalMain(items, lines[l], mainGap), scrollMain);
                }
            }

            // Cross sizes: lay out items whose constraints are now final; defer stretch items whose line's
            // cross size is still unknown. A line is as tall as its tallest item.
            for (int l = 0; l < lineCount; l++)
            {
                ref var line = ref lines[l];
                float maxCross = 0;
                for (int i = line.Start; i < line.End; i++)
                {
                    ref var it = ref items[i];
                    var c = it.Node;
                    float marginCross = it.MarginCrossStart + it.MarginCrossEnd;
                    float cAvailW = row ? it.Main : availCross - marginCross;
                    float cAvailH = row ? availCross - marginCross : it.Main;
                    bool final = perform && !it.DeferredStretch;
                    var (cw, ch) = Layout(t, c, row ? it.Main : it.KnownCross, row ? it.KnownCross : it.Main, cAvailW, cAvailH, final);
                    it.Cross = row ? ch : cw;
                    if (final)
                    {
                        Resize(t, nodes, c, cw, ch);
                    }

                    maxCross = MathF.Max(maxCross, it.Cross + marginCross);
                }
                line.Cross = maxCross;
            }

            if (float.IsNaN(innerCross))
            {
                float sum = 0;
                for (int l = 0; l < lineCount; l++)
                {
                    sum += lines[l].Cross;
                }

                sum += crossGap * (lineCount - 1);
                float min = row ? minH - pbH : minW - pbW, max = row ? maxH - pbH : maxW - pbW;
                innerCross = Clamp(sum, MathF.Max(0, min), max);
            }

            float outW = row ? innerMain + pbW : innerCross + pbW;
            float outH = row ? innerCross + pbH : innerMain + pbH;
            if (!float.IsNaN(w))
            {
                outW = w;
            }

            if (!float.IsNaN(h))
            {
                outH = h;
            }

            if (!perform)
            {
                return (outW, outH);
            }

            // Lines across the cross axis: one line fills the container; several share its spare space.
            if (!multi)
            {
                lines[0].Cross = innerCross;
            }
            else
            {
                float used = crossGap * (lineCount - 1);
                for (int l = 0; l < lineCount; l++)
                {
                    used += lines[l].Cross;
                }

                float free = innerCross - used, at = 0, extra = 0;
                switch (st.AlignContent)
                {
                    case AlignContent.Stretch:
                        if (free > 0)
                        {
                            for (int l = 0; l < lineCount; l++)
                            {
                                lines[l].Cross += free / lineCount;
                            }
                        }

                        break;
                    case AlignContent.Center: at = free / 2; break;
                    case AlignContent.End: at = free; break;
                    case AlignContent.SpaceBetween: extra = lineCount > 1 && free > 0 ? free / (lineCount - 1) : 0; break;
                    case AlignContent.SpaceAround: if (free > 0) { extra = free / lineCount; at = extra / 2; } break;
                }
                for (int l = 0; l < lineCount; l++)
                {
                    lines[l].Offset = at;
                    at += lines[l].Cross + crossGap + extra;
                }
                if (st.Wrap == FlexWrap.WrapReverse)
                {
                    for (int l = 0; l < lineCount; l++)
                    {
                        lines[l].Offset = innerCross - lines[l].Offset - lines[l].Cross;
                    }
                }
            }

            // Deferred stretch items now get their line's cross size.
            for (int l = 0; l < lineCount; l++)
            {
                var line = lines[l];
                for (int i = line.Start; i < line.End; i++)
                {
                    ref var it = ref items[i];
                    if (!it.DeferredStretch)
                    {
                        continue;
                    }

                    var c = it.Node;
                    float cross = MathF.Max(0, line.Cross - it.MarginCrossStart - it.MarginCrossEnd);
                    var (cw, ch) = Layout(t, c, row ? it.Main : cross, row ? cross : it.Main, row ? it.Main : cross, row ? cross : it.Main, true);
                    Resize(t, nodes, c, cw, ch);
                    it.Cross = row ? ch : cw;
                }
            }

            // Position along main (justify) and cross (align), line by line.
            float mainStart = row ? pad.Left + bor.Left : pad.Top + bor.Top;
            float crossStart = row ? pad.Top + bor.Top : pad.Left + bor.Left;
            float contentMain = 0, contentCross = 0;
            // Ink is gathered as children are placed; a child's own ink is final once it has been laid out.
            var inks = t.Ink;
            bool gather = inks != null && !st.ClipsContent;
            var ink = inks != null ? OwnInk(st, outW, outH) : default;
            for (int l = 0; l < lineCount; l++)
            {
                var line = lines[l];
                int n = line.End - line.Start;
                float used = n > 1 ? mainGap * (n - 1) : 0;
                for (int i = line.Start; i < line.End; i++)
                {
                    used += items[i].Main + items[i].MarginMainStart + items[i].MarginMainEnd;
                }

                float remaining = MathF.Max(0, innerMain - used);
                float offset = 0, extra = 0;
                switch (st.JustifyContent)
                {
                    case Justify.Center: offset = remaining / 2; break;
                    case Justify.End: offset = remaining; break;
                    case Justify.SpaceBetween: extra = n > 1 ? remaining / (n - 1) : 0; break;
                    case Justify.SpaceAround: extra = n > 0 ? remaining / n : 0; offset = extra / 2; break;
                }
                float pos = mainStart + offset;
                for (int i = line.Start; i < line.End; i++)
                {
                    ref var it = ref items[i];
                    pos += it.MarginMainStart;
                    float crossFree = line.Cross - it.Cross - it.MarginCrossStart - it.MarginCrossEnd;
                    float crossOff = it.Align switch
                    {
                        Align.Center => crossFree / 2,
                        Align.End => crossFree,
                        _ => 0,
                    };
                    float cpos = crossStart + line.Offset + it.MarginCrossStart + crossOff;
                    if (row)
                    {
                        Move(t, nodes, it.Node, pos, cpos);
                    }
                    else
                    {
                        Move(t, nodes, it.Node, cpos, pos);
                    }

                    if (gather) { ref readonly var ib = ref nodes[it.Node].Box; ink = ink.Union(inks![it.Node].Offset(new Point(ib.X, ib.Y))); }
                    pos += it.Main + it.MarginMainEnd;
                    contentMain = MathF.Max(contentMain, pos);
                    contentCross = MathF.Max(contentCross, cpos + it.Cross + it.MarginCrossEnd);
                    pos += mainGap + extra;
                }
            }

            float endMain = row ? pad.Right + bor.Right : pad.Bottom + bor.Bottom;
            float endCross = row ? pad.Bottom + bor.Bottom : pad.Right + bor.Right;
            if (LayoutTree.KeepsContent(st))
            {
                t.SetContentSize(id, row
                    ? new Size(contentMain + endMain, contentCross + endCross)
                    : new Size(contentCross + endCross, contentMain + endMain));
            }

            PlaceAbsolute(t, id, st, outW, outH, gather, ref ink);
            if (inks != null)
            {
                inks[id] = ink;
            }

            return (outW, outH);
        }
        finally
        {
            t.FlexItemTop = itemTop;
            if (rentedLines != null)
            {
                ArrayPool<Line>.Shared.Return(rentedLines);
            }
        }
    }

    /// <summary>
    /// A container with no children, as <see cref="LayoutFlex"/> would lay it out: its content is empty, so it is its
    /// own size or its padding and border. Many boxes are this (cells, swatches, spacers, icons' frames), and the
    /// full path's lines and passes cost more than the box.
    /// </summary>
    static (float, float) LayoutChildless(LayoutTree t, int id, in Style st, bool row, float w, float h,
        float innerMain, float innerCross, float minW, float maxW, float minH, float maxH, bool perform)
    {
        var pad = st.Padding;
        var bor = st.BorderWidths;
        float pbW = pad.Horizontal + bor.Horizontal, pbH = pad.Vertical + bor.Vertical;
        if (float.IsNaN(innerMain))
        {
            innerMain = Clamp(0, MathF.Max(0, row ? minW - pbW : minH - pbH), row ? maxW - pbW : maxH - pbH);
        }

        if (float.IsNaN(innerCross))
        {
            innerCross = Clamp(0, MathF.Max(0, row ? minH - pbH : minW - pbW), row ? maxH - pbH : maxW - pbW);
        }

        float outW = float.IsNaN(w) ? (row ? innerMain : innerCross) + pbW : w;
        float outH = float.IsNaN(h) ? (row ? innerCross : innerMain) + pbH : h;
        if (!perform)
        {
            return (outW, outH);
        }

        if (LayoutTree.KeepsContent(st))
        {
            float endMain = row ? pad.Right + bor.Right : pad.Bottom + bor.Bottom;
            float endCross = row ? pad.Bottom + bor.Bottom : pad.Right + bor.Right;
            t.SetContentSize(id, row ? new Size(endMain, endCross) : new Size(endCross, endMain));
        }
        if (t.Ink is { } inks)
        {
            inks[id] = OwnInk(st, outW, outH);
        }

        return (outW, outH);
    }

    /// <summary>A line's items at their hypothetical main sizes, with margins and gaps.</summary>
    static float HypotheticalMain(Span<Item> items, in Line line, float gap)
    {
        float sum = line.End - line.Start > 1 ? gap * (line.End - line.Start - 1) : 0;
        for (int i = line.Start; i < line.End; i++)
        {
            sum += items[i].Main + items[i].MarginMainStart + items[i].MarginMainEnd;
        }

        return sum;
    }

    /// <summary>Share a line's free main space (or its overflow) among its items by their grow (or shrink) factors.</summary>
    static void Flex(Span<Item> items, in Line line, float free, bool scrollMain)
    {
        if (free == 0 || (free < 0 && scrollMain))
        {
            return;
        }

        float sumGrow = 0, sumShrinkScaled = 0;
        for (int i = line.Start; i < line.End; i++)
        {
            sumGrow += items[i].Grow;
            sumShrinkScaled += items[i].Shrink * items[i].Basis;
        }
        if (free > 0 && sumGrow > 0)
        {
            for (int i = line.Start; i < line.End; i++)
            {
                ref var it = ref items[i];
                if (it.Grow > 0)
                {
                    it.Main = Clamp(it.Main + free * it.Grow / sumGrow, it.Min, it.Max);
                }
            }
        }
        else if (free < 0 && sumShrinkScaled > 0)
        {
            for (int i = line.Start; i < line.End; i++)
            {
                ref var it = ref items[i];
                float s = it.Shrink * it.Basis;
                if (s > 0)
                {
                    it.Main = Clamp(it.Main + free * s / sumShrinkScaled, it.Min, it.Max);
                }
            }
        }
    }

    /// <summary>
    /// Lay out and place a container's absolutely positioned children, relative to its padding box, and its fixed ones,
    /// relative to the window (their boxes are in window coordinates).
    /// </summary>
    internal static void PlaceAbsolute(LayoutTree t, int id, in Style st, float outW, float outH, bool gather, ref Bounds ink)
    {
        var nodes = t.Nodes;
        var bor = st.BorderWidths;
        var pad = st.Padding;
        for (int c = nodes[id].FirstChild; c != 0; c = nodes[c].NextSibling)
        {
            ref readonly var cs = ref t.StyleOf(c);
            if (cs.Hidden || cs.Position == Position.Relative)
            {
                continue;
            }

            if (cs.Position == Position.Fixed)
            {
                PlaceFixed(t, c, in cs);
                // It draws wherever the window places it, so what holds it is never skipped as out of sight.
                if (gather)
                {
                    ink = Bounds.Infinite;
                }

                continue;
            }
            float pbBoxW = outW - bor.Horizontal, pbBoxH = outH - bor.Vertical;
            var ins = cs.Inset;
            float cw = cs.Width.Resolve(pbBoxW), ch = cs.Height.Resolve(pbBoxH);
            if (float.IsNaN(cw) && !float.IsNaN(ins.Left) && !float.IsNaN(ins.Right))
            {
                cw = MathF.Max(0, pbBoxW - ins.Left - ins.Right);
            }

            if (float.IsNaN(ch) && !float.IsNaN(ins.Top) && !float.IsNaN(ins.Bottom))
            {
                ch = MathF.Max(0, pbBoxH - ins.Top - ins.Bottom);
            }

            var (rw, rh) = Layout(t, c, cw, ch, pbBoxW, pbBoxH, true);
            float rx = !float.IsNaN(ins.Left) ? bor.Left + ins.Left : !float.IsNaN(ins.Right) ? outW - bor.Right - ins.Right - rw : bor.Left + pad.Left;
            float ry = !float.IsNaN(ins.Top) ? bor.Top + ins.Top : !float.IsNaN(ins.Bottom) ? outH - bor.Bottom - ins.Bottom - rh : bor.Top + pad.Top;
            Place(t, nodes, c, rx, ry, rw, rh);
            if (gather && t.Ink is { } inks)
            {
                ink = ink.Union(inks[c].Offset(new Point(rx, ry)));
            }
        }
    }

    /// <summary>A fixed box: laid out against the window and placed at its insets from the window's edges.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void PlaceFixed(LayoutTree t, int c, in Style cs)
    {
        t.NoteFixed(c);
        float vw = t.Viewport.Width, vh = t.Viewport.Height;
        var ins = cs.Inset;
        float cw = cs.Width.Resolve(vw), ch = cs.Height.Resolve(vh);
        if (float.IsNaN(cw) && !float.IsNaN(ins.Left) && !float.IsNaN(ins.Right))
        {
            cw = MathF.Max(0, vw - ins.Left - ins.Right);
        }

        if (float.IsNaN(ch) && !float.IsNaN(ins.Top) && !float.IsNaN(ins.Bottom))
        {
            ch = MathF.Max(0, vh - ins.Top - ins.Bottom);
        }

        var (rw, rh) = Layout(t, c, cw, ch, vw, vh, true);
        float rx = !float.IsNaN(ins.Left) ? ins.Left : !float.IsNaN(ins.Right) ? vw - ins.Right - rw : 0;
        float ry = !float.IsNaN(ins.Top) ? ins.Top : !float.IsNaN(ins.Bottom) ? vh - ins.Bottom - rh : 0;
        Place(t, t.Nodes, c, rx, ry, rw, rh);
    }
}
