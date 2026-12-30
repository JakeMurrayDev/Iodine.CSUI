using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Specifies how warm the device is, as the system judges it.</summary>
public enum HeatLevel : byte
{
    /// <summary>Specifies a device as cool as it should be, and one whose system doesn't say.</summary>
    Normal,

    /// <summary>Specifies a device a little warm. Work that can wait should.</summary>
    Fair,

    /// <summary>Specifies a hot device, which the system slows down. Do less: fewer frames, less blur, smaller pictures.</summary>
    Serious,

    /// <summary>Specifies a device about to protect itself. Do only what the person waits for.</summary>
    Critical,
}

/// <summary>Represents how much the app should spend: whether the person saves power, and how warm the device is.</summary>
/// <param name="LowPower">Whether Low Power Mode is on.</param>
/// <param name="Heat">How warm the device is.</param>
public readonly record struct PowerState(bool LowPower, HeatLevel Heat)
{
    /// <summary>Gets a value indicating whether the app should do with less.</summary>
    /// <value>
    /// <see langword="true"/> in Low Power Mode, and while the device is <see cref="HeatLevel.Serious"/> or worse; otherwise,
    /// <see langword="false"/>.
    /// </value>
    public bool IsScarce => LowPower || Heat >= HeatLevel.Serious;
}

/// <summary>
/// Power and heat on Apple's platforms, from <c>NSProcessInfo</c>, which posts a notification when one changes, on a thread of
/// its own. It says that the heat changed only to a process that has asked for it once.
/// </summary>
internal static unsafe partial class SystemPower
{
    static readonly string[] s_changes = ["NSProcessInfoPowerStateDidChangeNotification", "NSProcessInfoThermalStateDidChangeNotification"];

    static PowerState s_now;
    static bool s_followed;
    static Action? s_changed;

    /// <summary>What a test says the system says.</summary>
    internal static PowerState? Pretend { get; set; }

    /// <summary>The state as last heard, for what asks at every frame. It is followed from the first time on.</summary>
    public static PowerState Now
    {
        get
        {
            Follow();
            return s_now;
        }
    }

    public static PowerState Read()
    {
        if (Pretend is { } pretend)
        {
            return pretend;
        }

        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsIOS() || !LoadFoundation())
        {
            return default;
        }

        var pool = ObjC.PoolPush();
        try
        {
            var process = ObjC.Send(ObjC.Class("NSProcessInfo"), "processInfo");
            var low = ObjC.Selector("isLowPowerModeEnabled");
            return new PowerState(ObjC.Responds(process, low) && ObjC.GetBool(process, low) != 0,
                HeatOf(ObjC.GetInt(process, ObjC.Selector("thermalState"))));
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>One of <c>NSProcessInfoThermalState</c>'s four, from nominal to critical. One Apple adds would be worse than those.</summary>
    internal static HeatLevel HeatOf(nint state) => state < 0 ? HeatLevel.Normal : (HeatLevel)Math.Min(state, (nint)HeatLevel.Critical);

    public static void Add(Action handler)
    {
        s_changed += handler;
        Follow();
    }

    public static void Remove(Action handler) => s_changed -= handler;

    /// <summary>Has the system's notification posted, for checks.</summary>
    internal static void Post() => ObjC.Post(ObjC.Send(ObjC.Class("NSNotificationCenter"), "defaultCenter"), s_changes[0]);

    static bool LoadFoundation() => NativeLibrary.TryLoad("/System/Library/Frameworks/Foundation.framework/Foundation", out _);

    static void Follow()
    {
        if (s_followed)
        {
            return;
        }

        s_followed = true;
        s_now = Read();
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsIOS() || !LoadFoundation())
        {
            return;
        }

        var pool = ObjC.PoolPush();
        try
        {
            var center = ObjC.Send(ObjC.Class("NSNotificationCenter"), "defaultCenter");
            foreach (string change in s_changes)
            {
                ObjC.Observe(center, change, "IodinePowerObserver", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Heard);
            }
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>Something changed: raise the event if one of the two did.</summary>
    internal static void Tell()
    {
        var now = Read();
        if (now != s_now)
        {
            s_now = now;
            s_changed?.Invoke();
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Heard(IntPtr self, IntPtr cmd, IntPtr notification)
    {
        try { Platform.Post(Tell); }
        catch (Exception e) { Platform.Fail(e); }
    }
}
