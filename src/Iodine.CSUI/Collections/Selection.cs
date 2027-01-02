using System.Collections.Immutable;

namespace Iodine.CSUI;

/// <summary>Specifies how many items a selection can hold.</summary>
public enum SelectionMode : byte
{
    /// <summary>Specifies that nothing can be selected.</summary>
    None,

    /// <summary>Specifies that one item at a time can be selected.</summary>
    Single,

    /// <summary>Specifies that any number of items can be selected.</summary>
    Multiple,
}

/// <summary>
/// Represents which items of a collection are selected, by key: none, one, or many, with the anchor a range is extended
/// from. A binding that asks whether one key is selected runs again only when that key comes in or goes out. Every
/// change asks <see cref="OnChange"/> first, which can refuse it.
/// </summary>
/// <remarks>
/// An app changes the selection with the methods that take no <see cref="ChangeDetails"/>. <see cref="OnChange"/> hears
/// <see cref="ChangeReason.ImperativeAction"/> for those, and another reason for each change a person makes:
/// <c>OnChange = (keys, ref d) => { if (d.Reason != ChangeReason.ImperativeAction) Picked(); }</c>. The others are for a control
/// that passes on what caused the change.
/// </remarks>
/// <typeparam name="TKey">The type of the keys.</typeparam>
public sealed class SelectionModel<TKey>
    where TKey : notnull
{
    readonly KeySet<TKey> _keys = new();
    readonly List<TKey> _proposal = new();
    readonly HashSet<TKey> _seen = new();
    TKey _anchor = default!;
    TKey _rangeEnd = default!;
    bool _hasAnchor;

    /// <summary>Initializes a new instance of the <see cref="SelectionModel{TKey}"/> class.</summary>
    /// <param name="mode">How many items can be selected.</param>
    public SelectionModel(SelectionMode mode = SelectionMode.Single) => Mode = mode;

    /// <summary>Gets how many items can be selected.</summary>
    /// <value>The selection mode.</value>
    public SelectionMode Mode { get; }

    /// <summary>
    /// Gets or initializes how a plain press selects: replacing the selection, or turning one item on or off.
    /// </summary>
    /// <value>The behaviour, or <see langword="null"/> to follow the platform's conventions, as
    /// <see cref="PlatformConventions.ListSelection"/> reads when the press comes.</value>
    public SelectionBehavior? Behavior { get; init; }

    /// <summary>Gets or initializes a value indicating whether the last selected item can't be deselected.</summary>
    /// <value><see langword="true"/> to keep at least one item selected; otherwise, <see langword="false"/>.</value>
    public bool DisallowEmpty { get; init; }

    /// <summary>
    /// Gets or initializes the handler asked before each change, with the keys the selection would hold.
    /// </summary>
    /// <value>The handler, which cancels the details to refuse the change; or <see langword="null"/>.</value>
    public ChangeHandler<ReadOnlySpan<TKey>>? OnChange { get; init; }

    /// <summary>Gets the selected keys, in the order they were selected.</summary>
    /// <value>The selected keys.</value>
    public KeySet<TKey> Keys => _keys;

    /// <summary>Gets the number of selected items.</summary>
    /// <value>The number of selected items. Read in a binding, it follows the selection.</value>
    public int Count => _keys.Count;

    /// <summary>Gets a value indicating whether nothing is selected.</summary>
    /// <value><see langword="true"/> if no item is selected; otherwise, <see langword="false"/>. Read in a binding, it
    /// follows the selection.</value>
    public bool IsEmpty => _keys.IsEmpty;

    /// <summary>Gets the behaviour a plain press selects with now.</summary>
    /// <value><see cref="SelectionBehavior.Replace"/> for a single selection; else <see cref="Behavior"/>, or the
    /// platform's.</value>
    public SelectionBehavior EffectiveBehavior =>
        Mode == SelectionMode.Single ? SelectionBehavior.Replace : Behavior ?? PlatformConventions.Current.ListSelection;

    /// <summary>Returns a value indicating whether a key is selected; read in a binding, it follows that key alone.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when it is selected.</returns>
    public bool IsSelected(TKey key) => _keys.Contains(key);

    /// <summary>Returns the first key selected, when there is one.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when something is selected.</returns>
    public bool TryGetFirst(out TKey key)
    {
        bool any = _keys.Count > 0;
        key = any ? _keys.KeyAt(0) : default!;
        return any;
    }

    /// <summary>Returns the key a range is extended from, when there is one.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when there is an anchor.</returns>
    public bool TryGetAnchor(out TKey key)
    {
        key = _anchor;
        return _hasAnchor;
    }

    /// <summary>Selects one item and nothing else.</summary>
    /// <param name="key">The item's key.</param>
    /// <param name="details">What caused the change.</param>
    /// <returns><see langword="true"/> when the selection changed.</returns>
    public bool Replace(TKey key, ref ChangeDetails details)
    {
        if (Mode == SelectionMode.None)
        {
            return false;
        }

        _proposal.Clear();
        _proposal.Add(key);
        return Commit(ref details, key, anchor: true);
    }

    /// <summary>Selects one item and nothing else, as the app's own change.</summary>
    /// <param name="key">The item's key.</param>
    /// <returns><see langword="true"/> when the selection changed.</returns>
    /// <remarks><see cref="OnChange"/> is asked, with <see cref="ChangeReason.ImperativeAction"/>.</remarks>
    public bool Replace(TKey key)
    {
        var details = new ChangeDetails(ChangeReason.ImperativeAction);
        return Replace(key, ref details);
    }

    /// <summary>Selects an item that isn't selected, or deselects one that is.</summary>
    /// <param name="key">The item's key.</param>
    /// <param name="details">What caused the change.</param>
    /// <returns><see langword="true"/> when the selection changed.</returns>
    public bool Toggle(TKey key, ref ChangeDetails details)
    {
        if (Mode == SelectionMode.None)
        {
            return false;
        }

        bool on = _keys.HoldsUntracked(key);
        if (on && DisallowEmpty && _keys.Keys.Length == 1)
        {
            return false;
        }

        _proposal.Clear();
        if (Mode == SelectionMode.Multiple)
        {
            foreach (var k in _keys.Keys)
            {
                if (!on || !EqualityComparer<TKey>.Default.Equals(k, key))
                {
                    _proposal.Add(k);
                }
            }
        }

        if (!on)
        {
            _proposal.Add(key);
        }

        return Commit(ref details, key, anchor: true);
    }

    /// <summary>Selects an item that isn't selected, or deselects one that is, as the app's own change.</summary>
    /// <param name="key">The item's key.</param>
    /// <returns><see langword="true"/> when the selection changed.</returns>
    /// <remarks><see cref="OnChange"/> is asked, with <see cref="ChangeReason.ImperativeAction"/>.</remarks>
    public bool Toggle(TKey key)
    {
        var details = new ChangeDetails(ChangeReason.ImperativeAction);
        return Toggle(key, ref details);
    }

    /// <summary>
    /// Selects the items from the anchor to an item, as Shift with a press or an arrow key does on the platform
    /// (<see cref="PlatformConventions.ShiftSelection"/>). With no anchor, or in single selection, it selects the item alone.
    /// </summary>
    /// <param name="key">The item's key.</param>
    /// <param name="collection">The items, in order.</param>
    /// <param name="details">What caused the change.</param>
    /// <returns><see langword="true"/> when the selection changed.</returns>
    /// <remarks>Where a press turns one item on or off, the range takes the anchor's state (<see cref="RangeSelection.Match"/>).</remarks>
    public bool ExtendTo(TKey key, IKeyedCollection<TKey> collection, ref ChangeDetails details) => ExtendTo(key, collection,
        EffectiveBehavior == SelectionBehavior.Toggle ? RangeSelection.Match : PlatformConventions.Current.ShiftSelection, ref details);

    /// <summary>Selects or deselects the items from the anchor to an item.</summary>
    /// <param name="key">The item's key.</param>
    /// <param name="collection">The items, in order.</param>
    /// <param name="range">What becomes of the range and of the rest of the selection.</param>
    /// <param name="details">What caused the change.</param>
    /// <returns><see langword="true"/> when the selection changed.</returns>
    /// <remarks>
    /// The anchor is the item selected, or turned off, last other than by extending, and stays where it is. With none in the
    /// collection, or in single selection, the item is selected alone, or turned on or off where the rest of the selection is to
    /// stay. Disabled items in the range are left out.
    /// </remarks>
    public bool ExtendTo(TKey key, IKeyedCollection<TKey> collection, RangeSelection range, ref ChangeDetails details)
    {
        int to = collection.IndexOf(key);
        if (Mode == SelectionMode.Multiple && _hasAnchor && range == RangeSelection.Move && !_keys.HoldsUntracked(_anchor)
            && to >= 0 && TryGetNearest(to, collection, out var nearest))
        {
            SetAnchor(nearest);
        }

        int anchor = _hasAnchor ? collection.IndexOf(_anchor) : -1;
        if (Mode != SelectionMode.Multiple || anchor < 0)
        {
            return range is RangeSelection.Add or RangeSelection.Match ? Toggle(key, ref details) : Replace(key, ref details);
        }

        if (to < 0)
        {
            return false;
        }

        int first = Math.Min(anchor, to), last = Math.Max(anchor, to);
        bool deselects = range == RangeSelection.Match && !_keys.HoldsUntracked(_anchor);
        _proposal.Clear();
        _seen.Clear();
        if (range != RangeSelection.Replace)
        {
            int old = range == RangeSelection.Move ? collection.IndexOf(_rangeEnd) : -1;
            (int goneFirst, int goneLast) = deselects ? (first, last) : old < 0 ? (0, -1) : (Math.Min(anchor, old), Math.Max(anchor, old));
            foreach (var k in _keys.Keys)
            {
                int i = goneLast < 0 ? -1 : collection.IndexOf(k);
                if (i < goneFirst || i > goneLast)
                {
                    _proposal.Add(k);
                    _seen.Add(k);
                }
            }
        }

        for (int i = first; i <= last && !deselects; i++)
        {
            var k = collection.KeyAt(i);
            if (!collection.IsDisabled(i) && _seen.Add(k))
            {
                _proposal.Add(k);
            }
        }

        bool changed = Commit(ref details, key, anchor: false);
        if (!details.IsCanceled)
        {
            _rangeEnd = key;
        }

        return changed;
    }

    /// <summary>The selected item nearest to <paramref name="index"/>, the first of two as near.</summary>
    bool TryGetNearest(int index, IKeyedCollection<TKey> collection, out TKey key)
    {
        int best = -1;
        foreach (var k in _keys.Keys)
        {
            int i = collection.IndexOf(k);
            if (i >= 0 && (best < 0 || Math.Abs(i - index) < Math.Abs(best - index)
                || Math.Abs(i - index) == Math.Abs(best - index) && i < best))
            {
                best = i;
            }
        }

        key = best >= 0 ? collection.KeyAt(best) : default!;
        return best >= 0;
    }

    /// <summary>Selects every item that isn't disabled.</summary>
    /// <param name="collection">The items.</param>
    /// <param name="details">What caused the change.</param>
    /// <returns><see langword="true"/> when the selection changed.</returns>
    public bool SelectAll(IKeyedCollection<TKey> collection, ref ChangeDetails details)
    {
        if (Mode != SelectionMode.Multiple)
        {
            return false;
        }

        _proposal.Clear();
        for (int i = 0; i < collection.Count; i++)
        {
            if (!collection.IsDisabled(i))
            {
                _proposal.Add(collection.KeyAt(i));
            }
        }

        return Commit(ref details, default!, anchor: false);
    }

    /// <summary>Selects every item that isn't disabled, as the app's own change.</summary>
    /// <param name="collection">The items.</param>
    /// <returns><see langword="true"/> when the selection changed.</returns>
    /// <remarks><see cref="OnChange"/> is asked, with <see cref="ChangeReason.ImperativeAction"/>.</remarks>
    public bool SelectAll(IKeyedCollection<TKey> collection)
    {
        var details = new ChangeDetails(ChangeReason.ImperativeAction);
        return SelectAll(collection, ref details);
    }

    /// <summary>Selects every item of a collection that isn't disabled, or deselects all it holds. Keys that aren't in it stay as they are.</summary>
    /// <param name="collection">The items.</param>
    /// <param name="selected">Whether to select them.</param>
    /// <param name="details">What caused the change.</param>
    /// <returns><see langword="true"/> when the selection changed.</returns>
    internal bool TurnAll(IKeyedCollection<TKey> collection, bool selected, ref ChangeDetails details)
    {
        if (selected && Mode != SelectionMode.Multiple)
        {
            return false;
        }

        _proposal.Clear();
        foreach (var k in _keys.Keys)
        {
            if (selected || collection.IndexOf(k) < 0)
            {
                _proposal.Add(k);
            }
        }

        for (int i = 0; selected && i < collection.Count; i++)
        {
            var k = collection.KeyAt(i);
            if (!collection.IsDisabled(i) && !_keys.HoldsUntracked(k))
            {
                _proposal.Add(k);
            }
        }

        bool changed = Commit(ref details, default!, anchor: false);
        if (changed && !selected)
        {
            _hasAnchor = false;
        }

        return changed;
    }

    /// <summary>Deselects everything, unless <see cref="DisallowEmpty"/> says not to.</summary>
    /// <param name="details">What caused the change.</param>
    /// <returns><see langword="true"/> when the selection changed.</returns>
    public bool Clear(ref ChangeDetails details)
    {
        if (DisallowEmpty)
        {
            return false;
        }

        _proposal.Clear();
        return Commit(ref details, default!, anchor: false);
    }

    /// <summary>Deselects everything, unless <see cref="DisallowEmpty"/> says not to, as the app's own change.</summary>
    /// <returns><see langword="true"/> when the selection changed.</returns>
    /// <remarks><see cref="OnChange"/> is asked, with <see cref="ChangeReason.ImperativeAction"/>.</remarks>
    public bool Clear()
    {
        var details = new ChangeDetails(ChangeReason.ImperativeAction);
        return Clear(ref details);
    }

    /// <summary>Makes the selection hold the given keys, as code or the app's own state says.</summary>
    /// <param name="keys">The keys; in single selection, the first.</param>
    /// <param name="details">What caused the change.</param>
    /// <returns><see langword="true"/> when the selection changed.</returns>
    public bool Set(ReadOnlySpan<TKey> keys, ref ChangeDetails details)
    {
        _proposal.Clear();
        if (Mode != SelectionMode.None)
        {
            foreach (var key in keys)
            {
                _proposal.Add(key);
                if (Mode == SelectionMode.Single)
                {
                    break;
                }
            }
        }

        return Commit(ref details, keys.Length > 0 ? keys[0] : default!, anchor: keys.Length > 0);
    }

    /// <summary>Makes the selection hold the given keys, as the app's own change.</summary>
    /// <param name="keys">The keys; in single selection, the first.</param>
    /// <returns><see langword="true"/> when the selection changed.</returns>
    /// <remarks><see cref="OnChange"/> is asked, with <see cref="ChangeReason.ImperativeAction"/>.</remarks>
    public bool Set(ReadOnlySpan<TKey> keys)
    {
        var details = new ChangeDetails(ChangeReason.ImperativeAction);
        return Set(keys, ref details);
    }

    /// <summary>Returns the selected keys, in the order selected.</summary>
    /// <returns>The keys; see <see cref="KeySet{TKey}.ToImmutableArray"/>.</returns>
    public ImmutableArray<TKey> ToImmutableArray() => _keys.ToImmutableArray();

    /// <summary>Takes items that have gone from a list out of the selection, and selects another one, if there is one, where nothing else is selected.</summary>
    /// <param name="gone">The keys of the items, each of them selected.</param>
    /// <param name="hasNext">Whether there is another one.</param>
    /// <param name="next">Its key.</param>
    /// <param name="details">Why.</param>
    internal void Drop(ReadOnlySpan<TKey> gone, bool hasNext, TKey next, ref ChangeDetails details)
    {
        _proposal.Clear();
        if (gone.Length < _keys.Keys.Length)
        {
            _seen.Clear();
            foreach (var key in gone)
            {
                _seen.Add(key);
            }

            foreach (var key in _keys.Keys)
            {
                if (!_seen.Contains(key))
                {
                    _proposal.Add(key);
                }
            }
        }

        bool takesNext = hasNext && _proposal.Count == 0;
        if (takesNext)
        {
            _proposal.Add(next);
        }

        Commit(ref details, next, anchor: takesNext);
    }

    bool Commit(ref ChangeDetails details, TKey key, bool anchor)
    {
        var proposal = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_proposal);
        if (DisallowEmpty && proposal.IsEmpty && !_keys.Keys.IsEmpty)
        {
            return false;
        }

        if (proposal.SequenceEqual(_keys.Keys, EqualityComparer<TKey>.Default))
        {
            if (anchor)
            {
                SetAnchor(key);
            }

            return false;
        }

        OnChange?.Invoke(proposal, ref details);
        if (details.IsCanceled)
        {
            return false;
        }

        _keys.Set(proposal);
        if (anchor)
        {
            SetAnchor(key);
        }
        else if (proposal.IsEmpty)
        {
            _hasAnchor = false;
        }

        return true;
    }

    void SetAnchor(TKey key)
    {
        _anchor = key;
        _rangeEnd = key;
        _hasAnchor = true;
    }
}
