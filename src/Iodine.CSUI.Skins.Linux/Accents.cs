using Iodine.CSUI;

namespace Iodine.CSUI.Skins.Linux;

/// <summary>
/// GNOME's accent colors, which fill controls, and the shades of them that are written with: libadwaita keeps a color's hue
/// and moves its lightness, in Oklab, to where it reads on a light or a dark page.
/// </summary>
internal static class Accents
{
    const float LightPage = 0.5f, DarkPage = 0.85f;

    static readonly Rgba[] s_colors =
    [
        Rgba.Hex(0x3584E4), Rgba.Hex(0x2190A4), Rgba.Hex(0x3A944A), Rgba.Hex(0xC88800), Rgba.Hex(0xED5B00),
        Rgba.Hex(0xE62D42), Rgba.Hex(0xD56199), Rgba.Hex(0x9141AC), Rgba.Hex(0x6F8396),
    ];

    public static Rgba ColorOf(AdwAccent accent) => (uint)accent < (uint)s_colors.Length
        ? s_colors[(int)accent]
        : throw new ArgumentOutOfRangeException(nameof(accent), "Iodine: There is no such accent color.");

    public static Theme ThemeOf(AdwAccent accent, bool dark)
    {
        var fill = ColorOf(accent);
        return (dark ? Adw.DarkBase : Adw.LightBase) with
        {
            Accent = fill,
            AccentHover = Mix(fill, Rgba.White, 0.1f),
            AccentPressed = Mix(fill, AdwColors.Ink, 0.2f),
            Focus = Written(fill, dark).WithAlpha(0.5f),
            Selection = fill.WithAlpha(0.3f),
        };
    }

    /// <summary>The accent GNOME would take for a color another desktop gives, by its hue.</summary>
    public static AdwAccent Nearest(Rgba color)
    {
        var (_, a, b) = ToOklab(color);
        if (MathF.Sqrt(a * a + b * b) < 0.04f)
        {
            return AdwAccent.Slate;
        }

        float hue = MathF.Atan2(b, a) * 180 / MathF.PI;
        return (hue < 0 ? hue + 360 : hue) switch
        {
            > 345 => AdwAccent.Pink,
            > 280 => AdwAccent.Purple,
            > 230 => AdwAccent.Blue,
            > 175 => AdwAccent.Teal,
            > 115 => AdwAccent.Green,
            > 75.5f => AdwAccent.Yellow,
            > 35 => AdwAccent.Orange,
            > 10 => AdwAccent.Red,
            _ => AdwAccent.Pink,
        };
    }

    /// <summary>The shade of a color to write text and draw focus rings in, on a light or a dark page.</summary>
    public static Rgba Written(Rgba color, bool dark)
    {
        var (l, a, b) = ToOklab(color);
        l = dark ? MathF.Max(l, DarkPage) : MathF.Min(l, LightPage);
        float x = Cubed(l + 0.3963377774f * a + 0.2158037573f * b);
        float y = Cubed(l - 0.1055613458f * a - 0.0638541728f * b);
        float z = Cubed(l - 0.0894841775f * a - 1.2914855480f * b);
        return new Rgba(
            Encoded(4.0767416621f * x - 3.3077115913f * y + 0.2309699292f * z),
            Encoded(-1.2684380046f * x + 2.6097574011f * y - 0.3413193965f * z),
            Encoded(-0.0041960863f * x - 0.7034186147f * y + 1.7076147010f * z), 1);
    }

    public static Rgba Mix(Rgba from, Rgba to, float part) =>
        new(from.R + (to.R - from.R) * part, from.G + (to.G - from.G) * part, from.B + (to.B - from.B) * part, 1);

    static (float L, float A, float B) ToOklab(Rgba c)
    {
        float r = Linear(c.R), g = Linear(c.G), b = Linear(c.B);
        float x = MathF.Cbrt(0.4122214708f * r + 0.5363325363f * g + 0.0514459929f * b);
        float y = MathF.Cbrt(0.2119034982f * r + 0.6806995451f * g + 0.1073969566f * b);
        float z = MathF.Cbrt(0.0883024619f * r + 0.2817188376f * g + 0.6299787005f * b);
        return (0.2104542553f * x + 0.7936177850f * y - 0.0040720468f * z,
            1.9779984951f * x - 2.4285922050f * y + 0.4505937099f * z,
            0.0259040371f * x + 0.7827717662f * y - 0.8086757660f * z);
    }

    static float Cubed(float v) => v * v * v;

    static float Linear(float v) => v <= 0.04045f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f);

    static float Encoded(float v)
    {
        v = Math.Clamp(v, 0, 1);
        return v <= 0.0031308f ? v * 12.92f : 1.055f * MathF.Pow(v, 1 / 2.4f) - 0.055f;
    }
}
