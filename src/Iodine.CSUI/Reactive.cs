using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>
/// Fine-grained reactivity in the style of SolidJS. Signals hold values; memos and effects are
/// computations that re-run when something they read changes. Propagation is push-pull with
/// three-colour marking (Clean / Check / Dirty): a write marks direct observers Dirty and everything
/// further downstream Check; effects then pull, re-running only computations whose inputs really
/// changed. This is glitch-free (no computation observes a half-updated graph) and does no work for
/// memos whose value ends up unchanged.
///
/// Computations also form an ownership tree: anything created while a computation runs is owned by
/// it and disposed before it re-runs, so UI built inside an effect cleans up after itself.
///
/// Storage is data-oriented (see <see cref="Graph"/>): memos, effects and owners are struct handles
/// into arrays, dependency links are integer-linked records, and memo values live in typed arrays.
/// Creating or disposing a computation allocates no objects of its own, and the collector sees a
/// handful of arrays instead of a web of small objects. Single-threaded, like the UI thread it serves.
/// </summary>
public static class Reactive
{
    /// <remarks>The caller's file and line are only kept while DevTools records (see <see cref="DevTools"/>).</remarks>
    public static Signal<T> Signal<T>(T initial, IEqualityComparer<T>? eq = null,
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) => new(initial, eq, file, line);

    /// <summary>A cached derived value, computed lazily on first read and owned by the current owner.</summary>
    public static Memo<T> Memo<T>(Func<T> fn, IEqualityComparer<T>? eq = null,
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var g = Graph.Current;
        var memo = g.CreateMemo(fn, eq);
        if (g.Records)
        {
            g.NotesNow.Made(memo.Id, memo.Gen, file, line);
        }

        return memo;
    }

    /// <summary>Run <paramref name="fn"/> now and again whenever anything it read changes.</summary>
    public static Effect Effect(Action fn, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var g = Graph.Current;
        var effect = g.CreateEffect(EffectOps.Instance, fn, null, null);
        if (g.Records && g.IsLive(effect.Id, effect.Gen))
        {
            g.NotesNow.Made(effect.Id, effect.Gen, file, line);
        }

        return effect;
    }

    /// <summary>
    /// <c>apply(target, compute())</c> now and whenever <paramref name="compute"/>'s inputs change.
    /// Pass a <c>static</c> lambda for <paramref name="apply"/>: the target travels as data, so the
    /// binding itself allocates nothing beyond <paramref name="compute"/>.
    /// </summary>
    public static Effect Bind<TTarget, T>(TTarget target, Func<T> compute, Action<TTarget, T> apply) where TTarget : class =>
        Graph.Current.CreateEffect(BindOps<TTarget, T>.Instance, compute, target, apply);

    /// <summary><c>apply(target, signal.Value)</c> now and whenever the signal changes. No closure at all.</summary>
    public static Effect Bind<TTarget, T>(TTarget target, Signal<T> source, Action<TTarget, T> apply) where TTarget : class =>
        Graph.Current.CreateEffect(BindSignalOps<TTarget, T>.Instance, source, target, apply);

    /// <summary><c>apply(node, compute())</c> now and whenever <paramref name="compute"/>'s inputs change.
    /// The node handle is stored in the effect's record, so this allocates nothing beyond <paramref name="compute"/>.
    /// Once the node is freed, the binding stops applying.</summary>
    public static Effect Bind<T>(Node target, Func<T> compute, Action<Node, T> apply) =>
        target.Store.Graph.CreateEffect(NodeBindOps<T>.Instance, compute, apply, null, target.Id, target.Gen);

    /// <summary><c>apply(node, signal.Value)</c> now and whenever the signal changes. No closure at all.</summary>
    public static Effect Bind<T>(Node target, Signal<T> source, Action<Node, T> apply) =>
        target.Store.Graph.CreateEffect(NodeBindSignalOps<T>.Instance, source, apply, null, target.Id, target.Gen);

    /// <summary>
    /// Run <paramref name="write"/> into <paramref name="target"/>'s text now and whenever what it reads
    /// changes. The node handle is kept in the effect's record, as for <see cref="Bind{T}(Node, Func{T}, Action{Node, T})"/>.
    /// </summary>
    internal static Effect BindText(Node target, Action<TextBuilder> write) =>
        target.Store.Graph.CreateEffect(NodeTextOps.Instance, write, null, null, target.Id, target.Gen);

    /// <summary>
    /// Run <paramref name="fn"/> under a new owner that belongs to nothing, untracked: what it makes lives until
    /// the owner it is given is disposed.
    /// </summary>
    public static T Root<T>(Func<Owner, T> fn)
    {
        var g = Graph.Current;
        var root = g.CreateOwner(parent: 0);
        var (pl, po) = (g.Listener, g.CurrentOwner);
        g.Listener = 0;
        g.CurrentOwner = root.Id;
        try { return fn(root); }
        finally { g.Listener = pl; g.CurrentOwner = po; }
    }

    /// <summary>A detached owner (disposed only explicitly), e.g. one per keyed list row.</summary>
    public static Owner CreateOwner() => Graph.Current.CreateOwner(parent: 0);

    /// <summary>Run with a specific owner and no tracking (used by list mapping to own each row).</summary>
    public static T RunWithOwner<T>(Owner owner, Func<T> fn) => Graph.Current.RunWithOwner(owner, fn);

    /// <summary>As <see cref="RunWithOwner{T}(Owner, Func{T})"/>, passing state so a <c>static</c> lambda needs no closure.</summary>
    public static TResult RunWithOwner<TState, TResult>(Owner owner, TState state, Func<TState, TResult> fn) =>
        Graph.Current.RunWithOwner(owner, state, fn);

    /// <summary>Read signals without subscribing to them.</summary>
    public static T Untrack<T>(Func<T> fn)
    {
        var g = Graph.Current;
        int pl = g.Listener;
        g.Listener = 0;
        try { return fn(); }
        finally { g.Listener = pl; }
    }

    /// <summary>Run <paramref name="fn"/> without subscribing to what it reads.</summary>
    public static void Untrack(Action fn)
    {
        var g = Graph.Current;
        int pl = g.Listener;
        g.Listener = 0;
        try { fn(); }
        finally { g.Listener = pl; }
    }

    /// <summary>As <see cref="Untrack(Action)"/>, passing state so a <c>static</c> lambda needs no closure.</summary>
    public static void Untrack<TState>(TState state, Action<TState> fn)
    {
        var g = Graph.Current;
        int pl = g.Listener;
        g.Listener = 0;
        try { fn(state); }
        finally { g.Listener = pl; }
    }

    /// <summary>
    /// <c>using (Reactive.UntrackScope()) { ... }</c>: as <see cref="Untrack(Action)"/> without a closure. Reads inside
    /// subscribe to nothing until the scope ends.
    /// </summary>
    public static UntrackHandle UntrackScope()
    {
        var g = Graph.Current;
        var handle = new UntrackHandle(g.Listener);
        g.Listener = 0;
        return handle;
    }

    public readonly ref struct UntrackHandle : IDisposable
    {
        readonly int _listener;
        internal UntrackHandle(int listener) => _listener = listener;
        public void Dispose() => Graph.Current.Listener = _listener;
    }

    /// <summary>Group writes; effects run once when the outermost batch ends.</summary>
    public static void Batch(Action fn)
    {
        using var _ = BatchScope();
        fn();
    }

    /// <summary><c>using (Reactive.BatchScope()) { ... }</c>: same as <see cref="Batch"/> without a closure.</summary>
    public static BatchHandle BatchScope()
    {
        Graph.Current.BatchDepth++;
        return default;
    }

    public readonly ref struct BatchHandle : IDisposable
    {
        public void Dispose()
        {
            var g = Graph.Current;
            if (--g.BatchDepth == 0)
            {
                g.Flush();
            }
        }
    }

    /// <summary>Register a cleanup that takes <paramref name="state"/>; with a static lambda it allocates nothing.</summary>
    internal static void OnCleanup(object state, Action<object> fn)
    {
        var g = Graph.Current;
        if (g.CurrentOwner == 0)
        {
            throw new InvalidOperationException("Iodine: OnCleanup must be called inside a root, memo or effect.");
        }

        g.AddCleanup(g.CurrentOwner, fn, state);
    }

    /// <summary>
    /// Run <paramref name="fn"/> when the current owner goes: before its computation runs again, or when it is
    /// disposed (a row removed, a branch switched, a window closed). Outside any owner it throws.
    /// </summary>
    public static void OnCleanup(Action fn)
    {
        var g = Graph.Current;
        // Without an owner nothing would ever run the cleanup; that is a bug at the call site.
        if (g.CurrentOwner == 0)
        {
            throw new InvalidOperationException("Iodine: OnCleanup must be called inside a root, memo or effect.");
        }

        g.AddCleanup(g.CurrentOwner, fn);
    }

    /// <summary>Number of effect executions on this thread since start (for diagnostics/benchmarks).</summary>
    public static long EffectRuns => Graph.Current.EffectRuns;

    /// <summary>
    /// Give back this thread's unused graph capacity: the slots above the highest live node and link.
    /// See <see cref="UI.TrimExcess"/>, which also trims the UI store and is the one to call after closing a window.
    /// </summary>
    public static void TrimExcess() => Graph.Current.TrimExcess();

    /// <summary>Live graph records on this thread: owners/computations/observed sources, links, cleanups.</summary>
    public static (int Nodes, int Links, int Cleanups) LiveCounts
    {
        get { var g = Graph.Current; return (g.LiveNodes, g.LiveLinks, g.LiveCleanups); }
    }
}

public enum State : byte { Clean = 0, Check = 1, Dirty = 2 }

/// <summary>
/// A mutable value cell. Reading <see cref="Value"/> inside a computation subscribes to it.
/// A signal is ordinary data (a small object the GC owns, safe to keep in any model); it joins the
/// dependency graph only while something observes it, and leaves when its last observer goes.
/// </summary>
public sealed class Signal<T> : IDescribedSource
{
    T _value;
    readonly IEqualityComparer<T>? _eq;
    internal int Node, NodeGen;   // graph presence while observed

    /// <remarks>The caller's file and line are only kept while DevTools records (see <see cref="DevTools"/>).</remarks>
    public Signal(T initial, IEqualityComparer<T>? eq = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        _value = initial;
        _eq = eq;
        if (GraphNotes.Recording && Graph.RecordsHere)
        {
            GraphNotes.SignalMade(this, file, line);
        }
    }

    /// <summary>Give the signal a name for DevTools' graph view. Returns the signal.</summary>
    public Signal<T> Named(string name)
    {
        GraphNotes.SignalNamed(this, name);
        return this;
    }

    string IDescribedSource.Describe() => GraphNotes.Format(_value);
    string IDescribedSource.TypeName => GraphNotes.TypeName<T>();

    public T Value
    {
        get => Read(Graph.Current);
        set => Set(value);
    }

    /// <summary>The value, subscribing <paramref name="g"/>'s running computation (for callers that hold the graph).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal T Read(Graph g)
    {
        if (g.Listener != 0)
        {
            g.TrackSource(this, ref Node, ref NodeGen);
        }

        return _value;
    }

    public T Peek() => _value;

    public void Set(T value)
    {
        if (_eq is null ? EqualityComparer<T>.Default.Equals(_value, value) : _eq.Equals(_value, value))
        {
            return;
        }

        _value = value;
        Notify();
    }

    /// <summary>Functional update: <c>state.Update(static s => s with { Filter = f })</c>.</summary>
    public void Update(Func<T, T> f) => Set(f(_value));

    /// <summary>Mutate the held value in place (e.g. a list) and notify unconditionally.</summary>
    public void Mutate(Action<T> f)
    {
        f(_value);
        Notify();
    }

    public void Notify()
    {
        var g = Graph.Current;
        if (g.IsLive(Node, NodeGen))
        {
            g.MarkSubscribers(Node, State.Dirty);
        }

        g.FlushIfIdle();
    }
}

/// <summary>Owns child computations and cleanups. A handle: copy freely; <see cref="Dispose"/> is idempotent.</summary>
public readonly struct Owner : IEquatable<Owner>
{
    internal readonly int Id, Gen;
    internal Owner(int id, int gen) { Id = id; Gen = gen; }

    public bool IsDisposed => !Graph.Current.IsLive(Id, Gen);
    public void Dispose() => Graph.Current.Dispose(Id, Gen);

    public bool Equals(Owner o) => Id == o.Id && Gen == o.Gen;
    public override bool Equals(object? obj) => obj is Owner o && Equals(o);
    public override int GetHashCode() => HashCode.Combine(Id, Gen);
}

/// <summary>A side effect that re-runs when its dependencies change. A handle into the graph.</summary>
public readonly struct Effect : IEquatable<Effect>
{
    internal readonly int Id, Gen;
    internal Effect(int id, int gen) { Id = id; Gen = gen; }

    public bool IsDisposed => !Graph.Current.IsLive(Id, Gen);
    public void Dispose() => Graph.Current.Dispose(Id, Gen);

    /// <summary>Give the effect a name for DevTools' graph view. Returns the effect.</summary>
    public Effect Named(string name)
    {
        var g = Graph.Current;
        if (g.IsLive(Id, Gen))
        {
            g.NotesNow.Name(Id, Gen, name);
        }

        return this;
    }

    public bool Equals(Effect o) => Id == o.Id && Gen == o.Gen;
    public override bool Equals(object? obj) => obj is Effect o && Equals(o);
    public override int GetHashCode() => HashCode.Combine(Id, Gen);
}

/// <summary>A cached derived value; recomputed lazily, and only when an input actually changed.</summary>
public readonly struct Memo<T> : IEquatable<Memo<T>>
{
    internal readonly int Id, Gen;
    internal Memo(int id, int gen) { Id = id; Gen = gen; }

    public T Value => Graph.Current.ReadMemo<T>(Id, Gen, track: true);
    /// <summary>Current value without subscribing (still brings a stale memo up to date).</summary>
    public T Peek() => Graph.Current.ReadMemo<T>(Id, Gen, track: false);

    public bool IsDisposed => !Graph.Current.IsLive(Id, Gen);
    public void Dispose() => Graph.Current.Dispose(Id, Gen);

    /// <summary>Give the memo a name for DevTools' graph view. Returns the memo.</summary>
    public Memo<T> Named(string name)
    {
        var g = Graph.Current;
        if (g.IsLive(Id, Gen))
        {
            g.NotesNow.Name(Id, Gen, name);
        }

        return this;
    }

    public bool Equals(Memo<T> o) => Id == o.Id && Gen == o.Gen;
    public override bool Equals(object? obj) => obj is Memo<T> o && Equals(o);
    public override int GetHashCode() => HashCode.Combine(Id, Gen);
}

/// <summary>
/// Solid's <c>createSelector</c>: <c>IsSelected(key)</c> subscribes to one key, so changing the
/// selection re-runs only the computations for the old and new key instead of every row.
/// Each observed key is one graph record (no object per key); it is released with its last observer.
/// </summary>
public sealed class Selector<TKey> : IKeyedSource where TKey : notnull
{
    readonly KeyedNodes<TKey> _keys = new();
    static readonly EqualityComparer<TKey> Eq = EqualityComparer<TKey>.Default;
    TKey _current = default!;
    bool _has;

    public Selector(Func<TKey> source) => Reactive.Bind(this, source, static (s, v) => s.Select(v));
    public Selector(Signal<TKey> source) => Reactive.Bind(this, source, static (s, v) => s.Select(v));

    void Select(TKey v)
    {
        if (_has && Eq.Equals(v, _current))
        {
            return;
        }

        var prev = _current;
        bool hadPrev = _has;
        _current = v;
        _has = true;
        if (hadPrev)
        {
            _keys.Mark(prev);
        }

        _keys.Mark(v);
    }

    public bool IsSelected(TKey key)
    {
        _keys.Track(this, key);
        return _has && Eq.Equals(key, _current);
    }

    void IKeyedSource.Release(int slot) => _keys.Release(slot);
}

/// <summary>
/// As <see cref="Selector{TKey}"/>, for a set of keys: <c>Contains(key)</c> subscribes to one key, so a change to
/// the set re-runs only the computations for keys that came into it or left it. For a toggle group, whose pressed
/// values are a set, pressing one restyles the toggles that changed, not every toggle.
/// </summary>
public sealed class SetSelector<TKey> : IKeyedSource where TKey : notnull
{
    readonly KeyedNodes<TKey> _keys = new();
    static readonly EqualityComparer<TKey> Eq = EqualityComparer<TKey>.Default;
    ImmutableArray<TKey> _current = ImmutableArray<TKey>.Empty;

    public SetSelector(Func<ImmutableArray<TKey>> source) => Reactive.Bind(this, source, static (s, v) => s.Select(v));
    public SetSelector(Signal<ImmutableArray<TKey>> source) => Reactive.Bind(this, source, static (s, v) => s.Select(v));

    void Select(ImmutableArray<TKey> next)
    {
        if (next.IsDefault)
        {
            next = ImmutableArray<TKey>.Empty;
        }

        var prev = _current;
        _current = next;
        foreach (var key in prev)
        {
            if (!Holds(next, key))
            {
                _keys.Mark(key);
            }
        }

        foreach (var key in next)
        {
            if (!Holds(prev, key))
            {
                _keys.Mark(key);
            }
        }
    }

    /// <summary>Whether the set holds <paramref name="key"/>; read as a signal of that key alone.</summary>
    public bool Contains(TKey key)
    {
        _keys.Track(this, key);
        return Holds(_current, key);
    }

    static bool Holds(ImmutableArray<TKey> set, TKey key)
    {
        foreach (var k in set)
        {
            if (Eq.Equals(k, key))
            {
                return true;
            }
        }

        return false;
    }

    void IKeyedSource.Release(int slot) => _keys.Release(slot);
}

/// <summary>
/// The graph records of a keyed source, one per observed key. A key's graph node keeps the key's slot here (in its
/// Slot), so releasing a node finds its key without a second dictionary. Freed slots chain through a free list.
/// </summary>
internal sealed class KeyedNodes<TKey> where TKey : notnull
{
    readonly Dictionary<TKey, int> _nodes = new();
    TKey[] _keys = [];
    int[] _nextFree = [];
    int _slots, _freeSlot = -1;

    /// <summary>Subscribe the running computation to <paramref name="key"/>, if one is running.</summary>
    public void Track(IKeyedSource owner, TKey key)
    {
        var g = Graph.Current;
        if (g.Listener == 0)
        {
            return;
        }

        if (!_nodes.TryGetValue(key, out var node))
        {
            node = g.CreateKeyedSource(owner);
            _nodes[key] = node;
            int slot = _freeSlot;
            if (slot >= 0)
            {
                _freeSlot = _nextFree[slot];
            }
            else
            {
                if (_slots == _keys.Length)
                {
                    int n = Math.Max(16, _slots * 2);
                    Array.Resize(ref _keys, n);
                    Array.Resize(ref _nextFree, n);
                }
                slot = _slots++;
            }
            _keys[slot] = key;
            g.Nodes[node].Slot = slot;
        }
        g.Track(node);
    }

    /// <summary>Re-run what reads <paramref name="key"/>.</summary>
    public void Mark(TKey key)
    {
        if (_nodes.TryGetValue(key, out var node))
        {
            Graph.Current.MarkSubscribers(node, State.Dirty);
        }
    }

    public void Release(int slot)
    {
        _nodes.Remove(_keys[slot]);
        _keys[slot] = default!;   // drop a reference key
        _nextFree[slot] = _freeSlot;
        _freeSlot = slot;
    }
}

/// <summary>A source made of several graph records (one per key) that must forget a key when it is released.</summary>
internal interface IKeyedSource
{
    /// <summary>Nothing observes the key any more. <paramref name="slot"/> is what its owner put in the node's Slot.</summary>
    void Release(int slot);
}

// ==================================================================================================
// Graph storage
// ==================================================================================================

internal enum NodeKind : byte { Free, Owner, Effect, Memo, Source }

/// <summary>How a computation runs, per kind and type: one shared instance per closed generic type.</summary>
internal abstract class ComputeOps
{
    /// <summary>Run the user function; return true if the node's value changed (memos only).</summary>
    public abstract bool Execute(Graph g, int node);
    /// <summary>Release typed storage when the node is disposed.</summary>
    public virtual void Release(Graph g, int node) { }
    /// <summary>For tools: what the computation is ("effect", "binding", "text", "memo").</summary>
    public virtual string Kind => "effect";
    /// <summary>For tools: whether the computation writes to the UI node in its record's Slot and Aux.</summary>
    public virtual bool BindsNode => false;
    /// <summary>For tools: the computation's value, if it keeps one.</summary>
    public virtual string? Describe(Graph g, int node) => null;
}

internal sealed class EffectOps : ComputeOps
{
    public static readonly EffectOps Instance = new();
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        Unsafe.As<Action>(g.Nodes[node].Fn)!();
        return false;
    }
}

internal sealed class BindOps<TTarget, T> : ComputeOps where TTarget : class
{
    public static readonly BindOps<TTarget, T> Instance = new();
    public override string Kind => "binding";
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var compute = Unsafe.As<Func<T>>(n.Fn)!;
        var target = Unsafe.As<TTarget>(n.Target)!;
        var apply = Unsafe.As<Action<TTarget, T>>(g.ApplyOf(node));
        apply(target, compute());
        return false;
    }
}

internal sealed class BindSignalOps<TTarget, T> : ComputeOps where TTarget : class
{
    public static readonly BindSignalOps<TTarget, T> Instance = new();
    public override string Kind => "binding";
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var source = Unsafe.As<Signal<T>>(n.Fn)!;
        var target = Unsafe.As<TTarget>(n.Target)!;
        var apply = Unsafe.As<Action<TTarget, T>>(g.ApplyOf(node));
        apply(target, source.Value);
        return false;
    }
}

/// <summary>A binding whose target is a UI node handle, kept as two ints in the effect's record.</summary>
internal sealed class NodeBindOps<T> : ComputeOps
{
    public static readonly NodeBindOps<T> Instance = new();
    public override string Kind => "binding";
    public override bool BindsNode => true;
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var ui = g.Ui!;
        if (!ui.Tree.IsLive(n.Slot, n.Aux))
        {
            return false;   // the node was freed before its binding: nothing left to update
        }

        var compute = Unsafe.As<Func<T>>(n.Fn)!;
        var apply = Unsafe.As<Action<Node, T>>(n.Target)!;
        apply(new Node(ui, n.Slot, n.Aux), compute());
        return false;
    }
}

internal sealed class NodeTextOps : ComputeOps
{
    public static readonly NodeTextOps Instance = new();
    public override string Kind => "text";
    public override bool BindsNode => true;
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var ui = g.Ui!;
        if (!ui.Tree.IsLive(n.Slot, n.Aux))
        {
            return false;
        }

        ui.WriteText(new Node(ui, n.Slot, n.Aux), Unsafe.As<Action<TextBuilder>>(n.Fn)!);
        return false;
    }
}

internal sealed class NodeBindSignalOps<T> : ComputeOps
{
    public static readonly NodeBindSignalOps<T> Instance = new();
    public override string Kind => "binding";
    public override bool BindsNode => true;
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var ui = g.Ui!;
        if (!ui.Tree.IsLive(n.Slot, n.Aux))
        {
            return false;
        }

        var source = Unsafe.As<Signal<T>>(n.Fn)!;
        var apply = Unsafe.As<Action<Node, T>>(n.Target)!;
        apply(new Node(ui, n.Slot, n.Aux), source.Read(g));
        return false;
    }
}

internal sealed class MemoOps<T> : ComputeOps
{
    public static readonly MemoOps<T> Instance = new();
    public override string Kind => "memo";

    public override string? Describe(Graph g, int node) =>
        g.Nodes[node].HasValue ? GraphNotes.Format(g.Store<T>().Values[g.Nodes[node].Slot]) : "not read yet";

    public override bool Execute(Graph g, int node)
    {
        var v = Unsafe.As<Func<T>>(g.Nodes[node].Fn)!();
        // Re-read slot and store after user code: it may have created nodes and grown the arrays.
        var store = g.Store<T>();
        int slot = g.Nodes[node].Slot;
        ref var current = ref store.Values[slot];
        if (g.Nodes[node].HasValue)
        {
            var eq = g.Nodes[node].Target as IEqualityComparer<T>;
            if (eq is null ? EqualityComparer<T>.Default.Equals(v, current) : eq.Equals(v, current))
            {
                return false;
            }
        }
        current = v;
        g.Nodes[node].HasValue = true;
        return true;
    }

    public override void Release(Graph g, int node) => g.Store<T>().Free(g.Nodes[node].Slot);
}

/// <summary>Values of one type, indexed by slot; freed slots are reused.</summary>
internal sealed class ValueStore<T>
{
    public T[] Values = new T[64];
    int _count = 1;              // slot 0 unused
    int[] _free = new int[16];
    int _freeCount;

    public int Alloc()
    {
        if (_freeCount > 0)
        {
            return _free[--_freeCount];
        }

        if (_count == Values.Length)
        {
            Array.Resize(ref Values, _count + _count / 2);
        }

        return _count++;
    }

    public void Free(int slot)
    {
        Values[slot] = default!;
        if (_freeCount == _free.Length)
        {
            Array.Resize(ref _free, _freeCount * 2);
        }

        _free[_freeCount++] = slot;
    }
}

internal static class TypeKeys { internal static int Next; }
internal static class TypeKey<T> { internal static readonly int Id = Interlocked.Increment(ref TypeKeys.Next); }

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
internal sealed class Graph
{
    [ThreadStatic] static Graph? t_current;

    internal static Graph Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => t_current ??= new Graph();
    }

    /// <summary>
    /// Everything about one node in one record (72 bytes), so running an effect touches one or two
    /// cache lines. (Splitting the references into parallel arrays measured about 30% slower on cold
    /// caches, which is what a UI update after a full frame sees.) What few nodes have lives in side
    /// tables, flagged in <see cref="Side"/>: cleanups (owners of a list or a branch) and the apply
    /// function of a binding to an object (a list, a branch, a selector). A binding to a UI node keeps
    /// its apply function in <see cref="Target"/>.
    /// </summary>
    internal struct NodeData
    {
        public ComputeOps? Ops;
        public object? Fn;                  // effect/memo function, or a bound signal
        public object? Target;              // binding target, node binding's apply function, memo comparer, keyed source
        public NodeKind Kind;
        public State State;
        public bool HasValue;
        public SideTables Side;
        public int Gen;
        public int DepsHead, DepsTail;      // links where this node is the subscriber (DepsTail = tracking cursor while running)
        public int SubsHead, SubsTail;      // links where this node is the dependency
        public int Parent, FirstChild, PrevSibling, NextSibling;   // ownership (NextSibling doubles as the free-list link)
        public int Slot;                    // memo value slot; node bindings: the UI node's id
        public int Aux;                     // node bindings: the UI node's generation
    }

    [Flags]
    internal enum SideTables : byte { None = 0, Cleanups = 1, Apply = 2 }

    readonly Dictionary<int, int> _cleanupHeads = new();     // owner → its newest cleanup
    readonly Dictionary<int, object> _applies = new();       // binding to an object → its apply function

    internal object ApplyOf(int node) => _applies[node];

    internal struct Link
    {
        public int Dep, Sub;
        public int PrevDep, NextDep;        // in Sub's dependency list (NextDep doubles as the free-list link)
        public int PrevSub, NextSub;        // in Dep's subscriber list
    }

    internal NodeData[] Nodes = new NodeData[256];
    int _nodeCount = 1, _freeNode;

    internal Link[] Links = new Link[1024];
    int _linkCount = 1, _freeLink;

    // A cleanup is an Action, or an Action<object> with its state, so framework code can register one
    // without allocating a closure.
    Delegate?[] _cleanupFn = new Delegate?[64];
    object?[] _cleanupState = new object?[64];
    int[] _cleanupNext = new int[64];
    int _cleanupCount = 1, _freeCleanup;

    object?[] _stores = new object?[16];

    /// <summary>The thread's UI store, once it has one: node bindings rebuild their node handles with it.</summary>
    internal UiStore? Ui;
    internal int Listener;          // computation tracking reads
    internal int CurrentOwner;      // owner of new nodes
    internal int BatchDepth;
    internal Action? AfterBatch;   // run when the dispatcher's batch ends (see DispatcherScope)
    bool _flushing;
    (int Id, int Gen)[] _queue = new (int, int)[64], _running = new (int, int)[64];
    int _queueCount;
    (int Id, int Gen)[] _ancestors = new (int, int)[32];
    int _ancestorCount;
    (int Id, int Gen)[] _dispose = new (int, int)[64];
    int _disposeCount;

    internal long EffectRuns;
    internal int LiveNodes, LiveLinks, LiveCleanups;

    // Timers and posted work that run on this thread batch the updates they make, as event handlers do.
    Graph()
    {
        Dispatcher.Current.Scope ??= BatchingScope.Instance;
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
            // Work that cannot run inside a batch, such as an idle trim, runs once the dispatcher's batch is over.
            if (g.AfterBatch is { } after)
            {
                g.AfterBatch = null;
                after();
            }
        }
    }

    // ------------------------------------------------------------------------------ nodes

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool IsLive(int id, int gen) =>
        id != 0 && (uint)id < (uint)Nodes.Length && Nodes[id].Gen == gen && Nodes[id].Kind != NodeKind.Free;

    int AllocNode(NodeKind kind, int parent)
    {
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
        int gen = Nodes[id].Gen + 1;   // fresh slots start at generation 1, so default handles are never live
        Nodes[id] = new NodeData { Kind = kind, Gen = gen, Parent = parent };
        if (parent != 0)
        {
            // Push front: iterating children from FirstChild visits them newest first, the order
            // they are disposed in.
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

    // Grown by half, so a graph that stops growing leaves at most a third of its slots empty. Slots past
    // a trim start above every generation a trimmed slot reached, so a handle to one stays stale.
    void GrowNodes()
    {
        int old = Nodes.Length;
        Array.Resize(ref Nodes, old + old / 2);
        if (_genFloor != 0)
        {
            for (int i = old; i < Nodes.Length; i++)
            {
                Nodes[i].Gen = _genFloor;
            }
        }
    }

    int _genFloor;

    internal long ReservedBytes => (long)Nodes.Length * Unsafe.SizeOf<NodeData>() + (long)Links.Length * Unsafe.SizeOf<Link>();

    /// <summary>
    /// Give back node and link slots above the highest live one (all of them once nothing is live) and
    /// shrink the side tables. Live records keep their slots, so every live handle stays valid; a handle
    /// to a slot given back stays stale, because a slot made again starts above its generation.
    /// </summary>
    internal void TrimExcess()
    {
        if (Listener != 0 || CurrentOwner != 0 || _flushing || BatchDepth != 0)
        {
            throw new InvalidOperationException("Iodine: TrimExcess cannot run inside a computation, a batch or a flush.");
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
            Array.Resize(ref Nodes, cap);
        }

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
            Array.Resize(ref Links, lcap);
        }

        _cleanupHeads.TrimExcess();
        _applies.TrimExcess();
    }

    void FreeNode(int id)
    {
        ref var n = ref Nodes[id];
        if ((n.Side & SideTables.Apply) != 0)
        {
            _applies.Remove(id);
        }

        int gen = n.Gen;
        n = default;
        n.Gen = gen;
        n.NextSibling = _freeNode;
        _freeNode = id;
        LiveNodes--;
    }

    /// <summary>
    /// A new owner. It sees the context values the code creating it sees: those of its parent, or for a
    /// detached owner (a list row, a branch) those of the owner running now. An owner's record keeps them in
    /// <see cref="NodeData.Target"/>, which owners do not otherwise use.
    /// </summary>
    internal Owner CreateOwner(int parent, ContextFrame? provide = null)
    {
        var frame = FrameAt(parent != 0 ? parent : CurrentOwner);
        if (provide != null)
        {
            provide.Next = frame;
            frame = provide;
        }
        int id = AllocNode(NodeKind.Owner, parent);
        Nodes[id].Target = frame;
        return new Owner(id, Nodes[id].Gen);
    }

    // ------------------------------------------------------------------------------ context

    /// <summary>The context values seen from <paramref name="node"/>: those of the nearest owner at or above it.</summary>
    internal ContextFrame? FrameAt(int node)
    {
        for (int n = node; n != 0; n = Nodes[n].Parent)
        {
            if (Nodes[n].Kind == NodeKind.Owner)
            {
                return Unsafe.As<ContextFrame>(Nodes[n].Target);
            }
        }

        return null;
    }

    /// <summary>The value provided for <paramref name="key"/> nearest the code running now, or null.</summary>
    internal object? FindContext(int key)
    {
        for (var f = FrameAt(CurrentOwner != 0 ? CurrentOwner : Listener); f != null; f = f.Next)
        {
            if (f.Key == key)
            {
                return f.Value;
            }
        }

        return null;
    }

    /// <summary>
    /// An effect threw: hand the error to the nearest error boundary above it. Returns false when there is
    /// none (or the boundary is itself failing), and the error goes on up as before.
    /// </summary>
    bool RouteError(int effect, Exception error)
    {
        for (var f = FrameAt(Nodes[effect].Parent); f != null; f = f.Next)
        {
            if (f.Key == ContextFrame.ErrorKey && Unsafe.As<IErrorSink>(f.Value).Report(error))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The owner new nodes would belong to now, as a handle that knows when it is gone; default when none.</summary>
    internal Owner CurrentOwnerHandle => CurrentOwner == 0 ? default : new Owner(CurrentOwner, Nodes[CurrentOwner].Gen);

    /// <summary>
    /// Run code that <paramref name="owner"/> made but the frame loop calls (a timer, a frame callback) as if
    /// inside it: what it makes belongs to the owner, context reads see the owner's, nothing is tracked, and an
    /// error goes to the nearest error boundary above the owner, or on up as before when there is none.
    /// </summary>
    internal void RunAs<TArg>(Owner owner, Action<TArg> action, TArg arg)
    {
        var (pl, po) = (Listener, CurrentOwner);
        Listener = 0;
        CurrentOwner = owner.Id;
        try { action(arg); }
        catch (Exception error)
        {
            Listener = pl; CurrentOwner = po;
            if (IsLive(owner.Id, owner.Gen) && RouteErrorFrom(owner.Id, error))
            {
                return;
            }

            throw;
        }
        Listener = pl;
        CurrentOwner = po;
    }

    /// <summary>As <see cref="RouteError"/>, for code run under <paramref name="node"/>: the nearest boundary at or above it.</summary>
    bool RouteErrorFrom(int node, Exception error)
    {
        for (var f = FrameAt(node); f != null; f = f.Next)
        {
            if (f.Key == ContextFrame.ErrorKey && Unsafe.As<IErrorSink>(f.Value).Report(error))
            {
                return true;
            }
        }

        return false;
    }

    /// <param name="apply">Only for a binding to an object (<paramref name="target"/>); it goes in the side table.</param>
    internal Effect CreateEffect(ComputeOps ops, object fn, object? target, object? apply, int slot = 0, int aux = 0)
    {
        int id = AllocNode(NodeKind.Effect, CurrentOwner);
        ref var n = ref Nodes[id];
        n.Ops = ops; n.Fn = fn; n.Target = target;
        if (apply != null)
        {
            _applies[id] = apply;
            n.Side |= SideTables.Apply;
        }
        n.Slot = slot; n.Aux = aux;
        int gen = n.Gen;
        Update(id);
        return new Effect(id, gen);
    }

    internal Memo<T> CreateMemo<T>(Func<T> fn, IEqualityComparer<T>? eq)
    {
        int id = AllocNode(NodeKind.Memo, CurrentOwner);
        int slot = Store<T>().Alloc();
        ref var n = ref Nodes[id];
        n.Ops = MemoOps<T>.Instance; n.Fn = fn; n.Target = eq;
        n.Slot = slot;
        n.State = State.Dirty;   // computed on first read
        return new Memo<T>(id, n.Gen);
    }

    internal int CreateKeyedSource(IKeyedSource owner)
    {
        int id = AllocNode(NodeKind.Source, parent: 0);
        Nodes[id].Target = owner;
        return id;
    }

    internal T RunWithOwner<T>(Owner owner, Func<T> fn)
    {
        var (pl, po) = (Listener, CurrentOwner);
        Listener = 0;
        CurrentOwner = owner.Id;
        try { return fn(); }
        finally { Listener = pl; CurrentOwner = po; }
    }

    internal TResult RunWithOwner<TState, TResult>(Owner owner, TState state, Func<TState, TResult> fn)
    {
        var (pl, po) = (Listener, CurrentOwner);
        Listener = 0;
        CurrentOwner = owner.Id;
        try { return fn(state); }
        finally { Listener = pl; CurrentOwner = po; }
    }

    internal ValueStore<T> Store<T>()
    {
        int key = TypeKey<T>.Id;
        if (key >= _stores.Length)
        {
            Array.Resize(ref _stores, Math.Max(key + 1, _stores.Length * 2));
        }

        var s = _stores[key];
        if (s == null)
        {
            _stores[key] = s = new ValueStore<T>();
        }

        return Unsafe.As<ValueStore<T>>(s);
    }

    internal T ReadMemo<T>(int id, int gen, bool track)
    {
        if (!IsLive(id, gen))
        {
            throw new ObjectDisposedException(nameof(Memo<T>));
        }

        if (Nodes[id].State != State.Clean)
        {
            UpdateIfNecessary(id);
        }

        if (track && Listener != 0)
        {
            Track(id);
        }

        return Store<T>().Values[Nodes[id].Slot];
    }

    // ------------------------------------------------------------------------------ cleanups

    internal void AddCleanup(int owner, Action fn) => AddCleanup(owner, fn, null);

    internal void AddCleanup(int owner, Delegate fn, object? state)
    {
        int c;
        if (_freeCleanup != 0)
        {
            c = _freeCleanup;
            _freeCleanup = _cleanupNext[c];
        }
        else
        {
            if (_cleanupCount == _cleanupFn.Length)
            {
                Array.Resize(ref _cleanupFn, _cleanupCount * 2);
                Array.Resize(ref _cleanupState, _cleanupCount * 2);
                Array.Resize(ref _cleanupNext, _cleanupCount * 2);
            }
            c = _cleanupCount++;
        }
        _cleanupFn[c] = fn;
        _cleanupState[c] = state;
        ref var o = ref Nodes[owner];
        _cleanupNext[c] = (o.Side & SideTables.Cleanups) != 0 ? _cleanupHeads[owner] : 0;   // push front: run newest first
        _cleanupHeads[owner] = c;
        o.Side |= SideTables.Cleanups;
        LiveCleanups++;
    }

    // ------------------------------------------------------------------------------ tracking

    /// <summary>Subscribe the running computation to a signal, giving the signal a graph record if it has none.</summary>
    internal void TrackSource(object signal, ref int node, ref int gen)
    {
        if (!IsLive(node, gen))
        {
            node = AllocNode(NodeKind.Source, parent: 0);
            gen = Nodes[node].Gen;
            Nodes[node].Fn = signal;   // for tools: the source's value and name
        }
        Track(node);
    }

    /// <summary>
    /// Record that <see cref="Listener"/> read <paramref name="dep"/>. While a computation runs its
    /// DepsTail is a cursor over last run's dependency list: a read that matches the next link just
    /// advances the cursor; anything else splices in a new link at the cursor. Links left after the
    /// cursor when the run ends are dependencies that were not read this time (see EndTracking).
    /// </summary>
    internal void Track(int dep)
    {
        int sub = Listener;
        int prev = Nodes[sub].DepsTail;
        if (prev != 0 && Links[prev].Dep == dep)
        {
            return;            // same as the last read
        }

        int next = prev != 0 ? Links[prev].NextDep : Nodes[sub].DepsHead;
        if (next != 0 && Links[next].Dep == dep)                    // same as last run: reuse
        {
            Nodes[sub].DepsTail = next;
            return;
        }

        int l = AllocLink();
        ref var link = ref Links[l];
        link.Dep = dep;
        link.Sub = sub;
        link.PrevDep = prev;
        link.NextDep = next;
        if (prev != 0)
        {
            Links[prev].NextDep = l;
        }
        else
        {
            Nodes[sub].DepsHead = l;
        }

        if (next != 0)
        {
            Links[next].PrevDep = l;
        }

        Nodes[sub].DepsTail = l;

        int tail = Nodes[dep].SubsTail;
        link.PrevSub = tail;
        link.NextSub = 0;
        if (tail != 0)
        {
            Links[tail].NextSub = l;
        }
        else
        {
            Nodes[dep].SubsHead = l;
        }

        Nodes[dep].SubsTail = l;
    }

    int AllocLink()
    {
        int l;
        if (_freeLink != 0)
        {
            l = _freeLink;
            _freeLink = Links[l].NextDep;
        }
        else
        {
            if (_linkCount == Links.Length)
            {
                Array.Resize(ref Links, _linkCount + _linkCount / 2);
            }

            l = _linkCount++;
        }
        LiveLinks++;
        return l;
    }

    void FreeLink(int l)
    {
        Links[l] = default;
        Links[l].NextDep = _freeLink;
        _freeLink = l;
        LiveLinks--;
    }

    /// <summary>Remove a link from its dependency's subscriber list; release a source nobody observes any more.</summary>
    void DetachFromDep(int l)
    {
        ref var link = ref Links[l];
        int dep = link.Dep;
        if (link.PrevSub != 0)
        {
            Links[link.PrevSub].NextSub = link.NextSub;
        }
        else
        {
            Nodes[dep].SubsHead = link.NextSub;
        }

        if (link.NextSub != 0)
        {
            Links[link.NextSub].PrevSub = link.PrevSub;
        }
        else
        {
            Nodes[dep].SubsTail = link.PrevSub;
        }

        if (Nodes[dep].SubsHead == 0 && Nodes[dep].Kind == NodeKind.Source)
        {
            (Nodes[dep].Target as IKeyedSource)?.Release(Nodes[dep].Slot);
            FreeNode(dep);
        }
    }

    /// <summary>Remove a link from its subscriber's dependency list.</summary>
    void DetachFromSub(int l)
    {
        ref var link = ref Links[l];
        int sub = link.Sub;
        if (link.PrevDep != 0)
        {
            Links[link.PrevDep].NextDep = link.NextDep;
        }
        else
        {
            Nodes[sub].DepsHead = link.NextDep;
        }

        if (link.NextDep != 0)
        {
            Links[link.NextDep].PrevDep = link.PrevDep;
        }

        if (Nodes[sub].DepsTail == l)
        {
            Nodes[sub].DepsTail = link.PrevDep;
        }
    }

    /// <summary>Drop the dependencies a run did not read again (everything after the cursor).</summary>
    void EndTracking(int c)
    {
        int tail = Nodes[c].DepsTail;
        int l = tail != 0 ? Links[tail].NextDep : Nodes[c].DepsHead;
        if (l == 0)
        {
            return;
        }

        if (tail != 0)
        {
            Links[tail].NextDep = 0;
        }
        else
        {
            Nodes[c].DepsHead = 0;
        }

        while (l != 0)
        {
            int next = Links[l].NextDep;
            DetachFromDep(l);
            FreeLink(l);
            l = next;
        }
    }

    // ------------------------------------------------------------------------------ propagation

    internal void MarkSubscribers(int dep, State state)
    {
        for (int l = Nodes[dep].SubsHead; l != 0; l = Links[l].NextSub)
        {
            Stale(Links[l].Sub, state);
        }
    }

    void Stale(int c, State s)
    {
        ref var n = ref Nodes[c];
        if (n.State >= s)
        {
            return;
        }

        if (n.State == State.Clean && n.Kind == NodeKind.Effect)
        {
            Enqueue(c, n.Gen);
        }

        n.State = s;
        if (n.Kind == NodeKind.Memo)
        {
            MarkSubscribers(c, State.Check);
        }
    }

    void Enqueue(int id, int gen)
    {
        if (_queueCount == _queue.Length)
        {
            Array.Resize(ref _queue, _queueCount * 2);
        }

        _queue[_queueCount++] = (id, gen);
    }

    internal void FlushIfIdle()
    {
        if (BatchDepth == 0 && !_flushing)
        {
            Flush();
        }
    }

    internal void Flush()
    {
        if (_flushing)
        {
            return;
        }

        _flushing = true;
        try
        {
            while (_queueCount > 0)
            {
                (_queue, _running) = (_running, _queue);
                int count = _queueCount;
                _queueCount = 0;
                for (int i = 0; i < count; i++)
                {
                    RunTop(_running[i].Id, _running[i].Gen);
                }
            }
        }
        finally { _flushing = false; }
    }

    /// <summary>Update stale owners top-down so a parent that will dispose this effect runs first.</summary>
    void RunTop(int id, int gen)
    {
        if (!IsLive(id, gen) || Nodes[id].State == State.Clean)
        {
            return;
        }

        int baseCount = _ancestorCount;
        for (int n = id; n != 0; n = Nodes[n].Parent)
        {
            var k = Nodes[n].Kind;
            if ((k == NodeKind.Effect || k == NodeKind.Memo) && Nodes[n].State != State.Clean)
            {
                if (_ancestorCount == _ancestors.Length)
                {
                    Array.Resize(ref _ancestors, _ancestorCount * 2);
                }

                _ancestors[_ancestorCount++] = (n, Nodes[n].Gen);
            }
        }
        for (int i = _ancestorCount - 1; i >= baseCount; i--)
        {
            var (c, g) = _ancestors[i];
            if (IsLive(c, g))
            {
                UpdateIfNecessary(c);
            }
        }
        _ancestorCount = baseCount;
    }

    internal void UpdateIfNecessary(int c)
    {
        if (Nodes[c].State == State.Check)
        {
            for (int l = Nodes[c].DepsHead; l != 0; l = Links[l].NextDep)
            {
                int d = Links[l].Dep;
                if (Nodes[d].Kind != NodeKind.Memo)
                {
                    continue;
                }

                UpdateIfNecessary(d);
                if (Nodes[c].State == State.Dirty)
                {
                    break;
                }
            }
        }
        if (Nodes[c].State == State.Dirty)
        {
            Update(c);
        }
        else
        {
            Nodes[c].State = State.Clean;
        }
    }

    void Update(int c)
    {
        int gen = Nodes[c].Gen;
        if (Records)
        {
            NotesNow.Ran(c, gen);
        }

        CleanupOwned(c);
        int pl = Listener, po = CurrentOwner;
        Listener = c;
        CurrentOwner = c;
        Nodes[c].DepsTail = 0;
        bool changed;
        try
        {
            changed = Nodes[c].Ops!.Execute(this, c);
        }
        catch (Exception error)
        {
            Listener = pl; CurrentOwner = po;
            if (IsLive(c, gen))
            {
                // Keep every dependency (old and new) so a later change can retry the computation.
                int t = Nodes[c].DepsTail != 0 ? Nodes[c].DepsTail : Nodes[c].DepsHead;
                while (t != 0 && Links[t].NextDep != 0)
                {
                    t = Links[t].NextDep;
                }

                Nodes[c].DepsTail = t;
                Nodes[c].State = State.Clean;
                // An effect under an error boundary hands it the error; a memo's error goes to whoever read it.
                if (Nodes[c].Kind == NodeKind.Effect && RouteError(c, error))
                {
                    return;
                }
            }
            throw;
        }
        Listener = pl;
        CurrentOwner = po;
        if (!IsLive(c, gen))
        {
            return;   // disposed itself while running
        }

        EndTracking(c);
        Nodes[c].State = State.Clean;
        if (changed)
        {
            for (int l = Nodes[c].SubsHead; l != 0; l = Links[l].NextSub)
            {
                Nodes[Links[l].Sub].State = State.Dirty;
            }
        }
    }

    // ------------------------------------------------------------------------------ disposal

    internal void Dispose(int id, int gen)
    {
        if (IsLive(id, gen))
        {
            DisposeNode(id, detach: true);
        }
    }

    /// <summary>Dispose everything an owner owns (newest first), then run its cleanups (newest first).</summary>
    void CleanupOwned(int o)
    {
        int child = Nodes[o].FirstChild;
        if (child != 0)
        {
            // Detach every child first, so a cleanup that disposes a sibling cannot touch a list
            // that is being torn down.
            Nodes[o].FirstChild = 0;
            int baseCount = _disposeCount;
            while (child != 0)
            {
                ref var cn = ref Nodes[child];
                int next = cn.NextSibling;
                cn.Parent = 0; cn.PrevSibling = 0; cn.NextSibling = 0;
                if (_disposeCount == _dispose.Length)
                {
                    Array.Resize(ref _dispose, _disposeCount * 2);
                }

                _dispose[_disposeCount++] = (child, cn.Gen);
                child = next;
            }
            for (int i = baseCount; i < _disposeCount; i++)
            {
                var (id, gen) = _dispose[i];
                if (IsLive(id, gen))
                {
                    DisposeNode(id, detach: false);
                }
            }
            _disposeCount = baseCount;
        }
        if ((Nodes[o].Side & SideTables.Cleanups) == 0)
        {
            return;
        }

        Nodes[o].Side &= ~SideTables.Cleanups;
        _cleanupHeads.Remove(o, out int c);
        while (c != 0)
        {
            var fn = _cleanupFn[c]!;
            var state = _cleanupState[c];
            int next = _cleanupNext[c];
            _cleanupFn[c] = null;
            _cleanupState[c] = null;
            _cleanupNext[c] = _freeCleanup;
            _freeCleanup = c;
            LiveCleanups--;
            if (state is null)
            {
                ((Action)fn)();
            }
            else
            {
                ((Action<object>)fn)(state);
            }

            c = next;
        }
    }

    void DisposeNode(int id, bool detach)
    {
        if (Nodes[id].Kind == NodeKind.Free)
        {
            return;
        }

        CleanupOwned(id);

        // As a subscriber: leave every source it read.
        for (int l = Nodes[id].DepsHead; l != 0;)
        {
            int next = Links[l].NextDep;
            DetachFromDep(l);
            FreeLink(l);
            l = next;
        }
        // As a source (a memo something still reads): those readers simply stop depending on it.
        for (int l = Nodes[id].SubsHead; l != 0;)
        {
            int next = Links[l].NextSub;
            DetachFromSub(l);
            FreeLink(l);
            l = next;
        }

        if (detach)
        {
            ref var n = ref Nodes[id];
            if (n.PrevSibling != 0)
            {
                Nodes[n.PrevSibling].NextSibling = n.NextSibling;
            }
            else if (n.Parent != 0)
            {
                Nodes[n.Parent].FirstChild = n.NextSibling;
            }

            if (n.NextSibling != 0)
            {
                Nodes[n.NextSibling].PrevSibling = n.PrevSibling;
            }
        }
        Nodes[id].Ops?.Release(this, id);
        FreeNode(id);
    }
}
