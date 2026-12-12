using Iodine.CSUI;

namespace Iodine.CSUI.Skins.Mac;

internal static class MacColors
{
    static Rgba Ink(Theme theme, float alpha) => (theme.IsDark ? Rgba.White : Rgba.Black).WithAlpha(alpha);

    public static Rgba Fill(Theme theme) => Ink(theme, 0.10f);

    public static Rgba SecondaryFill(Theme theme) => Ink(theme, 0.08f);

    public static Rgba TertiaryFill(Theme theme) => Ink(theme, 0.05f);

    public static Rgba QuaternaryFill(Theme theme) => Ink(theme, 0.03f);

    public static Rgba SelectedContent(Theme theme) => Accents.SelectedContent(theme);

    public static Rgba UnemphasizedSelection(Theme theme) => theme.IsDark ? Rgba.Hex(0x464646) : Rgba.Hex(0xDCDCDC);

    public static Rgba Tooltip(Theme theme) => theme.IsDark ? Rgba.Hex(0x2D2D2D) : Rgba.Hex(0xF4F4F4);

    public static Rgba Popover(Theme theme) => theme.IsDark ? Rgba.Hex(0x2A2A2A) : Rgba.Hex(0xFAFAFA);

    public static Rgba Panel(Theme theme) => theme.IsDark ? Rgba.Hex(0x2C2C2C) : Rgba.Hex(0xF6F6F6);

    public static Rgba Track(Theme theme) => Ink(theme, theme.IsDark ? 0.08f : 0.06f);

    public static Rgba SecondaryLabel(Theme theme) => Ink(theme, theme.IsDark ? 0.55f : 0.5f);

    public static Rgba Pressed(Theme theme) => Ink(theme, 0.18f);

    public static Rgba Selected(Theme theme) => Ink(theme, 0.20f);

    public static Rgba TertiaryLabel(Theme theme) => Ink(theme, 0.26f);

    public static Rgba Knob(Theme theme) => Rgba.White;

    public static Rgba DisabledKnob(Theme theme) => theme.IsDark ? Rgba.Hex(0x8A8A8A) : Rgba.White;

    public static Rgba FieldBackground(Theme theme) => theme.IsDark ? Rgba.Hex(0x161616) : Rgba.White;

    public static Rgba FieldBorder(Theme theme) => Ink(theme, theme.IsDark ? 0.12f : 0.15f);

    public static Rgba Menu(Theme theme) => theme.IsDark ? Rgba.Hex(0x1C1C1C) : Rgba.Hex(0xFBFBFB);

    public static Rgba MenuBorder(Theme theme) => Rgba.Black.WithAlpha(theme.IsDark ? 0.5f : 0.2f);

    public static Rgba Separator(Theme theme) => Ink(theme, 0.1f);
}
