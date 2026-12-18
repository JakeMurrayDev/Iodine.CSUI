using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Channel16;

/// <summary>Channel 16's parts: each is written once, from tokens, and looks right in both treatments.</summary>
static class Recipes
{
    /// <summary>Sets something from the treatment's tokens, now and whenever they change.</summary>
    public static Node Set<T>(this Node node, Func<RadioTokens, T> pick, Action<Node, T> apply) => node.Bind(() => pick(Treatments.Tokens), apply);

    public static Node Soft(this Node text) => text.TextColor(static t => t.TextMuted).Set(static t => t.Small, static (n, size) => n.TextSize(size));

    static Node Shape(this Node node) => node.FlexRow().ItemsCenter().JustifyCenter().FlexNone().Border().Cursor(CursorStyle.Pointer)
        .Bind(static () => (Treatments.Tokens.Control, Treatments.Tokens.Unit, Themes.Current.RadiusMd), static (n, t) => n.MinH(t.Control).Px(t.Unit * 3).Gap(t.Unit * 2).Rounded(t.RadiusMd));

    public static Node ButtonLook(this Node node) => node.Shape().Bg(static t => t.Surface).BorderColor(static t => t.BorderStrong)
        .Hover(static s => s.Bg(static t => t.Background))
        .Active(static s => s.Bg(static t => t.Selection));

    public static Node MainButtonLook(this Node node) => node.Shape().SemiBold().Bg(static t => t.Accent).BorderColor(static t => t.Accent).TextColor(static t => t.TextOnAccent)
        .Hover(static s => s.Bg(static t => t.AccentHover))
        .Active(static s => s.Bg(static t => t.AccentPressed))
        .When(NodeStates.Disabled, static s => s.Bg(static t => t.Background).BorderColor(static t => t.Border).TextColor(static t => t.TextDisabled));

    public static Node PopupLook(this Node node) => node.FlexCol().Border().ShadowLg().Bg(static t => t.SurfaceRaised).BorderColor(static t => t.BorderStrong)
        .Bind(static () => (Treatments.Tokens.Unit, Themes.Current.RadiusLg), static (n, t) => n.P(t.Unit).Gap(t.Unit).Rounded(t.RadiusLg));

    /// <summary>A line of a list of channels.</summary>
    public static Node LineLook(this Node node) => node.FlexRow().ItemsCenter().FlexNone().Cursor(CursorStyle.Pointer)
        .When(NodeStates.Highlighted, static s => s.Bg(static t => t.Background))
        .When(NodeStates.Selected, static s => s.Bg(static t => t.Selection))
        .Bind(static () => (Treatments.Tokens.Control, Treatments.Tokens.Unit, Themes.Current.RadiusMd), static (n, t) => n.MinH(t.Control).Px(t.Unit * 2).Py(t.Unit).Gap(t.Unit * 2).Rounded(t.RadiusMd));

    /// <summary>How many messages have not been seen.</summary>
    public static Node Count(Func<int> unseen) => Div().FlexRow().ItemsCenter().JustifyCenter().FlexNone().RoundedFull().Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent)
        .Hidden(() => unseen() == 0)
        .Set(static t => t.Small, static (n, size) => n.MinW(size * 1.7f).MinH(size * 1.7f).Px(size * 0.5f).TextSize(size))
        .Child(Text(t => _ = unseen() is var n && n > 99 ? t.Append("99+") : t.Append(n)).SemiBold().NoWrap());
}
