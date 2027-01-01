using Iodine.CSUI.Skins.Windows;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Purser.Views;

/// <summary>The few things the app draws itself, in the theme's colours: what the Windows skin has no control for.</summary>
static class Look
{
    public static readonly SvgDocument Plus = Line("M6 2 L6 10 M2 6 L10 6");
    public static readonly SvgDocument Cross = Line("M2.8 2.8 L9.2 9.2 M9.2 2.8 L2.8 9.2");
    public static readonly SvgDocument Up = Line("M2.5 7.5 L6 4 L9.5 7.5");
    public static readonly SvgDocument Down = Line("M2.5 4.5 L6 8 L9.5 4.5");
    public static readonly SvgDocument Left = Line("M7.5 2.5 L4 6 L7.5 9.5");
    public static readonly SvgDocument Right = Line("M4.5 2.5 L8 6 L4.5 9.5");
    public static readonly SvgDocument Bin = Line("M2 3.2 L10 3.2 M4.6 3.2 L4.6 1.8 L7.4 1.8 L7.4 3.2 M3 3.2 L3.5 10.4 L8.5 10.4 L9 3.2");
    public static readonly SvgDocument Save = Line("M6 1.5 L6 7.5 M3.4 5 L6 7.6 L8.6 5 M1.8 10.4 L10.2 10.4");
    static readonly SvgDocument s_check = Line("M2.2 6.4 L4.7 8.9 L9.8 3.4", 1.3f);
    static readonly SvgDocument s_dash = Line("M3 6 L9 6", 1.3f);

    public static Node Icon(SvgDocument icon, float size = 12) => Svg(icon).Size(size).FlexNone().AccessibilityHidden();

    /// <summary>A check box that shows what the app works out, rather than holding a value of its own.</summary>
    /// <remarks>The skin's <c>CheckBox</c> and the headless one both keep theirs in a <c>Signal&lt;bool&gt;</c>.</remarks>
    public static Node Box(Func<bool?> isChecked, Func<string> label)
    {
        return Div().Size(18).FlexNone().Rounded(4).Border(1).FlexRow().ItemsCenter().JustifyCenter()
            .Role(Role.CheckBox).Checked(isChecked).Label(label)
            .Bg(t => isChecked() == false ? Rgba.Transparent : t.Accent)
            .BorderColor(t => isChecked() == false ? t.BorderStrong : t.Accent)
            .TextColor(static t => t.TextOnAccent)
            .Children(
                Icon(s_check).Hidden(() => isChecked() != true),
                Icon(s_dash).Hidden(() => isChecked() is not null));
    }

    public static Node Card(Node node) => node.Rounded(8).Border(1).BorderColor(static t => t.Border).Bg(static t => t.Surface);

    /// <summary>A small label on a tint of its own.</summary>
    public static Node Chip(string text) => Div().FlexNone().Px(8).Py(2).Rounded(10).Border(1).BorderColor(static t => t.Border).Child(Text(text).TextSize(12).NoWrap());

    public static Node Muted(Node text) => text.TextColor(static t => t.TextMuted);

    public static Node Caption(string text) => Muted(Text(text).TextSize(12));

    /// <summary>Money in is green, and its plus sign says so too.</summary>
    public static Node Tinted(Node text, Func<decimal> amount) => text.NoWrap().TextColor(t => amount() > 0 ? t.Success : t.Text);

    /// <summary>A text field's look while its form says it is wrong. The skin's fields draw none.</summary>
    /// <remarks>It is an outline, as what the skin returns for some fields is a box around the one with the border.</remarks>
    public static Node Invalid(Node field) => field.Rounded(4).When(NodeStates.Invalid, static s => s.Outline(1, -1, static t => t.Danger));

    /// <summary>Makes what the skin built a field's control, and marks the field inside it when it is wrong.</summary>
    /// <remarks>
    /// A combo box and a field with a header come back in a box of their own. Given that, the form would mark the box as wrong
    /// and tie the problem's text to it, where assistive technology never looks, as it is the field that has focus.
    /// </remarks>
    public static Node Control<T>(FormField field, Node shown, Func<T> value)
    {
        field.Control(Inside(shown), value);
        return shown;

        static Node Inside(Node node) => node.CanFocus ? node : node.ChildNodes.Select(Inside).FirstOrDefault(static n => n.IsAlive);
    }

    public static Node Problem(Node node) => node.TextSize(12).TextColor(static t => t.Danger);

    /// <summary>Gives a node a width that grows with the person's text size, as a column of text needs.</summary>
    public static Node Wide(Node node, float width, float most = float.PositiveInfinity) => node.W(() => MathF.Min(width * Preferences.TextSizeOf(14) / 14, most)).FlexNone();

    /// <summary>A small button that is only an icon.</summary>
    public static Node IconButton(SvgDocument icon, string name, Action pressed, Func<bool>? disabled = null) =>
        Win.ToolTip(Win.Button(Div().FlexRow().ItemsCenter().JustifyCenter().Child(Icon(icon)), WinButtonStyle.Subtle, disabled).Label(name).W(32).Px(0).OnClick(_ => pressed()), name);

    /// <summary>A strip between two panes that sizes the one after it, by a drag or by the arrow keys.</summary>
    public static Node Splitter(string name, Signal<float> width, float least, float most)
    {
        float start = 0;
        void To(float w) => width.Value = Math.Clamp(w, least, most);
        return Div().W(8).FlexNone().Cursor(CursorStyle.ResizeEW).Focusable().Role(Role.Slider).Label(name)
            .Range(() => width.Value, least, most)
            .BorderL(1).BorderLColor(static t => t.Border)
            .Hover(static s => s.Bg(static t => t.Accent))
            .OnPan(
                e =>
                {
                    start = e.Phase == PanPhase.Began ? width.Peek() : start;
                    To(start - e.Moved.X);
                    return true;
                },
                Orientation.Horizontal)
            .OnKeyDown(k =>
            {
                int step = k.Key switch { Key.Left => 16, Key.Right => -16, _ => 0 };
                To(width.Peek() + step);
                return step != 0;
            });
    }

    static SvgDocument Line(string path, float width = 1) => SvgDocument.Parse(FormattableString.Invariant(
        $"""<svg viewBox="0 0 12 12"><path d="{path}" fill="none" stroke="currentColor" stroke-width="{width}" stroke-linecap="round" stroke-linejoin="round"/></svg>"""));
}
