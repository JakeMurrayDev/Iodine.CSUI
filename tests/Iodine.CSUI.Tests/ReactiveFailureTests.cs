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
}
