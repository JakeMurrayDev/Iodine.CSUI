using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// What colour space a window's pixels are said to be in. Everything is drawn in sRGB; on macOS and iOS the window's
/// Metal layer is tagged sRGB, or extended sRGB where it holds more colours, so the system converts it to the display's own. Untagged, its values go to
/// the display as they are, and on a wide-gamut (P3) display every colour shows more saturated than it is.
/// Windows and Linux compositors take a window's pixels as sRGB already.
/// </summary>
internal static unsafe partial class DisplayColor
{
    const string CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    [LibraryImport(CG)] private static partial IntPtr CGColorSpaceCreateWithName(IntPtr name);
    [LibraryImport(CG)] private static partial IntPtr CGColorSpaceCopyName(IntPtr space);
    [LibraryImport(CG)] private static partial void CGColorSpaceRelease(IntPtr space);
    [LibraryImport(CF)][return: MarshalAs(UnmanagedType.U1)] private static partial bool CFEqual(IntPtr a, IntPtr b);
    [LibraryImport(CF)] private static partial void CFRelease(IntPtr cf);

    /// <summary>The name of sRGB's colour space, or of extended sRGB's (a CFString the system owns), or 0.</summary>
    static IntPtr SrgbName(bool extended)
    {
        if (!NativeLibrary.TryLoad(CG, out var cg) || !NativeLibrary.TryGetExport(cg, extended ? "kCGColorSpaceExtendedSRGB" : "kCGColorSpaceSRGB", out var symbol))
        {
            return 0;
        }

        return *(IntPtr*)symbol;
    }

    /// <summary>Tag a CAMetalLayer as holding sRGB, or extended sRGB. False if the system has no such colour space.</summary>
    public static bool TagSrgb(IntPtr layer, bool extended = false)
    {
        var name = SrgbName(extended);
        if (layer == 0 || name == 0)
        {
            return false;
        }

        var space = CGColorSpaceCreateWithName(name);
        if (space == 0)
        {
            return false;
        }

        ObjC.Send(layer, ObjC.Selector("setColorspace:"), (nuint)space);
        CGColorSpaceRelease(space);
        return true;
    }

    /// <summary>Whether a CAMetalLayer is tagged sRGB, or extended sRGB.</summary>
    public static bool IsSrgb(IntPtr layer, bool extended = false)
    {
        var name = SrgbName(extended);
        if (layer == 0 || name == 0)
        {
            return false;
        }

        var space = ObjC.Send(layer, ObjC.Selector("colorspace"));
        if (space == 0)
        {
            return false;
        }

        var actual = CGColorSpaceCopyName(space);
        if (actual == 0)
        {
            return false;
        }

        try { return CFEqual(actual, name); }
        finally { CFRelease(actual); }
    }
}
