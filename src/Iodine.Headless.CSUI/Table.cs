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
/// Pressing a sortable column's header sorts by it, ascending, then descending; the app sorts its data by
/// <see cref="Sort"/>. Rows can be made with <c>For</c> or by a <see cref="VirtualList{T}"/>.
/// </remarks>
/// <typeparam name="TKey">The type of the rows' keys.</typeparam>
public sealed class Table<TKey>
    where TKey : notnull
{
    SelectableList<TKey>? _list;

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

    /// <summary>Gets the behavior the table's rows are made of.</summary>
    /// <value>The selectable list, made the first time it is read with the options set by then.</value>
    public SelectableList<TKey> List => _list ??= new SelectableList<TKey>(Rows, Selection)
    {
        Role = Role.Grid,
        OnAction = OnAction,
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
    public Node Root(Node node) => List.Root(node);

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
            .Description(() => DirectionOf(id) switch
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

    /// <summary>Makes a node a cell.</summary>
    /// <param name="node">The cell.</param>
    /// <returns>The node.</returns>
    public Node Cell(Node node) => node.Role(Role.Cell);

    /// <summary>Makes a node the cell that heads its row.</summary>
    /// <param name="node">The cell.</param>
    /// <returns>The node.</returns>
    public Node RowHeader(Node node) => node.Role(Role.RowHeader);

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
