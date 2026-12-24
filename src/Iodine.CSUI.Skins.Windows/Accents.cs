using System.Collections.Concurrent;

using Iodine.CSUI;

namespace Iodine.CSUI.Skins.Windows;

/// <summary>The accent's shades: Windows 11's own for the blue it starts with, and shades that text reads on for a color of the app's.</summary>
internal static class Accents
{
    const float Reads = 4.5f;

    static readonly Rgba s_lightPage = Rgba.Hex(0xF3F3F3), s_darkPage = Rgba.Hex(0x202020);

    public static readonly AccentShades Blue = new(Rgba.Hex(0x99EBFF), Rgba.Hex(0x4CC2FF), Rgba.Hex(0x0091F8), Rgba.Hex(0x0078D4),
        Rgba.Hex(0x0067C0), Rgba.Hex(0x003E92), Rgba.Hex(0x001A68));

    public static Theme ThemeOf(in AccentShades accent, bool dark)
    {
        var (fill, links) = dark
            ? (accent.Light2, new WinLinks(accent.Light3, accent.Light3, accent.Light2))
            : (accent.Dark1, new WinLinks(accent.Dark2, accent.Dark3, accent.Dark1));
        if (links != LinksBeside(fill, dark))
        {
            s_links[(fill, dark)] = links;
        }

        return (dark ? Win.DarkBase : Win.LightBase) with
        {
            Accent = fill,
            AccentHover = fill.WithAlpha(0.9f),
            AccentPressed = fill.WithAlpha(0.8f),
            Selection = fill.WithAlpha(0.4f),
        };
    }

    /// <summary>
    /// The shades links are written in beside a fill that Windows made with them; those beside any other are worked out
    /// from it. They are no tokens on the theme, since a theme with tokens of an app's own keeps to light or dark whatever
    /// the person's contrast theme is.
    /// </summary>
    static readonly ConcurrentDictionary<(Rgba Fill, bool Dark), WinLinks> s_links = new();

    public static WinLinks LinksOf(Theme theme) =>
        s_links.TryGetValue((theme.Accent, theme.IsDark), out var links) ? links : LinksBeside(theme.Accent, theme.IsDark);

    static WinLinks LinksBeside(Rgba fill, bool dark) =>
        dark ? new WinLinks(Lightest(fill), Lightest(fill), fill) : new WinLinks(Darker(fill), Darkest(fill), fill);

    static Rgba Lightest(Rgba light2) => Until(Mix(light2, Rgba.White, 0.5f), Rgba.White, s_darkPage);

    static Rgba Darker(Rgba dark1) => Until(Mix(dark1, Rgba.Black, 0.35f), Rgba.Black, s_lightPage);

    static Rgba Darkest(Rgba dark1) => Mix(dark1, Rgba.Black, 0.65f);

    public static AccentShades ShadesOf(Rgba accent)
    {
        accent = accent.WithAlpha(1);
        if (accent == Blue.Accent)
        {
            return Blue;
        }

        var dark1 = Until(Mix(accent, Rgba.Black, 0.14f), Rgba.Black, Rgba.White);
        var light2 = Until(Mix(accent, Rgba.White, 0.4f), Rgba.White, Rgba.Black);
        return new AccentShades(
            Lightest(light2), light2, Mix(accent, Rgba.White, 0.15f), accent, dark1, Darker(dark1), Darkest(dark1));
    }

    /// <summary>A color moved on towards <paramref name="end"/> until it and <paramref name="other"/> read on each other.</summary>
    static Rgba Until(Rgba color, Rgba end, Rgba other)
    {
        for (int i = 0; i < 20 && Contrast(color, other) < Reads; i++)
        {
            color = Mix(color, end, 0.1f);
        }

        return color;
    }

    public static float Contrast(Rgba a, Rgba b)
    {
        float x = Luminance(a), y = Luminance(b);
        return (MathF.Max(x, y) + 0.05f) / (MathF.Min(x, y) + 0.05f);
    }

    static float Luminance(Rgba c)
    {
        return 0.2126f * Linear(c.R) + 0.7152f * Linear(c.G) + 0.0722f * Linear(c.B);

        static float Linear(float v) => v <= 0.04045f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f);
    }

    static Rgba Mix(Rgba from, Rgba to, float part) =>
        new(from.R + (to.R - from.R) * part, from.G + (to.G - from.G) * part, from.B + (to.B - from.B) * part, 1);
}
