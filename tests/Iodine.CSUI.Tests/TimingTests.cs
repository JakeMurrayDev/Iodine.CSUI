using System.Runtime.ExceptionServices;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The dispatcher (timers, posted work, the synchronization context), animated values, per-frame
/// callbacks and resources. Each test runs on a thread of its own with manual time, so it starts with a
/// fresh dispatcher, graph and store, and its timers run at exactly the times it sets.
/// </summary>
public class TimingTests
{
    static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);

    static void Run(Action<Dispatcher> body)
    {
        ExceptionDispatchInfo? error = null;
        var t = new Thread(() =>
        {
            try
            {
                var d = Dispatcher.Current;
                d.UseManualTime();
                body(d);
            }
            catch (Exception e) { error = ExceptionDispatchInfo.Capture(e); }
        }, 16 << 20);
        t.Start();
        t.Join();
        error?.Throw();
    }

    // ---------------------------------------------------------------- dispatcher

    [Fact]
    public void Timers_run_in_order_at_their_times_and_a_cancelled_one_never_runs() => Run(d =>
    {
        var log = new List<string>();
        long t0 = d.Now;
        string At() => $"{(d.Now - t0) / (double)System.Diagnostics.Stopwatch.Frequency * 1000:0}";
        d.After(30 * Ms, () => log.Add("b@" + At()));
        d.After(10 * Ms, () => log.Add("a@" + At()));
        var every = d.Every(25 * Ms, () => log.Add("e@" + At()));
        var never = d.After(20 * Ms, () => log.Add("never"));
        never.Cancel();
        never.IsActive.Should().BeFalse();
        d.AdvanceTime(60 * Ms);
        log.Should().Equal(["a@10", "e@25", "b@30", "e@50"]);
        every.Cancel();
        never.Cancel();   // twice: nothing
        d.AdvanceTime(100 * Ms);
        log.Count.Should().Be(4);
        d.TimerCount.Should().Be(0);
        d.NextDue.Should().Be(long.MaxValue);
    });

    [Fact]
    public void A_late_repeating_timer_runs_once_and_keeps_its_phase() => Run(d =>
    {
        long t0 = d.Now;
        var at = new List<long>();
        d.Every(10 * Ms, () => at.Add((d.Now - t0) / Dispatcher.Ticks(Ms)));
        d.UseManualTime(t0 + Dispatcher.Ticks(55 * Ms));   // a long stall
        d.RunDue();
        at.Should().Equal([55L]);
        d.NextDue.Should().Be(t0 + Dispatcher.Ticks(60 * Ms));
        d.AdvanceTime(5 * Ms);
        at.Should().Equal([55L, 60L]);
    });

    [Fact]
    public void Work_made_while_running_waits_for_the_next_pass() => Run(d =>
    {
        int n = 0;
        Action again = null!;
        again = () => { n++; d.After(TimeSpan.Zero, again); };
        d.After(TimeSpan.Zero, again);
        d.RunDue();
        n.Should().Be(1);
        d.RunDue();
        n.Should().Be(2);
        int posts = 0;
        Action repost = null!;
        repost = () => { posts++; d.Post(repost); };
        d.Post(repost);
        d.RunDue();
        posts.Should().Be(1);
    });

    [Fact]
    public void A_timer_may_cancel_itself_and_cancelled_timers_do_not_pile_up() => Run(d =>
    {
        int n = 0;
        TimerHandle every = default;
        every = d.Every(10 * Ms, () => { if (++n == 3) { every.Cancel(); } });
        d.AdvanceTime(100 * Ms);
        n.Should().Be(3);
        // A caret's blink timer is cancelled and made again every keystroke: the heap stays small.
        var timer = default(TimerHandle);
        for (int i = 0; i < 10_000; i++)
        {
            timer.Cancel();
            timer = d.After(TimeSpan.FromSeconds(1), static () => { });
        }
        d.TimerCount.Should().Be(1);
    });

    [Fact]
    public void Cancelled_timers_waiting_behind_a_live_one_do_not_grow_the_heap() => Run(d =>
    {
        // A hover's close timer, made again every frame with a 500 ms delay: a cancelled one's entry is dropped once
        // it comes to the top of the heap, but behind a live timer due sooner (an idle check, due in 300 ms) the
        // entries wait until that one runs. Over the 18 frames before it does, they must not grow the heap.
        var timer = default(TimerHandle);
        void Frame()
        {
            timer.Cancel();
            timer = d.After(500 * Ms, static () => { });
            d.AdvanceTime(17 * Ms);
        }
        for (int i = 0; i < 4; i++)
        {
            Frame();
        }

        int ran = 0;
        d.After(300 * Ms, () => ran++);
        // The heap's own size, not the thread's allocations: the runtime may allocate on a thread for itself.
        int most = 0;
        for (int i = 0; i < 40; i++)
        {
            Frame();
            most = Math.Max(most, d.HeapCapacity);
        }
        ran.Should().Be(1);
        most.Should().Be(4);   // two live timers and two cancelled entries at most: rebuilt when full, never grown
        d.TimerCount.Should().Be(1);
    });

    [Fact]
    public void Posting_from_another_thread_wakes_the_loop_and_runs_on_the_dispatchers_thread() => Run(d =>
    {
        int woke = 0, ranOn = 0;
        d.WakeHook = () => Interlocked.Increment(ref woke);
        Task.Run(() => d.Post(() => ranOn = Environment.CurrentManagedThreadId)).Wait();
        woke.Should().Be(1);
        ranOn.Should().Be(0);
        d.HasPosted.Should().BeTrue();
        d.RunDue();
        ranOn.Should().Be(Environment.CurrentManagedThreadId);
        var result = Task.Run(() => d.InvokeAsync(() => Environment.CurrentManagedThreadId));
        while (!d.HasPosted)
        {
            Thread.Yield();
        }

        d.RunDue();
        result.Result.Should().Be(Environment.CurrentManagedThreadId);
        FluentActions.Invoking(() => Task.Run(() => d.After(Ms, () => { })).GetAwaiter().GetResult()).Should().ThrowExactly<InvalidOperationException>();
    });

    [Fact]
    public void Await_comes_back_to_the_ui_thread_through_the_synchronization_context() => Run(d =>
    {
        SynchronizationContext.SetSynchronizationContext(d.SynchronizationContext);
        var gate = new TaskCompletionSource();
        int after = 0;
        async Task Flow()
        {
            await gate.Task;
            after = Environment.CurrentManagedThreadId;
        }
        var flow = Flow();
        Task.Run(() => gate.SetResult()).Wait();
        after.Should().Be(0);   // the continuation was posted, not run on the pool thread
        d.RunDue();
        after.Should().Be(Environment.CurrentManagedThreadId);
        flow.IsCompletedSuccessfully.Should().BeTrue();
        SynchronizationContext.SetSynchronizationContext(null);
    });

    [Fact]
    public void A_timer_that_sets_two_signals_runs_their_effect_once() => Run(d =>
    {
        var a = Signal(0);
        var b = Signal(0);
        int runs = 0;
        Reactive.Root(o => { Reactive.Effect(() => { _ = a.Value + b.Value; runs++; }); return o; });
        runs.Should().Be(1);
        d.After(TimeSpan.Zero, () => { a.Value = 1; b.Value = 2; });
        d.RunDue();
        runs.Should().Be(2);
    });

    [Fact]
    public void Timers_made_in_an_owner_end_with_it() => Run(d =>
    {
        bool fired = false;
        int ticks = 0;
        var owner = Reactive.Root(o =>
        {
            After(10 * Ms, () => fired = true);
            Every(5 * Ms, () => ticks++);
            return o;
        });
        d.AdvanceTime(6 * Ms);
        ticks.Should().Be(1);
        owner.Dispose();
        d.AdvanceTime(50 * Ms);
        fired.Should().BeFalse();
        ticks.Should().Be(1);
        d.TimerCount.Should().Be(0);
    });

    // ---------------------------------------------------------------- easing

    [Fact]
    public void Easing_curves_match_css()
    {
        Easing.Linear.Evaluate(0.3f).Should().BeApproximately(0.3f, MathF.Pow(10, -5));
        Easing.Ease.Evaluate(0.5f).Should().BeApproximately(0.8024f, MathF.Pow(10, -3));       // CSS ease at half time
        Easing.EaseInOut.Evaluate(0.5f).Should().BeApproximately(0.5f, MathF.Pow(10, -4));     // symmetric
        Easing.Ease.Evaluate(-1).Should().Be(0f);
        Easing.Ease.Evaluate(2).Should().Be(1f);
        foreach (var e in new[] { Easing.Ease, Easing.EaseIn, Easing.EaseOut, Easing.EaseInOut })
        {
            float last = 0;
            for (int i = 1; i <= 100; i++)
            {
                float y = e.Evaluate(i / 100f);
                (y >= last - 1e-5f).Should().BeTrue($"{e} at {i}%");
                last = y;
            }
        }
        // An overshooting curve goes past 1 and comes back.
        var back = new Easing(0.34f, 1.56f, 0.64f, 1);
        (back.Evaluate(0.6f) > 1).Should().BeTrue();
    }

    // ---------------------------------------------------------------- animation

    [Fact]
    public void A_curve_moves_from_where_the_value_is_and_stops_at_its_target() => Run(d =>
    {
        var a = Animated(0f);
        var animator = Animator.Current;
        a.AnimateTo(100, 100 * Ms, Easing.Linear);
        a.IsAnimating.Should().BeTrue();
        d.AdvanceTime(50 * Ms);
        animator.Tick(d.Now);
        a.Value.Should().BeApproximately(50f, MathF.Pow(10, -2));
        a.AnimateTo(0, 100 * Ms, Easing.Linear);     // a new target mid-way: from 50, not from 100
        d.AdvanceTime(50 * Ms);
        animator.Tick(d.Now);
        a.Value.Should().BeApproximately(25f, MathF.Pow(10, -2));
        d.AdvanceTime(60 * Ms);
        animator.Tick(d.Now);
        a.Value.Should().Be(0f);
        a.IsAnimating.Should().BeFalse();
        animator.Count.Should().Be(0);
        // Colours pass through premultiplied alpha: a fade in from transparent stays the colour it fades to.
        var c = Animated(Rgba.Transparent);
        c.AnimateTo(new Rgba(1, 0, 0, 1), 100 * Ms, Easing.Linear);
        d.AdvanceTime(50 * Ms);
        animator.Tick(d.Now);
        c.Value.Should().Be(new Rgba(1, 0, 0, 0.5f));
        FluentActions.Invoking(() => Animated(DateTime.Now)).Should().ThrowExactly<NotSupportedException>();
    });

    [Fact]
    public void A_spring_settles_on_its_target_and_a_bouncy_one_overshoots() => Run(d =>
    {
        var animator = Animator.Current;
        float Settle(Animated<float> a, out float max, out int frames)
        {
            max = 0;
            frames = 0;
            while (a.IsAnimating && frames < 600)
            {
                d.AdvanceTime(TimeSpan.FromSeconds(1 / 60.0));
                animator.Tick(d.Now);
                max = MathF.Max(max, a.Peek());
                frames++;
            }
            return a.Peek();
        }
        var firm = Animated(0f);
        firm.SpringTo(1);
        Settle(firm, out float firmMax, out int firmFrames).Should().Be(1f);
        (firmMax <= 1.01f).Should().BeTrue($"{firmMax}");
        firmFrames.Should().BeInRange(20, 120);
        var wobbly = Animated(0f);
        wobbly.SpringTo(1, SpringOptions.Wobbly);
        Settle(wobbly, out float wobblyMax, out _).Should().Be(1f);
        (wobblyMax > 1.1f).Should().BeTrue($"{wobblyMax}");
        // A new target keeps the speed it has: heading up, it carries on up for a moment first.
        var s = Animated(0f);
        s.SpringTo(1);
        for (int i = 0; i < 5; i++) { d.AdvanceTime(TimeSpan.FromSeconds(1 / 60.0)); animator.Tick(d.Now); }
        float at = s.Peek();
        s.SpringTo(0);
        d.AdvanceTime(TimeSpan.FromSeconds(1 / 60.0));
        animator.Tick(d.Now);
        (s.Peek() > at).Should().BeTrue($"{s.Peek()} after {at}");
    });

    [Fact]
    public void A_tweened_background_restyles_each_frame_without_repainting_and_then_lets_the_window_sleep() => Run(d =>
    {
        var host = new WindowHostTests.RecordingHost(TextSystem.CreateDefault());
        var hot = Signal(false);
        var red = new Rgba(1, 0, 0, 1);
        var blue = new Rgba(0, 0, 1, 1);
        Node box = default;
        var w = SignalWindow.Mount(host, () =>
        {
            var bg = Tween(() => hot.Value ? red : blue, 100 * Ms, Easing.Linear);
            return Div().SizeFull().Child(box = Div().W(100).H(40).Bg(() => bg.Value));
        });
        w.Draw().Should().BeTrue();
        int version = w.Scene.Version;
        w.IsDirty.Should().BeFalse();
        hot.Value = true;
        w.IsDirty.Should().BeTrue();
        var seen = new List<Rgba>();
        for (int frame = 0; frame < 8; frame++)
        {
            d.AdvanceTime(16 * Ms);
            int requests = host.FramesRequested;
            w.Draw();
            seen.Add(BoxColor(w.Scene));
            if (frame < 5)
            {
                host.FramesRequested.Should().Be(requests + 1);   // still moving: another frame, please
            }
        }
        w.Scene.Version.Should().Be(version);    // every frame a restyle: nothing walked or sorted
        seen[^1].Should().Be(red);
        (seen[0].R > 0 && seen[0].R < 0.25f).Should().BeTrue($"{seen[0]}");
        for (int i = 1; i < seen.Count; i++)
        {
            (seen[i].R >= seen[i - 1].R).Should().BeTrue();
        }

        w.IsDirty.Should().BeFalse();
        int done = host.FramesRequested;
        w.Draw();
        host.FramesRequested.Should().Be(done);
        Animator.Current.Count.Should().Be(0);
        w.Dispose();

        static Rgba BoxColor(Scene scene)
        {
            for (int i = 0; i < scene.QuadCount; i++)
            {
                if (scene.Quad(i).Bounds.Width == 200)
                {
                    return scene.Quad(i).Background;   // 100 px at @2x
                }
            }

            throw new InvalidOperationException("no box");
        }
    });

    [Fact]
    public void A_frame_callback_runs_every_frame_with_the_time_between_until_its_owner_goes() => Run(d =>
    {
        var host = new WindowHostTests.RecordingHost(TextSystem.CreateDefault());
        var elapsed = new List<double>();
        var show = Signal(true);
        var w = SignalWindow.Mount(host, () => Div().SizeFull()
            .Show(() => show.Value, () =>
            {
                EveryFrame(dt => elapsed.Add(dt.TotalMilliseconds));
                return Div().W(10).H(10);
            }));
        w.Draw();
        for (int i = 0; i < 3; i++)
        {
            d.AdvanceTime(10 * Ms);
            w.Draw();
        }
        // The first frame drawn after it was made, then each frame with the time since the last.
        elapsed.Select(e => Math.Round(e, 3)).Should().Equal([0, 10, 10, 10]);
        show.Value = false;
        d.AdvanceTime(10 * Ms);
        w.Draw();
        elapsed.Count.Should().Be(4);
        Animator.Current.Count.Should().Be(0);
        w.Dispose();
    });

    // ---------------------------------------------------------------- resources

    [Fact]
    public void A_resource_loads_follows_its_source_and_drops_overtaken_loads() => Run(d =>
    {
        var id = Signal<int?>(1);
        var pending = new Dictionary<int, TaskCompletionSource<string>>();
        var tokens = new Dictionary<int, CancellationToken>();
        Resource<string> r = null!;
        var owner = Reactive.Root(o =>
        {
            r = Resource(() => id.Value, (int? i, CancellationToken ct) =>
            {
                tokens[i!.Value] = ct;
                var tcs = new TaskCompletionSource<string>();
                pending[i.Value] = tcs;
                return tcs.Task;
            });
            return o;
        });
        r.State.Should().Be(ResourceState.Pending);
        r.Loading.Should().BeTrue();
        r.Value.Should().BeNull();
        // Finished on another thread: applied on this one, at the next pass.
        Task.Run(() => pending[1].SetResult("one")).Wait();
        r.Value.Should().BeNull();
        d.RunDue();
        r.Value.Should().Be("one");
        r.State.Should().Be(ResourceState.Ready);

        id.Value = 2;
        r.State.Should().Be(ResourceState.Refreshing);
        r.Value.Should().Be("one");   // kept while loading again
        id.Value = 3;
        tokens[2].IsCancellationRequested.Should().BeTrue();
        pending[2].SetResult("two");    // overtaken: never lands
        d.RunDue();
        r.Value.Should().Be("one");
        pending[3].SetResult("three");
        d.RunDue();
        r.Value.Should().Be("three");

        id.Value = 4;
        pending[4].SetException(new InvalidOperationException("nope"));
        d.RunDue();
        r.State.Should().Be(ResourceState.Errored);
        r.Error!.Message.Should().Be("nope");
        r.Latest.Should().Be("three");   // kept, but Value throws the error for a boundary to show
        FluentActions.Invoking(() => r.Value).Should().ThrowExactly<InvalidOperationException>().Which.Message.Should().Be("nope");

        r.Refetch();
        r.Loading.Should().BeTrue();
        r.Error.Should().BeNull();
        r.Mutate("by hand");
        r.State.Should().Be(ResourceState.Ready);
        r.Value.Should().Be("by hand");

        id.Value = null;
        r.State.Should().Be(ResourceState.Unresolved);
        id.Value = 5;
        owner.Dispose();
        tokens[5].IsCancellationRequested.Should().BeTrue();
        pending[5].SetResult("late");
        d.RunDue();
        r.Value.Should().Be("by hand");
    });

    [Fact]
    public void A_resource_that_finishes_at_once_is_ready_at_once() => Run(d =>
    {
        var r = Reactive.Root(o => Resource(ct => Task.FromResult(42)));
        r.State.Should().Be(ResourceState.Ready);
        r.Value.Should().Be(42);
        var failing = Reactive.Root<Resource<int>>(o => Resource<int>(ct => throw new FormatException("bad")));
        failing.State.Should().Be(ResourceState.Errored);
        failing.Error.Should().BeOfType<FormatException>();
    });
}
