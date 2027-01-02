using Iodine.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Skins.iOS;

/// <summary>Builds controls that look and behave as iOS's own, from the headless controls and the framework's nodes.</summary>
/// <remarks>
/// <para>Each method is named for the UIKit control it draws, takes what the app holds (a signal, a title, a collection) and
/// returns a styled node that the app places, styles further and gives handlers, as it would any node. Colors come from
/// the theme where the control is built, so a control follows light and dark mode; <see cref="UseThemes(Func{Theme, Rgba})"/>
/// makes iOS's colors the app's.</para>
/// <para>Controls grow with the text size the person asks for, as UIKit's do with Dynamic Type. The skin runs wherever the
/// framework does, so an iPhone's screen can be tried on a Mac.</para>
/// </remarks>
public static partial class Ios
{
    /// <summary>Gets iOS's colors in light mode with its blue tint, as UIKit's system colors give them.</summary>
    /// <value>A theme named "iOS Light".</value>
    public static Theme Light { get; } = new()
    {
        Name = "iOS Light",
        FocusRingWidth = 3,
        FocusRingOffset = 1,
        Background = Rgba.Hex(0xFFFFFF),
        Surface = Rgba.Hex(0xF2F2F7),
        SurfaceRaised = Rgba.Hex(0xFFFFFF),
        Overlay = Rgba.Hex(0x000000, 0.2f),
        Text = Rgba.Hex(0x000000),
        TextMuted = Rgba.Hex(0x3C3C43, 0.6f),
        TextDisabled = Rgba.Hex(0x3C3C43, 0.298f),
        TextOnAccent = Rgba.Hex(0xFFFFFF),
        Border = Rgba.Hex(0x3C3C43, 0.12f),
        BorderStrong = Rgba.Hex(0x3C3C43, 0.298f),
        Accent = Rgba.Hex(0x0088FF),
        AccentHover = Rgba.Hex(0x0088FF),
        AccentPressed = Rgba.Hex(0x0088FF, 0.75f),
        Focus = Rgba.Hex(0x0088FF),
        Selection = Rgba.Hex(0x0088FF, 0.2f),
        Danger = Rgba.Hex(0xFF383C),
        Warning = Rgba.Hex(0xFF8D28),
        Success = Rgba.Hex(0x34C759),
        RadiusSm = 8,
        RadiusMd = 12,
        RadiusLg = 26,
        CornerCurve = CornerCurve.Continuous,
    };

    /// <summary>Gets iOS's colors in dark mode with its blue tint, as UIKit's system colors give them.</summary>
    /// <value>A theme named "iOS Dark".</value>
    public static Theme Dark { get; } = new()
    {
        Name = "iOS Dark",
        FocusRingWidth = 3,
        FocusRingOffset = 1,
        IsDark = true,
        Background = Rgba.Hex(0x000000),
        Surface = Rgba.Hex(0x1C1C1E),
        SurfaceRaised = Rgba.Hex(0x2C2C2E),
        Overlay = Rgba.Hex(0x000000, 0.48f),
        Text = Rgba.Hex(0xFFFFFF),
        TextMuted = Rgba.Hex(0xEBEBF5, 0.6f),
        TextDisabled = Rgba.Hex(0xEBEBF5, 0.298f),
        TextOnAccent = Rgba.Hex(0xFFFFFF),
        Border = Rgba.Hex(0x545458, 0.5f),
        BorderStrong = Rgba.Hex(0xEBEBF5, 0.298f),
        Accent = Rgba.Hex(0x0091FF),
        AccentHover = Rgba.Hex(0x0091FF),
        AccentPressed = Rgba.Hex(0x33A7FF),
        Focus = Rgba.Hex(0x0091FF),
        Selection = Rgba.Hex(0x0091FF, 0.3f),
        Danger = Rgba.Hex(0xFF4245),
        Warning = Rgba.Hex(0xFF9230),
        Success = Rgba.Hex(0x30D158),
        RadiusSm = 8,
        RadiusMd = 12,
        RadiusLg = 26,
        CornerCurve = CornerCurve.Continuous,
    };

    /// <summary>Gets iOS's colors in light or dark mode with a tint of the app's.</summary>
    /// <param name="tint">The tint, which buttons, links and chosen things are drawn in: one of <see cref="IosColors"/>, or a function that gives a color for a theme.</param>
    /// <param name="dark">Whether to give dark mode's colors.</param>
    /// <returns>The theme.</returns>
    /// <remarks>
    /// One of UIKit's own colors turns into its stronger shade for someone who asks for more contrast. Any other is made
    /// darker, or lighter in dark mode, until text reads in it.
    /// </remarks>
    public static Theme ThemeFor(Func<Theme, Rgba> tint, bool dark)
    {
        ArgumentNullException.ThrowIfNull(tint);
        return Themed.WithTint(dark ? Dark : Light, tint);
    }

    /// <summary>Returns a theme as it is on what lies over the screen, such as a sheet or an alert.</summary>
    /// <param name="theme">The theme of the screen.</param>
    /// <returns>In light mode the same theme; in dark mode the same with lighter backgrounds, which is how iOS shows there what lies above what.</returns>
    /// <remarks>Give it to <see cref="UI.ProvideTheme"/>: <c>ProvideTheme(() => Ios.Elevated(Themes.App), Sheet)</c>.</remarks>
    public static Theme Elevated(Theme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        return Themed.Elevated(theme);
    }

    /// <summary>Makes iOS's colors the app's light and dark themes.</summary>
    /// <param name="tint">The app's tint, as <see cref="ThemeFor"/> takes it; <see langword="null"/> for iOS's blue.</param>
    /// <remarks>
    /// Which of the two shows still follows <see cref="Themes.Mode"/> and the system. Someone who asks for more contrast gets
    /// UIKit's own stronger colors: the method sets <see cref="Themes.MoreContrast"/>, which leaves other themes to the
    /// framework. Call it before a window opens, as in <c>Program.Main</c>: the window then gets ready to draw the continuous
    /// corners these themes have, rather than in the first frame that needs them.
    /// </remarks>
    public static void UseThemes(Func<Theme, Rgba>? tint = null)
    {
        using var _ = BatchScope();
        Themes.LightTheme = tint is null ? Light : ThemeFor(tint, dark: false);
        Themes.DarkTheme = tint is null ? Dark : ThemeFor(tint, dark: true);
        Themes.MoreContrast = Themed.Stronger;
    }

    /// <summary>Styles a window's content as an iOS screen's: its background, and text in the system font at the body style's size.</summary>
    /// <remarks>Give it to the node that holds all of the window. Where the system has no menus of its own for a node, as on Linux, it draws those of
    /// <see cref="NodeExtensions.NativeContextMenu(Node, NativeMenu)"/> and of a list's <see cref="SelectableList{TKey}.RowMenu"/> in the window
    /// (<see cref="NodeExtensions.DrawsMenus"/>).</remarks>
    /// <param name="node">The node that holds the window's content.</param>
    /// <returns>The same node, styled.</returns>
    public static Node Root(Node node) =>
        Font(node.Bg(static t => t.Background).TextColor(static t => t.Text), IosTextStyle.Body).DrawsMenus(DrawMenu);

    /// <summary>Builds text in one of iOS's text styles, as a <c>UILabel</c> draws it.</summary>
    /// <param name="text">The text.</param>
    /// <param name="style">Its size and weight.</param>
    /// <returns>The text's node.</returns>
    public static Node Label(string text, IosTextStyle style) => Font(Text(text), style);

    /// <summary>Builds text worked out from signals, in one of iOS's text styles.</summary>
    /// <param name="text">A function that gives the text, read as a signal.</param>
    /// <param name="style">Its size and weight.</param>
    /// <returns>The text's node.</returns>
    public static Node Label(Func<string> text, IosTextStyle style) => Font(Text(text), style);

    /// <summary>Sets a node's text, and that of what is in it, in one of iOS's text styles.</summary>
    /// <param name="node">The node.</param>
    /// <param name="style">The size and weight.</param>
    /// <returns>The same node, styled.</returns>
    /// <remarks>
    /// The size follows the text size the person picked as UIKit's text styles do, each in its own steps, where the framework
    /// makes every size larger by one rule. So it is set as a fixed size that changes with <see cref="Preferences.TextScale"/>.
    /// </remarks>
    public static Node Font(Node node, IosTextStyle style)
    {
        node.FixedTextSize().Bind(static () => Preferences.TextScale, (n, scale) =>
        {
            float size = TextSizes.Of(style, scale);
            n.TextSize(size).Leading(TextSizes.Leading(style, scale) / size).Tracking(TextSizes.Tracking(size));
        });
        return style == IosTextStyle.Headline ? node.SemiBold() : node;
    }

    /// <summary>Whether what is being built reads from right to left, so that UIKit would draw it mirrored.</summary>
    static bool Mirrored => ReadingDirection.Value == TextDirection.RightToLeft;

    /// <summary>Rounds a node's corners as UIKit rounds a control's. Every corner of the skin is made here or in <see cref="Capsule"/>.</summary>
    internal static Node Corners(Node node, float radius) => node.Rounded(radius).CornerCurve(CornerCurve.Continuous);

    /// <summary>Rounds a node's ends, however high it grows.</summary>
    internal static Node Capsule(Node node) => node.RoundedFull();

    /// <summary>A glyph of the skin's, as large as the text of a style and growing with it.</summary>
    internal static Node Glyph(SvgDocument glyph, IosTextStyle style, float share = 1) =>
        Svg(glyph).FlexNone().AccessibilityHidden().W(() => share * TextSizes.Of(style, Preferences.TextScale)).H(() => share * TextSizes.Of(style, Preferences.TextScale));
}
