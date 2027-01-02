using System.Collections;
using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// Represents items in order, each named by a key that stays with it as the items change.
/// </summary>
/// <remarks>It is read by the behavior that moves through the items, selects them and matches typed text against them.</remarks>
/// <typeparam name="TKey">The type of the keys.</typeparam>
public interface IKeyedCollection<TKey>
    where TKey : notnull
{
    /// <summary>Gets the number of items.</summary>
    /// <remarks>Read in a binding, it follows the items.</remarks>
    /// <value>The number of items.</value>
    int Count { get; }

    /// <summary>Returns the key of an item.</summary>
    /// <param name="index">The item's index.</param>
    /// <returns>Its key.</returns>
    TKey KeyAt(int index);

    /// <summary>Returns the index of the item with a key.</summary>
    /// <param name="key">The key.</param>
    /// <returns>Its index, or -1 when no item has the key.</returns>
    int IndexOf(TKey key);

    /// <summary>Returns the text typing is matched against.</summary>
    /// <param name="index">The item's index.</param>
    /// <returns>The text, or <see langword="null"/> when the item can't be matched.</returns>
    string? TextAt(int index);

    /// <summary>Returns a value indicating whether an item is disabled.</summary>
    /// <remarks>A disabled item can't be selected, and keys pass it by.</remarks>
    /// <param name="index">The item's index.</param>
    /// <returns><see langword="true"/> if the item is disabled; otherwise, <see langword="false"/>.</returns>
    bool IsDisabled(int index);
}

/// <summary>
/// Represents a list of items from data, each named by a key: the items an app holds in a signal, read as an
/// <see cref="IKeyedCollection{TKey}"/>.
/// </summary>
/// <remarks>A new list of items is indexed once, when something next reads it.</remarks>
/// <typeparam name="T">The type of the items.</typeparam>
/// <typeparam name="TKey">The type of the keys.</typeparam>
public sealed class ListCollection<T, TKey> : IKeyedCollection<TKey>, ICountsChanges
    where TKey : notnull
{
    readonly Func<IReadOnlyList<T>> _items;
    readonly Func<T, TKey> _key;
    readonly Func<T, string?>? _text;
    readonly Func<T, bool>? _disabled;
    readonly Dictionary<TKey, int> _index = new();
    readonly LateMemo<int> _version;
    IReadOnlyList<T> _current = [];
    int _built;

    /// <summary>Initializes a new instance of the <see cref="ListCollection{T, TKey}"/> class.</summary>
    /// <param name="items">The items, read as a signal.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="text">The text typing is matched against, or <see langword="null"/> to match none.</param>
    /// <param name="disabled">Whether an item is disabled, or <see langword="null"/> for none.</param>
    public ListCollection(Func<IReadOnlyList<T>> items, Func<T, TKey> key, Func<T, string?>? text = null, Func<T, bool>? disabled = null)
    {
        _items = items;
        _key = key;
        _text = text;
        _disabled = disabled;
        _version = new LateMemo<int>(Index);
    }

    /// <summary>Gets the items.</summary>
    /// <remarks>Read in a binding, it follows the items.</remarks>
    /// <value>The items, as last read from the signal.</value>
    public IReadOnlyList<T> Items
    {
        get
        {
            _ = _version.Value;
            return _current;
        }
    }

    /// <inheritdoc />
    public int Count => Items.Count;

    /// <summary>Gets an item.</summary>
    /// <param name="index">The item's index.</param>
    /// <value>The item at <paramref name="index"/>.</value>
    public T this[int index] => Items[index];

    /// <summary>Finds the item with a key.</summary>
    /// <param name="key">The key.</param>
    /// <param name="item">The item, when there is one.</param>
    /// <returns><see langword="true"/> if an item has the key; otherwise, <see langword="false"/>.</returns>
    public bool TryGet(TKey key, out T item)
    {
        int i = IndexOf(key);
        item = i >= 0 ? _current[i] : default!;
        return i >= 0;
    }

    /// <summary>Returns the key of an item.</summary>
    /// <param name="item">The item.</param>
    /// <returns>Its key.</returns>
    public TKey KeyOf(T item) => _key(item);

    /// <inheritdoc />
    public TKey KeyAt(int index) => _key(Items[index]);

    /// <inheritdoc />
    public int IndexOf(TKey key)
    {
        _ = _version.Value;
        return _index.TryGetValue(key, out int i) ? i : -1;
    }

    /// <inheritdoc />
    public string? TextAt(int index) => _text is null ? null : _text(Items[index]);

    /// <inheritdoc />
    public bool IsDisabled(int index) => _disabled is not null && _disabled(Items[index]);

    /// <summary>Returns the items a selection holds, in order, leaving out the keys it keeps of items that were filtered out or removed.</summary>
    /// <param name="selection">The selection.</param>
    /// <returns>The selected items, which follow the selection and the items. Keep it rather than asking again.</returns>
    public SelectedItems<T, TKey> Selected(SelectionModel<TKey> selection) => new(this, selection);

    int ICountsChanges.Changes => _version.Peek();

    int Index()
    {
        var items = _items() ?? [];
        _current = items;
        _index.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            _index.TryAdd(_key(items[i]), i);
        }

        return ++_built;
    }
}

/// <summary>
/// Represents the items of another collection that match a query, in the order they come there: a combo box's options
/// as its field is typed in, or a menu's under its filter field.
/// </summary>
/// <remarks>
/// <para>An item matches when its text holds the query, as <see cref="TextFilter"/> reads them (case, accents, width,
/// spaces and punctuation ignored), or as <see cref="Match"/> says. An empty query, or one of spaces, matches every item
/// and passes the source straight through.</para>
/// <para>The matches are found once for each new query or new items, when something next reads them, into a list kept
/// from one query to the next: typing allocates nothing. It is a list of the keys too, for a
/// <see cref="VirtualList{T}"/> to show.</para>
/// </remarks>
/// <typeparam name="TKey">The type of the keys.</typeparam>
public sealed class FilteredCollection<TKey> : IKeyedCollection<TKey>, IReadOnlyList<TKey>, ICountsChanges
    where TKey : notnull
{
    readonly Func<string?> _query;
    readonly List<int> _matches = new();
    readonly LateMemo<int> _version;
    readonly Signal<int> _limit = new(-1);
    bool[] _matched = [];
    TextFilter? _filter;
    bool _all = true;
    int _built;

    /// <summary>Initializes a new instance of the <see cref="FilteredCollection{TKey}"/> class.</summary>
    /// <param name="source">The items to filter.</param>
    /// <param name="query">The text to look for, read as a signal; <see langword="null"/> or empty for every item.</param>
    public FilteredCollection(IKeyedCollection<TKey> source, Func<string?> query)
    {
        Source = source;
        _query = query;
        _version = new LateMemo<int>(Build);
    }

    /// <summary>Gets the items filtered.</summary>
    /// <value>The collection the matches come from.</value>
    public IKeyedCollection<TKey> Source { get; }

    /// <summary>Gets or initializes how an item is matched against the query, in place of its text.</summary>
    /// <value>The match, given the item's key and the query with its outer spaces trimmed, or <see langword="null"/>
    /// to match the item's text with <see cref="TextFilter.Contains"/>.</value>
    public Func<TKey, string, bool>? Match { get; init; }

    /// <summary>Gets or initializes the culture whose rules lower case the letters when text is matched.</summary>
    /// <value>The culture, or <see langword="null"/> for the current culture.</value>
    public CultureInfo? Culture { get; init; }

    /// <summary>Gets or sets how many items match at most, the first in the source's order.</summary>
    /// <value>The most items that match, 0 for none; or -1, the default, for no limit.</value>
    /// <remarks>
    /// It holds while the query is empty too, so a long list shows its first items. Matching stops once it has as many as
    /// this. Setting it finds the matches again.
    /// </remarks>
    public int Limit
    {
        get => _limit.Value;
        set => _limit.Value = Math.Max(value, -1);
    }

    /// <summary>Gets a value indicating whether every item passes through: the query is empty and no <see cref="Limit"/> holds any back.</summary>
    /// <remarks>Read in a binding, it follows the query.</remarks>
    /// <value><see langword="true"/> if every item passes through; otherwise, <see langword="false"/>.</value>
    public bool IsUnfiltered
    {
        get
        {
            _ = _version.Value;
            return _all;
        }
    }

    /// <inheritdoc cref="IKeyedCollection{TKey}.Count" />
    public int Count
    {
        get
        {
            _ = _version.Value;
            return _all ? Source.Count : _matches.Count;
        }
    }

    /// <inheritdoc />
    public TKey this[int index] => KeyAt(index);

    /// <summary>Gets the keys of the matches, for a <see cref="VirtualList{T}"/> to show.</summary>
    /// <remarks>Read in a binding, it follows the query and the items, so a virtual list's items function given
    /// <c>() =&gt; filtered.Keys</c> runs again as the user types.</remarks>
    /// <value>This collection, as a list of keys.</value>
    public IReadOnlyList<TKey> Keys
    {
        get
        {
            _ = _version.Value;
            return this;
        }
    }

    /// <summary>Returns the index in <see cref="Source"/> of a match.</summary>
    /// <param name="index">The match's index.</param>
    /// <returns>The item's index in the source.</returns>
    public int SourceIndex(int index)
    {
        _ = _version.Value;
        return _all ? index : _matches[index];
    }

    /// <inheritdoc />
    public TKey KeyAt(int index) => Source.KeyAt(SourceIndex(index));

    /// <summary>Returns a value indicating whether an item of the source matches the query.</summary>
    /// <param name="key">The item's key.</param>
    /// <returns><see langword="true"/> if the source holds the item and it matches; otherwise, <see langword="false"/>.</returns>
    /// <remarks>Read in a binding, it follows the query and the items, as <see cref="IndexOf"/> does, for less: it needs no
    /// match's index, so a row that hides when it doesn't match asks only this.</remarks>
    public bool Matches(TKey key)
    {
        _ = _version.Value;
        int i;
        using (Reactive.UntrackScope())
        {
            i = Source.IndexOf(key);
        }

        return i >= 0 && (_all || _matched[i]);
    }

    /// <inheritdoc />
    public int IndexOf(TKey key)
    {
        _ = _version.Value;
        int i = Source.IndexOf(key);
        if (_all || i < 0)
        {
            return i;
        }

        int at = _matches.BinarySearch(i);
        return at >= 0 ? at : -1;
    }

    /// <inheritdoc />
    public string? TextAt(int index) => Source.TextAt(SourceIndex(index));

    /// <inheritdoc />
    public bool IsDisabled(int index) => Source.IsDisabled(SourceIndex(index));

    /// <inheritdoc />
    public IEnumerator<TKey> GetEnumerator()
    {
        for (int i = 0, n = Count; i < n; i++)
        {
            yield return KeyAt(i);
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    int ICountsChanges.Changes => _version.Peek();

    int Build()
    {
        var raw = _query() ?? "";
        var q = raw.AsSpan().Trim();
        var source = Source;
        int count = source.Count;
        int limit = _limit.Value;
        _matches.Clear();
        _all = q.IsEmpty && (limit < 0 || limit >= count);
        if (!_all)
        {
            if (_matched.Length < count)
            {
                _matched = new bool[Math.Max(count, _matched.Length * 2)];
            }

            Array.Clear(_matched, 0, count);
            int room = limit < 0 ? int.MaxValue : limit;
            if (q.IsEmpty)
            {
                for (int i = 0; i < count && _matches.Count < room; i++)
                {
                    Take(i);
                }
            }
            else if (Match is { } match)
            {
                var query = q.Length == raw.Length ? raw : q.ToString();
                for (int i = 0; i < count && _matches.Count < room; i++)
                {
                    if (match(source.KeyAt(i), query))
                    {
                        Take(i);
                    }
                }
            }
            else
            {
                var filter = _filter ??= new TextFilter(Culture);
                for (int i = 0; i < count && _matches.Count < room; i++)
                {
                    if (source.TextAt(i) is { } text && filter.Contains(text, q))
                    {
                        Take(i);
                    }
                }
            }
        }

        return ++_built;
    }

    void Take(int i)
    {
        _matches.Add(i);
        _matched[i] = true;
    }
}

/// <summary>Represents a set of keys whose membership is read key by key.</summary>
/// <remarks>
/// A binding that asks whether the set holds one key runs again only when that key comes in or goes out, so a row's
/// selected or expanded state costs one key's work.
/// </remarks>
/// <typeparam name="TKey">The type of the keys.</typeparam>
public sealed class KeySet<TKey> : IKeyedSource
    where TKey : notnull
{
    readonly HashSet<TKey> _set = new();
    readonly HashSet<TKey> _scratch = new();
    readonly List<TKey> _order = new();
    readonly KeyedNodes<TKey> _keys = new();
    readonly Signal<int> _version = new(0);
    ImmutableArray<TKey> _snapshot = ImmutableArray<TKey>.Empty;
    int _snapshotVersion;

    /// <summary>A number that is another one after each change, read without following it.</summary>
    internal int Version => _version.Peek();

    /// <summary>Initializes a new instance of the <see cref="KeySet{TKey}"/> class.</summary>
    /// <remarks>The set starts empty.</remarks>
    public KeySet()
    {
    }

    /// <summary>Gets the number of keys.</summary>
    /// <remarks>Read in a binding, it follows every change.</remarks>
    /// <value>The number of keys the set holds.</value>
    public int Count
    {
        get
        {
            _ = _version.Value;
            return _order.Count;
        }
    }

    /// <summary>Gets a value indicating whether the set holds no key.</summary>
    /// <remarks>Read in a binding, it follows every change.</remarks>
    /// <value><see langword="true"/> if the set holds no key; otherwise, <see langword="false"/>.</value>
    public bool IsEmpty => Count == 0;

    /// <summary>Returns a key, in the order the keys came in.</summary>
    /// <param name="index">Its place, from 0.</param>
    /// <returns>The key.</returns>
    public TKey KeyAt(int index)
    {
        _ = _version.Value;
        return _order[index];
    }

    /// <summary>Returns a value indicating whether the set holds a key.</summary>
    /// <remarks>Read in a binding, it follows that key alone.</remarks>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> if the set holds the key; otherwise, <see langword="false"/>.</returns>
    public bool Contains(TKey key)
    {
        _keys.Track(this, key);
        return _set.Contains(key);
    }

    /// <summary>Returns the keys in the order they came in.</summary>
    /// <remarks>The array is made when the set has changed since it was last asked for, and kept until it changes again.</remarks>
    /// <returns>The keys.</returns>
    public ImmutableArray<TKey> ToImmutableArray()
    {
        int version = _version.Value;
        if (_snapshotVersion != version)
        {
            _snapshot = _order.Count == 0 ? ImmutableArray<TKey>.Empty : ImmutableArray.CreateRange(_order);
            _snapshotVersion = version;
        }

        return _snapshot;
    }

    /// <summary>Adds a key.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> if the set didn't hold the key; otherwise, <see langword="false"/>.</returns>
    public bool Add(TKey key)
    {
        if (!_set.Add(key))
        {
            return false;
        }

        _order.Add(key);
        Changed(key);
        return true;
    }

    /// <summary>Removes a key.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> if the set held the key; otherwise, <see langword="false"/>.</returns>
    public bool Remove(TKey key)
    {
        if (!_set.Remove(key))
        {
            return false;
        }

        _order.Remove(key);
        Changed(key);
        return true;
    }

    /// <summary>Adds a key the set doesn't hold, or removes one it does.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> if the set holds the key now; otherwise, <see langword="false"/>.</returns>
    public bool Toggle(TKey key)
    {
        if (Remove(key))
        {
            return false;
        }

        Add(key);
        return true;
    }

    /// <summary>Removes every key.</summary>
    public void Clear() => Set([]);

    /// <summary>Makes the set hold the given keys and no others, in their order.</summary>
    /// <param name="keys">The keys; a key given twice is held once.</param>
    public void Set(ReadOnlySpan<TKey> keys)
    {
        if (Same(keys))
        {
            return;
        }

        using (Reactive.BatchScope())
        {
            _scratch.Clear();
            foreach (var key in keys)
            {
                if (_scratch.Add(key) && !_set.Contains(key))
                {
                    _keys.Mark(key);
                }
            }

            foreach (var key in _order)
            {
                if (!_scratch.Contains(key))
                {
                    _keys.Mark(key);
                }
            }

            _set.Clear();
            _order.Clear();
            foreach (var key in keys)
            {
                if (_set.Add(key))
                {
                    _order.Add(key);
                }
            }

            _version.Value++;
        }
    }

    internal ReadOnlySpan<TKey> Keys => CollectionsMarshal.AsSpan(_order);

    internal bool HoldsUntracked(TKey key) => _set.Contains(key);

    bool Same(ReadOnlySpan<TKey> keys)
    {
        if (keys.Length != _order.Count)
        {
            return false;
        }

        var eq = EqualityComparer<TKey>.Default;
        for (int i = 0; i < keys.Length; i++)
        {
            if (!eq.Equals(keys[i], _order[i]))
            {
                return false;
            }
        }

        return true;
    }

    void Changed(TKey key)
    {
        using (Reactive.BatchScope())
        {
            _keys.Mark(key);
            _version.Value++;
        }
    }

    void IKeyedSource.Release(int slot) => _keys.Release(slot);
}

/// <summary>
/// A collection whose rows lie at levels, as a tree's do: a <see cref="SelectableList{TKey}"/> whose role is a tree says
/// each row's level and whether it is expanded.
/// </summary>
internal interface ITreeRows<TKey>
{
    int LevelAt(int index);

    int ParentAt(int index);

    bool HasChildrenAt(int index);

    bool IsExpanded(TKey key);
}

/// <summary>
/// Represents a tree of items from data, read as the list of the rows that show: each root, and the children of each
/// expanded item under it, in order.
/// </summary>
/// <remarks>
/// Expanding or collapsing an item, or new data, flattens the tree again when something next reads it. Each key shows
/// once, where it is first met: an item met again, under another parent or under itself in data that loops, is left
/// out, so a cycle ends rather than recursing without end.
/// </remarks>
/// <typeparam name="T">The type of the items.</typeparam>
/// <typeparam name="TKey">The type of the keys.</typeparam>
public sealed class TreeCollection<T, TKey> : IKeyedCollection<TKey>, ITreeRows<TKey>, ICountsChanges
    where TKey : notnull
{
    readonly Func<IReadOnlyList<T>> _roots;
    readonly Func<T, IReadOnlyList<T>?> _children;
    readonly Func<T, TKey> _key;
    readonly Func<T, string?>? _text;
    readonly Func<T, bool>? _disabled;
    readonly Dictionary<TKey, int> _index = new();
    readonly List<TreeRow> _rows = new();
    readonly LateMemo<int> _version;
    List<T> _items = new();
    int _built;

    /// <summary>Initializes a new instance of the <see cref="TreeCollection{T, TKey}"/> class.</summary>
    /// <param name="roots">The items at the top, read as a signal.</param>
    /// <param name="children">An item's children, or <see langword="null"/> for an item that holds none.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="text">The text typing is matched against, or <see langword="null"/> to match none.</param>
    /// <param name="disabled">Whether an item is disabled, or <see langword="null"/> for none.</param>
    public TreeCollection(Func<IReadOnlyList<T>> roots, Func<T, IReadOnlyList<T>?> children, Func<T, TKey> key,
        Func<T, string?>? text = null, Func<T, bool>? disabled = null)
    {
        _roots = roots;
        _children = children;
        _key = key;
        _text = text;
        _disabled = disabled;
        _version = new LateMemo<int>(Flatten);
    }

    /// <summary>Gets the keys of the expanded items.</summary>
    /// <value>The set of expanded keys; adding or removing a key expands or collapses its item.</value>
    public KeySet<TKey> Expanded { get; } = new();

    /// <inheritdoc />
    public int Count
    {
        get
        {
            _ = _version.Value;
            return _rows.Count;
        }
    }

    /// <summary>Gets the items of the rows that show, in order.</summary>
    /// <remarks>
    /// The list is new each time the tree is flattened, so a list that renders it follows expanding and collapsing.
    /// Read in a binding, it follows the rows.
    /// </remarks>
    /// <value>The items of the rows that show.</value>
    public IReadOnlyList<T> Items
    {
        get
        {
            _ = _version.Value;
            return _items;
        }
    }

    /// <summary>Returns the key of an item.</summary>
    /// <param name="item">The item.</param>
    /// <returns>Its key.</returns>
    public TKey KeyOf(T item) => _key(item);

    /// <summary>Returns the item a row shows.</summary>
    /// <param name="index">The row's index.</param>
    /// <returns>The item.</returns>
    public T ItemAt(int index) => Row(index).Item;

    /// <summary>Returns how deep a row lies: 0 for a root.</summary>
    /// <param name="index">The row's index.</param>
    /// <returns>Its level.</returns>
    public int LevelAt(int index) => Row(index).Level;

    /// <summary>Returns the index of a row's parent row.</summary>
    /// <param name="index">The row's index.</param>
    /// <returns>The parent's index, or -1 for a root.</returns>
    public int ParentAt(int index) => Row(index).Parent;

    /// <summary>Returns a value indicating whether a row's item has children, shown or not.</summary>
    /// <param name="index">The row's index.</param>
    /// <returns><see langword="true"/> if the item has children; otherwise, <see langword="false"/>.</returns>
    public bool HasChildrenAt(int index) => Row(index).HasChildren;

    /// <summary>Returns a value indicating whether an item is expanded.</summary>
    /// <remarks>Read in a binding, it follows that key alone.</remarks>
    /// <param name="key">The item's key.</param>
    /// <returns><see langword="true"/> if the item is expanded; otherwise, <see langword="false"/>.</returns>
    public bool IsExpanded(TKey key) => Expanded.Contains(key);

    /// <inheritdoc />
    public TKey KeyAt(int index) => _key(Row(index).Item);

    /// <inheritdoc />
    public int IndexOf(TKey key)
    {
        _ = _version.Value;
        return _index.TryGetValue(key, out int i) ? i : -1;
    }

    /// <inheritdoc />
    public string? TextAt(int index) => _text is null ? null : _text(Row(index).Item);

    /// <inheritdoc />
    public bool IsDisabled(int index) => _disabled is not null && _disabled(Row(index).Item);

    TreeRow Row(int index)
    {
        _ = _version.Value;
        return _rows[index];
    }

    int ICountsChanges.Changes => _version.Peek();

    int Flatten()
    {
        _ = Expanded.Count;
        _rows.Clear();
        _index.Clear();
        Add(_roots() ?? [], 0, -1);
        var items = new List<T>(_rows.Count);
        foreach (var row in _rows)
        {
            items.Add(row.Item);
        }

        _items = items;
        return ++_built;
    }

    void Add(IReadOnlyList<T> items, int level, int parent)
    {
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var children = _children(item);
            var key = _key(item);
            int at = _rows.Count;
            if (!_index.TryAdd(key, at))
            {
                continue;
            }

            _rows.Add(new TreeRow(item, level, parent, children is { Count: > 0 }));
            if (children is { Count: > 0 } && Expanded.HoldsUntracked(key))
            {
                Add(children, level + 1, at);
            }
        }
    }

    readonly struct TreeRow(T item, int level, int parent, bool hasChildren)
    {
        public readonly T Item = item;
        public readonly int Level = level;
        public readonly int Parent = parent;
        public readonly bool HasChildren = hasChildren;
    }
}
