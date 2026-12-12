namespace Iodine.CSUI;

/// <summary>
/// Represents the behaviour of a list whose items are chosen: a list box, a tree, a table's rows, a combo box's
/// options. It wires a collection and a selection to a container and its rows: the arrow keys, Home and End, Page Up
/// and Page Down and typing move focus by key; presses and keys select as the platform does (replacing the selection or
/// toggling, extending with Shift, selecting all); Enter or a double press acts on an item. Focus is real, on the rows,
/// with the list one Tab stop, or virtual, staying on the container or a field while a highlight moves. Rows may come
/// and go, as a virtual list's do: everything is kept by key.
/// </summary>
/// <typeparam name="TKey">The type of the items' keys.</typeparam>
public sealed class SelectableList<TKey> : IKeyedSource
    where TKey : notnull
{
    static readonly EqualityComparer<TKey> Eq = EqualityComparer<TKey>.Default;
    readonly KeyedNodes<TKey> _focusKeys = new();
    readonly KeyedNodes<TKey> _tabKeys = new();
    readonly Dictionary<TKey, Node> _rows = new();
    readonly Dictionary<Node, TKey> _keyOf = new();
    readonly Signal<int> _focusVersion = new(0);
    readonly Signal<int> _rowsVersion = new(0);
    readonly Typeahead _typeahead;
    readonly TabSource _tabSource;
    TKey _focused = default!;
    TKey _tab = default!;
    bool _hasFocused, _hasTab, _pendingFocus, _following;
    Effect _followTab;
    Node _root;
    Node _control;

    /// <summary>Initializes a new instance of the <see cref="SelectableList{TKey}"/> class.</summary>
    /// <param name="collection">The items.</param>
    /// <param name="selection">The selection, or <see langword="null"/> for a single selection of its own.</param>
    public SelectableList(IKeyedCollection<TKey> collection, SelectionModel<TKey>? selection = null)
    {
        Collection = collection;
        Selection = selection ?? new SelectionModel<TKey>(SelectionMode.Single);
        _tabSource = new TabSource(_tabKeys);
        Direction = UI.ReadingDirection.Value;
        _typeahead = new Typeahead(() => Collection.Count, i => Collection.TextAt(i))
        {
            Available = i => !Collection.IsDisabled(i),
            Current = () => FocusedIndex,
            Matched = i => Move(i, Modifiers.None, ChangeReason.Keyboard),
            ResetAfter = PlatformConventions.Current.TypeaheadTimeout,
        };
    }

    /// <summary>Gets the items.</summary>
    /// <value>The collection the list shows.</value>
    public IKeyedCollection<TKey> Collection { get; }

    /// <summary>Gets the selection.</summary>
    /// <value>The selection model the list selects in.</value>
    public SelectionModel<TKey> Selection { get; }

    /// <summary>Gets or initializes the container's role; its rows take the matching item role.</summary>
    /// <value>The role; <see cref="Role.ListBox"/> by default.</value>
    public Role Role { get; init; } = Role.ListBox;

    /// <summary>Gets or initializes which way the list runs, and so which arrow keys move through it.</summary>
    /// <value>The orientation; <see cref="Orientation.Vertical"/> by default.</value>
    public Orientation Orientation { get; init; } = Orientation.Vertical;

    /// <summary>Gets or initializes which way the layout reads, for the arrow keys across a horizontal list.</summary>
    /// <value>The reading direction; by default <see cref="UI.ReadingDirection"/> where the list is made.</value>
    public TextDirection Direction { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether moving past either end comes round to the other.
    /// </summary>
    /// <value><see langword="true"/> if focus wraps at the ends; otherwise, <see langword="false"/>, the
    /// default.</value>
    public bool Loop { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether focus stays on the container, or on the node given to
    /// <see cref="Control"/>, while a highlight moves through the rows, named to assistive technology as the active
    /// descendant.
    /// </summary>
    /// <value><see langword="true"/> for virtual focus; otherwise, <see langword="false"/>, the default, for focus on
    /// the rows.</value>
    /// <remarks>A list filtered by a field keeps focus in the field this way.</remarks>
    public bool UsesVirtualFocus { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether moving focus with the keys selects, as in a native list.
    /// </summary>
    /// <value><see langword="true"/> to select as focus moves; <see langword="false"/> not to; or
    /// <see langword="null"/> to select where a press replaces the selection (see
    /// <see cref="SelectionModel{TKey}.EffectiveBehavior"/>).</value>
    public bool? SelectOnFocus { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether the pointer over a row moves the highlight, under virtual focus.
    /// </summary>
    /// <value><see langword="true"/>, the default, if the pointer moves the highlight; otherwise,
    /// <see langword="false"/>.</value>
    public bool HighlightOnHover { get; init; } = true;

    /// <summary>Gets or initializes a value indicating whether Escape clears the selection.</summary>
    /// <value><see langword="true"/>, the default, if Escape clears it; otherwise, <see langword="false"/>.</value>
    public bool EscapeClears { get; init; } = true;

    /// <summary>
    /// Gets or initializes a value indicating whether typing moves focus to the item whose text starts with what was
    /// typed.
    /// </summary>
    /// <value><see langword="true"/>, the default, if typing moves focus; otherwise, <see langword="false"/>.</value>
    public bool TypeToSelect { get; init; } = true;

    /// <summary>
    /// Gets or initializes what Enter, or a double press where the platform acts on one, does with an item.
    /// </summary>
    /// <value>The handler, given the item's key, or <see langword="null"/> for none.</value>
    public Action<TKey>? OnAction { get; init; }

    /// <summary>
    /// Gets or initializes what choosing an item does in place of selecting it, as a menu's items act and a picker's
    /// options choose and close: a press, as the pointer comes up; Enter; Space; or assistive technology's press.
    /// </summary>
    /// <value>The handler, given the item's key and what chose it, or <see langword="null"/> to select as the list
    /// does.</value>
    /// <remarks>A disabled item chooses nothing. A press that went down on the item still moves focus to it.</remarks>
    public Action<TKey, ChangeDetails>? OnChoose { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether the container keeps focus it is given, with no item focused, as a
    /// menu does while nothing is highlighted; the keys then move to the first item or the last.
    /// </summary>
    /// <value><see langword="true"/> if the container keeps focus; otherwise, <see langword="false"/>, the default, and
    /// focus given to it goes on to the item Tab would reach.</value>
    public bool RootHoldsFocus { get; init; }

    /// <summary>
    /// Gets or sets where the items lie, for Page Up and Page Down and for bringing an item into view before its row is
    /// made: a <see cref="VirtualList{T}"/>.
    /// </summary>
    /// <value>The layout, or <see langword="null"/> to measure rows as they lie.</value>
    public IListLayout? Layout { get; set; }

    /// <summary>Gets the index of the item that has focus.</summary>
    /// <value>The index, or -1 when no item has focus. Read in a binding, it follows focus and the items.</value>
    public int FocusedIndex
    {
        get
        {
            _ = _focusVersion.Value;
            return _hasFocused ? Collection.IndexOf(_focused) : -1;
        }
    }

    /// <summary>Returns the key of the item that has focus, when one does. Read in a binding, it follows focus.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when an item has focus.</returns>
    public bool TryGetFocused(out TKey key)
    {
        _ = _focusVersion.Value;
        key = _focused;
        return _hasFocused;
    }

    /// <summary>Returns a value indicating whether an item has focus; read in a binding, it follows that key alone.</summary>
    /// <param name="key">The item's key.</param>
    /// <returns><see langword="true"/> when it has focus.</returns>
    public bool IsFocused(TKey key)
    {
        _focusKeys.Track(this, key);
        return _hasFocused && Eq.Equals(_focused, key);
    }

    /// <summary>Returns the row showing an item now, or <see langword="default"/> when none does.</summary>
    /// <param name="key">The item's key.</param>
    /// <returns>The row.</returns>
    public Node RowOf(TKey key) => _rows.TryGetValue(key, out var row) && row.IsAlive ? row : default;

    /// <summary>Moves focus to an item, bringing it into view unless told not to.</summary>
    /// <param name="key">The item's key.</param>
    /// <param name="reveal">Whether to bring the item into view, scrolling a virtual list to it before its row is made.</param>
    public void FocusKey(TKey key, bool reveal = true)
    {
        int i = Collection.IndexOf(key);
        if (i >= 0)
        {
            Focus(key, i, reveal);
        }
    }

    /// <summary>Returns the key of the item whose row is a node or holds it.</summary>
    /// <param name="node">The node: a row, or a node inside one.</param>
    /// <param name="key">The item's key.</param>
    /// <returns><see langword="true"/> when the node is a row or inside one.</returns>
    public bool TryGetKey(Node node, out TKey key)
    {
        for (var n = node; n.IsAlive; n = n.Parent)
        {
            if (_keyOf.TryGetValue(n, out key!))
            {
                return true;
            }

            if (n.Equals(_root))
            {
                break;
            }
        }

        key = default!;
        return false;
    }

    /// <summary>
    /// Moves focus to an item as the keys do, bringing it into view and selecting it where moving selects: a tree's
    /// Right and Left keys move this way to a child or a parent.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <param name="modifiers">The modifiers held: Shift extends, the toggle modifier moves without selecting.</param>
    public void MoveFocus(int index, Modifiers modifiers = Modifiers.None)
    {
        if (index >= 0 && index < Collection.Count)
        {
            Move(index, modifiers, ChangeReason.Keyboard);
        }
    }

    /// <summary>Lets the focus go from every item.</summary>
    public void ClearFocus()
    {
        if (!_hasFocused)
        {
            return;
        }

        using (Reactive.BatchScope())
        {
            _focusKeys.Mark(_focused);
            _hasFocused = false;
            _focused = default!;
            _focusVersion.Value++;
        }
    }

    /// <summary>Makes a node the list's container: its role, its keys and typing, and its focus.</summary>
    /// <param name="node">The container, often the scroll view the rows are in.</param>
    /// <returns>The node.</returns>
    /// <remarks>Under real focus, which item is the Tab stop is followed from here, for as long as the container's
    /// owner lives.</remarks>
    public Node Root(Node node)
    {
        _root = node;
        node.Role(Role);
        if (Selection.Mode == SelectionMode.Multiple)
        {
            node.Multiselectable();
        }

        node.Focusable();
        node.OnKeyDown(HandleKey);
        if (TypeToSelect)
        {
            node.OnTextInput(t => _typeahead.Text(in t));
        }

        if (UsesVirtualFocus)
        {
            node.ActiveDescendant(ActiveRow);
        }
        else
        {
            if (!_following || _followTab.IsDisposed)
            {
                _following = true;
                _followTab = Reactive.Effect(FollowTabKey);
            }

            if (!RootHoldsFocus)
            {
                node.OnFocus(f =>
                {
                    if (f)
                    {
                        FocusIn();
                    }
                });
            }

            node.TabStop(!_hasTab || !RowOf(_tab).IsAlive);
        }

        return node;
    }

    /// <summary>
    /// Makes a node outside the list, such as a field that filters it, the one that keeps focus under virtual focus:
    /// it names the highlighted row as its active descendant. Give it the list's keys with <see cref="HandleKey"/>.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Control(Node node)
    {
        _control = node;
        return node.ActiveDescendant(ActiveRow);
    }

    /// <summary>Makes a node the row of an item whose key doesn't change.</summary>
    /// <param name="node">The row.</param>
    /// <param name="key">The item's key.</param>
    /// <returns>The node.</returns>
    public Node Row(Node node, TKey key) => Row(node, () => key);

    /// <summary>Makes a node the row a virtual list gives one item and then another, keyed by its item.</summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="node">The row.</param>
    /// <param name="row">The virtual list's row.</param>
    /// <param name="key">The key of an item.</param>
    /// <returns>The node.</returns>
    public Node Row<T>(Node node, VirtualRow<T> row, Func<T, TKey> key) => Row(node, () => key(row.Item));

    /// <summary>Makes a node the row of the item a function names, following it as it changes.</summary>
    /// <param name="node">The row.</param>
    /// <param name="key">The key of the item it shows, read as a signal.</param>
    /// <returns>The node.</returns>
    /// <remarks>A row the collection says is disabled takes no focus: a press on it leaves focus where it was.</remarks>
    public Node Row(Node node, Func<TKey> key)
    {
        node.Role(ItemRole(Role));
        var entry = new RowEntry(this, node, key);
        Reactive.Bind(entry, key, static (e, k) => e.Rekey(k));
        UI.OnCleanup(entry.Removed);
        if (Selection.Mode != SelectionMode.None)
        {
            node.Selected(() => Selection.IsSelected(key()));
        }

        if (UsesVirtualFocus)
        {
            node.Disabled(() => KeyDisabled(key()));
            node.Focusable(false).KeepsFocus();
            node.State(NodeStates.Highlighted, () => IsFocused(key()));
            node.OnHover(entry.Hovered);
        }
        else
        {
            node.Bind(() => KeyDisabled(key()), static (n, off) =>
            {
                n.Store.SetDisabled(n, off);
                n.Focusable(!off).KeepsFocus(off);
            });
            Reactive.Bind(node, () => IsTabKey(key()), static (n, v) => n.TabStop(v));
            node.OnFocus(entry.Focused);
        }

        node.OnMouseDown(entry.Pressed);
        if (OnChoose is not null)
        {
            node.OnClick(entry.Released);
        }

        node.OnAccessAction(AccessAction.Click, entry.Clicked);
        return node;
    }

    /// <summary>
    /// Handles a key for the list, as its container does for keys that reach it: a field that keeps focus under
    /// virtual focus passes its keys here.
    /// </summary>
    /// <param name="k">The key.</param>
    /// <returns><see langword="true"/> when the list took it.</returns>
    public bool HandleKey(KeyDownEvent k)
    {
        if (TypeToSelect && _typeahead.Key(k))
        {
            return true;
        }

        var c = Collection;
        int count = c.Count;
        var mods = k.Modifiers;
        var toggleMod = PlatformConventions.Current.ToggleModifier;
        if ((mods & ~(Modifiers.Shift | toggleMod)) != 0)
        {
            return false;
        }

        int current = FocusedIndex;
        bool vertical = Orientation == Orientation.Vertical;
        bool rtl = Direction == TextDirection.RightToLeft;
        int target = k.Key switch
        {
            Key.Down when vertical => Step(current, 1),
            Key.Up when vertical => Step(current, -1),
            Key.Right when !vertical => Step(current, rtl ? -1 : 1),
            Key.Left when !vertical => Step(current, rtl ? 1 : -1),
            Key.Home => Edge(first: true),
            Key.End => Edge(first: false),
            Key.PageDown => Page(current, down: true),
            Key.PageUp => Page(current, down: false),
            _ => -2,
        };
        if (target != -2)
        {
            if (count == 0)
            {
                return false;
            }

            if (target >= 0)
            {
                Move(target, mods, ChangeReason.Keyboard);
            }

            return true;
        }

        switch (k.Key)
        {
            case Key.Space when mods is Modifiers.None or Modifiers.Shift || (mods & toggleMod) != 0:
            case Key.Enter when (OnAction is null || OnChoose is not null) && mods == Modifiers.None:
                if (current < 0)
                {
                    return false;
                }

                if (OnChoose is { } choose)
                {
                    if (!k.IsRepeat && !c.IsDisabled(current))
                    {
                        choose(c.KeyAt(current), new ChangeDetails(ChangeReason.ItemPress, PointerKind.Keyboard, mods, RowOf(c.KeyAt(current))));
                    }

                    return true;
                }

                Choose(c.KeyAt(current), mods, PointerKind.Keyboard, ChangeReason.Keyboard, default);
                return true;
            case Key.Enter when mods == Modifiers.None:
                if (current < 0 || c.IsDisabled(current))
                {
                    return false;
                }

                OnAction!(c.KeyAt(current));
                return true;
            case Key.A when mods == toggleMod && Selection.Mode == SelectionMode.Multiple:
                var all = new ChangeDetails(ChangeReason.Keyboard, PointerKind.Keyboard, mods);
                Selection.SelectAll(c, ref all);
                return true;
            case Key.Escape when mods == Modifiers.None && EscapeClears && Selection.Mode == SelectionMode.Multiple
                && !Selection.DisallowEmpty && !Selection.IsEmpty:
                var clear = new ChangeDetails(ChangeReason.EscapeKey, PointerKind.Keyboard, mods);
                Selection.Clear(ref clear);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Handles typing for the list, as its container does: focus goes to the item whose text starts with what was typed.
    /// A trigger that keeps focus while its list shows passes its typing here.
    /// </summary>
    /// <param name="text">The text typed.</param>
    /// <returns><see langword="true"/> when the list took it.</returns>
    public bool HandleText(in TextInputEvent text) => TypeToSelect && _typeahead.Text(in text);

    void IKeyedSource.Release(int slot) => _focusKeys.Release(slot);

    static Role ItemRole(Role role) => role switch
    {
        Role.List => Role.ListItem,
        Role.Tree => Role.TreeItem,
        Role.Grid or Role.Table => Role.Row,
        Role.Menu => Role.MenuItem,
        _ => Role.Option,
    };

    bool KeyDisabled(TKey key)
    {
        int i = Collection.IndexOf(key);
        return i >= 0 && Collection.IsDisabled(i);
    }

    bool IsTabKey(TKey key)
    {
        _tabKeys.Track(_tabSource, key);
        return _hasTab && Eq.Equals(_tab, key);
    }

    Node ActiveRow()
    {
        _ = _rowsVersion.Value;
        return TryGetFocused(out var key) ? RowOf(key) : default;
    }

    void FollowTabKey()
    {
        _ = _focusVersion.Value;
        var c = Collection;
        int count = c.Count;
        TKey next = default!;
        bool has = false;
        if (_hasFocused && c.IndexOf(_focused) >= 0)
        {
            (next, has) = (_focused, true);
        }
        else
        {
            for (int s = 0; s < Selection.Count && !has; s++)
            {
                var key = Selection.Keys.KeyAt(s);
                if (c.IndexOf(key) >= 0)
                {
                    (next, has) = (key, true);
                }
            }

            for (int i = 0; i < count && !has; i++)
            {
                if (!c.IsDisabled(i))
                {
                    (next, has) = (c.KeyAt(i), true);
                }
            }
        }

        if (has == _hasTab && (!has || Eq.Equals(next, _tab)))
        {
            return;
        }

        using (Reactive.BatchScope())
        {
            if (_hasTab)
            {
                _tabKeys.Mark(_tab);
            }

            (_tab, _hasTab) = (next, has);
            if (has)
            {
                _tabKeys.Mark(next);
            }
        }

        UpdateRootStop();
    }

    void UpdateRootStop()
    {
        if (_root.IsAlive && !UsesVirtualFocus)
        {
            _root.TabStop(!_hasTab || !RowOf(_tab).IsAlive);
        }
    }

    void FocusIn()
    {
        if (!_hasTab)
        {
            return;
        }

        var row = RowOf(_tab);
        if (row.IsAlive)
        {
            row.Focus();
            return;
        }

        int i = Collection.IndexOf(_tab);
        if (i >= 0)
        {
            Focus(_tab, i, reveal: true);
        }
    }

    int Step(int current, int by)
    {
        var c = Collection;
        int count = c.Count;
        if (count == 0)
        {
            return -1;
        }

        if (current < 0)
        {
            return Edge(first: by > 0);
        }

        for (int n = 1; n <= count; n++)
        {
            int i = current + (by * n);
            if (i < 0 || i >= count)
            {
                if (!Loop)
                {
                    return -1;
                }

                i = ((i % count) + count) % count;
            }

            if (!c.IsDisabled(i))
            {
                return i;
            }
        }

        return -1;
    }

    int Edge(bool first)
    {
        var c = Collection;
        int count = c.Count;
        for (int n = 0; n < count; n++)
        {
            int i = first ? n : count - 1 - n;
            if (!c.IsDisabled(i))
            {
                return i;
            }
        }

        return -1;
    }

    int Page(int current, bool down)
    {
        if (current < 0)
        {
            return Edge(first: down);
        }

        int target;
        if (Layout is { } layout)
        {
            float at = layout.OffsetOf(current), view = layout.ViewportSize;
            target = layout.IndexAtOffset(down ? at + view : at - view);
        }
        else
        {
            var row = _hasFocused ? RowOf(_focused) : default;
            float rowSize = row.IsAlive ? Size(row) : 0, view = _root.IsAlive ? Size(_root) : 0;
            int steps = rowSize > 0 ? Math.Max(1, (int)(view / rowSize)) : 1;
            target = current + (down ? steps : -steps);
        }

        var c = Collection;
        target = Math.Clamp(target, 0, c.Count - 1);
        for (int i = target; i >= 0 && i < c.Count; i += down ? -1 : 1)
        {
            if (!c.IsDisabled(i))
            {
                return i;
            }
        }

        return Step(target, down ? 1 : -1);
    }

    float Size(Node node)
    {
        var box = node.Store.Tree.Box(node.Id);
        return Orientation == Orientation.Vertical ? box.Height : box.Width;
    }

    void Move(int index, Modifiers mods, ChangeReason reason)
    {
        var key = Collection.KeyAt(index);
        Focus(key, index, reveal: true);
        if (Selection.Mode == SelectionMode.None)
        {
            return;
        }

        var toggleMod = PlatformConventions.Current.ToggleModifier;
        var details = new ChangeDetails(reason, PointerKind.Keyboard, mods);
        if ((mods & Modifiers.Shift) != 0 && Selection.Mode == SelectionMode.Multiple)
        {
            Selection.ExtendTo(key, Collection, ref details);
        }
        else if ((mods & toggleMod) == 0 && (SelectOnFocus ?? Selection.EffectiveBehavior == SelectionBehavior.Replace))
        {
            Selection.Replace(key, ref details);
        }
    }

    void Focus(TKey key, int index, bool reveal)
    {
        if (!_hasFocused || !Eq.Equals(_focused, key))
        {
            using (Reactive.BatchScope())
            {
                if (_hasFocused)
                {
                    _focusKeys.Mark(_focused);
                }

                (_focused, _hasFocused) = (key, true);
                _focusKeys.Mark(key);
                _focusVersion.Value++;
            }
        }

        var row = RowOf(key);
        if (!UsesVirtualFocus && _root.IsAlive && _root.FocusedInWindow() is var held && held.IsAlive && _root.Contains(held))
        {
            if (row.IsAlive)
            {
                if (!held.Equals(row))
                {
                    row.Focus();
                }
            }
            else
            {
                _pendingFocus = true;
            }
        }

        if (!reveal)
        {
            return;
        }

        if (Layout is { } layout)
        {
            layout.ScrollToIndex(index);
        }
        else if (row.IsAlive)
        {
            row.ScrollIntoView();
        }
    }

    void HoldFocus()
    {
        var target = _control.IsAlive ? _control : _root;
        if (target.IsAlive && target.FocusedInWindow() is var held && !(held.IsAlive && target.Contains(held)))
        {
            target.Focus();
        }
    }

    void Choose(TKey key, Modifiers mods, PointerKind pointer, ChangeReason reason, Node trigger)
    {
        if (Selection.Mode == SelectionMode.None || KeyDisabled(key))
        {
            return;
        }

        var toggleMod = PlatformConventions.Current.ToggleModifier;
        var details = new ChangeDetails(reason, pointer, mods, trigger);
        if ((mods & Modifiers.Shift) != 0 && Selection.Mode == SelectionMode.Multiple)
        {
            Selection.ExtendTo(key, Collection, ref details);
        }
        else if ((mods & toggleMod) != 0 || pointer == PointerKind.Touch || Selection.EffectiveBehavior == SelectionBehavior.Toggle
            || (pointer == PointerKind.Keyboard && Selection.Mode == SelectionMode.Single && !Selection.DisallowEmpty && Selection.IsSelected(key)))
        {
            Selection.Toggle(key, ref details);
        }
        else
        {
            Selection.Replace(key, ref details);
        }
    }

    void Rekey(Node node, bool had, TKey old, TKey key)
    {
        if (had && _rows.TryGetValue(old, out var at) && at.Equals(node))
        {
            _rows.Remove(old);
            RowsChanged(old);
        }

        _rows[key] = node;
        _keyOf[node] = key;
        RowsChanged(key);
        if (_pendingFocus && _hasFocused && Eq.Equals(_focused, key))
        {
            _pendingFocus = false;
            node.Focus();
        }
    }

    void Unregister(Node node, TKey key)
    {
        _keyOf.Remove(node);
        if (_rows.TryGetValue(key, out var at) && at.Equals(node))
        {
            _rows.Remove(key);
            RowsChanged(key);
        }
    }

    void RowsChanged(TKey key)
    {
        if (_hasFocused && Eq.Equals(_focused, key))
        {
            _rowsVersion.Value++;
        }

        if (_hasTab && Eq.Equals(_tab, key))
        {
            UpdateRootStop();
        }
    }

    sealed class TabSource(KeyedNodes<TKey> keys) : IKeyedSource
    {
        public void Release(int slot) => keys.Release(slot);
    }

    sealed class RowEntry(SelectableList<TKey> list, Node node, Func<TKey> key)
    {
        TKey _key = default!;
        bool _has;

        public void Rekey(TKey key)
        {
            list.Rekey(node, _has, _key, key);
            (_key, _has) = (key, true);
        }

        public void Removed()
        {
            if (_has)
            {
                list.Unregister(node, _key);
            }
        }

        public void Hovered(bool on)
        {
            if (on && list.HighlightOnHover)
            {
                int i = list.Collection.IndexOf(key());
                if (i >= 0 && !list.Collection.IsDisabled(i))
                {
                    list.Focus(key(), i, reveal: false);
                }
            }
        }

        public void Focused(bool on)
        {
            if (on)
            {
                int i = list.Collection.IndexOf(key());
                if (i >= 0)
                {
                    list.Focus(key(), i, reveal: false);
                }
            }
        }

        public void Pressed(MouseDownEvent e)
        {
            if (e.Button != MouseButton.Left)
            {
                return;
            }

            var k = key();
            int i = list.Collection.IndexOf(k);
            if (i < 0 || list.Collection.IsDisabled(i))
            {
                return;
            }

            list.Focus(k, i, reveal: false);
            if (list.UsesVirtualFocus)
            {
                list.HoldFocus();
            }

            if (list.OnChoose is not null)
            {
                return;
            }

            if (e.ClickCount >= 2 && list.OnAction is { } action && PlatformConventions.Current.ActivateOnDoubleClick
                && list.Selection.EffectiveBehavior == SelectionBehavior.Replace)
            {
                action(k);
                return;
            }

            list.Choose(k, e.Modifiers, e.Pointer, ChangeReason.ItemPress, node);
        }

        public void Released(ClickEvent e)
        {
            if (e.Button != MouseButton.Left || list.OnChoose is not { } choose)
            {
                return;
            }

            var k = key();
            int i = list.Collection.IndexOf(k);
            if (i >= 0 && !list.Collection.IsDisabled(i))
            {
                choose(k, ChangeDetails.From(e, ChangeReason.ItemPress, node));
            }
        }

        public void Clicked(string? value)
        {
            var k = key();
            int i = list.Collection.IndexOf(k);
            if (i < 0)
            {
                return;
            }

            list.Focus(k, i, reveal: false);
            if (list.OnChoose is { } choose)
            {
                if (!list.Collection.IsDisabled(i))
                {
                    choose(k, new ChangeDetails(ChangeReason.ItemPress, trigger: node));
                }

                return;
            }

            list.Choose(k, Modifiers.None, PointerKind.Keyboard, ChangeReason.ItemPress, node);
        }
    }
}
