using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Iodine.CSUI;

/// <summary>
/// The order of a display's colour subpixels, left to right, for text antialiased per subpixel (LCD, or
/// "ClearType" text); <see cref="None"/> antialiases in grey. Subpixel text is sharper across a stroke on a
/// low-density display whose subpixels are stripes in this order; on a dense display, or one whose subpixels
/// are not stripes (many OLED panels), grey is as good and has no colour fringes.
/// </summary>
public enum SubpixelOrder : byte { None, Rgb, Bgr }

/// <summary>Which subpixel order text uses by default on this platform.</summary>
public static partial class SubpixelText
{
    /// <summary>
    /// The order to draw text with here: the <c>IODINE_SUBPIXEL</c> environment variable if it is set
    /// (<c>rgb</c>, <c>bgr</c> or <c>none</c>); otherwise what the platform's own text does. That is none on macOS,
    /// which has drawn text in grey since 10.14; the system setting on Windows (ClearType on or off, and its
    /// order); and none on Linux, where the setting lives in each desktop's own configuration.
    /// </summary>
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

    /// <summary><c>rgb</c>, <c>bgr</c> or <c>none</c> (or <c>off</c>), any case; null for anything else.</summary>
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
