using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Represents what the person asks of every app in the OS's accessibility settings.</summary>
/// <remarks>
/// They are requests, not capabilities: an app that moves less, or draws with more contrast, does it because someone
/// needs it to. An app reads them as signals through <c>Preferences</c>, which follows the OS.
/// </remarks>
public sealed record SystemPreferences
{
    /// <summary>Initializes a new instance of the <see cref="SystemPreferences"/> record.</summary>
    /// <remarks>Nothing is asked for until it is set with an object initializer.</remarks>
    public SystemPreferences()
    {
    }

    /// <summary>Gets or initializes a value indicating whether things should move less.</summary>
    /// <value><see langword="true"/> if motion should be replaced by fades or by nothing; otherwise, <see langword="false"/>.</value>
    public bool ReduceMotion { get; init; }

    /// <summary>Gets or initializes a value indicating whether text, borders and controls should stand out more.</summary>
    /// <value><see langword="true"/> if contrast should be higher; otherwise, <see langword="false"/>.</value>
    public bool IncreaseContrast { get; init; }

    /// <summary>Gets or initializes a value indicating whether surfaces should be opaque.</summary>
    /// <value><see langword="true"/> if nothing should show through a surface; otherwise, <see langword="false"/>.</value>
    public bool ReduceTransparency { get; init; }

    /// <summary>Gets or initializes how large text should be, beside its usual size.</summary>
    /// <value>The factor; 1, the default, for the usual size. macOS has no such setting for every app, so it is 1 there.</value>
    public float TextScale { get; init; } = 1;

    /// <summary>Gets the preferences of a person who asks for nothing.</summary>
    /// <value>The defaults, which is also what an OS that isn't read gives.</value>
    public static SystemPreferences None { get; } = new();
}

/// <summary>
/// The OS's accessibility display settings, where they are read: on macOS from <c>NSWorkspace</c>, which posts a
/// notification when one changes. macOS has no text size for every app, so the text scale stays 1.
/// </summary>
internal static unsafe partial class SystemDisplay
{
    const string Changed = "NSWorkspaceAccessibilityDisplayOptionsDidChangeNotification";

    static bool s_observing;
    static Action? s_changed;

    public static SystemPreferences Read()
    {
        if (!OperatingSystem.IsMacOS() || !ObjC.LoadAppKit())
        {
            return SystemPreferences.None;
        }

        var pool = ObjC.PoolPush();
        try
        {
            var workspace = ObjC.Send(ObjC.Class("NSWorkspace"), ObjC.Selector("sharedWorkspace"));
            return new SystemPreferences
            {
                ReduceMotion = ObjC.GetBool(workspace, ObjC.Selector("accessibilityDisplayShouldReduceMotion")) != 0,
                IncreaseContrast = ObjC.GetBool(workspace, ObjC.Selector("accessibilityDisplayShouldIncreaseContrast")) != 0,
                ReduceTransparency = ObjC.GetBool(workspace, ObjC.Selector("accessibilityDisplayShouldReduceTransparency")) != 0,
            };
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
        ObjC.Observe(Center(), Changed, "IodineDisplayObserver", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Heard);
    }

    public static void Remove(Action handler) => s_changed -= handler;

    public static void Post()
    {
        if (OperatingSystem.IsMacOS())
        {
            ObjC.Post(Center(), Changed);
        }
    }

    static IntPtr Center() =>
        ObjC.Send(ObjC.Send(ObjC.Class("NSWorkspace"), ObjC.Selector("sharedWorkspace")), ObjC.Selector("notificationCenter"));

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Heard(IntPtr self, IntPtr cmd, IntPtr notification)
    {
        try
        {
            s_changed?.Invoke();
        }
        catch (Exception e) { Platform.Fail(e); }
    }
}
