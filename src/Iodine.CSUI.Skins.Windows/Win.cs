using Iodine.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Skins.Windows;

/// <summary>Builds controls that look and behave as Windows 11's own, from the headless controls and the framework's nodes.</summary>
/// <remarks>
/// Each method is named for the WinUI control it draws, takes what the app holds (a signal, a label, a collection) and
/// returns a styled node that the app places, styles further and gives handlers, as it would any node. Colors come from
/// the theme where the control is built, so a control follows light and dark mode; <see cref="UseThemes()"/> makes
/// Windows's colors the app's. Controls grow with the text size the person asks for, as WinUI's do.
/// </remarks>
public static partial class Win
{
    internal static readonly Theme LightBase = new()
    {
        Name = "Windows Light",
        FocusRingWidth = 2,
        FocusRingOffset = 1,
        Background = Rgba.Hex(0xF3F3F3),
        Surface = Rgba.Hex(0xF9F9F9),
        SurfaceRaised = Rgba.Hex(0xFFFFFF),
        Overlay = WinColors.Shade(0x4D000000),
        Text = WinColors.Shade(0xE4000000),
        TextMuted = WinColors.Shade(0x9E000000),
        TextDisabled = WinColors.Shade(0x5C000000),
        TextOnAccent = Rgba.White,
        Border = WinColors.Shade(0x0F000000),
        BorderStrong = WinColors.Shade(0x72000000),
        Focus = WinColors.Shade(0xE4000000),
        Danger = Rgba.Hex(0xC42B1C),
        Warning = Rgba.Hex(0x9D5D00),
        Success = Rgba.Hex(0x0F7B0F),
        RadiusSm = 4,
        RadiusMd = 4,
        RadiusLg = 8,
    };

    internal static readonly Theme DarkBase = new()
    {
        Name = "Windows Dark",
        FocusRingWidth = 2,
        FocusRingOffset = 1,
        IsDark = true,
        Background = Rgba.Hex(0x202020),
        Surface = Rgba.Hex(0x282828),
        SurfaceRaised = Rgba.Hex(0x2C2C2C),
        Overlay = WinColors.Shade(0x4D000000),
        Text = Rgba.White,
        TextMuted = WinColors.Shade(0xC5FFFFFF),
        TextDisabled = WinColors.Shade(0x5DFFFFFF),
        TextOnAccent = Rgba.Black,
        Border = WinColors.Shade(0x15FFFFFF),
        BorderStrong = WinColors.Shade(0x8BFFFFFF),
        Focus = Rgba.White,
        Danger = Rgba.Hex(0xFF99A4),
        Warning = Rgba.Hex(0xFCE100),
        Success = Rgba.Hex(0x6CCB5F),
        RadiusSm = 4,
        RadiusMd = 4,
        RadiusLg = 8,
    };

    /// <summary>Gets Windows 11's colors in light mode with the blue accent it starts with, as WinUI's theme resources give them.</summary>
    /// <value>A theme named "Windows Light".</value>
    public static Theme Light { get; } = Accents.ThemeOf(Accents.Blue, dark: false);

    /// <summary>Gets Windows 11's colors in dark mode with the blue accent it starts with, as WinUI's theme resources give them.</summary>
    /// <value>A theme named "Windows Dark".</value>
    public static Theme Dark { get; } = Accents.ThemeOf(Accents.Blue, dark: true);

    /// <summary>Gets the shades of the accent color the user picked in Settings.</summary>
    /// <value>The shades Windows keeps now; those of the blue it starts with where the OS has none, as on macOS and Linux.</value>
    public static AccentShades Accent => Platform.AccentShades ?? Accents.Blue;

    /// <summary>Returns lighter and darker shades of a color for controls and links to be drawn in, as Windows makes them of an accent.</summary>
    /// <param name="accent">The accent color; its alpha is not used.</param>
    /// <returns>
    /// The shades. They are the skin's own, as Windows doesn't publish its rule, moved as far as text on a filled control,
    /// and a link on a page, need to read at 4.5:1.
    /// </returns>
    public static AccentShades ShadesOf(Rgba accent) => Accents.ShadesOf(accent);

    /// <summary>Gets Windows's colors in light or dark mode with an accent's shades.</summary>
    /// <param name="accent">The accent's shades: <see cref="Accent"/>, or <see cref="ShadesOf"/> a color of the app's.</param>
    /// <param name="dark">Whether to give dark mode's colors.</param>
    /// <returns>The theme, whose controls are filled with the shade just darker than the accent in light mode, and the second lighter one in dark mode.</returns>
    public static Theme ThemeFor(AccentShades accent, bool dark) =>
        accent == Accents.Blue ? dark ? Dark : Light : Accents.ThemeOf(accent, dark);

    /// <summary>Makes Windows's colors the app's light and dark themes, with the accent the user picked, and follows it when it changes.</summary>
    /// <remarks>Which of the two shows still follows <see cref="Themes.Mode"/> and the OS.</remarks>
    public static void UseThemes()
    {
        s_follow = true;
        Apply(Accent);
        if (!s_following)
        {
            s_following = true;
            Platform.AccentColorChanged += static () =>
            {
                if (s_follow)
                {
                    Apply(Accent);
                }
            };
        }
    }

    /// <summary>Makes Windows's colors the app's light and dark themes, with an accent of the app's choosing.</summary>
    /// <param name="accent">The accent color, which stays whatever the user picks in Settings.</param>
    /// <remarks>Which of the two shows still follows <see cref="Themes.Mode"/> and the OS.</remarks>
    public static void UseThemes(Rgba accent)
    {
        s_follow = false;
        Apply(ShadesOf(accent));
    }

    static bool s_follow, s_following;

    static void Apply(AccentShades accent)
    {
        Themes.LightTheme = ThemeFor(accent, dark: false);
        Themes.DarkTheme = ThemeFor(accent, dark: true);
    }

    /// <summary>Styles a window's content as a Windows 11 window's: its background, and text in the system font at 14 pixels.</summary>
    /// <remarks>Give it to the node that holds all of the window. Where the system has no menus of its own for a node, as on Linux, it draws those of
    /// <see cref="NodeExtensions.NativeContextMenu(Node, NativeMenu)"/> and of a list's <see cref="SelectableList{TKey}.RowMenu"/> in the window
    /// (<see cref="NodeExtensions.DrawsMenus"/>).</remarks>
    /// <param name="node">The node that holds the window's content.</param>
    /// <returns>The same node, styled.</returns>
    public static Node Root(Node node) =>
        node.Bg(static t => t.Background).TextColor(static t => t.Text).TextSize(14).DrawsMenus(DrawMenu);

    /// <summary>Builds text in one of the sizes of Windows 11's type ramp.</summary>
    /// <param name="text">The text.</param>
    /// <param name="style">Which size and weight.</param>
    /// <returns>The text's node.</returns>
    public static Node TextBlock(string text, WinTextStyle style) => Ramp(Text(text), style);

    /// <summary>Builds text worked out from signals, in one of the sizes of Windows 11's type ramp.</summary>
    /// <param name="text">A function that gives the text, read as a signal.</param>
    /// <param name="style">Which size and weight.</param>
    /// <returns>The text's node.</returns>
    public static Node TextBlock(Func<string> text, WinTextStyle style) => Ramp(Text(text), style);

    static Node Ramp(Node text, WinTextStyle style)
    {
        var (size, line, strong) = style switch
        {
            WinTextStyle.Caption => (12f, 16f, false),
            WinTextStyle.BodyStrong => (14f, 20f, true),
            WinTextStyle.BodyLarge => (18f, 24f, false),
            WinTextStyle.Subtitle => (20f, 28f, true),
            WinTextStyle.Title => (28f, 36f, true),
            WinTextStyle.TitleLarge => (40f, 52f, true),
            WinTextStyle.Display => (68f, 92f, true),
            _ => (14f, 20f, false),
        };
        text.TextSize(size).Leading(line / size);
        return strong ? text.SemiBold() : text;
    }

    /// <summary>Whether what is being built reads from right to left, so that Windows would draw it mirrored.</summary>
    static bool Mirrored => ReadingDirection.Value == TextDirection.RightToLeft;

    /// <summary>The curve WinUI's own animations slow down on.</summary>
    static readonly Easing s_settle = new(0, 0, 0, 1);

    /// <summary>A control's raised edge: one line is stronger, the bottom one in light mode and the top one in dark.</summary>
    static Node Raised(Node node) =>
        node.Border(1).BorderColor(WinColors.Edge).BorderTColor(WinColors.EdgeTop).BorderBColor(WinColors.EdgeBottom);

    static StyleScope Flat(StyleScope s) =>
        s.BorderTColor(WinColors.Edge).BorderBColor(WinColors.Edge);

    static Node Glyph(SvgDocument glyph, float size = 12) => Svg(glyph).Size(size).FlexNone().AccessibilityHidden();

    /// <summary>A control under its header, which names it.</summary>
    static Node Headed(string? header, Node control, float gap = 8)
    {
        if (header is null)
        {
            return control;
        }

        var title = Text(header);
        control.LabelledBy(title);
        return Under(title, control, gap);
    }

    static Node Under(Node title, Node control, float gap = 8) => Div().FlexCol().Gap(gap).Children(title, control).StandsFor(control);

    static Node Look(Node node, string? placeholder, string? header)
    {
        if (header is null && placeholder is not null)
        {
            node.Label(placeholder);
        }

        return node;
    }
}
