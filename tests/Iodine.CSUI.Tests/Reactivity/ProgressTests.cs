using System.Runtime.CompilerServices;

using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary><see cref="AsyncContext.Progress{T}"/>: work on other threads tells the UI thread the newest value, and nothing once it is cancelled.</summary>
public class ProgressTests
{
    /// <summary>Eight numbers that are always alike, and too many to be written in one step.</summary>
    readonly record struct Wide(long A, long B, long C, long D, long E, long F, long G, long H)
    {
        public static Wide Of(long n) => new(n, n, n, n, n, n, n, n);

        public bool IsWhole => this == Of(A);
    }

    static void OnAnotherThread(Action work)
    {
        var thread = new Thread(() => work());
        thread.Start();
        thread.Join();
    }

    /// <summary>Gives the context of a task that goes on until it is cancelled.</summary>
    static (AsyncContext Context, TaskHandle Task) Working()
    {
        AsyncContext context = null!;
        var task = Spawn(ctx =>
        {
            context = ctx;
            return ctx.Delay(TimeSpan.FromDays(1));
        });
        return (context, task);
    }

    [Fact]
    public void Only_the_newest_value_is_told_once_a_pass_on_the_UI_thread() => TestWindow.Run(() =>
    {
        var d = Dispatcher.Current;
        int ui = Environment.CurrentManagedThreadId;
        var told = new List<int>();
        var (ctx, task) = Working();
        IProgress<int> progress = null!;
        progress = ctx.Progress<int>(n =>
        {
            Environment.CurrentManagedThreadId.Should().Be(ui);
            told.Add(n);
            if (n == 2_000)
            {
                progress.Report(2_001);
            }
        });

        OnAnotherThread(() =>
        {
            for (int i = 1; i <= 1_000; i++)
            {
                progress.Report(i);
            }
        });
        told.Should().BeEmpty();
        d.RunDue().Should().Be(1, "a thousand reports are one message");
        told.Should().Equal(1_000);
        d.HasPosted.Should().BeFalse();

        progress.Report(2_000);
        d.RunDue().Should().Be(1);
        told.Should().Equal([1_000, 2_000], "what is reported while a value is told waits for the next pass");
        d.RunDue().Should().Be(1);
        told.Should().Equal(1_000, 2_000, 2_001);

        progress.Report(2_001);
        d.RunDue();
        told.Should().Equal([1_000, 2_000, 2_001, 2_001], "values aren't compared");
        task.Dispose();
    });

    [Fact]
    public void Nothing_is_told_once_the_work_is_cancelled() => TestWindow.Run(() =>
    {
        var d = Dispatcher.Current;
        var told = new List<int>();
        var (ctx, task) = Working();
        var progress = ctx.Progress<int>(told.Add);
        progress.Report(1);
        task.Cancel();
        d.RunDue();
        told.Should().BeEmpty("the value was on its way, but the work is cancelled");

        OnAnotherThread(() => progress.Report(2));
        d.HasPosted.Should().BeFalse("a report after a cancel doesn't wake the UI thread");
        told.Should().BeEmpty();
    });

    [Fact]
    public void Nothing_is_told_once_the_owner_is_gone_even_where_the_task_was_over_before() => TestWindow.Run(() =>
    {
        var d = Dispatcher.Current;
        var told = new List<int>();
        IProgress<int> progress = null!;
        var owner = Root(o =>
        {
            Spawn(ctx =>
            {
                progress = ctx.Progress<int>(told.Add);
                return Task.CompletedTask;
            });
            return o;
        });
        progress.Report(1);
        d.RunDue();
        told.Should().Equal([1], "what reports can outlive the task");
        progress.Report(2);
        owner.Dispose();
        d.RunDue();
        progress.Report(3);
        d.RunDue();
        told.Should().Equal(1);
    });

    [Fact]
    public void A_value_is_told_inside_the_owner_and_what_it_throws_goes_to_the_boundary() => TestWindow.Run(() =>
    {
        IProgress<int> progress = null!;
        var errors = new List<string>();
        var unfollowed = Signal(0);
        int told = 0, gone = 0;
        using var w = new TestWindow(() => Div().ErrorBoundary(() =>
        {
            Spawn(ctx =>
            {
                progress = ctx.Progress<int>(n =>
                {
                    told += n + unfollowed.Value;
                    if (n == 1)
                    {
                        OnCleanup(() => gone++);
                    }

                    if (n == 3)
                    {
                        throw new FormatException("three");
                    }
                });
                return ctx.Delay(TimeSpan.FromDays(1));
            });
            return Text("working");
        }, (e, _) => Text("caught " + e.Message)));
        progress.Report(1);
        w.Dispatcher.RunDue();
        unfollowed.Value = 1;
        (told, gone).Should().Be((1, 0));
        progress.Report(3);
        w.Dispatcher.RunDue();
        w.Draw();
        w.GetByText("caught three").Should().NotBeNull();
        (told, gone).Should().Be((5, 1));
        progress.Report(5);
        w.Dispatcher.RunDue();
        told.Should().Be(5, "the boundary took the content down, and the task with it");
    });

    [Fact]
    public void Work_goes_on_and_is_told_again_after_an_error_that_no_boundary_took() => TestWindow.Run(() =>
    {
        var d = Dispatcher.Current;
        var told = new List<int>();
        var (ctx, task) = Working();
        var progress = ctx.Progress<int>(n =>
        {
            if (n == 1)
            {
                throw new FormatException("one");
            }

            told.Add(n);
        });
        progress.Report(1);
        FluentActions.Invoking(() => d.RunDue()).Should().ThrowExactly<FormatException>();
        progress.Report(2);
        d.RunDue();
        told.Should().Equal(2);
        task.Dispose();
    });

    /// <summary>Threads that report wide values as fast as they can: each is whole, none goes back, and the last is told.</summary>
    [Fact]
    public void Values_from_many_threads_are_whole_and_in_order_and_the_last_is_told() => TestWindow.Run(() =>
    {
        const int Threads = 4;
        var d = Dispatcher.Current;
        foreach (int seed in FuzzSeeds.Each(40))
        {
            var random = new Random(seed);
            int each = random.Next(1, 20_000);
            long[] newest = new long[Threads];
            long last = -1;
            int told = 0;
            var (ctx, task) = Working();
            var progress = ctx.Progress<Wide>(v =>
            {
                v.IsWhole.Should().BeTrue($"seed {seed}: {v}");
                long thread = v.A % Threads, n = v.A / Threads;
                n.Should().BeGreaterThan(newest[thread], $"seed {seed}: each thread counts up");
                newest[thread] = n;
                last = v.A;
                told++;
            });
            var threads = Enumerable.Range(0, Threads).Select(thread => new Thread(() =>
            {
                for (long n = 1; n <= each; n++)
                {
                    progress.Report(Wide.Of(n * Threads + thread));
                }
            })).ToArray();
            foreach (var thread in threads)
            {
                thread.Start();
            }

            while (threads.Any(static t => t.IsAlive))
            {
                int before = told;
                d.RunDue();
                (told - before).Should().BeLessThanOrEqualTo(1, $"seed {seed}: once a pass");
                if (random.Next(4) == 0)
                {
                    Thread.Yield();
                }
            }

            foreach (var thread in threads)
            {
                thread.Join();
            }

            d.RunDue();
            (last / Threads).Should().Be(each, $"seed {seed}: what was reported last is the end of some thread's count");
            d.HasPosted.Should().BeFalse();
            task.Dispose();
        }
    });

    /// <summary>The owner goes, or the task is cancelled, at a random moment while threads that know nothing of it report.</summary>
    [Fact]
    public void Threads_that_report_as_the_owner_goes_are_heard_no_more() => TestWindow.Run(() =>
    {
        var d = Dispatcher.Current;
        int heard = 0;
        var before = Reactive.LiveCounts;
        foreach (int seed in FuzzSeeds.Each(150))
        {
            var random = new Random(seed);
            bool over = false, stop = false;
            int told = 0;
            IProgress<Wide> progress = null!;
            TaskHandle task = null!;
            bool finished = random.Next(3) == 0;
            var owner = Root(o =>
            {
                task = Spawn(ctx =>
                {
                    progress = ctx.Progress<Wide>(v =>
                    {
                        over.Should().BeFalse($"seed {seed}: told after the end");
                        v.IsWhole.Should().BeTrue();
                        told++;
                    });
                    return finished ? Task.CompletedTask : ctx.Delay(TimeSpan.FromDays(1));
                });
                return o;
            });
            var threads = Enumerable.Range(0, 3).Select(_ => new Thread(() =>
            {
                for (long n = 0; !Volatile.Read(ref stop); n++)
                {
                    progress.Report(Wide.Of(n));
                }
            })).ToArray();
            foreach (var thread in threads)
            {
                thread.Start();
            }

            for (int pass = random.Next(200); pass > 0; pass--)
            {
                d.RunDue();
            }

            if (finished || random.Next(2) == 0)
            {
                owner.Dispose();
            }
            else
            {
                task.Cancel();
            }

            over = true;
            for (int pass = 0; pass < 20; pass++)
            {
                d.RunDue();
            }

            Volatile.Write(ref stop, true);
            foreach (var thread in threads)
            {
                thread.Join();
            }

            d.RunDue();
            owner.Dispose();
            d.RunDue();
            Reactive.LiveCounts.Should().Be(before);
            heard += told;
        }

        heard.Should().BePositive();
    });

    [Fact]
    public void The_last_value_is_told_in_whatever_order_work_runs() => TestWindow.Run(() =>
    {
        foreach (int seed in FuzzSeeds.Each(60))
        {
            var shows = Signal(true);
            var told = new List<int>();
            bool over = false;
            using var w = TestWindow.Deterministic(() => Div().Show(() => shows.Value, () =>
            {
                Spawn(async ctx =>
                {
                    var progress = ctx.Progress<int>(n =>
                    {
                        over.Should().BeFalse($"seed {seed}");
                        told.Add(n);
                    });
                    for (int part = 0; part < 4; part++)
                    {
                        int from = part * 10;
                        await ctx.Background(() =>
                        {
                            for (int i = 1; i <= 10; i++)
                            {
                                progress.Report(from + i);
                            }
                        });
                    }
                });
                return Text("working");
            }), seed);
            if (seed % 2 == 0)
            {
                w.StepAsync(seed % 7);
                shows.Value = false;
                over = true;
                w.RunAsyncUntilIdle();
            }
            else
            {
                w.RunAsyncUntilIdle();
                told[^1].Should().Be(40, $"seed {seed}");
                told.Should().BeInAscendingOrder();
            }
        }
    });

    [Fact]
    public void A_value_that_was_told_or_overtaken_is_let_go_of() => TestWindow.Run(() =>
    {
        var (ctx, task) = Working();
        var progress = ctx.Progress<object>(static _ => { });
        var values = Report(progress);
        Dispatcher.Current.RunDue();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        values.Should().AllSatisfy(static v => v.IsAlive.Should().BeFalse());
        GC.KeepAlive(progress);
        task.Dispose();

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference[] Report(IProgress<object> progress)
        {
            var made = new WeakReference[6];
            for (int i = 0; i < made.Length; i++)
            {
                object value = new();
                made[i] = new WeakReference(value);
                progress.Report(value);
            }

            return made;
        }
    });

    [Fact]
    public void Progress_with_nobody_to_tell_is_refused() => TestWindow.Run(() =>
    {
        var (ctx, task) = Working();
        FluentActions.Invoking(() => ctx.Progress<int>(null!)).Should().Throw<ArgumentNullException>();
        task.Dispose();
    });

    /// <summary>A report makes nothing on the thread that reports, nor on the UI thread as it is told.</summary>
    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Fact]
        public void Reporting_and_telling_allocate_nothing() => TestWindow.Run(() =>
        {
            var d = Dispatcher.Current;
            long sum = 0;
            var (ctx, task) = Working();
            var progress = ctx.Progress<Wide>(v => sum += v.H);
            Allocation.Steady(i =>
            {
                progress.Report(Wide.Of(i));
                progress.Report(Wide.Of(i + 1));
                d.RunDue();
            }, warmUp: 2_000, steps: 1_000).Should().Be(0);

            long elsewhere = -1;
            var thread = new Thread(() => elsewhere = Allocation.Steady(i => progress.Report(Wide.Of(i)), warmUp: 2_000, steps: 1_000));
            thread.Start();
            while (thread.IsAlive)
            {
                d.RunDue();
            }

            elsewhere.Should().Be(0);
            sum.Should().BePositive();
            task.Dispose();
        });
    }
}
