using System.Collections;
using System.Collections.Immutable;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// Represents the keys of a collection's items that are selected, in the collection's order. A selection keeps the keys of
/// items that were filtered out or removed; this leaves them out, so it is what an action on the selection should act on.
/// </summary>
/// <typeparam name="TKey">The type of the keys.</typeparam>
/// <remarks>
/// It is found again only when the selection or the collection has changed and something reads it, and reading it in a binding
/// follows both. It is live: take <see cref="ToImmutableArray"/> before changing the items by it.
/// </remarks>
public sealed class SelectedKeys<TKey> : IReadOnlyList<TKey>
    where TKey : notnull
{
    /// <summary>
    /// While fewer than one in this many items are selected, each is looked up and they are put in order, so that a key on a long
    /// list costs what is selected and not what the list holds. With more, walking the items is quicker.
    /// </summary>
    const int Share = 4;

    /// <summary>Given to the sort rather than left out, as the default comparer is a delegate made for each sort under Native AOT.</summary>
    static readonly Comparison<int> s_inOrder = static (a, b) => a.CompareTo(b);

    readonly SelectionModel<TKey> _selection;
    readonly IKeyedCollection<TKey> _collection;
    readonly List<int> _at = new();
    readonly Owner _under;
    LateMemo<int>? _version, _enabled;
    ImmutableArray<TKey> _snapshot = ImmutableArray<TKey>.Empty;
    int _built, _enabledSelected, _snapshotVersion;

    /// <summary>Initializes a new instance of the <see cref="SelectedKeys{TKey}"/> class.</summary>
    /// <param name="selection">The selection.</param>
    /// <param name="collection">The items, in order.</param>
    /// <remarks>It costs next to nothing until something reads it. What it keeps then goes with the owner it was made under.</remarks>
    public SelectedKeys(SelectionModel<TKey> selection, IKeyedCollection<TKey> collection)
        : this(selection, collection, Graph.Current.Reserve(Graph.Current.RunningOwner()))
    {
    }

    /// <summary>The selected keys of a list that reserved <paramref name="under"/> for them, whatever asks for them first.</summary>
    internal SelectedKeys(SelectionModel<TKey> selection, IKeyedCollection<TKey> collection, Owner under)
    {
        _selection = selection;
        _collection = collection;
        _under = under;
    }

    LateMemo<int> Version => _version ??= new LateMemo<int>(Find, _under);

    /// <inheritdoc />
    /// <remarks>It is the number of the collection's items that are selected. Read in a binding, it follows the selection and the
    /// collection.</remarks>
    public int Count
    {
        get
        {
            _ = Version.Value;
            return _at.Count;
        }
    }

    /// <inheritdoc />
    /// <remarks>The keys are in the collection's order.</remarks>
    public TKey this[int index] => _collection.KeyAt(IndexAt(index));

    /// <summary>Gets a value indicating whether all of the items are selected, or some, or none, as a check box over them shows.</summary>
    /// <value>
    /// <see langword="true"/> if every item that isn't disabled is selected; <see langword="false"/> if none is, or there are
    /// none; <see langword="null"/> if some are. Read in a binding, it follows the selection and the collection.
    /// </value>
    public bool? All => Count == 0 ? false : _enabledSelected > 0 && _enabledSelected == (_enabled ??= new LateMemo<int>(CountEnabled, _under)).Value ? true : null;

    /// <summary>Returns the index in the collection of a selected item.</summary>
    /// <param name="index">Its place among the selected, from 0.</param>
    /// <returns>The index.</returns>
    public int IndexAt(int index)
    {
        _ = Version.Value;
        return _at[index];
    }

    /// <summary>The item past a run of selected ones, each next to the other, that an item is in: the one after it, or before it where <paramref name="by"/> is -1.</summary>
    /// <remarks>The indices are in order, so in a run each is as far from the next as its place here is, and the end of the run is found by halves.</remarks>
    internal int PastRun(int index, int by)
    {
        _ = Version.Value;
        int at = _at.BinarySearch(index);
        if (at < 0)
        {
            return index + by;
        }

        int low = by > 0 ? at : 0, high = by > 0 ? _at.Count - 1 : at;
        while (low < high)
        {
            int middle = by > 0 ? (low + high + 1) / 2 : (low + high) / 2;
            bool runs = _at[middle] - index == middle - at;
            (low, high) = by > 0 ? runs ? (middle, high) : (low, middle - 1) : runs ? (low, middle) : (middle + 1, high);
        }

        return _at[low] + by;
    }

    /// <summary>Returns the keys as they are now.</summary>
    /// <returns>The keys, in the collection's order. The array is made when they have changed since it was last asked for, and kept until they change again.</returns>
    public ImmutableArray<TKey> ToImmutableArray()
    {
        int version = Version.Value;
        if (_snapshotVersion != version)
        {
            var keys = ImmutableArray.CreateBuilder<TKey>(_at.Count);
            foreach (int i in _at)
            {
                keys.Add(_collection.KeyAt(i));
            }

            (_snapshot, _snapshotVersion) = (keys.MoveToImmutable(), version);
        }

        return _snapshot;
    }

    /// <inheritdoc />
    public IEnumerator<TKey> GetEnumerator()
    {
        for (int i = 0; i < Count; i++)
        {
            yield return this[i];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    int Find()
    {
        int selected = _selection.Count, count = _collection.Count;
        _at.Clear();
        if (selected > count / Share)
        {
            for (int i = 0; i < count; i++)
            {
                if (_selection.Keys.HoldsUntracked(_collection.KeyAt(i)))
                {
                    _at.Add(i);
                }
            }
        }
        else
        {
            bool ordered = true;
            foreach (var key in _selection.Keys.Keys)
            {
                int at = _collection.IndexOf(key);
                if (at >= 0)
                {
                    ordered &= _at.Count == 0 || _at[^1] < at;
                    _at.Add(at);
                }
            }

            if (!ordered)
            {
                CollectionsMarshal.AsSpan(_at).Sort(s_inOrder);
            }
        }

        _enabledSelected = 0;
        foreach (int i in _at)
        {
            _enabledSelected += _collection.IsDisabled(i) ? 0 : 1;
        }

        return ++_built;
    }

    int CountEnabled()
    {
        int enabled = 0;
        for (int i = 0, n = _collection.Count; i < n; i++)
        {
            enabled += _collection.IsDisabled(i) ? 0 : 1;
        }

        return enabled;
    }
}

/// <summary>Represents the items of a <see cref="ListCollection{T, TKey}"/> that are selected, in the collection's order, without the keys a selection keeps of items that were filtered out or removed.</summary>
/// <typeparam name="T">The type of the items.</typeparam>
/// <typeparam name="TKey">The type of their keys.</typeparam>
/// <remarks>
/// Get one from <see cref="ListCollection{T, TKey}.Selected"/> and keep it. It is found again only when the selection or the
/// items have changed and something reads it, and reading it in a binding follows both. It is live: take
/// <see cref="ToImmutableArray"/> before changing the items by it.
/// </remarks>
public sealed class SelectedItems<T, TKey> : IReadOnlyList<T>
    where TKey : notnull
{
    readonly ListCollection<T, TKey> _items;

    internal SelectedItems(ListCollection<T, TKey> items, SelectionModel<TKey> selection)
    {
        _items = items;
        Keys = new SelectedKeys<TKey>(selection, items);
    }

    /// <summary>Gets the keys of the items.</summary>
    /// <value>The keys, in the collection's order.</value>
    public SelectedKeys<TKey> Keys { get; }

    /// <inheritdoc />
    /// <remarks>It is the number of the collection's items that are selected. Read in a binding, it follows the selection and the
    /// collection.</remarks>
    public int Count => Keys.Count;

    /// <inheritdoc />
    /// <remarks>The items are in the collection's order.</remarks>
    public T this[int index] => _items[Keys.IndexAt(index)];

    /// <summary>Gets a value indicating whether all of the collection's items are selected, or some, or none.</summary>
    /// <value><see cref="SelectedKeys{TKey}.All"/> of <see cref="Keys"/>: <see langword="null"/> for some.</value>
    public bool? All => Keys.All;

    /// <summary>Returns the items as they are now.</summary>
    /// <returns>A new array of the items, in the collection's order.</returns>
    public ImmutableArray<T> ToImmutableArray()
    {
        var items = ImmutableArray.CreateBuilder<T>(Count);
        for (int i = 0; i < Count; i++)
        {
            items.Add(this[i]);
        }

        return items.MoveToImmutable();
    }

    /// <inheritdoc />
    public IEnumerator<T> GetEnumerator()
    {
        for (int i = 0; i < Count; i++)
        {
            yield return this[i];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
