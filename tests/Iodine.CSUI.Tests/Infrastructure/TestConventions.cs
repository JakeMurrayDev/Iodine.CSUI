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
}
