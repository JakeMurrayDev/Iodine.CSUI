using Iodine.CSUI;

namespace Iodine.CSUI.Skins.Mac;

internal static class MacColors
{
    static Rgba Ink(Theme theme, float alpha) => (theme.IsDark ? Rgba.White : Rgba.Black).WithAlpha(alpha);

    public static Rgba Fill(Theme theme) => Ink(theme, 0.10f);

    public static Rgba SecondaryFill(Theme theme) => Ink(theme, 0.08f);

    public static Rgba TertiaryFill(Theme theme) => Ink(theme, 0.05f);

    public static Rgba QuaternaryFill(Theme theme) => Ink(theme, 0.03f);

    public static Rgba Pressed(Theme theme) => Ink(theme, 0.18f);

    public static Rgba Selected(Theme theme) => Ink(theme, 0.20f);

    public static Rgba TertiaryLabel(Theme theme) => Ink(theme, 0.26f);

    public static Rgba Knob(Theme theme) => Rgba.White;

    public static Rgba DisabledKnob(Theme theme) => theme.IsDark ? Rgba.Hex(0x8A8A8A) : Rgba.White;

    public static Rgba FieldBackground(Theme theme) => theme.IsDark ? Rgba.Hex(0x161616) : Rgba.White;

    public static Rgba FieldBorder(Theme theme) => Ink(theme, theme.IsDark ? 0.12f : 0.15f);
}
