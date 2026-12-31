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

    /// <summary>Gets or initializes the colors of the contrast theme the person picked.</summary>
    /// <value>
    /// The colors, on Windows while a contrast theme is on; <see langword="null"/> otherwise, and on an OS that leaves the
    /// colors to the app.
    /// </value>
    public ContrastColors? ContrastColors { get; init; }

    /// <summary>Gets or initializes a value indicating whether surfaces should be opaque.</summary>
    /// <value><see langword="true"/> if nothing should show through a surface; otherwise, <see langword="false"/>.</value>
    public bool ReduceTransparency { get; init; }

    /// <summary>Gets or initializes how large text should be, beside its usual size.</summary>
    /// <value>
    /// The factor; 1, the default, for the usual size. Windows goes from 1 to 2.25, GNOME from 0.5 to 3, Android from 0.85 to 2,
    /// and iOS from 0.82 to 3.12, as its body text does. macOS and KDE have no such setting for every app, so it is 1 there.
    /// </value>
    public float TextScale { get; init; } = 1;

    /// <summary>Gets the preferences of a person who asks for nothing.</summary>
    /// <value>The defaults, which is also what an OS that isn't read gives.</value>
    public static SystemPreferences None { get; } = new();
}

/// <summary>
/// The OS's accessibility display settings: on macOS from <c>NSWorkspace</c>, which posts a notification when one
/// changes, on Windows from <see cref="WinSettings"/>, on Linux from <see cref="LinuxSettings"/>, on iOS from
/// <see cref="IosSettings"/> and on Android from <see cref="AndroidShell"/>. macOS has no text size for every app, so the text
/// scale stays 1.
/// </summary>
internal static unsafe partial class SystemDisplay
{
    const string Changed = "NSWorkspaceAccessibilityDisplayOptionsDidChangeNotification";

    static bool s_observing, s_listening;
    static Action? s_changed;
    static SystemPreferences? s_told;

    public static SystemPreferences Read() =>
        OperatingSystem.IsWindows() ? WinSettings.Read()
        : OperatingSystem.IsLinux() ? LinuxSettings.Read()
        : OperatingSystem.IsIOS() ? IosSettings.Read()
        : OperatingSystem.IsAndroid() ? AndroidShell.Current?.ReadPreferences() ?? SystemPreferences.None
        : ReadMac();

    /// <summary>Windows's text size as a factor: it keeps a percentage from 100 to 225, and nothing until it is first changed.</summary>
    internal static float OfPercent(int? percent) => percent is >= 100 and <= 225 ? percent.Value / 100f : 1;

    /// <summary>
    /// iOS's text size as a factor, from the size it draws body text at: 17 points at the usual text size, 14 at the smallest
    /// and 53 at the largest. 1 if that isn't a size.
    /// </summary>
    internal static float OfBody(double points) => double.IsFinite(points) && points > 0 ? (float)(points / 17) : 1;

    /// <summary>A Windows colour, whose lowest byte is red.</summary>
    internal static Rgba OfColorRef(uint color) => Rgba.Hex((color & 0xFF) << 16 | (color & 0xFF00) | (color >> 16 & 0xFF));

    static SystemPreferences ReadMac()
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
        if (s_observing)
        {
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            s_observing = true;
            ListenOnWindows();
            return;
        }

        if (OperatingSystem.IsLinux())
        {
            s_observing = true;
            ListenOnLinux();
            return;
        }

        if (OperatingSystem.IsIOS())
        {
            s_observing = true;
            s_told = IosSettings.Read();
            IosSettings.Listen(static () => Platform.Post(Tell));
            return;
        }

        if (OperatingSystem.IsAndroid())
        {
            s_observing = true;
            s_told = Read();
            AndroidShell.PreferencesChanged = static () => Platform.Post(Tell);
            return;
        }

        if (!OperatingSystem.IsMacOS() || !ObjC.LoadAppKit())
        {
            return;
        }

        s_observing = true;
        ObjC.Observe(Center(), Changed, "IodineDisplayObserver", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Heard);
    }

    public static void Remove(Action handler) => s_changed -= handler;

    /// <summary>Hear once of every setting Windows says has changed, for these and for the accent colour.</summary>
    internal static void ListenOnWindows()
    {
        if (s_listening)
        {
            return;
        }

        s_listening = true;
        Platform.Post(static () =>
        {
            if (OperatingSystem.IsWindows())
            {
                WinSettings.Listen(static () => Platform.Post(static () =>
                {
                    Tell();
                    SystemAccent.Tell();
                }));
            }
        });
    }

    /// <summary>Hear of every setting the desktop portal says has changed, on one thread for these and for the accent color.</summary>
    internal static void ListenOnLinux()
    {
        if (s_listening)
        {
            return;
        }

        s_listening = true;
        LinuxSettings.Listen(static () => Platform.Post(static () =>
        {
            Tell();
            SystemAccent.Tell();
        }));
    }

    public static void Post()
    {
        if (OperatingSystem.IsMacOS())
        {
            ObjC.Post(Center(), Changed);
        }
    }

    /// <summary>
    /// Something changed: raise the event if one of ours did. Windows and Linux say so for settings of every kind, and iOS
    /// once for each setting that changed together.
    /// </summary>
    static void Tell()
    {
        var now = Read();
        if (now != s_told)
        {
            s_told = now;
            s_changed?.Invoke();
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
