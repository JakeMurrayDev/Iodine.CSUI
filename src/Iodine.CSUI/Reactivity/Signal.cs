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
/// dependency graph only while something observes it, and leaves when its last observer goes.
/// </remarks>
public sealed class Signal<T> : IDescribedSource
{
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
    /// A signal belongs to the thread whose computations first read it, the UI thread. Writing it on another thread,
    /// or reading it in a computation there, throws <see cref="InvalidOperationException"/>: post the write to the UI
    /// thread with <see cref="Dispatcher.Post(Action)"/>. Reading it outside a computation works on any thread.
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

        _graph = g;
    }

    /// <summary>Throws when the signal belongs to another thread's computations than this one's.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void CheckThread()
    {
        var g = _graph;
        if (g != null && g != Graph.Existing)
        {
            throw OtherThread();
        }
    }

    /// <summary>Whether a computation reads the signal, so a write would run something: its record goes with the last.</summary>
    internal bool HasReaders => _graph is { } g && g.IsLive(Node, NodeGen);

    /// <summary>Takes a value while nothing reads the signal, so there is nothing to tell.</summary>
    internal void Renew(T value) => _value = value;

    static InvalidOperationException OtherThread() => new(
        $"Iodine: a Signal<{GraphNotes.TypeName<T>()}> was used on a thread other than the one whose UI reads it. Write it on that thread: Dispatcher.Post, or await InvokeAsync, from the thread doing the work.");

    /// <summary>Reads the value without subscribing the running computation.</summary>
    /// <returns>The value.</returns>
    public T Peek() => _value;

    /// <summary>
    /// Sets the value, and notifies the signal's observers if it differs from the current one by the signal's comparer.
    /// </summary>
    /// <param name="value">The new value.</param>
    /// <exception cref="InvalidOperationException">The signal belongs to another thread's UI.</exception>
    public void Set(T value)
    {
        CheckThread();
        if (_eq is null ? EqualityComparer<T>.Default.Equals(_value, value) : _eq.Equals(_value, value))
        {
            return;
        }

        _value = value;
        Notify();
    }

    /// <summary>
    /// Sets the value to what <paramref name="f"/> makes of the current one:
    /// <c>state.Update(static s => s with { Filter = f })</c>.
    /// </summary>
    /// <param name="f">Computes the new value from the current one.</param>
    public void Update(Func<T, T> f) => Set(f(_value));

    /// <summary>
    /// Changes the held value in place, such as a list, and notifies the signal's observers whether or not it changed.
    /// </summary>
    /// <param name="f">Changes the value.</param>
    /// <exception cref="InvalidOperationException">The signal belongs to another thread's UI.</exception>
    public void Mutate(Action<T> f)
    {
        CheckThread();
        f(_value);
        Notify();
    }

    /// <summary>Tells the signal's observers that its value changed.</summary>
    /// <remarks>For a value changed in place without <see cref="Mutate"/>. A signal no computation has read yet has no
    /// one to tell.</remarks>
    /// <exception cref="InvalidOperationException">The signal belongs to another thread's UI.</exception>
    public void Notify()
    {
        var g = _graph;
        if (g is null)
        {
            return;
        }

        if (g != Graph.Existing)
        {
            throw OtherThread();
        }

        if (g.IsLive(Node, NodeGen))
        {
            g.MarkSubscribers(Node, State.Dirty);
        }

        g.FlushIfIdle();
    }
}
