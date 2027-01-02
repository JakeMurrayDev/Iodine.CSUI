using Iodine.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Skins.Linux;

/// <summary>Builds controls that look and behave as GNOME's own, which libadwaita draws, from the headless controls and the framework's nodes.</summary>
/// <remarks>
/// Each method is named for the libadwaita or GTK control it draws, takes what the app holds (a signal, a label, a
/// collection) and returns a styled node that the app places, styles further and gives handlers, as it would any node.
/// Colors come from the theme where the control is built, so a control follows light and dark mode;
/// <see cref="UseThemes()"/> makes GNOME's colors the app's. Controls grow with the text size the person asks for, as
/// GNOME's do.
/// </remarks>
public static partial class Adw
{
    /// <summary>GNOME's 11 points, in pixels.</summary>
    const float TextSize = 44 / 3f;

    internal static readonly Theme LightBase = new()
    {
        Name = "Adwaita Light",
        FocusRingWidth = 2,
        FocusRingOffset = -2,
        Background = Rgba.Hex(0xFAFAFB),
        Surface = Rgba.Hex(0xFFFFFF),
        SurfaceRaised = Rgba.Hex(0xFFFFFF),
        Overlay = AdwColors.Ink.WithAlpha(0.14f),
        Text = AdwColors.Ink.WithAlpha(0.8f),
        TextMuted = AdwColors.Ink.WithAlpha(0.8f * 0.55f),
        TextDisabled = AdwColors.Ink.WithAlpha(0.8f * 0.5f),
        TextOnAccent = Rgba.White,
        Border = AdwColors.Ink.WithAlpha(0.8f * 0.15f),
        BorderStrong = AdwColors.Ink.WithAlpha(0.8f * 0.5f),
        Danger = Accents.Written(Rgba.Hex(0xE01B24), dark: false),
        Warning = Accents.Written(Rgba.Hex(0xE5A50A), dark: false),
        Success = Accents.Written(Rgba.Hex(0x2EC27E), dark: false),
        RadiusSm = 6,
        RadiusMd = 9,
        RadiusLg = 12,
    };

    internal static readonly Theme DarkBase = new()
    {
        Name = "Adwaita Dark",
        FocusRingWidth = 2,
        FocusRingOffset = -2,
        IsDark = true,
        Background = Rgba.Hex(0x222226),
        Surface = Rgba.Hex(0x1D1D20),
        SurfaceRaised = Rgba.Hex(0x36363A),
        Overlay = AdwColors.Ink.WithAlpha(0.5f),
        Text = Rgba.White,
        TextMuted = Rgba.White.WithAlpha(0.55f),
        TextDisabled = Rgba.White.WithAlpha(0.5f),
        TextOnAccent = Rgba.White,
        Border = Rgba.White.WithAlpha(0.15f),
        BorderStrong = Rgba.White.WithAlpha(0.5f),
        Danger = Accents.Written(Rgba.Hex(0xC01C28), dark: true),
        Warning = Accents.Written(Rgba.Hex(0xCD9309), dark: true),
        Success = Accents.Written(Rgba.Hex(0x26A269), dark: true),
        RadiusSm = 6,
        RadiusMd = 9,
        RadiusLg = 12,
    };

    /// <summary>Gets GNOME's colors in light mode with the blue accent it starts with, as libadwaita's stylesheet gives them.</summary>
    /// <value>A theme named "Adwaita Light".</value>
    public static Theme Light { get; } = Accents.ThemeOf(AdwAccent.Blue, dark: false);

    /// <summary>Gets GNOME's colors in dark mode with the blue accent it starts with, as libadwaita's stylesheet gives them.</summary>
    /// <value>A theme named "Adwaita Dark".</value>
    public static Theme Dark { get; } = Accents.ThemeOf(AdwAccent.Blue, dark: true);

    /// <summary>Gets the accent color the user picked in the desktop's settings, as the nearest of the colors GNOME offers.</summary>
    /// <value>The accent the desktop uses now; <see cref="AdwAccent.Blue"/> where it doesn't say.</value>
    public static AdwAccent Accent => Platform.AccentColor is { } color ? Accents.Nearest(color) : AdwAccent.Blue;

    /// <summary>Gets GNOME's colors in light or dark mode with an accent.</summary>
    /// <param name="accent">The accent color.</param>
    /// <param name="dark">Whether to give dark mode's colors.</param>
    /// <returns>The theme: <see cref="Light"/> or <see cref="Dark"/> for blue, and for another accent the same colors with its fill, focus ring and selection.</returns>
    public static Theme ThemeFor(AdwAccent accent, bool dark) =>
        accent == AdwAccent.Blue ? dark ? Dark : Light : Accents.ThemeOf(accent, dark);

    /// <summary>Makes GNOME's colors the app's light and dark themes, with the accent the user picked, and follows it when it changes.</summary>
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

    /// <summary>Makes GNOME's colors the app's light and dark themes, with an accent of the app's choosing.</summary>
    /// <param name="accent">The accent color, which stays whatever the user picks in the desktop's settings.</param>
    /// <remarks>Which of the two shows still follows <see cref="Themes.Mode"/> and the OS.</remarks>
    public static void UseThemes(AdwAccent accent)
    {
        s_follow = false;
        Apply(accent);
    }

    static bool s_follow, s_following;

    static void Apply(AdwAccent accent)
    {
        Themes.LightTheme = ThemeFor(accent, dark: false);
        Themes.DarkTheme = ThemeFor(accent, dark: true);
    }

    /// <summary>Styles a window's content as a GNOME window's: its background, and text in the system font at 11 points.</summary>
    /// <remarks>Give it to the node that holds all of the window. Where the system has no menus of its own for a node, as on Linux, it draws those of
    /// <see cref="NodeExtensions.NativeContextMenu(Node, NativeMenu)"/> and of a list's <see cref="SelectableList{TKey}.RowMenu"/> in the window
    /// (<see cref="NodeExtensions.DrawsMenus"/>).</remarks>
    /// <param name="node">The node that holds the window's content.</param>
    /// <returns>The same node, styled.</returns>
    public static Node Root(Node node) =>
        node.Bg(static t => t.Background).TextColor(static t => t.Text).TextSize(TextSize).DrawsMenus(DrawMenu);

    /// <summary>Builds text in one of libadwaita's text styles.</summary>
    /// <param name="text">The text.</param>
    /// <param name="style">Which size and weight.</param>
    /// <returns>The text's node.</returns>
    public static Node Label(string text, AdwTextStyle style) => Styled(Text(text), style);

    /// <summary>Builds text worked out from signals, in one of libadwaita's text styles.</summary>
    /// <param name="text">A function that gives the text, read as a signal.</param>
    /// <param name="style">Which size and weight.</param>
    /// <returns>The text's node.</returns>
    public static Node Label(Func<string> text, AdwTextStyle style) => Styled(Text(text), style);

    static Node Styled(Node text, AdwTextStyle style) => style switch
    {
        AdwTextStyle.Caption => text.TextSize(TextSize * 0.82f),
        AdwTextStyle.CaptionHeading => text.TextSize(TextSize * 0.82f).Bold(),
        AdwTextStyle.Heading => text.TextSize(TextSize).Bold(),
        AdwTextStyle.Title4 => text.TextSize(TextSize * 1.18f).Bold(),
        AdwTextStyle.Title3 => text.TextSize(TextSize * 1.36f).Bold(),
        AdwTextStyle.Title2 => text.TextSize(TextSize * 1.36f).Weight(FontWeight.ExtraBold),
        AdwTextStyle.Title1 => text.TextSize(TextSize * 1.81f).Weight(FontWeight.ExtraBold),
        _ => text.TextSize(TextSize).Leading(1.4f),
    };

    /// <summary>Whether what is being built reads from right to left, so that GTK would draw it mirrored.</summary>
    static bool Mirrored => ReadingDirection.Value == TextDirection.RightToLeft;

    /// <summary>The curve and the time libadwaita's controls change color in.</summary>
    static readonly Easing s_ease = new(0.25f, 0.46f, 0.45f, 0.94f);

    const double Change = 200;

    static Node Glyph(SvgDocument glyph, float size = 16) => Svg(glyph).Size(size).FlexNone().AccessibilityHidden();

    static Node Named(Node node, string? label) => label is null ? node : node.Label(label);

    static Node Eased(Node node) => node.Transition(StyleProps.Background, Change, s_ease);

    /// <summary>
    /// What can't be used is drawn at half its strength, whatever it holds. It is for what has no fill or a faint one: what
    /// lies on a fill as strong as the accent would let it show through, so that takes <see cref="AdwColors.OnFaded"/>.
    /// </summary>
    static Node Dims(Node node) => node.When(NodeStates.Disabled, static s => s.Opacity(0.5f));

    static Node Dimmed(Node text, Func<bool>? disabled) => disabled is null ? text : Dims(text.Disabled(disabled));

    /// <summary>Gives a switch's or a scale's knob its look while it can't be used: solid, and flat on the control.</summary>
    static void KnobOff(Node knob, Func<bool>? disabled, Func<Theme, Rgba> color, BoxShadows edge)
    {
        if (disabled is not null)
        {
            knob.Disabled(disabled, s => s.Bg(AdwColors.OnFaded(s.Theme, color(s.Theme))).Shadow(edge));
        }
    }

    /// <summary>The focus ring of what is filled with a color of its own: a pixel out from it, where it shows.</summary>
    static Node RingOutside(Node node) => node.FocusVisible(static s => s.Outline(2, 1, static t => t.Focus));

    static BoxShadows Raised => new(
        new BoxShadow(AdwColors.Ink.WithAlpha(0.07f), new Point(0, 1), 3, 1),
        new BoxShadow(AdwColors.Ink.WithAlpha(0.03f), new Point(0, 2), 6, 2));
}
