using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.iOS;

public static partial class Ios
{
    /// <summary>Builds a button with a title, as a <c>UIButton</c> draws one of its configurations.</summary>
    /// <remarks>
    /// The app gives it a click handler as it would any node: <c>Ios.Button("Save", IosButtonStyle.Filled).OnClick(_ => Save())</c>.
    /// It is as high as its text and paddings, and takes touches within 44 points whatever its size.
    /// </remarks>
    /// <param name="title">The button's title.</param>
    /// <param name="style">How it is drawn.</param>
    /// <param name="role">What it does.</param>
    /// <param name="size">The button's size.</param>
    /// <param name="icon">A picture before the title, drawn in the title's color; <see langword="null"/> for none.</param>
    /// <param name="busy">A function that says whether something turns in the icon's place, read as a signal; <see langword="null"/> for never.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The button's node.</returns>
    public static Node Button(string title, IosButtonStyle style = IosButtonStyle.Plain, IosButtonRole role = IosButtonRole.Normal,
        IosControlSize size = IosControlSize.Medium, SvgDocument? icon = null, Func<bool>? busy = null, Func<bool>? disabled = null)
    {
        var m = Metrics.Of(size);
        var node = Div().FlexRow().ItemsCenter().JustifyCenter().Gap(Metrics.IconGap).Px(m.PaddingX)
            .MinH(() => TextSizes.Height(m.Text, Preferences.TextScale) + 2 * m.PaddingY);
        if (icon is not null)
        {
            node.Child(Glyph(icon, m.Text, IconShare));
        }

        return Dressed(node.Child(Text(title).NoWrap()), style, role, size, disabled);
    }

    /// <summary>How much larger than its text an icon beside it is, as a symbol of UIKit's is with its margins.</summary>
    const float IconShare = 1.355f;

    static Node Dressed(Node node, IosButtonStyle style, IosButtonRole role, IosControlSize size, Func<bool>? disabled)
    {
        Capsule(Font(node, Metrics.Of(size).Text)).HitOutset(0, size == IosControlSize.Large ? 0 : size == IosControlSize.Small ? 8 : 5);
        Func<Theme, Rgba> tint = role == IosButtonRole.Destructive ? IosColors.SystemRed : static t => t.Accent;
        switch (style)
        {
            case IosButtonStyle.Plain:
                node.TextColor(tint).Active(s => s.TextColor(t => Themed.Pressed(t, tint(t))));
                break;
            case IosButtonStyle.Gray:
                node.Bg(IosColors.SecondarySystemFill).TextColor(role == IosButtonRole.Destructive ? tint : static t => t.Text)
                    .Active(static s => s.Bg(static t => ButtonColors.GrayPressed(t)).TextColor(static t => Themed.Pressed(t, t.Text)));
                break;
            case IosButtonStyle.Tinted:
                node.Bg(t => ButtonColors.Tinted(t, tint(t))).TextColor(t => ButtonColors.OnTinted(t, tint(t)))
                    .Active(s => s.Bg(t => ButtonColors.TintedPressed(t, tint(t))).TextColor(t => ButtonColors.OnTintedPressed(t, tint(t))));
                break;
            case IosButtonStyle.Filled:
                node.Bg(tint).TextColor(static t => t.TextOnAccent)
                    .Active(s => s.Bg(t => Themed.Pressed(t, tint(t))).TextColor(static t => t.TextOnAccent.WithAlpha(0.75f)));
                break;
            case IosButtonStyle.ProminentGlass:
                node.Glass(t => Iodine.CSUI.Glass.Regular with { Interactive = true, Tint = disabled is not null && disabled() ? ButtonColors.DisabledGlass(t) : tint(t) })
                    .TextColor(static t => t.TextOnAccent);
                break;
            default:
                node.Glass((style == IosButtonStyle.ClearGlass ? Iodine.CSUI.Glass.Clear : Iodine.CSUI.Glass.Regular) with { Interactive = true })
                    .TextColor(role == IosButtonRole.Destructive ? tint : static t => t.Text)
                    .Active(static s => s.TextColor(static t => Themed.Pressed(t, t.Text)));
                break;
        }

        node.When(NodeStates.Disabled, style is IosButtonStyle.Gray or IosButtonStyle.Tinted or IosButtonStyle.Filled
            ? static s => s.Bg(ButtonColors.Disabled).TextColor(IosColors.TertiaryLabel)
            : static s => s.TextColor(IosColors.TertiaryLabel));
        if (role == IosButtonRole.Primary)
        {
            node.DefaultButton();
        }
        else if (role == IosButtonRole.Cancel)
        {
            node.CancelButton();
        }

        return new HL.Button { Disabled = disabled }.Root(node);
    }
}

/// <summary>The shades <c>UIButtonConfiguration</c> makes of a color for its states.</summary>
internal static class ButtonColors
{
    public static Rgba Tinted(Theme theme, Rgba tint) => tint.WithAlpha(theme.IsDark ? 0.25f : 0.18f);

    public static Rgba TintedPressed(Theme theme, Rgba tint) => tint.WithAlpha(theme.IsDark ? 0.175f : 0.117f);

    public static Rgba OnTinted(Theme theme, Rgba tint) => Themed.Readable(theme, tint, Tinted(theme, tint));

    public static Rgba OnTintedPressed(Theme theme, Rgba tint) => IosColors.Strong ? OnTinted(theme, tint) : theme.IsDark ? Themed.Lighter(tint, 0.1f) : tint.WithAlpha(0.75f);

    public static Rgba GrayPressed(Theme theme)
    {
        var fill = IosColors.SecondarySystemFill(theme);
        return theme.IsDark ? Themed.Lighter(fill, 0.14f).WithAlpha(fill.A + 0.032f) : fill.WithAlpha(fill.A * 0.75f);
    }

    public static Rgba Disabled(Theme theme)
    {
        var fill = IosColors.SecondarySystemFill(theme);
        return IosColors.Theirs ? fill : fill.WithAlpha(fill.A * 0.75f);
    }

    public static Rgba DisabledGlass(Theme theme) => theme.IsDark ? Rgba.White.WithAlpha(0.16f) : Rgba.Black.WithAlpha(0.16f);
}
