using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Linux;

public static partial class Adw
{
    /// <summary>Builds a boxed list: rows on a card, with a line between each two, as libadwaita draws one.</summary>
    /// <remarks>Make the rows with <see cref="ActionRow"/>, <see cref="SwitchRow"/>, <see cref="EntryRow"/> and <see cref="ExpanderRow"/>, or from any node.</remarks>
    /// <param name="rows">The rows, in order.</param>
    /// <returns>The list's node, which fills a column.</returns>
    public static Node BoxedList(params ReadOnlySpan<Node> rows)
    {
        var card = Div().FlexCol().Rounded(CardRadius).OverflowHidden().Bg(AdwColors.Card)
            .Bind(static () => (AdwColors.CardEdge(Themes.Current), Themes.Current.IsDark), static (n, look) => Lifted(n, look.Item1, look.IsDark));
        Lined(card, rows, static () => new Corners(CardRadius, CardRadius, CardRadius, CardRadius));
        return card;
    }

    const float CardRadius = 12;

    /// <summary>A card's edge and shadow. A dark card lets what is behind it through, a shadow included, so it has only its edge, drawn inside.</summary>
    static void Lifted(Node card, Rgba edge, bool dark)
    {
        if (dark)
        {
            card.Shadow(new BoxShadow(edge, default, 0, 1, Inset: true));
            return;
        }

        card.Shadow(
            new BoxShadow(edge, default, 0, 1),
            new BoxShadow(AdwColors.Ink.WithAlpha(0.07f), new Point(0, 1), 3, 1),
            new BoxShadow(AdwColors.Ink.WithAlpha(0.03f), new Point(0, 2), 6, 2));
    }

    /// <summary>Builds a group of settings: a title and a description over a boxed list, as libadwaita draws a preferences group.</summary>
    /// <param name="title">The group's title.</param>
    /// <param name="description">What the group is about, under its title; <see langword="null"/> for nothing.</param>
    /// <param name="rows">The group's rows, in order.</param>
    /// <returns>The group's node, which fills a column.</returns>
    public static Node PreferencesGroup(string title, string? description, params ReadOnlySpan<Node> rows)
    {
        var name = Text(title).Bold();
        var words = Div().FlexCol().Gap(6).Child(name);
        if (description is not null)
        {
            words.Child(Text(description).TextColor(static t => t.TextMuted));
        }

        return Div().FlexCol().Gap(12).Role(Role.Group).LabelledBy(name).Children(words, BoxedList(rows));
    }

    /// <summary>Builds a row of a boxed list: a title, what it says under it, and a control or an icon at its end, as libadwaita draws an action row.</summary>
    /// <param name="title">The row's title.</param>
    /// <param name="subtitle">What the row says under its title, smaller and fainter; <see langword="null"/> for nothing.</param>
    /// <param name="end">What the row holds at its end, such as a button or a drop-down; <c>default</c> for nothing. The row doesn't name it.</param>
    /// <param name="pressed">What pressing the row does, which makes it a button with a highlight under the pointer; <see langword="null"/> for a row that isn't pressed.</param>
    /// <param name="icon">The icon before the title, drawn 16 pixels high; <see langword="null"/> for none.</param>
    /// <param name="disabled">A function that says whether the row is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The row's node.</returns>
    public static Node ActionRow(string title, string? subtitle = null, Node end = default, Action? pressed = null, SvgDocument? icon = null,
        Func<bool>? disabled = null)
    {
        var row = RowOf(title, subtitle, icon, out _);
        if (end.IsAlive)
        {
            row.Child(Div().FlexNone().FlexRow().ItemsCenter().Gap(6).Child(end));
        }

        if (pressed is not null)
        {
            return new HL.Button { Disabled = disabled }.Root(Dims(Pressable(row))).OnClick(_ => pressed());
        }

        return Usable(row, disabled);
    }

    /// <summary>Builds a row of a boxed list with a switch at its end, as libadwaita draws a switch row.</summary>
    /// <remarks>The row is the switch: pressing it anywhere flips the value, as do Space and Enter while it has focus, and its title names it.</remarks>
    /// <param name="title">The row's title.</param>
    /// <param name="value">The signal that holds whether the switch is on.</param>
    /// <param name="subtitle">What the row says under its title, smaller and fainter; <see langword="null"/> for nothing.</param>
    /// <param name="disabled">A function that says whether the row is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The row's node.</returns>
    public static Node SwitchRow(string title, Signal<bool> value, string? subtitle = null, Func<bool>? disabled = null)
    {
        var toggle = new HL.Switch(value) { Disabled = disabled };
        var row = Pressable(RowOf(title, subtitle, null, out var words)).Child(toggle.Thumb(Track(value, disabled)));
        Dimmed(words, disabled);
        return toggle.Root(row).Label(title);
    }

    /// <summary>Builds a row of a boxed list that is an entry, as libadwaita draws an entry row: its title fills the row while it is empty, and moves over the text as it takes focus or once there is some.</summary>
    /// <remarks>Pressing the row anywhere puts the caret in it. A pencil at its end says so until then.</remarks>
    /// <param name="title">The row's title, which also names it to assistive technology.</param>
    /// <param name="value">The signal that holds the text.</param>
    /// <param name="disabled">A function that says whether the row is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The row's node.</returns>
    public static Node EntryRow(string title, Signal<string> value, Func<bool>? disabled = null)
    {
        var focused = Signal(false);
        bool Raised() => focused.Value || value.Value.Length > 0;
        var field = Plain(UI.TextField(value)).Label(title).OnFocus(f => focused.Value = f);
        if (disabled is not null)
        {
            field.Disabled(disabled);
        }

        var words = Div().FlexCol().Flex1().MinW(0).SelfStretch().JustifyCenter().Py(6).Gap(3).Children(
            Smaller(Text(title)).AccessibilityHidden().Opacity(() => Raised() ? 1 : 0).Transition(StyleProps.Opacity, 150, s_ease),
            field,
            Div().Absolute().Start(0).End(0).Top(0).Bottom(0).FlexRow().ItemsCenter().PointerPassThrough().AccessibilityHidden()
                .Opacity(() => Raised() ? 0 : 1).Transition(StyleProps.Opacity, 150, s_ease).Child(Text(title).TextColor(static t => t.TextMuted)));
        var pencil = Glyph(Glyphs.Pencil).Ms(15).Me(9).PointerPassThrough().Hidden(() => focused.Value);
        if (disabled is not null)
        {
            pencil.Opacity(() => disabled() ? 0.6f : 1);
        }

        return Usable(Ringed(Div().FlexRow().ItemsCenter().MinH(50).Px(12), NodeStates.FocusWithin)
            .Role(Role.Group).Cursor(CursorStyle.Text).OnClick(_ => field.Focus())
            .Children(words, pencil), disabled).StandsFor(field);
    }

    /// <summary>Builds a row of a boxed list that shows and hides more rows under it, as libadwaita draws an expander row.</summary>
    /// <remarks>The rows slide open and shut. Pressing the row, or Space and Enter on it, toggles it.</remarks>
    /// <param name="title">The row's title.</param>
    /// <param name="rows">Builds the rows under it, the first time they show.</param>
    /// <param name="subtitle">What the row says under its title, smaller and fainter; <see langword="null"/> for nothing.</param>
    /// <param name="open">The signal that holds whether the rows show; <see langword="null"/> to start closed with a signal of its own.</param>
    /// <returns>The row's node, with the rows it shows.</returns>
    public static Node ExpanderRow(string title, Func<Node[]> rows, string? subtitle = null, Signal<bool>? open = null)
    {
        open ??= Signal(false);
        var shown = open;
        var collapsible = new HL.Collapsible(open);
        var corners = Signal(default(Corners));
        var row = Div().FlexCol();
        var expanders = s_expanders ??= [];
        expanders[row] = corners;
        OnCleanup(() => expanders.Remove(row));
        return collapsible.Root(row.Children(
            collapsible.Trigger(Pressable(RowOf(title, subtitle, null, out _))
                .Bind(() => shown.Value ? Above(corners.Value) : corners.Value, static (n, own) => n.Rounded(own))
                .Child(Glyph(Glyphs.Down)
                    .TextColor(t => shown.Value ? AdwColors.Written(t) : t.TextMuted)
                    .Transform(() => Transform.Rotate(shown.Value ? 180 : 0))
                    .Transition(StyleProps.Transform, Change, s_ease))),
            collapsible.Panel(Div().FlexCol().OverflowHidden().Transition(StyleProps.Height, Change, s_ease)
                .When(NodeStates.Starting, static s => s.H(0))
                .When(NodeStates.Ending, static s => s.H(0)),
                () =>
                {
                    var nested = Div().FlexCol().Bg(AdwColors.CardInside);
                    nested.Child(Line());
                    Lined(nested, rows(), () => Below(corners.Value));
                    return nested;
                })));
    }

    static Node RowOf(string title, string? subtitle, SvgDocument? icon, out Node words)
    {
        var row = Div().FlexRow().ItemsCenter().Gap(6).MinH(50).Px(12);
        if (icon is not null)
        {
            row.Child(Glyph(icon).Me(6));
        }

        words = Div().FlexCol().Flex1().MinW(0).Py(6).Gap(3).Child(Text(title));
        if (subtitle is not null)
        {
            words.Child(Smaller(Text(subtitle)));
        }

        return row.Child(words);
    }

    static Node Smaller(Node text) => text.TextSize(TextSize / 1.2f).TextColor(static t => t.TextMuted);

    static Node Pressable(Node row) =>
        Eased(row.Hover(static s => s.Bg(AdwColors.Share3)).Active(static s => s.Bg(AdwColors.Share8)));

    /// <summary>The corners of each expander row, by its node: the list it is put in gives them, and its header and the last row it shows take them.</summary>
    [ThreadStatic]
    static Dictionary<Node, Signal<Corners>>? s_expanders;

    /// <summary>Puts rows in a list with a line between each two, the first and the last with the corners the list has there.</summary>
    static void Lined(Node list, ReadOnlySpan<Node> rows, Func<Corners> corners)
    {
        for (int i = 0; i < rows.Length; i++)
        {
            if (i > 0)
            {
                list.Child(Line());
            }

            list.Child(rows[i]);
            if (i == 0 || i == rows.Length - 1)
            {
                Cornered(rows[i], corners, first: i == 0, last: i == rows.Length - 1);
            }
        }
    }

    /// <summary>Gives a row at an end of its list the corners there, which its focus ring follows. A node that came with corners keeps them.</summary>
    static void Cornered(Node row, Func<Corners> corners, bool first, bool last)
    {
        Corners Own() => first ? last ? corners() : Above(corners()) : Below(corners());
        if (s_expanders is not null && s_expanders.TryGetValue(row, out var expander))
        {
            Effect(() => expander.Value = Own());
        }
        else if (row.Style.CornerRadii.IsZero)
        {
            row.Bind(Own, static (n, own) => n.Rounded(own));
        }
    }

    static Node Line() => Div().H(1).FlexNone().Bg(AdwColors.Line);

    static Corners Above(Corners corners) => new(corners.TopLeft, corners.TopRight, 0, 0);

    static Corners Below(Corners corners) => new(0, 0, corners.BottomRight, corners.BottomLeft);
}
