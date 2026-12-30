using System.Runtime.CompilerServices;
using Iodine.CSUI.Testing;

namespace Iodine.CSUI.Tests;

internal static class TestConventions
{
    [ModuleInitializer]
    internal static void FixForEveryThread()
    {
        TestWindow.Conventions = PlatformConventions.Linux with
        {
            KeyboardReach = KeyboardReach.AllControls,
            TooltipDelay = TimeSpan.FromMilliseconds(600),
            SubmenuDelay = TimeSpan.FromMilliseconds(100),
        };
        PlatformConventions.Default = TestWindow.Conventions;
        SignalWindow.ChecksEachDraw = true;
    }

    /// <summary>
    /// Loads AppKit before any test, as SDL does in an app before it opens a window. A process that has used a Core Animation
    /// layer first never gets what AppKit adds to layers (macOS 27.2), and its first view ends it: whether the tests got through
    /// depended on which of them came first.
    /// </summary>
    [ModuleInitializer]
    internal static void LoadAppKit()
    {
        if (OperatingSystem.IsMacOS())
        {
            ObjC.LoadAppKit();
        }
    }
}
