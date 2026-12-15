using Iodine.CSUI;

using static Iodine.CSUI.UI;

using HButton = Iodine.Headless.CSUI.Button;

namespace Harbor;

public enum Tone : byte { Plain, Brand, Danger }

public enum Scale : byte { Regular, Small }

public static class Recipes
{
    public static Node PanelBox(this Node node) => node
        .Bg(static t => t.Surface).BorderColor(static t => t.Border).Border()
        .Set(static t => t.Radius, static (n, r) => n.Rounded(r))
        .Set(static t => t.Raised, static (n, s) => n.StyleRef.Shadow = s)
        .Set(static t => t.Unit, static (n, u) => n.P(u * 3).Gap(u * 2));

    public static Node Body(this Node text) => text.TextColor(static t => t.Text).Set(static t => (t.Body, t.Leading), static (n, v) => n.TextSize(v.Body).Leading(v.Leading));

    public static Node Soft(this Node text) => text.TextColor(static t => t.TextMuted).Set(static t => (t.Small, t.Leading), static (n, v) => n.TextSize(v.Small).Leading(v.Leading));

    public static Node Heading(this Node text) => text.SemiBold().TextColor(static t => t.Text).Set(static t => t.Title, static (n, v) => n.TextSize(v));

    public static Node ButtonLook(this Node node, Tone tone = Tone.Plain, Scale scale = Scale.Regular)
    {
        node.Flex().ItemsCenter().JustifyCenter().FlexNone().Cursor(CursorStyle.Pointer).Border()
            .Set(static t => t.Button, (n, b) =>
            {
                float k = scale == Scale.Small ? 0.8f : 1;
                n.H(b.Height * k).Px(b.PadX * k).Rounded(b.Radius * k).Weight(b.Weight);
            })
            .Set(t => scale == Scale.Small ? t.Small : t.Body, static (n, v) => n.TextSize(v))
            .Set(static t => t.Quick, static (n, d) => n.Transition(StyleProps.Colors, d));
        _ = tone switch
        {
            Tone.Brand => node.Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent).BorderColor(static t => t.Accent)
                .Hover(static s => s.Bg(static t => t.AccentHover)),
            Tone.Danger => node.Bg(static t => t.Surface).TextColor(static t => t.Danger).BorderColor(static t => t.Danger)
                .Hover(static s => s.Bg(static t => t.Danger).TextColor(static t => t.TextOnAccent)),
            _ => node.Bg(static t => t.Surface).TextColor(static t => t.Text).BorderColor(static t => t.Border)
                .Hover(static s => s.Bg(static t => t.Selection)),
        };

        if (tone == Tone.Danger && scale == Scale.Small)
        {
            node.Border(2);
        }

        return node.Active(static s => s.Bg(s.Harbor().BrandDeep).TextColor(s.Harbor().OnBrand))
            .When(NodeStates.Disabled, static s => s.Bg(static t => t.Background).TextColor(static t => t.TextMuted).BorderColor(static t => t.Border));
    }

    public static Node Button(string label, Action press, Tone tone = Tone.Plain, Scale scale = Scale.Regular, Func<bool>? disabled = null) =>
        new HButton { Disabled = disabled }.Root(Div().ButtonLook(tone, scale).OnClick(_ => press()).Child(Text(label).NoWrap()));

    public static Node FieldLook(this Node field) => field
        .Set(static t => (t.RowHeight, t.Radius, t.Body, t.Unit), static (n, v) => n.H(MathF.Max(28, v.RowHeight * 0.8f)).Rounded(v.Radius).TextSize(v.Body).Px(v.Unit * 2));
}
