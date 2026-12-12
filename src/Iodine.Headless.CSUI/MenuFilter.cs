using System.Globalization;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// What makes a <see cref="Menu"/> filterable: a query typed into its <see cref="Menu.Input"/> field narrows its items
/// to those whose text matches (<see cref="TextFilter"/>: case, accents, spaces and punctuation ignored).
/// </summary>
/// <remarks>
/// Give it to the menu as it is made, <c>new Menu { Filter = new MenuFilter() }</c>; one filter serves one menu.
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
    /// Off, every item shows, for a menu that builds only the matching items itself, while the query, the highlight and
    /// the empty part work as before.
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

public partial class Menu
{
    MenuFilter? _filter;
    VirtualFocus? _nav;
    Memo<string> _filterQuery;
    Signal<string?>? _frozenQuery;
    Signal<int>? _itemsVersion;
    Node _input;
    int _queryVersion;
    TextFilter? _matcher;
    string? _acceptedQuery;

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
            _itemsVersion = Signal(0);
            _nav = new VirtualFocus
            {
                HighlightOnHover = false,
                KeepOnPointerLeave = true,
                StopsBetweenEnds = !(value.AutoHighlight || value.AlwaysHighlight),
                Shows = ShowsNode,
                Moved = NavMoved,
            };
            _filterQuery = Memo(FilterQuery);
            Effect(HighlightAlways);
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
    /// one, and Escape closes the menu.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The menu was made without a <see cref="Filter"/>.</exception>
    public Node Input(Node field)
    {
        var nav = _nav ?? throw new InvalidOperationException("Iodine: A menu's filter field needs a menu made with a Filter.");
        _input = field;
        nav.Control(field);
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
            .Hidden(() => f.Query.Value.Length == 0);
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

        return node.Role(Role.Status).Live().Hidden(AnyShown);
    }

    string FilterQuery()
    {
        _queryVersion++;
        var f = _filter!;
        if (!f.Filters)
        {
            return "";
        }

        var raw = _frozenQuery!.Value ?? f.Query.Value;
        var q = raw.AsSpan().Trim();
        if (q.IsEmpty)
        {
            return "";
        }

        return q.Length == raw.Length ? raw : q.ToString();
    }

    internal bool Shows(Entry e)
    {
        var q = _filterQuery.Value;
        if (e.At == _queryVersion)
        {
            return e.Shown;
        }

        e.At = _queryVersion;
        if (q.Length == 0)
        {
            return e.Shown = true;
        }

        var text = TextNow(e);
        return e.Shown = _filter!.Match is { } match ? match(text, q) : (_matcher ??= new TextFilter(_filter.Culture)).Contains(text, q);
    }

    bool ShowsNode(Node node)
    {
        using (UntrackScope())
        {
            return _items.TryGetValue(node, out var e) && Shows(e);
        }
    }

    bool AnyShown()
    {
        _ = _itemsVersion!.Value;
        foreach (var (node, e) in _items)
        {
            if (node.IsAlive && Shows(e))
            {
                return true;
            }
        }

        return false;
    }

    bool AnyShownIn(Node group)
    {
        _ = _itemsVersion!.Value;
        foreach (var (node, e) in _items)
        {
            if (node.IsAlive && group.Contains(node) && Shows(e))
            {
                return true;
            }
        }

        return false;
    }

    internal Node HidesWhenEmpty(Node group) => _nav is null ? group : group.Hidden(() => !AnyShownIn(group));

    static string TextNow(Entry e)
    {
        if (e.Label is { } label)
        {
            return label;
        }

        if (e.Text is null || (e.Stale && e.Node.IsAlive && !e.Node.TextContentEquals(e.Text)))
        {
            e.Text = e.Node.IsAlive ? e.Node.TextContent() : "";
        }

        e.Stale = false;
        return e.Text;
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
        Highlight(first ? _nav!.Edge(false) : default, null, reveal: true);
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

    void NavMoved(Node node, PointerKind? by) => _highlight.Value = node;

    void HighlightAlways()
    {
        _ = _filterQuery.Value;
        _ = _itemsVersion!.Value;
        var highlighted = _highlight.Value;
        if (!_filter!.AlwaysHighlight || !_store.Mounted || highlighted.IsAlive)
        {
            return;
        }

        using (UntrackScope())
        {
            var first = _nav!.Edge(false);
            if (first.IsAlive)
            {
                Highlight(first);
            }
        }
    }

    Entry? HighlightedEntry() => _highlight.Peek() is { IsAlive: true } h && _items.TryGetValue(h, out var e) ? e : null;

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

        if (_orientation == Iodine.CSUI.Orientation.Horizontal && key.Key is Key.Left or Key.Right && _highlight.Peek().IsAlive)
        {
            return true;
        }

        return key.Key == SubmenuOpenKey() && HighlightedEntry()?.Opens is not null;
    }

    bool InputKey(KeyDownEvent k)
    {
        if (k.Modifiers != Modifiers.None || _nav is not { } nav)
        {
            return false;
        }

        var e = HighlightedEntry();
        if (k.Key == SubmenuOpenKey() && e?.Opens is { } submenu)
        {
            submenu.OpenFromFilter(e.Node);
            return true;
        }
        bool horizontal = _orientation == Iodine.CSUI.Orientation.Horizontal;
        if (_list.IsForward(k.Key) || _list.IsBackward(k.Key) || (horizontal && k.Key is Key.Up or Key.Down))
        {
            nav.Move(horizontal && k.Key is Key.Up or Key.Down ? k.Key == Key.Down : _list.IsForward(k.Key));
            return true;
        }
        if (k.Key == Key.Enter && e is not null)
        {
            if (!k.IsRepeat)
            {
                e.Node.Click();
            }

            return true;
        }
        return false;
    }

    void OpenFromFilter(Node trigger)
    {
        if (IsDisabled)
        {
            return;
        }

        _openLast = false;
        _store.StopTimers();
        if (_store.IsOpenNow)
        {
            _list.Move(default, forward: true);
        }
        else
        {
            _store.Request(true, new ChangeDetails(ChangeReason.ListNavigation, PointerKind.Keyboard, trigger: trigger));
        }
    }
}
