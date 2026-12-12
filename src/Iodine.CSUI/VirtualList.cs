namespace Iodine.CSUI;

/// <summary>
/// One row of a <see cref="VirtualList{T}"/>: which item it shows. Rows are reused as the list scrolls, a row
/// leaving one end coming back at the other with another item, so read <see cref="Index"/> and
/// <see cref="Item"/> inside bindings (both are tracked), not once while building the row.
/// </summary>
public sealed class VirtualRow<T>
{
    internal readonly Signal<int> IndexSignal = new(-1);
    internal readonly Signal<T> ItemSignal = new(default!);
    // State kept per item (RowState.For), saved when the row stops showing an item and loaded for the next.
    RowTraveler<T>[] _travelers = [];
    int _travelerCount;

    /// <summary>The item's position in the list (tracked).</summary>
    public int Index => IndexSignal.Value;
    /// <summary>The item shown (tracked).</summary>
    public T Item => ItemSignal.Value;

    internal void Add(RowTraveler<T> traveler)
    {
        if (_travelerCount == _travelers.Length)
        {
            Array.Resize(ref _travelers, Math.Max(2, _travelerCount * 2));
        }

        _travelers[_travelerCount++] = traveler;
    }

    /// <summary>The row stops showing its item: state for it is saved under the item's key.</summary>
    internal void Leave()
    {
        for (int k = 0; k < _travelerCount; k++)
        {
            _travelers[k].Leave(ItemSignal.Peek());
        }
    }

    /// <summary>The row shows a new item: state saved for it, or the initial value, is loaded.</summary>
    internal void Arrive()
    {
        for (int k = 0; k < _travelerCount; k++)
        {
            _travelers[k].Arrive(ItemSignal.Peek());
        }
    }
}

/// <summary>Which way a <see cref="VirtualList{T}"/> runs and scrolls.</summary>
public enum Orientation : byte
{
    /// <summary>Rows top to bottom, scrolling up and down.</summary>
    Vertical,
    /// <summary>Items left to right, scrolling sideways.</summary>
    Horizontal,
}

/// <summary>One row's part in a <see cref="RowState{T, TKey, TValue}"/>.</summary>
internal abstract class RowTraveler<T>
{
    public abstract void Leave(T item);
    public abstract void Arrive(T item);
}

/// <summary>
/// A value kept per item, not per row, for a <see cref="VirtualList{T}"/> whose rows are reused: whether an
/// item is expanded, checked, or what was typed in it. A row reads and writes the value for the item it shows
/// through <see cref="For"/>; when the row moves on to another item, the value is saved under the old item's
/// key and the new item's is loaded. Only values other than the initial one are kept.
/// <code>
/// var expanded = UI.RowState(false, (Mail m) => m.Id);
/// UI.VirtualList(() => mails, 32, row => { var open = expanded.For(row); return Div().OnClick(_ => open.Value = !open.Value)…; });
/// </code>
/// One state may serve several lists of the same items.
/// </summary>
public sealed class RowState<T, TKey, TValue> where TKey : notnull
{
    sealed class Traveler(RowState<T, TKey, TValue> state, TValue value) : RowTraveler<T>
    {
        public readonly Signal<TValue> Value = new(value);
        public TKey Key = default!;
        public bool Shown;

        public override void Leave(T item)
        {
            if (!Shown)
            {
                return;
            }

            state.Save(Key, Value.Peek());
            Shown = false;
        }

        public override void Arrive(T item)
        {
            Key = state._key(item);
            Shown = true;
            Value.Set(state.Load(Key));
        }

        /// <summary>The row is gone: what it held is saved, as when it moves on.</summary>
        public void Forget()
        {
            Leave(default!);
            state._travelers.Remove(this);
        }
    }

    readonly TValue _initial;
    readonly Func<T, TKey> _key;
    readonly Dictionary<TKey, TValue> _saved = new();
    readonly List<Traveler> _travelers = new();

    internal RowState(TValue initial, Func<T, TKey> key)
    {
        _initial = initial;
        _key = key ?? throw new ArgumentNullException(nameof(key));
    }

    /// <summary>
    /// The value for the item <paramref name="row"/> shows, as a signal that follows the row from item to item.
    /// Call it once while building the row.
    /// </summary>
    public Signal<TValue> For(VirtualRow<T> row)
    {
        var traveler = new Traveler(this, _initial);
        traveler.Arrive(row.ItemSignal.Peek());
        row.Add(traveler);
        _travelers.Add(traveler);
        Reactive.OnCleanup(traveler, static t => ((Traveler)t).Forget());
        return traveler.Value;
    }

    /// <summary>The value for <paramref name="item"/>, whether a row shows it now or not.</summary>
    public TValue this[T item]
    {
        get
        {
            var key = _key(item);
            return Showing(key) is { } t ? t.Value.Peek() : Load(key);
        }
        set
        {
            var key = _key(item);
            if (Showing(key) is { } t)
            {
                t.Value.Set(value);
            }
            else
            {
                Save(key, value);
            }
        }
    }

    /// <summary>Every item back to the initial value.</summary>
    public void Clear()
    {
        _saved.Clear();
        using (Reactive.BatchScope())
        {
            foreach (var t in _travelers)
            {
                t.Value.Set(_initial);
            }
        }
    }

    Traveler? Showing(TKey key)
    {
        foreach (var t in _travelers)
        {
            if (t.Shown && EqualityComparer<TKey>.Default.Equals(t.Key, key))
            {
                return t;
            }
        }

        return null;
    }

    void Save(TKey key, TValue value)
    {
        if (EqualityComparer<TValue>.Default.Equals(value, _initial))
        {
            _saved.Remove(key);
        }
        else
        {
            _saved[key] = value;
        }
    }

    TValue Load(TKey key) => _saved.TryGetValue(key, out var v) ? v : _initial;
}

/// <summary>What a window asks of each virtual list it holds, once a frame.</summary>
/// <summary>
/// Represents where a list's items lie, so keys that move by a page, and code that brings an item into view, can find
/// them without the items' nodes, which a virtual list makes only for what shows.
/// </summary>
public interface IListLayout
{
    /// <summary>Gets the number of items.</summary>
    int Count { get; }

    /// <summary>Gets the size of the view the items scroll in, along the list.</summary>
    float ViewportSize { get; }

    /// <summary>Returns where an item starts, along the list.</summary>
    /// <param name="index">The item's index.</param>
    /// <returns>Its offset from the start of the list's content.</returns>
    float OffsetOf(int index);

    /// <summary>Returns the item at an offset along the list.</summary>
    /// <param name="offset">The offset from the start of the list's content.</param>
    /// <returns>The item's index, clamped to the list.</returns>
    int IndexAtOffset(float offset);

    /// <summary>Scrolls so an item shows.</summary>
    /// <param name="index">The item's index.</param>
    /// <param name="align">Where in the view it goes.</param>
    /// <param name="animate">Whether the view glides there.</param>
    void ScrollToIndex(int index, ScrollAlign align = ScrollAlign.Nearest, bool animate = false);
}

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
    /// <summary>Whether it scrolls sideways, so offsets are along x.</summary>
    bool Horizontal { get; }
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
/// <para>A <see cref="Orientation.Horizontal"/> list runs its items left to right and scrolls sideways; all of
/// the above holds with widths for heights.</para>
/// <para>A row's own signals stay with the row, not the item. State that should follow an item as rows are
/// reused (expanded, checked) belongs in a <see cref="RowState{T, TKey, TValue}"/>.</para>
/// </summary>
public sealed class VirtualList<T> : IStyledNode, IVirtualList, IListLayout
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
    readonly bool _horizontal;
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

    VirtualList(float itemSize, int overscan, Orientation orientation, Func<VirtualRow<T>, Node> build)
    {
        if (!(itemSize > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(itemSize), "Rows need a size to assume, above zero.");
        }

        _estimate = itemSize;
        _overscan = Math.Max(0, overscan);
        _horizontal = orientation == Orientation.Horizontal;
        _build = build;
        var store = UiStore.Current;
        _node = UI.Div();
        ref var st = ref store.MutableStyle(_node);
        st.OverflowX = _horizontal ? Overflow.Scroll : Overflow.Hidden;
        st.OverflowY = _horizontal ? Overflow.Hidden : Overflow.Scroll;
        if (_horizontal)
        {
            st.Direction = FlexDirection.Row;
        }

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

    internal static VirtualList<T> Create(Func<IReadOnlyList<T>> items, float itemSize, int overscan, Orientation orientation, Func<VirtualRow<T>, Node> build)
    {
        var list = new VirtualList<T>(itemSize, overscan, orientation, build);
        Reactive.Bind(list, items, static (l, v) => l.SetItems(v));
        return list;
    }

    internal static VirtualList<T> Create(Signal<IReadOnlyList<T>> items, float itemSize, int overscan, Orientation orientation, Func<VirtualRow<T>, Node> build)
    {
        var list = new VirtualList<T>(itemSize, overscan, orientation, build);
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
    /// <summary>Which way the list runs.</summary>
    public Orientation Orientation => _horizontal ? Orientation.Horizontal : Orientation.Vertical;
    bool IVirtualList.Horizontal => _horizontal;

    /// <summary>Scroll so item <paramref name="index"/> shows, on the next frame.</summary>
    public void ScrollToIndex(int index, ScrollAlign align = ScrollAlign.Nearest, bool animate = false)
    {
        _request = (index, align, animate);
        _node.Store.InvalidatePaint(_node.Id);
    }

    /// <summary>Where item <paramref name="index"/> starts, from the top (or, sideways, the left) of the list's content.</summary>
    public float OffsetOf(int index) => (float)Offset(Math.Clamp(index, 0, _count));

    /// <summary>Returns the item at an offset from the top (or, sideways, the left) of the list's content.</summary>
    /// <param name="offset">The offset, in logical pixels.</param>
    /// <returns>The index of the item there, clamped to the list.</returns>
    public int IndexAtOffset(float offset) => IndexAt(offset);

    /// <summary>Gets the height (or, sideways, the width) of the view the list scrolls in, in logical pixels.</summary>
    public float ViewportSize => Viewport();

    void SetItems(IReadOnlyList<T> items)
    {
        _items = items;
        if (items.Count != _count)
        {
            _heights = null;   // positions moved: assume again until measured
        }

        _count = items.Count;
        _stale = true;
        // Rows showing an item still in range show its new value at once.
        using (Reactive.BatchScope())
        {
            for (int k = 0; k < _active.Count; k++)
            {
                int i = _first + k;
                if (i >= _count)
                {
                    continue;
                }

                var row = _active[k].Row;
                row.Leave();   // the item here may be another one now: its state moves with it
                row.ItemSignal.Set(items[i]);
                row.Arrive();
            }
        }
        if (_node.IsAlive)
        {
            _node.Store.Tree.MarkDirty(_node.Id);
        }
    }

    // ---------------------------------------------------------------- heights

    double Height(int i) => _heights == null ? _estimate : Prefix(i + 1) - Prefix(i);

    /// <summary>The total height of items [0, i).</summary>
    double Offset(int i) => _heights == null ? (double)i * _estimate : Prefix(i);

    double Prefix(int i)
    {
        double sum = 0;
        for (var h = _heights!; i > 0; i -= i & -i)
        {
            sum += h[i];
        }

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
                if (parent <= _count)
                {
                    h[parent] += h[k];
                }
            }
        }
        double delta = height - Height(i);
        for (int k = i + 1; k <= _count; k += k & -k)
        {
            _heights[k] += delta;
        }
    }

    /// <summary>The item at offset <paramref name="y"/> from the top (clamped to the list).</summary>
    int IndexAt(double y)
    {
        if (_count == 0)
        {
            return 0;
        }

        if (y <= 0)
        {
            return 0;
        }

        if (_heights == null)
        {
            return Math.Min(_count - 1, (int)(y / _estimate));
        }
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
        var tree = _node.Store.Tree;
        ref readonly var st = ref tree.StyleOf(_node.Id);
        return _horizontal
            ? tree.Box(_node.Id).Width - st.Padding.Horizontal - st.BorderWidths.Horizontal
            : tree.Box(_node.Id).Height - st.Padding.Vertical - st.BorderWidths.Vertical;
    }

    /// <summary>How far the view is scrolled along the list.</summary>
    float Along(Point scroll) => _horizontal ? scroll.X : scroll.Y;

    /// <summary>Scroll the view to <paramref name="at"/> along the list, keeping the other axis.</summary>
    void ScrollAlong(UiStore store, float at)
    {
        ref var scroll = ref store.ScrollRef(_node.Id);
        var to = _horizontal ? new Point(at, scroll.Y) : new Point(scroll.X, at);
        if (to == scroll)
        {
            return;
        }

        scroll = to;
        store.Tree.MarkMoved(_node.Id, MoveMarks.Scrolled);
    }

    bool IVirtualList.Update()
    {
        if (!_node.IsAlive)
        {
            return false;
        }

        var store = _node.Store;
        // Until layout gives the view a height, make nothing: Measure asks for another pass once it has one.
        float view = Viewport();
        if (view <= 0)
        {
            return false;
        }

        double y = Along(store.ScrollOf(_node.Id));
        // A list that got shorter brings the view back within it.
        double max = Math.Max(0, Offset(_count) - view);
        if (y > max)
        {
            y = max;
            ScrollAlong(store, (float)max);
        }
        int from = IndexAt(y), to = _count == 0 ? 0 : IndexAt(y + view) + 1;
        if (!_stale && _first <= from && _first + _active.Count >= to)
        {
            return false;
        }

        _stale = false;
        Assign(Math.Max(0, from - _overscan), Math.Min(_count, to + _overscan));
        return true;
    }

    /// <summary>Give rows to items [first, last): rows already showing one of them keep it, the rest are reused or made.</summary>
    void Assign(int first, int last)
    {
        var store = _node.Store;
        int oldFirst = _first, oldEnd = _first + _active.Count;
        for (int k = 0; k < _active.Count; k++)
        {
            int i = oldFirst + k;
            if (i >= first && i < last)
            {
                continue;
            }

            _active[k].Row.Leave();
            _spare.Push(_active[k]);
        }
        _next.Clear();
        using (Reactive.BatchScope())
        {
            for (int i = first; i < last; i++)
            {
                Slot slot;
                if (i >= oldFirst && i < oldEnd)
                {
                    slot = _active[i - oldFirst];
                }
                else if (_spare.Count > 0)
                {
                    slot = _spare.Pop();
                    slot.Row.IndexSignal.Set(i);
                    slot.Row.ItemSignal.Set(_items[i]);
                    slot.Row.Arrive();
                }
                else
                {
                    slot = Make(i);
                }

                slot.Row.ItemSignal.Set(_items[i]);
                _next.Add(slot);
            }
        }
        _active.Clear();
        _active.AddRange(_next);
        _next.Clear();
        _first = first;
        _rows.Nodes.Clear();
        for (int k = 0; k < _active.Count; k++)
        {
            _rows.Nodes.Add((_active[k].Node.Id, _active[k].Node.Gen));
        }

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
        var store = _node.Store;
        store.Share(slot.Node);
        store.MutableStyle(slot.Node).FlexShrink = 0;
        return slot;
    }

    /// <summary>Size the space above and below the rows to the items they stand for.</summary>
    void Spacers()
    {
        var store = _node.Store;
        float above = (float)Offset(_first);
        float below = (float)(Offset(_count) - Offset(_first + _active.Count));
        Size(store, _top, above);
        Size(store, _bottom, below);

        void Size(UiStore store, Node spacer, float size)
        {
            ref var st = ref store.MutableStyle(spacer);
            ref var along = ref _horizontal ? ref st.Width : ref st.Height;
            if (along == Length.Px(size))
            {
                return;
            }

            along = size;
            store.Tree.MarkDirty(spacer.Id);
        }
    }

    bool IVirtualList.Measure()
    {
        if (!_node.IsAlive)
        {
            return false;
        }

        if (_stale)
        {
            return Viewport() > 0;
        }

        if (_active.Count == 0)
        {
            return false;
        }

        var store = _node.Store;
        var tree = store.Tree;
        float y = Along(store.ScrollOf(_node.Id));
        // The item at the top of the view, and how far into it the view starts, stay put.
        int anchor = IndexAt(y);
        double into = y - Offset(anchor);
        bool changed = false;
        for (int k = 0; k < _active.Count; k++)
        {
            int id = _active[k].Node.Id;
            ref readonly var st = ref tree.StyleOf(id);
            double h = _horizontal ? tree.Box(id).Width + st.Margin.Horizontal : tree.Box(id).Height + st.Margin.Vertical;
            int i = _first + k;
            if (Math.Abs(h - Height(i)) <= 0.01)
            {
                continue;
            }

            SetHeight(i, h);
            changed = true;
        }
        if (!changed)
        {
            return false;
        }

        if (y > 0)
        {
            ScrollAlong(store, (float)Math.Max(0, Offset(anchor) + into));
        }

        _stale = true;
        Spacers();
        return true;
    }

    (float Start, float Size, ScrollAlign Align, bool Animate)? IVirtualList.TakeRequest()
    {
        if (_request is not { } r)
        {
            return null;
        }

        _request = null;
        int i = Math.Clamp(r.Index, 0, Math.Max(0, _count - 1));
        return ((float)Offset(i), _count == 0 ? 0 : (float)Height(i), r.Align, r.Animate);
    }

    public void Dispose()
    {
        var store = _node.Store;
        store.VirtualLists.Remove(this);
        foreach (var s in _active)
        {
            s.Owner.Dispose();
        }
        // Rows waiting for reuse are in no tree, so nothing else frees them.
        foreach (var s in _spare)
        {
            s.Owner.Dispose();
            if (s.Node.IsAlive)
            {
                store.FreeSubtree(s.Node.Id);
            }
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
    /// assumed <paramref name="itemSize"/> tall (or, <see cref="Orientation.Horizontal"/>, wide) until laid
    /// out. <paramref name="overscan"/> rows past each end of the view are kept ready.
    /// </summary>
    public static VirtualList<T> VirtualList<T>(Func<IReadOnlyList<T>> items, float itemSize, Func<VirtualRow<T>, Node> row, int overscan = 4,
        Orientation orientation = Orientation.Vertical) =>
        CSUI.VirtualList<T>.Create(items, itemSize, overscan, orientation, row);

    public static VirtualList<T> VirtualList<T>(Signal<IReadOnlyList<T>> items, float itemSize, Func<VirtualRow<T>, Node> row, int overscan = 4,
        Orientation orientation = Orientation.Vertical) =>
        CSUI.VirtualList<T>.Create(items, itemSize, overscan, orientation, row);

    /// <summary>
    /// A value kept per item for a virtual list's reused rows, keyed by <paramref name="key"/>: rows read it
    /// with <see cref="RowState{T, TKey, TValue}.For"/>.
    /// </summary>
    public static RowState<T, TKey, TValue> RowState<T, TKey, TValue>(TValue initial, Func<T, TKey> key) where TKey : notnull => new(initial, key);
}
