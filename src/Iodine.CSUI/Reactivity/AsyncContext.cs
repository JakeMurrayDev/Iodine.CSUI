namespace Iodine.CSUI;

/// <summary>
/// Represents the UI-thread execution context passed to tasks spawned by <see cref="UI.Spawn(Func{AsyncContext, Task})"/>
/// or <see cref="SignalWindow.Spawn(Func{AsyncContext, Task})"/>, and to a resource's loads
/// (<see cref="UI.Resource{TSource, T}(Func{TSource}, Func{TSource, AsyncContext, Task{T}})"/>).
/// </summary>
/// <remarks>
/// Foreground continuations resume on the UI thread through <see cref="Dispatcher"/>, while
/// <see cref="Background(Action)"/> and its overloads offload work to the background scheduler and automatically return
/// control to the UI thread when awaited.
/// </remarks>
public sealed class AsyncContext
{
    readonly Owner _owner;
    readonly CancellationTokenRegistration _parent;
    object? _handle;
    ContextProgress? _untold;
    int _open = 1, _telling;

    internal AsyncContext(Dispatcher dispatcher, Owner owner, CancellationToken parentToken, CancellationTokenSource source)
    {
        Dispatcher = dispatcher;
        _owner = owner;
        CancellationToken = source.Token;
        _parent = parentToken.UnsafeRegister(static s =>
        {
            try { ((CancellationTokenSource)s!).Cancel(); }
            catch (ObjectDisposedException) { }
        }, source);
    }

    /// <summary>For a resource's load, which the resource cancels: nothing waits to hear that it is over.</summary>
    internal AsyncContext(Dispatcher dispatcher, Owner owner, CancellationToken cancel)
    {
        Dispatcher = dispatcher;
        _owner = owner;
        CancellationToken = cancel;
    }

    /// <summary>
    /// Ties the task to its owner, so that it is cancelled when the owner goes, unless it is over already.
    /// </summary>
    internal void Own(object handle, Action<object> cancel)
    {
        if (_owner.Id == 0 || Volatile.Read(ref _open) == 0)
        {
            return;
        }

        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Post(() => Own(handle, cancel));
        }
        else if (Graph.Current is var graph && graph.IsLive(_owner.Id, _owner.Gen))
        {
            _handle = handle;
            graph.AddCleanup(_owner.Id, cancel, handle);
        }
        else
        {
            cancel(handle);
        }
    }

    /// <summary>
    /// The task, or background work it started, is over. With the last of them its owner lets go of it: work nobody
    /// waits for can outlive the task, and still has to be cancelled with the owner.
    /// </summary>
    internal void Leave()
    {
        if (Interlocked.Decrement(ref _open) != 0)
        {
            return;
        }

        if (Dispatcher.CheckAccess())
        {
            Release();
        }
        else
        {
            Dispatcher.Post(Release);
        }
    }

    void Release()
    {
        _parent.Unregister();
        if (_handle is { } handle)
        {
            _handle = null;
            Graph.Current.RemoveCleanup(_owner, handle);
        }
    }

    /// <summary>Background work begins, and ends with <see cref="Leave"/>.</summary>
    internal void Enter() => Interlocked.Increment(ref _open);

    /// <summary>Whether something was reported that the UI thread is still to be told.</summary>
    internal bool HasUntold => Volatile.Read(ref _untold) is not null && !CancellationToken.IsCancellationRequested;

    /// <summary>
    /// Keeps <paramref name="progress"/>, which has something untold, until it is told. Any thread can call it. Only those are
    /// kept, so a task that goes on for ever can make a progress each time round.
    /// </summary>
    internal void Keep(ContextProgress progress)
    {
        var last = Volatile.Read(ref _untold);
        while (true)
        {
            progress.Before = last;
            var now = Interlocked.CompareExchange(ref _untold, progress, last);
            if (now == last)
            {
                return;
            }

            last = now;
        }
    }

    /// <summary>Has the UI thread tell what is kept, with one message for all of it.</summary>
    internal void Announce(Action message)
    {
        if (Interlocked.Exchange(ref _telling, 1) == 0)
        {
            Dispatcher.Post(message);
        }
    }

    /// <summary>The message: what is announced from here on needs another.</summary>
    internal void TellAnnounced()
    {
        Interlocked.Exchange(ref _telling, 0);
        Tell();
    }

    /// <summary>
    /// Tells what is untold, on the UI thread, in the order it was first reported. What is reported meanwhile waits for its
    /// own message, and what one throws comes out once all have been told.
    /// </summary>
    internal void Tell()
    {
        int count = 0;
        for (var progress = Volatile.Read(ref _untold); progress is not null; progress = progress.Before)
        {
            count++;
        }

        Thrown thrown = default;
        for (; count > 0 && TakeFirst() is { } progress; count--)
        {
            try { progress.Tell(); }
            catch (Exception error) { thrown.Add(error); }
        }

        thrown.Throw("Iodine: more than one progress threw as it was told.");
    }

    /// <summary>Takes the one that was first. Other threads only add after the last, so the rest is the UI thread's to change.</summary>
    ContextProgress? TakeFirst()
    {
        while (Volatile.Read(ref _untold) is { } last)
        {
            if (last.Before is { } first)
            {
                var after = last;
                while (first.Before is { } before)
                {
                    after = first;
                    first = before;
                }

                after.Before = null;
                return first;
            }

            if (Interlocked.CompareExchange(ref _untold, null, last) == last)
            {
                return last;
            }
        }

        return null;
    }

    /// <summary>Gets the UI thread's dispatcher.</summary>
    /// <value>The dispatcher that runs foreground continuations and timers.</value>
    public Dispatcher Dispatcher { get; }

    /// <summary>Gets the token cancelled when the spawned task is cancelled, the load is overtaken, or the owning scope is disposed.</summary>
    /// <value>The cancellation token.</value>
    public CancellationToken CancellationToken { get; }

    /// <summary>Runs <paramref name="work"/> on a background thread and resumes on the UI thread when awaited.</summary>
    /// <param name="work">The synchronous background work.</param>
    /// <returns>A task representing the background work.</returns>
    public Task Background(Action work)
    {
        ArgumentNullException.ThrowIfNull(work);
        return new BackgroundCall<bool>(this, work, static (work, _) =>
        {
            ((Action)work)();
            return true;
        }).Start();
    }

    /// <summary>Runs <paramref name="work"/> on a background thread with <see cref="CancellationToken"/> and resumes on the UI thread when awaited.</summary>
    /// <param name="work">The synchronous background work, given the cancellation token.</param>
    /// <returns>A task representing the background work.</returns>
    public Task Background(Action<CancellationToken> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        return new BackgroundCall<bool>(this, work, static (work, cancel) =>
        {
            ((Action<CancellationToken>)work)(cancel);
            return true;
        }).Start();
    }

    /// <summary>Runs <paramref name="work"/> on a background thread and returns its result on the UI thread when awaited.</summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="work">The synchronous background work.</param>
    /// <returns>A task that completes with the result of <paramref name="work"/>.</returns>
    public Task<T> Background<T>(Func<T> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        return new BackgroundCall<T>(this, work, static (work, _) => ((Func<T>)work)()).Start();
    }

    /// <summary>Runs <paramref name="work"/> on a background thread with <see cref="CancellationToken"/> and returns its result on the UI thread.</summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="work">The synchronous background work, given the cancellation token.</param>
    /// <returns>A task that completes with the result of <paramref name="work"/>.</returns>
    public Task<T> Background<T>(Func<CancellationToken, T> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        return new BackgroundCall<T>(this, work, static (work, cancel) => ((Func<CancellationToken, T>)work)(cancel)).Start();
    }

    /// <summary>Runs asynchronous <paramref name="work"/> on the background scheduler and resumes on the UI thread when awaited.</summary>
    /// <param name="work">The asynchronous background work, given the cancellation token.</param>
    /// <returns>A task representing the asynchronous background work.</returns>
    public Task Background(Func<CancellationToken, Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        return new BackgroundFlow<bool>(this, work, static (work, cancel) => ((Func<CancellationToken, Task>)work)(cancel), Done).Start();
    }

    /// <summary>What a task that is over ended as, for one that gives a value.</summary>
    static Task<bool> Done(Task work)
    {
        if (work.Exception is not { } failed)
        {
            return Ended(work);
        }

        var outcome = new TaskCompletionSource<bool>();
        outcome.SetException(failed.InnerExceptions);
        return outcome.Task;

        static async Task<bool> Ended(Task work)
        {
            await work;
            return true;
        }
    }

    /// <summary>Runs asynchronous <paramref name="work"/> on the background scheduler and returns its result on the UI thread when awaited.</summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="work">The asynchronous background work, given the cancellation token.</param>
    /// <returns>A task that completes with the result of <paramref name="work"/>.</returns>
    public Task<T> Background<T>(Func<CancellationToken, Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        return new BackgroundFlow<T>(this, work, static (work, cancel) => ((Func<CancellationToken, Task<T>>)work)(cancel), static work => (Task<T>)work).Start();
    }

    /// <summary>Makes something work on other threads can report to, and tells the UI thread the newest value.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="told">Takes a value, on the UI thread.</param>
    /// <returns>What to report to. Any thread can, and several at once.</returns>
    /// <remarks>
    /// <para>However often the work reports, <paramref name="told"/> runs at most once in each pass of the UI thread, with the
    /// newest value, and as work of this context ends: those in between are dropped, and the last one never is. So the work
    /// can report each line it reads without filling the UI thread's queue, and a report allocates nothing.</para>
    /// <para>Nothing is told once <see cref="CancellationToken"/> is cancelled or the owner is gone, not even a value already
    /// on its way, so <paramref name="told"/> needs no check of its own. It runs as a timer's action does: as if inside the
    /// owner, with what it reads not tracked, and an error goes to the nearest error boundary above it while the work
    /// goes on.</para>
    /// <para>What work given to this context's <see cref="Background(Action)"/>, or another overload of it, has reported is told
    /// before the code after its <see langword="await"/> runs, also when the work fails, so that code can set the final state.
    /// The work's task isn't over until then, so the UI thread must not block on it. What anything else reports, such as
    /// <see cref="Task.Run(Action)"/>, <see cref="UI.Background(Action)"/> or the work of another context, can be told after the
    /// code that awaits it.</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// Spawn(async ctx =>
    /// {
    ///     var read = ctx.Progress&lt;int&gt;(count => lines.Value = count);
    ///     log.Value = await ctx.Background(cancel => Read(path, read, cancel));
    /// });
    /// </code>
    /// </example>
    public IProgress<T> Progress<T>(Action<T> told)
    {
        ArgumentNullException.ThrowIfNull(told);
        return new NewestProgress<T>(this, _owner, told);
    }

    /// <summary>Waits for <paramref name="delay"/> on the UI dispatcher's clock, honouring manual time in tests.</summary>
    /// <param name="delay">How long to wait.</param>
    /// <returns>A task that completes after <paramref name="delay"/>, or cancels when <see cref="CancellationToken"/> does.</returns>
    public Task Delay(TimeSpan delay)
    {
        var ct = CancellationToken;
        if (ct.IsCancellationRequested)
        {
            return Task.FromCanceled(ct);
        }

        if (delay <= TimeSpan.Zero)
        {
            return Yield();
        }

        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        TimerHandle timer = default;
        CancellationTokenRegistration reg = default;
        timer = Dispatcher.After(delay, () =>
        {
            reg.Dispose();
            tcs.TrySetResult();
        });
        if (ct.CanBeCanceled)
        {
            reg = ct.Register(() =>
            {
                if (Dispatcher.CheckAccess())
                {
                    timer.Cancel();
                }
                else
                {
                    Dispatcher.Post(() => timer.Cancel());
                }

                tcs.TrySetCanceled(ct);
            });
        }

        return tcs.Task;
    }

    /// <summary>Yields to the UI dispatcher's queue so other pending UI work or frames may run before resuming.</summary>
    /// <returns>A task that completes on the next dispatcher pass.</returns>
    public Task Yield()
    {
        var ct = CancellationToken;
        if (ct.IsCancellationRequested)
        {
            return Task.FromCanceled(ct);
        }

        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.Post(() =>
        {
            if (ct.IsCancellationRequested)
            {
                tcs.TrySetCanceled(ct);
            }
            else
            {
                tcs.TrySetResult();
            }
        });
        return tcs.Task;
    }

    /// <summary>Spawns a child foreground task linked to this context's owner and cancellation token.</summary>
    /// <param name="work">The asynchronous work to run on the UI thread.</param>
    /// <returns>A handle that controls the spawned task.</returns>
    public TaskHandle Spawn(Func<AsyncContext, Task> work) =>
        AsyncRunner.Start(Dispatcher, _owner, CancellationToken, work);

    /// <summary>Spawns a child foreground task returning a value, linked to this context's owner and cancellation token.</summary>
    /// <typeparam name="T">The type of the task's result.</typeparam>
    /// <param name="work">The asynchronous work to run on the UI thread.</param>
    /// <returns>A handle that controls the spawned task and exposes its result.</returns>
    public TaskHandle<T> Spawn<T>(Func<AsyncContext, Task<T>> work) =>
        AsyncRunner.Start(Dispatcher, _owner, CancellationToken, work);
}

/// <summary>Represents a handle to an asynchronous UI task started by <see cref="UI.Spawn(Func{AsyncContext, Task})"/>.</summary>
public sealed class TaskHandle : IDisposable
{
    CancellationTokenSource? _cts;

    internal TaskHandle(CancellationTokenSource cts, Task task)
    {
        _cts = cts;
        Task = task;
    }

    /// <summary>Gets the underlying task.</summary>
    /// <value>The task representing the spawned work.</value>
    public Task Task { get; }

    /// <summary>Gets a value indicating whether the task has completed.</summary>
    /// <value><see langword="true"/> if the task ran to completion, faulted, or was cancelled; otherwise, <see langword="false"/>.</value>
    public bool IsCompleted => Task.IsCompleted;

    /// <summary>Gets a value indicating whether cancellation has been requested or the task was cancelled.</summary>
    /// <value><see langword="true"/> if cancelled; otherwise, <see langword="false"/>.</value>
    public bool IsCanceled => Volatile.Read(ref _cts) is not { IsCancellationRequested: false } || Task.IsCanceled;

    /// <summary>Cancels the task.</summary>
    public void Cancel()
    {
        if (Volatile.Read(ref _cts) is { } cts)
        {
            try { cts.Cancel(); }
            catch (ObjectDisposedException) { }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _cts, null) is not { } cts)
        {
            return;
        }

        try { cts.Cancel(); }
        catch (ObjectDisposedException) { }
        finally { cts.Dispose(); }
    }
}

/// <summary>Represents a handle to a value-returning asynchronous UI task started by <see cref="UI.Spawn{T}(Func{AsyncContext, Task{T}})"/>.</summary>
/// <typeparam name="T">The type of the task's result.</typeparam>
public sealed class TaskHandle<T> : IDisposable
{
    CancellationTokenSource? _cts;

    internal TaskHandle(CancellationTokenSource cts, Task<T> task)
    {
        _cts = cts;
        Task = task;
    }

    /// <summary>Gets the underlying task.</summary>
    /// <value>The task representing the spawned work and its result.</value>
    public Task<T> Task { get; }

    /// <summary>Gets a value indicating whether the task has completed.</summary>
    /// <value><see langword="true"/> if the task ran to completion, faulted, or was cancelled; otherwise, <see langword="false"/>.</value>
    public bool IsCompleted => Task.IsCompleted;

    /// <summary>Gets a value indicating whether cancellation has been requested or the task was cancelled.</summary>
    /// <value><see langword="true"/> if cancelled; otherwise, <see langword="false"/>.</value>
    public bool IsCanceled => Volatile.Read(ref _cts) is not { IsCancellationRequested: false } || Task.IsCanceled;

    /// <summary>Cancels the task.</summary>
    public void Cancel()
    {
        if (Volatile.Read(ref _cts) is { } cts)
        {
            try { cts.Cancel(); }
            catch (ObjectDisposedException) { }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _cts, null) is not { } cts)
        {
            return;
        }

        try { cts.Cancel(); }
        catch (ObjectDisposedException) { }
        finally { cts.Dispose(); }
    }
}

internal static class AsyncRunner
{
    internal static TaskHandle Start(Dispatcher dispatcher, Owner owner, CancellationToken parentToken, Func<AsyncContext, Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var cts = new CancellationTokenSource();
        var ctx = new AsyncContext(dispatcher, owner, parentToken, cts);
        var task = RunVoid(dispatcher, owner, cts, ctx, work);
        var handle = new TaskHandle(cts, task);
        ctx.Own(handle, static h => ((TaskHandle)h).Dispose());
        return handle;
    }

    internal static TaskHandle<T> Start<T>(Dispatcher dispatcher, Owner owner, CancellationToken parentToken, Func<AsyncContext, Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var cts = new CancellationTokenSource();
        var ctx = new AsyncContext(dispatcher, owner, parentToken, cts);
        var task = RunValue(dispatcher, owner, cts, ctx, work);
        var handle = new TaskHandle<T>(cts, task);
        ctx.Own(handle, static h => ((TaskHandle<T>)h).Dispose());
        return handle;
    }

    /// <summary>
    /// Runs a resource's load as if inside an owner of its own: what it makes goes as the next load starts, or with
    /// <paramref name="around"/>, which for a load from a source is when the source next changes. What it awaits comes back to the UI thread.
    /// </summary>
    /// <param name="around">What the load is part of.</param>
    /// <param name="owner">The owner of the load before, or none. It is this one's afterwards.</param>
    /// <param name="source">What to load from.</param>
    /// <param name="fetch">Loads it.</param>
    /// <param name="cancel">Is cancelled when a newer load starts.</param>
    internal static Task<T> Load<TSource, T>(Owner around, ref Owner owner, TSource source, Func<TSource, AsyncContext, Task<T>> fetch, CancellationToken cancel)
    {
        owner.Dispose();
        owner = Graph.Current.Reserve(around);
        var dispatcher = Dispatcher.Current;
        using var _ = new Foreground(dispatcher);
        return Graph.Current.RunWithOwner(owner, (source, fetch, ctx: new AsyncContext(dispatcher, owner, cancel)), static s => s.fetch(s.source, s.ctx));
    }

    /// <summary>While work starts on the UI thread, has what it awaits come back there, also under a test's scheduler.</summary>
    readonly ref struct Foreground : IDisposable
    {
        readonly SynchronizationContext? _before;
        readonly bool _restore;

        public Foreground(Dispatcher dispatcher)
        {
            _before = SynchronizationContext.Current;
            var active = dispatcher.ActiveSynchronizationContext;
            _restore = !ReferenceEquals(_before, active);
            if (_restore)
            {
                SynchronizationContext.SetSynchronizationContext(active);
            }
        }

        public void Dispose()
        {
            if (_restore)
            {
                SynchronizationContext.SetSynchronizationContext(_before);
            }
        }
    }

    static Task RunVoid(Dispatcher dispatcher, Owner owner, CancellationTokenSource cts, AsyncContext ctx, Func<AsyncContext, Task> work)
    {
        using var _ = new Foreground(dispatcher);
        return ExecuteVoid(owner, cts, ctx, work);
    }

    static async Task ExecuteVoid(Owner owner, CancellationTokenSource cts, AsyncContext ctx, Func<AsyncContext, Task> work)
    {
        try
        {
            await work(ctx);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
        }
        catch (Exception error)
        {
            if (!RouteError(owner, error))
            {
                throw;
            }
        }
        finally
        {
            ctx.Leave();
        }
    }

    static Task<T> RunValue<T>(Dispatcher dispatcher, Owner owner, CancellationTokenSource cts, AsyncContext ctx, Func<AsyncContext, Task<T>> work)
    {
        using var _ = new Foreground(dispatcher);
        return ExecuteValue(owner, cts, ctx, work);
    }

    static async Task<T> ExecuteValue<T>(Owner owner, CancellationTokenSource cts, AsyncContext ctx, Func<AsyncContext, Task<T>> work)
    {
        try
        {
            return await work(ctx);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception error)
        {
            if (RouteError(owner, error))
            {
                return default!;
            }

            throw;
        }
        finally
        {
            ctx.Leave();
        }
    }

    static bool RouteError(Owner owner, Exception error)
    {
        if (Graph.Existing is { } g && g.TryRouteError(owner, error))
        {
            return true;
        }

        return Diagnostics.Handled(error);
    }
}

public static partial class UI
{
    /// <summary>
    /// Spawns a foreground asynchronous task on the current UI thread's dispatcher.
    /// </summary>
    /// <param name="work">The asynchronous work, given an <see cref="AsyncContext"/> whose <c>Background</c> methods
    /// offload work and resume on the UI thread.</param>
    /// <returns>A handle that cancels the task when cancelled or disposed.</returns>
    /// <remarks>
    /// When called inside a reactive owner (such as a component build, branch or list row), the task is cancelled
    /// automatically when that owner is disposed, and unhandled errors route to the nearest error boundary.
    /// </remarks>
    public static TaskHandle Spawn(Func<AsyncContext, Task> work)
    {
        return AsyncRunner.Start(Dispatcher.Current, Graph.Current.CurrentOwnerHandle, CancellationToken.None, work);
    }

    /// <summary>
    /// Spawns a foreground asynchronous task returning a value on the current UI thread's dispatcher.
    /// </summary>
    /// <typeparam name="T">The type of the task's result.</typeparam>
    /// <param name="work">The asynchronous work, given an <see cref="AsyncContext"/>.</param>
    /// <returns>A handle that exposes the task and cancels it when cancelled or disposed.</returns>
    public static TaskHandle<T> Spawn<T>(Func<AsyncContext, Task<T>> work)
    {
        return AsyncRunner.Start(Dispatcher.Current, Graph.Current.CurrentOwnerHandle, CancellationToken.None, work);
    }

    /// <summary>Runs <paramref name="work"/> on the current dispatcher's background scheduler.</summary>
    /// <param name="work">The background work to run.</param>
    /// <returns>A task representing the background work.</returns>
    public static Task Background(Action work) => Background(work, CancellationToken.None);

    /// <summary>Runs <paramref name="work"/> on the current dispatcher's background scheduler.</summary>
    /// <param name="work">The background work to run.</param>
    /// <param name="cancellationToken">A token that cancels the work before it starts.</param>
    /// <returns>A task representing the background work.</returns>
    public static Task Background(Action work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return Task.Factory.StartNew(work, cancellationToken, TaskCreationOptions.DenyChildAttach, Dispatcher.Current.BackgroundScheduler);
    }

    /// <summary>Runs <paramref name="work"/> on the current dispatcher's background scheduler and returns its result.</summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="work">The background work to run.</param>
    /// <returns>A task that completes with the result of <paramref name="work"/>.</returns>
    public static Task<T> Background<T>(Func<T> work) => Background(work, CancellationToken.None);

    /// <summary>Runs <paramref name="work"/> on the current dispatcher's background scheduler and returns its result.</summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="work">The background work to run.</param>
    /// <param name="cancellationToken">A token that cancels the work before it starts.</param>
    /// <returns>A task that completes with the result of <paramref name="work"/>.</returns>
    public static Task<T> Background<T>(Func<T> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return Task.Factory.StartNew(work, cancellationToken, TaskCreationOptions.DenyChildAttach, Dispatcher.Current.BackgroundScheduler);
    }
}
