using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public class AsyncTests
{
    [Fact]
    public void Cross_thread_signal_updates_from_many_threads_preserve_every_update_and_drain_on_frame() => TestWindow.Run(() =>
    {
        var counter = Signal(0);
        int effectRuns = 0;
        using var w = new TestWindow(() =>
        {
            Effect(() => { _ = counter.Value; effectRuns++; });
            return Div().Child(Text(t => t.Append($"Count: {counter.Value}")));
        });

        const int ThreadCount = 8;
        const int WritesPerThread = 500;
        var start = new ManualResetEventSlim(false);
        var threads = new Thread[ThreadCount];
        for (int i = 0; i < ThreadCount; i++)
        {
            threads[i] = new Thread(() =>
            {
                start.Wait();
                for (int k = 0; k < WritesPerThread; k++)
                {
                    counter.Update(static n => n + 1);
                }
            });
            threads[i].Start();
        }

        start.Set();
        foreach (var t in threads)
        {
            t.Join();
        }

        w.Window.IsDirty.Should().BeTrue("queued cross-thread writes mark the window dirty before RunDue");
        w.Draw();
        counter.Peek().Should().Be(ThreadCount * WritesPerThread);
        w.GetByText($"Count: {ThreadCount * WritesPerThread}").Should().NotBeNull();
        effectRuns.Should().Be(2, "all queued writes drained in one batch");
    });

    [Fact]
    public void Spawn_runs_background_work_resumes_on_UI_thread_and_cancels_on_window_close() => TestWindow.Run(() =>
    {
        var status = Signal("idle");
        var started = new ManualResetEventSlim(false);
        var release = new ManualResetEventSlim(false);
        int uiThread = Environment.CurrentManagedThreadId;
        int bgThread = -1, resumedThread = -1;
        TaskHandle? cancelledHandle = null;

        var w = new TestWindow(() => Div().Child(Text(status)));
        var done = w.Window.Spawn(async ctx =>
        {
            string computed = await ctx.Background(ct =>
            {
                bgThread = Environment.CurrentManagedThreadId;
                return "computed-off-thread";
            });
            resumedThread = Environment.CurrentManagedThreadId;
            status.Value = computed;
        });

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!done.IsCompleted && DateTime.UtcNow < deadline)
        {
            Dispatcher.Current.RunDue();
            Thread.Sleep(1);
        }

        done.IsCompleted.Should().BeTrue();
        bgThread.Should().NotBe(uiThread);
        resumedThread.Should().Be(uiThread);
        w.Draw();
        w.GetByText("computed-off-thread").Should().NotBeNull();

        cancelledHandle = w.Window.Spawn(async ctx =>
        {
            await ctx.Background(ct =>
            {
                started.Set();
                release.Wait(ct);
            });
        });

        started.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        w.Dispose();
        cancelledHandle.IsCanceled.Should().BeTrue();
        release.Set();
    });

    [Fact]
    public void Spawn_routes_unhandled_errors_to_the_nearest_error_boundary() => TestWindow.Run(() =>
    {
        var start = Signal(false);
        using var w = new TestWindow(() => Div().ErrorBoundary(
            () => Div().Show(() => start.Value, () =>
            {
                Spawn(async ctx =>
                {
                    await ctx.Yield();
                    throw new InvalidOperationException("boom from spawned task");
                });
                return Text("working");
            }),
            (e, _) => Text("caught: " + e.Message)));
        w.UseDeterministicAsync(7);
        start.Value = true;
        w.RunAsyncUntilIdle();
        w.GetByText("caught: boom from spawned task").Should().NotBeNull();
    });

    [Fact]
    public void Deterministic_scheduler_reproduces_exact_interleaving_for_same_seed_and_explores_orderings()
    {
        static string RunTrace(int seed) => TestWindow.Run(() =>
        {
            var events = new List<string>();
            using var w = new TestWindow(() => Div());
            w.UseDeterministicAsync(seed);

            for (int i = 0; i < 4; i++)
            {
                int id = i;
                w.Window.Spawn(async ctx =>
                {
                    events.Add($"start-{id}");
                    int v = await ctx.Background(() =>
                    {
                        events.Add($"bg-{id}");
                        return id * 10;
                    });
                    await ctx.Yield();
                    events.Add($"end-{id}:{v}");
                });
            }

            w.RunAsyncUntilIdle();
            return string.Join(',', events);
        });

        string first = RunTrace(1337);
        string replay = RunTrace(1337);
        replay.Should().Be(first, "the same seed must replay the exact continuation and background interleaving");

        var distinct = new HashSet<string>();
        for (int seed = 1; seed <= 25; seed++)
        {
            distinct.Add(RunTrace(seed));
        }

        distinct.Count.Should().BeGreaterThan(5, "different seeds should explore distinct out-of-order interleavings");
    }

    [Fact]
    public void Deterministic_out_of_order_resource_completions_never_let_stale_responses_win()
    {
        for (int seed = 1; seed <= 50; seed++)
        {
            TestWindow.Run(() =>
            {
                var query = Signal(1);
                Resource<string> resource = null!;
                using var w = TestWindow.Deterministic(() =>
                {
                    resource = Resource(() => query.Value, (q, ct) =>
                        Task.Factory.StartNew(() => $"result-{q}", ct, TaskCreationOptions.DenyChildAttach, Dispatcher.Current.BackgroundScheduler));
                    return Div().Child(Text(() => resource.Latest ?? "loading"));
                }, seed);

                for (int next = 2; next <= 8; next++)
                {
                    query.Value = next;
                    if ((seed + next) % 2 == 0)
                    {
                        w.StepAsync(1);
                    }
                }

                w.RunAsyncUntilIdle();
                resource.State.Should().Be(ResourceState.Ready);
                resource.Latest.Should().Be("result-8", $"seed {seed} must never let an earlier response overwrite the latest query");
                w.GetByText("result-8").Should().NotBeNull();
            });
        }
    }

    [Fact]
    public void Deterministic_concurrent_background_signal_writes_and_UI_edits_converge_across_seeds()
    {
        for (int seed = 1; seed <= 50; seed++)
        {
            TestWindow.Run(() =>
            {
                var total = Signal(0);
                var logCount = Signal(0);
                using var w = new TestWindow(() => Div().Children(
                    Text(t => t.Append($"Total: {total.Value}")),
                    Text(t => t.Append($"Logs: {logCount.Value}"))));
                w.UseDeterministicAsync(seed);

                const int Workers = 5;
                const int Increments = 4;
                for (int worker = 0; worker < Workers; worker++)
                {
                    w.Window.Spawn(async ctx =>
                    {
                        await ctx.Background(() =>
                        {
                            for (int k = 0; k < Increments; k++)
                            {
                                total.Update(static n => n + 1);
                            }
                        });
                        logCount.Update(static n => n + 1);
                        await ctx.Yield();
                        total.Update(static n => n + 10);
                    });
                }

                var rng = new Random(seed ^ 0x5A5A);
                int safety = 0;
                while (w.AsyncScheduler!.PendingCount > 0)
                {
                    w.StepAsync(1);
                    if (rng.Next(4) == 0)
                    {
                        total.Update(static n => n);
                    }

                    if (++safety > 5_000)
                    {
                        throw new InvalidOperationException($"Iodine: stress loop did not converge for seed {seed}.");
                    }
                }

                w.RunAsyncUntilIdle();
                int expected = Workers * (Increments + 10);
                total.Peek().Should().Be(expected, $"seed {seed}");
                logCount.Peek().Should().Be(Workers, $"seed {seed}");
                w.GetByText($"Total: {expected}").Should().NotBeNull();
            });
        }
    }

    [Fact]
    public void Deterministic_mid_flight_branch_and_window_disposal_cancels_cleanly_with_zero_leaks()
    {
        for (int seed = 1; seed <= 40; seed++)
        {
            TestWindow.Run(() =>
            {
                var before = Reactive.LiveCounts;
                var show = Signal(true);
                var counter = Signal(0);
                var handles = new List<TaskHandle>();

                using (var w = TestWindow.Deterministic(() => Div().Show(() => show.Value, () =>
                {
                    for (int i = 0; i < 3; i++)
                    {
                        handles.Add(Spawn(async ctx =>
                        {
                            await ctx.Background(() => counter.Update(static n => n + 1));
                            await ctx.Delay(TimeSpan.FromMilliseconds(20));
                            counter.Update(static n => n + 100);
                        }));
                    }

                    return Div().Child(Text(t => t.Append($"C: {counter.Value}")));
                }), seed))
                {
                    w.StepAsync(seed % 5);
                    show.Value = false;
                    w.Advance(TimeSpan.FromMilliseconds(50));
                    w.RunAsyncUntilIdle();

                    foreach (var h in handles)
                    {
                        h.IsCanceled.Should().BeTrue($"seed {seed}: branch disposal must cancel spawned tasks");
                    }

                    show.Value = true;
                    w.StepAsync(1);
                }

                Reactive.LiveCounts.Should().Be(before, $"seed {seed}: no leaked graph nodes after mid-flight disposal");
                Graph.Current.Validate();
            });
        }
    }

    [Fact]
    public void Multi_await_spawn_stays_on_UI_thread_across_background_hops_without_custom_scheduler()
    {
        TestWindow.Run(() =>
        {
            int uiThread = Environment.CurrentManagedThreadId;
            var threads = new List<int>();
            bool done = false;

            using var w = new TestWindow(() => Div());
            w.Window.Spawn(async ctx =>
            {
                threads.Add(Environment.CurrentManagedThreadId);
                int a = await ctx.Background(() => 21);
                threads.Add(Environment.CurrentManagedThreadId);
                int b = await ctx.Background(() => a * 2);
                threads.Add(Environment.CurrentManagedThreadId);
                b.Should().Be(42);
                done = true;
            });

            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
            while (!done && DateTime.UtcNow < deadline)
            {
                Dispatcher.Current.RunDue();
                Thread.Sleep(2);
            }

            done.Should().BeTrue();
            threads.Should().Equal(uiThread, uiThread, uiThread);
        });
    }

    [Fact]
    public void A_window_keeps_nothing_of_the_tasks_that_have_finished()
    {
        TestWindow.Run(() =>
        {
            using var w = new TestWindow(() => Div());
            w.UseDeterministicAsync(3);
            int before = Graph.Current.LiveCleanups;
            for (int i = 0; i < 20; i++)
            {
                w.Window.Spawn(static _ => Task.CompletedTask);
                w.Window.Spawn(async ctx => await ctx.Background(static () => 1));
                w.Window.Spawn(async ctx => { await ctx.Yield(); return 2; });
                w.Window.Spawn(async ctx => await ctx.Spawn(async inner => await inner.Yield()).Task);
                w.Window.Spawn(async ctx => { await ctx.Background(static () => { }); throw new OperationCanceledException(ctx.CancellationToken); });
                w.Window.Spawn(async ctx => await ctx.Delay(TimeSpan.FromSeconds(9))).Cancel();
            }

            Graph.Current.LiveCleanups.Should().BeGreaterThan(before, "what is under way goes with the window");
            Graph.Current.Validate();
            w.RunAsyncUntilIdle();
            Graph.Current.LiveCleanups.Should().Be(before);
            Graph.Current.Validate();
        });
    }

    [Fact]
    public void Work_that_outlives_the_task_that_started_it_still_goes_with_the_window()
    {
        TestWindow.Run(() =>
        {
            CancellationToken background = default, child = default;
            using var release = new ManualResetEventSlim();
            using var started = new ManualResetEventSlim();
            Task? work = null;
            var w = new TestWindow(() => Div());
            var first = w.Window.Spawn(ctx =>
            {
                work = ctx.Background(ct =>
                {
                    background = ct;
                    started.Set();
                    release.Wait(ct);
                });
                return Task.CompletedTask;
            });
            var second = w.Window.Spawn(ctx =>
            {
                ctx.Spawn(async inner => { child = inner.CancellationToken; await inner.Delay(TimeSpan.FromMinutes(5)); });
                return Task.CompletedTask;
            });

            first.IsCompleted.Should().BeTrue();
            second.IsCompleted.Should().BeTrue();
            started.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).Should().BeTrue();
            background.IsCancellationRequested.Should().BeFalse();
            child.IsCancellationRequested.Should().BeFalse();
            w.Dispose();
            background.IsCancellationRequested.Should().BeTrue();
            child.IsCancellationRequested.Should().BeTrue();
            FluentActions.Invoking(() => work!.Wait(TimeSpan.FromSeconds(5))).Should().Throw<AggregateException>().WithInnerException<OperationCanceledException>();
        });
    }

    [Fact]
    public void A_task_spawned_by_another_is_cancelled_with_it()
    {
        TestWindow.Run(() =>
        {
            TaskHandle? child = null;
            using var w = new TestWindow(() => Div());
            var parent = w.Window.Spawn(async ctx =>
            {
                child = ctx.Spawn(async inner => await inner.Delay(TimeSpan.FromMinutes(5)));
                await ctx.Delay(TimeSpan.FromMinutes(5));
            });

            parent.Cancel();
            child!.IsCanceled.Should().BeTrue();
        });
    }

    [Fact]
    public void An_owner_keeps_nothing_of_the_timers_that_have_run_or_were_cancelled()
    {
        TestWindow.Run(() =>
        {
            int ticks = 0, frames = 0;
            using var w = new TestWindow(() =>
            {
                Again();
                return Div();

                void Again() => After(TimeSpan.FromMilliseconds(10), () =>
                {
                    ticks++;
                    After(TimeSpan.FromMinutes(1), static () => { }).Cancel();
                    Every(TimeSpan.FromMinutes(1), static () => { }).Cancel();
                    EveryFrame(_ => frames++).Dispose();
                    Again();
                });
            });
            w.Advance(TimeSpan.FromMilliseconds(15));
            ticks.Should().Be(1);
            int before = Graph.Current.LiveCleanups;
            for (int i = 0; i < 20; i++)
            {
                w.Advance(TimeSpan.FromMilliseconds(10));
            }

            ticks.Should().Be(21);
            Graph.Current.LiveCleanups.Should().Be(before);
            Graph.Current.Validate();
        });
    }
}
