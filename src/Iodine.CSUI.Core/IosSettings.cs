using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Iodine.CSUI;

/// <summary>
/// What the person asks for in an iPhone's or iPad's Settings, from UIKit: Reduce Motion, Increase Contrast, Reduce
/// Transparency and the text size, for every app or for this one. UIKit posts a notification of its own for each.
/// </summary>
[SupportedOSPlatform("ios")]
internal static unsafe partial class IosSettings
{
    const string UIKit = "/System/Library/Frameworks/UIKit.framework/UIKit";

    static readonly string[] s_changes =
    [
        "UIAccessibilityReduceMotionStatusDidChangeNotification",
        "UIAccessibilityDarkerSystemColorsStatusDidChangeNotification",
        "UIAccessibilityReduceTransparencyStatusDidChangeNotification",
        "UIContentSizeCategoryDidChangeNotification",
    ];

    static Action? s_changed;
    static IntPtr s_uiKit;

    [LibraryImport(UIKit, EntryPoint = "UIAccessibilityIsReduceMotionEnabled")] private static partial byte ReducesMotion();
    [LibraryImport(UIKit, EntryPoint = "UIAccessibilityDarkerSystemColorsEnabled")] private static partial byte DarkensColors();
    [LibraryImport(UIKit, EntryPoint = "UIAccessibilityIsReduceTransparencyEnabled")] private static partial byte ReducesTransparency();

    /// <summary>The settings now. UIKit answers on the main thread, which is the UI thread.</summary>
    public static SystemPreferences Read()
    {
        var pool = ObjC.PoolPush();
        try
        {
            return new()
            {
                ReduceMotion = ReducesMotion() != 0,
                IncreaseContrast = DarkensColors() != 0,
                ReduceTransparency = ReducesTransparency() != 0,
                TextScale = SystemDisplay.OfBody(BodySize()),
            };
        }
        finally
        {
            ObjC.PoolPop(pool);
        }
    }

    /// <summary>Calls <paramref name="changed"/> on the main thread whenever one of the settings changes, for the life of the process.</summary>
    public static void Listen(Action changed)
    {
        if (s_changed != null)
        {
            return;
        }

        s_changed = changed;
        var center = ObjC.Send(ObjC.Class("NSNotificationCenter"), ObjC.Selector("defaultCenter"));
        foreach (string change in s_changes)
        {
            ObjC.Observe(center, Constant(change), "IodineSettingsObserver", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Heard);
        }
    }

    /// <summary>The size UIKit draws body text at, in points, or 0 if it doesn't say.</summary>
    static double BodySize()
    {
        var font = ObjC.Send(ObjC.Class("UIFont"), ObjC.Selector("preferredFontForTextStyle:"), Constant("UIFontTextStyleBody"));
        return font == 0 ? 0 : ObjC.GetDouble(font, ObjC.Selector("pointSize"));
    }

    /// <summary>One of UIKit's string constants. What it holds isn't its name.</summary>
    static IntPtr Constant(string name)
    {
        if (s_uiKit == 0)
        {
            s_uiKit = NativeLibrary.Load(UIKit);
        }

        return *(IntPtr*)NativeLibrary.GetExport(s_uiKit, name);
    }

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
