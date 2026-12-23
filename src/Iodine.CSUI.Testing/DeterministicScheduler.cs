namespace Iodine.CSUI.Testing;

/// <summary>
/// A seeded, deterministic scheduler for foreground UI continuations and background tasks in tests.
/// </summary>
/// <remarks>
/// Attaching it to a <see cref="TestWindow"/> via <see cref="TestWindow.UseDeterministicAsync"/> intercepts
/// <see cref="Dispatcher"/> posts, <see cref="AsyncContext"/> continuations, and <see cref="AsyncContext.Background(Action)"/>
/// tasks so every interleaving can be stepped and replayed deterministically from <see cref="Seed"/>.
/// </remarks>
public sealed class DeterministicScheduler : IDisposable
{
    enum ItemKind : byte { Foreground, Background }

    readonly record struct PendingItem(ItemKind Kind, Action? Action, Task? Task);

    readonly Lock _gate = new();
    readonly List<PendingItem> _pending = new();
    readonly Random _rng;
    readonly ForegroundSyncContext _foreground;
    readonly BackgroundTaskScheduler _background;
    Dispatcher? _dispatcher;
    SynchronizationContext? _previousSync;
    SynchronizationContext? _previousDispatcherSync;
    TaskScheduler? _previousBackground;
    Action<Action>? _previousPostHook;
    bool _attached;

    /// <summary>Initializes a new instance of the <see cref="DeterministicScheduler"/> class.</summary>
    /// <param name="seed">The random seed that determines how concurrent work items interleave.</param>
    public DeterministicScheduler(int seed)
    {
        Seed = seed;
        _rng = new Random(seed);
        _foreground = new ForegroundSyncContext(this);
        _background = new BackgroundTaskScheduler(this);
    }

    /// <summary>Gets the seed driving the interleaving order.</summary>
    /// <value>The random seed.</value>
    public int Seed { get; }

    /// <summary>Gets the synchronization context used for foreground UI continuations.</summary>
    /// <value>The deterministic foreground synchronization context.</value>
    public SynchronizationContext ForegroundContext => _foreground;

    /// <summary>Gets the task scheduler used for background work.</summary>
    /// <value>The deterministic background task scheduler.</value>
    public TaskScheduler BackgroundScheduler => _background;

    /// <summary>Gets the number of runnable foreground and background items waiting to execute.</summary>
    /// <value>The pending work item count.</value>
    public int PendingCount
    {
        get
        {
            lock (_gate)
            {
                return _pending.Count;
            }
        }
    }

    /// <summary>Gets how many scheduled work items have executed so far.</summary>
    /// <value>The executed step count.</value>
    public int StepsExecuted { get; private set; }

    internal void Attach(Dispatcher dispatcher)
    {
        if (_attached)
        {
            throw new InvalidOperationException("Iodine: This deterministic scheduler is already attached.");
        }

        _dispatcher = dispatcher;
        _previousSync = SynchronizationContext.Current;
        _previousDispatcherSync = dispatcher.CustomSynchronizationContext;
        _previousBackground = dispatcher.BackgroundScheduler;
        _previousPostHook = dispatcher.PostHook;
        dispatcher.CustomSynchronizationContext = _foreground;
        dispatcher.BackgroundScheduler = _background;
        dispatcher.PostHook = EnqueueForeground;
        SynchronizationContext.SetSynchronizationContext(_foreground);
        _attached = true;
    }

    void EnqueueForeground(Action action)
    {
        lock (_gate)
        {
            _pending.Add(new PendingItem(ItemKind.Foreground, action, null));
        }
    }

    void EnqueueBackground(Task task)
    {
        lock (_gate)
        {
            _pending.Add(new PendingItem(ItemKind.Background, null, task));
        }
    }

    /// <summary>
    /// Picks one pending foreground continuation or background task using the seeded random sequence and runs it.
    /// </summary>
    /// <returns><see langword="true"/> if an item ran; <see langword="false"/> if no items were pending.</returns>
    public bool Step()
    {
        PendingItem item;
        lock (_gate)
        {
            if (_pending.Count == 0)
            {
                return false;
            }

            int index = _rng.Next(_pending.Count);
            item = _pending[index];
            _pending.RemoveAt(index);
        }

        StepsExecuted++;
        if (item.Kind == ItemKind.Foreground)
        {
            var prev = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(_foreground);
            var scope = _dispatcher?.Scope;
            scope?.Enter();
            try
            {
                item.Action!();
            }
            catch (Exception error) when (Diagnostics.Handled(error))
            {
            }
            finally
            {
                scope?.Exit();
                SynchronizationContext.SetSynchronizationContext(prev);
            }
        }
        else
        {
            var prev = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            using (Graph.SuspendForBackground())
            {
                try
                {
                    _background.Execute(item.Task!);
                }
                finally
                {
                    SynchronizationContext.SetSynchronizationContext(prev);
                }
            }
        }

        return true;
    }

    /// <summary>Runs up to <paramref name="maxSteps"/> scheduled items.</summary>
    /// <param name="maxSteps">The maximum number of items to execute.</param>
    /// <returns>The number of items executed.</returns>
    public int Step(int maxSteps)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxSteps);
        int ran = 0;
        while (ran < maxSteps && Step())
        {
            ran++;
        }

        return ran;
    }

    /// <summary>Runs pending items until none remain, up to <paramref name="maxSteps"/>.</summary>
    /// <param name="maxSteps">The safety limit on executed steps before throwing.</param>
    /// <returns>The total number of items executed.</returns>
    /// <exception cref="InvalidOperationException">More than <paramref name="maxSteps"/> steps ran without becoming idle.</exception>
    public int RunUntilIdle(int maxSteps = 10_000)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxSteps);
        int ran = 0;
        while (true)
        {
            if (Step())
            {
                if (++ran > maxSteps)
                {
                    throw new InvalidOperationException($"Iodine: DeterministicScheduler exceeded {maxSteps} steps without becoming idle (seed {Seed}).");
                }

                continue;
            }

            if (_dispatcher is { } d && d.RunDue() > 0)
            {
                continue;
            }

            if (PendingCount == 0)
            {
                return ran;
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (!_attached)
        {
            return;
        }

        _attached = false;
        if (_dispatcher is { } d)
        {
            d.CustomSynchronizationContext = _previousDispatcherSync;
            d.BackgroundScheduler = _previousBackground ?? TaskScheduler.Default;
            d.PostHook = _previousPostHook;
            _dispatcher = null;
        }

        if (ReferenceEquals(SynchronizationContext.Current, _foreground))
        {
            SynchronizationContext.SetSynchronizationContext(_previousSync);
        }
    }

    sealed class ForegroundSyncContext(DeterministicScheduler owner) : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            owner.EnqueueForeground(() => d(state));

        public override void Send(SendOrPostCallback d, object? state) => d(state);

        public override SynchronizationContext CreateCopy() => this;
    }

    sealed class BackgroundTaskScheduler(DeterministicScheduler owner) : TaskScheduler
    {
        public void Execute(Task task) => TryExecuteTask(task);

        protected override void QueueTask(Task task) => owner.EnqueueBackground(task);

        protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued) => false;

        protected override IEnumerable<Task> GetScheduledTasks() => [];
    }
}
