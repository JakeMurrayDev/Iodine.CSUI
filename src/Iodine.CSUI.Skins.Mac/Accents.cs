using Iodine.CSUI;

namespace Iodine.CSUI.Skins.Mac;

internal readonly record struct AccentColors(Rgba Accent, Rgba Focus, Rgba SelectedContent, Rgba SelectedText);

internal static class Accents
{
    static readonly (AccentColors Light, AccentColors Dark)[] Table =
    [
        (Of(0x007AFF, 0x0067F4, 0.5f, 0x0064E1, 0xB3D7FF), Of(0x007AFF, 0x1AA9FF, 0.5f, 0x0059D1, 0x3F638B)),
        (Of(0x953D96, 0x842685, 0.5f, 0x7D2A7E, 0xDFC5E0), Of(0xA550A7, 0xDC78DE, 0.5f, 0x803482, 0x705771)),
        (Of(0xF74F9E, 0xEC398D, 0.5f, 0xD93B86, 0xFDCBE2), Of(0xF74F9E, 0xFF77D4, 0.5f, 0xC93379, 0x89576E)),
        (Of(0xE0383E, 0xD32127, 0.5f, 0xC4262B, 0xF6C4C5), Of(0xFF5257, 0xFF7A80, 0.5f, 0xD13539, 0x8B5759)),
        (Of(0xF7821B, 0xEC7002, 0.5f, 0xD96B0A, 0xFDDABB), Of(0xF7821B, 0xFFB33A, 0.5f, 0xC96003, 0x896647)),
        (Of(0xFFC726, 0xF4B90E, 0.5f, 0xE1AC15, 0xFFEEBE), Of(0xFFC600, 0xFFFF1A, 0.5f, 0xD19E00, 0x8B7A3F)),
        (Of(0x62BA46, 0x4EAB30, 0.5f, 0x4DA033, 0xD0EAC8), Of(0x62BA46, 0x8DF56C, 0.5f, 0x43932A, 0x5C7654)),
        (Of(0x989898, 0x99999E, 1f, 0x808080, 0xE0E0E0), Of(0x8C8C8C, 0xC3C3C3, 0.5f, 0x696969, 0x696969)),
    ];

    static readonly Theme?[] Themes = new Theme?[Table.Length * 2];

    public static AccentColors Of(MacAccent accent, bool dark)
    {
        var (light, darkColors) = Table[(int)accent];
        return dark ? darkColors : light;
    }

    public static Theme ThemeOf(MacAccent accent, bool dark)
    {
        int i = (int)accent * 2 + (dark ? 1 : 0);
        if (Themes[i] is { } theme)
        {
            return theme;
        }

        var c = Of(accent, dark);
        var baseTheme = dark ? Mac.Dark : Mac.Light;
        theme = accent == MacAccent.Blue ? baseTheme : baseTheme with
        {
            Name = baseTheme.Name + " " + accent,
            Accent = c.Accent,
            AccentHover = c.Accent,
            AccentPressed = Darker(c.Accent),
            Focus = c.Focus,
            Selection = c.SelectedText,
        };
        Themes[i] = theme;
        return theme;
    }

    public static Rgba SelectedContent(Theme theme)
    {
        foreach (var (light, dark) in Table)
        {
            var c = theme.IsDark ? dark : light;
            if (c.Accent == theme.Accent)
            {
                return c.SelectedContent;
            }
        }

        return Darker(theme.Accent);
    }

    public static MacAccent Nearest(Rgba color)
    {
        var best = MacAccent.Blue;
        float distance = float.MaxValue;
        for (int i = 0; i < Table.Length; i++)
        {
            foreach (var c in (ReadOnlySpan<AccentColors>)[Table[i].Light, Table[i].Dark])
            {
                float dr = c.Accent.R - color.R, dg = c.Accent.G - color.G, db = c.Accent.B - color.B;
                float d = dr * dr + dg * dg + db * db;
                if (d < distance)
                {
                    distance = d;
                    best = (MacAccent)i;
                }
            }
        }

        return best;
    }

    static AccentColors Of(uint accent, uint focus, float focusAlpha, uint selectedContent, uint selectedText) =>
        new(Rgba.Hex(accent), Rgba.Hex(focus, focusAlpha), Rgba.Hex(selectedContent), Rgba.Hex(selectedText));

    static Rgba Darker(Rgba c) => new(c.R * 0.8f, c.G * 0.8f, c.B * 0.8f, c.A);
}
