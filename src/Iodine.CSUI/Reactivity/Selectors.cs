using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>
/// Tells which key is selected, subscribing each reader to its own key alone, as Solid's <c>createSelector</c> does.
/// </summary>
/// <typeparam name="TKey">The type of the keys.</typeparam>
/// <remarks>
/// Changing the selection runs again only the computations that read the old key and the new one, instead of every
/// row's. Each observed key is one graph record, with no object per key, released with its last observer. Made outside
/// every owner, as one kept in an app's field is, it starts following its source at its first read in a window and stops
/// when that window goes (see <see cref="LateStart"/>).
/// </remarks>
public sealed class Selector<TKey> : IKeyedSource where TKey : notnull
{
    readonly KeyedNodes<TKey> _keys = new();
    static readonly EqualityComparer<TKey> Eq = EqualityComparer<TKey>.Default;
    readonly LateStart _start;
    TKey _current = default!;
    bool _has;
    SelectorColorBinding<TKey>? _lastColorBinding;

    /// <summary>Initializes a new instance of the <see cref="Selector{TKey}"/> class.</summary>
    /// <param name="source">Gives the selected key; the selector follows it as it changes.</param>
    public Selector(Func<TKey> source) => _start = new LateStart(() => Reactive.Bind(this, source, static (s, v) => s.Select(v)));

    /// <summary>Initializes a new instance of the <see cref="Selector{TKey}"/> class.</summary>
    /// <param name="source">The signal holding the selected key.</param>
    public Selector(Signal<TKey> source) => _start = new LateStart(() => Reactive.Bind(this, source, static (s, v) => s.Select(v)));

    internal SelectorColorBinding<TKey> ColorBinding(Rgba selected, Rgba otherwise)
    {
        var last = _lastColorBinding;
        if (last is not null && last.Selected == selected && last.Otherwise == otherwise)
        {
            return last;
        }

        return _lastColorBinding = new SelectorColorBinding<TKey>(this, selected, otherwise);
    }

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

    /// <summary>
    /// Returns whether <paramref name="key"/> is the selected key, subscribing the running computation to that key
    /// alone.
    /// </summary>
    /// <param name="key">The key to test.</param>
    /// <returns><see langword="true"/> if <paramref name="key"/> is selected; otherwise,
    /// <see langword="false"/>.</returns>
    public bool IsSelected(TKey key)
    {
        _start.Ensure();
        _keys.Track(this, key);
        return _has && Eq.Equals(key, _current);
    }

    void IKeyedSource.Release(int slot) => _keys.Release(slot);
}

/// <summary>
/// Tells which keys are in a set, subscribing each reader to its own key alone, as <see cref="Selector{TKey}"/> does
/// for one key.
/// </summary>
/// <typeparam name="TKey">The type of the keys.</typeparam>
/// <remarks>
/// A change to the set runs again only the computations for the keys that came into it or left it. For a toggle group,
/// whose pressed values are a set, pressing one restyles the toggles that changed, not every toggle.
/// Made outside every owner, it starts following its source at its first read in a window and stops when that window
/// goes (see <see cref="LateStart"/>).
/// </remarks>
public sealed class SetSelector<TKey> : IKeyedSource where TKey : notnull
{
    readonly KeyedNodes<TKey> _keys = new();
    static readonly EqualityComparer<TKey> Eq = EqualityComparer<TKey>.Default;
    readonly LateStart _start;
    ImmutableArray<TKey> _current = ImmutableArray<TKey>.Empty;

    /// <summary>Initializes a new instance of the <see cref="SetSelector{TKey}"/> class.</summary>
    /// <param name="source">Gives the set; the selector follows it as it changes. A default array counts as
    /// empty.</param>
    public SetSelector(Func<ImmutableArray<TKey>> source) => _start = new LateStart(() => Reactive.Bind(this, source, static (s, v) => s.Select(v)));

    /// <summary>Initializes a new instance of the <see cref="SetSelector{TKey}"/> class.</summary>
    /// <param name="source">The signal holding the set. A default array counts as empty.</param>
    public SetSelector(Signal<ImmutableArray<TKey>> source) => _start = new LateStart(() => Reactive.Bind(this, source, static (s, v) => s.Select(v)));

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

    /// <summary>
    /// Returns whether the set holds <paramref name="key"/>, subscribing the running computation to that key alone.
    /// </summary>
    /// <param name="key">The key to test.</param>
    /// <returns><see langword="true"/> if the set holds <paramref name="key"/>; otherwise,
    /// <see langword="false"/>.</returns>
    public bool Contains(TKey key)
    {
        _start.Ensure();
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

/// <summary>Open-addressed native-memory hash table for integer-keyed reactive sources.</summary>
internal sealed class IntKeyedTable
{
    struct Slot
    {
        public int Key;
        public int Node;
        public int NextFree;
        public byte Live;
    }

    readonly NativeBuffer<Slot> _slots = new();
    readonly NativeBuffer<int> _buckets = new();
    int _slotCount, _freeSlot = -1, _live, _usedBuckets;

    public long ReservedBytes =>
        (long)_slots.Length * Unsafe.SizeOf<Slot>() + (long)_buckets.Length * sizeof(int);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static uint Mix(int key)
    {
        uint x = (uint)key;
        x ^= x >> 16;
        x *= 0x7feb352du;
        x ^= x >> 15;
        x *= 0x846ca68bu;
        x ^= x >> 16;
        return x;
    }

    public bool TryGetNode(int key, out int node)
    {
        int len = _buckets.Length;
        if (len == 0)
        {
            node = 0;
            return false;
        }

        int mask = len - 1;
        int idx = (int)(Mix(key) & (uint)mask);
        while (true)
        {
            int entry = _buckets[idx];
            if (entry == 0)
            {
                node = 0;
                return false;
            }

            if (entry > 0)
            {
                ref readonly var s = ref _slots[entry - 1];
                if (s.Key == key)
                {
                    node = s.Node;
                    return true;
                }
            }

            idx = (idx + 1) & mask;
        }
    }

    public int Add(int key, int node)
    {
        if (_buckets.Length == 0 || (_usedBuckets + 1) * 4 >= _buckets.Length * 3)
        {
            int nextBuckets = _buckets.Length == 0 ? 32 : (_live * 2 >= _buckets.Length ? _buckets.Length * 2 : _buckets.Length);
            Rehash(nextBuckets);
        }

        int slot = _freeSlot;
        if (slot >= 0)
        {
            _freeSlot = _slots[slot].NextFree;
        }
        else
        {
            if (_slotCount == _slots.Length)
            {
                _slots.Resize(Math.Max(16, _slots.Length * 2));
            }

            slot = _slotCount++;
        }

        _slots[slot] = new Slot { Key = key, Node = node, NextFree = -1, Live = 1 };
        InsertBucket(key, slot);
        _live++;
        return slot;
    }

    public void Release(int slot)
    {
        ref var s = ref _slots[slot];
        int key = s.Key;
        s.Live = 0;
        s.Node = 0;
        if (--_live == 0)
        {
            _slotCount = 0;
            _freeSlot = -1;
            _usedBuckets = 0;
            _buckets.Clear();
            return;
        }

        RemoveBucket(key, slot);
        s.NextFree = _freeSlot;
        _freeSlot = slot;
    }

    public void TrimExcess()
    {
        if (_live == 0)
        {
            _slotCount = 0;
            _freeSlot = -1;
            _usedBuckets = 0;
            _slots.Resize(0);
            _buckets.Resize(0);
            return;
        }

        int top = _slotCount;
        while (top > 0 && _slots[top - 1].Live == 0)
        {
            top--;
        }

        _freeSlot = -1;
        for (int i = top - 1; i >= 0; i--)
        {
            if (_slots[i].Live == 0)
            {
                _slots[i].NextFree = _freeSlot;
                _freeSlot = i;
            }
        }

        _slotCount = top;
        if (top < _slots.Length)
        {
            _slots.Resize(top);
        }

        int targetBuckets = 32;
        while (targetBuckets < _live * 2)
        {
            targetBuckets <<= 1;
        }

        if (targetBuckets < _buckets.Length || _usedBuckets > _live)
        {
            Rehash(targetBuckets);
        }
    }

    void InsertBucket(int key, int slot)
    {
        int mask = _buckets.Length - 1;
        int idx = (int)(Mix(key) & (uint)mask);
        int firstTombstone = -1;
        while (true)
        {
            int entry = _buckets[idx];
            if (entry == 0)
            {
                if (firstTombstone >= 0)
                {
                    _buckets[firstTombstone] = slot + 1;
                }
                else
                {
                    _buckets[idx] = slot + 1;
                    _usedBuckets++;
                }

                return;
            }

            if (entry < 0 && firstTombstone < 0)
            {
                firstTombstone = idx;
            }

            idx = (idx + 1) & mask;
        }
    }

    void RemoveBucket(int key, int slot)
    {
        int mask = _buckets.Length - 1;
        int idx = (int)(Mix(key) & (uint)mask);
        int target = slot + 1;
        while (true)
        {
            int entry = _buckets[idx];
            if (entry == target)
            {
                _buckets[idx] = -1;
                return;
            }

            if (entry == 0)
            {
                return;
            }

            idx = (idx + 1) & mask;
        }
    }

    void Rehash(int newSize)
    {
        _buckets.Resize(newSize);
        _buckets.Clear();
        _usedBuckets = 0;
        for (int i = 0; i < _slotCount; i++)
        {
            if (_slots[i].Live != 0)
            {
                InsertBucket(_slots[i].Key, i);
            }
        }
    }
}

/// <summary>
/// The graph records of a keyed source, one per observed key. A key's graph node keeps the key's slot here (in its
/// Slot), so releasing a node finds its key without a second dictionary. Freed slots chain through a free list.
/// </summary>
internal sealed class KeyedNodes<TKey> : ITrimmable where TKey : notnull
{
    readonly IntKeyedTable? _intTable = typeof(TKey) == typeof(int) ? new IntKeyedTable() : null;
    readonly Dictionary<TKey, int>? _nodes = typeof(TKey) == typeof(int) ? null : new();
    TKey[] _keys = [];
    int[] _nextFree = [];
    int _slots, _freeSlot = -1;
    bool _kept;

    public long ReservedBytes => _intTable is not null
        ? _intTable.ReservedBytes
        : (long)_keys.Length * (Unsafe.SizeOf<TKey>() + sizeof(int)) + (long)_nodes!.EnsureCapacity(0) * (Unsafe.SizeOf<TKey>() + 4 * sizeof(int));

    /// <summary>Give back the key slots above the highest one in use, and the map's spare room.</summary>
    public void TrimExcess()
    {
        if (_intTable is not null)
        {
            _intTable.TrimExcess();
            return;
        }

        var free = new bool[_slots];
        for (int f = _freeSlot; f >= 0; f = _nextFree[f])
        {
            free[f] = true;
        }

        int top = _slots;
        while (top > 0 && free[top - 1])
        {
            top--;
        }

        _freeSlot = -1;
        for (int f = top - 1; f >= 0; f--)
        {
            if (free[f])
            {
                _nextFree[f] = _freeSlot;
                _freeSlot = f;
            }
        }

        _slots = top;
        if (top < _keys.Length)
        {
            Array.Resize(ref _keys, top);
            Array.Resize(ref _nextFree, top);
        }

        _nodes!.TrimExcess();
    }

    /// <summary>Subscribe the running computation to <paramref name="key"/>, if one is running.</summary>
    public void Track(IKeyedSource owner, TKey key)
    {
        var g = Graph.Current;
        if (g.Listener == 0)
        {
            return;
        }

        if (_intTable is not null)
        {
            int intKey = Unsafe.As<TKey, int>(ref key);
            if (!_intTable.TryGetNode(intKey, out int intNode))
            {
                if (!_kept)
                {
                    _kept = true;
                    g.Keep(this);
                }

                intNode = g.CreateKeyedSource(owner);
                int slot = _intTable.Add(intKey, intNode);
                g.Nodes[intNode].Slot = slot;
            }

            g.Track(intNode);
            return;
        }

        var nodes = _nodes!;
        if (!nodes.TryGetValue(key, out var node))
        {
            node = g.CreateKeyedSource(owner);
            nodes[key] = node;
            int slot = _freeSlot;
            if (slot >= 0)
            {
                _freeSlot = _nextFree[slot];
            }
            else
            {
                if (_slots == _keys.Length)
                {
                    if (!_kept)
                    {
                        _kept = true;
                        g.Keep(this);
                    }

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
        if (_intTable is not null)
        {
            if (_intTable.TryGetNode(Unsafe.As<TKey, int>(ref key), out int intNode))
            {
                Graph.Current.MarkSubscribers(intNode, State.Dirty);
            }

            return;
        }

        if (_nodes!.TryGetValue(key, out var node))
        {
            Graph.Current.MarkSubscribers(node, State.Dirty);
        }
    }

    public void Release(int slot)
    {
        if (_intTable is not null)
        {
            _intTable.Release(slot);
            return;
        }

        _nodes!.Remove(_keys[slot]);
        _keys[slot] = default!;
        _nextFree[slot] = _freeSlot;
        _freeSlot = slot;
    }
}
