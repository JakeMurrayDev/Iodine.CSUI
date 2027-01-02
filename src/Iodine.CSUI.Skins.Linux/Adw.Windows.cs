using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Linux;

public static partial class Adw
{
    /// <summary>Lays out a window as libadwaita's navigation split view does: a sidebar at the start, and the page beside it.</summary>
    /// <remarks>The sidebar takes a quarter of the width, from 180 to 280 pixels.</remarks>
    /// <param name="sidebar">What the sidebar holds, such as a <see cref="HeaderBar"/> over a <see cref="Sidebar{T, TKey}"/>.</param>
    /// <param name="content">The page the sidebar's selection shows.</param>
    /// <returns>A node holding both, which fills the node it is in unless the app sizes it.</returns>
    public static Node NavigationSplitView(Node sidebar, Node content) =>
        Div().SizeFull().MinW(0).MinH(0).FlexRow().Children(
            Div().FlexNone().W(Length.Fraction(0.25f)).MinW(180).MaxW(280).MinH(0).FlexCol().Bg(AdwColors.Sidebar)
                .BorderE(1).BorderEColor(AdwColors.Line).Child(sidebar),
            Div().Flex1().MinW(0).MinH(0).FlexCol().Child(content));

    /// <summary>Builds the list of places in a sidebar, each with an icon and a title, as libadwaita draws one.</summary>
    /// <remarks>
    /// The arrows, Home, End and typing move, and the place they come to is chosen. The list draws no background: the
    /// sidebar's shows through.
    /// </remarks>
    /// <typeparam name="T">The type of the places.</typeparam>
    /// <typeparam name="TKey">The type of the key that names a place.</typeparam>
    /// <param name="items">The places, with their keys and titles.</param>
    /// <param name="selection">The chosen place's key.</param>
    /// <param name="icon">Gives a place's icon, drawn 16 pixels high; <see langword="null"/>, as its result too, for none.</param>
    /// <param name="end">Builds what shows at a row's end, such as a count; <see langword="null"/> for nothing.</param>
    /// <param name="label">What the list is called, for assistive technology; <see langword="null"/> for nothing.</param>
    /// <returns>The list's node, which scrolls where the sidebar isn't high enough.</returns>
    public static Node Sidebar<T, TKey>(ListCollection<T, TKey> items, SelectionModel<TKey> selection, Func<T, SvgDocument?>? icon = null,
        Func<T, Node>? end = null, string? label = null)
        where T : notnull
        where TKey : notnull
    {
        var list = new HL.ListBox<TKey>(items, selection) { SelectOnFocus = true };
        var root = Div().Flex1().MinH(0).FlexCol().Pt(6).Pb(4).Gap(2).OverflowYScroll().For(() => items.Items, item =>
        {
            var key = items.KeyOf(item);
            var row = Dims(Div().FlexRow().ItemsCenter().FlexNone().Gap(12).MinH(36).Mx(6).Px(14).Py(3).Rounded(9).HitOutset(6, 1)
                .Border(1).BorderColor(Rgba.Transparent)
                .Hover(static s => s.Bg(AdwColors.Share7).BorderColor(AdwColors.Edge))
                .Active(static s => s.Bg(AdwColors.Share16))
                .When(NodeStates.Selected, static s => s.Bg(AdwColors.Highlight).BorderColor(AdwColors.Edge).TextColor(AdwColors.OnChosen))
                .When(NodeStates.Selected | NodeStates.Hover, static s => s.Bg(AdwColors.HighlightHover))
                .When(NodeStates.Selected | NodeStates.Active, static s => s.Bg(AdwColors.HighlightActive)));
            if (icon?.Invoke(item) is { } glyph)
            {
                row.Child(Glyph(glyph));
            }

            row.Child(TitleOf(items, key).Flex1().MinW(0).Truncate());
            if (end is not null)
            {
                row.Child(Div().FlexNone().Child(end(item)));
            }

            return list.Item(row, key);
        });
        return Named(list.Root(root), label);
    }

    /// <summary>Builds a toolbar at the top or the bottom of a page, as libadwaita draws one.</summary>
    /// <remarks>Make its buttons with <see cref="ToolbarButton"/> and the lines between groups of them with <see cref="ToolbarSeparator"/>.</remarks>
    /// <param name="toolbar">The toolbar, whose arrow keys move between its buttons.</param>
    /// <param name="items">What it holds, in order.</param>
    /// <returns>The bar's node.</returns>
    public static Node Toolbar(HL.Toolbar toolbar, params ReadOnlySpan<Node> items) =>
        toolbar.Root(Div().FlexNone().P(6).Gap(6).FlexRow().ItemsCenter().Children(items));

    /// <summary>Builds a toolbar's button: an icon with its name beside it, or in a tooltip.</summary>
    /// <param name="toolbar">The toolbar the button is in.</param>
    /// <param name="icon">The icon, drawn 16 pixels high.</param>
    /// <param name="name">The button's name.</param>
    /// <param name="pressed">What pressing the button does.</param>
    /// <param name="showsName">Whether the name shows beside the icon, not in a tooltip.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The button's node, or a node holding the button and its tooltip.</returns>
    public static Node ToolbarButton(HL.Toolbar toolbar, SvgDocument icon, string name, Action pressed, bool showsName = false, Func<bool>? disabled = null)
    {
        var look = Filled(showsName ? Face(name, icon) : Box().MinW(34).Px(4).Child(Glyph(icon)), AdwButtonStyle.Flat).FlexNone().Label(name);
        var button = toolbar.Button(look, disabled).OnClick(_ => pressed());
        return showsName ? button : Tooltip(button, name);
    }

    /// <summary>Builds a line between groups of a toolbar's buttons.</summary>
    /// <param name="toolbar">The toolbar the line is in.</param>
    /// <returns>The line's node.</returns>
    public static Node ToolbarSeparator(HL.Toolbar toolbar) =>
        toolbar.Separator(Div().W(1).SelfStretch().FlexNone().Bg(static t => t.Border));

    /// <summary>Builds a header bar, as libadwaita draws one: a title in the middle, what the app puts on either side of it, and the buttons that minimize, maximize and close the window.</summary>
    /// <remarks>
    /// <para>For a window made with <see cref="TitleBarStyle.Hidden"/>, which on Linux has no title bar at all. Dragging it
    /// moves the window.</para>
    /// <para>A window that can't be resized has no button to maximize it. GNOME shows only the button that closes, unless
    /// the person asks for the others; the bar has all three, because a double click on it doesn't maximize a window on Linux.</para>
    /// <para>Where the window keeps its own buttons over its content, as on macOS, the bar leaves them room and draws none.</para>
    /// </remarks>
    /// <param name="window">The window the bar is for; <see langword="null"/> for a bar without the window's buttons, such as the one over a sidebar.</param>
    /// <param name="title">A function that gives the title, read as a signal.</param>
    /// <param name="start">Builds what the bar holds at its start, such as a button that adds something; <see langword="null"/> for nothing.</param>
    /// <param name="end">Builds what the bar holds before the window's buttons, such as the main menu's; <see langword="null"/> for nothing.</param>
    /// <param name="close">What the close button does, where the app asks before closing; <see langword="null"/> to close the window.</param>
    /// <returns>The bar's node.</returns>
    public static Node HeaderBar(PlatformWindow? window, Func<string> title, Func<Node>? start = null, Func<Node>? end = null, Action? close = null)
    {
        var bar = Bar(title, start, end, out var after);
        if (window is null)
        {
            return bar;
        }

        if (window.WindowControls is { } own)
        {
            return bar.Pl(own.Right);
        }

        var maximized = Signal(window.State == WindowState.Maximized);
        void Changed() => maximized.Value = window.State == WindowState.Maximized;
        window.StateChanged += Changed;
        OnCleanup(() => window.StateChanged -= Changed);
        Controls(after, () => maximized.Value, window.Minimize, window.Resizable ? window.ToggleMaximized : null, close ?? window.Close);
        return bar;
    }

    internal static Node Bar(Func<string> title, Func<Node>? start, Func<Node>? end, out Node after)
    {
        var before = Div().Flex1().MinW(0).FlexRow().ItemsCenter().Gap(6);
        after = Div().Flex1().MinW(0).FlexRow().ItemsCenter().JustifyEnd().Gap(6);
        if (start is not null)
        {
            before.Child(start());
        }

        if (end is not null)
        {
            after.Child(end());
        }

        return Div().FlexNone().FlexRow().ItemsCenter().MinH(46).P(6).Gap(6).WindowDrag().Children(
            before, Text(title).Bold().FlexShrink(1).MinW(0).Px(12).Truncate(), after);
    }

    internal static void Controls(Node into, Func<bool> maximized, Action minimize, Action? maximize, Action close)
    {
        var row = Div().FlexNone().FlexRow().ItemsCenter().Gap(3).Child(Control(Glyphs.Minimize, "Minimize", minimize));
        if (maximize is not null)
        {
            row.Children(
                Control(Glyphs.Maximize, "Maximize", maximize).Hidden(maximized),
                Control(Glyphs.Restore, "Restore", maximize).Hidden(() => !maximized()));
        }

        into.Child(row.Child(Control(Glyphs.Close, "Close", close)));
    }

    /// <summary>One of a window's buttons: a circle 24 pixels across in the middle of 34 that take the pointer.</summary>
    static Node Control(SvgDocument glyph, string name, Action pressed) =>
        Eased(Div().Size(24).M(5).FlexNone().RoundedFull().HitOutset(5, 5).FlexRow().ItemsCenter().JustifyCenter().Bg(AdwColors.Share10)
            .Hover(static s => s.Bg(AdwColors.Share15))
            .Active(static s => s.Bg(AdwColors.Share30)))
            .Role(Role.Button).Label(name).Child(Glyph(glyph)).OnClick(_ => pressed()).Focusable(false).KeepsFocus();
}
