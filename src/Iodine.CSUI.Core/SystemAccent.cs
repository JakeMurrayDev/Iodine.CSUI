using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// The accent color the user picked, where the OS says: AppKit's <c>controlAccentColor</c> in sRGB on macOS, and the
/// <c>NSSystemColorsDidChangeNotification</c> AppKit posts when it changes; on Windows the palette Explorer keeps in the
/// registry, whose key <see cref="WinSettings"/> watches; on Linux what the desktop portal says, through
/// <see cref="LinuxSettings"/>.
/// </summary>
internal static unsafe partial class SystemAccent
{
    const string Changed = "NSSystemColorsDidChangeNotification";
    static bool s_observing;
    static Action? s_changed;
    static AccentShades? s_toldShades;
    static Rgba? s_told;

    public static AccentShades? Shades() => OperatingSystem.IsWindows() ? OfPalette(WinSettings.AccentPalette()) : null;

    /// <summary>The shades in Windows's palette, which holds eight colours of four bytes, red first: the lightest shade to the darkest with the accent among them, and one no app uses.</summary>
    internal static AccentShades? OfPalette(ReadOnlySpan<byte> palette)
    {
        return palette.Length < 28 ? null : new AccentShades(At(palette, 0), At(palette, 1), At(palette, 2), At(palette, 3), At(palette, 4), At(palette, 5), At(palette, 6));

        static Rgba At(ReadOnlySpan<byte> palette, int i) =>
            Rgba.Hex((uint)(palette[i * 4] << 16 | palette[i * 4 + 1] << 8 | palette[i * 4 + 2]));
    }

    public static Rgba? Read()
    {
        if (OperatingSystem.IsWindows())
        {
            return Shades()?.Accent;
        }

        if (OperatingSystem.IsLinux())
        {
            return LinuxSettings.Accent();
        }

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
        if (!s_observing && OperatingSystem.IsWindows())
        {
            s_observing = true;
            s_toldShades = Shades();
            s_told = s_toldShades?.Accent;
            SystemDisplay.ListenOnWindows();
            return;
        }

        if (!s_observing && OperatingSystem.IsLinux())
        {
            s_observing = true;
            SystemDisplay.ListenOnLinux();
            return;
        }

        if (s_observing || !OperatingSystem.IsMacOS() || !ObjC.LoadAppKit())
        {
            return;
        }

        s_observing = true;
        ObjC.Observe(Center(), Changed, "IodineAccentObserver", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&ColorsChanged);
    }

    public static void Remove(Action handler) => s_changed -= handler;

    /// <summary>Something changed on Windows or Linux, which say so for settings of every kind: raise the event if the accent did.</summary>
    internal static void Tell()
    {
        var shades = Shades();
        var now = OperatingSystem.IsLinux() ? Read() : shades?.Accent;
        if (now != s_told || shades != s_toldShades)
        {
            (s_told, s_toldShades) = (now, shades);
            s_changed?.Invoke();
        }
    }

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
