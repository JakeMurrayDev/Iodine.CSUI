namespace Iodine.CSUI.Channel16;

/// <summary>Channel 16's design system: what a theme's colours leave out.</summary>
/// <param name="Unit">The step that spacing is counted in.</param>
/// <param name="Control">The height of a button, and of the field messages are written in.</param>
/// <param name="Body">The size of messages.</param>
/// <param name="Small">The size of times, names and hints.</param>
/// <param name="Title">The size of the channel's name.</param>
/// <param name="Corner">How round a bubble is.</param>
/// <param name="Theirs">The colour of other people's bubbles.</param>
/// <param name="Ours">The colour of your own.</param>
/// <param name="OnOurs">The colour of words on your own.</param>
/// <param name="OnOursSoft">The colour of the time on your own.</param>
public sealed record RadioTokens(float Unit, float Control, float Body, float Small, float Title, float Corner, Rgba Theirs, Rgba Ours, Rgba OnOurs, Rgba OnOursSoft);

/// <summary>The looks Channel 16 comes in: a handset's orange and grey, and a wheelhouse at night, larger and square.</summary>
public static class Treatments
{
    /// <summary>The look of a handset on deck.</summary>
    public static Theme Handset { get; } = new Theme
    {
        Name = "Handset",
        IsDark = false,
        Background = Rgba.Hex(0xECEEF0),
        Surface = Rgba.Hex(0xFAFBFB),
        SurfaceRaised = Rgba.Hex(0xFFFFFF),
        Overlay = Rgba.Hex(0x10181F, 0.4f),
        Text = Rgba.Hex(0x10181F),
        TextMuted = Rgba.Hex(0x4B5761),
        TextOnAccent = Rgba.Hex(0xFFFFFF),
        Border = Rgba.Hex(0xD3D8DC),
        BorderStrong = Rgba.Hex(0x7A858E),
        Accent = Rgba.Hex(0xB03A06),
        AccentHover = Rgba.Hex(0x982F02),
        AccentPressed = Rgba.Hex(0x7E2600),
        Focus = Rgba.Hex(0xB03A06),
        Selection = Rgba.Hex(0xFBDCCB),
        Danger = Rgba.Hex(0xA3182A),
        Warning = Rgba.Hex(0x7D4E00),
        Success = Rgba.Hex(0x17633F),
        RadiusSm = 6,
        RadiusMd = 10,
        RadiusLg = 16,
        FocusRingWidth = 2,
        FocusRingOffset = 2,
    }.With(new RadioTokens(4, 36, 15, 12, 18, 16, Rgba.Hex(0xFFFFFF), Rgba.Hex(0xB03A06), Rgba.Hex(0xFFFFFF), Rgba.Hex(0xFFE3D6)));

    /// <summary>The look of a wheelhouse at night.</summary>
    public static Theme Wheelhouse { get; } = (Handset with
    {
        Name = "Wheelhouse",
        IsDark = true,
        Background = Rgba.Hex(0x070D0B),
        Surface = Rgba.Hex(0x0E1714),
        SurfaceRaised = Rgba.Hex(0x16231E),
        Overlay = Rgba.Hex(0x000000, 0.6f),
        Text = Rgba.Hex(0xD6F5E6),
        TextMuted = Rgba.Hex(0x93B8A7),
        TextOnAccent = Rgba.Hex(0x04120C),
        Border = Rgba.Hex(0x24382F),
        BorderStrong = Rgba.Hex(0x5E8372),
        Accent = Rgba.Hex(0x5BE0A0),
        AccentHover = Rgba.Hex(0x7BEAB5),
        AccentPressed = Rgba.Hex(0x9BF2CA),
        Focus = Rgba.Hex(0x5BE0A0),
        Selection = Rgba.Hex(0x1C4A36),
        Danger = Rgba.Hex(0xFF9A8F),
        Warning = Rgba.Hex(0xF2C26B),
        Success = Rgba.Hex(0x5BE0A0),
        RadiusSm = 0,
        RadiusMd = 0,
        RadiusLg = 0,
    }).With(new RadioTokens(5, 42, 17, 14, 21, 0, Rgba.Hex(0x16231E), Rgba.Hex(0x1C4A36), Rgba.Hex(0xE6FFF3), Rgba.Hex(0xB9E6D0)));

    /// <summary>Both of them.</summary>
    public static readonly Theme[] All = [Handset, Wheelhouse];

    /// <summary>The tokens of the theme here, followed by a binding that reads them.</summary>
    public static RadioTokens Tokens => Themes.Current.Get<RadioTokens>();
}
