using System.Diagnostics;
using System.Runtime.CompilerServices;

using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// What work given to a context's <c>Background</c> reported through the context's <c>Progress</c> is told before the code
/// after its await runs, whenever the work ended, so that code can set the final state.
/// </summary>
public class ProgressOrderTests
{
    static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);

    /// <summary>Runs the UI thread's passes until something is so, with other threads at work.</summary>
    static void Until(Func<bool> done)
    {
        var waited = Stopwatch.StartNew();
        while (!done())
        {
            waited.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(60));
            Dispatcher.Current.RunDue();
            Thread.Yield();
        }
    }

    /// <summary>Gives work the time to end, on a UI thread that runs no pass meanwhile.</summary>
    static void LetEnd(Task work) => SpinWait.SpinUntil(() => work.IsCompleted, 20);

    [Fact]
    public void One_report_as_the_work_starts_is_told_before_the_final_state_is_set() => TestWindow.Run(() =>
    {
        foreach (int seed in FuzzSeeds.Each(100))
        {
            var log = new List<string>();
            var found = new List<int>();
            using var w = TestWindow.Deterministic(() =>
            {
                Spawn(async ctx =>
                {
                    var soFar = ctx.Progress<int>(n => log.Add($"told {n}"));
                    await ctx.Background(() =>
                    {
                        soFar.Report(found.Count);
                        found.AddRange(Enumerable.Range(0, 18));
                    });
                    log.Add($"final {found.Count}");
                });
                return Div();
            }, seed);
            w.RunAsyncUntilIdle();
            log.Should().Equal(["told 0", "final 18"], $"seed {seed}");
        }
    });

    [Fact]
    public void One_report_is_told_before_the_final_state_where_the_work_ended_before_it_was_awaited() => TestWindow.Run(() =>
    {
        for (int round = 0; round < 10; round++)
        {
            var log = new List<string>();
            var found = new List<int>();
            var task = Spawn(async ctx =>
            {
                var soFar = ctx.Progress<int>(n => log.Add($"told {n}"));
                var work = ctx.Background(() =>
                {
                    soFar.Report(found.Count);
                    found.AddRange(Enumerable.Range(0, 18));
                });
                LetEnd(work);
                log.Add("awaits");
                await work;
                log.Add($"final {found.Count}");
            });
            Until(() => task.IsCompleted);
            Dispatcher.Current.RunDue();
            log.Should().Equal("awaits", "told 0", "final 18");
        }
    });

    [Fact]
    public void Work_with_nothing_untold_is_over_without_the_UI_thread() => TestWindow.Run(() =>
    {
        var d = Dispatcher.Current;
        AsyncContext context = null!;
        int told = 0;
        var task = Spawn(ctx =>
        {
            context = ctx;
            return ctx.Delay(TimeSpan.FromDays(1));
        });
        void Over()
        {
            var work = context.Background(static () => 1);
            work.Wait(TimeSpan.FromSeconds(60)).Should().BeTrue();
            d.HasPosted.Should().BeFalse("nothing is asked of the UI thread");
        }

        Over();
        var progress = context.Progress<int>(n => told += n);
        Over();
        progress.Report(1);
        d.RunDue();
        told.Should().Be(1);
        Over();
        task.Dispose();
    });

    [Fact]
    public void A_progress_made_while_the_work_runs_or_by_the_work_itself_counts() => TestWindow.Run(() =>
    {
        foreach (int seed in FuzzSeeds.Each(100))
        {
            var log = new List<string>();
            using var w = TestWindow.Deterministic(() =>
            {
                Spawn(async ctx =>
                {
                    IProgress<int>? late = null;
                    var work = ctx.Background(() =>
                    {
                        late?.Report(1);
                        ctx.Progress<string>(log.Add).Report("inside");
                        return late is not null;
                    });
                    late = ctx.Progress<int>(n => log.Add("late"));
                    await work;
                    log.Add("final");
                });
                return Div();
            }, seed);
            w.RunAsyncUntilIdle();
            log.Should().Equal(["late", "inside", "final"], $"seed {seed}");
        }
    });

    /// <summary>Works of every kind at once, each with progress of its own and one they share, awaited in any order.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Everything_each_of_several_works_reported_is_told_before_the_code_after_it(bool deterministic) => TestWindow.Run(() =>
    {
        int reports = 0;
        foreach (int seed in FuzzSeeds.Each(deterministic ? 200 : 100))
        {
            var random = new Random(seed);
            TaskHandle? task = null;
            int shared = 0;
            Func<Node> app = () =>
            {
                task = Spawn(async ctx =>
                {
                    var all = ctx.Progress<int>(n => shared = n);
                    async Task Work(int count, int kind, int pause)
                    {
                        int[] told = new int[3];
                        var own = Enumerable.Range(0, told.Length).Select(i => ctx.Progress<int>(n => told[i] = n)).ToArray();
                        int[] last = new int[own.Length];
                        void Report(int from, int to)
                        {
                            for (int i = from; i <= to; i++)
                            {
                                int at = i % own.Length;
                                own[at].Report(i);
                                last[at] = i;
                                all.Report(i);
                            }
                        }

                        Task work = kind switch
                        {
                            0 => ctx.Background(() => Report(1, count)),
                            1 => ctx.Background(_ => Report(1, count)),
                            2 => ctx.Background(() =>
                            {
                                Report(1, count);
                                return count;
                            }),
                            3 => ctx.Background(async _ =>
                            {
                                Report(1, count / 2);
                                await ctx.Background(() => Report(count / 2 + 1, count));
                            }),
                            4 => ctx.Background(_ =>
                            {
                                Report(1, count);
                                return Task.FromException(new FormatException("bad"));
                            }),
                            _ => ctx.Background(() =>
                            {
                                Report(1, count);
                                throw new FormatException("bad");
                            }),
                        };
                        for (int i = 0; i < pause; i++)
                        {
                            await ctx.Yield();
                        }

                        bool failed = false;
                        try { await work; }
                        catch (FormatException) { failed = true; }
                        failed.Should().Be(kind >= 4);
                        told.Should().Equal(last, $"seed {seed}, kind {kind}");
                        last.Max().Should().Be(count);
                        Interlocked.Add(ref reports, count);
                    }

                    await Task.WhenAll(Enumerable.Range(0, random.Next(1, 5)).Select(_ => Work(random.Next(1, 40), random.Next(6), random.Next(4))));
                    shared.Should().BePositive();
                });
                return Div();
            };
            if (deterministic)
            {
                using var w = TestWindow.Deterministic(app, seed);
                w.RunAsyncUntilIdle();
            }
            else
            {
                using var w = new TestWindow(app);
                Until(() => task!.IsCompleted);
            }

            task!.IsCompleted.Should().BeTrue($"seed {seed}");
            task.Task.GetAwaiter().GetResult();
        }

        reports.Should().BePositive();
    });

    [Fact]
    public void Nothing_is_told_where_the_work_is_cancelled_and_its_end_still_comes() => TestWindow.Run(() =>
    {
        foreach (int seed in FuzzSeeds.Each(60))
        {
            var log = new List<string>();
            TaskHandle task = null!;
            using var w = TestWindow.Deterministic(() =>
            {
                task = Spawn(async ctx =>
                {
                    var progress = ctx.Progress<int>(n => log.Add($"told {n}"));
                    try
                    {
                        await ctx.Background(cancel =>
                        {
                            progress.Report(1);
                            task.Cancel();
                            if (seed % 2 == 0)
                            {
                                cancel.ThrowIfCancellationRequested();
                            }
                        });
                        log.Add("over");
                    }
                    catch (OperationCanceledException) { log.Add("cancelled"); }
                });
                return Div();
            }, seed);
            w.RunAsyncUntilIdle();
            log.Should().Equal(seed % 2 == 0 ? "cancelled" : "over");
        }
    });

    /// <summary>Works that report to one progress at the same moment: when each is over, something was told since its report.</summary>
    [Fact]
    public void Works_that_share_a_progress_each_have_their_report_told_or_one_after_it() => TestWindow.Run(() =>
    {
        const int Works = 3;
        long clock = 0, told = 0;
        int rounds = FuzzSeeds.Steps(4_000), late = 0;
        var task = Spawn(async ctx =>
        {
            var shared = ctx.Progress<int>(_ => told = Interlocked.Increment(ref clock));
            for (int round = 0; round < rounds; round++)
            {
                int ready = 0;
                async Task Work()
                {
                    long reported = await ctx.Background(() =>
                    {
                        Interlocked.Increment(ref ready);
                        SpinWait.SpinUntil(() => Volatile.Read(ref ready) == Works, 50);
                        long now = Interlocked.Increment(ref clock);
                        shared.Report(1);
                        return now;
                    });
                    late += told < reported ? 1 : 0;
                }

                await Task.WhenAll(Work(), Work(), Work());
            }
        });
        Until(() => task.IsCompleted);
        task.Task.GetAwaiter().GetResult();
        late.Should().Be(0);
    });

    [Fact]
    public void Cancelled_work_is_over_without_the_UI_thread_whatever_it_reported() => TestWindow.Run(() =>
    {
        AsyncContext context = null!;
        int told = 0;
        var task = Spawn(ctx =>
        {
            context = ctx;
            return ctx.Delay(TimeSpan.FromDays(1));
        });
        var progress = context.Progress<int>(n => told += n);
        var work = context.Background(() =>
        {
            progress.Report(1);
            task.Cancel();
            return 7;
        });
        work.Wait(TimeSpan.FromSeconds(60)).Should().BeTrue();
        Dispatcher.Current.RunDue();
        told.Should().Be(0);
    });

    [Fact]
    public void A_cancel_between_the_works_end_and_its_telling_leaves_it_untold() => TestWindow.Run(() =>
    {
        var log = new List<string>();
        TaskHandle<int> task = null!;
        task = Spawn(async ctx =>
        {
            var progress = ctx.Progress<int>(n => log.Add($"told {n}"));
            var work = ctx.Background(() =>
            {
                progress.Report(1);
                return 7;
            });
            LetEnd(work);
            return await work;
        });
        task.Cancel();
        Until(() => task.IsCompleted);
        task.Task.Result.Should().Be(7, "the work was done");
        log.Should().BeEmpty();
    });

    [Fact]
    public void What_telling_throws_goes_out_of_the_pass_and_the_work_ends_as_it_did() => TestWindow.Run(() =>
    {
        var d = Dispatcher.Current;
        foreach (bool fails in (bool[])[false, true])
        {
            var log = new List<string>();
            var task = Spawn(async ctx =>
            {
                var first = ctx.Progress<int>(static _ => throw new FormatException("first"));
                var second = ctx.Progress<int>(n => log.Add($"told {n}"));
                var third = ctx.Progress<int>(static _ => throw new FormatException("third"));
                var work = ctx.Background(() =>
                {
                    first.Report(1);
                    second.Report(2);
                    third.Report(3);
                    return fails ? throw new InvalidDataException("work") : 7;
                });
                LetEnd(work);
                try { log.Add($"result {await work}"); }
                catch (InvalidDataException e) { log.Add(e.Message); }
            });
            var thrown = FluentActions.Invoking(() => Until(() => task.IsCompleted)).Should().ThrowExactly<AggregateException>().Which;
            thrown.InnerExceptions.Select(static e => e.Message).Should().Equal("first", "third");
            thrown.Message.Should().StartWith("Iodine: more than one progress threw");
            Until(() => task.IsCompleted);
            log.Should().Equal("told 2", fails ? "work" : "result 7");
            d.RunDue();
        }
    });

    /// <summary>Under the test's scheduler the end of the work, not a message before it, is at times what tells.</summary>
    [Fact]
    public void What_telling_throws_with_no_boundary_comes_out_and_the_work_ends_as_it_did_in_whatever_order() => TestWindow.Run(() =>
    {
        foreach (int seed in FuzzSeeds.Each(60))
        {
            var log = new List<string>();
            int came = 0;
            using var w = TestWindow.Deterministic(() =>
            {
                Spawn(async ctx =>
                {
                    var bad = ctx.Progress<int>(static _ => throw new FormatException("told"));
                    var good = ctx.Progress<int>(n => log.Add($"told {n}"));
                    log.Add($"result {await ctx.Background(() =>
                    {
                        bad.Report(1);
                        good.Report(2);
                        return 7;
                    })}");
                });
                return Div();
            }, seed);
            for (bool idle = false; !idle;)
            {
                try
                {
                    w.RunAsyncUntilIdle();
                    idle = true;
                }
                catch (FormatException) { came++; }
            }

            came.Should().Be(1, $"seed {seed}");
            log.Should().Equal(["told 2", "result 7"], $"seed {seed}");
        }
    });

    [Fact]
    public void What_telling_throws_reaches_the_boundary_and_the_work_ends_as_it_did_in_whatever_order() => TestWindow.Run(() =>
    {
        foreach (int seed in FuzzSeeds.Each(60))
        {
            var log = new List<string>();
            using var w = TestWindow.Deterministic(() => Div().ErrorBoundary(() =>
            {
                Spawn(async ctx =>
                {
                    var bad = ctx.Progress<int>(static _ => throw new FormatException("told"));
                    log.Add($"result {await ctx.Background(() =>
                    {
                        bad.Report(1);
                        return 7;
                    })}");
                });
                return Text("working");
            }, (e, _) => Text("caught " + e.Message)), seed);
            w.RunAsyncUntilIdle();
            w.GetByText("caught told").Should().NotBeNull();
            log.Should().Equal(["result 7"], $"seed {seed}");
        }
    });

    [Fact]
    public void Telling_may_dispose_the_owner_and_the_works_error_isnt_lost() => TestWindow.Run(() =>
    {
        foreach (int seed in FuzzSeeds.Each(60))
        {
            var told = new List<int>();
            TaskHandle task = null!;
            using var w = TestWindow.Deterministic(static () => Div(), seed);
            Root(owner => task = Spawn(async ctx =>
            {
                var closes = ctx.Progress<int>(_ => owner.Dispose());
                var after = ctx.Progress<int>(told.Add);
                await ctx.Background(() =>
                {
                    closes.Report(1);
                    after.Report(2);
                    throw new FormatException("work");
                });
            }));
            w.RunAsyncUntilIdle();
            told.Should().BeEmpty();
            task.Task.IsFaulted.Should().BeTrue();
            task.Task.Exception!.InnerException.Should().BeOfType<FormatException>().Which.Message.Should().Be("work");
        }
    });

    [Fact]
    public void Two_tells_in_one_order_as_first_reported() => TestWindow.Run(() =>
    {
        foreach (int seed in FuzzSeeds.Each(60))
        {
            var log = new List<string>();
            using var w = TestWindow.Deterministic(() =>
            {
                Spawn(async ctx =>
                {
                    var made = Enumerable.Range(0, 4).Select(i => ctx.Progress<int>(n => log.Add($"{i}:{n}"))).ToArray();
                    await ctx.Background(() =>
                    {
                        made[2].Report(1);
                        made[0].Report(1);
                        made[3].Report(1);
                        made[2].Report(2);
                        made[1].Report(1);
                    });
                    log.Add("final");
                });
                return Div();
            }, seed);
            w.RunAsyncUntilIdle();
            log.Should().Equal(["2:2", "0:1", "3:1", "1:1", "final"], $"seed {seed}");
        }
    });

    [Fact]
    public void Work_not_given_to_the_contexts_Background_may_be_told_late_but_is_told() => TestWindow.Run(() =>
    {
        var log = new List<string>();
        var task = Spawn(async ctx =>
        {
            var progress = ctx.Progress<int>(n => log.Add($"told {n}"));
            var work = Background(() => progress.Report(1));
            work.Wait(TimeSpan.FromSeconds(60)).Should().BeTrue();
            await work;
            log.Add("final");
        });
        Until(() => task.IsCompleted);
        Dispatcher.Current.RunDue();
        log.Should().Equal("final", "told 1");
    });

    [Fact]
    public void A_resources_load_tells_its_progress_before_it_lands() => TestWindow.Run(() =>
    {
        foreach (int seed in FuzzSeeds.Each(60))
        {
            var log = new List<string>();
            using var w = TestWindow.Deterministic(() =>
            {
                var r = Resource(static () => 1, async (i, ctx) =>
                {
                    var progress = ctx.Progress<int>(n => log.Add($"told {n}"));
                    return await ctx.Background(() =>
                    {
                        progress.Report(0);
                        return i * 10;
                    });
                });
                Effect(() =>
                {
                    if (!r.Loading)
                    {
                        log.Add($"landed {r.Value}");
                    }
                });
                return Div();
            }, seed);
            w.RunAsyncUntilIdle();
            log.Should().Equal(["told 0", "landed 10"], $"seed {seed}");
        }
    });

    [Fact]
    public async Task Work_whose_UI_thread_shut_down_before_it_was_told_ends_all_the_same()
    {
        Task<int> work = null!;
        int told = 0;
        TestWindow.Run(() =>
        {
            Spawn(ctx =>
            {
                var progress = ctx.Progress<int>(n => told = n);
                work = ctx.Background(() =>
                {
                    progress.Report(1);
                    return 7;
                });
                return Task.CompletedTask;
            });
            LetEnd(work);
        });
        (await work.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken)).Should().Be(7);
        told.Should().Be(0);
    }

    [Fact]
    public void A_task_that_makes_a_progress_each_time_round_keeps_none_of_them() => TestWindow.Run(() =>
    {
        var made = new List<WeakReference>();
        bool stop = false;
        var task = Spawn(async ctx =>
        {
            while (!stop)
            {
                await Round(ctx, made);
            }

            await ctx.Delay(TimeSpan.FromDays(1));
        });
        Until(() => made.Count > 200);
        stop = true;
        Until(() => Dispatcher.Current.TimerCount == 1);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        made.Count(static m => m.IsAlive).Should().BeLessThan(5);
        task.Dispose();

        [MethodImpl(MethodImplOptions.NoInlining)]
        static async Task Round(AsyncContext ctx, List<WeakReference> made)
        {
            var progress = ctx.Progress<int>(static _ => { });
            made.Add(new WeakReference(progress));
            await ctx.Background(() => progress.Report(1));
        }
    });
}
