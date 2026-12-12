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

    /// <summary>
    /// Selects the items from the anchor to an item, in place of the range last extended to, as Shift with a press or an
    /// arrow key does. With no anchor, or in single selection, it selects the item alone.
    /// </summary>
    /// <param name="key">The item's key.</param>
    /// <param name="collection">The items, in order.</param>
    /// <param name="details">What caused the change.</param>
    /// <returns><see langword="true"/> when the selection changed.</returns>
    public bool ExtendTo(TKey key, IKeyedCollection<TKey> collection, ref ChangeDetails details)
    {
        if (Mode != SelectionMode.Multiple || !_hasAnchor || collection.IndexOf(_anchor) < 0)
        {
            return Replace(key, ref details);
        }

        int anchor = collection.IndexOf(_anchor), old = collection.IndexOf(_rangeEnd), to = collection.IndexOf(key);
        if (to < 0)
        {
            return false;
        }

        _proposal.Clear();
        _seen.Clear();
        foreach (var k in _keys.Keys)
        {
            int i = collection.IndexOf(k);
            if (old < 0 || i < 0 || i < Math.Min(anchor, old) || i > Math.Max(anchor, old))
            {
                _proposal.Add(k);
                _seen.Add(k);
            }
        }

        for (int i = Math.Min(anchor, to); i <= Math.Max(anchor, to); i++)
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

    /// <summary>Returns the selected keys, in the order selected.</summary>
    /// <returns>The keys; see <see cref="KeySet{TKey}.ToImmutableArray"/>.</returns>
    public ImmutableArray<TKey> ToImmutableArray() => _keys.ToImmutableArray();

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
