using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// A UI thread's work queue and clock: actions posted from any thread, timers, and the time animations read.
/// <list type="bullet">
/// <item>The platform loop runs what is due on each pass (<see cref="RunDue"/>) and sleeps until the next
/// timer (<see cref="NextDue"/>). A post from another thread wakes it through <see cref="WakeHook"/>.</item>
/// <item>Its <see cref="SynchronizationContext"/> brings <c>await</c> continuations back to the UI thread,
/// where the UI's state lives.</item>
/// <item>Tests switch it to manual time (<see cref="UseManualTime"/>) and move time on by hand
/// (<see cref="AdvanceTime"/>), so timers and animations run the same way every time.</item>
/// </list>
/// Each thread has its own (<see cref="Current"/>); everything but posting belongs to that thread.
/// </summary>
public sealed class Dispatcher
{
    [ThreadStatic] static Dispatcher? t_current;

    /// <summary>This thread's dispatcher, made on first use.</summary>
    public static Dispatcher Current => t_current ??= new Dispatcher();

    readonly int _thread = Environment.CurrentManagedThreadId;
    readonly ConcurrentQueue<WorkItem> _posted = new();

    // Timers: records in slots (reused, with a generation so a stale handle does nothing), ordered by a heap
    // of (slot, generation) by due time. Cancelling leaves the heap entry behind; it is skipped when it surfaces.
    TimerSlot[] _timers = new TimerSlot[8];
    int _timerHigh, _freeTimer = -1, _liveTimers, _stale;   // _stale: heap entries of cancelled timers
    readonly PriorityQueue<(int Slot, int Gen), long> _due = new();
    int _pass;          // passes of RunDue: a timer made during one runs in the next at the earliest

    bool _manual;
    long _manualNow;

    struct WorkItem
    {
        public Action? Action;
        public SendOrPostCallback? Callback;
        public object? State;
    }

    struct TimerSlot
    {
        public Action? Callback;
        public long Due, Period;   // Stopwatch ticks; Period 0 for a one-shot
        public int Gen, Pass, NextFree;
        public bool Live;
    }

    Dispatcher() => SynchronizationContext = new DispatcherSynchronizationContext(this);

    /// <summary>Hands <c>await</c> continuations and <see cref="SynchronizationContext.Post"/> calls to this dispatcher.</summary>
    public SynchronizationContext SynchronizationContext { get; }

    /// <summary>
    /// Called from the posting thread when work is posted, so a sleeping loop wakes. The platform sets it;
    /// it must be safe to call from any thread.
    /// </summary>
    public Action? WakeHook { get; set; }

    /// <summary>Run around each pass of due work, for instance to batch the reactive updates it makes.</summary>
    public IDispatchScope? Scope { get; set; }

    /// <summary>Whether the caller is on this dispatcher's thread.</summary>
    public bool CheckAccess() => Environment.CurrentManagedThreadId == _thread;

    /// <summary>The time, in <see cref="System.Diagnostics.Stopwatch"/> ticks: <see cref="Clock.Now"/>, or the manual time a test set.</summary>
    public long Now => _manual ? _manualNow : Clock.Now;

    /// <summary>Whether posted work is waiting.</summary>
    public bool HasPosted => !_posted.IsEmpty;

    /// <summary>When the earliest timer is due (a <see cref="Now"/> value), or <see cref="long.MaxValue"/> with none.</summary>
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

    /// <summary>Live timers (for leak checks).</summary>
    public int TimerCount => _liveTimers;

    /// <summary>The timer heap's capacity, cancelled entries included (for tests).</summary>
    internal int HeapCapacity => _due.EnsureCapacity(0);

    // ---------------------------------------------------------------- posting

    /// <summary>Run <paramref name="action"/> on this dispatcher's thread at its next pass. Safe from any thread.</summary>
    public void Post(Action action)
    {
        _posted.Enqueue(new WorkItem { Action = action });
        WakeHook?.Invoke();
    }

    /// <summary>Run <paramref name="callback"/>(<paramref name="state"/>) on this dispatcher's thread at its next pass. Safe from any thread.</summary>
    public void Post(SendOrPostCallback callback, object? state)
    {
        _posted.Enqueue(new WorkItem { Callback = callback, State = state });
        WakeHook?.Invoke();
    }

    /// <summary>Run <paramref name="fn"/> on this dispatcher's thread and get its result. Safe from any thread.</summary>
    public Task<T> InvokeAsync<T>(Func<T> fn)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() =>
        {
            try { done.SetResult(fn()); }
            catch (Exception e) { done.SetException(e); }
        });
        return done.Task;
    }

    /// <summary>Run <paramref name="action"/> on this dispatcher's thread; the task ends when it has. Safe from any thread.</summary>
    public Task InvokeAsync(Action action) => InvokeAsync(() => { action(); return true; });

    // ---------------------------------------------------------------- timers

    /// <summary>
    /// Run <paramref name="callback"/> once at <paramref name="due"/> (a <see cref="Now"/> value), and then
    /// every <paramref name="period"/> ticks if that is above 0. A repeating timer keeps its phase: one that
    /// fell behind (a long frame) runs once and then on its next tick in step, not once for each it missed.
    /// </summary>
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
        // Cancelled timers' entries wait in the heap until they come to its top, which a live timer due sooner holds
        // off: one made again every frame behind it would grow the heap. A full heap at least half of it cancelled
        // entries is rebuilt from the live timers instead (this one isn't live yet), so only live timers grow it.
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

    /// <summary>Run <paramref name="callback"/> once after <paramref name="delay"/>.</summary>
    public TimerHandle After(TimeSpan delay, Action callback) => Schedule(Now + Ticks(delay), 0, callback);

    /// <summary>Run <paramref name="callback"/> every <paramref name="period"/>, first after one period.</summary>
    public TimerHandle Every(TimeSpan period, Action callback)
    {
        long ticks = Math.Max(1, Ticks(period));
        return Schedule(Now + ticks, ticks, callback);
    }

    /// <summary>Stopwatch ticks in <paramref name="span"/>.</summary>
    public static long Ticks(TimeSpan span) => (long)(span.TotalSeconds * System.Diagnostics.Stopwatch.Frequency);

    internal bool IsCurrent(int slot, int gen) => (uint)slot < (uint)_timerHigh && _timers[slot].Live && _timers[slot].Gen == gen;

    internal void Cancel(int slot, int gen)
    {
        if (!IsCurrent(slot, gen))
        {
            return;
        }

        VerifyAccess();
        Free(slot);
        // Its heap entry stays until it surfaces. A timer cancelled and made again every frame (a caret's
        // blink while typing) would pile them up, so rebuild the heap from the live timers now and then.
        if (++_stale > 32 && _stale > _liveTimers)
        {
            Rebuild();
        }
    }

    // The heap again from the live timers alone, its cancelled entries dropped. Keeps its capacity.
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

    // ---------------------------------------------------------------- running

    /// <summary>
    /// Run the work posted so far and the timers due now. Work posted, and timers made, while this runs
    /// wait for the next pass, so a callback that schedules itself again cannot keep the loop here.
    /// Returns how many callbacks ran.
    /// </summary>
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
        var scope = Scope;
        scope?.Enter();
        try
        {
            for (int n = _posted.Count; n > 0 && _posted.TryDequeue(out var w); n--)
            {
                ran++;
                if (w.Action != null)
                {
                    w.Action();
                }
                else
                {
                    w.Callback!(w.State);
                }
            }
            while (_due.TryPeek(out var e, out long due) && due <= now)
            {
                if (!IsCurrent(e.Slot, e.Gen)) { _due.Dequeue(); if (_stale > 0) { _stale--; } continue; }
                ref var t = ref _timers[e.Slot];
                if (t.Pass > pass)
                {
                    break;   // made during this pass; the heap holds nothing earlier that is older
                }

                _due.Dequeue();
                var callback = t.Callback!;
                if (t.Period > 0)
                {
                    // Re-arm before running, so the callback may cancel it; skip ticks missed while late.
                    t.Due = due + t.Period * (1 + (now - due) / t.Period);
                    _due.Enqueue((e.Slot, e.Gen), t.Due);
                }
                else
                {
                    Free(e.Slot);
                }

                ran++;
                callback();
            }
        }
        finally { scope?.Exit(); }
        return ran;
    }

    // ---------------------------------------------------------------- manual time

    /// <summary>Stop following the clock: <see cref="Now"/> stays at <paramref name="start"/> (the clock's time now, if none) until moved on. For tests.</summary>
    public void UseManualTime(long? start = null)
    {
        VerifyAccess();
        _manual = true;
        _manualNow = start ?? Clock.Now;
    }

    /// <summary>Follow the clock again.</summary>
    public void UseRealTime() => _manual = false;

    /// <summary>Move manual time on by <paramref name="span"/>, running each timer as its time comes, in order.</summary>
    public void AdvanceTime(TimeSpan span)
    {
        if (!_manual)
        {
            throw new InvalidOperationException("Iodine: AdvanceTime needs manual time: call UseManualTime first.");
        }

        long end = _manualNow + Ticks(span);
        // Step to each due time in turn, so a timer sees the time it was due at.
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
        public override void Post(SendOrPostCallback d, object? state) => dispatcher.Post(d, state);

        public override void Send(SendOrPostCallback d, object? state)
        {
            if (dispatcher.CheckAccess()) { d(state); return; }
            dispatcher.InvokeAsync(() => d(state)).GetAwaiter().GetResult();
        }

        public override SynchronizationContext CreateCopy() => this;
    }
}

/// <summary>Code to run around each pass of a dispatcher's due work.</summary>
public interface IDispatchScope
{
    void Enter();
    void Exit();
}

/// <summary>A scheduled timer. Cancelling it, or a stale copy of it, more than once does nothing.</summary>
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

    /// <summary>Whether it will still run: not cancelled, and not a one-shot that has run.</summary>
    public bool IsActive => _dispatcher != null && _dispatcher.IsCurrent(_slot, _gen);

    public void Cancel() => _dispatcher?.Cancel(_slot, _gen);

    public bool Equals(TimerHandle other) => ReferenceEquals(_dispatcher, other._dispatcher) && _slot == other._slot && _gen == other._gen;
    public override bool Equals(object? obj) => obj is TimerHandle h && Equals(h);
    public override int GetHashCode() => HashCode.Combine(_slot, _gen);
    public static bool operator ==(TimerHandle a, TimerHandle b) => a.Equals(b);
    public static bool operator !=(TimerHandle a, TimerHandle b) => !a.Equals(b);
}

/// <summary>Where a <see cref="Easing.Steps"/> easing jumps: CSS's <c>jump-end</c>, <c>jump-start</c>, <c>jump-none</c> and <c>jump-both</c>.</summary>
public enum StepPosition : byte
{
    /// <summary>Holds each step for its whole interval, jumping at its end: the last step is reached only at the end.</summary>
    JumpEnd,
    /// <summary>Jumps at the start of each interval: the first step shows at once.</summary>
    JumpStart,
    /// <summary>Starts at 0 and ends at 1, with no jump at either end (needs two steps or more).</summary>
    JumpNone,
    /// <summary>Jumps at both ends, so neither 0 nor 1 is held except at the very start and end.</summary>
    JumpBoth,
}

/// <summary>
/// A timing curve: CSS's <c>cubic-bezier(x1, y1, x2, y2)</c>, from (0, 0) to (1, 1), or its <c>steps(n, position)</c>
/// (<see cref="Steps"/>). The x control points stay within 0–1; y may go outside it to overshoot.
/// </summary>
public readonly record struct Easing(float X1, float Y1, float X2, float Y2)
{
    /// <summary>The steps it jumps in, for a <see cref="Steps"/> easing; 0 for a curve.</summary>
    public int StepCount { get; private init; }
    /// <summary>Where a <see cref="Steps"/> easing jumps.</summary>
    public StepPosition StepPosition { get; private init; }

    /// <summary>
    /// Jump between <paramref name="count"/> + 1 levels (fewer or more as <paramref name="position"/> says)
    /// instead of moving smoothly: CSS's <c>steps(count, position)</c>.
    /// </summary>
    public static Easing Steps(int count, StepPosition position = StepPosition.JumpEnd)
    {
        if (count < (position == StepPosition.JumpNone ? 2 : 1))
        {
            throw new ArgumentOutOfRangeException(nameof(count), "steps() needs at least one step, and two with JumpNone.");
        }

        return new Easing(0, 0, 1, 1) { StepCount = count, StepPosition = position };
    }

    /// <summary>CSS's <c>step-start</c>: the end value at once.</summary>
    public static readonly Easing StepStart = Steps(1, StepPosition.JumpStart);
    /// <summary>CSS's <c>step-end</c>: the start value until the end.</summary>
    public static readonly Easing StepEnd = Steps(1, StepPosition.JumpEnd);

    public static readonly Easing Linear = new(0, 0, 1, 1);
    /// <summary>CSS's default: a quick start that settles gently.</summary>
    public static readonly Easing Ease = new(0.25f, 0.1f, 0.25f, 1);
    public static readonly Easing EaseIn = new(0.42f, 0, 1, 1);
    public static readonly Easing EaseOut = new(0, 0, 0.58f, 1);
    public static readonly Easing EaseInOut = new(0.42f, 0, 0.58f, 1);

    /// <summary>The curve's progress at time <paramref name="t"/> (0–1).</summary>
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
            return t;   // a straight line
        }
        // Find s with x(s) = t: Newton's method from s = t, then bisection if the slope is too flat.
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
            step = jumps;   // t = 1 lands on the last level, whatever the position
        }

        return step / (float)jumps;
    }

    // One coordinate of the curve with end points 0 and 1: 3(1-s)²s·p1 + 3(1-s)s²·p2 + s³.
    static float Bezier(float s, float p1, float p2) => ((1 - 3 * p2 + 3 * p1) * s + (3 * p2 - 6 * p1)) * s * s + 3 * p1 * s;
    static float Slope(float s, float p1, float p2) => 3 * (1 - 3 * p2 + 3 * p1) * s * s + 2 * (3 * p2 - 6 * p1) * s + 3 * p1;
}
