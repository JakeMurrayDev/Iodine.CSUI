using System.Runtime.ExceptionServices;
using Iodine.CSUI.Apps;
using Iodine.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// A thread keeps the arrays its windows grew, so the next window reuses them, until
/// <see cref="UI.TrimExcess"/> gives back what nothing live uses. Each test runs on a thread of its
/// own, so it starts from a fresh store and graph.
/// </summary>
public class TrimTests
{
    static void OnFreshThread(Action body)
    {
        ExceptionDispatchInfo? error = null;
        var t = new Thread(() =>
        {
            try { body(); }
            catch (Exception e) { error = ExceptionDispatchInfo.Capture(e); }
        }, 16 << 20);
        t.Start();
        t.Join();
        error?.Throw();
    }

    [Fact]
    public void Closing_keeps_the_arrays_and_a_trim_after_the_last_window_gives_them_all_back()
    {
        OnFreshThread(() =>
        {
            var host = new CpuHost(TextSystem.CreateDefault());
            long fresh = UI.ReservedBytes;
            var app = Models.CreateTable(Model.Signals, host);
            app.Create(10_000);
            app.Select(4);
            app.Draw();
            long open = UI.ReservedBytes;
            Assert.True(open > 50 * fresh, $"{open:N0} B with 10,000 rows, {fresh:N0} B fresh");

            app.Dispose();
            Assert.Equal(open, UI.ReservedBytes);   // kept, for the next window

            UI.TrimExcess();
            Assert.True(UI.ReservedBytes <= fresh, $"{UI.ReservedBytes:N0} B after the trim, {fresh:N0} B fresh");

            // Everything grows again from there.
            var again = Models.CreateTable(Model.Signals, host);
            again.Create(2_000);
            again.Draw();
            again.Select(3);
            again.SwapRows();
            again.Remove(7);
            Assert.True(again.Draw());
            again.Dispose();
        });
    }

    [Fact]
    public void A_trim_keeps_live_handles_working_and_leaves_handles_to_given_back_slots_stale()
    {
        OnFreshThread(() =>
        {
            var host = new CpuHost(TextSystem.CreateDefault());
            var label = Signal("kept");
            Node kept = default;
            var small = SignalWindow.Mount(host, () => Div().Child(kept = Text(label)));
            small.Draw();

            // A larger window on top, then closed: its slots are the ones a trim gives back.
            static Node Many() => Div().Children(Enumerable.Range(0, 5_000).Select(i => Text(i)).ToArray());
            var big = SignalWindow.Mount(host, Many);
            big.Draw();
            var gone = big.Root.ChildNodes.Last();
            big.Dispose();
            Assert.False(gone.IsAlive);

            long before = UI.ReservedBytes;
            UI.TrimExcess();
            Assert.True(UI.ReservedBytes < before / 4, $"{UI.ReservedBytes:N0} B after the trim, {before:N0} B before");

            Assert.True(kept.IsAlive);
            label.Value = "still bound";
            small.Draw();
            Assert.Equal("still bound", kept.Text);

            // Grow back over the given-back slots: the node that takes gone's slot is a different node.
            var again = SignalWindow.Mount(host, Many);
            again.Draw();
            Assert.DoesNotContain(again.Root.ChildNodes, n => n == gone);
            Assert.False(gone.IsAlive);
            Assert.Throws<ObjectDisposedException>(() => gone.Text);
            again.Dispose();
            small.Dispose();
        });
    }

    [Fact]
    public void A_graph_trim_leaves_handles_to_given_back_records_stale()
    {
        OnFreshThread(() =>
        {
            var s = Signal(1);
            var root = Reactive.CreateOwner();
            var last = Reactive.RunWithOwner(root, () =>
            {
                Memo<int> m = default;
                for (int i = 0; i < 3_000; i++)
                {
                    int k = i;
                    m = Reactive.Memo(() => s.Value + k);
                }
                return m;
            });
            Assert.Equal(3_000, last.Value);
            root.Dispose();
            Reactive.TrimExcess();
            Assert.Equal((0, 0, 0), Reactive.LiveCounts);

            var root2 = Reactive.CreateOwner();
            var fresh = Reactive.RunWithOwner(root2, () =>
            {
                Memo<int> m = default;
                for (int i = 0; i < 3_000; i++)
                {
                    int k = i;
                    m = Reactive.Memo(() => -k);
                }
                return m;
            });
            Assert.Equal(-2_999, fresh.Value);
            Assert.Throws<ObjectDisposedException>(() => last.Value);
            root2.Dispose();
        });
    }

    [Fact]
    public void A_trim_inside_an_effect_is_refused()
    {
        OnFreshThread(() =>
        {
            var s = Signal(0);
            Exception? refused = null;
            var e = Reactive.Effect(() =>
            {
                if (s.Value == 1)
                    try { UI.TrimExcess(); } catch (InvalidOperationException x) { refused = x; }
            });
            s.Value = 1;
            Assert.NotNull(refused);
            e.Dispose();
        });
    }

    [Fact]
    public void A_thread_quiet_for_the_delay_trims_once_and_activity_puts_it_off()
    {
        OnFreshThread(() =>
        {
            var d = Dispatcher.Current;
            d.UseManualTime();
            var host = new CpuHost(TextSystem.CreateDefault());
            long fresh = UI.ReservedBytes;
            var told = new List<(long, long)>();
            IdleTrim.Trimmed += (a, b) => told.Add((a, b));

            var app = Models.CreateTable(Model.Signals, host);
            app.Create(10_000);
            app.Draw();
            long open = UI.ReservedBytes;
            // While a large window is open, quiet time trims nothing: its arrays are full.
            d.AdvanceTime(TimeSpan.FromSeconds(31));
            d.RunDue();
            Assert.Equal(0, IdleTrim.Count);
            Assert.Equal(open, UI.ReservedBytes);

            app.Dispose();
            Assert.Equal(1, d.TimerCount);                          // one wake, at the end of the quiet period
            d.AdvanceTime(TimeSpan.FromSeconds(20));
            d.RunDue();
            var small = Models.CreateTable(Model.Signals, host);   // activity 20 s in: the period starts again
            small.Create(10);
            small.Draw();
            d.AdvanceTime(TimeSpan.FromSeconds(15));
            d.RunDue();
            Assert.Equal(0, IdleTrim.Count);
            d.AdvanceTime(TimeSpan.FromSeconds(16));
            d.RunDue();
            Assert.Equal(1, IdleTrim.Count);
            Assert.Equal(0, d.TimerCount);                          // and then nothing wakes it
            Assert.Single(told);
            Assert.Equal(open, told[0].Item1);
            // Most of it comes back; the small window's records can sit high in the arrays and hold some.
            Assert.True(told[0].Item2 < open / 4, $"{told[0].Item2:N0} B after, {open:N0} B before");
            small.Select(3);
            Assert.True(small.Draw());                              // the live window still works
            small.Dispose();
        });
    }

    [Fact]
    public void Idle_trimming_can_be_turned_off_or_kept_for_larger_savings()
    {
        OnFreshThread(() =>
        {
            var d = Dispatcher.Current;
            d.UseManualTime();
            var host = new CpuHost(TextSystem.CreateDefault());
            IdleTrim.Delay = Timeout.InfiniteTimeSpan;
            var app = Models.CreateTable(Model.Signals, host);
            app.Create(10_000);
            app.Draw();
            app.Dispose();
            Assert.Equal(0, d.TimerCount);
            IdleTrim.Delay = TimeSpan.FromSeconds(5);
            IdleTrim.MinBytes = long.MaxValue;
            var again = Models.CreateTable(Model.Signals, host);
            again.Draw();
            again.Dispose();
            d.AdvanceTime(TimeSpan.FromSeconds(6));
            d.RunDue();
            Assert.Equal(0, IdleTrim.Count);
        });
    }
}
