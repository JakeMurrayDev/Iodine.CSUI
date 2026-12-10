namespace Iodine.Signals;

/// <summary>
/// One row of a <see cref="VirtualList{T}"/>: which item it shows. Rows are reused as the list scrolls, a row
/// leaving one end coming back at the other with another item, so read <see cref="Index"/> and
/// <see cref="Item"/> inside bindings (both are tracked), not once while building the row.
/// </summary>
public sealed class VirtualRow<T>
{
    internal readonly Signal<int> IndexSignal = new(-1);
    internal readonly Signal<T> ItemSignal = new(default!);

    /// <summary>The item's position in the list (tracked).</summary>
    public int Index => IndexSignal.Value;
    /// <summary>The item shown (tracked).</summary>
    public T Item => ItemSignal.Value;
}

/// <summary>What a window asks of each virtual list it holds, once a frame.</summary>
internal interface IVirtualList
{
    Node Node { get; }
    /// <summary>Before layout: make rows for what the view shows (nothing until layout has sized the view). Returns whether anything changed.</summary>
    bool Update();
    /// <summary>
    /// After layout: record the rows' heights. Returns whether the list needs laying out again: a row's height
    /// differed from what was assumed, or the view was just sized for the first time.
    /// </summary>
    bool Measure();
    /// <summary>A scroll to an index asked for since the last frame: its offset and the view's height, or null.</summary>
    (float Start, float Size, ScrollAlign Align, bool Animate)? TakeRequest();
    void Dispose();
}

/// <summary>
/// A scrolling list that makes rows only for the items in view (and a few either side), however long the
/// list is. A fixed set of rows is reused as it scrolls: a row leaving one end is given the item coming in
/// at the other, so a scroll frame binds new values into existing nodes and allocates nothing.
/// <para>Rows may differ in height. Each is assumed <c>rowHeight</c> tall until it has been laid out, and
/// then its own height is kept. When a row measures differently, the view is moved by the difference above
/// it, so what is on screen stays still. A list whose rows are all <c>rowHeight</c> tall keeps no heights
/// at all.</para>
/// <para>The list's own node is the scroll view: size it with its style (<c>.H(…)</c>, <c>.FlexGrow()</c>).
/// Its gap is not used; space rows with their own padding or margins.</para>
/// </summary>
public sealed class VirtualList<T> : IStyledNode, IVirtualList
{
    sealed class Slot
    {
        public Owner Owner;
        public Node Node;
        public readonly VirtualRow<T> Row = new();
    }

    sealed class Rows : Segment;

    readonly Func<VirtualRow<T>, Node> _build;
    readonly float _estimate;
    readonly int _overscan;
    readonly Node _node, _top, _bottom;
    readonly Rows _rows = new();
    readonly List<Slot> _active = new(), _next = new();
    readonly Stack<Slot> _spare = new();

    IReadOnlyList<T> _items = Array.Empty<T>();
    int _count, _first;
    bool _stale = true;
    // Row heights as a Fenwick tree (1-based), made once a row measures differently from the estimate.
    double[]? _heights;
    (int Index, ScrollAlign Align, bool Animate)? _request;

    VirtualList(float rowHeight, int overscan, Func<VirtualRow<T>, Node> build)
    {
        if (!(rowHeight > 0)) throw new ArgumentOutOfRangeException(nameof(rowHeight), "Rows need a height to assume, above zero.");
        _estimate = rowHeight;
        _overscan = Math.Max(0, overscan);
        _build = build;
        var store = UiStore.Current;
        _node = UI.Div();
        ref var st = ref store.MutableStyle(_node);
        st.OverflowX = Overflow.Hidden;
        st.OverflowY = Overflow.Scroll;
        st.AlignItems = Align.Stretch;
        _top = UI.Div();
        _bottom = UI.Div();
        store.MutableStyle(_top).FlexShrink = 0;
        store.MutableStyle(_bottom).FlexShrink = 0;
        store.AddChild(_node, _top);
        store.AddSegment(_node, _rows);
        store.AddChild(_node, _bottom);
        store.VirtualLists.Add(this);
        Reactive.OnCleanup(this, static s => ((VirtualList<T>)s).Dispose());
    }

    internal static VirtualList<T> Create(Func<IReadOnlyList<T>> items, float rowHeight, int overscan, Func<VirtualRow<T>, Node> build)
    {
        var list = new VirtualList<T>(rowHeight, overscan, build);
        Reactive.Bind(list, items, static (l, v) => l.SetItems(v));
        return list;
    }

    internal static VirtualList<T> Create(Signal<IReadOnlyList<T>> items, float rowHeight, int overscan, Func<VirtualRow<T>, Node> build)
    {
        var list = new VirtualList<T>(rowHeight, overscan, build);
        Reactive.Bind(list, items, static (l, v) => l.SetItems(v));
        return list;
    }

    /// <summary>The scroll view holding the rows.</summary>
    public Node Node => _node;
    public ref Style StyleRef => ref _node.StyleRef;
    public static implicit operator Node(VirtualList<T> list) => list._node;

    /// <summary>Items in the list.</summary>
    public int Count => _count;
    /// <summary>The first item that has a row now, and one past the last.</summary>
    public (int First, int End) Rendered => (_first, _first + _active.Count);
    /// <summary>Rows made so far, in view or kept for reuse.</summary>
    public int RowCount => _active.Count + _spare.Count;

    /// <summary>Scroll so item <paramref name="index"/> shows, on the next frame.</summary>
    public void ScrollToIndex(int index, ScrollAlign align = ScrollAlign.Nearest, bool animate = false)
    {
        _request = (index, align, animate);
        UiStore.Current.InvalidatePaint(_node.Id);
    }

    /// <summary>Where item <paramref name="index"/> starts, from the top of the list's content.</summary>
    public float OffsetOf(int index) => (float)Offset(Math.Clamp(index, 0, _count));

    void SetItems(IReadOnlyList<T> items)
    {
        _items = items;
        if (items.Count != _count) _heights = null;   // positions moved: assume again until measured
        _count = items.Count;
        _stale = true;
        // Rows showing an item still in range show its new value at once.
        using (Reactive.BatchScope())
        {
            for (int k = 0; k < _active.Count; k++)
            {
                int i = _first + k;
                if (i < _count) _active[k].Row.ItemSignal.Set(items[i]);
            }
        }
        if (_node.IsAlive) UiStore.Current.Tree.MarkDirty(_node.Id);
    }

    // ---------------------------------------------------------------- heights

    double Height(int i) => _heights == null ? _estimate : Prefix(i + 1) - Prefix(i);

    /// <summary>The total height of items [0, i).</summary>
    double Offset(int i) => _heights == null ? (double)i * _estimate : Prefix(i);

    double Prefix(int i)
    {
        double sum = 0;
        for (var h = _heights!; i > 0; i -= i & -i) sum += h[i];
        return sum;
    }

    void SetHeight(int i, double height)
    {
        if (_heights == null)
        {
            // Build the tree with every row at the estimate (each node holds the sum of its range).
            var h = _heights = new double[_count + 1];
            for (int k = 1; k <= _count; k++)
            {
                h[k] += _estimate;
                int parent = k + (k & -k);
                if (parent <= _count) h[parent] += h[k];
            }
        }
        double delta = height - Height(i);
        for (int k = i + 1; k <= _count; k += k & -k) _heights[k] += delta;
    }

    /// <summary>The item at offset <paramref name="y"/> from the top (clamped to the list).</summary>
    int IndexAt(double y)
    {
        if (_count == 0) return 0;
        if (y <= 0) return 0;
        if (_heights == null) return Math.Min(_count - 1, (int)(y / _estimate));
        // Fenwick descent: the largest i whose prefix stays at or below y.
        int pos = 0;
        double left = y;
        for (int step = 1 << (31 - System.Numerics.BitOperations.LeadingZeroCount((uint)_count)); step > 0; step >>= 1)
        {
            int next = pos + step;
            if (next <= _count && _heights[next] <= left)
            {
                pos = next;
                left -= _heights[next];
            }
        }
        return Math.Min(_count - 1, pos);
    }

    // ---------------------------------------------------------------- frames

    float Viewport()
    {
        var tree = UiStore.Current.Tree;
        ref readonly var st = ref tree.StyleOf(_node.Id);
        return tree.Box(_node.Id).Height - st.Padding.Vertical - st.BorderWidths.Vertical;
    }

    bool IVirtualList.Update()
    {
        if (!_node.IsAlive) return false;
        var store = UiStore.Current;
        // Until layout gives the view a height, make nothing: Measure asks for another pass once it has one.
        float view = Viewport();
        if (view <= 0) return false;
        double y = store.ScrollOf(_node.Id).Y;
        // A list that got shorter brings the view back within it.
        double max = Math.Max(0, Offset(_count) - view);
        if (y > max)
        {
            y = max;
            ref var scroll = ref store.ScrollRef(_node.Id);
            scroll = new Point(scroll.X, (float)max);
        }
        int from = IndexAt(y), to = _count == 0 ? 0 : IndexAt(y + view) + 1;
        if (!_stale && _first <= from && _first + _active.Count >= to) return false;
        _stale = false;
        Assign(Math.Max(0, from - _overscan), Math.Min(_count, to + _overscan));
        return true;
    }

    /// <summary>Give rows to items [first, last): rows already showing one of them keep it, the rest are reused or made.</summary>
    void Assign(int first, int last)
    {
        var store = UiStore.Current;
        int oldFirst = _first, oldEnd = _first + _active.Count;
        for (int k = 0; k < _active.Count; k++)
        {
            int i = oldFirst + k;
            if (i < first || i >= last) _spare.Push(_active[k]);
        }
        _next.Clear();
        using (Reactive.BatchScope())
        {
            for (int i = first; i < last; i++)
            {
                Slot slot;
                if (i >= oldFirst && i < oldEnd) slot = _active[i - oldFirst];
                else if (_spare.Count > 0)
                {
                    slot = _spare.Pop();
                    slot.Row.IndexSignal.Set(i);
                }
                else slot = Make(i);
                slot.Row.ItemSignal.Set(_items[i]);
                _next.Add(slot);
            }
        }
        _active.Clear();
        _active.AddRange(_next);
        _next.Clear();
        _first = first;
        _rows.Nodes.Clear();
        for (int k = 0; k < _active.Count; k++) _rows.Nodes.Add(_active[k].Node);
        store.RebuildChildren(_node.Id);
        Spacers();
    }

    /// <summary>A new row, given item <paramref name="i"/> before it is built so its bindings never see an empty one.</summary>
    Slot Make(int i)
    {
        var slot = new Slot();
        slot.Row.IndexSignal.Set(i);
        slot.Row.ItemSignal.Set(_items[i]);
        slot.Owner = Reactive.CreateOwner();
        slot.Node = Reactive.RunWithOwner(slot.Owner, (this, slot), static s => s.Item1._build(s.Item2.Row));
        var store = UiStore.Current;
        store.Share(slot.Node);
        store.MutableStyle(slot.Node).FlexShrink = 0;
        return slot;
    }

    /// <summary>Size the space above and below the rows to the items they stand for.</summary>
    void Spacers()
    {
        var store = UiStore.Current;
        float above = (float)Offset(_first);
        float below = (float)(Offset(_count) - Offset(_first + _active.Count));
        ref var top = ref store.MutableStyle(_top);
        if (top.Height != Length.Px(above)) { top.Height = above; store.Tree.MarkDirty(_top.Id); }
        ref var bottom = ref store.MutableStyle(_bottom);
        if (bottom.Height != Length.Px(below)) { bottom.Height = below; store.Tree.MarkDirty(_bottom.Id); }
    }

    bool IVirtualList.Measure()
    {
        if (!_node.IsAlive) return false;
        if (_stale) return Viewport() > 0;
        if (_active.Count == 0) return false;
        var store = UiStore.Current;
        var tree = store.Tree;
        float y = store.ScrollOf(_node.Id).Y;
        // The item at the top of the view, and how far into it the view starts, stay put.
        int anchor = IndexAt(y);
        double into = y - Offset(anchor);
        bool changed = false;
        for (int k = 0; k < _active.Count; k++)
        {
            int id = _active[k].Node.Id;
            ref readonly var st = ref tree.StyleOf(id);
            double h = tree.Box(id).Height + st.Margin.Vertical;
            int i = _first + k;
            if (Math.Abs(h - Height(i)) <= 0.01) continue;
            SetHeight(i, h);
            changed = true;
        }
        if (!changed) return false;
        if (y > 0)
        {
            ref var scroll = ref store.ScrollRef(_node.Id);
            scroll = new Point(scroll.X, (float)Math.Max(0, Offset(anchor) + into));
        }
        _stale = true;
        Spacers();
        return true;
    }

    (float Start, float Size, ScrollAlign Align, bool Animate)? IVirtualList.TakeRequest()
    {
        if (_request is not { } r) return null;
        _request = null;
        int i = Math.Clamp(r.Index, 0, Math.Max(0, _count - 1));
        return ((float)Offset(i), _count == 0 ? 0 : (float)Height(i), r.Align, r.Animate);
    }

    public void Dispose()
    {
        var store = UiStore.Current;
        store.VirtualLists.Remove(this);
        foreach (var s in _active) s.Owner.Dispose();
        // Rows waiting for reuse are in no tree, so nothing else frees them.
        foreach (var s in _spare)
        {
            s.Owner.Dispose();
            if (s.Node.IsAlive) store.FreeSubtree(s.Node.Id);
        }
        _active.Clear();
        _spare.Clear();
        _rows.Nodes.Clear();
    }
}

public static partial class UI
{
    /// <summary>
    /// A scrolling list that makes rows only for the items in view, reusing them as it scrolls. Rows are
    /// assumed <paramref name="rowHeight"/> tall until laid out. <paramref name="overscan"/> rows past each
    /// end of the view are kept ready.
    /// </summary>
    public static VirtualList<T> VirtualList<T>(Func<IReadOnlyList<T>> items, float rowHeight, Func<VirtualRow<T>, Node> row, int overscan = 4) =>
        Signals.VirtualList<T>.Create(items, rowHeight, overscan, row);

    public static VirtualList<T> VirtualList<T>(Signal<IReadOnlyList<T>> items, float rowHeight, Func<VirtualRow<T>, Node> row, int overscan = 4) =>
        Signals.VirtualList<T>.Create(items, rowHeight, overscan, row);
}
