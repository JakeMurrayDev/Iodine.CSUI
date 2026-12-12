using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// The accent color the user picked, where the OS says: AppKit's <c>controlAccentColor</c> in sRGB on macOS, and the
/// <c>NSSystemColorsDidChangeNotification</c> AppKit posts when it changes.
/// </summary>
internal static unsafe partial class SystemAccent
{
    const string Runtime = "/usr/lib/libobjc.A.dylib";
    static IntPtr s_observer;
    static Action? s_changed;
    static bool? s_appKit;

    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")]
    private static partial double GetDouble(IntPtr receiver, IntPtr selector);

    public static Rgba? Read()
    {
        if (!OperatingSystem.IsMacOS() || !LoadAppKit())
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

            return new Rgba((float)GetDouble(srgb, ObjC.Selector("redComponent")), (float)GetDouble(srgb, ObjC.Selector("greenComponent")),
                (float)GetDouble(srgb, ObjC.Selector("blueComponent")), (float)GetDouble(srgb, ObjC.Selector("alphaComponent")));
        }
        finally
        {
            ObjC.PoolPop(pool);
        }
    }

    public static void Add(Action handler)
    {
        s_changed += handler;
        if (s_observer != 0 || !OperatingSystem.IsMacOS() || !LoadAppKit())
        {
            return;
        }

        var cls = ObjC.DefineClass("NSObject", "IodineAccentObserver", c =>
            ObjC.AddMethod(c, "colorsChanged:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&ColorsChanged, "v@:@"));
        s_observer = ObjC.Send(ObjC.Send(cls, ObjC.Selector("alloc")), ObjC.Selector("init"));
        var center = ObjC.Send(ObjC.Class("NSNotificationCenter"), ObjC.Selector("defaultCenter"));
        var name = ObjC.NewString("NSSystemColorsDidChangeNotification");
        ObjC.Send(center, ObjC.Selector("addObserver:selector:name:object:"), s_observer, ObjC.Selector("colorsChanged:"), name, 0);
        ObjC.Release(name);
    }

    public static void Remove(Action handler) => s_changed -= handler;

    public static void Post()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var center = ObjC.Send(ObjC.Class("NSNotificationCenter"), ObjC.Selector("defaultCenter"));
        var name = ObjC.NewString("NSSystemColorsDidChangeNotification");
        ObjC.Send(center, ObjC.Selector("postNotificationName:object:"), name, 0);
        ObjC.Release(name);
    }

    static bool LoadAppKit() => s_appKit ??= NativeLibrary.TryLoad("/System/Library/Frameworks/AppKit.framework/AppKit", out _);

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
