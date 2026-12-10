using Iodine.CSUI;
using static Iodine.CSUI.Reactive;

namespace Iodine.CSUI.Tests;

/// <summary>Behaviour of the reactive graph: propagation, ownership and handle lifetimes.</summary>
public class ReactiveTests
{
    [Fact]
    public void Effect_reruns_on_change_and_ignores_equal_writes()
    {
        Root(owner =>
        {
            var count = Signal(1);
            var seen = new List<int>();
            Effect(() => seen.Add(count.Value));
            count.Value = 2;
            count.Value = 2;
            count.Value = 3;
            Assert.Equal([1, 2, 3], seen);
            owner.Dispose();
            return 0;
        });
    }

    [Fact]
    public void Diamond_updates_once_and_never_sees_a_half_updated_graph()
    {
        Root(owner =>
        {
            var a = Signal(1);
            var b = Memo(() => a.Value * 2);
            var c = Memo(() => a.Value + 1);
            var seen = new List<(int, int)>();
            Effect(() => seen.Add((b.Value, c.Value)));
            a.Value = 5;
            Assert.Equal([(2, 2), (10, 6)], seen);
            owner.Dispose();
            return 0;
        });
    }

    [Fact]
    public void Memo_with_unchanged_value_does_not_rerun_its_readers()
    {
        Root(owner =>
        {
            var n = Signal(1);
            int parityRuns = 0, effectRuns = 0;
            var parity = Memo(() => { parityRuns++; return n.Value % 2; });
            Effect(() => { _ = parity.Value; effectRuns++; });
            n.Value = 3;
            n.Value = 5;
            Assert.Equal(3, parityRuns);
            Assert.Equal(1, effectRuns);
            n.Value = 6;
            Assert.Equal(2, effectRuns);
            owner.Dispose();
            return 0;
        });
    }

    [Fact]
    public void Memo_is_lazy_and_peek_does_not_subscribe()
    {
        Root(owner =>
        {
            var n = Signal(2);
            int runs = 0;
            var sq = Memo(() => { runs++; return n.Value * n.Value; });
            Assert.Equal(0, runs);
            int effectRuns = 0;
            Effect(() => { _ = sq.Peek(); effectRuns++; });
            Assert.Equal(1, runs);
            n.Value = 3;
            Assert.Equal(1, effectRuns);    // peeked, not subscribed
            Assert.Equal(9, sq.Value);      // stale memo recomputes on read
            Assert.Equal(2, runs);
            owner.Dispose();
            return 0;
        });
    }

    [Fact]
    public void Dependencies_follow_what_the_last_run_read()
    {
        Root(owner =>
        {
            var useX = Signal(true);
            var x = Signal(0);
            var y = Signal(0);
            int runs = 0;
            Effect(() => { runs++; _ = useX.Value ? x.Value : y.Value; });
            x.Value = 1;
            Assert.Equal(2, runs);
            useX.Value = false;
            Assert.Equal(3, runs);
            x.Value = 2;                    // no longer read
            Assert.Equal(3, runs);
            y.Value = 1;
            Assert.Equal(4, runs);
            owner.Dispose();
            return 0;
        });
    }

    [Fact]
    public void Rerun_disposes_what_the_previous_run_created_and_runs_its_cleanups()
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
            for (int i = 1; i <= 50; i++) outer.Value = i;
            Assert.Equal(50, cleanups);
            innerRuns = 0;
            inner.Value = 1;
            Assert.Equal(1, innerRuns);     // only the current inner effect exists
            owner.Dispose();
            Assert.Equal(51, cleanups);
            return 0;
        });
        Assert.Equal(baseline, LiveCounts);
    }

    [Fact]
    public void Batch_runs_each_effect_once()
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
                Assert.Equal(1, runs);
            }
            Assert.Equal(2, runs);
            owner.Dispose();
            return 0;
        });
    }

    [Fact]
    public void Selector_reruns_only_the_old_and_new_key()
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
            Assert.Equal(2, runs.Sum());
            Assert.Equal(1, runs[3]);
            Assert.Equal(1, runs[7]);
            owner.Dispose();
            return 0;
        });
    }

    [Fact]
    public void Set_selector_reruns_only_the_keys_that_came_or_went()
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
            Assert.True(held[3] && held[5] && !held[7]);
            Array.Clear(runs);
            pressed.Value = System.Collections.Immutable.ImmutableArray.Create(5, 7);   // 3 leaves, 7 comes, 5 stays
            Assert.Equal(2, runs.Sum());
            Assert.Equal(1, runs[3]);
            Assert.Equal(1, runs[7]);
            Assert.True(!held[3] && held[5] && held[7]);
            Array.Clear(runs);
            pressed.Value = System.Collections.Immutable.ImmutableArray<int>.Empty;
            Assert.Equal(2, runs.Sum());
            Assert.False(held[5] || held[7]);
            owner.Dispose();
            return 0;
        });
    }

    [Fact]
    public void Disposed_handles_are_detected_after_their_slot_is_reused()
    {
        Root(owner =>
        {
            var s = Signal(0);
            int aRuns = 0, bRuns = 0;
            var a = Effect(() => { _ = s.Value; aRuns++; });
            a.Dispose();
            Assert.True(a.IsDisposed);
            var b = Effect(() => { _ = s.Value; bRuns++; });   // likely reuses a's slot
            a.Dispose();                                        // stale handle: must not touch b
            Assert.False(b.IsDisposed);
            s.Value = 1;
            Assert.Equal(1, aRuns);
            Assert.Equal(2, bRuns);

            var m = Memo(() => s.Value);
            m.Dispose();
            Assert.Throws<ObjectDisposedException>(() => m.Value);
            owner.Dispose();
            return 0;
        });
    }

    [Fact]
    public void Disposing_a_memo_that_is_still_read_detaches_its_readers()
    {
        Root(owner =>
        {
            var s = Signal(1);
            var m = Memo(() => s.Value * 10);
            int runs = 0;
            Effect(() => { if (!m.IsDisposed) _ = m.Value; runs++; });
            m.Dispose();
            s.Value = 2;                    // nothing depends on s any more
            Assert.Equal(1, runs);
            owner.Dispose();
            return 0;
        });
    }

    [Fact]
    public void A_throwing_effect_leaves_the_graph_usable()
    {
        var baseline = LiveCounts;
        Root(owner =>
        {
            var s = Signal(0);
            int runs = 0;
            Effect(() =>
            {
                runs++;
                if (s.Value == 1) throw new InvalidOperationException("boom");
            });
            Assert.Throws<InvalidOperationException>(() => s.Value = 1);
            s.Value = 2;
            Assert.Equal(3, runs);
            owner.Dispose();
            return 0;
        });
        Assert.Equal(baseline, LiveCounts);
    }

    [Fact]
    public void Signals_leave_the_graph_with_their_last_observer()
    {
        var baseline = LiveCounts;
        var signals = Enumerable.Range(0, 100).Select(i => Signal(i)).ToArray();
        var owner = Root(o =>
        {
            foreach (var s in signals) Effect(() => _ = s.Value);
            return o;
        });
        Assert.Equal(baseline.Nodes + 1 + 100 + 100, LiveCounts.Nodes);   // root + effects + observed signals
        Assert.Equal(baseline.Links + 100, LiveCounts.Links);
        owner.Dispose();
        Assert.Equal(baseline, LiveCounts);
    }

    [Fact]
    public void OnCleanup_outside_an_owner_throws()
    {
        Assert.Throws<InvalidOperationException>(() => OnCleanup(() => { }));
    }
}
