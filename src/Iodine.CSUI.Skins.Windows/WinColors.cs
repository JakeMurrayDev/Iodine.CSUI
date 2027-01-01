using Iodine.CSUI;

namespace Iodine.CSUI.Skins.Windows;

/// <summary>
/// WinUI's shades that no token of the theme is, written as its theme resources write them: alpha, red, green, blue. For
/// someone who asks for more contrast the faint ones give way to the theme's own, which have it, and in their contrast
/// theme the surfaces do too.
/// </summary>
internal static class WinColors
{
    static bool Strong => Preferences.IncreaseContrast;

    /// <summary>Whether everything is in the colours of the person's contrast theme, where a selected row is filled with the accent.</summary>
    public static bool Theirs => Strong && Preferences.ContrastColors is not null;

    public static Rgba Shade(uint argb) => Rgba.Hex(argb & 0xFFFFFF, (argb >> 24) / 255f);

    static Rgba Of(Theme theme, uint light, uint dark) => Shade(theme.IsDark ? dark : light);

    static Rgba Surface(Theme theme, uint light, uint dark) => Theirs ? theme.Background : Of(theme, light, dark);

    static Rgba Line(Theme theme, uint light, uint dark) => Strong ? theme.Border : Of(theme, light, dark);

    public static Rgba Control(Theme theme) => Surface(theme, 0xB3FFFFFF, 0x0FFFFFFF);

    public static Rgba ControlHover(Theme theme) => Theirs ? theme.SurfaceRaised : Of(theme, 0x80F9F9F9, 0x15FFFFFF);

    public static Rgba ControlPressed(Theme theme) => Theirs ? theme.SurfaceRaised : Of(theme, 0x4DF9F9F9, 0x08FFFFFF);

    public static Rgba ControlDisabled(Theme theme) => Surface(theme, 0x4DF9F9F9, 0x0BFFFFFF);

    public static Rgba InputActive(Theme theme) => Surface(theme, 0xFFFFFFFF, 0xB31E1E1E);

    public static Rgba Thumb(Theme theme) => Surface(theme, 0xFFFFFFFF, 0xFF454545);

    public static Rgba Outlined(Theme theme) => Strong ? theme.BorderStrong : Of(theme, 0x72000000, 0x8BFFFFFF);

    public static Rgba StrongDisabled(Theme theme) => Strong ? theme.TextDisabled : Of(theme, 0x51000000, 0x3FFFFFFF);

    public static Rgba Well(Theme theme) => Surface(theme, 0x06000000, 0x19000000);

    public static Rgba WellHover(Theme theme) => Theirs ? theme.SurfaceRaised : Of(theme, 0x0F000000, 0x0BFFFFFF);

    public static Rgba WellPressed(Theme theme) => Theirs ? theme.SurfaceRaised : Of(theme, 0x18000000, 0x12FFFFFF);

    public static Rgba Hovered(Theme theme) => Theirs ? theme.SurfaceRaised : Of(theme, 0x09000000, 0x0FFFFFFF);

    public static Rgba Pressed(Theme theme) => Theirs ? theme.SurfaceRaised : Of(theme, 0x06000000, 0x0AFFFFFF);

    public static Rgba Selected(Theme theme) => Theirs ? theme.Accent : Of(theme, 0x09000000, 0x0FFFFFFF);

    public static Rgba SelectedHovered(Theme theme) => Theirs ? theme.AccentHover : Of(theme, 0x06000000, 0x0AFFFFFF);

    public static Rgba SelectedText(Theme theme) => Theirs ? theme.TextOnAccent : theme.Text;

    public static Rgba Highlight(Theme theme) => Theirs ? theme.Accent : Hovered(theme);

    public static Rgba AccentDisabled(Theme theme) => Strong ? Rgba.Transparent : Of(theme, 0x37000000, 0x28FFFFFF);

    public static Rgba AccentDisabledEdge(Theme theme) => Strong ? theme.TextDisabled : Rgba.Transparent;

    public static Rgba OnAccentPressed(Theme theme) => Strong ? theme.TextOnAccent : Of(theme, 0xB3FFFFFF, 0x80000000);

    public static Rgba OnAccentDisabled(Theme theme) => Strong ? theme.TextDisabled : Of(theme, 0xFFFFFFFF, 0x87FFFFFF);

    public static Rgba AccentText(Theme theme) => Strong ? theme.Accent : Accents.LinksOf(theme).Rest;

    public static Rgba AccentTextHover(Theme theme) => Strong ? theme.AccentHover : Accents.LinksOf(theme).Hovered;

    public static Rgba AccentTextPressed(Theme theme) => Strong ? theme.AccentPressed : Accents.LinksOf(theme).Pressed;

    public static Rgba Edge(Theme theme) => Line(theme, 0x0F000000, 0x12FFFFFF);

    public static Rgba EdgeTop(Theme theme) => Line(theme, 0x0F000000, 0x18FFFFFF);

    public static Rgba EdgeBottom(Theme theme) => Line(theme, 0x29000000, 0x12FFFFFF);

    public static Rgba AccentEdge(Theme theme) => Strong ? Rgba.Transparent : Shade(0x14FFFFFF);

    public static Rgba AccentEdgeBottom(Theme theme) => Strong ? Rgba.Transparent : Of(theme, 0x66000000, 0x23000000);

    public static Rgba StrongDisabledEdge(Theme theme) => Strong ? theme.TextDisabled : Of(theme, 0x37000000, 0x28FFFFFF);

    public static Rgba CardEdge(Theme theme) => Line(theme, 0x0F000000, 0x19000000);

    public static Rgba PopupEdge(Theme theme) => Line(theme, 0x0F000000, 0x33000000);

    public static Rgba DialogEdge(Theme theme) => Strong ? theme.Border : Shade(0x66757575);

    public static Rgba Divider(Theme theme) => Line(theme, 0x0F000000, 0x15FFFFFF);

    public static Rgba Card(Theme theme) => Surface(theme, 0xB3FFFFFF, 0x0DFFFFFF);

    public static Rgba CardSecondary(Theme theme) => Surface(theme, 0x80F6F6F6, 0x08FFFFFF);

    public static Rgba Popup(Theme theme) => Surface(theme, 0xFFF9F9F9, 0xFF2C2C2C);

    public static Rgba DialogTop(Theme theme) => Surface(theme, 0xFFFFFFFF, 0xFF2B2B2B);

    public static Rgba Layer(Theme theme) => Surface(theme, 0x80FFFFFF, 0x4C3A3A3A);

    public static Rgba Inverse(Theme theme) => Theirs ? theme.TextOnAccent : Of(theme, 0xFFFFFFFF, 0xE4000000);

    /// <summary>The fill of a chosen day, which only a contrast theme has: there it lies on a band of the color its ring has.</summary>
    public static Rgba Ringed(Theme theme) => Theirs ? theme.Background : Rgba.Transparent;

    /// <summary>The band behind the days of a range. WinUI picks no ranges, so it is a tint of the accent, half of it until the range's second end is picked.</summary>
    public static Rgba Band(Theme theme, bool preview) => Theirs ? theme.Accent : theme.Accent.WithAlpha((theme.IsDark ? 0.28f : 0.16f) * (preview ? 0.5f : 1));

    /// <summary>A day's number on the band.</summary>
    public static Rgba OnBand(Theme theme) => Theirs ? theme.TextOnAccent : theme.Text;

    /// <summary>The ring in today's fill on the band, which in a contrast theme has the same color as the fill.</summary>
    public static Rgba TodayOnBand(Theme theme) => Theirs ? theme.TextOnAccent : Rgba.Transparent;

    public static Rgba Severity(Theme theme, WinSeverity severity) => Theirs ? theme.Background : severity switch
    {
        WinSeverity.Success => Of(theme, 0xFFDFF6DD, 0xFF393D1B),
        WinSeverity.Warning => Of(theme, 0xFFFFF4CE, 0xFF433519),
        WinSeverity.Error => Of(theme, 0xFFFDE7E9, 0xFF442726),
        _ => Of(theme, 0x80F6F6F6, 0x08FFFFFF),
    };

    public static Rgba SeverityIcon(Theme theme, WinSeverity severity) => severity switch
    {
        WinSeverity.Success => theme.Success,
        WinSeverity.Warning => theme.Warning,
        WinSeverity.Error => theme.Danger,
        _ => theme.Accent,
    };
}

/// <summary>The accent's shades that WinUI writes links in, which fill nothing and so are no token of the theme.</summary>
internal readonly record struct WinLinks(Rgba Rest, Rgba Hovered, Rgba Pressed);
