using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Linux;

public static partial class Adw
{
    /// <summary>Builds a button with an arrow that opens a menu of actions under it, as libadwaita draws a menu button.</summary>
    /// <remarks>Make the items with <see cref="MenuItem"/> and the other menu parts here, in the order they show.</remarks>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="title">The button's title.</param>
    /// <param name="menu">The menu the button opens, whose <see cref="HL.MenuBase{TKey}.OnAction"/> does what items say.</param>
    /// <param name="items">Builds the menu's items, each time it opens.</param>
    /// <param name="style">How the button is drawn.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>A node holding the button and its menu, to place where the button goes.</returns>
    public static Node MenuButton<TKey>(string title, HL.Menu<TKey> menu, Func<Node[]> items, AdwButtonStyle style = AdwButtonStyle.Standard,
        Func<bool>? disabled = null)
        where TKey : notnull =>
        Opens(Filled(Box().Gap(4).Px(8).Children(Text(title), Glyph(Glyphs.Down)), style), menu, items, disabled);

    /// <summary>Builds a button around any content, such as an icon alone, that opens a menu of actions under it, as GNOME's apps draw their main menu's.</summary>
    /// <remarks>Name it to assistive technology by <paramref name="label"/>. Make the items with <see cref="MenuItem"/> and the other menu parts here.</remarks>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="content">What the button shows.</param>
    /// <param name="label">What the button is called, for assistive technology.</param>
    /// <param name="menu">The menu the button opens, whose <see cref="HL.MenuBase{TKey}.OnAction"/> does what items say.</param>
    /// <param name="items">Builds the menu's items, each time it opens.</param>
    /// <returns>A node holding the button and its menu, to place where the button goes.</returns>
    public static Node MenuButton<TKey>(Node content, string label, HL.Menu<TKey> menu, Func<Node[]> items)
        where TKey : notnull =>
        Opens(Filled(Box().MinW(34).Px(4).Child(content), AdwButtonStyle.Flat).Label(label), menu, items, null);

    static Node Opens<TKey>(Node button, HL.Menu<TKey> menu, Func<Node[]> items, Func<bool>? disabled)
        where TKey : notnull =>
        Div().FlexRow().Children(
            menu.Trigger(button.When(NodeStates.Open, static s => s.Bg(AdwColors.Share30)), disabled: disabled),
            menu.Popover(() => MenuSurface(items, Outside(menu.Arrow(Arrow()), () => menu.Placement)), new PositionerOptions { Side = Side.Bottom, SideOffset = ArrowRoom }));

    /// <summary>Gives an area a context menu, as libadwaita draws one: a menu at the pointer when the area is clicked with the secondary button.</summary>
    /// <remarks>
    /// On Linux it opens as the button goes down, and from the keyboard with Shift+F10 or the menu key. Make the items with
    /// <see cref="MenuItem"/> and the other menu parts here.
    /// </remarks>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="area">The area the menu opens over.</param>
    /// <param name="menu">The menu, whose <see cref="HL.MenuBase{TKey}.OnAction"/> does what items say.</param>
    /// <param name="items">Builds the menu's items, each time it opens.</param>
    /// <returns>A node holding the area and its menu, to place where the area goes.</returns>
    public static Node ContextMenu<TKey>(Node area, HL.ContextMenu<TKey> menu, Func<Node[]> items)
        where TKey : notnull =>
        Div().FlexCol().Children(menu.Trigger(area), menu.Popover(() => MenuSurface(items)));

    /// <summary>Builds a menu item that does something when chosen, titled by its item's text in the menu's collection.</summary>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="menu">The menu the item is in.</param>
    /// <param name="key">The item's key.</param>
    /// <param name="shortcut">
    /// The keystroke shown at the item's end, in a keymap's syntax such as <c>secondary-shift-v</c>, written as GTK writes
    /// it (Shift+Ctrl+V); <see langword="null"/> for none. It is only shown: bind the keys in the window's keymap.
    /// </param>
    /// <param name="icon">The icon before the title, drawn 16 pixels high; <see langword="null"/> for none.</param>
    /// <returns>The item's node.</returns>
    public static Node MenuItem<TKey>(HL.MenuBase<TKey> menu, TKey key, string? shortcut = null, SvgDocument? icon = null)
        where TKey : notnull =>
        menu.Item(MenuRow(TitleOf(menu.Items, key), default, icon, Shortcut(shortcut)), key);

    /// <summary>Builds a menu item that is checked or not, with a check mark while it is; choosing it turns it over.</summary>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="menu">The menu the item is in.</param>
    /// <param name="key">The item's key.</param>
    /// <param name="isChecked">The signal that holds whether the item is checked.</param>
    /// <param name="shortcut">The keystroke shown at the item's end, in a keymap's syntax; <see langword="null"/> for none.</param>
    /// <param name="icon">The icon before the title, drawn 16 pixels high; <see langword="null"/> for none.</param>
    /// <returns>The item's node.</returns>
    public static Node MenuCheckItem<TKey>(HL.MenuBase<TKey> menu, TKey key, Signal<bool> isChecked, string? shortcut = null, SvgDocument? icon = null)
        where TKey : notnull =>
        menu.CheckboxItem(MenuRow(TitleOf(menu.Items, key), menu.Indicator(Div(), () => isChecked.Value, static () => Glyph(Glyphs.Check, 14)), icon,
            Shortcut(shortcut)), key, isChecked, closeOnClick: true);

    /// <summary>Builds one item of a group of which one is chosen, with a dot in the chosen one's ring.</summary>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <typeparam name="T">The type of the group's values.</typeparam>
    /// <param name="menu">The menu the item is in.</param>
    /// <param name="group">The group, made with the menu's <see cref="HL.MenuBase{TKey}.RadioGroup{T}"/>; give its root the node holding its items.</param>
    /// <param name="key">The item's key.</param>
    /// <param name="value">The value choosing the item gives the group.</param>
    /// <param name="shortcut">The keystroke shown at the item's end, in a keymap's syntax; <see langword="null"/> for none.</param>
    /// <param name="icon">The icon before the title, drawn 16 pixels high; <see langword="null"/> for none.</param>
    /// <returns>The item's node.</returns>
    public static Node MenuRadioItem<TKey, T>(HL.MenuBase<TKey> menu, HL.MenuRadioGroup<TKey, T> group, TKey key, T value, string? shortcut = null,
        SvgDocument? icon = null)
        where TKey : notnull =>
        group.Item(MenuRow(TitleOf(menu.Items, key), Div().Child(menu.Indicator(
                Div().Size(18).RoundedFull().Border(1).BorderColor(AdwColors.Dimmer).FlexRow().ItemsCenter().JustifyCenter(),
                () => group.IsChosen(value), static () => Glyph(Glyphs.Dot, 14))), icon,
            Shortcut(shortcut)), key, value, closeOnClick: true);

    /// <summary>Builds a menu item that opens a submenu beside it, with an arrow at its end.</summary>
    /// <remarks>The submenu opens as the pointer rests on the item, and with the right arrow; the left arrow or Escape closes it.</remarks>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="menu">The menu the item is in.</param>
    /// <param name="key">The item's key, in <paramref name="menu"/>'s collection.</param>
    /// <param name="submenu">The submenu, made with <see cref="HL.Menu.Parent"/> set to <paramref name="menu"/>.</param>
    /// <param name="items">Builds the submenu's items, each time it opens.</param>
    /// <param name="icon">The icon before the title, drawn 16 pixels high; <see langword="null"/> for none.</param>
    /// <returns>A node holding the item and its submenu.</returns>
    public static Node MenuSubmenu<TKey>(HL.MenuBase<TKey> menu, TKey key, HL.Menu<TKey> submenu, Func<Node[]> items, SvgDocument? icon = null)
        where TKey : notnull =>
        Div().FlexCol().Children(
            submenu.Trigger(menu.Item(MenuRow(TitleOf(menu.Items, key), default, icon,
                Glyph(Glyphs.Right).TextColor(AdwColors.Dimmer).Transform(Transform.Rotate(Mirrored ? 180 : 0))), key)
                .When(NodeStates.Open, static s => s.Bg(AdwColors.Highlight).TextColor(AdwColors.OnChosen))),
            submenu.Popover(() => MenuSurface(items), new PositionerOptions { SideOffset = 2, AlignOffset = -6 }));

    /// <summary>Builds a line between a menu's sections, as libadwaita draws one.</summary>
    /// <param name="menu">The menu the line is in.</param>
    /// <returns>The line's node.</returns>
    public static Node MenuSeparator(HL.Menu menu) =>
        menu.Separator(Div().Py(6).Child(Div().H(1).Bg(static t => t.Border)));

    /// <summary>Builds a bar of menus at the top of a window or a page, as libadwaita draws one: File, Edit, View.</summary>
    /// <remarks>
    /// The bar is one Tab stop; the arrow keys move along it, and while one of its menus is open the pointer and the arrows
    /// open the others. Make each with <see cref="MenuBarItem{TKey}"/>. GNOME's own apps have one menu button in place of a bar.
    /// </remarks>
    /// <param name="bar">The bar, which each of its menus names as its <see cref="HL.Menu.Bar"/>.</param>
    /// <param name="items">The bar's items, in order.</param>
    /// <returns>The bar's node.</returns>
    public static Node MenuBar(HL.Menubar bar, params ReadOnlySpan<Node> items) =>
        bar.Root(Div().FlexNone().FlexRow().ItemsCenter().BorderB(1).BorderColor(static t => t.Border).Children(items));

    /// <summary>Builds an item of a menu bar: a title that opens a menu under it.</summary>
    /// <remarks>Make the menu's items with <see cref="MenuItem"/> and the other menu parts here, in the order they show.</remarks>
    /// <typeparam name="TKey">The type of the menu's items' keys.</typeparam>
    /// <param name="menu">The menu, made with <see cref="HL.Menu.Bar"/> set to the bar.</param>
    /// <param name="title">The item's title.</param>
    /// <param name="items">Builds the menu's items, each time it opens.</param>
    /// <returns>A node holding the item and its menu.</returns>
    public static Node MenuBarItem<TKey>(HL.Menu<TKey> menu, string title, Func<Node[]> items)
        where TKey : notnull =>
        Div().FlexRow().Children(
            menu.Trigger(Dims(Div().FlexRow().ItemsCenter().MinH(28).Px(8).Py(4).Rounded(9)
                .Hover(static s => s.Bg(AdwColors.Share10))
                .When(NodeStates.Open, static s => s.Bg(AdwColors.Share10)).Child(Text(title)))),
            menu.Popover(() => MenuSurface(items), new PositionerOptions { Side = Side.Bottom, Align = Alignment.Start, SideOffset = 4 }));

    /// <summary>The rows of the menu being built, so that all of them leave room for the marks and icons some have, as GTK's menus do.</summary>
    sealed class MenuRows
    {
        public readonly List<Node> Titles = [];
        public bool Marks, Icons;
    }

    [ThreadStatic]
    static MenuRows? s_rows;

    static Node MenuSurface(Func<Node[]> items, Node arrow = default)
    {
        var outer = s_rows;
        var rows = s_rows = new MenuRows();
        try
        {
            var surface = PopupSurface();
            if (arrow.IsAlive)
            {
                surface.Child(arrow);
            }

            surface.P(6).MinW(120).Children(items());
            float lead = (rows.Marks ? MarkRoom : 0) + (rows.Icons ? IconRoom : 0);
            if (lead > 0)
            {
                foreach (var title in rows.Titles)
                {
                    title.Ps(lead);
                }
            }

            return surface;
        }
        finally
        {
            s_rows = outer;
        }
    }

    /// <summary>How far a menu's titles move in for a mark, and for an icon.</summary>
    const float MarkRoom = 24, IconRoom = 24;

    /// <summary>How far a popover with an arrow keeps from what it opens beside, which is the arrow's height.</summary>
    const float ArrowRoom = 12;

    /// <summary>A popover's arrow: a square with the arrow in its upper half, whose middle goes on the popover's edge.</summary>
    static Node Arrow() => Div().Size(2 * ArrowRoom).PointerPassThrough().Children(
        Glyph(Glyphs.Arrow, 2 * ArrowRoom).Absolute().Left(0).Top(0).TextColor(AdwColors.Popover),
        Glyph(Glyphs.ArrowEdge, 2 * ArrowRoom).Absolute().Left(0).Top(0).TextColor(AdwColors.PopoverEdge));

    /// <summary>Puts a popover's arrow across the edge facing the trigger, pointing at it; the popover places it along the edge.</summary>
    static Node Outside(Node arrow, Func<AnchorPlacement> placement) => arrow.Bind(placement, static (n, at) =>
    {
        var side = at.PhysicalSide;
        n.Bottom(side == Side.Top ? -ArrowRoom : float.NaN).Right(side == Side.Left ? -ArrowRoom : float.NaN);
        if (side == Side.Bottom)
        {
            n.Top(-ArrowRoom);
        }
        else if (side == Side.Right)
        {
            n.Left(-ArrowRoom);
        }

        n.Transform(Transform.Rotate(side switch { Side.Top => 180, Side.Left => 90, Side.Right => -90, _ => 0 }));
    });

    static Node PopupSurface() => PopupSurface(Div());

    static Node PopupSurface(Node on) =>
        on.FlexCol().Rounded(15).Bg(AdwColors.Popover).TextSize(TextSize).TextColor(static t => t.Text)
            .Bind(static () => AdwColors.PopoverEdge(Themes.Current), static (n, edge) => n.Shadow(
                new BoxShadow(edge, default, 0, 1),
                new BoxShadow(Rgba.Black.WithAlpha(0.09f), new Point(0, 1), 5, 1),
                new BoxShadow(Rgba.Black.WithAlpha(0.05f), new Point(0, 2), 14, 3)));

    static Node MenuRow(Node title, Node mark, SvgDocument? icon, Node trailing)
    {
        var row = Highlights(Div().FlexRow().ItemsCenter().Gap(12).MinH(32).Px(12).Rounded(9));
        if (mark.IsAlive)
        {
            row.Child(mark.Absolute().Start(10).Top(0).Bottom(0).W(18).FlexRow().ItemsCenter().JustifyCenter());
        }

        if (icon is not null)
        {
            row.Child(Div().Absolute().Start(12 + (mark.IsAlive ? MarkRoom : 0)).Top(0).Bottom(0).FlexRow().ItemsCenter().Child(Glyph(icon)));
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
    static Node Highlights(Node row) =>
        Dims(row.FocusRing(false)
            .When(NodeStates.Highlighted, static s => s.Bg(AdwColors.Highlight).TextColor(AdwColors.OnChosen))
            .When(NodeStates.Highlighted | NodeStates.Active, static s => s.Bg(AdwColors.HighlightActive)));

    static Node TitleOf<TKey>(IKeyedCollection<TKey> items, TKey key)
        where TKey : notnull =>
        Text(() =>
        {
            int i = items.IndexOf(key);
            return i < 0 ? "" : items.TextAt(i) ?? "";
        });

    [ThreadStatic]
    static Dictionary<string, string>? s_shortcuts;

    static Node Shortcut(string? keys)
    {
        if (keys is null)
        {
            return default;
        }

        var shortcuts = s_shortcuts ??= new(StringComparer.Ordinal);
        if (!shortcuts.TryGetValue(keys, out string? label))
        {
            var stroke = Keystroke.Parse(keys);
            var m = stroke.Modifiers;
            label = ((m & Modifiers.Shift) != 0 ? "Shift+" : "") + ((m & Modifiers.Control) != 0 ? "Ctrl+" : "") + ((m & Modifiers.Alt) != 0 ? "Alt+" : "")
                + ((m & Modifiers.Super) != 0 ? ModifierKeys.Primary == Modifiers.Super ? "Cmd+" : "Super+" : "") + KeyLabel(stroke.Key);
            shortcuts.Add(keys, label);
        }

        return Text(label).NoWrap().AccessibilityHidden().Opacity(static () => Preferences.IncreaseContrast ? 0.9f : 0.55f);
    }

    static string KeyLabel(Key k) => k switch
    {
        >= Key.A and <= Key.Z => ((char)('A' + (k - Key.A))).ToString(),
        >= Key.D0 and <= Key.D9 => ((char)('0' + (k - Key.D0))).ToString(),
        >= Key.F1 and <= Key.F12 => "F" + (k - Key.F1 + 1),
        Key.PageUp => "Page Up",
        Key.PageDown => "Page Down",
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
