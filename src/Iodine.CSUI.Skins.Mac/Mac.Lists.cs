using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Mac;

public static partial class Mac
{
    /// <summary>Builds a segmented control that chooses one of its segments, as AppKit draws one.</summary>
    /// <remarks>It is one Tab stop, and the arrow keys choose as they move; assistive technology reads it as a radio group, as it reads AppKit's.</remarks>
    /// <typeparam name="T">The type of the value the control chooses.</typeparam>
    /// <param name="value">The signal that holds the chosen value.</param>
    /// <param name="segments">Each segment's value and title, in order.</param>
    /// <param name="size">The control's size.</param>
    /// <param name="disabled">A function that says whether the control is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The control's node.</returns>
    public static Node Segmented<T>(Signal<T> value, ReadOnlySpan<(T Value, string Title)> segments,
        MacControlSize size = MacControlSize.Regular, Func<bool>? disabled = null)
    {
        var m = Metrics.Of(size);
        var group = new HL.RadioGroup<T>(value) { Orientation = Orientation.Horizontal, Disabled = disabled };
        var row = Div().FlexRow().H(m.Height).Rounded(m.Radius).Bg(MacColors.SecondaryFill).FixedTextSize().TextSize(m.FontSize);
        foreach (var (choice, title) in segments)
        {
            row.Child(Segment(group.Radio(choice), title, m));
        }

        return group.Root(row);
    }

    /// <summary>Builds a tab view: a segmented row of tabs over a box that shows the chosen tab's content, as AppKit draws one.</summary>
    /// <remarks>The tabs are one Tab stop; the arrow keys move between them and Space or Return chooses. A tab's content is built the first time it shows and kept. Give the node room, as with <c>Flex1</c>, and the content fills the box.</remarks>
    /// <typeparam name="T">The type of the value that names each tab.</typeparam>
    /// <param name="value">The signal that holds the chosen tab's value.</param>
    /// <param name="tabs">Each tab's value, title and content, in order.</param>
    /// <returns>The tab view's node.</returns>
    public static Node TabView<T>(Signal<T> value, ReadOnlySpan<(T Value, string Title, Func<Node> Content)> tabs)
    {
        var m = Metrics.Of(MacControlSize.Regular);
        var view = new HL.Tabs<T>(value);
        var list = Div().FlexRow().H(m.Height).Rounded(m.Radius).Bg(MacColors.SecondaryFill);
        var box = Div().FlexCol().Flex1().MinH(0).Pt(m.Height / 2 + 12).Px(16).Pb(16).Rounded(10).Border(1)
            .BorderColor(static t => t.Border).Bg(MacColors.QuaternaryFill);
        foreach (var (tab, title, content) in tabs)
        {
            list.Child(view.Tab(SegmentLook(Div(), title, m), tab));
            view.Panel(box, tab, () => Div().FlexCol().Flex1().MinH(0).Child(content()), HL.PanelMount.OnceSelected);
        }

        return view.Root(Div().FlexCol().Children(
            Div().FlexCol().Flex1().MinH(0).Pt(m.Height / 2).Child(box),
            Div().Absolute().Top(0).Left(0).WFull().FlexRow().JustifyCenter().Child(
                view.List(Div().Rounded(m.Radius).Bg(static t => t.Background).Child(list)))));
    }

    /// <summary>Builds a disclosure: a title with a triangle that shows and hides the content under it, as AppKit draws one.</summary>
    /// <remarks>The content slides open and shut. Pressing the title or the triangle, or Space and Return on it, toggles it.</remarks>
    /// <param name="title">The disclosure's title.</param>
    /// <param name="content">Builds the content the first time it shows.</param>
    /// <param name="open">The signal that holds whether the content shows; <see langword="null"/> to start closed with a signal of its own.</param>
    /// <returns>The disclosure's node.</returns>
    public static Node Disclosure(string title, Func<Node> content, Signal<bool>? open = null)
    {
        open ??= Signal(false);
        var shown = open;
        float closed = Mirrored ? 180 : 0;
        var collapsible = new HL.Collapsible(open);
        return collapsible.Root(Div().FlexCol().Children(
            collapsible.Trigger(Div().FlexRow().ItemsCenter().Gap(4).MinH(22).Rounded(5)
                .Children(
                    Svg(Glyphs.Right).Size(14).TextColor(MacColors.SecondaryLabel)
                        .Transform(() => Transform.Rotate(shown.Value ? 90 : closed))
                        .Transition(StyleProps.Transform, 150, Easing.EaseOut),
                    Text(title))),
            collapsible.Panel(Div().FlexCol().OverflowHidden().Transition(StyleProps.Height, 200, Easing.EaseInOut)
                .When(NodeStates.Starting, static s => s.H(0))
                .When(NodeStates.Ending, static s => s.H(0)),
                () => Div().Ps(18).Pt(6).Child(content()))));
    }

    /// <summary>Builds a list of selectable rows over a keyed collection, in AppKit's inset style.</summary>
    /// <remarks>
    /// The arrows, Home, End, Page Up and Page Down and typing move; Shift and the platform's modifier extend and add
    /// where the selection allows several. Selected rows are filled with the accent color while the list has focus in the
    /// active window, and gray otherwise, as AppKit draws them.
    /// </remarks>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="items">The items, with their keys and text.</param>
    /// <param name="content">Builds a row's content from its item.</param>
    /// <param name="selection">The selection; <see langword="null"/> for one row at a time.</param>
    /// <param name="label">What the list is called, for assistive technology; <see langword="null"/> for nothing.</param>
    /// <param name="onAction">What Return or a double click does to a row; <see langword="null"/> for nothing.</param>
    /// <param name="rowHeight">The height of a row in points.</param>
    /// <param name="escapeClears">Whether Escape clears a selection of several. In a popup or dialog that Escape closes, the list leaves Escape to it either way.</param>
    /// <returns>The list's node, a scroll view 220 points wide and 200 high unless the app sizes it.</returns>
    public static Node List<T, TKey>(ListCollection<T, TKey> items, Func<T, Node> content, SelectionModel<TKey>? selection = null,
        string? label = null, Action<TKey>? onAction = null, float rowHeight = 24, bool escapeClears = true)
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
    /// <returns>The list's node, a scroll view 220 points wide and 200 high unless the app sizes it or it <see cref="MacListOptions.Fills"/>.</returns>
    public static Node List<T, TKey>(HL.ListBox<TKey> list, ListCollection<T, TKey> items, Func<T, Node> content, MacListOptions options)
        where T : notnull
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(options);
        return ListOf(list, items, content, options.Label, options.RowHeight, options.Fills, options.Empty);
    }

    /// <summary>Builds a table: a header of column titles over rows of cells, selectable as a list's rows are, as AppKit draws one.</summary>
    /// <remarks>
    /// Pressing a sortable column's header cycles the sort ascending, then descending; the app sorts its items by
    /// <paramref name="sort"/>. Each row's first cell names it to assistive technology.
    /// </remarks>
    /// <typeparam name="T">The type of the items the rows show.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="rows">The items, in the order shown, with their keys and text.</param>
    /// <param name="columns">The columns, in order.</param>
    /// <param name="selection">The selection; <see langword="null"/> for one row at a time.</param>
    /// <param name="sort">The signal that holds which column the rows are sorted by; <see langword="null"/> for one of the table's own.</param>
    /// <param name="label">What the table is called, for assistive technology; <see langword="null"/> for nothing.</param>
    /// <param name="onAction">What Return or a double click does to a row; <see langword="null"/> for nothing.</param>
    /// <param name="rowHeight">The height of a row in points.</param>
    /// <returns>The table's node, 200 points high unless the app sizes it.</returns>
    public static Node Table<T, TKey>(ListCollection<T, TKey> rows, ReadOnlySpan<MacColumn<T>> columns, SelectionModel<TKey>? selection = null,
        Signal<HL.SortDescriptor?>? sort = null, string? label = null, Action<TKey>? onAction = null, float rowHeight = 24)
        where T : notnull
        where TKey : notnull =>
        TableOf(new HL.Table<TKey>(rows, selection, sort) { OnAction = onAction }, rows, columns, label, rowHeight, fills: false, null);

    /// <summary>Builds a table of a headless table, with a row for every item and the options given.</summary>
    /// <remarks>
    /// The app keeps <paramref name="table"/> to give a row or a cell focus, to read the rows selected and to begin an edit. What
    /// it says of the keys, the selection, a context menu for the rows and editing holds here.
    /// </remarks>
    /// <typeparam name="T">The type of the items the rows show.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="table">The table, which holds the items' keys, the selection, the sort and what an action does.</param>
    /// <param name="rows">The items, in the order shown: those of the table.</param>
    /// <param name="columns">The columns, in order.</param>
    /// <param name="options">How the table looks and is named.</param>
    /// <returns>The table's node, 200 points high unless the app sizes it or it <see cref="MacListOptions.Fills"/>.</returns>
    public static Node Table<T, TKey>(HL.Table<TKey> table, ListCollection<T, TKey> rows, ReadOnlySpan<MacColumn<T>> columns, MacListOptions options)
        where T : notnull
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(options);
        return TableOf(table, rows, columns, options.Label, options.RowHeight, options.Fills, options.Empty);
    }

    static Node TableOf<T, TKey>(HL.Table<TKey> table, ListCollection<T, TKey> rows, ReadOnlySpan<MacColumn<T>> columns,
        string? label, float rowHeight, bool fills, Func<Node>? empty)
        where T : notnull
        where TKey : notnull
    {
        var cols = columns.ToArray();
        var header = Div().FlexRow().H(26).Px(6).BorderB(1).BorderColor(static t => t.Border).TextSize(11).TextColor(MacColors.SecondaryLabel);
        foreach (var column in cols)
        {
            header.Child(Header(table, column.Title, column.Width, fills: false, column.SortId));
        }

        var body = Div().FlexCol().Flex1().P(6).OverflowYScroll()
            .For(() => rows.Items, item =>
            {
                var row = Row(Div()).H(rowHeight);
                for (int i = 0; i < cols.Length; i++)
                {
                    AddCell(table, row, Div().W(cols[i].Width), cols[i].Cell(item), first: i == 0);
                }

                return table.Row(row, rows.KeyOf(item));
            });
        return table.Root(Named(Pane(Div(), 0, fills).FlexCol().OverflowHidden().Children(table.Header(header), OrEmpty(body, table.Rows, empty)), label));
    }

    /// <summary>Builds a list of any length in AppKit's inset style, with rows only for the items in view.</summary>
    /// <remarks>
    /// It behaves and looks as the list <see cref="List{T, TKey}(ListCollection{T, TKey}, Func{T, Node}, SelectionModel{TKey}, string, Action{TKey}, float, bool)"/>
    /// builds. Rows are reused as the list scrolls, so <paramref name="content"/> reads its item in bindings. The list box's
    /// <see cref="HL.ListBox{TKey}.Layout"/> scrolls it to an item.
    /// </remarks>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="list">The list box, which holds the items' keys, the selection and what an action does.</param>
    /// <param name="items">The items, in the order of the list box's keys.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="rowHeight">The height of a row in points: 24 for AppKit's own.</param>
    /// <param name="content">Builds a row's content.</param>
    /// <returns>The list's node, a scroll view 220 points wide and 200 high unless the app sizes it.</returns>
    public static Node List<T, TKey>(HL.ListBox<TKey> list, Func<IReadOnlyList<T>> items, Func<T, TKey> key, float rowHeight,
        Func<VirtualRow<T>, Node> content)
        where T : notnull
        where TKey : notnull =>
        ListOf(list, items, key, content, null, rowHeight, fills: false, null);

    /// <summary>Builds a list of any length, with rows only for the items in view and the options given.</summary>
    /// <remarks>
    /// It behaves and looks as the list
    /// <see cref="List{T, TKey}(HL.ListBox{TKey}, ListCollection{T, TKey}, Func{T, Node}, MacListOptions)"/>
    /// builds. Rows are reused as the list scrolls, so <paramref name="content"/> reads its item in bindings.
    /// </remarks>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="list">The list box, which holds the items' keys, the selection and what an action does.</param>
    /// <param name="items">The items, in the order of the list box's keys.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="content">Builds a row's content.</param>
    /// <param name="options">How the list looks and is named.</param>
    /// <returns>The list's node, a scroll view 220 points wide and 200 high unless the app sizes it or it <see cref="MacListOptions.Fills"/>.</returns>
    public static Node List<T, TKey>(HL.ListBox<TKey> list, Func<IReadOnlyList<T>> items, Func<T, TKey> key, Func<VirtualRow<T>, Node> content,
        MacListOptions options)
        where T : notnull
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(options);
        return ListOf(list, items, key, content, options.Label, options.RowHeight, options.Fills, options.Empty);
    }

    /// <summary>Builds a table of any length, with rows only for the items in view, as AppKit draws one.</summary>
    /// <remarks>
    /// It behaves and looks as the table
    /// <see cref="Table{T, TKey}(ListCollection{T, TKey}, ReadOnlySpan{MacColumn{T}}, SelectionModel{TKey}, Signal{HL.SortDescriptor?}, string, Action{TKey}, float)"/>
    /// builds. Rows are reused as the table scrolls, so its columns' cells read their item in bindings. The table's
    /// <see cref="HL.Table{TKey}.Layout"/> scrolls it to an item.
    /// </remarks>
    /// <typeparam name="T">The type of the items the rows show.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="table">The table, which holds the items' keys, the selection, the sort and what an action does.</param>
    /// <param name="items">The items, in the order of the table's keys.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="rowHeight">The height of a row in points: 24 for AppKit's own.</param>
    /// <param name="columns">The columns, in order.</param>
    /// <returns>The table's node, 200 points high unless the app sizes it.</returns>
    public static Node Table<T, TKey>(HL.Table<TKey> table, Func<IReadOnlyList<T>> items, Func<T, TKey> key, float rowHeight,
        ReadOnlySpan<MacRowColumn<T>> columns)
        where T : notnull
        where TKey : notnull =>
        TableOf(table, items, key, columns, null, rowHeight, fills: false, null);

    /// <summary>Builds a table of any length, with rows only for the items in view and the options given.</summary>
    /// <remarks>
    /// It behaves and looks as the table
    /// <see cref="Table{T, TKey}(HL.Table{TKey}, ListCollection{T, TKey}, ReadOnlySpan{MacColumn{T}}, MacListOptions)"/>
    /// builds. Rows are reused as the table scrolls, so its columns' cells read their item in bindings.
    /// </remarks>
    /// <typeparam name="T">The type of the items the rows show.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="table">The table, which holds the items' keys, the selection, the sort and what an action does.</param>
    /// <param name="items">The items, in the order of the table's keys.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="columns">The columns, in order.</param>
    /// <param name="options">How the table looks and is named.</param>
    /// <returns>The table's node, 200 points high unless the app sizes it or it <see cref="MacListOptions.Fills"/>.</returns>
    public static Node Table<T, TKey>(HL.Table<TKey> table, Func<IReadOnlyList<T>> items, Func<T, TKey> key, ReadOnlySpan<MacRowColumn<T>> columns,
        MacListOptions options)
        where T : notnull
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(options);
        return TableOf(table, items, key, columns, options.Label, options.RowHeight, options.Fills, options.Empty);
    }

    static Node ListOf<T, TKey>(HL.ListBox<TKey> list, ListCollection<T, TKey> items, Func<T, Node> content,
        string? label, float rowHeight, bool fills, Func<Node>? empty)
        where T : notnull
        where TKey : notnull
    {
        var root = Pane(Div(), 220, fills).FlexCol().P(6).OverflowYScroll()
            .For(() => items.Items, item => list.Item(Row(Div().Px(6).Child(content(item))).H(rowHeight), items.KeyOf(item)));
        return list.Root(Named(OrEmpty(root, list.Items, empty), label));
    }

    static Node ListOf<T, TKey>(HL.ListBox<TKey> list, Func<IReadOnlyList<T>> items, Func<T, TKey> key, Func<VirtualRow<T>, Node> content,
        string? label, float rowHeight, bool fills, Func<Node>? empty)
        where T : notnull
        where TKey : notnull
    {
        var rows = VirtualList(items, rowHeight, row => list.Item(Row(Div().Px(6).Child(content(row))).H(rowHeight), row, key));
        list.Layout = rows;
        return list.Root(Named(OrEmpty(Pane(rows, 220, fills).P(6), list.Items, empty), label));
    }

    /// <summary>Draws the box a list or a table is in: one of its own size with a border and round corners, or the room it is given.</summary>
    static Node Pane(Node node, float width, bool fills)
    {
        node.FixedTextSize().Bg(static t => t.Background);
        if (fills)
        {
            return node.Flex1().MinW(0).MinH(0);
        }

        node.H(200).Rounded(8).Border(1).BorderColor(static t => t.Border);
        return width > 0 ? node.W(width) : node;
    }

    static Node Named(Node node, string? label) => label is null ? node : node.Label(label);

    /// <summary>Adds what a list shows in its middle while it has no rows.</summary>
    static Node OrEmpty<TKey>(Node rows, IKeyedCollection<TKey> items, Func<Node>? empty)
        where TKey : notnull =>
        empty is null ? rows : WithEmpty(rows, items, empty);

    static Node WithEmpty<TKey>(Node rows, IKeyedCollection<TKey> items, Func<Node> empty)
        where TKey : notnull =>
        rows.Show(() => items.Count == 0, () =>
            Div().Absolute().Start(0).End(0).Top(0).Bottom(0).FlexCol().ItemsCenter().JustifyCenter().P(20).TextCenter().TextColor(MacColors.SecondaryLabel).Child(empty()));

    static Node TableOf<T, TKey>(HL.Table<TKey> table, Func<IReadOnlyList<T>> items, Func<T, TKey> key, ReadOnlySpan<MacRowColumn<T>> columns,
        string? label, float rowHeight, bool fills, Func<Node>? empty)
        where T : notnull
        where TKey : notnull
    {
        var cols = columns.ToArray();
        var header = Div().FlexRow().H(26).FlexShrink(0).Px(6).BorderB(1).BorderColor(static t => t.Border).TextSize(11).TextColor(MacColors.SecondaryLabel);
        foreach (var column in cols)
        {
            header.Child(Header(table, column.Title, column.Width, column.Fills, column.SortId));
        }

        var rows = VirtualList(items, rowHeight, item =>
        {
            var row = Row(Div()).H(rowHeight);
            for (int i = 0; i < cols.Length; i++)
            {
                AddCell(table, row, Width(Div(), cols[i].Width, cols[i].Fills), cols[i].Cell(item), first: i == 0);
            }

            return table.Row(row, item, key);
        });
        table.Layout = rows;
        Node body = rows;
        return table.Root(Named(Pane(Div(), 0, fills).FlexCol().OverflowHidden().Children(
            table.Header(header), OrEmpty(body.Flex1().P(6), table.Rows, empty)), label));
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

    static Node Width(Node node, float width, bool fills) => fills ? node.Flex1().MinW(width) : node.W(width).FlexShrink(0);

    static Node Segment(HL.Radio radio, string title, Metrics m) =>
        radio.Root(SegmentLook(Div(), title, m)).When(NodeStates.Checked, static s => s.Bg(MacColors.Selected).TextColor(MacColors.SelectedLabel));

    static Node SegmentLook(Node node, string title, Metrics m) =>
        node.FlexRow().ItemsCenter().JustifyCenter().H(m.Height).Px(m.PaddingX).Rounded(m.Radius).FixedTextSize().TextSize(m.FontSize)
            .Active(static s => s.Bg(MacColors.Fill))
            .When(NodeStates.Selected, static s => s.Bg(MacColors.Selected).TextColor(MacColors.SelectedLabel))
            .When(NodeStates.Disabled, static s => s.TextColor(MacColors.TertiaryLabel))
            .Child(Text(title));

    static Node Row(Node node) =>
        node.FlexRow().ItemsCenter().H(24).Rounded(5).FocusRing(false)
            .When(NodeStates.Selected, static s => s.Bg(MacColors.UnemphasizedSelection))
            .When(NodeStates.Emphasized, static s => s.Bg(MacColors.SelectedContent).TextColor(static t => t.TextOnAccent))
            .When(NodeStates.Disabled, static s => s.TextColor(MacColors.TertiaryLabel));

    static Node Header<TKey>(HL.Table<TKey> table, string name, float width, bool fills, string? sortId)
        where TKey : notnull
    {
        var title = Div().Px(6).FlexRow().ItemsCenter().JustifyBetween().Gap(4).Child(Text(name));
        _ = fills ? title.Flex1().MinW(width) : title.W(width);
        if (sortId is not { } id)
        {
            return table.Column(title, name);
        }

        title.Children(
            Svg(Glyphs.Up).Size(12).Hidden(() => table.DirectionOf(id) != HL.SortDirection.Ascending),
            Svg(Glyphs.Down).Size(12).Hidden(() => table.DirectionOf(id) != HL.SortDirection.Descending));
        return table.Column(title, id, sortable: true);
    }
}
