using Iodine.CSUI;

namespace Iodine.CSUI.Skins.Mac;

/// <summary>
/// AppKit's shades that no token of the theme is. For someone who asks for more contrast the faint ones give way to the
/// theme's own, which have it, and in their contrast theme the surfaces do too.
/// </summary>
internal static class MacColors
{
    static bool Strong => Preferences.IncreaseContrast;

    static bool Theirs => Strong && Preferences.ContrastColors is not null;

    static Rgba Ink(Theme theme, float alpha) => (theme.IsDark ? Rgba.White : Rgba.Black).WithAlpha(alpha);

    public static Rgba Fill(Theme theme) => Ink(theme, Strong ? 0.2f : 0.10f);

    public static Rgba Off(Theme theme) => Strong ? theme.BorderStrong : Fill(theme);

    public static Rgba SecondaryFill(Theme theme) => Ink(theme, Strong ? 0.18f : 0.08f);

    public static Rgba TertiaryFill(Theme theme) => Ink(theme, 0.05f);

    public static Rgba QuaternaryFill(Theme theme) => Ink(theme, 0.03f);

    public static Rgba SelectedContent(Theme theme) => Strong ? theme.Accent : Accents.SelectedContent(theme);

    public static Rgba UnemphasizedSelection(Theme theme) => Theirs ? theme.SurfaceRaised : theme.IsDark ? Rgba.Hex(0x464646) : Rgba.Hex(0xDCDCDC);

    public static Rgba Tooltip(Theme theme) => Theirs ? theme.Background : theme.IsDark ? Rgba.Hex(0x2D2D2D) : Rgba.Hex(0xF4F4F4);

    public static Rgba Popover(Theme theme) => Theirs ? theme.Background : theme.IsDark ? Rgba.Hex(0x2A2A2A) : Rgba.Hex(0xFAFAFA);

    public static Rgba Panel(Theme theme) => Theirs ? theme.Background : theme.IsDark ? Rgba.Hex(0x2C2C2C) : Rgba.Hex(0xF6F6F6);

    public static Rgba Track(Theme theme) => Ink(theme, Strong ? 0.3f : theme.IsDark ? 0.08f : 0.06f);

    public static Rgba SecondaryLabel(Theme theme) => Strong ? theme.TextMuted : Ink(theme, theme.IsDark ? 0.55f : 0.5f);

    public static Rgba Pressed(Theme theme) => Ink(theme, 0.18f);

    public static Rgba Selected(Theme theme) => Theirs ? theme.Accent : Ink(theme, 0.20f);

    public static Rgba SelectedLabel(Theme theme) => Theirs ? theme.TextOnAccent : theme.Text;

    public static Rgba ToolbarLabel(Theme theme) => Strong ? theme.Text : Ink(theme, 0.7f);

    public static Rgba TertiaryLabel(Theme theme) => Strong ? theme.TextDisabled : Ink(theme, 0.26f);

    public static Rgba Knob(Theme theme) => Strong ? theme.Background : Rgba.White;

    public static Rgba SliderKnob(Theme theme) => Strong ? theme.Text : Rgba.White;

    public static Rgba DisabledKnob(Theme theme) => theme.IsDark ? Rgba.Hex(0x8A8A8A) : Rgba.White;

    public static Rgba FieldBackground(Theme theme) => Theirs ? theme.Background : theme.IsDark ? Rgba.Hex(0x161616) : Rgba.White;

    public static Rgba FieldBorder(Theme theme) => Strong ? theme.BorderStrong : Ink(theme, theme.IsDark ? 0.12f : 0.15f);

    public static Rgba Menu(Theme theme) => Theirs ? theme.Background : theme.IsDark ? Rgba.Hex(0x1C1C1C) : Rgba.Hex(0xFBFBFB);

    public static Rgba MenuBorder(Theme theme) => Strong ? theme.Border : Rgba.Black.WithAlpha(theme.IsDark ? 0.5f : 0.2f);

    public static Rgba Separator(Theme theme) => Strong ? theme.Border : Ink(theme, 0.1f);
}
