using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.iOS;

public static partial class Ios
{
    /// <summary>Builds a pull-down button: a button that opens a menu of actions over itself, as a <c>UIButton</c> with a menu does.</summary>
    /// <remarks>
    /// Make the items with <see cref="MenuItem"/> and the other menu parts here, in the order they show. The button is out of sight while
    /// the menu lies over it, as UIKit's turns into its menu. A tap opens the
    /// menu. So does a finger that rests on the button, which can then slide to an item and choose it by lifting there. A pointer
    /// opens it as it presses, and can be let go over an item to choose it.
    /// </remarks>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="title">The button's title.</param>
    /// <param name="menu">The menu the button opens, whose <see cref="HL.MenuBase{TKey}.OnAction"/> does what items say.</param>
    /// <param name="items">Builds the menu's items, each time it opens.</param>
    /// <param name="style">How the button is drawn.</param>
    /// <param name="size">The button's size.</param>
    /// <param name="icon">A picture before the title, or in its place if that is empty; <see langword="null"/> for none.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>A node holding the button and its menu, to place where the button goes.</returns>
    public static Node PullDownButton<TKey>(string title, HL.Menu<TKey> menu, Func<Node[]> items, IosButtonStyle style = IosButtonStyle.Plain,
        IosControlSize size = IosControlSize.Medium, SvgDocument? icon = null, Func<bool>? disabled = null)
        where TKey : notnull
    {
        var m = Metrics.Of(size);
        var content = Opener(m);
        if (icon is not null)
        {
            content.Child(Glyph(icon, m.Text, IconShare));
        }

        return MenuButton(Dress(content.Child(Text(title).NoWrap()), style, IosButtonRole.Normal, size, disabled), menu, items, disabled);
    }

    /// <summary>Builds a pull-down button with a menu of the same items the menu bar takes.</summary>
    /// <remarks>
    /// The items follow their state as those of <see cref="ContextMenu(Node, NativeMenu)"/> do. Their actions go
    /// from the button, which has focus once it is pressed. For the button's other options, give the button a menu over
    /// <see cref="NativeMenuItems"/> and build its items with <see cref="MenuItems"/>.
    /// </remarks>
    /// <param name="title">The button's title.</param>
    /// <param name="menu">The menu. Its own title isn't shown.</param>
    /// <returns>A node holding the button and its menu, to place where the button goes.</returns>
    public static Node PullDownButton(string title, NativeMenu menu) => PullDownButton(title, new NativeMenuItems(menu));

    /// <summary>Builds a pull-down button with a menu made each time it opens.</summary>
    /// <remarks>
    /// The items follow their state as those of <see cref="ContextMenu(Node, NativeMenu)"/> do. Their actions go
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

    /// <summary>Gives a button of the app's own a menu of the same items the menu bar takes.</summary>
    /// <remarks>
    /// The items follow their state as those of <see cref="ContextMenu(Node, NativeMenu)"/> do. Their actions go
    /// from the button, which has focus once it is pressed. For the button's other options, give the button a menu over
    /// <see cref="NativeMenuItems"/> and build its items with <see cref="MenuItems"/>.
    /// </remarks>
    /// <param name="button">The node that opens the menu, which becomes a button.</param>
    /// <param name="menu">The menu. Its own title isn't shown.</param>
    /// <returns>A node holding the button and its menu, to place where the button goes.</returns>
    public static Node MenuButton(Node button, NativeMenu menu) => MenuButton(button, new NativeMenuItems(menu));

    /// <summary>Gives a button of the app's own a menu made each time it opens.</summary>
    /// <remarks>
    /// The items follow their state as those of <see cref="ContextMenu(Node, NativeMenu)"/> do. Their actions go
    /// from the button, which has focus once it is pressed. For the button's other options, give the button a menu over
    /// <see cref="NativeMenuItems"/> and build its items with <see cref="MenuItems"/>.
    /// </remarks>
    /// <param name="button">The node that opens the menu, which becomes a button.</param>
    /// <param name="menu">Makes the menu as it opens, or gives <see langword="null"/> for none now.</param>
    /// <returns>A node holding the button and its menu, to place where the button goes.</returns>
    public static Node MenuButton(Node button, Func<NativeMenu?> menu) => MenuButton(button, new NativeMenuItems(menu));

    static Node MenuButton(Node button, NativeMenuItems items)
    {
        var menu = new HL.Menu<NativeMenuItem>(items);
        return MenuButton(button, menu, () => RowsOf(menu, items));
    }

    /// <summary>Gives a button of the app's own a menu that opens over it, as a <c>UIButton</c>'s does.</summary>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="button">The node that opens the menu, which becomes a button.</param>
    /// <param name="menu">The menu, whose <see cref="HL.MenuBase{TKey}.OnAction"/> does what items say.</param>
    /// <param name="items">Builds the menu's items, each time it opens.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>A node holding the button and its menu, to place where the button goes.</returns>
    public static Node MenuButton<TKey>(Node button, HL.Menu<TKey> menu, Func<Node[]> items, Func<bool>? disabled = null)
        where TKey : notnull =>
        Div().FlexNone().FlexRow().Children(
            menu.Trigger(button.Opacity(() => menu.Open ? 0 : 1), disabled: disabled),
            menu.Popover(() => MenuSurface(items, () => menu.Status, () => menu.Placement), Over(button)));

    /// <summary>Builds a pop-up button: a button that shows the chosen one of its items and opens a menu of them over itself.</summary>
    /// <remarks>
    /// It looks as a <c>UIButton</c> whose <c>changesSelectionAsPrimaryAction</c> is set. It is as wide as the chosen title.
    /// The chosen item has a check mark, and no highlight until a key or a pointer has moved to another.
    /// </remarks>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="items">The items, with their titles.</param>
    /// <param name="selection">The model that holds which item is chosen.</param>
    /// <param name="style">How the button is drawn.</param>
    /// <param name="size">The button's size.</param>
    /// <param name="placeholder">The text shown while nothing is chosen; <see langword="null"/> for none.</param>
    /// <param name="label">What is chosen with it, such as "Repeat", which assistive technology says before the chosen title; <see langword="null"/> for none.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>A node holding the button and its menu, to place where the button goes.</returns>
    public static Node PopUpButton<TKey>(IKeyedCollection<TKey> items, SelectionModel<TKey> selection, IosButtonStyle style = IosButtonStyle.Plain,
        IosControlSize size = IosControlSize.Medium, string? placeholder = null, string? label = null, Func<bool>? disabled = null)
        where TKey : notnull
    {
        var m = Metrics.Of(size);
        var quiet = Signal(false);
        var select = new HL.Select<TKey>(items, selection)
        {
            Disabled = disabled,
            AlignItemWithTrigger = false,
            OnOpenChange = (open, ref details) => quiet.Value = open && details.Pointer != PointerKind.Keyboard,
        };
        var keys = Memo(() => KeysOf(items));
        var button = Dress(Opener(m).Gap(5).Children(select.ValueText(Div().NoWrap(), placeholder), Glyph(Glyphs.UpDown, m.Text, 0.86f)),
            style, IosButtonRole.Normal, size, disabled);
        if (label is not null)
        {
            button.Label(label);
        }

        return Div().FlexNone().FlexRow().Children(
            select.Trigger(button.Opacity(() => select.Open ? 0 : 1)).Role(Role.Button),
            select.Popover(() => MenuPanel(() => select.Status, () => select.Placement, columns =>
            {
                columns.Checks.Value = true;
                Effect(() =>
                {
                    if (select.TryGetHighlighted(out var at) && !selection.IsSelected(at))
                    {
                        quiet.Value = false;
                    }
                });
                return Div().FlexCol().For(() => keys.Value, key => select.Item(
                    MenuRow(select.ItemText(TitleOf(items, key)), null, columns, select.ItemIndicator(Div(), key, CheckMark), quiet: quiet), key));
            }), Over(button))).StandsFor(button);
    }

    /// <summary>Gives an area a context menu, as a <c>UIContextMenuInteraction</c> does: held down for half a second, it opens a menu by the finger.</summary>
    /// <remarks>
    /// The finger can slide on to an item and choose it by lifting there; lifting where it rested leaves the menu open. A pointer
    /// opens it with the secondary button, and a keyboard with Shift+F10 or the menu key.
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
        menu.Popover(() => MenuSurface(items, () => menu.Status, () => menu.Placement), new PositionerOptions { Side = Side.Bottom, Align = Alignment.Start, SideOffset = 8, CollisionPadding = Edges.All(Huge ? HugeMenuMargin : MenuMargin) });

    /// <summary>Gives an area a context menu of the same items the menu bar and a native context menu take.</summary>
    /// <remarks>
    /// <para>An item's label, its check mark and whether it is enabled follow the signals they read while the menu is open. Actions go from the
    /// area, or from what has focus if that is in it. The system draws the same menu with
    /// <see cref="NodeExtensions.NativeContextMenu(Node, NativeMenu)"/>.</para>
    /// <para>Destructive items are red. Symbols (<see cref="NativeMenuItem.Symbol"/>) aren't drawn.</para>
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
    /// <param name="icon">A picture before the title, drawn in its color; <see langword="null"/> for none.</param>
    /// <param name="role">What the item does. A destructive one is red.</param>
    /// <param name="subtitle">A smaller line under the title; <see langword="null"/> for none.</param>
    /// <returns>The item's node.</returns>
    public static Node MenuItem<TKey>(HL.MenuBase<TKey> menu, TKey key, SvgDocument? icon = null, IosButtonRole role = IosButtonRole.Normal, string? subtitle = null)
        where TKey : notnull =>
        menu.Item(MenuRow(TitleOf(menu.Items, key), icon, s_columns.Value, default, subtitle, role == IosButtonRole.Destructive), key);

    /// <summary>Builds a menu item that dispatches an action when chosen.</summary>
    /// <remarks>
    /// The item is disabled while the action would find no handler. Its keys aren't shown, as an iPhone's menus show none. The action goes from
    /// the button that opens the menu, or from a context menu's area, or what has focus in it.
    /// </remarks>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <typeparam name="TAction">The type of the action, by which its handler is found.</typeparam>
    /// <param name="menu">The menu the item is in.</param>
    /// <param name="key">The item's key, whose text in the menu's collection is the item's title.</param>
    /// <param name="action">The action.</param>
    /// <param name="icon">A picture before the title, drawn in its color; <see langword="null"/> for none.</param>
    /// <param name="role">What the item does. A destructive one is red.</param>
    /// <param name="subtitle">A smaller line under the title; <see langword="null"/> for none.</param>
    /// <returns>The item's node.</returns>
    public static Node MenuActionItem<TKey, TAction>(HL.MenuBase<TKey> menu, TKey key, TAction action, SvgDocument? icon = null,
        IosButtonRole role = IosButtonRole.Normal, string? subtitle = null)
        where TKey : notnull
        where TAction : class =>
        menu.ActionItem(MenuRow(TitleOf(menu.Items, key), icon, s_columns.Value, default, subtitle, role == IosButtonRole.Destructive), key, action);

    /// <summary>Builds a menu item that is on or off, with a check mark while it is on; choosing it turns it over.</summary>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="menu">The menu the item is in.</param>
    /// <param name="key">The item's key.</param>
    /// <param name="isChecked">The signal that holds whether the item is on.</param>
    /// <param name="icon">A picture before the title; <see langword="null"/> for none.</param>
    /// <param name="subtitle">A smaller line under the title; <see langword="null"/> for none.</param>
    /// <returns>The item's node.</returns>
    public static Node MenuCheckboxItem<TKey>(HL.MenuBase<TKey> menu, TKey key, Signal<bool> isChecked, SvgDocument? icon = null, string? subtitle = null)
        where TKey : notnull =>
        menu.CheckboxItem(MenuRow(TitleOf(menu.Items, key), icon, s_columns.Value, menu.Indicator(Div(), () => isChecked.Value, CheckMark), subtitle),
            key, isChecked, closeOnClick: true);

    /// <summary>Builds one item of a group of which one is chosen, with a check mark on the chosen one.</summary>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <typeparam name="T">The type of the group's values.</typeparam>
    /// <param name="menu">The menu the item is in.</param>
    /// <param name="group">The group, made with the menu's <see cref="HL.MenuBase{TKey}.RadioGroup{T}"/>; give its root the node holding its items.</param>
    /// <param name="key">The item's key.</param>
    /// <param name="value">The value choosing the item gives the group.</param>
    /// <param name="icon">A picture before the title; <see langword="null"/> for none.</param>
    /// <returns>The item's node.</returns>
    public static Node MenuRadioItem<TKey, T>(HL.MenuBase<TKey> menu, HL.MenuRadioGroup<TKey, T> group, TKey key, T value, SvgDocument? icon = null)
        where TKey : notnull =>
        group.Item(MenuRow(TitleOf(menu.Items, key), icon, s_columns.Value, menu.Indicator(Div(), () => group.IsChosen(value), CheckMark)), key, value, closeOnClick: true);

    /// <summary>Builds a menu item that opens a submenu over itself, whose first row goes back.</summary>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="menu">The menu the item is in.</param>
    /// <param name="key">The item's key, in <paramref name="menu"/>'s collection.</param>
    /// <param name="submenu">The submenu, made with <see cref="HL.Menu.Parent"/> set to <paramref name="menu"/>.</param>
    /// <param name="items">Builds the submenu's items, each time it opens.</param>
    /// <param name="icon">A picture before the title; <see langword="null"/> for none.</param>
    /// <returns>A node holding the item and its submenu.</returns>
    public static Node Submenu<TKey>(HL.MenuBase<TKey> menu, TKey key, HL.Menu<TKey> submenu, Func<Node[]> items, SvgDocument? icon = null)
        where TKey : notnull
    {
        bool mirrored = Mirrored;
        var row = MenuRow(TitleOf(menu.Items, key), icon, s_columns.Value, default)
            .Child(Glyph(mirrored ? Glyphs.LeftBold : Glyphs.RightBold, IosTextStyle.Body, 0.75f));
        Node[] Items() =>
        [
            MenuRow(TitleOf(menu.Items, key).SemiBold(), mirrored ? Glyphs.RightBold : Glyphs.LeftBold, s_columns.Value, default)
                .Role(Role.Button).OnClick(_ => submenu.Hide()),
            MenuSeparator(submenu),
            .. items(),
        ];
        return Div().FlexCol().Children(
            submenu.Trigger(menu.Item(row, key), openOnHover: false),
            submenu.Popover(() => MenuSurface(Items, () => submenu.Status, () => submenu.Placement), new PositionerOptions
            {
                Side = Side.Bottom,
                Align = Alignment.Start,
                SideOffsetBy = static info => -info.Anchor.Height - MenuPadding,
                AlignOffset = -MenuPadding,
                CollisionPadding = Edges.All(Huge ? HugeMenuMargin : MenuMargin),
            }));
    }

    /// <summary>Builds a line between a menu's items, as UIKit draws one between two groups.</summary>
    /// <param name="menu">The menu the line is in.</param>
    /// <returns>The line's node.</returns>
    public static Node MenuSeparator(HL.Menu menu) =>
        menu.Separator(Div().H(21).Px(24).FlexRow().ItemsCenter().Child(Div().H(1).Flex1().Bg(static t => (t.IsDark ? Rgba.White : Rgba.Black).WithAlpha(IosColors.Strong ? 0.4f : 0.08f))));

    /// <summary>Builds a section of a menu: a small heading over its items, as UIKit draws an inline menu's title.</summary>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="menu">The menu the section is in.</param>
    /// <param name="title">The heading, which names the section's group to assistive technology.</param>
    /// <param name="items">The section's items.</param>
    /// <returns>The section's node.</returns>
    public static Node MenuSection<TKey>(HL.MenuBase<TKey> menu, string title, params Node[] items)
        where TKey : notnull
    {
        var heading = menu.GroupLabel(Font(Div().Mx(MenuPadding).Pt(2).Ps(Lead(s_columns.Value, icon: false)).Pe(18), IosTextStyle.Footnote).Weight(FontWeight.Medium)
            .TextColor(static t => t.TextMuted).MinH(static () => TextSizes.Height(IosTextStyle.Footnote, Preferences.TextScale) + 12.667f).Child(Text(title)));
        return menu.Group(Div().FlexCol().Child(heading).Children(items), heading);
    }

    /// <summary>Builds the items of a menu over <see cref="NativeMenuItems"/>, with their lines, check marks and submenus.</summary>
    /// <remarks>
    /// <para>It is for what opens a menu and takes its items, so that they can be those of a <see cref="NativeMenu"/>:</para>
    /// <code>
    /// var menu = new Menu&lt;NativeMenuItem&gt;(new NativeMenuItems(actions));
    /// Ios.PullDownButton("Actions", menu, () =&gt; Ios.MenuItems(menu), IosButtonStyle.Gray)
    /// </code>
    /// <para>Symbols (<see cref="NativeMenuItem.Symbol"/>) aren't drawn.</para>
    /// </remarks>
    /// <param name="menu">The menu.</param>
    /// <returns>The items' nodes, which follow the items if the menu opens again before it has closed.</returns>
    /// <exception cref="ArgumentException"><paramref name="menu"/> is not over <see cref="NativeMenuItems"/>.</exception>
    public static Node[] MenuItems(HL.MenuBase<NativeMenuItem> menu) => menu.Items is NativeMenuItems items ? RowsOf(menu, items)
        : throw new ArgumentException("Iodine: Ios.MenuItems shows the items of a menu made over NativeMenuItems.", nameof(menu));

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
        return menu.Item(MenuRow(TitleOf(items, item), null, s_columns.Value, mark, destructive: items.IsDestructive(index)), item);
    }

    const float MenuWidth = 250, HugeMenuWidth = 370, MenuPadding = 10, MenuMargin = 27, HugeMenuMargin = 16;

    /// <summary>Which columns a menu's items have before their titles. An item with a check mark or a picture moves the titles of all of them, as in UIKit.</summary>
    sealed class MenuColumns
    {
        public readonly Signal<bool> Checks = Signal(false), Icons = Signal(false);
    }

    static readonly Context<MenuColumns?> s_columns = new();

    /// <summary>Where a title starts, or the picture before it. Pictures leave the menu at the sizes above the ordinary ones, as in UIKit.</summary>
    static Func<float> Lead(MenuColumns? columns, bool icon) =>
        () => (columns?.Checks.Value == true ? 33 + 15 * (Grown - 1) : 18) + (!icon && !Huge && columns?.Icons.Value == true ? 36 * Grown : 0);

    /// <summary>How much larger than usual the menu's text is.</summary>
    static float Grown => TextSizes.Of(IosTextStyle.Body, Preferences.TextScale) / 17;

    static bool Huge => TextSizes.Huge(Preferences.TextScale);

    static Node MenuSurface(Func<Node[]> items, Func<TransitionStatus> status, Func<AnchorPlacement> placement) =>
        MenuPanel(status, placement, _ => Div().FlexCol().Children(items()));

    static Node MenuPanel(Func<TransitionStatus> status, Func<AnchorPlacement> placement, Func<MenuColumns, Node> items)
    {
        var columns = new MenuColumns();
        var panel = Panel(Font(Div().FlexCol().W(static () => Huge ? HugeMenuWidth : MenuWidth).MaxW(() => placement().Available.Width).Py(MenuPadding), IosTextStyle.Body).TextColor(static t => t.Text));
        panel.MaxH(() => placement().Available.Height).OverflowYScroll();
        return Opened(panel.Child(Provide(s_columns, columns, () => items(columns))), status, placement);
    }

    static Node MenuRow(Node title, SvgDocument? icon, MenuColumns? columns, Node mark, string? subtitle = null, bool destructive = false, Signal<bool>? quiet = null)
    {
        var row = Corners(Div().Relative().FlexRow().ItemsCenter().Mx(MenuPadding), 21)
            .Py(static () => 10 + 12.278f * (Grown - 1)).Ps(Lead(columns, icon: false)).Pe(14.667f)
            .When(NodeStates.Highlighted, s => s.Bg(t => quiet?.Value == true ? Rgba.Transparent : IosColors.TertiarySystemFill(t))).Active(static s => s.Bg(IosColors.TertiarySystemFill))
            .When(NodeStates.Disabled, static s => s.TextColor(IosColors.TertiaryLabel));
        if (destructive)
        {
            row.TextColor(IosColors.SystemRed);
        }

        if (mark.IsAlive)
        {
            columns?.Checks.Value = true;
            row.Child(mark.Absolute().Start(10.3f).Top(0).Bottom(0).W(16).FlexRow().ItemsCenter());
        }

        if (icon is not null)
        {
            columns?.Icons.Value = true;
            row.Child(Div().Absolute().Start(0).Top(0).Bottom(0).Ps(Lead(columns, icon: true)).FlexRow().ItemsCenter().Hidden(static () => Huge)
                .Child(Div().W(static () => 24.3f * Grown).FlexRow().JustifyCenter().Child(Glyph(icon, IosTextStyle.Body, IconShare))));
        }

        if (subtitle is null)
        {
            return row.Child(title.Flex1());
        }

        return row.Child(Div().Flex1().FlexCol().Children(title,
            Font(Div(), IosTextStyle.Footnote).TextColor(static t => t.TextMuted).Child(Text(subtitle))));
    }

    static Node CheckMark() => Glyph(Glyphs.Check, IosTextStyle.Body, 0.93f);

    static Node Opener(Metrics m) => Div().FlexRow().ItemsCenter().JustifyCenter().Gap(Metrics.IconGap).Px(m.PaddingX)
        .MinH(() => TextSizes.Height(m.Text, Preferences.TextScale) + 2 * m.PaddingY);

    /// <summary>
    /// Over the button, as UIKit opens a menu: from its top down, or from its bottom up where there is no room, and by the
    /// button's start, middle or end as the button is in the window's first, second or last third.
    /// </summary>
    static PositionerOptions Over(Node button)
    {
        bool mirrored = Mirrored;
        return new PositionerOptions
        {
            Side = Side.Bottom,
            Align = Alignment.Start,
            SideOffsetBy = static info => -info.Anchor.Height,
            AlignOffsetBy = info =>
            {
                var at = button.WindowBounds();
                float share = (at.Box.X + at.Box.Width / 2) / Math.Max(1, at.Window.Width), room = info.Anchor.Width - info.Positioner.Width;
                share = mirrored ? 1 - share : share;
                return share < 1 / 3f ? 0 : share < 2 / 3f ? room / 2 : room;
            },
            CollisionPadding = Edges.All(Huge ? HugeMenuMargin : MenuMargin),
        };
    }

    static Node TitleOf<TKey>(IKeyedCollection<TKey> items, TKey key)
        where TKey : notnull =>
        Text(() =>
        {
            int i = items.IndexOf(key);
            return i < 0 ? "" : items.TextAt(i) ?? "";
        });

    static TKey[] KeysOf<TKey>(IKeyedCollection<TKey> items)
        where TKey : notnull
    {
        var keys = new TKey[items.Count];
        for (int i = 0; i < keys.Length; i++)
        {
            keys[i] = items.KeyAt(i);
        }

        return keys;
    }
}
