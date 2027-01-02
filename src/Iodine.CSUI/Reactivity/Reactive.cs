using System.Runtime.CompilerServices;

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
    /// Where no owner runs, as in an event handler, nothing takes the effect down: it runs, and keeps what it uses, until
    /// it is disposed.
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
    /// Calls <paramref name="action"/> with the signal's value now and whenever the signal changes. What the action reads
    /// is not followed.
    /// </summary>
    /// <typeparam name="T">The type of the signal's value.</typeparam>
    /// <param name="source">The signal to follow.</param>
    /// <param name="action">What to do with the value.</param>
    /// <returns>The effect that does it, owned by the current owner.</returns>
    /// <remarks>
    /// <para>It is an <see cref="Effect(Action, string, int)"/> that reads one thing: <c>Watch(chosen, Open)</c> opens what
    /// is chosen, whatever signals <c>Open</c> reads. Writing an equal value notifies nobody, so it does nothing, and
    /// <see cref="Signal{T}.Mutate"/> and <see cref="Signal{T}.Notify"/> run the action with the value changed in
    /// place.</para>
    /// <para>What the action makes, such as a timer, a task or an effect, and what it gives to
    /// <see cref="OnCleanup(Action)"/>, goes before the action runs again and when the effect is disposed. So
    /// <c>Watch(query, q => After(rest, () => Search(q)))</c> searches once the query has rested.</para>
    /// <para>An exception the action throws goes to the nearest error boundary around where this was called, or else out of
    /// the write that ran it. The action runs again at the next change.</para>
    /// </remarks>
    public static Effect Watch<T>(Signal<T> source, Action<T> action)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(action);
        return Graph.Current.CreateEffect(WatchSignalOps<T>.Instance, source, action, null);
    }

    /// <summary>
    /// Calls <paramref name="action"/> with what <paramref name="source"/> gives now and whenever something the source read
    /// changes. What the action reads is not followed.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="source">Computes the value; what it reads is tracked.</param>
    /// <param name="action">What to do with the value.</param>
    /// <returns>The effect that does it, owned by the current owner.</returns>
    /// <remarks>
    /// <para>As <see cref="Watch{T}(Signal{T}, Action{T})"/>, for more than one signal or part of one:
    /// <c>Watch(() => (page.Value, filter.Value), Load)</c>.</para>
    /// <para>The action runs for an equal value too, as something the source read did change. To run it only for one that
    /// differs, watch a memo: <c>var words = Memo(() => query.Value.Trim());</c> then
    /// <c>Watch(() => words.Value, Search)</c>.</para>
    /// <para>An exception the source throws does as the action's does, and the action doesn't run.</para>
    /// </remarks>
    public static Effect Watch<T>(Func<T> source, Action<T> action)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(action);
        return Graph.Current.CreateEffect(WatchOps<T>.Instance, source, action, null);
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

    internal static Effect BindTextSignal(Node target, Signal<string> text) =>
        target.Store.Graph.CreateEffect(NodeBindTextSignalOps.Instance, text, null, null, target.Id, target.Gen);

    internal static Effect BindSelectorBg<TKey>(Node target, Selector<TKey> selector, TKey key, Rgba selected, Rgba otherwise)
        where TKey : notnull
    {
        var g = target.Store.Graph;
        var binding = selector.ColorBinding(selected, otherwise);
        if (typeof(TKey) == typeof(int))
        {
            return g.CreateEffect(NodeBindIntSelectorBgOps.Instance, binding, null, null, target.Id, target.Gen, Unsafe.As<TKey, int>(ref key));
        }

        var store = g.Store<TKey>();
        int keySlot = store.Alloc();
        store.Values[keySlot] = key;
        return g.CreateEffect(NodeBindSelectorBgOps<TKey>.Instance, binding, null, null, target.Id, target.Gen, keySlot);
    }

    internal static Effect BindStateBg<TState>(Node target, TState state, Func<TState, Rgba> color) where TState : class =>
        target.Store.Graph.CreateEffect(NodeStateBgOps<TState>.Instance, color, Unsafe.As<TState, object>(ref state), null, target.Id, target.Gen);

    internal static Effect BindStateBool(Node target, NodeStates states, Func<bool> on) =>
        target.Store.Graph.CreateEffect(NodeStateBoolOps.Instance, on, null, null, target.Id, target.Gen, (int)states);

    internal static Effect BindStateMask(Node target, NodeStates mask, Func<NodeStates> states) =>
        target.Store.Graph.CreateEffect(NodeStateMaskOps.Instance, states, null, null, target.Id, target.Gen, (int)mask);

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
        var outside = g.Enter(0, root.Id);
        try { return fn(root); }
        catch (Exception error)
        {
            g.Leave(outside);
            try { g.Dispose(root.Id, root.Gen); }
            catch (Exception undone) { throw new AggregateException("Iodine: a root function failed, and a cleanup threw while undoing it.", error, undone); }
            throw;
        }
        finally { g.Leave(outside); }
    }

    /// <summary>
    /// Creates an owner that belongs to nothing and is disposed only explicitly, such as one per row of a keyed list.
    /// </summary>
    /// <returns>The new owner.</returns>
    public static Owner CreateOwner() => Graph.Current.CreateOwner(parent: 0);

    /// <summary>Gets the owner of what is made now.</summary>
    /// <value>The owner, or the default, which is disposed, outside every owner, as in an event's handler.</value>
    /// <remarks>A part that makes some of itself late does so in a <see cref="LateStart"/>, which keeps the part's place: what it
    /// makes goes with the part, not with the row or branch that happened to use it first, and is still there for what was built
    /// after the part as that goes.</remarks>
    public static Owner CurrentOwner => Graph.Current.RunningOwner();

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

    /// <summary>Registers a cleanup that runs in turn with what the owner made (see <see cref="Graph.AddCleanupInTurn"/>): for what holds part of a tree.</summary>
    internal static void OnCleanupInTurn(object state, Action<object> fn)
    {
        var g = Graph.Current;
        if (g.CurrentOwner == 0)
        {
            throw new InvalidOperationException("Iodine: OnCleanup must be called inside a root, memo or effect.");
        }

        g.AddCleanupInTurn(fn, state);
    }

    /// <summary>
    /// Runs <paramref name="fn"/> when the current owner goes: before its computation runs again, or when it is
    /// disposed.
    /// </summary>
    /// <param name="fn">The cleanup. An owner goes when, for example, its row is removed, its branch switched or its
    /// window closed.</param>
    /// <remarks>
    /// An owner's cleanups run newest first, once everything it made has gone, so they can't read a memo made beside them.
    /// One that does, such as a cleanup that saves, goes in an effect made after the memo:
    /// <c>Effect(() => OnCleanup(Save))</c>.
    /// </remarks>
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
