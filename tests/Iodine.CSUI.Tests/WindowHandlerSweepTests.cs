using System.Runtime.CompilerServices;

using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Window-wide handlers live in the thread's node store, which outlives every window. Dropped only as events of their
/// own kind went past, a closed window's handlers stayed until such an event came, holding everything their closures
/// reached: the reference app's soak kept each closed copy of the app, about 8 MB a cycle.
/// </summary>
public class WindowHandlerSweepTests
{
    sealed class Model
    {
        public int Heard;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference OpenAndClose()
    {
        var model = new Model();
        using (var w = new TestWindow(() => Div().W(100).H(100)
            .OnWindowPointer(_ => model.Heard++)
            .OnWindowKeyDown(_ => ++model.Heard < 0)
            .OnWindowFocus(_ => model.Heard++)
            .OnWindowActive(_ => model.Heard++)))
        {
            w.Draw();
        }

        return new WeakReference(model);
    }

    [Fact]
    public void A_closed_windows_handlers_let_go_of_what_they_hold_with_no_event_after() => TestWindow.Run(() =>
    {
        var model = OpenAndClose();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        model.IsAlive.Should().BeFalse("closing the window drops its window-wide handlers, and with them the model");
        UiStore.Current.WindowHandlerCount.Should().Be(0);
    });

    [Fact]
    public void Handlers_of_nodes_that_come_and_go_stay_bounded_with_no_event_of_their_kind() => TestWindow.Run(() =>
    {
        var shown = Signal(false);
        using var w = new TestWindow(() => Div().W(100).H(100).Show(() => shown.Value, () => Div().W(10).H(10)
            .OnWindowPointer(static _ => { })
            .OnWindowKeyDown(static _ => false)
            .OnWindowFocus(static _ => { })
            .OnWindowActive(static _ => { })));
        int most = 0;
        for (int i = 0; i < 1000; i++)
        {
            shown.Value = !shown.Value;
            w.Draw();
            most = Math.Max(most, UiStore.Current.WindowHandlerCount);
        }

        most.Should().BeLessThan(4 * 40, "each list keeps at most about twice its live handlers, not one per time the node was shown");
    });
}
