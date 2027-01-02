using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary><see cref="UI.Watch{T}(Signal{T}, Action{T})"/>: an effect that follows its source and nothing its action reads.</summary>
public class WatchTests
{
    static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);

    [Fact]
    public void Watching_runs_the_action_at_once_and_at_each_change_of_the_source_alone() => TestWindow.Run(() =>
    {
        var source = Signal(1);
        var other = Signal(10);
        var doubled = Memo(() => other.Value * 2);
        var seen = new List<string>();
        Watch(source, v => seen.Add($"signal {v} {other.Value} {doubled.Value}"));
        Watch(() => source.Value % 2 == 0, even => seen.Add($"function {even} {other.Value} {doubled.Value}"));
        seen.Should().Equal("signal 1 10 20", "function False 10 20");

        seen.Clear();
        other.Value = 11;
        seen.Should().BeEmpty("only the source is followed");

        source.Value = 2;
        seen.Should().Equal("signal 2 11 22", "function True 11 22");
        Graph.Current.Validate();
    });

    [Fact]
    public void An_equal_value_runs_a_functions_action_again_and_a_memo_keeps_it_from_running() => TestWindow.Run(() =>
    {
        var query = Signal("tree");
        var words = Memo(() => query.Value.Trim());
        int signal = 0, function = 0, memo = 0;
        Watch(query, _ => signal++);
        Watch(() => query.Value.Trim(), _ => function++);
        Watch(() => words.Value, _ => memo++);

        query.Value = "tree";
        (signal, function, memo).Should().Be((1, 1, 1), "an equal write tells nobody");
        query.Value = "tree ";
        (signal, function, memo).Should().Be((2, 2, 1));
        query.Value = "trees";
        (signal, function, memo).Should().Be((3, 3, 2));
    });

    [Fact]
    public void A_value_changed_in_place_runs_the_action() => TestWindow.Run(() =>
    {
        var list = Signal(new List<int>());
        var counts = new List<int>();
        Watch(list, l => counts.Add(l.Count));
        list.Mutate(static l => l.Add(1));
        list.Peek().Add(2);
        list.Notify();
        counts.Should().Equal(0, 1, 2);
    });

    [Fact]
    public void Writes_in_a_batch_run_the_action_once_with_the_last_value() => TestWindow.Run(() =>
    {
        var source = Signal(0);
        var seen = new List<int>();
        Watch(source, seen.Add);
        Batch(() =>
        {
            source.Value = 1;
            source.Value = 2;
        });
        seen.Should().Equal(0, 2);
    });

    [Fact]
    public void What_the_action_made_goes_before_it_runs_again_and_with_the_effect() => TestWindow.Run(() =>
    {
        var d = Dispatcher.Current;
        var before = Reactive.LiveCounts;
        var query = Signal("a");
        var beat = Signal(0);
        var log = new List<string>();
        var watch = Watch(query, q =>
        {
            After(50 * Ms, () => log.Add("search " + q));
            Effect(() => log.Add($"beat {beat.Value} {q}"));
            OnCleanup(() => log.Add("gone " + q));
        });
        d.AdvanceTime(30 * Ms);
        query.Value = "ab";
        d.AdvanceTime(30 * Ms);
        log.Should().Equal("beat 0 a", "gone a", "beat 0 ab");

        log.Clear();
        beat.Value = 1;
        log.Should().Equal(["beat 1 ab"], "the effect made for the first value has gone");
        d.AdvanceTime(30 * Ms);
        log.Should().Equal("beat 1 ab", "search ab");

        log.Clear();
        query.Value = "abc";
        watch.Dispose();
        log.Should().Equal("gone ab", "beat 1 abc", "gone abc");
        d.AdvanceTime(100 * Ms);
        query.Value = "abcd";
        log.Count.Should().Be(3);
        d.TimerCount.Should().Be(0);
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void A_task_the_action_started_is_cancelled_by_the_next_value() => TestWindow.Run(() =>
    {
        var chosen = Signal(1);
        var loaded = new List<int>();
        using var w = TestWindow.Deterministic(() =>
        {
            Watch(chosen, c => Spawn(async ctx =>
            {
                await ctx.Delay(40 * Ms);
                loaded.Add(await ctx.Background(() => c * 10));
            }));
            return Div();
        }, seed: 3);
        for (int i = 2; i <= 9; i++)
        {
            w.Advance(20 * Ms);
            chosen.Value = i;
        }

        w.Advance(60 * Ms);
        w.RunAsyncUntilIdle();
        loaded.Should().Equal(90);
    });

    [Fact]
    public void An_action_that_throws_runs_again_at_the_next_change() => TestWindow.Run(() =>
    {
        var source = Signal(0);
        var seen = new List<int>();
        Watch(source, v =>
        {
            if (v == 1)
            {
                throw new FormatException("one");
            }

            seen.Add(v);
        });
        FluentActions.Invoking(() => source.Value = 1).Should().ThrowExactly<FormatException>();
        source.Value = 2;
        seen.Should().Equal(0, 2);
        Graph.Current.Validate();
    });

    [Fact]
    public void A_source_that_throws_runs_no_action_and_is_followed_as_far_as_it_read() => TestWindow.Run(() =>
    {
        var broken = Signal(false);
        var source = Signal(0);
        var seen = new List<int>();
        Watch(() => broken.Value ? throw new FormatException("broken") : source.Value, seen.Add);
        FluentActions.Invoking(() => broken.Value = true).Should().ThrowExactly<FormatException>();
        source.Value = 1;
        seen.Should().Equal([0], "the source threw before it read this");
        broken.Value = false;
        seen.Should().Equal(0, 1);
    });

    [Fact]
    public void What_the_action_or_the_source_throws_goes_to_the_boundary_around_the_call() => TestWindow.Run(() =>
    {
        var source = Signal(0);
        using var w = new TestWindow(() => Div().Children(
            Div().ErrorBoundary(() =>
            {
                Watch(source, v =>
                {
                    if (v == 1)
                    {
                        throw new FormatException("action");
                    }
                });
                return Text("first");
            }, (e, _) => Text("caught " + e.Message)),
            Div().ErrorBoundary(() =>
            {
                Watch(() => source.Value == 1 ? throw new FormatException("source") : 0, static _ => { });
                return Text("second");
            }, (e, _) => Text("caught " + e.Message))));
        source.Value = 1;
        w.Draw();
        w.GetByText("caught action").Should().NotBeNull();
        w.GetByText("caught source").Should().NotBeNull();
    });

    [Fact]
    public void An_action_may_write_its_source_and_dispose_its_effect() => TestWindow.Run(() =>
    {
        var before = Reactive.LiveCounts;
        var source = Signal(0);
        var seen = new List<int>();
        Effect watch = default;
        watch = Watch(source, v =>
        {
            seen.Add(v);
            if (v is > 0 and < 3)
            {
                source.Value = v + 1;
            }
            else if (v == 3)
            {
                watch.Dispose();
            }
        });
        source.Value = 1;
        seen.Should().Equal(0, 1, 2, 3);
        source.Value = 9;
        seen.Count.Should().Be(4);
        Reactive.LiveCounts.Should().Be(before);
        Graph.Current.Validate();
    });

    [Fact]
    public void Watching_takes_the_graph_records_of_the_effect_it_stands_for() => TestWindow.Run(() =>
    {
        var source = Signal(0);
        static (int, int, int) Made(Func<Effect> make)
        {
            var before = Reactive.LiveCounts;
            var effect = make();
            var with = Reactive.LiveCounts;
            effect.Dispose();
            Reactive.LiveCounts.Should().Be(before);
            return (with.Nodes - before.Nodes, with.Links - before.Links, with.Cleanups - before.Cleanups);
        }

        var written = Made(() => Effect(() =>
        {
            int v = source.Value;
            Untrack(() => GC.KeepAlive(v));
        }));
        Made(() => Watch(source, static _ => { })).Should().Be(written);
        Made(() => Watch(() => source.Value, static _ => { })).Should().Be(written);
    });

    [Fact]
    public void Nothing_to_watch_or_to_do_is_refused() => TestWindow.Run(() =>
    {
        FluentActions.Invoking(() => Watch((Signal<int>)null!, static _ => { })).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Watch((Func<int>)null!, static _ => { })).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Watch(Signal(0), null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Watch(static () => 0, null!)).Should().Throw<ArgumentNullException>();
    });

    /// <summary>Random sources, writes, batches and throwing actions: watching logs just what an effect that untracks its body does.</summary>
    [Fact]
    public void Watching_does_what_an_effect_that_untracks_its_body_does() => TestWindow.Run(() =>
    {
        int runs = 0;
        foreach (int seed in FuzzSeeds.Each(200))
        {
            var before = Reactive.LiveCounts;
            var watched = Walk(seed, static (source, action) => Watch(source, action));
            Walk(seed, static (source, action) => Effect(() =>
            {
                int v = source();
                Untrack(() => action(v));
            })).Should().Equal(watched, $"seed {seed}");
            Reactive.LiveCounts.Should().Be(before);
            runs += watched.Count;
        }

        if (FuzzSeeds.Only == 0)
        {
            runs.Should().BeGreaterThan(10_000);
        }
    });

    static List<string> Walk(int seed, Action<Func<int>, Action<int>> follow)
    {
        var random = new Random(seed);
        var log = new List<string>();
        var signals = Enumerable.Range(0, 5).Select(static i => Signal(i)).ToArray();
        var owner = Root(o =>
        {
            var sums = Enumerable.Range(0, 3).Select(i => Memo(() => (signals[i].Value + signals[i + 1].Value) / 2)).ToArray();
            for (int i = 0; i < 4; i++)
            {
                int id = i, a = random.Next(5), b = random.Next(3), c = random.Next(5), d = random.Next(3), throws = random.Next(8);
                try
                {
                    follow(() => signals[a].Value % 2 == 0 ? sums[b].Value : signals[c].Value, v =>
                    {
                        log.Add($"{id}: {v} {signals[(a + 1) % 5].Value} {sums[d].Value}");
                        OnCleanup(() => log.Add($"{id}: gone {v}"));
                        if (v == throws)
                        {
                            throw new FormatException($"{id}");
                        }
                    });
                }
                catch (FormatException e) { log.Add("threw " + e.Message); }
            }

            return o;
        });

        for (int step = 0; step < FuzzSeeds.Steps(30); step++)
        {
            try
            {
                Batch(() =>
                {
                    for (int n = random.Next(1, 3); n > 0; n--)
                    {
                        signals[random.Next(5)].Value = random.Next(10);
                    }
                });
            }
            catch (FormatException e) { log.Add("out came " + e.Message); }
            catch (AggregateException e) { log.Add("out came " + string.Join(' ', e.InnerExceptions.Select(static i => i.Message))); }

            Graph.Current.Validate();
        }

        owner.Dispose();
        return log;
    }

    /// <summary>Running again makes nothing, whatever the action reads.</summary>
    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Fact]
        public void Running_again_allocates_nothing() => TestWindow.Run(() =>
        {
            var source = Signal(0);
            var other = Signal(1);
            long sum = 0;
            Action cleanup = () => sum++;
            Watch(source, v => sum += v + other.Value);
            Watch(() => (source.Value, other.Value), v =>
            {
                sum += v.Item1 + other.Value;
                OnCleanup(cleanup);
            });
            Allocation.Steady(i => source.Value = i, warmUp: 2_000, steps: 1_000).Should().Be(0);
            sum.Should().BePositive();
        });
    }
}
