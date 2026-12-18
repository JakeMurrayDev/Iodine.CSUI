using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Bridge;

/// <summary>Bridge's parts: each is written once, from tokens, and looks right in every treatment.</summary>
static class Recipes
{
    /// <summary>Sets something from the treatment's tokens, now and whenever they change.</summary>
    public static Node Set<T>(this Node node, Func<BridgeTokens, T> pick, Action<Node, T> apply) => node.Bind(() => pick(Treatments.Tokens), apply);

    public static Node PanelBox(this Node node) => node.FlexCol().MinW(0).MinH(0).Border()
        .Bg(static t => t.Surface).BorderColor(static t => t.Border)
        .Set(static t => (t.Unit, t.Radius), static (n, t) => n.P(t.Unit * 3).Gap(t.Unit * 2).Rounded(t.Radius));

    public static Node Title(string title) => Text(title).SemiBold().Heading(2).Set(static t => t.Title, static (n, size) => n.TextSize(size));

    public static Node Soft(this Node text) => text.TextColor(static t => t.TextMuted).Set(static t => t.Small, static (n, size) => n.TextSize(size));

    /// <summary>Something to press: a button, or what opens a menu or a list.</summary>
    public static Node ControlLook(this Node node) => node.FlexRow().ItemsCenter().FlexNone().Border().Cursor(CursorStyle.Pointer)
        .Bg(static t => t.Surface).BorderColor(static t => t.BorderStrong)
        .Hover(static s => s.Bg(static t => t.Selection))
        .Active(static s => s.BorderColor(static t => t.Accent))
        .Set(static t => t.Quick, static (n, quick) => n.Transition(StyleProps.Colors, quick))
        .Bind(static () => (Treatments.Tokens.RowHeight, Treatments.Tokens.Unit, Themes.Current.RadiusMd),
            static (n, t) => n.MinH(t.RowHeight).Px(t.Unit * 2.5f).Gap(t.Unit * 2).Rounded(t.RadiusMd));

    public static Node PopupLook(this Node node) => node.FlexCol().Border().ShadowLg()
        .Bg(static t => t.SurfaceRaised).BorderColor(static t => t.Border)
        .Bind(static () => (Treatments.Tokens.Unit, Themes.Current.RadiusLg), static (n, t) => n.P(t.Unit).Gap(t.Unit).Rounded(t.RadiusLg));

    /// <summary>A line of a menu or a list: lit while it is the one the keys are on.</summary>
    public static Node LineLook(this Node node) => node.FlexRow().ItemsCenter().FlexNone()
        .When(NodeStates.Highlighted, static s => s.Bg(static t => t.Selection))
        .Bind(static () => (Treatments.Tokens.RowHeight, Treatments.Tokens.Unit, Themes.Current.RadiusSm),
            static (n, t) => n.MinH(t.RowHeight).Px(t.Unit * 2).Gap(t.Unit * 2).Rounded(t.RadiusSm));

    public static Node FieldLook(this Node field) => field
        .Bind(static () => (Treatments.Tokens.RowHeight, Treatments.Tokens.Unit, Treatments.Tokens.Body, Themes.Current.RadiusMd),
            static (n, t) => n.MinH(t.RowHeight).Px(t.Unit * 2).TextSize(t.Body).Rounded(t.RadiusMd));

    public static Node Labelled(string label, Node control) => Div().FlexCol().MinW(0)
        .Set(static t => t.Unit, static (n, unit) => n.Gap(unit))
        .Children(Text(label).Soft().AccessibilityHidden(), control.Label(label));

    /// <summary>A box to check, with its words beside it. Pressing either flips it.</summary>
    public static Node Check(Checkbox box, string label) => Div().FlexRow().ItemsCenter().FlexNone()
        .Set(static t => (t.RowHeight, t.Unit), static (n, t) => n.MinH(t.RowHeight).Gap(t.Unit * 2))
        .Children(
            box.Indicator(
                box.Root(Div().FlexRow().ItemsCenter().JustifyCenter().FlexNone().Border().Cursor(CursorStyle.Pointer)
                    .BorderColor(static t => t.BorderStrong)
                    .When(NodeStates.Checked, static s => s.Bg(static t => t.Accent).BorderColor(static t => t.Accent))
                    .Bind(static () => (Treatments.Tokens.Small, Themes.Current.RadiusSm), static (n, t) => n.Size(t.Small * 1.5f).Rounded(t.RadiusSm))),
                static () => Text("✓").FixedTextSize().SemiBold().TextColor(static t => t.TextOnAccent).Set(static t => t.Small, static (n, size) => n.TextSize(size)).AccessibilityHidden()),
            box.Label(Text(label).Flex1().MinW(0)));

    public static string Words(ShipState state) => state switch
    {
        ShipState.Expected => "Expected",
        ShipState.Moored => "Moored",
        ShipState.Loading => "Loading",
        _ => "Departed",
    };

    public static Rgba Ink(Theme theme, ShipState state) => state switch
    {
        ShipState.Expected => theme.Warning,
        ShipState.Moored => theme.Success,
        ShipState.Loading => theme.Accent,
        _ => theme.TextMuted,
    };
}
