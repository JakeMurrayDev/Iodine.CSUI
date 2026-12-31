using Iodine.CSUI;

namespace Iodine.CSUI.Skins.iOS;

/// <summary>Provides UIKit's system colors, each as a function of the theme it is drawn in: <c>.Bg(IosColors.SystemGroupedBackground)</c>.</summary>
/// <remarks>
/// <para>They have UIKit's names and values: another in light than in dark, another for someone who asks for more contrast,
/// and the backgrounds another on what lies over the screen (<see cref="Ios.Elevated"/>). Six of the backgrounds are the
/// theme's own <see cref="Theme.Background"/>, <see cref="Theme.Surface"/> and <see cref="Theme.SurfaceRaised"/>, so a theme
/// of the app's with others changes them too.</para>
/// <para>Under a Windows contrast theme the labels, lines and backgrounds are the person's own colors.</para>
/// </remarks>
public static class IosColors
{
    internal static bool Strong => Preferences.IncreaseContrast;

    internal static bool Theirs => Strong && Preferences.ContrastColors is not null;

    static Rgba Of(Theme theme, uint light, uint dark, uint lightStrong, uint darkStrong) =>
        Rgba.Hex(Strong ? theme.IsDark ? darkStrong : lightStrong : theme.IsDark ? dark : light);

    static Rgba Label(Theme theme, float light, float dark, float lightStrong, float darkStrong) =>
        Theirs ? theme.TextDisabled : Rgba.Hex(theme.IsDark ? 0xEBEBF5u : 0x3C3C43u,
            Strong ? theme.IsDark ? darkStrong : lightStrong : theme.IsDark ? dark : light);

    static Rgba Fill(Theme theme, uint gray, float light, float dark, float lightStrong, float darkStrong) =>
        Theirs ? theme.SurfaceRaised : Rgba.Hex(gray, Strong ? theme.IsDark ? darkStrong : lightStrong : theme.IsDark ? dark : light);

    /// <summary>Gets the background of a screen.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color: white, black, and a dark gray where a dark theme is elevated.</returns>
    public static Rgba SystemBackground(Theme theme) => theme.Background;

    /// <summary>Gets the background of what is grouped on a screen, such as a card.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba SecondarySystemBackground(Theme theme) => theme.Surface;

    /// <summary>Gets the background of what is grouped on a card.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba TertiarySystemBackground(Theme theme) => theme.SurfaceRaised;

    /// <summary>Gets the background of a screen with grouped rows on it, as Settings has.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color: a light gray in light mode, black in dark.</returns>
    public static Rgba SystemGroupedBackground(Theme theme) => theme.IsDark ? theme.Background : theme.Surface;

    /// <summary>Gets the background of a group of rows.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color: white in light mode, a dark gray in dark.</returns>
    public static Rgba SecondarySystemGroupedBackground(Theme theme) => theme.IsDark ? theme.Surface : theme.Background;

    /// <summary>Gets the background of what is grouped in a row.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba TertiarySystemGroupedBackground(Theme theme) => theme.IsDark ? theme.SurfaceRaised : theme.Surface;

    /// <summary>Gets the color of text.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The theme's <see cref="Theme.Text"/>.</returns>
    public static Rgba Label(Theme theme) => theme.Text;

    /// <summary>Gets the color of text that says less, such as a caption.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The theme's <see cref="Theme.TextMuted"/>.</returns>
    public static Rgba SecondaryLabel(Theme theme) => theme.TextMuted;

    /// <summary>Gets the color of what can't be used now, and of the chevron at a row's end.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba TertiaryLabel(Theme theme) => Label(theme, 0.298f, 0.298f, 0.698f, 0.549f);

    /// <summary>Gets the faintest color of text.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba QuaternaryLabel(Theme theme) => Label(theme, 0.1765f, 0.1569f, 0.549f, 0.4f);

    /// <summary>Gets the color of the text in an empty field.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba PlaceholderText(Theme theme) => TertiaryLabel(theme);

    /// <summary>Gets the color of a line between two rows, which what is under it shows through.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The theme's <see cref="Theme.Border"/>.</returns>
    public static Rgba Separator(Theme theme) => theme.Border;

    /// <summary>Gets the color of a line that nothing shows through.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba OpaqueSeparator(Theme theme) => Theirs ? theme.Border : Rgba.Hex(theme.IsDark ? 0x2A2A2Cu : 0xE7E7E8u);

    /// <summary>Gets the fill of thin and small shapes, such as a slider's track.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color, which what is under it shows through.</returns>
    public static Rgba SystemFill(Theme theme) => Fill(theme, 0x787880, 0.2f, 0.36f, 0.28f, 0.44f);

    /// <summary>Gets the fill of shapes of a middling size, such as a gray button.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color, which what is under it shows through.</returns>
    public static Rgba SecondarySystemFill(Theme theme) => Fill(theme, 0x787880, 0.16f, 0.32f, 0.24f, 0.4f);

    /// <summary>Gets the fill of large shapes, such as a field.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color, which what is under it shows through.</returns>
    public static Rgba TertiarySystemFill(Theme theme) => Fill(theme, 0x767680, 0.12f, 0.24f, 0.2f, 0.32f);

    /// <summary>Gets the fill of large shapes with much in them.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color, which what is under it shows through.</returns>
    public static Rgba QuaternarySystemFill(Theme theme) => Fill(theme, theme.IsDark ? 0x767680u : 0x747480u, 0.08f, 0.18f, 0.16f, 0.26f);

    /// <summary>Gets the system's gray.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba SystemGray(Theme theme) => Of(theme, 0x8E8E93, 0x8E8E93, 0x6C6C70, 0xAEAEB2);

    /// <summary>Gets the second of the system's grays, nearer the background than the first.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba SystemGray2(Theme theme) => Of(theme, 0xAEAEB2, 0x636366, 0x8E8E93, 0x7C7C80);

    /// <summary>Gets the third of the system's grays.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba SystemGray3(Theme theme) => Of(theme, 0xC7C7CC, 0x48484A, 0xAEAEB2, 0x545456);

    /// <summary>Gets the fourth of the system's grays.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba SystemGray4(Theme theme) => Of(theme, 0xD1D1D6, 0x3A3A3C, 0xBCBCC0, 0x444446);

    /// <summary>Gets the fifth of the system's grays.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba SystemGray5(Theme theme) => Of(theme, 0xE5E5EA, 0x2C2C2E, 0xD8D8DC, 0x363638);

    /// <summary>Gets the sixth of the system's grays, the nearest to the background.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba SystemGray6(Theme theme) => Of(theme, 0xF2F2F7, 0x1C1C1E, 0xEBEBF0, 0x242426);

    /// <summary>Gets the system's red, for what destroys something.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba SystemRed(Theme theme) => Of(theme, 0xFF383C, 0xFF4245, 0xE9152D, 0xFF6165);

    /// <summary>Gets the system's orange.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba SystemOrange(Theme theme) => Of(theme, 0xFF8D28, 0xFF9230, 0xC55300, 0xFFA056);

    /// <summary>Gets the system's yellow.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba SystemYellow(Theme theme) => Of(theme, 0xFFCC00, 0xFFD600, 0xA16A00, 0xFEDF43);

    /// <summary>Gets the system's green, which a switch that is on has.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba SystemGreen(Theme theme) => Of(theme, 0x34C759, 0x30D158, 0x008932, 0x4AD968);

    /// <summary>Gets the system's mint.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba SystemMint(Theme theme) => Of(theme, 0x00C8B3, 0x00DAC3, 0x008575, 0x54DFCB);

    /// <summary>Gets the system's teal.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba SystemTeal(Theme theme) => Of(theme, 0x00C3D0, 0x00D2E0, 0x008198, 0x3BDDEC);

    /// <summary>Gets the system's cyan.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba SystemCyan(Theme theme) => Of(theme, 0x00C0E8, 0x3CD3FE, 0x007EAE, 0x6DD9FF);

    /// <summary>Gets the system's blue, the tint of an app that picks none.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba SystemBlue(Theme theme) => Of(theme, 0x0088FF, 0x0091FF, 0x1E6EF4, 0x5CB8FF);

    /// <summary>Gets the system's indigo.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba SystemIndigo(Theme theme) => Of(theme, 0x6155F5, 0x6D7CFF, 0x564ADE, 0xA7AAFF);

    /// <summary>Gets the system's purple.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba SystemPurple(Theme theme) => Of(theme, 0xCB30E0, 0xDB34F2, 0xB02FC2, 0xEA8DFF);

    /// <summary>Gets the system's pink.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba SystemPink(Theme theme) => Of(theme, 0xFF2D55, 0xFF375F, 0xE7124D, 0xFF8AC4);

    /// <summary>Gets the system's brown.</summary>
    /// <param name="theme">The theme it is drawn in.</param>
    /// <returns>The color.</returns>
    public static Rgba SystemBrown(Theme theme) => Of(theme, 0xAC7F5E, 0xB78A66, 0x956D51, 0xDBA679);
}
