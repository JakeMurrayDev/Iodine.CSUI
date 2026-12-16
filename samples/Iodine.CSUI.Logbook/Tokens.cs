namespace Iodine.CSUI.Logbook;

/// <summary>Logbook's design system: what a theme's colours leave out.</summary>
/// <param name="Unit">The step that spacing is counted in.</param>
/// <param name="Control">The height of a button.</param>
/// <param name="Body">The size of the app's own words.</param>
/// <param name="Small">The size of names, hints and counts.</param>
/// <param name="Page">The size of the document's words.</param>
/// <param name="Leading">How tall a line of the document is, in letters.</param>
/// <param name="Mark">What is behind words someone commented on.</param>
/// <param name="MarkBar">The bar beside their lines.</param>
/// <param name="Edge">How thick a comment's leading edge is.</param>
public sealed record LogTokens(float Unit, float Control, float Body, float Small, float Page, float Leading, Rgba Mark, Rgba MarkBar, float Edge);

/// <summary>The looks Logbook comes in: a fair copy on paper, and the night watch's screen, larger and square.</summary>
public static class Treatments
{
    /// <summary>Ink on paper.</summary>
    public static Theme FairCopy { get; } = new Theme
    {
        Name = "Fair copy",
        IsDark = false,
        Background = Rgba.Hex(0xF1ECE2),
        Surface = Rgba.Hex(0xFFFDF8),
        SurfaceRaised = Rgba.Hex(0xFFFFFF),
        Overlay = Rgba.Hex(0x221C10, 0.4f),
        Text = Rgba.Hex(0x221C10),
        TextMuted = Rgba.Hex(0x625843),
        TextOnAccent = Rgba.Hex(0xFFFFFF),
        Border = Rgba.Hex(0xDDD4C2),
        BorderStrong = Rgba.Hex(0x8C8068),
        Accent = Rgba.Hex(0x7A2E1D),
        AccentHover = Rgba.Hex(0x672516),
        AccentPressed = Rgba.Hex(0x541D10),
        Focus = Rgba.Hex(0x7A2E1D),
        Selection = Rgba.Hex(0xF3D9CB),
        Danger = Rgba.Hex(0xA3182A),
        Warning = Rgba.Hex(0x7D4E00),
        Success = Rgba.Hex(0x2B6138),
        RadiusSm = 4,
        RadiusMd = 8,
        RadiusLg = 12,
        FocusRingWidth = 2,
        FocusRingOffset = 2,
    }.With(new LogTokens(4, 32, 14, 12, 16, 1.6f, Rgba.Hex(0xFBEBB8), Rgba.Hex(0xB98B12), 3));

    /// <summary>For dark-adapted eyes.</summary>
    public static Theme NightWatch { get; } = (FairCopy with
    {
        Name = "Night watch",
        IsDark = true,
        Background = Rgba.Hex(0x0B1013),
        Surface = Rgba.Hex(0x131A1E),
        SurfaceRaised = Rgba.Hex(0x1C252A),
        Overlay = Rgba.Hex(0x000000, 0.6f),
        Text = Rgba.Hex(0xE7EFF0),
        TextMuted = Rgba.Hex(0x9FB0B4),
        TextOnAccent = Rgba.Hex(0x04211F),
        Border = Rgba.Hex(0x2A373D),
        BorderStrong = Rgba.Hex(0x7F9399),
        Accent = Rgba.Hex(0x5FD3C4),
        AccentHover = Rgba.Hex(0x82DFD3),
        AccentPressed = Rgba.Hex(0xA4E9E0),
        Focus = Rgba.Hex(0x5FD3C4),
        Selection = Rgba.Hex(0x1F4D50),
        Danger = Rgba.Hex(0xFF9C9C),
        Warning = Rgba.Hex(0xF2C46D),
        Success = Rgba.Hex(0x86D6A1),
        RadiusSm = 0,
        RadiusMd = 0,
        RadiusLg = 0,
    }).With(new LogTokens(5, 36, 15, 13, 17, 1.65f, Rgba.Hex(0x3A3414), Rgba.Hex(0xE0B93E), 2));

    /// <summary>Both of them.</summary>
    public static readonly Theme[] All = [FairCopy, NightWatch];

    /// <summary>The tokens of the theme here, followed by a binding that reads them.</summary>
    public static LogTokens Tokens => Themes.Current.Get<LogTokens>();
}
