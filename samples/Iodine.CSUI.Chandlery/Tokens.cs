namespace Iodine.CSUI.Chandlery;

/// <summary>Chandlery's design system: what a theme's colours leave out.</summary>
/// <param name="Unit">The step that spacing is counted in.</param>
/// <param name="Control">The height of a button and of a field.</param>
/// <param name="Body">The size of names and of most words.</param>
/// <param name="Small">The size of makers, hints and counts.</param>
/// <param name="Title">The size of headings.</param>
/// <param name="Card">The least a card is wide.</param>
/// <param name="Corner">How round a photo is.</param>
/// <param name="Waiting">What shows where a photo will be.</param>
/// <param name="Stage">What is around a photo that fills the window.</param>
/// <param name="Fade">How many milliseconds that photo takes to come and go.</param>
public sealed record ShopTokens(float Unit, float Control, float Body, float Small, float Title, float Card, float Corner, Rgba Waiting, Rgba Stage, double Fade);

/// <summary>The looks Chandlery comes in: a counter by the window, dense and square, and a back room under a lamp, larger and round.</summary>
public static class Treatments
{
    /// <summary>The look by day.</summary>
    public static Theme Daylight { get; } = new Theme
    {
        Name = "Daylight",
        IsDark = false,
        Background = Rgba.Hex(0xF2F5F4),
        Surface = Rgba.Hex(0xFFFFFF),
        SurfaceRaised = Rgba.Hex(0xFFFFFF),
        Overlay = Rgba.Hex(0x12201C, 0.4f),
        Text = Rgba.Hex(0x12201C),
        TextMuted = Rgba.Hex(0x4A5B55),
        TextOnAccent = Rgba.Hex(0xFFFFFF),
        Border = Rgba.Hex(0xD5DDDA),
        BorderStrong = Rgba.Hex(0x74857F),
        Accent = Rgba.Hex(0x0B6653),
        AccentHover = Rgba.Hex(0x085645),
        AccentPressed = Rgba.Hex(0x064638),
        Focus = Rgba.Hex(0x0B6653),
        Selection = Rgba.Hex(0xD3EBE4),
        Danger = Rgba.Hex(0xA3182A),
        Warning = Rgba.Hex(0x7D4E00),
        Success = Rgba.Hex(0x17633F),
        RadiusSm = 2,
        RadiusMd = 3,
        RadiusLg = 4,
        FocusRingWidth = 2,
        FocusRingOffset = 2,
    }.With(new ShopTokens(4, 32, 14, 12, 18, 168, 3, Rgba.Hex(0xE2E8E6), Rgba.Hex(0xF2F5F4), 120));

    /// <summary>The look under a lamp.</summary>
    public static Theme Lamplight { get; } = (Daylight with
    {
        Name = "Lamplight",
        IsDark = true,
        Background = Rgba.Hex(0x14110D),
        Surface = Rgba.Hex(0x1E1A14),
        SurfaceRaised = Rgba.Hex(0x282219),
        Overlay = Rgba.Hex(0x000000, 0.6f),
        Text = Rgba.Hex(0xF6ECDD),
        TextMuted = Rgba.Hex(0xBEAD95),
        TextOnAccent = Rgba.Hex(0x1F1403),
        Border = Rgba.Hex(0x3A3125),
        BorderStrong = Rgba.Hex(0x8E7C62),
        Accent = Rgba.Hex(0xF2B14C),
        AccentHover = Rgba.Hex(0xF6C373),
        AccentPressed = Rgba.Hex(0xFAD49A),
        Focus = Rgba.Hex(0xF2B14C),
        Selection = Rgba.Hex(0x4B3818),
        Danger = Rgba.Hex(0xFF9A8F),
        Warning = Rgba.Hex(0xF2C26B),
        Success = Rgba.Hex(0x7FD6A3),
        RadiusSm = 6,
        RadiusMd = 20,
        RadiusLg = 16,
    }).With(new ShopTokens(5, 40, 16, 14, 22, 232, 14, Rgba.Hex(0x282219), Rgba.Hex(0x080705), 200));

    /// <summary>Both of them.</summary>
    public static readonly Theme[] All = [Daylight, Lamplight];

    /// <summary>The tokens of the theme here, followed by a binding that reads them.</summary>
    public static ShopTokens Tokens => Themes.Current.Get<ShopTokens>();
}
