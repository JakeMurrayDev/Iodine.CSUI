using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

public sealed partial class Table<TKey>
{
    Editing? _editing;
    readonly LateStart? _makesEditing;

    /// <summary>Gets or initializes the handler told as an edit ends, kept or not.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>
    /// <para>An edit the person leaves with something in it that can't be kept is dropped; its
    /// <see cref="TableCellEdit{TKey}.Problem"/> says why, for the app to show.</para>
    /// <para>The handler may call <see cref="BeginEdit"/>, for the same cell or another, however the edit ended. That edit is then
    /// the one that goes on, also where Tab or a <see cref="BeginEdit"/> that ended this one was to begin another.</para>
    /// </remarks>
    public Action<TableCellEdit<TKey>>? OnEditEnd { get; init; }

    /// <summary>Gets the cell being edited.</summary>
    /// <value>The cell, or <see langword="null"/> while none is. Read in a binding, it follows the edit.</value>
    public TableCell<TKey>? EditedCell => _editing?.Cell.Value;

    /// <summary>Gets what is wrong with what is entered in the cell being edited.</summary>
    /// <value>The editor's <see cref="TableCellEditor.Problem"/>, or what <see cref="TableCellEditor.Commit"/> last returned; or
    /// <see langword="null"/>. Read in a binding, it follows both.</value>
    public string? EditProblem => _editing is { } editing && editing.Cell.Value is not null ? editing.Problem : null;

    /// <summary>Lets the cells of a column be edited in place.</summary>
    /// <param name="column">The column's id, as given to <see cref="Cell(Node, string)"/>.</param>
    /// <param name="editor">Makes the editor of a row's cell as its edit begins. It is taken down as the edit ends.</param>
    /// <param name="when">Says whether a row's cell can be edited, or <see langword="null"/> for all.</param>
    /// <remarks>
    /// <para>A double press on the cell begins, and so do F2 and Enter on it; F2 on a row edits the first cell in it that can be.
    /// Enter then keeps what was entered and Escape leaves the cell as it was. Going elsewhere keeps it if it can be kept, and so
    /// do scrolling the row out of sight and the table going, as its page is left or its window closes. Tab keeps it and goes on
    /// to the next cell that can be edited, in this row or the ones after, and Shift+Tab to the one before. Focus then goes back
    /// to the cell, or to the row if the edit began from there.</para>
    /// <para>The editor lies over the cell, in the part <see cref="Editor"/> makes. Rows cost no more for it.</para>
    /// </remarks>
    public void Editable(string column, Func<TKey, TableCellEditor> editor, Func<TKey, bool>? when = null)
    {
        ArgumentNullException.ThrowIfNull(editor);
        var editing = Edits;
        editing.Columns[column] = (editor, when);
        if (_root.IsAlive)
        {
            editing.Hear(_root);
        }
    }

    /// <summary>Begins to edit a cell, bringing it into view.</summary>
    /// <param name="key">The row's key.</param>
    /// <param name="column">The column's id.</param>
    /// <returns><see langword="true"/> if the cell is being edited; <see langword="false"/> if it isn't
    /// <see cref="Editable"/>, isn't shown, what is being edited elsewhere can't be kept, or <see cref="OnEditEnd"/> began another
    /// edit as that one ended.</returns>
    /// <remarks>One cell is edited at a time: what was entered in another is kept first.</remarks>
    public bool BeginEdit(TKey key, string column)
    {
        using (UntrackScope())
        {
            return _editing is { } editing && editing.Begin(key, column);
        }
    }

    /// <summary>Keeps what was entered in the cell being edited and ends the edit.</summary>
    /// <returns><see langword="true"/> if it was kept; <see langword="false"/> if nothing is being edited, or if it can't be kept:
    /// the editor stays, and <see cref="EditProblem"/> says why.</returns>
    public bool CommitEdit()
    {
        using (UntrackScope())
        {
            return _editing is { } editing && editing.Commit();
        }
    }

    /// <summary>Ends the edit and leaves the cell as it was.</summary>
    public void CancelEdit()
    {
        using (UntrackScope())
        {
            _editing?.Cancel();
        }
    }

    /// <summary>Makes the part that holds the editor of the cell being edited, laid over the cell.</summary>
    /// <param name="surface">Makes the box the editor goes in, for its looks. It holds <see cref="NodeStates.Invalid"/> while
    /// there is an <see cref="EditProblem"/>.</param>
    /// <param name="problem">Makes the node that shows <see cref="EditProblem"/>, under the editor. It is hidden while there is
    /// none, and read out as it comes.</param>
    /// <returns>A node that takes no room. Put it in the table, after the rows.</returns>
    /// <remarks>Call <see cref="Editable"/> for the columns first.</remarks>
    public Node Editor(Func<Node> surface, Func<Node> problem) => Edits.Part(surface, problem);

    /// <summary>The editing of cells, made at its first use with the owner the table was made in, or with none: a page that names the columns may go before the table does.</summary>
    Editing Edits
    {
        get
        {
            if (_editing is null)
            {
                _makesEditing?.Ensure();
            }

            return _editing ??= Reactive.RunWithOwner(default, () => new Editing(this));
        }
    }

    /// <summary>Keeps which cell is edited, over it in a popup. A table none of whose columns can be edited has none.</summary>
    sealed class Editing
    {
        /// <summary>Where the editor waits while its cell is out of sight, or the row it is for isn't made yet: outside the window.</summary>
        const float Away = -100_000;

        static readonly PositionerOptions Options = new();

        sealed class Edit(TKey key, string column, bool fromCell)
        {
            public readonly TKey Key = key;
            public readonly string Column = column;

            /// <summary>Whether focus goes back to the cell rather than its row.</summary>
            public readonly bool FromCell = fromCell;
            public bool WantsFocus = true;

            /// <summary>How often the editor was put over its cell: a cell not seen yet, as its row is to be made, isn't lost.</summary>
            public int Seen;
        }

        readonly Table<TKey> _table;
        readonly Popup _popup;
        readonly Signal<IReadOnlyList<Edit>> _shown = Signal<IReadOnlyList<Edit>>([]);
        readonly Signal<TableCellEditor?> _editor = Signal<TableCellEditor?>(null);
        readonly Signal<string?> _refused = Signal<string?>(null);
        readonly List<string> _columns = [];
        Edit? _edit;
        /// <summary>An edit the popup ended by closing, for the app to hear of once it has closed.</summary>
        TableCellEdit<TKey>? _untold;
        /// <summary>The part that holds the editor, while the table is there.</summary>
        Node _part;
        Node _holder;
        Node _heard;
        TableCell<TKey>? _pressed;
        bool _keeping;

        public Editing(Table<TKey> table)
        {
            _table = table;
            _popup = new Popup(Signal(false))
            {
                TakesFocus = true,
                ClosesWhenAnchorHidden = true,
                Placing = Place,
                OnChange = Closing,
                InitialFocusTo = static _ => default,
                FinalFocusTo = FocusBack,
            };
        }

        public Dictionary<string, (Func<TKey, TableCellEditor> Editor, Func<TKey, bool>? When)> Columns { get; } = [];

        public Signal<TableCell<TKey>?> Cell { get; } = Signal<TableCell<TKey>?>(null);

        public string? Problem => _editor.Value is { } editor ? editor.Problem?.Invoke() ?? _refused.Value : null;

        /// <summary>Whether the press being handled is a double press on a cell that can be edited, which is then no action on the row.</summary>
        public bool TakesPress { get; private set; }

        public void Hear(Node root)
        {
            if (_heard != root)
            {
                _heard = root;
                root.OnMouseDown(Pressed).OnMouseUp(Released);
            }
        }

        void Pressed(MouseDownEvent e)
        {
            (_pressed, TakesPress) = (null, false);
            if (e.ClickCount == 2 && e.Button == MouseButton.Left && e.Modifiers == Modifiers.None
                && _table.List.TryGetPressed(out var key, out var pressed) && _table.ColumnAt(key, pressed) is { } column && CanEdit(key, column))
            {
                (_pressed, TakesPress) = (new TableCell<TKey>(key, column), true);
            }
        }

        void Released(MouseUpEvent e)
        {
            if (_pressed is { } cell)
            {
                _pressed = null;
                if (!e.IsCanceled)
                {
                    Begin(cell.Key, cell.Column);
                }
            }
        }

        /// <summary>Hears a key on a row or a cell of it, whose column is null on a row and for a cell that has none.</summary>
        public bool Key(KeyDownEvent k, TKey key, string? column, bool onRow)
        {
            TakesPress = false;
            if (k.Modifiers != Modifiers.None || k.Key != Iodine.CSUI.Key.F2 && (onRow || k.Key != Iodine.CSUI.Key.Enter))
            {
                return false;
            }

            if (onRow)
            {
                FindColumns(key);
                column = FirstToEdit(key);
            }

            return column is not null && CanEdit(key, column) && (k.IsRepeat || Begin(key, column));
        }

        string? FirstToEdit(TKey key)
        {
            foreach (string column in _columns)
            {
                if (CanEdit(key, column))
                {
                    return column;
                }
            }

            return null;
        }

        bool CanEdit(TKey key, string column)
        {
            int i = _table.Rows.IndexOf(key);
            return i >= 0 && !_table.Rows.IsDisabled(i) && Columns.TryGetValue(column, out var c) && (c.When is null || c.When(key));
        }

        public bool Begin(TKey key, string column)
        {
            if (_edit is { } now && Same(now, key, column))
            {
                return true;
            }

            var row = _table.List.RowOf(key);
            if (!_part.IsAlive || !CanEdit(key, column) || row.IsAlive && !_table.CellOf(row, column).IsAlive)
            {
                return false;
            }

            using (BatchScope())
            {
                Tell();
                if (_edit is { } other && !Commit(other, next: true))
                {
                    return false;
                }

                if (_edit is { } begun)
                {
                    return Same(begun, key, column);
                }

                Open(key, column, fromCell: _table.FocusedCell is { } focused && focused.Column == column && Eq.Equals(focused.Key, key));
                return true;
            }
        }

        static readonly EqualityComparer<TKey> Eq = EqualityComparer<TKey>.Default;

        static bool Same(Edit edit, TKey key, string column) => edit.Column == column && Eq.Equals(edit.Key, key);

        void Open(TKey key, string column, bool fromCell)
        {
            var list = _table.List;
            var row = list.RowOf(key);
            if (!row.IsAlive || !list.TryGetFocused(out var current) || !Eq.Equals(current, key))
            {
                list.SetCurrent(key);
            }

            if (row.IsAlive)
            {
                _table.CellOf(row, column).ScrollIntoView();
            }

            _edit = new Edit(key, column, fromCell);
            _editor.Value = null;
            _refused.Value = null;
            _shown.Value = new Edit[] { _edit };
            Cell.Value = new TableCell<TKey>(key, column);
            _popup.Request(true, new ChangeDetails(ChangeReason.ImperativeAction));
        }

        public bool Commit() => _edit is { } edit && Commit(edit, next: false);

        /// <summary>Keeps what was entered and ends the edit, or says why it can't be kept and leaves it. Where another edit follows, as <paramref name="next"/> says, that one takes focus.</summary>
        bool Commit(Edit edit, bool next)
        {
            using (BatchScope())
            {
                if (Keep() is { } problem)
                {
                    bool said = Problem == problem;
                    _refused.Value = problem;
                    if (said && _holder.IsAlive)
                    {
                        _holder.Announce(problem);
                    }

                    return false;
                }

                if (_edit == edit)
                {
                    End(edit, kept: true, problem: null, next);
                }

                return true;
            }
        }

        public void Cancel()
        {
            if (_edit is { } edit)
            {
                using (BatchScope())
                {
                    End(edit, kept: false, problem: null, next: false);
                }
            }
        }

        string? Keep()
        {
            if (_editor.Value is not { } editor || _keeping)
            {
                return null;
            }

            _keeping = true;
            try
            {
                return editor.Problem?.Invoke() ?? editor.Commit();
            }
            finally
            {
                _keeping = false;
            }
        }

        void End(Edit edit, bool kept, string? problem, bool next)
        {
            (_edit, _ended, _goesOn) = (null, edit, next);
            Cell.Value = null;
            _popup.Request(false, new ChangeDetails(ChangeReason.ImperativeAction));
            _goesOn = false;
            _table.OnEditEnd?.Invoke(new TableCellEdit<TKey>(edit.Key, edit.Column, kept, problem));
        }

        Edit? _ended;
        bool _goesOn;

        /// <summary>The popup closes by itself: on Escape, as focus goes elsewhere, or as the cell goes out of sight.</summary>
        void Closing(bool open, ref ChangeDetails details)
        {
            if (open || _edit is not { } edit)
            {
                return;
            }

            if (_keeping || details.Reason == ChangeReason.FocusOut && edit.WantsFocus)
            {
                details.Cancel();
                return;
            }

            using (UntrackScope())
            {
                bool drops = details.Reason == ChangeReason.EscapeKey || _table.Rows.IndexOf(edit.Key) < 0;
                string? problem = drops ? null : Keep();
                (_edit, _ended) = (null, edit);
                _untold = new TableCellEdit<TKey>(edit.Key, edit.Column, !drops && problem is null, problem);
                Cell.Value = null;
            }
        }

        /// <summary>Tells the app of an edit the popup ended. It waits until the popup has closed: one the app begins then opens it again.</summary>
        void TellOnceClosed()
        {
            if (!_popup.Open)
            {
                using (UntrackScope())
                {
                    Tell();
                }
            }
        }

        void Tell()
        {
            if (_untold is { } end)
            {
                _untold = null;
                _table.OnEditEnd?.Invoke(end);
            }
        }

        /// <summary>
        /// The table goes with a cell still being edited, as its page is changed by a key or its window closes: what was entered is
        /// kept if it can be, as when focus goes elsewhere.
        /// </summary>
        /// <remarks>
        /// The editor or the part says so, whichever goes first. The editor says it from an effect made
        /// for it, so what the app computed before it is still there to read. Where the editor wasn't built yet, nothing was entered.
        /// </remarks>
        void Gone(Node part)
        {
            if (_part == part)
            {
                _part = default;
            }

            using (UntrackScope())
            using (BatchScope())
            {
                Tell();
                if (_edit is not { } edit)
                {
                    return;
                }

                _edit = null;
                Cell.Value = null;
                _popup.Request(false, new ChangeDetails(ChangeReason.FocusOut));
                bool drops = _editor.Value is null || _table.Rows.IndexOf(edit.Key) < 0;
                string? problem = drops ? null : Keep();
                _table.OnEditEnd?.Invoke(new TableCellEdit<TKey>(edit.Key, edit.Column, !drops && problem is null, problem));
            }
        }

        /// <summary>Gives focus back to where the edit began, unless it went elsewhere or to the next edit.</summary>
        Node FocusBack(PointerKind? pointer)
        {
            var root = _table._root;
            var focused = root.FocusedInWindow();
            if (_goesOn || _edit is not null || focused.IsAlive && !(_popup.PositionerNode is { IsAlive: true } over && over.Contains(focused)) || _ended is not { } edit)
            {
                return focused;
            }

            var list = _table.List;
            if (_popup.ReasonNow == ChangeReason.AnchorHidden)
            {
                _ = list.Focus(list.TryGetFocused(out var current) ? current : edit.Key, reveal: false) || list.Focus();
            }
            else if (!(edit.FromCell ? _table.FocusCell(edit.Key, edit.Column) : list.Focus(edit.Key)) && list.Collection.IndexOf(edit.Key) < 0)
            {
                list.Focus();
            }

            return root.FocusedInWindow();
        }

        public Node Part(Func<Node> surface, Func<Node> problem)
        {
            var part = _popup.Portal(() =>
            {
                var shown = problem().Live().PartHidden(() => Problem is null);
                var box = surface().State(NodeStates.Invalid, () => Problem is not null);
                return _popup.Popover(box, Role.Group, Options).Overlay(Options.Layer, snapToWindow: false).DefaultLabel("Edit").Children(
                    _holder = Div().FlexCol().W(Width)
                        .For(() => _shown.Value, Build),
                    _popup.Description(shown)).OnKeyDown(EditorKey);
            });
            _part = part;
            Effect(TellOnceClosed);
            OnCleanup(() =>
            {
                Gone(part);
                if (_part == default)
                {
                    (_shown.Value, _editor.Value) = ([], null);
                }
            });
            return part;
        }

        Length Width() => Math.Max(_editor.Value?.MinWidth ?? 0, CellNow() is { IsAlive: true } cell ? cell.WindowBounds().Box.Width : 0);

        Node Build(Edit edit)
        {
            var editor = Columns[edit.Column].Editor(edit.Key);
            editor.Content.W(Length.Full).Control.State(NodeStates.Invalid, () => Problem is not null);
            var content = Div().FlexCol().Focusable().TabStop(false).Child(editor.Content);
            _editor.Value = editor;
            var part = _part;
            Effect(() => OnCleanup(() =>
            {
                if (_edit == edit)
                {
                    Gone(part);
                }
            }));
            Effect(() =>
            {
                _ = content.BoundsIn(content);
                if (edit.WantsFocus && content.IsInWindow())
                {
                    using (UntrackScope())
                    {
                        if (!content.FocusFirst())
                        {
                            content.Focus();
                        }

                        var focused = content.FocusedInWindow();
                        edit.WantsFocus = !focused.IsAlive || !content.Contains(focused);
                        if (!edit.WantsFocus && focused.IsTextEditor())
                        {
                            focused.Select(0, int.MaxValue);
                        }
                    }
                }
            });
            return content;
        }

        bool EditorKey(KeyDownEvent k)
        {
            if (_edit is not { } edit)
            {
                return false;
            }

            if (k.Key == Iodine.CSUI.Key.Enter && k.Modifiers == Modifiers.None)
            {
                if (!k.IsRepeat)
                {
                    Commit(edit, next: false);
                }

                return true;
            }

            if (k.Key == Iodine.CSUI.Key.Tab && (k.Modifiers & ~Modifiers.Shift) == 0)
            {
                GoOn(edit, k.Modifiers == Modifiers.None ? 1 : -1);
                return true;
            }

            return false;
        }

        /// <summary>Keeps what was entered and goes on to the next cell that can be edited, or the one before.</summary>
        void GoOn(Edit edit, int by)
        {
            var next = Next(edit, by);
            using (BatchScope())
            {
                if (!Commit(edit, next: next is not null) || _edit is not null || next is not { } cell)
                {
                    return;
                }

                if (CanEdit(cell.Key, cell.Column))
                {
                    Open(cell.Key, cell.Column, fromCell: true);
                }
                else
                {
                    _table.FocusCell(edit.Key, edit.Column);
                }
            }
        }

        TableCell<TKey>? Next(Edit edit, int by)
        {
            var rows = _table.Rows;
            FindColumns(edit.Key);
            int at = _columns.IndexOf(edit.Column);
            if (at < 0)
            {
                return null;
            }

            for (int row = rows.IndexOf(edit.Key), count = rows.Count; row >= 0 && row < count; row += by)
            {
                var key = rows.KeyAt(row);
                for (at += by; at >= 0 && at < _columns.Count; at += by)
                {
                    if (CanEdit(key, _columns[at]))
                    {
                        return new TableCell<TKey>(key, _columns[at]);
                    }
                }

                at = by > 0 ? -1 : _columns.Count;
            }

            return null;
        }

        /// <summary>Notes the columns a row shows that can be edited, in order.</summary>
        void FindColumns(TKey key)
        {
            _columns.Clear();
            var row = _table.List.RowOf(key);
            if (!row.IsAlive)
            {
                return;
            }

            for (var n = _table.NextCell(row, row); n.IsAlive; n = _table.NextCell(row, n))
            {
                if (_table._cells[n] is { } column && Columns.ContainsKey(column))
                {
                    _columns.Add(column);
                }
            }
        }

        /// <summary>The cell being edited, while a row shows it: read each time, as a virtual list's rows go from one item to another.</summary>
        Node CellNow()
        {
            if (Cell.Value is not { } cell)
            {
                return default;
            }

            var row = _table.List.CurrentRow;
            return row.IsAlive && _table.List.TryGetFocused(out var current) && Eq.Equals(current, cell.Key) ? _table.CellOf(row, cell.Column) : default;
        }

        /// <summary>
        /// Puts the editor over its cell, or away while the cell is out of sight, which ends the edit.
        /// </summary>
        /// <remarks>
        /// In a frame that scrolls the cell back, its row may be gone for a moment, or not laid out yet. So the cell is lost if it
        /// is still out of sight once the editor has been laid out where it was put away, which is elsewhere each time.
        /// </remarks>
        AnchorPlacement? Place(Node over)
        {
            if (!_popup.Open || _edit is not { } edit)
            {
                return _popup.Placement;
            }

            var cell = CellNow();
            var window = _table._root.WindowBounds().Window;
            if (!cell.IsAlive || !cell.IsShowing())
            {
                float away = Away - 4 * edit.Seen;
                bool lost = edit.Seen == 0 || _table.Rows.IndexOf(edit.Key) < 0 || Math.Abs(over.WindowBounds().Box.X - away) < 1;
                return AnchorPlacement.Initial(window) with { Position = new Point(away, away), AnchorHidden = lost };
            }

            edit.Seen++;

            var (at, size, editor) = (cell.WindowBounds().Box, over.BoundsIn(over), _holder.IsAlive ? _holder.BoundsIn(over) : default);
            float x = _table.List.Direction == TextDirection.RightToLeft ? at.Right - size.Width : at.X;
            float y = at.Y + at.Height / 2 - editor.Y - editor.Height / 2;
            return AnchorPlacement.Initial(window) with
            {
                Position = new Point(Math.Max(0, Math.Min(x, window.Width - size.Width)), Math.Max(0, Math.Min(y, window.Height - size.Height))),
            };
        }
    }
}
