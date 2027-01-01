using Iodine.CSUI;

namespace Iodine.Headless.CSUI;

/// <summary>Specifies which way a column sorts.</summary>
public enum SortDirection : byte
{
    /// <summary>Specifies smallest first.</summary>
    Ascending,

    /// <summary>Specifies largest first.</summary>
    Descending,
}

/// <summary>Represents how a table is sorted: by which column, which way.</summary>
/// <param name="Column">The id of the column the table is sorted by.</param>
/// <param name="Direction">Which way the column sorts.</param>
public readonly record struct SortDescriptor(string Column, SortDirection Direction);

/// <summary>
/// A table of rows from data whose rows are chosen, with columns that sort: the framework's
/// <see cref="SelectableList{TKey}"/> as a grid of rows, a header row of column headers, and cells.
/// </summary>
/// <remarks>
/// <para>Pressing a sortable column's header sorts by it, ascending, then descending; the app sorts its data by
/// <see cref="Sort"/>. Rows can be made with <c>For</c> or by a <see cref="VirtualList{T}"/>.</para>
/// <para>The keys move between rows as a list's do, and into a row's cells: on a row, Right goes to its first cell and
/// Left to its last; on a cell, Left and Right go to the cell beside it, and past either end back to the row; Home and
/// End go to the row's first cell and last; Up, Down, Page Up and Page Down go to the same column of another row. Right
/// to left, Left and Right trade places. A press focuses the row, not the cell.</para>
/// </remarks>
/// <typeparam name="TKey">The type of the rows' keys.</typeparam>
public sealed class Table<TKey>
    where TKey : notnull
{
    readonly HashSet<Node> _cells = new();
    SelectableList<TKey>? _list;
    Node _root;

    /// <summary>Initializes a new instance of the <see cref="Table{TKey}"/> class.</summary>
    /// <param name="rows">The rows.</param>
    /// <param name="selection">The selection, or <see langword="null"/> for a single selection of its own.</param>
    /// <param name="sort">How the table is sorted, or <see langword="null"/> for a signal of its own, unsorted.</param>
    public Table(IKeyedCollection<TKey> rows, SelectionModel<TKey>? selection = null, Signal<SortDescriptor?>? sort = null)
    {
        Rows = rows;
        Selection = selection ?? new SelectionModel<TKey>(SelectionMode.Single);
        Sort = sort ?? new Signal<SortDescriptor?>(null);
    }

    /// <summary>Gets the rows.</summary>
    /// <value>The rows, by key.</value>
    public IKeyedCollection<TKey> Rows { get; }

    /// <summary>Gets the selection.</summary>
    /// <value>The keys of the rows chosen.</value>
    public SelectionModel<TKey> Selection { get; }

    /// <summary>Gets how the table is sorted: the column and direction.</summary>
    /// <value>A signal holding the sort, or <see langword="null"/> while the table isn't sorted.</value>
    public Signal<SortDescriptor?> Sort { get; }

    /// <summary>Gets or initializes the handler asked before the sort changes, which can refuse it.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>Canceling the details keeps the sort as it is.</remarks>
    public ChangeHandler<SortDescriptor>? OnSortChange { get; init; }

    /// <summary>Gets or initializes what Enter, or a double press where the platform acts on one, does with a row.</summary>
    /// <value>The action, given the row's key, or <see langword="null"/> for none.</value>
    public Action<TKey>? OnAction { get; init; }

    /// <summary>Gets or initializes a value indicating whether Escape clears the selection, where several can be chosen.</summary>
    /// <value><see langword="true"/>, the default, if Escape clears it; otherwise, <see langword="false"/>.</value>
    /// <remarks>In a popup or dialog that Escape closes, the table leaves Escape to it either way.</remarks>
    public bool EscapeClears { get; init; } = true;

    /// <summary>Gets the behavior the table's rows are made of.</summary>
    /// <value>The selectable list, made the first time it is read with the options set by then.</value>
    public SelectableList<TKey> List => _list ??= new SelectableList<TKey>(Rows, Selection)
    {
        Role = Role.Grid,
        OnAction = OnAction,
        EscapeClears = EscapeClears,
        TypeToSelect = false,
    };

    /// <summary>Gets or sets where the rows lie, for paging: the virtual list they are made by.</summary>
    /// <value>The layout, or <see langword="null"/> when the rows aren't in a virtual list.</value>
    public IListLayout? Layout
    {
        get => List.Layout;
        set => List.Layout = value;
    }

    /// <summary>Makes a node the table: its role, keys and focus. Its header and rows go inside it.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node)
    {
        _root = node;
        List.Root(node);
        return node.OnKeyDown(CellKey);
    }

    /// <summary>Makes a node the header row, holding the column headers.</summary>
    /// <param name="node">The row.</param>
    /// <returns>The node.</returns>
    public Node Header(Node node) => node.Role(Role.Row);

    /// <summary>Makes a node a column's header; a sortable one sorts the table when pressed.</summary>
    /// <param name="node">The header.</param>
    /// <param name="id">The column's id.</param>
    /// <param name="sortable">Whether pressing it sorts by the column.</param>
    /// <returns>The node.</returns>
    public Node Column(Node node, string id, bool sortable = false)
    {
        node.Role(Role.ColumnHeader);
        if (!sortable)
        {
            return node;
        }

        return node
            .OnClick(e => SortBy(id, e.Pointer))
            .State(NodeStates.Selected, () => Sort.Value?.Column == id)
            .PartDescription(() => DirectionOf(id) switch
            {
                SortDirection.Ascending => "sorted ascending",
                SortDirection.Descending => "sorted descending",
                _ => "",
            });
    }

    /// <summary>Returns which way the table is sorted by a column.</summary>
    /// <param name="id">The column's id.</param>
    /// <returns>The direction, or <see langword="null"/> when the table isn't sorted by it.</returns>
    public SortDirection? DirectionOf(string id) => Sort.Value is { } s && s.Column == id ? s.Direction : null;

    /// <summary>Makes a node the row of an item whose key doesn't change.</summary>
    /// <param name="node">The row.</param>
    /// <param name="key">The row's key.</param>
    /// <returns>The node.</returns>
    public Node Row(Node node, TKey key) => List.Row(node, key);

    /// <summary>Makes a node the row a virtual list gives one item and then another.</summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="node">The row.</param>
    /// <param name="row">The virtual list's row.</param>
    /// <param name="key">The key of an item.</param>
    /// <returns>The node.</returns>
    public Node Row<T>(Node node, VirtualRow<T> row, Func<T, TKey> key) => List.Row(node, row, key);

    /// <summary>Makes a node a cell, which the keys move to within its row.</summary>
    /// <param name="node">The cell, inside its row.</param>
    /// <returns>The node.</returns>
    /// <remarks>It takes focus from the keys alone; a press on it focuses its row.</remarks>
    public Node Cell(Node node) => AddCell(node.Role(Role.Cell));

    /// <summary>Makes a node the cell that heads its row.</summary>
    /// <param name="node">The cell, inside its row.</param>
    /// <returns>The node.</returns>
    /// <remarks>The keys move to it as to any other cell.</remarks>
    public Node RowHeader(Node node) => AddCell(node.Role(Role.RowHeader));

    Node AddCell(Node node)
    {
        _cells.Add(node);
        node.OnFocus(f =>
        {
            if (!f && node.IsAlive)
            {
                node.Focusable(false);
            }
        });
        UI.OnCleanup(() => _cells.Remove(node));
        return node;
    }

    bool CellKey(KeyDownEvent k)
    {
        if (!_root.IsAlive || _list is not { } list)
        {
            return false;
        }

        var focused = _root.FocusedInWindow();
        if (!focused.IsAlive || !list.TryGetKey(focused, out var key))
        {
            return false;
        }

        var row = list.RowOf(key);
        if (!row.IsAlive)
        {
            return false;
        }

        bool rtl = list.Direction == TextDirection.RightToLeft;
        Key forward = rtl ? Key.Left : Key.Right, back = rtl ? Key.Right : Key.Left;
        var mods = k.Modifiers;
        if (focused.Equals(row))
        {
            if (mods != Modifiers.None || (k.Key != forward && k.Key != back))
            {
                return false;
            }

            FocusCell(CellAt(row, k.Key == forward ? 0 : -1));
            return true;
        }

        int column = ColumnOf(row, focused);
        if (column < 0)
        {
            return false;
        }

        if (mods == Modifiers.None && (k.Key == forward || k.Key == back))
        {
            int to = column + (k.Key == forward ? 1 : -1);
            var next = to >= 0 ? CellAt(row, to) : default;
            if (next.IsAlive)
            {
                FocusCell(next);
            }
            else
            {
                row.Focus();
            }

            return true;
        }

        if (mods == Modifiers.None && k.Key is Key.Home or Key.End)
        {
            FocusCell(CellAt(row, k.Key == Key.Home ? 0 : -1));
            return true;
        }

        if (k.Key is not (Key.Up or Key.Down or Key.PageUp or Key.PageDown) || !list.HandleKey(k))
        {
            return false;
        }

        if (list.TryGetFocused(out var now) && list.RowOf(now) is { IsAlive: true } moved && !moved.Equals(row))
        {
            var cell = CellAt(moved, column);
            FocusCell(cell.IsAlive ? cell : CellAt(moved, -1));
        }

        return true;
    }

    static void FocusCell(Node cell)
    {
        if (!cell.IsAlive)
        {
            return;
        }

        cell.Focusable().TabStop(false);
        cell.Focus();
        cell.ScrollIntoView();
    }

    Node CellAt(Node row, int column)
    {
        Node last = default;
        int i = 0;
        for (var n = NextCell(row, row); n.IsAlive; n = NextCell(row, n))
        {
            if (i++ == column)
            {
                return n;
            }

            last = n;
        }

        return column < 0 ? last : default;
    }

    int ColumnOf(Node row, Node node)
    {
        int i = 0;
        for (var n = NextCell(row, row); n.IsAlive; n = NextCell(row, n))
        {
            if (n.Equals(node) || n.Contains(node))
            {
                return i;
            }

            i++;
        }

        return -1;
    }

    Node NextCell(Node row, Node from)
    {
        var n = from;
        bool descend = !_cells.Contains(from) || from.Equals(row);
        while (true)
        {
            var child = descend ? n.FirstChild : default;
            if (child.IsAlive)
            {
                n = child;
            }
            else
            {
                while (!n.Equals(row) && !n.NextSibling.IsAlive)
                {
                    n = n.Parent;
                }

                if (n.Equals(row))
                {
                    return default;
                }

                n = n.NextSibling;
            }

            if (_cells.Contains(n))
            {
                return n;
            }

            descend = true;
        }
    }

    void SortBy(string id, PointerKind pointer)
    {
        var next = new SortDescriptor(id, DirectionOf(id) == SortDirection.Ascending ? SortDirection.Descending : SortDirection.Ascending);
        var details = new ChangeDetails(ChangeReason.ItemPress, pointer);
        OnSortChange?.Invoke(next, ref details);
        if (!details.IsCanceled)
        {
            Sort.Value = next;
        }
    }
}
