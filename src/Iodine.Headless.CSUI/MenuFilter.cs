using System.Globalization;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// What makes a <see cref="Menu{TKey}"/> filterable: a query typed into its <see cref="MenuBase{TKey}.Input"/> field narrows
/// its items to those whose text (the collection's) matches (<see cref="TextFilter"/>: case, accents, spaces and
/// punctuation ignored).
/// </summary>
/// <remarks>
/// Give it to the menu as it is made, <c>new Menu&lt;string&gt;(items) { Filter = new MenuFilter() }</c>; one filter
/// serves one menu.
/// </remarks>
public sealed class MenuFilter
{
    internal readonly Signal<string> Query;
    internal Menu? Owner;

    /// <summary>Initializes a new instance of the <see cref="MenuFilter"/> class.</summary>
    /// <param name="query">The query it starts with.</param>
    /// <remarks>The filter keeps its query itself.</remarks>
    public MenuFilter(string query = "") : this(Signal(query)) { }

    /// <summary>Initializes a new instance of the <see cref="MenuFilter"/> class.</summary>
    /// <param name="query">The signal holding the query, which the filter reads and sets.</param>
    public MenuFilter(Signal<string> query) => Query = query;

    /// <summary>Gets the query as typed.</summary>
    /// <value>The query, read as a signal.</value>
    public string Value => Query.Value;

    /// <summary>Gets or initializes the handler asked before the query changes, with why.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>
    /// The reason is typing (<see cref="ChangeReason.InputChange"/>, <see cref="ChangeReason.InputClear"/>), the clear
    /// button (<see cref="ChangeReason.ClearPress"/>), or the menu closing, which empties it
    /// (<see cref="ChangeReason.PopupClose"/>). <see cref="ChangeDetails.Cancel"/> keeps the query as it is.
    /// </remarks>
    public ChangeHandler<string>? OnChange { get; init; }

    /// <summary>
    /// Gets or initializes the function that says whether an item shows for a query, in place of
    /// <see cref="TextFilter.Contains"/>.
    /// </summary>
    /// <value>
    /// A function given the item's text and the query (trimmed, never empty), or <see langword="null"/> to match with
    /// <see cref="TextFilter.Contains"/>.
    /// </value>
    public Func<string, string, bool>? Match { get; init; }

    /// <summary>Gets or initializes a value indicating whether the query narrows the items.</summary>
    /// <value><see langword="true"/> if the query narrows the items; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
    /// <remarks>
    /// Off, every item shows, for a menu whose collection does its own matching, while the query, the highlight and the
    /// empty part work as before.
    /// </remarks>
    public bool Filters { get; init; } = true;

    /// <summary>Gets or initializes a value indicating whether typing highlights the first match, so Enter chooses it.</summary>
    /// <value><see langword="true"/> if typing highlights the first match; otherwise, <see langword="false"/>. The default is <see langword="false"/>.</value>
    public bool AutoHighlight { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether the first item is highlighted whenever none is, the query empty or
    /// not.
    /// </summary>
    /// <value><see langword="true"/> if an item is always highlighted; otherwise, <see langword="false"/>.</value>
    /// <remarks>The pointer leaving the items then keeps the highlight where it was.</remarks>
    public bool AlwaysHighlight { get; init; }

    /// <summary>Gets or initializes the culture whose rules the default match lower cases by.</summary>
    /// <value>The culture, or <see langword="null"/> for the current culture.</value>
    public CultureInfo? Culture { get; init; }
}

public abstract partial class MenuBase<TKey>
{
    MenuFilter? _filter;
    FilteredCollection<TKey>? _filtered;
    Signal<string?>? _frozenQuery;
    readonly Signal<int> _itemsVersion = Signal(0);
    Node _input;
    string? _acceptedQuery;
    Effect _highlightAlways;
    bool _highlighting;

    /// <summary>Gets or initializes the filter that makes the menu filterable.</summary>
    /// <value>The filter, or <see langword="null"/> for a menu that isn't filterable.</value>
    /// <remarks>
    /// With a filter, focus stays in the menu's <see cref="Input"/> field as it opens, typing narrows its items, the arrow
    /// keys move a highlight through the items that show (the field announces it as its active descendant), and Enter
    /// chooses the highlighted item. Typing no longer jumps to an item by its text: the field takes it.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The filter already serves another menu.</exception>
    public MenuFilter? Filter
    {
        get => _filter;
        init
        {
            if (value is null)
            {
                return;
            }

            if (value.Owner is not null)
            {
                throw new InvalidOperationException("Iodine: A menu filter serves one menu.");
            }

            value.Owner = this;
            _filter = value;
            _frozenQuery = Signal<string?>(null);
        }
    }

    /// <summary>
    /// Makes a text field the filter's field: a search box that shows the query and takes focus as the menu opens (not
    /// for a touch, which would bring up the keyboard).
    /// </summary>
    /// <param name="field">A text field made without a value of its own (<c>TextField()</c>).</param>
    /// <returns>The field.</returns>
    /// <remarks>
    /// Up and Down move the highlight, Enter chooses the highlighted item, the arrow toward a submenu opens the highlighted
    /// one, and Escape closes the menu. Put it in the popover's surface, beside the menu's <see cref="List"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The menu was made without a <see cref="Filter"/>.</exception>
    public Node Input(Node field)
    {
        if (_filter is null)
        {
            throw new InvalidOperationException("Iodine: A menu's filter field needs a menu made with a Filter.");
        }

        _input = field;
        Nav.Control(field);
        field.Role(Role.SearchBox);
        field.Bind(ShownQuery, static (n, s) => n.Text = s);
        field.FilterEdits(AskQuery);
        field.OnTextChange(QueryEdited);
        field.PassKeys(InputPasses);
        field.OnKeyDown(InputKey);
        return field;
    }

    /// <summary>Makes a node a button that empties the query, shown while there is one.</summary>
    /// <param name="node">The button.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It is no Tab stop, is hidden from assistive technology (the field's own clearing does the same), and leaves focus in
    /// the field.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The menu was made without a <see cref="Filter"/>.</exception>
    public Node Clear(Node node)
    {
        if (_filter is not { } f)
        {
            throw new InvalidOperationException("Iodine: A menu's clear button needs a menu made with a Filter.");
        }

        return node.Role(Role.Button).OnClick(ClearPressed).Focusable(false).KeepsFocus().AccessibilityHidden()
            .PartHidden(() => f.Query.Value.Length == 0);
    }

    /// <summary>
    /// Makes a node what shows while no item matches the query ("No results"): a status a screen reader reads as it
    /// appears.
    /// </summary>
    /// <param name="node">The node, hidden while some item matches.</param>
    /// <returns>The node.</returns>
    /// <exception cref="InvalidOperationException">The menu was made without a <see cref="Filter"/>.</exception>
    public Node Empty(Node node)
    {
        if (_filter is null)
        {
            throw new InvalidOperationException("Iodine: A menu's empty part needs a menu made with a Filter.");
        }

        var shown = Nav.Collection;
        return node.Role(Role.Status).Live().PartHidden(() => shown.Count > 0);
    }

    private protected override bool Filtered => _filter is not null;

    private protected override Node FilterField => _input;

    private protected override void Opening(bool open)
    {
        if (_frozenQuery is null)
        {
            return;
        }

        if (open)
        {
            _frozenQuery.Value = null;
        }
        else
        {
            QueryClosing();
        }
    }

    void FilterCleared()
    {
        if (_frozenQuery is { } frozen)
        {
            frozen.Value = null;
        }
    }

    void StartFilter()
    {
        if (_filter is not { AlwaysHighlight: true } || (_highlighting && !_highlightAlways.IsDisposed))
        {
            return;
        }

        _highlighting = true;
        _highlightAlways = Reactive.Effect(HighlightAlways);
    }

    void ItemMade()
    {
        if (_filter is not null)
        {
            _itemsVersion.Set(_itemsVersion.Peek() + 1);
        }
    }

    string? FilterQuery()
    {
        var f = _filter!;
        if (!f.Filters)
        {
            return "";
        }

        return _frozenQuery!.Value ?? f.Query.Value;
    }

    bool MatchKey(TKey key, string query) => _filter!.Match!(Items.TextAt(Items.IndexOf(key)) ?? "", query);

    bool AnyShownIn(Node group)
    {
        _ = _itemsVersion.Value;
        var list = Nav;
        var c = list.Collection;
        for (int i = 0, n = c.Count; i < n; i++)
        {
            var row = list.RowOf(c.KeyAt(i));
            if (row.IsAlive && group.Contains(row))
            {
                return true;
            }
        }

        return false;
    }

    string ShownQuery() => _frozenQuery!.Value ?? _filter!.Query.Value;

    bool AskQuery(ReadOnlySpan<char> text, int start, int end, ReadOnlySpan<char> insert, EditSource source)
    {
        if (_filter!.OnChange is not { } ask)
        {
            return true;
        }

        var next = string.Concat(text[..start], insert, text[end..]);
        var d = new ChangeDetails(next.Length == 0 ? ChangeReason.InputClear : ChangeReason.InputChange,
            source == EditSource.Assistive ? null : PointerKind.Keyboard);
        ask(next, ref d);
        if (d.IsCanceled)
        {
            return false;
        }

        _acceptedQuery = next;
        return true;
    }

    void QueryEdited(ReadOnlySpan<char> text)
    {
        var accepted = _acceptedQuery;
        _acceptedQuery = null;
        _frozenQuery!.Value = null;
        _filter!.Query.Value = accepted is not null && text.SequenceEqual(accepted) ? accepted : text.ToString();
        HighlightForQuery();
    }

    void HighlightForQuery()
    {
        var f = _filter!;
        bool first = f.AlwaysHighlight || (f.AutoHighlight && !f.Query.Peek().AsSpan().Trim().IsEmpty);
        if (!first || !FocusEdge(last: false))
        {
            Nav.ClearFocus();
        }
    }

    void ClearPressed(ClickEvent click)
    {
        var f = _filter!;
        if (f.Query.Peek().Length == 0)
        {
            return;
        }

        if (f.OnChange is { } ask)
        {
            var d = new ChangeDetails(ChangeReason.ClearPress, click.Pointer, click.Modifiers);
            ask("", ref d);
            if (d.IsCanceled)
            {
                return;
            }
        }
        f.Query.Value = "";
        HighlightForQuery();
        if (_input.IsAlive && _input.CanFocus)
        {
            _input.Focus();
        }
    }

    void QueryClosing()
    {
        var f = _filter!;
        var query = f.Query.Peek();
        if (query.Length == 0)
        {
            return;
        }

        _frozenQuery!.Value = query;
        if (f.OnChange is { } ask)
        {
            var d = new ChangeDetails(ChangeReason.PopupClose);
            ask("", ref d);
            if (d.IsCanceled)
            {
                return;
            }
        }
        f.Query.Value = "";
    }

    void HighlightAlways()
    {
        var list = Nav;
        _ = _itemsVersion.Value;
        bool highlighted = list.FocusedIndex >= 0;
        if (!_store.Mounted || highlighted)
        {
            return;
        }

        using (UntrackScope())
        {
            int i = EdgeIndex(last: false);
            if (i >= 0)
            {
                list.SetCurrent(list.Collection.KeyAt(i), reveal: false);
            }
        }
    }

    bool HighlightedKey(out TKey key)
    {
        var list = Nav;
        int at = list.FocusedIndex;
        if (at < 0)
        {
            key = default!;
            return false;
        }

        key = list.Collection.KeyAt(at);
        return true;
    }

    bool InputPasses(in KeyDownEvent key, int anchor, int caret, int length)
    {
        if (key.Modifiers != Modifiers.None)
        {
            return false;
        }

        if (key.Key is Key.Up or Key.Down)
        {
            return true;
        }

        bool has = HighlightedKey(out var at);
        if (Orientation == Iodine.CSUI.Orientation.Horizontal && key.Key is Key.Left or Key.Right && has)
        {
            return true;
        }

        return key.Key == SubmenuOpenKey() && has && _opens.ContainsKey(at);
    }

    bool InputKey(KeyDownEvent k)
    {
        if (k.Modifiers != Modifiers.None)
        {
            return false;
        }

        var list = Nav;
        bool has = HighlightedKey(out var key);
        if (k.Key == SubmenuOpenKey() && has && _opens.TryGetValue(key, out var submenu))
        {
            submenu.OpenFromFilter(list.RowOf(key));
            return true;
        }

        bool horizontal = Orientation == Iodine.CSUI.Orientation.Horizontal;
        bool across = horizontal && k.Key is Key.Up or Key.Down;
        if (IsForward(k.Key) || IsBackward(k.Key) || across)
        {
            MoveVirtual(across ? k.Key == Key.Down : IsForward(k.Key));
            return true;
        }

        if (k.Key == Key.Enter && has)
        {
            if (!k.IsRepeat && !IsDisabledAt(list.Collection, key))
            {
                Choose(key, new ChangeDetails(ChangeReason.ItemPress, PointerKind.Keyboard, k.Modifiers, list.RowOf(key)));
            }

            return true;
        }

        return false;
    }

    void MoveVirtual(bool down)
    {
        var list = Nav;
        var c = list.Collection;
        if (c.Count == 0)
        {
            return;
        }

        int current = list.FocusedIndex;
        int next;
        if (current < 0)
        {
            next = EdgeIndex(last: !down);
        }
        else
        {
            next = -1;
            for (int i = current + (down ? 1 : -1); i >= 0 && i < c.Count; i += down ? 1 : -1)
            {
                if (!c.IsDisabled(i))
                {
                    next = i;
                    break;
                }
            }

            if (next < 0)
            {
                if (!Loop)
                {
                    return;
                }

                if (_filter is { AutoHighlight: false, AlwaysHighlight: false })
                {
                    list.ClearFocus();
                    return;
                }

                next = EdgeIndex(last: !down);
            }
        }

        if (next >= 0)
        {
            list.SetCurrent(c.KeyAt(next));
        }
    }
}
