namespace Iodine.CSUI.Gpui;

/// <summary>Identity of an entity inside an <see cref="App"/>.</summary>
public readonly record struct EntityId(ulong Value)
{
    public override string ToString() => $"#{Value}";
}

/// <summary>An event listener produced by <see cref="Context{T}.Listener{E}"/> or written directly.</summary>
public delegate void Listener<in E>(E e, Window window, App cx);

/// <summary>Marker for entities that emit typed events (GPUI's <c>EventEmitter&lt;E&gt;</c>).</summary>
public interface IEventEmitter<E> { }

/// <summary>A view: an entity that can render itself into an element tree.</summary>
public interface IRender<T> where T : class, IRender<T>
{
    Element Render(Window window, Context<T> cx);
}

/// <summary>Dropping (disposing) a subscription unregisters its callback.</summary>
public sealed class Subscription : IDisposable
{
    Action? _unsubscribe;
    internal Subscription(Action unsubscribe) => _unsubscribe = unsubscribe;
    public void Dispose() { _unsubscribe?.Invoke(); _unsubscribe = null; }
}

/// <summary>Untyped entity handle.</summary>
public abstract class AnyEntity
{
    public EntityId Id { get; }
    internal readonly App App;
    internal bool Leased;
    internal List<Observer>? Observers;
    internal List<EventSubscriber>? Subscribers;
    internal bool Released;

    protected AnyEntity(App app, EntityId id) { App = app; Id = id; }

    internal sealed class Observer(Action<App> callback)
    {
        public readonly Action<App> Callback = callback;
        public bool Alive = true;
    }

    internal sealed class EventSubscriber(Type eventType, Action<object, App> callback)
    {
        public readonly Type EventType = eventType;
        public readonly Action<object, App> Callback = callback;
        public bool Alive = true;
    }
}

/// <summary>
/// A strong handle to state owned by the <see cref="App"/>. State is only reachable through the app:
/// read it with <see cref="Read"/>, mutate it inside <see cref="Update"/>, which leases it out and hands
/// you a <see cref="Context{T}"/> for notifying, emitting and observing.
/// </summary>
public sealed class Entity<T> : AnyEntity where T : class
{
    internal T State = null!;
    internal readonly Context<T> Cx;

    internal Entity(App app, EntityId id) : base(app, id) => Cx = new Context<T>(app, this);

    public T Read(App cx)
    {
        if (Leased)
        {
            throw new InvalidOperationException($"Entity<{typeof(T).Name}> {Id} is being updated; read it through the update's 'this' argument.");
        }

        cx.TrackAccess(this);
        return State;
    }

    public void Update(App cx, Action<T, Context<T>> f) => cx.UpdateEntity(this, f);
    public R Update<R>(App cx, Func<T, Context<T>, R> f) => cx.UpdateEntity(this, f);

    public WeakEntity<T> Downgrade() => new(this);

    /// <summary>Drop the entity: its observers and subscriptions are discarded.</summary>
    public void Release(App cx) => cx.ReleaseEntity(this);

    public override string ToString() => $"Entity<{typeof(T).Name}>{Id}";
}

public readonly struct WeakEntity<T> where T : class
{
    readonly WeakReference<Entity<T>> _ref;
    internal WeakEntity(Entity<T> e) => _ref = new WeakReference<Entity<T>>(e);
    public Entity<T>? Upgrade() => _ref.TryGetTarget(out var e) && !e.Released ? e : null;
}

/// <summary>
/// The context handed to an entity while it is being updated or rendered. It knows which entity
/// it belongs to, so <see cref="Notify"/> and <see cref="Emit{E}"/> need no arguments.
/// It converts implicitly to <see cref="App"/>.
/// </summary>
public sealed class Context<T> where T : class
{
    public App App { get; }
    public Entity<T> Entity { get; }

    internal Context(App app, Entity<T> entity) { App = app; Entity = entity; }

    public static implicit operator App(Context<T> cx) => cx.App;

    /// <summary>Signal that this entity's state changed: observers run and windows that depend on it redraw.</summary>
    public void Notify() => App.Notify(Entity);

    public void Emit<E>(E e) => App.Emit(Entity, e!);

    public Entity<U> New<U>(Func<Context<U>, U> build) where U : class => App.New(build);

    /// <summary>Run <paramref name="f"/> on this entity whenever <paramref name="other"/> notifies.</summary>
    public Subscription Observe<U>(Entity<U> other, Action<T, Entity<U>, Context<T>> f) where U : class
    {
        var self = Entity.Downgrade();
        return App.ObserveInternal(other, app =>
        {
            var me = self.Upgrade();
            if (me != null)
            {
                app.UpdateEntity(me, (s, c) => f(s, other, c));
            }
        });
    }

    /// <summary>Run <paramref name="f"/> on this entity whenever <paramref name="emitter"/> emits an <typeparamref name="E"/>.</summary>
    public Subscription Subscribe<U, E>(Entity<U> emitter, Action<T, Entity<U>, E, Context<T>> f) where U : class, IEventEmitter<E>
    {
        var self = Entity.Downgrade();
        return App.SubscribeInternal(emitter, typeof(E), (evt, app) =>
        {
            var me = self.Upgrade();
            if (me != null)
            {
                app.UpdateEntity(me, (s, c) => f(s, emitter, (E)evt, c));
            }
        });
    }

    /// <summary>
    /// Wrap a handler so that, when invoked by the window, it leases this entity and passes its state
    /// and context (GPUI's <c>cx.listener</c>).
    /// </summary>
    public Listener<E> Listener<E>(Action<T, E, Window, Context<T>> f)
    {
        var entity = Entity;
        return (e, window, app) => app.UpdateEntity(entity, (s, c) => f(s, e, window, c));
    }

    /// <summary>Run after the current effect cycle.</summary>
    public void Defer(Action<T, Context<T>> f)
    {
        var entity = Entity;
        App.Defer(app => app.UpdateEntity(entity, f));
    }
}

/// <summary>
/// Owns every entity and window. All mutation happens inside an update; when the outermost update
/// returns, queued effects (notifications, events, deferred work) are flushed until quiescent.
/// </summary>
public sealed class App
{
    ulong _nextId = 1;
    int _pendingUpdates;
    bool _flushing;
    readonly Queue<Effect> _effects = new();
    readonly HashSet<EntityId> _pendingNotifications = new();
    internal readonly List<Window> Windows = new();
    HashSet<EntityId>? _accessTracker;

    public TextSystem Text { get; }
    public int EntityCount { get; private set; }

    public App(TextSystem text) => Text = text;

    readonly record struct Effect(byte Kind, AnyEntity? Entity, EntityId Id, object? Payload, Action<App>? Callback);
    const byte NotifyKind = 0, EmitKind = 1, DeferKind = 2;

    public Entity<T> New<T>(Func<Context<T>, T> build) where T : class
    {
        var e = new Entity<T>(this, new EntityId(_nextId++));
        EntityCount++;
        Update(_ => e.State = build(e.Cx));
        return e;
    }

    /// <summary>Run a top-level update; effects flush when it returns.</summary>
    public void Update(Action<App> f)
    {
        _pendingUpdates++;
        try { f(this); }
        finally
        {
            _pendingUpdates--;
            if (_pendingUpdates == 0)
            {
                FlushEffects();
            }
        }
    }

    public R Update<R>(Func<App, R> f)
    {
        R r = default!;
        Update(app => { r = f(app); });
        return r;
    }

    internal void UpdateEntity<T>(Entity<T> e, Action<T, Context<T>> f) where T : class
    {
        if (e.Leased)
        {
            throw new InvalidOperationException($"Re-entrant update of {e}");
        }

        _pendingUpdates++;
        e.Leased = true;
        try { f(e.State, e.Cx); }
        finally
        {
            e.Leased = false;
            _pendingUpdates--;
            if (_pendingUpdates == 0)
            {
                FlushEffects();
            }
        }
    }

    internal R UpdateEntity<T, R>(Entity<T> e, Func<T, Context<T>, R> f) where T : class
    {
        if (e.Leased)
        {
            throw new InvalidOperationException($"Re-entrant update of {e}");
        }

        _pendingUpdates++;
        e.Leased = true;
        try { return f(e.State, e.Cx); }
        finally
        {
            e.Leased = false;
            _pendingUpdates--;
            if (_pendingUpdates == 0)
            {
                FlushEffects();
            }
        }
    }

    internal void ReleaseEntity(AnyEntity e)
    {
        if (e.Released)
        {
            return;
        }

        e.Released = true;
        e.Observers = null;
        e.Subscribers = null;
        EntityCount--;
        foreach (var w in Windows)
        {
            w.ForgetView(e.Id);
        }
    }

    /// <summary>Mark an entity as changed (what <see cref="Context{T}.Notify"/> calls).</summary>
    public void Notify(AnyEntity entity)
    {
        if (_pendingNotifications.Add(entity.Id))
        {
            _effects.Enqueue(new Effect(NotifyKind, entity, entity.Id, null, null));
        }
        // Windows learn about it immediately so a later Draw() sees the dirty views.
        foreach (var w in Windows)
        {
            w.OnEntityNotified(entity.Id);
        }

        if (_pendingUpdates == 0)
        {
            FlushEffects();
        }
    }

    internal void Emit(AnyEntity emitter, object evt)
    {
        _effects.Enqueue(new Effect(EmitKind, emitter, emitter.Id, evt, null));
        if (_pendingUpdates == 0)
        {
            FlushEffects();
        }
    }

    public void Defer(Action<App> f)
    {
        _effects.Enqueue(new Effect(DeferKind, null, default, null, f));
        if (_pendingUpdates == 0)
        {
            FlushEffects();
        }
    }

    internal Subscription ObserveInternal(AnyEntity target, Action<App> callback)
    {
        var o = new AnyEntity.Observer(callback);
        (target.Observers ??= new()).Add(o);
        return new Subscription(() => o.Alive = false);
    }

    internal Subscription SubscribeInternal(AnyEntity emitter, Type eventType, Action<object, App> callback)
    {
        var s = new AnyEntity.EventSubscriber(eventType, callback);
        (emitter.Subscribers ??= new()).Add(s);
        return new Subscription(() => s.Alive = false);
    }

    void FlushEffects()
    {
        if (_flushing)
        {
            return;
        }

        _flushing = true;
        _pendingUpdates++;
        try
        {
            while (_effects.Count > 0)
            {
                var fx = _effects.Dequeue();
                switch (fx.Kind)
                {
                    case NotifyKind:
                        _pendingNotifications.Remove(fx.Id);
                        if (fx.Entity!.Observers is { } obs)
                        {
                            obs.RemoveAll(o => !o.Alive);
                            for (int i = 0; i < obs.Count; i++)
                            {
                                if (obs[i].Alive)
                                {
                                    obs[i].Callback(this);
                                }
                            }
                        }
                        break;
                    case EmitKind:
                        if (fx.Entity!.Subscribers is { } subs)
                        {
                            subs.RemoveAll(s => !s.Alive);
                            var t = fx.Payload!.GetType();
                            for (int i = 0; i < subs.Count; i++)
                            {
                                if (subs[i].Alive && subs[i].EventType.IsAssignableFrom(t))
                                {
                                    subs[i].Callback(fx.Payload, this);
                                }
                            }
                        }
                        break;
                    default:
                        fx.Callback!(this);
                        break;
                }
            }
        }
        finally
        {
            _pendingUpdates--;
            _flushing = false;
        }
    }

    // ---- access tracking (which entities a view read while rendering) ----

    internal void TrackAccess(AnyEntity e) => _accessTracker?.Add(e.Id);

    internal HashSet<EntityId>? SwapAccessTracker(HashSet<EntityId>? tracker)
    {
        var prev = _accessTracker;
        _accessTracker = tracker;
        return prev;
    }

    public Window OpenWindow<T>(IRenderHost host, Func<App, Entity<T>> buildRoot) where T : class, IRender<T>
    {
        Entity<T> root = null!;
        Update(app => root = buildRoot(app));
        var w = new Window(this, host, new View<T>(root));
        Windows.Add(w);
        return w;
    }
}
