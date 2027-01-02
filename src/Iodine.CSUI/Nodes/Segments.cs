using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>A run of children that is rebuilt as a unit (a For list or a Show branch).</summary>
internal abstract class Segment
{
    /// <summary>
    /// The segment's nodes, as slot and generation. They live in the parent's store, so the list keeps no
    /// store reference per row: half the bytes of a list of handles.
    /// </summary>
    public List<(int Id, int Gen)> Nodes = new();

    /// <summary>Gets the segment's current nodes without exposing the backing container.</summary>
    public virtual ReadOnlySpan<(int Id, int Gen)> NodeSpan => CollectionsMarshal.AsSpan(Nodes);
}

/// <summary>The order of a node's children when some of them come from segments.</summary>
internal sealed class ChildPlan
{
    public readonly List<(int Static, Segment? Segment)> Entries = new();
}

/// <summary>The thread's list-diff buffers of every item type, so a trim can let them all go.</summary>
internal static class ForScratch
{
    [ThreadStatic] static List<IDroppable>? t_made;

    internal interface IDroppable
    {
        void Drop();
        bool DropIfLargerThan(int maxCapacity);
    }

    internal static void Made(IDroppable s) => (t_made ??= new()).Add(s);

    /// <summary>Forget every spare buffer on this thread; the next list diff of each type makes a new one.</summary>
    internal static void TrimAll()
    {
        if (t_made == null)
        {
            return;
        }

        foreach (var s in t_made)
        {
            s.Drop();
        }

        t_made = null;
    }

    /// <summary>Forget spare buffers whose capacity exceeds <paramref name="maxCapacity"/> items.</summary>
    internal static void TrimLarge(int maxCapacity)
    {
        if (t_made == null)
        {
            return;
        }

        for (int i = t_made.Count - 1; i >= 0; i--)
        {
            if (t_made[i].DropIfLargerThan(maxCapacity))
            {
                t_made.RemoveAt(i);
            }
        }
    }
}

/// <summary>
/// Scratch space for keyed-list diffs: one set per thread and item type, shared by every list of that
/// type. A diff rents it and gives it back, so a thread keeps one set however many lists it shows, and a
/// new window's first reorder finds it already grown.
/// </summary>
internal sealed class ForScratch<T> : ForScratch.IDroppable where T : notnull
{
    [ThreadStatic] static ForScratch<T>? t_spare;

    public void Drop()
    {
        if (t_spare == this)
        {
            t_spare = null;
        }
    }

    public bool DropIfLargerThan(int maxCapacity)
    {
        if (t_spare != this)
        {
            return false;
        }

        if (Items.Capacity > maxCapacity || Chain.Length > maxCapacity)
        {
            t_spare = null;
            return true;
        }

        return false;
    }

    public readonly List<T> Items = new();
    public readonly List<Owner> Owners = new();
    public readonly List<(int Id, int Gen)> Nodes = new();
    public readonly List<(int Id, int Gen)> Dropped = new();
    public readonly List<Owner> DroppedOwners = new();
    public readonly List<Owner> Made = new();
    public readonly List<(int Id, int Gen)> MadeNodes = new();
    public readonly Dictionary<T, int> Head = new(EqualityComparer<T>.Default);
    public int[] Chain = [];
    public bool[] Used = [];

    public static ForScratch<T> Rent()
    {
        var s = t_spare;
        if (s == null)
        {
            ForScratch.Made(s = new ForScratch<T>());
        }

        t_spare = null;
        return s;
    }

    public static void Return(ForScratch<T> s)
    {
        s.Items.Clear();
        s.Owners.Clear();
        s.Nodes.Clear();
        s.Dropped.Clear();
        s.DroppedOwners.Clear();
        s.Made.Clear();
        s.MadeNodes.Clear();
        s.Head.Clear();
        t_spare = s;
    }
}

/// <summary>
/// Keyed list rendering (Solid's <c>&lt;For&gt;</c> / <c>mapArray</c>): one owner per item, created once
/// per item and moved or disposed as the list changes. A diff works in the thread's shared
/// <see cref="ForScratch{T}"/> and copies the result back, so a list keeps only its current items, and
/// reordering or removing rows allocates nothing once that scratch has grown.
/// The segment owns the nodes its map function returns: a removed item's subtree is freed.
/// </summary>
internal sealed class ForSegment<T> : Segment where T : notnull
{
    readonly UiStore _store;
    readonly int _parent;
    readonly Func<T, Node> _map;
    static readonly EqualityComparer<T> Eq = EqualityComparer<T>.Default;

    readonly List<T> _items = new();
    readonly NativeBuffer<(int Id, int Gen)> _rowNodes = new();
    readonly NativeBuffer<Owner> _owners = new();
    int _count;
    bool _gone;

    public override ReadOnlySpan<(int Id, int Gen)> NodeSpan => _rowNodes.AsSpan(0, _count);

    public ForSegment(Node parent, Func<T, Node> map)
    {
        _store = parent.Store;
        _parent = parent.Id;
        _map = map;
    }

    /// <summary>Start tracking once the segment is attached to its parent.</summary>
    public void Start(Func<IReadOnlyList<T>> each)
    {
        Reactive.OnCleanupInTurn(this, static s => ((ForSegment<T>)s).DisposeAll());
        Reactive.Bind(this, each, static (seg, list) => seg.ReconcileUntracked(list));
    }

    public void Start(Signal<IReadOnlyList<T>> each)
    {
        Reactive.OnCleanupInTurn(this, static s => ((ForSegment<T>)s).DisposeAll());
        Reactive.Bind(this, each, static (seg, list) => seg.ReconcileUntracked(list));
    }

    void ReconcileUntracked(IReadOnlyList<T> list) =>
        Reactive.Untrack((this, list), static s => s.Item1.Reconcile(s.Item2));

    /// <summary>Teardown, the last row first: the parent is going away and frees its subtree, rows included, but for those not in it yet.</summary>
    void DisposeAll()
    {
        _gone = true;
        var thrown = default(Thrown);
        for (int i = _count - 1; i >= 0; i--)
        {
            var (id, gen) = _rowNodes[i];
            _store.Discard(_owners[i], new Node(_store, id, gen), ref thrown);
        }

        _count = 0;
        _items.Clear();
        _owners.Dispose();
        _rowNodes.Dispose();
        thrown.Throw();
    }

    /// <summary>Rows that left the list go: their owners, and then, where the list is still there, its children are arranged again and their nodes freed.</summary>
    void Drop(ForScratch<T> s)
    {
        var (store, thrown) = (_store, default(Thrown));
        for (int i = s.DroppedOwners.Count - 1; i >= 0; i--)
        {
            s.DroppedOwners[i].DisposeInto(ref thrown);
        }

        if (!_gone)
        {
            store.RebuildChildren(_parent);
        }

        foreach (var (id, gen) in s.Dropped)
        {
            if (!_gone || store.Tree.IsLive(id, gen))
            {
                store.FreeSubtree(id);
            }
        }

        thrown.Throw();
    }

    (Node, Owner) Create(T item)
    {
        var owner = _store.Graph.CreateBranch();
        var node = _store.Build(owner, (this, item), static s => s.Item1._map(s.Item2));
        _store.Share(node);
        return (node, owner);
    }

    /// <summary>A map threw part way through a pass, or closed what the list is in: undo the rows this pass made, which nothing else holds.</summary>
    void Undo(ReadOnlySpan<Owner> owners, ReadOnlySpan<(int Id, int Gen)> nodes, ref Thrown thrown)
    {
        var store = _store;
        for (int i = owners.Length - 1; i >= 0; i--)
        {
            var (id, gen) = nodes[i];
            store.Discard(owners[i], new Node(store, id, gen), ref thrown);
        }
    }

    void EnsureCapacity(int required)
    {
        if (required > _rowNodes.Length)
        {
            int cap = Math.Max(required, Math.Max(16, _rowNodes.Length * 2));
            _rowNodes.Resize(cap);
            _owners.Resize(cap);
        }
    }

    void Reconcile(IReadOnlyList<T> next)
    {
        var store = _store;
        int newLen = next.Count, oldLen = _count;
        if (newLen == 0)
        {
            if (oldLen == 0)
            {
                return;
            }

            if (store.FocusMinds(_parent))
            {
                for (int i = 0; i < oldLen && !_gone; i++)
                {
                    store.Removing(_rowNodes[i].Id, _rowNodes[0].Id);
                }

                if (_gone)
                {
                    return;
                }
            }

            var s = ForScratch<T>.Rent();
            try
            {
                s.Dropped.AddRange(_rowNodes.AsSpan(0, oldLen));
                s.DroppedOwners.AddRange(_owners.AsSpan(0, oldLen));
                _items.Clear();
                _count = 0;
                Drop(s);
            }
            finally { ForScratch<T>.Return(s); }
            return;
        }
        if (oldLen == 0)
        {
            _items.EnsureCapacity(newLen);
            EnsureCapacity(newLen);
            try
            {
                for (int i = 0; i < newLen; i++)
                {
                    var (n, o) = Create(next[i]);
                    if (_gone)
                    {
                        var late = default(Thrown);
                        Undo([o], [(n.Id, n.Gen)], ref late);
                        late.Throw();
                        return;
                    }

                    _items.Add(next[i]);
                    _rowNodes[_count] = (n.Id, n.Gen);
                    _owners[_count] = o;
                    _count++;
                }
            }
            catch (Exception error) when (!_gone)
            {
                var thrown = default(Thrown);
                thrown.Add(error);
                Undo(_owners.AsSpan(0, _count), _rowNodes.AsSpan(0, _count), ref thrown);
                _items.Clear();
                _count = 0;
                thrown.Throw();
            }

            store.RebuildChildren(_parent);
            return;
        }

        int start = 0, min = Math.Min(oldLen, newLen);
        while (start < min && Eq.Equals(_items[start], next[start]))
        {
            start++;
        }

        if (start == oldLen && start == newLen)
        {
            return;
        }

        int endOld = oldLen - 1, endNew = newLen - 1;
        while (endOld >= start && endNew >= start && Eq.Equals(_items[endOld], next[endNew])) { endOld--; endNew--; }

        var scratch = ForScratch<T>.Rent();
        try { Diff(store, next, scratch, start, endOld, endNew); }
        finally { ForScratch<T>.Return(scratch); }
    }

    void Diff(UiStore store, IReadOnlyList<T> next, ForScratch<T> s, int start, int endOld, int endNew)
    {
        int newLen = next.Count, oldLen = _count;
        var items = s.Items; var nodes = s.Nodes; var owners = s.Owners;
        items.EnsureCapacity(newLen); nodes.EnsureCapacity(newLen); owners.EnsureCapacity(newLen);
        for (int i = 0; i < start; i++) { items.Add(_items[i]); nodes.Add(_rowNodes[i]); owners.Add(_owners[i]); }

        int midOld = endOld - start + 1;
        var head = s.Head;
        if (midOld > 0)
        {
            head.EnsureCapacity(midOld);
            if (s.Chain.Length < midOld) { s.Chain = new int[Math.Max(midOld, s.Chain.Length * 2)]; s.Used = new bool[s.Chain.Length]; }
            Array.Clear(s.Used, 0, midOld);
            for (int i = endOld; i >= start; i--)
            {
                s.Chain[i - start] = head.TryGetValue(_items[i], out var h) ? h : -1;
                head[_items[i]] = i;
            }
        }
        var made = s.Made; var madeNodes = s.MadeNodes;
        try
        {
            for (int j = start; j <= endNew; j++)
            {
                var item = next[j];
                if (midOld > 0 && head.TryGetValue(item, out var i) && i >= 0)
                {
                    head[item] = s.Chain[i - start];
                    s.Used[i - start] = true;
                    items.Add(item); nodes.Add(_rowNodes[i]); owners.Add(_owners[i]);
                }
                else
                {
                    var (n, o) = Create(item);
                    items.Add(item); nodes.Add((n.Id, n.Gen)); owners.Add(o);
                    made.Add(o); madeNodes.Add((n.Id, n.Gen));
                    if (_gone)
                    {
                        var late = default(Thrown);
                        Undo(CollectionsMarshal.AsSpan(made), CollectionsMarshal.AsSpan(madeNodes), ref late);
                        late.Throw();
                        return;
                    }
                }
            }
        }
        catch (Exception error) when (!_gone || made.Count > 0)
        {
            var thrown = default(Thrown);
            thrown.Add(error);
            Undo(CollectionsMarshal.AsSpan(made), CollectionsMarshal.AsSpan(madeNodes), ref thrown);
            thrown.Throw();
        }
        if (midOld > 0 && store.FocusMinds(_parent))
        {
            for (int i = 0, first = 0; i < midOld && !_gone; i++)
            {
                if (s.Used[i])
                {
                    first = i + 1;
                }
                else
                {
                    store.Removing(_rowNodes[start + i].Id, _rowNodes[start + first].Id);
                }
            }

            if (_gone)
            {
                var late = default(Thrown);
                Undo(CollectionsMarshal.AsSpan(made), CollectionsMarshal.AsSpan(madeNodes), ref late);
                late.Throw();
                return;
            }
        }

        for (int i = 0; i < midOld; i++)
        {
            if (s.Used[i])
            {
                continue;
            }

            s.DroppedOwners.Add(_owners[start + i]);
            s.Dropped.Add(_rowNodes[start + i]);
        }
        for (int i = endOld + 1; i < oldLen; i++)
        {
            items.Add(_items[i]); nodes.Add(_rowNodes[i]); owners.Add(_owners[i]);
        }

        _items.Clear(); _items.EnsureCapacity(newLen); _items.AddRange(items);
        EnsureCapacity(newLen);
        CollectionsMarshal.AsSpan(owners).CopyTo(_owners.AsSpan(0, newLen));
        CollectionsMarshal.AsSpan(nodes).CopyTo(_rowNodes.AsSpan(0, newLen));
        _count = newLen;
        Drop(s);
    }
}

/// <summary>One child at a time, built under an owner of its own and freed when another takes its place.</summary>
internal abstract class BranchSegment(Node parent) : Segment
{
    Owner _branch;
    readonly UiStore _store = parent.Store;
    readonly int _parent = parent.Id;
    bool _gone;

    /// <summary>Has the child shown go with the node that holds it, while what was made before it is still there.</summary>
    protected void Own() =>
        Reactive.OnCleanupInTurn(this, static s =>
        {
            var segment = (BranchSegment)s;
            segment._gone = true;
            segment._branch.Dispose();
        });

    /// <summary>
    /// The old branch goes, then the new one is built, or none if <paramref name="build"/> is null. A builder that throws
    /// leaves nothing shown, and returns false; a cleanup in the old branch that does stops neither. What they threw is added
    /// to <paramref name="thrown"/>.
    /// </summary>
    protected bool Replace<TState>(TState state, Func<TState, Node>? build, ref Thrown thrown)
    {
        var store = _store;
        var old = Nodes.Count > 0 ? Nodes[0] : default;
        if (store.Tree.IsLive(old.Id, old.Gen))
        {
            store.Removing(old.Id);
        }

        _branch.DisposeInto(ref thrown);
        if (_gone)
        {
            return false;
        }

        Nodes.Clear();
        bool built = true;
        if (build != null)
        {
            try
            {
                var branch = store.Graph.CreateBranch();
                var node = store.Build(branch, state, build);
                if (_gone)
                {
                    store.Discard(branch, node, ref thrown);
                    return false;
                }

                _branch = branch;
                store.Share(node);
                Nodes.Add((node.Id, node.Gen));
            }
            catch (Exception error)
            {
                thrown.Add(error);
                built = false;
            }
        }

        if (!_gone)
        {
            store.RebuildChildren(_parent);
        }

        if (store.Tree.IsLive(old.Id, old.Gen))
        {
            store.FreeSubtree(old.Id);
        }

        return built;
    }
}

/// <summary>The branch of a condition: one child while it holds, and another or none while it doesn't.</summary>
internal sealed class ShowSegment(Node parent, Func<Node> then, Func<Node>? otherwise) : BranchSegment(parent)
{
    bool? _last;

    public void Start(Func<bool> when)
    {
        Own();
        Reactive.Bind(this, when, static (seg, cond) => seg.Switch(cond));
    }

    /// <summary>Show the branch for <paramref name="cond"/>. After a builder that threw, the next run builds again, even for the same condition.</summary>
    void Switch(bool cond)
    {
        if (cond == _last)
        {
            return;
        }

        _last = null;
        var (build, thrown) = (cond ? then : otherwise, default(Thrown));
        if (Replace(build, build == null ? null : static b => b!(), ref thrown))
        {
            _last = cond;
        }

        thrown.Throw();
    }
}

/// <summary>The child of a value: one made for each value that differs from the last, and another or none while there is no value.</summary>
internal sealed class ShowSegment<T>(Node parent, Func<T, Node> then, Func<Node>? otherwise) : BranchSegment(parent)
{
    bool _built;
    T? _last;

    public void Start(Func<T?> value)
    {
        Own();
        Reactive.Bind(this, value, static (seg, now) => seg.Switch(now));
    }

    /// <summary>Show the child for <paramref name="value"/>. After a builder that threw, the next run builds again, even for an equal value.</summary>
    void Switch(T? value)
    {
        if (_built && EqualityComparer<T?>.Default.Equals(value, _last))
        {
            return;
        }

        (_built, _last) = (false, default);
        var thrown = default(Thrown);
        bool built = value is not null
            ? Replace(value, then, ref thrown)
            : Replace(otherwise, otherwise == null ? null : static b => b!(), ref thrown);
        if (built)
        {
            (_built, _last) = (true, value);
        }

        thrown.Throw();
    }
}
