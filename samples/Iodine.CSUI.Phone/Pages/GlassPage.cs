using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Phone;

/// <summary>
/// Glass drawn by the framework beside the system's own, the same shapes over the same picture, which scrolls under both. The
/// system's has continuous corners alone, so the page has them.
/// </summary>
static class GlassPage
{
    /// <summary>The picture repeats after as much as a half is tall, so both halves always lie over the same part of it.</summary>
    const float Period = 300;

    static readonly Signal<bool> s_dark = Signal(false), s_clear = Signal(false), s_tinted = Signal(false), s_together = Signal(false);
    static readonly Signal<int> s_taps = Signal(0);
    static readonly Rgba[] s_stripes = [Rgba.Hex(0x111827), Rgba.Hex(0xF97316), Rgba.Hex(0xFFFFFF), Rgba.Hex(0x2563EB), Rgba.Hex(0xFACC15), Rgba.Hex(0x111827), Rgba.Hex(0x16A34A), Rgba.Hex(0xFFFFFF), Rgba.Hex(0xDB2777)];

    public static Node Build() => ProvideTheme(static () => s_dark.Value ? Theme.Dark : Theme.Light, Page);

    static Node Page()
    {
        var gap = Animated(s_together.Peek() ? 0f : 48f);
        Effect(() => gap.SpringTo(s_together.Value ? 0 : 48));
        return Div().SizeFull().Relative().CornerCurve(CornerCurve.Continuous).TextColor(static t => t.Text).Children(
            Div().SizeFull().OverflowYScroll().FlexCol().Label("Picture").Children([.. Enumerable.Range(0, 8).Select(static _ => Picture())]),
            Div().Absolute().Top(0).Left(0).Right(0).FlexCol().Children(
                Half("Rendered", GlassDrawing.Rendered, gap), Half("Native", GlassDrawing.Native, gap)),
            Div().Absolute().Bottom(12).Left(20).Right(20).FlexRow().JustifyBetween().GlassGroup(0).Children(
                Toggle("Dark", s_dark), Toggle("Clear", s_clear), Toggle("Tint", s_tinted), Toggle("Together", s_together)));
    }

    static Node Half(string name, GlassDrawing drawing, Animated<float> gap)
    {
        Glass Of(bool interactive) => new()
        {
            Variant = s_clear.Value ? GlassVariant.Clear : GlassVariant.Regular,
            Tint = s_tinted.Value ? Themes.Current.Accent.WithAlpha(0.8f) : null,
            Interactive = interactive,
            Drawing = drawing,
        };

        Node Round(string letter) => Div().Size(56).Rounded(28).FlexNone().FlexRow().ItemsCenter().JustifyCenter().Glass(() => Of(false)).Child(Text(letter).SemiBold());

        return Div().H(Period).FlexNone().FlexCol().Gap(16).Px(20).Pt(12).Role(Role.Group).Label(name).Children(
            Div().H(48).Px(20).Rounded(24).FlexNone().FlexRow().ItemsCenter().JustifyBetween().Glass(() => Of(false)).Children(
                Text(name).SemiBold(),
                Text(static t => t.Append("Tapped ").Append(s_taps.Value)).TabularNums()),
            Div().FlexRow().FlexNone().ItemsCenter().JustifyBetween().Children(
                Div().FlexRow().GlassGroup(30).Gap(() => gap.Value).Children(Round("A"), Round("B")),
                Div().Role(Role.Button).Focusable().H(44).Px(18).Rounded(22).FlexRow().ItemsCenter().Glass(() => Of(true))
                    .OnClick(static _ => s_taps.Value++).Child(Text("Press me").SemiBold())),
            Div().H(108).P(20).Rounded(28).FlexNone().FlexCol().Gap(6).Glass(() => Of(false)).Children(
                Text("A card").SemiBold(), Text("What is on the glass is drawn by the framework in both halves.")));
    }

    static Node Picture() =>
        Div().H(Period).FlexNone().FlexCol().Bg(Gradient.Linear(160, Rgba.Hex(0xFDE68A), Rgba.Hex(0xFB7185), Rgba.Hex(0x0EA5E9))).Children(
            Div().H(74).FlexNone(),
            Div().H(72).FlexNone().FlexRow().Children([.. s_stripes.Select(static c => Div().Flex1().Bg(c))]),
            Div().Flex1().Px(12).Py(8).TextColor(Rgba.Hex(0x111827)).Child(
                Text("The first ferry leaves at ten past six, if the fog has lifted. Bring a coat, as the wind off the water is colder than it looks. Tea is served on the lower deck until we round the lighthouse, and the last boat home is at a quarter to nine.").TextSize(17)));

    static Node Toggle(string name, Signal<bool> on) =>
        Div().Role(Role.Button).Focusable().FlexRow().ItemsCenter().FlexNone().H(40).Px(16).Rounded(20)
            .Glass(() => Glass.Regular with { Interactive = true, Tint = on.Value ? Themes.Current.Accent : null })
            .TextColor(t => on.Value ? t.TextOnAccent : t.Text)
            .OnClick(_ => on.Value = !on.Value).Child(Text(name).SemiBold());
}
