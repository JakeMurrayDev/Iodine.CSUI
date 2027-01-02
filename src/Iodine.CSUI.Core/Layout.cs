using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Defines leaf content, such as text, that can size itself.</summary>
internal interface IMeasurable
{
    /// <summary>Measures the content, given the width available for it.</summary>
    /// <param name="availableWidth">The width available, which may be <see cref="float.PositiveInfinity"/>.</param>
    /// <returns>The content's size.</returns>
    Size Measure(float availableWidth);
}

/// <summary>Defines what measures the leaves of a <see cref="LayoutTree"/>.</summary>
/// <remarks>A tree has one measurer.</remarks>
internal interface ILeafMeasure
{
    /// <summary>Measures a leaf's content, given the width available to it.</summary>
    /// <remarks>
    /// It runs in the middle of layout, which holds references into the tree's arrays: it must not add or free nodes.
    /// </remarks>
    /// <param name="tree">The tree the leaf is in.</param>
    /// <param name="node">The leaf's id.</param>
    /// <param name="payload">What the tree's owner stored with <see cref="LayoutTree.SetLeaf"/>.</param>
    /// <param name="availableWidth">The width available, which may be <see cref="float.PositiveInfinity"/>.</param>
    /// <returns>The content's size.</returns>
    Size Measure(LayoutTree tree, int node, int payload, float availableWidth);

    /// <summary>Gets how wide a container marked by <see cref="LayoutTree.UseNaturalWidth"/> is when nothing else says.</summary>
    /// <param name="node">The container's id.</param>
    /// <returns>The width of its border box.</returns>
    float NaturalWidth(int node) => 0;

    /// <summary>Gets how wide a character is in a node's own font, for a length made with <see cref="Length.Characters"/>.</summary>
    /// <param name="node">The node's id.</param>
    /// <returns>The advance of a "0", or NaN where there are no fonts, which leaves the length indefinite.</returns>
    float CharacterWidth(int node) => float.NaN;

    /// <summary>Gets how far down a leaf of a given size its first line of text has its baseline.</summary>
    /// <param name="tree">The tree the leaf is in.</param>
    /// <param name="node">The leaf's id.</param>
    /// <param name="payload">What the tree's owner stored with <see cref="LayoutTree.SetLeaf"/>.</param>
    /// <param name="width">The width of the leaf's border box.</param>
    /// <returns>The distance from the border box's top, or NaN for a leaf with no text.</returns>
    float Baseline(LayoutTree tree, int node, int payload, float width) => float.NaN;

    /// <summary>Gets where a leaf draws, now that its border box has its final size.</summary>
    /// <remarks>
    /// It is asked once per final layout pass, and only by a tree that tracks ink. The default is the measured content at
    /// the content box; a measurer whose drawing can overhang that, as glyphs can, returns more.
    /// </remarks>
    /// <param name="tree">The tree the leaf is in.</param>
    /// <param name="node">The leaf's id.</param>
    /// <param name="payload">What the tree's owner stored with <see cref="LayoutTree.SetLeaf"/>.</param>
    /// <param name="width">The width of the leaf's border box.</param>
    /// <param name="height">The height of the leaf's border box.</param>
    /// <param name="content">Where the content is, relative to the border box: without what overhangs it, and as far as it is shown.</param>
    /// <returns>Where the leaf draws, relative to its border box.</returns>
    Bounds Ink(LayoutTree tree, int node, int payload, float width, float height, out Bounds content)
    {
        ref readonly var st = ref tree.StyleOf(node);
        var m = Measure(tree, node, payload, width - st.Padding.Horizontal - st.BorderWidths.Horizontal);
        return content = new Bounds(st.Padding.Left + st.BorderWidths.Left, st.Padding.Top + st.BorderWidths.Top, m.Width, m.Height);
    }
}

/// <summary>Represents a node's layout result in logical pixels, relative to its parent's border box.</summary>
public record struct LayoutBox
{
    /// <summary>Represents the x of the box's left edge, relative to the parent's border box.</summary>
    public float X;

    /// <summary>Represents the y of the box's top edge, relative to the parent's border box.</summary>
    public float Y;

    /// <summary>Represents the box's width.</summary>
    public float Width;

    /// <summary>Represents the box's height.</summary>
    public float Height;

    /// <summary>Gets the box as bounds.</summary>
    /// <value>The box, relative to the parent's border box.</value>
    public readonly Bounds Local => new(X, Y, Width, Height);
}

/// <summary>Specifies what a change mark on a <see cref="LayoutTree"/> node says.</summary>
/// <remarks><see cref="LayoutTree.MarkChanged"/> leaves the marks.</remarks>
[Flags]
internal enum ChangeMarks : byte
{
    /// <summary>Specifies no mark.</summary>
    None = 0,

    /// <summary>Specifies that the node changed, perhaps in how it sits among its parent's children: its kind, its children, whether it shows.</summary>
    Changed = 1,

    /// <summary>Specifies that the node, or something below it, has a mark.</summary>
    Below = 2,

    /// <summary>Specifies that only what the node says of itself changed, such as a state.</summary>
    States = 4,

    /// <summary>Specifies that only what each node in the node's subtree says of itself changed, as <see cref="States"/> does for one node.</summary>
    StatesWithin = 8,
}

/// <summary>Specifies where a node's window position may have changed since a reader last took the marks.</summary>
/// <remarks><see cref="LayoutTree.MarkMoved"/> leaves the marks.</remarks>
[Flags]
internal enum MoveMarks : byte
{
    /// <summary>Specifies no mark.</summary>
    None = 0,

    /// <summary>Specifies that the node's box changed, or it joined a new parent: it and everything in it may be somewhere else.</summary>
    Moved = 1,

    /// <summary>Specifies that the node's scroll offset changed: everything in it is somewhere else, though it is not.</summary>
    Scrolled = 2,

    /// <summary>Specifies that something below the node has a mark.</summary>
    Below = 4,
}

/// <summary>Represents layout nodes as records in one array, addressed by integer id, where 0 means none.</summary>
/// <remarks>
/// <para>
/// Children are an intrusive linked list, a node's style is an id into the shared <see cref="StyleTable"/>, and the
/// records hold no references, so a tree of any size is a handful of objects for the GC.
/// </para>
/// <para>
/// The window keeps one tree and frees subtrees as they leave. Freed ids are reused, and a generation number
/// per record lets handles detect that their node is gone.
/// </para>
/// <para>
/// Results are stored relative to the parent, so a subtree whose inputs did not change can be skipped and simply
/// placed again.
/// </para>
/// </remarks>
internal sealed class LayoutTree
{
    [Flags]
    internal enum RecordFlags : ushort
    {
        Live = 1, Leaf = 2, SizeValid = 4, LayoutValid = 8,
        Changed = 16, ChangedBelow = 32, States = 64, StatesWithin = 128,
        RightToLeft = 256, OwnDirection = 512,
        NaturalWidth = 1024, Pinned = 2048, RunsOut = 4096, OwnLength = 8192, HasExtent = 16384, HoldsReach = 32768,

        /// <summary>Something runs out of the node, or out of a child of it: how far has to be looked at as it is laid out.</summary>
        Reaching = RunsOut | HoldsReach,
    }

    /// <summary>
    /// One node: 92 bytes. Every layout result is written to the node's <see cref="Box"/> as soon as it is
    /// computed, so the layout cache keeps only its key and reads its value from the box.
    /// </summary>
    internal struct Record
    {
        public int Gen;
        public RecordFlags Flags;
        public MoveMarks Moves;
        public byte Earlier;
        public int Parent, FirstChild, LastChild, NextSibling, ChildCount;
        public int Style;
        public int Payload;
        public LayoutBox Box;
        public CacheKey SizeKey, LayoutKey;
        public float SizeW, SizeH;
    }

    internal readonly NativeBuffer<Record> Nodes = new(256);

    /// <summary>A size result and the constraints it was worked out for.</summary>
    internal struct SizeEntry
    {
        public CacheKey Key;
        public float W, H;
        public int Next;
    }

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

    readonly Dictionary<int, Size> _content = new();
    readonly Dictionary<int, Reach> _reaches = new();
    Dictionary<int, float>? _origins, _extents;
    int _top = 1, _live;

    readonly NativeBuffer<ulong> _freeBits = new(256 / 64);
    int _freeCount, _freeHint;

    /// <summary>Represents the styles the tree's nodes refer to.</summary>
    public readonly StyleTable Styles = new();

    /// <summary>Represents what measures the tree's leaves, or <see langword="null"/> for none.</summary>
    public ILeafMeasure? Measurer;

    /// <summary>Gets how large text is beside its usual size, which lengths made with <see cref="Length.Text"/> grow by.</summary>
    /// <value>The factor; 1 for the usual size.</value>
    internal float TextScale { get; private set; } = 1;

    /// <summary>
    /// Changes how large text is. Any node may have a length that grows with it, those kept out of the tree for reuse too, so
    /// nothing laid out before is kept.
    /// </summary>
    /// <param name="scale">How large text is beside its usual size.</param>
    /// <returns><see langword="true"/> if it changed; otherwise, <see langword="false"/>.</returns>
    internal bool SetTextScale(float scale)
    {
        if (TextScale == scale)
        {
            return false;
        }

        TextScale = scale;
        for (int id = 1; id < _top; id++)
        {
            Nodes[id].Flags &= ~(RecordFlags.SizeValid | RecordFlags.LayoutValid);
        }

        return true;
    }

    /// <summary>
    /// How wide a character is for each node that has a length in them, by its id: NaN where none was measured, and empty until
    /// some node has one. <see cref="Begin"/> measures before anything is laid out.
    /// </summary>
    float[] _characters = [];
    int _charactersRegistered;

    /// <summary>
    /// Gets how wide a character is for a node with a length in them. A length only reads a number: a call there, though never
    /// made, kept the numbers around it out of registers and took 6% of a flex layout.
    /// </summary>
    /// <param name="id">The node's id.</param>
    /// <returns>The width, or NaN where there are no fonts.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal float CharacterOf(int id) => (uint)id < (uint)_characters.Length ? _characters[id] : float.NaN;

    /// <summary>Starts a layout, which nothing else does: whatever lays a tree out, and however, has each node's characters measured.</summary>
    /// <param name="root">The id of the root that is laid out.</param>
    /// <param name="size">The size it is laid out in.</param>
    internal void Begin(int root, Size size)
    {
        SetViewport(root, size);
        if (Length.CountsCharacters)
        {
            MeasureCharacters(root);
        }
    }

    /// <summary>
    /// Measures a character for every node below a root that is marked for layout and has a length in them. What isn't marked
    /// was measured when it last was, and has the font it had: whatever changes either marks it, and all it is in.
    /// </summary>
    /// <param name="root">The root's id.</param>
    void MeasureCharacters(int root)
    {
        for (int n = root; ;)
        {
            if ((Nodes[n].Flags & RecordFlags.LayoutValid) == 0)
            {
                MeasureCharacter(n);
                int first = Nodes[n].FirstChild;
                if (first != 0)
                {
                    n = first;
                    continue;
                }
            }

            while (n != root && Nodes[n].NextSibling == 0)
            {
                n = Nodes[n].Parent;
            }

            if (n == root)
            {
                return;
            }

            n = Nodes[n].NextSibling;
        }
    }

    /// <summary>Measures a character for one node, if it has a length in them.</summary>
    /// <param name="id">The node's id.</param>
    internal void MeasureCharacter(int id)
    {
        if (!StyleOf(id).InCharacters)
        {
            return;
        }

        if (id >= _characters.Length)
        {
            int had = _characters.Length;
            Array.Resize(ref _characters, Math.Max(Capacity, id + 1));
            _characters.AsSpan(had).Fill(float.NaN);
            if (had == 0)
            {
                _charactersRegistered = FontRegistry.Version;
            }
        }

        _characters[id] = Measurer?.CharacterWidth(id) ?? float.NaN;
    }

    /// <summary>
    /// For the framework's own checks: throws if a node laid out under a root has a length in characters of another width than
    /// its font has now. A font registered since is let be: what is laid out keeps the one it was laid out with, as text does.
    /// </summary>
    /// <param name="root">The root's id.</param>
    /// <exception cref="InvalidOperationException">A node's font changed, or it never was measured, and nothing marked it.</exception>
    internal void ValidateCharacters(int root)
    {
        if (_characters.Length == 0 || _charactersRegistered != FontRegistry.Version)
        {
            return;
        }

        for (int id = 1; id < _top; id++)
        {
            if ((Nodes[id].Flags & (RecordFlags.Live | RecordFlags.LayoutValid)) == (RecordFlags.Live | RecordFlags.LayoutValid)
                && StyleOf(id).InCharacters && Reaches(id, root)
                && !CharacterOf(id).Equals(Measurer?.CharacterWidth(id) ?? float.NaN))
            {
                throw new InvalidOperationException($"Iodine: node {id} was laid out with characters {CharacterOf(id)} wide, and its font's are {Measurer?.CharacterWidth(id)}.");
            }
        }
    }

    /// <summary>Gives back the widths of characters above a number of nodes, or all of them once no node has such a length.</summary>
    /// <param name="nodes">How many nodes the tree keeps room for.</param>
    void TrimCharacters(int nodes)
    {
        int id = Math.Min(_top, _characters.Length) - 1;
        while (id > 0 && ((Nodes[id].Flags & RecordFlags.Live) == 0 || !StyleOf(id).InCharacters))
        {
            id--;
        }

        if (id <= 0)
        {
            _characters = [];
        }
        else if (_characters.Length > nodes)
        {
            Array.Resize(ref _characters, nodes);
        }
    }

    /// <summary>
    /// The font a node has or inherits changed: one with a length in characters is laid out again. There is none to ask about
    /// until <see cref="Length.CountsCharacters"/>.
    /// </summary>
    /// <param name="id">The node's id.</param>
    internal void FontChanged(int id)
    {
        if (StyleOf(id).InCharacters)
        {
            MarkDirty(id);
        }
    }

    /// <summary>Told of each node that reads the other way than it did, once its style has followed.</summary>
    internal Action<int>? Turned;
    internal Action<int>? Dirtied;

    /// <summary>Initializes a new instance of the <see cref="LayoutTree"/> class.</summary>
    /// <remarks>The new tree is empty, with only the default style.</remarks>
    public LayoutTree()
    {
    }

    internal readonly NativeBuffer<FlexLayout.Item> FlexItems = new(64);
    internal int FlexItemTop;

    /// <summary>The lines of the containers being laid out that wrap. The shared pool would let them go at a collection, and a later frame allocate.</summary>
    internal FlexLayout.Line[] FlexLines = [];
    internal int FlexLineTop;

    /// <summary>What the last <see cref="FlexLayout"/> pass that looked for a container's first baseline found, or NaN.</summary>
    internal float FoundBaseline;

    internal GridLayout.SubgridFrame[] SubgridFrames = [];
    internal int SubgridDepth;
    internal GridLayout.Item[] GridItems = [];
    internal GridLayout.Track[] GridTrackStack = [];
    internal int GridItemTop, GridTrackTop;
    internal bool[] GridCells = [];
    internal int[] GridFit = [];

    /// <summary>Represents the ink of each node, indexed by node id: everywhere its subtree can draw, relative to its border box.</summary>
    /// <remarks>
    /// Ink is the node's own box and shadow, the ink of children it doesn't clip, and for a leaf what its measurer's
    /// <see cref="ILeafMeasure.Ink"/> reports. A painter may skip a subtree whose ink misses the clip. It is
    /// <see langword="null"/> unless <see cref="TrackInk"/> is set.
    /// </remarks>
    public NativeBuffer<Bounds>? Ink;

    /// <summary>Gets or sets a value indicating whether the tree keeps <see cref="Ink"/> for every node from the next layout on.</summary>
    /// <value><see langword="true"/> to keep ink; otherwise, <see langword="false"/>.</value>
    public bool TrackInk
    {
        get => Ink != null;
        set
        {
            if (value)
            {
                Ink ??= new NativeBuffer<Bounds>(Nodes.Length);
            }
            else if (Ink != null)
            {
                Ink.Dispose();
                Ink = null;
            }
        }
    }

    /// <summary>Gets the number of live nodes.</summary>
    /// <value>The number of nodes allocated and not freed.</value>
    public int LiveCount => _live;

    /// <summary>Gets the number of node slots the tree's arrays hold.</summary>
    /// <value>The number of slots, used or not.</value>
    public int Capacity => Nodes.Length;

    /// <summary>Gets the bytes in the tree's per-node arrays.</summary>
    /// <value>The bytes reserved, used or not.</value>
    public long ReservedBytes =>
        (long)Nodes.Length * Unsafe.SizeOf<Record>() + _freeBits.Length * 8L + (Ink?.Length ?? 0) * (long)Unsafe.SizeOf<Bounds>()
        + EarlierSizes.Length * (long)Unsafe.SizeOf<SizeEntry>()
        + FlexItems.Length * (long)Unsafe.SizeOf<FlexLayout.Item>() + _characters.Length * (long)sizeof(float);

    /// <summary>Allocates a node, with the default style and no children.</summary>
    /// <remarks>
    /// A freed id is reused, the lowest first, so live nodes stay packed at the front of the arrays and a new subtree lands in
    /// ascending order, which a walk of the tree reads mostly forwards.
    /// </remarks>
    /// <returns>The new node's id.</returns>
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
        int gen = Math.Max(1, n.Gen);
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

    /// <summary>Frees one node and drops its style reference.</summary>
    /// <remarks>It doesn't unlink the node from its parent or free its children. Once no node is live, the tree starts again from the front.</remarks>
    /// <param name="id">The node's id.</param>
    public void Free(int id)
    {
        ref var n = ref Nodes[id];
        if (_content.Count != 0 && KeepsContent(Styles.Get(n.Style)))
        {
            _content.Remove(id);
            _origins?.Remove(id);
        }

        if ((n.Flags & RecordFlags.RunsOut) != 0)
        {
            _reaches.Remove(id);
        }

        if ((n.Flags & RecordFlags.HasExtent) != 0)
        {
            _extents!.Remove(id);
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
            _freeBits.Clear(0, (_top + 63) >> 6);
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

    /// <summary>Grow the arrays by half: a tree that stops growing leaves at most a third of its slots empty, not half.</summary>
    void Grow()
    {
        int old = Nodes.Length;
        int n = old < 8192 ? old * 2 : old + old / 2;
        n = (n + 63) & ~63;
        Nodes.Resize(n);
        _freeBits.Resize(n / 64);
        Ink?.Resize(n);
        if (_genFloor != 0)
        {
            for (int i = old; i < n; i++)
            {
                Nodes[i].Gen = _genFloor;
            }
        }
    }

    int _genFloor;

    /// <summary>Gives back the slots above the highest live node.</summary>
    /// <remarks>
    /// Live nodes keep their ids, so every live handle stays valid, and a handle to a slot given back stays stale. The arrays
    /// are on the large object heap for any real window, so growing them again costs a gen-2 collection's worth of budget:
    /// trim when a tree has shrunk for good, not between frames.
    /// </remarks>
    /// <param name="headroom">The slots to keep above the highest live node; at least 256 are kept in all.</param>
    public void TrimExcess(int headroom = 0)
    {
        int top = _top;
        while (top > 1 && (Nodes[top - 1].Flags & RecordFlags.Live) == 0)
        {
            top--;
        }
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
        _reaches.TrimExcess();
        CompactEarlier();
        if (_fixed != null)
        {
            PruneFixed();
        }

        if (FixedPlaced is { Count: > 0 } placed)
        {
            int kept = 0;
            for (int i = 0; i < placed.Count; i++)
            {
                var entry = placed[i];
                if (IsLive(entry.Id, entry.Gen))
                {
                    placed[kept++] = entry;
                }
            }

            placed.RemoveRange(kept, placed.Count - kept);
        }

        if (_viewports is { Count: > 0 } viewports)
        {
            int kept = 0;
            for (int i = 0; i < viewports.Count; i++)
            {
                var entry = viewports[i];
                if ((uint)entry.Root < (uint)_top && (Nodes[entry.Root].Flags & RecordFlags.Live) != 0)
                {
                    viewports[kept++] = entry;
                }
            }

            viewports.RemoveRange(kept, viewports.Count - kept);
        }

        if (FlexItemTop == 0 && FlexItems.Length > 64)
        {
            FlexItems.Resize(64);
        }

        int n = Math.Max(256, (top + headroom + 63) & ~63);
        TrimCharacters(n);
        if (n >= Nodes.Length)
        {
            return;
        }

        for (int id = n; id < Nodes.Length; id++)
        {
            _genFloor = Math.Max(_genFloor, Nodes[id].Gen);
        }

        Nodes.Resize(n);
        _freeBits.Resize(n / 64);
        Ink?.Resize(n);
    }

    /// <summary>Determines whether a handle still names a live node.</summary>
    /// <param name="id">The node's id.</param>
    /// <param name="gen">The generation the handle was made with.</param>
    /// <returns><see langword="true"/> if the node is live and of that generation; otherwise, <see langword="false"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsLive(int id, int gen) => (uint)id < (uint)Nodes.Length && Nodes[id].Gen == gen && (Nodes[id].Flags & RecordFlags.Live) != 0;

    /// <summary>Gets the generation of a node's slot.</summary>
    /// <param name="id">The node's id.</param>
    /// <returns>The generation, which changes each time the slot is freed.</returns>
    public int Generation(int id) => Nodes[id].Gen;

    /// <summary>Adds a node at the end of another's children.</summary>
    /// <remarks>It doesn't take the child from a parent it already has, or mark anything for layout.</remarks>
    /// <param name="parent">The parent's id.</param>
    /// <param name="child">The child's id.</param>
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
        if ((c.Flags & RecordFlags.RunsOut) != 0)
        {
            p.Flags |= RecordFlags.HoldsReach;
        }

        if (((p.Flags ^ c.Flags) & RecordFlags.RightToLeft) != 0 && (c.Flags & RecordFlags.OwnDirection) == 0)
        {
            Turn(child);
        }
    }

    /// <summary>Links a node with no parent just after another, among the children of that one's parent.</summary>
    /// <param name="sibling">The node to go after, which has a parent.</param>
    /// <param name="child">The child's id.</param>
    internal void InsertAfter(int sibling, int child)
    {
        int parent = Nodes[sibling].Parent, next = Nodes[sibling].NextSibling, last = Nodes[parent].LastChild;
        AppendChild(parent, child);
        if (next == 0)
        {
            return;
        }

        Nodes[sibling].NextSibling = child;
        Nodes[child].NextSibling = next;
        Nodes[last].NextSibling = 0;
        Nodes[parent].LastChild = last;
    }

    /// <summary>Takes a child out of its parent's list, and leaves it naming no parent.</summary>
    /// <param name="child">The child's id, which has a parent.</param>
    internal void RemoveChild(int child)
    {
        ref var c = ref Nodes[child];
        ref var p = ref Nodes[c.Parent];
        int before = 0;
        for (int at = p.FirstChild; at != child; at = Nodes[at].NextSibling)
        {
            before = at;
        }

        if (before == 0)
        {
            p.FirstChild = c.NextSibling;
        }
        else
        {
            Nodes[before].NextSibling = c.NextSibling;
        }

        if (p.LastChild == child)
        {
            p.LastChild = before;
        }

        p.ChildCount--;
        c.Parent = 0;
        c.NextSibling = 0;
    }

    /// <summary>Determines whether what a node holds starts at the right: its rows, its grid's columns, and a narrow child of its column.</summary>
    /// <param name="id">The node's id.</param>
    /// <returns><see langword="true"/> if it reads from right to left; otherwise, <see langword="false"/>.</returns>
    public bool IsRightToLeft(int id) => (Nodes[id].Flags & RecordFlags.RightToLeft) != 0;

    /// <summary>The nearest offset a view can scroll to.</summary>
    /// <remarks>
    /// A view starts at 0. Down and to the right are more, so a view that reads from right to left, which starts at its
    /// right edge, scrolls sideways from 0 down to minus what doesn't fit.
    /// </remarks>
    /// <param name="id">The view's id.</param>
    /// <param name="offset">The offset wanted.</param>
    /// <returns>The offset, held to the view's content.</returns>
    public Point ClampScroll(int id, Point offset)
    {
        ref readonly var box = ref Box(id);
        var content = ContentSize(id);
        float top = -OriginOf(id);
        float x = MathF.Max(0, content.Width - box.Width), y = MathF.Max(top, content.Height - box.Height);
        return new Point(IsRightToLeft(id) ? Math.Clamp(offset.X, -x, 0) : Math.Clamp(offset.X, 0, x), Math.Clamp(offset.Y, top, y));
    }

    /// <summary>
    /// Makes a flex container with no width of its own as wide as <see cref="ILeafMeasure.NaturalWidth"/> says, or as the room
    /// there is for it if that is less, rather than as wide as what is in it. Whatever stretches it still does.
    /// </summary>
    /// <param name="id">The container's id.</param>
    internal void UseNaturalWidth(int id)
    {
        Nodes[id].Flags |= RecordFlags.NaturalWidth;
        MarkDirty(id);
    }

    /// <summary>Makes a new node, with no parent or children yet, read from right to left until it is linked.</summary>
    /// <param name="id">The node's id.</param>
    internal void StartRightToLeft(int id) => Nodes[id].Flags |= RecordFlags.RightToLeft;

    /// <summary>Gives a node a direction of its own, which everything in it takes, down to a node with another.</summary>
    /// <remarks>A node given one before keeps it: where two start at one node, the first came from further in.</remarks>
    /// <param name="id">The node's id.</param>
    /// <param name="rightToLeft">Whether it reads from right to left.</param>
    public void SetDirection(int id, bool rightToLeft)
    {
        if ((Nodes[id].Flags & RecordFlags.OwnDirection) != 0)
        {
            return;
        }

        Nodes[id].Flags |= RecordFlags.OwnDirection;
        if (IsRightToLeft(id) != rightToLeft)
        {
            Turn(id);
            MarkDirty(id);
        }
    }

    /// <summary>Turns a node round, and everything in it that has no direction of its own: that has its parent's, always.</summary>
    void Turn(int id)
    {
        ref var n = ref Nodes[id];
        n.Flags = (n.Flags ^ RecordFlags.RightToLeft) & ~(RecordFlags.SizeValid | RecordFlags.LayoutValid);
        if (StyleOf(id).Reading != ReadingEdges.None)
        {
            MutableStyle(id).Turn();
            ShareStyle(id);
        }

        Turned?.Invoke(id);
        for (int c = n.FirstChild; c != 0; c = Nodes[c].NextSibling)
        {
            if ((Nodes[c].Flags & RecordFlags.OwnDirection) == 0)
            {
                Turn(c);
            }
        }
    }

    /// <summary>Empties a node's child list, and marks each child it held as having no parent.</summary>
    /// <remarks>
    /// <para>A child linked again names its parent again; one kept aside, as a virtual list keeps a spare row, names none,
    /// so nothing walking up from it takes it for being in the tree.</para>
    /// <para>The walk stops at a child that no longer names this parent: one linked elsewhere since, or freed before its
    /// parent's list was rebuilt. Every caller rebuilds the list before freeing what it dropped, so that doesn't happen;
    /// <see cref="Validate"/> would report a child left naming a parent that no longer lists it.</para>
    /// <para>While the tree keeps move marks, each child is stamped too, so <see cref="WasChild"/> can say which children
    /// linked again were there before.</para>
    /// </remarks>
    /// <param name="parent">The parent's id.</param>
    public void RemoveAllChildren(int parent)
    {
        ref var p = ref Nodes[parent];
        int stamp = 0;
        if (TracksMoves)
        {
            stamp = NextRelink();
            if (_wasChild.Length < Nodes.Length)
            {
                Array.Resize(ref _wasChild, Nodes.Length);
            }
        }

        for (int c = p.FirstChild, left = p.ChildCount; c != 0 && left > 0; left--)
        {
            ref var n = ref Nodes[c];
            if (n.Parent != parent)
            {
                break;
            }

            int next = n.NextSibling;
            n.Parent = 0;
            n.NextSibling = 0;
            if (stamp != 0)
            {
                _wasChild[c] = stamp;
            }

            c = next;
        }

        p.FirstChild = p.LastChild = 0;
        p.ChildCount = 0;
    }

    /// <summary>
    /// Whether a node was in the child list the last <see cref="RemoveAllChildren"/> emptied, while the tree keeps move
    /// marks: a child linked again that wasn't has joined, and so is somewhere new.
    /// </summary>
    /// <param name="id">The node's id.</param>
    /// <returns><see langword="true"/> if it was in that list; otherwise, <see langword="false"/>.</returns>
    internal bool WasChild(int id) => _relink != 0 && id < _wasChild.Length && _wasChild[id] == _relink;

    int NextRelink()
    {
        if (++_relink == 0)
        {
            Array.Clear(_wasChild);
            _relink = 1;
        }

        return _relink;
    }

    int[] _wasChild = [];
    int _relink;

    /// <summary>
    /// Check the tree's bookkeeping, and throw naming the first thing found wrong: each slot in use is live or free and
    /// not both, as the counts say; every child list is well formed, its children live and naming it, its count and
    /// last child right; no node is its own ancestor; and every node that names a parent is in that parent's list, so a
    /// node taken out of one is not taken for still being there. It reads every record: for tests and Debug builds.
    /// Its count of children by parent is kept between calls, so a check inside a measured frame allocates nothing.
    /// </summary>
    internal void Validate()
    {
        if (_named.Length < _top)
        {
            _named = new int[Nodes.Length];
        }

        var named = _named;
        Array.Clear(named, 0, _top);
        int live = 0, free = 0;
        for (int id = 1; id < _top; id++)
        {
            ref var n = ref Nodes[id];
            bool isFree = (_freeBits[id >> 6] & (1UL << id)) != 0;
            if ((n.Flags & RecordFlags.Live) == 0)
            {
                if (!isFree)
                {
                    Fail($"node {id} is neither live nor free");
                }

                free++;
                continue;
            }
            if (isFree)
            {
                Fail($"node {id} is live and free");
            }

            live++;
            if (n.Parent != 0)
            {
                if ((uint)n.Parent >= (uint)_top || (Nodes[n.Parent].Flags & RecordFlags.Live) == 0)
                {
                    Fail($"node {id} names node {n.Parent}, which is not live, as its parent");
                }

                named[n.Parent]++;
            }
            for (int a = n.Parent, steps = 0; a != 0; a = Nodes[a].Parent)
            {
                if (a == id || ++steps > _top)
                {
                    Fail($"node {id} is its own ancestor");
                }
            }

            int count = 0, last = 0;
            for (int c = n.FirstChild; c != 0; last = c, c = Nodes[c].NextSibling)
            {
                if (++count > _top)
                {
                    Fail($"the children of node {id} cycle");
                }

                if ((Nodes[c].Flags & RecordFlags.Live) == 0 || Nodes[c].Parent != id)
                {
                    Fail($"node {c}, a child of node {id}, is not live or names another parent");
                }

                if ((Nodes[c].Flags & RecordFlags.OwnDirection) == 0 && IsRightToLeft(c) != IsRightToLeft(id))
                {
                    Fail($"node {c} has no direction of its own, but reads another way than node {id}, its parent");
                }
            }
            if (count != n.ChildCount || last != n.LastChild)
            {
                Fail($"node {id} has {count} children ending at node {last}, but counts {n.ChildCount} ending at node {n.LastChild}");
            }
        }
        for (int id = 1; id < _top; id++)
        {
            if ((Nodes[id].Flags & RecordFlags.Live) != 0 && named[id] != Nodes[id].ChildCount)
            {
                Fail($"{named[id]} nodes name node {id} as their parent, but it has {Nodes[id].ChildCount} children: one taken out of its list still names it");
            }
        }
        if (live != _live || free != _freeCount)
        {
            Fail($"{_live} nodes are counted live and {_freeCount} free, but {live} are live and {free} free");
        }
    }

    int[] _named = [];

    /// <summary>Whether <paramref name="id"/> is in <paramref name="root"/>'s tree by the child lists, not only by its parent links.</summary>
    internal bool Reaches(int id, int root)
    {
        for (int n = id, steps = 0; n != root; steps++)
        {
            int p = Nodes[n].Parent;
            if (p == 0 || steps > _top)
            {
                return false;
            }

            int c = Nodes[p].FirstChild;
            while (c != 0 && c != n)
            {
                c = Nodes[c].NextSibling;
            }

            if (c == 0)
            {
                return false;
            }

            n = p;
        }

        return true;
    }

    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    static void Fail(string what) => throw new InvalidOperationException("Iodine: the layout tree is inconsistent: " + what + ".");

    /// <summary>Gets a node's parent.</summary>
    /// <param name="id">The node's id.</param>
    /// <returns>The parent's id, or 0 for none.</returns>
    public int Parent(int id) => Nodes[id].Parent;

    /// <summary>Gets a node's first child.</summary>
    /// <param name="id">The node's id.</param>
    /// <returns>The first child's id, or 0 for none.</returns>
    public int FirstChild(int id) => Nodes[id].FirstChild;

    /// <summary>Gets the child after a node in its parent's list.</summary>
    /// <param name="id">The node's id.</param>
    /// <returns>The next sibling's id, or 0 for none.</returns>
    public int NextSibling(int id) => Nodes[id].NextSibling;

    /// <summary>Gets the number of a node's children.</summary>
    /// <param name="id">The node's id.</param>
    /// <returns>The number of children.</returns>
    public int ChildCount(int id) => Nodes[id].ChildCount;

    /// <summary>Marks a node as a leaf that <see cref="Measurer"/> measures.</summary>
    /// <param name="id">The node's id.</param>
    /// <param name="payload">A value the measurer is given with the node.</param>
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

    /// <summary>Determines whether a node is a leaf that <see cref="Measurer"/> measures.</summary>
    /// <param name="id">The node's id.</param>
    /// <returns><see langword="true"/> if the node is a leaf; otherwise, <see langword="false"/>.</returns>
    public bool IsLeaf(int id) => (Nodes[id].Flags & RecordFlags.Leaf) != 0;

    /// <summary>Gets a node's style.</summary>
    /// <param name="id">The node's id.</param>
    /// <returns>A reference to the style, valid until the style table next adds an entry.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref readonly Style StyleOf(int id) => ref Styles.Get(Nodes[id].Style);

    /// <summary>Gets the id of a node's style in <see cref="Styles"/>.</summary>
    /// <param name="id">The node's id.</param>
    /// <returns>The style's id.</returns>
    public int StyleId(int id) => Nodes[id].Style;

    /// <summary>Gets a node's style to change in place, made private to the node first if it was shared.</summary>
    /// <remarks>It doesn't invalidate layout.</remarks>
    /// <param name="id">The node's id.</param>
    /// <returns>A reference to the node's own style.</returns>
    public ref Style MutableStyle(int id)
    {
        ref var n = ref Nodes[id];
        n.Style = Styles.MakeMutable(n.Style);
        return ref Unsafe.AsRef(in Styles.Get(n.Style));
    }

    /// <summary>Gives a node a private copy of a style.</summary>
    /// <param name="id">The node's id.</param>
    /// <param name="style">The style to copy.</param>
    public void SetStyle(int id, in Style style)
    {
        ref var n = ref Nodes[id];
        int old = n.Style;
        n.Style = Styles.AddPrivate(in style);
        Styles.Release(old);
    }

    /// <summary>Shares a node's style with every node whose style is identical.</summary>
    /// <param name="id">The node's id.</param>
    public void ShareStyle(int id)
    {
        ref var n = ref Nodes[id];
        n.Style = Styles.Intern(n.Style);
    }

    /// <summary>Rejoins the shared style a node's private copy came from, if they are identical again.</summary>
    /// <param name="id">The node's id.</param>
    public void ReshareStyle(int id)
    {
        ref var n = ref Nodes[id];
        n.Style = Styles.Reshare(n.Style);
    }

    /// <summary>Gets a node's layout result.</summary>
    /// <param name="id">The node's id.</param>
    /// <returns>A reference to the node's box, relative to its parent's border box.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref readonly LayoutBox Box(int id) => ref Nodes[id].Box;

    /// <summary>Gets what the tree's owner stored with <see cref="SetLeaf"/> for a leaf.</summary>
    /// <param name="id">The leaf's id.</param>
    /// <returns>The payload.</returns>
    public int Payload(int id) => Nodes[id].Payload;

    /// <summary>Gets the extent of a node's in-flow content, relative to its border box, for scroll clamping.</summary>
    /// <remarks>
    /// It is kept only for scroll containers and for nodes whose style has <see cref="Style.MeasureContent"/>; any other node
    /// reports its own size. Along the axes it scrolls, a scroll container's takes in what runs out of its children too.
    /// </remarks>
    /// <param name="id">The node's id.</param>
    /// <returns>The content's extent.</returns>
    public Size ContentSize(int id) =>
        _content.TryGetValue(id, out var s) ? s : new Size(Nodes[id].Box.Width, Nodes[id].Box.Height);

    /// <summary>Notes a node's content extent. What it scrolls and what sticks in it may be drawn elsewhere for it, with no box moved.</summary>
    internal void SetContentSize(int id, Size size)
    {
        ref var kept = ref CollectionsMarshal.GetValueRefOrAddDefault(_content, id, out _);
        if (kept != size)
        {
            kept = size;
            MarkMoved(id, MoveMarks.Scrolled);
        }
    }

    /// <summary>How far what a node holds reaches, relative to its border box, where that is past the box.</summary>
    internal record struct Reach(float Left, float Right, float Bottom);

    /// <summary>
    /// Notes how far what a node holds and doesn't clip reaches, for the scroll container around it. Less than half a pixel
    /// past the node's box is nothing to scroll to.
    /// </summary>
    internal void SetReach(int id, float left, float right, float bottom, float width, float height)
    {
        const float Least = 0.5f;
        ref var flags = ref Nodes[id].Flags;
        if (left < -Least || right > width + Least || bottom > height + Least)
        {
            flags |= RecordFlags.RunsOut;
            Nodes[Nodes[id].Parent].Flags |= RecordFlags.HoldsReach;
            _reaches[id] = new Reach(MathF.Min(left, 0), MathF.Max(right, width), MathF.Max(bottom, height));
        }
        else
        {
            ClearReach(id);
        }
    }

    /// <summary>Notes that nothing a node holds reaches past its box.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ClearReach(int id)
    {
        if ((Nodes[id].Flags & RecordFlags.RunsOut) != 0)
        {
            Nodes[id].Flags &= ~RecordFlags.RunsOut;
            _reaches.Remove(id);
        }
    }

    /// <summary>A child as a container places it, those out of the flow left out.</summary>
    internal interface IPlaced
    {
        int Id { get; }
    }

    /// <summary>
    /// How far the children a container has just placed reach, each with what runs out of it, relative to the container's
    /// border box.
    /// </summary>
    Reach ReachOfChildren<T>(int id, ReadOnlySpan<T> items) where T : struct, IPlaced
    {
        bool holds = false;
        float left = float.PositiveInfinity, right = float.NegativeInfinity, bottom = float.NegativeInfinity;
        foreach (ref readonly var item in items)
        {
            ref readonly var n = ref Nodes[item.Id];
            var own = new Reach(0, n.Box.Width, n.Box.Height);
            if ((n.Flags & RecordFlags.RunsOut) != 0)
            {
                holds = true;
                own = _reaches[item.Id];
            }

            left = MathF.Min(left, n.Box.X + own.Left);
            right = MathF.Max(right, n.Box.X + own.Right);
            bottom = MathF.Max(bottom, n.Box.Y + own.Bottom);
        }

        if (!holds)
        {
            Nodes[id].Flags &= ~RecordFlags.HoldsReach;
        }

        return new Reach(left, right, bottom);
    }

    /// <summary>
    /// Notes how far a container's content reaches once its children are placed, if they run out of it or something runs
    /// out of them: past its own box, or in the content it scrolls.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void CountReach<T>(int id, ReadOnlySpan<T> items, float right, float bottom, float width, float height) where T : struct, IPlaced
    {
        if ((Nodes[id].Flags & RecordFlags.Reaching) != 0 || right > width || bottom > height)
        {
            GatherReach(id, items, width, height);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    void GatherReach<T>(int id, ReadOnlySpan<T> items, float width, float height) where T : struct, IPlaced
    {
        ref readonly var st = ref StyleOf(id);
        if (!st.ClipsContent)
        {
            var (left, right, bottom) = ReachOfChildren(id, items);
            SetReach(id, left, right, bottom, width, height);
            return;
        }

        ClearReach(id);
        if (st.Scrolls)
        {
            var (left, right, bottom) = ReachOfChildren(id, items);
            var size = ContentSize(id);
            bool own = (Nodes[id].Flags & RecordFlags.OwnLength) != 0, row = st.Direction == FlexDirection.Row;
            bool across = st.OverflowX == Overflow.Scroll && !(own && row), down = st.OverflowY == Overflow.Scroll && !(own && !row);
            SetContentSize(id, new Size(
                !across ? size.Width : MathF.Max(size.Width, IsRightToLeft(id) ? width - left + st.BorderWidths.Left : right + st.BorderWidths.Right),
                !down ? size.Height : MathF.Max(size.Height, bottom + st.BorderWidths.Bottom)));
        }
    }

    /// <summary>Says that a scroll container's owner, a virtual list, counts itself how long its content is the way it runs.</summary>
    /// <param name="id">The container's id.</param>
    internal void CountOwnLength(int id) => Nodes[id].Flags |= RecordFlags.OwnLength;

    /// <summary>How far what a node holds reaches, relative to its border box, or its own box if nothing is past that.</summary>
    /// <param name="id">The node's id.</param>
    /// <param name="runsOut">Whether something is.</param>
    internal Reach ReachOf(int id, out bool runsOut)
    {
        runsOut = (Nodes[id].Flags & RecordFlags.RunsOut) != 0;
        return runsOut ? _reaches[id] : new Reach(0, Nodes[id].Box.Width, Nodes[id].Box.Height);
    }

    /// <summary>
    /// Makes the content of a virtual list at least so large across the way it runs, whatever its rows in view need. Rows that
    /// stretch are stretched to it.
    /// </summary>
    /// <param name="id">The list's id.</param>
    /// <param name="extent">The size of the content inside the list's padding, or 0 to go by the view alone.</param>
    internal void SetExtentAcross(int id, float extent)
    {
        if (extent > 0)
        {
            Nodes[id].Flags |= RecordFlags.HasExtent;
            (_extents ??= new())[id] = extent;
        }
        else if ((Nodes[id].Flags & RecordFlags.HasExtent) != 0)
        {
            Nodes[id].Flags &= ~RecordFlags.HasExtent;
            _extents!.Remove(id);
        }

        MarkDirty(id);
    }

    /// <summary>The least extent of a node's content across the way it runs, or 0 for none.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal float ExtentAcross(int id) => (Nodes[id].Flags & RecordFlags.HasExtent) != 0 ? _extents![id] : 0;

    /// <summary>
    /// Counts a scroll container's content as longer, or shorter, before the layout that will find it so: the view can then be
    /// scrolled to what was just added.
    /// </summary>
    /// <param name="id">The node's id.</param>
    /// <param name="sideways">Whether the content is longer along x, rather than y.</param>
    /// <param name="by">How much longer.</param>
    internal void GrowContent(int id, bool sideways, float by)
    {
        var size = ContentSize(id);
        SetContentSize(id, sideways ? new Size(MathF.Max(0, size.Width + by), size.Height) : new Size(size.Width, MathF.Max(0, size.Height + by)));
    }

    /// <summary>
    /// Gets how much of a scroll container's content lies above where layout starts it. It is 0 but for a very long virtual
    /// list, which lays its rows out near an origin that moves with the view: a place millions of pixels down is too large
    /// for a <see cref="float"/> to tell from the pixel beside it. Offsets, boxes and <see cref="ContentSize"/> count from it.
    /// </summary>
    /// <param name="id">The node's id.</param>
    /// <returns>The origin, down from the content's top, in whole pixels.</returns>
    internal float OriginOf(int id) => _origins is not null && _origins.TryGetValue(id, out float at) ? at : 0;

    /// <summary>Moves where layout starts a scroll container's content. The caller moves its offset and lays it out again.</summary>
    /// <param name="id">The node's id.</param>
    /// <param name="at">The origin, down from the content's top.</param>
    internal void SetOrigin(int id, float at)
    {
        if (at != 0)
        {
            (_origins ??= new())[id] = at;
        }
        else
        {
            _origins?.Remove(id);
        }
    }

    /// <summary>Whether layout keeps the node's content extent: a scroll container, or a node that measures its content.</summary>
    internal static bool KeepsContent(in Style st) => (((int)st.OverflowX | (int)st.OverflowY | (st.MeasureContent ? 2 : 0)) & 2) != 0;

    /// <summary>Determines whether a style makes its node scroll on either axis.</summary>
    /// <param name="st">The style.</param>
    /// <returns><see langword="true"/> if either overflow is <see cref="Overflow.Scroll"/>; otherwise, <see langword="false"/>.</returns>
    public static bool IsScrollContainer(in Style st) => st.Scrolls;

    /// <summary>Invalidates the cached layout of a node and every ancestor, and leaves the node a <see cref="ChangeMarks.Changed"/> mark.</summary>
    /// <param name="id">The node's id.</param>
    public void MarkDirty(int id)
    {
        Dirtied?.Invoke(id);
        Nodes[id].Flags |= RecordFlags.Changed;
        for (int n = id; n != 0; n = Nodes[n].Parent)
        {
            Nodes[n].Flags = Nodes[n].Flags & ~(RecordFlags.SizeValid | RecordFlags.LayoutValid) | RecordFlags.ChangedBelow;
        }
    }

    /// <summary>Leaves a change mark on a node, and a <see cref="ChangeMarks.Below"/> mark on it and every ancestor.</summary>
    /// <remarks>
    /// The marks are for a reader that keeps something made from the tree, such as a window's accessibility tree, and looks
    /// again only where it changed. <see cref="MarkDirty"/> leaves <see cref="ChangeMarks.Changed"/>; this is for changes
    /// layout doesn't see. Marks stay until taken.
    /// </remarks>
    /// <param name="id">The node's id.</param>
    /// <param name="how">The mark to leave.</param>
    public void MarkChanged(int id, ChangeMarks how = ChangeMarks.Changed)
    {
        Nodes[id].Flags |= (RecordFlags)((int)(how & ~ChangeMarks.Below) << 4);
        for (int n = id; n != 0; n = Nodes[n].Parent)
        {
            Nodes[n].Flags |= RecordFlags.ChangedBelow;
        }
    }

    /// <summary>Determines whether a node or anything below it has a change mark.</summary>
    /// <param name="id">The node's id.</param>
    /// <returns><see langword="true"/> if there is a mark; otherwise, <see langword="false"/>.</returns>
    public bool HasChanges(int id) => (Nodes[id].Flags & RecordFlags.ChangedBelow) != 0;

    /// <summary>Leaves a move mark on a node, and a <see cref="MoveMarks.Below"/> mark on every ancestor.</summary>
    /// <remarks>
    /// The marks are for a reader that keeps window positions made from the tree, such as a window's accessibility tree.
    /// Layout leaves <see cref="MoveMarks.Moved"/> on every node whose box it changes; whatever changes a scroll offset leaves
    /// <see cref="MoveMarks.Scrolled"/>. Marks stay until taken.
    /// </remarks>
    /// <param name="id">The node's id.</param>
    /// <param name="how">The mark to leave.</param>
    public void MarkMoved(int id, MoveMarks how = MoveMarks.Moved)
    {
        if (!TracksMoves)
        {
            return;
        }

        ref var m = ref Nodes[id].Moves;
        if ((m & how) == how)
        {
            return;
        }

        m |= how;
        MarkBelow(Nodes[id].Parent);
    }

    /// <summary>Notes that a node was linked under its parent.</summary>
    /// <remarks>
    /// Call it after linking the node. Marks the node was given while unlinked, such as a scroll offset set while it was
    /// built, reached no ancestor, so they are passed up from here.
    /// </remarks>
    /// <param name="child">The node's id.</param>
    /// <param name="joined"><see langword="true"/> if the node joined a new parent, and so is somewhere new; otherwise, <see langword="false"/>.</param>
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

    /// <summary>Gets a value indicating whether the tree keeps move marks.</summary>
    /// <remarks>
    /// It is off until a reader of them asks, through <see cref="TrackMoves"/>, so a tree nobody reads positions from writes
    /// its boxes without comparing them, and links children and scrolls without marking.
    /// </remarks>
    /// <value><see langword="true"/> if the tree keeps move marks; otherwise, <see langword="false"/>.</value>
    public bool TracksMoves { get; private set; }

    /// <summary>Gets the size of the window being laid out now.</summary>
    /// <value>The size fixed boxes are laid out against and placed in.</value>
    public Size Viewport { get; private set; }

    HashSet<(int Id, int Gen)>? _fixed;
    List<(int Root, Size Size)>? _viewports;
    Predicate<(int Id, int Gen)>? _isFreed;
    int _fixedKept;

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
        _fixed!.RemoveWhere(_isFreed ??= f => !IsLive(f.Id, f.Gen));
        _fixedKept = _fixed.Count;
    }

    /// <summary>
    /// Lay out <paramref name="root"/> at <paramref name="size"/>: when that root's size changed, the fixed boxes in it
    /// are laid out again, as the cached layout of the boxes around one would keep its old size (a box whose own size
    /// and space are unchanged is not laid out again). Each window of a store keeps its own size.
    /// </summary>
    void SetViewport(int root, Size size)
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

    /// <summary>Makes layout leave move marks from now on.</summary>
    /// <remarks>A reader asks before it first walks the tree, and walks all of it then.</remarks>
    public void TrackMoves() => TracksMoves = true;

    /// <summary>Determines whether a node or anything below it has a move mark.</summary>
    /// <param name="id">The node's id.</param>
    /// <returns><see langword="true"/> if there is a mark; otherwise, <see langword="false"/>.</returns>
    public bool HasMoves(int id) => Nodes[id].Moves != MoveMarks.None;

    /// <summary>Gets a node's move marks, leaving them in place.</summary>
    /// <param name="id">The node's id.</param>
    /// <returns>The node's marks.</returns>
    public MoveMarks Moves(int id) => Nodes[id].Moves;

    /// <summary>Gets a node's move marks and clears them.</summary>
    /// <remarks>A reader takes them top down, so it skips a subtree whose top has none.</remarks>
    /// <param name="id">The node's id.</param>
    /// <returns>The node's marks before they were cleared.</returns>
    public MoveMarks TakeMoves(int id)
    {
        ref var m = ref Nodes[id].Moves;
        var marks = m;
        m = MoveMarks.None;
        return marks;
    }

    /// <summary>Clears the move marks of a node and of everything below it.</summary>
    /// <param name="id">The node's id.</param>
    public void ClearMoves(int id)
    {
        var marks = Nodes[id].Moves;
        Nodes[id].Moves = MoveMarks.None;
        if ((marks & MoveMarks.Below) == 0)
        {
            return;
        }

        for (int c = Nodes[id].FirstChild; c != 0; c = Nodes[c].NextSibling)
        {
            if (Nodes[c].Moves != MoveMarks.None)
            {
                ClearMoves(c);
            }
        }
    }

    /// <summary>Gets a node's change marks and clears them.</summary>
    /// <remarks>A reader takes them top down, so it skips a subtree whose top has none.</remarks>
    /// <param name="id">The node's id.</param>
    /// <returns>The node's marks before they were cleared.</returns>
    public ChangeMarks TakeChanges(int id)
    {
        const RecordFlags marks = RecordFlags.Changed | RecordFlags.ChangedBelow | RecordFlags.States | RecordFlags.StatesWithin;
        ref var f = ref Nodes[id].Flags;
        var taken = (ChangeMarks)((int)(f & marks) >> 4);
        f &= ~marks;
        return taken;
    }

    /// <summary>Determines whether a node's cached layout is still valid.</summary>
    /// <param name="id">The node's id.</param>
    /// <returns><see langword="true"/> if the node's layout needn't run again; otherwise, <see langword="false"/>.</returns>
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

/// <summary>Provides a compact flexbox layout, which hands a container with <see cref="Display.Grid"/> to <see cref="GridLayout"/>.</summary>
/// <remarks>
/// <para>
/// It has two run modes, as Taffy does: computing a size, with no side effects, and performing layout, which writes child
/// positions. Each node keeps its latest results, keyed by its constraints.
/// </para>
/// <para>
/// Growing and shrinking follow CSS: an item that comes out past a limit is held at it, and the others share the rest
/// again until none does. A growing item with a basis of 0 takes a share of the room there is. A container as long as its
/// content counts that item's content too, as a browser does, and then divides what that comes to.
/// </para>
/// <para>
/// Two simplifications are deliberate: the automatic minimum size is the content size for auto-sized items (0 otherwise,
/// and 0 for an item with an aspect ratio), and an item's padding is part of its basis and of what shrinks, where CSS
/// adds it to a smaller basis and shrinks only what is inside it.
/// </para>
/// </remarks>
internal static class FlexLayout
{
    /// <summary>Lays out a tree whose root exactly fills a size.</summary>
    /// <param name="tree">The tree.</param>
    /// <param name="root">The root's id.</param>
    /// <param name="size">The size the root fills, such as the window's.</param>
    public static void Compute(LayoutTree tree, int root, Size size)
    {
        tree.Begin(root, size);
        var (w, h) = Layout(tree, root, size.Width, size.Height, size.Width, size.Height, perform: true);
        Place(tree, tree.Nodes, root, 0, 0, w, h);
    }

    /// <summary>Write a node's whole box, marking it moved if that changes it and the tree tracks moves.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Place(LayoutTree t, NativeBuffer<LayoutTree.Record> nodes, int id, float x, float y, float w, float h)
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
    internal static void Resize(LayoutTree t, NativeBuffer<LayoutTree.Record> nodes, int id, float w, float h)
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
    internal static void Move(LayoutTree t, NativeBuffer<LayoutTree.Record> nodes, int id, float x, float y)
    {
        ref var b = ref nodes[id].Box;
        if (t.TracksMoves && (b.X != x || b.Y != y))
        {
            t.MarkMoved(id);
        }

        b.X = x; b.Y = y;
    }

    /// <summary>Lays out a tree whose root takes its own size, from its style or its content, such as a popup or a drag preview.</summary>
    /// <param name="tree">The tree.</param>
    /// <param name="root">The root's id.</param>
    /// <param name="available">The space the root may take.</param>
    /// <returns>The size the root took.</returns>
    public static Size ComputeContent(LayoutTree tree, int root, Size available)
    {
        tree.Begin(root, available);
        var (w, h) = Layout(tree, root, float.NaN, float.NaN, available.Width, available.Height, perform: true);
        Place(tree, tree.Nodes, root, 0, 0, w, h);
        return new Size(w, h);
    }

    internal struct Item : LayoutTree.IPlaced
    {
        public int Node;
        readonly int LayoutTree.IPlaced.Id => Node;
        public float Basis, Min, Max, Main, Cross, KnownCross;
        public float Grow, Shrink;
        public float MarginMainStart, MarginMainEnd, MarginCrossStart, MarginCrossEnd;

        /// <summary>For an item on its line's baseline, how far down its margin box that is.</summary>
        public float Baseline;
        public Align Align;
        public bool DeferredStretch;

        /// <summary>Whether a limit on its main size is a share of the container's, so that it has to be laid out against that.</summary>
        public bool LimitedInShares;

        /// <summary>Whether its main size is settled, so that it takes no more part while its line's room is shared out.</summary>
        public bool Held;

        /// <summary>How much of its line's room it takes, or gives up, in proportion to the others.</summary>
        public readonly float Weight(bool grow) => grow ? Grow : Shrink * Basis;

        /// <summary>
        /// The room it is laid out in along the main axis, where its size is known by then. One without such a limit is laid
        /// out against its own size, so it isn't laid out again each time the container's changes and its own doesn't.
        /// </summary>
        public readonly float Room(float container) => LimitedInShares ? container : Main;
    }

    /// <summary>A flex line: items [Start, End), its cross size, its offset from the content box's cross start and how far down it its baseline is.</summary>
    internal struct Line
    {
        public int Start, End;
        public float Cross, Offset, Baseline;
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
    internal static float ResolveOr(LayoutTree t, int id, Length l, float parent, float fallback)
    {
        var r = l.Resolve(t, id, parent);
        return float.IsNaN(r) ? fallback : r;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static (float, float) Layout(LayoutTree t, int id, float kw, float kh, float aw, float ah, bool perform)
    {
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
            if (!float.IsNaN(kw) && !float.IsNaN(kh))
            {
                ref readonly var st = ref t.StyleOf(id);
                return (Clamp(kw, ResolveOr(t, id, st.MinWidth, aw, 0), ResolveOr(t, id, st.MaxWidth, aw, float.PositiveInfinity)),
                    Clamp(kh, ResolveOr(t, id, st.MinHeight, ah, 0), ResolveOr(t, id, st.MaxHeight, ah, float.PositiveInfinity)));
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
                next = t.EarlierEntry();
                t.EarlierSizes[e].Next = next;
            }
            e = next;
        }
        ref var x = ref t.EarlierSizes[e];
        x.Key = n.SizeKey; x.W = n.SizeW; x.H = n.SizeH;
        n.Earlier = (byte)(at + 1);
    }

    /// <summary>A node's own box and the shadows under it, relative to its border box.</summary>
    internal static Bounds OwnInk(in Style st, float w, float h)
    {
        var own = new Bounds(0, 0, w, h);
        var ink = own;
        for (int i = 0; i < st.Shadows.Count; i++)
        {
            var sh = st.Shadows[i];
            if (!sh.Inset)
            {
                ink = ink.Union(own.Offset(sh.Offset).Dilate(sh.Spread + sh.Blur * 3));
            }
        }

        return ink;
    }

    /// <summary>
    /// A box's own border-box size from its constraints and style, NaN where it depends on content: a known
    /// size wins, then the style's, then one worked out from the other, within its limits, through the aspect ratio.
    /// </summary>
    internal static void OwnSize(LayoutTree t, int id, in Style st, float kw, float kh, float aw, float ah, bool useRatio, out float w, out float h)
    {
        w = float.IsNaN(kw) ? st.Width.Resolve(t, id, aw) : kw;
        h = float.IsNaN(kh) ? st.Height.Resolve(t, id, ah) : kh;
        if (useRatio && st.AspectRatio > 0)
        {
            if (float.IsNaN(h) && !float.IsNaN(w))
            {
                w = Clamp(w, ResolveOr(t, id, st.MinWidth, aw, 0), ResolveOr(t, id, st.MaxWidth, aw, float.PositiveInfinity));
                h = w / st.AspectRatio;
            }
            else if (float.IsNaN(w) && !float.IsNaN(h))
            {
                h = Clamp(h, ResolveOr(t, id, st.MinHeight, ah, 0), ResolveOr(t, id, st.MaxHeight, ah, float.PositiveInfinity));
                w = h * st.AspectRatio;
            }
        }
    }

    static (float, float) LayoutLeaf(LayoutTree t, int id, float kw, float kh, float aw, float ah, bool perform)
    {
        ref readonly var st = ref t.StyleOf(id);
        OwnSize(t, id, st, kw, kh, aw, ah, useRatio: true, out float w, out float h);
        float padW = st.Padding.Horizontal + st.BorderWidths.Horizontal;
        float padH = st.Padding.Vertical + st.BorderWidths.Vertical;
        float minW = ResolveOr(t, id, st.MinWidth, aw, 0), maxW = ResolveOr(t, id, st.MaxWidth, aw, float.PositiveInfinity);
        bool given = !float.IsNaN(w);
        w = Clamp(w, minW, maxW);
        if (!given || float.IsNaN(h))
        {
            var m = t.Measurer!.Measure(t, id, t.Nodes[id].Payload, (given ? w : aw) - padW);
            if (!given)
            {
                float content = m.Width + padW;
                w = Clamp(content, minW, maxW);
                bool wrapsElsewhere = w < content || (w > content && w > aw);
                if (wrapsElsewhere && float.IsNaN(h) && st.AspectRatio <= 0)
                {
                    m = t.Measurer.Measure(t, id, t.Nodes[id].Payload, w - padW);
                }
            }

            if (float.IsNaN(h))
            {
                h = st.AspectRatio > 0 ? w / st.AspectRatio : m.Height + padH;
            }
        }
        h = Clamp(h, ResolveOr(t, id, st.MinHeight, ah, 0), ResolveOr(t, id, st.MaxHeight, ah, float.PositiveInfinity));
        if (perform && t.Ink is { } ink)
        {
            ink[id] = OwnInk(st, w, h).Union(t.Measurer!.Ink(t, id, t.Nodes[id].Payload, w, h, out var content));
            if (st.ClipsContent)
            {
                t.ClearReach(id);
            }
            else
            {
                t.SetReach(id, content.X, content.Right, content.Bottom, w, h);
            }
        }

        return (w, h);
    }

    /// <summary>
    /// How far down a box of this size its first line of text has its baseline: that of its first child that has a place in it,
    /// or of the first one on a row's baseline. A box with no text has it at its bottom edge, and so does a grid. It moves
    /// nothing, so a container can ask while it is only being measured.
    /// </summary>
    static float Baseline(LayoutTree t, int id, float w, float h)
    {
        ref readonly var n = ref t.Nodes[id];
        float found = float.NaN;
        if ((n.Flags & LayoutTree.RecordFlags.Leaf) != 0)
        {
            found = t.Measurer!.Baseline(t, id, n.Payload, w);
        }
        else if (t.StyleOf(id).Display != Display.Grid)
        {
            t.FoundBaseline = float.NaN;
            LayoutFlex(t, id, w, h, float.NaN, float.NaN, perform: false, useRatio: true, baseline: true);
            found = t.FoundBaseline;
        }

        return float.IsNaN(found) ? h : found;
    }

    static (float, float) LayoutFlex(LayoutTree t, int id, float kw, float kh, float aw, float ah, bool perform, bool useRatio, bool baseline = false)
    {
        var nodes = t.Nodes;
        ref readonly var st = ref t.StyleOf(id);
        bool row = st.Direction == FlexDirection.Row;
        bool wrap = st.Wrap != FlexWrap.NoWrap;
        bool rtl = (nodes[id].Flags & LayoutTree.RecordFlags.RightToLeft) != 0;
        OwnSize(t, id, st, kw, kh, aw, ah, useRatio, out float w, out float h);
        if (useRatio && st.AspectRatio > 0 && float.IsNaN(w) && float.IsNaN(h))
        {
            (w, _) = LayoutFlex(t, id, kw, kh, aw, ah, perform: false, useRatio: false);
            h = w / st.AspectRatio;
        }

        if (float.IsNaN(w) && (nodes[id].Flags & LayoutTree.RecordFlags.NaturalWidth) != 0)
        {
            w = MathF.Min(t.Measurer!.NaturalWidth(id), MathF.Max(0, aw));
        }

        float minW = ResolveOr(t, id, st.MinWidth, aw, 0), maxW = ResolveOr(t, id, st.MaxWidth, aw, float.PositiveInfinity);
        float minH = ResolveOr(t, id, st.MinHeight, ah, 0), maxH = ResolveOr(t, id, st.MaxHeight, ah, float.PositiveInfinity);
        if (!float.IsNaN(w))
        {
            w = Clamp(w, minW, maxW);
        }

        if (!float.IsNaN(h))
        {
            h = Clamp(h, minH, maxH);
        }

        if (!perform && !baseline && !float.IsNaN(w) && !float.IsNaN(h))
        {
            return (w, h);
        }

        var pad = st.Padding;
        var bor = st.BorderWidths;
        float pbW = pad.Horizontal + bor.Horizontal, pbH = pad.Vertical + bor.Vertical;
        float innerW = float.IsNaN(w) ? float.NaN : MathF.Max(0, w - pbW);
        float innerH = float.IsNaN(h) ? float.NaN : MathF.Max(0, h - pbH);

        float availInnerW = !float.IsNaN(innerW) ? innerW : Clamp(aw, minW, maxW) - pbW;
        float availInnerH = !float.IsNaN(innerH) ? innerH : ah - pbH;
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
        if (t.ExtentAcross(id) is > 0 and var extent && extent > innerCross)
        {
            innerCross = extent;
        }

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
            t.FlexItems.Resize(Math.Max(itemTop + count, t.FlexItems.Length * 2));
        }

        Span<Item> items = t.FlexItems.AsSpan(itemTop, count);
        t.FlexItemTop = itemTop + count;
        int lineTop = t.FlexLineTop;
        int ni = 0;
        try
        {
            float hypothetical = 0;
            bool shares = false, hugs = float.IsNaN(innerMain), parts = false;
            for (int c = nodes[id].FirstChild; c != 0; c = nodes[c].NextSibling)
            {
                ref readonly var cs = ref t.StyleOf(c);
                if (cs.Hidden || cs.Position != Position.Relative)
                {
                    continue;
                }

                int itemIndex = ni++;
                ref var it = ref items[itemIndex];
                it.Node = c;
                var m = cs.Margin;
                if (rtl)
                {
                    (m.Left, m.Right) = (m.Right, m.Left);
                }

                it.MarginMainStart = row ? m.Left : m.Top;
                it.MarginMainEnd = row ? m.Right : m.Bottom;
                it.MarginCrossStart = row ? m.Top : m.Left;
                it.MarginCrossEnd = row ? m.Bottom : m.Right;
                float marginCross = it.MarginCrossStart + it.MarginCrossEnd;
                it.Align = cs.AlignSelf ?? st.AlignItems;

                float crossDef = (row ? cs.Height : cs.Width).Resolve(t, c, innerCross);
                bool autoStretch = float.IsNaN(crossDef) && it.Align == Align.Stretch;
                float stretch = autoStretch && !wrap && !float.IsNaN(innerCross) ? MathF.Max(0, innerCross - marginCross) : float.NaN;
                it.KnownCross = !float.IsNaN(crossDef) ? crossDef : stretch;
                it.DeferredStretch = autoStretch && (wrap || float.IsNaN(innerCross));

                float mainDef = (row ? cs.Width : cs.Height).Resolve(t, c, innerMain);
                float basisDef = cs.FlexBasis.Resolve(t, c, innerMain);
                bool contentBased = false;
                float basis;
                bool part = hugs && !wrap && basisDef == 0 && cs.FlexGrow > 0;
                if (!float.IsNaN(basisDef) && !part)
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
                    items = t.FlexItems.AsSpan(itemTop, count);
                    it = ref items[itemIndex];
                    basis = row ? cw : ch;
                    contentBased = !part;
                }

                var minL = row ? cs.MinWidth : cs.MinHeight;
                bool visibleMain = (row ? cs.OverflowX : cs.OverflowY) == Overflow.Visible && !(row && cs.TextOverflow == TextOverflow.Ellipsis);
                it.Min = minL.IsAuto ? (contentBased && visibleMain && cs.AspectRatio <= 0 ? basis : 0) : ResolveOr(t, c, minL, innerMain, 0);
                var maxL = row ? cs.MaxWidth : cs.MaxHeight;
                it.Max = ResolveOr(t, c, maxL, innerMain, float.PositiveInfinity);
                shares |= maxL.Kind == LengthKind.Fraction;
                it.LimitedInShares = maxL.Kind == LengthKind.Fraction || minL.Kind == LengthKind.Fraction;
                parts |= part;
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

            float lineLimit = !float.IsNaN(innerMain) ? innerMain
                : row ? MathF.Min(maxW - pbW, availMain) : MathF.Min(maxH - pbH, availMain);
            int lineCount = 1;
            var single = new Line { Start = 0, End = ni };
            Span<Line> lines = wrap && ni > 1 ? LinesFor(t, ni) : new Span<Line>(ref single);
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
                if (shares && row)
                {
                    hypothetical = LimitToShares(t, items[..ni], innerMain) + (ni > 1 ? mainGap * (ni - 1) : 0);
                }

                if (parts)
                {
                    StartShares(t, items[..ni]);
                    hypothetical = HypotheticalMain(items, lines[0], mainGap);
                }
            }

            float share = hugs && !row ? float.NaN : innerMain;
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

            for (int l = 0; l < lineCount; l++)
            {
                ref var line = ref lines[l];
                float maxCross = 0, above = 0, below = 0;
                for (int i = line.Start; i < line.End; i++)
                {
                    ref var it = ref items[i];
                    var c = it.Node;
                    float marginCross = it.MarginCrossStart + it.MarginCrossEnd;
                    float cAvailCross = float.IsNaN(it.KnownCross) || float.IsNaN(innerCross) ? availCross - marginCross : innerCross;
                    float cAvailW = row ? it.Room(share) : cAvailCross;
                    float cAvailH = row ? cAvailCross : it.Room(share);
                    bool final = perform && !it.DeferredStretch;
                    var (cw, ch) = Layout(t, c, row ? it.Main : it.KnownCross, row ? it.KnownCross : it.Main, cAvailW, cAvailH, final);
                    items = t.FlexItems.AsSpan(itemTop, count);
                    it = ref items[i];
                    it.Cross = row ? ch : cw;
                    if (final)
                    {
                        Resize(t, nodes, c, cw, ch);
                    }

                    if (row && it.Align == Align.Baseline)
                    {
                        float foundBase = it.MarginCrossStart + Baseline(t, c, cw, ch);
                        items = t.FlexItems.AsSpan(itemTop, count);
                        it = ref items[i];
                        it.Baseline = foundBase;
                        above = MathF.Max(above, it.Baseline);
                        below = MathF.Max(below, it.Cross + marginCross - it.Baseline);
                    }

                    maxCross = MathF.Max(maxCross, it.Cross + marginCross);
                }
                line.Baseline = above;
                line.Cross = MathF.Max(maxCross, above + below);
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

            if (!perform && !baseline)
            {
                return (outW, outH);
            }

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
                    var (cw, ch) = Layout(t, c, row ? it.Main : cross, row ? cross : it.Main, row ? it.Room(share) : cross, row ? cross : it.Room(share), perform);
                    items = t.FlexItems.AsSpan(itemTop, count);
                    it = ref items[i];
                    it.Cross = row ? ch : cw;
                    if (perform)
                    {
                        Resize(t, nodes, c, cw, ch);
                    }
                }
            }

            float startX = rtl ? pad.Right + bor.Right : pad.Left + bor.Left, endX = pbW - startX;
            float mainStart = row ? startX : pad.Top + bor.Top;
            float crossStart = row ? pad.Top + bor.Top : startX;
            float contentMain = 0, contentCross = 0;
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
                        Align.Baseline when row => line.Baseline - it.Baseline,
                        _ => 0,
                    };
                    float cpos = crossStart + line.Offset + it.MarginCrossStart + crossOff;
                    if (baseline)
                    {
                        bool shared = row && it.Align == Align.Baseline;
                        if (shared || i == 0)
                        {
                            float top = row ? cpos : pos;
                            t.FoundBaseline = top + (shared ? it.Baseline - it.MarginCrossStart : Baseline(t, it.Node, row ? it.Main : it.Cross, row ? it.Cross : it.Main));
                            items = t.FlexItems.AsSpan(itemTop, count);
                            it = ref items[i];
                        }

                        if (shared || !row || i == line.End - 1)
                        {
                            return (outW, outH);
                        }

                        pos += it.Main + it.MarginMainEnd + mainGap + extra;
                        continue;
                    }

                    if (row)
                    {
                        Move(t, nodes, it.Node, rtl ? outW - pos - nodes[it.Node].Box.Width : pos, cpos);
                    }
                    else
                    {
                        Move(t, nodes, it.Node, rtl ? outW - cpos - nodes[it.Node].Box.Width : cpos, pos);
                    }

                    if (gather) { ref readonly var ib = ref nodes[it.Node].Box; ink = ink.Union(inks![it.Node].Offset(new Point(ib.X, ib.Y))); }
                    pos += it.Main + it.MarginMainEnd;
                    contentMain = MathF.Max(contentMain, pos);
                    contentCross = MathF.Max(contentCross, cpos + it.Cross + it.MarginCrossEnd);
                    pos += mainGap + extra;
                }
            }

            float endMain = row ? endX : pad.Bottom + bor.Bottom;
            float endCross = row ? pad.Bottom + bor.Bottom : endX;
            if (LayoutTree.KeepsContent(st))
            {
                t.SetContentSize(id, row
                    ? new Size(contentMain + endMain, contentCross + endCross)
                    : new Size(contentCross + endCross, contentMain + endMain));
            }

            t.CountReach<Item>(id, items[..ni], row ? contentMain : contentCross, row ? contentCross : contentMain, outW, outH);
            PlaceAbsolute(t, id, st, outW, outH, gather, ref ink);
            if (inks != null)
            {
                inks[id] = ink;
            }

            return (outW, outH);
        }
        finally
        {
            (t.FlexItemTop, t.FlexLineTop) = (itemTop, lineTop);
        }
    }

    /// <summary>Room for <paramref name="count"/> lines, until the container being laid out is done.</summary>
    static Span<Line> LinesFor(LayoutTree t, int count)
    {
        int top = t.FlexLineTop;
        if (top + count > t.FlexLines.Length)
        {
            Array.Resize(ref t.FlexLines, Math.Max(top + count, Math.Max(16, t.FlexLines.Length * 2)));
        }

        t.FlexLineTop = top + count;
        return t.FlexLines.AsSpan(top, count);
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

        t.ClearReach(id);
        return (outW, outH);
    }

    /// <summary>
    /// Holds the items of a row that is as wide as they are to the limits they have in percent of it, once it has a width.
    /// Returns what they take then, their margins included.
    /// </summary>
    static float LimitToShares(LayoutTree t, Span<Item> items, float width)
    {
        float sum = 0;
        foreach (ref var it in items)
        {
            it.Max = ResolveOr(t, it.Node, t.StyleOf(it.Node).MaxWidth, width, float.PositiveInfinity);
            it.Main = Clamp(MathF.Min(it.Main, it.Max), it.Min <= it.Max ? it.Min : 0, it.Max);
            sum += it.Main + it.MarginMainStart + it.MarginMainEnd;
        }

        return sum;
    }

    /// <summary>Starts the items that share their container's room from nothing, once their content has had its say in how long it is.</summary>
    static void StartShares(LayoutTree t, Span<Item> items)
    {
        foreach (ref var it in items)
        {
            ref readonly var s = ref t.StyleOf(it.Node);
            if (s.FlexGrow > 0 && s.FlexBasis.Resolve(t, it.Node, float.NaN) == 0)
            {
                it.Basis = 0;
                it.Main = Clamp(0, it.Min, it.Max);
            }
        }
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

    /// <summary>
    /// Shares a line's room (or what it is over by) among its items by their grow (or shrink) factors. A line whose items all
    /// start and end within their limits is done in one pass; any other goes to <see cref="FlexWithinLimits"/>.
    /// </summary>
    /// <param name="items">The items of the container, at their bases held to their limits.</param>
    /// <param name="line">The line.</param>
    /// <param name="free">The room that leaves, less than 0 if the items are longer than the line.</param>
    /// <param name="scrollMain">Whether the container scrolls along the line, so that its items never shrink.</param>
    static void Flex(Span<Item> items, in Line line, float free, bool scrollMain)
    {
        if (free == 0 || (free < 0 && scrollMain))
        {
            return;
        }

        bool grow = free > 0, limited = false;
        float factors = 0, weights = 0;
        for (int i = line.Start; i < line.End; i++)
        {
            ref var it = ref items[i];
            factors += grow ? it.Grow : it.Shrink;
            weights += it.Weight(grow);
            limited |= it.Main != it.Basis;
        }

        if (weights <= 0)
        {
            return;
        }

        if (!limited && factors >= 1)
        {
            for (int i = line.Start; i < line.End; i++)
            {
                ref var it = ref items[i];
                float share = it.Basis + free * it.Weight(grow) / weights;
                it.Main = Clamp(share, it.Min, it.Max);
                limited |= it.Main != share;
            }

            if (!limited)
            {
                return;
            }

            for (int i = line.Start; i < line.End; i++)
            {
                items[i].Main = items[i].Basis;
            }
        }

        FlexWithinLimits(items, line, free, grow);
    }

    /// <summary>
    /// Resolves the main sizes of a line's items as CSS does (Flexbox, section 9.7): every item that may grow, or shrink,
    /// starts from its basis and takes its part of the room. Those that come out past a limit are held at it, and the
    /// others share the rest again until none does. Factors that add up to less than 1 share out only that part of the room.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void FlexWithinLimits(Span<Item> items, in Line line, float free, bool grow)
    {
        float room = free, factors = 0, weights = 0;
        for (int i = line.Start; i < line.End; i++)
        {
            ref var it = ref items[i];
            float factor = grow ? it.Grow : it.Shrink;
            it.Held = factor <= 0 || (grow ? it.Basis > it.Main : it.Basis < it.Main);
            if (!it.Held)
            {
                room += it.Main - it.Basis;
                factors += factor;
                weights += it.Weight(grow);
            }
        }

        float initial = room;
        while (weights > 0)
        {
            float shared = factors < 1 && MathF.Abs(initial * factors) < MathF.Abs(room) ? initial * factors : room;
            float past = 0;
            for (int i = line.Start; i < line.End; i++)
            {
                ref var it = ref items[i];
                if (!it.Held)
                {
                    float share = it.Basis + shared * it.Weight(grow) / weights;
                    it.Main = Clamp(share, it.Min, it.Max);
                    past += it.Main - share;
                }
            }

            if (past == 0 || !HoldAtLimits(items, line, grow, past > 0, shared, ref room, ref factors, ref weights))
            {
                return;
            }
        }
    }

    /// <summary>
    /// Takes the items of a line that came out past a limit out of the sharing: those under their smallest size if the line's
    /// items came out longer than their shares by it, else those over their largest.
    /// </summary>
    /// <returns><see langword="true"/> if any was, so that the others have to share the rest again; otherwise, <see langword="false"/>.</returns>
    static bool HoldAtLimits(Span<Item> items, in Line line, bool grow, bool atLeast, float shared, ref float room, ref float factors, ref float weights)
    {
        float total = weights;
        bool held = false;
        (factors, weights) = (0, 0);
        for (int i = line.Start; i < line.End; i++)
        {
            ref var it = ref items[i];
            if (it.Held)
            {
                continue;
            }

            float share = it.Basis + shared * it.Weight(grow) / total;
            if (atLeast ? it.Main > share : it.Main < share)
            {
                room -= it.Main - it.Basis;
                it.Held = held = true;
            }
            else
            {
                factors += grow ? it.Grow : it.Shrink;
                weights += it.Weight(grow);
            }
        }

        return held;
    }

    /// <summary>
    /// Lay out and place a container's absolutely positioned children, relative to its padding box, and its fixed ones,
    /// relative to the window (their boxes are in window coordinates: one that starts or stops being fixed is somewhere else
    /// with the same box).
    /// </summary>
    internal static void PlaceAbsolute(LayoutTree t, int id, in Style st, float outW, float outH, bool gather, ref Bounds ink)
    {
        var nodes = t.Nodes;
        bool rtl = (nodes[id].Flags & LayoutTree.RecordFlags.RightToLeft) != 0;
        var bor = st.BorderWidths;
        var pad = st.Padding;
        for (int c = nodes[id].FirstChild; c != 0; c = nodes[c].NextSibling)
        {
            ref readonly var cs = ref t.StyleOf(c);
            if (((nodes[c].Flags & LayoutTree.RecordFlags.Pinned) != 0) != (cs.Position == Position.Fixed))
            {
                nodes[c].Flags ^= LayoutTree.RecordFlags.Pinned;
                t.MarkMoved(c);
            }

            if (cs.Hidden || cs.Position == Position.Relative)
            {
                continue;
            }

            if (cs.Position == Position.Fixed)
            {
                PlaceFixed(t, c, in cs, rtl);
                if (gather)
                {
                    ink = Bounds.Infinite;
                }

                continue;
            }
            float pbBoxW = outW - bor.Horizontal, pbBoxH = outH - bor.Vertical;
            var ins = cs.Inset;
            float cw = cs.Width.Resolve(t, c, pbBoxW), ch = cs.Height.Resolve(t, c, pbBoxH);
            if (float.IsNaN(cw) && !float.IsNaN(ins.Left) && !float.IsNaN(ins.Right))
            {
                cw = MathF.Max(0, pbBoxW - ins.Left - ins.Right);
            }

            if (float.IsNaN(ch) && !float.IsNaN(ins.Top) && !float.IsNaN(ins.Bottom))
            {
                ch = MathF.Max(0, pbBoxH - ins.Top - ins.Bottom);
            }

            var (rw, rh) = Layout(t, c, cw, ch, pbBoxW, pbBoxH, true);
            float rx = !float.IsNaN(ins.Left) && !(rtl && !float.IsNaN(ins.Right)) ? bor.Left + ins.Left
                : !float.IsNaN(ins.Right) ? outW - bor.Right - ins.Right - rw
                : rtl ? outW - bor.Right - pad.Right - rw : bor.Left + pad.Left;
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
    static void PlaceFixed(LayoutTree t, int c, in Style cs, bool rtl)
    {
        t.NoteFixed(c);
        float vw = t.Viewport.Width, vh = t.Viewport.Height;
        var ins = cs.Inset;
        float cw = cs.Width.Resolve(t, c, vw), ch = cs.Height.Resolve(t, c, vh);
        if (float.IsNaN(cw) && !float.IsNaN(ins.Left) && !float.IsNaN(ins.Right))
        {
            cw = MathF.Max(0, vw - ins.Left - ins.Right);
        }

        if (float.IsNaN(ch) && !float.IsNaN(ins.Top) && !float.IsNaN(ins.Bottom))
        {
            ch = MathF.Max(0, vh - ins.Top - ins.Bottom);
        }

        var (rw, rh) = Layout(t, c, cw, ch, vw, vh, true);
        float rx = !float.IsNaN(ins.Left) && !(rtl && !float.IsNaN(ins.Right)) ? ins.Left
            : !float.IsNaN(ins.Right) ? vw - ins.Right - rw : rtl ? vw - rw : 0;
        float ry = !float.IsNaN(ins.Top) ? ins.Top : !float.IsNaN(ins.Bottom) ? vh - ins.Bottom - rh : 0;
        Place(t, t.Nodes, c, rx, ry, rw, rh);
    }
}
