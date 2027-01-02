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
    int _open = 1;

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

    Task<T> Track<T>(Task<T> work)
    {
        Track((Task)work);
        return work;
    }

    Task Track(Task work)
    {
        Interlocked.Increment(ref _open);
        work.ContinueWith(static (_, ctx) => ((AsyncContext)ctx!).Leave(), this, CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return work;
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
        return Track(Task.Factory.StartNew(work, CancellationToken, TaskCreationOptions.DenyChildAttach, Dispatcher.BackgroundScheduler));
    }

    /// <summary>Runs <paramref name="work"/> on a background thread with <see cref="CancellationToken"/> and resumes on the UI thread when awaited.</summary>
    /// <param name="work">The synchronous background work, given the cancellation token.</param>
    /// <returns>A task representing the background work.</returns>
    public Task Background(Action<CancellationToken> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var ct = CancellationToken;
        return Track(Task.Factory.StartNew(() => work(ct), ct, TaskCreationOptions.DenyChildAttach, Dispatcher.BackgroundScheduler));
    }

    /// <summary>Runs <paramref name="work"/> on a background thread and returns its result on the UI thread when awaited.</summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="work">The synchronous background work.</param>
    /// <returns>A task that completes with the result of <paramref name="work"/>.</returns>
    public Task<T> Background<T>(Func<T> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        return Track(Task.Factory.StartNew(work, CancellationToken, TaskCreationOptions.DenyChildAttach, Dispatcher.BackgroundScheduler));
    }

    /// <summary>Runs <paramref name="work"/> on a background thread with <see cref="CancellationToken"/> and returns its result on the UI thread.</summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="work">The synchronous background work, given the cancellation token.</param>
    /// <returns>A task that completes with the result of <paramref name="work"/>.</returns>
    public Task<T> Background<T>(Func<CancellationToken, T> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var ct = CancellationToken;
        return Track(Task.Factory.StartNew(() => work(ct), ct, TaskCreationOptions.DenyChildAttach, Dispatcher.BackgroundScheduler));
    }

    /// <summary>Runs asynchronous <paramref name="work"/> on the background scheduler and resumes on the UI thread when awaited.</summary>
    /// <param name="work">The asynchronous background work, given the cancellation token.</param>
    /// <returns>A task representing the asynchronous background work.</returns>
    public Task Background(Func<CancellationToken, Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var ct = CancellationToken;
        return Track(Task.Factory.StartNew(() => work(ct), ct, TaskCreationOptions.DenyChildAttach, Dispatcher.BackgroundScheduler).Unwrap());
    }

    /// <summary>Runs asynchronous <paramref name="work"/> on the background scheduler and returns its result on the UI thread when awaited.</summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="work">The asynchronous background work, given the cancellation token.</param>
    /// <returns>A task that completes with the result of <paramref name="work"/>.</returns>
    public Task<T> Background<T>(Func<CancellationToken, Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var ct = CancellationToken;
        return Track(Task.Factory.StartNew(() => work(ct), ct, TaskCreationOptions.DenyChildAttach, Dispatcher.BackgroundScheduler).Unwrap());
    }

    /// <summary>Makes something work on other threads can report to, and tells the UI thread the newest value.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="told">Takes a value, on the UI thread.</param>
    /// <returns>What to report to. Any thread can, and several at once.</returns>
    /// <remarks>
    /// <para>However often the work reports, <paramref name="told"/> runs at most once in each pass of the UI thread, with the
    /// newest value: those in between are dropped, and the last one never is. So the work can report each line it reads
    /// without filling the UI thread's queue, and a report allocates nothing.</para>
    /// <para>Nothing is told once <see cref="CancellationToken"/> is cancelled or the owner is gone, not even a value already
    /// on its way, so <paramref name="told"/> needs no check of its own. It runs as a timer's action does: as if inside the
    /// owner, with what it reads not tracked, and an error goes to the nearest error boundary above it while the work
    /// goes on.</para>
    /// <para>The last value can come after the code that follows the <see langword="await"/>, where the work was over before it
    /// was awaited. Take what counts from the work's result, not from the last report.</para>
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
        return new NewestProgress<T>(Dispatcher, _owner, CancellationToken, told);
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
    readonly CancellationTokenSource _cts;
    int _disposed;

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
    public bool IsCanceled => _cts.IsCancellationRequested || Task.IsCanceled;

    /// <summary>Cancels the task.</summary>
    public void Cancel()
    {
        if (Volatile.Read(ref _disposed) == 0)
        {
            try { _cts.Cancel(); }
            catch (ObjectDisposedException) { }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try { _cts.Cancel(); }
        catch (ObjectDisposedException) { }
        finally { _cts.Dispose(); }
    }
}

/// <summary>Represents a handle to a value-returning asynchronous UI task started by <see cref="UI.Spawn{T}(Func{AsyncContext, Task{T}})"/>.</summary>
/// <typeparam name="T">The type of the task's result.</typeparam>
public sealed class TaskHandle<T> : IDisposable
{
    readonly CancellationTokenSource _cts;
    int _disposed;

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
    public bool IsCanceled => _cts.IsCancellationRequested || Task.IsCanceled;

    /// <summary>Cancels the task.</summary>
    public void Cancel()
    {
        if (Volatile.Read(ref _disposed) == 0)
        {
            try { _cts.Cancel(); }
            catch (ObjectDisposedException) { }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try { _cts.Cancel(); }
        catch (ObjectDisposedException) { }
        finally { _cts.Dispose(); }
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
    /// Runs a resource's load as if inside <paramref name="owner"/>: what it makes goes with that, which for a load from a source
    /// is when the source next changes, and what it awaits comes back to the UI thread.
    /// </summary>
    internal static Task<T> Load<TSource, T>(Owner owner, TSource source, Func<TSource, AsyncContext, Task<T>> fetch, CancellationToken cancel)
    {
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
