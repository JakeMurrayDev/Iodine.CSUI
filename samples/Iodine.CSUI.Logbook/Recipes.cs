namespace Iodine.CSUI.Logbook;

/// <summary>How Logbook's parts look, in either treatment: every size and colour is read from the theme.</summary>
static class Recipes
{
    /// <summary>Sets something from a token, and again when the treatment changes.</summary>
    public static Node Set<T>(this Node node, Func<LogTokens, T> pick, Action<Node, T> apply) => node.Bind(() => pick(Treatments.Tokens), apply);

    /// <summary>Small words that stand back.</summary>
    public static Node Soft(this Node text) => text.TextColor(static t => t.TextMuted).Set(static t => t.Small, static (n, size) => n.TextSize(size));

    /// <summary>Something to press. It leaves the caret where it is, so a command acts on what is selected.</summary>
    public static Node ButtonLook(this Node node) => node.FlexRow().ItemsCenter().JustifyCenter().FlexNone().KeepsFocus().Cursor(CursorStyle.Pointer).Border(1).BorderColor(static t => t.BorderStrong).Bg(static t => t.SurfaceRaised)
        .Bind(static () => (Treatments.Tokens.Control, Treatments.Tokens.Unit, Themes.Current.RadiusMd), static (n, t) => n.MinH(t.Control).MinW(t.Control).Px(t.Unit * 2).Gap(t.Unit).Rounded(t.RadiusMd))
        .Hover(static s => s.Bg(static t => t.Selection))
        .Active(static s => s.BorderColor(static t => t.Accent))
        .When(NodeStates.Checked, static s => s.Bg(static t => t.Accent).BorderColor(static t => t.Accent).TextColor(static t => t.TextOnAccent))
        .When(NodeStates.Disabled, static s => s.TextColor(static t => t.TextDisabled).BorderColor(static t => t.Border));

    /// <summary>A button with no edge, for use among many.</summary>
    public static Node Quiet(this Node node) => node.ButtonLook().BorderColor(default(Rgba)).Bg(default(Rgba));

    /// <summary>What floats over the page.</summary>
    public static Node Floating(this Node node) => node.Border(1).BorderColor(static t => t.BorderStrong).Bg(static t => t.SurfaceRaised).ShadowLg()
        .Bind(static () => (Treatments.Tokens.Unit, Themes.Current.RadiusMd), static (n, t) => n.P(t.Unit).Gap(t.Unit).Rounded(t.RadiusMd));
}
