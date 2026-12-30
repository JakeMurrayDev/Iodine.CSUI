using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Linux;

public static partial class Adw
{
    /// <summary>Builds a button with a title, as libadwaita draws one.</summary>
    /// <remarks>
    /// The app gives it a click handler as it would any node: <c>Adw.Button("Save", AdwButtonStyle.Suggested).OnClick(_ => Save())</c>.
    /// Enter and Space press it while it has focus. For Enter to press it from anywhere in its window, add
    /// <see cref="Node.DefaultButton"/>.
    /// </remarks>
    /// <param name="title">The button's title.</param>
    /// <param name="style">How the button is drawn.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <param name="icon">The icon before the title, drawn 16 pixels high; <see langword="null"/> for none.</param>
    /// <returns>The button's node.</returns>
    public static Node Button(string title, AdwButtonStyle style = AdwButtonStyle.Standard, Func<bool>? disabled = null, SvgDocument? icon = null) =>
        new HL.Button { Disabled = disabled }.Root(Filled(Face(title, icon), style));

    /// <summary>Builds a button around any content, such as an icon alone, which makes it 34 pixels square, as libadwaita draws one.</summary>
    /// <param name="content">What the button shows.</param>
    /// <param name="style">How the button is drawn.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The button's node.</returns>
    public static Node Button(Node content, AdwButtonStyle style, Func<bool>? disabled) =>
        new HL.Button { Disabled = disabled }.Root(Filled(Box().MinW(34).Px(4).Child(content), style));

    /// <summary>Builds a button that stays pressed or not, as libadwaita draws one: a darker fill while it is on.</summary>
    /// <param name="title">The button's title.</param>
    /// <param name="value">The signal that holds whether the button is on.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The button's node.</returns>
    public static Node ToggleButton(string title, Signal<bool> value, Func<bool>? disabled = null) =>
        new HL.Toggle(value) { Disabled = disabled }.Root(Filled(Face(title, null), AdwButtonStyle.Standard)
            .When(NodeStates.Checked, static s => s.Bg(AdwColors.Share30))
            .When(NodeStates.Checked | NodeStates.Hover, static s => s.Bg(AdwColors.Share35))
            .When(NodeStates.Checked | NodeStates.Active, static s => s.Bg(AdwColors.Share40)));

    /// <summary>Builds a button that reads as a link: its title underlined, in the accent color, as GTK draws one.</summary>
    /// <param name="title">The button's title.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The button's node.</returns>
    public static Node LinkButton(string title, Func<bool>? disabled = null) =>
        new HL.Button { Disabled = disabled }.Root(Dims(Div().FlexRow().ItemsCenter().JustifyCenter().MinH(34).Px(17).Rounded(9)
            .Child(Text(title).Underline()).TextColor(AdwColors.Written)
            .Hover(static s => s.TextColor(AdwColors.WrittenHover))
            .Active(static s => s.TextColor(AdwColors.Written))));

    static Node Box() => Div().FlexRow().ItemsCenter().JustifyCenter().MinH(34).Rounded(9).Bold();

    static Node Face(string title, SvgDocument? icon) =>
        icon is null ? Box().Px(16).Child(Text(title)) : Box().Gap(6).Px(8).Children(Glyph(icon), Text(title).Pe(2));

    /// <summary>A button's fill in each state. Its edge is clear until someone asks for more contrast, so the button keeps its size.</summary>
    static Node Filled(Node node, AdwButtonStyle style)
    {
        Eased(node.Border(1).BorderColor(Rgba.Transparent));
        return style switch
        {
            AdwButtonStyle.Suggested => RingOutside(node.TextColor(static t => t.TextOnAccent).Bg(static t => t.Accent)
                .Hover(static s => s.Bg(static t => t.AccentHover))
                .Active(static s => s.Bg(static t => t.AccentPressed))
                .When(NodeStates.Disabled, static s => s.Bg(static t => AdwColors.Faded(t.Accent)).TextColor(static t => AdwColors.OnFaded(t, t.TextOnAccent)))),
            AdwButtonStyle.Destructive => Dims(node.TextColor(static t => t.Danger).Bg(static t => AdwColors.Red(t, 0.15f))
                .Hover(static s => s.Bg(static t => AdwColors.Red(t, 0.2f)))
                .Active(static s => s.Bg(static t => AdwColors.Red(t, 0.35f)))),
            AdwButtonStyle.Flat => Clear(node).When(NodeStates.Disabled, static s => s.Bg(Rgba.Transparent).BorderColor(Rgba.Transparent).Opacity(0.3f)),
            _ => Dims(node.BorderColor(AdwColors.Edge).Bg(AdwColors.Share10)
                .Hover(static s => s.Bg(AdwColors.Share15))
                .Active(static s => s.Bg(AdwColors.Share30))),
        };
    }

    /// <summary>The look of what shows its fill only under the pointer: a flat button, a menu bar's item.</summary>
    static Node Clear(Node node) =>
        node.Hover(static s => s.Bg(AdwColors.Share7).BorderColor(AdwColors.Edge))
            .Active(static s => s.Bg(AdwColors.Share16).BorderColor(AdwColors.Edge));
}
