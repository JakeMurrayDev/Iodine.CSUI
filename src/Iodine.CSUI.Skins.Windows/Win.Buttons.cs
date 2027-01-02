using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Windows;

public static partial class Win
{
    /// <summary>Builds a button with a title, as WinUI draws one.</summary>
    /// <remarks>
    /// The app gives it a click handler as it would any node: <c>Win.Button("Save", WinButtonStyle.Accent).OnClick(_ => Save())</c>.
    /// Enter and Space press it while it has focus. For Enter to press it from anywhere in its window, add
    /// <see cref="Node.DefaultButton"/>.
    /// </remarks>
    /// <param name="title">The button's title.</param>
    /// <param name="style">How the button is drawn.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <param name="icon">The icon before the title, drawn 16 pixels high; <see langword="null"/> for none.</param>
    /// <returns>The button's node.</returns>
    public static Node Button(string title, WinButtonStyle style = WinButtonStyle.Standard, Func<bool>? disabled = null, SvgDocument? icon = null)
    {
        var face = Face();
        if (icon is not null)
        {
            face.Child(Glyph(icon, 16));
        }

        return new HL.Button { Disabled = disabled }.Root(Filled(face.Child(Text(title)), style));
    }

    /// <summary>Builds a button around any content, such as an icon alone, as WinUI draws one.</summary>
    /// <param name="content">What the button shows.</param>
    /// <param name="style">How the button is drawn.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The button's node.</returns>
    public static Node Button(Node content, WinButtonStyle style, Func<bool>? disabled) =>
        new HL.Button { Disabled = disabled }.Root(Filled(Face().Child(content), style));

    /// <summary>Builds a button that stays pressed or not, as WinUI draws one: filled with the accent color while it is on.</summary>
    /// <param name="title">The button's title.</param>
    /// <param name="value">The signal that holds whether the button is on.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The button's node.</returns>
    public static Node ToggleButton(string title, Signal<bool> value, Func<bool>? disabled = null) =>
        new HL.Toggle(value) { Disabled = disabled }.Root(Erring(Filled(Face().Child(Text(title)), WinButtonStyle.Standard))
            .When(NodeStates.Checked, static s => AccentEdges(s.Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent)))
            .When(NodeStates.Checked | NodeStates.Hover, static s => s.Bg(static t => t.AccentHover))
            .When(NodeStates.Checked | NodeStates.Active, static s => NoEdges(s.Bg(static t => t.AccentPressed).TextColor(WinColors.OnAccentPressed)))
            .When(NodeStates.Checked | NodeStates.Disabled, static s => DisabledEdges(s.Bg(WinColors.AccentDisabled).TextColor(WinColors.OnAccentDisabled))));

    /// <summary>Builds a button that reads as a link: its title in the accent color, with a background only under the pointer, as WinUI draws one.</summary>
    /// <param name="title">The button's title.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The button's node.</returns>
    public static Node HyperlinkButton(string title, Func<bool>? disabled = null) =>
        new HL.Button { Disabled = disabled }.Root(Face().Child(Text(title)).TextColor(WinColors.AccentText)
            .Hover(static s => s.Bg(WinColors.Hovered).TextColor(WinColors.AccentTextHover))
            .Active(static s => s.Bg(WinColors.Pressed).TextColor(WinColors.AccentTextPressed))
            .When(NodeStates.Disabled, static s => s.TextColor(static t => t.TextDisabled)));

    static Node Face() => Div().FlexRow().ItemsCenter().JustifyCenter().Gap(8).MinH(32).Px(12).Pt(5).Pb(6).Rounded(4);

    static Node Filled(Node node, WinButtonStyle style) => style switch
    {
        WinButtonStyle.Accent => node.Border(1).BorderColor(WinColors.AccentEdge).BorderBColor(WinColors.AccentEdgeBottom)
            .Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent)
            .Hover(static s => s.Bg(static t => t.AccentHover))
            .Active(static s => NoEdges(s.Bg(static t => t.AccentPressed).TextColor(WinColors.OnAccentPressed)))
            .When(NodeStates.Disabled, static s => DisabledEdges(s.Bg(WinColors.AccentDisabled).TextColor(WinColors.OnAccentDisabled))),
        WinButtonStyle.Subtle => node
            .Hover(static s => s.Bg(WinColors.Hovered))
            .Active(static s => s.Bg(WinColors.Pressed).TextColor(static t => t.TextMuted))
            .When(NodeStates.Disabled, static s => s.Bg(Rgba.Transparent).TextColor(static t => t.TextDisabled)),
        _ => Raised(node).Bg(WinColors.Control)
            .Hover(static s => s.Bg(WinColors.ControlHover))
            .Active(static s => Flat(s.Bg(WinColors.ControlPressed).TextColor(static t => t.TextMuted)))
            .When(NodeStates.Disabled, static s => Flat(s.Bg(WinColors.ControlDisabled).TextColor(static t => t.TextDisabled))),
    };

    static StyleScope AccentEdges(StyleScope s) =>
        s.BorderColor(WinColors.AccentEdge).BorderTColor(WinColors.AccentEdge).BorderBColor(WinColors.AccentEdgeBottom);

    static StyleScope NoEdges(StyleScope s) =>
        s.BorderColor(Rgba.Transparent).BorderTColor(Rgba.Transparent).BorderBColor(Rgba.Transparent);

    static StyleScope DisabledEdges(StyleScope s) =>
        s.BorderColor(WinColors.AccentDisabledEdge).BorderTColor(WinColors.AccentDisabledEdge).BorderBColor(WinColors.AccentDisabledEdge);
}
