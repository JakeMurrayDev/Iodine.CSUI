namespace Iodine.CSUI.Bridge;

/// <summary>
/// Bridge's design system: what a theme's colours leave out. One set of recipes reads them, and a treatment is a theme
/// that holds a set.
/// </summary>
/// <param name="Unit">The step that spacing is counted in.</param>
/// <param name="RowHeight">The height of a row, and of a control.</param>
/// <param name="Radius">The corner of a panel.</param>
/// <param name="Body">The size of most text.</param>
/// <param name="Small">The size of labels and headers.</param>
/// <param name="Title">The size of a panel's title.</param>
/// <param name="Quick">How long a colour takes to change.</param>
public sealed record BridgeTokens(float Unit, float RowHeight, float Radius, float Body, float Small, float Title, TimeSpan Quick);

/// <summary>The looks Bridge comes in: a dense one for a desk, by day and by night, and a large one for a touch screen.</summary>
public static class Treatments
{
    static readonly BridgeTokens Dense = new(4, 28, 4, 13, 12, 15, TimeSpan.FromMilliseconds(80));
    static readonly BridgeTokens Large = new(6, 48, 14, 17, 15, 22, TimeSpan.FromMilliseconds(160));

    /// <summary>The dense look, by day.</summary>
    public static Theme Desk { get; } = new Theme
    {
        Name = "Desk",
        IsDark = false,
        Background = Rgba.Hex(0xE9EDF2),
        Surface = Rgba.Hex(0xFFFFFF),
        SurfaceRaised = Rgba.Hex(0xFFFFFF),
        Overlay = Rgba.Hex(0x14213A, 0.35f),
        Text = Rgba.Hex(0x14213A),
        TextMuted = Rgba.Hex(0x4C5A72),
        TextOnAccent = Rgba.Hex(0xFFFFFF),
        Border = Rgba.Hex(0xC9D0DA),
        BorderStrong = Rgba.Hex(0x6A7891),
        Accent = Rgba.Hex(0x0B6E69),
        AccentHover = Rgba.Hex(0x075E5A),
        AccentPressed = Rgba.Hex(0x064B48),
        Focus = Rgba.Hex(0x0B6E69),
        Selection = Rgba.Hex(0xD3EBE9),
        Danger = Rgba.Hex(0xB3261E),
        Warning = Rgba.Hex(0x8A5300),
        Success = Rgba.Hex(0x1E6B34),
        RadiusSm = 3,
        RadiusMd = 4,
        RadiusLg = 8,
        FocusRingWidth = 2,
        FocusRingOffset = 1,
    }.With(Dense);

    /// <summary>The dense look, by night.</summary>
    public static Theme Night { get; } = (Desk with
    {
        Name = "Night",
        IsDark = true,
        Background = Rgba.Hex(0x0B1220),
        Surface = Rgba.Hex(0x141E32),
        SurfaceRaised = Rgba.Hex(0x1C2842),
        Overlay = Rgba.Hex(0x000000, 0.5f),
        Text = Rgba.Hex(0xF0F4FA),
        TextMuted = Rgba.Hex(0xA9B7CF),
        TextOnAccent = Rgba.Hex(0x06201F),
        Border = Rgba.Hex(0x2F3D5C),
        BorderStrong = Rgba.Hex(0x8494B2),
        Accent = Rgba.Hex(0x46CDC5),
        AccentHover = Rgba.Hex(0x74DDD7),
        AccentPressed = Rgba.Hex(0x9BE8E3),
        Focus = Rgba.Hex(0x46CDC5),
        Selection = Rgba.Hex(0x1C4A4C),
        Danger = Rgba.Hex(0xFF9A91),
        Warning = Rgba.Hex(0xF2B84B),
        Success = Rgba.Hex(0x7FD69A),
    }).With(Dense);

    /// <summary>The large look, for a touch screen.</summary>
    public static Theme Deck { get; } = (Desk with
    {
        Name = "Deck",
        Background = Rgba.Hex(0xFFF6EE),
        Border = Rgba.Hex(0xEBD5C7),
        BorderStrong = Rgba.Hex(0x7B6A60),
        TextMuted = Rgba.Hex(0x5B5566),
        Accent = Rgba.Hex(0xB43C17),
        AccentHover = Rgba.Hex(0x9A3010),
        AccentPressed = Rgba.Hex(0x7F260B),
        Focus = Rgba.Hex(0xB43C17),
        Selection = Rgba.Hex(0xFFE2D6),
        RadiusSm = 10,
        RadiusMd = 14,
        RadiusLg = 22,
        FocusRingWidth = 3,
        FocusRingOffset = 2,
    }).With(Large);

    /// <summary>All of them, in the order the commands list them.</summary>
    public static readonly Theme[] All = [Desk, Night, Deck];

    /// <summary>The tokens of the theme here, followed by a binding that reads them.</summary>
    public static BridgeTokens Tokens => Themes.Current.Get<BridgeTokens>();
}
