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

    /// <summary>Builds a pull-down button with a menu of the same items the menu bar takes.</summary>
    /// <remarks>
    /// The items show their keys and follow their state as those of <see cref="ContextMenu(Node, NativeMenu)"/> do. Their actions go
    /// from the button, which has focus once it is pressed. For the button's other options, give the button a menu over
    /// <see cref="NativeMenuItems"/> and build its items with <see cref="MenuItems"/>.
    /// </remarks>
    /// <param name="title">The button's title.</param>
    /// <param name="menu">The menu. Its own title isn't shown.</param>
    /// <returns>A node holding the button and its menu, to place where the button goes.</returns>
    public static Node PullDownButton(string title, NativeMenu menu) => PullDownButton(title, new NativeMenuItems(menu));

    /// <summary>Builds a pull-down button with a menu made each time it opens.</summary>
    /// <remarks>
    /// The items show their keys and follow their state as those of <see cref="ContextMenu(Node, NativeMenu)"/> do. Their actions go
    /// from the button, which has focus once it is pressed. For the button's other options, give the button a menu over
    /// <see cref="NativeMenuItems"/> and build its items with <see cref="MenuItems"/>.
    /// </remarks>
    /// <param name="title">The button's title.</param>
    /// <param name="menu">Makes the menu as it opens, or gives <see langword="null"/> for none now.</param>
    /// <returns>A node holding the button and its menu, to place where the button goes.</returns>
    public static Node PullDownButton(string title, Func<NativeMenu?> menu) => PullDownButton(title, new NativeMenuItems(menu));

    static Node PullDownButton(string title, NativeMenuItems items)
    {
        var menu = new HL.Menu<NativeMenuItem>(items);
        return PullDownButton(title, menu, () => RowsOf(menu, items));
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
    /// <returns><paramref name="area"/>, laid out as it was; the menu follows it.</returns>
    public static Node ContextMenu<TKey>(Node area, HL.ContextMenu<TKey> menu, Func<Node[]> items)
        where TKey : notnull =>
        menu.Trigger(area).FollowedBy(ContextPopover(menu, items));

    static Node ContextPopover<TKey>(HL.ContextMenu<TKey> menu, Func<Node[]> items)
        where TKey : notnull =>
        menu.Popover(() => MenuSurface(default).Children(items()));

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
    /// The keystroke shown at the item's end, in a keymap's syntax such as <c>secondary-shift-v</c>, drawn as AppKit
    /// draws it (⇧⌘V); <see langword="null"/> for none. It is only shown: for keys bound to an action, use <see cref="MenuActionItem"/>.
    /// </param>
    /// <returns>The item's node.</returns>
    public static Node MenuItem<TKey>(HL.MenuBase<TKey> menu, TKey key, string? shortcut = null)
        where TKey : notnull =>
        menu.Item(MenuRow(TitleOf(menu.Items, key), default, shortcut is null ? default : Shortcut(shortcut)), key);

    /// <summary>Builds a menu item that dispatches an action when chosen, and shows the keys that do the same.</summary>
    /// <remarks>
    /// The keys are those the window's keymap has for the action as the menu opens, so they are written once. The item is disabled while the
    /// action would find no handler. The action goes from the button that opens the menu, or from a context menu's area, or what has focus in
    /// it.
    /// </remarks>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <typeparam name="TAction">The type of the action, by which its handler is found.</typeparam>
    /// <param name="menu">The menu the item is in.</param>
    /// <param name="key">The item's key, whose text in the menu's collection is the item's title.</param>
    /// <param name="action">The action, equal to the one the keys are bound to.</param>
    /// <returns>The item's node.</returns>
    public static Node MenuActionItem<TKey, TAction>(HL.MenuBase<TKey> menu, TKey key, TAction action)
        where TKey : notnull
        where TAction : class =>
        menu.ActionItem(MenuRow(TitleOf(menu.Items, key), default, Shortcut(menu.BindingFor(action)?.Keystrokes)), key, action);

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

    /// <summary>Builds the items of a menu over <see cref="NativeMenuItems"/>, with their lines, keys, check marks and submenus.</summary>
    /// <remarks>
    /// <para>It is for what opens a menu and takes its items, so that they can be those of a <see cref="NativeMenu"/>:</para>
    /// <code>
    /// var menu = new Menu&lt;NativeMenuItem&gt;(new NativeMenuItems(actions));
    /// Mac.PullDownButton("Actions", menu, () =&gt; Mac.MenuItems(menu), MacControlSize.Small)
    /// </code>
    /// <para>Symbols (<see cref="NativeMenuItem.Symbol"/>) aren't drawn.</para>
    /// </remarks>
    /// <param name="menu">The menu.</param>
    /// <returns>The items' nodes, which follow the items if the menu opens again before it has closed.</returns>
    /// <exception cref="ArgumentException"><paramref name="menu"/> is not over <see cref="NativeMenuItems"/>.</exception>
    public static Node[] MenuItems(HL.MenuBase<NativeMenuItem> menu) => menu.Items is NativeMenuItems items ? RowsOf(menu, items)
        : throw new ArgumentException("Iodine: Mac.MenuItems shows the items of a menu made over NativeMenuItems.", nameof(menu));

    static Node[] RowsOf(HL.MenuBase<NativeMenuItem> menu, NativeMenuItems items) =>
        [Div().FlexCol().Show(() => items.Items, _ => Rows(menu, items))];

    static Node Rows(HL.MenuBase<NativeMenuItem> menu, NativeMenuItems items)
    {
        var rows = Div().FlexCol();
        for (int i = 0; i < items.Count; i++)
        {
            if (items.HasLineBefore(i))
            {
                rows.Child(MenuSeparator(menu));
            }

            rows.Child(RowOf(menu, items, i));
        }

        return rows;
    }

    static Node RowOf(HL.MenuBase<NativeMenuItem> menu, NativeMenuItems items, int index)
    {
        var item = items.KeyAt(index);
        if (items.SubmenuAt(index) is { } inner)
        {
            var submenu = new HL.Menu<NativeMenuItem>(inner) { Parent = menu };
            return Submenu(menu, item, submenu, () => RowsOf(submenu, inner));
        }

        var mark = items.IsCheckable(index) ? menu.Indicator(Div(), () => items.IndexOf(item) is >= 0 and var at && items.IsChecked(at), CheckMark) : default;
        return menu.Item(MenuRow(TitleOf(items, item), mark, Shortcut(items.KeysAt(index))), item);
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
            labels = Labels(Keystroke.Parse(keys));
            shortcuts.Add(keys, labels);
        }

        return Shortcut(labels.Modifiers, labels.Key);
    }

    /// <summary>The keys of an item, the last of them in a column of its own: those before it in a sequence go with the modifiers.</summary>
    static Node Shortcut(IReadOnlyList<Keystroke>? keys)
    {
        if (keys is not { Count: > 0 })
        {
            return default;
        }

        var (modifiers, key) = Labels(keys[^1]);
        return Shortcut(keys.Count == 1 ? modifiers : string.Concat(KeysOf(keys, keys.Count - 1), " ", modifiers), key);
    }

    static Node Shortcut(string modifiers, string key) => Provide(ReadingDirection, TextDirection.LeftToRight, () =>
        Div().FlexRow().ItemsCenter().NoWrap().AccessibilityHidden().Children(Text(modifiers), Div().MinW(14).Pl(1).Child(Text(key))));

    /// <summary>The first <paramref name="count"/> keystrokes of a binding, as AppKit writes them, one after another.</summary>
    static string KeysOf(IReadOnlyList<Keystroke> keys, int count)
    {
        string written = "";
        for (int i = 0; i < count; i++)
        {
            var (modifiers, key) = Labels(keys[i]);
            written = i == 0 ? modifiers + key : string.Concat(written, " ", modifiers, key);
        }

        return written;
    }

    static (string Modifiers, string Key) Labels(Keystroke stroke)
    {
        var m = stroke.Modifiers;
        return (((m & Modifiers.Control) != 0 ? "⌃" : "") + ((m & Modifiers.Alt) != 0 ? "⌥" : "")
            + ((m & Modifiers.Shift) != 0 ? "⇧" : "") + ((m & Modifiers.Super) != 0 ? "⌘" : ""), KeyLabel(stroke.Key));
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
