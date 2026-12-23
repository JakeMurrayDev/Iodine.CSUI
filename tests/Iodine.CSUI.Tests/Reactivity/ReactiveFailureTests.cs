using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The reactive graph when something goes wrong: computations that throw, and owners and effects disposed from inside
/// their own cleanups and runs. Each test ends by checking the graph's bookkeeping and that nothing was left behind.
/// </summary>
public class ReactiveFailureTests
{
    static readonly Context<int> Depth = new(-1);

    static void InGraph(Action<(int Nodes, int Links, int Cleanups)> test) => TestWindow.Run(() =>
    {
        var before = Reactive.LiveCounts;
        test(before);
        Graph.Current.Validate();
    });

    [Fact]
    public void Two_bindings_that_fail_in_one_write_both_go_to_their_boundary() => TestWindow.Run(() =>
    {
        var data = Signal<string?>("Xy");
        var w = new TestWindow(() => Div().ErrorBoundary(
            () => Div().Children(Text(() => data.Value!.ToUpperInvariant()), Text(() => data.Value!.ToLowerInvariant())),
            (e, retry) => Text("fallback: " + e.GetType().Name)));
        w.Invoking(_ => data.Value = null).Should().NotThrow();
        w.Draw();
        w.GetByText("fallback: NullReferenceException").Should().NotBeNull();
        w.Dispose();
    });

    [Fact]
    public void A_second_error_stays_with_the_inner_boundary_and_one_from_a_fallback_goes_out() => TestWindow.Run(() =>
    {
        var data = Signal<string?>("Xy");
        var w = new TestWindow(() => Div().ErrorBoundary(
            () => Div().Children(
                Text("outer content"),
                Div().ErrorBoundary(
                    () => Div().Children(Text(() => data.Value!.ToUpperInvariant()), Text(() => data.Value!.ToLowerInvariant())),
                    (e, retry) => Text(() => data.Value is null ? "inner fallback" : throw new InvalidOperationException("fallback failed")))),
            (e, retry) => Text("outer fallback: " + e.Message)));
        data.Value = null;
        w.Draw();
        w.GetByText("outer content").Should().NotBeNull();
        w.GetByText("inner fallback").Should().NotBeNull();
        data.Value = "back";
        w.Draw();
        w.GetByText("outer fallback: fallback failed").Should().NotBeNull();
        w.Dispose();
    });

    [Fact]
    public void A_memo_that_throws_while_its_reader_checks_it_reaches_the_readers_boundary_and_the_reader_follows_after_retry() => TestWindow.Run(() =>
    {
        var s = Signal(1);
        Action? retry = null;
        var w = new TestWindow(() => Div().ErrorBoundary(() =>
        {
            var m = Memo(() => s.Value < 0 ? throw new ArgumentException("negative") : "v" + s.Value);
            return Div().Child(Text(() => m.Value));
        }, (e, r) => { retry = r; return Text("fallback: " + e.Message); }));
        w.Invoking(_ => s.Value = -1).Should().NotThrow();
        w.Draw();
        w.GetByText("fallback: negative").Should().NotBeNull();
        s.Value = 2;
        retry!();
        w.Draw();
        w.GetByText("v2").Should().NotBeNull();
        s.Value = 3;
        w.Draw();
        w.GetByText("v3").Should().NotBeNull();
        w.Dispose();
    });

    [Fact]
    public void An_error_passes_down_a_chain_of_memos_to_the_effect_reading_it_and_the_chain_recovers() => InGraph(before =>
    {
        var s = Signal(1);
        var seen = new List<int>();
        var errors = new List<string>();
        var owner = Root(o =>
        {
            var a = Memo(() => s.Value < 0 ? throw new ArgumentException("negative") : s.Value * 10);
            var b = Memo(() => a.Value + 1);
            Effect(() =>
            {
                try { seen.Add(b.Value); }
                catch (ArgumentException e) { errors.Add(e.Message); }
            });
            return o;
        });
        s.Invoking(x => x.Value = -1).Should().NotThrow();
        s.Value = 1;
        s.Value = 2;
        seen.Should().Equal(11, 11, 21);
        errors.Should().Equal("negative");
        Graph.Current.Validate();
        owner.Dispose();
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void A_memo_that_threw_throws_again_when_read_until_its_sources_change() => InGraph(before =>
    {
        var s = Signal(1);
        var owner = Root(o =>
        {
            var m = Memo(() => s.Value < 0 ? throw new ArgumentException("negative") : s.Value * 10);
            m.Value.Should().Be(10);
            s.Value = -1;
            m.Invoking(x => x.Value).Should().Throw<ArgumentException>().WithMessage("negative");
            m.Invoking(x => x.Peek()).Should().Throw<ArgumentException>().WithMessage("negative");
            s.Value = 2;
            m.Value.Should().Be(20);
            var never = Memo<string>(() => throw new InvalidOperationException("never"));
            never.Invoking(x => x.Value).Should().Throw<InvalidOperationException>();
            never.Invoking(x => x.Value).Should().Throw<InvalidOperationException>();
            return o;
        });
        Graph.Current.Validate();
        owner.Dispose();
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void Disposing_an_owner_again_from_its_own_cleanup_frees_it_once() => InGraph(before =>
    {
        Owner o = default;
        o = Root(owner =>
        {
            OnCleanup(() => o.Dispose());
            return owner;
        });
        o.Dispose();
        Reactive.LiveCounts.Should().Be(before);
        Graph.Current.Validate();
        var ids = new HashSet<int>();
        Root(owner =>
        {
            for (int i = 0; i < 1000; i++)
            {
                ids.Add(Effect(() => { }).Id);
            }

            owner.Dispose();
            return 0;
        });
        ids.Should().HaveCount(1000);
    });

    [Fact]
    public void An_effect_whose_cleanup_disposes_it_stops_running() => InGraph(before =>
    {
        var s = Signal(0);
        int runs = 0;
        Effect e = default;
        var owner = Root(o =>
        {
            e = Effect(() =>
            {
                _ = s.Value;
                runs++;
                OnCleanup(() => e.Dispose());
            });
            return o;
        });
        s.Value = 1;
        s.Value = 2;
        runs.Should().Be(1);
        e.IsDisposed.Should().BeTrue();
        Graph.Current.Validate();
        owner.Dispose();
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void An_effect_that_disposes_itself_can_still_read_make_things_and_read_context_and_leaves_nothing_behind() => InGraph(before =>
    {
        var s = Signal(0);
        var t = Signal(0);
        int innerRuns = 0, depth = 0;
        Effect e = default;
        var owner = Root(o =>
        {
            e = Effect(() =>
            {
                if (s.Value != 1)
                {
                    return;
                }

                e.Dispose();
                _ = t.Value;
                Effect(() => { _ = t.Value; innerRuns++; });
                var m = Memo(() => t.Value + 1);
                _ = m.Value;
                depth = Depth.Value;
            });
            return o;
        });
        s.Value = 1;
        t.Value = 1;
        s.Value = 2;
        innerRuns.Should().Be(1);
        depth.Should().Be(-1);
        e.IsDisposed.Should().BeTrue();
        Graph.Current.Validate();
        owner.Dispose();
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void An_effect_that_disposes_its_owner_finishes_its_run_and_leaves_nothing_behind() => InGraph(before =>
    {
        var s = Signal(0);
        var t = Signal(0);
        int innerRuns = 0;
        Owner outer = default;
        outer = Root(o =>
        {
            Effect(() =>
            {
                if (s.Value == 1)
                {
                    outer.Dispose();
                    _ = t.Value;
                    Effect(() => { _ = t.Value; innerRuns++; });
                }
            });
            return o;
        });
        s.Value = 1;
        t.Value = 1;
        innerRuns.Should().Be(1);
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void A_binding_that_closes_its_window_finishes_its_run_and_leaves_nothing_behind() => TestWindow.Run(() =>
    {
        var before = Reactive.LiveCounts;
        var close = Signal(false);
        var t = Signal(0);
        TestWindow w = null!;
        w = new TestWindow(() => Div().Child(Text(() =>
        {
            if (close.Value)
            {
                w.Window.Dispose();
                _ = t.Value;
                Effect(() => _ = t.Value);
            }

            return "open";
        })));
        close.Value = true;
        t.Value = 1;
        Graph.Current.Validate();
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void An_effect_that_throws_with_no_boundary_does_not_stop_the_others_in_its_flush() => InGraph(before =>
    {
        var a = Signal(0);
        int bRuns = 0;
        var owner = Root(o =>
        {
            Effect(() =>
            {
                if (a.Value == 1)
                {
                    throw new InvalidOperationException("one");
                }
            });
            Effect(() => { _ = a.Value; bRuns++; });
            return o;
        });
        a.Invoking(x => x.Value = 1).Should().Throw<InvalidOperationException>().WithMessage("one");
        bRuns.Should().Be(2);
        Graph.Current.Validate();
        a.Value = 2;
        a.Value = 3;
        bRuns.Should().Be(4);
        owner.Dispose();
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void Effects_that_throw_in_one_flush_come_out_together_after_the_rest_ran() => InGraph(before =>
    {
        var a = Signal(0);
        int lastRuns = 0;
        var owner = Root(o =>
        {
            Effect(() => { if (a.Value == 1) { throw new InvalidOperationException("one"); } });
            Effect(() => { if (a.Value == 1) { throw new ArgumentException("two"); } });
            Effect(() => { _ = a.Value; lastRuns++; });
            return o;
        });
        a.Invoking(x => x.Value = 1).Should().Throw<AggregateException>()
            .Which.InnerExceptions.Select(e => e.Message).Should().Equal("one", "two");
        lastRuns.Should().Be(2);
        Graph.Current.Validate();
        owner.Dispose();
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void A_cleanup_that_throws_lets_the_rest_of_the_teardown_run_then_throws() => InGraph(before =>
    {
        var s = Signal(0);
        int older = 0, newer = 0, runs = 0;
        var owner = Root(o =>
        {
            OnCleanup(() => older++);
            Effect(() => { _ = s.Value; runs++; });
            Effect(() => OnCleanup(() => throw new InvalidOperationException("cleanup")));
            OnCleanup(() => newer++);
            return o;
        });
        var dispose = () => owner.Dispose();
        dispose.Should().Throw<InvalidOperationException>().WithMessage("cleanup");
        owner.IsDisposed.Should().BeTrue();
        (older, newer).Should().Be((1, 1));
        s.Value = 1;
        runs.Should().Be(1);
        dispose.Should().NotThrow();
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void Cleanups_that_throw_come_out_together_once_the_whole_teardown_ran() => InGraph(before =>
    {
        int ran = 0;
        var owner = Root(o =>
        {
            OnCleanup(() => { ran++; throw new InvalidOperationException("one"); });
            Effect(() => OnCleanup(() => { ran++; throw new ArgumentException("two"); }));
            OnCleanup(() => ran++);
            return o;
        });
        var dispose = () => owner.Dispose();
        dispose.Should().Throw<AggregateException>().Which.InnerExceptions.Select(e => e.Message).Should().BeEquivalentTo("one", "two");
        ran.Should().Be(3);
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void A_cleanup_that_throws_before_its_effect_runs_again_comes_out_of_the_write_and_the_effect_runs_on_the_next() => InGraph(before =>
    {
        var s = Signal(0);
        int runs = 0;
        var owner = Root(o =>
        {
            Effect(() =>
            {
                int v = s.Value;
                runs++;
                OnCleanup(() =>
                {
                    if (v == 0)
                    {
                        throw new InvalidOperationException("old run");
                    }
                });
            });
            return o;
        });
        var write = () => s.Value = 1;
        write.Should().Throw<InvalidOperationException>().WithMessage("old run");
        runs.Should().Be(1);
        Graph.Current.Validate();
        s.Value = 2;
        runs.Should().Be(2);
        owner.Dispose();
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void An_effect_that_writes_what_it_read_runs_again_after_its_run_not_inside_it() => InGraph(before =>
    {
        var s = Signal(0);
        int depth = 0, deepest = 0, runs = 0, seen = -1;
        var owner = Root(o =>
        {
            Effect(() =>
            {
                depth++;
                deepest = Math.Max(deepest, depth);
                runs++;
                int v = s.Value;
                Effect(() => { });
                if (v < 1)
                {
                    s.Value = v + 1;
                }

                seen = v;
                depth--;
            });
            return o;
        });
        (deepest, runs, s.Peek(), seen).Should().Be((1, 2, 1, 1));
        runs = 0;
        s.Value = -5;
        (runs, s.Peek(), seen, deepest).Should().Be((7, 1, 1, 1));
        owner.Dispose();
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void Effects_that_change_what_they_read_every_time_are_stopped_with_an_error() => InGraph(before =>
    {
        var s = Signal(0);
        var build = () => Root(o =>
        {
            Effect(() => s.Value = s.Value + 1);
            return o;
        });
        build.Should().Throw<InvalidOperationException>().WithMessage("Iodine: effects went on changing what they read*");
        s.Peek().Should().BeGreaterThan(Graph.MaxRounds);
        Reactive.LiveCounts.Should().Be(before);

        var on = Signal(false);
        int runs = 0;
        var owner = Root(o =>
        {
            Effect(() =>
            {
                runs++;
                if (on.Value)
                {
                    s.Value = s.Value + 1;
                }
            });
            return o;
        });
        var write = () => on.Value = true;
        write.Should().Throw<InvalidOperationException>().WithMessage("Iodine: effects went on changing what they read*");
        Graph.Current.Validate();
        runs = 0;
        on.Value = false;
        runs.Should().Be(1);
        owner.Dispose();
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void A_root_function_that_throws_leaves_nothing_behind() => InGraph(before =>
    {
        var s = Signal(0);
        int runs = 0;
        var build = () => Root<int>(o =>
        {
            Effect(() => { _ = s.Value; runs++; });
            throw new InvalidOperationException("root");
        });
        build.Should().Throw<InvalidOperationException>().WithMessage("root");
        s.Value = 1;
        runs.Should().Be(1);
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void Code_run_for_an_owner_that_is_gone_does_not_run() => InGraph(before =>
    {
        var owner = Root(o => o);
        owner.Dispose();
        int ran = 0;
        Graph.Current.RunAs(owner, static (Action a) => a(), () => ran++);
        ran.Should().Be(0);
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void A_signal_written_on_another_thread_queues_the_write_and_applies_it_on_the_UI_thread() => InGraph(before =>
    {
        var s = Signal(0);
        var list = Signal(new List<int>());
        int seen = -1, listCount = -1, notifications = 0;
        var owner = Root(o =>
        {
            Effect(() => { seen = s.Value; notifications++; });
            Effect(() => listCount = list.Value.Count);
            return o;
        });
        OnFreshThread(() => s.Value = 42).Should().BeNull();
        OnFreshThread(() => s.Update(static n => n + 8)).Should().BeNull();
        OnFreshThread(() => list.Mutate(static xs => xs.Add(7))).Should().BeNull();
        OnFreshThread(() => s.Notify()).Should().BeNull();
        (s.Peek(), seen).Should().Be((0, 0), "writes wait until the owning UI thread drains its queue");

        Dispatcher.Current.RunDue();
        (s.Peek(), seen, listCount).Should().Be((50, 50, 1));
        notifications.Should().Be(2, "writes drained in one batch flush observers once");

        s.Value = 1;
        seen.Should().Be(1);
        owner.Dispose();
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void A_signal_read_outside_computations_on_another_thread_gives_its_value_and_makes_no_graph_there() => InGraph(before =>
    {
        var s = Signal(5);
        var owner = Root(o =>
        {
            Effect(() => _ = s.Value);
            return o;
        });
        (int Value, bool NoGraph) read = default;
        OnFreshThread(() => read = (s.Value, Graph.Existing is null)).Should().BeNull();
        read.Should().Be((5, true));
        owner.Dispose();
    });

    [Fact]
    public void A_signal_no_computation_has_read_can_be_written_on_any_thread() => InGraph(before =>
    {
        var s = Signal(0);
        OnFreshThread(() => s.Value = 3).Should().BeNull();
        int seen = -1;
        var owner = Root(o =>
        {
            Effect(() => seen = s.Value);
            return o;
        });
        seen.Should().Be(3);
        owner.Dispose();
    });

    [Fact]
    public void A_signal_one_UI_thread_reads_cannot_be_used_by_another_threads_UI()
    {
        Signal<int> a = null!;
        TestWindow.Run(() =>
        {
            a = Signal(0);
            Root(o =>
            {
                Effect(() => _ = a.Value);
                return 0;
            });
        });
        TestWindow.Run(() =>
        {
            var before = Reactive.LiveCounts;
            var b = Signal(0);
            int runs = 0;
            var owner = Root(o =>
            {
                Effect(() => { _ = b.Value; runs++; });
                return o;
            });
            var write = () => a.Value = 99;
            write.Should().NotThrow();
            runs.Should().Be(1);
            var read = () => Root(o =>
            {
                Effect(() => _ = a.Value);
                return 0;
            });
            read.Should().Throw<InvalidOperationException>().WithMessage("Iodine: *");
            owner.Dispose();
            Graph.Current.Validate();
            Reactive.LiveCounts.Should().Be(before);
        });
    }

    [Fact]
    public void An_owner_effect_or_memo_used_on_a_thread_with_no_UI_throws() => InGraph(before =>
    {
        Effect effect = default;
        Memo<int> memo = default;
        var owner = Root(o =>
        {
            effect = Effect(() => { });
            memo = Memo(() => 1);
            return o;
        });
        foreach (var use in new Action[] { () => owner.Dispose(), () => effect.Dispose(), () => _ = memo.Value, () => _ = owner.IsDisposed })
        {
            OnFreshThread(use).Should().BeOfType<InvalidOperationException>().Which.Message.Should().StartWith("Iodine: an owner, effect or memo");
        }

        OnFreshThread(() => default(Owner).Dispose()).Should().BeNull();
        owner.IsDisposed.Should().BeFalse();
        owner.Dispose();
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void A_dispatcher_whose_thread_ended_cancels_work_instead_of_keeping_it_for_ever()
    {
        Dispatcher d = null!;
        var thread = new Thread(() => d = Dispatcher.Current);
        thread.Start();
        thread.Join();
        d.InvokeAsync(() => 1).IsCanceled.Should().BeTrue();
    }

    [Fact]
    public void A_dispatcher_that_shuts_down_cancels_calls_still_waiting_and_drops_later_work() => TestWindow.Run(() =>
    {
        var d = Dispatcher.Current;
        Task<int> waiting = null!;
        OnFreshThread(() => waiting = d.InvokeAsync(() => 1)).Should().BeNull();
        waiting.IsCompleted.Should().BeFalse();
        d.Shutdown();
        waiting.IsCanceled.Should().BeTrue();
        int ran = 0;
        d.Post(() => ran++);
        d.RunDue();
        ran.Should().Be(0);
        d.InvokeAsync(() => 2).IsCanceled.Should().BeTrue();
        OnFreshThread(() => d.SynchronizationContext.Send(_ => ran++, null)).Should().BeAssignableTo<OperationCanceledException>();
        ran.Should().Be(0);
    });

    [Fact]
    public void A_load_its_own_task_cancels_is_an_error_not_a_load() => TestWindow.Run(() =>
    {
        Root(o =>
        {
            var r = Resource(static _ => Task.FromCanceled<IReadOnlyList<int>>(new CancellationToken(true)), initial: Array.Empty<int>());
            Dispatcher.Current.RunDue();
            r.State.Should().Be(ResourceState.Errored);
            r.Error.Should().BeOfType<TaskCanceledException>();
            return 0;
        });
    });

    /// <summary>Runs <paramref name="action"/> on a new thread, which has no UI, and returns what it threw, if anything.</summary>
    static Exception? OnFreshThread(Action action)
    {
        Exception? thrown = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception e) { thrown = e; }
        });
        thread.Start();
        thread.Join();
        return thrown;
    }
}
