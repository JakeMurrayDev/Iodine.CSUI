using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>Something advanced once a frame while it runs: an animated value, or a per-frame callback.</summary>
internal interface IAnimation
{
    /// <summary>Its place in the animator's list, or -1 when not running.</summary>
    int Slot { get; set; }

    /// <summary>Advance to <paramref name="now"/>. Returns false once it has finished.</summary>
    bool Tick(long now);
}

/// <summary>
/// The animations running on a thread. A window ticks them at the start of each frame it draws, in one
/// batch, and asks for another frame while any run; with none running, an idle window sleeps.
/// </summary>
internal sealed class Animator
{
    [ThreadStatic] static Animator? t_current;
    public static Animator Current => t_current ??= new Animator();

    IAnimation?[] _active = new IAnimation?[16];
    int _count;
    long _lastTick = long.MinValue;

    public bool HasActive => _count > 0;
    public int Count => _count;

    public void Start(IAnimation a)
    {
        if (a.Slot >= 0)
        {
            return;
        }

        if (_count == _active.Length)
        {
            Array.Resize(ref _active, _count * 2);
        }

        a.Slot = _count;
        _active[_count++] = a;
    }

    public void Stop(IAnimation a)
    {
        int i = a.Slot;
        if (i < 0)
        {
            return;
        }

        var last = _active[--_count]!;
        _active[i] = last;
        last.Slot = i;
        _active[_count] = null;
        a.Slot = -1;
    }

    /// <summary>Advance every running animation to <paramref name="now"/>, once per time: windows drawing in the same pass share a tick.</summary>
    public void Tick(long now)
    {
        if (_count == 0 || now == _lastTick)
        {
            return;
        }

        _lastTick = now;
        using (Reactive.BatchScope())
        {
            // Backwards, so one that finishes can be replaced by the last without being skipped.
            for (int i = _count - 1; i >= 0; i--)
            {
                if (i >= _count)
                {
                    continue;   // a tick stopped others
                }

                var a = _active[i]!;
                if (!a.Tick(now) && a.Slot >= 0)
                {
                    Stop(a);
                }
            }
        }
    }
}

/// <summary>How a spring moves: its stiffness, its damping and the mass it moves.</summary>
/// <param name="Stiffness">How hard it pulls toward the target.</param>
/// <param name="Damping">How much it resists moving; low damping bounces past the target.</param>
/// <param name="Mass">How heavy the value is: more mass is slower to start and to stop.</param>
/// <param name="Precision">How close to the target, and how slow, counts as at rest (in the value's units).</param>
public readonly record struct SpringOptions(float Stiffness = 170, float Damping = 26, float Mass = 1, float Precision = 0.001f)
{
    /// <summary>Quick, with no bounce to speak of.</summary>
    public static readonly SpringOptions Default = new(170, 26);
    /// <summary>Slow and soft.</summary>
    public static readonly SpringOptions Gentle = new(120, 14);
    /// <summary>Bounces past the target a few times.</summary>
    public static readonly SpringOptions Wobbly = new(180, 12);
    /// <summary>Fast and firm.</summary>
    public static readonly SpringOptions Stiff = new(210, 20);
}

/// <summary>
/// A value that moves to a new target over time instead of jumping: by a timing curve over a duration
/// (<see cref="AnimateTo"/>), or as a spring (<see cref="SpringTo"/>). Reading <see cref="Value"/> inside a
/// computation subscribes to it, like a signal's, so a binding to it follows every frame of the motion.
/// <para>It works for <c>float</c>, <c>double</c>, <see cref="Point"/>, <see cref="Size"/>, <see cref="Bounds"/>
/// and <see cref="Rgba"/> values. Colours move with premultiplied alpha, so a fade from transparent does not
/// pass through grey.</para>
/// <para>A new target mid-motion starts from where the value is: a curve starts over from there, and a
/// spring keeps its speed. Each frame of motion costs one signal write and allocates nothing.</para>
/// </summary>
public sealed class Animated<T> : IAnimation where T : struct
{
    enum Mode : byte { Still, Curve, Spring }

    readonly Signal<T> _value;
    readonly Dispatcher _dispatcher = Dispatcher.Current;
    Vector4 _from, _to, _current, _velocity;
    long _start, _durationTicks, _last;
    Easing _easing;
    SpringOptions _spring;
    Mode _mode;
    int _slot = -1;

    public Animated(T initial)
    {
        if (!Vec.Supports)
        {
            throw new NotSupportedException($"Iodine: Animated<{typeof(T)}>: only float, double, Point, Size, Bounds and Rgba values animate.");
        }

        _value = new Signal<T>(initial);
        _current = _to = Vec.To(initial);
    }

    /// <summary>The value now. Reading it inside a computation subscribes to it.</summary>
    public T Value => _value.Value;

    /// <summary>The value now, without subscribing.</summary>
    public T Peek() => _value.Peek();

    /// <summary>Where it is going (or is, when still).</summary>
    public T Target => Vec.From(_to);

    /// <summary>Whether it is moving.</summary>
    public bool IsAnimating => _mode != Mode.Still;

    /// <summary>Jump to <paramref name="value"/>, stopping any motion.</summary>
    public void Set(T value)
    {
        Stop();
        _current = _to = Vec.To(value);
        _velocity = default;
        _value.Set(value);
    }

    /// <summary>Move to <paramref name="target"/> over <paramref name="duration"/>, along <paramref name="easing"/> (CSS's <c>ease</c> if none).</summary>
    public void AnimateTo(T target, TimeSpan duration, Easing? easing = null)
    {
        var to = Vec.To(target);
        if (duration <= TimeSpan.Zero) { Set(target); return; }
        if (to == _to && _mode == Mode.Curve)
        {
            return;   // already going there
        }

        _from = _current;
        _to = to;
        _velocity = default;
        _start = _dispatcher.Now;
        _durationTicks = Dispatcher.Ticks(duration);
        _easing = easing ?? Easing.Ease;
        _mode = Mode.Curve;
        if (_from == _to) { Stop(); return; }
        Animator.Current.Start(this);
    }

    /// <summary>Move to <paramref name="target"/> as a spring would, keeping any speed it has (<see cref="SpringOptions.Default"/> if none given).</summary>
    public void SpringTo(T target, SpringOptions? spring = null)
    {
        _to = Vec.To(target);
        _spring = spring ?? SpringOptions.Default;
        if (_mode != Mode.Spring)
        {
            _last = _dispatcher.Now;
        }

        _mode = Mode.Spring;
        if (_current == _to && _velocity == Vector4.Zero) { Stop(); return; }
        Animator.Current.Start(this);
    }

    /// <summary>Stop where it is.</summary>
    public void Stop()
    {
        _mode = Mode.Still;
        _velocity = default;
        Animator.Current.Stop(this);
    }

    int IAnimation.Slot { get => _slot; set => _slot = value; }

    bool IAnimation.Tick(long now)
    {
        bool done;
        if (_mode == Mode.Curve)
        {
            double t = (now - _start) / (double)_durationTicks;
            done = t >= 1;
            _current = done ? _to : Vector4.Lerp(_from, _to, _easing.Evaluate((float)Math.Max(0, t)));
        }
        else if (_mode == Mode.Spring)
        {
            // Semi-implicit Euler in steps of at most 1/240 s, which stays stable for any sensible spring.
            // A stall (a long frame, a sleeping window) moves it at most 1/15 s, so it never leaps.
            double dt = Math.Min((now - _last) / (double)Stopwatch.Frequency, 1 / 15.0);
            _last = now;
            int steps = (int)Math.Ceiling(dt * 240);
            float h = steps > 0 ? (float)(dt / steps) : 0;
            var s = _spring;
            var x = _current;
            var v = _velocity;
            for (int i = 0; i < steps; i++)
            {
                var a = (-s.Stiffness * (x - _to) - s.Damping * v) / s.Mass;
                v += a * h;
                x += v * h;
            }
            done = MaxAbs(x - _to) < s.Precision && MaxAbs(v) < s.Precision;
            _current = done ? _to : x;
            _velocity = done ? default : v;
        }
        else
        {
            return false;
        }

        if (done)
        {
            _mode = Mode.Still;
        }

        _value.Set(Vec.From(_current));
        return !done;
    }

    static float MaxAbs(Vector4 v)
    {
        var a = Vector4.Abs(v);
        return MathF.Max(MathF.Max(a.X, a.Y), MathF.Max(a.Z, a.W));
    }

    /// <summary>The value as up to four floats to move between, and back. The type tests fold away for each <typeparamref name="T"/>.</summary>
    static class Vec
    {
        public static bool Supports =>
            typeof(T) == typeof(float) || typeof(T) == typeof(double) || typeof(T) == typeof(Point)
            || typeof(T) == typeof(Size) || typeof(T) == typeof(Bounds) || typeof(T) == typeof(Rgba);

        public static Vector4 To(T value)
        {
            if (typeof(T) == typeof(float))
            {
                return new Vector4(Unsafe.As<T, float>(ref value), 0, 0, 0);
            }

            if (typeof(T) == typeof(double))
            {
                return new Vector4((float)Unsafe.As<T, double>(ref value), 0, 0, 0);
            }

            if (typeof(T) == typeof(Point)) { var p = Unsafe.As<T, Point>(ref value); return new Vector4(p.X, p.Y, 0, 0); }
            if (typeof(T) == typeof(Size)) { var z = Unsafe.As<T, Size>(ref value); return new Vector4(z.Width, z.Height, 0, 0); }
            if (typeof(T) == typeof(Bounds)) { var b = Unsafe.As<T, Bounds>(ref value); return new Vector4(b.X, b.Y, b.Width, b.Height); }
            if (typeof(T) == typeof(Rgba)) { var c = Unsafe.As<T, Rgba>(ref value); return new Vector4(c.R * c.A, c.G * c.A, c.B * c.A, c.A); }
            throw new NotSupportedException();
        }

        public static T From(Vector4 v)
        {
            if (typeof(T) == typeof(float)) { float f = v.X; return Unsafe.As<float, T>(ref f); }
            if (typeof(T) == typeof(double)) { double d = v.X; return Unsafe.As<double, T>(ref d); }
            if (typeof(T) == typeof(Point)) { var p = new Point(v.X, v.Y); return Unsafe.As<Point, T>(ref p); }
            if (typeof(T) == typeof(Size)) { var z = new Size(v.X, v.Y); return Unsafe.As<Size, T>(ref z); }
            if (typeof(T) == typeof(Bounds)) { var b = new Bounds(v.X, v.Y, v.Z, v.W); return Unsafe.As<Bounds, T>(ref b); }
            if (typeof(T) == typeof(Rgba))
            {
                // A spring may overshoot past opaque or past black: keep the colour a colour.
                float a = Math.Clamp(v.W, 0, 1);
                var c = a > 0
                    ? new Rgba(Math.Clamp(v.X / a, 0, 1), Math.Clamp(v.Y / a, 0, 1), Math.Clamp(v.Z / a, 0, 1), a)
                    : default;
                return Unsafe.As<Rgba, T>(ref c);
            }
            throw new NotSupportedException();
        }
    }
}

/// <summary>A callback run every frame until disposed; see <see cref="UI.EveryFrame"/>.</summary>
public sealed class FrameCallback : IAnimation, IDisposable
{
    readonly Action<TimeSpan> _callback;
    readonly Owner _owner;   // where it was made: its errors go to the boundary above; default when made outside any
    long _last;
    int _slot = -1;
    bool _disposed;

    internal FrameCallback(Action<TimeSpan> callback)
    {
        _callback = callback;
        _owner = Graph.Current.CurrentOwnerHandle;
        _last = Dispatcher.Current.Now;
        Animator.Current.Start(this);
    }

    int IAnimation.Slot { get => _slot; set => _slot = value; }

    bool IAnimation.Tick(long now)
    {
        if (_disposed)
        {
            return false;
        }

        var elapsed = TimeSpan.FromSeconds((now - _last) / (double)Stopwatch.Frequency);
        _last = now;
        if (_owner.Id == 0)
        {
            _callback(elapsed);
        }
        else
        {
            Graph.Current.RunAs(_owner, _callback, elapsed);
        }

        return !_disposed;
    }

    /// <summary>Whether it runs each frame: made running, until paused or disposed.</summary>
    public bool IsRunning => _slot >= 0;

    /// <summary>Stop calling it until <see cref="Resume"/>, keeping it for later: pausing and resuming allocate nothing.</summary>
    public void Pause() => Animator.Current.Stop(this);

    /// <summary>Call it again from the next frame; the time it is given counts from now.</summary>
    public void Resume()
    {
        if (_disposed || _slot >= 0)
        {
            return;
        }

        _last = Dispatcher.Current.Now;
        Animator.Current.Start(this);
    }

    public void Dispose()
    {
        _disposed = true;
        Animator.Current.Stop(this);
    }
}

/// <summary>Where a <see cref="Resource{T}"/> stands.</summary>
public enum ResourceState : byte
{
    /// <summary>Not asked for yet: the source is <c>null</c>.</summary>
    Unresolved,
    /// <summary>The first load is under way.</summary>
    Pending,
    /// <summary>Loaded.</summary>
    Ready,
    /// <summary>Loading again, the last value still held.</summary>
    Refreshing,
    /// <summary>The last load failed; <see cref="Resource{T}.Error"/> says why.</summary>
    Errored,
}

/// <summary>
/// Data loaded asynchronously, as signals: <see cref="Value"/>, <see cref="Loading"/>, <see cref="Error"/>
/// and <see cref="State"/>. It loads when made and again whenever its source changes, cancelling a load
/// still under way, and a load that was overtaken never lands. The result is applied on the UI thread
/// whatever thread the task finishes on. Disposing the owner it was made in cancels it.
/// </summary>
public sealed class Resource<T>
{
    readonly Signal<T?> _value;
    readonly Signal<ResourceState> _state = new(ResourceState.Unresolved);
    readonly Signal<Exception?> _error = new(null);
    readonly Dispatcher _dispatcher = Dispatcher.Current;
    Func<CancellationToken, Task<T>>? _load;   // the load for the current source, or null while there is none
    CancellationTokenSource? _cancel;
    List<SuspenseSegment>? _holding;   // loading boundaries held up by a read during the first load
    int _version;
    bool _disposed;

    internal Resource(T? initial) => _value = new Signal<T?>(initial);

    /// <summary>
    /// The last value loaded (or the initial one), kept while loading again. Read during the first load, it holds
    /// up the nearest loading boundary (<see cref="NodeExtensions.Suspense"/>) until the load is over. After a
    /// failed load, reading it throws the load's error, so the nearest error boundary shows it. To handle the
    /// failure here instead, read <see cref="State"/> or <see cref="Error"/> first; <see cref="Latest"/> gives the
    /// value whatever the state, and holds nothing up.
    /// </summary>
    public T? Value
    {
        get
        {
            var state = _state.Value;
            if (state == ResourceState.Errored)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(_error.Peek()!);
            }

            if (state == ResourceState.Pending)
            {
                HoldUp();
            }

            return _value.Value;
        }
    }

    /// <summary>Hold up the loading boundary nearest the code reading the value, once, until the first load is over.</summary>
    void HoldUp()
    {
        if (Graph.Current.FindContext(ContextFrame.SuspenseKey) is not SuspenseSegment boundary)
        {
            return;
        }

        var holding = _holding ??= new List<SuspenseSegment>(1);
        if (holding.Contains(boundary))
        {
            return;
        }

        holding.Add(boundary);
        boundary.Wait();
    }

    /// <summary>The first load is over (landed, failed, cancelled or dropped): let the boundaries it held up go.</summary>
    void LetGo()
    {
        if (_holding is not { Count: > 0 } holding)
        {
            return;
        }

        for (int i = 0; i < holding.Count; i++)
        {
            holding[i].Done();
        }

        holding.Clear();
    }

    /// <summary>The last value loaded (or the initial one), whatever the state: it never throws.</summary>
    public T? Latest => _value.Value;

    /// <summary>Whether a load is under way.</summary>
    public bool Loading => _state.Value is ResourceState.Pending or ResourceState.Refreshing;

    /// <summary>Why the last load failed, or null.</summary>
    public Exception? Error => _error.Value;

    public ResourceState State => _state.Value;

    /// <summary>Load again from the same source.</summary>
    public void Refetch() => Load(_load);

    /// <summary>Set the value by hand (an optimistic update, say), as if loaded.</summary>
    public void Mutate(T value)
    {
        _version++;
        _cancel?.Cancel();
        using (Reactive.BatchScope())
        {
            _value.Set(value);
            _error.Set(null);
            _state.Set(ResourceState.Ready);
            LetGo();
        }
    }

    internal void Load(Func<CancellationToken, Task<T>>? load)
    {
        if (_disposed)
        {
            return;
        }

        _load = load;
        int version = ++_version;
        _cancel?.Cancel();
        _cancel?.Dispose();
        _cancel = null;
        if (load is null)
        {
            using (Reactive.BatchScope())
            {
                _state.Set(ResourceState.Unresolved);
                LetGo();
            }
            return;
        }
        var cancel = _cancel = new CancellationTokenSource();
        Task<T> task;
        using (Reactive.BatchScope())
        {
            _state.Set(_state.Peek() is ResourceState.Ready or ResourceState.Refreshing ? ResourceState.Refreshing : ResourceState.Pending);
            _error.Set(null);
        }
        try { task = Reactive.Untrack(() => load(cancel.Token)); }
        catch (Exception e) { task = Task.FromException<T>(e); }
        if (task.IsCompleted) { Land(version, task); return; }
        task.ConfigureAwait(false).GetAwaiter().UnsafeOnCompleted(() => _dispatcher.Post(() => Land(version, task)));
    }

    void Land(int version, Task<T> task)
    {
        if (_disposed || version != _version)
        {
            return;   // overtaken by a newer load
        }

        using (Reactive.BatchScope())
        {
            if (task.IsCompletedSuccessfully)
            {
                _value.Set(task.Result);
                _state.Set(ResourceState.Ready);
            }
            else if (task.IsCanceled)
            {
                _state.Set(_value.Peek() is null ? ResourceState.Unresolved : ResourceState.Ready);
            }
            else
            {
                _error.Set(task.Exception!.InnerExceptions.Count == 1 ? task.Exception.InnerException : task.Exception);
                _state.Set(ResourceState.Errored);
            }
            LetGo();
        }
    }

    internal void Dispose()
    {
        _disposed = true;
        LetGo();
        _cancel?.Cancel();
        _cancel?.Dispose();
        _cancel = null;
    }
}

public static partial class UI
{
    /// <summary>
    /// Run <paramref name="action"/> once after <paramref name="delay"/>, unless the owner it was made in is
    /// disposed first. It runs as if inside that owner: an error goes to the nearest error boundary above it.
    /// </summary>
    public static TimerHandle After(TimeSpan delay, Action action) => Owned(delay, action, repeat: false);

    /// <summary>
    /// Run <paramref name="action"/> every <paramref name="period"/> until cancelled or the owner it was made in
    /// is disposed. It runs as if inside that owner: an error goes to the nearest error boundary above it.
    /// </summary>
    public static TimerHandle Every(TimeSpan period, Action action) => Owned(period, action, repeat: true);

    static TimerHandle Owned(TimeSpan time, Action action, bool repeat)
    {
        var owner = Graph.Current.CurrentOwnerHandle;
        var dispatcher = Dispatcher.Current;
        if (owner.Id == 0)
        {
            return repeat ? dispatcher.Every(time, action) : dispatcher.After(time, action);
        }

        var timer = new OwnedTimer(owner, action);
        timer.Handle = repeat ? dispatcher.Every(time, timer.Run) : dispatcher.After(time, timer.Run);
        Reactive.OnCleanup(timer, static t => ((OwnedTimer)t).Handle.Cancel());
        return timer.Handle;
    }

    /// <summary>
    /// A timer to start, stop and start again as often as needed, as a press-and-hold repeat is: made once, it allocates
    /// nothing per start. <paramref name="tick"/> runs as if inside the owner it was made in, and the timer stops for good
    /// when that owner is disposed.
    /// </summary>
    public static Ticker Ticker(Action tick)
    {
        var ticker = new Ticker(Graph.Current.CurrentOwnerHandle, tick);
        if (ticker.Owner.Id != 0)
        {
            Reactive.OnCleanup(ticker, static t => ((Ticker)t).Dispose());
        }

        return ticker;
    }

    /// <summary>A timer made inside an owner: it runs as if inside it, and goes when it does.</summary>
    sealed class OwnedTimer(Owner owner, Action action)
    {
        public TimerHandle Handle;
        public void Run() => Graph.Current.RunAs(owner, static a => a(), action);
    }

    /// <summary>A value that animates when told to; see <see cref="Animated{T}"/>.</summary>
    public static Animated<T> Animated<T>(T initial) where T : struct => new(initial);

    /// <summary>
    /// A value that follows <paramref name="target"/>: whenever what the target reads changes, it moves to the
    /// new value over <paramref name="duration"/> along <paramref name="easing"/> (CSS's <c>ease</c> if none).
    /// It starts at the target's first value. Make it once, where the component is built, and read it in
    /// bindings: <c>var bg = UI.Tween(() => hovered.Value ? hot : cold, duration);</c> then
    /// <c>.Bg(() => bg.Value)</c>. (Made inside a binding, it would be made anew each time the binding re-runs.)
    /// </summary>
    public static Animated<T> Tween<T>(Func<T> target, TimeSpan duration, Easing? easing = null) where T : struct
    {
        var a = new Animated<T>(Reactive.Untrack(target));
        bool first = true;
        Reactive.Effect(() =>
        {
            var to = target();
            if (first) { first = false; return; }
            a.AnimateTo(to, duration, easing);
        });
        Stopped(a);
        return a;
    }

    /// <summary>A value that follows <paramref name="target"/> as a spring: see <see cref="Tween{T}"/> and <see cref="SpringOptions"/>.</summary>
    public static Animated<T> Spring<T>(Func<T> target, SpringOptions? spring = null) where T : struct
    {
        var a = new Animated<T>(Reactive.Untrack(target));
        bool first = true;
        Reactive.Effect(() =>
        {
            var to = target();
            if (first) { first = false; return; }
            a.SpringTo(to, spring);
        });
        Stopped(a);
        return a;
    }

    static void Stopped<T>(Animated<T> a) where T : struct
    {
        if (Graph.Current.CurrentOwner != 0)
        {
            Reactive.OnCleanup(a, static s => ((Animated<T>)s).Stop());
        }
    }

    /// <summary>
    /// How many frames this thread's windows have drawn. Something set now is first seen in the frame drawn next: a
    /// change that must be seen for a frame before it is undone (a style a transition moves from) notes this count,
    /// and undoes it at a frame when the count has moved on.
    /// </summary>
    public static long FramesDrawn => SignalWindow.FramesDrawn;

    /// <summary>
    /// How many frames this thread's windows have run, whether they drew or had nothing new to draw. Something set now
    /// has been shown, or changed nothing on screen, once this count has moved on: what waits on a change being seen
    /// waits on this, so a change that shows nothing doesn't wait for ever.
    /// </summary>
    public static long FramesRun => SignalWindow.FramesRun;

    /// <summary>
    /// Run <paramref name="callback"/> at the start of every frame, with the time since the last (the first
    /// time, since it was made), until disposed or the owner it was made in is. While it runs, windows draw
    /// every frame.
    /// </summary>
    public static FrameCallback EveryFrame(Action<TimeSpan> callback)
    {
        var f = new FrameCallback(callback);
        if (Graph.Current.CurrentOwner != 0)
        {
            Reactive.OnCleanup(f, static s => ((FrameCallback)s).Dispose());
        }

        return f;
    }

    /// <summary>
    /// Load data asynchronously when made, and again whenever <paramref name="source"/> changes (a <c>null</c>
    /// source waits). <paramref name="fetch"/> gets the source and a token cancelled when a newer load
    /// starts or the owner is disposed.
    /// </summary>
    public static Resource<T> Resource<TSource, T>(Func<TSource?> source, Func<TSource, CancellationToken, Task<T>> fetch, T? initial = default)
    {
        var r = new Resource<T>(initial);
        Reactive.Effect(() =>
        {
            var s = source();
            Reactive.Untrack(() => r.Load(s is null ? null : ct => fetch(s, ct)));
        });
        if (Graph.Current.CurrentOwner != 0)
        {
            Reactive.OnCleanup(r, static s => ((Resource<T>)s).Dispose());
        }

        return r;
    }

    /// <summary>Load data asynchronously once, when made; <see cref="Resource{T}.Refetch"/> loads it again.</summary>
    public static Resource<T> Resource<T>(Func<CancellationToken, Task<T>> fetch, T? initial = default)
    {
        var r = new Resource<T>(initial);
        r.Load(fetch);
        if (Graph.Current.CurrentOwner != 0)
        {
            Reactive.OnCleanup(r, static s => ((Resource<T>)s).Dispose());
        }

        return r;
    }
}

/// <summary>
/// A timer started and stopped as often as needed, without allocating; made by <see cref="UI.Ticker"/>. It runs its tick
/// once after a delay, and then, if given a period, every period until stopped.
/// </summary>
public sealed class Ticker
{
    readonly Action _tick, _run;
    readonly Dispatcher _dispatcher = Dispatcher.Current;
    internal readonly Owner Owner;
    TimerHandle _handle;
    bool _disposed;

    internal Ticker(Owner owner, Action tick)
    {
        Owner = owner;
        _tick = tick;
        _run = Run;
    }

    /// <summary>Whether it is waiting to tick.</summary>
    public bool IsRunning => _handle.IsActive;

    /// <summary>
    /// Start it over: tick after <paramref name="delay"/>, then every <paramref name="period"/> if that is above zero.
    /// One already waiting is stopped first. A ticker whose owner is gone stays stopped.
    /// </summary>
    public void Start(TimeSpan delay, TimeSpan period = default)
    {
        _handle.Cancel();
        if (_disposed)
        {
            return;
        }

        long ticks = period > TimeSpan.Zero ? Math.Max(1, Dispatcher.Ticks(period)) : 0;
        _handle = _dispatcher.Schedule(_dispatcher.Now + Math.Max(0, Dispatcher.Ticks(delay)), ticks, _run);
    }

    /// <summary>Stop it; <see cref="Start"/> starts it again.</summary>
    public void Stop() => _handle.Cancel();

    internal void Dispose()
    {
        _disposed = true;
        _handle.Cancel();
    }

    void Run()
    {
        if (Owner.Id == 0)
        {
            _tick();
        }
        else
        {
            Graph.Current.RunAs(Owner, static a => a(), _tick);
        }
    }
}
