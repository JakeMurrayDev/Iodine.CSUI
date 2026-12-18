using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tracker;

/// <summary>The tracker's look: a few parts every view builds with.</summary>
static class Look
{
    static readonly Func<bool> Never = static () => false;

    public static Node Muted(Node text) => text.TextColor(static t => t.TextMuted);

    public static Node ButtonBox(Node node) =>
        node.Px(10).Py(4).MinH(28).Flex().ItemsCenter().JustifyCenter().Gap(6).Rounded(6).Border(1).TextSm().Medium()
            .Cursor(CursorStyle.Pointer).Role(Role.Button)
            .Bg(static t => t.SurfaceRaised).BorderColor(static t => t.Border)
            .Hover(static s => s.Bg(static t => t.Border))
            .Active(static s => s.BorderColor(static t => t.BorderStrong));

    public static Node Button(string label, Action click, Func<bool>? disabled = null) =>
        ButtonBox(Div()).Focusable().Label(label).OnClick(_ => click()).OnKeyDown(k => Press(k, click))
            .Child(Text(label)).Disabled(disabled ?? Never, Dim);

    public static Node Primary(string label, Action click, Func<bool>? disabled = null) =>
        Div().Px(12).Py(4).MinH(28).Flex().ItemsCenter().JustifyCenter().Rounded(6).Cursor(CursorStyle.Pointer).Role(Role.Button)
            .Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent).Medium().TextSm()
            .Hover(static s => s.Bg(static t => t.AccentHover))
            .Focusable().Label(label).OnClick(_ => click()).OnKeyDown(k => Press(k, click))
            .Child(Text(label)).Disabled(disabled ?? Never, Dim);

    public static Node Danger(Node node) => ButtonBox(node).Bg(static t => t.Danger).TextColor(static t => t.Background).BorderColor(static t => t.Danger);

    static bool Press(KeyDownEvent k, Action click)
    {
        if (k.Key is Key.Enter or Key.Space && k.Modifiers == Modifiers.None)
        {
            click();
            return true;
        }

        return false;
    }

    static void Dim(StyleScope s) => s.TextColor(static t => t.TextDisabled);

    /// <summary>A row of buttons of which one is on: the issue's status, its priority, the sort.</summary>
    public static Node Segmented<T>(string label, Signal<T> value, IReadOnlyList<T> options, Func<T, string> name)
    {
        var group = Div().Flex().FlexWrap().Gap(2).P(2).Rounded(7).Border(1).BorderColor(static t => t.Border).Role(Role.RadioGroup).Label(label);
        foreach (var option in options)
        {
            var o = option;
            group = group.Child(Div().Px(8).Py(3).Rounded(5).TextXs().Medium().Cursor(CursorStyle.Pointer).Role(Role.RadioButton)
                .Focusable().Label(name(o))
                .Checked(() => EqualityComparer<T>.Default.Equals(value.Value, o))
                .When(NodeStates.Checked, static s => s.Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent))
                .Hover(static s => s.Bg(static t => t.Border))
                .OnClick(_ => value.Value = o)
                .OnKeyDown(k => Press(k, () => value.Value = o))
                .Child(Text(name(o))));
        }

        return group;
    }

    public static Node Field(Node field) => field.MinH(30).Px(8).Rounded(6).Border(1).TextSm().BorderColor(static t => t.Border);

    /// <summary>A column of a row: as wide as its text needs, so it grows with the text.</summary>
    public static Node Column(this Node node, float width) => node.FlexNone().Bind(static () => Preferences.TextScale, (n, larger) => n.W(width * larger));

    public static Node Labelled(string label, Node control) =>
        Div().FlexCol().Gap(4).Children(Muted(Text(label).TextXs().SemiBold()), control);

    public static Node DialogBox(Node popup) =>
        popup.W(440).P(20).FlexCol().Gap(12).Rounded(12).Border(1).ShadowLg()
            .Bg(static t => t.SurfaceRaised).BorderColor(static t => t.Border);

    public static Node Backdrop(Node node) => node.Bg(static t => t.Overlay);

    public static Node Centered(Node viewport) => viewport.Flex().ItemsCenter().JustifyCenter();

    public static Node Chip(string text) =>
        Div().Px(6).Py(1).Rounded(9).Border(1).TextXs().BorderColor(static t => t.Border).Child(Muted(Text(text)));

    public static Node Lit(Node node) => node.DragOver(static s => s.BorderColor(static t => t.Accent).Bg(static t => t.Selection));
}
