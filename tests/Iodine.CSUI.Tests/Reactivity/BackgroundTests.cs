using System.Diagnostics;

using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The task <c>AsyncContext.Background</c> gives is one of its own, and ends just as the task that runs the work would.
/// </summary>
public class BackgroundTests
{
    /// <summary>How a task ended: its state, what awaiting it throws and from where, and every error it holds.</summary>
    static string End(Task task)
    {
        Until(task);
        string came;
        try
        {
            task.GetAwaiter().GetResult();
            came = "done";
        }
        catch (Exception e)
        {
            bool fromWork = e.StackTrace!.Contains(nameof(Throw), StringComparison.Ordinal);
            came = $"{e.GetType().Name} '{e.Message}' from the work: {fromWork}, cancelled: {(e as OperationCanceledException)?.CancellationToken.IsCancellationRequested}";
        }

        return $"{task.Status}: {came} [{string.Join(", ", task.Exception?.InnerExceptions.Select(static e => e.Message) ?? [])}]";
    }

    /// <summary>Runs the UI thread's passes until a task is over.</summary>
    static void Until(Task over)
    {
        var waited = Stopwatch.StartNew();
        while (!over.IsCompleted)
        {
            waited.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(60));
            Dispatcher.Current.RunDue();
            Thread.Yield();
        }
    }

    static int Throw(Exception error) => throw error;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Background_work_ends_as_the_task_that_runs_it_would(bool untold) => TestWindow.Run(() =>
    {
        var other = new CancellationToken(true);
        void Same(Func<CancellationTokenSource, int> work)
        {
            Both(cts => Task.Factory.StartNew(() => work(cts), cts.Token), (ctx, cts) => ctx.Background(() => work(cts)));
            Both(cts => Task.Factory.StartNew(() => work(cts), cts.Token), (ctx, cts) => ctx.Background(_ => work(cts)));
            Both(cts => Task.Factory.StartNew(() => { work(cts); }, cts.Token), (ctx, cts) => ctx.Background(() => { work(cts); }));
            Both(cts => Task.Factory.StartNew(() => { work(cts); }, cts.Token), (ctx, cts) => ctx.Background(_ => { work(cts); }));
            SameFlow(cts => Task.FromResult(work(cts)));
            SameFlow(async cts =>
            {
                await Task.Yield();
                return work(cts);
            });
        }

        void SameFlow(Func<CancellationTokenSource, Task<int>> work)
        {
            Both(cts => Task.Factory.StartNew(() => work(cts), cts.Token).Unwrap(), (ctx, cts) => ctx.Background(_ => work(cts)));
            Both(cts => Task.Factory.StartNew(() => (Task)work(cts), cts.Token).Unwrap(), (ctx, cts) => ctx.Background(_ => (Task)work(cts)));
        }

        void Both(Func<CancellationTokenSource, Task> plain, Func<AsyncContext, CancellationTokenSource, Task> background)
        {
            using var cts = new CancellationTokenSource();
            string wanted = End(plain(cts));
            using var source = new CancellationTokenSource();
            var ctx = new AsyncContext(Dispatcher.Current, default, source.Token);
            if (untold)
            {
                ctx.Progress<int>(static _ => { }).Report(1);
            }

            var task = background(ctx, source);
            End(task).Should().Be(wanted);
            if (task is Task<int> { IsCompletedSuccessfully: true } value)
            {
                value.Result.Should().Be(7);
            }

            Dispatcher.Current.RunDue();
        }

        Same(static _ => 7);
        Same(static _ => Throw(new FormatException("bad")));
        Same(_ => Throw(new OperationCanceledException("another's", other)));
        Same(static cts =>
        {
            cts.Cancel();
            return Throw(new OperationCanceledException("its own", cts.Token));
        });
        Same(static cts =>
        {
            cts.Cancel();
            return 7;
        });
        End(new AsyncContext(Dispatcher.Current, default, CancellationToken.None).Background(static _ => (Task<int>)null!)).Should().StartWith("Canceled: TaskCanceledException");
        SameFlow(static _ => Two());
        SameFlow(static async _ =>
        {
            await Task.Yield();
            return (await Task.WhenAll(Two(), Two()))[0];
        });

        static Task<int> Two()
        {
            var two = new TaskCompletionSource<int>();
            two.SetException([new FormatException("one"), new FormatException("two")]);
            return two.Task;
        }
    });

    [Fact]
    public void Work_cancelled_before_a_thread_takes_it_is_over_at_once_and_never_runs() => TestWindow.Run(() =>
    {
        int ran = 0;
        var log = new List<string>();
        TaskHandle task = null!;
        using var w = TestWindow.Deterministic(() =>
        {
            task = Spawn(async ctx =>
            {
                try { await Task.WhenAll(ctx.Background(() => { ran++; }), ctx.Background(async _ => { ran++; })); }
                catch (OperationCanceledException) { log.Add("cancelled"); }

                ctx.Background(() => 1).IsCanceled.Should().BeTrue("the context is cancelled already");
            });
            return Div();
        }, seed: 1);
        task.Cancel();
        w.RunAsyncUntilIdle();
        log.Should().Equal("cancelled");
        ran.Should().Be(0);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Code_that_awaits_work_goes_on_in_a_pass_of_its_own_and_not_in_whatever_cancels_it(bool ownerGoes) => TestWindow.Run(() =>
    {
        var log = new List<string>();
        var (one, two) = (Signal(0), Signal(0));
        TaskHandle task = null!;
        using var w = TestWindow.Deterministic(static () => Div(), seed: 1);
        var owner = Root(owner =>
        {
            task = Spawn(async ctx =>
            {
                try { await ctx.Background(static () => { }); }
                finally
                {
                    (one.Value, two.Value) = (1, 1);
                    log.Add("over");
                }
            });
            return owner;
        });
        var following = Effect(() => log.Add($"{one.Value}{two.Value}"));
        if (ownerGoes)
        {
            owner.Dispose();
        }
        else
        {
            task.Cancel();
        }

        log.Add("cancelled");
        w.RunAsyncUntilIdle();
        log.Should().Equal("00", "cancelled", "over", "11");
        following.Dispose();
        owner.Dispose();
    });

    [Fact]
    public void An_error_that_was_awaited_is_not_reported_as_one_nobody_saw() => TestWindow.Run(() =>
    {
        string message = $"seen {Guid.NewGuid()}";
        int unseen = 0;
        void Count(object? sender, UnobservedTaskExceptionEventArgs e) => unseen += e.Exception.Flatten().InnerExceptions.Count(i => i.Message == message);
        TaskScheduler.UnobservedTaskException += Count;
        try
        {
            int seen = 0;
            var task = Spawn(async ctx =>
            {
                var progress = ctx.Progress<int>(static _ => { });
                for (int i = 0; i < 20; i++)
                {
                    bool untold = i % 2 == 0;
                    void Work()
                    {
                        if (untold)
                        {
                            progress.Report(1);
                        }

                        throw new FormatException(message);
                    }

                    try
                    {
                        await (i % 4 < 2 ? ctx.Background(Work) : ctx.Background(async _ =>
                        {
                            await Task.Yield();
                            Work();
                        }));
                    }
                    catch (FormatException) { seen++; }
                }
            });
            Until(task.Task);
            seen.Should().Be(20);
            for (int i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            unseen.Should().Be(0);
        }
        finally { TaskScheduler.UnobservedTaskException -= Count; }
    });
}
