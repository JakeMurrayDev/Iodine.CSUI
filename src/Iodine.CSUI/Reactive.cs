using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Iodine.CSUI;

/// <summary>
/// Provides fine-grained reactivity in the style of SolidJS: signals hold values, and memos and effects are
/// computations that run again when something they read changes.
/// </summary>
/// <remarks>
/// <para>Propagation is push-pull with three-colour marking (<see cref="State.Clean"/>, <see cref="State.Check"/>,
/// <see cref="State.Dirty"/>): a write marks direct observers dirty and everything further downstream for a check;
/// effects then pull, running again only the computations whose inputs really changed. No computation sees a
/// half-updated graph, and a memo whose value comes out unchanged stops the propagation.</para>
/// <para>Computations also form an ownership tree: anything created while a computation runs is owned by it and
/// disposed before it runs again, so UI built inside an effect cleans up after itself.</para>
/// <para>Memos, effects and owners are struct handles into per-thread arrays, so creating or disposing one allocates no
/// object of its own. The graph is single-threaded, like the UI thread it serves.</para>
/// </remarks>
public static class Reactive
{
    /// <summary>Creates a signal holding <paramref name="initial"/>.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="initial">The first value.</param>
    /// <param name="eq">Decides whether a new value equals the current one, so that writing an equal value notifies
    /// nobody; <see langword="null"/> for the default comparer.</param>
    /// <param name="file">The caller's source file, filled in by the compiler.</param>
    /// <param name="line">The caller's line, filled in by the compiler.</param>
    /// <returns>The new signal.</returns>
    /// <remarks>The caller's file and line are kept only while <see cref="DevTools"/> records.</remarks>
    public static Signal<T> Signal<T>(T initial, IEqualityComparer<T>? eq = null,
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) => new(initial, eq, file, line);

    /// <summary>Creates a cached derived value, computed on first read and owned by the current owner.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="fn">Computes the value. It runs again, when the memo is next read, after something it read
    /// changes.</param>
    /// <param name="eq">Decides whether a new value equals the last one, so that observers of an unchanged value do not
    /// run; <see langword="null"/> for the default comparer.</param>
    /// <param name="file">The caller's source file, filled in by the compiler.</param>
    /// <param name="line">The caller's line, filled in by the compiler.</param>
    /// <returns>The memo.</returns>
    /// <remarks>
    /// An exception <paramref name="fn"/> throws goes to whatever reads the memo. The caller's file and line are kept
    /// only while <see cref="DevTools"/> records.
    /// </remarks>
    public static Memo<T> Memo<T>(Func<T> fn, IEqualityComparer<T>? eq = null,
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var g = Graph.Current;
        var memo = g.CreateMemo(fn, eq);
        if (g.Records)
        {
            g.NotesNow.Made(memo.Id, memo.Gen, file, line);
        }

        return memo;
    }

    /// <summary>Runs <paramref name="fn"/> now and again whenever anything it read changes.</summary>
    /// <param name="fn">The side effect.</param>
    /// <param name="file">The caller's source file, filled in by the compiler.</param>
    /// <param name="line">The caller's line, filled in by the compiler.</param>
    /// <returns>The effect, owned by the current owner.</returns>
    /// <remarks>
    /// An exception <paramref name="fn"/> throws goes to the nearest error boundary around where the effect was made.
    /// The caller's file and line are kept only while <see cref="DevTools"/> records.
    /// </remarks>
    public static Effect Effect(Action fn, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var g = Graph.Current;
        var effect = g.CreateEffect(EffectOps.Instance, fn, null, null);
        if (g.Records && g.IsLive(effect.Id, effect.Gen))
        {
            g.NotesNow.Made(effect.Id, effect.Gen, file, line);
        }

        return effect;
    }

    /// <summary>
    /// Calls <c>apply(target, compute())</c> now and whenever <paramref name="compute"/>'s inputs change.
    /// </summary>
    /// <typeparam name="TTarget">The type of the target.</typeparam>
    /// <typeparam name="T">The type of the computed value.</typeparam>
    /// <param name="target">The object the value is applied to.</param>
    /// <param name="compute">Computes the value; what it reads is tracked.</param>
    /// <param name="apply">Applies the value to the target.</param>
    /// <returns>The binding's effect.</returns>
    /// <remarks>
    /// Pass a <c>static</c> lambda for <paramref name="apply"/>: the target travels as data, so the binding allocates
    /// nothing beyond <paramref name="compute"/>.
    /// </remarks>
    public static Effect Bind<TTarget, T>(TTarget target, Func<T> compute, Action<TTarget, T> apply) where TTarget : class =>
        Graph.Current.CreateEffect(BindOps<TTarget, T>.Instance, compute, target, apply);

    /// <summary>Calls <c>apply(target, source.Value)</c> now and whenever the signal changes.</summary>
    /// <typeparam name="TTarget">The type of the target.</typeparam>
    /// <typeparam name="T">The type of the signal's value.</typeparam>
    /// <param name="target">The object the value is applied to.</param>
    /// <param name="source">The signal to follow.</param>
    /// <param name="apply">Applies the value to the target.</param>
    /// <returns>The binding's effect.</returns>
    /// <remarks>
    /// With a <c>static</c> lambda for <paramref name="apply"/>, the binding needs no closure at all.
    /// </remarks>
    public static Effect Bind<TTarget, T>(TTarget target, Signal<T> source, Action<TTarget, T> apply) where TTarget : class =>
        Graph.Current.CreateEffect(BindSignalOps<TTarget, T>.Instance, source, target, apply);

    /// <summary>
    /// Calls <c>apply(target, compute())</c> now and whenever <paramref name="compute"/>'s inputs change.
    /// </summary>
    /// <typeparam name="T">The type of the computed value.</typeparam>
    /// <param name="target">The node the value is applied to.</param>
    /// <param name="compute">Computes the value; what it reads is tracked.</param>
    /// <param name="apply">Applies the value to the node.</param>
    /// <returns>The binding's effect.</returns>
    /// <remarks>
    /// The node handle is kept in the effect's record, so this allocates nothing beyond <paramref name="compute"/>.
    /// Once the node is freed, the binding stops applying.
    /// </remarks>
    public static Effect Bind<T>(Node target, Func<T> compute, Action<Node, T> apply) =>
        target.Store.Graph.CreateEffect(NodeBindOps<T>.Instance, compute, apply, null, target.Id, target.Gen);

    /// <summary>Calls <c>apply(target, source.Value)</c> now and whenever the signal changes.</summary>
    /// <typeparam name="T">The type of the signal's value.</typeparam>
    /// <param name="target">The node the value is applied to.</param>
    /// <param name="source">The signal to follow.</param>
    /// <param name="apply">Applies the value to the node.</param>
    /// <returns>The binding's effect.</returns>
    /// <remarks>
    /// With a <c>static</c> lambda for <paramref name="apply"/>, the binding needs no closure at all. Once the node is
    /// freed, the binding stops applying.
    /// </remarks>
    public static Effect Bind<T>(Node target, Signal<T> source, Action<Node, T> apply) =>
        target.Store.Graph.CreateEffect(NodeBindSignalOps<T>.Instance, source, apply, null, target.Id, target.Gen);

    /// <summary>
    /// Calls <c>apply(target, state)</c> now and whenever what it reads changes.
    /// </summary>
    /// <typeparam name="TState">The type of the state.</typeparam>
    /// <param name="target">The node the binding writes to.</param>
    /// <param name="state">The object <paramref name="apply"/> reads from, such as the record of a list's row.</param>
    /// <param name="apply">Reads what the node shows and writes it to the node; what it reads is tracked.</param>
    /// <returns>The binding's effect.</returns>
    /// <remarks>
    /// Pass a <c>static</c> lambda for <paramref name="apply"/>: the state travels as data and the node handle is kept in
    /// the effect's record, so the binding allocates nothing. Many bindings can share one state, as a row's do. Once the
    /// node is freed, the binding stops applying.
    /// </remarks>
    public static Effect Bind<TState>(Node target, TState state, Action<Node, TState> apply) where TState : class =>
        target.Store.Graph.CreateEffect(NodeStateBindOps<TState>.Instance, apply, state, null, target.Id, target.Gen);

    /// <summary>
    /// Run <paramref name="write"/> into <paramref name="target"/>'s text now and whenever what it reads
    /// changes. The node handle is kept in the effect's record, as for <see cref="Bind{T}(Node, Func{T}, Action{Node, T})"/>.
    /// </summary>
    internal static Effect BindText(Node target, Action<TextBuilder> write) =>
        target.Store.Graph.CreateEffect(NodeTextOps.Instance, write, null, null, target.Id, target.Gen);

    /// <summary>Runs <paramref name="fn"/>, untracked, under a new owner that belongs to nothing.</summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="fn">The function to run, given the new owner. What it makes lives until that owner is
    /// disposed.</param>
    /// <returns>What <paramref name="fn"/> returns.</returns>
    /// <remarks>If <paramref name="fn"/> throws, the owner is disposed, with what it made so far, before the error goes
    /// on.</remarks>
    public static T Root<T>(Func<Owner, T> fn)
    {
        var g = Graph.Current;
        var root = g.CreateOwner(parent: 0);
        var (pl, po) = (g.Listener, g.CurrentOwner);
        g.Listener = 0;
        g.CurrentOwner = root.Id;
        try { return fn(root); }
        catch (Exception error)
        {
            g.Listener = pl;
            g.CurrentOwner = po;
            try { g.Dispose(root.Id, root.Gen); }
            catch (Exception undone) { throw new AggregateException("Iodine: a root function failed, and a cleanup threw while undoing it.", error, undone); }
            throw;
        }
        finally { g.Listener = pl; g.CurrentOwner = po; }
    }

    /// <summary>
    /// Creates an owner that belongs to nothing and is disposed only explicitly, such as one per row of a keyed list.
    /// </summary>
    /// <returns>The new owner.</returns>
    public static Owner CreateOwner() => Graph.Current.CreateOwner(parent: 0);

    /// <summary>Runs <paramref name="fn"/> under <paramref name="owner"/>, untracked.</summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="owner">The owner of what <paramref name="fn"/> makes.</param>
    /// <param name="fn">The function to run.</param>
    /// <returns>What <paramref name="fn"/> returns.</returns>
    public static T RunWithOwner<T>(Owner owner, Func<T> fn) => Graph.Current.RunWithOwner(owner, fn);

    /// <summary>
    /// Runs <paramref name="fn"/> under <paramref name="owner"/>, untracked, passing <paramref name="state"/> so that a
    /// <c>static</c> lambda needs no closure.
    /// </summary>
    /// <typeparam name="TState">The type of the state.</typeparam>
    /// <typeparam name="TResult">The type of the result.</typeparam>
    /// <param name="owner">The owner of what <paramref name="fn"/> makes.</param>
    /// <param name="state">The state passed to <paramref name="fn"/>.</param>
    /// <param name="fn">The function to run.</param>
    /// <returns>What <paramref name="fn"/> returns.</returns>
    public static TResult RunWithOwner<TState, TResult>(Owner owner, TState state, Func<TState, TResult> fn) =>
        Graph.Current.RunWithOwner(owner, state, fn);

    /// <summary>Runs <paramref name="fn"/> without subscribing to the signals and memos it reads.</summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="fn">The function to run.</param>
    /// <returns>What <paramref name="fn"/> returns.</returns>
    public static T Untrack<T>(Func<T> fn)
    {
        var g = Graph.Current;
        int pl = g.Listener;
        g.Listener = 0;
        try { return fn(); }
        finally { g.Listener = pl; }
    }

    /// <summary>Runs <paramref name="fn"/> without subscribing to the signals and memos it reads.</summary>
    /// <param name="fn">The action to run.</param>
    public static void Untrack(Action fn)
    {
        var g = Graph.Current;
        int pl = g.Listener;
        g.Listener = 0;
        try { fn(); }
        finally { g.Listener = pl; }
    }

    /// <summary>
    /// Runs <paramref name="fn"/> without subscribing to what it reads, passing <paramref name="state"/> so that a
    /// <c>static</c> lambda needs no closure.
    /// </summary>
    /// <typeparam name="TState">The type of the state.</typeparam>
    /// <param name="state">The state passed to <paramref name="fn"/>.</param>
    /// <param name="fn">The action to run.</param>
    public static void Untrack<TState>(TState state, Action<TState> fn)
    {
        var g = Graph.Current;
        int pl = g.Listener;
        g.Listener = 0;
        try { fn(state); }
        finally { g.Listener = pl; }
    }

    /// <summary>
    /// Starts a scope in which reads subscribe to nothing, as <see cref="Untrack(Action)"/> does without a closure.
    /// </summary>
    /// <returns>The scope; disposing it ends the scope.</returns>
    /// <remarks>Use it as <c>using (Reactive.UntrackScope()) { ... }</c>.</remarks>
    public static UntrackHandle UntrackScope()
    {
        var g = Graph.Current;
        var handle = new UntrackHandle(g.Listener);
        g.Listener = 0;
        return handle;
    }

    /// <summary>Represents a scope started by <see cref="UntrackScope"/>; disposing it ends the scope.</summary>
    public readonly ref struct UntrackHandle : IDisposable
    {
        readonly int _listener;
        internal UntrackHandle(int listener) => _listener = listener;

        /// <inheritdoc />
        public void Dispose() => Graph.Current.Listener = _listener;
    }

    /// <summary>
    /// Groups the writes <paramref name="fn"/> makes, so that effects run once when the outermost batch ends.
    /// </summary>
    /// <param name="fn">The action making the writes.</param>
    public static void Batch(Action fn)
    {
        using var _ = BatchScope();
        fn();
    }

    /// <summary>Starts a batch, as <see cref="Batch"/> does without a closure.</summary>
    /// <returns>The batch; disposing it ends the batch, and effects run once the outermost batch ends.</returns>
    /// <remarks>Use it as <c>using (Reactive.BatchScope()) { ... }</c>.</remarks>
    public static BatchHandle BatchScope()
    {
        Graph.Current.BatchDepth++;
        return default;
    }

    /// <summary>Represents a batch started by <see cref="BatchScope"/>; disposing it ends the batch.</summary>
    public readonly ref struct BatchHandle : IDisposable
    {
        /// <inheritdoc />
        public void Dispose()
        {
            var g = Graph.Current;
            if (--g.BatchDepth == 0)
            {
                g.Flush();
            }
        }
    }

    /// <summary>Register a cleanup that takes <paramref name="state"/>; with a static lambda it allocates nothing.</summary>
    internal static void OnCleanup(object state, Action<object> fn)
    {
        var g = Graph.Current;
        if (g.CurrentOwner == 0)
        {
            throw new InvalidOperationException("Iodine: OnCleanup must be called inside a root, memo or effect.");
        }

        g.AddCleanup(g.CurrentOwner, fn, state);
    }

    /// <summary>
    /// Runs <paramref name="fn"/> when the current owner goes: before its computation runs again, or when it is
    /// disposed.
    /// </summary>
    /// <param name="fn">The cleanup. An owner goes when, for example, its row is removed, its branch switched or its
    /// window closed.</param>
    /// <remarks>An owner's cleanups run newest first.</remarks>
    /// <exception cref="InvalidOperationException">No owner is running: there is no root, memo or effect around the
    /// call.</exception>
    public static void OnCleanup(Action fn)
    {
        var g = Graph.Current;
        if (g.CurrentOwner == 0)
        {
            throw new InvalidOperationException("Iodine: OnCleanup must be called inside a root, memo or effect.");
        }

        g.AddCleanup(g.CurrentOwner, fn);
    }

    /// <summary>Gets the number of effect runs on this thread since it started.</summary>
    /// <value>The count, for diagnostics and benchmarks.</value>
    public static long EffectRuns => Graph.Current.EffectRuns;

    /// <summary>
    /// Gives back this thread's unused graph capacity: the slots above the highest live node and link.
    /// </summary>
    /// <remarks>After closing a window, call <see cref="UI.TrimExcess"/>, which also trims the UI store.</remarks>
    public static void TrimExcess() => Graph.Current.TrimExcess();

    /// <summary>
    /// Gets the live graph records on this thread: owners, computations and observed sources, links, and cleanups.
    /// </summary>
    /// <value>The counts, for leak checks.</value>
    public static (int Nodes, int Links, int Cleanups) LiveCounts
    {
        get { var g = Graph.Current; return (g.LiveNodes, g.LiveLinks, g.LiveCleanups); }
    }
}

/// <summary>
/// A memo a model object keeps, such as a collection's index. Made where an owner runs, it belongs to that owner, as any
/// memo does. Made outside every owner, as a model kept in an app's own fields is, it waits for its first read and
/// joins the outermost owner around that, the window's root, so it goes when that window goes, and is made again if
/// read again later. Read first where no owner is around, it is made outside every owner and lives on, as a memo made
/// outside one does.
/// </summary>
internal sealed class LateMemo<T>
{
    readonly Func<T> _fn;
    Memo<T> _memo;
    bool _late;

    internal LateMemo(Func<T> fn)
    {
        _fn = fn;
        if (Graph.Current.CurrentOwner != 0)
        {
            _memo = Reactive.Memo(fn);
        }
        else
        {
            _late = true;
        }
    }

    internal T Value
    {
        get
        {
            if (_late && _memo.IsDisposed)
            {
                Make();
            }

            return _memo.Value;
        }
    }

    internal T Peek()
    {
        if (_late && _memo.IsDisposed)
        {
            Make();
        }

        return _memo.Peek();
    }

    void Make()
    {
        var g = Graph.Current;
        var owner = g.LastingOwner();
        if (owner.Id == 0)
        {
            _late = false;
        }

        g.RunAs(owner, static late => late._memo = Reactive.Memo(late._fn), this);
    }
}

/// <summary>
/// Starts the effects, memos and frame callbacks a reusable part runs for the window that shows it, such as a group
/// keeping its Tab stop, so that a part an app keeps in a field doesn't keep them, and the app, alive for good.
/// </summary>
/// <remarks>
/// <para>Made where an owner runs (inside a window's build, an effect or <see cref="Reactive.Root{T}"/>), it starts
/// at once, and what it makes belongs to that owner, as anything made there does.</para>
/// <para>Made outside every owner, as a part kept in an app's own field is, it waits. The first <see cref="Ensure"/>
/// starts it under the outermost owner around that call, through any list rows and branches: the window's root, or a
/// root the app made. What it made goes when that window goes, and an <see cref="Ensure"/> after that starts it again.
/// Call <see cref="Ensure"/> from each method that builds a node of the part, and before reading a memo it made. Where
/// no owner is around even then, it starts outside every owner and lives on, as an effect made outside one does. A
/// part shown in two windows at once runs under the first; once that window closes, it starts again the next time the
/// other builds a node of it.</para>
/// <para>The function runs untracked, and runs again each time it starts: it should only make computations and keep
/// their handles, holding its state elsewhere.</para>
/// <example>
/// <code>
/// public Tabs()
/// {
///     _start = new LateStart(() => Effect(Follow));
/// }
///
/// public Node List(Node node)
/// {
///     _start.Ensure();
///     return node.Role(Role.TabList);
/// }
/// </code>
/// </example>
/// <para>Use it on the UI thread, as every handle.</para>
/// </remarks>
public sealed class LateStart
{
    readonly Action _start;
    Owner _under;
    bool _late;

    /// <summary>Initializes a new instance of the <see cref="LateStart"/> class.</summary>
    /// <param name="start">Makes the part's effects, memos and frame callbacks.</param>
    /// <remarks>It starts at once if an owner runs; otherwise at the first <see cref="Ensure"/> inside a window.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="start"/> is <see langword="null"/>.</exception>
    public LateStart(Action start)
    {
        ArgumentNullException.ThrowIfNull(start);
        _start = start;
        if (Graph.Current.CurrentOwner != 0)
        {
            start();
        }
        else
        {
            _late = true;
        }
    }

    /// <summary>
    /// Starts it, if it was made outside every owner and has not started, or what it started has gone with its
    /// window.
    /// </summary>
    public void Ensure()
    {
        if (!_late || !_under.IsDisposed)
        {
            return;
        }

        var g = Graph.Current;
        _under = g.LastingOwner();
        if (_under.Id == 0)
        {
            _late = false;
        }

        g.RunAs(_under, static start => start(), _start);
    }
}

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

/// <summary>Represents an owner of child computations and cleanups.</summary>
/// <remarks>
/// It is a handle into the graph: copy it freely. <see cref="Dispose"/> can be called more than once.
/// </remarks>
public readonly struct Owner : IEquatable<Owner>
{
    internal readonly int Id, Gen;
    internal Owner(int id, int gen) { Id = id; Gen = gen; }

    /// <summary>Gets a value indicating whether the owner has been disposed.</summary>
    /// <value><see langword="true"/> if the owner is gone; otherwise, <see langword="false"/>.</value>
    /// <exception cref="InvalidOperationException">Asked on a thread with no UI.</exception>
    public bool IsDisposed => Id == 0 || !Graph.ForHandle.IsLive(Id, Gen);

    /// <summary>Disposes the owner, with everything it made, and runs its cleanups.</summary>
    /// <remarks>Disposing it again does nothing. Each cleanup runs even if one before it throws; the error is thrown
    /// once all have run, or an <see cref="AggregateException"/> when more than one threw.</remarks>
    /// <exception cref="InvalidOperationException">Called on a thread with no UI.</exception>
    public void Dispose()
    {
        if (Id != 0)
        {
            Graph.ForHandle.Dispose(Id, Gen);
        }
    }

    /// <inheritdoc />
    public bool Equals(Owner o) => Id == o.Id && Gen == o.Gen;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Owner o && Equals(o);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Id, Gen);
}

/// <summary>Represents a side effect that runs again when its dependencies change.</summary>
/// <remarks>It is a handle into the graph: copy it freely.</remarks>
public readonly struct Effect : IEquatable<Effect>
{
    internal readonly int Id, Gen;
    internal Effect(int id, int gen) { Id = id; Gen = gen; }

    /// <summary>Gets a value indicating whether the effect has been disposed.</summary>
    /// <value><see langword="true"/> if the effect is gone; otherwise, <see langword="false"/>.</value>
    /// <exception cref="InvalidOperationException">Asked on a thread with no UI.</exception>
    public bool IsDisposed => Id == 0 || !Graph.ForHandle.IsLive(Id, Gen);

    /// <summary>Disposes the effect, so that it never runs again, with what it made.</summary>
    /// <remarks>Disposing it again does nothing.</remarks>
    /// <exception cref="InvalidOperationException">Called on a thread with no UI.</exception>
    public void Dispose()
    {
        if (Id != 0)
        {
            Graph.ForHandle.Dispose(Id, Gen);
        }
    }

    /// <summary>Gives the effect a name for DevTools' graph view.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The effect.</returns>
    public Effect Named(string name)
    {
        var g = Graph.Current;
        if (g.IsLive(Id, Gen))
        {
            g.NotesNow.Name(Id, Gen, name);
        }

        return this;
    }

    /// <inheritdoc />
    public bool Equals(Effect o) => Id == o.Id && Gen == o.Gen;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Effect o && Equals(o);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Id, Gen);
}

/// <summary>Represents a cached derived value, computed again only when it is read after an input changed.</summary>
/// <typeparam name="T">The type of the value.</typeparam>
/// <remarks>It is a handle into the graph: copy it freely.</remarks>
public readonly struct Memo<T> : IEquatable<Memo<T>>
{
    internal readonly int Id, Gen;
    internal Memo(int id, int gen) { Id = id; Gen = gen; }

    /// <summary>Gets the memo's value, computing it first if an input changed.</summary>
    /// <value>The value. Reading it inside a computation subscribes the computation.</value>
    /// <exception cref="InvalidOperationException">Read on a thread with no UI.</exception>
    public T Value => Graph.ForHandle.ReadMemo<T>(Id, Gen, track: true);

    /// <summary>Reads the memo's value without subscribing the running computation.</summary>
    /// <returns>The value, brought up to date first if an input changed.</returns>
    /// <exception cref="InvalidOperationException">Read on a thread with no UI.</exception>
    public T Peek() => Graph.ForHandle.ReadMemo<T>(Id, Gen, track: false);

    /// <summary>Gets a value indicating whether the memo has been disposed.</summary>
    /// <value><see langword="true"/> if the memo is gone; otherwise, <see langword="false"/>.</value>
    /// <exception cref="InvalidOperationException">Asked on a thread with no UI.</exception>
    public bool IsDisposed => Id == 0 || !Graph.ForHandle.IsLive(Id, Gen);

    /// <summary>Disposes the memo.</summary>
    /// <remarks>Disposing it again does nothing.</remarks>
    /// <exception cref="InvalidOperationException">Called on a thread with no UI.</exception>
    public void Dispose()
    {
        if (Id != 0)
        {
            Graph.ForHandle.Dispose(Id, Gen);
        }
    }

    /// <summary>Gives the memo a name for DevTools' graph view.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The memo.</returns>
    public Memo<T> Named(string name)
    {
        var g = Graph.Current;
        if (g.IsLive(Id, Gen))
        {
            g.NotesNow.Name(Id, Gen, name);
        }

        return this;
    }

    /// <inheritdoc />
    public bool Equals(Memo<T> o) => Id == o.Id && Gen == o.Gen;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Memo<T> o && Equals(o);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Id, Gen);
}

/// <summary>
/// Tells which key is selected, subscribing each reader to its own key alone, as Solid's <c>createSelector</c> does.
/// </summary>
/// <typeparam name="TKey">The type of the keys.</typeparam>
/// <remarks>
/// Changing the selection runs again only the computations that read the old key and the new one, instead of every
/// row's. Each observed key is one graph record, with no object per key, released with its last observer. Made outside
/// every owner, as one kept in an app's field is, it starts following its source at its first read in a window and stops
/// when that window goes (see <see cref="LateStart"/>).
/// </remarks>
public sealed class Selector<TKey> : IKeyedSource where TKey : notnull
{
    readonly KeyedNodes<TKey> _keys = new();
    static readonly EqualityComparer<TKey> Eq = EqualityComparer<TKey>.Default;
    readonly LateStart _start;
    TKey _current = default!;
    bool _has;

    /// <summary>Initializes a new instance of the <see cref="Selector{TKey}"/> class.</summary>
    /// <param name="source">Gives the selected key; the selector follows it as it changes.</param>
    public Selector(Func<TKey> source) => _start = new LateStart(() => Reactive.Bind(this, source, static (s, v) => s.Select(v)));

    /// <summary>Initializes a new instance of the <see cref="Selector{TKey}"/> class.</summary>
    /// <param name="source">The signal holding the selected key.</param>
    public Selector(Signal<TKey> source) => _start = new LateStart(() => Reactive.Bind(this, source, static (s, v) => s.Select(v)));

    void Select(TKey v)
    {
        if (_has && Eq.Equals(v, _current))
        {
            return;
        }

        var prev = _current;
        bool hadPrev = _has;
        _current = v;
        _has = true;
        if (hadPrev)
        {
            _keys.Mark(prev);
        }

        _keys.Mark(v);
    }

    /// <summary>
    /// Returns whether <paramref name="key"/> is the selected key, subscribing the running computation to that key
    /// alone.
    /// </summary>
    /// <param name="key">The key to test.</param>
    /// <returns><see langword="true"/> if <paramref name="key"/> is selected; otherwise,
    /// <see langword="false"/>.</returns>
    public bool IsSelected(TKey key)
    {
        _start.Ensure();
        _keys.Track(this, key);
        return _has && Eq.Equals(key, _current);
    }

    void IKeyedSource.Release(int slot) => _keys.Release(slot);
}

/// <summary>
/// Tells which keys are in a set, subscribing each reader to its own key alone, as <see cref="Selector{TKey}"/> does
/// for one key.
/// </summary>
/// <typeparam name="TKey">The type of the keys.</typeparam>
/// <remarks>
/// A change to the set runs again only the computations for the keys that came into it or left it. For a toggle group,
/// whose pressed values are a set, pressing one restyles the toggles that changed, not every toggle.
/// Made outside every owner, it starts following its source at its first read in a window and stops when that window
/// goes (see <see cref="LateStart"/>).
/// </remarks>
public sealed class SetSelector<TKey> : IKeyedSource where TKey : notnull
{
    readonly KeyedNodes<TKey> _keys = new();
    static readonly EqualityComparer<TKey> Eq = EqualityComparer<TKey>.Default;
    readonly LateStart _start;
    ImmutableArray<TKey> _current = ImmutableArray<TKey>.Empty;

    /// <summary>Initializes a new instance of the <see cref="SetSelector{TKey}"/> class.</summary>
    /// <param name="source">Gives the set; the selector follows it as it changes. A default array counts as
    /// empty.</param>
    public SetSelector(Func<ImmutableArray<TKey>> source) => _start = new LateStart(() => Reactive.Bind(this, source, static (s, v) => s.Select(v)));

    /// <summary>Initializes a new instance of the <see cref="SetSelector{TKey}"/> class.</summary>
    /// <param name="source">The signal holding the set. A default array counts as empty.</param>
    public SetSelector(Signal<ImmutableArray<TKey>> source) => _start = new LateStart(() => Reactive.Bind(this, source, static (s, v) => s.Select(v)));

    void Select(ImmutableArray<TKey> next)
    {
        if (next.IsDefault)
        {
            next = ImmutableArray<TKey>.Empty;
        }

        var prev = _current;
        _current = next;
        foreach (var key in prev)
        {
            if (!Holds(next, key))
            {
                _keys.Mark(key);
            }
        }

        foreach (var key in next)
        {
            if (!Holds(prev, key))
            {
                _keys.Mark(key);
            }
        }
    }

    /// <summary>
    /// Returns whether the set holds <paramref name="key"/>, subscribing the running computation to that key alone.
    /// </summary>
    /// <param name="key">The key to test.</param>
    /// <returns><see langword="true"/> if the set holds <paramref name="key"/>; otherwise,
    /// <see langword="false"/>.</returns>
    public bool Contains(TKey key)
    {
        _start.Ensure();
        _keys.Track(this, key);
        return Holds(_current, key);
    }

    static bool Holds(ImmutableArray<TKey> set, TKey key)
    {
        foreach (var k in set)
        {
            if (Eq.Equals(k, key))
            {
                return true;
            }
        }

        return false;
    }

    void IKeyedSource.Release(int slot) => _keys.Release(slot);
}

/// <summary>
/// The graph records of a keyed source, one per observed key. A key's graph node keeps the key's slot here (in its
/// Slot), so releasing a node finds its key without a second dictionary. Freed slots chain through a free list.
/// </summary>
internal sealed class KeyedNodes<TKey> : ITrimmable where TKey : notnull
{
    readonly Dictionary<TKey, int> _nodes = new();
    TKey[] _keys = [];
    int[] _nextFree = [];
    int _slots, _freeSlot = -1;
    bool _kept;

    public long ReservedBytes =>
        (long)_keys.Length * (Unsafe.SizeOf<TKey>() + sizeof(int)) + (long)_nodes.EnsureCapacity(0) * (Unsafe.SizeOf<TKey>() + 4 * sizeof(int));

    /// <summary>Give back the key slots above the highest one in use, and the map's spare room.</summary>
    public void TrimExcess()
    {
        var free = new bool[_slots];
        for (int f = _freeSlot; f >= 0; f = _nextFree[f])
        {
            free[f] = true;
        }

        int top = _slots;
        while (top > 0 && free[top - 1])
        {
            top--;
        }

        _freeSlot = -1;
        for (int f = top - 1; f >= 0; f--)
        {
            if (free[f])
            {
                _nextFree[f] = _freeSlot;
                _freeSlot = f;
            }
        }

        _slots = top;
        if (top < _keys.Length)
        {
            Array.Resize(ref _keys, top);
            Array.Resize(ref _nextFree, top);
        }

        _nodes.TrimExcess();
    }

    /// <summary>Subscribe the running computation to <paramref name="key"/>, if one is running.</summary>
    public void Track(IKeyedSource owner, TKey key)
    {
        var g = Graph.Current;
        if (g.Listener == 0)
        {
            return;
        }

        if (!_nodes.TryGetValue(key, out var node))
        {
            node = g.CreateKeyedSource(owner);
            _nodes[key] = node;
            int slot = _freeSlot;
            if (slot >= 0)
            {
                _freeSlot = _nextFree[slot];
            }
            else
            {
                if (_slots == _keys.Length)
                {
                    if (!_kept)
                    {
                        _kept = true;
                        g.Keep(this);
                    }

                    int n = Math.Max(16, _slots * 2);
                    Array.Resize(ref _keys, n);
                    Array.Resize(ref _nextFree, n);
                }
                slot = _slots++;
            }
            _keys[slot] = key;
            g.Nodes[node].Slot = slot;
        }
        g.Track(node);
    }

    /// <summary>Re-run what reads <paramref name="key"/>.</summary>
    public void Mark(TKey key)
    {
        if (_nodes.TryGetValue(key, out var node))
        {
            Graph.Current.MarkSubscribers(node, State.Dirty);
        }
    }

    public void Release(int slot)
    {
        _nodes.Remove(_keys[slot]);
        _keys[slot] = default!;
        _nextFree[slot] = _freeSlot;
        _freeSlot = slot;
    }
}

/// <summary>Storage the graph trims and counts along with its own arrays.</summary>
internal interface ITrimmable
{
    /// <summary>The bytes its arrays hold, used or not.</summary>
    long ReservedBytes { get; }

    /// <summary>Give back what lies above what is in use.</summary>
    void TrimExcess();
}

/// <summary>A source made of several graph records (one per key) that must forget a key when it is released.</summary>
internal interface IKeyedSource
{
    /// <summary>Nothing observes the key any more. <paramref name="slot"/> is what its owner put in the node's Slot.</summary>
    void Release(int slot);
}

internal enum NodeKind : byte { Free, Owner, Effect, Memo, Source }

/// <summary>How a computation runs, per kind and type: one shared instance per closed generic type.</summary>
internal abstract class ComputeOps
{
    /// <summary>Run the user function; return true if the node's value changed (memos only).</summary>
    public abstract bool Execute(Graph g, int node);

    /// <summary>Release typed storage when the node is disposed.</summary>
    public virtual void Release(Graph g, int node) { }

    /// <summary>For tools: what the computation is ("effect", "binding", "text", "memo").</summary>
    public virtual string Kind => "effect";

    /// <summary>For tools: whether the computation writes to the UI node in its record's Slot and Aux.</summary>
    public virtual bool BindsNode => false;

    /// <summary>For tools: the computation's value, if it keeps one.</summary>
    public virtual string? Describe(Graph g, int node) => null;
}

internal sealed class EffectOps : ComputeOps
{
    public static readonly EffectOps Instance = new();
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        Unsafe.As<Action>(g.Nodes[node].Fn)!();
        return false;
    }
}

internal sealed class BindOps<TTarget, T> : ComputeOps where TTarget : class
{
    public static readonly BindOps<TTarget, T> Instance = new();
    public override string Kind => "binding";
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var compute = Unsafe.As<Func<T>>(n.Fn)!;
        var target = Unsafe.As<TTarget>(n.Target)!;
        var apply = Unsafe.As<Action<TTarget, T>>(g.ApplyOf(node));
        apply(target, compute());
        return false;
    }
}

internal sealed class BindSignalOps<TTarget, T> : ComputeOps where TTarget : class
{
    public static readonly BindSignalOps<TTarget, T> Instance = new();
    public override string Kind => "binding";
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var source = Unsafe.As<Signal<T>>(n.Fn)!;
        var target = Unsafe.As<TTarget>(n.Target)!;
        var apply = Unsafe.As<Action<TTarget, T>>(g.ApplyOf(node));
        apply(target, source.Value);
        return false;
    }
}

/// <summary>A binding whose target is a UI node handle, kept as two ints in the effect's record.</summary>
internal sealed class NodeBindOps<T> : ComputeOps
{
    public static readonly NodeBindOps<T> Instance = new();
    public override string Kind => "binding";
    public override bool BindsNode => true;
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var ui = g.Ui!;
        if (!ui.Tree.IsLive(n.Slot, n.Aux))
        {
            return false;
        }

        int slot = n.Slot, gen = n.Aux;
        var compute = Unsafe.As<Func<T>>(n.Fn)!;
        var apply = Unsafe.As<Action<Node, T>>(n.Target)!;
        var value = compute();
        if (ui.Tree.IsLive(slot, gen))
        {
            apply(new Node(ui, slot, gen), value);
        }

        return false;
    }
}

/// <summary>A binding whose target is a UI node handle and whose function takes a state, kept in the record's Target.</summary>
internal sealed class NodeStateBindOps<TState> : ComputeOps where TState : class
{
    public static readonly NodeStateBindOps<TState> Instance = new();
    public override string Kind => "binding";
    public override bool BindsNode => true;
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var ui = g.Ui!;
        if (!ui.Tree.IsLive(n.Slot, n.Aux))
        {
            return false;
        }

        var apply = Unsafe.As<Action<Node, TState>>(n.Fn)!;
        apply(new Node(ui, n.Slot, n.Aux), Unsafe.As<TState>(n.Target)!);
        return false;
    }
}

internal sealed class NodeTextOps : ComputeOps
{
    public static readonly NodeTextOps Instance = new();
    public override string Kind => "text";
    public override bool BindsNode => true;
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var ui = g.Ui!;
        if (!ui.Tree.IsLive(n.Slot, n.Aux))
        {
            return false;
        }

        ui.WriteText(new Node(ui, n.Slot, n.Aux), Unsafe.As<Action<TextBuilder>>(n.Fn)!);
        return false;
    }
}

internal sealed class NodeBindSignalOps<T> : ComputeOps
{
    public static readonly NodeBindSignalOps<T> Instance = new();
    public override string Kind => "binding";
    public override bool BindsNode => true;
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var ui = g.Ui!;
        if (!ui.Tree.IsLive(n.Slot, n.Aux))
        {
            return false;
        }

        var source = Unsafe.As<Signal<T>>(n.Fn)!;
        var apply = Unsafe.As<Action<Node, T>>(n.Target)!;
        apply(new Node(ui, n.Slot, n.Aux), source.Read(g));
        return false;
    }
}

internal sealed class MemoOps<T> : ComputeOps
{
    public static readonly MemoOps<T> Instance = new();
    public override string Kind => "memo";

    public override string? Describe(Graph g, int node) =>
        g.Nodes[node].HasValue ? GraphNotes.Format(g.Store<T>().Values[g.Nodes[node].Slot]) : "not read yet";

    public override bool Execute(Graph g, int node)
    {
        var v = Unsafe.As<Func<T>>(g.Nodes[node].Fn)!();
        var store = g.Store<T>();
        int slot = g.Nodes[node].Slot;
        ref var current = ref store.Values[slot];
        if (g.Nodes[node].HasValue)
        {
            var eq = g.Nodes[node].Target as IEqualityComparer<T>;
            if (eq is null ? EqualityComparer<T>.Default.Equals(v, current) : eq.Equals(v, current))
            {
                return false;
            }
        }
        current = v;
        g.Nodes[node].HasValue = true;
        return true;
    }

    public override void Release(Graph g, int node) => g.Store<T>().Free(g.Nodes[node].Slot);
}

/// <summary>Values of one type, indexed by slot; freed slots are reused.</summary>
internal sealed class ValueStore<T> : ITrimmable
{
    public T[] Values = new T[64];
    int _count = 1;
    int[] _free = new int[16];
    int _freeCount;

    public long ReservedBytes => (long)Values.Length * Unsafe.SizeOf<T>() + (long)_free.Length * sizeof(int);

    /// <summary>Give back the slots above the highest one in use, and the free list's spare room.</summary>
    public void TrimExcess()
    {
        var free = new bool[_count];
        for (int i = 0; i < _freeCount; i++)
        {
            free[_free[i]] = true;
        }

        int top = _count;
        while (top > 1 && free[top - 1])
        {
            top--;
        }

        int kept = 0;
        for (int i = 0; i < _freeCount; i++)
        {
            if (_free[i] < top)
            {
                _free[kept++] = _free[i];
            }
        }

        _freeCount = kept;
        _count = top;
        if (Math.Max(64, top) < Values.Length)
        {
            Array.Resize(ref Values, Math.Max(64, top));
        }

        if (Math.Max(16, kept) < _free.Length)
        {
            Array.Resize(ref _free, Math.Max(16, kept));
        }
    }

    public int Alloc()
    {
        if (_freeCount > 0)
        {
            return _free[--_freeCount];
        }

        if (_count == Values.Length)
        {
            Array.Resize(ref Values, _count + _count / 2);
        }

        return _count++;
    }

    public void Free(int slot)
    {
        Values[slot] = default!;
        if (_freeCount == _free.Length)
        {
            Array.Resize(ref _free, _freeCount * 2);
        }

        _free[_freeCount++] = slot;
    }
}

internal static class TypeKeys { internal static int Next; }
internal static class TypeKey<T> { internal static readonly int Id = Interlocked.Increment(ref TypeKeys.Next); }

/// <summary>
/// The dependency graph for one thread, stored as arrays:
/// <list type="bullet">
/// <item><see cref="Nodes"/>: one record per owner, effect, memo, or observed source, with a
/// generation number so a stale handle is detected after its slot is reused.</item>
/// <item><see cref="Links"/>: one record per dependency edge, on two intrusive doubly-linked lists
/// (the subscriber's dependencies and the source's subscribers), so subscribing and unsubscribing
/// are O(1) and re-running a computation that reads the same things in the same order reuses its
/// links without touching the allocator (the scheme alien-signals uses).</item>
/// <item>Each node's references (the user's delegate, a binding's target) sit in its record.</item>
/// </list>
/// Index 0 means "none" everywhere.
/// </summary>
internal sealed class Graph
{
    [ThreadStatic] static Graph? t_current;

    internal static Graph Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => t_current ??= new Graph();
    }

    /// <summary>This thread's graph, or null when nothing reactive has run on it.</summary>
    internal static Graph? Existing
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => t_current;
    }

    /// <summary>
    /// The graph a handle (an owner, effect or memo) is used in: this thread's. A thread with none, such as a pool
    /// thread an await resumed on, made no handle, so using one there is a mistake.
    /// </summary>
    internal static Graph ForHandle => t_current ?? throw new InvalidOperationException(
        "Iodine: an owner, effect or memo was used on a thread with no UI. Use it on the UI thread: Dispatcher.Post, or await InvokeAsync, from the thread doing the work.");

    /// <summary>
    /// Everything about one node in one record (72 bytes), so running an effect touches one or two
    /// cache lines. (Splitting the references into parallel arrays measured about 30% slower on cold
    /// caches, which is what a UI update after a full frame sees.) What few nodes have lives in side
    /// tables, flagged in <see cref="Marks"/>: cleanups (owners of a list or a branch), the apply
    /// function of a binding to an object (a list, a branch, a selector), and the error a memo threw.
    /// A binding to a UI node keeps its apply function in <see cref="Target"/>.
    /// </summary>
    internal struct NodeData
    {
        public ComputeOps? Ops;
        public object? Fn;
        public object? Target;
        public NodeKind Kind;
        public State State;
        public bool HasValue;
        public NodeMarks Marks;
        public int Gen;
        public int DepsHead, DepsTail;
        public int SubsHead, SubsTail;
        public int Parent, FirstChild, PrevSibling, NextSibling;
        public int Slot;
        public int Aux;
    }

    /// <summary>
    /// What a node has in the side tables (<see cref="Cleanups"/>, <see cref="Apply"/>, <see cref="Error"/>), and
    /// whether its function is running now (<see cref="Running"/>): a computation disposed while it runs keeps its
    /// slot until the run ends, so what the rest of the run reads and makes is not tied to a slot given to another.
    /// </summary>
    [Flags]
    internal enum NodeMarks : byte { None = 0, Cleanups = 1, Apply = 2, Error = 4, Running = 8 }

    readonly Dictionary<int, int> _cleanupHeads = new();
    readonly Dictionary<int, object> _applies = new();
    readonly Dictionary<int, ExceptionDispatchInfo> _errors = new();

    internal object ApplyOf(int node) => _applies[node];

    internal struct Link
    {
        public int Dep, Sub;
        public int PrevDep, NextDep;
        public int PrevSub, NextSub;
    }

    internal NodeData[] Nodes = new NodeData[256];
    int _nodeCount = 1, _freeNode;

    internal Link[] Links = new Link[1024];
    int _linkCount = 1, _freeLink;

    Delegate?[] _cleanupFn = new Delegate?[64];
    object?[] _cleanupState = new object?[64];
    int[] _cleanupNext = new int[64];
    int _cleanupCount = 1, _freeCleanup;

    object?[] _stores = new object?[16];

    /// <summary>The thread's UI store, once it has one: node bindings rebuild their node handles with it.</summary>
    internal UiStore? Ui;
    internal int Listener;
    internal int CurrentOwner;
    internal int BatchDepth;
    internal Action? AfterBatch;
    bool _flushing;
    (int Id, int Gen)[] _queue = new (int, int)[64], _running = new (int, int)[64];
    int _queueCount;
    (int Id, int Gen)[] _ancestors = new (int, int)[32];
    int _ancestorCount;
    (int Id, int Gen)[] _dispose = new (int, int)[64];
    int _disposeCount;

    internal long EffectRuns;
    internal int LiveNodes, LiveLinks, LiveCleanups;

    Graph()
    {
        Dispatcher.Current.Scope ??= BatchingScope.Instance;
        Records = GraphNotes.RecordingFromStart();
    }

    /// <summary>Whether this graph keeps creation sites and run counts for tools: while DevTools is open on its thread.</summary>
    internal bool Records;
    internal int DevToolsOpen;

    /// <summary>Whether this thread has a graph, and it records. Makes no graph.</summary>
    internal static bool RecordsHere => t_current is { Records: true };

    /// <summary>What tools are told about this thread's graph: names always, sites and run counts while recording.</summary>
    internal GraphNotes? Notes;
    internal GraphNotes NotesNow => Notes ??= new GraphNotes();

    /// <summary>One past the highest node slot ever used: tools scan below it.</summary>
    internal int NodeLimit => _nodeCount;

    sealed class BatchingScope : IDispatchScope
    {
        public static readonly BatchingScope Instance = new();
        public void Enter() => Current.BatchDepth++;
        public void Exit()
        {
            var g = Current;
            if (--g.BatchDepth != 0)
            {
                return;
            }

            g.Flush();
            if (g.AfterBatch is { } after)
            {
                g.AfterBatch = null;
                after();
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool IsLive(int id, int gen) =>
        id != 0 && (uint)id < (uint)Nodes.Length && Nodes[id].Gen == gen && Nodes[id].Kind != NodeKind.Free;

    int AllocNode(NodeKind kind, int parent)
    {
        if (parent != 0 && Nodes[parent].Kind == NodeKind.Free)
        {
            parent = 0;
        }

        int id;
        if (_freeNode != 0)
        {
            id = _freeNode;
            _freeNode = Nodes[id].NextSibling;
        }
        else
        {
            if (_nodeCount == Nodes.Length)
            {
                GrowNodes();
            }

            id = _nodeCount++;
        }
        int gen = Nodes[id].Gen + 1;
        Nodes[id] = new NodeData { Kind = kind, Gen = gen, Parent = parent };
        if (parent != 0)
        {
            int first = Nodes[parent].FirstChild;
            Nodes[id].NextSibling = first;
            if (first != 0)
            {
                Nodes[first].PrevSibling = id;
            }

            Nodes[parent].FirstChild = id;
        }
        LiveNodes++;
        return id;
    }

    void GrowNodes()
    {
        int old = Nodes.Length;
        Array.Resize(ref Nodes, old + old / 2);
        if (_genFloor != 0)
        {
            for (int i = old; i < Nodes.Length; i++)
            {
                Nodes[i].Gen = _genFloor;
            }
        }
    }

    int _genFloor;

    readonly List<WeakReference<ITrimmable>> _kept = new();

    /// <summary>Trim and count <paramref name="storage"/> with the graph for as long as something else keeps it.</summary>
    internal void Keep(ITrimmable storage) => _kept.Add(new WeakReference<ITrimmable>(storage));

    internal long ReservedBytes
    {
        get
        {
            long bytes = (long)Nodes.Length * Unsafe.SizeOf<NodeData>() + (long)Links.Length * Unsafe.SizeOf<Link>()
                + (long)_cleanupFn.Length * (2 * IntPtr.Size + sizeof(int))
                + (long)(_queue.Length + _running.Length + _ancestors.Length + _dispose.Length) * 2 * sizeof(int)
                + (Notes?.ReservedBytes ?? 0);
            foreach (var store in _stores)
            {
                if (store is ITrimmable t)
                {
                    bytes += t.ReservedBytes;
                }
            }

            foreach (var weak in _kept)
            {
                if (weak.TryGetTarget(out var t))
                {
                    bytes += t.ReservedBytes;
                }
            }

            return bytes;
        }
    }

    /// <summary>
    /// Let the kept tables give back what they can first, which may free nodes, then give back node and link slots
    /// above the highest live one (all of them once nothing is live) and shrink the side tables. Live records keep their slots, so every live handle stays valid; a handle
    /// to a slot given back stays stale, because a slot made again starts above its generation.
    /// </summary>
    internal void TrimExcess()
    {
        if (Listener != 0 || CurrentOwner != 0 || _flushing || BatchDepth != 0)
        {
            throw new InvalidOperationException("Iodine: TrimExcess cannot run inside a computation, a batch or a flush.");
        }

        _kept.RemoveAll(static weak => !weak.TryGetTarget(out _));
        for (int i = 0; i < _kept.Count; i++)
        {
            if (_kept[i].TryGetTarget(out var t))
            {
                t.TrimExcess();
            }
        }

        int top = _nodeCount;
        while (top > 1 && Nodes[top - 1].Kind == NodeKind.Free)
        {
            top--;
        }

        if (top < _nodeCount)
        {
            for (int i = top; i < _nodeCount; i++)
            {
                _genFloor = Math.Max(_genFloor, Nodes[i].Gen);
            }

            int head = 0, tail = 0;
            for (int f = _freeNode; f != 0;)
            {
                int next = Nodes[f].NextSibling;
                if (f < top)
                {
                    if (tail == 0)
                    {
                        head = f;
                    }
                    else
                    {
                        Nodes[tail].NextSibling = f;
                    }

                    tail = f;
                }
                f = next;
            }
            if (tail != 0)
            {
                Nodes[tail].NextSibling = 0;
            }

            _freeNode = head;
            _nodeCount = top;
        }
        int cap = Math.Max(256, top);
        if (cap < Nodes.Length)
        {
            Array.Resize(ref Nodes, cap);
        }

        int ltop = _linkCount;
        while (ltop > 1 && Links[ltop - 1].Dep == 0)
        {
            ltop--;
        }

        if (ltop < _linkCount)
        {
            int head = 0, tail = 0;
            for (int f = _freeLink; f != 0;)
            {
                int next = Links[f].NextDep;
                if (f < ltop)
                {
                    if (tail == 0)
                    {
                        head = f;
                    }
                    else
                    {
                        Links[tail].NextDep = f;
                    }

                    tail = f;
                }
                f = next;
            }
            if (tail != 0)
            {
                Links[tail].NextDep = 0;
            }

            _freeLink = head;
            _linkCount = ltop;
        }
        int lcap = Math.Max(256, ltop);
        if (lcap < Links.Length)
        {
            Array.Resize(ref Links, lcap);
        }

        _cleanupHeads.TrimExcess();
        _applies.TrimExcess();
        TrimCleanups();
        TrimStack(ref _queue, _queueCount, 64);
        TrimStack(ref _running, 0, 64);
        TrimStack(ref _ancestors, _ancestorCount, 32);
        TrimStack(ref _dispose, _disposeCount, 64);
        foreach (var store in _stores)
        {
            (store as ITrimmable)?.TrimExcess();
        }

        Notes?.TrimExcess(_nodeCount);
    }

    static void TrimStack(ref (int Id, int Gen)[] stack, int count, int floor)
    {
        if (Math.Max(floor, count) < stack.Length)
        {
            Array.Resize(ref stack, Math.Max(floor, count));
        }
    }

    void TrimCleanups()
    {
        int top = _cleanupCount;
        while (top > 1 && _cleanupFn[top - 1] is null)
        {
            top--;
        }

        if (top < _cleanupCount)
        {
            int head = 0, tail = 0;
            for (int f = _freeCleanup; f != 0;)
            {
                int next = _cleanupNext[f];
                if (f < top)
                {
                    if (tail == 0)
                    {
                        head = f;
                    }
                    else
                    {
                        _cleanupNext[tail] = f;
                    }

                    tail = f;
                }
                f = next;
            }
            if (tail != 0)
            {
                _cleanupNext[tail] = 0;
            }

            _freeCleanup = head;
            _cleanupCount = top;
        }

        int cap = Math.Max(64, top);
        if (cap < _cleanupFn.Length)
        {
            Array.Resize(ref _cleanupFn, cap);
            Array.Resize(ref _cleanupState, cap);
            Array.Resize(ref _cleanupNext, cap);
        }
    }

    void FreeNode(int id)
    {
        ref var n = ref Nodes[id];
        if ((n.Marks & (NodeMarks.Apply | NodeMarks.Error)) != 0)
        {
            _applies.Remove(id);
            _errors.Remove(id);
        }

        int gen = n.Gen;
        n = default;
        n.Gen = gen;
        n.NextSibling = _freeNode;
        _freeNode = id;
        LiveNodes--;
    }

    /// <summary>
    /// A new owner. It sees the context values the code creating it sees: those of its parent, or for a
    /// detached owner (a list row, a branch) those of the owner running now. An owner's record keeps them in
    /// <see cref="NodeData.Target"/>, which owners do not otherwise use. A detached owner made while a computation
    /// runs keeps that computation in <see cref="NodeData.Slot"/> and <see cref="NodeData.Aux"/>, also unused by
    /// owners, so that <see cref="RunTop"/> brings it up to date before anything the owner holds.
    /// </summary>
    internal Owner CreateOwner(int parent, ContextFrame? provide = null)
    {
        var frame = FrameAt(parent != 0 ? parent : CurrentOwner);
        if (provide != null)
        {
            provide.Next = frame;
            frame = provide;
        }
        int id = AllocNode(NodeKind.Owner, parent);
        ref var n = ref Nodes[id];
        n.Target = frame;
        if (parent == 0 && CurrentOwner != 0)
        {
            n.Slot = CurrentOwner;
            n.Aux = Nodes[CurrentOwner].Gen;
        }

        return new Owner(id, n.Gen);
    }

    /// <summary>The context values seen from <paramref name="node"/>: those of the nearest owner at or above it.</summary>
    internal ContextFrame? FrameAt(int node)
    {
        for (int n = node; n != 0; n = Nodes[n].Parent)
        {
            if (Nodes[n].Kind == NodeKind.Owner)
            {
                return Unsafe.As<ContextFrame>(Nodes[n].Target);
            }
        }

        return null;
    }

    /// <summary>The value provided for <paramref name="key"/> nearest the code running now, or null.</summary>
    internal object? FindContext(int key)
    {
        for (var f = FrameAt(CurrentOwner != 0 ? CurrentOwner : Listener); f != null; f = f.Next)
        {
            if (f.Key == key)
            {
                return f.Value;
            }
        }

        return null;
    }

    /// <summary>
    /// An effect threw: hand the error to the nearest error boundary above it. Returns false when there is
    /// none (or the boundary is itself failing), and the error goes on up as before.
    /// </summary>
    bool RouteError(int effect, Exception error)
    {
        for (var f = FrameAt(Nodes[effect].Parent); f != null; f = f.Next)
        {
            if (f.Key == ContextFrame.ErrorKey && Unsafe.As<IErrorSink>(f.Value).Report(error))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The owner new nodes would belong to now, as a handle that knows when it is gone; default when none.</summary>
    internal Owner CurrentOwnerHandle => CurrentOwner == 0 ? default : new Owner(CurrentOwner, Nodes[CurrentOwner].Gen);

    /// <summary>
    /// The outermost owner around what runs now, following list rows and branches up through the computations that
    /// made them: a window's root, or a root the app made. What a model object starts late joins it, so it lasts as
    /// long as the window using the model, not one row or branch of it.
    /// </summary>
    internal Owner LastingOwner()
    {
        int found = 0;
        for (int id = CurrentOwner; id != 0; id = Above(id))
        {
            if (Nodes[id].Kind == NodeKind.Owner)
            {
                found = id;
            }
        }

        return found == 0 ? default : new Owner(found, Nodes[found].Gen);
    }

    /// <summary>
    /// Run code that <paramref name="owner"/> made but the frame loop calls (a timer, a frame callback) as if
    /// inside it: what it makes belongs to the owner, context reads see the owner's, nothing is tracked, and an
    /// error goes to the nearest error boundary above the owner, or on up as before when there is none. Once the owner
    /// is gone the code doesn't run: its cleanup should have stopped it, and what it made would belong to nothing.
    /// </summary>
    internal void RunAs<TArg>(Owner owner, Action<TArg> action, TArg arg)
    {
        if (owner.Id != 0 && !IsLive(owner.Id, owner.Gen))
        {
            return;
        }

        var (pl, po) = (Listener, CurrentOwner);
        Listener = 0;
        CurrentOwner = owner.Id;
        try { action(arg); }
        catch (Exception error)
        {
            Listener = pl; CurrentOwner = po;
            if (IsLive(owner.Id, owner.Gen) && RouteErrorFrom(owner.Id, error))
            {
                return;
            }

            throw;
        }
        Listener = pl;
        CurrentOwner = po;
    }

    /// <summary>
    /// Hand an error from work <paramref name="owner"/> started but that ended later (an await) to the nearest error
    /// boundary above the owner. Returns false when the owner is gone or no boundary takes it.
    /// </summary>
    internal bool TryRouteError(Owner owner, Exception error) =>
        owner.Id != 0 && IsLive(owner.Id, owner.Gen) && RouteErrorFrom(owner.Id, error);

    /// <summary>As <see cref="RouteError"/>, for code run under <paramref name="node"/>: the nearest boundary at or above it.</summary>
    bool RouteErrorFrom(int node, Exception error)
    {
        for (var f = FrameAt(node); f != null; f = f.Next)
        {
            if (f.Key == ContextFrame.ErrorKey && Unsafe.As<IErrorSink>(f.Value).Report(error))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Creates an effect. <paramref name="apply"/> is only for a binding to an object (<paramref name="target"/>); it goes in the side table.</summary>
    internal Effect CreateEffect(ComputeOps ops, object fn, object? target, object? apply, int slot = 0, int aux = 0)
    {
        int id = AllocNode(NodeKind.Effect, CurrentOwner);
        ref var n = ref Nodes[id];
        n.Ops = ops; n.Fn = fn; n.Target = target;
        if (apply != null)
        {
            _applies[id] = apply;
            n.Marks |= NodeMarks.Apply;
        }
        n.Slot = slot; n.Aux = aux;
        int gen = n.Gen;
        Update(id);
        FlushQueued();
        return new Effect(id, gen);
    }

    internal Memo<T> CreateMemo<T>(Func<T> fn, IEqualityComparer<T>? eq)
    {
        int id = AllocNode(NodeKind.Memo, CurrentOwner);
        int slot = Store<T>().Alloc();
        ref var n = ref Nodes[id];
        n.Ops = MemoOps<T>.Instance; n.Fn = fn; n.Target = eq;
        n.Slot = slot;
        n.State = State.Dirty;
        return new Memo<T>(id, n.Gen);
    }

    internal int CreateKeyedSource(IKeyedSource owner)
    {
        int id = AllocNode(NodeKind.Source, parent: 0);
        Nodes[id].Target = owner;
        return id;
    }

    internal T RunWithOwner<T>(Owner owner, Func<T> fn)
    {
        var (pl, po) = (Listener, CurrentOwner);
        Listener = 0;
        CurrentOwner = owner.Id;
        try { return fn(); }
        finally { Listener = pl; CurrentOwner = po; }
    }

    internal TResult RunWithOwner<TState, TResult>(Owner owner, TState state, Func<TState, TResult> fn)
    {
        var (pl, po) = (Listener, CurrentOwner);
        Listener = 0;
        CurrentOwner = owner.Id;
        try { return fn(state); }
        finally { Listener = pl; CurrentOwner = po; }
    }

    internal ValueStore<T> Store<T>()
    {
        int key = TypeKey<T>.Id;
        if (key >= _stores.Length)
        {
            Array.Resize(ref _stores, Math.Max(key + 1, _stores.Length * 2));
        }

        var s = _stores[key];
        if (s == null)
        {
            _stores[key] = s = new ValueStore<T>();
        }

        return Unsafe.As<ValueStore<T>>(s);
    }

    internal T ReadMemo<T>(int id, int gen, bool track)
    {
        if (!IsLive(id, gen))
        {
            throw new ObjectDisposedException(nameof(Memo<T>));
        }

        if (Nodes[id].State != State.Clean)
        {
            UpdateIfNecessary(id);
            FlushQueued();
            if (!IsLive(id, gen))
            {
                throw new ObjectDisposedException(nameof(Memo<T>));
            }
        }

        if (track && Listener != 0)
        {
            Track(id);
        }

        if ((Nodes[id].Marks & NodeMarks.Error) != 0)
        {
            _errors[id].Throw();
        }

        return Store<T>().Values[Nodes[id].Slot];
    }

    internal void AddCleanup(int owner, Action fn) => AddCleanup(owner, fn, null);

    internal void AddCleanup(int owner, Delegate fn, object? state)
    {
        int c;
        if (_freeCleanup != 0)
        {
            c = _freeCleanup;
            _freeCleanup = _cleanupNext[c];
        }
        else
        {
            if (_cleanupCount == _cleanupFn.Length)
            {
                Array.Resize(ref _cleanupFn, _cleanupCount * 2);
                Array.Resize(ref _cleanupState, _cleanupCount * 2);
                Array.Resize(ref _cleanupNext, _cleanupCount * 2);
            }
            c = _cleanupCount++;
        }
        _cleanupFn[c] = fn;
        _cleanupState[c] = state;
        ref var o = ref Nodes[owner];
        _cleanupNext[c] = (o.Marks & NodeMarks.Cleanups) != 0 ? _cleanupHeads[owner] : 0;
        _cleanupHeads[owner] = c;
        o.Marks |= NodeMarks.Cleanups;
        LiveCleanups++;
    }

    /// <summary>Subscribe the running computation to a signal, giving the signal a graph record if it has none.</summary>
    internal void TrackSource(object signal, ref int node, ref int gen)
    {
        if (!IsLive(node, gen))
        {
            node = AllocNode(NodeKind.Source, parent: 0);
            gen = Nodes[node].Gen;
            Nodes[node].Fn = signal;
        }
        Track(node);
    }

    /// <summary>
    /// Record that <see cref="Listener"/> read <paramref name="dep"/>. While a computation runs its
    /// DepsTail is a cursor over last run's dependency list: a read that matches the next link just
    /// advances the cursor; anything else splices in a new link at the cursor. Links left after the
    /// cursor when the run ends are dependencies that were not read this time (see EndTracking).
    /// </summary>
    internal void Track(int dep)
    {
        int sub = Listener;
        int prev = Nodes[sub].DepsTail;
        if (prev != 0 && Links[prev].Dep == dep)
        {
            return;
        }

        int next = prev != 0 ? Links[prev].NextDep : Nodes[sub].DepsHead;
        if (next != 0 && Links[next].Dep == dep)
        {
            Nodes[sub].DepsTail = next;
            return;
        }

        int l = AllocLink();
        ref var link = ref Links[l];
        link.Dep = dep;
        link.Sub = sub;
        link.PrevDep = prev;
        link.NextDep = next;
        if (prev != 0)
        {
            Links[prev].NextDep = l;
        }
        else
        {
            Nodes[sub].DepsHead = l;
        }

        if (next != 0)
        {
            Links[next].PrevDep = l;
        }

        Nodes[sub].DepsTail = l;

        int tail = Nodes[dep].SubsTail;
        link.PrevSub = tail;
        link.NextSub = 0;
        if (tail != 0)
        {
            Links[tail].NextSub = l;
        }
        else
        {
            Nodes[dep].SubsHead = l;
        }

        Nodes[dep].SubsTail = l;
    }

    int AllocLink()
    {
        int l;
        if (_freeLink != 0)
        {
            l = _freeLink;
            _freeLink = Links[l].NextDep;
        }
        else
        {
            if (_linkCount == Links.Length)
            {
                Array.Resize(ref Links, _linkCount + _linkCount / 2);
            }

            l = _linkCount++;
        }
        LiveLinks++;
        return l;
    }

    void FreeLink(int l)
    {
        Links[l] = default;
        Links[l].NextDep = _freeLink;
        _freeLink = l;
        LiveLinks--;
    }

    /// <summary>Remove a link from its dependency's subscriber list; release a source nobody observes any more.</summary>
    void DetachFromDep(int l)
    {
        ref var link = ref Links[l];
        int dep = link.Dep;
        if (link.PrevSub != 0)
        {
            Links[link.PrevSub].NextSub = link.NextSub;
        }
        else
        {
            Nodes[dep].SubsHead = link.NextSub;
        }

        if (link.NextSub != 0)
        {
            Links[link.NextSub].PrevSub = link.PrevSub;
        }
        else
        {
            Nodes[dep].SubsTail = link.PrevSub;
        }

        if (Nodes[dep].SubsHead == 0 && Nodes[dep].Kind == NodeKind.Source)
        {
            (Nodes[dep].Target as IKeyedSource)?.Release(Nodes[dep].Slot);
            FreeNode(dep);
        }
    }

    /// <summary>Remove a link from its subscriber's dependency list.</summary>
    void DetachFromSub(int l)
    {
        ref var link = ref Links[l];
        int sub = link.Sub;
        if (link.PrevDep != 0)
        {
            Links[link.PrevDep].NextDep = link.NextDep;
        }
        else
        {
            Nodes[sub].DepsHead = link.NextDep;
        }

        if (link.NextDep != 0)
        {
            Links[link.NextDep].PrevDep = link.PrevDep;
        }

        if (Nodes[sub].DepsTail == l)
        {
            Nodes[sub].DepsTail = link.PrevDep;
        }
    }

    /// <summary>Drop the dependencies a run did not read again (everything after the cursor).</summary>
    void EndTracking(int c)
    {
        int tail = Nodes[c].DepsTail;
        int l = tail != 0 ? Links[tail].NextDep : Nodes[c].DepsHead;
        if (l == 0)
        {
            return;
        }

        if (tail != 0)
        {
            Links[tail].NextDep = 0;
        }
        else
        {
            Nodes[c].DepsHead = 0;
        }

        while (l != 0)
        {
            int next = Links[l].NextDep;
            DetachFromDep(l);
            FreeLink(l);
            l = next;
        }
    }

    internal void MarkSubscribers(int dep, State state)
    {
        for (int l = Nodes[dep].SubsHead; l != 0; l = Links[l].NextSub)
        {
            Stale(Links[l].Sub, state);
        }
    }

    void Stale(int c, State s)
    {
        ref var n = ref Nodes[c];
        if (n.State >= s)
        {
            return;
        }

        if (n.State == State.Clean && n.Kind == NodeKind.Effect)
        {
            Enqueue(c, n.Gen);
        }

        n.State = s;
        if (n.Kind == NodeKind.Memo)
        {
            MarkSubscribers(c, State.Check);
        }
    }

    void Enqueue(int id, int gen)
    {
        if (_queueCount == _queue.Length)
        {
            Array.Resize(ref _queue, _queueCount * 2);
        }

        _queue[_queueCount++] = (id, gen);
    }

    internal void FlushIfIdle()
    {
        if (BatchDepth == 0 && !_flushing)
        {
            Flush();
        }
    }

    /// <summary>
    /// Run what a computation's writes queued, once no computation is running: a run is a batch, so what it writes
    /// takes effect after it ends, and a computation that changes what it read runs again then.
    /// </summary>
    void FlushQueued()
    {
        if (_queueCount != 0 && BatchDepth == 0 && !_flushing)
        {
            Flush();
        }
    }

    internal void Flush()
    {
        if (_flushing)
        {
            return;
        }

        _flushing = true;
        int ancestors = _ancestorCount, disposals = _disposeCount, rounds = 0;
        ExceptionDispatchInfo? first = null;
        List<Exception>? errors = null;
        try
        {
            while (_queueCount > 0)
            {
                if (++rounds > MaxRounds)
                {
                    for (int i = 0; i < _queueCount; i++)
                    {
                        var (id, gen) = _queue[i];
                        if (IsLive(id, gen))
                        {
                            Nodes[id].State = State.Clean;
                        }
                    }

                    _queueCount = 0;
                    throw new InvalidOperationException($"Iodine: effects went on changing what they read for {MaxRounds} rounds after one write; one probably writes a value it reads every time it runs.");
                }

                (_queue, _running) = (_running, _queue);
                int count = _queueCount;
                _queueCount = 0;
                for (int i = 0; i < count; i++)
                {
                    try
                    {
                        for (; i < count; i++)
                        {
                            RunTop(_running[i].Id, _running[i].Gen);
                        }
                    }
                    catch (Exception error)
                    {
                        _ancestorCount = ancestors;
                        _disposeCount = disposals;
                        var (id, gen) = _running[i];
                        if (IsLive(id, gen) && Nodes[id].State != State.Clean)
                        {
                            Enqueue(id, gen);
                        }

                        if (first is null)
                        {
                            first = ExceptionDispatchInfo.Capture(error);
                        }
                        else
                        {
                            (errors ??= [first.SourceException]).Add(error);
                        }
                    }
                }
            }
        }
        finally { _flushing = false; }
        if (errors is not null)
        {
            throw new AggregateException("Iodine: more than one effect threw while effects ran after a write.", errors);
        }

        first?.Throw();
    }

    /// <summary>The most rounds of effects one write may run, each round the effects the one before made stale.</summary>
    internal const int MaxRounds = 100_000;

    /// <summary>
    /// Update stale owners top-down so a parent that will dispose this effect runs first. A detached owner, such as a
    /// list row's or a branch's, counts the computation that made it as its parent here, so the list or the branch
    /// is brought up to date before anything in a row or branch it is removing.
    /// </summary>
    void RunTop(int id, int gen)
    {
        if (!IsLive(id, gen) || Nodes[id].State == State.Clean)
        {
            return;
        }

        int baseCount = _ancestorCount;
        for (int n = id; n != 0; n = Above(n))
        {
            var k = Nodes[n].Kind;
            if ((k == NodeKind.Effect || k == NodeKind.Memo) && Nodes[n].State != State.Clean)
            {
                if (_ancestorCount == _ancestors.Length)
                {
                    Array.Resize(ref _ancestors, _ancestorCount * 2);
                }

                _ancestors[_ancestorCount++] = (n, Nodes[n].Gen);
            }
        }
        for (int i = _ancestorCount - 1; i >= baseCount; i--)
        {
            var (c, g) = _ancestors[i];
            if (IsLive(c, g))
            {
                UpdateIfNecessary(c);
            }
        }
        _ancestorCount = baseCount;
    }

    /// <summary>The node <paramref name="n"/> belongs to, or for a detached owner the computation that made it, while that lives.</summary>
    int Above(int n)
    {
        ref var node = ref Nodes[n];
        if (node.Parent != 0)
        {
            return node.Parent;
        }

        return node.Kind == NodeKind.Owner && node.Slot != 0 && IsLive(node.Slot, node.Aux) ? node.Slot : 0;
    }

    internal void UpdateIfNecessary(int c)
    {
        if (Nodes[c].State == State.Check)
        {
            for (int l = Nodes[c].DepsHead; l != 0; l = Links[l].NextDep)
            {
                int d = Links[l].Dep;
                if (Nodes[d].Kind != NodeKind.Memo)
                {
                    continue;
                }

                UpdateIfNecessary(d);
                if (Nodes[c].State == State.Dirty)
                {
                    break;
                }
            }
        }
        if (Nodes[c].State == State.Dirty)
        {
            Update(c);
        }
        else
        {
            Nodes[c].State = State.Clean;
        }
    }

    void Update(int c)
    {
        int gen = Nodes[c].Gen;
        if (Records)
        {
            NotesNow.Ran(c, gen);
        }

        ExceptionDispatchInfo? cleanupError = null;
        try { CleanupOwned(c); }
        catch (Exception error) { cleanupError = ExceptionDispatchInfo.Capture(error); }
        if (Nodes[c].Gen != gen)
        {
            cleanupError?.Throw();
            return;
        }

        if (cleanupError != null)
        {
            Nodes[c].State = State.Clean;
            if (Nodes[c].Kind == NodeKind.Memo)
            {
                KeepError(c, cleanupError);
                return;
            }

            if (!RouteError(c, cleanupError.SourceException))
            {
                cleanupError.Throw();
            }

            return;
        }

        int pl = Listener, po = CurrentOwner;
        Listener = c;
        CurrentOwner = c;
        ref var starting = ref Nodes[c];
        starting.DepsTail = 0;
        starting.Marks |= NodeMarks.Running;
        starting.State = State.Clean;
        BatchDepth++;
        bool changed;
        try
        {
            changed = starting.Ops!.Execute(this, c);
        }
        catch (Exception error)
        {
            BatchDepth--;
            Listener = pl; CurrentOwner = po;
            Nodes[c].Marks &= ~NodeMarks.Running;
            if (Nodes[c].Gen != gen)
            {
                FinishDisposal(c);
                throw;
            }

            EndTracking(c);
            Nodes[c].State = State.Clean;
            if (Nodes[c].Kind == NodeKind.Memo)
            {
                KeepError(c, ExceptionDispatchInfo.Capture(error));
                return;
            }

            if (RouteError(c, error))
            {
                return;
            }

            throw;
        }
        BatchDepth--;
        Listener = pl;
        CurrentOwner = po;
        ref var ran = ref Nodes[c];
        ran.Marks &= ~NodeMarks.Running;
        if (ran.Gen != gen)
        {
            FinishDisposal(c);
            return;
        }

        EndTracking(c);
        if ((ran.Marks & NodeMarks.Error) != 0)
        {
            _errors.Remove(c);
            ran.Marks &= ~NodeMarks.Error;
            changed = true;
        }

        if (changed)
        {
            MarkReadersDirty(c);
        }
    }

    /// <summary>A memo's run, or the cleanup before it, threw: it keeps the error, and its readers get it when they read.</summary>
    void KeepError(int c, ExceptionDispatchInfo error)
    {
        _errors[c] = error;
        Nodes[c].Marks |= NodeMarks.Error;
        MarkReadersDirty(c);
    }

    /// <summary>
    /// A memo's value changed: its readers must run again. A reader running now that is still clean is the one whose
    /// read brought the memo up to date, or runs inside it, and gets the new value in this run.
    /// </summary>
    void MarkReadersDirty(int c)
    {
        for (int l = Nodes[c].SubsHead; l != 0; l = Links[l].NextSub)
        {
            ref var reader = ref Nodes[Links[l].Sub];
            if ((reader.Marks & NodeMarks.Running) != 0 && reader.State == State.Clean)
            {
                continue;
            }

            reader.State = State.Dirty;
        }
    }

    internal void Dispose(int id, int gen)
    {
        if (IsLive(id, gen))
        {
            DisposeNode(id, detach: true);
        }
    }

    /// <summary>
    /// Dispose everything an owner owns (newest first), then run its cleanups (newest first). One that throws doesn't
    /// stop the rest: the whole teardown runs, then the error is thrown, or an <see cref="AggregateException"/> when
    /// more than one threw.
    /// </summary>
    void CleanupOwned(int o)
    {
        ExceptionDispatchInfo? first = null;
        List<Exception>? errors = null;
        int child = Nodes[o].FirstChild;
        if (child != 0)
        {
            Nodes[o].FirstChild = 0;
            int baseCount = _disposeCount;
            while (child != 0)
            {
                ref var cn = ref Nodes[child];
                int next = cn.NextSibling;
                cn.Parent = 0; cn.PrevSibling = 0; cn.NextSibling = 0;
                if (_disposeCount == _dispose.Length)
                {
                    Array.Resize(ref _dispose, _disposeCount * 2);
                }

                _dispose[_disposeCount++] = (child, cn.Gen);
                child = next;
            }
            for (int i = baseCount; i < _disposeCount; i++)
            {
                var (id, gen) = _dispose[i];
                if (IsLive(id, gen))
                {
                    try { DisposeNode(id, detach: false); }
                    catch (Exception error) { Collect(error, ref first, ref errors); }
                }
            }
            _disposeCount = baseCount;
        }
        if ((Nodes[o].Marks & NodeMarks.Cleanups) == 0)
        {
            ThrowCollected(first, errors);
            return;
        }

        Nodes[o].Marks &= ~NodeMarks.Cleanups;
        _cleanupHeads.Remove(o, out int c);
        while (c != 0)
        {
            var fn = _cleanupFn[c]!;
            var state = _cleanupState[c];
            int next = _cleanupNext[c];
            _cleanupFn[c] = null;
            _cleanupState[c] = null;
            _cleanupNext[c] = _freeCleanup;
            _freeCleanup = c;
            LiveCleanups--;
            try
            {
                if (state is null)
                {
                    ((Action)fn)();
                }
                else
                {
                    ((Action<object>)fn)(state);
                }
            }
            catch (Exception error) { Collect(error, ref first, ref errors); }

            c = next;
        }
        ThrowCollected(first, errors);
    }

    static void Collect(Exception error, ref ExceptionDispatchInfo? first, ref List<Exception>? errors)
    {
        if (first is null)
        {
            first = ExceptionDispatchInfo.Capture(error);
        }
        else
        {
            (errors ??= [first.SourceException]).Add(error);
        }
    }

    static void ThrowCollected(ExceptionDispatchInfo? first, List<Exception>? errors)
    {
        if (errors is not null)
        {
            throw new AggregateException("Iodine: more than one cleanup threw while disposing.", errors).Flatten();
        }

        first?.Throw();
    }

    /// <summary>
    /// Dispose a node: what it owns, its cleanups, its links, and its record. Its generation moves on first, so a handle
    /// to it is stale while its cleanups run, and disposing it again from one of them does nothing. A computation
    /// disposed while it runs keeps its record, out of the graph, until the run ends (see <see cref="FinishDisposal"/>).
    /// </summary>
    void DisposeNode(int id, bool detach)
    {
        if (Nodes[id].Kind == NodeKind.Free)
        {
            return;
        }

        Nodes[id].Gen++;
        try { CleanupOwned(id); }
        catch
        {
            Unlink(id, detach);
            throw;
        }

        Unlink(id, detach);
    }

    /// <summary>The rest of disposing a node once what it owns and its cleanups are done.</summary>
    void Unlink(int id, bool detach)
    {
        DetachLinks(id);
        if (detach)
        {
            ref var n = ref Nodes[id];
            if (n.PrevSibling != 0)
            {
                Nodes[n.PrevSibling].NextSibling = n.NextSibling;
            }
            else if (n.Parent != 0)
            {
                Nodes[n.Parent].FirstChild = n.NextSibling;
            }

            if (n.NextSibling != 0)
            {
                Nodes[n.NextSibling].PrevSibling = n.PrevSibling;
            }
        }
        if ((Nodes[id].Marks & NodeMarks.Running) != 0)
        {
            ref var n = ref Nodes[id];
            n.Parent = 0;
            n.PrevSibling = 0;
            n.NextSibling = 0;
            n.State = State.Dirty;
            if (Listener == id)
            {
                Listener = 0;
            }

            return;
        }
        Nodes[id].Ops?.Release(this, id);
        FreeNode(id);
    }

    /// <summary>
    /// A computation disposed while it ran has finished the run: dispose what the rest of the run made, drop what it
    /// read, and free its record. Until now the record kept its slot, so nothing made in the meantime could be given
    /// it and end up its own parent.
    /// </summary>
    void FinishDisposal(int id)
    {
        try { CleanupOwned(id); }
        finally
        {
            DetachLinks(id);
            Nodes[id].Ops?.Release(this, id);
            FreeNode(id);
        }
    }

    void DetachLinks(int id)
    {
        for (int l = Nodes[id].DepsHead; l != 0;)
        {
            int next = Links[l].NextDep;
            DetachFromDep(l);
            FreeLink(l);
            l = next;
        }
        for (int l = Nodes[id].SubsHead; l != 0;)
        {
            int next = Links[l].NextSub;
            DetachFromSub(l);
            FreeLink(l);
            l = next;
        }
        ref var n = ref Nodes[id];
        n.DepsHead = n.DepsTail = n.SubsHead = n.SubsTail = 0;
    }

    /// <summary>
    /// Check the graph's bookkeeping, and throw naming the first thing found wrong. Every edge is on both of its lists
    /// with links that agree; the free lists are acyclic, hold only free slots, and with the live records account for
    /// every slot; every owner's children name it, and no node is its own ancestor or belongs to a freed one; an
    /// observed source has observers; the side tables and the marks agree. When nothing runs, no effect that is not
    /// clean is left out of the queue, where it would never run again. It reads every record: for tests and Debug builds.
    /// </summary>
    internal void Validate()
    {
        int freeNodes = 0;
        for (int f = _freeNode, steps = 0; f != 0; f = Nodes[f].NextSibling)
        {
            if (++steps > _nodeCount || (uint)f >= (uint)_nodeCount)
            {
                Fail($"the free node list cycles or leaves the slots in use (at slot {f})");
            }

            if (Nodes[f].Kind != NodeKind.Free)
            {
                Fail($"node {f} is on the free list but is a live {Nodes[f].Kind}");
            }

            freeNodes++;
        }

        bool idle = !_flushing && BatchDepth == 0 && Listener == 0 && CurrentOwner == 0;
        int live = 0, onDeps = 0, onSubs = 0, cleanups = 0, withCleanups = 0, withApply = 0, withError = 0;
        for (int id = 1; id < _nodeCount; id++)
        {
            ref var n = ref Nodes[id];
            if (n.Kind == NodeKind.Free)
            {
                if (n.DepsHead != 0 || n.SubsHead != 0 || n.FirstChild != 0 || n.Parent != 0 || n.Marks != NodeMarks.None)
                {
                    Fail($"free node {id} still has links, children, a parent or marks");
                }

                continue;
            }

            live++;
            if (n.Parent != 0 && Nodes[n.Parent].Kind == NodeKind.Free)
            {
                Fail($"{n.Kind} {id} belongs to node {n.Parent}, which is free");
            }

            for (int a = n.Parent, steps = 0; a != 0; a = Nodes[a].Parent)
            {
                if (a == id || ++steps > _nodeCount)
                {
                    Fail($"{n.Kind} {id} is its own ancestor");
                }
            }

            int prev = 0;
            for (int c = n.FirstChild, steps = 0; c != 0; prev = c, c = Nodes[c].NextSibling)
            {
                if (++steps > _nodeCount)
                {
                    Fail($"the children of node {id} cycle");
                }

                if (Nodes[c].Kind == NodeKind.Free || Nodes[c].Parent != id || Nodes[c].PrevSibling != prev)
                {
                    Fail($"node {c}, a child of node {id}, is free or names another parent or sibling");
                }
            }

            int last = 0;
            for (int l = n.DepsHead, steps = 0; l != 0; last = l, l = Links[l].NextDep)
            {
                if (++steps > _linkCount)
                {
                    Fail($"the dependencies of node {id} cycle");
                }

                ref var link = ref Links[l];
                if (link.Sub != id || link.PrevDep != last || link.Dep == 0 || Nodes[link.Dep].Kind == NodeKind.Free)
                {
                    Fail($"link {l}, a dependency of node {id}, names another node, a wrong neighbour or a free source");
                }

                onDeps++;
            }
            if ((n.Marks & NodeMarks.Running) == 0 && n.DepsTail != last)
            {
                Fail($"node {id}'s last dependency is link {last}, but it names link {n.DepsTail}");
            }

            last = 0;
            for (int l = n.SubsHead, steps = 0; l != 0; last = l, l = Links[l].NextSub)
            {
                if (++steps > _linkCount)
                {
                    Fail($"the observers of node {id} cycle");
                }

                ref var link = ref Links[l];
                if (link.Dep != id || link.PrevSub != last || Nodes[link.Sub].Kind is not (NodeKind.Effect or NodeKind.Memo))
                {
                    Fail($"link {l}, an observer of node {id}, names another node, a wrong neighbour or no computation");
                }

                onSubs++;
            }
            if (n.SubsTail != last)
            {
                Fail($"node {id}'s last observer is link {last}, but it names link {n.SubsTail}");
            }

            if (n.Kind == NodeKind.Source && n.SubsHead == 0)
            {
                Fail($"source {id} has no observers but was kept");
            }

            if (n.Kind is NodeKind.Source or NodeKind.Owner && n.DepsHead != 0)
            {
                Fail($"{n.Kind} {id} has dependencies");
            }

            if ((n.Marks & NodeMarks.Cleanups) != 0)
            {
                withCleanups++;
                if (!_cleanupHeads.TryGetValue(id, out int c))
                {
                    Fail($"node {id} is marked as having cleanups but has none");
                }

                for (int steps = 0; c != 0; c = _cleanupNext[c])
                {
                    if (++steps > _cleanupCount || _cleanupFn[c] is null)
                    {
                        Fail($"the cleanups of node {id} cycle or include a freed one");
                    }

                    cleanups++;
                }
            }
            if ((n.Marks & NodeMarks.Apply) != 0)
            {
                withApply++;
                if (!_applies.ContainsKey(id))
                {
                    Fail($"node {id} is marked as having an apply function but has none");
                }
            }
            if ((n.Marks & NodeMarks.Error) != 0)
            {
                withError++;
                if (n.Kind != NodeKind.Memo || !_errors.ContainsKey(id))
                {
                    Fail($"{n.Kind} {id} is marked as holding an error but holds none");
                }
            }
            if (idle && (n.Marks & NodeMarks.Running) != 0)
            {
                Fail($"{n.Kind} {id} is marked as running, but nothing runs");
            }

            if (idle && n.Kind == NodeKind.Effect && n.State != State.Clean && !Queued(id, n.Gen))
            {
                Fail($"effect {id} is {n.State} but not queued, so it will never run again");
            }
        }

        if (live != LiveNodes || live + freeNodes != _nodeCount - 1)
        {
            Fail($"{LiveNodes} nodes are counted live, {live} are, and {freeNodes} are free, of {_nodeCount - 1} slots in use");
        }

        int freeLinks = 0;
        for (int f = _freeLink, steps = 0; f != 0; f = Links[f].NextDep)
        {
            if (++steps > _linkCount || (uint)f >= (uint)_linkCount || Links[f].Dep != 0 || Links[f].Sub != 0)
            {
                Fail($"the free link list cycles, leaves the slots in use, or holds a live link (at slot {f})");
            }

            freeLinks++;
        }
        if (onDeps != LiveLinks || onSubs != LiveLinks || LiveLinks + freeLinks != _linkCount - 1)
        {
            Fail($"{LiveLinks} links are counted live, {onDeps} are on dependency lists, {onSubs} on observer lists, and {freeLinks} are free");
        }

        if (cleanups != LiveCleanups || withCleanups != _cleanupHeads.Count || withApply != _applies.Count || withError != _errors.Count)
        {
            Fail($"the side tables hold entries for nodes not marked as having them, or {LiveCleanups} cleanups are counted and {cleanups} found");
        }

        if (idle && (_ancestorCount != 0 || _disposeCount != 0))
        {
            Fail($"nothing runs, but {_ancestorCount} ancestors and {_disposeCount} disposals are still on their stacks");
        }
    }

    bool Queued(int id, int gen)
    {
        for (int i = 0; i < _queueCount; i++)
        {
            if (_queue[i].Id == id && _queue[i].Gen == gen)
            {
                return true;
            }
        }

        return false;
    }

    [DoesNotReturn]
    static void Fail(string what) => throw new InvalidOperationException("Iodine: the reactive graph is inconsistent: " + what + ".");
}
