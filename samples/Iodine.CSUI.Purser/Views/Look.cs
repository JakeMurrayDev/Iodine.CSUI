using Iodine.CSUI.Skins.Windows;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Purser.Views;

/// <summary>The few things the app draws itself, in the theme's colours: what the Windows skin has no control for.</summary>
static class Look
{
    public static readonly SvgDocument Plus = Line("M6 2 L6 10 M2 6 L10 6");
    public static readonly SvgDocument Cross = Line("M2.8 2.8 L9.2 9.2 M9.2 2.8 L2.8 9.2");
    public static readonly SvgDocument Down = Line("M2.5 4.5 L6 8 L9.5 4.5");
    public static readonly SvgDocument Bin = Line("M2 3.2 L10 3.2 M4.6 3.2 L4.6 1.8 L7.4 1.8 L7.4 3.2 M3 3.2 L3.5 10.4 L8.5 10.4 L9 3.2");
    public static readonly SvgDocument Save = Line("M6 1.5 L6 7.5 M3.4 5 L6 7.6 L8.6 5 M1.8 10.4 L10.2 10.4");

    public static Node Icon(SvgDocument icon, float size = 12) => Svg(icon).Size(size).FlexNone().AccessibilityHidden();

    public static Node Card(Node node) => node.Rounded(8).Border(1).BorderColor(static t => t.Border).Bg(static t => t.Surface);

    /// <summary>A small label on a tint of its own.</summary>
    public static Node Chip(string text) => Div().FlexNone().Px(8).Py(2).Rounded(10).Border(1).BorderColor(static t => t.Border).Child(Text(text).TextSize(12).NoWrap());

    public static Node Muted(Node text) => text.TextColor(static t => t.TextMuted);

    public static Node Caption(string text) => Muted(Text(text).TextSize(12));

    /// <summary>Money in is green, and its plus sign says so too.</summary>
    public static Node Tinted(Node text, Func<decimal> amount) => text.NoWrap().TextColor(t => amount() > 0 ? t.Success : t.Text);

    public static Node Problem(Node node) => node.TextSize(12).TextColor(static t => t.Danger);

    /// <summary>A small button that is only an icon.</summary>
    public static Node IconButton(SvgDocument icon, string name, Action pressed, Func<bool>? disabled = null) =>
        Win.ToolTip(Win.Button(Div().FlexRow().ItemsCenter().JustifyCenter().Child(Icon(icon)), WinButtonStyle.Subtle, disabled).Label(name).W(32).Px(0).OnClick(_ => pressed()), name);

    static SvgDocument Line(string path) => SvgDocument.Parse(FormattableString.Invariant(
        $"""<svg viewBox="0 0 12 12"><path d="{path}" fill="none" stroke="currentColor" stroke-width="1" stroke-linecap="round" stroke-linejoin="round"/></svg>"""));
}
