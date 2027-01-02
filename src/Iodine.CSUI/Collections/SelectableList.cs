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
/// <remarks>
/// <para>
/// A control in a row keeps its presses and the keys it uses: a press on a node that takes focus or hears clicks doesn't select
/// the row, a field takes every key typed in it, and Enter and Space press the control that has focus.
/// <see cref="RowParts.PressesRow"/> says otherwise for a node. The row such a control is in becomes the list's current one, so the
/// arrow keys go on from there.
/// </para>
/// <para>
/// Where items lie side by side, in a grid of cards or a row that wraps, the arrow keys go where they point: Up and Down to
/// the nearest item in the line above or below, Left and Right to the one beside it and on through the lines as they read.
/// Nothing has to be set for it. A virtual list says how many columns it has, and other rows are read as they lie.
/// </para>
/// </remarks>
public sealed partial class SelectableList<TKey> : IKeyedSource, IRowHolder, IRowMenus
    where TKey : notnull
{
    static readonly EqualityComparer<TKey> Eq = EqualityComparer<TKey>.Default;
    readonly KeyedNodes<TKey> _focusKeys = new();
    readonly Dictionary<TKey, Node> _rows = new();
    readonly Dictionary<Node, RowEntry> _entries = new();
    Action<string?>? _clicked;
    Action<bool>? _hovered;
    Action<ClickEvent>? _released;
    readonly Signal<int> _focusVersion = new(0);
    readonly Signal<int> _rowsVersion = new(0);
    readonly Signal<int> _tabVersion = new(0);
    readonly Signal<bool> _emphasis = new(false);
    Action<bool>? _onWindowActive;
    Action<Node>? _onFocusMoved;
    Action<Edit.SelectAll>? _selectAll;
    Func<KeyDownEvent, bool>? _onKeyDown;
    Action<MouseDownEvent>? _onMouseDown;
    Action<MouseUpEvent>? _onMouseUp;
    Func<TextInputEvent, bool>? _onTextInput;
    Action<bool>? _onRootFocus;
    Func<Node>? _activeRow;
    readonly Owner _under;
    SelectedKeys<TKey>? _selected;
    Extras? _extras;
    readonly Stack<RowEntry> _spareEntries = new();
    readonly Typeahead _typeahead;
    TKey _focused = default!;
    TKey _tab = default!;
    bool _hasFocused, _hasTab, _pendingFocus, _stays, _following, _focusIn, _windowActive = true;

    /// <summary>What last pressed something in the list.</summary>
    PointerKind _pressedBy;

    /// <summary>What each finger that is down pressed.</summary>
    List<(RowEntry Row, TKey Key, bool Box, MouseDownEvent Press)>? _touched;

    /// <summary>Where the current item is among the others, for when it goes.</summary>
    Place? _place;

    /// <summary>Counts the changes of the items of a collection that doesn't (<see cref="ItemsVersion"/>).</summary>
    LateMemo<int>? _itemsVersion;
    int _itemsCounted;

    /// <summary>How often the layout had started over when the list last looked at its items.</summary>
    int _startsSeen;
    Effect _followTab;
    Node _root;
    Node _control;
    Node _lit;
    Node _tabRow;
    Node _asked, _askedRow, _leftRow, _leftFocus;

    /// <summary>Initializes a new instance of the <see cref="SelectableList{TKey}"/> class.</summary>
    /// <param name="collection">The items.</param>
    /// <param name="selection">The selection, or <see langword="null"/> for a single selection of its own.</param>
    public SelectableList(IKeyedCollection<TKey> collection, SelectionModel<TKey>? selection = null)
    {
        Collection = collection;
        Selection = selection ?? new SelectionModel<TKey>(SelectionMode.Single);
        Direction = UI.ReadingDirection.Value;
        _under = Graph.Current.Reserve(Graph.Current.RunningOwner());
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

    /// <summary>Gets or initializes the keys of the items that are selected and in the list now, in the list's order.</summary>
    /// <value>The keys, which follow the selection and the items: what an action on the selection acts on. A component that makes
    /// its list as its first row is built gives one made with the component, as that row may go before the list does.</value>
    public SelectedKeys<TKey> Selected
    {
        get => _selected ??= new SelectedKeys<TKey>(Selection, Collection, _under);
        init => _selected = value;
    }

    /// <summary>Gets or initializes the container's role; its rows take the matching item role.</summary>
    /// <value>The role; <see cref="Role.ListBox"/> by default.</value>
    /// <remarks>
    /// The rows of a <see cref="Role.Tree"/> over a <see cref="TreeCollection{T, TKey}"/> also say their level and whether
    /// they are expanded.
    /// </remarks>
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
    /// <remarks>
    /// A list filtered by a field keeps focus in the field this way. The row of the highlighted item holds
    /// <see cref="NodeStates.Highlighted"/>.
    /// </remarks>
    public bool UsesVirtualFocus { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether, under real focus, the row of the item that has focus holds
    /// <see cref="NodeStates.Highlighted"/>, and keeps it while focus is elsewhere until the list's focus moves or is let
    /// go: a menu's item keeps its highlight while the submenu it opened has focus.
    /// </summary>
    /// <value><see langword="true"/> to highlight the focused item's row under real focus; otherwise,
    /// <see langword="false"/>, the default, and the row says it has focus with <see cref="NodeStates.Focused"/>
    /// alone.</value>
    /// <remarks>Under virtual focus the highlighted item's row always holds it.</remarks>
    public bool HighlightFocused { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether moving focus with the keys selects, as in a native list.
    /// </summary>
    /// <value><see langword="true"/> to select as focus moves; <see langword="false"/> not to; or
    /// <see langword="null"/> to select where a press replaces the selection (see
    /// <see cref="SelectionModel{TKey}.EffectiveBehavior"/>).</value>
    public bool? SelectOnFocus { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether another item is selected once all that were have been removed from
    /// the list, as in a mail or file list after a delete.
    /// </summary>
    /// <value><see langword="true"/> to take the items that went out of the selection and, if nothing else is selected then, to
    /// select the one that takes focus: the nearest that followed them, or else that went before them; otherwise,
    /// <see langword="false"/>, the default, and the selection keeps the keys that went.</value>
    /// <remarks>
    /// <para><see cref="SelectionModel{TKey}.OnChange"/> is asked once for a change of the items, with
    /// <see cref="ChangeReason.Missing"/>. The next item is told by the keys that were around, and so is the same one whatever
    /// else goes or comes in that change. When no item is left, nothing is selected, unless
    /// <see cref="SelectionModel{TKey}.DisallowEmpty"/>: the key of the last one stays then, and the app selects one of those
    /// that come.</para>
    /// <para>Lists that share a selection take only their own items out of it. An item that has moved to another of them that
    /// shows, in the same change, stays selected.</para>
    /// <para>An item that a <see cref="FilteredCollection{TKey}"/> hides, or that is in a branch now collapsed, hasn't been
    /// removed. One that is removed while it is hidden, or in the change that selects it, was never seen selected in the list: its
    /// key stays, as those of other items the list doesn't have do, and nothing is selected for it.</para>
    /// <para>Where a virtual list starts over (<see cref="IListLayout.StartOver"/>) the selection is left as it is. A list that
    /// can't, with a row for each item, tells by the keys that it got another folder's items: none that was near is left, so
    /// nothing is in the place of what was selected, and nothing is selected. Select an item of the new ones in the same
    /// change to have one selected. Give a list whose items are loaded again the new ones in one change, not an empty list
    /// first.</para>
    /// </remarks>
    public bool SelectOnRemoval
    {
        get => _extras is { Chosen: not null };
        init
        {
            if (value || _extras is not null)
            {
                (_extras ??= new Extras()).Chosen = value ? new Chosen() : null;
            }
        }
    }

    /// <summary>
    /// Gets or initializes a value indicating whether the pointer over a row moves the highlight, under virtual focus.
    /// </summary>
    /// <value><see langword="true"/>, the default, if the pointer moves the highlight; otherwise,
    /// <see langword="false"/>.</value>
    public bool HighlightOnHover { get; init; } = true;

    /// <summary>Gets or initializes a value indicating whether Escape clears the selection, where several can be chosen.</summary>
    /// <value><see langword="true"/>, the default, if Escape clears it; otherwise, <see langword="false"/>.</value>
    /// <remarks>
    /// In a popup or dialog that Escape closes (<see cref="WindowInput.EscapeClosesAround"/>), the list leaves Escape to it
    /// either way, so that closing it doesn't lose what was chosen there.
    /// </remarks>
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

    /// <summary>Gets or initializes the context menu of a row, which the system draws, or a skin where the system has none: one function for the whole list.</summary>
    /// <value>Makes the menu as it opens, given the key of the row's item, or gives <see langword="null"/> for none now; or
    /// <see langword="null"/>, the default, for rows with no menu.</value>
    /// <remarks>
    /// <para>A secondary press on a row that isn't selected selects it alone, and gives it focus, as the press goes down. One on
    /// a selected row leaves the selection, so that the menu acts on all of it. Then the menu opens, by the function, which
    /// finds the selection as the menu is to act on it. The menu key and Shift+F10 open the one of the item that has focus, at its
    /// row, which is scrolled into view first.</para>
    /// <para><see cref="SelectionModel{TKey}.OnChange"/> is asked, with <see cref="ChangeReason.TriggerPress"/>, and where it
    /// refuses, no menu opens. Nothing is selected where the list selects nothing (<see cref="SelectionMode.None"/>, or
    /// <see cref="OnChoose"/>), nor on iOS, where the system asks for a menu before it is sure to show it: act on the key
    /// there. A disabled row has no menu, nor does the space around the rows; one of a node around the list
    /// opens there.</para>
    /// <para>The menu is its item's: what is chosen in it goes from the row that shows the item then, also where the row was made
    /// anew while the menu was open, as by a mail that is read once it is selected. Once the item has gone from the list, choosing
    /// does nothing.</para>
    /// <para>It is as <see cref="NodeExtensions.NativeContextMenu(Node, Func{NativeMenu?})"/> on each row, and so opens where that
    /// does: on Linux it is drawn in the window by what <see cref="NodeExtensions.DrawsMenus"/>, as the <c>Root</c> of a skin does. A row that the app gave a menu of its own that way keeps it, on every platform, and the press still selects the row.
    /// With focus in the list but outside its rows, as on a table's header, the keys open the menu of what has focus. For a menu
    /// that the app draws, ask <see cref="TrySelectForMenu"/> as it opens.</para>
    /// </remarks>
    public Func<TKey, NativeMenu?>? RowMenu
    {
        get => _extras?.RowMenu;
        init
        {
            if (value is not null || _extras is not null)
            {
                (_extras ??= new Extras()).RowMenu = value;
            }
        }
    }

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
    /// <returns>The row: never one a virtual list has put aside, which shows no item.</returns>
    public Node RowOf(TKey key) =>
        _rows.TryGetValue(key, out var row) && row.IsAlive && !(_entries.TryGetValue(row, out var entry) && entry.Parked) ? row : default;

    /// <summary>Gets the row of the item that has focus, or had it last while focus is elsewhere.</summary>
    /// <value>The row, or <see langword="default"/> when there is no such item or no row shows it. Read in a binding, it follows
    /// the item, and the row a virtual list gives it.</value>
    public Node CurrentRow => ActiveRow();

    /// <summary>Makes an item the list's current one, with focus if focus is in the list, and brings it into view unless told not to.</summary>
    /// <param name="key">The item's key.</param>
    /// <param name="reveal">Whether to bring the item into view, scrolling a virtual list to it before its row is made.</param>
    /// <remarks>Focus that is elsewhere stays there, and Tab comes to the item. <see cref="Focus(TKey, bool)"/> brings focus here.</remarks>
    public void SetCurrent(TKey key, bool reveal = true)
    {
        using (Reactive.UntrackScope())
        {
            int i = Collection.IndexOf(key);
            if (i >= 0)
            {
                MakeCurrent(key, i, reveal);
            }
        }
    }

    /// <summary>Gives an item the keyboard's focus, from wherever it is, and brings the item into view unless told not to.</summary>
    /// <param name="key">The item's key.</param>
    /// <param name="reveal">Whether to bring the item into view. One left out of view has focus once it is scrolled back to, and the
    /// keys go on from it.</param>
    /// <returns><see langword="true"/> if the item has focus, or will once a virtual list has made its row, in the next frame;
    /// <see langword="false"/> if it isn't in the list or is disabled.</returns>
    /// <remarks>It selects nothing. Under virtual focus the item is highlighted and the list, or the node given to
    /// <see cref="Control"/>, takes focus.</remarks>
    public bool Focus(TKey key, bool reveal = true)
    {
        using (Reactive.UntrackScope())
        {
            int i = Collection.IndexOf(key);
            if (i < 0 || Collection.IsDisabled(i))
            {
                return false;
            }

            GiveFocus(key, i, reveal);
            return true;
        }
    }

    /// <summary>
    /// Gives the list the keyboard's focus, at its current item: the one that had focus last, or the one now in its place if
    /// that has left the list, else the first selected, else the first.
    /// </summary>
    /// <returns><see langword="true"/> if an item has focus, or will once a virtual list has made its row;
    /// <see langword="false"/> if there is none to focus, and the list's container has focus.</returns>
    /// <remarks>
    /// Call it after an action that removes what is selected and takes its own button away, such as Delete in a toolbar that
    /// shows only while something is selected: focus goes to the row that came up in the place of the last one pressed.
    /// </remarks>
    public bool Focus()
    {
        using (Reactive.UntrackScope())
        {
            int i = CurrentIndex(Collection, StartedOver, out bool replaces);
            if (i >= 0)
            {
                if (replaces && _extras?.Chosen is { } chosen)
                {
                    chosen.HasMoved |= Selection.Keys.HoldsUntracked(_focused);
                }

                GiveFocus(Collection.KeyAt(i), i, reveal: true);
                return true;
            }

            var target = _control.IsAlive ? _control : _root;
            if (target.IsAlive)
            {
                target.Focus();
            }

            return false;
        }
    }

    /// <summary>Returns the key of the item whose row is a node or holds it.</summary>
    /// <param name="node">The node: a row, or a node inside one.</param>
    /// <param name="key">The item's key.</param>
    /// <returns><see langword="true"/> when the node is a row or inside one.</returns>
    public bool TryGetKey(Node node, out TKey key)
    {
        if (_root.IsAlive && !_root.Contains(node))
        {
            key = default!;
            return false;
        }

        for (var n = node; n.IsAlive; n = n.Parent)
        {
            if (_entries.TryGetValue(n, out var entry) && entry.TryGetKey(out key))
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

    /// <summary>Lets the focus go from every item and forgets the typed prefix.</summary>
    public void ClearFocus()
    {
        _typeahead.Reset();
        if (!_hasFocused)
        {
            return;
        }

        StopWaiting();
        using (Reactive.BatchScope())
        {
            _focusKeys.Mark(_focused);
            _hasFocused = false;
            _focused = default!;
            _place?.Forget();
            _focusVersion.Value++;
            _tabVersion.Value++;
        }

        Light(default);
    }

    /// <summary>Makes a node the list's container: its role, its keys and typing, and its focus.</summary>
    /// <param name="node">The container, often the scroll view the rows are in.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The rows go inside it: a press on a row and focus coming to one reach the list through its container. Under real
    /// focus, which item is the Tab stop is followed from here, for as long as the container's owner lives.
    /// </remarks>
    public Node Root(Node node)
    {
        _root = node;
        node.Role(Role);
        node.Store.HoldRows(node, this);
        Reactive.OnCleanup(() => node.Store.DropRows(node));
        if (Selection.Mode == SelectionMode.Multiple)
        {
            node.OnAction<Edit.SelectAll>(_selectAll ??= SelectAllAction);
            node.Multiselectable();
        }

        node.Focusable();
        node.OnKeyDown(_onKeyDown ??= RootKey);
        node.OnMouseDown(_onMouseDown ??= PressedIn).OnMouseUp(_onMouseUp ??= ReleasedIn);
        if (TypeToSelect)
        {
            node.OnTextInput(_onTextInput ??= RootText, keyboard: false);
        }

        node.OnWindowActive(_onWindowActive ??= WindowActive);
        if ((!UsesVirtualFocus || SelectOnRemoval) && (!_following || _followTab.IsDisposed))
        {
            _following = true;
            _followTab = Reactive.Effect(FollowTabKey);
        }

        if (RowMenu is not null)
        {
            ReadyMenus();
        }

        if (UsesVirtualFocus)
        {
            node.ActiveDescendant(_activeRow ??= ActiveRow);
            node.OnWindowFocus(_onFocusMoved ??= FocusMoved);
        }
        else
        {
            if (!RootHoldsFocus)
            {
                node.OnFocus(_onRootFocus ??= f =>
                {
                    if (f)
                    {
                        FocusIn();
                    }
                });
            }

            node.OnWindowFocus(_onFocusMoved ??= FocusMoved);
            node.TabStop(!_hasTab || !_tabRow.IsAlive);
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
    public Node Row(Node node, TKey key)
    {
        RowEntry entry;
        if (_spareEntries.TryPop(out var spare))
        {
            spare.Reuse(node, key);
            entry = spare;
        }
        else
        {
            entry = new RowEntry(this, node, key);
        }

        return Wire(node, entry);
    }

    /// <summary>Makes a node the row a virtual list gives one item and then another, keyed by its item.</summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="node">The row.</param>
    /// <param name="row">The virtual list's row.</param>
    /// <param name="key">The key of an item.</param>
    /// <returns>The node.</returns>
    public Node Row<T>(Node node, VirtualRow<T> row, Func<T, TKey> key)
    {
        var entry = new RowEntry(this, node, () => key(row.Item), () => row.Parked);
        row.Add(new Returning<T>(entry, key));
        return Wire(node, entry);
    }

    /// <summary>Makes a node the row of the item a function names, following it as it changes.</summary>
    /// <param name="node">The row.</param>
    /// <param name="key">The key of the item it shows, read as a signal.</param>
    /// <returns>The node.</returns>
    /// <remarks>A row the collection says is disabled takes no focus: a press on it leaves focus where it was.</remarks>
    public Node Row(Node node, Func<TKey> key) => Wire(node, new RowEntry(this, node, key));

    /// <summary>Makes a node the check box of an item whose key doesn't change, in the item's row: it is checked while the item is selected, and pressing it selects or deselects that item alone.</summary>
    /// <param name="node">The box, inside the row.</param>
    /// <param name="key">The item's key.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Shift with a press gives the items from the one pressed last the same state. A press leaves focus on the row, and Space
    /// presses the box while the box itself has focus; it isn't a Tab stop. It holds <see cref="NodeStates.Checked"/> for its
    /// looks, and is named "Select" unless the app names it.
    /// </remarks>
    public Node SelectionBox(Node node, TKey key) => MakeBox(node).Checked(() => Selection.IsSelected(key));

    /// <summary>Makes a node the check box of the item a function names, as <see cref="SelectionBox(Node, TKey)"/> does for one item.</summary>
    /// <param name="node">The box, inside the row.</param>
    /// <param name="key">The key of the item its row shows, read as a signal.</param>
    /// <returns>The node.</returns>
    public Node SelectionBox(Node node, Func<TKey> key) => MakeBox(node).Checked(() => Selection.IsSelected(key()));

    /// <summary>Makes a node the check box of the item a virtual list's row shows, as <see cref="SelectionBox(Node, TKey)"/> does for one item.</summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="node">The box, inside the row.</param>
    /// <param name="row">The virtual list's row.</param>
    /// <param name="key">The key of an item.</param>
    /// <returns>The node.</returns>
    public Node SelectionBox<T>(Node node, VirtualRow<T> row, Func<T, TKey> key) => MakeBox(node).Checked(() => Selection.IsSelected(key(row.Item)));

    Node MakeBox(Node node)
    {
        node.Role(Role.CheckBox).DefaultLabel("Select").Focusable(false).TabStop(false)
            .OnAccessAction(AccessAction.Click, _clicked ??= Clicked);
        node.Store.InputRef(node).RowPart = RowPart.Box;
        return node;
    }

    /// <summary>Makes a node the check box over all of the items, as in a table's header: checked while every one is selected, mixed while some are.</summary>
    /// <param name="node">The box, outside the rows.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Pressing it selects every item that isn't disabled, or, when they all are, deselects them. It counts the items in the
    /// list now (<see cref="Selected"/>) and turns only those over: one that was filtered out stays selected, or not, as it was.
    /// It is a Tab stop of its own. It holds <see cref="NodeStates.Checked"/> and <see cref="NodeStates.Indeterminate"/>
    /// for its looks, and is named "Select all" unless the app names it.
    /// </remarks>
    public Node SelectAllBox(Node node) => node.Role(Role.CheckBox).DefaultLabel("Select all").ActivateOnEnter(false)
        .Checked(() => Selected.All)
        .OnClick(e =>
        {
            var details = ChangeDetails.From(e, ChangeReason.ItemPress);
            Selection.TurnAll(Collection, Selected.All != true, ref details);
        });

    /// <summary>Returns a value indicating whether a key is for the control that has focus rather than for the list: a button in a row, or a field.</summary>
    /// <param name="k">The key.</param>
    /// <returns><see langword="true"/> if what has focus is a field in a row, or in a popup that opens from inside the list, whose
    /// keys are all its own, or if it is another control in the list and the key is Enter or Space, which press it; otherwise,
    /// <see langword="false"/>.</returns>
    /// <remarks>The list's container asks it of each key. What handles more keys for the list, as a tree does, asks it first.</remarks>
    public bool LeavesToControl(KeyDownEvent k)
    {
        var part = FocusedPart(out var focused, out var row);
        if (part == RowPart.Apart)
        {
            return true;
        }

        if (part != RowPart.Control || row is null && UsesVirtualFocus)
        {
            return false;
        }

        if (k.Key is Key.Enter or Key.Space)
        {
            return true;
        }

        return (focused.Store.Ui[focused.Id].Flags & UiFlags.Editor) != 0
            && (row is not null || k.Key is not (Key.Up or Key.Down or Key.PageUp or Key.PageDown));
    }

    /// <summary>What of the list has focus: nothing that says so, for a row, the container and what is outside.</summary>
    RowPart FocusedPart(out Node focused, out RowEntry? row)
    {
        row = null;
        focused = _root.IsAlive ? _root.FocusedInWindow() : default;
        if (!focused.IsAlive || focused == _root || _entries.ContainsKey(focused) || !_root.Contains(focused))
        {
            return RowPart.None;
        }

        return PartOf(focused, out row);
    }

    /// <summary>What a node in the list is to the row around it, which is null for one outside the rows, such as in a header, or in a popup.</summary>
    RowPart PartOf(Node node, out RowEntry? row)
    {
        var part = RowPart.None;
        for (var n = node; n.IsAlive && n != _root; n = n.Parent)
        {
            if (TryGetEntry(n, out var entry))
            {
                row = entry;
                return part;
            }

            var own = n.Store.RowPartOf(n.Id);
            if (own == RowPart.Apart)
            {
                row = null;
                return own;
            }

            if (part == RowPart.None)
            {
                part = own;
            }
        }

        row = null;
        return part;
    }

    bool IRowHolder.IsRow(Node node) => _entries.ContainsKey(node);

    bool RootKey(KeyDownEvent k)
    {
        if (RowMenu is not null && k is { Key: Key.Menu, Modifiers: Modifiers.None } or { Key: Key.F10, Modifiers: Modifiers.Shift })
        {
            return OpensMenu();
        }

        if (k.Key == Key.Space && (k.Modifiers & ~(Modifiers.Shift | PlatformConventions.Current.ToggleModifier)) == 0
            && FocusedPart(out var box, out var row) == RowPart.Box && row is not null)
        {
            if (!k.IsRepeat)
            {
                PressBox(row.Key, k.Modifiers, PointerKind.Keyboard, box);
            }

            return true;
        }

        return !LeavesToControl(k) && HandleKey(k);
    }

    bool RootText(TextInputEvent text) =>
        FocusedPart(out _, out _) is var part && part != RowPart.Apart && (UsesVirtualFocus || part is not (RowPart.Control or RowPart.Box))
            && _typeahead.Text(in text);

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
        int target = k.Key switch
        {
            Key.Down or Key.Up or Key.Left or Key.Right => Arrow(k.Key, current),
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
                && !Selection.DisallowEmpty && !Selection.IsEmpty && !_root.EscapeClosesAround():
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

    Node Wire(Node node, RowEntry entry)
    {
        node.Role(ItemRole(Role));
        if (entry.Source is { } source)
        {
            Reactive.Bind(entry, source, static (e, k) => e.Rekey(k));
        }
        else
        {
            entry.Rekey(entry.Key);
        }

        _entries[node] = entry;
        Reactive.OnCleanup(entry, static e => ((RowEntry)e).Removed());
        if (Selection.Mode != SelectionMode.None)
        {
            Reactive.Bind(node, entry, static (n, e) =>
            {
                bool on = e.List.Selection.IsSelected(e.Key);
                var store = n.Store;
                store.AccessRef(n).Selected = (sbyte)(on ? 1 : 0);
                store.SetComponentStates(n, NodeStates.Selected | NodeStates.Emphasized,
                    !on ? NodeStates.None : e.List._emphasis.Value ? NodeStates.Selected | NodeStates.Emphasized : NodeStates.Selected);
            });
        }

        Reactive.Bind(node, entry, static (n, e) => e.List.Describe(n, e.Key));
        if (UsesVirtualFocus)
        {
            node.Focusable(false).KeepsFocus();
            if (HighlightOnHover)
            {
                node.OnHover(_hovered ??= HoveredRow);
            }
        }

        if (OnChoose is not null)
        {
            node.OnClick(_released ??= ReleasedRow);
        }

        node.OnAccessAction(AccessAction.Click, _clicked ??= Clicked);
        if (RowMenu is not null && MenusUnasked)
        {
            HoldMenu(node);
        }

        return node;
    }

    bool TryGetEntry(Node node, out RowEntry entry)
    {
        if (node.IsAlive && _entries.TryGetValue(node, out entry!))
        {
            return true;
        }

        entry = null!;
        return false;
    }

    RowEntry? HandledRow() => _root.IsAlive && TryGetEntry(_root.Store.HandlerNodeIn(_root.Id), out var e) ? e : null;

    void PressedIn(MouseDownEvent e)
    {
        _pressedBy = e.Pointer;
        TryTakeTouched(e.PointerId, out _);
        if (e.Button == MouseButton.Right && RowMenu is not null)
        {
            PressedForMenu(e);
            return;
        }

        if (e.Button != MouseButton.Left || PressedRow(out bool box) is not { } entry)
        {
            return;
        }

        if (PlatformConventions.Current.Touches(e.Pointer))
        {
            (_touched ??= []).Add((entry, entry.Key, box, e));
        }
        else
        {
            entry.Pressed(e, box);
        }
    }

    /// <summary>A finger chooses as it lifts, from the item it pressed: until then it may be scrolling the list.</summary>
    void ReleasedIn(MouseUpEvent e)
    {
        if (e.Button == MouseButton.Right && RowMenu is not null)
        {
            ReleasedForMenu();
        }

        if (TryTakeTouched(e.PointerId, out var touched) && !e.IsCanceled && PressedRow(out bool box) == touched.Row && box == touched.Box
            && Eq.Equals(touched.Row.Key, touched.Key))
        {
            touched.Row.Pressed(touched.Press, box);
        }
    }

    bool TryTakeTouched(byte finger, out (RowEntry Row, TKey Key, bool Box, MouseDownEvent Press) touched)
    {
        for (int i = 0; _touched is { } all && i < all.Count; i++)
        {
            if (all[i].Press.PointerId == finger)
            {
                touched = all[i];
                all.RemoveAt(i);
                return true;
            }
        }

        touched = default;
        return false;
    }

    /// <summary>Gets the item a press is for, while the list's container hears the press: none for one on a control in a row, which is the control's.</summary>
    /// <param name="key">The item's key, when there is one.</param>
    /// <param name="pressed">The innermost node pressed, in the item's row.</param>
    /// <returns><see langword="true"/> if the press is an enabled item's; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// Ask it in a handler of the container's own, such as one that does something with a double press on a cell. It answers
    /// for a press of any button, a secondary one too, which selects nothing by itself: <see cref="RowMenu"/> opens a menu for
    /// that, and <see cref="TrySelectForMenu"/> selects the row for one that the app draws.
    /// </remarks>
    public bool TryGetPressed(out TKey key, out Node pressed)
    {
        if (PressedRow(out bool box) is { } row && !box && !KeyDisabled(row.Key))
        {
            (key, pressed) = (row.Key, _root.Store.PressTargetIn(_root.Id));
            return true;
        }

        (key, pressed) = (default!, default);
        return false;
    }

    /// <summary>The row a press is for: none for a press on a control in it.</summary>
    /// <param name="box">Whether the press is on the row's selection box.</param>
    RowEntry? PressedRow(out bool box)
    {
        box = false;
        if (!_root.IsAlive)
        {
            return null;
        }

        var store = _root.Store;
        var part = PartOf(store.PressTargetIn(_root.Id), out var row);
        box = part == RowPart.Box;
        return row is null || part == RowPart.Control || store.IsDisabled(row.Node.Id) ? null : row;
    }

    void FocusMoved(Node now)
    {
        if (!UsesVirtualFocus && TryGetEntry(now, out var entry))
        {
            StopWaiting();
            NoteFocus(now, true);
            entry.Focused();
            return;
        }

        bool focusIn = now.IsAlive && (now == _root || now == _control || _root.IsAlive && _root.Contains(now));
        RowEntry? around = null;
        if (focusIn && !UsesVirtualFocus && now != _root)
        {
            PartOf(now, out around);
        }

        if (now != _root)
        {
            StopWaiting();
        }

        NoteFocus(now, focusIn);
        around?.Focused();
    }

    /// <summary>Whether a row was asked to take focus in the frame that shows it, and hasn't yet.</summary>
    bool Waiting => _asked.IsAlive && _asked.Store.PendingFocus == _asked;

    /// <summary>Gives the focused item's row focus in the frame that shows it: one out of view waits until it comes back.</summary>
    /// <remarks>A row given its item again, as the item changed, gives focus back to the node in it that had it.</remarks>
    void Ask(Node row)
    {
        var to = row == _leftRow && _leftFocus.IsAlive && row.Contains(_leftFocus) ? _leftFocus : row;
        (_leftRow, _leftFocus) = (default, default);
        _pendingFocus = false;
        (_asked, _askedRow) = (to, row);
        row.Store.FocusInFrame(to);
    }

    /// <summary>Whether a row still shows an item: a virtual list may have given it the next one, which the list hears of later in the same batch.</summary>
    bool Shows(Node row, TKey key)
    {
        if (!_entries.TryGetValue(row, out var entry) || entry.Source is null)
        {
            return true;
        }

        using (Reactive.UntrackScope())
        {
            return Eq.Equals(entry.Key, key);
        }
    }

    /// <summary>A virtual list gives a row another item, or its own anew: focus on it is the item's, and goes where the item does.</summary>
    void NoteLeft(Node row, TKey key)
    {
        if (!UsesVirtualFocus && _hasFocused && Eq.Equals(_focused, key) && row.IsAlive && row.FocusedInWindow() is { IsAlive: true } held && row.Contains(held))
        {
            (_leftRow, _leftFocus, _pendingFocus) = (row, held, true);
        }
    }

    /// <summary>
    /// Lets go of focus meant for a row that isn't in view: the list's focus went to another item or left the list, and the
    /// row would take it back as it came into view.
    /// </summary>
    void StopWaiting()
    {
        if (Waiting)
        {
            _asked.Store.PendingFocus = default;
        }

        (_asked, _askedRow, _leftRow, _leftFocus, _pendingFocus) = (default, default, default, default, false);
    }

    void NoteFocus(Node now, bool focusIn)
    {
        if (focusIn && !_focusIn)
        {
            _windowActive = now.IsWindowActive();
        }

        _focusIn = focusIn;
        _emphasis.Value = focusIn && _windowActive;
    }

    void SelectAllAction(Edit.SelectAll _)
    {
        var all = new ChangeDetails(ChangeReason.Keyboard, PointerKind.Keyboard, Modifiers.None);
        Selection.SelectAll(Collection, ref all);
    }

    void WindowActive(bool active)
    {
        _windowActive = active;
        _emphasis.Value = _focusIn && active;
    }

    /// <summary>Assistive technology presses a row, or a box in one.</summary>
    void Clicked(string? value)
    {
        if (HandledRow() is { } pressed)
        {
            pressed.Clicked(value);
            return;
        }

        var box = _root.IsAlive ? _root.Store.HandlerNodeIn(_root.Id) : default;
        if (box.IsAlive && PartOf(box, out var row) == RowPart.Box && row is not null)
        {
            PressBox(row.Key, Modifiers.None, null, box);
        }
    }

    /// <summary>What a press on an item's selection box does, or Space on it.</summary>
    void PressBox(TKey key, Modifiers mods, PointerKind? pointer, Node box)
    {
        if (Selection.Mode == SelectionMode.None || KeyDisabled(key))
        {
            return;
        }

        var details = new ChangeDetails(ChangeReason.ItemPress, pointer, mods, box);
        if ((mods & Modifiers.Shift) != 0)
        {
            Selection.ExtendTo(key, Collection, RangeSelection.Match, ref details);
        }
        else
        {
            Selection.Toggle(key, ref details);
        }
    }

    void ReleasedRow(ClickEvent e) => HandledRow()?.Released(e);

    void HoveredRow(bool on) => HandledRow()?.Hovered(on);

    void Describe(Node node, TKey key)
    {
        var c = Collection is FilteredCollection<TKey> filtered ? filtered.Source : Collection;
        int i = c.IndexOf(key);
        bool off = i >= 0 && c.IsDisabled(i);
        node.Store.SetDisabled(node, off);
        if (!UsesVirtualFocus)
        {
            node.Focusable(!off).KeepsFocus(off);
        }

        if (Role == Role.Tree && c is ITreeRows<TKey> tree)
        {
            NodeExtensions.SetExpanded(node, i >= 0 && tree.HasChildrenAt(i) ? tree.IsExpanded(key) : null);
            node.Store.AccessRef(node).Level = i >= 0 ? tree.LevelAt(i) + 1 : 0;
        }
    }

    bool KeyDisabled(TKey key)
    {
        int i = Collection.IndexOf(key);
        return i >= 0 && Collection.IsDisabled(i);
    }

    Node ActiveRow()
    {
        _ = _rowsVersion.Value;
        return TryGetFocused(out var key) ? RowOf(key) : default;
    }

    void FollowTabKey()
    {
        _ = _tabVersion.Value;
        if (Selection.Mode == SelectionMode.Multiple || SelectOnRemoval)
        {
            _ = Selection.Count;
        }

        var c = Collection;
        bool over = StartedOver, went = false;
        int count = c.Count, at = CurrentIndex(c, over, out bool replaces);
        bool has = at >= 0;
        var next = has ? c.KeyAt(at) : default!;
        var was = _focused;
        if (has && _hasFocused)
        {
            went = !Eq.Equals(next, was);
            var held = (went || over) && _root.IsAlive ? _root.FocusedInWindow() : default;
            bool holds = held.IsAlive && _root.Contains(held), sent = over || went && IsSent;
            if (went)
            {
                MakeCurrent(next, at, reveal: !sent && (holds || UsesVirtualFocus && _focusIn));
            }
            else
            {
                NotePlace(at);
            }

            if (sent && holds && !UsesVirtualFocus && !(RowOf(next) is { IsAlive: true } row && Shows(row, next)))
            {
                WaitOnRoot();
            }
        }

        if (!UsesVirtualFocus)
        {
            MoveTab(next, has, has ? RowOf(next) : default);
        }

        if (SelectOnRemoval)
        {
            bool led = went && Selection.Keys.HoldsUntracked(was);
            FollowRemoval(c, over, led || _extras!.Chosen!.HasMoved, led && !replaces ? -1 : at);
        }

        if (count > 0 && Layout is IVirtualList list)
        {
            _startsSeen = list.Starts;
        }
    }

    /// <summary>Whether the rows lie in a list that has gone back to its start to show another thing since this one last looked: nothing in it is in the place of what was.</summary>
    bool StartedOver => Layout is IVirtualList { StartedOver: true } list && list.Starts != _startsSeen;

    /// <summary>Whether the layout is about to show a place of its own, which an item that takes focus by itself leaves alone.</summary>
    bool IsSent => Layout is IVirtualList { IsSent: true };

    /// <summary>The item Tab comes to: the current one, or the one now in its place, else the first selected, else the first enabled; or -1.</summary>
    /// <param name="c">The items.</param>
    /// <param name="over">Whether the list shows another thing.</param>
    /// <param name="replaces">Whether it is in the place of the current one, which has gone. Where nothing that was around that one is
    /// left, the one that has its index now keeps the view where it is, and replaces nothing.</param>
    int CurrentIndex(IKeyedCollection<TKey> c, bool over, out bool replaces)
    {
        replaces = false;
        if (_hasFocused)
        {
            int at = c.IndexOf(_focused);
            if (at >= 0)
            {
                return at;
            }

            if (!over && _place is { } place)
            {
                at = place.Find(c);
                replaces = at >= 0;
                at = replaces ? at : Nearby(c, place.At);
                if (at >= 0)
                {
                    return at;
                }
            }
        }

        return StartOf(c);
    }

    /// <summary>The first item selected, else the first enabled; or -1.</summary>
    int StartOf(IKeyedCollection<TKey> c)
    {
        for (int s = 0; s < Selection.Count; s++)
        {
            if (c.IndexOf(Selection.Keys.KeyAt(s)) is var selected and >= 0)
            {
                return selected;
            }
        }

        return Edge(first: true);
    }

    /// <summary>Notes where the current item is, if something would ask once it has gone.</summary>
    void NotePlace(int at)
    {
        if (_following)
        {
            (_place ??= new Place()).Note(this, at);
        }
    }

    /// <summary>
    /// Moves the Tab stop to a key and its row, from the row that held it: called as focus moves, and by the effect that
    /// follows the collection and the selection.
    /// </summary>
    void MoveTab(TKey next, bool has, Node row)
    {
        if (has == _hasTab && (!has || Eq.Equals(next, _tab)))
        {
            return;
        }

        var was = _tabRow;
        (_tab, _hasTab, _tabRow) = (next, has, row);
        if (was.IsAlive)
        {
            was.TabStop(false);
        }

        if (row.IsAlive)
        {
            row.TabStop(true);
        }

        UpdateRootStop();
    }

    void UpdateRootStop()
    {
        if (_root.IsAlive && !UsesVirtualFocus)
        {
            _root.TabStop(!_hasTab || !_tabRow.IsAlive);
        }
    }

    /// <summary>
    /// The list itself took focus, which is the current item's, and shows it: a person came to the list. Where the window moved focus here,
    /// off the row of an item that went as the list started over, the top stays in view.
    /// </summary>
    void FocusIn()
    {
        if (!_hasTab || _stays)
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
            bool stays = Layout is IVirtualList list && list.Starts != _startsSeen && _root.Store.FindWindow(_root.Id) is { MovesFocusOut: true };
            MakeCurrent(_tab, i, reveal: !stays && !IsSent);
        }
    }

    /// <summary>The item an arrow key moves to, -1 where there is none that way, or -2 for a key that isn't the list's.</summary>
    int Arrow(Key key, int current)
    {
        bool sideways = key is Key.Left or Key.Right, along = sideways == (Orientation == Orientation.Horizontal);
        int by = key == Key.Down || key == (Direction == TextDirection.RightToLeft ? Key.Left : Key.Right) ? 1 : -1;
        if (!along && !IsTiled(current))
        {
            return -2;
        }

        if (sideways || current < 0 || !IsTiled(current))
        {
            return Step(current, by);
        }

        int to = NextLine(current, by, Loop);
        return to < 0 && !along ? -2 : to;
    }

    /// <summary>Whether items lie side by side about <paramref name="current"/>, so that up and down isn't next and before.</summary>
    bool IsTiled(int current)
    {
        if (Layout is { } layout)
        {
            return layout.Columns > 1;
        }

        int count = Collection.Count, at = Math.Max(0, current);
        if (count < 2 || !CanTile(RowOf(Collection.KeyAt(Math.Min(at, count - 1)))))
        {
            return false;
        }

        for (int i = Math.Max(0, at - 2); i <= at + 1 && i + 1 < count; i++)
        {
            Bounds a = BoxOf(i), b = BoxOf(i + 1);
            if (SameLine(a, b) && (a.Right <= b.X + 0.5f || b.Right <= a.X + 0.5f))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether anything between the list and a row lays out more than a column, which spares a plain list the measuring.</summary>
    bool CanTile(Node row)
    {
        if (!row.IsAlive)
        {
            return false;
        }

        var tree = row.Store.Tree;
        for (int p = tree.Parent(row.Id); p != 0; p = tree.Parent(p))
        {
            ref readonly var st = ref tree.StyleOf(p);
            if (st.Display == Display.Grid ? GridLayout.ColumnsOf(tree, p) > 1 : st.Direction != FlexDirection.Column || st.Wrap != FlexWrap.NoWrap)
            {
                return true;
            }

            if (p == _root.Id)
            {
                break;
            }
        }

        return false;
    }

    /// <summary>
    /// The item in the next line that has one to focus which lies over or under the middle of <paramref name="current"/>, or
    /// the nearest to it, the first of two as near; or -1.
    /// </summary>
    int NextLine(int current, int by, bool loop)
    {
        var c = Collection;
        int count = c.Count;
        if (Layout is { Columns: var columns })
        {
            int lines = (count + columns - 1) / columns, column = current % columns;
            for (int n = 1; n < lines; n++)
            {
                int line = (current / columns) + (by * n), best = -1;
                if (line < 0 || line >= lines)
                {
                    if (!loop)
                    {
                        return -1;
                    }

                    line = ((line % lines) + lines) % lines;
                }

                for (int i = line * columns; i < Math.Min(count, (line + 1) * columns); i++)
                {
                    if (!c.IsDisabled(i) && (best < 0 || Math.Abs((i % columns) - column) < Math.Abs((best % columns) - column)))
                    {
                        best = i;
                    }
                }

                if (best >= 0)
                {
                    return best;
                }
            }

            return -1;
        }

        var from = BoxOf(current);
        var at = from;
        bool left = false, wrapped = false;
        int found = -1;
        float nearest = float.PositiveInfinity;
        for (int n = 1; n < count; n++)
        {
            int i = current + (by * n);
            if (i < 0 || i >= count)
            {
                if (!loop || (found >= 0 && !wrapped))
                {
                    break;
                }

                wrapped = true;
                i = ((i % count) + count) % count;
            }

            var box = BoxOf(i);
            if (box.Height <= 0)
            {
                continue;
            }

            if (!SameLine(at, box))
            {
                if (found >= 0 || (left && SameLine(from, box)))
                {
                    break;
                }

                (at, left) = (box, true);
            }

            float middle = from.X + (from.Width / 2), away = Math.Max(0, Math.Max(box.X - middle, middle - box.Right));
            if (left && !c.IsDisabled(i) && (away < nearest - 0.5f || (by < 0 && away < nearest + 0.5f)))
            {
                (found, nearest) = (i, away);
            }
        }

        return found;
    }

    static bool SameLine(in Bounds a, in Bounds b) =>
        Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y) > Math.Min(a.Height, b.Height) / 2;

    /// <summary>Where an item's row lies in the list, or nothing for one with no row.</summary>
    Bounds BoxOf(int index)
    {
        var row = RowOf(Collection.KeyAt(index));
        if (!row.IsAlive)
        {
            return default;
        }

        var tree = row.Store.Tree;
        var box = tree.Box(row.Id).Local;
        for (int p = tree.Parent(row.Id); p != 0 && p != _root.Id; p = tree.Parent(p))
        {
            box = box.Offset(new Point(tree.Box(p).X, tree.Box(p).Y));
        }

        return box;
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
            target = layout.IndexAtOffset(down ? at + view : at - view) + (current % layout.Columns);
        }
        else if (Orientation == Orientation.Vertical && _root.IsAlive && IsTiled(current))
        {
            target = current;
            float top = BoxOf(current).Y, view = Size(_root);
            for (int next = NextLine(current, down ? 1 : -1, loop: false); next >= 0 && (target == current || Math.Abs(BoxOf(next).Y - top) <= view);
                next = NextLine(next, down ? 1 : -1, loop: false))
            {
                target = next;
            }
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
        MakeCurrent(key, index, reveal: true);
        if (Selection.Mode == SelectionMode.None)
        {
            return;
        }

        var toggleMod = PlatformConventions.Current.ToggleModifier;
        var details = new ChangeDetails(reason, PointerKind.Keyboard, mods);
        if ((mods & Modifiers.Shift) != 0 && Selection.Mode == SelectionMode.Multiple)
        {
            Selection.ExtendTo(key, Collection, RangeFor(mods) ?? PlatformConventions.Current.ShiftSelection, ref details);
        }
        else if ((mods & toggleMod) == 0 && (SelectOnFocus ?? Selection.EffectiveBehavior == SelectionBehavior.Replace))
        {
            Selection.Replace(key, ref details);
        }
    }

    /// <summary>What Shift does with these modifiers, or null where the platform has the toggle modifier win.</summary>
    RangeSelection? RangeFor(Modifiers mods)
    {
        var conventions = PlatformConventions.Current;
        return Selection.EffectiveBehavior == SelectionBehavior.Toggle ? RangeSelection.Match
            : (mods & conventions.ToggleModifier) != 0 ? conventions.ToggleShiftSelection
            : conventions.ShiftSelection;
    }

    /// <summary>The first enabled item from an index on, else the nearest enabled one before; or -1.</summary>
    static int Nearby(IKeyedCollection<TKey> c, int at)
    {
        int count = c.Count;
        if (at < 0 || count == 0)
        {
            return -1;
        }

        for (int i = Math.Min(at, count - 1); i < count; i++)
        {
            if (!c.IsDisabled(i))
            {
                return i;
            }
        }

        for (int i = Math.Min(at, count) - 1; i >= 0; i--)
        {
            if (!c.IsDisabled(i))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Brings focus to an item from wherever it is.</summary>
    /// <remarks>One batch, as in <see cref="MakeCurrent"/>: a popup that closes as focus leaves it may have its app focus another item, which then comes last.</remarks>
    void GiveFocus(TKey key, int index, bool reveal)
    {
        using var _ = Reactive.BatchScope();
        if (UsesVirtualFocus)
        {
            MakeCurrent(key, index, reveal);
            HoldFocus();
            return;
        }

        MakeCurrent(key, index, reveal, focusRow: false);
        var row = RowOf(key);
        if (row.IsAlive && Shows(row, key))
        {
            StopWaiting();
            row.Focus();
        }
        else if (_root.IsAlive)
        {
            WaitOnRoot();
        }
    }

    /// <summary>Gives the list itself focus until the current item has a row. Left on a row that goes, the window would move it here, as if the person had come to the list.</summary>
    void WaitOnRoot()
    {
        _stays = true;
        _root.Focus();
        _stays = false;
        StopWaiting();
        _pendingFocus = true;
    }

    /// <remarks>What follows the current item runs once focus is on its row and the list is told to show it: it may make another one current.</remarks>
    void MakeCurrent(TKey key, int index, bool reveal, bool focusRow = true)
    {
        using var _ = Reactive.BatchScope();
        bool moved = !_hasFocused || !Eq.Equals(_focused, key);
        if (moved)
        {
            if (_hasFocused)
            {
                _focusKeys.Mark(_focused);
            }

            (_focused, _hasFocused) = (key, true);
            _focusKeys.Mark(key);
            _focusVersion.Value++;
        }

        NotePlace(index);
        var row = RowOf(key);
        if (moved)
        {
            Light(row);
            if (!UsesVirtualFocus)
            {
                MoveTab(key, true, row);
            }
        }

        if (focusRow && !UsesVirtualFocus && _root.IsAlive && HeldIn() is var held && held.IsAlive)
        {
            if (row.IsAlive && Shows(row, key))
            {
                if (!held.Equals(row) || row == _leftRow)
                {
                    StopWaiting();
                    if (PendingIn().IsAlive)
                    {
                        row.Store.PendingFocus = default;
                    }

                    row.Focus();
                }
            }
            else
            {
                StopWaiting();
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

    /// <summary>The node in the list that has focus, or is to have it in the frame that shows it, as a row built anew does.</summary>
    Node HeldIn()
    {
        var held = _root.FocusedInWindow();
        return !held.IsAlive ? PendingIn() : _root.Contains(held) ? held : default;
    }

    Node PendingIn() => _root.Store.PendingFocus is { IsAlive: true } to && _root.Contains(to) ? to : default;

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
        if ((mods & Modifiers.Shift) != 0 && Selection.Mode == SelectionMode.Multiple
            && (RangeFor(mods) ?? (pointer == PointerKind.Keyboard ? PlatformConventions.Current.ShiftSelection : null)) is { } range)
        {
            Selection.ExtendTo(key, Collection, range, ref details);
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
        if (had && !Eq.Equals(old, key) && _rows.TryGetValue(old, out var at) && at.Equals(node))
        {
            _rows.Remove(old);
            RowsChanged(old);
        }

        if (node == _askedRow)
        {
            if (Waiting)
            {
                _asked.Store.PendingFocus = default;
                (_leftRow, _leftFocus, _pendingFocus) = (node, _asked, true);
            }

            (_asked, _askedRow) = (default, default);
        }

        _rows[key] = node;
        if (!UsesVirtualFocus)
        {
            node.TabStop(_hasTab && Eq.Equals(_tab, key));
        }

        RowsChanged(key);
        if (_hasFocused && Eq.Equals(_focused, key) && (_pendingFocus || Waiting))
        {
            Ask(node);
        }
    }

    void Unregister(Node node, TKey key)
    {
        if (_rows.TryGetValue(key, out var at) && at.Equals(node))
        {
            _rows.Remove(key);
            RowsChanged(key);
        }

        if (node == _askedRow)
        {
            (_asked, _askedRow, _pendingFocus) = (default, default, _hasFocused && Eq.Equals(_focused, key));
        }
    }

    void RowsChanged(TKey key)
    {
        if (_hasFocused && Eq.Equals(_focused, key))
        {
            _rowsVersion.Value = _rowsVersion.Peek() + 1;
            Light(RowOf(key));
        }

        if (_hasTab && Eq.Equals(_tab, key))
        {
            _tabRow = RowOf(key);
            UpdateRootStop();
        }
    }

    /// <summary>
    /// Moves <see cref="NodeStates.Highlighted"/> to the row of the focused key, from the row that held it: called where
    /// the focused key or its row changes, so the highlight follows at once and only two rows are touched.
    /// </summary>
    /// <param name="row">The focused key's row, or the default node when no key has focus or no row shows it.</param>
    void Light(Node row)
    {
        if (!UsesVirtualFocus && !HighlightFocused)
        {
            return;
        }

        var was = _lit;
        if (row == was)
        {
            return;
        }

        _lit = row;
        if (was.IsAlive)
        {
            was.Store.SetComponentStates(was, NodeStates.Highlighted, NodeStates.None);
        }

        if (row.IsAlive)
        {
            row.Store.SetComponentStates(row, NodeStates.Highlighted, NodeStates.Highlighted);
        }
    }

    /// <summary>
    /// Tells the list when a virtual list puts a row aside and when the row comes back. The current item then has no row, so
    /// the list itself is the Tab stop; and one that comes back with the item it had changes no key that would say so.
    /// </summary>
    sealed class Returning<T>(RowEntry entry, Func<T, TKey> key) : RowTraveler<T>
    {
        public override void Leave(T item, bool stays) => entry.Left(stays);

        public override void Arrive(T item) => entry.Returned(key(item));

        public override bool IsSame(T was, T now) => Eq.Equals(key(was), key(now));
    }

    sealed class RowEntry
    {
        public readonly SelectableList<TKey> List;
        public readonly Func<TKey>? Source;
        readonly Func<bool>? _parked;
        Node _node;
        TKey _key;
        bool _has;

        public RowEntry(SelectableList<TKey> list, Node node, TKey key) => (List, _node, _key) = (list, node, key);

        public RowEntry(SelectableList<TKey> list, Node node, Func<TKey> source, Func<bool>? parked = null) =>
            (List, _node, Source, _parked, _key) = (list, node, source, parked, default!);

        public void Reuse(Node node, TKey key)
        {
            _node = node;
            _key = key;
            _has = false;
        }

        public Node Node => _node;

        public bool Parked => _parked?.Invoke() == true;

        public TKey Key => Source is null ? _key : Source();

        public bool TryGetKey(out TKey key)
        {
            key = _key;
            return _has;
        }

        public void Rekey(TKey key)
        {
            List.Rekey(_node, _has, _key, key);
            (_key, _has) = (key, true);
        }

        public void Left(bool stays)
        {
            if (!_has)
            {
                return;
            }

            if (!stays)
            {
                List.NoteLeft(_node, _key);
            }

            List.RowsChanged(_key);
        }

        public void Returned(TKey key)
        {
            if (_has && Eq.Equals(_key, key))
            {
                List.Rekey(_node, true, key, key);
            }
        }

        public void Removed()
        {
            List._entries.Remove(_node);
            if (_has)
            {
                List.Unregister(_node, _key);
            }

            if (Source is null && List._spareEntries.Count < 64)
            {
                _node = default;
                _key = default!;
                _has = false;
                List._spareEntries.Push(this);
            }
        }

        public void Hovered(bool on)
        {
            if (on && List.HighlightOnHover)
            {
                int i = List.Collection.IndexOf(Key);
                if (i >= 0 && !List.Collection.IsDisabled(i))
                {
                    List.MakeCurrent(Key, i, reveal: false);
                }
            }
        }

        public void Focused()
        {
            var k = Key;
            if (List._hasFocused && Eq.Equals(List._focused, k))
            {
                return;
            }

            int i = List.Collection.IndexOf(k);
            if (i >= 0)
            {
                List.MakeCurrent(k, i, reveal: false, focusRow: false);
            }
        }

        public void Pressed(MouseDownEvent e, bool box)
        {
            if (e.Button != MouseButton.Left)
            {
                return;
            }

            var k = Key;
            int i = List.Collection.IndexOf(k);
            if (i < 0 || List.Collection.IsDisabled(i))
            {
                return;
            }

            List.MakeCurrent(k, i, reveal: false);
            if (List.UsesVirtualFocus)
            {
                List.HoldFocus();
            }

            if (box)
            {
                List.PressBox(k, e.Modifiers, e.Pointer, _node);
                return;
            }

            if (List.OnChoose is not null)
            {
                return;
            }

            if (e.ClickCount >= 2 && List.OnAction is { } action && PlatformConventions.Current.ActivateOnDoubleClick
                && List.Selection.EffectiveBehavior == SelectionBehavior.Replace)
            {
                action(k);
                return;
            }

            List.Choose(k, e.Modifiers, e.Pointer, ChangeReason.ItemPress, _node);
        }

        public void Released(ClickEvent e)
        {
            if (e.Button != MouseButton.Left || List.OnChoose is not { } choose)
            {
                return;
            }

            var k = Key;
            int i = List.Collection.IndexOf(k);
            if (i >= 0 && !List.Collection.IsDisabled(i))
            {
                choose(k, ChangeDetails.From(e, ChangeReason.ItemPress, _node));
            }
        }

        public void Clicked(string? value)
        {
            var k = Key;
            int i = List.Collection.IndexOf(k);
            if (i < 0)
            {
                return;
            }

            List.MakeCurrent(k, i, reveal: false);
            if (List.OnChoose is { } choose)
            {
                if (!List.Collection.IsDisabled(i))
                {
                    choose(k, new ChangeDetails(ChangeReason.ItemPress, trigger: _node));
                }

                return;
            }

            List.Choose(k, Modifiers.None, PointerKind.Keyboard, ChangeReason.ItemPress, _node);
        }
    }
}
