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

    /// <summary>The signal it writes, or <see langword="null"/> if it does something else.</summary>
    object? Signal => null;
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
    int _ticks;

    public bool HasActive => _count > 0;
    public int Count => _count;

    /// <summary>The number of the tick that is running, with what its writes run, or 0 between ticks.</summary>
    public int Running { get; private set; }

    /// <summary>Whether something moves still, and <paramref name="tick"/>, the <see cref="Running"/> of some change, is that of the last tick.</summary>
    public bool WasLast(int tick) => _count > 0 && tick != 0 && tick == _ticks;

    /// <summary>Whether an animation that runs writes <paramref name="signal"/>.</summary>
    public bool Moves(object signal)
    {
        for (int i = 0; i < _count; i++)
        {
            if (_active[i]!.Signal == signal)
            {
                return true;
            }
        }

        return false;
    }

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
        Running = ++_ticks;
        try
        {
            using (Reactive.BatchScope())
            {
                for (int i = _count - 1; i >= 0; i--)
                {
                    if (i >= _count)
                    {
                        continue;
                    }

                    var a = _active[i]!;
                    if (!a.Tick(now) && a.Slot >= 0)
                    {
                        Stop(a);
                    }
                }
            }
        }
        finally { Running = 0; }
    }
}

/// <summary>Represents how a spring moves: its stiffness, its damping and the mass it moves.</summary>
/// <param name="Stiffness">How hard the spring pulls toward the target.</param>
/// <param name="Damping">How much it resists moving; low damping bounces past the target.</param>
/// <param name="Mass">How heavy the value is: more mass is slower to start and to stop.</param>
/// <param name="Precision">How close to the target, and how slow, counts as at rest, in the value's units.</param>
/// <remarks>A spring moves in steps of at most 1/240 s, and at most 1/15 s after a stall, so it never leaps.</remarks>
public readonly record struct SpringOptions(float Stiffness = 170, float Damping = 26, float Mass = 1, float Precision = 0.001f)
{
    /// <summary>Represents a quick spring with no bounce to speak of.</summary>
    public static readonly SpringOptions Default = new(170, 26);

    /// <summary>Represents a slow, soft spring.</summary>
    public static readonly SpringOptions Gentle = new(120, 14);

    /// <summary>Represents a spring that bounces past the target a few times.</summary>
    public static readonly SpringOptions Wobbly = new(180, 12);

    /// <summary>Represents a fast, firm spring.</summary>
    public static readonly SpringOptions Stiff = new(210, 20);
}

/// <summary>
/// Represents a value that moves to a new target over time instead of jumping: by a timing curve over a duration
/// (<see cref="AnimateTo"/>), or as a spring (<see cref="SpringTo"/>).
/// </summary>
/// <typeparam name="T">The type of the value: <see cref="float"/>, <see cref="double"/>, <see cref="Point"/>,
/// <see cref="Size"/>, <see cref="Bounds"/> or <see cref="Rgba"/>.</typeparam>
/// <remarks>
/// <para>Reading <see cref="Value"/> inside a computation subscribes to it, like a signal's, so a binding to it follows
/// every frame of the motion. Colours move with premultiplied alpha, so a fade from transparent does not pass through
/// grey.</para>
/// <para>A new target mid-motion starts from where the value is: a curve starts over from there, and a spring keeps its
/// speed. Each frame of motion costs one signal write and allocates nothing.</para>
/// </remarks>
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

    /// <summary>Whether the motion starts from or goes to a color sRGB doesn't have. If not, a bounce past an end stays in sRGB.</summary>
    bool _wide;
    int _slot = -1;

    /// <summary>Initializes a new instance of the <see cref="Animated{T}"/> class.</summary>
    /// <param name="initial">The value to start at, still.</param>
    /// <exception cref="NotSupportedException"><typeparamref name="T"/> is not one of the types that
    /// animate.</exception>
    public Animated(T initial)
    {
        if (!Vec.Supports)
        {
            throw new NotSupportedException($"Iodine: Animated<{typeof(T)}>: only float, double, Point, Size, Bounds and Rgba values animate.");
        }

        _value = new Signal<T>(initial);
        _current = _to = Vec.To(initial);
        _wide = Vec.IsWide(initial);
    }

    /// <summary>Gets the value now.</summary>
    /// <value>The value. Reading it inside a computation subscribes the computation.</value>
    public T Value => _value.Value;

    /// <summary>Returns the value now, without subscribing.</summary>
    /// <returns>The value.</returns>
    public T Peek() => _value.Peek();

    /// <summary>Gets where the value is going, or where it is when still.</summary>
    /// <value>The target.</value>
    public T Target => Vec.From(_to, _wide);

    /// <summary>Gets a value indicating whether the value is moving.</summary>
    /// <value><see langword="true"/> if it is moving toward its target; otherwise, <see langword="false"/>.</value>
    public bool IsAnimating => _mode != Mode.Still;

    /// <summary>Jumps to <paramref name="value"/>, stopping any motion.</summary>
    /// <param name="value">The new value.</param>
    public void Set(T value)
    {
        Stop();
        _current = _to = Vec.To(value);
        _wide = Vec.IsWide(value);
        _velocity = default;
        _value.Set(value);
    }

    /// <summary>
    /// Moves to <paramref name="target"/> over <paramref name="duration"/>, along <paramref name="easing"/>.
    /// </summary>
    /// <param name="target">The value to move to.</param>
    /// <param name="duration">How long the move takes.</param>
    /// <param name="easing">The timing curve, or <see langword="null"/> for <see cref="Easing.Ease"/>, CSS's
    /// <c>ease</c>.</param>
    public void AnimateTo(T target, TimeSpan duration, Easing? easing = null)
    {
        var to = Vec.To(target);
        if (duration <= TimeSpan.Zero) { Set(target); return; }
        if (to == _to && _mode == Mode.Curve)
        {
            return;
        }

        _from = _current;
        _to = to;
        _wide = Vec.IsWide(target) || Vec.IsWide(_value.Peek());
        _velocity = default;
        _start = _dispatcher.Now;
        _durationTicks = Dispatcher.Ticks(duration);
        _easing = easing ?? Easing.Ease;
        _mode = Mode.Curve;
        if (_from == _to) { Stop(); return; }
        Animator.Current.Start(this);
    }

    /// <summary>Moves to <paramref name="target"/> as a spring would, keeping any speed the value has.</summary>
    /// <param name="target">The value to move to.</param>
    /// <param name="spring">How the spring moves, or <see langword="null"/> for
    /// <see cref="SpringOptions.Default"/>.</param>
    public void SpringTo(T target, SpringOptions? spring = null)
    {
        _to = Vec.To(target);
        _wide = Vec.IsWide(target) || Vec.IsWide(_value.Peek());
        _spring = spring ?? SpringOptions.Default;
        if (_mode != Mode.Spring)
        {
            _last = _dispatcher.Now;
        }

        _mode = Mode.Spring;
        if (_current == _to && _velocity == Vector4.Zero) { Stop(); return; }
        Animator.Current.Start(this);
    }

    /// <summary>Moves to <paramref name="target"/> as a spring would, setting out at a speed: what a finger was dragging goes on as it lets go.</summary>
    /// <param name="target">The value to move to.</param>
    /// <param name="speed">How fast it goes at first, in the value's own units a second, as <see cref="PanEvent.Velocity"/> gives a finger's.</param>
    /// <param name="spring">How the spring moves, or <see langword="null"/> for
    /// <see cref="SpringOptions.Default"/>.</param>
    public void SpringOn(T target, T speed, SpringOptions? spring = null)
    {
        _velocity = Vec.To(speed);
        SpringTo(target, spring);
    }

    /// <summary>Stops where the value is.</summary>
    public void Stop()
    {
        _mode = Mode.Still;
        _velocity = default;
        Animator.Current.Stop(this);
    }

    int IAnimation.Slot { get => _slot; set => _slot = value; }
    object IAnimation.Signal => _value;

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
            bool moves = MaxAbs(x - _to) >= s.Precision || MaxAbs(v) >= s.Precision;
            done = !moves;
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

        _value.Set(Vec.From(_current, _wide));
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

        public static bool IsWide(T value) => typeof(T) == typeof(Rgba) && Unsafe.As<T, Rgba>(ref value).IsWide;

        public static T From(Vector4 v, bool wide)
        {
            if (typeof(T) == typeof(float)) { float f = v.X; return Unsafe.As<float, T>(ref f); }
            if (typeof(T) == typeof(double)) { double d = v.X; return Unsafe.As<double, T>(ref d); }
            if (typeof(T) == typeof(Point)) { var p = new Point(v.X, v.Y); return Unsafe.As<Point, T>(ref p); }
            if (typeof(T) == typeof(Size)) { var z = new Size(v.X, v.Y); return Unsafe.As<Size, T>(ref z); }
            if (typeof(T) == typeof(Bounds)) { var b = new Bounds(v.X, v.Y, v.Z, v.W); return Unsafe.As<Bounds, T>(ref b); }
            if (typeof(T) == typeof(Rgba))
            {
                float a = Math.Clamp(v.W, 0, 1);
                var c = a <= 0 ? default
                    : wide ? new Rgba(v.X / a, v.Y / a, v.Z / a, a)
                    : new Rgba(Math.Clamp(v.X / a, 0, 1), Math.Clamp(v.Y / a, 0, 1), Math.Clamp(v.Z / a, 0, 1), a);
                return Unsafe.As<Rgba, T>(ref c);
            }
            throw new NotSupportedException();
        }
    }
}

/// <summary>Represents a callback run every frame until disposed; see <see cref="UI.EveryFrame"/>.</summary>
public sealed class FrameCallback : IAnimation, IDisposable
{
    readonly Action<TimeSpan> _callback;
    readonly Owner _owner;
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

    /// <summary>Gets a value indicating whether the callback runs each frame.</summary>
    /// <value><see langword="true"/> from when it is made until it is paused or disposed; otherwise,
    /// <see langword="false"/>.</value>
    public bool IsRunning => _slot >= 0;

    /// <summary>Stops calling the callback until <see cref="Resume"/>, keeping it for later.</summary>
    /// <remarks>Pausing and resuming allocate nothing.</remarks>
    public void Pause() => Animator.Current.Stop(this);

    /// <summary>Calls the callback again from the next frame.</summary>
    /// <remarks>The time it is given counts from now.</remarks>
    public void Resume()
    {
        if (_disposed || _slot >= 0)
        {
            return;
        }

        _last = Dispatcher.Current.Now;
        Animator.Current.Start(this);
    }

    /// <inheritdoc />
    /// <remarks>Disposing the callback stops it for good.</remarks>
    public void Dispose()
    {
        _disposed = true;
        Animator.Current.Stop(this);
        Graph.Current.RemoveCleanup(_owner, this);
    }
}

/// <summary>Specifies where a <see cref="Resource{T}"/> stands.</summary>
public enum ResourceState : byte
{
    /// <summary>Specifies a resource not asked for yet: its source is <see langword="null"/>.</summary>
    Unresolved,
    /// <summary>Specifies that the first load is under way.</summary>
    Pending,
    /// <summary>Specifies a loaded resource.</summary>
    Ready,
    /// <summary>Specifies a resource loading again, the last value still held.</summary>
    Refreshing,
    /// <summary>Specifies that the last load failed; <see cref="Resource{T}.Error"/> says why.</summary>
    Errored,
}

/// <summary>
/// Represents data loaded asynchronously, as signals: <see cref="Value"/>, <see cref="Loading"/>, <see cref="Error"/>
/// and <see cref="State"/>.
/// </summary>
/// <typeparam name="T">The type of the data.</typeparam>
/// <remarks>
/// It loads when made and again whenever its source changes, cancelling a load still under way, and a load that was
/// overtaken never lands. The result is applied on the UI thread whatever thread the task finishes on. Disposing the
/// owner it was made in cancels it. A load whose task is cancelled from inside, such as by its own timeout, ends
/// <see cref="ResourceState.Errored"/> with a <see cref="TaskCanceledException"/>: nothing loaded.
/// </remarks>
public sealed class Resource<T>
{
    readonly Signal<T?> _value;
    readonly Signal<ResourceState> _state = new(ResourceState.Unresolved);
    readonly Signal<Exception?> _error = new(null);
    readonly Dispatcher _dispatcher = Dispatcher.Current;
    Func<CancellationToken, Task<T>>? _load;
    CancellationTokenSource? _cancel;
    List<SuspenseSegment>? _holding;
    int _version;
    bool _disposed;

    internal Resource(T? initial) => _value = new Signal<T?>(initial);

    /// <summary>Gets the last value loaded, or the initial one, kept while loading again.</summary>
    /// <value>The value.</value>
    /// <remarks>
    /// Read during the first load, it holds up the nearest loading boundary (<see cref="NodeExtensions.Suspense"/>)
    /// until the load is over. After a failed load, reading it throws the load's error, so the nearest error boundary
    /// shows it. To handle the failure here instead, read <see cref="State"/> or <see cref="Error"/> first;
    /// <see cref="Latest"/> gives the value whatever the state, and holds nothing up.
    /// </remarks>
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
        if (Graph.Current.FindContext(ContextFrame.SuspenseKey) is not Provided<SuspenseSegment> { Value: var boundary })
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

    /// <summary>Gets the last value loaded, or the initial one, whatever the state.</summary>
    /// <value>The value; reading it never throws.</value>
    public T? Latest => _value.Value;

    /// <summary>Gets a value indicating whether a load is under way.</summary>
    /// <value><see langword="true"/> if the resource is <see cref="ResourceState.Pending"/> or
    /// <see cref="ResourceState.Refreshing"/>; otherwise, <see langword="false"/>.</value>
    public bool Loading => _state.Value is ResourceState.Pending or ResourceState.Refreshing;

    /// <summary>Gets why the last load failed.</summary>
    /// <value>The load's exception, or <see langword="null"/> if it did not fail.</value>
    public Exception? Error => _error.Value;

    /// <summary>Gets where the resource stands.</summary>
    /// <value>The resource's state; reading it never throws.</value>
    public ResourceState State => _state.Value;

    /// <summary>Loads again from the same source.</summary>
    public void Refetch() => Load(_load);

    /// <summary>Sets the value by hand, as if loaded: an optimistic update, say.</summary>
    /// <param name="value">The new value.</param>
    /// <remarks>A load under way is cancelled and never lands.</remarks>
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
        Overtake();
        if (load is null)
        {
            using (Reactive.BatchScope())
            {
                _state.Set(ResourceState.Unresolved);
                LetGo();
            }
            return;
        }

        Begin(load);
    }

    /// <summary>
    /// A load that <paramref name="load"/> is to begin after a wait, with <see cref="Rested"/>. It counts as under way from now
    /// on, and overtakes the one before. Returns what to give <see cref="Rested"/>.
    /// </summary>
    internal int Await(Func<CancellationToken, Task<T>> load)
    {
        if (!_disposed)
        {
            _load = load;
            Overtake();
            UnderWay();
        }

        return _version;
    }

    /// <summary>The wait is over: begins the load, unless something has overtaken it.</summary>
    internal void Rested(int awaited)
    {
        if (awaited == _version)
        {
            Load(_load);
        }
    }

    void Overtake()
    {
        _version++;
        _cancel?.Cancel();
        _cancel?.Dispose();
        _cancel = null;
    }

    void UnderWay()
    {
        using (Reactive.BatchScope())
        {
            _state.Set(_state.Peek() is ResourceState.Ready or ResourceState.Refreshing ? ResourceState.Refreshing : ResourceState.Pending);
            _error.Set(null);
        }
    }

    /// <summary>Apart from what calls it, so that a resource with nothing to load makes no closure.</summary>
    void Begin(Func<CancellationToken, Task<T>> load)
    {
        int version = _version;
        var cancel = _cancel = new CancellationTokenSource();
        Task<T> task;
        UnderWay();
        try { task = Reactive.Untrack(() => load(cancel.Token)); }
        catch (Exception e) { task = Task.FromException<T>(e); }
        if (task.IsCompleted) { Land(version, task); return; }
        _ = task.ContinueWith(
            t => _dispatcher.Post(() => Land(version, t)),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    void Land(int version, Task<T> task)
    {
        if (_disposed || version != _version)
        {
            return;
        }

        using (Reactive.BatchScope())
        {
            if (task.IsCompletedSuccessfully)
            {
                _value.Set(task.Result);
                _state.Set(ResourceState.Ready);
            }
            else
            {
                _error.Set(task.IsCanceled ? new TaskCanceledException(task)
                    : task.Exception!.InnerExceptions.Count == 1 ? task.Exception.InnerException : task.Exception);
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

/// <summary>
/// Loads a resource from what its source gives, with an <see cref="AsyncContext"/>, each time once the source has rested for
/// the delay. It is the one object they need: a change overtaken while it waits moves a timer and makes nothing.
/// </summary>
internal sealed class SourceLoad<TSource, T>
{
    readonly Func<TSource, AsyncContext, Task<T>> _fetch;
    readonly TimeSpan _delay;
    readonly Func<CancellationToken, Task<T>> _load;
    Owner _owner, _loads;
    TSource? _source;
    Ticker? _wait;
    int _awaited;

    internal SourceLoad(TimeSpan delay, Func<TSource, AsyncContext, Task<T>> fetch)
    {
        _delay = delay;
        _fetch = fetch;
        _load = Load;
    }

    internal Resource<T> Resource { get; } = new(default);

    /// <summary>The source gave something, as the resource is made or after a change. Runs inside the effect that follows it.</summary>
    internal void Follow(TSource? source)
    {
        _source = source;
        bool first = _owner.Id == 0;
        if (first)
        {
            _owner = Graph.Current.CurrentOwnerHandle;
        }

        if (source is null)
        {
            _wait?.Stop();
            Resource.Load(null);
        }
        else if (first || _delay <= TimeSpan.Zero)
        {
            Resource.Load(_load);
        }
        else
        {
            _awaited = Resource.Await(_load);
            _wait ??= new Ticker(_owner, () => Resource.Rested(_awaited));
            _wait.Start(_delay);
        }
    }

    /// <summary>Loads from the newest source, whether the wait ended or <see cref="Resource{T}.Refetch"/> didn't wait for that.</summary>
    Task<T> Load(CancellationToken cancel)
    {
        _wait?.Stop();
        return AsyncRunner.Load(_owner, ref _loads, _source!, _fetch, cancel);
    }

    internal void Dispose()
    {
        _wait?.Dispose();
        Resource.Dispose();
    }
}

public static partial class UI
{
    /// <summary>
    /// Runs <paramref name="action"/> once after <paramref name="delay"/>, unless the owner it was made in is disposed
    /// first.
    /// </summary>
    /// <param name="delay">How long to wait.</param>
    /// <param name="action">What to run.</param>
    /// <returns>A handle that cancels the timer.</returns>
    /// <remarks>
    /// It runs as if inside the owner it was made in: an error goes to the nearest error boundary above it.
    /// </remarks>
    public static TimerHandle After(TimeSpan delay, Action action) => Owned(delay, action, repeat: false);

    /// <summary>
    /// Runs <paramref name="action"/> every <paramref name="period"/> until cancelled or the owner it was made in is
    /// disposed.
    /// </summary>
    /// <param name="period">The time between runs.</param>
    /// <param name="action">What to run.</param>
    /// <returns>A handle that cancels the timer.</returns>
    /// <remarks>
    /// It runs as if inside the owner it was made in: an error goes to the nearest error boundary above it. A timer
    /// that falls behind runs once and then on its next tick in step, keeping its phase.
    /// </remarks>
    public static TimerHandle Every(TimeSpan period, Action action) => Owned(period, action, repeat: true);

    static TimerHandle Owned(TimeSpan time, Action action, bool repeat)
    {
        var owner = Graph.Current.CurrentOwnerHandle;
        var dispatcher = Dispatcher.Current;
        if (owner.Id == 0)
        {
            return repeat ? dispatcher.Every(time, action) : dispatcher.After(time, action);
        }

        var timer = new OwnedTimer(owner, action, repeat);
        timer.Handle = repeat ? dispatcher.Every(time, timer.Run) : dispatcher.After(time, timer.Run);
        Reactive.OnCleanup(timer, static t => ((OwnedTimer)t).Handle.Cancel());
        return timer.Handle;
    }

    /// <summary>
    /// Makes a timer to start, stop and start again as often as needed, as a press-and-hold repeat is.
    /// </summary>
    /// <param name="tick">What to run at each tick. It runs as if inside the owner the ticker was made in.</param>
    /// <returns>The ticker, stopped.</returns>
    /// <remarks>
    /// Made once, it allocates nothing per start. It stops for good when the owner it was made in is disposed.
    /// </remarks>
    public static Ticker Ticker(Action tick)
    {
        var ticker = new Ticker(Graph.Current.CurrentOwnerHandle, tick);
        if (ticker.Owner.Id != 0)
        {
            Reactive.OnCleanup(ticker, static t => ((Ticker)t).Dispose());
        }

        return ticker;
    }

    /// <summary>
    /// A timer made inside an owner: it runs as if inside it, and goes when it does. The owner lets go of it once it
    /// has run for the last time or is cancelled.
    /// </summary>
    sealed class OwnedTimer(Owner owner, Action action, bool repeat) : ICancelledTimer
    {
        public TimerHandle Handle;

        public void Run()
        {
            if (!repeat)
            {
                Cancelled();
            }

            Graph.Current.RunAs(owner, static a => a(), action);
        }

        public void Cancelled() => Graph.Current.RemoveCleanup(owner, this);
    }

    /// <summary>Makes a value that animates when told to; see <see cref="Animated{T}"/>.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="initial">The value to start at.</param>
    /// <returns>The animated value.</returns>
    public static Animated<T> Animated<T>(T initial) where T : struct => new(initial);

    /// <summary>
    /// Makes a value that follows <paramref name="target"/>: whenever what the target reads changes, it moves to the
    /// new value over <paramref name="duration"/> along <paramref name="easing"/>.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="target">Computes the value to move to.</param>
    /// <param name="duration">How long each move takes.</param>
    /// <param name="easing">The timing curve, or <see langword="null"/> for <see cref="Easing.Ease"/>, CSS's
    /// <c>ease</c>.</param>
    /// <returns>The animated value, starting at the target's first value.</returns>
    /// <remarks>
    /// Make it once, where the component is built, and read it in bindings:
    /// <c>var bg = UI.Tween(() => hovered.Value ? hot : cold, duration);</c> then <c>.Bg(() => bg.Value)</c>. Made
    /// inside a binding, it would be made anew each time the binding runs again.
    /// </remarks>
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

    /// <summary>
    /// Makes a value that follows <paramref name="target"/> as a spring, as <see cref="Tween{T}"/> does with a curve.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="target">Computes the value to move to.</param>
    /// <param name="spring">How the spring moves, or <see langword="null"/> for
    /// <see cref="SpringOptions.Default"/>.</param>
    /// <returns>The animated value, starting at the target's first value.</returns>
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

    /// <summary>Gets how many frames this thread's windows have drawn.</summary>
    /// <value>The count of frames drawn.</value>
    /// <remarks>
    /// Something set now is first seen in the frame drawn next: a change that must be seen for a frame before it is
    /// undone (a style a transition moves from) notes this count, and undoes it at a frame when the count has moved on.
    /// </remarks>
    public static long FramesDrawn => SignalWindow.FramesDrawn;

    /// <summary>
    /// Gets how many frames this thread's windows have run, whether they drew or had nothing new to draw.
    /// </summary>
    /// <value>The count of frames run.</value>
    /// <remarks>
    /// Something set now has been shown, or changed nothing on screen, once this count has moved on: what waits on a
    /// change being seen waits on this, so that a change that shows nothing doesn't wait forever.
    /// </remarks>
    public static long FramesRun => SignalWindow.FramesRun;

    /// <summary>
    /// Runs <paramref name="callback"/> at the start of every frame until it is disposed or the owner it was made in
    /// is.
    /// </summary>
    /// <param name="callback">What to run. It is given the time since the last frame, or the first time, since it was
    /// made.</param>
    /// <returns>The callback, running.</returns>
    /// <remarks>
    /// While it runs, windows draw every frame. An exception it throws goes to the error boundary around where it was
    /// made.
    /// </remarks>
    public static FrameCallback EveryFrame(Action<TimeSpan> callback)
    {
        var f = new FrameCallback(callback);
        if (Graph.Current.CurrentOwner != 0)
        {
            Reactive.OnCleanup(f, static s => ((FrameCallback)s).Dispose());
        }

        return f;
    }

    /// <summary>Loads data asynchronously when made, and again whenever <paramref name="source"/> changes.</summary>
    /// <typeparam name="TSource">The type of the source the data is loaded from.</typeparam>
    /// <typeparam name="T">The type of the data.</typeparam>
    /// <param name="source">Computes the source; a <see langword="null"/> source waits.</param>
    /// <param name="fetch">Loads the data, given the source and a token cancelled when a newer load starts or the owner
    /// is disposed.</param>
    /// <returns>The resource.</returns>
    public static Resource<T> Resource<TSource, T>(Func<TSource?> source, Func<TSource, CancellationToken, Task<T>> fetch) =>
        Resource(source, fetch, default);

    /// <summary>Loads data asynchronously when made, and again whenever <paramref name="source"/> changes.</summary>
    /// <typeparam name="TSource">The type of the source the data is loaded from.</typeparam>
    /// <typeparam name="T">The type of the data.</typeparam>
    /// <param name="source">Computes the source; a <see langword="null"/> source waits.</param>
    /// <param name="fetch">Loads the data, given the source and a token cancelled when a newer load starts or the owner
    /// is disposed.</param>
    /// <param name="initial">The value until the first load lands.</param>
    /// <returns>The resource.</returns>
    public static Resource<T> Resource<TSource, T>(Func<TSource?> source, Func<TSource, CancellationToken, Task<T>> fetch, T? initial)
    {
        var r = new Resource<T>(initial);
        Action wait = () => r.Load(null);
        Reactive.Effect(() =>
        {
            if (source() is { } s)
            {
                LoadFrom(r, s, fetch);
            }
            else
            {
                Reactive.Untrack(wait);
            }
        });
        if (Graph.Current.CurrentOwner != 0)
        {
            Reactive.OnCleanup(r, static s => ((Resource<T>)s).Dispose());
        }

        return r;
    }

    /// <summary>
    /// Loads data asynchronously when made, and again whenever <paramref name="source"/> changes, with what
    /// <see cref="Spawn(Func{AsyncContext, Task})"/> gives its work.
    /// </summary>
    /// <typeparam name="TSource">The type of the source the data is loaded from.</typeparam>
    /// <typeparam name="T">The type of the data.</typeparam>
    /// <param name="source">Computes the source; a <see langword="null"/> source waits.</param>
    /// <param name="fetch">Loads the data, given the source and a context to run background work, wait and tell progress
    /// with. Its token is cancelled when a newer load starts or the owner is disposed.</param>
    /// <returns>The resource.</returns>
    /// <remarks>
    /// The context's work and waits go by the test's scheduler and clock in a test, which <see cref="Task.Run(Action)"/> and
    /// <see cref="Task.Delay(TimeSpan)"/> don't:
    /// <c>Resource(() => path.Value, (p, ctx) => ctx.Background(cancel => Read(p, cancel)))</c>.
    /// </remarks>
    [OverloadResolutionPriority(-1)]
    public static Resource<T> Resource<TSource, T>(Func<TSource?> source, Func<TSource, AsyncContext, Task<T>> fetch) =>
        Resource(source, TimeSpan.Zero, fetch);

    /// <summary>
    /// Loads data asynchronously when made, and again once <paramref name="source"/> has changed and then rested for
    /// <paramref name="delay"/>: a held arrow key loads what it stops at, not all it passes.
    /// </summary>
    /// <typeparam name="TSource">The type of the source the data is loaded from.</typeparam>
    /// <typeparam name="T">The type of the data.</typeparam>
    /// <param name="source">Computes the source; a <see langword="null"/> source waits.</param>
    /// <param name="delay">How long the source must go without another change before the data is loaded.</param>
    /// <param name="fetch">Loads the data, given the source and a context to run background work, wait and tell progress
    /// with. Its token is cancelled when a newer load starts or the owner is disposed.</param>
    /// <returns>The resource.</returns>
    /// <remarks>
    /// <para>The wait is part of the load: from the change on, the load before is cancelled and <see cref="Resource{T}.State"/>
    /// is <see cref="ResourceState.Pending"/> or <see cref="ResourceState.Refreshing"/>. A change overtaken while it waits calls
    /// nothing and allocates nothing, where a <see cref="AsyncContext.Delay"/> at the start of <paramref name="fetch"/>
    /// starts a load each time and cancels it.</para>
    /// <para>The load as the resource is made doesn't wait, and neither does <see cref="Resource{T}.Refetch"/>, which loads
    /// from the newest source at once. A source that becomes <see langword="null"/> and <see cref="Resource{T}.Mutate"/> end
    /// the wait with no load.</para>
    /// </remarks>
    public static Resource<T> Resource<TSource, T>(Func<TSource?> source, TimeSpan delay, Func<TSource, AsyncContext, Task<T>> fetch)
    {
        ArgumentNullException.ThrowIfNull(fetch);
        var load = new SourceLoad<TSource, T>(delay, fetch);
        Reactive.Watch(source, load.Follow);
        if (Graph.Current.CurrentOwner != 0)
        {
            Reactive.OnCleanup(load, static l => ((SourceLoad<TSource, T>)l).Dispose());
        }

        return load.Resource;
    }

    /// <summary>Apart from the effect that calls it, so that one whose source gives nothing makes no closure.</summary>
    static void LoadFrom<TSource, T>(Resource<T> r, TSource s, Func<TSource, CancellationToken, Task<T>> fetch) =>
        Reactive.Untrack(() => r.Load(ct => fetch(s, ct)));

    /// <summary>Loads data asynchronously once, when made; <see cref="Resource{T}.Refetch"/> loads it again.</summary>
    /// <typeparam name="T">The type of the data.</typeparam>
    /// <param name="fetch">Loads the data, given a token cancelled when a newer load starts or the owner is
    /// disposed.</param>
    /// <returns>The resource.</returns>
    public static Resource<T> Resource<T>(Func<CancellationToken, Task<T>> fetch) => Resource(fetch, default);

    /// <summary>Loads data asynchronously once, when made; <see cref="Resource{T}.Refetch"/> loads it again.</summary>
    /// <typeparam name="T">The type of the data.</typeparam>
    /// <param name="fetch">Loads the data, given a token cancelled when a newer load starts or the owner is
    /// disposed.</param>
    /// <param name="initial">The value until the first load lands.</param>
    /// <returns>The resource.</returns>
    public static Resource<T> Resource<T>(Func<CancellationToken, Task<T>> fetch, T? initial)
    {
        var r = new Resource<T>(initial);
        r.Load(fetch);
        if (Graph.Current.CurrentOwner != 0)
        {
            Reactive.OnCleanup(r, static s => ((Resource<T>)s).Dispose());
        }

        return r;
    }

    /// <summary>
    /// Loads data asynchronously once, when made, with what <see cref="Spawn(Func{AsyncContext, Task})"/> gives its work;
    /// <see cref="Resource{T}.Refetch"/> loads it again.
    /// </summary>
    /// <typeparam name="T">The type of the data.</typeparam>
    /// <param name="fetch">Loads the data, given a context to run background work, wait and tell progress with. Its token is
    /// cancelled when a newer load starts or the owner is disposed.</param>
    /// <returns>The resource.</returns>
    [OverloadResolutionPriority(-1)]
    public static Resource<T> Resource<T>(Func<AsyncContext, Task<T>> fetch)
    {
        ArgumentNullException.ThrowIfNull(fetch);
        Owner owner = Graph.Current.CurrentOwnerHandle, loads = default;
        return Resource<T>(cancel => AsyncRunner.Load(owner, ref loads, fetch, static (f, ctx) => f(ctx), cancel));
    }
}

/// <summary>
/// Represents a timer started and stopped as often as needed, without allocating; made by <see cref="UI.Ticker"/>.
/// </summary>
/// <remarks>It runs its tick once after a delay, and then, if given a period, every period until stopped.</remarks>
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

    /// <summary>Gets a value indicating whether the ticker is waiting to tick.</summary>
    /// <value><see langword="true"/> if it is started and not stopped; otherwise, <see langword="false"/>.</value>
    public bool IsRunning => _handle.IsActive;

    /// <summary>
    /// Starts the ticker over: it ticks after <paramref name="delay"/>, then every <paramref name="period"/> if that is
    /// above zero.
    /// </summary>
    /// <param name="delay">How long until the first tick.</param>
    /// <param name="period">The time between later ticks, or zero to tick once.</param>
    /// <remarks>One already waiting is stopped first. A ticker whose owner is gone stays stopped.</remarks>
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

    /// <summary>Stops the ticker; <see cref="Start"/> starts it again.</summary>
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
