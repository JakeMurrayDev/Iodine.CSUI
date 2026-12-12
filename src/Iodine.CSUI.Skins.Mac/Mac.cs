using Iodine.CSUI;

namespace Iodine.CSUI.Skins.Mac;

/// <summary>Builds controls that look and behave as macOS's own, from the headless controls and the framework's nodes.</summary>
/// <remarks>
/// Each method takes what the app holds (a signal, a label, a size) and returns a styled node that the app places, styles
/// further and gives handlers, as it would any node. Colors come from the theme where the control is built, so a control
/// follows light and dark mode; <see cref="UseThemes"/> makes macOS's colors the app's.
/// </remarks>
public static partial class Mac
{
    /// <summary>Gets macOS's colors in light mode, as AppKit's system colors give them.</summary>
    /// <value>A theme named "Mac Light".</value>
    public static Theme Light { get; } = new()
    {
        Name = "Mac Light",
        FocusRingWidth = 3,
        FocusRingOffset = 0,
        Background = Rgba.Hex(0xFFFFFF),
        Surface = Rgba.Hex(0xF6F6F6),
        SurfaceRaised = Rgba.Hex(0xFFFFFF),
        Overlay = Rgba.Hex(0x000000, 0.2f),
        Text = Rgba.Hex(0x000000, 0.85f),
        TextMuted = Rgba.Hex(0x000000, 0.5f),
        TextOnAccent = Rgba.Hex(0xFFFFFF),
        Border = Rgba.Hex(0x000000, 0.1f),
        BorderStrong = Rgba.Hex(0x000000, 0.2f),
        Accent = Rgba.Hex(0x007AFF),
        AccentHover = Rgba.Hex(0x007AFF),
        AccentPressed = Rgba.Hex(0x0062CC),
        Focus = Rgba.Hex(0x0067F4, 0.5f),
        Selection = Rgba.Hex(0xB3D7FF),
        Danger = Rgba.Hex(0xFF383C),
        Warning = Rgba.Hex(0xFF8D28),
        Success = Rgba.Hex(0x34C759),
        RadiusSm = 4,
        RadiusMd = 6,
        RadiusLg = 10,
    };

    /// <summary>Gets macOS's colors in dark mode, as AppKit's system colors give them.</summary>
    /// <value>A theme named "Mac Dark".</value>
    public static Theme Dark { get; } = new()
    {
        Name = "Mac Dark",
        FocusRingWidth = 3,
        FocusRingOffset = 0,
        IsDark = true,
        Background = Rgba.Hex(0x1E1E1E),
        Surface = Rgba.Hex(0x282828),
        SurfaceRaised = Rgba.Hex(0x2C2C2C),
        Overlay = Rgba.Hex(0x000000, 0.35f),
        Text = Rgba.Hex(0xFFFFFF, 0.85f),
        TextMuted = Rgba.Hex(0xFFFFFF, 0.55f),
        TextOnAccent = Rgba.Hex(0xFFFFFF),
        Border = Rgba.Hex(0xFFFFFF, 0.12f),
        BorderStrong = Rgba.Hex(0xFFFFFF, 0.2f),
        Accent = Rgba.Hex(0x007AFF),
        AccentHover = Rgba.Hex(0x007AFF),
        AccentPressed = Rgba.Hex(0x0062CC),
        Focus = Rgba.Hex(0x1AA9FF, 0.5f),
        Selection = Rgba.Hex(0x3F638B),
        Danger = Rgba.Hex(0xFF4245),
        Warning = Rgba.Hex(0xFF9230),
        Success = Rgba.Hex(0x30D158),
        RadiusSm = 4,
        RadiusMd = 6,
        RadiusLg = 10,
    };

    /// <summary>Makes <see cref="Light"/> and <see cref="Dark"/> the app's light and dark themes.</summary>
    /// <remarks>Which of the two shows still follows <see cref="Themes.Mode"/> and the OS.</remarks>
    public static void UseThemes()
    {
        Themes.LightTheme = Light;
        Themes.DarkTheme = Dark;
    }

    /// <summary>Styles a window's content as a macOS window's: its background, and text in the system font at 13 points in the label color.</summary>
    /// <param name="node">The node that holds the window's content.</param>
    /// <returns>The same node, styled.</returns>
    public static Node Root(Node node) =>
        node.Bg(static t => t.Background).TextColor(static t => t.Text).TextSize(13);
}
