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
/// to left, Left and Right trade places. A press focuses the row, not the cell. A control in a cell keeps its presses, and
/// the keys it uses (<see cref="RowParts.PressesRow"/>).</para>
/// <para><see cref="SelectionBox(Node, TKey)"/> and <see cref="SelectAllBox"/> make check boxes for the selection, and
/// <see cref="Editable"/> lets a column's cells be edited in place.</para>
/// </remarks>
/// <typeparam name="TKey">The type of the rows' keys.</typeparam>
public sealed partial class Table<TKey>
    where TKey : notnull
{
    readonly Dictionary<Node, string?> _cells = [];
    readonly Signal<TableCell<TKey>?> _focusedCell = new(null);
    readonly Signal<Goal?> _wanted = new(null);
    readonly LateStart _follow;
    HashSet<Node>? _boxes;
    Action<Node>? _focusMoved;
    /// <summary>The cell that lost focus as it went, and the node in it that had it.</summary>
    (Node Node, TableCell<TKey> Cell) _leaving;
    /// <summary>Whether the cell wanted lost focus with its row, so that nothing having it isn't someone letting go of it.</summary>
    bool _lost;
    readonly SelectedKeys<TKey> _selected;
    SelectableList<TKey>? _list;
    Node _root;

    /// <summary>A cell that takes focus once its row is made: one of a column, or, as the keys go to cells that name none, the one at a place in the row.</summary>
    readonly record struct Goal(TKey Key, string? Column, int At);

    /// <summary>Initializes a new instance of the <see cref="Table{TKey}"/> class.</summary>
    /// <param name="rows">The rows.</param>
    /// <param name="selection">The selection, or <see langword="null"/> for a single selection of its own.</param>
    /// <param name="sort">How the table is sorted, or <see langword="null"/> for a signal of its own, unsorted.</param>
    public Table(IKeyedCollection<TKey> rows, SelectionModel<TKey>? selection = null, Signal<SortDescriptor?>? sort = null)
    {
        Rows = rows;
        Selection = selection ?? new SelectionModel<TKey>(SelectionMode.Single);
        _selected = new SelectedKeys<TKey>(Selection, rows);
        Sort = sort ?? new Signal<SortDescriptor?>(null);
        _follow = new LateStart(() => UI.Effect(FocusWanted));
        if (!Reactive.CurrentOwner.IsDisposed)
        {
            _makesEditing = new LateStart(() => _editing = new Editing(this));
        }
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

    /// <summary>Gets or initializes the context menu of a row, which the system draws, or a skin where the system has none: one function for them all.</summary>
    /// <value>Makes the menu as it opens, given the row's key, or gives <see langword="null"/> for none now; or <see langword="null"/>,
    /// the default, for no menus.</value>
    /// <remarks>A secondary press selects the row first, unless it is selected, and the menu key opens the menu of the one that
    /// has focus, as <see cref="SelectableList{TKey}.RowMenu"/> says.</remarks>
    public Func<TKey, NativeMenu?>? RowMenu { get; init; }

    /// <summary>Gets or initializes a value indicating whether a row that is removed leaves the selection, and another is selected if it was the last, as in a mail or file list after a delete.</summary>
    /// <value><see langword="true"/> to select the one in its place then; otherwise, <see langword="false"/>, the default, and the
    /// selection keeps the keys that went. See <see cref="SelectableList{TKey}.SelectOnRemoval"/>.</value>
    public bool SelectOnRemoval { get; init; }

    /// <summary>Gets the behavior the table's rows are made of.</summary>
    /// <value>The selectable list, made the first time it is read with the options set by then. It gives a row focus
    /// (<see cref="SelectableList{TKey}.Focus(TKey, bool)"/>) and reads the rows selected (<see cref="SelectableList{TKey}.Selected"/>).</value>
    public SelectableList<TKey> List => _list ??= new SelectableList<TKey>(Rows, Selection)
    {
        Role = Role.Grid,
        Selected = _selected,
        OnAction = OnAction is null ? null : Act,
        EscapeClears = EscapeClears,
        RowMenu = RowMenu,
        SelectOnRemoval = SelectOnRemoval,
        TypeToSelect = false,
    };

    /// <summary>Gets the cell the keys are on.</summary>
    /// <value>The cell that has focus, or whose selection box has it; or <see langword="null"/> while none has, or for a cell
    /// made without its column's id. Read in a binding, it follows focus.</value>
    public TableCell<TKey>? FocusedCell => _focusedCell.Value;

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
        _editing?.Hear(node);
        return node.OnKeyDown(CellKey).OnWindowFocus(_focusMoved ??= FocusMoved);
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
    /// <remarks>It takes focus from the keys alone; a press on it focuses its row. The keys pass over a hidden one.</remarks>
    public Node Cell(Node node) => AddCell(node.Role(Role.Cell), null);

    /// <summary>Makes a node a cell of a column, which can be given focus and edited by its column's id.</summary>
    /// <param name="node">The cell, inside its row.</param>
    /// <param name="column">The column's id, as given to <see cref="Column"/>.</param>
    /// <returns>The node.</returns>
    public Node Cell(Node node, string column) => AddCell(node.Role(Role.Cell), column);

    /// <summary>Makes a node the cell that heads its row.</summary>
    /// <param name="node">The cell, inside its row.</param>
    /// <returns>The node.</returns>
    /// <remarks>The keys move to it as to any other cell.</remarks>
    public Node RowHeader(Node node) => AddCell(node.Role(Role.RowHeader), null);

    /// <summary>Makes a node the cell of a column that heads its row.</summary>
    /// <param name="node">The cell, inside its row.</param>
    /// <param name="column">The column's id, as given to <see cref="Column"/>.</param>
    /// <returns>The node.</returns>
    public Node RowHeader(Node node, string column) => AddCell(node.Role(Role.RowHeader), column);

    /// <summary>Makes a node the check box of a row whose key doesn't change: it is checked while the row is selected, and pressing it selects or deselects that row alone.</summary>
    /// <param name="node">The box, first in its cell.</param>
    /// <param name="key">The row's key.</param>
    /// <returns>The node.</returns>
    /// <remarks>Shift with a press gives the rows from the one pressed last the same state. The keys come to it in place of its
    /// cell, where Space presses it. It is named "Select" unless the app names it.</remarks>
    public Node SelectionBox(Node node, TKey key) => AddBox(List.SelectionBox(node, key));

    /// <summary>Makes a node the check box of the row a virtual list gives one item and then another, as <see cref="SelectionBox(Node, TKey)"/> does for one.</summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="node">The box, first in its cell.</param>
    /// <param name="row">The virtual list's row.</param>
    /// <param name="key">The key of an item.</param>
    /// <returns>The node.</returns>
    public Node SelectionBox<T>(Node node, VirtualRow<T> row, Func<T, TKey> key) => AddBox(List.SelectionBox(node, row, key));

    /// <summary>Makes a node the check box over the rows, in the header: checked while every row is selected, mixed while some are. Pressing it selects them all, or none once they all are.</summary>
    /// <param name="node">The box.</param>
    /// <returns>The node.</returns>
    /// <remarks>It counts the rows in the table now and turns only those over, so a row that was filtered out stays selected, or
    /// not, as it was. It is a Tab stop of its own, and is named "Select all" unless the app names it.</remarks>
    public Node SelectAllBox(Node node) => List.SelectAllBox(node);

    /// <summary>Makes a node show only while there are no rows.</summary>
    /// <param name="node">The node, beside the rows: in the scroll view or over it.</param>
    /// <returns>The node.</returns>
    public Node Empty(Node node) => node.PartHidden(() => Rows.Count > 0);

    /// <summary>Gives a cell the keyboard's focus, from wherever it is, and brings it into view.</summary>
    /// <param name="key">The row's key.</param>
    /// <param name="column">The column's id, as given to <see cref="Cell(Node, string)"/>.</param>
    /// <returns><see langword="true"/> if the cell has focus, or will once a virtual list has made its row, in the next frame;
    /// <see langword="false"/> if the row isn't in the table or is disabled, or shows no such cell.</returns>
    /// <remarks>A row that shows no such cell, as its column is hidden, has focus itself.</remarks>
    public bool FocusCell(TKey key, string column)
    {
        using (UI.UntrackScope())
        using (UI.BatchScope())
        {
            _wanted.Value = null;
            if (!List.Focus(key))
            {
                return false;
            }

            var row = List.RowOf(key);
            if (!row.IsAlive)
            {
                Want(new Goal(key, column, -1), lost: false);
                return true;
            }

            var cell = CellOf(row, column);
            FocusCell(cell);
            return cell.IsAlive;
        }
    }

    void Want(Goal goal, bool lost)
    {
        _lost = lost;
        _wanted.Value = goal;
        _follow.Ensure();
    }

    /// <summary>Goes on to a cell whose row had yet to be made, once it is.</summary>
    void FocusWanted()
    {
        if (_wanted.Value is not { } goal)
        {
            return;
        }

        var row = List.CurrentRow;
        using (UI.UntrackScope())
        {
            bool still = List.TryGetFocused(out var now) && EqualityComparer<TKey>.Default.Equals(now, goal.Key);
            if (still && !row.IsAlive)
            {
                return;
            }

            _wanted.Value = null;
            if (still)
            {
                FocusCell(CellOf(row, goal));
            }
        }
    }

    /// <summary>
    /// Focus moved in the window. A cell that waits for its row lets go of it, but for where the list puts focus meanwhile: on
    /// the table itself, or on the row once it is there.
    /// </summary>
    void FocusMoved(Node now)
    {
        if (now.IsAlive)
        {
            _leaving = default;
        }

        if (_wanted.Peek() is not { } goal || !now.IsAlive && _lost)
        {
            return;
        }

        _lost = false;
        if (now != _root && !(List.TryGetKey(now, out var key) && EqualityComparer<TKey>.Default.Equals(key, goal.Key)))
        {
            _wanted.Value = null;
        }
    }

    void Act(TKey key)
    {
        if (_editing is not { TakesPress: true })
        {
            OnAction!(key);
        }
    }

    Node AddBox(Node box)
    {
        (_boxes ??= []).Add(box);
        box.OnFocus(f =>
        {
            NoteFocus(box, f);
            if (!f && box.IsAlive)
            {
                box.Focusable(false);
            }
        });
        UI.OnCleanup(() =>
        {
            Leave(box);
            _boxes.Remove(box);
        });
        return box;
    }

    Node AddCell(Node node, string? column)
    {
        _cells.Add(node, column);
        node.OnFocus(f =>
        {
            NoteFocus(node, f);
            if (!f && node.IsAlive)
            {
                node.Focusable(false);
            }
        });
        UI.OnCleanup(() =>
        {
            Leave(node);
            _cells.Remove(node);
        });
        return node;
    }

    /// <summary>
    /// Notes the cell focus is on. A row given another item, put aside, or built anew for one that changed, loses it, and it goes
    /// on to the same cell of the row that shows its item now.
    /// </summary>
    void NoteFocus(Node at, bool focused)
    {
        if (!focused)
        {
            var was = _focusedCell.Peek();
            _focusedCell.Value = null;
            if (was is not { } cell)
            {
                return;
            }

            if (!(List.RowOf(cell.Key) is { IsAlive: true } row && row.Contains(at)))
            {
                Want(new Goal(cell.Key, cell.Column, -1), lost: true);
            }
            else if (!at.CanFocus)
            {
                _leaving = (at, cell);
            }

            return;
        }

        _leaving = default;
        string? column = null;
        for (var n = at; n.IsAlive && !_cells.TryGetValue(n, out column); n = n.Parent)
        {
        }

        _focusedCell.Value = column is not null && List.TryGetKey(at, out var key) ? new TableCell<TKey>(key, column) : null;
    }

    /// <summary>A cell goes as its row is built anew, for an item that changed: the one in its place takes the focus it had, unless something else did.</summary>
    void Leave(Node node)
    {
        if (node != _leaving.Node)
        {
            return;
        }

        if (!node.FocusedInWindow().IsAlive)
        {
            Want(new Goal(_leaving.Cell.Key, _leaving.Cell.Column, -1), lost: true);
        }

        _leaving = default;
    }

    bool CellKey(KeyDownEvent k)
    {
        if (!_root.IsAlive || _list is not { } list)
        {
            return false;
        }

        var wanted = _wanted.Peek();
        _wanted.Value = null;
        var focused = _root.FocusedInWindow();
        if (wanted is { } goal && focused == _root)
        {
            return GoToRow(k, list, goal);
        }

        if (!focused.IsAlive || !list.TryGetKey(focused, out var key) || list.LeavesToControl(k))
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
        if (_editing is { } editing && editing.Key(k, key, ColumnAt(key, focused), focused.Equals(row)))
        {
            return true;
        }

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

        return GoToRow(k, list, new Goal(key, null, column));
    }

    /// <summary>Goes to another row by a key of the list's, and on to the same column there, at once or as a virtual list makes the row.</summary>
    bool GoToRow(KeyDownEvent k, SelectableList<TKey> list, Goal cell)
    {
        if (k.Key is not (Key.Up or Key.Down or Key.PageUp or Key.PageDown) || !list.HandleKey(k))
        {
            return false;
        }

        if (list.TryGetFocused(out var now))
        {
            var row = list.RowOf(now);
            if (row.IsAlive)
            {
                FocusCell(CellOf(row, cell));
            }
            else
            {
                Want(cell with { Key = now }, lost: false);
            }
        }

        return true;
    }

    void FocusCell(Node cell)
    {
        if (!cell.IsAlive)
        {
            return;
        }

        var target = BoxIn(cell) is { IsAlive: true } box ? box : cell;
        target.Focusable().TabStop(false);
        target.Focus();
        cell.ScrollIntoView();
    }

    /// <summary>The selection box a cell holds, which the keys come to in its place.</summary>
    Node BoxIn(Node cell)
    {
        var n = _boxes is null ? default : cell.FirstChild;
        while (n.IsAlive && !_boxes!.Contains(n))
        {
            n = n.FirstChild;
        }

        return n;
    }

    /// <summary>The id of the column whose cell a node of a row is in, or null.</summary>
    string? ColumnAt(TKey key, Node node)
    {
        var row = List.RowOf(key);
        for (var n = node; n.IsAlive && n != row; n = n.Parent)
        {
            if (_cells.TryGetValue(n, out string? column))
            {
                return column;
            }
        }

        return null;
    }

    /// <summary>The cell of a column in a row, while it shows.</summary>
    Node CellOf(Node row, string column)
    {
        for (var n = NextCell(row, row); n.IsAlive; n = NextCell(row, n))
        {
            if (_cells[n] == column)
            {
                return n;
            }
        }

        return default;
    }

    Node CellOf(Node row, Goal goal)
    {
        if (goal.Column is { } column)
        {
            return CellOf(row, column);
        }

        var cell = CellAt(row, goal.At);
        return cell.IsAlive ? cell : CellAt(row, -1);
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

    /// <summary>The next cell of a row that shows, after one or, from the row itself, the first.</summary>
    Node NextCell(Node row, Node from)
    {
        var n = from;
        bool descend = from.Equals(row);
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

            bool shows = !n.Style.Hidden, cell = _cells.ContainsKey(n);
            if (shows && cell)
            {
                return n;
            }

            descend = shows && !cell;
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
