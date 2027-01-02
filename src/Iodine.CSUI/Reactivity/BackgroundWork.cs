using System.Runtime.CompilerServices;

using Tasks = System.Threading.Tasks.Task;

namespace Iodine.CSUI;

/// <summary>
/// Work a context gave to another thread, and the task that says it is over. That task is this object's own, since the one
/// the work runs in is over the moment the work is, and code that awaits a task already over goes on at once, past what the
/// work reported and the UI thread hasn't been told yet. This one waits for that, and only where there is something to
/// tell: that is seen as the work ends, so a progress made while it ran counts as well.
/// </summary>
internal abstract class BackgroundWork<T> : TaskCompletionSource<T>
{
    static readonly SendOrPostCallback TellThenEnd = static work => ((BackgroundWork<T>)work!).TellAndEnd();

    readonly AsyncContext _context;
    CancellationTokenRegistration _waiting;
    Task<T>? _outcome;
    int _begun;

    private protected BackgroundWork(AsyncContext context) => _context = context;

    /// <summary>Does the work on the thread it was given, and says what came of it with <see cref="Over(T)"/> or <see cref="Over(Task{T})"/>.</summary>
    private protected abstract void Run(CancellationToken cancel);

    internal Task<T> Start()
    {
        var cancel = _context.CancellationToken;
        if (cancel.IsCancellationRequested)
        {
            return Tasks.FromCanceled<T>(cancel);
        }

        _context.Enter();
        _waiting = cancel.UnsafeRegister(static work => ((BackgroundWork<T>)work!).CancelWaiting(), this);
        Tasks.Factory.StartNew(static work => ((BackgroundWork<T>)work!).Begin(), this, CancellationToken.None,
            TaskCreationOptions.DenyChildAttach, _context.Dispatcher.BackgroundScheduler);
        return Task;
    }

    void Begin()
    {
        if (Interlocked.Exchange(ref _begun, 1) == 0)
        {
            _waiting.Unregister();
            Run(_context.CancellationToken);
        }
    }

    /// <summary>
    /// Cancelled before a thread took it: it is over, and never runs. The code that awaits it goes on in a pass of its own, as
    /// after any other work, and not in whatever cancels it, which can be an owner on its way out.
    /// </summary>
    void CancelWaiting()
    {
        if (Interlocked.Exchange(ref _begun, 1) == 0)
        {
            _context.Leave();
            var before = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(Canceller.Shared);
            try { TrySetCanceled(_context.CancellationToken); }
            finally { SynchronizationContext.SetSynchronizationContext(before); }
        }
    }

    private protected void Over(T result)
    {
        if (_context.HasUntold)
        {
            Hold(Tasks.FromResult(result));
        }
        else
        {
            _context.Leave();
            TrySetResult(result);
        }
    }

    private protected void Over(Task<T> outcome)
    {
        Volatile.Write(ref _outcome, outcome);
        if (_context.HasUntold)
        {
            Hold(outcome);
        }
        else
        {
            End();
        }
    }

    /// <summary>
    /// Ends the work from the UI thread, after what it reported. A dispatcher that has shut down drops what is posted, but
    /// says so to a call that waits, so that the task still ends.
    /// </summary>
    void Hold(Task<T> outcome)
    {
        Volatile.Write(ref _outcome, outcome);
        _context.Dispatcher.PostContinuation(TellThenEnd, this);
        _context.Dispatcher.InvokeAsync(static () => true).ContinueWith(static (_, work) => ((BackgroundWork<T>)work!).End(), this,
            CancellationToken.None, TaskContinuationOptions.OnlyOnCanceled | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    /// <summary>What telling throws goes out of the pass, as from any message, and the work still ends as it did.</summary>
    void TellAndEnd()
    {
        try { _context.Tell(); }
        finally { End(); }
    }

    void End()
    {
        if (Interlocked.Exchange(ref _outcome, null) is { } outcome)
        {
            _context.Leave();
            TrySetFromTask(outcome);
        }
    }

    /// <summary>What a task ends as whose work threw: cancelled if it was cancelled and says so, or else failed.</summary>
    private protected static Task<T> Failed(Exception error, CancellationToken cancel) =>
        error is OperationCanceledException cancelled && cancel.IsCancellationRequested && cancelled.CancellationToken == cancel
            ? Cancelled(cancelled)
            : Tasks.FromException<T>(error);

    /// <summary>A cancelled task that throws <paramref name="error"/> itself, with the place it came from.</summary>
    private protected static Task<T> Cancelled(OperationCanceledException error)
    {
        var cancelled = AsyncTaskMethodBuilder<T>.Create();
        cancelled.SetException(error);
        return cancelled.Task;
    }
}

/// <summary>Is current while work is cancelled. No code awaits from it, so what a task's end would run at once is sent to where it awaits from.</summary>
internal sealed class Canceller : SynchronizationContext
{
    public static readonly Canceller Shared = new();
}

/// <summary>Background work that is over when it returns.</summary>
internal sealed class BackgroundCall<T>(AsyncContext context, object work, Func<object, CancellationToken, T> call) : BackgroundWork<T>(context)
{
    private protected override void Run(CancellationToken cancel)
    {
        T result;
        try { result = call(work, cancel); }
        catch (Exception error)
        {
            Over(Failed(error, cancel));
            return;
        }

        Over(result);
    }
}

/// <summary>Background work that is over when the task it returns is.</summary>
internal sealed class BackgroundFlow<T>(AsyncContext context, object work, Func<object, CancellationToken, Task?> call, Func<Task, Task<T>> outcome)
    : BackgroundWork<T>(context)
{
    private protected override void Run(CancellationToken cancel)
    {
        Task? flow;
        try { flow = call(work, cancel); }
        catch (Exception error)
        {
            Over(Failed(error, cancel));
            return;
        }

        if (flow is null)
        {
            Over(Cancelled(new TaskCanceledException()));
        }
        else if (flow.IsCompleted)
        {
            Over(outcome(flow));
        }
        else
        {
            flow.ContinueWith(static (flow, work) => ((BackgroundFlow<T>)work!).Ended(flow), this, CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }

    void Ended(Task flow) => Over(outcome(flow));
}
