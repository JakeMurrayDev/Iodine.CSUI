namespace Iodine.CSUI.Galley;

/// <summary>Galley's design system: what a theme's colours leave out. Sizes of text are before the cook's own scale.</summary>
/// <param name="Unit">The step that spacing is counted in.</param>
/// <param name="Control">The least height of anything to press: a finger's width, and some.</param>
/// <param name="Knob">How wide the knob of a slider is.</param>
/// <param name="Rail">How thick its track is.</param>
/// <param name="Body">The size of most words.</param>
/// <param name="Small">The size of hints.</param>
/// <param name="Title">The size of headings.</param>
/// <param name="Plate">The stove's top.</param>
/// <param name="Cold">A ring that is off.</param>
/// <param name="Hot">A ring on full.</param>
/// <param name="Slide">How many milliseconds something takes to slide home.</param>
public sealed record GalleyTokens(float Unit, float Control, float Knob, float Rail, float Body, float Small, float Title, Rgba Plate, Rgba Cold, Rgba Hot, double Slide);

/// <summary>The looks Galley comes in: white enamel with a blue rim, and cast iron.</summary>
public static class Treatments
{
    /// <summary>White enamel, round and roomy.</summary>
    public static Theme Enamel { get; } = new Theme
    {
        Name = "Enamel",
        IsDark = false,
        Background = Rgba.Hex(0xE9EEF5),
        Surface = Rgba.Hex(0xFFFFFF),
        SurfaceRaised = Rgba.Hex(0xFFFFFF),
        Overlay = Rgba.Hex(0x14203A, 0.45f),
        Text = Rgba.Hex(0x14203A),
        TextMuted = Rgba.Hex(0x4B587A),
        TextOnAccent = Rgba.Hex(0xFFFFFF),
        Border = Rgba.Hex(0xC9D3E3),
        BorderStrong = Rgba.Hex(0x1E3F8A),
        Accent = Rgba.Hex(0x1E3F8A),
        AccentHover = Rgba.Hex(0x183474),
        AccentPressed = Rgba.Hex(0x112757),
        Focus = Rgba.Hex(0x1E3F8A),
        Selection = Rgba.Hex(0xD6E1F8),
        Danger = Rgba.Hex(0xA5230F),
        Warning = Rgba.Hex(0x7A4B00),
        Success = Rgba.Hex(0x1C6138),
        RadiusSm = 10,
        RadiusMd = 26,
        RadiusLg = 22,
        FocusRingWidth = 3,
        FocusRingOffset = 2,
    }.With(new GalleyTokens(4, 52, 36, 8, 17, 15, 22, Rgba.Hex(0xFFFFFF), Rgba.Hex(0xC9D3E3), Rgba.Hex(0xD8391B), 200));

    /// <summary>Cast iron, square and heavy, for the night.</summary>
    public static Theme Iron { get; } = (Enamel with
    {
        Name = "Iron",
        IsDark = true,
        Background = Rgba.Hex(0x121315),
        Surface = Rgba.Hex(0x1F2124),
        SurfaceRaised = Rgba.Hex(0x292C30),
        Overlay = Rgba.Hex(0x000000, 0.6f),
        Text = Rgba.Hex(0xF3EEE4),
        TextMuted = Rgba.Hex(0xB9B4AA),
        TextOnAccent = Rgba.Hex(0x23120A),
        Border = Rgba.Hex(0x3C4045),
        BorderStrong = Rgba.Hex(0x888D94),
        Accent = Rgba.Hex(0xFFA565),
        AccentHover = Rgba.Hex(0xFFB783),
        AccentPressed = Rgba.Hex(0xFFCBA5),
        Focus = Rgba.Hex(0xFFA565),
        Selection = Rgba.Hex(0x54331F),
        Danger = Rgba.Hex(0xFF9E8C),
        Warning = Rgba.Hex(0xF4C46A),
        Success = Rgba.Hex(0x86D6A1),
        RadiusSm = 3,
        RadiusMd = 4,
        RadiusLg = 6,
    }).With(new GalleyTokens(4, 56, 40, 14, 18, 16, 24, Rgba.Hex(0x292C30), Rgba.Hex(0x54585E), Rgba.Hex(0xFF6B35), 160));

    /// <summary>Both of them.</summary>
    public static readonly Theme[] All = [Enamel, Iron];

    /// <summary>The tokens of the theme here, followed by a binding that reads them.</summary>
    public static GalleyTokens Tokens => Themes.Current.Get<GalleyTokens>();
}
