using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Mac;

public static partial class Mac
{
    /// <summary>Builds a pull-down button: a button with a fixed title that opens a menu of actions under it, as AppKit draws one.</summary>
    /// <remarks>
    /// The button opens the menu as it is pressed; held, the pointer can be let go over an item to choose it in one
    /// gesture. Make the items with <see cref="MenuItem"/> and the other menu parts here, in the order they show.
    /// </remarks>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="title">The button's title.</param>
    /// <param name="menu">The menu the button opens, whose <see cref="HL.MenuBase{TKey}.OnAction"/> does what items say.</param>
    /// <param name="items">Builds the menu's items, each time it opens.</param>
    /// <param name="size">The button's size.</param>
    /// <param name="bordered">Whether the button draws its bezel; a borderless one shows only its title and arrow.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>A node holding the button and its menu, to place where the button goes.</returns>
    public static Node PullDownButton<TKey>(string title, HL.Menu<TKey> menu, Func<Node[]> items, MacControlSize size = MacControlSize.Regular,
        bool bordered = true, Func<bool>? disabled = null)
        where TKey : notnull
    {
        var trigger = Bezel(Text(title), Glyphs.Down, size, bordered);
        return Div().FlexRow().Children(
            menu.Trigger(trigger, disabled: disabled),
            menu.Popover(() => MenuSurface(trigger).Children(items()),
                new PositionerOptions { Side = Side.Bottom, Align = Alignment.Start, SideOffset = 4 }));
    }

    /// <summary>Gives an area a context menu, as AppKit draws one: a menu at the pointer when the area is pressed with the secondary button.</summary>
    /// <remarks>
    /// It opens as the button goes down, so letting it go over an item chooses it, and from the keyboard with Shift+F10
    /// or the menu key. Make the items with <see cref="MenuItem"/> and the other menu parts here.
    /// </remarks>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="area">The area the menu opens over.</param>
    /// <param name="menu">The menu, whose <see cref="HL.MenuBase{TKey}.OnAction"/> does what items say.</param>
    /// <param name="items">Builds the menu's items, each time it opens.</param>
    /// <returns>A node holding the area and its menu, to place where the area goes.</returns>
    public static Node ContextMenu<TKey>(Node area, HL.ContextMenu<TKey> menu, Func<Node[]> items)
        where TKey : notnull =>
        Div().FlexCol().Children(menu.Trigger(area), menu.Popover(() => MenuSurface(default).Children(items())));

    /// <summary>Builds a menu item that does something when chosen, titled by its item's text in the menu's collection.</summary>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="menu">The menu the item is in.</param>
    /// <param name="key">The item's key.</param>
    /// <param name="shortcut">
    /// The keystroke shown at the item's end, in a keymap's syntax such as <c>secondary-shift-v</c>, drawn as AppKit
    /// draws it (⇧⌘V); <see langword="null"/> for none. It is only shown: bind the keys in the window's keymap.
    /// </param>
    /// <returns>The item's node.</returns>
    public static Node MenuItem<TKey>(HL.MenuBase<TKey> menu, TKey key, string? shortcut = null)
        where TKey : notnull =>
        menu.Item(MenuRow(TitleOf(menu.Items, key), default, shortcut is null ? default : Shortcut(shortcut)), key);

    /// <summary>Builds a menu item that is checked or not, with AppKit's check mark while it is; choosing it turns it over.</summary>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="menu">The menu the item is in.</param>
    /// <param name="key">The item's key.</param>
    /// <param name="isChecked">The signal that holds whether the item is checked.</param>
    /// <param name="shortcut">The keystroke shown at the item's end, in a keymap's syntax; <see langword="null"/> for none.</param>
    /// <returns>The item's node.</returns>
    public static Node MenuCheckboxItem<TKey>(HL.MenuBase<TKey> menu, TKey key, Signal<bool> isChecked, string? shortcut = null)
        where TKey : notnull =>
        menu.CheckboxItem(MenuRow(TitleOf(menu.Items, key), menu.Indicator(Div(), () => isChecked.Value, CheckMark),
            shortcut is null ? default : Shortcut(shortcut)), key, isChecked, closeOnClick: true);

    /// <summary>Builds one item of a group of which one is chosen, with AppKit's check mark on the chosen one.</summary>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <typeparam name="T">The type of the group's values.</typeparam>
    /// <param name="menu">The menu the item is in.</param>
    /// <param name="group">The group, made with the menu's <see cref="HL.MenuBase{TKey}.RadioGroup{T}"/>; give its root the node holding its items.</param>
    /// <param name="key">The item's key.</param>
    /// <param name="value">The value choosing the item gives the group.</param>
    /// <param name="shortcut">The keystroke shown at the item's end, in a keymap's syntax; <see langword="null"/> for none.</param>
    /// <returns>The item's node.</returns>
    public static Node MenuRadioItem<TKey, T>(HL.MenuBase<TKey> menu, HL.MenuRadioGroup<TKey, T> group, TKey key, T value, string? shortcut = null)
        where TKey : notnull =>
        group.Item(MenuRow(TitleOf(menu.Items, key), menu.Indicator(Div(), () => group.IsChosen(value), CheckMark),
            shortcut is null ? default : Shortcut(shortcut)), key, value, closeOnClick: true);

    /// <summary>Builds a menu item that opens a submenu beside it, with AppKit's arrow at its end.</summary>
    /// <remarks>The submenu opens as the pointer rests on the item, and with the right arrow; the left arrow or Escape closes it.</remarks>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="menu">The menu the item is in.</param>
    /// <param name="key">The item's key, in <paramref name="menu"/>'s collection.</param>
    /// <param name="submenu">The submenu, made with <see cref="HL.Menu.Parent"/> set to <paramref name="menu"/>.</param>
    /// <param name="items">Builds the submenu's items, each time it opens.</param>
    /// <returns>A node holding the item and its submenu.</returns>
    public static Node Submenu<TKey>(HL.MenuBase<TKey> menu, TKey key, HL.Menu<TKey> submenu, Func<Node[]> items)
        where TKey : notnull =>
        Div().FlexCol().Children(
            submenu.Trigger(menu.Item(MenuRow(TitleOf(menu.Items, key), default, Svg(Glyphs.Right).Size(14).Transform(Transform.Rotate(Mirrored ? 180 : 0))), key)),
            submenu.Popover(() => MenuSurface(default).Children(items()), new PositionerOptions { SideOffset = 1, AlignOffset = -5 }));

    /// <summary>Builds a line between a menu's items, as AppKit draws a separator item.</summary>
    /// <param name="menu">The menu the line is in.</param>
    /// <returns>The line's node.</returns>
    public static Node MenuSeparator(HL.Menu menu) =>
        menu.Separator(Div().H(11).FlexRow().ItemsCenter().Ps(30).Pe(16).Child(Div().H(1).Flex1().Bg(MacColors.Separator)));

    /// <summary>Builds a section of a menu: a small heading over its items, as AppKit draws a section header.</summary>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="menu">The menu the section is in.</param>
    /// <param name="title">The heading, which names the section's group to assistive technology.</param>
    /// <param name="items">The section's items.</param>
    /// <returns>The section's node.</returns>
    public static Node MenuSection<TKey>(HL.MenuBase<TKey> menu, string title, params Node[] items)
        where TKey : notnull
    {
        var heading = menu.GroupLabel(Div().H(24).Ps(30).FlexRow().ItemsCenter()
            .Child(Text(title).TextSize(11).SemiBold().TextColor(MacColors.SecondaryLabel)));
        return menu.Group(Div().FlexCol().Child(heading).Children(items), heading);
    }

    static Node MenuSurface(Node trigger) => MenuSurface(Div(), trigger);

    static Node MenuSurface(Node on, Node trigger)
    {
        var surface = on.FlexCol().Py(5).MinW(120).Rounded(13).Bg(MacColors.Menu).Border(1).BorderColor(MacColors.MenuBorder)
            .FixedTextSize().TextSize(13).TextColor(static t => t.Text).Shadow(new BoxShadow(Rgba.Black.WithAlpha(0.25f), new Point(0, 8), 24, 0));
        if (trigger.IsAlive)
        {
            surface.MinW(() => Math.Max(120, trigger.BoundsIn().Width));
        }

        return surface;
    }

    static Node MenuRow(Node title, Node mark, Node trailing, float lead = 25)
    {
        var row = Div().FlexRow().ItemsCenter().Gap(20).H(24).Mx(5).Ps(lead).Pe(13).Rounded(8)
            .When(NodeStates.Highlighted, static s => s.Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent))
            .When(NodeStates.Disabled, static s => s.TextColor(MacColors.TertiaryLabel));
        if (mark.IsAlive)
        {
            row.Child(mark.Absolute().Start(5).Top(0).W(14).H(24).FlexRow().ItemsCenter());
        }

        row.Child(title.FlexGrow().NoWrap());
        if (trailing.IsAlive)
        {
            row.Child(trailing);
        }

        return row;
    }

    /// <summary>Whether what is being built reads from right to left, so that AppKit would draw it mirrored.</summary>
    static bool Mirrored => ReadingDirection.Value == TextDirection.RightToLeft;

    static Node CheckMark() => Svg(Glyphs.Check).Size(14);

    static Node TitleOf<TKey>(IKeyedCollection<TKey> items, TKey key)
        where TKey : notnull =>
        Text(() =>
        {
            int i = items.IndexOf(key);
            return i < 0 ? "" : items.TextAt(i) ?? "";
        });

    [ThreadStatic]
    static Dictionary<string, (string Modifiers, string Key)>? s_shortcuts;

    static Node Shortcut(string keys)
    {
        var shortcuts = s_shortcuts ??= new(StringComparer.Ordinal);
        if (!shortcuts.TryGetValue(keys, out var labels))
        {
            var stroke = Keystroke.Parse(keys);
            var m = stroke.Modifiers;
            labels = (((m & Modifiers.Control) != 0 ? "⌃" : "") + ((m & Modifiers.Alt) != 0 ? "⌥" : "")
                + ((m & Modifiers.Shift) != 0 ? "⇧" : "") + ((m & Modifiers.Super) != 0 ? "⌘" : ""), KeyLabel(stroke.Key));
            shortcuts.Add(keys, labels);
        }

        return Provide(ReadingDirection, TextDirection.LeftToRight, () =>
            Div().FlexRow().ItemsCenter().NoWrap().AccessibilityHidden().Children(Text(labels.Modifiers), Div().MinW(14).Pl(1).Child(Text(labels.Key))));
    }

    static string KeyLabel(Key k) => k switch
    {
        >= Key.A and <= Key.Z => ((char)('A' + (k - Key.A))).ToString(),
        >= Key.D0 and <= Key.D9 => ((char)('0' + (k - Key.D0))).ToString(),
        >= Key.F1 and <= Key.F12 => "F" + (k - Key.F1 + 1),
        Key.Enter => "↩",
        Key.Escape => "⎋",
        Key.Backspace => "⌫",
        Key.Delete => "⌦",
        Key.Tab => "⇥",
        Key.Space => "Space",
        Key.Home => "↖",
        Key.End => "↘",
        Key.PageUp => "⇞",
        Key.PageDown => "⇟",
        Key.Left => "←",
        Key.Right => "→",
        Key.Up => "↑",
        Key.Down => "↓",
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

    static Node Bezel(Node content, SvgDocument glyph, MacControlSize size, bool bordered)
    {
        var m = Metrics.Of(size);
        float f = m.FontSize / 13f;
        float arrow = 16 * f;
        if (!bordered)
        {
            return Div().FlexRow().ItemsCenter().Gap(1).H(m.FontSize + 3).FixedTextSize().TextSize(m.FontSize)
                .When(NodeStates.Disabled, static s => s.TextColor(MacColors.TertiaryLabel))
                .Children(content, Svg(glyph).Size(arrow * 0.8f).AccessibilityHidden());
        }

        bool large = size == MacControlSize.Large;
        float right = large ? 9 : 6 * f;
        float gap = (large ? 57 : 49 * f) - m.PaddingX - arrow - right;
        return Div().FlexRow().ItemsCenter().Gap(gap).H(m.Height).Ps(m.PaddingX).Pe(right).Rounded(m.Radius).FixedTextSize().TextSize(m.FontSize)
            .Bg(MacColors.SecondaryFill).Active(static s => s.Bg(MacColors.Pressed))
            .When(NodeStates.Disabled, static s => s.Bg(MacColors.QuaternaryFill).TextColor(MacColors.TertiaryLabel))
            .Children(content, Svg(glyph).Size(arrow).AccessibilityHidden());
    }
}
