using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.Reactive;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Behaviour of the reactive graph: propagation, ownership and handle lifetimes. Each test runs on a graph of its own
/// and ends by checking the graph's bookkeeping.
/// </summary>
public class ReactiveTests
{
    static void Checked(Action test) => TestWindow.Run(() =>
    {
        test();
        Graph.Current.Validate();
    });

    [Fact]
    public void Effect_reruns_on_change_and_ignores_equal_writes() => Checked(() =>
    {
        Root(owner =>
        {
            var count = Signal(1);
            var seen = new List<int>();
            Effect(() => seen.Add(count.Value));
            count.Value = 2;
            count.Value = 2;
            count.Value = 3;
            seen.Should().Equal([1, 2, 3]);
            owner.Dispose();
            return 0;
        });
    });

    [Fact]
    public void Diamond_updates_once_and_never_sees_a_half_updated_graph() => Checked(() =>
    {
        Root(owner =>
        {
            var a = Signal(1);
            var b = Memo(() => a.Value * 2);
            var c = Memo(() => a.Value + 1);
            var seen = new List<(int, int)>();
            Effect(() => seen.Add((b.Value, c.Value)));
            a.Value = 5;
            seen.Should().Equal([(2, 2), (10, 6)]);
            owner.Dispose();
            return 0;
        });
    });

    [Fact]
    public void Memo_with_unchanged_value_does_not_rerun_its_readers() => Checked(() =>
    {
        Root(owner =>
        {
            var n = Signal(1);
            int parityRuns = 0, effectRuns = 0;
            var parity = Memo(() => { parityRuns++; return n.Value % 2; });
            Effect(() => { _ = parity.Value; effectRuns++; });
            n.Value = 3;
            n.Value = 5;
            parityRuns.Should().Be(3);
            effectRuns.Should().Be(1);
            n.Value = 6;
            effectRuns.Should().Be(2);
            owner.Dispose();
            return 0;
        });
    });

    [Fact]
    public void Memo_is_lazy_and_peek_does_not_subscribe() => Checked(() =>
    {
        Root(owner =>
        {
            var n = Signal(2);
            int runs = 0;
            var sq = Memo(() => { runs++; return n.Value * n.Value; });
            runs.Should().Be(0);
            int effectRuns = 0;
            Effect(() => { _ = sq.Peek(); effectRuns++; });
            runs.Should().Be(1);
            n.Value = 3;
            effectRuns.Should().Be(1);
            sq.Value.Should().Be(9);
            runs.Should().Be(2);
            owner.Dispose();
            return 0;
        });
    });

    [Fact]
    public void Dependencies_follow_what_the_last_run_read() => Checked(() =>
    {
        Root(owner =>
        {
            var useX = Signal(true);
            var x = Signal(0);
            var y = Signal(0);
            int runs = 0;
            Effect(() => { runs++; _ = useX.Value ? x.Value : y.Value; });
            x.Value = 1;
            runs.Should().Be(2);
            useX.Value = false;
            runs.Should().Be(3);
            x.Value = 2;
            runs.Should().Be(3);
            y.Value = 1;
            runs.Should().Be(4);
            owner.Dispose();
            return 0;
        });
    });

    [Fact]
    public void Rerun_disposes_what_the_previous_run_created_and_runs_its_cleanups() => Checked(() =>
    {
        var baseline = LiveCounts;
        Root(owner =>
        {
            var outer = Signal(0);
            var inner = Signal(0);
            int innerRuns = 0, cleanups = 0;
            Effect(() =>
            {
                _ = outer.Value;
                Effect(() => { _ = inner.Value; innerRuns++; });
                OnCleanup(() => cleanups++);
            });
            for (int i = 1; i <= 50; i++)
            {
                outer.Value = i;
            }

            cleanups.Should().Be(50);
            innerRuns = 0;
            inner.Value = 1;
            innerRuns.Should().Be(1);
            owner.Dispose();
            cleanups.Should().Be(51);
            return 0;
        });
        LiveCounts.Should().Be(baseline);
    });

    [Fact]
    public void Batch_runs_each_effect_once() => Checked(() =>
    {
        Root(owner =>
        {
            var a = Signal(0);
            var b = Signal(0);
            int runs = 0;
            Effect(() => { _ = a.Value + b.Value; runs++; });
            using (BatchScope())
            {
                a.Value = 1;
                b.Value = 1;
                runs.Should().Be(1);
            }
            runs.Should().Be(2);
            owner.Dispose();
            return 0;
        });
    });

    [Fact]
    public void Selector_reruns_only_the_old_and_new_key() => Checked(() =>
    {
        Root(owner =>
        {
            var selected = Signal(3);
            var sel = new Selector<int>(selected);
            var runs = new int[100];
            for (int i = 0; i < 100; i++)
            {
                int k = i;
                Effect(() => { _ = sel.IsSelected(k); runs[k]++; });
            }
            Array.Clear(runs);
            selected.Value = 7;
            runs.Sum().Should().Be(2);
            runs[3].Should().Be(1);
            runs[7].Should().Be(1);
            owner.Dispose();
            return 0;
        });
    });

    [Fact]
    public void Set_selector_reruns_only_the_keys_that_came_or_went() => Checked(() =>
    {
        Root(owner =>
        {
            var pressed = Signal(System.Collections.Immutable.ImmutableArray.Create(3, 5));
            var sel = new SetSelector<int>(pressed);
            var runs = new int[100];
            var held = new bool[100];
            for (int i = 0; i < 100; i++)
            {
                int k = i;
                Effect(() => { held[k] = sel.Contains(k); runs[k]++; });
            }
            (held[3] && held[5] && !held[7]).Should().BeTrue();
            Array.Clear(runs);
            pressed.Value = System.Collections.Immutable.ImmutableArray.Create(5, 7);
            runs.Sum().Should().Be(2);
            runs[3].Should().Be(1);
            runs[7].Should().Be(1);
            (!held[3] && held[5] && held[7]).Should().BeTrue();
            Array.Clear(runs);
            pressed.Value = System.Collections.Immutable.ImmutableArray<int>.Empty;
            runs.Sum().Should().Be(2);
            (held[5] || held[7]).Should().BeFalse();
            owner.Dispose();
            return 0;
        });
    });

    [Fact]
    public void Disposed_handles_are_detected_after_their_slot_is_reused() => Checked(() =>
    {
        Root(owner =>
        {
            var s = Signal(0);
            int aRuns = 0, bRuns = 0;
            var a = Effect(() => { _ = s.Value; aRuns++; });
            a.Dispose();
            a.IsDisposed.Should().BeTrue();
            var b = Effect(() => { _ = s.Value; bRuns++; });
            a.Dispose();
            b.IsDisposed.Should().BeFalse();
            s.Value = 1;
            aRuns.Should().Be(1);
            bRuns.Should().Be(2);

            var m = Memo(() => s.Value);
            m.Dispose();
            FluentActions.Invoking(() => m.Value).Should().ThrowExactly<ObjectDisposedException>();
            owner.Dispose();
            return 0;
        });
    });

    [Fact]
    public void Disposing_a_memo_that_is_still_read_detaches_its_readers() => Checked(() =>
    {
        Root(owner =>
        {
            var s = Signal(1);
            var m = Memo(() => s.Value * 10);
            int runs = 0;
            Effect(() => { if (!m.IsDisposed) { _ = m.Value; } runs++; });
            m.Dispose();
            s.Value = 2;
            runs.Should().Be(1);
            owner.Dispose();
            return 0;
        });
    });

    [Fact]
    public void A_throwing_effect_leaves_the_graph_usable() => Checked(() =>
    {
        var baseline = LiveCounts;
        Root(owner =>
        {
            var s = Signal(0);
            int runs = 0;
            Effect(() =>
            {
                runs++;
                if (s.Value == 1)
                {
                    throw new InvalidOperationException("boom");
                }
            });
            FluentActions.Invoking(() => s.Value = 1).Should().ThrowExactly<InvalidOperationException>();
            s.Value = 2;
            runs.Should().Be(3);
            owner.Dispose();
            return 0;
        });
        LiveCounts.Should().Be(baseline);
    });

    [Fact]
    public void Signals_leave_the_graph_with_their_last_observer() => Checked(() =>
    {
        var baseline = LiveCounts;
        var signals = Enumerable.Range(0, 100).Select(i => Signal(i)).ToArray();
        var owner = Root(o =>
        {
            foreach (var s in signals)
            {
                Effect(() => _ = s.Value);
            }

            return o;
        });
        LiveCounts.Nodes.Should().Be(baseline.Nodes + 1 + 100 + 100);
        LiveCounts.Links.Should().Be(baseline.Links + 100);
        owner.Dispose();
        LiveCounts.Should().Be(baseline);
    });

    [Fact]
    public void OnCleanup_outside_an_owner_throws() => Checked(() =>
    {
        FluentActions.Invoking(() => OnCleanup(() => { })).Should().ThrowExactly<InvalidOperationException>();
    });
}
