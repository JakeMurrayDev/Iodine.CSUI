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
    /// <param name="selectionBoxes">
    /// Whether each row has a check box at its start in place of the line in the accent color, as WinUI draws a list several
    /// items are chosen in. A press on a box turns its row over and leaves the others as they are.
    /// </param>
    /// <returns>The list's node, a scroll view 300 pixels wide and 200 high unless the app sizes it.</returns>
    public static Node ListView<T, TKey>(ListCollection<T, TKey> items, Func<T, Node> content, SelectionModel<TKey>? selection = null,
        string? label = null, Action<TKey>? onAction = null, float rowHeight = 40, bool escapeClears = true, bool selectionBoxes = false)
        where T : notnull
        where TKey : notnull =>
        ListOf(new HL.ListBox<TKey>(items, selection) { OnAction = onAction, EscapeClears = escapeClears }, items, content, label, rowHeight, selectionBoxes,
            fills: false, null);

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
    /// <returns>The list's node, a scroll view 300 pixels wide and 200 high unless the app sizes it or it <see cref="WinListOptions.Fills"/>.</returns>
    public static Node ListView<T, TKey>(HL.ListBox<TKey> list, ListCollection<T, TKey> items, Func<T, Node> content, WinListOptions options)
        where T : notnull
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(options);
        return ListOf(list, items, content, options.Label, options.RowHeight, options.SelectionBoxes, options.Fills, options.Empty);
    }

    /// <summary>Builds a list of any length as WinUI draws one, with rows only for the items in view.</summary>
    /// <remarks>
    /// It behaves and looks as the list
    /// <see cref="ListView{T, TKey}(ListCollection{T, TKey}, Func{T, Node}, SelectionModel{TKey}, string, Action{TKey}, float, bool, bool)"/>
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
        where TKey : notnull =>
        ListView(list, items, key, rowHeight, selectionBoxes: false, content);

    /// <summary>Builds a list of any length as WinUI draws one, with rows only for the items in view, and with a check box in each row or without.</summary>
    /// <remarks>
    /// With boxes, it is the list WinUI draws when several items are chosen: a press on a box turns its row over and leaves
    /// the others as they are, and a selected row has no line in the accent color.
    /// </remarks>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="list">The list box, which holds the items' keys, the selection and what an action does.</param>
    /// <param name="items">The items, in the order of the list box's keys.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="rowHeight">The least height of a row in pixels: 40 for WinUI's own.</param>
    /// <param name="selectionBoxes">Whether each row has a check box at its start in place of the line in the accent color.</param>
    /// <param name="content">Builds a row's content.</param>
    /// <returns>The list's node, a scroll view 300 pixels wide and 200 high unless the app sizes it.</returns>
    public static Node ListView<T, TKey>(HL.ListBox<TKey> list, Func<IReadOnlyList<T>> items, Func<T, TKey> key, float rowHeight, bool selectionBoxes,
        Func<VirtualRow<T>, Node> content)
        where T : notnull
        where TKey : notnull =>
        ListOf(list, items, key, content, null, rowHeight, selectionBoxes, fills: false, null);

    /// <summary>Builds a list of any length, with rows only for the items in view and the options given.</summary>
    /// <remarks>
    /// It behaves and looks as the list
    /// <see cref="ListView{T, TKey}(HL.ListBox{TKey}, ListCollection{T, TKey}, Func{T, Node}, WinListOptions)"/>
    /// builds. Rows are reused as the list scrolls, so <paramref name="content"/> reads its item in bindings.
    /// </remarks>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="list">The list box, which holds the items' keys, the selection and what an action does.</param>
    /// <param name="items">The items, in the order of the list box's keys.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="content">Builds a row's content.</param>
    /// <param name="options">How the list looks and is named.</param>
    /// <returns>The list's node, a scroll view 300 pixels wide and 200 high unless the app sizes it or it <see cref="WinListOptions.Fills"/>.</returns>
    public static Node ListView<T, TKey>(HL.ListBox<TKey> list, Func<IReadOnlyList<T>> items, Func<T, TKey> key, Func<VirtualRow<T>, Node> content,
        WinListOptions options)
        where T : notnull
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(options);
        return ListOf(list, items, key, content, options.Label, options.RowHeight, options.SelectionBoxes, options.Fills, options.Empty);
    }

    static Node ListOf<T, TKey>(HL.ListBox<TKey> list, ListCollection<T, TKey> items, Func<T, Node> content,
        string? label, float rowHeight, bool selectionBoxes, bool fills, Func<Node>? empty)
        where T : notnull
        where TKey : notnull
    {
        var chosen = list.Selection;
        var root = Pane(Div(), 300, 200, fills).FlexCol().OverflowYScroll()
            .For(() => items.Items, item =>
            {
                var key = items.KeyOf(item);
                return list.Item(Row(rowHeight, () => chosen.IsSelected(key), () => content(item), selectionBoxes ? list.SelectionBox(Div(), key) : default), key);
            });
        return list.Root(Named(OrEmpty(root, list.Items, empty), label));
    }

    static Node ListOf<T, TKey>(HL.ListBox<TKey> list, Func<IReadOnlyList<T>> items, Func<T, TKey> key, Func<VirtualRow<T>, Node> content,
        string? label, float rowHeight, bool selectionBoxes, bool fills, Func<Node>? empty)
        where T : notnull
        where TKey : notnull
    {
        var chosen = list.Selection;
        var rows = VirtualList(items, rowHeight, row => list.Item(
            Row(rowHeight, () => chosen.IsSelected(key(row.Item)), () => content(row), selectionBoxes ? list.SelectionBox(Div(), row, key) : default), row, key));
        list.Layout = rows;
        return list.Root(Named(OrEmpty(Pane(rows, 300, 200, fills), list.Items, empty), label));
    }

    /// <summary>Gives a list or a table a size of its own, or the room it is given.</summary>
    static Node Pane(Node node, float width, float height, bool fills)
    {
        if (fills)
        {
            return node.Flex1().MinW(0).MinH(0);
        }

        node.H(height);
        return width > 0 ? node.W(width) : node;
    }

    static Node Named(Node node, string? label) => label is null ? node : node.Label(label);

    /// <summary>Adds what a list shows in its middle while it has no rows.</summary>
    static Node OrEmpty<TKey>(Node rows, IKeyedCollection<TKey> items, Func<Node>? empty)
        where TKey : notnull =>
        empty is null ? rows : WithEmpty(rows, items, empty);

    static Node WithEmpty<TKey>(Node rows, IKeyedCollection<TKey> items, Func<Node> empty)
        where TKey : notnull =>
        rows.Show(() => items.Count == 0, () => Middle(empty()));

    static Node Middle(Node content) =>
        Div().Absolute().Start(0).End(0).Top(0).Bottom(0).FlexCol().ItemsCenter().JustifyCenter().P(20).TextCenter().Child(content);

    /// <summary>A list's row, drawn 4 pixels in from the list's sides and 2 from its neighbours, with the accent's line at its start while it is selected, or <paramref name="box"/> checked.</summary>
    /// <remarks>A screen reader hears that the row is selected, so the box would only say it again.</remarks>
    static Node Row(float height, Func<bool> selected, Func<Node> content, Node box)
    {
        var row = RowBox(height);
        return box == default
            ? RowLook(row, selected).Child(OnRow(selected, content))
            : RowStates(row).Gap(12).Child(SelectionMark(box, selected).AccessibilityHidden()).Child(OnRow(selected, content));
    }

    /// <summary>Draws the check box that selects a row.</summary>
    static Node SelectionMark(Node box, Func<bool> selected) =>
        SelectionWell(box).Child(Glyph(Glyphs.Check).Opacity(() => selected() ? 1 : 0));

    static Node SelectionWell(Node box) => Mark(box.Size(20).Rounded(4).HitOutset(6, 6), NodeStates.Checked);

    /// <summary>Builds what the app puts in a row, in colours that read there too while the row is filled with the highlight colour of the person's contrast theme.</summary>
    static Node OnRow(Func<bool> selected, Func<Node> content) => OnAccent(() => WinColors.Theirs && selected(), content);

    /// <remarks>The line fades rather than hides: hiding it would lay the whole list out on each arrow key, and a line
    /// colored only while its row is selected would repaint it the first time.</remarks>
    static Node RowLook(Node row, Func<bool> selected) =>
        RowStates(row)
            .Child(Div().Absolute().Start(0).Top(0).Bottom(0).FlexRow().ItemsCenter()
                .Child(Pill().Opacity(() => selected() ? 1 : 0)));

    /// <summary>The backgrounds of a list's row, without the accent's line.</summary>
    static Node RowStates(Node row) =>
        row.Hover(static s => s.Bg(WinColors.Hovered))
            .Active(static s => s.Bg(WinColors.Pressed).TextColor(static t => t.TextMuted))
            .When(NodeStates.Selected, static s => s.Bg(WinColors.Selected).TextColor(WinColors.SelectedText))
            .When(NodeStates.Selected | NodeStates.Hover, static s => s.Bg(WinColors.SelectedHovered))
            .When(NodeStates.Disabled, static s => s.Bg(Rgba.Transparent).TextColor(static t => t.TextDisabled));

    static Node RowBox(float height) =>
        Div().FlexRow().ItemsCenter().MinH(height - 4).Mx(4).My(2).Ps(12).Pe(8).Rounded(4).HitOutset(4, 2);
}
