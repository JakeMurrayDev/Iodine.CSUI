using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Represents a UI thread's work queue and clock: actions posted from any thread, timers, and the time animations read.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>The platform loop runs what is due on each pass (<see cref="RunDue"/>) and sleeps until the next
/// timer (<see cref="NextDue"/>). A post from another thread wakes it through <see cref="WakeHook"/>.</item>
/// <item>Its <see cref="SynchronizationContext"/> brings <c>await</c> continuations back to the UI thread,
/// where the UI's state lives.</item>
/// <item>Tests switch it to manual time (<see cref="UseManualTime"/>) and move time on by hand
/// (<see cref="AdvanceTime"/>), so timers and animations run the same way every time.</item>
/// </list>
/// <para>Each thread has its own (<see cref="Current"/>), and everything but posting belongs to that thread.</para>
/// <para>Once its thread has ended, or <see cref="Shutdown"/> was called, it takes no more work: a post is dropped,
/// and <see cref="InvokeAsync{T}(Func{T})"/> gives a cancelled task, as do calls still waiting at shutdown, so nothing
/// awaits it for ever.</para>
/// </remarks>
public sealed class Dispatcher
{
    [ThreadStatic] static Dispatcher? t_current;

    /// <summary>Gets the calling thread's dispatcher, made on first use.</summary>
    /// <value>The dispatcher of the calling thread.</value>
    public static Dispatcher Current => t_current ??= new Dispatcher();

    readonly int _thread = Environment.CurrentManagedThreadId;
    readonly Thread _owner = Thread.CurrentThread;
    readonly ConcurrentQueue<WorkItem> _posted = new();
    volatile bool _shutDown;

    TimerSlot[] _timers = new TimerSlot[8];
    int _timerHigh, _freeTimer = -1, _liveTimers, _stale;
    readonly PriorityQueue<(int Slot, int Gen), long> _due = new();
    int _pass;

    bool _manual;
    long _manualNow;

    struct WorkItem
    {
        public Action? Action;
        public SendOrPostCallback? Callback;
        public object? State;
        public bool RestoreSync;
    }

    struct TimerSlot
    {
        public Action? Callback;
        public long Due, Period;
        public int Gen, Pass, NextFree;
        public bool Live;
    }

    Dispatcher() => SynchronizationContext = new DispatcherSynchronizationContext(this);

    /// <summary>Gets the synchronization context that hands <c>await</c> continuations to this dispatcher.</summary>
    /// <value>A context whose <see cref="System.Threading.SynchronizationContext.Post"/> posts to this dispatcher.</value>
    public SynchronizationContext SynchronizationContext { get; }

    /// <summary>Gets or sets the action called from the posting thread when work is posted, so a sleeping loop wakes.</summary>
    /// <remarks>The platform sets it. It must be safe to call from any thread.</remarks>
    /// <value>The action, or <see langword="null"/> for none.</value>
    public Action? WakeHook { get; set; }

    /// <summary>Gets or sets code to run around each pass of due work, for instance to batch the reactive updates it makes.</summary>
    /// <value>The scope, or <see langword="null"/> for none.</value>
    internal IDispatchScope? Scope { get; set; }

    /// <summary>Optional synchronization context installed by deterministic test schedulers.</summary>
    internal SynchronizationContext? CustomSynchronizationContext { get; set; }

    /// <summary>Gets the active synchronization context for async continuations on this dispatcher.</summary>
    internal SynchronizationContext ActiveSynchronizationContext => CustomSynchronizationContext ?? SynchronizationContext;

    /// <summary>Gets or sets the scheduler used for background work spawned from this dispatcher.</summary>
    internal TaskScheduler BackgroundScheduler { get; set; } = TaskScheduler.Default;

    /// <summary>Optional hook intercepting posted actions for deterministic test scheduling.</summary>
    internal Action<Action>? PostHook { get; set; }

    /// <summary>Determines whether the caller is on this dispatcher's thread.</summary>
    /// <returns><see langword="true"/> if the caller is on the dispatcher's thread; otherwise, <see langword="false"/>.</returns>
    public bool CheckAccess() => Environment.CurrentManagedThreadId == _thread;

    /// <summary>Gets the time, in <see cref="System.Diagnostics.Stopwatch"/> ticks.</summary>
    /// <value><see cref="Clock.Now"/>, or the manual time a test set.</value>
    public long Now => _manual ? _manualNow : Clock.Now;

    /// <summary>Gets a value indicating whether posted work is waiting.</summary>
    /// <value><see langword="true"/> if work is waiting; otherwise, <see langword="false"/>.</value>
    public bool HasPosted => !_posted.IsEmpty;

    /// <summary>Gets when the earliest timer is due.</summary>
    /// <value>A <see cref="Now"/> value, or <see cref="long.MaxValue"/> with no timer.</value>
    public long NextDue
    {
        get
        {
            while (_due.TryPeek(out var e, out long due))
            {
                if (IsCurrent(e.Slot, e.Gen))
                {
                    return due;
                }

                _due.Dequeue();
                if (_stale > 0)
                {
                    _stale--;
                }
            }
            return long.MaxValue;
        }
    }

    /// <summary>Gets the number of live timers.</summary>
    /// <remarks>Leak checks read it.</remarks>
    /// <value>The number of timers that will still run.</value>
    public int TimerCount => _liveTimers;

    /// <summary>The timer heap's capacity, cancelled entries included (for tests).</summary>
    internal int HeapCapacity => _due.EnsureCapacity(0);

    /// <summary>Runs an action on this dispatcher's thread at its next pass.</summary>
    /// <remarks>It is safe to call from any thread.</remarks>
    /// <param name="action">The action to run.</param>
    public void Post(Action action)
    {
        if (_shutDown)
        {
            return;
        }

        if (PostHook is { } hook)
        {
            hook(action);
            return;
        }

        _posted.Enqueue(new WorkItem { Action = action });
        WakeHook?.Invoke();
    }

    internal void PostContinuation(SendOrPostCallback callback, object? state)
    {
        if (_shutDown)
        {
            return;
        }

        if (PostHook is { } hook)
        {
            hook(Bound(callback, state));
            return;
        }

        _posted.Enqueue(new WorkItem { Callback = callback, State = state, RestoreSync = true });
        WakeHook?.Invoke();
    }

    /// <summary>Apart from what calls it: a lambda that keeps its parameters makes an object in each call, hook or no hook.</summary>
    static Action Bound(SendOrPostCallback callback, object? state) => () => callback(state);

    /// <summary>Runs a callback with a state on this dispatcher's thread at its next pass.</summary>
    /// <remarks>It is safe to call from any thread.</remarks>
    /// <param name="callback">The callback to run.</param>
    /// <param name="state">The state to pass to <paramref name="callback"/>.</param>
    public void Post(SendOrPostCallback callback, object? state)
    {
        if (_shutDown)
        {
            return;
        }

        if (PostHook is { } hook)
        {
            hook(Bound(callback, state));
            return;
        }

        _posted.Enqueue(new WorkItem { Callback = callback, State = state });
        WakeHook?.Invoke();
    }

    /// <summary>Runs a function on this dispatcher's thread and gets its result.</summary>
    /// <remarks>It is safe to call from any thread.</remarks>
    /// <typeparam name="T">The type of the function's result.</typeparam>
    /// <param name="fn">The function to run.</param>
    /// <returns>A task that completes with the function's result, or with the exception it threw; cancelled if the
    /// dispatcher has shut down or its thread has ended, or shuts down before running it.</returns>
    public Task<T> InvokeAsync<T>(Func<T> fn)
    {
        if (_shutDown || !_owner.IsAlive)
        {
            return Task.FromCanceled<T>(new CancellationToken(true));
        }

        var call = new Invocation<T>(fn);
        _posted.Enqueue(new WorkItem { Callback = Invocation<T>.Run, State = call });
        if (_shutDown)
        {
            CancelWaiting();
        }

        WakeHook?.Invoke();
        return call.Done.Task;
    }

    /// <summary>
    /// Stops taking work: calls to <see cref="InvokeAsync{T}(Func{T})"/> still waiting are cancelled, work posted and not
    /// yet run is dropped, and later posts are dropped too.
    /// </summary>
    /// <remarks>It is safe to call from any thread, and more than once. Call it when a UI thread is done with its loop
    /// and other threads may still be posting to it; timers already scheduled still run if the thread runs its loop.</remarks>
    public void Shutdown()
    {
        _shutDown = true;
        CancelWaiting();
    }

    void CancelWaiting()
    {
        while (_posted.TryDequeue(out var w))
        {
            (w.State as IWaiting)?.Cancel();
        }
    }

    interface IWaiting
    {
        void Cancel();
    }

    sealed class Invocation<T>(Func<T> fn) : IWaiting
    {
        public readonly TaskCompletionSource<T> Done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public static readonly SendOrPostCallback Run = static state =>
        {
            var call = (Invocation<T>)state!;
            try { call.Done.TrySetResult(call._fn()); }
            catch (Exception e) { call.Done.TrySetException(e); }
        };

        readonly Func<T> _fn = fn;

        public void Cancel() => Done.TrySetCanceled();
    }

    /// <summary>Runs an action on this dispatcher's thread.</summary>
    /// <remarks>It is safe to call from any thread.</remarks>
    /// <param name="action">The action to run.</param>
    /// <returns>A task that completes once the action has run, or with the exception it threw.</returns>
    public Task InvokeAsync(Action action) => InvokeAsync(() => { action(); return true; });

    /// <summary>Runs a callback at a time, and then every period if a period is given.</summary>
    /// <remarks>
    /// A repeating timer keeps its phase: one that fell behind, through a long frame, runs once and then on its next tick
    /// in step, not once for each tick it missed.
    /// </remarks>
    /// <param name="due">When to run first, as a <see cref="Now"/> value.</param>
    /// <param name="period">The period, in <see cref="System.Diagnostics.Stopwatch"/> ticks, or 0 to run once.</param>
    /// <param name="callback">The callback to run.</param>
    /// <returns>A handle that cancels the timer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="callback"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="period"/> is negative.</exception>
    /// <exception cref="InvalidOperationException">The caller isn't on this dispatcher's thread.</exception>
    public TimerHandle Schedule(long due, long period, Action callback)
    {
        VerifyAccess();
        ArgumentNullException.ThrowIfNull(callback);
        if (period < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(period));
        }

        int slot;
        if (_freeTimer >= 0) { slot = _freeTimer; _freeTimer = _timers[slot].NextFree; }
        else
        {
            if (_timerHigh == _timers.Length)
            {
                Array.Resize(ref _timers, _timers.Length * 2);
            }

            slot = _timerHigh++;
        }
        if (_stale > 0 && _due.Count == _due.EnsureCapacity(0) && _stale * 2 >= _due.Count)
        {
            Rebuild();
        }

        ref var t = ref _timers[slot];
        t.Callback = callback;
        t.Due = due;
        t.Period = period;
        t.Pass = _pass;
        t.Live = true;
        _liveTimers++;
        _due.Enqueue((slot, t.Gen), due);
        return new TimerHandle(this, slot, t.Gen);
    }

    /// <summary>Runs a callback once, after a delay.</summary>
    /// <param name="delay">How long to wait.</param>
    /// <param name="callback">The callback to run.</param>
    /// <returns>A handle that cancels the timer.</returns>
    public TimerHandle After(TimeSpan delay, Action callback) => Schedule(Now + Ticks(delay), 0, callback);

    /// <summary>Runs a callback every period, first after one period.</summary>
    /// <remarks>A period shorter than one <see cref="System.Diagnostics.Stopwatch"/> tick counts as one tick.</remarks>
    /// <param name="period">How often to run.</param>
    /// <param name="callback">The callback to run.</param>
    /// <returns>A handle that cancels the timer.</returns>
    public TimerHandle Every(TimeSpan period, Action callback)
    {
        long ticks = Math.Max(1, Ticks(period));
        return Schedule(Now + ticks, ticks, callback);
    }

    /// <summary>Converts a time span to <see cref="System.Diagnostics.Stopwatch"/> ticks.</summary>
    /// <param name="span">The time span.</param>
    /// <returns>The number of ticks in <paramref name="span"/>.</returns>
    public static long Ticks(TimeSpan span) => (long)(span.TotalSeconds * System.Diagnostics.Stopwatch.Frequency);

    internal bool IsCurrent(int slot, int gen) => (uint)slot < (uint)_timerHigh && _timers[slot].Live && _timers[slot].Gen == gen;

    internal void Cancel(int slot, int gen)
    {
        if (!IsCurrent(slot, gen))
        {
            return;
        }

        VerifyAccess();
        var target = _timers[slot].Callback!.Target;
        Free(slot);
        if (++_stale > 32 && _stale > _liveTimers)
        {
            Rebuild();
        }

        (target as ICancelledTimer)?.Cancelled();
    }

    void Rebuild()
    {
        _due.Clear();
        for (int i = 0; i < _timerHigh; i++)
        {
            if (_timers[i].Live)
            {
                _due.Enqueue((i, _timers[i].Gen), _timers[i].Due);
            }
        }

        _stale = 0;
    }

    void Free(int slot)
    {
        ref var t = ref _timers[slot];
        t.Live = false;
        t.Callback = null;
        t.Gen++;
        t.NextFree = _freeTimer;
        _freeTimer = slot;
        _liveTimers--;
    }

    /// <summary>Runs the work posted so far and the timers due now.</summary>
    /// <remarks>
    /// Work posted, and timers made, while it runs wait for the next pass, so a callback that schedules itself again
    /// can't keep the loop here.
    /// </remarks>
    /// <returns>The number of callbacks that ran.</returns>
    public int RunDue()
    {
        VerifyAccess();
        long now = Now;
        int pass = _pass++;
        bool posted = !_posted.IsEmpty;
        if (!posted && NextDue > now)
        {
            return 0;
        }

        int ran = 0;
        SynchronizationContext? prevCustom = null;
        bool restoreCustom = false;
        if (CustomSynchronizationContext is { } custom && !ReferenceEquals(SynchronizationContext.Current, custom))
        {
            prevCustom = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(custom);
            restoreCustom = true;
        }

        var scope = Scope;
        scope?.Enter();
        try
        {
            for (int n = _posted.Count; n > 0 && _posted.TryDequeue(out var w); n--)
            {
                ran++;
                if (w.RestoreSync && !restoreCustom)
                {
                    var prev = SynchronizationContext.Current;
                    var active = ActiveSynchronizationContext;
                    bool swapped = !ReferenceEquals(prev, active);
                    if (swapped)
                    {
                        SynchronizationContext.SetSynchronizationContext(active);
                    }

                    try { w.Callback!(w.State); }
                    catch (Exception error) when (Diagnostics.Handled(error)) { }
                    finally
                    {
                        if (swapped)
                        {
                            SynchronizationContext.SetSynchronizationContext(prev);
                        }
                    }

                    continue;
                }

                try
                {
                    if (w.Action != null)
                    {
                        w.Action();
                    }
                    else
                    {
                        w.Callback!(w.State);
                    }
                }
                catch (Exception error) when (Diagnostics.Handled(error)) { }
            }
            while (_due.TryPeek(out var e, out long due) && due <= now)
            {
                if (!IsCurrent(e.Slot, e.Gen)) { _due.Dequeue(); if (_stale > 0) { _stale--; } continue; }
                ref var t = ref _timers[e.Slot];
                if (t.Pass > pass)
                {
                    break;
                }

                _due.Dequeue();
                var callback = t.Callback!;
                if (t.Period > 0)
                {
                    t.Due = due + t.Period * (1 + (now - due) / t.Period);
                    _due.Enqueue((e.Slot, e.Gen), t.Due);
                }
                else
                {
                    Free(e.Slot);
                }

                ran++;
                try { callback(); }
                catch (Exception error) when (Diagnostics.Handled(error)) { }
            }
        }
        finally
        {
            scope?.Exit();
            if (restoreCustom)
            {
                SynchronizationContext.SetSynchronizationContext(prevCustom);
            }
        }

        return ran;
    }

    /// <summary>Stops following the clock, for tests.</summary>
    /// <remarks><see cref="Now"/> stays at <paramref name="start"/> until <see cref="AdvanceTime"/> moves it on.</remarks>
    /// <param name="start">The manual time to start at, or <see langword="null"/> for the clock's time now.</param>
    public void UseManualTime(long? start = null)
    {
        VerifyAccess();
        _manual = true;
        _manualNow = start ?? Clock.Now;
    }

    /// <summary>Follows the clock again.</summary>
    public void UseRealTime() => _manual = false;

    /// <summary>Gets a value indicating whether time moves only when a test says so.</summary>
    internal bool IsManual => _manual;

    /// <summary>Moves manual time on, running each timer as its time comes, in order.</summary>
    /// <remarks>Each timer sees the time it was due at.</remarks>
    /// <param name="span">How far to move time on.</param>
    /// <exception cref="InvalidOperationException">The dispatcher isn't on manual time: call <see cref="UseManualTime"/> first.</exception>
    public void AdvanceTime(TimeSpan span)
    {
        if (!_manual)
        {
            throw new InvalidOperationException("Iodine: AdvanceTime needs manual time: call UseManualTime first.");
        }

        long end = _manualNow + Ticks(span);
        for (long next = NextDue; next <= end; next = NextDue)
        {
            _manualNow = Math.Max(_manualNow, next);
            if (RunDue() == 0)
            {
                break;
            }
        }
        _manualNow = end;
        RunDue();
    }

    void VerifyAccess()
    {
        if (!CheckAccess())
        {
            throw new InvalidOperationException("Iodine: This dispatcher belongs to another thread; only Post and InvokeAsync may be called from here.");
        }
    }

    sealed class DispatcherSynchronizationContext(Dispatcher dispatcher) : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) => dispatcher.PostContinuation(d, state);

        public override void Send(SendOrPostCallback d, object? state)
        {
            if (dispatcher.CheckAccess()) { d(state); return; }
            dispatcher.InvokeAsync(() => d(state)).GetAwaiter().GetResult();
        }

        public override SynchronizationContext CreateCopy() => this;
    }
}

/// <summary>Defines code to run around each pass of a dispatcher's due work.</summary>
internal interface IDispatchScope
{
    /// <summary>Runs before a pass of due work.</summary>
    void Enter();

    /// <summary>Runs after a pass of due work, even if the work threw.</summary>
    void Exit();
}

/// <summary>What a timer's callback belongs to, when it has something to let go of once the timer is cancelled.</summary>
internal interface ICancelledTimer
{
    /// <summary>Runs after the timer is cancelled, on the dispatcher's thread.</summary>
    void Cancelled();
}

/// <summary>Represents a scheduled timer.</summary>
/// <remarks>Cancelling it, or a stale copy of it, more than once does nothing.</remarks>
[StructLayout(LayoutKind.Auto)]
public readonly struct TimerHandle : IEquatable<TimerHandle>
{
    readonly Dispatcher? _dispatcher;
    readonly int _slot, _gen;

    internal TimerHandle(Dispatcher dispatcher, int slot, int gen)
    {
        _dispatcher = dispatcher;
        _slot = slot;
        _gen = gen;
    }

    /// <summary>Gets a value indicating whether the timer will still run.</summary>
    /// <value><see langword="true"/> if it isn't cancelled and isn't a one-shot that has run; otherwise, <see langword="false"/>.</value>
    public bool IsActive => _dispatcher != null && _dispatcher.IsCurrent(_slot, _gen);

    /// <summary>Cancels the timer.</summary>
    /// <remarks>Cancelling a timer that has run, or was cancelled already, does nothing.</remarks>
    public void Cancel() => _dispatcher?.Cancel(_slot, _gen);

    /// <inheritdoc />
    public bool Equals(TimerHandle other) => ReferenceEquals(_dispatcher, other._dispatcher) && _slot == other._slot && _gen == other._gen;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is TimerHandle h && Equals(h);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(_slot, _gen);

    /// <summary>Determines whether two handles name the same timer.</summary>
    /// <param name="a">The first handle.</param>
    /// <param name="b">The second handle.</param>
    /// <returns><see langword="true"/> if both name the same timer; otherwise, <see langword="false"/>.</returns>
    public static bool operator ==(TimerHandle a, TimerHandle b) => a.Equals(b);

    /// <summary>Determines whether two handles name different timers.</summary>
    /// <param name="a">The first handle.</param>
    /// <param name="b">The second handle.</param>
    /// <returns><see langword="true"/> if they name different timers; otherwise, <see langword="false"/>.</returns>
    public static bool operator !=(TimerHandle a, TimerHandle b) => !a.Equals(b);
}

/// <summary>Specifies where a <see cref="Easing.Steps"/> easing jumps.</summary>
/// <remarks>The values are CSS's <c>jump-end</c>, <c>jump-start</c>, <c>jump-none</c> and <c>jump-both</c>.</remarks>
public enum StepPosition : byte
{
    /// <summary>Specifies that each step is held for its whole interval and jumps at its end: the last step is reached only at the end.</summary>
    JumpEnd,

    /// <summary>Specifies a jump at the start of each interval: the first step shows at once.</summary>
    JumpStart,

    /// <summary>Specifies a start at 0 and an end at 1, with no jump at either end; it needs two steps or more.</summary>
    JumpNone,

    /// <summary>Specifies jumps at both ends, so neither 0 nor 1 is held except at the very start and end.</summary>
    JumpBoth,
}

/// <summary>
/// Represents a timing curve: CSS's <c>cubic-bezier(x1, y1, x2, y2)</c> from (0, 0) to (1, 1), or its
/// <c>steps(n, position)</c>.
/// </summary>
/// <remarks>
/// The x control points stay within 0 to 1; the y control points may go outside it, to overshoot. <see cref="Steps"/>
/// makes an easing of steps.
/// </remarks>
/// <param name="X1">The x of the first control point, from 0 to 1.</param>
/// <param name="Y1">The y of the first control point.</param>
/// <param name="X2">The x of the second control point, from 0 to 1.</param>
/// <param name="Y2">The y of the second control point.</param>
public readonly record struct Easing(float X1, float Y1, float X2, float Y2)
{
    /// <summary>Gets the number of steps a <see cref="Steps"/> easing jumps in.</summary>
    /// <value>The number of steps, or 0 for a curve.</value>
    public int StepCount { get; private init; }

    /// <summary>Gets where a <see cref="Steps"/> easing jumps.</summary>
    /// <value>Where it jumps; unused for a curve.</value>
    public StepPosition StepPosition { get; private init; }

    /// <summary>Creates an easing that jumps between levels instead of moving smoothly: CSS's <c>steps(count, position)</c>.</summary>
    /// <remarks>It jumps between <paramref name="count"/> + 1 levels, fewer or more as <paramref name="position"/> says.</remarks>
    /// <param name="count">The number of steps: at least 1, and at least 2 with <see cref="StepPosition.JumpNone"/>.</param>
    /// <param name="position">Where the easing jumps.</param>
    /// <returns>The easing.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is too small for <paramref name="position"/>.</exception>
    public static Easing Steps(int count, StepPosition position = StepPosition.JumpEnd)
    {
        if (count < (position == StepPosition.JumpNone ? 2 : 1))
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Iodine: `steps()` needs at least one step, and two with JumpNone.");
        }

        return new Easing(0, 0, 1, 1) { StepCount = count, StepPosition = position };
    }

    /// <summary>Represents CSS's <c>step-start</c>: the end value at once.</summary>
    public static readonly Easing StepStart = Steps(1, StepPosition.JumpStart);

    /// <summary>Represents CSS's <c>step-end</c>: the start value until the end.</summary>
    public static readonly Easing StepEnd = Steps(1, StepPosition.JumpEnd);

    /// <summary>Represents a straight line: progress keeps pace with time.</summary>
    public static readonly Easing Linear = new(0, 0, 1, 1);

    /// <summary>Represents CSS's default <c>ease</c>: a quick start that settles gently.</summary>
    public static readonly Easing Ease = new(0.25f, 0.1f, 0.25f, 1);

    /// <summary>Represents CSS's <c>ease-in</c>: a slow start.</summary>
    public static readonly Easing EaseIn = new(0.42f, 0, 1, 1);

    /// <summary>Represents CSS's <c>ease-out</c>: a slow end.</summary>
    public static readonly Easing EaseOut = new(0, 0, 0.58f, 1);

    /// <summary>Represents CSS's <c>ease-in-out</c>: a slow start and a slow end.</summary>
    public static readonly Easing EaseInOut = new(0.42f, 0, 0.58f, 1);

    /// <summary>Gets the easing's progress at a time.</summary>
    /// <param name="t">The time, from 0 at the start to 1 at the end.</param>
    /// <returns>The progress: 0 at the start and 1 at the end, past them between if the curve overshoots.</returns>
    public float Evaluate(float t)
    {
        if (StepCount > 0)
        {
            return Step(Math.Clamp(t, 0, 1));
        }

        if (t <= 0)
        {
            return 0;
        }

        if (t >= 1)
        {
            return 1;
        }

        if (X1 == Y1 && X2 == Y2)
        {
            return t;
        }
        float s = t;
        for (int i = 0; i < 8; i++)
        {
            float x = Bezier(s, X1, X2) - t;
            if (MathF.Abs(x) < 1e-6f)
            {
                return Bezier(s, Y1, Y2);
            }

            float dx = Slope(s, X1, X2);
            if (MathF.Abs(dx) < 1e-6f)
            {
                break;
            }

            s -= x / dx;
        }
        float lo = 0, hi = 1;
        s = t;
        for (int i = 0; i < 30; i++)
        {
            float x = Bezier(s, X1, X2);
            if (MathF.Abs(x - t) < 1e-6f)
            {
                break;
            }

            if (x < t)
            {
                lo = s;
            }
            else
            {
                hi = s;
            }

            s = (lo + hi) / 2;
        }
        return Bezier(s, Y1, Y2);
    }

    /// <summary>CSS's step easing function, for input progress 0–1.</summary>
    float Step(float t)
    {
        int n = StepCount;
        int step = (int)MathF.Floor(t * n);
        if (StepPosition is StepPosition.JumpStart or StepPosition.JumpBoth)
        {
            step++;
        }

        int jumps = StepPosition switch
        {
            StepPosition.JumpNone => n - 1,
            StepPosition.JumpBoth => n + 1,
            _ => n,
        };
        if (step > jumps)
        {
            step = jumps;
        }

        return step / (float)jumps;
    }

    static float Bezier(float s, float p1, float p2) => ((1 - 3 * p2 + 3 * p1) * s + (3 * p2 - 6 * p1)) * s * s + 3 * p1 * s;
    static float Slope(float s, float p1, float p2) => 3 * (1 - 3 * p2 + 3 * p1) * s * s + 2 * (3 * p2 - 6 * p1) * s + 3 * p1;
}
