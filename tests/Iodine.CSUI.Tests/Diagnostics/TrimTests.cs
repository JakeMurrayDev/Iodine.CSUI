using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

using Iodine.CSUI;
using Iodine.CSUI.Examples;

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
    public void A_system_short_of_memory_gets_back_what_a_quiet_app_would_keep()
    {
        OnFreshThread(() =>
        {
            var host = new CpuHost(TextSystem.CreateDefault());
            IdleTrim.MinBytes = long.MaxValue;
            IdleTrim.TrimOnClose = false;
            var app = new SignalsTableApp(host);
            app.Create(10_000);
            app.Draw();
            app.Dispose();
            long held = UI.ReservedBytes;

            IdleTrim.OnMemoryLow();

            (UI.ReservedBytes < held / 10).Should().BeTrue($"{UI.ReservedBytes:N0} B of {held:N0} B");
            IdleTrim.Count.Should().Be(1);
        });
    }

    [Fact]
    public void Closing_the_last_window_automatically_reclaims_its_arrays_and_can_be_opted_out()
    {
        OnFreshThread(() =>
        {
            var host = new CpuHost(TextSystem.CreateDefault());
            long fresh = UI.ReservedBytes;
            var app = new SignalsTableApp(host);
            app.Create(10_000);
            app.Select(4);
            app.Draw();
            long open = UI.ReservedBytes;
            (open > 50 * fresh).Should().BeTrue($"{open:N0} B with 10,000 rows, {fresh:N0} B fresh");

            app.Dispose();
            (UI.ReservedBytes <= fresh + 64 * 1024).Should().BeTrue($"{UI.ReservedBytes:N0} B after closing, {fresh:N0} B fresh");

            IdleTrim.TrimOnClose = false;
            var kept = new SignalsTableApp(host);
            kept.Create(10_000);
            kept.Draw();
            long held = UI.ReservedBytes;
            kept.Dispose();
            UI.ReservedBytes.Should().Be(held);

            UI.TrimExcess();
            (UI.ReservedBytes <= fresh + 64 * 1024).Should().BeTrue($"{UI.ReservedBytes:N0} B after manual trim, {fresh:N0} B fresh");

            IdleTrim.TrimOnClose = true;
            var again = new SignalsTableApp(host);
            again.Create(2_000);
            again.Draw();
            again.Select(3);
            again.SwapRows();
            again.Remove(7);
            again.Draw().Should().BeTrue();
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

            static Node Many() => Div().Children(Enumerable.Range(0, 5_000).Select(i => Text(i)).ToArray());
            var big = SignalWindow.Mount(host, Many);
            big.Draw();
            var gone = big.Root.ChildNodes.Last();
            big.Dispose();
            gone.IsAlive.Should().BeFalse();

            long before = UI.ReservedBytes;
            UI.TrimExcess();
            (UI.ReservedBytes < before / 4).Should().BeTrue($"{UI.ReservedBytes:N0} B after the trim, {before:N0} B before");

            kept.IsAlive.Should().BeTrue();
            label.Value = "still bound";
            small.Draw();
            kept.Text.Should().Be("still bound");

            var again = SignalWindow.Mount(host, Many);
            again.Draw();
            again.Root.ChildNodes.Should().NotContain(n => n == gone);
            gone.IsAlive.Should().BeFalse();
            FluentActions.Invoking(() => gone.Text).Should().ThrowExactly<ObjectDisposedException>();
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
            last.Value.Should().Be(3_000);
            root.Dispose();
            Reactive.TrimExcess();
            Reactive.LiveCounts.Should().Be((0, 0, 0));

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
            fresh.Value.Should().Be(-2_999);
            FluentActions.Invoking(() => last.Value).Should().ThrowExactly<ObjectDisposedException>();
            root2.Dispose();
        });
    }

    [Fact]
    public void A_trim_gives_back_memo_values_cleanups_and_selector_keys_and_counts_them()
    {
        OnFreshThread(() =>
        {
            var s = Signal(1.0);
            var selected = Signal(0);
            long fresh = UI.ReservedBytes;
            var root = Reactive.CreateOwner();
            var selector = Reactive.RunWithOwner(root, () =>
            {
                var sel = new Selector<int>(selected);
                for (int i = 0; i < 100_000; i++)
                {
                    int k = i;
                    var m = Reactive.Memo(() => s.Value * k);
                    Reactive.Effect(() =>
                    {
                        _ = m.Value;
                        _ = sel.IsSelected(k);
                    });
                    Reactive.OnCleanup(() => { });
                }
                return sel;
            });
            long peak = UI.ReservedBytes;
            var g = Graph.Current;
            long Beyond() => g.ReservedBytes - (long)g.Nodes.Length * Unsafe.SizeOf<Graph.NodeData>() - (long)g.Links.Length * Unsafe.SizeOf<Graph.Link>();
            Beyond().Should().BeGreaterThan(100_000L * (sizeof(double) + 2 * IntPtr.Size + 3 * sizeof(int)));
            root.Dispose();
            UI.ReservedBytes.Should().BeGreaterThanOrEqualTo(peak);
            Reactive.TrimExcess();
            long trimmed = UI.ReservedBytes;
            (peak - fresh).Should().BeGreaterThan(100_000L * (8 + 4 + 8));
            trimmed.Should().BeLessThan(fresh + 64 * 1024);
            Beyond().Should().BeLessThan(16 * 1024);
            GC.KeepAlive(selector);
        });
    }

    [Fact]
    public void The_theme_read_first_after_a_large_build_does_not_hold_the_arrays_through_a_trim()
    {
        OnFreshThread(() =>
        {
            long fresh = UI.ReservedBytes;
            var tick = new Signal<int>(0);
            var build = Reactive.Root(owner =>
            {
                for (int i = 0; i < 10_000; i++)
                {
                    Reactive.Effect(() => _ = tick.Value);
                }

                return owner;
            });
            Theme? seen = null;
            var reader = Reactive.Root(owner =>
            {
                Reactive.Effect(() => seen = Themes.App);
                return owner;
            });
            seen.Should().BeSameAs(Themes.LightTheme);

            build.Dispose();
            UI.TrimExcess();
            Themes.Mode = ThemeMode.Dark;
            seen.Should().BeSameAs(Themes.DarkTheme, "a trim keeps the theme while something reads it");

            reader.Dispose();
            UI.TrimExcess();
            (UI.ReservedBytes <= fresh).Should().BeTrue($"{UI.ReservedBytes:N0} B after the trim, {fresh:N0} B fresh");

            Reactive.Root(owner =>
            {
                Reactive.Effect(() => seen = Themes.App);
                return owner;
            });
            seen.Should().BeSameAs(Themes.DarkTheme);
            Themes.Mode = ThemeMode.Light;
            seen.Should().BeSameAs(Themes.LightTheme, "the theme made again after a trim still follows a switch");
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
                {
                    try { UI.TrimExcess(); } catch (InvalidOperationException x) { refused = x; }
                }
            });
            s.Value = 1;
            refused.Should().NotBeNull();
            e.Dispose();
        });
    }

    [Fact]
    public void Closing_a_large_window_while_another_stays_open_auto_trims_and_keeps_live_handles_working()
    {
        OnFreshThread(() =>
        {
            var host = new CpuHost(TextSystem.CreateDefault());
            var label = Signal("kept");
            Node kept = default;
            var small = SignalWindow.Mount(host, () => Div().Child(kept = Text(label)));
            small.Draw();

            var big = new SignalsTableApp(host);
            big.Create(10_000);
            big.Draw();
            long peak = UI.ReservedBytes;
            big.Dispose();

            (UI.ReservedBytes < peak / 4).Should().BeTrue($"{UI.ReservedBytes:N0} B after closing big window, {peak:N0} B peak");
            kept.IsAlive.Should().BeTrue();
            label.Value = "still alive";
            small.Draw();
            kept.Text.Should().Be("still alive");
            small.Dispose();
        });
    }

    [Fact]
    public void Auto_trim_prunes_dead_fixed_position_boxes_so_later_windows_never_index_past_the_shrunk_buffer()
    {
        OnFreshThread(() =>
        {
            var host = new CpuHost(TextSystem.CreateDefault());
            using (var big = SignalWindow.Mount(host, () =>
            {
                var children = new Node[600];
                for (int i = 0; i < children.Length - 20; i++)
                {
                    children[i] = Div().W(10).H(10);
                }

                for (int i = children.Length - 20; i < children.Length; i++)
                {
                    children[i] = Div().Fixed().Top(0).Left(0).W(10).H(10);
                }

                return Div().SizeFull().Children(children);
            }))
            {
                big.Draw();
            }

            UI.TrimExcess();

            using var small = SignalWindow.Mount(host, () =>
            {
                var children = new Node[24];
                for (int i = 0; i < children.Length; i++)
                {
                    children[i] = Div().Fixed().Top(i).Left(0).W(10).H(10);
                }

                return Div().SizeFull().Children(children);
            });
            small.Draw();
            UiStore.Current.Tree.Validate();
        });
    }

    [Fact]
    public void A_thread_quiet_for_the_delay_trims_once_and_activity_puts_it_off()
    {
        OnFreshThread(() =>
        {
            var d = Dispatcher.Current;
            d.UseManualTime();
            IdleTrim.TrimOnClose = false;
            var host = new CpuHost(TextSystem.CreateDefault());
            long fresh = UI.ReservedBytes;
            var told = new List<(long, long)>();
            IdleTrim.Trimmed += (a, b) => told.Add((a, b));

            var app = new SignalsTableApp(host);
            app.Create(10_000);
            app.Draw();
            long open = UI.ReservedBytes;
            d.AdvanceTime(TimeSpan.FromSeconds(31));
            d.RunDue();
            IdleTrim.Count.Should().Be(0);
            UI.ReservedBytes.Should().Be(open);

            app.Dispose();
            d.TimerCount.Should().Be(1);
            d.AdvanceTime(TimeSpan.FromSeconds(20));
            d.RunDue();
            var small = new SignalsTableApp(host);
            small.Create(10);
            small.Draw();
            d.AdvanceTime(TimeSpan.FromSeconds(15));
            d.RunDue();
            IdleTrim.Count.Should().Be(0);
            long held = UI.ReservedBytes;
            held.Should().BeGreaterThanOrEqualTo(open);
            d.AdvanceTime(TimeSpan.FromSeconds(16));
            d.RunDue();
            IdleTrim.Count.Should().Be(1);
            d.TimerCount.Should().Be(0);
            told.Should().ContainSingle();
            told[0].Item1.Should().Be(held);
            (told[0].Item2 < open / 4).Should().BeTrue($"{told[0].Item2:N0} B after, {open:N0} B before");
            small.Select(3);
            small.Draw().Should().BeTrue();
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
            var app = new SignalsTableApp(host);
            app.Create(10_000);
            app.Draw();
            app.Dispose();
            d.TimerCount.Should().Be(0);
            IdleTrim.Delay = TimeSpan.FromSeconds(5);
            IdleTrim.MinBytes = long.MaxValue;
            var again = new SignalsTableApp(host);
            again.Draw();
            again.Dispose();
            d.AdvanceTime(TimeSpan.FromSeconds(6));
            d.RunDue();
            IdleTrim.Count.Should().Be(0);
        });
    }

    /// <summary>A graph counts the tables of the selectors a thread made. A busy app is never trimmed, and one more place for each control that ever came and went would add up.</summary>
    [Fact]
    public void Selectors_that_are_gone_leave_no_places_behind()
    {
        OnFreshThread(() =>
        {
            for (int round = 0; round < 10; round++)
            {
                MakeAndDrop(300);
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            Graph.Current.KeptPlaces.Should().BeLessThan(1000, "3,000 selectors came and went");
        });

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void MakeAndDrop(int count)
        {
            var chosen = Signal("a");
            for (int i = 0; i < count; i++)
            {
                Root(owner =>
                {
                    var selector = new Selector<string>(chosen);
                    Effect(() => _ = selector.IsSelected("a"));
                    return owner;
                }).Dispose();
            }
        }
    }
}
