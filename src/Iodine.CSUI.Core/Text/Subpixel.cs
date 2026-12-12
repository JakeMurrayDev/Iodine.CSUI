using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Iodine.CSUI;

/// <summary>
/// Specifies the order of a display's color subpixels, left to right, for text antialiased per subpixel.
/// </summary>
/// <remarks>
/// Subpixel antialiasing is also called LCD or ClearType text. It is sharper across a stroke on a low-density
/// display whose subpixels are stripes in this order. On a dense display, or one whose subpixels are not stripes
/// (many OLED panels), grayscale antialiasing is as good and has no color fringes.
/// </remarks>
public enum SubpixelOrder : byte
{
    /// <summary>Specifies grayscale antialiasing, with no subpixel order.</summary>
    None,

    /// <summary>Specifies red, green and blue stripes, left to right.</summary>
    Rgb,

    /// <summary>Specifies blue, green and red stripes, left to right.</summary>
    Bgr,
}

/// <summary>Provides the subpixel order text uses by default on this platform.</summary>
public static partial class SubpixelText
{
    /// <summary>Returns the subpixel order to draw text with on this platform.</summary>
    /// <remarks>
    /// The <c>IODINE_SUBPIXEL</c> environment variable decides if it is set (<c>rgb</c>, <c>bgr</c> or <c>none</c>).
    /// Otherwise the order is what the platform's own text uses: <see cref="SubpixelOrder.None"/> on macOS, which has
    /// drawn text in grayscale since 10.14; the system setting on Windows (ClearType on or off, and its order); and
    /// <see cref="SubpixelOrder.None"/> on Linux, where the setting lives in each desktop's own configuration.
    /// </remarks>
    /// <returns>The order the environment variable names, or else the platform's.</returns>
    public static SubpixelOrder ForPlatform()
    {
        if (Parse(Environment.GetEnvironmentVariable("IODINE_SUBPIXEL")) is { } set)
        {
            return set;
        }

        if (OperatingSystem.IsWindows())
        {
            return Windows();
        }

        return SubpixelOrder.None;
    }

    /// <summary>Parses the name of a subpixel order.</summary>
    /// <param name="value">The name: <c>rgb</c>, <c>bgr</c>, or <c>none</c>, <c>off</c>, <c>gray</c> or <c>grey</c> for grayscale, in any case, with white space around it ignored.</param>
    /// <returns>The order named, or <see langword="null"/> if <paramref name="value"/> is <see langword="null"/> or names no order.</returns>
    public static SubpixelOrder? Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "rgb" => SubpixelOrder.Rgb,
        "bgr" => SubpixelOrder.Bgr,
        "none" or "off" or "grey" or "gray" => SubpixelOrder.None,
        _ => null,
    };

    const uint SpiGetFontSmoothing = 0x004A, SpiGetFontSmoothingType = 0x200A, SpiGetFontSmoothingOrientation = 0x2012;
    const uint FeFontSmoothingClearType = 2, FeFontSmoothingOrientationRgb = 1;

    [SupportedOSPlatform("windows")]
    static unsafe SubpixelOrder Windows()
    {
        uint on = 0, type = 0, orientation = FeFontSmoothingOrientationRgb;
        if (SystemParametersInfo(SpiGetFontSmoothing, 0, &on, 0) == 0 || on == 0)
        {
            return SubpixelOrder.None;
        }

        if (SystemParametersInfo(SpiGetFontSmoothingType, 0, &type, 0) == 0 || type != FeFontSmoothingClearType)
        {
            return SubpixelOrder.None;
        }

        SystemParametersInfo(SpiGetFontSmoothingOrientation, 0, &orientation, 0);
        return orientation == FeFontSmoothingOrientationRgb ? SubpixelOrder.Rgb : SubpixelOrder.Bgr;
    }

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [SupportedOSPlatform("windows")]
    private static unsafe partial int SystemParametersInfo(uint action, uint param, void* value, uint winIni);
}
