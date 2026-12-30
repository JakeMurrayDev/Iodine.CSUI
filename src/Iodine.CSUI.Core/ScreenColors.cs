namespace Iodine.CSUI;

/// <summary>Specifies which colors a window can show, beyond those every screen has.</summary>
/// <remarks>
/// A window that shows more than sRGB's colors needs twice the memory for what it draws into: 8 bytes a pixel in place of
/// 4. So a window shows sRGB until the app asks for more, and it takes the memory only on a screen that can show more.
/// </remarks>
public enum ColorRange : byte
{
    /// <summary>Specifies sRGB's colors. A color sRGB doesn't have shows as the nearest one it has.</summary>
    Standard,

    /// <summary>Specifies the stronger reds, greens and oranges of Display P3 too, for <see cref="Rgba.P3"/> and wide photos.</summary>
    Wide,

    /// <summary>
    /// Specifies Display P3's colors and light brighter than the interface's white, as far as the screen has room for it
    /// at that moment, for <see cref="Rgba.Brighten"/> and HDR photos.
    /// </summary>
    High,
}

/// <summary>Represents what of a window's colors its screen can show now.</summary>
/// <remarks>
/// It changes: a phone has less room above white the brighter its screen is set, and a window can be moved to another
/// screen. In Low Power Mode, and while the device is hot, there is no room above white.
/// </remarks>
/// <param name="IsWide">
/// <see langword="true"/> if colors beyond sRGB show, as the window asked for them and its screen has them; otherwise,
/// <see langword="false"/>.
/// </param>
/// <param name="Headroom">
/// How many times as bright as the interface's white the screen can go now: 1 if no brighter, or if the window didn't
/// ask for <see cref="ColorRange.High"/>. Many screens only make room once something brighter than white shows.
/// </param>
/// <param name="MostHeadroom">
/// How many times as bright as white the screen could go at best, as with its brightness turned down: 1 if never
/// brighter.
/// </param>
public readonly record struct ScreenColors(bool IsWide, float Headroom, float MostHeadroom)
{
    /// <summary>Represents a window that shows sRGB's colors and nothing brighter than white.</summary>
    public static readonly ScreenColors Standard = new(false, 1, 1);

    /// <summary>What a window that asked for a range shows on this screen.</summary>
    /// <param name="range">What the window asked for.</param>
    /// <param name="held">Whether it does without light above white for now, as the device saves power.</param>
    internal ScreenColors Within(ColorRange range, bool held) => range switch
    {
        ColorRange.Wide => new(IsWide, 1, 1),
        ColorRange.High => held ? this with { Headroom = 1 } : this,
        _ => Standard,
    };

    /// <summary>Whether a window has to be drawn into more than 8 bits to show what it does.</summary>
    internal bool NeedsWideTarget => IsWide || MostHeadroom > 1;
}
