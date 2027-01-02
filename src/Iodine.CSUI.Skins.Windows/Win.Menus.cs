using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Windows;

public static partial class Win
{
    /// <summary>Builds a button with an arrow that opens a menu of actions under it, as WinUI draws a drop-down button.</summary>
    /// <remarks>Make the items with <see cref="MenuFlyoutItem"/> and the other menu parts here, in the order they show.</remarks>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="title">The button's title.</param>
    /// <param name="menu">The menu the button opens, whose <see cref="HL.MenuBase{TKey}.OnAction"/> does what items say.</param>
    /// <param name="items">Builds the menu's items, each time it opens.</param>
    /// <param name="style">How the button is drawn.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>A node holding the button and its menu, to place where the button goes.</returns>
    public static Node DropDownButton<TKey>(string title, HL.Menu<TKey> menu, Func<Node[]> items, WinButtonStyle style = WinButtonStyle.Standard,
        Func<bool>? disabled = null)
        where TKey : notnull =>
        Div().FlexRow().Children(
            menu.Trigger(Filled(Face().Children(Text(title), Glyph(Glyphs.Down, 10)), style), disabled: disabled),
            menu.Popover(() => MenuSurface(items), new PositionerOptions { Side = Side.Bottom, Align = Alignment.Start, SideOffset = 4 }));

    /// <summary>Builds a drop-down button with a menu of the same items the menu bar takes.</summary>
    /// <remarks>
    /// The items show their keys and follow their state as those of <see cref="ContextMenu(Node, NativeMenu)"/> do. Their actions go
    /// from the button, which has focus once it is pressed. For the button's other options, give the button a menu over
    /// <see cref="NativeMenuItems"/> and build its items with <see cref="MenuFlyoutItems"/>.
    /// </remarks>
    /// <param name="title">The button's title.</param>
    /// <param name="menu">The menu. Its own title isn't shown.</param>
    /// <returns>A node holding the button and its menu, to place where the button goes.</returns>
    public static Node DropDownButton(string title, NativeMenu menu) => DropDownButton(title, new NativeMenuItems(menu));

    /// <summary>Builds a drop-down button with a menu made each time it opens.</summary>
    /// <remarks>
    /// The items show their keys and follow their state as those of <see cref="ContextMenu(Node, NativeMenu)"/> do. Their actions go
    /// from the button, which has focus once it is pressed. For the button's other options, give the button a menu over
    /// <see cref="NativeMenuItems"/> and build its items with <see cref="MenuFlyoutItems"/>.
    /// </remarks>
    /// <param name="title">The button's title.</param>
    /// <param name="menu">Makes the menu as it opens, or gives <see langword="null"/> for none now.</param>
    /// <returns>A node holding the button and its menu, to place where the button goes.</returns>
    public static Node DropDownButton(string title, Func<NativeMenu?> menu) => DropDownButton(title, new NativeMenuItems(menu));

    static Node DropDownButton(string title, NativeMenuItems items)
    {
        var menu = new HL.Menu<NativeMenuItem>(items);
        return DropDownButton(title, menu, () => RowsOf(menu, items));
    }

    /// <summary>Gives an area a context menu, as WinUI draws one: a menu at the pointer when the area is clicked with the secondary button.</summary>
    /// <remarks>
    /// On Windows it opens as the button comes up, and from the keyboard with Shift+F10 or the menu key. Make the items with
    /// <see cref="MenuFlyoutItem"/> and the other menu parts here.
    /// </remarks>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="area">The area the menu opens over.</param>
    /// <param name="menu">The menu, whose <see cref="HL.MenuBase{TKey}.OnAction"/> does what items say.</param>
    /// <param name="items">Builds the menu's items, each time it opens.</param>
    /// <returns><paramref name="area"/>, laid out as it was; the menu follows it.</returns>
    public static Node ContextMenu<TKey>(Node area, HL.ContextMenu<TKey> menu, Func<Node[]> items)
        where TKey : notnull =>
        menu.Trigger(area).FollowedBy(ContextPopover(menu, items));

    static Node ContextPopover<TKey>(HL.ContextMenu<TKey> menu, Func<Node[]> items)
        where TKey : notnull =>
        menu.Popover(() => MenuSurface(items));

    /// <summary>Gives an area a context menu of the same items the menu bar and a native context menu take.</summary>
    /// <remarks>
    /// <para>Each item shows the keys the window's keymap has for its action, and its label, its check mark and whether it is enabled follow the
    /// signals they read while the menu is open. Actions go from the area, or from what has focus if that is in it. The system draws
    /// the same menu with <see cref="NodeExtensions.NativeContextMenu(Node, NativeMenu)"/>.</para>
    /// <para>Symbols (<see cref="NativeMenuItem.Symbol"/>) aren't drawn.</para>
    /// </remarks>
    /// <param name="area">The area the menu opens over.</param>
    /// <param name="menu">The menu. Its title isn't shown.</param>
    /// <returns><paramref name="area"/>, laid out as it was; the menu follows it.</returns>
    public static Node ContextMenu(Node area, NativeMenu menu) => ContextMenu(area, new NativeMenuItems(menu));

    /// <summary>Gives an area a context menu made each time it opens.</summary>
    /// <remarks><inheritdoc cref="ContextMenu(Node, NativeMenu)" path="/remarks/node()"/></remarks>
    /// <param name="area">The area the menu opens over.</param>
    /// <param name="menu">Makes the menu as it opens, or gives <see langword="null"/> for none now. Its title isn't shown.</param>
    /// <returns><paramref name="area"/>, laid out as it was; the menu follows it.</returns>
    public static Node ContextMenu(Node area, Func<NativeMenu?> menu) => ContextMenu(area, new NativeMenuItems(menu));

    static Node ContextMenu(Node area, NativeMenuItems items)
    {
        var menu = new HL.ContextMenu<NativeMenuItem>(items);
        return ContextMenu(area, menu, () => RowsOf(menu, items));
    }

    /// <summary>Draws the native menu of a node in a window of the skin's, where the system has no such menus.</summary>
    static void DrawMenu(DrawnMenu asked)
    {
        var menu = new HL.ContextMenu<NativeMenuItem>(asked.Items);
        asked.Place(ContextPopover(menu, () => RowsOf(menu, asked.Items)));
        menu.ShowAt(asked.At, asked.Pointer);
    }

    /// <summary>Builds a menu item that does something when chosen, titled by its item's text in the menu's collection.</summary>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="menu">The menu the item is in.</param>
    /// <param name="key">The item's key.</param>
    /// <param name="shortcut">
    /// The keystroke shown at the item's end, in a keymap's syntax such as <c>secondary-shift-v</c>, written as Windows
    /// writes it (Ctrl+Shift+V); <see langword="null"/> for none. It is only shown: for keys bound to an action, use <see cref="ActionMenuFlyoutItem"/>.
    /// </param>
    /// <param name="icon">The icon before the title, drawn 16 pixels high; <see langword="null"/> for none.</param>
    /// <returns>The item's node.</returns>
    public static Node MenuFlyoutItem<TKey>(HL.MenuBase<TKey> menu, TKey key, string? shortcut = null, SvgDocument? icon = null)
        where TKey : notnull =>
        menu.Item(MenuRow(TitleOf(menu.Items, key), default, icon, Shortcut(menu, key, shortcut)), key);

    /// <summary>Builds a menu item that dispatches an action when chosen, and shows the keys that do the same.</summary>
    /// <remarks>
    /// The keys are those the window's keymap has for the action as the menu opens, so they are written once. The item is disabled while the
    /// action would find no handler. The action goes from the button that opens the menu, or from a context menu's area, or what has focus in
    /// it. In a bar's menu, it goes from what had focus before the bar.
    /// </remarks>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <typeparam name="TAction">The type of the action, by which its handler is found.</typeparam>
    /// <param name="menu">The menu the item is in.</param>
    /// <param name="key">The item's key, whose text in the menu's collection is the item's title.</param>
    /// <param name="action">The action, equal to the one the keys are bound to.</param>
    /// <param name="icon">The icon before the title, drawn 16 pixels high; <see langword="null"/> for none.</param>
    /// <returns>The item's node.</returns>
    public static Node ActionMenuFlyoutItem<TKey, TAction>(HL.MenuBase<TKey> menu, TKey key, TAction action, SvgDocument? icon = null)
        where TKey : notnull
        where TAction : class =>
        menu.ActionItem(MenuRow(TitleOf(menu.Items, key), default, icon, Shortcut(menu, key, menu.BindingFor(action)?.Keystrokes)), key, action);

    /// <summary>Builds a menu item that is checked or not, with a check mark while it is; choosing it turns it over.</summary>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="menu">The menu the item is in.</param>
    /// <param name="key">The item's key.</param>
    /// <param name="isChecked">The signal that holds whether the item is checked.</param>
    /// <param name="shortcut">The keystroke shown at the item's end, in a keymap's syntax; <see langword="null"/> for none.</param>
    /// <param name="icon">The icon before the title, drawn 16 pixels high; <see langword="null"/> for none.</param>
    /// <returns>The item's node.</returns>
    public static Node ToggleMenuFlyoutItem<TKey>(HL.MenuBase<TKey> menu, TKey key, Signal<bool> isChecked, string? shortcut = null, SvgDocument? icon = null)
        where TKey : notnull =>
        menu.CheckboxItem(MenuRow(TitleOf(menu.Items, key), menu.Indicator(Div(), () => isChecked.Value, static () => Glyph(Glyphs.Check)), icon,
            Shortcut(menu, key, shortcut)), key, isChecked, closeOnClick: true);

    /// <summary>Builds one item of a group of which one is chosen, with a dot on the chosen one.</summary>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <typeparam name="T">The type of the group's values.</typeparam>
    /// <param name="menu">The menu the item is in.</param>
    /// <param name="group">The group, made with the menu's <see cref="HL.MenuBase{TKey}.RadioGroup{T}"/>; give its root the node holding its items.</param>
    /// <param name="key">The item's key.</param>
    /// <param name="value">The value choosing the item gives the group.</param>
    /// <param name="shortcut">The keystroke shown at the item's end, in a keymap's syntax; <see langword="null"/> for none.</param>
    /// <param name="icon">The icon before the title, drawn 16 pixels high; <see langword="null"/> for none.</param>
    /// <returns>The item's node.</returns>
    public static Node RadioMenuFlyoutItem<TKey, T>(HL.MenuBase<TKey> menu, HL.MenuRadioGroup<TKey, T> group, TKey key, T value, string? shortcut = null,
        SvgDocument? icon = null)
        where TKey : notnull =>
        group.Item(MenuRow(TitleOf(menu.Items, key), menu.Indicator(Div(), () => group.IsChosen(value), static () => Glyph(Glyphs.Dot)), icon,
            Shortcut(menu, key, shortcut)), key, value, closeOnClick: true);

    /// <summary>Builds a menu item that opens a submenu beside it, with an arrow at its end.</summary>
    /// <remarks>The submenu opens as the pointer rests on the item, and with the right arrow; the left arrow or Escape closes it.</remarks>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="menu">The menu the item is in.</param>
    /// <param name="key">The item's key, in <paramref name="menu"/>'s collection.</param>
    /// <param name="submenu">The submenu, made with <see cref="HL.Menu.Parent"/> set to <paramref name="menu"/>.</param>
    /// <param name="items">Builds the submenu's items, each time it opens.</param>
    /// <param name="icon">The icon before the title, drawn 16 pixels high; <see langword="null"/> for none.</param>
    /// <returns>A node holding the item and its submenu.</returns>
    public static Node MenuFlyoutSubItem<TKey>(HL.MenuBase<TKey> menu, TKey key, HL.Menu<TKey> submenu, Func<Node[]> items, SvgDocument? icon = null)
        where TKey : notnull =>
        Div().FlexCol().Children(
            submenu.Trigger(menu.Item(MenuRow(TitleOf(menu.Items, key), default, icon,
                Glyph(Glyphs.Right).TextColor(static t => t.TextMuted).Transform(Transform.Rotate(Mirrored ? 180 : 0))), key)
                .When(NodeStates.Open, static s => s.Bg(WinColors.Hovered))),
            submenu.Popover(() => MenuSurface(items), new PositionerOptions { SideOffset = 1, AlignOffset = -5 }));

    /// <summary>Builds a line between a menu's items, as WinUI draws a separator.</summary>
    /// <param name="menu">The menu the line is in.</param>
    /// <returns>The line's node.</returns>
    public static Node MenuFlyoutSeparator(HL.Menu menu) =>
        menu.Separator(Div().Py(1).Child(Div().H(1).Bg(WinColors.Divider)));

    /// <summary>Builds the items of a menu over <see cref="NativeMenuItems"/>, with their lines, keys, check marks and submenus.</summary>
    /// <remarks>
    /// <para>It is for what opens a menu and takes its items, so that they can be those of a <see cref="NativeMenu"/>:</para>
    /// <code>
    /// var menu = new Menu&lt;NativeMenuItem&gt;(new NativeMenuItems(actions));
    /// Win.DropDownButton("Actions", menu, () =&gt; Win.MenuFlyoutItems(menu), WinButtonStyle.Accent)
    /// </code>
    /// <para>Symbols (<see cref="NativeMenuItem.Symbol"/>) aren't drawn.</para>
    /// </remarks>
    /// <param name="menu">The menu.</param>
    /// <returns>The items' nodes, which follow the items if the menu opens again before it has closed.</returns>
    /// <exception cref="ArgumentException"><paramref name="menu"/> is not over <see cref="NativeMenuItems"/>.</exception>
    public static Node[] MenuFlyoutItems(HL.MenuBase<NativeMenuItem> menu) => menu.Items is NativeMenuItems items ? RowsOf(menu, items)
        : throw new ArgumentException("Iodine: Win.MenuFlyoutItems shows the items of a menu made over NativeMenuItems.", nameof(menu));

    static Node[] RowsOf(HL.MenuBase<NativeMenuItem> menu, NativeMenuItems items) =>
        [Div().FlexCol().Show(() => items.Items, _ => InLine(Div().FlexCol(), () => Rows(menu, items)))];

    static Node[] Rows(HL.MenuBase<NativeMenuItem> menu, NativeMenuItems items)
    {
        var rows = new List<Node>(items.Count + 4);
        for (int i = 0; i < items.Count; i++)
        {
            if (items.HasLineBefore(i))
            {
                rows.Add(MenuFlyoutSeparator(menu));
            }

            rows.Add(RowOf(menu, items, i));
        }

        return [.. rows];
    }

    static Node RowOf(HL.MenuBase<NativeMenuItem> menu, NativeMenuItems items, int index)
    {
        var item = items.KeyAt(index);
        if (items.SubmenuAt(index) is { } inner)
        {
            var submenu = new HL.Menu<NativeMenuItem>(inner) { Parent = menu };
            return MenuFlyoutSubItem(menu, item, submenu, () => RowsOf(submenu, inner));
        }

        var mark = items.IsCheckable(index)
            ? menu.Indicator(Div(), () => items.IndexOf(item) is >= 0 and var at && items.IsChecked(at), static () => Glyph(Glyphs.Check))
            : default;
        return menu.Item(MenuRow(TitleOf(items, item), mark, null, Shortcut(menu, item, items.KeysAt(index))), item);
    }

    /// <summary>Builds a bar of the same menus a window's native bar takes, drawn in the window.</summary>
    /// <remarks>
    /// The items show their keys and follow their state as those of <see cref="ContextMenu(Node, NativeMenu)"/> do. Their actions go from what
    /// had focus before the bar.
    /// </remarks>
    /// <param name="menus">The menus, from left to right.</param>
    /// <returns>The bar's node.</returns>
    public static Node MenuBar(NativeMenuBar menus)
    {
        var bar = new HL.Menubar();
        var items = new Node[menus.Menus.Count];
        for (int i = 0; i < items.Length; i++)
        {
            items[i] = MenuBarItem(bar, menus.Menus[i]);
        }

        return MenuBar(bar, items);
    }

    /// <summary>Builds an item of a menu bar with a menu of the same items a native one takes.</summary>
    /// <remarks><inheritdoc cref="MenuBar(NativeMenuBar)" path="/remarks/node()"/></remarks>
    /// <param name="bar">The bar the item is in.</param>
    /// <param name="menu">The menu, whose title is the item's.</param>
    /// <returns>A node holding the item and its menu.</returns>
    public static Node MenuBarItem(HL.Menubar bar, NativeMenu menu)
    {
        var items = new NativeMenuItems(menu);
        var opened = new HL.Menu<NativeMenuItem>(items) { Bar = bar };
        return MenuBarItem(opened, menu.Title, () => RowsOf(opened, items));
    }

    /// <summary>The rows of the menu being built, so that all of them leave room for the marks and icons some have, as WinUI's menus do.</summary>
    sealed class MenuRows
    {
        public readonly List<Node> Titles = [];
        public bool Marks, Icons;
    }

    [ThreadStatic]
    static MenuRows? s_rows;

    static Node MenuSurface(Func<Node[]> items) => InLine(PopupSurface().Py(2).MinW(96).MaxW(456), items);

    /// <summary>Puts a menu's rows in a node with their titles in one line.</summary>
    static Node InLine(Node holder, Func<Node[]> items)
    {
        var outer = s_rows;
        var rows = s_rows = new MenuRows();
        try
        {
            holder.Children(items());
            float lead = (rows.Marks ? 28 : 0) + (rows.Icons ? 28 : 0);
            if (lead > 0)
            {
                foreach (var title in rows.Titles)
                {
                    title.Ps(lead);
                }
            }

            return holder;
        }
        finally
        {
            s_rows = outer;
        }
    }

    static Node MenuRow(Node title, Node mark, SvgDocument? icon, Node trailing)
    {
        var row = Lit(Div().FlexRow().ItemsCenter().Gap(24).MinH(28).Mx(4).My(2).Px(11).Py(4).Rounded(4).HitOutset(4, 2));
        if (mark.IsAlive)
        {
            row.Child(mark.Absolute().Start(11).Top(0).Bottom(0).W(12).FlexRow().ItemsCenter());
        }

        if (icon is not null)
        {
            row.Child(Div().Absolute().Start(mark.IsAlive ? 39 : 11).Top(0).Bottom(0).FlexRow().ItemsCenter().Child(Glyph(icon, 16)));
        }

        var words = Div().FlexGrow().Child(title.NoWrap());
        row.Child(words);
        if (s_rows is { } rows)
        {
            rows.Titles.Add(words);
            rows.Marks |= mark.IsAlive;
            rows.Icons |= icon is not null;
        }

        if (trailing.IsAlive)
        {
            row.Child(trailing);
        }

        return row;
    }

    /// <summary>The look of a menu's or a drop-down list's row: lit while the pointer or the keys are on it.</summary>
    static Node Lit(Node row) =>
        row.FocusRing(false)
            .When(NodeStates.Highlighted, static s => s.Bg(WinColors.Highlight).TextColor(WinColors.SelectedText))
            .When(NodeStates.Highlighted | NodeStates.Active, static s => s.Bg(WinColors.Pressed).TextColor(static t => t.TextMuted))
            .When(NodeStates.Disabled, static s => s.Bg(Rgba.Transparent).TextColor(static t => t.TextDisabled));

    static Node TitleOf<TKey>(IKeyedCollection<TKey> items, TKey key)
        where TKey : notnull =>
        Text(() =>
        {
            int i = items.IndexOf(key);
            return i < 0 ? "" : items.TextAt(i) ?? "";
        });

    [ThreadStatic]
    static Dictionary<string, string>? s_shortcuts;

    static Node Shortcut<TKey>(HL.MenuBase<TKey> menu, TKey key, string? keys)
        where TKey : notnull
    {
        if (keys is null)
        {
            return default;
        }

        var shortcuts = s_shortcuts ??= new(StringComparer.Ordinal);
        if (!shortcuts.TryGetValue(keys, out string? label))
        {
            label = KeysOf(Keystroke.Parse(keys));
            shortcuts.Add(keys, label);
        }

        return KeysText(menu, key, label);
    }

    static Node Shortcut<TKey>(HL.MenuBase<TKey> menu, TKey key, IReadOnlyList<Keystroke>? keys)
        where TKey : notnull =>
        keys is { Count: > 0 } ? KeysText(menu, key, KeysOf(keys)) : default;

    static Node KeysText<TKey>(HL.MenuBase<TKey> menu, TKey key, string label)
        where TKey : notnull =>
        Text(label).TextSize(12).NoWrap().AccessibilityHidden()
            .TextColor(t => menu.IsItemDisabled(key) ? t.TextDisabled : t.TextMuted);

    /// <summary>The keys a binding has, as Windows writes them: one keystroke after another where it takes several.</summary>
    static string KeysOf(IReadOnlyList<Keystroke> strokes)
    {
        string keys = KeysOf(strokes[0]);
        for (int i = 1; i < strokes.Count; i++)
        {
            keys = string.Concat(keys, " ", KeysOf(strokes[i]));
        }

        return keys;
    }

    static string KeysOf(Keystroke stroke)
    {
        var m = stroke.Modifiers;
        return ((m & Modifiers.Super) != 0 ? ModifierKeys.Primary == Modifiers.Super ? "Cmd+" : "Win+" : "") + ((m & Modifiers.Control) != 0 ? "Ctrl+" : "")
            + ((m & Modifiers.Alt) != 0 ? "Alt+" : "") + ((m & Modifiers.Shift) != 0 ? "Shift+" : "") + KeyLabel(stroke.Key);
    }

    static string KeyLabel(Key k) => k switch
    {
        >= Key.A and <= Key.Z => ((char)('A' + (k - Key.A))).ToString(),
        >= Key.D0 and <= Key.D9 => ((char)('0' + (k - Key.D0))).ToString(),
        >= Key.F1 and <= Key.F12 => "F" + (k - Key.F1 + 1),
        Key.Escape => "Esc",
        Key.Delete => "Del",
        Key.PageUp => "PgUp",
        Key.PageDown => "PgDn",
        Key.Minus => "-",
        Key.Equal => "=",
        Key.Comma => ",",
        Key.Period => ".",
        Key.Slash => "/",
        Key.Semicolon => ";",
        Key.Apostrophe => "'",
        Key.LeftBracket => "[",
        Key.RightBracket => "]",
        Key.Backslash => "\\",
        Key.Grave => "`",
        _ => k.ToString(),
    };
}
