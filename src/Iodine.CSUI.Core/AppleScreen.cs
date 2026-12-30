using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// What Apple's systems say of a window's screen: whether it has Display P3's colors, and how much brighter than white it
/// can go. Much of it is new in iOS 16, and the oldest iOS there may be is 15, so each is asked for only where it is known.
/// </summary>
internal static unsafe partial class AppleScreen
{
    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")] private static partial byte Can(IntPtr screen, IntPtr selector, nint gamut);
    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")] private static partial double GetFloat(IntPtr screen, IntPtr selector);

    const nint AppKitP3 = 2, UIKitP3 = 1, LimitActive = 0;

    static readonly IntPtr s_screen = ObjC.Selector("screen"), s_windowScene = ObjC.Selector("windowScene"), s_traits = ObjC.Selector("traitCollection"),
        s_gamut = ObjC.Selector("displayGamut"), s_limit = ObjC.Selector("hdrHeadroomUsageLimit"),
        s_represents = ObjC.Selector("canRepresentDisplayGamut:"),
        s_now = ObjC.Selector(OperatingSystem.IsIOS() ? "currentEDRHeadroom" : "maximumExtendedDynamicRangeColorComponentValue"),
        s_most = ObjC.Selector(OperatingSystem.IsIOS() ? "potentialEDRHeadroom" : "maximumPotentialExtendedDynamicRangeColorComponentValue"),
        s_extended = ObjC.Selector("wantsExtendedDynamicRangeContent"), s_setExtended = ObjC.Selector("setWantsExtendedDynamicRangeContent:");

    static Action? s_changed;
    static bool s_followed;
    static IntPtr s_limitObserver;

    /// <summary>What a window's screen can show now, whatever the window asked for.</summary>
    /// <param name="window">The <c>NSWindow</c> or <c>UIWindow</c>.</param>
    /// <param name="held">Whether the system asks this app to do without light above white for now, as when it is behind another.</param>
    /// <returns>The colors, or <see langword="null"/> while the window is on no screen: it waits for a scene, or lost its own.</returns>
    public static ScreenColors? Of(IntPtr window, out bool held)
    {
        held = false;
        if (window == 0)
        {
            return null;
        }

        var pool = ObjC.PoolPush();
        try
        {
            return OperatingSystem.IsIOS() ? UIKit(window, out held) : AppKit(window);
        }
        finally { ObjC.PoolPop(pool); }
    }

    static ScreenColors? AppKit(IntPtr window)
    {
        var screen = ObjC.Send(window, s_screen);
        return screen == 0 ? null
            : new(Can(screen, s_represents, AppKitP3) != 0, Headroom(GetFloat(screen, s_now)), Headroom(GetFloat(screen, s_most)));
    }

    static ScreenColors? UIKit(IntPtr window, out bool held)
    {
        held = false;
        var scene = ObjC.Send(window, s_windowScene);
        var screen = scene != 0 ? ObjC.Send(scene, s_screen) : 0;
        if (screen == 0)
        {
            return null;
        }

        var traits = ObjC.Send(window, s_traits);
        held = traits != 0 && ObjC.Responds(traits, s_limit) && ObjC.GetInt(traits, s_limit) == LimitActive;
        bool wide = ObjC.GetInt(ObjC.Send(screen, s_traits), s_gamut) == UIKitP3;
        return ObjC.Responds(screen, s_now) ? new(wide, Headroom(GetFloat(screen, s_now)), Headroom(GetFloat(screen, s_most))) : new(wide, 1, 1);
    }

    /// <summary>
    /// A headroom as the system gives it, in steps of 1/64: it drifts by less than anyone sees, and each change wakes what
    /// reads it. It is rounded down, as there is no more room than that.
    /// </summary>
    internal static float Headroom(double system) => double.IsFinite(system) && system > 1 ? (float)(Math.Floor(system * 64) / 64) : 1;

    /// <summary>Has a Metal layer show what is brighter than white, or stop at it.</summary>
    public static void SetExtended(IntPtr layer, bool on)
    {
        if (layer != 0 && ObjC.Responds(layer, s_setExtended) && ObjC.GetBool(layer, s_extended) != 0 != on)
        {
            ObjC.SendBool(layer, s_setExtended, on ? (byte)1 : (byte)0);
        }
    }

    /// <summary>Whether a Metal layer shows what is brighter than white.</summary>
    public static bool IsExtended(IntPtr layer) => layer != 0 && ObjC.Responds(layer, s_extended) && ObjC.GetBool(layer, s_extended) != 0;

    /// <summary>
    /// Gives a class of Metal layers the property for light above white, if the system's own hasn't got it. wgpu asks every
    /// layer for it as it configures one, and the headers have it from iOS 16: on iOS 15 that would end the app.
    /// </summary>
    /// <returns><see langword="true"/> if it was missing.</returns>
    public static bool EnsureExtended(IntPtr layerClass)
    {
        if (ObjC.Send(layerClass, ObjC.Selector("instancesRespondToSelector:"), s_setExtended) is var known && ((long)known & 0xFF) != 0)
        {
            return false;
        }

        ObjC.TryAddMethod(layerClass, "wantsExtendedDynamicRangeContent", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)&Never, "B@:");
        ObjC.TryAddMethod(layerClass, "setWantsExtendedDynamicRangeContent:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte, void>)&Ignore, "v@:B");
        return true;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte Never(IntPtr self, IntPtr cmd) => 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Ignore(IntPtr self, IntPtr cmd, byte on)
    {
    }

    /// <summary>
    /// Calls <paramref name="handler"/> when the system says that a screen changed: its brightness, its settings, or on
    /// macOS its headroom. iOS says nothing of the headroom itself.
    /// </summary>
    public static void Add(Action handler)
    {
        s_changed += handler;
        if (s_followed)
        {
            return;
        }

        s_followed = true;
        ReadOnlySpan<string> changes = OperatingSystem.IsIOS()
            ? ["UIScreenBrightnessDidChangeNotification", "UIScreenReferenceDisplayModeStatusDidChangeNotification"]
            : ["NSApplicationDidChangeScreenParametersNotification"];
        var pool = ObjC.PoolPush();
        try
        {
            var center = ObjC.Send(ObjC.Class("NSNotificationCenter"), "defaultCenter");
            foreach (string change in changes)
            {
                ObjC.Observe(center, change, "IodineScreenObserver", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Heard);
            }
        }
        finally { ObjC.PoolPop(pool); }
    }

    public static void Remove(Action handler) => s_changed -= handler;

    /// <summary>
    /// Has the handlers called too when the system starts or stops asking a window to do without light above white. It is a
    /// trait of the window from iOS 26, which posts no notification.
    /// </summary>
    /// <param name="window">The <c>UIWindow</c>, or 0.</param>
    /// <returns>What ends it with <see cref="UnwatchLimit"/>, or 0 where the system never asks.</returns>
    public static IntPtr WatchLimit(IntPtr window)
    {
        IntPtr trait = window != 0 ? ObjC.Class("UITraitHDRHeadroomUsageLimit") : 0;
        if (trait == 0)
        {
            return 0;
        }

        var pool = ObjC.PoolPush();
        try
        {
            if (s_limitObserver == 0)
            {
                var type = ObjC.DefineClass("NSObject", "IodineLimitObserver", c =>
                    ObjC.AddMethod(c, "heard:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Heard, "v@:@"));
                s_limitObserver = ObjC.Send(ObjC.Send(type, "alloc"), "init");
            }

            var traits = ObjC.Send(ObjC.Class("NSArray"), ObjC.Selector("arrayWithObject:"), trait);
            var watch = ObjC.Send(window, ObjC.Selector("registerForTraitChanges:withTarget:action:"), traits, s_limitObserver, ObjC.Selector("heard:"));
            return ObjC.Send(watch, "retain");
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>Ends what <see cref="WatchLimit"/> started, if it did.</summary>
    public static void UnwatchLimit(IntPtr window, IntPtr watch)
    {
        if (watch != 0)
        {
            ObjC.Send(window, ObjC.Selector("unregisterForTraitChanges:"), watch);
            ObjC.Release(watch);
        }
    }

    /// <summary>The system said something changed: whoever follows the screen looks at it again.</summary>
    internal static void Tell() => s_changed?.Invoke();

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Heard(IntPtr self, IntPtr cmd, IntPtr notification)
    {
        try { Platform.Post(Tell); }
        catch (Exception e) { Platform.Fail(e); }
    }
}
