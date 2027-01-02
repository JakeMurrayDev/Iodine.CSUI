using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Windows;

public static partial class Win
{
    /// <summary>Lays out a window as WinUI's navigation view does: a pane at the start, and the page beside it on a layer of its own with a rounded corner.</summary>
    /// <param name="pane">The pane, made with <see cref="NavigationPane{T, TKey}"/>.</param>
    /// <param name="page">The page the pane's selection shows.</param>
    /// <returns>A node holding both, which fills the node it is in unless the app sizes it.</returns>
    public static Node NavigationView(Node pane, Node page) =>
        Div().SizeFull().MinW(0).MinH(0).FlexRow().Children(
            pane,
            Div().Flex1().MinW(0).MinH(0).FlexCol().OverflowHidden().Rounded(Mirrored ? new Corners(0, 8, 0, 0) : new Corners(8, 0, 0, 0))
                .BorderT(1).BorderS(1).BorderColor(WinColors.CardEdge).Bg(WinColors.Layer).Child(page));

    /// <summary>Builds the pane of a navigation view over a tree: an icon and a title for each place in the app, any of which may hold others, as WinUI draws one.</summary>
    /// <remarks>
    /// The chosen place has a line in the accent color at its start. A place that holds others has a chevron at its end that
    /// shows and hides them. Rows are made only for the items in view. The pane draws no background: the window's shows
    /// through.
    /// </remarks>
    /// <typeparam name="T">The type of the places.</typeparam>
    /// <typeparam name="TKey">The type of the key that names a place.</typeparam>
    /// <param name="tree">The tree, which holds the places and their titles, the selection and which places are expanded.</param>
    /// <param name="icon">Gives a place's icon, drawn 16 pixels high; <see langword="null"/>, as its result too, for none.</param>
    /// <param name="open">
    /// The signal that holds whether the pane shows titles beside its icons, or the icons alone, 48 pixels wide; a button
    /// over the places turns it over. <see langword="null"/> for a pane that always shows its titles and has no
    /// such button.
    /// </param>
    /// <param name="trailing">Builds what shows at a row's end, such as a count, reading its item in bindings; <see langword="null"/> for nothing.</param>
    /// <param name="width">The pane's width in pixels while it shows titles.</param>
    /// <returns>The pane's node, as high as the node it is in.</returns>
    public static Node NavigationPane<T, TKey>(HL.Tree<T, TKey> tree, Func<T, SvgDocument?>? icon = null, Signal<bool>? open = null,
        Func<VirtualRow<T>, Node>? trailing = null, float width = 320)
        where T : notnull
        where TKey : notnull
    {
        const float Indent = 31, Compact = 48;
        var items = tree.Items;
        var selection = tree.Selection;
        bool Shown() => open?.Value ?? true;
        var rows = VirtualList(() => items.Items, 40, row =>
        {
            var key = Memo(() => items.KeyOf(row.Item));
            var at = Memo(() => items.IndexOf(key.Value));
            var holds = Memo(() => at.Value >= 0 && items.HasChildrenAt(at.Value));
            var indent = Memo(() => at.Value >= 0 && Shown() ? items.LevelAt(at.Value) * Indent : 0);
            var look = Div().FlexRow().ItemsCenter().MinH(36).Mx(4).My(2).Ps(() => indent.Value).Rounded(4).HitOutset(4, 2);
            if (icon is not null)
            {
                look.Child(Div().W(40).FlexNone().FlexRow().ItemsCenter().JustifyCenter().Child(IconOf(() => icon(row.Item))));
            }

            string Name() => at.Value < 0 ? "" : items.TextAt(at.Value) ?? "";
            var rest = Div().Flex1().MinW(0).FlexRow().ItemsCenter().Ps(icon is null ? 12 : 4).Hidden(() => !Shown())
                .Child(Text(Name).Flex1().MinW(0).Truncate());
            if (trailing is not null)
            {
                rest.Child(Div().FlexNone().Px(8).Child(OnRow(() => selection.IsSelected(key.Value), () => trailing(row))));
            }

            rest.Child(Div().FlexNone().Hidden(() => !holds.Value).Child(tree.Toggle(
                Div().W(36).H(32).FlexRow().ItemsCenter().JustifyCenter().Child(Glyph(Glyphs.Down)
                    .Transform(() => Transform.Rotate(items.IsExpanded(key.Value) ? 180 : 0))
                    .Transition(StyleProps.Transform, 167, s_settle)), row)));
            return tree.Item(RowLook(look, () => selection.IsSelected(key.Value)).Child(rest).Label(() => Shown() ? "" : Name()), row);
        });
        tree.Layout = rows;
        Node list = rows;
        var pane = Div().HFull().MinH(0).FlexNone().FlexCol().Py(2).W(() => Shown() ? width : Compact);
        if (open is not null)
        {
            pane.Child(Button(Glyph(Glyphs.Menu, 16), WinButtonStyle.Subtle, null).Label("Navigation").W(40).MinH(36).Px(0).Mx(4).My(2).FlexNone()
                .OnClick(_ => open.Value = !open.Value));
        }

        return pane.Child(tree.Root(list.WFull().Flex1().MinH(0)));
    }

    static Node IconOf(Func<SvgDocument?> icon)
    {
        var shown = Memo(icon);
        return Div().Size(16).FlexNone().Show(() => shown.Value is not null, () => Div().For(() => (SvgDocument[])[shown.Value!], static doc => Glyph(doc, 16)));
    }

    /// <summary>Builds the command bar at the top of a page, 48 pixels high, as WinUI draws one.</summary>
    /// <remarks>Make its buttons with <see cref="AppBarButton"/> and the lines between groups of them with <see cref="AppBarSeparator"/>.</remarks>
    /// <param name="toolbar">The toolbar, whose arrow keys move between its buttons.</param>
    /// <param name="items">What it holds, in order.</param>
    /// <returns>The bar's node.</returns>
    public static Node CommandBar(HL.Toolbar toolbar, params ReadOnlySpan<Node> items) =>
        toolbar.Root(Div().MinH(48).FlexNone().Px(4).Gap(4).FlexRow().ItemsCenter().Children(items));

    /// <summary>Builds a command bar's button: an icon with its name beside it, or in a tooltip.</summary>
    /// <param name="toolbar">The toolbar the button is in.</param>
    /// <param name="icon">The icon, drawn 16 pixels high.</param>
    /// <param name="name">The button's name.</param>
    /// <param name="pressed">What pressing the button does.</param>
    /// <param name="showsName">Whether the name shows beside the icon, not in a tooltip.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The button's node, or a node holding the button and its tooltip.</returns>
    public static Node AppBarButton(HL.Toolbar toolbar, SvgDocument icon, string name, Action pressed, bool showsName = false, Func<bool>? disabled = null)
    {
        var look = Filled(Div().MinW(40).MinH(36).FlexNone().Rounded(4).FlexRow().ItemsCenter().JustifyCenter().Gap(8), WinButtonStyle.Subtle)
            .Label(name).Child(Glyph(icon, 16));
        if (showsName)
        {
            look.Px(12).Child(Text(name).TextSize(12));
        }

        var button = toolbar.Button(look, disabled).OnClick(_ => pressed());
        return showsName ? button : ToolTip(button, name);
    }

    /// <summary>Builds a line between groups of a command bar's buttons.</summary>
    /// <param name="toolbar">The toolbar the line is in.</param>
    /// <returns>The line's node.</returns>
    public static Node AppBarSeparator(HL.Toolbar toolbar) =>
        toolbar.Separator(Div().W(1).H(24).Mx(4).FlexNone().Bg(WinColors.Divider));

    /// <summary>Builds a bar of menus at the top of a window or a page, as WinUI draws one: File, Edit, View.</summary>
    /// <remarks>
    /// The bar is one Tab stop; the arrow keys move along it, and while one of its menus is open the pointer and the arrows
    /// open the others. Make each with <see cref="MenuBarItem{TKey}"/>.
    /// </remarks>
    /// <param name="bar">The bar, which each of its menus names as its <see cref="HL.Menu.Bar"/>.</param>
    /// <param name="items">The bar's items, in order.</param>
    /// <returns>The bar's node.</returns>
    public static Node MenuBar(HL.Menubar bar, params ReadOnlySpan<Node> items) =>
        bar.Root(Div().MinH(40).FlexNone().FlexRow().ItemsCenter().Children(items));

    /// <summary>Builds an item of a menu bar: a title that opens a menu under it.</summary>
    /// <remarks>Make the menu's items with <see cref="MenuFlyoutItem"/> and the other menu parts here, in the order they show.</remarks>
    /// <typeparam name="TKey">The type of the menu's items' keys.</typeparam>
    /// <param name="menu">The menu, made with <see cref="HL.Menu.Bar"/> set to the bar.</param>
    /// <param name="title">The item's title.</param>
    /// <param name="items">Builds the menu's items, each time it opens.</param>
    /// <returns>A node holding the item and its menu.</returns>
    public static Node MenuBarItem<TKey>(HL.Menu<TKey> menu, string title, Func<Node[]> items)
        where TKey : notnull =>
        Div().FlexRow().Children(
            menu.Trigger(Filled(Div().FlexRow().ItemsCenter().MinH(32).Mx(4).Px(10).Py(4).Rounded(4), WinButtonStyle.Subtle)
                .When(NodeStates.Open, static s => s.Bg(WinColors.Pressed)).Child(Text(title))),
            menu.Popover(() => MenuSurface(items), new PositionerOptions { Side = Side.Bottom, Align = Alignment.Start, SideOffset = 4 }));

    /// <summary>Builds a title bar for a window that hides its own, as WinUI draws one: an icon and a title, what the app puts beside them, and the buttons that minimize, maximize and close.</summary>
    /// <remarks>
    /// <para>For a window made with <see cref="TitleBarStyle.Hidden"/>, which on Windows has no title bar at all. Dragging it
    /// moves the window, and a double click maximizes or restores it.</para>
    /// <para>A window that can't be resized has no button to maximize it.</para>
    /// <para>Where the window keeps its own buttons over its content, as on macOS, the bar leaves them room and draws none.</para>
    /// </remarks>
    /// <param name="window">The window the bar is for.</param>
    /// <param name="title">A function that gives the title, read as a signal.</param>
    /// <param name="icon">The app's icon, drawn 16 pixels high; <see langword="null"/> for none.</param>
    /// <param name="content">Builds what the bar holds between the title and its buttons, such as a search box, which makes it 48 pixels high and not 32; <see langword="null"/> for nothing.</param>
    /// <param name="close">What the close button does, where the app asks before closing; <see langword="null"/> to close the window.</param>
    /// <returns>The bar's node.</returns>
    public static Node TitleBar(PlatformWindow window, Func<string> title, SvgDocument? icon = null, Func<Node>? content = null, Action? close = null)
    {
        if (window.WindowControls is { } own)
        {
            return Bar(title, icon, content).Pl(own.Right);
        }

        var maximized = Signal(window.State == WindowState.Maximized);
        void Changed() => maximized.Value = window.State == WindowState.Maximized;
        window.StateChanged += Changed;
        OnCleanup(() => window.StateChanged -= Changed);
        return Captioned(Bar(title, icon, content), () => maximized.Value, window.Minimize, window.Resizable ? window.ToggleMaximized : null, close ?? window.Close);
    }

    internal static Node Bar(Func<string> title, SvgDocument? icon, Func<Node>? content)
    {
        var name = Div().FlexRow().ItemsCenter().Gap(16).Ps(16).Pe(16);
        if (icon is not null)
        {
            name.Child(Glyph(icon, 16));
        }

        name.Child(Text(title).TextSize(12).NoWrap());
        return Div().FlexNone().FlexRow().MinH(content is null ? 32 : 48).WindowDrag().Children(
            name, content is null ? Div().Flex1() : Div().Flex1().MinW(0).FlexRow().ItemsCenter().Child(content()));
    }

    internal static Node Captioned(Node bar, Func<bool> maximized, Action minimize, Action? maximize, Action close)
    {
        bar.Child(Caption(Glyphs.Dash, "Minimize", minimize));
        if (maximize is not null)
        {
            bar.Children(
                Caption(Glyphs.Maximize, "Maximize", maximize).Hidden(maximized),
                Caption(Glyphs.Restore, "Restore", maximize).Hidden(() => !maximized()));
        }

        return bar.Child(Caption(Glyphs.Close, "Close", close)
            .Hover(static s => s.Bg(Rgba.Hex(0xC42B1C)).TextColor(Rgba.White))
            .Active(static s => s.Bg(Rgba.Hex(0xC42B1C, 0.9f)).TextColor(Rgba.White.WithAlpha(0.7f))));
    }

    static Node Caption(SvgDocument glyph, string name, Action pressed) =>
        Div().W(46).FlexNone().FlexRow().ItemsCenter().JustifyCenter().Role(Role.Button).Label(name).Child(Glyph(glyph))
            .Hover(static s => s.Bg(WinColors.Hovered))
            .Active(static s => s.Bg(WinColors.Pressed).TextColor(static t => t.TextMuted))
            .OnClick(_ => pressed()).Focusable(false).KeepsFocus();
}
