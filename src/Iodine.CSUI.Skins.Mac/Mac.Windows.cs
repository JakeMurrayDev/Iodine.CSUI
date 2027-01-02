using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Mac;

public static partial class Mac
{
    /// <summary>Builds two panes side by side, or one over the other, with a thin divider between them that sizes one by a drag, as AppKit's split view does.</summary>
    /// <remarks>
    /// <para>Each pane fills its side, and the one not sized takes the room left. Where there is too little for both, it gives way
    /// down to <paramref name="leastOther"/>, then the sized one down to <paramref name="least"/>. The divider takes focus: the
    /// arrow keys move it by 10 points, Home and End go to the limits, and a double click goes back to <paramref name="usual"/>.</para>
    /// <para>A pane may hold another of these, which this one knows nothing of. So the least of that pane has to cover the leasts of both
    /// panes in it and the divider between them, which is 1 point wide: <paramref name="least"/> if it is the sized one, otherwise
    /// <paramref name="leastOther"/>, whose default doesn't. With less, what is in it runs out of it at the end and is cut off.</para>
    /// </remarks>
    /// <param name="first">The pane at the start, or at the top.</param>
    /// <param name="second">The pane at the end, or at the bottom.</param>
    /// <param name="size">The signal that holds the sized pane's width, or its height, in points.</param>
    /// <param name="least">The least size it may have.</param>
    /// <param name="most">The most size it may have; <see langword="null"/> for all but what <paramref name="leastOther"/> keeps for the other.</param>
    /// <param name="label">What the divider sizes, for assistive technology.</param>
    /// <param name="orientation">Which way the panes follow each other.</param>
    /// <param name="sizesSecond">Whether <paramref name="size"/> is the second pane's, not the first's.</param>
    /// <param name="usual">The size a double click goes back to; <see langword="null"/> for the one <paramref name="size"/> holds as this is built.</param>
    /// <param name="leastOther">The least size the other pane may have; <see langword="null"/> for as much as <paramref name="least"/>.</param>
    /// <returns>A node holding both panes, which fills the node it is in unless the app sizes it.</returns>
    public static Node SplitView(Node first, Node second, Signal<float> size, float least, float? most, string label,
        Orientation orientation = Orientation.Horizontal, bool sizesSecond = false, float? usual = null, float? leastOther = null)
    {
        var splitter = new HL.Splitter(size)
        {
            Min = least, Max = most ?? float.PositiveInfinity, MinRest = leastOther ?? least, Usual = usual ?? size.Peek(), Orientation = orientation, SizesSecond = sizesSecond,
        };
        var line = splitter.Handle(Div().Bg(MacColors.Separator).Label(label));
        _ = orientation == Orientation.Horizontal ? line.W(1) : line.H(1);
        Node before = Side(first), after = Side(second);
        _ = sizesSecond ? (splitter.Rest(before), splitter.Pane(after)) : (splitter.Pane(before), splitter.Rest(after));
        return splitter.Root(Div().SizeFull().MinW(0).MinH(0)).Children(before, line, after);

        static Node Side(Node content) => Div().FlexCol().MinW(0).MinH(0).OverflowHidden().Child(content.Flex1().MinH(0));
    }

    /// <summary>Builds a window's sidebar over a tree: headings over the items they hold, any of which may hold others, in AppKit's source list style.</summary>
    /// <remarks>
    /// A root with children is a heading, drawn small and gray with a chevron that hides and shows what is under it; a
    /// root without is an item like the others. Rows are made only for the items in view and reused, so
    /// <paramref name="content"/> reads its item in bindings. The sidebar draws the background of one in an opaque window;
    /// give it a transparent one where the window's own material should show through. Put a <see cref="TitleBar"/> over it
    /// where it reaches the top of a window that hides its own.
    /// </remarks>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="tree">The tree, which holds the items, the selection and which items are expanded.</param>
    /// <param name="content">Builds a row's content, such as its title, after the icon.</param>
    /// <param name="icon">
    /// Gives an item's icon, drawn 16 points high in the row's text color and read as a signal; <see langword="null"/>, as its
    /// result too, for none, where the content begins. Keep each drawing rather than parsing it here.
    /// </param>
    /// <returns>The sidebar's node, a scroll view that fills the node it is in unless the app sizes it.</returns>
    public static Node Sidebar<T, TKey>(HL.Tree<T, TKey> tree, Func<VirtualRow<T>, Node> content, Func<T, SvgDocument?>? icon = null)
        where T : notnull
        where TKey : notnull
    {
        var items = tree.Items;
        var rows = VirtualList(() => items.Items, 28, row =>
        {
            int At() => items.IndexOf(items.KeyOf(row.Item));
            var heading = Memo(() => At() is >= 0 and var i && items.LevelAt(i) == 0 && items.HasChildrenAt(i));
            var indent = Memo(() => At() is >= 0 and var i ? Math.Max(0, items.LevelAt(i) - 1) * 14f : 0);
            float closed = Mirrored ? 180 : 0;
            Node Chevron() => tree.Toggle(Div().Size(18).FlexNone().FlexRow().ItemsCenter().JustifyCenter().TextColor(MacColors.SecondaryLabel)
                .Child(Svg(Glyphs.Right).Size(12).Transform(() => Transform.Rotate(items.IsExpanded(items.KeyOf(row.Item)) ? 90 : closed))), row);
            var body = Div().Flex1().MinW(0).FlexRow().ItemsCenter();
            if (icon is not null)
            {
                body.Gap(6).Child(Svg(() => icon(row.Item)).Size(16).FlexNone().AccessibilityHidden().Hidden(() => icon(row.Item) is null));
            }

            return tree.Item(Row(Div()).H(28).Px(6).Ps(() => 6 + indent.Value).Gap(4)
                .Bind(() => heading.Value, static (n, on) => n.TextSize(on ? 11 : 13).Weight(on ? FontWeight.SemiBold : FontWeight.Normal))
                .TextColor(t => heading.Value ? MacColors.SecondaryLabel(t) : t.Text)
                .Children(
                    Div().FlexNone().Hidden(() => heading.Value).Child(Chevron()),
                    body.Child(content(row)),
                    Div().FlexNone().Hidden(() => !heading.Value).Child(Chevron())), row);
        });
        tree.Layout = rows;
        Node root = rows;
        return tree.Root(root.SizeFull().FixedTextSize().P(8).Bg(MacColors.Panel));
    }

    /// <summary>Builds the top of a window that hides its own title bar, 52 points high as <see cref="Toolbar"/> is, which drags the window where nothing else is.</summary>
    /// <remarks>
    /// <para>For a window made with <see cref="TitleBarStyle.Hidden"/>. It goes in the corner where the window's buttons are, over
    /// a sidebar or across the window, and keeps what it holds clear of them. In full screen, where macOS takes them away, what
    /// it holds moves into their place. A double click does what one on a title bar does.</para>
    /// <para>On Windows and Linux such a window has no buttons of its own, and the bar draws the three as AppKit does.</para>
    /// </remarks>
    /// <param name="window">The window the bar is for; <see langword="null"/> for a bar that leaves no room, such as one a test shows.</param>
    /// <param name="items">What it holds, in order, such as a title or a toolbar; nothing over a sidebar.</param>
    /// <returns>The bar's node.</returns>
    public static Node TitleBar(PlatformWindow? window, params ReadOnlySpan<Node> items)
    {
        if (window is not { TitleBar: TitleBarStyle.Hidden } || OperatingSystem.IsIOS() || OperatingSystem.IsAndroid())
        {
            return Bar(items);
        }

        if (!OperatingSystem.IsMacOS())
        {
            return Lit(Lights(window.Close, window.Minimize, window.Resizable ? window.ToggleMaximized : null), items);
        }

        var full = Signal(window.State == WindowState.FullScreen);
        void Changed() => full.Value = window.State == WindowState.FullScreen;
        window.StateChanged += Changed;
        OnCleanup(() => window.StateChanged -= Changed);
        return Cleared(Bar(items), () => full.Value ? null : window.WindowControls);
    }

    static Node Bar(ReadOnlySpan<Node> items) =>
        Div().H(52).FlexNone().Px(12).Gap(6).FlexRow().ItemsCenter().FixedTextSize().WindowDrag().Children(items);

    /// <summary>A bar whose items stay clear of the window's buttons. AppKit has them at the left, whichever way the app reads.</summary>
    internal static Node Cleared(Node bar, Func<Bounds?> buttons) => bar.Pl(() => (buttons()?.Right ?? 0) + 12);

    /// <summary>A bar with buttons it draws itself before its items.</summary>
    internal static Node Lit(Node lights, ReadOnlySpan<Node> items) => Bar([lights, .. items]).Ps(9);

    static readonly SvgDocument s_close = SvgDocument.Parse(
        """<svg viewBox="0 0 14 14"><path d="M4.4 4.4 L9.6 9.6 M9.6 4.4 L4.4 9.6" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round"/></svg>""");

    static readonly SvgDocument s_minimize = SvgDocument.Parse(
        """<svg viewBox="0 0 14 14"><path d="M3.8 7 L10.2 7" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round"/></svg>""");

    static readonly SvgDocument s_zoom = SvgDocument.Parse(
        """<svg viewBox="0 0 14 14"><path d="M4.2 6 L4.2 9.8 L8 9.8 Z M6 4.2 L9.8 4.2 L9.8 8 Z" fill="currentColor"/></svg>""");

    /// <summary>
    /// A window's close, minimize and zoom buttons, 14 points across and 23 apart as AppKit has them: gray while another window is
    /// the active one, and marked with what they do while the pointer is over any of them.
    /// </summary>
    internal static Node Lights(Action close, Action minimize, Action? zoom)
    {
        var active = Signal(true);
        var over = Signal(false);
        return Div().FlexNone().FlexRow().Gap(9).Pe(6).OnHover(on => over.Value = on).OnWindowActive(on => active.Value = on).Children(
            Light(s_close, "Close", 0xFF5F57, close),
            Light(s_minimize, "Minimize", 0xFEBC2E, minimize),
            Light(s_zoom, "Zoom", 0x28C840, zoom));

        Node Light(SvgDocument glyph, string name, uint color, Action? pressed) =>
            Div().Size(14).FlexNone().RoundedFull().HitOutset(4, 4).Role(Role.Button).Label(name)
                .Bg(t => pressed is not null && (active.Value || over.Value) ? Rgba.Hex(color) : MacColors.Pressed(t))
                .Child(Svg(glyph).Size(14).TextColor(Rgba.Black.WithAlpha(0.55f)).Opacity(() => pressed is not null && over.Value ? 1 : 0).AccessibilityHidden())
                .OnClick(_ => pressed?.Invoke()).Disabled(pressed is null).Focusable(false).KeepsFocus();
    }

    /// <summary>Builds the toolbar at the top of a window, 52 points high, which drags the window where nothing else is.</summary>
    /// <remarks>
    /// Make its buttons with <see cref="ToolbarButton"/>. In a window made with <see cref="TitleBarStyle.Hidden"/>, one that
    /// reaches the corner where the window's own buttons are goes in a <see cref="TitleBar"/>, which leaves them room:
    /// <c>Mac.TitleBar(window, Mac.Toolbar(bar, …).Flex1().Px(0))</c>.
    /// </remarks>
    /// <param name="toolbar">The toolbar, whose arrow keys move between its buttons.</param>
    /// <param name="items">What it holds, in order.</param>
    /// <returns>The toolbar's node.</returns>
    public static Node Toolbar(HL.Toolbar toolbar, params ReadOnlySpan<Node> items) =>
        toolbar.Root(Bar(items));

    /// <summary>Builds a toolbar's button: an icon with its name in a tooltip, and a background while the pointer is over it.</summary>
    /// <param name="toolbar">The toolbar the button is in.</param>
    /// <param name="icon">The icon, drawn 18 points high in the label color.</param>
    /// <param name="name">The button's name, for its tooltip and assistive technology.</param>
    /// <param name="pressed">What pressing the button does.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>A node holding the button and its tooltip.</returns>
    public static Node ToolbarButton(HL.Toolbar toolbar, SvgDocument icon, string name, Action pressed, Func<bool>? disabled = null) =>
        Tooltip(toolbar.Button(Div().W(34).H(28).FlexNone().Rounded(6).FlexRow().ItemsCenter().JustifyCenter().Label(name).ActivateOnEnter(false)
            .TextColor(MacColors.ToolbarLabel)
            .Hover(static s => s.Bg(MacColors.TertiaryFill))
            .Active(static s => s.Bg(MacColors.Fill))
            .When(NodeStates.Disabled, static s => s.TextColor(MacColors.TertiaryLabel).Bg(Rgba.Transparent))
            .Child(Svg(icon).Size(18)), disabled).OnClick(_ => pressed()), name);
}
