using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Windows;

public static partial class Win
{
    /// <summary>Builds a table: a header of column titles over rows of cells, selectable as a list's rows are.</summary>
    /// <remarks>
    /// <para>WinUI has no table of its own; this one is its list with columns. Pressing a sortable column's header cycles the
    /// sort ascending, then descending; the app sorts its items by <paramref name="sort"/>. Each row's first cell names it
    /// to assistive technology. Where the columns' widths don't fit, the header and the rows scroll sideways together.</para>
    /// <para>The overload that takes a <see cref="HL.Table{TKey}"/> has the table's options, such as a check box for each row.</para>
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
        where TKey : notnull =>
        Table(new HL.Table<TKey>(rows, selection, sort) { OnAction = onAction }, rows, columns, new WinTableOptions<T> { Label = label, RowHeight = rowHeight });

    /// <summary>Builds a table of a headless one, with a row for every item and the options given.</summary>
    /// <remarks>
    /// The app keeps <paramref name="table"/> to give a row or a cell focus, to read the rows selected and to begin an edit. What
    /// it says of the keys, the selection and editing holds here.
    /// </remarks>
    /// <typeparam name="T">The type of the items the rows show.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="table">The table, which holds the items' keys, the selection, the sort and what an action does.</param>
    /// <param name="rows">The items, in the order shown: those of the table.</param>
    /// <param name="columns">The columns, in order.</param>
    /// <param name="options">How the table looks and is named.</param>
    /// <returns>The table's node, 240 pixels high unless the app sizes it or it <see cref="WinTableOptions{T}.Fills"/>.</returns>
    public static Node Table<T, TKey>(HL.Table<TKey> table, ListCollection<T, TKey> rows, ReadOnlySpan<WinColumn<T>> columns, WinTableOptions<T> options)
        where T : notnull
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(options);
        var cols = columns.ToArray();
        var parts = new TableParts<T, TKey>(table, () => rows.Items, cols, options);
        var chosen = table.Selection;
        return parts.Build(Div().FlexCol().For(() => rows.Items, item =>
        {
            var key = rows.KeyOf(item);
            Func<bool> selected = () => chosen.IsSelected(key);
            var row = parts.Row(selected);
            if (options.SelectionBoxes)
            {
                row.Child(parts.BoxCell(table.SelectionBox(Div(), key), row, selected));
            }

            row = OnRow(selected, () =>
            {
                for (int i = 0; i < cols.Length; i++)
                {
                    row.Child(parts.Cell(row, i, cols[i].Cell(item)));
                }

                return row;
            });
            if (options.RowName is { } name)
            {
                row.DefaultLabel(text => name(text, item));
            }

            return table.Row(row, key);
        }));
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
        where TKey : notnull =>
        Table(table, items, key, columns, new WinTableOptions<T> { RowHeight = rowHeight });

    /// <summary>Builds a table of any length, with rows only for the items in view and the options given.</summary>
    /// <remarks>
    /// It behaves and looks as the table
    /// <see cref="Table{T, TKey}(HL.Table{TKey}, ListCollection{T, TKey}, ReadOnlySpan{WinColumn{T}}, WinTableOptions{T})"/>
    /// builds. Rows are reused as the table scrolls, so its columns' cells read their item in bindings.
    /// </remarks>
    /// <typeparam name="T">The type of the items the rows show.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="table">The table, which holds the items' keys, the selection, the sort and what an action does.</param>
    /// <param name="items">The items, in the order of the table's keys.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="columns">The columns, in order.</param>
    /// <param name="options">How the table looks and is named.</param>
    /// <returns>The table's node, 240 pixels high unless the app sizes it or it <see cref="WinTableOptions{T}.Fills"/>.</returns>
    public static Node Table<T, TKey>(HL.Table<TKey> table, Func<IReadOnlyList<T>> items, Func<T, TKey> key, ReadOnlySpan<WinRowColumn<T>> columns,
        WinTableOptions<T> options)
        where T : notnull
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(options);
        var cols = columns.ToArray();
        var parts = new TableParts<T, TKey>(table, items, cols, options);
        var chosen = table.Selection;
        var rows = VirtualList(items, options.RowHeight, item =>
        {
            Func<bool> selected = () => chosen.IsSelected(key(item.Item));
            var row = parts.Row(selected);
            if (options.SelectionBoxes)
            {
                row.Child(parts.BoxCell(table.SelectionBox(Div(), item, key), row, selected));
            }

            row = OnRow(selected, () =>
            {
                for (int i = 0; i < cols.Length; i++)
                {
                    row.Child(parts.Cell(row, i, cols[i].Cell(item)));
                }

                return row;
            });
            if (options.RowName is { } name)
            {
                row.DefaultLabel(text => name(text, item.Item));
            }

            return table.Row(row, item, key);
        });
        table.Layout = rows.RowsAcross(parts.Sheet);
        return parts.Build(rows);
    }

    /// <summary>What the tables share: the columns' widths and which of them show, the header, and the boxes that cells go in.</summary>
    sealed class TableParts<T, TKey>
        where T : notnull
        where TKey : notnull
    {
        const string SelectionId = "selection";

        /// <summary>How far the check boxes move a row's content along, and how far they stand out before it, as WinUI has them.</summary>
        const float BoxWidth = 28, BoxOut = 2;

        /// <summary>The space at the two ends of the header and of a row together.</summary>
        const float Ends = 28;

        /// <summary>The space beside a row, which its background leaves.</summary>
        const float RowMargin = 4;

        readonly HL.Table<TKey> _table;
        readonly Func<IReadOnlyList<T>> _items;
        readonly WinTableColumn<T>[] _columns;
        readonly WinTableOptions<T> _options;
        readonly Func<Length>[] _widths;
        readonly Func<bool>?[] _hides;
        readonly Memo<float> _sheet;
        readonly Func<Length> _rowWidth;
        readonly Node _root;

        public TableParts(HL.Table<TKey> table, Func<IReadOnlyList<T>> items, WinTableColumn<T>[] columns, WinTableOptions<T> options)
        {
            (_table, _items, _columns, _options) = (table, items, columns, options);
            _root = Pane(Div(), 0, 240, options.Fills).FlexCol().OverflowHidden();
            _widths = new Func<Length>[columns.Length];
            _hides = new Func<bool>?[columns.Length];
            for (int i = 0; i < columns.Length; i++)
            {
                var column = columns[i];
                _widths[i] = () => WidthOf(column);
                if (column.Hidden is not null || column.ShowsFrom > 0)
                {
                    var hides = Memo(() => column.Hidden?.Invoke() == true || _root.BoundsIn().Width is > 0 and var width && width < Scaled(column.ShowsFrom));
                    _hides[i] = () => hides.Value;
                }

                if (column.Editor is { } editor)
                {
                    table.Editable(IdOf(column), key => editor(ItemOf(key)), column.CanEdit is { } can ? key => can(ItemOf(key)) : null);
                }
            }

            _sheet = Memo(Widths);
            _rowWidth = () => _sheet.Value - 2 * RowMargin;
        }

        static float Scaled(float width) => width * Preferences.TextSizeOf(14) / 14;

        /// <summary>A column's width, which grows with the text. What one that fills may shrink to doesn't, so that large text makes it narrower before the table has to scroll sideways.</summary>
        static float WidthOf(WinTableColumn<T> column) => column.Fills ? column.Width : Scaled(column.Width);

        static string IdOf(WinTableColumn<T> column) => column.Id ?? column.SortId ?? column.Title;

        T ItemOf(TKey key) => _items()[_table.Rows.IndexOf(key)];

        /// <summary>The least width of the header and of a row: that of the columns that show, and the space around them.</summary>
        public float Sheet() => _sheet.Value;

        float Widths()
        {
            float width = Ends + (_options.SelectionBoxes ? BoxWidth : 0);
            for (int i = 0; i < _columns.Length; i++)
            {
                width += _hides[i]?.Invoke() == true ? 0 : WidthOf(_columns[i]);
            }

            return width;
        }

        /// <summary>Puts the table together around its rows, in the scroll view that holds them.</summary>
        public Node Build(Node body)
        {
            body.OverflowScroll().Flex1();
            var head = Div().FlexCol().FlexNone().OverflowXScroll().Scrollbars(false).BorderB(1).BorderColor(WinColors.Divider).Child(Header());
            Together(head, body);
            _root.Children(head, _options.Empty is { } empty
                ? Div().FlexCol().Flex1().MinH(0).Child(body).Show(() => _table.Rows.Count == 0, () => Middle(empty()))
                : body);
            if (Array.Exists(_columns, static c => c.Editor is not null))
            {
                _root.Child(_table.Editor(EditSurface,
                    () => Div().Px(11).Pt(4).Pb(6).TextSize(12).TextColor(static t => t.Danger).Child(Text(() => _table.EditProblem ?? ""))));
            }

            if (_options.Label is { } label)
            {
                _root.Label(label);
            }

            return _table.Root(_root);
        }

        /// <summary>The box an editor is in, which shows only once it also holds why what was entered can't be kept.</summary>
        static Node EditSurface() =>
            Div().FlexCol().Rounded(4).Bg(static t => t.SurfaceRaised).TextSize(14).TextColor(static t => t.Text)
                .When(NodeStates.Invalid, static s => s.Outline(1, 0, WinColors.PopupEdge)
                    .Shadow(new BoxShadow(Rgba.Black.WithAlpha(0.14f), new Point(0, 4), 8, 0)));

        /// <summary>Scrolls the header sideways with the rows, and the rows with the header, as Tab or a finger moves it.</summary>
        static void Together(Node head, Node body)
        {
            Effect(() =>
            {
                float x = body.ScrollState().Offset.X;
                if (head.ScrollOffset.X != x)
                {
                    head.ScrollOffset = new Point(x, 0);
                }
            });
            Effect(() =>
            {
                float x = head.ScrollState().Offset.X;
                using (UntrackScope())
                {
                    if (body.ScrollState() is { Range.Width: > 0 } rows && rows.Offset.X != x)
                    {
                        body.ScrollOffset = new Point(x, rows.Offset.Y);
                    }
                }
            });
        }

        Node Header()
        {
            var header = Div().FlexRow().ItemsCenter().MinH(32).MinW(() => Sheet()).FlexNone().Ps(16).Pe(12).TextSize(12).TextColor(static t => t.TextMuted);
            if (_options.SelectionBoxes)
            {
                var all = Div().W(BoxWidth).FlexNone().FlexRow().ItemsCenter();
                header.Child(_table.Column(all, SelectionId));
                if (_table.Selection.Mode == SelectionMode.Multiple)
                {
                    var list = _table.List;
                    all.Child(On(SelectionWell(_table.SelectAllBox(Div())), NodeStates.Indeterminate).Child(
                        Div().Size(12).Opacity(() => list.Selected.All == false ? 0 : 1).Children(
                            Glyph(Glyphs.Check).Hidden(() => list.Selected.All is null),
                            Glyph(Glyphs.Dash).Hidden(() => list.Selected.All is not null))));
                }
            }

            for (int i = 0; i < _columns.Length; i++)
            {
                header.Child(Hides(Title(_columns[i], i), i));
            }

            return _table.Header(header);
        }

        /// <summary>A column's header. Where the column sits at its end, the mark of the sort goes before the words, which stay over the numbers.</summary>
        Node Title(WinTableColumn<T> column, int i)
        {
            var title = Sized(Div().MinH(32).Pe(12).FlexRow().ItemsCenter().Gap(6), i);
            var words = column.Header?.Invoke() ?? Text(column.Title).MinW(0).Truncate();
            if (column.Header is not null)
            {
                title.Label(column.Title);
            }

            if (column.SortId is not { } id)
            {
                return _table.Column(title.Child(words), IdOf(column));
            }

            Node up = Glyph(Glyphs.Up, 10).Hidden(() => _table.DirectionOf(id) != HL.SortDirection.Ascending),
                down = Glyph(Glyphs.Down, 10).Hidden(() => _table.DirectionOf(id) != HL.SortDirection.Descending);
            _ = column.Align == Alignment.End ? title.Children(up, down, words) : title.Children(words, up, down);
            return _table.Column(title.Hover(static s => s.TextColor(static t => t.Text)), id, sortable: true);
        }

        /// <summary>A row's box. One with a check box has no line in the accent color, as in WinUI.</summary>
        public Node Row(Func<bool> selected)
        {
            var row = RowBox(_options.RowHeight).MinW(_rowWidth);
            return _options.SelectionBoxes ? RowStates(row) : RowLook(row, selected);
        }

        public Node BoxCell(Node box, Node row, Func<bool> selected) =>
            _table.Cell(Div().W(BoxWidth).FlexNone().SelfStretch().FlexRow().ItemsCenter(), SelectionId)
                .Child(SelectionMark(box, selected).Ms(-BoxOut).LabelledBy(row));

        /// <summary>A cell, as high as its row, so that a press beside its text is one on it. The first heads the row.</summary>
        public Node Cell(Node row, int i, Node content)
        {
            var cell = Hides(Sized(Div().Pe(12).SelfStretch().FlexRow().ItemsCenter().OverflowHidden().Child(content), i), i);
            if (i > 0)
            {
                return _table.Cell(cell, IdOf(_columns[i]));
            }

            if (_options.RowName is null)
            {
                row.LabelledBy(cell);
            }

            return _table.RowHeader(cell, IdOf(_columns[i]));
        }

        Node Hides(Node node, int i) => _hides[i] is { } hides ? node.Hidden(hides) : node;

        Node Sized(Node node, int i)
        {
            _ = _columns[i].Fills ? node.Flex1().MinW(_widths[i]) : node.W(_widths[i]).FlexNone();
            return _columns[i].Align switch
            {
                Alignment.Center => node.JustifyCenter(),
                Alignment.End => node.JustifyEnd(),
                _ => node,
            };
        }
    }
}
