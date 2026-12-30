using System.Reflection;
using Iodine.CSUI.Tests;
using Xunit.v3;

[assembly: LeavesTheClock]

namespace Iodine.CSUI.Tests;

/// <summary>
/// Fails a test that leaves its thread on manual time. Tests share the runner's threads, so time would stand still for whichever
/// come next there: which ones depends on the machine, and they fail far from the cause. A test that moves time by hand runs in
/// <see cref="Testing.TestWindow.Run(Action)"/>, on a thread of its own, or ends with <see cref="Dispatcher.UseRealTime"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
sealed class LeavesTheClockAttribute : BeforeAfterTestAttribute
{
    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        if (Dispatcher.Current is not { IsManual: true } dispatcher)
        {
            return;
        }

        dispatcher.UseRealTime();
        throw new InvalidOperationException($"Iodine: {test.TestDisplayName} left its thread on manual time.");
    }
}
