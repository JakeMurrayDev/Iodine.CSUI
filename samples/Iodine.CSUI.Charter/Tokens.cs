namespace Iodine.CSUI.Charter;

/// <summary>Charter's design system: what a theme's colours leave out.</summary>
/// <param name="Unit">The step that spacing is counted in.</param>
/// <param name="Control">The height of a field, and of a button.</param>
/// <param name="Body">The size of most text.</param>
/// <param name="Small">The size of hints and errors.</param>
/// <param name="Section">The size of a section's title.</param>
/// <param name="Title">The size of the page's title.</param>
/// <param name="Raised">The colour of a field's surface.</param>
/// <param name="Slide">How long a section takes to open or close.</param>
public sealed record CharterTokens(float Unit, float Control, float Body, float Small, float Section, float Title, Rgba Raised, TimeSpan Slide);

/// <summary>The looks Charter comes in: a nautical chart by day, and a night watch lit in red, which spares eyes used to the dark.</summary>
public static class Treatments
{
    static readonly TimeSpan Slide = TimeSpan.FromMilliseconds(180);

    /// <summary>The look by day: a printed chart's paper, ink and magenta.</summary>
    public static Theme Chart { get; } = new Theme
    {
        Name = "Chart",
        IsDark = false,
        Background = Rgba.Hex(0xF4EEDC),
        Surface = Rgba.Hex(0xFBF8EE),
        SurfaceRaised = Rgba.Hex(0xFFFFFF),
        Overlay = Rgba.Hex(0x1B2A41, 0.4f),
        Text = Rgba.Hex(0x1B2A41),
        TextMuted = Rgba.Hex(0x4D5A6E),
        TextOnAccent = Rgba.Hex(0xFFFFFF),
        Border = Rgba.Hex(0xD5CBAF),
        BorderStrong = Rgba.Hex(0x6E7688),
        Accent = Rgba.Hex(0x8E2A6B),
        AccentHover = Rgba.Hex(0x7A2059),
        AccentPressed = Rgba.Hex(0x641847),
        Focus = Rgba.Hex(0x8E2A6B),
        Selection = Rgba.Hex(0xF0DCE8),
        Danger = Rgba.Hex(0xA6240F),
        Warning = Rgba.Hex(0x7D4E00),
        Success = Rgba.Hex(0x1F6240),
        RadiusSm = 2,
        RadiusMd = 3,
        RadiusLg = 6,
        FocusRingWidth = 2,
        FocusRingOffset = 2,
    }.With(new CharterTokens(4, 36, 15, 13, 19, 27, Rgba.Hex(0xFFFFFF), Slide));

    /// <summary>The look for a night watch: red on black, and larger.</summary>
    public static Theme Watch { get; } = (Chart with
    {
        Name = "Watch",
        IsDark = true,
        Background = Rgba.Hex(0x0D0504),
        Surface = Rgba.Hex(0x180A08),
        SurfaceRaised = Rgba.Hex(0x240F0C),
        Overlay = Rgba.Hex(0x000000, 0.6f),
        Text = Rgba.Hex(0xFFB4A6),
        TextMuted = Rgba.Hex(0xE08C7C),
        TextOnAccent = Rgba.Hex(0x1C0604),
        Border = Rgba.Hex(0x4A201A),
        BorderStrong = Rgba.Hex(0xB4604F),
        Accent = Rgba.Hex(0xFF7A62),
        AccentHover = Rgba.Hex(0xFF927E),
        AccentPressed = Rgba.Hex(0xFFA999),
        Focus = Rgba.Hex(0xFF7A62),
        Selection = Rgba.Hex(0x4A1A13),
        Danger = Rgba.Hex(0xFFD0A0),
        Warning = Rgba.Hex(0xFFC58A),
        Success = Rgba.Hex(0xFFB4A6),
    }).With(new CharterTokens(5, 44, 17, 15, 22, 28, Rgba.Hex(0x240F0C), Slide));

    /// <summary>Both of them.</summary>
    public static readonly Theme[] All = [Chart, Watch];

    /// <summary>The tokens of the theme here, followed by a binding that reads them.</summary>
    public static CharterTokens Tokens => Themes.Current.Get<CharterTokens>();
}
