namespace Iodine.CSUI;

public sealed partial class SelectableList<TKey>
{
    /// <summary>
    /// Selects the row that a context menu is about to open for, unless it is selected, and gives it focus, as a secondary press
    /// does in the lists of macOS, Windows and GNOME.
    /// </summary>
    /// <param name="by">What opens the menu: <see cref="PointerKind.Keyboard"/> for the item that has focus; anything else for
    /// the row pressed, while a node in or around the list hears the press or its release.</param>
    /// <param name="key">The key of the row's item, to make the menu for. <see cref="CurrentRow"/> is its row.</param>
    /// <returns><see langword="true"/> if a menu is to open; <see langword="false"/> if no row was pressed or has focus, its
    /// item is disabled, or <see cref="SelectionModel{TKey}.OnChange"/> refused to select it.</returns>
    /// <remarks>
    /// It is for a menu that the app or a skin draws over the whole list: call it as the menu opens, before building its items.
    /// A list with a <see cref="RowMenu"/> does this by itself. A press on a control in a row is for the row here: the
    /// control has no menu of its own.
    /// </remarks>
    public bool TrySelectForMenu(PointerKind by, out TKey key)
    {
        using (Reactive.UntrackScope())
        {
            var row = by == PointerKind.Keyboard ? CurrentRow : default;
            if (by != PointerKind.Keyboard && _root.IsAlive && PartOf(_root.Store.PressTargetIn(_root.Id), out var pressed) != RowPart.Apart && pressed is not null)
            {
                row = pressed.Node;
            }

            if (TryGetEntry(row, out var entry) && SelectForMenu(entry, by, Modifiers.None))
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

    void PressedForMenu(MouseDownEvent e)
    {
        _extras!.By = e.Pointer;
        if (PressedRow(out bool _) is { } row && !_root.Store.FindWindow(_root.Id)!.SystemAsksForMenus)
        {
            SelectForMenu(row, e.Pointer, e.Modifiers);
        }
    }

    /// <summary>The menu of the row that the window, or the system, asks for one.</summary>
    NativeMenu? MenuOfHandled()
    {
        if (HandledRow() is not { } row || RowMenu is not { } menu)
        {
            return null;
        }

        using (Reactive.UntrackScope())
        {
            return _root.Store.FindWindow(_root.Id)!.SystemAsksForMenus || SelectForMenu(row, _extras!.By, Modifiers.None) ? menu(row.Key) : null;
        }
    }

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
        if (FocusedPart(out var focused, out _) == RowPart.Apart || FocusedIndex is var i && i < 0)
        {
            return false;
        }

        var x = _extras!;
        x.By = PointerKind.Keyboard;
        var window = _root.Store.FindWindow(_root.Id)!;
        var row = CurrentRow;
        if (row.IsAlive && window.Sees(row))
        {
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
            window!.ShowMenuOf(row);
        }
    }
}

public sealed partial class SignalWindow
{
    /// <summary>Whether the system asks the window for a node's menu, and may without showing it.</summary>
    internal bool SystemAsksForMenus => _windowHost is { TakesHolds: true };

    internal bool Sees(Node n) => Seen(n, out _, out _);

    /// <summary>Opens the menu of a node below it, as the key for menus does for the one that has focus.</summary>
    internal bool ShowMenuOf(Node n) => Answer(n, static (w, n) => w._windowHost is { TakesHolds: false } host
        && w._store.MenuOf(n.Id) is { } make && w.MenuOf(n, make) is { } menu
        && w.Show(host, menu, new Point(menu.Region.X, menu.Region.Y + menu.Region.Height)), false);
}
