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
    /// <remarks>The tabs are one Tab stop; the arrow keys move between them and Space or Return chooses. A tab's content is built the first time it shows and kept.</remarks>
    /// <typeparam name="T">The type of the value that names each tab.</typeparam>
    /// <param name="value">The signal that holds the chosen tab's value.</param>
    /// <param name="tabs">Each tab's value, title and content, in order.</param>
    /// <returns>The tab view's node.</returns>
    public static Node TabView<T>(Signal<T> value, ReadOnlySpan<(T Value, string Title, Func<Node> Content)> tabs)
    {
        var m = Metrics.Of(MacControlSize.Regular);
        var view = new HL.Tabs<T>(value);
        var list = Div().FlexRow().H(m.Height).Rounded(m.Radius).Bg(MacColors.SecondaryFill);
        var box = Div().FlexCol().Pt(m.Height / 2 + 12).Px(16).Pb(16).Rounded(10).Border(1)
            .BorderColor(static t => t.Border).Bg(MacColors.QuaternaryFill);
        foreach (var (tab, title, content) in tabs)
        {
            list.Child(view.Tab(SegmentLook(Div(), title, m), tab));
            view.Panel(box, tab, () => Div().FlexCol().Child(content()), keepMounted: true);
        }

        return view.Root(Div().FlexCol().Children(
            Div().FlexCol().Pt(m.Height / 2).Child(box),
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
    /// <returns>The list's node, a scroll view 220 points wide and 200 high unless the app sizes it.</returns>
    public static Node List<T, TKey>(ListCollection<T, TKey> items, Func<T, Node> content, SelectionModel<TKey>? selection = null,
        string? label = null, Action<TKey>? onAction = null)
        where T : notnull
        where TKey : notnull
    {
        var list = new HL.ListBox<TKey>(items, selection) { OnAction = onAction };
        var root = Div().W(220).H(200).FixedTextSize().FlexCol().P(6).Rounded(8).Border(1).BorderColor(static t => t.Border).Bg(static t => t.Background)
            .OverflowYScroll()
            .For(() => items.Items, item => list.Item(Row(Div().Px(6).Child(content(item))), items.KeyOf(item)));
        if (label is not null)
        {
            root.Label(label);
        }

        return list.Root(root);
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
    /// <returns>The table's node, 200 points high unless the app sizes it.</returns>
    public static Node Table<T, TKey>(ListCollection<T, TKey> rows, ReadOnlySpan<MacColumn<T>> columns, SelectionModel<TKey>? selection = null,
        Signal<HL.SortDescriptor?>? sort = null, string? label = null, Action<TKey>? onAction = null)
        where T : notnull
        where TKey : notnull
    {
        var table = new HL.Table<TKey>(rows, selection, sort) { OnAction = onAction };
        var cols = columns.ToArray();
        var header = Div().FlexRow().H(26).Px(6).BorderB(1).BorderColor(static t => t.Border).TextSize(11).TextColor(MacColors.SecondaryLabel);
        foreach (var column in cols)
        {
            header.Child(Header(table, column));
        }

        var body = Div().FlexCol().Flex1().P(6).OverflowYScroll()
            .For(() => rows.Items, item =>
            {
                var row = Row(Div());
                for (int i = 0; i < cols.Length; i++)
                {
                    var cell = Div().W(cols[i].Width).Px(6).FlexRow().ItemsCenter().OverflowHidden().Child(cols[i].Cell(item));
                    row.Child(i == 0 ? table.RowHeader(cell) : table.Cell(cell));
                    if (i == 0)
                    {
                        row.LabelledBy(cell);
                    }
                }

                return table.Row(row, rows.KeyOf(item));
            });
        var root = Div().H(200).FixedTextSize().FlexCol().Rounded(8).Border(1).BorderColor(static t => t.Border).Bg(static t => t.Background).OverflowHidden()
            .Children(table.Header(header), body);
        if (label is not null)
        {
            root.Label(label);
        }

        return table.Root(root);
    }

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

    static Node Header<T, TKey>(HL.Table<TKey> table, MacColumn<T> column)
        where TKey : notnull
    {
        var title = Div().W(column.Width).Px(6).FlexRow().ItemsCenter().JustifyBetween().Gap(4).Child(Text(column.Title));
        if (column.SortId is not { } id)
        {
            return table.Column(title, column.Title);
        }

        title.Children(
            Svg(Glyphs.Up).Size(12).Hidden(() => table.DirectionOf(id) != HL.SortDirection.Ascending),
            Svg(Glyphs.Down).Size(12).Hidden(() => table.DirectionOf(id) != HL.SortDirection.Descending));
        return table.Column(title, id, sortable: true);
    }
}
