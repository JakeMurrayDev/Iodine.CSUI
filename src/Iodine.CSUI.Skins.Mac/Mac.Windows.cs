using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Mac;

public static partial class Mac
{
    const float GripWidth = 7;

    /// <summary>Builds two panes side by side, or one over the other, with a thin divider between them that sizes one by a drag, as AppKit's split view does.</summary>
    /// <remarks>
    /// The other pane takes the room left. Where there is too little for both, the sized pane gives way down to
    /// <paramref name="least"/>. The divider takes focus, and the arrow keys move it by 10 points.
    /// </remarks>
    /// <param name="first">The pane at the start, or at the top.</param>
    /// <param name="second">The pane at the end, or at the bottom.</param>
    /// <param name="size">The signal that holds the sized pane's width, or its height, in points.</param>
    /// <param name="least">The least size it may have.</param>
    /// <param name="most">The most size it may have.</param>
    /// <param name="label">What the divider sizes, for assistive technology.</param>
    /// <param name="orientation">Which way the panes follow each other.</param>
    /// <param name="sizesSecond">Whether <paramref name="size"/> is the second pane's, not the first's.</param>
    /// <returns>A node holding both panes, which fills the node it is in unless the app sizes it.</returns>
    public static Node SplitView(Node first, Node second, Signal<float> size, float least, float most, string label,
        Orientation orientation = Orientation.Horizontal, bool sizesSecond = false)
    {
        bool across = orientation == Orientation.Horizontal;
        float start = 0;
        int toward = (sizesSecond ? -1 : 1) * (across && Mirrored ? -1 : 1);
        Node before = Pane(first), after = Pane(second), sized = sizesSecond ? after : before, other = sizesSecond ? before : after;
        other.Flex1();
        _ = across
            ? sized.Bind(() => size.Value, static (n, v) => n.W(v)).FlexShrink(1).MinW(least)
            : sized.Bind(() => size.Value, static (n, v) => n.H(v)).FlexShrink(1).MinH(least);

        void To(float points) => size.Value = Math.Clamp(points, least, most);
        var grip = Div().Absolute().Focusable().FocusRing(false).Role(Role.Slider).Label(label).AccessOrientation(orientation).Range(() => size.Value, least, most)
            .When(NodeStates.FocusVisible, static s => s.Bg(static t => t.Accent.WithAlpha(0.5f)))
            .OnPan(
                e =>
                {
                    if (e.Phase == PanPhase.Began)
                    {
                        var box = sized.WindowBounds().Box;
                        start = across ? box.Width : box.Height;
                    }

                    To(start + (toward * (across ? e.Moved.X : e.Moved.Y)));
                    return true;
                },
                orientation)
            .OnKeyDown(k =>
            {
                int step = (k.Key, across) switch
                {
                    (Key.Right, true) or (Key.Down, false) => 10,
                    (Key.Left, true) or (Key.Up, false) => -10,
                    _ => 0,
                };
                if (step == 0 || k.Modifiers != Modifiers.None)
                {
                    return false;
                }

                To(size.Peek() + (toward * step));
                return true;
            });
        _ = across
            ? grip.Top(0).Bottom(0).Start(-(GripWidth + 1) / 2).W(GripWidth).Cursor(CursorStyle.ResizeEW)
            : grip.Start(0).End(0).Top(-(GripWidth + 1) / 2).H(GripWidth).Cursor(CursorStyle.ResizeNS);
        var line = Div().FlexNone().Bg(MacColors.Separator);
        _ = across ? line.W(1) : line.H(1);
        var root = Div().SizeFull().MinW(0).MinH(0);
        return (across ? root.FlexRow() : root.FlexCol()).Children(before, line, after.Child(grip));
    }

    static Node Pane(Node content) => Div().FlexCol().MinW(0).MinH(0).Child(Div().FlexCol().Flex1().MinW(0).MinH(0).OverflowHidden().Child(content));

    /// <summary>Builds a window's sidebar over a tree: headings over the items they hold, any of which may hold others, in AppKit's source list style.</summary>
    /// <remarks>
    /// A root with children is a heading, drawn small and gray with a chevron that hides and shows what is under it; a
    /// root without is an item like the others. Rows are made only for the items in view and reused, so
    /// <paramref name="content"/> reads its item in bindings. The sidebar draws the background of one in an opaque window;
    /// give it a transparent one where the window's own material should show through.
    /// </remarks>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="tree">The tree, which holds the items, the selection and which items are expanded.</param>
    /// <param name="content">Builds a row's content, such as an icon and a title.</param>
    /// <returns>The sidebar's node, a scroll view that fills the node it is in unless the app sizes it.</returns>
    public static Node Sidebar<T, TKey>(HL.Tree<T, TKey> tree, Func<VirtualRow<T>, Node> content)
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
            return tree.Item(Row(Div()).H(28).Px(6).Ps(() => 6 + indent.Value).Gap(4)
                .Bind(() => heading.Value, static (n, on) => n.TextSize(on ? 11 : 13).Weight(on ? FontWeight.SemiBold : FontWeight.Normal))
                .TextColor(t => heading.Value ? MacColors.SecondaryLabel(t) : t.Text)
                .Children(
                    Div().FlexNone().Hidden(() => heading.Value).Child(Chevron()),
                    Div().Flex1().MinW(0).FlexRow().ItemsCenter().Child(content(row)),
                    Div().FlexNone().Hidden(() => !heading.Value).Child(Chevron())), row);
        });
        tree.Layout = rows;
        Node root = rows;
        return tree.Root(root.SizeFull().FixedTextSize().P(8).Bg(MacColors.Panel));
    }

    /// <summary>Builds the toolbar at the top of a window, 52 points high, which drags the window where nothing else is.</summary>
    /// <remarks>
    /// Make its buttons with <see cref="ToolbarButton"/>. In a window made with <see cref="TitleBarStyle.Hidden"/> the
    /// toolbar over the window's own buttons leaves them room with <c>.Ps(window.WindowControls?.Right + 12 ?? 12)</c>.
    /// </remarks>
    /// <param name="toolbar">The toolbar, whose arrow keys move between its buttons.</param>
    /// <param name="items">What it holds, in order.</param>
    /// <returns>The toolbar's node.</returns>
    public static Node Toolbar(HL.Toolbar toolbar, params ReadOnlySpan<Node> items) =>
        toolbar.Root(Div().H(52).FlexNone().Px(12).Gap(6).FlexRow().ItemsCenter().FixedTextSize().WindowDrag().Children(items));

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
