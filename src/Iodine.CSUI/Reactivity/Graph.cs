using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Iodine.CSUI;

/// <summary>
/// The dependency graph for one thread, stored as arrays:
/// <list type="bullet">
/// <item><see cref="Nodes"/>: one record per owner, effect, memo, or observed source, with a
/// generation number so a stale handle is detected after its slot is reused.</item>
/// <item><see cref="Links"/>: one record per dependency edge, on two intrusive doubly-linked lists
/// (the subscriber's dependencies and the source's subscribers), so subscribing and unsubscribing
/// are O(1) and re-running a computation that reads the same things in the same order reuses its
/// links without touching the allocator (the scheme alien-signals uses).</item>
/// <item>Each node's references (the user's delegate, a binding's target) sit in its record.</item>
/// </list>
/// Index 0 means "none" everywhere.
/// </summary>
internal sealed partial class Graph
{
    [ThreadStatic] static Graph? t_current;

    internal static Graph Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => t_current ??= new Graph();
    }

    /// <summary>This thread's graph, or null when nothing reactive has run on it.</summary>
    internal static Graph? Existing
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => t_current;
    }

    /// <summary>
    /// The graph a handle (an owner, effect or memo) is used in: this thread's. A thread with none, such as a pool
    /// thread an await resumed on, made no handle, so using one there is a mistake.
    /// </summary>
    internal static Graph ForHandle => t_current ?? throw new InvalidOperationException(
        "Iodine: an owner, effect or memo was used on a thread with no UI. Use it on the UI thread: Dispatcher.Post, or await InvokeAsync, from the thread doing the work.");

    /// <summary>
    /// Everything unmanaged about one node in one 56-byte record (within one 64-byte cache line), stored in native memory.
    /// References (<c>Fn</c> and rare <c>Target</c>) live in SOH-chunked arrays dropped on trim.
    /// </summary>
    internal struct NodeData
    {
        public ushort OpsId;
        public NodeKind Kind;
        public State State;
        public bool HasValue;
        public NodeMarks Marks;
        public int Gen;
        public int DepsHead, DepsTail;
        public int SubsHead, SubsTail;
        public int Parent, FirstChild, PrevSibling, NextSibling;
        public int Slot;
        public int Aux;
        public int Arg;
    }

    /// <summary>
    /// What a node has in the side tables (<see cref="Cleanups"/>, <see cref="Apply"/>, <see cref="Error"/>),
    /// its chunked reference slots (<see cref="HasFn"/>, <see cref="HasTarget"/>), whether its function is running
    /// now (<see cref="Running"/>), whether it is made again at its next read once disposed (<see cref="Late"/>), and whether
    /// it is being disposed (<see cref="Going"/>).
    /// </summary>
    [Flags]
    internal enum NodeMarks : byte { None = 0, Cleanups = 1, Apply = 2, Error = 4, Running = 8, HasFn = 16, HasTarget = 32, Late = 64, Going = 128 }

    const int RefShift = 10;
    const int RefChunkSize = 1 << RefShift;
    const int RefMask = RefChunkSize - 1;

    object?[]?[] _fns = [new object?[256]];
    object?[]?[] _targets = [null];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal object? FnOf(int id) => (Nodes[id].Marks & NodeMarks.HasFn) != 0 ? _fns[id >> RefShift]![id & RefMask] : null;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal object? FnUnsafe(int id) => _fns[id >> RefShift]![id & RefMask];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal object? TargetOf(int id) => (Nodes[id].Marks & NodeMarks.HasTarget) != 0 ? _targets[id >> RefShift]![id & RefMask] : null;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal object? TargetUnsafe(int id) => _targets[id >> RefShift]![id & RefMask];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void SetFn(int id, object? value)
    {
        int c = id >> RefShift;
        int i = id & RefMask;
        if (value is null)
        {
            if ((Nodes[id].Marks & NodeMarks.HasFn) != 0)
            {
                _fns[c]![i] = null;
                Nodes[id].Marks &= ~NodeMarks.HasFn;
            }

            return;
        }

        EnsureRefChunk(ref _fns, c, i);
        _fns[c]![i] = value;
        Nodes[id].Marks |= NodeMarks.HasFn;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void SetTarget(int id, object? value)
    {
        int c = id >> RefShift;
        int i = id & RefMask;
        if (value is null)
        {
            if ((Nodes[id].Marks & NodeMarks.HasTarget) != 0)
            {
                _targets[c]![i] = null;
                Nodes[id].Marks &= ~NodeMarks.HasTarget;
            }

            return;
        }

        EnsureRefChunk(ref _targets, c, i);
        _targets[c]![i] = value;
        Nodes[id].Marks |= NodeMarks.HasTarget;
    }

    static void EnsureRefChunk(ref object?[]?[] chunks, int chunk, int index)
    {
        if (chunk >= chunks.Length)
        {
            Array.Resize(ref chunks, Math.Max(chunk + 1, chunks.Length * 2));
        }

        var arr = chunks[chunk];
        if (arr is null)
        {
            chunks[chunk] = new object?[chunk == 0 && index < 256 ? 256 : RefChunkSize];
        }
        else if (index >= arr.Length)
        {
            Array.Resize(ref chunks[chunk], RefChunkSize);
        }
    }

    static long RefBytes(object?[]?[] chunks)
    {
        long total = (long)chunks.Length * IntPtr.Size;
        for (int i = 0; i < chunks.Length; i++)
        {
            if (chunks[i] is { } c)
            {
                total += (long)c.Length * IntPtr.Size;
            }
        }

        return total;
    }

    static void TrimRefTable(ref object?[]?[] chunks, int cap, bool keepChunk0)
    {
        int needed = Math.Max(1, (cap + RefMask) >> RefShift);
        if (chunks.Length > needed)
        {
            Array.Resize(ref chunks, needed);
        }

        if (chunks[0] is { } c0 && needed == 1)
        {
            if (!keepChunk0 && IsAllNull(c0, Math.Min(cap, c0.Length)))
            {
                chunks[0] = null;
            }
            else if (cap < c0.Length)
            {
                Array.Resize(ref chunks[0], cap);
            }
        }
    }

    static bool IsAllNull(object?[] arr, int count)
    {
        for (int i = 0; i < count; i++)
        {
            if (arr[i] is not null)
            {
                return false;
            }
        }

        return true;
    }

    internal readonly ref struct SuspendedGraph : IDisposable
    {
        readonly Graph? _previous;
        internal SuspendedGraph(Graph? previous) => _previous = previous;
        public void Dispose() => t_current = _previous;
    }

    internal static SuspendedGraph SuspendForBackground()
    {
        var previous = t_current;
        t_current = null;
        return new SuspendedGraph(previous);
    }

    internal abstract class PendingWrite
    {
        public PendingWrite? Next;
        public abstract void Apply();
    }

    readonly Dispatcher _dispatcher;
    readonly Action _drainAction;
    PendingWrite? _crossHead;
    int _drainScheduled;

    internal bool HasCrossThreadWrites
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Volatile.Read(ref _crossHead) is not null;
    }

    internal void EnqueueWrite(PendingWrite write)
    {
        PendingWrite? head;
        do
        {
            head = Volatile.Read(ref _crossHead);
            write.Next = head;
        }
        while (Interlocked.CompareExchange(ref _crossHead, write, head) != head);

        if (Interlocked.Exchange(ref _drainScheduled, 1) == 0)
        {
            _dispatcher.Post(_drainAction);
        }
    }

    internal void DrainCrossThreadWrites()
    {
        Volatile.Write(ref _drainScheduled, 0);
        var head = Interlocked.Exchange(ref _crossHead, null);
        if (head is null)
        {
            return;
        }

        PendingWrite? reversed = null;
        while (head is not null)
        {
            var next = head.Next;
            head.Next = reversed;
            reversed = head;
            head = next;
        }

        BatchDepth++;
        try
        {
            for (var cur = reversed; cur is not null; cur = cur.Next)
            {
                cur.Apply();
            }
        }
        finally
        {
            if (--BatchDepth == 0)
            {
                Flush();
                if (AfterBatch is { } after)
                {
                    AfterBatch = null;
                    after();
                }
            }
        }
    }

    internal bool IsFlushing => _flushing;

    readonly Dictionary<int, int> _cleanupHeads = new();
    readonly Dictionary<int, object> _applies = new();
    readonly Dictionary<int, ExceptionDispatchInfo> _errors = new();

    internal object ApplyOf(int node) => _applies[node];

    internal struct Link
    {
        public int Dep, Sub;
        public int PrevDep, NextDep;
        public int PrevSub, NextSub;
    }

    internal readonly NativeBuffer<NodeData> Nodes = new(256);
    int _nodeCount = 1, _freeNode;

    internal readonly NativeBuffer<Link> Links = new(1024);
    int _linkCount = 1, _freeLink;

    Delegate?[] _cleanupFn = new Delegate?[64];
    object?[] _cleanupState = new object?[64];
    int[] _cleanupNext = new int[64];
    int _cleanupCount = 1, _freeCleanup;

    object?[] _stores = new object?[16];

    /// <summary>The thread's UI store, once it has one: node bindings rebuild their node handles with it.</summary>
    internal UiStore? Ui;
    internal int Listener;
    internal int CurrentOwner;

    /// <summary>The effect on its first run, which is part of declaring it, or 0.</summary>
    internal int Starting;
    internal int BatchDepth;
    internal Action? AfterBatch;
    bool _flushing;
    NativeBuffer<(int Id, int Gen)> _queue = new(64), _running = new(64);
    int _queueCount;
    readonly NativeBuffer<(int Id, int Gen)> _ancestors = new(32);
    int _ancestorCount;

    internal long EffectRuns;
    internal int LiveNodes, LiveLinks, LiveCleanups;

    Graph()
    {
        _dispatcher = Dispatcher.Current;
        _drainAction = DrainCrossThreadWrites;
        _dispatcher.Scope ??= BatchingScope.Instance;
        Records = GraphNotes.RecordingFromStart();
    }

    /// <summary>Whether this graph keeps creation sites and run counts for tools: while DevTools is open on its thread.</summary>
    internal bool Records;
    internal int DevToolsOpen;

    /// <summary>Whether this thread has a graph, and it records. Makes no graph.</summary>
    internal static bool RecordsHere => t_current is { Records: true };

    /// <summary>What tools are told about this thread's graph: names always, sites and run counts while recording.</summary>
    internal GraphNotes? Notes;
    internal GraphNotes NotesNow => Notes ??= new GraphNotes();

    /// <summary>One past the highest node slot ever used: tools scan below it.</summary>
    internal int NodeLimit => _nodeCount;

    sealed class BatchingScope : IDispatchScope
    {
        public static readonly BatchingScope Instance = new();
        public void Enter() => Current.BatchDepth++;
        public void Exit()
        {
            var g = Current;
            if (--g.BatchDepth != 0)
            {
                return;
            }

            g.Flush();
            if (g.AfterBatch is { } after)
            {
                g.AfterBatch = null;
                after();
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool IsLive(int id, int gen) =>
        id != 0 && (uint)id < (uint)Nodes.Length && Nodes[id].Gen == gen && Nodes[id].Kind != NodeKind.Free;

    int AllocNode(NodeKind kind, int parent)
    {
        if (parent != 0 && Nodes[parent].Kind == NodeKind.Free)
        {
            parent = 0;
        }

        int id;
        if (_freeNode != 0)
        {
            id = _freeNode;
            _freeNode = Nodes[id].NextSibling;
        }
        else
        {
            if (_nodeCount == Nodes.Length)
            {
                GrowNodes();
            }

            id = _nodeCount++;
        }
        int gen = Nodes[id].Gen + 1;
        Nodes[id] = new NodeData { Kind = kind, Gen = gen, Parent = parent };
        if (parent != 0)
        {
            int first = Nodes[parent].FirstChild;
            Nodes[id].NextSibling = first;
            if (first != 0)
            {
                Nodes[first].PrevSibling = id;
            }

            Nodes[parent].FirstChild = id;
        }
        LiveNodes++;
        return id;
    }

    void GrowNodes()
    {
        int old = Nodes.Length;
        Nodes.Resize(old < 8192 ? old * 2 : old + old / 2);
        if (_genFloor != 0)
        {
            for (int i = old; i < Nodes.Length; i++)
            {
                Nodes[i].Gen = _genFloor;
            }
        }
    }

    int _genFloor;

    readonly List<WeakReference<ITrimmable>> _kept = new();

    /// <summary>Trim and count <paramref name="storage"/> with the graph for as long as something else keeps it.</summary>
    internal void Keep(ITrimmable storage)
    {
        if (_kept.Count == _kept.Capacity)
        {
            _kept.RemoveAll(static weak => !weak.TryGetTarget(out _));
            if (_kept.Count > _kept.Capacity / 2)
            {
                _kept.EnsureCapacity(_kept.Capacity * 2);
            }
        }

        _kept.Add(new WeakReference<ITrimmable>(storage));
    }

    /// <summary>How many tables <see cref="Keep"/> holds a place for, the gone ones included.</summary>
    internal int KeptPlaces => _kept.Count;

    internal long ReservedBytes
    {
        get
        {
            long bytes = (long)Nodes.Length * Unsafe.SizeOf<NodeData>() + (long)Links.Length * Unsafe.SizeOf<Link>()
                + RefBytes(_fns) + RefBytes(_targets)
                + (long)_cleanupFn.Length * (2 * IntPtr.Size + sizeof(int))
                + (long)(_queue.Length + _running.Length + _ancestors.Length) * 2 * sizeof(int)
                + (Notes?.ReservedBytes ?? 0);
            foreach (var store in _stores)
            {
                if (store is ITrimmable t)
                {
                    bytes += t.ReservedBytes;
                }
            }

            foreach (var weak in _kept)
            {
                if (weak.TryGetTarget(out var t))
                {
                    bytes += t.ReservedBytes;
                }
            }

            return bytes;
        }
    }

    /// <summary>
    /// Let the kept tables give back what they can first, which may free nodes, then give back node and link slots
    /// above the highest live one (all of them once nothing is live) and shrink the side tables. Live records keep their slots, so every live handle stays valid; a handle
    /// to a slot given back stays stale, because a slot made again starts above its generation.
    /// </summary>
    internal void TrimExcess()
    {
        if (Listener != 0 || CurrentOwner != 0 || _flushing || BatchDepth != 0)
        {
            throw new InvalidOperationException("Iodine: TrimExcess cannot run inside a computation, a batch or a flush.");
        }

        _kept.RemoveAll(static weak => !weak.TryGetTarget(out _));
        for (int i = 0; i < _kept.Count; i++)
        {
            if (_kept[i].TryGetTarget(out var t))
            {
                t.TrimExcess();
            }
        }

        int top = _nodeCount;
        while (top > 1 && Nodes[top - 1].Kind == NodeKind.Free)
        {
            top--;
        }

        if (top < _nodeCount)
        {
            for (int i = top; i < _nodeCount; i++)
            {
                _genFloor = Math.Max(_genFloor, Nodes[i].Gen);
            }

            int head = 0, tail = 0;
            for (int f = _freeNode; f != 0;)
            {
                int next = Nodes[f].NextSibling;
                if (f < top)
                {
                    if (tail == 0)
                    {
                        head = f;
                    }
                    else
                    {
                        Nodes[tail].NextSibling = f;
                    }

                    tail = f;
                }
                f = next;
            }
            if (tail != 0)
            {
                Nodes[tail].NextSibling = 0;
            }

            _freeNode = head;
            _nodeCount = top;
        }
        int cap = Math.Max(256, top);
        if (cap < Nodes.Length)
        {
            Nodes.Resize(cap);
        }

        TrimRefTable(ref _fns, cap, keepChunk0: true);
        TrimRefTable(ref _targets, cap, keepChunk0: false);

        int ltop = _linkCount;
        while (ltop > 1 && Links[ltop - 1].Dep == 0)
        {
            ltop--;
        }

        if (ltop < _linkCount)
        {
            int head = 0, tail = 0;
            for (int f = _freeLink; f != 0;)
            {
                int next = Links[f].NextDep;
                if (f < ltop)
                {
                    if (tail == 0)
                    {
                        head = f;
                    }
                    else
                    {
                        Links[tail].NextDep = f;
                    }

                    tail = f;
                }
                f = next;
            }
            if (tail != 0)
            {
                Links[tail].NextDep = 0;
            }

            _freeLink = head;
            _linkCount = ltop;
        }
        int lcap = Math.Max(256, ltop);
        if (lcap < Links.Length)
        {
            Links.Resize(lcap);
        }

        _cleanupHeads.TrimExcess();
        _applies.TrimExcess();
        TrimCleanups();
        TrimStack(_queue, _queueCount, 64);
        TrimStack(_running, 0, 64);
        TrimStack(_ancestors, _ancestorCount, 32);
        foreach (var store in _stores)
        {
            (store as ITrimmable)?.TrimExcess();
        }

        Notes?.TrimExcess(_nodeCount);
    }

    static void TrimStack(NativeBuffer<(int Id, int Gen)> stack, int count, int floor)
    {
        if (Math.Max(floor, count) < stack.Length)
        {
            stack.Resize(Math.Max(floor, count));
        }
    }

    void TrimCleanups()
    {
        int top = _cleanupCount;
        while (top > 1 && _cleanupFn[top - 1] is null)
        {
            top--;
        }

        if (top < _cleanupCount)
        {
            int head = 0, tail = 0;
            for (int f = _freeCleanup; f != 0;)
            {
                int next = _cleanupNext[f];
                if (f < top)
                {
                    if (tail == 0)
                    {
                        head = f;
                    }
                    else
                    {
                        _cleanupNext[tail] = f;
                    }

                    tail = f;
                }
                f = next;
            }
            if (tail != 0)
            {
                _cleanupNext[tail] = 0;
            }

            _freeCleanup = head;
            _cleanupCount = top;
        }

        int cap = Math.Max(64, top);
        if (cap < _cleanupFn.Length)
        {
            Array.Resize(ref _cleanupFn, cap);
            Array.Resize(ref _cleanupState, cap);
            Array.Resize(ref _cleanupNext, cap);
        }
    }

    void FreeNode(int id)
    {
        ref var n = ref Nodes[id];
        var marks = n.Marks;
        if ((marks & NodeMarks.HasFn) != 0)
        {
            _fns[id >> RefShift]![id & RefMask] = null;
        }

        if ((marks & NodeMarks.HasTarget) != 0)
        {
            _targets[id >> RefShift]![id & RefMask] = null;
        }

        if ((marks & (NodeMarks.Apply | NodeMarks.Error)) != 0)
        {
            _applies.Remove(id);
            _errors.Remove(id);
        }

        if (_contexts is { Count: > 0 })
        {
            _contexts.Remove(id);
        }

        if (CurrentOwner == id)
        {
            CurrentOwner = 0;
        }

        int gen = n.Gen;
        n = default;
        n.Gen = gen;
        n.NextSibling = _freeNode;
        _freeNode = id;
        LiveNodes--;
    }
}
