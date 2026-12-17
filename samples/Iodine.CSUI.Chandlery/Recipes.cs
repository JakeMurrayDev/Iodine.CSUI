using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Chandlery;

/// <summary>Chandlery's parts: each is written once, from tokens, and looks right in both treatments.</summary>
static class Recipes
{
    /// <summary>Sets something from the treatment's tokens, now and whenever they change.</summary>
    public static Node Set<T>(this Node node, Func<ShopTokens, T> pick, Action<Node, T> apply) => node.Bind(() => pick(Treatments.Tokens), apply);

    /// <summary>Small words that stand back.</summary>
    public static Node Soft(this Node text) => text.TextColor(static t => t.TextMuted).Set(static t => t.Small, static (n, size) => n.TextSize(size));

    static Node Shape(this Node node) => node.FlexRow().ItemsCenter().FlexNone().Border().Cursor(CursorStyle.Pointer)
        .Bind(static () => (Treatments.Tokens.Control, Treatments.Tokens.Unit, Themes.Current.RadiusMd), static (n, t) => n.MinH(t.Control).Px(t.Unit * 3).Gap(t.Unit * 2).Rounded(t.RadiusMd));

    /// <summary>Something to press.</summary>
    public static Node ButtonLook(this Node node) => node.Shape().Bg(static t => t.Surface).BorderColor(static t => t.BorderStrong)
        .Hover(static s => s.Bg(static t => t.Background))
        .Active(static s => s.Bg(static t => t.Selection))
        .When(NodeStates.Checked, static s => s.Bg(static t => t.Selection).BorderColor(static t => t.Accent))
        .When(NodeStates.Disabled, static s => s.BorderColor(static t => t.Border).TextColor(static t => t.TextDisabled));

    /// <summary>The thing to press here.</summary>
    public static Node MainButtonLook(this Node node) => node.Shape().SemiBold().Bg(static t => t.Accent).BorderColor(static t => t.Accent).TextColor(static t => t.TextOnAccent)
        .Hover(static s => s.Bg(static t => t.AccentHover))
        .Active(static s => s.Bg(static t => t.AccentPressed));

    /// <summary>A button with a sign for words, as wide as it is high.</summary>
    public static Node SignLook(this Node node) => node.ButtonLook().JustifyCenter().Set(static t => t.Control, static (n, size) => n.W(size * 1.2f).H(size * 1.2f).Px(0));

    public static Node PopupLook(this Node node) => node.FlexCol().Border().ShadowLg().Bg(static t => t.SurfaceRaised).BorderColor(static t => t.BorderStrong)
        .Bind(static () => (Treatments.Tokens.Unit, Themes.Current.RadiusLg), static (n, t) => n.P(t.Unit).Rounded(t.RadiusLg));

    /// <summary>A line of a list to pick from.</summary>
    public static Node LineLook(this Node node) => node.FlexRow().ItemsCenter().FlexNone().Cursor(CursorStyle.Pointer)
        .When(NodeStates.Highlighted, static s => s.Bg(static t => t.Selection))
        .Bind(static () => (Treatments.Tokens.Control, Treatments.Tokens.Unit, Themes.Current.RadiusSm), static (n, t) => n.MinH(t.Control).Px(t.Unit * 2).Rounded(t.RadiusSm));

    public static Node FieldLook(this Node field) => field.Bg(static t => t.SurfaceRaised).BorderColor(static t => t.BorderStrong)
        .Bind(static () => (Treatments.Tokens.Control, Treatments.Tokens.Unit, Treatments.Tokens.Body, Themes.Current.RadiusMd), static (n, t) => n.MinH(t.Control).Px(t.Unit * 3).TextSize(t.Body).Rounded(t.RadiusMd));

    /// <summary>A box to check, with its words beside it and something after them. Pressing the box or the words flips it.</summary>
    public static Node Check(Checkbox box, string label, Node after) => Div().FlexRow().ItemsCenter().FlexNone()
        .Set(static t => (t.Control, t.Unit), static (n, t) => n.MinH(t.Control * 0.85f).Gap(t.Unit * 2))
        .Children(
            box.Indicator(
                box.Root(Div().FlexRow().ItemsCenter().JustifyCenter().FlexNone().Border().Cursor(CursorStyle.Pointer).BorderColor(static t => t.BorderStrong)
                    .When(NodeStates.Checked, static s => s.Bg(static t => t.Accent).BorderColor(static t => t.Accent))
                    .Bind(static () => (Treatments.Tokens.Small, Themes.Current.RadiusSm), static (n, t) => n.Size(t.Small * 1.5f).Rounded(t.RadiusSm))),
                static () => Text("✓").FixedTextSize().SemiBold().TextColor(static t => t.TextOnAccent).Set(static t => t.Small, static (n, size) => n.TextSize(size)).AccessibilityHidden()),
            box.Label(Text(label).Flex1().MinW(0)),
            after.Soft().TabularNums().AccessibilityHidden());

    /// <summary>The least and the most of something, on one track.</summary>
    public static Node Range(Slider range, string least, string most)
    {
        Node Thumb(string name) => range.Thumb(Div().Top(-8).Size(20).Rounded(10).Border(2).Bg(static t => t.SurfaceRaised).BorderColor(static t => t.Accent).Cursor(CursorStyle.Pointer).Label(name)
            .When(NodeStates.Dragging, static s => s.Bg(static t => t.Selection)));
        return range.Root(Div().Px(10).Child(
            range.Control(Div().FlexCol().JustifyCenter().Set(static t => t.Control, static (n, size) => n.H(size))).Child(
                range.Track(Div().H(4).Rounded(2).Bg(static t => t.BorderStrong)).Children(
                    range.Indicator(Div().H(4).Rounded(2).Bg(static t => t.Accent)), Thumb(least), Thumb(most)))));
    }
}
