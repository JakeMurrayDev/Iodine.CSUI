namespace Iodine.CSUI.TideBoard;

/// <summary>Tide board's design system: what a theme's colours leave out.</summary>
/// <param name="Unit">The step that spacing is counted in.</param>
/// <param name="Control">The height of a button.</param>
/// <param name="Body">The size of ordinary words.</param>
/// <param name="Small">The size of names, units and the numbers along a plot.</param>
/// <param name="Title">The size of the board's name.</param>
/// <param name="Figure">The size of a tile's number.</param>
/// <param name="Hero">The size of the one number the board leads with.</param>
/// <param name="Plot">The height of a plot.</param>
/// <param name="Stroke">The width of a plot's lines.</param>
/// <param name="First">The colour of a plot's first line.</param>
/// <param name="Second">The colour of its second.</param>
/// <param name="Grid">The colour of the lines behind them.</param>
/// <param name="Track">The colour of what a bar has yet to fill.</param>
public sealed record BoardTokens(
    float Unit, float Control, float Body, float Small, float Title, float Figure, float Hero, float Plot, float Stroke, Rgba First, Rgba Second, Rgba Grid, Rgba Track)
{
    /// <summary>How far the dot at a line's end reaches, with the ring around it.</summary>
    public float DotRoom => Stroke * 2 + 2;
}

/// <summary>The looks the board comes in: a desk in the harbour office, and a screen on its wall read from across the room.</summary>
public static class Treatments
{
    /// <summary>The look at a desk.</summary>
    public static Theme Office { get; } = new Theme
    {
        Name = "Office",
        IsDark = false,
        Background = Rgba.Hex(0xEEF2F5),
        Surface = Rgba.Hex(0xFFFFFF),
        SurfaceRaised = Rgba.Hex(0xFFFFFF),
        Overlay = Rgba.Hex(0x0E1B26, 0.4f),
        Text = Rgba.Hex(0x0E1B26),
        TextMuted = Rgba.Hex(0x4A5A67),
        TextOnAccent = Rgba.Hex(0xFFFFFF),
        Border = Rgba.Hex(0xD5DDE3),
        BorderStrong = Rgba.Hex(0x74838F),
        Accent = Rgba.Hex(0x0B5CAD),
        AccentHover = Rgba.Hex(0x094C90),
        AccentPressed = Rgba.Hex(0x073D74),
        Focus = Rgba.Hex(0x0B5CAD),
        Selection = Rgba.Hex(0xCFE2F5),
        Danger = Rgba.Hex(0xA81B2B),
        Warning = Rgba.Hex(0x8A5200),
        Success = Rgba.Hex(0x17633F),
        RadiusSm = 4,
        RadiusMd = 8,
        RadiusLg = 12,
        FocusRingWidth = 2,
        FocusRingOffset = 2,
    }.With(new BoardTokens(4, 34, 14, 12, 18, 26, 56, 168, 2, Rgba.Hex(0x0B5CAD), Rgba.Hex(0xB4500B), Rgba.Hex(0xE3E9ED), Rgba.Hex(0xCFE2F5)));

    /// <summary>The look on the wall: dark, so it doesn't light the room, and large.</summary>
    public static Theme Wall { get; } = (Office with
    {
        Name = "Wall",
        IsDark = true,
        Background = Rgba.Hex(0x04090E),
        Surface = Rgba.Hex(0x0C141C),
        SurfaceRaised = Rgba.Hex(0x16222D),
        Overlay = Rgba.Hex(0x000000, 0.6f),
        Text = Rgba.Hex(0xF0F6FA),
        TextMuted = Rgba.Hex(0xA9BAC7),
        TextOnAccent = Rgba.Hex(0x04121F),
        Border = Rgba.Hex(0x22313E),
        BorderStrong = Rgba.Hex(0x647A8B),
        Accent = Rgba.Hex(0x6DB6FA),
        AccentHover = Rgba.Hex(0x8CC6FB),
        AccentPressed = Rgba.Hex(0xABD6FC),
        Focus = Rgba.Hex(0x6DB6FA),
        Selection = Rgba.Hex(0x173A5A),
        Danger = Rgba.Hex(0xFF8A86),
        Warning = Rgba.Hex(0xF7C04A),
        Success = Rgba.Hex(0x69D39B),
        RadiusSm = 2,
        RadiusMd = 4,
        RadiusLg = 6,
    }).With(new BoardTokens(6, 48, 21, 18, 28, 46, 104, 330, 3, Rgba.Hex(0x4CA3F5), Rgba.Hex(0xE07B2E), Rgba.Hex(0x1C2934), Rgba.Hex(0x173A5A)));

    /// <summary>Both of them.</summary>
    public static readonly Theme[] All = [Office, Wall];

    /// <summary>The tokens of the theme here, followed by a binding that reads them.</summary>
    public static BoardTokens Tokens => Themes.Current.Get<BoardTokens>();
}
