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
    /// </summary>
    void HoldMenu(Node row) => row.NativeContextMenu(_extras!.Opens ??= MenuOfHandled);

    /// <summary>What asks for a menu now: the key pressed last, or the pointer where nothing was typed since it pressed.</summary>
    PointerKind AskedBy => _root.IsAlive && _root.Store.FindWindow(_root.Id)!.KeyCameLast ? PointerKind.Keyboard : _pressedBy;

    /// <summary>The row of the focused item, where the list has the keyboard.</summary>
    RowEntry? RowWithFocus() =>
        FocusedPart(out var focused, out _) != RowPart.Apart && (UsesVirtualFocus || focused.IsAlive && _root.Contains(focused))
            && TryGetEntry(CurrentRow, out var row) ? row : null;

    /// <summary>The row under a press or its release, also where that is on a control in the row.</summary>
    RowEntry? RowUnderPress() =>
        _root.IsAlive && PartOf(_root.Store.PressTargetIn(_root.Id), out var row) != RowPart.Apart ? row : null;

    void PressedForMenu(MouseDownEvent e)
    {
        if (RowUnderPress() is not { } row)
        {
            return;
        }

        HoldMenu(row.Node);
        if (PressedRow(out bool _) == row && !_root.Store.FindWindow(_root.Id)!.SystemAsksForMenus)
        {
            SelectForMenu(row, e.Pointer, e.Modifiers);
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

        using (Reactive.UntrackScope())
        {
            return _root.Store.FindWindow(_root.Id)!.SystemAsksForMenus || SelectForMenu(row, AskedBy, Modifiers.None) ? menu(row.Key) : null;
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
        && w.Show(host, menu, new Point(menu.Region.X, menu.Region.Y + menu.Region.Height)), false);
}
