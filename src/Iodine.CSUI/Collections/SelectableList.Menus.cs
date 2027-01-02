namespace Iodine.CSUI;

public sealed partial class SelectableList<TKey>
{
    /// <summary>
    /// Selects the row that a context menu is about to open for, unless it is selected, and gives it focus, as a secondary press
    /// does in the lists of macOS, Windows and GNOME.
    /// </summary>
    /// <param name="key">The key of the row's item, to make the menu for. <see cref="CurrentRow"/> is its row.</param>
    /// <returns><see langword="true"/> if a menu is to open; <see langword="false"/> if no row was pressed or has focus, its
    /// item is disabled, or <see cref="SelectionModel{TKey}.OnChange"/> refused to select it.</returns>
    /// <remarks>
    /// <para>It is for a menu that the app or a skin draws over the whole list: call it as the menu opens, before building its
    /// items, while the press, its release or the key that opens it is being handled.</para>
    /// <para>After a press it is for the row under the pointer, also where that is on a control in the row: the control has no
    /// menu of its own. After a key it is for the item that has focus. A list with a <see cref="RowMenu"/> does this by
    /// itself.</para>
    /// </remarks>
    public bool TrySelectForMenu(out TKey key)
    {
        using (Reactive.UntrackScope())
        {
            var by = AskedBy;
            var row = by == PointerKind.Keyboard ? RowWithFocus() : RowUnderPress();
            if (row is { } entry && SelectForMenu(entry, by, Modifiers.None))
            {
                key = entry.Key;
                return true;
            }
        }

        key = default!;
        return false;
    }

    /// <summary>What a secondary press does to the row under it, or the menu key to the one that has focus. Returns whether its menu is to open.</summary>
    bool SelectForMenu(RowEntry row, PointerKind by, Modifiers modifiers)
    {
        var key = row.Key;
        int i = Collection.IndexOf(key);
        if (i < 0 || Collection.IsDisabled(i))
        {
            return false;
        }

        using var _ = Reactive.BatchScope();
        if (row.Node.FocusedInWindow() is { IsAlive: true } held && row.Node.Contains(held))
        {
            MakeCurrent(key, i, reveal: false, focusRow: false);
        }
        else
        {
            GiveFocus(key, i, reveal: false);
        }

        if (Selection.Mode == SelectionMode.None || OnChoose is not null || Selection.Keys.HoldsUntracked(key))
        {
            return true;
        }

        var details = new ChangeDetails(ChangeReason.TriggerPress, by, modifiers, row.Node);
        return Selection.Replace(key, ref details);
    }

    /// <summary>Whether a menu may be asked for before the list has heard a press for it, as iOS does, so that each row has to hold its menu from the start.</summary>
    static bool MenusUnasked => OperatingSystem.IsIOS() || PlatformConventions.Current.Platform == PlatformKind.IOS;

    /// <summary>
    /// Gives a row the function that the window asks for its menu: the same for every row, as it finds the row by what is asked.
    /// A row is given it when a menu is first to open there, as a node that holds a menu costs the window a record of its input.
    /// One with a menu of its own keeps that.
    /// </summary>
    void HoldMenu(Node row)
    {
        if (row.Store.MenuOf(row.Id) is null)
        {
            row.NativeContextMenu(_extras!.Opens ??= MenuOfHandled);
        }
    }

    /// <summary>What asks for a menu now: the key pressed last, or the pointer where nothing was typed since it pressed.</summary>
    PointerKind AskedBy => _root.IsAlive && _root.Store.FindWindow(_root.Id)!.KeyCameLast ? PointerKind.Keyboard : _pressedBy;

    /// <summary>The row of the focused item, where the list has the keyboard.</summary>
    RowEntry? RowWithFocus() => KeysAreForRow(out _) && TryGetEntry(CurrentRow, out var row) ? row : null;

    /// <summary>
    /// Whether the key for menus is for the current item: focus is on a row, in one or on the list itself, or is elsewhere and the
    /// list lends it its highlight. In the list but outside its rows, as on a header, it is for what has focus.
    /// </summary>
    bool KeysAreForRow(out Node focused)
    {
        if (FocusedPart(out focused, out var row) == RowPart.Apart)
        {
            return false;
        }

        return focused.IsAlive && _root.Contains(focused)
            ? row is not null || focused == _root || focused == _control || _entries.ContainsKey(focused)
            : UsesVirtualFocus;
    }

    /// <summary>The row under a press or its release, also where that is on a control in the row.</summary>
    RowEntry? RowUnderPress() =>
        _root.IsAlive && PartOf(_root.Store.PressTargetIn(_root.Id), out var row) != RowPart.Apart ? row : null;

    void PressedForMenu(MouseDownEvent e)
    {
        var x = _extras!;
        x.HasRefused = false;
        if (RowUnderPress() is not { } row)
        {
            return;
        }

        HoldMenu(row.Node);
        if (PressedRow(out bool _) == row && !_root.Store.FindWindow(_root.Id)!.SystemAsksForMenus)
        {
            x.Refused = row.Key;
            x.HasRefused = !SelectForMenu(row, e.Pointer, e.Modifiers);
        }
    }

    /// <summary>Where a menu opens as the button comes up, it is that of the row under the pointer then.</summary>
    void ReleasedForMenu()
    {
        if (RowUnderPress() is { } row)
        {
            HoldMenu(row.Node);
        }
    }

    /// <summary>The menu of the row that the window, or the system, asks for one.</summary>
    NativeMenu? MenuOfHandled()
    {
        if (HandledRow() is not { } row || RowMenu is not { } menu)
        {
            return null;
        }

        var x = _extras!;
        x.Opened = null;
        using (Reactive.UntrackScope())
        {
            var key = row.Key;
            var by = AskedBy;
            bool refused = x.HasRefused && by != PointerKind.Keyboard && Eq.Equals(x.Refused, key);
            x.HasRefused = false;
            if (!_root.Store.FindWindow(_root.Id)!.SystemAsksForMenus && (refused || !SelectForMenu(row, by, Modifiers.None)))
            {
                return null;
            }

            x.Opened = new Item(this, key);
            return menu(key);
        }
    }

    ItemInList? IRowMenus.Opened => _extras?.Opened;

    void IRowMenus.HoldPressed()
    {
        if (RowMenu is not null)
        {
            ReleasedForMenu();
        }
    }

    bool IRowMenus.TakesMenuKey => RowMenu is not null && KeysAreForRow(out _) && FocusedIndex >= 0;

    void ReadyMenus()
    {
        var x = _extras!;
        x.Waits?.Dispose();
        x.Waits = UI.EveryFrame(_ => OpenOnceShown(x));
        x.Waits.Pause();
    }

    /// <summary>The key for menus: opens the one of the item that has focus. Where a node in its row has focus and the row is in view, the window does.</summary>
    bool OpensMenu()
    {
        if (!KeysAreForRow(out var focused) || FocusedIndex is var i && i < 0)
        {
            return false;
        }

        var x = _extras!;
        var window = _root.Store.FindWindow(_root.Id)!;
        var row = CurrentRow;
        if (row.IsAlive && window.Sees(row))
        {
            HoldMenu(row);
            return !row.Contains(focused) && window.ShowMenuOf(row);
        }

        MakeCurrent(_focused, i, reveal: true);
        x.Frames = 3;
        x.Waits!.Resume();
        return true;
    }

    /// <summary>The item was scrolled to, and the frame after that has its row: opens its menu, or gives up if it isn't there.</summary>
    void OpenOnceShown(Extras x)
    {
        var row = CurrentRow;
        var window = _root.IsAlive ? _root.Store.FindWindow(_root.Id) : null;
        bool shows = window is not null && row.IsAlive && window.Sees(row);
        if (shows || --x.Frames <= 0)
        {
            x.Waits!.Pause();
        }

        if (shows)
        {
            HoldMenu(row);
            window!.ShowMenuOf(row);
        }
    }

    ItemInList? IRowHolder.ItemAround(Node node, ItemInList? spare)
    {
        PartOf(node, out var row);
        if (row is null)
        {
            return null;
        }

        using (Reactive.UntrackScope())
        {
            return spare is Item item ? item.Be(this, row.Key) : new Item(this, row.Key);
        }
    }

    sealed class Item(SelectableList<TKey> list, TKey key) : ItemInList
    {
        SelectableList<TKey>? _list = list;
        TKey _key = key;

        public Item Be(SelectableList<TKey> list, TKey key)
        {
            (_list, _key) = (list, key);
            return this;
        }

        public override Node Now => _list is { _root.IsAlive: true } list && !HasGone
            ? list.RowOf(_key) is { IsAlive: true } row && list.Shows(row, _key) ? row : list._root
            : default;

        public override Node List => _list is { _root.IsAlive: true } list ? list._root : default;

        public override bool HasGone
        {
            get
            {
                using (Reactive.UntrackScope())
                {
                    return _list is { _root.IsAlive: true } list && list.Collection.IndexOf(_key) < 0;
                }
            }
        }

        public override bool Shows(Node node)
        {
            if (!node.IsAlive || _list is not { _root.IsAlive: true } list || HasGone)
            {
                return false;
            }

            list.PartOf(node, out var row);
            using (Reactive.UntrackScope())
            {
                return row is not null && Eq.Equals(row.Key, _key);
            }
        }

        public override void Forget() => (_list, _key) = (null, default!);
    }
}

/// <summary>A list that gives its rows the function for their menus.</summary>
internal interface IRowMenus
{
    /// <summary>What the menu made last belongs to.</summary>
    ItemInList? Opened { get; }

    /// <summary>Whether the key for menus opens the one of an item, where what has focus is in the list.</summary>
    bool TakesMenuKey { get; }

    /// <summary>Gives the row under the button's press or release its menu, for what hears that before the list does.</summary>
    void HoldPressed();
}

public sealed partial class SignalWindow
{
    /// <summary>Whether the system asks the window for a node's menu, and may without showing it.</summary>
    internal bool SystemAsksForMenus => _windowHost is { TakesHolds: true };

    /// <summary>Whether the last input was a key rather than a pointer's press.</summary>
    internal bool KeyCameLast => _focus.FromKeyboard;

    internal bool Sees(Node n) => Seen(n, out _, out _);

    /// <summary>Opens the menu of a node below it, as the key for menus does for the one that has focus.</summary>
    internal bool ShowMenuOf(Node n) => Answer(n, static (w, n) => w._windowHost is { TakesHolds: false } host
        && w._store.MenuOf(n.Id) is { } make && w.MenuOf(n, make) is { } menu
        && w.Show(host, menu, new Point(menu.Region.X, menu.Region.Y + menu.Region.Height), PointerKind.Keyboard), false);
}
