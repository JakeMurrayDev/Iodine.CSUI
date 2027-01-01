using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.iOS;

public static partial class Ios
{
    /// <summary>Builds a list of sections, one under the other on the page's gray, as a <c>UICollectionView</c> draws one of its list styles.</summary>
    /// <remarks>
    /// <para><c>Ios.List(IosListStyle.InsetGrouped, () => Ios.Section("Sound", null, Ios.Row("Ringtone")), …)</c>. Each section is
    /// given as a function, so that what is built in it knows the list's style.</para>
    /// <para>The list is as high as its rows and doesn't scroll by itself: put it in a page or in a node
    /// of the app's with <c>OverflowYScroll()</c>. The up and down arrows go from row to row on a hardware keyboard.</para>
    /// </remarks>
    /// <param name="style">How the sections are drawn.</param>
    /// <param name="sections">Builds each section, in order.</param>
    /// <returns>The list's node, as wide as what it is in.</returns>
    public static Node List(IosListStyle style, params ReadOnlySpan<Func<Node>> sections)
    {
        var look = ListLook.Of(style);
        var list = OnPage(Font(Div(), IosTextStyle.Body).FlexCol().WFull().FlexShrink(0), look);
        var begun = new ListBegun();
        float More() => SideOf(list) - BarSide;
        if (style == IosListStyle.InsetGrouped)
        {
            list.Bind(More, static (n, more) => n.Px(more));
        }

        Func<float>? inRows = look.Side > 0 ? null : More;
        foreach (var section in sections)
        {
            list.Child(Provide(ListLook.Current, style, () => Provide(ListLook.More, inRows, () => Provide(ListLook.Begun, begun, section))));
        }

        return ArrowKeys(list);
    }

    /// <summary>Builds a list of any length, with rows only for the items in view.</summary>
    /// <remarks>
    /// It is a scroll view of its own, without sections. The list box holds the selection, and its arrows, typing and
    /// <see cref="HL.ListBox{TKey}.OnAction"/> work as in every list box; its <see cref="HL.ListBox{TKey}.Layout"/> scrolls to an
    /// item. Rows are used again as the list scrolls, so <paramref name="row"/> reads its item in bindings.
    /// </remarks>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <typeparam name="TKey">The type of the key that names an item.</typeparam>
    /// <param name="style">How the rows are drawn: <see cref="IosListStyle.Plain"/> or <see cref="IosListStyle.Sidebar"/>.</param>
    /// <param name="list">The list box, which holds the items' keys, the selection and what an action does.</param>
    /// <param name="items">The items, in the order of the list box's keys.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="rowHeight">The height of every row in points. It is the same for all and doesn't change, so leave room for the text size the person has.</param>
    /// <param name="row">Builds a row, with <see cref="Row(Node, IosAccessory)"/>.</param>
    /// <returns>The list's node, a scroll view.</returns>
    public static Node List<T, TKey>(IosListStyle style, HL.ListBox<TKey> list, Func<IReadOnlyList<T>> items, Func<T, TKey> key, float rowHeight,
        Func<VirtualRow<T>, Node> row)
        where T : notnull
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(list);
        var look = ListLook.Of(style);
        return Provide(ListLook.Current, style, () =>
        {
            Node root = default;
            Func<float>? inRows = look.Side > 0 ? null : () => SideOf(root) - BarSide;
            root = Provide(ListLook.More, inRows, () =>
            {
                var rows = VirtualList(items, rowHeight, r =>
                {
                    var parts = new RowParts();
                    var node = Provide(ListLook.Parts, parts, () => row(r));
                    if (parts.Swipe is { } swipe)
                    {
                        r.OnLeave(swipe.Leave);
                    }

                    return list.Item(node.H(rowHeight), r, key);
                });
                list.Layout = rows;
                return rows;
            });
            return list.Root(OnPage(Font(root, IosTextStyle.Body).WFull().Px(look.Side), look));
        });
    }

    /// <summary>Fills a list with its page's color, or the whole page it is in, which goes on above and below it.</summary>
    static Node OnPage(Node list, ListLook look)
    {
        if (PageBar.Current.Value is not { } page)
        {
            return list.Bg(look.Page);
        }

        page.Ground.Value = look.Page;
        return list;
    }

    /// <summary>Builds a section of a list: a header, a group of rows with lines between them, and a footer.</summary>
    /// <remarks>
    /// Outside an <see cref="List(IosListStyle, ReadOnlySpan{Func{Node}})"/> it is drawn as an inset group. VoiceOver reads the header as a heading. The last
    /// row that shows has no line under it, so rows may be hidden.
    /// </remarks>
    /// <param name="header">What the section is called; <see langword="null"/> for no header.</param>
    /// <param name="footer">What there is to say about the rows, under them; <see langword="null"/> for no footer.</param>
    /// <param name="rows">The rows: <see cref="Row(string, string, Func{string}, SvgDocument, IosAccessory, Node, Node, Func{bool}, Action)"/>, or any node of the app's.</param>
    /// <returns>The section's node.</returns>
    public static Node Section(string? header, string? footer, params ReadOnlySpan<Node> rows) =>
        Section(header, footer, Div().Children(rows));

    /// <summary>Builds a section with a row for each item of a collection.</summary>
    /// <remarks>
    /// <para>A row is built once for each item and kept while the item stays. For thousands of items use the list that has rows
    /// only for what shows, <see cref="List{T, TKey}(IosListStyle, HL.ListBox{TKey}, Func{IReadOnlyList{T}}, Func{T, TKey}, float, Func{VirtualRow{T}, Node})"/>.</para>
    /// <para>With <paramref name="onDelete"/> a row swiped aside can be deleted, at any time. While <paramref name="editing"/>, a red
    /// button before each row does so too, and with <paramref name="onMove"/> the lines at its end drag it to another place. A row
    /// given <see cref="SwipeActions"/> of its own keeps those, and the red button opens them. VoiceOver offers the same as
    /// actions of the row, and on a hardware keyboard Option with the up and down arrows moves it.</para>
    /// </remarks>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="items">A function that gives the items, read as a signal.</param>
    /// <param name="row">Builds an item's row.</param>
    /// <param name="header">What the section is called; <see langword="null"/> for no header.</param>
    /// <param name="footer">What there is to say about the rows, under them; <see langword="null"/> for no footer.</param>
    /// <param name="editing">Whether the rows show what deletes and moves them, read as a signal; <see langword="null"/> for never.</param>
    /// <param name="onDelete">Takes an item away; <see langword="null"/> if rows can't be deleted.</param>
    /// <param name="onMove">Moves the item at the first place to the second, once it is let go; <see langword="null"/> if rows can't be moved.</param>
    /// <returns>The section's node.</returns>
    public static Node Section<T>(Func<IReadOnlyList<T>> items, Func<T, Node> row, string? header = null, string? footer = null,
        Func<bool>? editing = null, Action<T>? onDelete = null, Action<int, int>? onMove = null)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(row);
        var group = Div();
        if (onDelete is null && onMove is null && editing is null)
        {
            return Section(header, footer, group.For(items, row));
        }

        var edits = new ListEdits<T>(group, items, row, editing, onDelete, onMove, ListLook.Of(ListLook.Current.Value), Mirrored);
        return Section(header, footer, edits.Rows());
    }

    static Node Section(string? header, string? footer, Node group)
    {
        var look = ListLook.Of(ListLook.Current.Value);
        bool first = ListLook.Begun.Value is { HasSection: false };
        if (ListLook.Begun.Value is { } begun)
        {
            begun.HasSection = true;
        }

        var section = Div().FlexCol().FlexShrink(0).Pt(look.Above + (header is null ? first ? 2 * look.Open : look.Open : 0)).Pb(footer is null ? look.Close : 0);
        group.FlexCol().Mx(look.Side).Bg(look.Group).Role(Role.List);
        if (look.Style == IosListStyle.InsetGrouped)
        {
            Corners(group, Radius).OverflowHidden();
        }

        if (header is not null)
        {
            var title = InMargins(Lined(Text(header), IosTextStyle.Body), look).Py(look.HeaderPad).TextColor(IosColors.SecondaryLabel).Heading(2);
            section.Child(look.Style == IosListStyle.Sidebar ? title.Medium() : title.SemiBold());
            group.LabelledBy(title);
        }

        section.Child(group);
        if (look.Style == IosListStyle.Grouped)
        {
            group.Children(Hairline().Top(0), Hairline().Bottom(0));
        }

        if (footer is not null)
        {
            section.Child(InMargins(Lined(Text(footer), IosTextStyle.Footnote), look).Pt(8).Pb(6.33f).TextColor(IosColors.SecondaryLabel));
        }

        return section;
    }

    /// <summary>Puts a header or a footer above the rows' text.</summary>
    static Node InMargins(Node text, ListLook look)
    {
        float side = look.Side + look.Pad;
        return ListLook.More.Value is { } more ? text.Bind(more, (n, extra) => n.Px(side + extra)) : text.Px(side);
    }

    /// <summary>The corners of an inset group.</summary>
    internal const float Radius = 26;

    /// <summary>Builds a row of a list: a title, what more there is to say, and what stands at its end, as <c>UIListContentConfiguration</c> places them.</summary>
    /// <remarks>
    /// <para>The app gives it a click handler as it would any node, and the row turns gray while it is pressed:
    /// <c>Ios.Row("Ringtone", value: () => ringtone.Value, accessory: IosAccessory.Chevron).OnClick(_ => path.Push(…))</c>.</para>
    /// <para>The text takes as many lines as it needs. At the largest text sizes the value goes under the title. For a title
    /// that changes, or more lines than two, use <see cref="Row(Node, IosAccessory)"/>.</para>
    /// </remarks>
    /// <param name="title">What the row is about.</param>
    /// <param name="subtitle">A second line under the title, smaller and gray; <see langword="null"/> for none.</param>
    /// <param name="value">A function that gives what is set, at the row's end, read as a signal; <see langword="null"/> for none.</param>
    /// <param name="icon">A picture before the title, drawn in the tint; <see langword="null"/> for none.</param>
    /// <param name="accessory">What stands at the row's end.</param>
    /// <param name="image">A node of the app's in the icon's place, such as a photo; <see langword="default"/> for none.</param>
    /// <param name="control">A control at the row's end, such as a switch, which takes the title as its name; <see langword="default"/> for none.</param>
    /// <param name="selected">Whether the row is selected, read as a signal; <see langword="null"/> for a row that can't be.</param>
    /// <param name="onInfo">What a button at the row's end does that tells more about it; <see langword="null"/> for no such button.</param>
    /// <returns>The row's node.</returns>
    public static Node Row(string title, string? subtitle = null, Func<string>? value = null, SvgDocument? icon = null, IosAccessory accessory = IosAccessory.None,
        Node image = default, Node control = default, Func<bool>? selected = null, Action? onInfo = null)
    {
        var look = ListLook.Of(ListLook.Current.Value);
        var name = Lined(Text(title), IosTextStyle.Body);
        if (control.IsAlive)
        {
            control.LabelledBy(name);
        }

        var lines = Div().FlexCol().JustifyCenter().Py(look.Style == IosListStyle.Sidebar && subtitle is not null ? 4 : look.RowPad).Child(name);
        if (subtitle is not null)
        {
            lines.Child(Lined(Text(subtitle), look.Subtitle).Weight(FontWeight.Normal).TextColor(IosColors.SecondaryLabel));
        }

        return Row(look, lines, value is null ? default : Lined(Text(value), IosTextStyle.Body), icon, accessory, image, control, selected, onInfo);
    }

    /// <summary>Builds a row around content of the app's own, with a list's margins, line and pressed look.</summary>
    /// <remarks>
    /// The content is as wide as the row leaves it, and is given its own space above and below. A row given
    /// <c>Selected(…)</c> looks selected while it is.
    /// </remarks>
    /// <param name="content">What the row shows.</param>
    /// <param name="accessory">What stands at the row's end.</param>
    /// <returns>The row's node.</returns>
    public static Node Row(Node content, IosAccessory accessory) =>
        Row(ListLook.Of(ListLook.Current.Value), Div().FlexCol().JustifyCenter().Child(content), default, null, accessory, default, default, null, null);

    static Node Row(ListLook look, Node lines, Node value, SvgDocument? icon, IosAccessory accessory, Node image, Node control, Func<bool>? selected, Action? onInfo)
    {
        bool pictured = icon is not null || image.IsAlive;
        var content = Div().FlexRow().ItemsCenter().Px(look.Pad).MinH(() => look.RowHeight(Preferences.TextScale));
        var more = ListLook.More.Value;
        if (more is not null)
        {
            content.Bind(more, static (n, extra) => n.Mx(extra));
        }

        if (pictured)
        {
            content.Child(Div().FlexNone().FlexRow().JustifyCenter().Me(look.ImageGap).MinW(() => look.ImageWidth(Preferences.TextScale))
                .Child(icon is null ? image : Svg(icon).FlexNone().AccessibilityHidden().Size(() => ListLook.IconSize(Preferences.TextScale)).TextColor(static t => t.Accent)));
        }

        lines.Flex1().MinW(0);
        if (value.IsAlive)
        {
            value.TextColor(IosColors.SecondaryLabel).FlexNone().MaxW(Length.Fraction(0.6f));
            content.Child(Div().Flex1().MinW(0).ItemsCenter().GapX(8).Children(lines, value)
                .Bind(static () => Preferences.TextScale >= LargestText, (n, large) =>
                {
                    _ = large ? n.FlexCol().ItemsStretch() : n.FlexRow().ItemsCenter();
                    lines.Pb(large ? 4 : look.RowPad);
                    value.MaxW(large ? Length.Full : Length.Fraction(0.6f)).Pb(large ? look.RowPad : 0);
                }));
        }
        else
        {
            content.Child(lines);
        }

        if (control.IsAlive)
        {
            content.Child(control.FlexNone().Ms(8));
        }

        if (accessory == IosAccessory.Chevron)
        {
            content.Child(Glyph(ScreenGlyphs.Forward, IosTextStyle.Body, 0.8235f).Ms(8).TextColor(IosColors.TertiaryLabel).Transform(Mirrored ? Transform.Scale(-1, 1) : Transform.Identity));
        }
        else if (accessory == IosAccessory.Checkmark)
        {
            content.Child(Glyph(ScreenGlyphs.Check, IosTextStyle.Body).Ms(8).Me(3.5f).TextColor(static t => t.Accent)
                .Opacity(selected is null ? static () => 1 : () => selected() ? 1 : 0));
        }

        if (onInfo is not null)
        {
            content.Child(Div().FlexNone().Ms(8).Me(1).HitOutset(12, 12).Label(IosStrings.MoreInfo).OnClick(_ => onInfo())
                .TextColor(static t => t.Accent).Active(static s => s.TextColor(static t => Themed.Pressed(t, t.Accent)))
                .Child(Glyph(ScreenGlyphs.Info, IosTextStyle.Body, 1.294f)));
        }

        if (ListLook.Parts.Value is { } parts)
        {
            parts.HasEnd = accessory != IosAccessory.None || value.IsAlive || control.IsAlive || onInfo is not null;
        }

        var row = Div().FlexNone().DefaultRole(Role.ListItem).Child(content).Active(static s => s.Bg(IosColors.SystemGray4));
        if (control.IsAlive || onInfo is not null)
        {
            row.Role(Role.ListItem);
        }

        if (look.Style == IosListStyle.Sidebar)
        {
            Capsule(row);
        }
        else
        {
            row.Child(Hairline().Bottom(0).Bind(() => (look.TextStart(pictured, Preferences.TextScale), more?.Invoke() ?? 0),
                (n, at) => n.Start(at.Item1 + at.Item2).End(look.Pad + at.Item2)).Hidden(() => IsLast(row)));
        }

        if (accessory != IosAccessory.Checkmark)
        {
            row.When(NodeStates.Selected, look.Style == IosListStyle.Sidebar ? static s => s.Bg(IosColors.SystemGray5).SemiBold() : static s => s.Bg(IosColors.SystemGray4));
        }

        return selected is null ? row : row.Selected(selected);
    }

    /// <summary>The text scale from which UIKit calls a text size an accessibility size, and puts what was side by side one under the other.</summary>
    internal const float LargestText = 1.6f;

    /// <summary>
    /// Text as a <c>UILabel</c> has it, whose lines are as high as the font's own. <see cref="Font(Node, IosTextStyle)"/> has
    /// the longer way from line to line of the text styles, which UIKit keeps for running text. It lies at the side where reading starts in the app, whatever language it is in.
    /// </summary>
    static Node Lined(Node text, IosTextStyle style) => text.FixedTextSize().TextAlign(Mirrored ? TextAlign.Right : TextAlign.Left).Bind(static () => Preferences.TextScale, (n, scale) =>
    {
        float size = TextSizes.Of(style, scale);
        n.TextSize(size).Leading(TextSizes.Height(style, scale) / size).Tracking(TextSizes.Tracking(size));
    });

    static Node Hairline() => Div().Absolute().Start(0).End(0).H(1).Bg(static t => t.Border).PointerPassThrough();

    /// <summary>Whether nothing of a row's group shows under it. The boxes say so, which hold for rows that come, go and hide.</summary>
    static bool IsLast(Node row)
    {
        var box = row.BoundsIn();
        var group = row.Parent;
        if (!group.IsAlive)
        {
            return true;
        }

        box = row.BoundsIn(group);
        return box.Y + box.Height > group.BoundsIn(group).Height - 0.5f;
    }

    /// <summary>Has the up and down arrows go from row to row, as they do in UIKit's lists.</summary>
    static Node ArrowKeys(Node list) => list.OnKeyDown(e =>
    {
        if (e.Key is not (Key.Up or Key.Down) || e.Modifiers != Modifiers.None)
        {
            return false;
        }

        var focused = list.FocusedInWindow();
        var next = focused.IsAlive ? focused.NextTabStop(backward: e.Key == Key.Up) : default;
        if (!next.IsAlive || !list.Contains(next))
        {
            return false;
        }

        next.Focus();
        next.ScrollIntoView();
        return true;
    });
}
