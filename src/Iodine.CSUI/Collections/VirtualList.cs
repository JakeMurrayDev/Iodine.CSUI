using System.Runtime.ExceptionServices;

namespace Iodine.CSUI;

/// <summary>Represents one row of a <see cref="VirtualList{T}"/>: which item it shows.</summary>
/// <typeparam name="T">The type of the list's items.</typeparam>
/// <remarks>
/// Rows are reused as the list scrolls, a row leaving one end coming back at the other with another item, so read
/// <see cref="Index"/> and <see cref="Item"/> inside bindings, not once while building the row.
/// </remarks>
public sealed class VirtualRow<T>
{
    internal readonly Signal<int> IndexSignal = new(-1);
    internal readonly Signal<T> ItemSignal = new(default!);
    RowTraveler<T>[] _travelers = [];
    int _travelerCount;
    Action? _leaving;
    Owner _owner;

    /// <summary>The list that made the row, or <see langword="null"/> for a row made by hand.</summary>
    internal object? List;

    /// <summary>Whether the list has put the row aside: it shows no item until it is given one again.</summary>
    internal bool Parked { get; private set; }

    /// <summary>Initializes a new instance of the <see cref="VirtualRow{T}"/> class.</summary>
    /// <remarks>A <see cref="VirtualList{T}"/> makes its own rows; a row made here shows no item.</remarks>
    public VirtualRow()
    {
    }

    /// <summary>Gets the position in the list of the item the row shows.</summary>
    /// <value>The item's index. Reading it inside a computation subscribes the computation.</value>
    public int Index => IndexSignal.Value;

    /// <summary>Gets the item the row shows.</summary>
    /// <value>The item. Reading it inside a computation subscribes the computation.</value>
    public T Item => ItemSignal.Value;

    internal void Add(RowTraveler<T> traveler)
    {
        if (_travelerCount == _travelers.Length)
        {
            Array.Resize(ref _travelers, Math.Max(2, _travelerCount * 2));
        }

        _travelers[_travelerCount++] = traveler;
    }

    /// <summary>Has code run as the row is about to stop showing its item, while <see cref="Item"/> still is that one.</summary>
    /// <remarks>
    /// <para>The row shows another item after it, or none for now. End here what was begun for the item and shows on the row,
    /// such as a row that slides out before its item is deleted. What the code writes to signals is heard once the list has
    /// given its rows their items, so it may change the list's own items.</para>
    /// <para>Call it while building the row. It isn't run for a row freed with its list, as <see cref="Reactive.OnCleanup(Action)"/> is.</para>
    /// </remarks>
    /// <param name="action">What to run.</param>
    public void OnLeave(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _owner = Graph.Current.CurrentOwnerHandle;
        _leaving += action;
    }

    /// <summary>The row stops showing its item, or is given it again: state for it is saved under the item's key.</summary>
    internal void Leave(bool stays = false)
    {
        if (!stays && _leaving is { } leaving)
        {
            Graph.Current.RunAs(_owner, static run => run(), leaving);
        }

        Parked = true;
        for (int k = 0; k < _travelerCount; k++)
        {
            _travelers[k].Leave(ItemSignal.Peek(), stays);
        }
    }

    /// <summary>Whether <paramref name="item"/> is the one the row shows, changed: what knows the items by key says so.</summary>
    internal bool IsSame(T item)
    {
        for (int k = 0; k < _travelerCount; k++)
        {
            if (_travelers[k].IsSame(ItemSignal.Peek(), item))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The row shows a new item: state saved for it, or the initial value, is loaded.</summary>
    internal void Arrive()
    {
        Parked = false;
        for (int k = 0; k < _travelerCount; k++)
        {
            _travelers[k].Arrive(ItemSignal.Peek());
        }
    }
}

/// <summary>Specifies which way a <see cref="VirtualList{T}"/> runs and scrolls.</summary>
public enum Orientation : byte
{
    /// <summary>Specifies rows top to bottom, scrolling up and down.</summary>
    Vertical,
    /// <summary>Specifies items left to right, scrolling sideways.</summary>
    Horizontal,
}

/// <summary>One row's part in a <see cref="RowState{T, TKey, TValue}"/>.</summary>
internal abstract class RowTraveler<T>
{
    /// <param name="item">The item the row showed.</param>
    /// <param name="stays">Whether the row is given the same item again, at another place in the list.</param>
    public abstract void Leave(T item, bool stays);
    public abstract void Arrive(T item);

    /// <summary>Whether two items have one key.</summary>
    public abstract bool IsSame(T was, T now);
}

/// <summary>
/// Represents a value kept per item, not per row, for a <see cref="VirtualList{T}"/> whose rows are reused: whether an
/// item is expanded, checked, or what was typed in it.
/// </summary>
/// <typeparam name="T">The type of the list's items.</typeparam>
/// <typeparam name="TKey">The type of the key that names an item.</typeparam>
/// <typeparam name="TValue">The type of the value kept per item.</typeparam>
/// <remarks>
/// <para>A row reads and writes the value for the item it shows through <see cref="For"/>; when the row moves on to
/// another item, the value is saved under the old item's key and the new item's is loaded. Only values other than the
/// initial one are kept, and a new list of items moves the values with their keys. One state may serve several lists of
/// the same items, and it outlives them. Rows in two lists showing the same item at once share its value: a write in
/// one shows in the other.</para>
/// <code>
/// var expanded = UI.RowState(false, (Mail m) => m.Id);
/// UI.VirtualList(() => mails, 32, row => { var open = expanded.For(row); return Div().OnClick(_ => open.Value = !open.Value)…; });
/// </code>
/// </remarks>
public sealed class RowState<T, TKey, TValue> where TKey : notnull
{
    sealed class Traveler(RowState<T, TKey, TValue> state, TValue value, Owner row) : RowTraveler<T>
    {
        public readonly Signal<TValue> Value = new(value);
        public TKey Key = default!;
        public bool Shown;
        bool _shares;

        public override void Leave(T item, bool stays)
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
            var other = state._lists.Count > 1 ? state.Showing(Key, this) : null;
            if (other is null)
            {
                Value.Set(state.Load(Key));
                return;
            }

            Value.Set(other.Value.Peek());
            Share();
            other.Share();
        }

        public override bool IsSame(T was, T now) => EqualityComparer<TKey>.Default.Equals(state._key(was), state._key(now));

        /// <summary>
        /// From now on, what is written to this row's value goes to every other row showing the same item. Only a row
        /// that has shown an item another list showed at the same time pays for it.
        /// </summary>
        void Share()
        {
            if (_shares)
            {
                return;
            }

            _shares = true;
            Reactive.RunWithOwner(row, this, static t => Reactive.Bind(t, t.Value, static (t, v) => t.Spread(v)));
        }

        void Spread(TValue value)
        {
            if (!Shown)
            {
                return;
            }

            foreach (var t in state._travelers)
            {
                if (t != this && t.Shown && EqualityComparer<TKey>.Default.Equals(t.Key, Key)
                    && !EqualityComparer<TValue>.Default.Equals(t.Value.Peek(), value))
                {
                    t.Value.Set(value);
                }
            }
        }

        /// <summary>The row is gone: what it held is saved, as when it moves on.</summary>
        public void Forget()
        {
            Leave(default!, stays: false);
            state._travelers.Remove(this);
        }
    }

    readonly TValue _initial;
    readonly Func<T, TKey> _key;
    readonly Dictionary<TKey, TValue> _saved = new();
    readonly List<Traveler> _travelers = new();
    readonly List<object?> _lists = new();

    internal RowState(TValue initial, Func<T, TKey> key)
    {
        _initial = initial;
        _key = key ?? throw new ArgumentNullException(nameof(key));
    }

    /// <summary>
    /// Returns the value for the item <paramref name="row"/> shows, as a signal that follows the row from item to item.
    /// </summary>
    /// <param name="row">The row being built.</param>
    /// <returns>A signal holding the value for whichever item the row shows.</returns>
    /// <remarks>Call it once while building the row.</remarks>
    public Signal<TValue> For(VirtualRow<T> row)
    {
        if (!_lists.Contains(row.List))
        {
            _lists.Add(row.List);
        }

        var traveler = new Traveler(this, _initial, Graph.Current.CurrentOwnerHandle);
        traveler.Arrive(row.ItemSignal.Peek());
        row.Add(traveler);
        _travelers.Add(traveler);
        Reactive.OnCleanup(traveler, static t => ((Traveler)t).Forget());
        return traveler.Value;
    }

    /// <summary>Gets or sets the value for <paramref name="item"/>, whether a row shows it now or not.</summary>
    /// <param name="item">The item.</param>
    /// <value>The item's value, or the initial value if none was kept for it.</value>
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

    /// <summary>Puts every item back to the initial value.</summary>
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

    Traveler? Showing(TKey key, Traveler? besides = null)
    {
        foreach (var t in _travelers)
        {
            if (t != besides && t.Shown && EqualityComparer<TKey>.Default.Equals(t.Key, key))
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

/// <summary>
/// Represents where a list's items lie, so that keys that move by a page, and code that brings an item into view, can
/// find them without the items' nodes, which a virtual list makes only for what shows.
/// </summary>
public interface IListLayout
{
    /// <summary>Gets the number of items.</summary>
    /// <value>The number of items in the list.</value>
    int Count { get; }

    /// <summary>Gets how many items lie side by side in each line of the list: more than one in a grid of cards.</summary>
    /// <value>The number of columns; 1 for a plain list.</value>
    /// <remarks>
    /// Item <c>i</c> is in line <c>i / Columns</c>. An offset is that of the item's line, and the item at an offset is the
    /// first of the line there.
    /// </remarks>
    int Columns => 1;

    /// <summary>Gets the size of the view the items scroll in, along the list.</summary>
    /// <value>The view's size, in logical pixels.</value>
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

    /// <summary>Gets the first item that has a row now, and one past the last: what shows, with what is kept ready on either side.</summary>
    /// <value>The range of items with rows. A layout that makes a row for every item keeps the default, all of them.</value>
    /// <remarks>It isn't a signal: read it in a handler of the view's scroll, as to load more items once the end is near.</remarks>
    (int First, int End) Rendered => (0, Count);

    /// <summary>Goes back to the start, as another thing shows in the list from now on: a document opened in place of another.</summary>
    /// <remarks>
    /// A list keeps its offset when its items change, even where every one is another, as it can't tell another document from a
    /// change to the same one. <see cref="VirtualList{T}.StartsOverWith"/> calls this by itself as the thing shown changes. To
    /// go back to the top of the same items, use <see cref="ScrollToIndex"/>.
    /// </remarks>
    void StartOver() => ScrollToIndex(0, ScrollAlign.Start);
}

/// <summary>Provides what every <see cref="IListLayout"/> does with the signals of an app.</summary>
public static class ListLayoutExtensions
{
    /// <summary>Has a list start over, at its top, when what it shows is another thing: another document, folder or conversation.</summary>
    /// <typeparam name="TSubject">The type of what tells one thing from another.</typeparam>
    /// <param name="layout">The list: the <see cref="SelectableList{TKey}.Layout"/> that a skin's list or table set, say.</param>
    /// <param name="subject">Says what the list shows, read as a signal: the document, or its name or key.</param>
    /// <returns>The list, for chaining.</returns>
    /// <remarks>It does what <see cref="VirtualList{T}.StartsOverWith"/> does. A layout of an app's own is told to <see cref="IListLayout.StartOver"/>.</remarks>
    public static IListLayout StartsOverWith<TSubject>(this IListLayout layout, Func<TSubject> subject)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(subject);
        var follower = new ListSubject<TSubject>(layout, subject);
        if (layout is IVirtualList list)
        {
            list.Subject = follower;
        }

        Reactive.Bind(follower, subject, static (f, now) => f.Follow(now));
        return layout;
    }
}

/// <summary>What a list shows, by which it starts over.</summary>
internal abstract class ListSubject
{
    /// <summary>The <see cref="Graph.Flushes"/> the list was last sent somewhere in, which tells whether that is part of a change or came before it.</summary>
    public int Asked = -1;

    /// <summary>Whether that was to a place, by <see cref="Node.ScrollTo"/>, rather than to an item.</summary>
    public bool ToPlace;

    /// <summary>Starts the list over if it has another subject by now and the effect that follows it hasn't run yet.</summary>
    public abstract void Look();
}

internal sealed class ListSubject<TSubject>(IListLayout layout, Func<TSubject> subject) : ListSubject
{
    TSubject _last = default!;
    bool _has;

    public override void Look()
    {
        if (_has)
        {
            using (Reactive.UntrackScope())
            {
                Follow(subject());
            }
        }
    }

    public void Follow(TSubject now)
    {
        bool another = _has && !EqualityComparer<TSubject>.Default.Equals(_last, now);
        (_last, _has) = (now, true);
        if (!another)
        {
            return;
        }

        if (layout is IVirtualList list)
        {
            list.StartOver(keepsAsked: true);
        }
        else
        {
            layout.StartOver();
        }
    }
}

/// <summary>What a window asks of each virtual list it holds, once a frame.</summary>
internal interface IVirtualList
{
    Node Node { get; }

    /// <summary>Before layout: make rows for what the view shows (nothing until layout has sized the view). Returns whether anything changed.</summary>
    bool Update();

    /// <summary>
    /// After layout: record the rows' heights. Returns whether the list needs laying out again: a row's height
    /// differed from what was assumed, the view was just sized for the first time, or it grew past its rows.
    /// </summary>
    bool Measure();

    /// <summary>
    /// A scroll to an index asked for since the last frame: where it takes the view from <paramref name="from"/>, or null.
    /// One asked for before the view has a size waits until it has.
    /// </summary>
    (Point To, bool Animate)? TakeRequest(Point from);

    /// <summary>The view was told another place since: what the list was asked to show is given up.</summary>
    void DropRequest();

    void Dispose();

    /// <summary>What the rows kept for reuse inherit has changed: drop their texts' glyphs, as was done for the rows that show.</summary>
    void ReshapeParked();

    /// <summary>For <see cref="SignalWindow.CheckInvariants"/>: a row kept for reuse that is still linked into the tree, or default.</summary>
    Node ParkedInTree();

    /// <summary>How far above where layout has it a row belongs: one kept for focus whose place is above the list's origin.</summary>
    float AboveOrigin(int row);

    /// <summary>How many items there are, with rows or without.</summary>
    int ItemCount { get; }

    /// <summary>Which item a row shows, by the row's node, or -1 if the list has no such row now.</summary>
    int ItemOf(int row);

    /// <summary>What the list shows, if it starts over by that.</summary>
    ListSubject? Subject { set; }

    /// <summary>Whether the list has gone back to its start, to show another thing, since it last made rows.</summary>
    bool StartedOver { get; }

    /// <summary>How often the list has gone back to its start, to show another thing.</summary>
    int Starts { get; }

    /// <summary>Whether the next frame puts the list at a place of its own: what the app sent it to, or the start of another thing. An item that only takes focus isn't shown instead.</summary>
    bool IsSent { get; }

    /// <summary>Goes back to the start, or to the item asked for in the same change if <paramref name="keepsAsked"/>.</summary>
    void StartOver(bool keepsAsked);
}

/// <summary>
/// Represents a scrolling list that makes rows only for the items in view, and a few either side, however long the list
/// is.
/// </summary>
/// <typeparam name="T">The type of the list's items.</typeparam>
/// <remarks>
/// <para>A fixed set of rows is reused as it scrolls: a row leaving one end is given the item coming in at the other,
/// so a scroll frame binds new values into existing nodes and allocates nothing.</para>
/// <para>Rows may differ in height. Each is assumed <c>rowHeight</c> tall until it has been laid out, and then its own
/// height is kept. When a row measures differently, the view is moved by the difference above it, so what is on screen
/// stays still. A list whose rows are all <c>rowHeight</c> tall keeps no heights at all.</para>
/// <para>What is on screen stays still too when items come or go above it: the view follows the first item it shows, and the
/// rows go on showing their items, with whatever focus they hold. A list at its start stays there, so an item arriving at the
/// top shows. Items are told apart by equality. Given other items altogether, the list keeps its offset: say with
/// <see cref="StartsOverWith"/> what it shows, and it starts at the top of each thing.</para>
/// <para>The list's own node is the scroll view: size it with its style (<c>.H(…)</c>, <c>.FlexGrow()</c>), and space its
/// rows with <c>.Gap(…)</c>. With a greatest height alone (<c>.MaxH(…)</c>) it is as tall as its rows need, up to that.</para>
/// <para>Give it columns, with <c>.GridColsFill(160)</c> or <c>.GridCols(3)</c>, and it is a grid of cards that makes only
/// those in view. Each item takes one cell, in reading order, and a line of cards is as tall as its tallest, which
/// <c>itemSize</c> then estimates. When the number of columns changes, the first item in view stays at the top. Row tracks and
/// dense placement change nothing, and a list that runs sideways can't have columns.</para>
/// <para>A list that is to scroll across its rows too, as one of code that doesn't wrap, says so with
/// <c>.OverflowScroll()</c>. Its content is then as wide as the widest row laid out so far, and every row that stretches is as
/// wide as that. Rows that go make it narrower, and a list given other items finds it anew.</para>
/// <para>A <see cref="Orientation.Horizontal"/> list runs its items the way the tree reads and scrolls sideways; all of the
/// above holds with widths for heights.</para>
/// <para>A row with focus on it or inside it is kept when it scrolls out of view, where its item lies, and drawn
/// nowhere. Typing goes on reaching its item, assistive technology keeps its place, and the arrow keys step on from it.
/// Once focus has left it, the next scroll reuses it. If its item leaves the list, focus moves out of it first.</para>
/// <para>A row's own signals stay with the row, not the item. State that should follow an item as rows are reused
/// (expanded, checked) belongs in a <see cref="RowState{T, TKey, TValue}"/>.</para>
/// </remarks>
public sealed class VirtualList<T> : IStyledNode, IVirtualList, IListLayout
{
    sealed class Slot
    {
        public Owner Owner;
        public Node Node;
        public readonly VirtualRow<T> Row = new();

        /// <summary>The size along the list its item was laid out at, or 0 before it has been.</summary>
        public double Size;

        /// <summary>Whether the list was made larger across for the row, and the row hasn't fitted since with the item it shows.</summary>
        public bool Widened;
    }

    /// <summary>A place in the content that stays with an item: so many pixels past where it starts.</summary>
    readonly record struct Place(int Index, double Into);

    /// <summary>A node in a row, and how far past the row's start it is.</summary>
    readonly record struct Mark(int Id, int Gen, float At);

    /// <summary>
    /// What shows first in the row at the top of the view, as it was before a layout. If some of it goes, the rest still
    /// tells how far the row's content has moved.
    /// </summary>
    [System.Runtime.CompilerServices.InlineArray(Capacity)]
    struct Marks
    {
        public const int Capacity = 4;
        Mark _first;
    }

    sealed class Rows : Segment;

    readonly Func<VirtualRow<T>, Node> _build;

    /// <summary>What owned the code that made the list. Rows are made by frames, later, as if inside it.</summary>
    readonly Owner _home;
    readonly float _estimate;
    readonly int _overscan;
    readonly bool _horizontal;
    readonly Node _node, _top, _bottom, _gap;
    readonly Rows _rows = new();
    readonly List<Slot> _active = new(), _next = new();
    readonly Stack<Slot> _spare = new();
    Slot? _kept;
    int _keptAt;

    IReadOnlyList<T> _items = Array.Empty<T>();
    int _count, _first;

    /// <summary>How many items each line holds, and the space between lines. Heights and offsets are those of lines.</summary>
    int _columns = 1;
    float _between;

    /// <summary>The item kept at the top of the view as the number of columns changes, and where the view was put for it.</summary>
    (int Index, double At)? _pinned;

    /// <summary>
    /// Where layout starts the list's content, down from its top, so that what shows is never far from it. A float holds
    /// every quarter of a pixel up to 4 million only, and at 33 million every fourth pixel: scrolling by less did nothing there,
    /// and rows had nowhere to be but on one. It is 0 for all but very long lists, and a whole number of <see cref="Stretch"/>es.
    /// </summary>
    float _origin;

    /// <summary>How far above where layout has it the row kept for its focus belongs.</summary>
    float _keptAbove;

    /// <summary>The step the origin moves by: the view stays within two of it, where a float holds an eighth of a pixel.</summary>
    const double Stretch = 1 << 20;
    bool _stale = true;
    double[]? _heights;

    /// <summary>
    /// Whether the list stays at its end, whether its view was there when that was last asked, and where the end was then.
    /// </summary>
    bool _staysAtEnd, _atEnd;
    double _endAt;

    /// <summary>
    /// Whether the list has moved its view or counted its content anew since what watches the view was last told. If no
    /// layout follows, nothing else tells it.
    /// </summary>
    bool _untold;

    /// <summary>The item the view was sent to, and where the view was put for it, until what shows there has been measured.</summary>
    (int Index, ScrollAlign Align, double At)? _landing;

    /// <summary>What shows first in a row that the view's top cuts through, and the row.</summary>
    Marks _marks;
    int _markCount;
    Slot? _marked;

    /// <summary>The size of the list across the way it runs, when its rows were last measured.</summary>
    float _across;

    /// <summary>
    /// How much room its rows have needed across the list so far, where it scrolls that way too, if that is more than the view
    /// has; otherwise 0. The rows are given it, so that each is as wide as what the view scrolls over.
    /// </summary>
    float _extent;
    /// <summary>The room that every row needs across the list, where the app says so; below 0 where the rows are asked.</summary>
    float _told = -1;

    /// <summary>
    /// How many times what it is given a row needs that always needs more, as with a width of 110 %, or 1. The list grows for
    /// such a row once, and then only for one that needs more than this.
    /// </summary>
    float _outgrows = 1;

    /// <summary>Whether the columns or the space between lines have changed since the rows were last measured.</summary>
    bool _rearranged;

    /// <summary>Whether the list has gone. What an app does as a row comes or leaves can have closed the window.</summary>
    bool _gone;

    /// <summary>Whether the last layout found every row as tall as the list had it.</summary>
    bool _settled = true;

    /// <summary>The array the heights were last kept in, for the next ones: a list whose count or columns keep changing makes no new one.</summary>
    double[]? _heightsMade;
    (int Index, ScrollAlign Align, bool Animate)? _request;
    ListSubject? _subject;

    /// <summary>Whether the list has gone back to its start, to show another thing, and has made no rows of it yet, as while its items load.</summary>
    bool _startedOver;
    int _starts;

    VirtualList(float itemSize, int overscan, Orientation orientation, Func<VirtualRow<T>, Node> build)
    {
        if (!(itemSize > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(itemSize), "Iodine: Rows need a size to assume, above zero.");
        }

        _estimate = itemSize;
        _overscan = Math.Max(0, overscan);
        _horizontal = orientation == Orientation.Horizontal;
        _build = build;
        var store = UiStore.Current;
        _home = store.Graph.CurrentOwnerHandle;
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
        _gap = UI.Div();
        store.MutableStyle(_top).FlexShrink = 0;
        store.MutableStyle(_bottom).FlexShrink = 0;
        store.MutableStyle(_gap).FlexShrink = 0;
        store.AddChild(_node, _top);
        store.AddSegment(_node, _rows);
        store.AddChild(_node, _bottom);
        store.Tree.CountOwnLength(_node.Id);
        store.VirtualLists.Add(this);
        Reactive.OnCleanupInTurn(this, static s => ((VirtualList<T>)s).Dispose());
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

    /// <inheritdoc />
    /// <remarks>The node is the scroll view holding the rows.</remarks>
    public Node Node => _node;

    /// <inheritdoc />
    public ref Style StyleRef => ref _node.StyleRef;

    ref Style IStyled.Declare(Declared properties) => ref _node.Store.DeclareStyle(_node, properties);

    bool IStyled.IsRightToLeft => _node.Store.Tree.IsRightToLeft(_node.Store.Check(_node));

    /// <summary>Converts a virtual list to its scroll view's node.</summary>
    /// <param name="list">The list.</param>
    /// <returns>The scroll view holding the rows.</returns>
    public static implicit operator Node(VirtualList<T> list) => list._node;

    /// <inheritdoc />
    public int Count => _count;

    /// <inheritdoc />
    /// <remarks>It follows the list's width from the first frame that lays the list out.</remarks>
    public int Columns => _columns;

    /// <inheritdoc />
    public (int First, int End) Rendered => (_first, _first + _active.Count);

    int IVirtualList.ItemCount => _count;

    int IVirtualList.ItemOf(int row)
    {
        for (int k = 0; k < _active.Count; k++)
        {
            if (_active[k].Node.Id == row)
            {
                return _first + k;
            }
        }

        return _kept is { } kept && kept.Node.Id == row ? _keptAt : -1;
    }

    /// <summary>Gets the number of rows made so far, in view or kept for reuse.</summary>
    /// <value>The number of rows.</value>
    public int RowCount => _active.Count + _spare.Count + (_kept is null ? 0 : 1);

    /// <summary>Gets which way the list runs.</summary>
    /// <value>The list's orientation.</value>
    public Orientation Orientation => _horizontal ? Orientation.Horizontal : Orientation.Vertical;
    void IVirtualList.ReshapeParked()
    {
        foreach (var slot in _spare)
        {
            if (slot.Node.IsAlive)
            {
                _node.Store.ReshapeBelow(slot.Node.Id);
            }
        }
    }

    Node IVirtualList.ParkedInTree()
    {
        if (_stale)
        {
            return default;
        }

        foreach (var s in _spare)
        {
            if (s.Node.IsAlive && s.Node.Store.Tree.Parent(s.Node.Id) != 0)
            {
                return s.Node;
            }
        }

        return default;
    }

    /// <summary>Scrolls to the list's end, which one that stays at its end then keeps in view.</summary>
    /// <param name="animate">Whether the view glides there.</param>
    /// <remarks>
    /// The end is that of the next frame, with whatever has been added to the items by then. <see cref="Count"/> still says
    /// how many there were until the handler that added one has returned.
    /// </remarks>
    public void ScrollToEnd(bool animate = false) => ScrollToIndex(int.MaxValue, ScrollAlign.End, animate);

    /// <summary>Keeps the list at its end while the view is there, as a chat or a log does. It opens at its end too.</summary>
    /// <param name="stays">Whether the list does so.</param>
    /// <returns>The list, for chaining.</returns>
    /// <remarks>
    /// <para>The end stays in view as items come, as rows grow or shrink and as the view is resized. Once a person scrolls
    /// away from it, what shows stays instead, until they are back at the end.</para>
    /// <para>Items that come at the start go above what shows, even at the list's start, where another list would show them.
    /// </para>
    /// </remarks>
    public VirtualList<T> StayAtEnd(bool stays = true)
    {
        (_staysAtEnd, _atEnd) = (stays, stays && (_atEnd || _active.Count == 0));
        return this;
    }

    /// <summary>Has the list start over, at its top, when what it shows is another thing: another document, folder or conversation.</summary>
    /// <typeparam name="TSubject">The type of what tells one thing from another.</typeparam>
    /// <param name="subject">Says what the list shows, read as a signal: the document, or its name or key.</param>
    /// <returns>The list, for chaining.</returns>
    /// <remarks>
    /// <para>The list starts over, as by <see cref="StartOver()"/>, each time <paramref name="subject"/> gives a value that isn't equal
    /// to the last one. More items of the same thing, or fewer, leave it where it is, as does its first value.</para>
    /// <para>What is asked for in the change that brings the other thing shows instead, whether before the change or after it: an
    /// item, with <see cref="ScrollToIndex"/>, as when a document opens at a line, or a place, with <see cref="Node.ScrollTo"/>, as
    /// when it opens where it was left. Setting <see cref="Node.ScrollOffset"/> doesn't ask for a place, and is lost. With focus in
    /// the list, its current item is another one then, and stays out of view if it isn't in the place that shows.</para>
    /// <para>Change the items in the same batch. Where they load first, empty the list until they come: with the last thing's items
    /// still in it, a selectable list would take what comes for a change to those, and go to the item in the place of the one that
    /// had focus.</para>
    /// </remarks>
    public VirtualList<T> StartsOverWith<TSubject>(Func<TSubject> subject)
    {
        ListLayoutExtensions.StartsOverWith(this, subject);
        return this;
    }

    /// <summary>Says how much room every row needs across the list, for a list that scrolls that way too and whose rows are all as wide, as a table's are.</summary>
    /// <param name="size">The least width of a row with its margins, in pixels, read as a signal: the height where the list runs sideways.</param>
    /// <returns>The list, for chaining.</returns>
    /// <remarks>
    /// Without it, the list is as wide as the widest row laid out so far, which scrolling never makes narrower. With it, the
    /// content is as wide as said, or as the view where that is wider, whichever rows show, and the rows aren't asked.
    /// </remarks>
    public VirtualList<T> RowsAcross(Func<float> size)
    {
        Reactive.Bind(this, size, static (list, told) =>
        {
            list._told = MathF.Max(0, told);
            list.SetExtent(list.ScrollsAcross() ? list._told : 0);
        });
        return this;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The list scrolls on the next frame, to an item that may have no row yet. The view ends with the item just where
    /// <paramref name="align"/> puts it, whatever the heights of the rows around it turn out to be.
    /// </remarks>
    public void ScrollToIndex(int index, ScrollAlign align = ScrollAlign.Nearest, bool animate = false)
    {
        _request = (index, align, animate);
        NoteAsked(toPlace: false);

        _node.Store.FindWindow(_node.Id)?.PlaceAsked(_node, default, animate: false);
        _node.Store.InvalidatePaint(_node.Id);
    }

    /// <inheritdoc />
    /// <remarks>
    /// It goes back to the start of both of the ways it scrolls, at once, and one that stays at its end (<see cref="StayAtEnd"/>) to
    /// its end. A scroll under way stops, and the sizes its rows were measured at are forgotten with the items they were of.
    /// </remarks>
    public void StartOver() => StartOver(keepsAsked: false);

    void StartOver(bool keepsAsked)
    {
        if (!_node.IsAlive)
        {
            return;
        }

        bool asked = keepsAsked && _subject?.Asked == _node.Store.Graph.Flushes, toPlace = asked && _subject!.ToPlace;
        (int, ScrollAlign, bool)? to = asked && _request is not null ? _request
            : _staysAtEnd && !toPlace ? (int.MaxValue, ScrollAlign.End, false) : null;
        if (!toPlace)
        {
            _node.ScrollTo(default);
            if (_subject is { } subject)
            {
                (subject.Asked, subject.ToPlace) = (asked ? _node.Store.Graph.Flushes : -1, false);
            }
        }

        (_request, _pinned, _landing, _heights) = (to, null, null, null);
        (_atEnd, _settled, _stale, _startedOver) = (false, false, true, true);
        _starts++;
        if (_told < 0 && _extent != 0)
        {
            SetExtent(0);
        }

        _node.Store.Tree.MarkDirty(_node.Id);
    }

    void NoteAsked(bool toPlace)
    {
        if (_subject is { } subject)
        {
            (subject.Asked, subject.ToPlace) = (_node.Store.Graph.Flushes, toPlace);
        }
    }

    void IVirtualList.StartOver(bool keepsAsked) => StartOver(keepsAsked);

    bool IVirtualList.IsSent => _request is not null || ((IVirtualList)this).StartedOver;

    ListSubject? IVirtualList.Subject { set => _subject = value; }

    bool IVirtualList.StartedOver
    {
        get
        {
            _subject?.Look();
            return _startedOver;
        }
    }

    int IVirtualList.Starts => _starts;

    /// <inheritdoc />
    /// <remarks>The offset is from the top of the list's content, or sideways from where it starts.</remarks>
    public float OffsetOf(int index) => (float)(index >= _count ? Extent : Offset(LineOf(Math.Max(0, index))));

    /// <inheritdoc />
    /// <remarks>The offset is from the top of the list's content, or sideways from where it starts.</remarks>
    public int IndexAtOffset(float offset) => IndexAt(offset);

    /// <inheritdoc />
    /// <remarks>The size is the view's height, or sideways its width.</remarks>
    public float ViewportSize => Viewport();

    void SetItems(IReadOnlyList<T> items)
    {
        _subject?.Look();
        LookForEnd();
        _settled = false;
        var (seen, by) = Follow(items);
        var view = seen < 0 ? default : new Place(seen, Along(_node.Store.ScrollOf(_node.Id)) - Offset(LineOf(seen)));
        var glide = seen < 0 ? null : Gliding();
        double extent = Extent;
        _pinned = null;
        _items = items;
        int? moved = seen >= 0 ? by : items.Count == _count && (_extent == 0 || _told >= 0) ? 0 : MovedInPlace(items);
        KeepHeights(items.Count, moved ?? (items.Count == _count ? 0 : null));
        KeepExtent(items.Count, moved is not null);
        _count = items.Count;
        _stale = true;
        using (Reactive.BatchScope())
        {
            MoveRows(by);
            if (!_gone && _kept is { } kept)
            {
                var item = kept.Row.ItemSignal.Peek();
                int at = _keptAt < _count && EqualityComparer<T>.Default.Equals(items[_keptAt], item) ? _keptAt : IndexOf(items, item);
                if (at >= 0 && Holds(kept, RowHoldingFocus()))
                {
                    _keptAt = at;
                    kept.Row.IndexSignal.Set(at);
                    int k = at - _first;
                    if (k >= 0 && k < _active.Count)
                    {
                        var displaced = _active[k];
                        (_active[k], _kept) = (kept, null);
                        _spare.Push(displaced);
                        Leave(displaced);
                    }
                }
                else
                {
                    _kept = null;
                    _spare.Push(kept);
                    LetGoOfFocus(kept);
                    Leave(kept);
                }
            }

            for (int k = 0; k < _active.Count; k++)
            {
                var row = _active[k];
                int i = _first + k;
                bool stays = i < _count && EqualityComparer<T>.Default.Equals(row.Row.ItemSignal.Peek(), items[i]);
                if (!stays)
                {
                    row.Widened = false;
                    LetGoOfFocus(row);
                }

                if (stays || i < _count && row.Row.IsSame(items[i]))
                {
                    row.Row.Leave(stays);
                }
                else
                {
                    Leave(row);
                }
            }

            for (int k = 0; k < _active.Count; k++)
            {
                int i = _first + k;
                if (i >= _count)
                {
                    continue;
                }

                var row = _active[k].Row;
                row.IndexSignal.Set(i);
                row.ItemSignal.Set(items[i]);
                row.Arrive();
            }
        }

        if (_gone)
        {
            return;
        }

        if (seen >= 0)
        {
            for (int i = Math.Max(_first, LineOf(seen + by) * _columns), end = Math.Min(_first + _active.Count, _count); i < end;)
            {
                int line = LineOf(i);
                double size = 0;
                for (; i < end && LineOf(i) == line; i++)
                {
                    size = Math.Max(size, _active[i - _first].Size);
                }

                if (size > 0 && Math.Abs(size - Height(line)) > 0.01)
                {
                    SetHeight(line, size);
                }
            }

            _node.Store.Tree.GrowContent(_node.Id, _horizontal, (float)(Extent - extent));
            Return(view with { Index = seen + by }, glide is { } to ? to with { Index = Math.Clamp(to.Index + by, 0, Math.Max(0, _count - 1)) } : null);
        }

        _landing = _landing is { } l && seen >= 0 ? l with { Index = Math.Clamp(l.Index + by, 0, Math.Max(0, _count - 1)) } : null;
        Hold();
        if (_node.IsAlive)
        {
            _node.Store.Tree.MarkDirty(_node.Id);
        }
    }

    /// <summary>
    /// The first item in view that a new list still has beside the item after it, and how many places it moved; or -1 when
    /// the view has nothing to follow. A list at its start stays at its start, so what arrives at the top shows there, unless
    /// it stays at its end; one sorted another way, or of other items, stays at its offset. As many items as came or went,
    /// however many, are tried first, and then every distance up to 10,000, as a list of other items has none to find.
    /// </summary>
    (int Seen, int By) Follow(IReadOnlyList<T> items)
    {
        const int Tries = 3, Farthest = 10_000;
        double y = _active.Count == 0 || !_node.IsAlive ? 0 : Along(_node.Store.ScrollOf(_node.Id));
        if ((y <= 0 && !_staysAtEnd) || _startedOver || _active.Count == 0 || _count == 0 || items.Count == 0)
        {
            return (-1, 0);
        }

        int first = Math.Max(IndexAt(y), _first), end = Math.Min(_first + _active.Count, _count), grown = items.Count - _count;
        for (int i = first; i < end && i < first + Tries; i++)
        {
            if (Beside(items, i, i, end))
            {
                return (i, 0);
            }

            if (Beside(items, i + grown, i, end))
            {
                return (i, grown);
            }
        }

        for (int i = first; i < end && i < first + Tries; i++)
        {
            for (int away = 1; away < Math.Min(items.Count, Farthest); away++)
            {
                if (Beside(items, i + away, i, end))
                {
                    return (i, away);
                }

                if (Beside(items, i - away, i, end))
                {
                    return (i, -away);
                }
            }
        }

        return (-1, 0);
    }

    /// <summary>How many places the items the rows show moved, where the view follows none: none or as many as came or went, or <see langword="null"/> when it is neither.</summary>
    int? MovedInPlace(IReadOnlyList<T> items)
    {
        if (_active.Count == 0 || _count == 0 || _first >= _count)
        {
            return null;
        }

        int end = Math.Min(_first + _active.Count, _count), grown = items.Count - _count;
        return Beside(items, _first, _first, end) ? 0 : Beside(items, _first + grown, _first, end) ? grown : null;
    }

    /// <summary>
    /// Whether a new list has, at <paramref name="at"/>, the item now at <paramref name="i"/>, followed by the one that
    /// follows it now. The rows know what the items were: the app may have changed the old list in place.
    /// </summary>
    bool Beside(IReadOnlyList<T> items, int at, int i, int end)
    {
        if (at < 0 || at >= items.Count || !Same(at, i))
        {
            return false;
        }

        return i + 1 < end ? at + 1 < items.Count && Same(at + 1, i + 1) : i == _first || (at > 0 && Same(at - 1, i - 1));

        bool Same(int to, int from) => EqualityComparer<T>.Default.Equals(items[to], _active[from - _first].Row.ItemSignal.Peek());
    }

    /// <summary>The rows go on showing their items, <paramref name="by"/> places along. Those whose place is before the start are put aside.</summary>
    void MoveRows(int by)
    {
        _first += by;
        while (_first < 0 && _active.Count > 0)
        {
            var gone = _active[0];
            _active.RemoveAt(0);
            _spare.Push(gone);
            _first++;
            LetGoOfFocus(gone);
            Leave(gone);
        }

        _first = Math.Max(0, _first);
    }

    /// <summary>The place that stays with the first item of the line at an offset.</summary>
    Place PlaceAt(double y)
    {
        int i = IndexAt(y);
        return new Place(i, y - Offset(LineOf(i)));
    }

    /// <summary>
    /// The view's own place, told from the first row in it that has been laid out before. One that a scroll up has just
    /// brought in may be any height, and what was on screen would jump by the difference.
    /// </summary>
    Place PlaceOfShown(double y)
    {
        double end = y + Viewport();
        for (int i = Math.Max(IndexAt(y), _first); i < _first + _active.Count && Offset(LineOf(i)) is var at && at < end; i++)
        {
            if (_active[i - _first] is { Size: > 0 } slot)
            {
                return new Place(i, y - at + MovedWithin(slot));
            }
        }

        return PlaceAt(y);
    }

    /// <summary>
    /// Before a layout: note what shows first in the row that the view's top cuts through. A picture that comes above it in
    /// that row then goes up out of view, rather than pushing down what is being read.
    /// </summary>
    void NoteMarks(double y)
    {
        (_marked, _markCount) = (null, 0);
        int i = IndexAt(y);
        if (y <= 0 || _columns > 1 || i < _first || i >= _first + _active.Count || _active[i - _first] is not { Size: > 0 } slot)
        {
            return;
        }

        _marked = slot;
        Look(_node.Store.Tree, slot.Node.Id, 0, (float)(y - Offset(i)));

        void Look(LayoutTree tree, int parent, float at, float top)
        {
            for (int c = tree.FirstChild(parent); c != 0 && _markCount < Marks.Capacity; c = tree.NextSibling(c))
            {
                ref readonly var st = ref tree.StyleOf(c);
                if (st.Hidden || st.Position != Position.Relative)
                {
                    continue;
                }

                ref readonly var box = ref tree.Box(c);
                float size = _horizontal ? box.Width : box.Height, start = at + (_horizontal ? Leading(tree, parent, c) : box.Y);
                if (size <= 0 || start + size <= top)
                {
                    continue;
                }

                if (tree.FirstChild(c) != 0)
                {
                    Look(tree, c, start, top);
                }
                else if (start >= top)
                {
                    _marks[_markCount++] = new Mark(c, _node.Store.NodeOf(c).Gen, start);
                }
            }
        }
    }

    /// <summary>How far what shows first in the row at the top of the view has moved within it since it was noted.</summary>
    float MovedWithin(Slot slot)
    {
        if (slot != _marked)
        {
            return 0;
        }

        var tree = _node.Store.Tree;
        for (int k = 0; k < _markCount; k++)
        {
            float at = 0;
            int n = tree.IsLive(_marks[k].Id, _marks[k].Gen) ? _marks[k].Id : 0;
            while (n != 0 && n != slot.Node.Id && !tree.StyleOf(n).Hidden)
            {
                int parent = tree.Parent(n);
                at += _horizontal && parent != 0 ? Leading(tree, parent, n) : tree.Box(n).Y;
                n = parent;
            }

            if (n == slot.Node.Id)
            {
                return at - _marks[k].At;
            }
        }

        return 0;
    }

    /// <summary>How far a box in a row of a sideways list is from where the box around it starts.</summary>
    float Leading(LayoutTree tree, int parent, int child) =>
        tree.IsRightToLeft(_node.Id) ? tree.Box(parent).Width - tree.Box(child).X - tree.Box(child).Width : tree.Box(child).X;

    /// <summary>Where a scroll under way is going, as a place that stays with an item.</summary>
    Place? Gliding() => _node.Store.GlideTarget(_node.Id) is { } target ? PlaceAt(Along(target)) : null;

    /// <summary>Put the view back at a place once sizes or items before it have changed, and a scroll under way on course for its own.</summary>
    void Return(Place view, Place? glide)
    {
        var store = _node.Store;
        var from = store.ScrollOf(_node.Id);
        ScrollAlong(store, Math.Max(0, Offset(LineOf(view.Index)) + view.Into));
        if (glide is { } to)
        {
            store.MoveGlide(_node.Id, PointAlong(from, Math.Max(0, Offset(LineOf(to.Index)) + to.Into)));
        }
    }

    /// <summary>The furthest the view scrolls, from the sizes the list has for its items.</summary>
    double End => Math.Max(0, Extent - Viewport());

    /// <summary>
    /// Before anything changes what the view holds: note whether it is at its end, or gliding there. It is if nothing has
    /// moved it since it was put there, whatever has changed around it. If something has moved it from the item it was sent
    /// to, that is over.
    /// </summary>
    void LookForEnd()
    {
        if (!_node.IsAlive)
        {
            return;
        }

        var store = _node.Store;
        double at = Along(store.GlideTarget(_node.Id) ?? store.ScrollOf(_node.Id));
        if (_landing is { } l && Math.Abs(at - l.At) > 0.5f)
        {
            _landing = null;
        }

        if (!_settled)
        {
            _atEnd &= at == _endAt;
            return;
        }

        if (!_staysAtEnd || (_atEnd && at == _endAt))
        {
            _atEnd &= _staysAtEnd;
            return;
        }

        var content = store.Tree.ContentSize(_node.Id);
        ref readonly var box = ref store.Tree.Box(_node.Id);
        (_atEnd, _endAt) = (at >= (_horizontal ? content.Width - box.Width : _origin + (double)content.Height - box.Height) - 0.5, at);
    }

    /// <summary>Put the view at the list's end, or where the item it was sent to now is, if it is kept at either.</summary>
    void Hold()
    {
        var store = _node.Store;
        float view = Viewport();
        if (view <= 0 || (!_atEnd && _landing is null))
        {
            return;
        }

        double at = _atEnd ? Held(End) : LandingOf(_landing!.Value.Index, _landing.Value.Align, view);
        CountContent(view);
        if (store.GlideTarget(_node.Id) is { } to)
        {
            store.MoveGlide(_node.Id, PointAlong(to, at));
        }
        else
        {
            ScrollAlong(store, at);
        }

        (_endAt, _landing) = (at, _landing is { } l ? l with { At = at } : null);
    }

    /// <summary>The offset that shows an item by <paramref name="align"/>, which is not <see cref="ScrollAlign.Nearest"/>.</summary>
    double LandingOf(int index, ScrollAlign align, float view)
    {
        int line = LineOf(index);
        double spare = _count == 0 ? 0 : view - Height(line);
        return Held(Math.Clamp(Offset(line) - (align == ScrollAlign.Start ? 0 : align == ScrollAlign.End ? spare : spare / 2), 0, End));
    }

    /// <summary>
    /// Count the content as long as the list has it, before the layout that will find it so. That can be news with no layout
    /// to follow: one adds the same heights up in another order, and rounds them otherwise.
    /// </summary>
    void CountContent(float view)
    {
        var tree = _node.Store.Tree;
        var content = tree.ContentSize(_node.Id);
        ref readonly var box = ref tree.Box(_node.Id);
        double around = (_horizontal ? box.Width : box.Height) - view, was = _horizontal ? content.Width : content.Height;
        tree.GrowContent(_node.Id, _horizontal, (float)(Extent - _origin + around - was));
        _untold |= tree.ContentSize(_node.Id) != content;
    }

    /// <summary>
    /// Follow the list's style: how many columns fit it, and the space between its lines. The first item in view stays at the
    /// top, the same one for as long as nothing but the columns moves the view, so a window made narrow and wide again shows
    /// what it did.
    /// </summary>
    void Arrange(int columns, float between)
    {
        var store = _node.Store;
        double y = Along(store.ScrollOf(_node.Id));
        bool follows = y > 0 && _count > 0;
        var view = !follows ? default : _pinned is { } p && p.At == y && Tops(p.Index, y) ? new Place(p.Index, y - Offset(LineOf(p.Index))) : PlaceAt(y);
        var glide = follows ? Gliding() : null;
        double extent = Extent, height = follows ? Height(LineOf(view.Index)) : 0;
        if (columns != _columns)
        {
            _heights = null;
            store.MutableStyle(_top).GridColumn = store.MutableStyle(_bottom).GridColumn = store.MutableStyle(_gap).GridColumn = new GridPlacement(1, (short)columns);
        }

        (_columns, _between, _stale, _rearranged) = (columns, between, true, true);
        if (follows)
        {
            store.Tree.GrowContent(_node.Id, _horizontal, (float)(Extent - extent));
            Return(Resized(view, height), glide);
            _pinned = (view.Index, Along(store.ScrollOf(_node.Id)));
        }
    }

    /// <summary>
    /// Whether item <paramref name="index"/> is in the line that the view's top cuts through. One kept at the top isn't
    /// any more once a key has scrolled on.
    /// </summary>
    bool Tops(int index, double y)
    {
        int line = LineOf(index);
        double into = y - Offset(line);
        return into > -0.5 && into < Height(line) + _between;
    }

    /// <summary>
    /// A place whose line was <paramref name="height"/> tall, with as large a share of the line above the view as then. The
    /// same number of pixels of a line of pictures, which is lower in a narrower list, could be more than all of it.
    /// </summary>
    Place Resized(Place place, double height)
    {
        double now = Height(LineOf(place.Index));
        return height <= 0 || place.Into <= 0 ? place : place with { Into = place.Into < height ? place.Into / height * now : place.Into - height + now };
    }

    /// <summary>The columns and the space between lines the list's style and width give it now.</summary>
    (int Columns, float Between) Arrangement()
    {
        var tree = _node.Store.Tree;
        ref readonly var st = ref tree.StyleOf(_node.Id);
        if (st.Display != Display.Grid)
        {
            return (1, _horizontal ? st.ColumnGap : st.RowGap);
        }

        if (_horizontal)
        {
            throw new InvalidOperationException("Iodine: A list that runs sideways can't have grid columns. Make a list that runs down, or leave the columns out.");
        }

        if (st.AutoFlow != GridAutoFlow.Row || st.AutoRows != GridTrack.Auto || st.Rows != default)
        {
            ref var own = ref _node.Store.MutableStyle(_node);
            (own.AutoFlow, own.AutoRows, own.Rows) = (GridAutoFlow.Row, GridTrack.Auto, default);
        }

        return (GridLayout.ColumnsOf(tree, _node.Id), st.RowGap);
    }

    int LineOf(int index) => index / _columns;

    int Lines => (_count + _columns - 1) / _columns;

    /// <summary>How long the list's content is.</summary>
    double Extent => Span(0, Lines);

    /// <summary>The height of a line.</summary>
    double Height(int line) => _heights == null ? _estimate : Prefix(line + 1) - Prefix(line);

    /// <summary>Where a line starts: the total height of those before it, with the space after each.</summary>
    double Offset(int line) => (_heights == null ? (double)line * _estimate : Prefix(line)) + ((double)line * _between);

    /// <summary>The space lines [<paramref name="from"/>, <paramref name="to"/>) take, from the first one's start to the last one's end.</summary>
    double Span(int from, int to) => to <= from ? 0 : Offset(to) - Offset(from) - _between;

    double Prefix(int i)
    {
        double sum = 0;
        for (var h = _heights!; i > 0; i -= i & -i)
        {
            sum += h[i];
        }

        return sum;
    }

    /// <summary>
    /// The list is about to have <paramref name="count"/> items, those that stay <paramref name="moved"/> places along: the
    /// heights measured go with them. Lines that come are as tall as the estimate. Where the items went isn't known, or
    /// they no longer share the lines they did, all are.
    /// </summary>
    void KeepHeights(int count, int? moved)
    {
        if (_heights == null)
        {
            return;
        }

        if (moved is not { } by || by % _columns != 0)
        {
            _heights = null;
            return;
        }

        int was = Lines, now = (count + _columns - 1) / _columns, shift = by / _columns;
        if (shift == 0 && now <= was)
        {
            return;
        }

        if (_heights.Length <= now)
        {
            Array.Resize(ref _heights, now + 1 + (now / 4));
            _heightsMade = _heights;
        }

        var h = _heights;
        if (shift == 0)
        {
            for (int k = was + 1; k <= now; k++)
            {
                h[k] = _estimate + Prefix(k - 1) - Prefix(k - (k & -k));
            }

            return;
        }

        for (int k = was; k > 0; k--)
        {
            int parent = k + (k & -k);
            if (parent <= was)
            {
                h[parent] -= h[k];
            }
        }

        int from = Math.Max(0, -shift), to = Math.Max(0, shift), kept = Math.Max(0, Math.Min(was - from, now - to));
        Array.Copy(h, from + 1, h, to + 1, kept);
        h.AsSpan(1, Math.Min(to, now)).Fill(_estimate);
        h.AsSpan(Math.Min(to + kept, now) + 1, now - Math.Min(to + kept, now)).Fill(_estimate);
        for (int k = 1; k <= now; k++)
        {
            int parent = k + (k & -k);
            if (parent <= now)
            {
                h[parent] += h[k];
            }
        }
    }

    /// <summary>
    /// The list is about to have <paramref name="count"/> items. The widest row may be among those that went, so the rows in
    /// view say again how much room they need; if the others stay, there is no less of it than keeps the view where it is.
    /// Items that only come take none away.
    /// </summary>
    void KeepExtent(int count, bool stay)
    {
        if (_extent == 0 || _told >= 0 || (stay && count >= _count))
        {
            return;
        }

        var scroll = _node.Store.ScrollOf(_node.Id);
        float at = MathF.Abs(_horizontal ? scroll.Y : scroll.X);
        SetExtent(stay && at > 0 ? MathF.Min(_extent, at + Breadth()) : 0);
    }

    void SetExtent(float extent)
    {
        _extent = extent;
        _outgrows = extent == 0 ? 1 : _outgrows;
        _node.Store.Tree.SetExtentAcross(_node.Id, extent);
    }

    bool ScrollsAcross()
    {
        ref readonly var st = ref _node.Store.Tree.StyleOf(_node.Id);
        return (_horizontal ? st.OverflowY : st.OverflowX) == Overflow.Scroll && st.Display != Display.Grid;
    }

    /// <summary>
    /// After a layout: if a row needs more room across the list than there is, and the list scrolls that way, the rows are given
    /// it. Returns whether they were, so that the list has to be laid out again.
    /// </summary>
    bool Widen()
    {
        var tree = _node.Store.Tree;
        ref readonly var st = ref tree.StyleOf(_node.Id);
        bool scrolls = ScrollsAcross();
        if (!scrolls || _told >= 0)
        {
            float told = scrolls ? _told : 0;
            if (_extent == told)
            {
                return false;
            }

            SetExtent(told);
            return true;
        }

        float given = MathF.Max(_extent, Breadth()), most = given;
        foreach (var slot in _active)
        {
            float need = NeededAcross(tree, slot.Node.Id, in st);
            if (need <= given + 0.5f)
            {
                slot.Widened = false;
            }
            else if (slot.Widened)
            {
                _outgrows = MathF.Max(_outgrows, need / given);
            }
            else if (need > given * _outgrows + 0.5f)
            {
                slot.Widened = true;
                most = MathF.Max(most, need);
            }
        }

        if (most == given)
        {
            return false;
        }

        SetExtent(most);
        return true;
    }

    /// <summary>
    /// How much room a row needs across the list to hold what is in it, its margins included: as far as anything reaches, and
    /// the row's own padding after it.
    /// </summary>
    float NeededAcross(LayoutTree tree, int row, in Style list)
    {
        var reach = tree.ReachOf(row, out bool runsOut);
        ref readonly var st = ref tree.StyleOf(row);
        ref readonly var box = ref tree.Box(row);
        if (_horizontal)
        {
            float bottom = !runsOut || reach.Bottom <= box.Height ? box.Height : reach.Bottom + st.Padding.Bottom + st.BorderWidths.Bottom;
            return box.Y - list.Padding.Top - list.BorderWidths.Top + bottom + st.Margin.Bottom;
        }

        if (tree.IsRightToLeft(_node.Id))
        {
            float left = !runsOut || reach.Left >= 0 ? 0 : reach.Left - st.Padding.Left - st.BorderWidths.Left;
            return tree.Box(_node.Id).Width - list.Padding.Right - list.BorderWidths.Right - (box.X + left) + st.Margin.Left;
        }

        float right = !runsOut || reach.Right <= box.Width ? box.Width : reach.Right + st.Padding.Right + st.BorderWidths.Right;
        return box.X - list.Padding.Left - list.BorderWidths.Left + right + st.Margin.Right;
    }

    /// <summary>The room the view has across the list.</summary>
    float Breadth()
    {
        var tree = _node.Store.Tree;
        ref readonly var st = ref tree.StyleOf(_node.Id);
        return _horizontal
            ? tree.Box(_node.Id).Height - st.Padding.Vertical - st.BorderWidths.Vertical
            : tree.Box(_node.Id).Width - st.Padding.Horizontal - st.BorderWidths.Horizontal;
    }

    void SetHeight(int line, double height)
    {
        int lines = Lines;
        if (_heights == null)
        {
            if (_heightsMade is null || _heightsMade.Length <= lines)
            {
                _heightsMade = new double[lines + 1 + (_heightsMade is null ? 0 : lines / 4)];
            }

            var h = _heights = _heightsMade;
            Array.Clear(h, 0, lines + 1);
            for (int k = 1; k <= lines; k++)
            {
                h[k] += _estimate;
                int parent = k + (k & -k);
                if (parent <= lines)
                {
                    h[parent] += h[k];
                }
            }
        }
        double delta = height - Height(line);
        for (int k = line + 1; k <= lines; k += k & -k)
        {
            _heights[k] += delta;
        }
    }

    /// <summary>The first item of the line at offset <paramref name="y"/> from the top (clamped to the list).</summary>
    int IndexAt(double y) => LineAt(y) * _columns;

    /// <summary>The line at offset <paramref name="y"/> from the top (clamped to the list), the space after it included.</summary>
    int LineAt(double y)
    {
        if (_count == 0 || y <= 0)
        {
            return 0;
        }

        int lines = Lines;
        if (_heights == null)
        {
            return (int)Math.Min(lines - 1, y / (_estimate + _between));
        }

        int pos = 0;
        double left = y;
        for (int step = 1 << (31 - System.Numerics.BitOperations.LeadingZeroCount((uint)lines)); step > 0; step >>= 1)
        {
            int next = pos + step;
            if (next <= lines && _heights[next] + ((double)step * _between) is var taken && taken <= left)
            {
                pos = next;
                left -= taken;
            }
        }

        return Math.Min(lines - 1, pos);
    }

    /// <summary>
    /// Whether the style has a greatest size along the list, up to which one given no size is as long as its rows need, or a size. One
    /// that leaves no room may have been worked out from what the list holds, as a select's over its trigger is, and is again once it holds more.
    /// </summary>
    bool IsCapped
    {
        get
        {
            ref readonly var style = ref _node.Store.Tree.StyleOf(_node.Id);
            return _horizontal ? style.MaxWidth != Length.Auto || style.Width != Length.Auto : style.MaxHeight != Length.Auto || style.Height != Length.Auto;
        }
    }

    float Viewport()
    {
        var tree = _node.Store.Tree;
        ref readonly var st = ref tree.StyleOf(_node.Id);
        return _horizontal
            ? tree.Box(_node.Id).Width - st.Padding.Horizontal - st.BorderWidths.Horizontal
            : tree.Box(_node.Id).Height - st.Padding.Vertical - st.BorderWidths.Vertical;
    }

    /// <summary>How far the view is scrolled along the list, from where the list starts.</summary>
    double Along(Point scroll) => !_horizontal ? _origin + (double)scroll.Y : _node.Store.Tree.IsRightToLeft(_node.Id) ? -scroll.X : scroll.X;

    /// <summary>The place nearest <paramref name="at"/> that the view's offset can hold.</summary>
    double Held(double at) => _origin + (double)(float)(at - _origin);

    /// <summary><paramref name="scroll"/> with <paramref name="at"/> for its place along the list.</summary>
    Point PointAlong(Point scroll, double at) =>
        !_horizontal ? new Point(scroll.X, (float)(at - _origin)) : new Point((float)(_node.Store.Tree.IsRightToLeft(_node.Id) ? -at : at), scroll.Y);

    /// <summary>Scroll the view to <paramref name="at"/> along the list, keeping the other axis.</summary>
    void ScrollAlong(UiStore store, double at)
    {
        ref var scroll = ref store.ScrollRef(_node.Id);
        var to = PointAlong(scroll, at);
        if (to == scroll)
        {
            return;
        }

        if (_pinned is { } p)
        {
            _pinned = p.At == Along(scroll) ? p with { At = Held(at) } : null;
        }

        scroll = to;
        _untold = true;
        store.Tree.MarkMoved(_node.Id, MoveMarks.Scrolled);
    }

    /// <summary>The items [From, To) in the lines that a view <paramref name="view"/> tall at <paramref name="y"/> shows, those that show in its padding too.</summary>
    (int From, int To) Needed(double y, float view)
    {
        ref readonly var pad = ref _node.Store.Tree.StyleOf(_node.Id).Padding;
        var (before, after) = !_horizontal ? (pad.Top, pad.Bottom) : _node.Store.Tree.IsRightToLeft(_node.Id) ? (pad.Right, pad.Left) : (pad.Left, pad.Right);
        return (IndexAt(y - before), _count == 0 ? 0 : Math.Min(_count, (LineAt(y + view + after) + 1) * _columns));
    }

    /// <summary>
    /// More items than [<paramref name="from"/>, <paramref name="to"/>) when the rows just measured are smaller than assumed,
    /// as those without a row yet probably are too: then the next layout fills the view.
    /// </summary>
    (int From, int To) Widened(int from, int to)
    {
        int first = LineOf(_first), end = LineOf(_first + _active.Count + _columns - 1);
        if (_active.Count == 0 || _active[0].Size <= 0)
        {
            return (from, to);
        }

        double more = ((_estimate + _between) * (end - first) / Math.Max(1, Span(first, end) + _between)) - 1;
        if (more <= 0)
        {
            return (from, to);
        }

        int above = (int)Math.Ceiling(Math.Clamp(first - LineOf(from), 0, LineOf(to - from)) * more);
        int below = (int)Math.Ceiling(Math.Clamp(LineOf(to - 1) + 1 - end, 0, LineOf(to - from)) * more);
        return (Math.Max(0, from - (above * _columns)), Math.Min(_count, to + (below * _columns)));
    }

    /// <summary>Whether there is a row for each of the items [<paramref name="from"/>, <paramref name="to"/>).</summary>
    bool Covers(int from, int to) => _first <= from && _first + _active.Count >= to;

    bool IVirtualList.Update()
    {
        bool changed = Fill();
        if (_untold && _node.IsAlive)
        {
            _untold = false;
            _node.Store.ScrollMoved(_node.Id, byUser: false);
        }

        return changed;
    }

    /// <summary>Put the view where it belongs, and make rows for what it shows. Returns whether that took other rows.</summary>
    bool Fill()
    {
        if (!_node.IsAlive)
        {
            return false;
        }

        LookForEnd();
        var store = _node.Store;
        float view = Viewport();
        if (view <= 0)
        {
            if (_active.Count == 0 && IsCapped)
            {
                Spacers();
            }

            return false;
        }

        var (columns, between) = Arrangement();
        if (columns != _columns || between != _between)
        {
            Arrange(columns, between);
        }

        Hold();
        double y = Along(store.ScrollOf(_node.Id));
        double max = Math.Max(0, Extent - view);
        if (y > max || y < 0)
        {
            y = Math.Clamp(y, 0, max);
            ScrollAlong(store, y);
        }

        if (KeepOriginNear(y))
        {
            Hold();
            y = Along(store.ScrollOf(_node.Id));
        }

        NoteMarks(y);
        var (from, to) = Needed(y, view);
        if (!_stale && Covers(from, to))
        {
            return false;
        }

        (_stale, _startedOver) = (false, _startedOver && _count == 0);
        if (!_settled)
        {
            (from, to) = Widened(from, to);
        }

        int spare = (_overscan + _columns - 1) / _columns * _columns;
        store.Graph.RunAs(_home, static a => a.List.Assign(a.First, a.Last),
            (List: this, First: Math.Max(0, from - spare), Last: Math.Min(_count, to + spare)));
        return true;
    }

    /// <summary>
    /// Move where layout starts the content, if the view is far from it. Everything kept of the view's place goes with it, so
    /// nothing moves on screen.
    /// </summary>
    bool KeepOriginNear(double y)
    {
        if (_horizontal || (y - _origin <= 2 * Stretch && (_origin == 0 || y - _origin >= Stretch / 4)))
        {
            return false;
        }

        var store = _node.Store;
        float origin = (float)(Math.Max(0, Math.Floor((y / Stretch) - 0.5)) * Stretch);
        var glide = store.GlideTarget(_node.Id);
        bool atEnd = Along(glide ?? store.ScrollOf(_node.Id)) == _endAt, pinned = _pinned is { } p && p.At == y;
        store.MoveOrigin(_node.Id, origin - _origin);
        _origin = origin;
        _stale = true;
        if (glide is { } was)
        {
            float coarse = MathF.BitIncrement(MathF.Abs(was.Y)) - MathF.Abs(was.Y);
            double to = Along(store.GlideTarget(_node.Id)!.Value);
            if (coarse > 0.5f && Math.Abs(End - to) <= coarse)
            {
                store.MoveGlide(_node.Id, PointAlong(was, End));
            }
        }

        if (atEnd)
        {
            _endAt = Along(store.GlideTarget(_node.Id) ?? store.ScrollOf(_node.Id));
        }

        if (pinned)
        {
            _pinned = (_pinned!.Value.Index, Along(store.ScrollOf(_node.Id)));
        }

        return true;
    }

    float IVirtualList.AboveOrigin(int row) => _kept is { } kept && kept.Node.Id == row ? _keptAbove : 0;

    /// <summary>
    /// Give rows to items [first, last): rows already showing one of them keep it, the rest are reused or made. If
    /// building a row throws, the list shows the rows before it, so it is whole when the error goes on. Where the list goes as
    /// a row leaves or is built, as when that closes the window, nothing more is done.
    /// </summary>
    void Assign(int first, int last)
    {
        var store = _node.Store;
        int oldFirst = _first, oldEnd = _first + _active.Count;
        int holding = RowHoldingFocus();
        _next.Clear();
        if (_kept is { } was && !Holds(was, holding))
        {
            _next.Add(was);
            _kept = null;
        }

        for (int k = 0; k < _active.Count; k++)
        {
            int i = oldFirst + k;
            if (i >= first && i < last)
            {
                continue;
            }

            var leaving = _active[k];
            if (_kept is null && Holds(leaving, holding) && i < _count && EqualityComparer<T>.Default.Equals(leaving.Row.ItemSignal.Peek(), _items[i]))
            {
                (_kept, _keptAt) = (leaving, i);
                continue;
            }

            LetGoOfFocus(leaving);
            if (_gone)
            {
                return;
            }

            _next.Add(leaving);
        }

        ExceptionDispatchInfo? failed = null;
        using (Reactive.BatchScope())
        {
            for (int i = 0; i < _next.Count; i++)
            {
                var leaving = _next[i];
                Leave(leaving);
                if (_gone)
                {
                    return;
                }

                _spare.Push(leaving);
            }

            _next.Clear();
            for (int i = first; i < last; i++)
            {
                Slot slot;
                if (i >= oldFirst && i < oldEnd)
                {
                    slot = _active[i - oldFirst];
                }
                else if (_kept is { } kept && i == _keptAt)
                {
                    slot = kept;
                    _kept = null;
                }
                else if (_spare.Count > 0)
                {
                    slot = _spare.Pop();
                    slot.Size = 0;
                    slot.Widened = false;
                    slot.Row.IndexSignal.Set(i);
                    slot.Row.ItemSignal.Set(_items[i]);
                    slot.Row.Arrive();
                }
                else
                {
                    try { slot = Make(i); }
                    catch (Exception error)
                    {
                        failed = ExceptionDispatchInfo.Capture(error);
                        break;
                    }
                }

                if (_gone)
                {
                    var thrown = default(Thrown);
                    store.Discard(slot.Owner, slot.Node, ref thrown);
                    thrown.Throw();
                    return;
                }

                slot.Row.ItemSignal.Set(_items[i]);
                _next.Add(slot);
            }

            if (_gone)
            {
                failed!.Throw();
            }

            _active.Clear();
            _active.AddRange(_next);
            _next.Clear();
            _first = first;
            _rows.Nodes.Clear();
            bool keptAbove = _kept is not null && _keptAt < first;
            if (keptAbove)
            {
                _rows.Nodes.Add((_kept!.Node.Id, _kept.Node.Gen));
                _rows.Nodes.Add((_gap.Id, _gap.Gen));
            }

            for (int k = 0; k < _active.Count; k++)
            {
                _rows.Nodes.Add((_active[k].Node.Id, _active[k].Node.Gen));
            }

            if (_kept is not null && !keptAbove)
            {
                _rows.Nodes.Add((_gap.Id, _gap.Gen));
                _rows.Nodes.Add((_kept.Node.Id, _kept.Node.Gen));
            }

            store.RebuildChildren(_node.Id);
            Spacers();
        }

        failed?.Throw();
    }

    /// <summary>The row that focus is on or inside, as the list's child, or 0: one walk up from the focused node.</summary>
    int RowHoldingFocus()
    {
        var store = _node.Store;
        var held = store.FocusedIn(_node.Id);
        if (!held.IsAlive)
        {
            return 0;
        }

        var tree = store.Tree;
        for (int a = held.Id; a != 0; a = tree.Parent(a))
        {
            if (tree.Parent(a) == _node.Id)
            {
                return a;
            }
        }

        return 0;
    }

    static bool Holds(Slot slot, int row) => row != 0 && slot.Node.IsAlive && slot.Node.Id == row;

    static int IndexOf(IReadOnlyList<T> items, T item)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (EqualityComparer<T>.Default.Equals(items[i], item))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>A row is about to stop showing its item: focus inside it moves out first, so typing never reaches the next item it shows.</summary>
    void LetGoOfFocus(Slot slot)
    {
        if (slot.Node.IsAlive)
        {
            _node.Store.Leaving(slot.Node.Id);
        }
    }

    /// <summary>A row stops showing its item: a draft typed in it is the item's, and goes to it while the row still shows it.</summary>
    void Leave(Slot slot)
    {
        if (slot.Node.IsAlive)
        {
            _node.Store.LeaveDrafts(slot.Node.Id);
        }

        slot.Row.Leave();
    }

    /// <summary>A new row, given item <paramref name="i"/> before it is built so its bindings never see an empty one.</summary>
    Slot Make(int i)
    {
        var slot = new Slot();
        slot.Row.List = this;
        slot.Row.IndexSignal.Set(i);
        slot.Row.ItemSignal.Set(_items[i]);
        var store = _node.Store;
        slot.Owner = _home.Id == 0 ? store.Graph.CreateRoot() : store.Graph.CreateBranch();
        slot.Node = store.Build(slot.Owner, (this, slot), static s => s.Item1._build(s.Item2.Row));
        store.Share(slot.Node);
        store.MutableStyle(slot.Node).FlexShrink = 0;
        return slot;
    }

    /// <summary>
    /// Size the space above and below the rows to the lines they stand for, and, with a row kept for focus out of view,
    /// the space between it and the rows. The list's own gap falls on either side of each, so one that stands for nothing
    /// is hidden where there is a gap.
    /// </summary>
    void Spacers()
    {
        var store = _node.Store;
        int first = LineOf(_first), end = LineOf(_first + _active.Count + _columns - 1), lines = Lines;
        double above = Span(0, first) - _origin, below = Span(end, lines);
        _keptAbove = 0;
        if (_kept is not null)
        {
            int kept = LineOf(_keptAt);
            if (_keptAt < _first)
            {
                double between = Span(kept + 1, first);
                if (Offset(kept) < _origin)
                {
                    _keptAbove = (float)(_origin - Offset(kept));
                    between = Offset(first) - _origin - Height(kept) - (2 * _between);
                }

                above = Span(0, kept) - _origin;
                Size(store, _gap, between);
            }
            else
            {
                below = Span(kept + 1, lines);
                Size(store, _gap, Span(end, kept));
            }
        }

        Size(store, _top, above);
        Size(store, _bottom, below);

        void Size(UiStore store, Node spacer, double size)
        {
            var length = Length.Px((float)Math.Max(0, size));
            bool hidden = size <= 0 && _between > 0;
            ref readonly var now = ref store.Tree.StyleOf(spacer.Id);
            if ((_horizontal ? now.Width : now.Height) == length && now.Hidden == hidden)
            {
                return;
            }

            ref var st = ref store.MutableStyle(spacer);
            (_horizontal ? ref st.Width : ref st.Height) = length;
            st.Hidden = hidden;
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

        if (Arrangement() != (_columns, _between))
        {
            return true;
        }

        var store = _node.Store;
        double y = Along(store.ScrollOf(_node.Id));
        var place = PlaceOfShown(y);
        double cut = Height(LineOf(place.Index));
        ref readonly var box = ref store.Tree.Box(_node.Id);
        float across = _horizontal ? box.Height : box.Width;
        bool resized = (_rearranged || (_across > 0 && across != _across)) && _markCount == 0;
        _rearranged = false;
        _across = across;
        Place? glide = null;
        bool changed = false;
        if (_kept is { } kept)
        {
            Note(LineOf(_keptAt), kept.Size = SizeOf(kept));
        }

        for (int k = 0; k < _active.Count;)
        {
            int line = LineOf(_first + k);
            double height = 0;
            for (; k < _active.Count && LineOf(_first + k) == line; k++)
            {
                height = Math.Max(height, _active[k].Size = SizeOf(_active[k]));
            }

            Note(line, height);
        }

        _settled = !changed;
        bool wider = Widen();
        if (!changed)
        {
            Hold();
            if (store.GlideTarget(_node.Id) is null)
            {
                _landing = null;
            }

            float view = Viewport();
            var (from, to) = Needed(Along(store.ScrollOf(_node.Id)), view);
            return wider || (view > 0 && !Covers(from, to));
        }

        if (y > 0)
        {
            Return(resized ? Resized(place, cut) : place, glide);
        }

        Hold();
        _stale = true;
        Spacers();
        return true;

        void Note(int line, double height)
        {
            if (Math.Abs(height - Height(line)) <= 0.01)
            {
                return;
            }

            glide = changed ? glide : Gliding();
            SetHeight(line, height);
            changed = true;
        }
    }

    /// <summary>The space a row takes along the list, its margins included, as it was last laid out.</summary>
    double SizeOf(Slot slot)
    {
        var tree = _node.Store.Tree;
        int id = slot.Node.Id;
        ref readonly var st = ref tree.StyleOf(id);
        return _horizontal ? tree.Box(id).Width + st.Margin.Horizontal : tree.Box(id).Height + st.Margin.Vertical;
    }

    void IVirtualList.DropRequest()
    {
        _request = null;
        NoteAsked(toPlace: true);
    }

    (Point To, bool Animate)? IVirtualList.TakeRequest(Point from)
    {
        float view = Viewport();
        if (view <= 0)
        {
            return null;
        }

        if (_subject is { } subject)
        {
            subject.Asked = -1;
        }

        if (_request is not { } r)
        {
            return null;
        }

        _request = null;
        int i = Math.Clamp(r.Index, 0, Math.Max(0, _count - 1));
        double at = Along(from), start = LandingOf(i, ScrollAlign.Start, view), end = LandingOf(i, ScrollAlign.End, view);
        var align = r.Align;
        if (align == ScrollAlign.Nearest)
        {
            if (at >= Math.Min(start, end) && at <= Math.Max(start, end))
            {
                return null;
            }

            align = at < end && end < start ? ScrollAlign.End : ScrollAlign.Start;
        }

        CountContent(view);
        at = LandingOf(i, align, view);
        _landing = (i, align, at);
        (_atEnd, _endAt, _settled) = (_staysAtEnd && at >= End - 0.5, at, false);
        return (PointAlong(from, at), r.Animate);
    }

    /// <inheritdoc />
    /// <remarks>Frees the list's rows, those kept for reuse included.</remarks>
    public void Dispose()
    {
        _gone = true;
        var (store, thrown) = (_node.Store, default(Thrown));
        store.VirtualLists.Remove(this);
        for (int i = _next.Count - 1; i >= 0 && i < _next.Count; i--)
        {
            store.Discard(_next[i].Owner, _next[i].Node, ref thrown);
        }

        for (int i = _active.Count - 1; i >= 0 && i < _active.Count; i--)
        {
            _active[i].Owner.DisposeInto(ref thrown);
        }

        _kept?.Owner.DisposeInto(ref thrown);
        _kept = null;
        if (_gap.IsAlive && store.Tree.Parent(_gap.Id) == 0)
        {
            store.FreeSubtree(_gap.Id);
        }

        while (_spare.TryPop(out var s))
        {
            s.Owner.DisposeInto(ref thrown);
            store.FreeUnplaced(s.Node);
        }

        _next.Clear();
        _active.Clear();
        _rows.Nodes.Clear();
        thrown.Throw();
    }
}

public static partial class UI
{
    /// <summary>
    /// Makes a scrolling list that makes rows only for the items in view, reusing them as it scrolls.
    /// </summary>
    /// <typeparam name="T">The type of the list's items.</typeparam>
    /// <param name="items">Computes the items. When what it reads changes, the rows in view are bound to the new items
    /// in place.</param>
    /// <param name="itemSize">How tall rows are assumed to be, or, for a <see cref="Orientation.Horizontal"/> list, how
    /// wide, until they are laid out.</param>
    /// <param name="row">Builds a row. Rows are reused for other items, so they read <see cref="VirtualRow{T}.Item"/>
    /// in bindings.</param>
    /// <param name="overscan">How many rows past each end of the view are kept ready.</param>
    /// <param name="orientation">Which way the list runs and scrolls.</param>
    /// <returns>The list.</returns>
    public static VirtualList<T> VirtualList<T>(Func<IReadOnlyList<T>> items, float itemSize, Func<VirtualRow<T>, Node> row, int overscan = 4,
        Orientation orientation = Orientation.Vertical) =>
        CSUI.VirtualList<T>.Create(items, itemSize, overscan, orientation, row);

    /// <summary>
    /// Makes a scrolling list of the items a signal holds, as
    /// <see cref="VirtualList{T}(Func{IReadOnlyList{T}}, float, Func{VirtualRow{T}, Node}, int, Orientation)"/> does.
    /// </summary>
    /// <typeparam name="T">The type of the list's items.</typeparam>
    /// <param name="items">The signal holding the items.</param>
    /// <param name="itemSize">How tall rows are assumed to be, or, for a <see cref="Orientation.Horizontal"/> list, how
    /// wide, until they are laid out.</param>
    /// <param name="row">Builds a row. Rows are reused for other items, so they read <see cref="VirtualRow{T}.Item"/>
    /// in bindings.</param>
    /// <param name="overscan">How many rows past each end of the view are kept ready.</param>
    /// <param name="orientation">Which way the list runs and scrolls.</param>
    /// <returns>The list.</returns>
    public static VirtualList<T> VirtualList<T>(Signal<IReadOnlyList<T>> items, float itemSize, Func<VirtualRow<T>, Node> row, int overscan = 4,
        Orientation orientation = Orientation.Vertical) =>
        CSUI.VirtualList<T>.Create(items, itemSize, overscan, orientation, row);

    /// <summary>
    /// Makes a value kept per item for a virtual list's reused rows, which rows read with
    /// <see cref="RowState{T, TKey, TValue}.For"/>.
    /// </summary>
    /// <typeparam name="T">The type of the list's items.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <typeparam name="TValue">The type of the value kept per item.</typeparam>
    /// <param name="initial">The value an item has until one is set for it.</param>
    /// <param name="key">Gives an item's key, under which its value is saved.</param>
    /// <returns>The state.</returns>
    public static RowState<T, TKey, TValue> RowState<T, TKey, TValue>(TValue initial, Func<T, TKey> key) where TKey : notnull => new(initial, key);
}
