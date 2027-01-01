using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Windows;

public static partial class Win
{
    /// <summary>Builds a selector bar: a row of titles of which one is chosen, with a short line in the accent color under it, as WinUI draws one.</summary>
    /// <remarks>The bar is one Tab stop; the arrow keys choose as they move. To show a page for each title, use the overload that takes their content.</remarks>
    /// <typeparam name="T">The type of the value the bar chooses.</typeparam>
    /// <param name="value">The signal that holds the chosen value.</param>
    /// <param name="choices">Each choice's value and title, in order.</param>
    /// <returns>The bar's node.</returns>
    public static Node SelectorBar<T>(Signal<T> value, ReadOnlySpan<(T Value, string Title)> choices)
    {
        var group = new HL.RadioGroup<T>(value) { Orientation = Orientation.Horizontal };
        var bar = Div().FlexRow().FlexWrap();
        foreach (var (choice, title) in choices)
        {
            bar.Child(group.Radio(choice).Root(SelectorItem(title, value, choice)));
        }

        return group.Root(bar);
    }

    /// <summary>Builds a selector bar over the page it chooses, as WinUI apps lay one out.</summary>
    /// <remarks>
    /// <para>The titles are one Tab stop; the arrow keys move between them and Space or Enter chooses. A page is built the first
    /// time it shows and kept. Focus in a page that is left goes to the title chosen.</para>
    /// <para>Give the node room, as with <c>Flex1().MinH(0)</c>, and the page fills what the bar leaves, so a table or a list in
    /// it scrolls by itself. The app lays out the bar with <paramref name="bar"/>, to put a button at its end, say:</para>
    /// <code>
    /// Win.SelectorBar(page, [(Page.Mail, "Mail", Mail), (Page.Calendar, "Calendar", Calendar)], "Pages",
    ///     titles => Div().FlexRow().ItemsCenter().Px(12).Children(titles.Flex1(), Win.Button("New")))
    /// </code>
    /// </remarks>
    /// <typeparam name="T">The type of the value that names each page.</typeparam>
    /// <param name="value">The signal that holds the chosen page's value.</param>
    /// <param name="pages">Each page's value, title and content, in order.</param>
    /// <param name="label">What the titles are called, for assistive technology; <see langword="null"/> for nothing.</param>
    /// <param name="bar">Returns what is drawn above the page, given the row of titles to put in it; <see langword="null"/> for the titles alone, 8 pixels above the page.</param>
    /// <returns>A node holding the bar and the page under it.</returns>
    public static Node SelectorBar<T>(Signal<T> value, ReadOnlySpan<(T Value, string Title, Func<Node> Content)> pages, string? label = null, Func<Node, Node>? bar = null)
    {
        var view = new HL.Tabs<T>(value);
        var titles = view.List(Div().FlexRow().FlexWrap());
        if (label is not null)
        {
            titles.Label(label);
        }

        var page = Div().FlexCol().Flex1().MinH(0);
        foreach (var (choice, title, content) in pages)
        {
            titles.Child(view.Tab(SelectorItem(title, value, choice), choice));
            view.Panel(page, choice, () => Div().FlexCol().Flex1().MinH(0).Child(content()), HL.PanelMount.OnceSelected);
        }

        return view.Root(Div().FlexCol()).Children(bar is null ? titles.Mb(8) : bar(titles).FlexShrink(0), page);
    }

    static Node SelectorItem<T>(string title, Signal<T> value, T choice)
    {
        bool Chosen() => EqualityComparer<T>.Default.Equals(value.Value, choice);
        return Div().FlexCol().ItemsCenter().MinH(32).Px(12).Pt(10).Pb(7).Gap(4).Rounded(4)
            .Hover(static s => s.TextColor(static t => t.TextMuted))
            .Active(static s => s.TextColor(static t => t.TextMuted))
            .When(NodeStates.Disabled, static s => s.TextColor(static t => t.TextDisabled))
            .Children(
                Text(title),
                Div().W(16).H(3).Rounded(1.5f).Bg(static t => t.Accent)
                    .Opacity(() => Chosen() ? 1 : 0)
                    .Transform(() => Chosen() ? Transform.Identity : Transform.Scale(0.25f, 1))
                    .Transition(StyleProps.Transform | StyleProps.Opacity, 167, s_settle));
    }

    /// <summary>Builds an expander: a card whose header shows and hides the content under it, as WinUI draws one.</summary>
    /// <remarks>The content slides open and shut. Pressing the header, or Space and Enter on it, toggles it.</remarks>
    /// <param name="header">The expander's title.</param>
    /// <param name="content">Builds the content the first time it shows.</param>
    /// <param name="open">The signal that holds whether the content shows; <see langword="null"/> to start closed with a signal of its own.</param>
    /// <returns>The expander's node.</returns>
    public static Node Expander(string header, Func<Node> content, Signal<bool>? open = null)
    {
        open ??= Signal(false);
        var shown = open;
        var over = Signal(false);
        var collapsible = new HL.Collapsible(open);
        return collapsible.Root(Div().FlexCol().Children(
            collapsible.Trigger(Div().FlexRow().ItemsCenter().Gap(20).MinH(48).Ps(16).Pe(8).Py(5).Rounded(4).Border(1).BorderColor(WinColors.CardEdge)
                .Bg(WinColors.Card)
                .When(NodeStates.Open, static s => s.Rounded(new Corners(4, 4, 0, 0)))
                .OnHover(h => over.Value = h)
                .Children(
                    Text(header).Flex1(),
                    Div().Size(32).FlexNone().Rounded(4).FlexRow().ItemsCenter().JustifyCenter()
                        .Bg(t => over.Value ? WinColors.Hovered(t) : Rgba.Transparent)
                        .Child(Glyph(Glyphs.Down)
                            .Transform(() => Transform.Rotate(shown.Value ? 180 : 0))
                            .Transition(StyleProps.Transform, 167, s_settle)))),
            collapsible.Panel(Div().FlexCol().OverflowHidden().Transition(StyleProps.Height, 333, s_settle)
                .When(NodeStates.Starting, static s => s.H(0))
                .When(NodeStates.Ending, static s => s.H(0)),
                () => Div().FlexCol().P(16).Border(1).BorderT(0).BorderColor(WinColors.CardEdge).Bg(WinColors.CardSecondary)
                    .Rounded(new Corners(0, 0, 4, 4)).Child(content()))));
    }

    /// <summary>Builds a list of selectable rows over a keyed collection, as WinUI draws one.</summary>
    /// <remarks>
    /// The arrows, Home, End, Page Up and Page Down and typing move; Shift and Ctrl extend and add where the selection
    /// allows several. A selected row has a line in the accent color at its start, whether or not the list has focus.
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
        string? label = null, Action<TKey>? onAction = null, float rowHeight = 40, bool escapeClears = true)
        where T : notnull
        where TKey : notnull
    {
        var list = new HL.ListBox<TKey>(items, selection) { OnAction = onAction, EscapeClears = escapeClears };
        var chosen = list.Selection;
        var root = Div().W(300).H(200).FlexCol().OverflowYScroll()
            .For(() => items.Items, item =>
            {
                var key = items.KeyOf(item);
                return list.Item(Row(rowHeight, () => chosen.IsSelected(key)).Child(content(item)), key);
            });
        if (label is not null)
        {
            root.Label(label);
        }

        return list.Root(root);
    }

    /// <summary>Builds a list of any length as WinUI draws one, with rows only for the items in view.</summary>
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
    /// <param name="rowHeight">The least height of a row in pixels: 40 for WinUI's own.</param>
    /// <param name="content">Builds a row's content.</param>
    /// <returns>The list's node, a scroll view 300 pixels wide and 200 high unless the app sizes it.</returns>
    public static Node ListView<T, TKey>(HL.ListBox<TKey> list, Func<IReadOnlyList<T>> items, Func<T, TKey> key, float rowHeight,
        Func<VirtualRow<T>, Node> content)
        where T : notnull
        where TKey : notnull
    {
        var chosen = list.Selection;
        var rows = VirtualList(items, rowHeight, row => list.Item(Row(rowHeight, () => chosen.IsSelected(key(row.Item))).Child(content(row)), row, key));
        list.Layout = rows;
        Node root = rows;
        return list.Root(root.W(300).H(200));
    }

    /// <summary>Builds a table: a header of column titles over rows of cells, selectable as a list's rows are.</summary>
    /// <remarks>
    /// WinUI has no table of its own; this one is its list with columns. Pressing a sortable column's header cycles the
    /// sort ascending, then descending; the app sorts its items by <paramref name="sort"/>. Each row's first cell names it
    /// to assistive technology.
    /// </remarks>
    /// <typeparam name="T">The type of the items the rows show.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="rows">The items, in the order shown, with their keys and text.</param>
    /// <param name="columns">The columns, in order.</param>
    /// <param name="selection">The selection; <see langword="null"/> for one row at a time.</param>
    /// <param name="sort">The signal that holds which column the rows are sorted by; <see langword="null"/> for one of the table's own.</param>
    /// <param name="label">What the table is called, for assistive technology; <see langword="null"/> for nothing.</param>
    /// <param name="onAction">What Enter or a double click does to a row; <see langword="null"/> for nothing.</param>
    /// <param name="rowHeight">The least height of a row in pixels, which larger text or content exceeds.</param>
    /// <returns>The table's node, 240 pixels high unless the app sizes it.</returns>
    public static Node Table<T, TKey>(ListCollection<T, TKey> rows, ReadOnlySpan<WinColumn<T>> columns, SelectionModel<TKey>? selection = null,
        Signal<HL.SortDescriptor?>? sort = null, string? label = null, Action<TKey>? onAction = null, float rowHeight = 36)
        where T : notnull
        where TKey : notnull
    {
        var table = new HL.Table<TKey>(rows, selection, sort) { OnAction = onAction };
        var chosen = table.Selection;
        var cols = columns.ToArray();
        var header = HeaderRow();
        foreach (var column in cols)
        {
            header.Child(Header(table, column.Title, column.Width, column.Fills, column.SortId));
        }

        var body = Div().FlexCol().Flex1().OverflowYScroll()
            .For(() => rows.Items, item =>
            {
                var key = rows.KeyOf(item);
                var row = Row(rowHeight, () => chosen.IsSelected(key));
                for (int i = 0; i < cols.Length; i++)
                {
                    AddCell(table, row, Width(Div(), cols[i].Width, cols[i].Fills), cols[i].Cell(item), first: i == 0);
                }

                return table.Row(row, key);
            });
        var root = Div().H(240).FlexCol().OverflowHidden().Children(table.Header(header), body);
        if (label is not null)
        {
            root.Label(label);
        }

        return table.Root(root);
    }

    /// <summary>Builds a table of any length, with rows only for the items in view.</summary>
    /// <remarks>
    /// It behaves and looks as the table
    /// <see cref="Table{T, TKey}(ListCollection{T, TKey}, ReadOnlySpan{WinColumn{T}}, SelectionModel{TKey}, Signal{HL.SortDescriptor?}, string, Action{TKey}, float)"/>
    /// builds. Rows are reused as the table scrolls, so its columns' cells read their item in bindings. The table's
    /// <see cref="HL.Table{TKey}.Layout"/> scrolls it to an item.
    /// </remarks>
    /// <typeparam name="T">The type of the items the rows show.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="table">The table, which holds the items' keys, the selection, the sort and what an action does.</param>
    /// <param name="items">The items, in the order of the table's keys.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="rowHeight">The least height of a row in pixels: 36 for the other overload's.</param>
    /// <param name="columns">The columns, in order.</param>
    /// <returns>The table's node, 240 pixels high unless the app sizes it.</returns>
    public static Node Table<T, TKey>(HL.Table<TKey> table, Func<IReadOnlyList<T>> items, Func<T, TKey> key, float rowHeight,
        ReadOnlySpan<WinRowColumn<T>> columns)
        where T : notnull
        where TKey : notnull
    {
        var chosen = table.Selection;
        var cols = columns.ToArray();
        var header = HeaderRow();
        foreach (var column in cols)
        {
            header.Child(Header(table, column.Title, column.Width, column.Fills, column.SortId));
        }

        var rows = VirtualList(items, rowHeight, item =>
        {
            var row = Row(rowHeight, () => chosen.IsSelected(key(item.Item)));
            for (int i = 0; i < cols.Length; i++)
            {
                AddCell(table, row, Width(Div(), cols[i].Width, cols[i].Fills), cols[i].Cell(item), first: i == 0);
            }

            return table.Row(row, item, key);
        });
        table.Layout = rows;
        Node body = rows;
        return table.Root(Div().H(240).FlexCol().OverflowHidden().Children(table.Header(header), body.Flex1()));
    }

    static Node HeaderRow() =>
        Div().FlexRow().ItemsCenter().MinH(32).FlexNone().Ps(16).Pe(12).BorderB(1).BorderColor(WinColors.Divider).TextSize(12).TextColor(static t => t.TextMuted);

    static Node Header<TKey>(HL.Table<TKey> table, string name, float width, bool fills, string? sortId)
        where TKey : notnull
    {
        var title = Width(Div().MinH(32).Pe(12).FlexRow().ItemsCenter().Gap(6).Child(Text(name).MinW(0).Truncate()), width, fills);
        if (sortId is not { } id)
        {
            return table.Column(title, name);
        }

        title.Children(
            Glyph(Glyphs.Up, 10).Hidden(() => table.DirectionOf(id) != HL.SortDirection.Ascending),
            Glyph(Glyphs.Down, 10).Hidden(() => table.DirectionOf(id) != HL.SortDirection.Descending));
        return table.Column(title.Hover(static s => s.TextColor(static t => t.Text)), id, sortable: true);
    }

    static void AddCell<TKey>(HL.Table<TKey> table, Node row, Node cell, Node content, bool first)
        where TKey : notnull
    {
        cell.Pe(12).FlexRow().ItemsCenter().OverflowHidden().Child(content);
        row.Child(first ? table.RowHeader(cell) : table.Cell(cell));
        if (first)
        {
            row.LabelledBy(cell);
        }
    }

    static Node Width(Node node, float width, bool fills) => fills ? node.Flex1().MinW(width) : node.W(() => width * Preferences.TextSizeOf(14) / 14).FlexNone();

    /// <summary>A list's row, drawn 4 pixels in from the list's sides and 2 from its neighbours, with the accent's line at its start while it is selected.</summary>
    static Node Row(float height, Func<bool> selected) =>
        RowLook(Div().FlexRow().ItemsCenter().MinH(height - 4).Mx(4).My(2).Ps(12).Pe(8).Rounded(4).HitOutset(4, 2), selected);

    /// <remarks>The line fades rather than hides: hiding it would lay the whole list out on each arrow key, and a line
    /// colored only while its row is selected would repaint it the first time.</remarks>
    static Node RowLook(Node row, Func<bool> selected) =>
        row.Hover(static s => s.Bg(WinColors.Hovered))
            .Active(static s => s.Bg(WinColors.Pressed).TextColor(static t => t.TextMuted))
            .When(NodeStates.Selected, static s => s.Bg(WinColors.Selected).TextColor(WinColors.SelectedText))
            .When(NodeStates.Selected | NodeStates.Hover, static s => s.Bg(WinColors.SelectedHovered))
            .When(NodeStates.Disabled, static s => s.Bg(Rgba.Transparent).TextColor(static t => t.TextDisabled))
            .Child(Div().Absolute().Start(0).Top(0).Bottom(0).FlexRow().ItemsCenter()
                .Child(Pill().Opacity(() => selected() ? 1 : 0)));
}
