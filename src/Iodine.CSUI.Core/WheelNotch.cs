using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Iodine.CSUI;

/// <summary>How far one notch of a mouse's wheel scrolls.</summary>
internal static partial class WheelNotch
{
    /// <summary>
    /// What SDL's unit is worth on macOS: ten points of a trackpad, or a notch, whose count macOS has sped up by how
    /// fast the wheel turns.
    /// </summary>
    const float Mac = 20;

    /// <summary>A notch on Linux, which has no setting for it: GTK's, and Chrome's there.</summary>
    const float Linux = 53;

    /// <summary>One line of the three a notch scrolls on Windows unless the person asks for another number: browsers' 100 px for the three.</summary>
    const float Line = 100f / 3;

    /// <summary>The share of a view that a page scrolls, so a little of what showed still does.</summary>
    public const float Page = 0.875f;

    const uint SpiGetWheelScrollLines = 0x0068, SpiGetWheelScrollChars = 0x006C, WheelPageScroll = uint.MaxValue, Usual = 3;

    /// <summary>How far a notch scrolls across and down now, in a window of <paramref name="size"/>: the setting can change at any time.</summary>
    public static Point In(Size size)
    {
        if (OperatingSystem.IsWindows())
        {
            return new Point(OfLines(Setting(SpiGetWheelScrollChars), size.Width), OfLines(Setting(SpiGetWheelScrollLines), size.Height));
        }

        float step = OperatingSystem.IsMacOS() ? Mac : Linux;
        return new Point(step, step);
    }

    /// <summary>A notch of <paramref name="lines"/> lines, as Windows counts them: the largest number means a page.</summary>
    internal static float OfLines(uint lines, float view) => lines == WheelPageScroll ? view * Page : lines * Line;

    [SupportedOSPlatform("windows")]
    static unsafe uint Setting(uint which)
    {
        uint lines = Usual;
        return SystemParametersInfo(which, 0, &lines, 0) == 0 ? Usual : lines;
    }

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [SupportedOSPlatform("windows")]
    private static unsafe partial int SystemParametersInfo(uint action, uint param, void* value, uint winIni);
}
