using Iodine.CSUI;

namespace Iodine.CSUI.Skins.iOS;

/// <summary>What UIKit does to a theme: a tint, more contrast, and what lies over the screen.</summary>
internal static class Themed
{
    /// <summary>UIKit's shade of what is pressed: fainter in light mode, a fifth of the way to white in dark.</summary>
    public static Rgba Pressed(Theme theme, Rgba color) =>
        theme.IsDark ? Lighter(color, 0.2f) : color.WithAlpha(color.A * 0.75f);

    public static Rgba Lighter(Rgba c, float part) => new(c.R + (1 - c.R) * part, c.G + (1 - c.G) * part, c.B + (1 - c.B) * part, c.A);

    /// <summary>A color on the way from one to another, as one drawn over the other as far as it has come.</summary>
    public static Rgba Between(Rgba from, Rgba to, float part)
    {
        part = Math.Clamp(part, 0, 1);
        float a = float.Lerp(from.A, to.A, part);
        float Mix(float x, float y) => a == 0 ? 0 : float.Lerp(x * from.A, y * to.A, part) / a;
        return new(Mix(from.R, to.R), Mix(from.G, to.G), Mix(from.B, to.B), a);
    }

    /// <summary>
    /// A color as half of what is under it shows through, as UIKit draws a disabled control. What covered the rest of the control
    /// goes on covering it, so it is mixed with the background rather than faint itself.
    /// </summary>
    public static Rgba Half(Theme theme, Rgba color) => color.A == 1 ? Mix(theme.Background, color, 0.5f) : color.WithAlpha(color.A / 2);

    public static Theme WithTint(Theme theme, Func<Theme, Rgba> tint) => WithTint(theme, tint(theme));

    static Theme WithTint(Theme theme, Rgba tint) => theme with
    {
        Accent = tint,
        AccentHover = tint,
        AccentPressed = Pressed(theme, tint),
        Focus = tint,
        Selection = tint.WithAlpha(theme.IsDark ? 0.3f : 0.2f),
    };

    public static Theme Elevated(Theme theme) =>
        !theme.IsDark || IosColors.Theirs ? theme
            : IosColors.Strong ? theme with { Background = Rgba.Hex(0x242426), Surface = Rgba.Hex(0x363638), SurfaceRaised = Rgba.Hex(0x444446) }
            : theme with { Background = Rgba.Hex(0x1C1C1E), Surface = Rgba.Hex(0x2C2C2E), SurfaceRaised = Rgba.Hex(0x3A3A3C) };

    /// <summary>A theme as someone sees it who asks for more contrast: one of the skin's in UIKit's stronger colours, any other as the framework makes it.</summary>
    public static Theme Stronger(Theme theme)
    {
        if (Preferences.ContrastColors is { } colors)
        {
            return theme.WithContrastColors(colors);
        }

        if (theme.Name != Ios.Light.Name && theme.Name != Ios.Dark.Name)
        {
            return theme.WithMoreContrast();
        }

        bool dark = theme.IsDark;
        var strong = theme with
        {
            Surface = Rgba.Hex(dark ? 0x242426u : 0xEBEBF0u),
            SurfaceRaised = Rgba.Hex(dark ? 0x363638u : 0xFFFFFFu),
            TextMuted = dark ? Rgba.Hex(0xEBEBF5, 0.698f) : Rgba.Hex(0x3C3C43, 0.8f),
            TextDisabled = dark ? Rgba.Hex(0xEBEBF5, 0.549f) : Rgba.Hex(0x3C3C43, 0.698f),
            BorderStrong = dark ? Rgba.Hex(0xEBEBF5, 0.549f) : Rgba.Hex(0x3C3C43, 0.698f),
            Danger = IosColors.SystemRed(theme),
            Warning = IosColors.SystemOrange(theme),
            Success = IosColors.SystemGreen(theme),
        };
        strong = WithTint(strong, StrongerTint(theme));
        return strong with { TextOnAccent = Between(Rgba.White, strong.Accent) >= Reads ? Rgba.White : Rgba.Black };
    }

    /// <summary>The contrast text needs with what it is on.</summary>
    const double Reads = 4.5;

    /// <summary>
    /// A color for text over a fill on the theme's background: the color, and for someone who asks for more contrast as much
    /// further towards black, or white in dark mode, as it takes to read, and a little more. UIKit leaves some of its own short of that.
    /// </summary>
    public static Rgba Readable(Theme theme, Rgba color, Rgba fill)
    {
        if (!IosColors.Strong)
        {
            return color;
        }

        var under = Mix(theme.Background, fill, fill.A);
        var end = theme.IsDark ? Rgba.White : Rgba.Black;
        float part = 0;
        while (part < 1 && Between(Mix(color, end, part), under) < Reads + 0.2)
        {
            part += 0.05f;
        }

        return part == 0 ? color : Mix(color, end, part);
    }

    /// <summary>A color for text on a fill: white as UIKit's, and black for someone who asks for more contrast where white doesn't read.</summary>
    public static Rgba On(Rgba fill) => !IosColors.Strong || Between(Rgba.White, fill) >= Reads ? Rgba.White : Rgba.Black;

    static Rgba Mix(Rgba from, Rgba to, float part) =>
        new(from.R + (to.R - from.R) * part, from.G + (to.G - from.G) * part, from.B + (to.B - from.B) * part, 1);

    static double Between(Rgba a, Rgba b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    static double Luminance(Rgba c) => 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);

    static double Linear(float v) => v <= 0.04045f ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);

    static readonly Func<Theme, Rgba>[] s_colors =
    [
        IosColors.SystemBlue, IosColors.SystemRed, IosColors.SystemOrange, IosColors.SystemYellow, IosColors.SystemGreen, IosColors.SystemMint,
        IosColors.SystemTeal, IosColors.SystemCyan, IosColors.SystemIndigo, IosColors.SystemPurple, IosColors.SystemPink, IosColors.SystemBrown,
    ];

    static readonly uint[] s_light = [0x0088FF, 0xFF383C, 0xFF8D28, 0xFFCC00, 0x34C759, 0x00C8B3, 0x00C3D0, 0x00C0E8, 0x6155F5, 0xCB30E0, 0xFF2D55, 0xAC7F5E];
    static readonly uint[] s_dark = [0x0091FF, 0xFF4245, 0xFF9230, 0xFFD600, 0x30D158, 0x00DAC3, 0x00D2E0, 0x3CD3FE, 0x6D7CFF, 0xDB34F2, 0xFF375F, 0xB78A66];

    static Rgba StrongerTint(Theme theme)
    {
        uint[] usual = theme.IsDark ? s_dark : s_light;
        for (int i = 0; i < usual.Length; i++)
        {
            var strong = s_colors[i](theme);
            if (theme.Accent == Rgba.Hex(usual[i]) || theme.Accent == strong)
            {
                return strong;
            }
        }

        return theme.WithMoreContrast().Accent;
    }
}
