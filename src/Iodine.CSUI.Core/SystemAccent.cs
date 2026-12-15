using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// The accent color the user picked, where the OS says: AppKit's <c>controlAccentColor</c> in sRGB on macOS, and the
/// <c>NSSystemColorsDidChangeNotification</c> AppKit posts when it changes.
/// </summary>
internal static unsafe partial class SystemAccent
{
    const string Changed = "NSSystemColorsDidChangeNotification";
    static bool s_observing;
    static Action? s_changed;

    public static Rgba? Read()
    {
        if (!OperatingSystem.IsMacOS() || !ObjC.LoadAppKit())
        {
            return null;
        }

        var pool = ObjC.PoolPush();
        try
        {
            var color = ObjC.Send(ObjC.Class("NSColor"), ObjC.Selector("controlAccentColor"));
            var space = ObjC.Send(ObjC.Class("NSColorSpace"), ObjC.Selector("sRGBColorSpace"));
            var srgb = color == 0 || space == 0 ? 0 : ObjC.Send(color, ObjC.Selector("colorUsingColorSpace:"), space);
            if (srgb == 0)
            {
                return null;
            }

            return new Rgba((float)ObjC.GetDouble(srgb, ObjC.Selector("redComponent")), (float)ObjC.GetDouble(srgb, ObjC.Selector("greenComponent")),
                (float)ObjC.GetDouble(srgb, ObjC.Selector("blueComponent")), (float)ObjC.GetDouble(srgb, ObjC.Selector("alphaComponent")));
        }
        finally
        {
            ObjC.PoolPop(pool);
        }
    }

    public static void Add(Action handler)
    {
        s_changed += handler;
        if (s_observing || !OperatingSystem.IsMacOS() || !ObjC.LoadAppKit())
        {
            return;
        }

        s_observing = true;
        ObjC.Observe(Center(), Changed, "IodineAccentObserver", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&ColorsChanged);
    }

    public static void Remove(Action handler) => s_changed -= handler;

    public static void Post()
    {
        if (OperatingSystem.IsMacOS())
        {
            ObjC.Post(Center(), Changed);
        }
    }

    static IntPtr Center() => ObjC.Send(ObjC.Class("NSNotificationCenter"), ObjC.Selector("defaultCenter"));

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void ColorsChanged(IntPtr self, IntPtr cmd, IntPtr notification)
    {
        try
        {
            s_changed?.Invoke();
        }
        catch (Exception e) { Platform.Fail(e); }
    }
}
