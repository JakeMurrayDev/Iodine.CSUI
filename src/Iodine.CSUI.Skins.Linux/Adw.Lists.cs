using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Linux;

public static partial class Adw
{
    /// <summary>The least height of a row of a list, and of a column view.</summary>
    const float RowOfList = 48, RowOfColumns = 36;

    /// <summary>Builds a toggle group: a row of titles of which one is chosen and stands out from the rest, as libadwaita draws one.</summary>
    /// <remarks>The group is one Tab stop; the arrow keys choose as they move. To show a page for each title, use <see cref="ViewSwitcher{T}"/>.</remarks>
    /// <typeparam name="T">The type of the value the group chooses.</typeparam>
    /// <param name="value">The signal that holds the chosen value.</param>
    /// <param name="choices">Each choice's value and title, in order.</param>
    /// <param name="label">What the group is called, for assistive technology; <see langword="null"/> for nothing.</param>
    /// <param name="disabled">A function that says whether the group is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The group's node, as wide as its titles where the node it is in lets it.</returns>
    public static Node ToggleGroup<T>(Signal<T> value, ReadOnlySpan<(T Value, string Title)> choices, string? label = null, Func<bool>? disabled = null)
    {
        var group = new HL.RadioGroup<T>(value) { Orientation = Orientation.Horizontal, Disabled = disabled };
        var row = Div().FlexRow().SelfStart().P(3).Rounded(9).Bg(AdwColors.Share10);
        bool Chosen(T choice) => EqualityComparer<T>.Default.Equals(value.Value, choice);
        for (int i = 0; i < choices.Length; i++)
        {
            var (choice, title) = choices[i];
            if (i > 0)
            {
                var before = choices[i - 1].Value;
                row.Child(Div().W(1).FlexNone().Mx(1).My(3).Bg(static t => t.Border)
                    .Opacity(() => Chosen(before) || Chosen(choice) ? 0 : 1).Transition(StyleProps.Opacity, Change, s_ease));
            }

            row.Child(group.Radio(choice).Root(Div().FlexRow().FlexGrow().ItemsCenter().JustifyCenter().MinH(28).MinW(24).Px(8).Rounded(6).Bold()
                .Transition(StyleProps.Background | StyleProps.Shadow, Change, s_ease)
                .Hover(static s => s.Bg(AdwColors.Share7))
                .Active(static s => s.Bg(AdwColors.Share16))
                .FocusVisible(static s => s.Outline(2, 0, static t => t.Focus))
                .When(NodeStates.Checked, static s => s.Bg(AdwColors.ActiveToggle).TextColor(AdwColors.ActiveToggleText).Shadow(Raised))
                .Child(Text(title).NoWrap())));
        }

        return Named(group.Root(Dims(row)), label);
    }

    /// <summary>Builds a view switcher over the page it chooses: a row of icons and titles, as libadwaita draws one in a header bar.</summary>
    /// <remarks>The titles are one Tab stop; the arrow keys move between them and Space or Enter chooses. A page is built the first time it shows and kept. Give the node room, as with <c>Flex1</c>, and the page fills what the titles leave.</remarks>
    /// <typeparam name="T">The type of the value that names each page.</typeparam>
    /// <param name="value">The signal that holds the chosen page's value.</param>
    /// <param name="pages">Each page's value, title, icon (<see langword="null"/> for none) and content, in order.</param>
    /// <returns>A node holding the switcher and the page under it.</returns>
    public static Node ViewSwitcher<T>(Signal<T> value, ReadOnlySpan<(T Value, string Title, SvgDocument? Icon, Func<Node> Content)> pages)
    {
        var view = new HL.Tabs<T>(value);
        var bar = Div().FlexRow().FlexWrap().JustifyCenter().Gap(3);
        var page = Div().FlexCol().Flex1().MinH(0);
        foreach (var (choice, title, icon, content) in pages)
        {
            var tab = Eased(Clear(Div().FlexRow().ItemsCenter().JustifyCenter().Gap(6).MinH(34).Px(11).Rounded(9).Bold().Border(1).BorderColor(Rgba.Transparent))
                .When(NodeStates.Selected, static s => s.Bg(AdwColors.Share10).BorderColor(AdwColors.Edge))
                .When(NodeStates.Selected | NodeStates.Hover, static s => s.Bg(AdwColors.Share13))
                .When(NodeStates.Selected | NodeStates.Active, static s => s.Bg(AdwColors.Share19)));
            if (icon is not null)
            {
                tab.Child(Glyph(icon));
            }

            bar.Child(view.Tab(tab.Child(Text(title)), choice));
            view.Panel(page, choice, () => Div().FlexCol().Flex1().MinH(0).Child(content()), HL.PanelMount.OnceSelected);
        }

        return view.Root(Div().FlexCol().Gap(12).Children(view.List(bar), page));
    }

    /// <summary>Builds a list of selectable rows over a keyed collection, as libadwaita draws one.</summary>
    /// <remarks>
    /// The arrows, Home, End, Page Up and Page Down and typing move; Shift and Ctrl extend and add where the selection
    /// allows several. A selected row is tinted with the accent color, whether or not the list has focus.
    /// </remarks>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="items">The items, with their keys and text.</param>
    /// <param name="content">Builds a row's content from its item.</param>
    /// <param name="selection">The selection; <see langword="null"/> for one row at a time.</param>
    /// <param name="label">What the list is called, for assistive technology; <see langword="null"/> for nothing.</param>
    /// <param name="onAction">What Enter or a double click does to a row; <see langword="null"/> for nothing.</param>
    /// <param name="rowHeight">The least height of a row in pixels, which larger text or content exceeds.</param>
    /// <param name="escapeClears">Whether Escape clears a selection of several. In a popup or dialog that Escape closes, the list leaves Escape to it either way.</param>
    /// <returns>The list's node, a scroll view 300 pixels wide and 200 high unless the app sizes it.</returns>
    public static Node ListView<T, TKey>(ListCollection<T, TKey> items, Func<T, Node> content, SelectionModel<TKey>? selection = null,
        string? label = null, Action<TKey>? onAction = null, float rowHeight = RowOfList, bool escapeClears = true)
        where T : notnull
        where TKey : notnull =>
        ListOf(new HL.ListBox<TKey>(items, selection) { OnAction = onAction, EscapeClears = escapeClears }, items, content, label, rowHeight, fills: false, null);

    /// <summary>Builds a list of a headless one, with a row for every item and the options given.</summary>
    /// <remarks>
    /// The app keeps <paramref name="list"/> to give a row focus, to read the rows selected and to show an item. What it says of the
    /// keys, the selection, a context menu for the rows and what is selected after a removal holds here.
    /// </remarks>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="list">The list box, which holds the items' keys, the selection and what an action does.</param>
    /// <param name="items">The items, in the order shown: those of the list box.</param>
    /// <param name="content">Builds a row's content from its item.</param>
    /// <param name="options">How the list looks and is named.</param>
    /// <returns>The list's node, a scroll view 300 pixels wide and 200 high unless the app sizes it or it <see cref="AdwListOptions.Fills"/>.</returns>
    public static Node ListView<T, TKey>(HL.ListBox<TKey> list, ListCollection<T, TKey> items, Func<T, Node> content, AdwListOptions options)
        where T : notnull
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(options);
        return ListOf(list, items, content, options.Label, options.RowHeight ?? RowOfList, options.Fills, options.Empty);
    }

    /// <summary>Builds a list of any length as libadwaita draws one, with rows only for the items in view.</summary>
    /// <remarks>
    /// It behaves and looks as the list
    /// <see cref="ListView{T, TKey}(ListCollection{T, TKey}, Func{T, Node}, SelectionModel{TKey}, string, Action{TKey}, float, bool)"/>
    /// builds. Rows are reused as the list scrolls, so <paramref name="content"/> reads its item in bindings. The list box's
    /// <see cref="HL.ListBox{TKey}.Layout"/> scrolls it to an item.
    /// </remarks>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="list">The list box, which holds the items' keys, the selection and what an action does.</param>
    /// <param name="items">The items, in the order of the list box's keys.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="rowHeight">The least height of a row in pixels: 48 for the other overload's.</param>
    /// <param name="content">Builds a row's content.</param>
    /// <returns>The list's node, a scroll view 300 pixels wide and 200 high unless the app sizes it.</returns>
    public static Node ListView<T, TKey>(HL.ListBox<TKey> list, Func<IReadOnlyList<T>> items, Func<T, TKey> key, float rowHeight,
        Func<VirtualRow<T>, Node> content)
        where T : notnull
        where TKey : notnull =>
        ListOf(list, items, key, content, null, rowHeight, fills: false, null);

    /// <summary>Builds a list of any length, with rows only for the items in view and the options given.</summary>
    /// <remarks>
    /// It behaves and looks as the list
    /// <see cref="ListView{T, TKey}(HL.ListBox{TKey}, ListCollection{T, TKey}, Func{T, Node}, AdwListOptions)"/>
    /// builds. Rows are reused as the list scrolls, so <paramref name="content"/> reads its item in bindings.
    /// </remarks>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="list">The list box, which holds the items' keys, the selection and what an action does.</param>
    /// <param name="items">The items, in the order of the list box's keys.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="content">Builds a row's content.</param>
    /// <param name="options">How the list looks and is named.</param>
    /// <returns>The list's node, a scroll view 300 pixels wide and 200 high unless the app sizes it or it <see cref="AdwListOptions.Fills"/>.</returns>
    public static Node ListView<T, TKey>(HL.ListBox<TKey> list, Func<IReadOnlyList<T>> items, Func<T, TKey> key, Func<VirtualRow<T>, Node> content,
        AdwListOptions options)
        where T : notnull
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(options);
        return ListOf(list, items, key, content, options.Label, options.RowHeight ?? RowOfList, options.Fills, options.Empty);
    }

    static Node ListOf<T, TKey>(HL.ListBox<TKey> list, ListCollection<T, TKey> items, Func<T, Node> content,
        string? label, float rowHeight, bool fills, Func<Node>? empty)
        where T : notnull
        where TKey : notnull
    {
        var root = Pane(Div(), 300, 200, fills).FlexCol().OverflowYScroll()
            .For(() => items.Items, item => list.Item(Row(rowHeight).Px(12).Child(content(item)), items.KeyOf(item)));
        return Named(list.Root(OrEmpty(root, list.Items, empty)), label);
    }

    static Node ListOf<T, TKey>(HL.ListBox<TKey> list, Func<IReadOnlyList<T>> items, Func<T, TKey> key, Func<VirtualRow<T>, Node> content,
        string? label, float rowHeight, bool fills, Func<Node>? empty)
        where T : notnull
        where TKey : notnull
    {
        var rows = VirtualList(items, rowHeight, row => list.Item(Row(rowHeight).Px(12).Child(content(row)), row, key));
        list.Layout = rows;
        return Named(list.Root(OrEmpty(Pane(rows, 300, 200, fills), list.Items, empty)), label);
    }

    /// <summary>Gives a list or a column view its background, and a size of its own or the room it is given.</summary>
    static Node Pane(Node node, float width, float height, bool fills)
    {
        node.Bg(static t => t.Surface);
        if (fills)
        {
            return node.Flex1().MinW(0).MinH(0);
        }

        node.H(height);
        return width > 0 ? node.W(width) : node;
    }

    /// <summary>Adds what a list shows in its middle while it has no rows.</summary>
    static Node OrEmpty<TKey>(Node rows, IKeyedCollection<TKey> items, Func<Node>? empty)
        where TKey : notnull =>
        empty is null ? rows : WithEmpty(rows, items, empty);

    static Node WithEmpty<TKey>(Node rows, IKeyedCollection<TKey> items, Func<Node> empty)
        where TKey : notnull =>
        rows.Show(() => items.Count == 0, () =>
            Div().Absolute().Start(0).End(0).Top(0).Bottom(0).FlexCol().ItemsCenter().JustifyCenter().P(20).TextCenter().TextColor(static t => t.TextMuted).Child(empty()));

    /// <summary>Builds a column view: a header of column titles over rows of cells, selectable as a list's rows are, as libadwaita draws one.</summary>
    /// <remarks>
    /// Pressing a sortable column's header cycles the sort ascending, then descending; the app sorts its items by
    /// <paramref name="sort"/>. Each row's first cell names it to assistive technology.
    /// </remarks>
    /// <typeparam name="T">The type of the items the rows show.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="rows">The items, in the order shown, with their keys and text.</param>
    /// <param name="columns">The columns, in order.</param>
    /// <param name="selection">The selection; <see langword="null"/> for one row at a time.</param>
    /// <param name="sort">The signal that holds which column the rows are sorted by; <see langword="null"/> for one of the view's own.</param>
    /// <param name="label">What the view is called, for assistive technology; <see langword="null"/> for nothing.</param>
    /// <param name="onAction">What Enter or a double click does to a row; <see langword="null"/> for nothing.</param>
    /// <param name="rowHeight">The least height of a row in pixels, which larger text or content exceeds.</param>
    /// <returns>The view's node, 240 pixels high unless the app sizes it.</returns>
    public static Node ColumnView<T, TKey>(ListCollection<T, TKey> rows, ReadOnlySpan<AdwColumn<T>> columns, SelectionModel<TKey>? selection = null,
        Signal<HL.SortDescriptor?>? sort = null, string? label = null, Action<TKey>? onAction = null, float rowHeight = RowOfColumns)
        where T : notnull
        where TKey : notnull =>
        ColumnsOf(new HL.Table<TKey>(rows, selection, sort) { OnAction = onAction }, rows, columns, label, rowHeight, fills: false, null);

    /// <summary>Builds a column view of a headless table, with a row for every item and the options given.</summary>
    /// <remarks>
    /// The app keeps <paramref name="table"/> to give a row or a cell focus, to read the rows selected and to begin an edit. What
    /// it says of the keys, the selection, a context menu for the rows and editing holds here.
    /// </remarks>
    /// <typeparam name="T">The type of the items the rows show.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="table">The table, which holds the items' keys, the selection, the sort and what an action does.</param>
    /// <param name="rows">The items, in the order shown: those of the table.</param>
    /// <param name="columns">The columns, in order.</param>
    /// <param name="options">How the column view looks and is named.</param>
    /// <returns>The column view's node, 240 pixels high unless the app sizes it or it <see cref="AdwListOptions.Fills"/>.</returns>
    public static Node ColumnView<T, TKey>(HL.Table<TKey> table, ListCollection<T, TKey> rows, ReadOnlySpan<AdwColumn<T>> columns, AdwListOptions options)
        where T : notnull
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(options);
        return ColumnsOf(table, rows, columns, options.Label, options.RowHeight ?? RowOfColumns, options.Fills, options.Empty);
    }

    static Node ColumnsOf<T, TKey>(HL.Table<TKey> table, ListCollection<T, TKey> rows, ReadOnlySpan<AdwColumn<T>> columns,
        string? label, float rowHeight, bool fills, Func<Node>? empty)
        where T : notnull
        where TKey : notnull
    {
        var cols = columns.ToArray();
        var header = HeaderRow();
        foreach (var column in cols)
        {
            header.Child(Header(table, column.Title, column.Width, column.Fills, column.SortId));
        }

        var body = Div().FlexCol().Flex1().OverflowYScroll()
            .For(() => rows.Items, item =>
            {
                var row = Row(rowHeight);
                for (int i = 0; i < cols.Length; i++)
                {
                    AddCell(table, row, Width(Div(), cols[i].Width, cols[i].Fills), cols[i].Cell(item), first: i == 0);
                }

                return table.Row(row, rows.KeyOf(item));
            });
        return Named(table.Root(Table(fills).Children(table.Header(header), OrEmpty(body, table.Rows, empty))), label);
    }

    /// <summary>Builds a column view of any length, with rows only for the items in view.</summary>
    /// <remarks>
    /// It behaves and looks as the view
    /// <see cref="ColumnView{T, TKey}(ListCollection{T, TKey}, ReadOnlySpan{AdwColumn{T}}, SelectionModel{TKey}, Signal{HL.SortDescriptor?}, string, Action{TKey}, float)"/>
    /// builds. Rows are reused as the view scrolls, so its columns' cells read their item in bindings. The table's
    /// <see cref="HL.Table{TKey}.Layout"/> scrolls it to an item.
    /// </remarks>
    /// <typeparam name="T">The type of the items the rows show.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="table">The table, which holds the items' keys, the selection, the sort and what an action does.</param>
    /// <param name="items">The items, in the order of the table's keys.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="rowHeight">The least height of a row in pixels: 36 for the other overload's.</param>
    /// <param name="columns">The columns, in order.</param>
    /// <returns>The view's node, 240 pixels high unless the app sizes it.</returns>
    public static Node ColumnView<T, TKey>(HL.Table<TKey> table, Func<IReadOnlyList<T>> items, Func<T, TKey> key, float rowHeight,
        ReadOnlySpan<AdwRowColumn<T>> columns)
        where T : notnull
        where TKey : notnull =>
        ColumnsOf(table, items, key, columns, null, rowHeight, fills: false, null);

    /// <summary>Builds a column view of any length, with rows only for the items in view and the options given.</summary>
    /// <remarks>
    /// It behaves and looks as the column view
    /// <see cref="ColumnView{T, TKey}(HL.Table{TKey}, ListCollection{T, TKey}, ReadOnlySpan{AdwColumn{T}}, AdwListOptions)"/>
    /// builds. Rows are reused as the column view scrolls, so its columns' cells read their item in bindings.
    /// </remarks>
    /// <typeparam name="T">The type of the items the rows show.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="table">The table, which holds the items' keys, the selection, the sort and what an action does.</param>
    /// <param name="items">The items, in the order of the table's keys.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="columns">The columns, in order.</param>
    /// <param name="options">How the column view looks and is named.</param>
    /// <returns>The column view's node, 240 pixels high unless the app sizes it or it <see cref="AdwListOptions.Fills"/>.</returns>
    public static Node ColumnView<T, TKey>(HL.Table<TKey> table, Func<IReadOnlyList<T>> items, Func<T, TKey> key, ReadOnlySpan<AdwRowColumn<T>> columns,
        AdwListOptions options)
        where T : notnull
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(options);
        return ColumnsOf(table, items, key, columns, options.Label, options.RowHeight ?? RowOfColumns, options.Fills, options.Empty);
    }

    static Node ColumnsOf<T, TKey>(HL.Table<TKey> table, Func<IReadOnlyList<T>> items, Func<T, TKey> key, ReadOnlySpan<AdwRowColumn<T>> columns,
        string? label, float rowHeight, bool fills, Func<Node>? empty)
        where T : notnull
        where TKey : notnull
    {
        var cols = columns.ToArray();
        var header = HeaderRow();
        foreach (var column in cols)
        {
            header.Child(Header(table, column.Title, column.Width, column.Fills, column.SortId));
        }

        var rows = VirtualList(items, rowHeight, item =>
        {
            var row = Row(rowHeight);
            for (int i = 0; i < cols.Length; i++)
            {
                AddCell(table, row, Width(Div(), cols[i].Width, cols[i].Fills), cols[i].Cell(item), first: i == 0);
            }

            return table.Row(row, item, key);
        });
        table.Layout = rows;
        Node body = rows;
        return Named(table.Root(Table(fills).Children(table.Header(header), OrEmpty(body.Flex1(), table.Rows, empty))), label);
    }

    static Node Table(bool fills) => Pane(Div(), 0, 240, fills).FlexCol().OverflowHidden();

    static Node HeaderRow() =>
        Div().FlexRow().ItemsCenter().FlexNone().TextSize(TextSize * 0.82f).Bold().TextColor(AdwColors.ColumnTitle);

    static Node Header<TKey>(HL.Table<TKey> table, string name, float width, bool fills, string? sortId)
        where TKey : notnull
    {
        var title = Width(Div().MinH(24).Px(6).Py(3).FlexRow().ItemsCenter().Gap(6).Child(Text(name).MinW(0).Truncate()), width, fills);
        if (sortId is not { } id)
        {
            return table.Column(title, name);
        }

        title.Children(
            Glyph(Glyphs.Up).Hidden(() => table.DirectionOf(id) != HL.SortDirection.Ascending),
            Glyph(Glyphs.Down).Hidden(() => table.DirectionOf(id) != HL.SortDirection.Descending));
        return table.Column(title.Hover(static s => s.TextColor(AdwColors.ColumnTitleHover)).Active(static s => s.TextColor(static t => t.Text)), id, sortable: true);
    }

    static void AddCell<TKey>(HL.Table<TKey> table, Node row, Node cell, Node content, bool first)
        where TKey : notnull
    {
        cell.Px(6).FlexRow().ItemsCenter().OverflowHidden().Child(content);
        row.Child(first ? table.RowHeader(cell) : table.Cell(cell));
        if (first)
        {
            row.LabelledBy(cell);
        }
    }

    static Node Width(Node node, float width, bool fills) =>
        fills ? node.Flex1().MinW(width) : node.W(Length.Text(width)).FlexNone();

    /// <summary>A view's row, tinted with the accent color while it is selected.</summary>
    static Node Row(float height) =>
        Dims(Div().FlexRow().ItemsCenter().FlexNone().MinH(height)
            .Hover(static s => s.Bg(AdwColors.Share4))
            .Active(static s => s.Bg(AdwColors.Share8))
            .When(NodeStates.Selected, static s => s.Bg(AdwColors.Chosen).TextColor(AdwColors.OnChosen))
            .When(NodeStates.Selected | NodeStates.Hover, static s => s.Bg(AdwColors.ChosenHover))
            .When(NodeStates.Selected | NodeStates.Active, static s => s.Bg(AdwColors.ChosenActive)));
}
