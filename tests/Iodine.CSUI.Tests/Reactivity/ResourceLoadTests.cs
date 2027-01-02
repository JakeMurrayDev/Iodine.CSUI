using System.Diagnostics;

using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Resources whose loads get an <see cref="AsyncContext"/>, and wait for their source to rest.</summary>
public class ResourceLoadTests
{
    static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);
    static readonly TimeSpan Rest = TimeSpan.FromMilliseconds(40);

    [Fact]
    public void Thirty_quick_changes_load_once_on_the_tests_clock() => TestWindow.Run(() =>
    {
        long started = Stopwatch.GetTimestamp();
        var hash = Signal<string?>(null);
        var read = new List<string>();
        Resource<string> commit = null!;
        using var w = TestWindow.Deterministic(() =>
        {
            commit = Resource(() => hash.Value, TimeSpan.FromHours(1), (h, ctx) => ctx.Background(() =>
            {
                read.Add(h);
                return "commit " + h;
            }));
            return Text(() => commit.Loading ? "loading" : commit.Latest ?? "none");
        }, seed: 5);
        commit.State.Should().Be(ResourceState.Unresolved);
        for (int i = 1; i <= 30; i++)
        {
            hash.Value = $"{i}";
            w.Dispatcher.AdvanceTime(TimeSpan.FromMinutes(2));
            w.RunAsyncUntilIdle();
        }

        read.Should().BeEmpty();
        w.GetByText("loading").Should().NotBeNull();
        w.Dispatcher.AdvanceTime(TimeSpan.FromHours(1));
        w.RunAsyncUntilIdle();
        read.Should().Equal("30");
        w.GetByText("commit 30").Should().NotBeNull();
        Stopwatch.GetElapsedTime(started).Should().BeLessThan(TimeSpan.FromMinutes(5), "two hours passed on the test's clock alone");
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_a_load_made_goes_as_it_is_loaded_again(bool fromSource) => TestWindow.Run(() =>
    {
        var id = Signal(1);
        var seen = Signal(0);
        int ticked = 0, ran = 0, loads = 0;
        var gone = new List<int>();
        Resource<int> r = null!;
        var w = TestWindow.Deterministic(() =>
        {
            Task<int> Fetch(AsyncContext ctx)
            {
                int load = ++loads;
                OnCleanup(() => gone.Add(load));
                After(TimeSpan.FromSeconds(1), () => ticked++);
                Effect(() =>
                {
                    _ = seen.Value;
                    ran++;
                });
                return Task.FromResult(load);
            }

            r = fromSource ? Resource(() => id.Value, (_, ctx) => Fetch(ctx)) : Resource(Fetch);
            return Div();
        }, seed: 2);
        for (int i = 0; i < 9; i++)
        {
            r.Refetch();
        }

        (loads, r.Value).Should().Be((10, 10));
        gone.Should().Equal(1, 2, 3, 4, 5, 6, 7, 8, 9);
        ran = 0;
        seen.Value++;
        ran.Should().Be(1, "only what the last load made is there");
        w.Advance(TimeSpan.FromSeconds(2));
        ticked.Should().Be(1);
        if (fromSource)
        {
            id.Value++;
            gone.Should().HaveCount(10);
        }

        w.Dispose();
        gone.Should().Equal(Enumerable.Range(1, loads));
    });

    [Fact]
    public void A_wait_inside_the_load_also_runs_on_the_tests_clock() => TestWindow.Run(() =>
    {
        var id = Signal(0);
        var loaded = new List<int>();
        Resource<int> r = null!;
        using var w = TestWindow.Deterministic(() =>
        {
            r = Resource(() => id.Value, async (i, ctx) =>
            {
                await ctx.Delay(TimeSpan.FromHours(1));
                int n = await ctx.Background(cancel => i * 10);
                loaded.Add(n);
                return n;
            });
            return Div();
        }, seed: 9);
        for (int i = 1; i <= 30; i++)
        {
            id.Value = i;
            w.Dispatcher.AdvanceTime(TimeSpan.FromMinutes(1));
            w.RunAsyncUntilIdle();
        }

        w.Dispatcher.AdvanceTime(TimeSpan.FromHours(1));
        w.RunAsyncUntilIdle();
        loaded.Should().Equal(300);
        (r.State, r.Value).Should().Be((ResourceState.Ready, 300));
    });

    [Fact]
    public void A_change_cancels_the_load_under_way_at_once_and_the_new_one_waits() => TestWindow.Run(() =>
    {
        var d = Dispatcher.Current;
        var id = Signal<int?>(1);
        var loads = new Dictionary<int, (TaskCompletionSource<string> Done, CancellationToken Cancel)>();
        Resource<string> r = null!;
        var owner = Root(o =>
        {
            r = Resource(() => id.Value, Rest, (i, ctx) =>
            {
                loads[i!.Value] = (new(), ctx.CancellationToken);
                return loads[i.Value].Done.Task;
            });
            return o;
        });
        loads.Keys.Should().Equal([1], "the load as the resource is made doesn't wait");
        r.State.Should().Be(ResourceState.Pending);
        loads[1].Done.SetResult("one");
        d.RunDue();
        r.Value.Should().Be("one");

        id.Value = 2;
        d.AdvanceTime(Rest);
        loads.Keys.Should().Equal(1, 2);
        id.Value = 3;
        loads[2].Cancel.IsCancellationRequested.Should().BeTrue();
        (r.State, r.Latest, loads.Count).Should().Be((ResourceState.Refreshing, "one", 2));
        loads[2].Done.SetResult("two");
        d.AdvanceTime(Rest - Ms);
        (r.State, r.Latest, loads.Count).Should().Be((ResourceState.Refreshing, "one", 2), "the overtaken load never lands");
        d.AdvanceTime(Ms);
        loads[3].Done.SetResult("three");
        d.RunDue();
        (r.State, r.Value).Should().Be((ResourceState.Ready, "three"));

        id.Value = 4;
        id.Value = null;
        (r.State, r.Latest).Should().Be((ResourceState.Unresolved, "three"));
        d.TimerCount.Should().Be(0, "there is nothing to wake for");
        d.AdvanceTime(Rest * 2);
        loads.Should().NotContainKey(4);

        id.Value = 5;
        owner.Dispose();
        d.TimerCount.Should().Be(0);
        d.AdvanceTime(Rest * 2);
        loads.Should().NotContainKey(5);
        id.Value = 6;
        d.AdvanceTime(Rest * 2);
        loads.Count.Should().Be(3);
    });

    [Fact]
    public void Loading_again_by_hand_doesnt_wait_and_a_value_set_by_hand_ends_the_wait() => TestWindow.Run(() =>
    {
        var d = Dispatcher.Current;
        var id = Signal(1);
        var loads = new List<int>();
        var r = Root(_ => Resource(() => id.Value, Rest, (i, _) =>
        {
            loads.Add(i);
            return Task.FromResult(i * 10);
        }));
        id.Value = 2;
        r.Refetch();
        loads.Should().Equal([1, 2], "it loads from the newest source");
        (r.State, r.Value).Should().Be((ResourceState.Ready, 20));
        d.TimerCount.Should().Be(0);
        d.AdvanceTime(Rest * 2);
        loads.Should().Equal(1, 2);

        id.Value = 3;
        r.Mutate(7);
        d.AdvanceTime(Rest * 2);
        (r.State, r.Value, loads.Count).Should().Be((ResourceState.Ready, 7, 2));
        r.Refetch();
        r.Value.Should().Be(30);
        id.Value = 4;
        d.AdvanceTime(Rest);
        r.Value.Should().Be(40);
    });

    [Fact]
    public void A_load_tells_its_progress_until_it_is_overtaken() => TestWindow.Run(() =>
    {
        foreach (int seed in FuzzSeeds.Each(40))
        {
            var id = Signal(1);
            var lines = new List<(int Id, int Line)>();
            Resource<int> r = null!;
            using var w = TestWindow.Deterministic(() =>
            {
                r = Resource(() => id.Value, (i, ctx) =>
                {
                    var read = ctx.Progress<int>(n =>
                    {
                        i.Should().Be(id.Peek(), $"seed {seed}: the load was overtaken");
                        lines.Add((i, n));
                    });
                    return ctx.Background(() =>
                    {
                        read.Report(i * 100);
                        read.Report(i * 100 + 1);
                        return i;
                    });
                });
                return Div();
            }, seed);
            for (int i = 2; i < 6; i++)
            {
                w.StepAsync((seed + i) % 4);
                id.Value = i;
            }

            w.RunAsyncUntilIdle();
            lines[^1].Should().Be((5, 501));
            r.Value.Should().Be(5);
        }
    });

    [Fact]
    public void What_a_load_makes_goes_before_the_next_and_sees_the_context_around_the_resource() => TestWindow.Run(() =>
    {
        var d = Dispatcher.Current;
        var id = Signal(1);
        var unfollowed = Signal(0);
        var log = new List<string>();
        var before = Reactive.LiveCounts;
        Resource<int> r = null!;
        var owner = Root(o =>
        {
            r = Resource(() => id.Value, Rest, (i, ctx) =>
            {
                log.Add($"load {i} {unfollowed.Value}");
                OnCleanup(() => log.Add($"gone {i}"));
                After(100 * Ms, () => log.Add($"late {i}"));
                return Task.FromResult(i);
            });
            return o;
        });
        unfollowed.Value = 1;
        id.Value = 2;
        d.AdvanceTime(Rest);
        unfollowed.Value = 2;
        d.AdvanceTime(200 * Ms);
        log.Should().Equal("load 1 0", "gone 1", "load 2 1", "late 2");
        owner.Dispose();
        log[^1].Should().Be("gone 2");
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void A_load_that_throws_is_an_error_whether_it_waited_or_not() => TestWindow.Run(() =>
    {
        var d = Dispatcher.Current;
        var id = Signal(1);
        var r = Root(_ => Resource<int, int>(() => id.Value, Rest, (i, _) => throw new FormatException($"{i}")));
        r.Error.Should().BeOfType<FormatException>().Which.Message.Should().Be("1");
        id.Value = 2;
        r.State.Should().Be(ResourceState.Pending);
        r.Error.Should().BeNull();
        d.AdvanceTime(Rest);
        r.Error.Should().BeOfType<FormatException>().Which.Message.Should().Be("2");
        var once = Root(_ => Resource<int>((AsyncContext _) => throw new FormatException("once")));
        once.State.Should().Be(ResourceState.Errored);
    });

    [Fact]
    public void A_boundary_waits_out_the_delay_of_the_first_load() => TestWindow.Run(() =>
    {
        var id = Signal<int?>(null);
        using var w = new TestWindow(() =>
        {
            var r = Resource(() => id.Value, Rest, static (i, _) => Task.FromResult($"value {i}"));
            return Div().Suspense(() => Text(() => r.Value ?? "nothing yet"), () => Text("wait"));
        });
        w.GetByText("nothing yet").Should().NotBeNull();
        id.Value = 1;
        w.Draw();
        w.GetByText("wait").Should().NotBeNull();
        w.Advance(Rest * 2);
        w.GetByText("value 1").Should().NotBeNull();
    });

    [Fact]
    public void A_load_with_no_source_has_a_context_and_loads_again() => TestWindow.Run(() =>
    {
        int loads = 0;
        Resource<int> r = null!;
        using var w = TestWindow.Deterministic(() =>
        {
            r = Resource(async ctx =>
            {
                await ctx.Delay(Rest);
                return await ctx.Background(() => ++loads);
            });
            return Div();
        }, seed: 2);
        w.Advance(Rest * 2);
        w.RunAsyncUntilIdle();
        r.Value.Should().Be(1);
        r.Refetch();
        w.Advance(Rest * 2);
        w.RunAsyncUntilIdle();
        r.Value.Should().Be(2);
    });

    [Fact]
    public void A_load_goes_on_on_the_UI_thread_after_each_await_with_no_window_open() => TestWindow.Run(() =>
    {
        var d = Dispatcher.Current;
        int ui = Environment.CurrentManagedThreadId;
        var threads = new List<int>();
        var before = SynchronizationContext.Current;
        var id = Signal(1);
        async Task<int> Load(AsyncContext ctx)
        {
            int background = await ctx.Background(static () => Environment.CurrentManagedThreadId);
            threads.Add(Environment.CurrentManagedThreadId);
            background.Should().NotBe(ui);
            return threads.Count;
        }

        var (once, followed) = Root(_ => (Resource(ctx => Load(ctx)), Resource(() => id.Value, (_, ctx) => Load(ctx))));
        SynchronizationContext.Current.Should().BeSameAs(before);
        var waited = Stopwatch.StartNew();
        while ((once.Loading || followed.Loading) && waited.Elapsed < TimeSpan.FromSeconds(60))
        {
            d.RunDue();
            Thread.Yield();
        }

        threads.Should().Equal(ui, ui);
    });

    [Fact]
    public void A_resource_made_outside_every_owner_loads_waits_and_loads_again() => TestWindow.Run(() =>
    {
        var id = Signal(1);
        var told = new List<int>();
        using var w = TestWindow.Deterministic(static () => Div(), seed: 4);
        var followed = Resource(() => id.Value, Rest, async (i, ctx) =>
        {
            var progress = ctx.Progress<int>(told.Add);
            await ctx.Delay(Ms);
            return await ctx.Background(() =>
            {
                progress.Report(i);
                return i * 10;
            });
        });
        var once = Resource(ctx => ctx.Background(static () => "once"));
        w.Advance(Rest);
        w.RunAsyncUntilIdle();
        (followed.Value, once.Value).Should().Be((10, "once"));
        id.Value = 2;
        once.Refetch();
        w.Advance(Rest * 2);
        w.RunAsyncUntilIdle();
        (followed.Value, once.Value).Should().Be((20, "once"));
        told.Should().Equal(1, 2);
    });

    /// <summary>A lambda that could be given either is given the token, as before there was a context to give.</summary>
    [Fact]
    public void A_load_that_says_nothing_of_what_it_is_given_is_given_the_token() => TestWindow.Run(() =>
    {
        static Task<string> Given<T>(T _) => Task.FromResult(typeof(T).Name);
        static Task<string> Load(int i, CancellationToken cancel) => Given(cancel);
        var id = Signal(1);
        Root(_ => Resource(() => id.Value, (_, given) => Given(given))).Value.Should().Be(nameof(CancellationToken));
        Root(_ => Resource(() => id.Value, (_, given) => Given(given), "first")).Value.Should().Be(nameof(CancellationToken));
        Root(_ => Resource(() => id.Value, async (_, given) => await Given(given), initial: "first")).Value.Should().Be(nameof(CancellationToken));
        Root(_ => Resource(() => id.Value, Load)).Value.Should().Be(nameof(CancellationToken));
        Root(_ => Resource(() => id.Value, (i, cancel) => Load(i, cancel))).Value.Should().Be(nameof(CancellationToken));
        Root(_ => Resource(given => Given(given))).Value.Should().Be(nameof(CancellationToken));
        Root(_ => Resource(given => Given(given), "first")).Value.Should().Be(nameof(CancellationToken));
        Root(_ => Resource(() => id.Value, TimeSpan.Zero, (_, given) => Given(given))).Value.Should().Be(nameof(AsyncContext));
        Root(_ => Resource(() => id.Value, (_, ctx) => ctx.Delay(TimeSpan.Zero).IsCompleted ? Given(ctx) : Given(ctx))).Value.Should().Be(nameof(AsyncContext));
    });

    /// <summary>Random changes, waits, reloads and values set by hand: only a source that rested is loaded, and the newest one lands.</summary>
    [Fact]
    public void The_newest_source_lands_whatever_happens_on_the_way() => TestWindow.Run(() =>
    {
        int waits = 0, loads = 0;
        foreach (int seed in FuzzSeeds.Each(150))
        {
            var random = new Random(seed);
            var id = Signal<int?>(null);
            var shows = Signal(true);
            long changed = 0;
            bool byHand = false;
            Resource<int> r = null!;
            using var w = TestWindow.Deterministic(() => Div().Show(() => shows.Value, () =>
            {
                r = Resource(() => id.Value, Rest, async (i, ctx) =>
                {
                    shows.Peek().Should().BeTrue();
                    i.Should().Be(id.Peek());
                    (byHand || Dispatcher.Current.Now - changed >= Dispatcher.Ticks(Rest)).Should().BeTrue($"seed {seed}: the source hadn't rested");
                    loads++;
                    await ctx.Delay(random.Next(3) * 10 * Ms);
                    return await ctx.Background(() => i!.Value * 10);
                });
                return Div();
            }), seed);
            for (int step = 1; step < 40; step++)
            {
                switch (random.Next(8))
                {
                    case < 4:
                        id.Value = step;
                        changed = Dispatcher.Current.Now;
                        waits++;
                        break;
                    case 4 when id.Peek() is not null:
                        id.Value = null;
                        r.State.Should().Be(ResourceState.Unresolved);
                        break;
                    case 5:
                        byHand = true;
                        r.Refetch();
                        byHand = false;
                        break;
                    case 6:
                        r.Mutate(-1);
                        r.Value.Should().Be(-1);
                        break;
                    default:
                        w.Dispatcher.AdvanceTime(random.Next(60) * Ms);
                        break;
                }

                w.StepAsync(random.Next(3));
            }

            if (seed % 3 == 0)
            {
                id.Value = 100;
                shows.Value = false;
                w.Dispatcher.AdvanceTime(Rest * 3);
                w.RunAsyncUntilIdle();
                r.Latest.Should().NotBe(1_000);
                continue;
            }

            id.Value = 100;
            changed = Dispatcher.Current.Now;
            for (int i = 0; i < 4; i++)
            {
                w.Dispatcher.AdvanceTime(Rest);
                w.RunAsyncUntilIdle();
            }

            (r.State, r.Value).Should().Be((ResourceState.Ready, 1_000), $"seed {seed}");
        }

        loads.Should().BeLessThan(waits);
    });

    /// <summary>A change overtaken while it waits makes nothing.</summary>
    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Fact]
        public void A_change_overtaken_while_it_waits_allocates_nothing() => TestWindow.Run(() =>
        {
            var d = Dispatcher.Current;
            var id = Signal(0);
            int loads = 0;
            var r = Root(_ => Resource(() => id.Value, Rest, (i, _) => Task.FromResult(++loads)));
            Allocation.Steady(i =>
            {
                id.Value = i + 1;
                d.AdvanceTime(Ms);
            }, warmUp: 2_000, steps: 1_000).Should().Be(0);
            loads.Should().Be(1);
            d.AdvanceTime(Rest);
            r.Value.Should().Be(2);
        });
    }
}
