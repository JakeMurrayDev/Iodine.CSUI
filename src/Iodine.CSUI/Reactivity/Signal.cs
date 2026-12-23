using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>Specifies how up to date a computation is.</summary>
public enum State : byte
{
    /// <summary>Specifies a computation that is up to date.</summary>
    Clean = 0,

    /// <summary>Specifies a computation whose sources may have changed further upstream, to be checked before it runs again.</summary>
    Check = 1,

    /// <summary>Specifies a computation a direct source of which changed, so that it runs again.</summary>
    Dirty = 2,
}

/// <summary>
/// Represents a mutable value cell; reading <see cref="Value"/> inside a computation subscribes the computation to it.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
/// <remarks>
/// A signal is ordinary data: a small object the garbage collector owns, safe to keep in any model. It joins the
/// dependency graph only while something observes it, and leaves when its last observer goes. Writes from the owning UI
/// thread are lock-free and immediate; writes from any other thread enqueue onto a lock-free queue and apply on the
/// owning UI thread at the next dispatcher pass or frame start.
/// </remarks>
public sealed class Signal<T> : IDescribedSource
{
    sealed class SetWrite(Signal<T> signal, T value) : Graph.PendingWrite
    {
        public override void Apply() => signal.Set(value);
    }

    sealed class UpdateWrite(Signal<T> signal, Func<T, T> fn) : Graph.PendingWrite
    {
        public override void Apply() => signal.Update(fn);
    }

    sealed class MutateWrite(Signal<T> signal, Action<T> fn) : Graph.PendingWrite
    {
        public override void Apply() => signal.Mutate(fn);
    }

    sealed class NotifyWrite(Signal<T> signal) : Graph.PendingWrite
    {
        public override void Apply() => signal.Notify();
    }

    T _value;
    readonly IEqualityComparer<T>? _eq;
    Graph? _graph;
    internal int Node, NodeGen;

    /// <summary>Initializes a new instance of the <see cref="Signal{T}"/> class.</summary>
    /// <param name="initial">The first value.</param>
    /// <param name="eq">Decides whether a new value equals the current one, so that writing an equal value notifies
    /// nobody; <see langword="null"/> for the default comparer.</param>
    /// <param name="file">The caller's source file, filled in by the compiler.</param>
    /// <param name="line">The caller's line, filled in by the compiler.</param>
    /// <remarks>The caller's file and line are kept only while <see cref="DevTools"/> records.</remarks>
    public Signal(T initial, IEqualityComparer<T>? eq = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        _value = initial;
        _eq = eq;
        if (GraphNotes.Recording && Graph.RecordsHere)
        {
            GraphNotes.SignalMade(this, file, line);
        }
    }

    /// <summary>Gives the signal a name for DevTools' graph view.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The signal.</returns>
    public Signal<T> Named(string name)
    {
        GraphNotes.SignalNamed(this, name);
        return this;
    }

    string IDescribedSource.Describe() => GraphNotes.Format(_value);
    string IDescribedSource.TypeName => GraphNotes.TypeName<T>();

    /// <summary>Gets or sets the value.</summary>
    /// <value>The value. Reading it inside a computation subscribes the computation; setting it does what
    /// <see cref="Set"/> does.</value>
    /// <remarks>
    /// A signal belongs to the UI thread whose computations first read it. Reading it inside a computation on another
    /// UI thread throws <see cref="InvalidOperationException"/>. Writing it from another thread enqueues the write onto
    /// the owning UI thread without blocking or throwing, and reading it outside a computation works on any thread.
    /// </remarks>
    public T Value
    {
        get
        {
            var g = Graph.Existing;
            return g is null ? _value : Read(g);
        }
        set => Set(value);
    }

    /// <summary>The value, subscribing <paramref name="g"/>'s running computation (for callers that hold the graph).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal T Read(Graph g)
    {
        if (g.Listener != 0)
        {
            if (_graph != g)
            {
                Join(g);
            }

            g.TrackSource(this, ref Node, ref NodeGen);
        }

        return _value;
    }

    void Join(Graph g)
    {
        if (_graph != null)
        {
            throw OtherThread();
        }

        Volatile.Write(ref _graph, g);
    }

    /// <summary>Whether a computation reads the signal, so a write would run something: its record goes with the last.</summary>
    internal bool HasReaders => _graph is { } g && g.IsLive(Node, NodeGen);

    /// <summary>Takes a value while nothing reads the signal, so there is nothing to tell.</summary>
    internal void Renew(T value) => _value = value;

    static InvalidOperationException OtherThread() => new(
        $"Iodine: a Signal<{GraphNotes.TypeName<T>()}> cannot be read by computations on a thread other than the one whose UI owns it.");

    /// <summary>Reads the value without subscribing the running computation.</summary>
    /// <returns>The value.</returns>
    public T Peek() => _value;

    /// <summary>
    /// Sets the value, and notifies the signal's observers if it differs from the current one by the signal's comparer.
    /// </summary>
    /// <param name="value">The new value.</param>
    /// <remarks>
    /// When called from a thread other than the signal's owning UI thread, the write is enqueued onto a lock-free queue
    /// and applied on the owning UI thread at the next dispatcher pass or frame start.
    /// </remarks>
    public void Set(T value)
    {
        var g = _graph;
        if (g is not null && g != Graph.Existing)
        {
            g.EnqueueWrite(new SetWrite(this, value));
            return;
        }

        if (_eq is null ? EqualityComparer<T>.Default.Equals(_value, value) : _eq.Equals(_value, value))
        {
            return;
        }

        _value = value;
        if (g is not null)
        {
            NotifyOnGraph(g);
        }
    }

    /// <summary>
    /// Sets the value to what <paramref name="f"/> makes of the current one:
    /// <c>state.Update(static s => s with { Filter = f })</c>.
    /// </summary>
    /// <param name="f">Computes the new value from the current one.</param>
    /// <remarks>
    /// When called from another thread, <paramref name="f"/> is queued and evaluated serially on the owning UI thread so
    /// concurrent updates are never lost.
    /// </remarks>
    public void Update(Func<T, T> f)
    {
        ArgumentNullException.ThrowIfNull(f);
        var g = _graph;
        if (g is not null && g != Graph.Existing)
        {
            g.EnqueueWrite(new UpdateWrite(this, f));
            return;
        }

        var next = f(_value);
        if (_eq is null ? EqualityComparer<T>.Default.Equals(_value, next) : _eq.Equals(_value, next))
        {
            return;
        }

        _value = next;
        if (g is not null)
        {
            NotifyOnGraph(g);
        }
    }

    /// <summary>
    /// Changes the held value in place, such as a list, and notifies the signal's observers whether or not it changed.
    /// </summary>
    /// <param name="f">Changes the value.</param>
    /// <remarks>
    /// When called from another thread, <paramref name="f"/> is queued and executed on the owning UI thread.
    /// </remarks>
    public void Mutate(Action<T> f)
    {
        ArgumentNullException.ThrowIfNull(f);
        var g = _graph;
        if (g is not null && g != Graph.Existing)
        {
            g.EnqueueWrite(new MutateWrite(this, f));
            return;
        }

        f(_value);
        if (g is not null)
        {
            NotifyOnGraph(g);
        }
    }

    /// <summary>Tells the signal's observers that its value changed.</summary>
    /// <remarks>
    /// For a value changed in place without <see cref="Mutate"/>. A signal no computation has read yet has no one to
    /// tell. When called from another thread, the notification is queued onto the owning UI thread.
    /// </remarks>
    public void Notify()
    {
        var g = _graph;
        if (g is null)
        {
            return;
        }

        if (g != Graph.Existing)
        {
            g.EnqueueWrite(new NotifyWrite(this));
            return;
        }

        NotifyOnGraph(g);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void NotifyOnGraph(Graph g)
    {
        if (g.IsLive(Node, NodeGen))
        {
            g.MarkSubscribers(Node, State.Dirty);
        }

        g.FlushIfIdle();
    }
}
