using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

internal sealed partial class Graph
{
    /// <summary>
    /// A new owner. It sees the context values the code creating it sees: those of its parent, or for a
    /// detached owner (a list row, a branch) those of the owner running now. An owner's record keeps them via
    /// <see cref="SetFn"/>, which owners do not otherwise use. A detached owner made while a computation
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
        if (parent == 0 && CurrentOwner != 0)
        {
            n.Slot = CurrentOwner;
            n.Aux = Nodes[CurrentOwner].Gen;
        }

        int gen = n.Gen;
        if (frame is not null)
        {
            SetFn(id, frame);
        }

        return new Owner(id, gen);
    }

    /// <summary>
    /// An owner for part of a tree that comes and goes by itself: a list's row, a branch, a boundary's content, a drag's
    /// preview. It sees the context and the error boundary of what runs now, so something has to: code the frame loop or
    /// an event calls runs as the owner that asked for the part (<see cref="RunAs"/>).
    /// </summary>
    internal Owner CreateBranch() => CurrentOwner != 0
        ? CreateOwner(parent: 0)
        : throw new InvalidOperationException("Iodine: part of a tree was built with no owner running, so it would see no context and no error boundary.");

    /// <summary>As <see cref="CreateBranch"/>, for a part that sees the context values <paramref name="frame"/> starts, in place of those seen here.</summary>
    internal Owner CreateBranchSeeing(ContextFrame? frame)
    {
        var owner = CreateBranch();
        SetFn(owner.Id, frame);
        return owner;
    }

    /// <summary>
    /// An owner under the one running now that sees the context values <paramref name="frame"/> starts, in place of those
    /// seen here: for a part of one node that something further out builds, as a window's tooltip is.
    /// </summary>
    internal Owner CreateOwnerSeeing(ContextFrame? frame)
    {
        int id = AllocNode(NodeKind.Owner, CurrentOwner);
        int gen = Nodes[id].Gen;
        if (frame is not null)
        {
            SetFn(id, frame);
        }

        return new Owner(id, gen);
    }

    /// <summary>What <paramref name="fn"/> gives with the context values seen from <paramref name="owner"/>. What it reads is followed by what runs now.</summary>
    internal T SeenFrom<T>(Owner owner, Func<T> fn)
    {
        if (!IsLive(owner.Id, owner.Gen))
        {
            return fn();
        }

        var was = Enter(Listener, owner.Id);
        try { return fn(); }
        finally { Leave(was); }
    }

    /// <summary>An owner for what nothing need be around: a window's tree, or a tray icon's menu.</summary>
    internal Owner CreateRoot() => CreateOwner(parent: 0);

    /// <summary>
    /// An owner that stands under <paramref name="under"/> from now on, for what a part makes later, at its first use. That
    /// goes in its turn with what was made beside the part: after a branch made since, which may use it as it goes, however
    /// late it was made. Gives <paramref name="under"/> back where it isn't there.
    /// </summary>
    internal Owner Reserve(Owner under) => IsLive(under.Id, under.Gen) ? CreateOwner(under.Id) : under;

    /// <summary>The context values seen from <paramref name="node"/>: those of the nearest owner at or above it.</summary>
    internal ContextFrame? FrameAt(int node)
    {
        int top = 0;
        for (int n = node; n != 0; n = Nodes[n].Parent)
        {
            if (Nodes[n].Kind == NodeKind.Owner)
            {
                return Unsafe.As<ContextFrame>(FnOf(n));
            }

            top = n;
        }

        return _contexts is { Count: > 0 } ? _contexts.GetValueOrDefault(top) : null;
    }

    /// <summary>What runs around a nested run: what follows reads, and what owns what is made.</summary>
    internal readonly record struct Outside(int Listener, int Owner, int Gen);

    /// <summary>Starts a nested run. Returns what to go back to after it, with <see cref="Leave"/>.</summary>
    internal Outside Enter(int listener, int owner)
    {
        var outside = new Outside(Listener, CurrentOwner, Nodes[CurrentOwner].Gen);
        (Listener, CurrentOwner) = (listener, owner);
        return outside;
    }

    /// <summary>
    /// Goes back to what ran before a nested run. Where that disposed the owner, what is made from here on belongs to nothing,
    /// as in an event's handler: the slot may be a stranger's by now. An owner still on its way out, and a computation that
    /// was disposed as it runs, own what is made until they end.
    /// </summary>
    internal void Leave(in Outside outside)
    {
        Listener = outside.Listener;
        int owner = outside.Owner;
        CurrentOwner = (uint)owner < (uint)Nodes.Length
            && (Nodes[owner].Gen == outside.Gen || (Nodes[owner].Marks & (NodeMarks.Running | NodeMarks.Going)) != 0) ? owner : 0;
    }

    /// <summary>The node that owns what is made under <paramref name="owner"/>: none once that has gone, as its slot may be a stranger's.</summary>
    int Standing(Owner owner) => IsLive(owner.Id, owner.Gen) || IsGoing(owner.Id, owner.Gen) ? owner.Id : 0;

    /// <summary>The value provided for <paramref name="key"/> nearest the code running now, or null.</summary>
    internal ContextFrame? FindContext(int key)
    {
        for (var f = FrameAt(CurrentOwner != 0 ? CurrentOwner : Listener); f != null; f = f.Next)
        {
            if (f.Key == key)
            {
                return f;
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
            if (f.Key == ContextFrame.ErrorKey && ((Provided<IErrorSink>)f).Value.Report(error))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The owner new nodes would belong to now, as a handle that knows when it is gone; default when none.</summary>
    internal Owner CurrentOwnerHandle => CurrentOwner == 0 ? default : new Owner(CurrentOwner, Nodes[CurrentOwner].Gen);

    /// <summary>What owns what is made now, or the default outside every owner.</summary>
    internal Owner RunningOwner() => CurrentOwner == 0 ? default : new Owner(CurrentOwner, Nodes[CurrentOwner].Gen);

    /// <summary>
    /// The outermost owner around what runs now, following list rows and branches up through the computations that
    /// made them: a window's root, or a root the app made. What a model object starts late joins it, so it lasts as
    /// long as the window using the model, not one row or branch of it. With no owner around, as in an event's handler, it
    /// is <see cref="Serving"/>.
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

        return found != 0 ? new Owner(found, Nodes[found].Gen)
            : !IsDisposing && IsLive(Serving.Id, Serving.Gen) ? Serving
            : default;
    }

    /// <summary>The root of the window that last took input, or of one still open once that is closed.</summary>
    internal Owner Serving { get; set; }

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

        var outside = Enter(0, owner.Id);
        try { action(arg); }
        catch (Exception error)
        {
            Leave(outside);
            if (IsLive(owner.Id, owner.Gen) && RouteErrorFrom(owner.Id, error))
            {
                return;
            }

            throw;
        }

        Leave(outside);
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
            if (f.Key == ContextFrame.ErrorKey && ((Provided<IErrorSink>)f).Value.Report(error))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Creates an effect. <paramref name="apply"/> is only for a binding to an object (<paramref name="target"/>); it goes in the side table.</summary>
    internal Effect CreateEffect(ComputeOps ops, object fn, object? target, object? apply, int slot = 0, int aux = 0, int arg = 0)
    {
        int id = AllocNode(NodeKind.Effect, CurrentOwner);
        ref var n = ref Nodes[id];
        n.OpsId = ops.Id;
        n.Slot = slot;
        n.Aux = aux;
        n.Arg = arg;
        int gen = n.Gen;
        if (apply != null)
        {
            _applies[id] = apply;
            n.Marks |= NodeMarks.Apply;
        }

        SetFn(id, fn);
        if (target != null)
        {
            SetTarget(id, target);
        }

        int starting = Starting;
        Starting = id;
        try { Update(id); }
        finally { Starting = starting; }
        FlushQueued();
        return new Effect(id, gen);
    }

    internal Memo<T> CreateMemo<T>(Func<T> fn, IEqualityComparer<T>? eq)
    {
        int id = AllocNode(NodeKind.Memo, CurrentOwner);
        int slot = Store<T>().Alloc();
        ref var n = ref Nodes[id];
        n.OpsId = MemoOps<T>.Instance.Id;
        n.Slot = slot;
        n.State = State.Dirty;
        int gen = n.Gen;
        SetFn(id, fn);
        if (eq != null)
        {
            SetTarget(id, eq);
        }

        return new Memo<T>(id, gen);
    }

    internal int CreateKeyedSource(IKeyedSource owner)
    {
        int id = AllocNode(NodeKind.Source, parent: 0);
        SetFn(id, owner);
        return id;
    }

    internal T RunWithOwner<T>(Owner owner, Func<T> fn)
    {
        var outside = Enter(0, Standing(owner));
        try { return fn(); }
        finally { Leave(outside); }
    }

    internal TResult RunWithOwner<TState, TResult>(Owner owner, TState state, Func<TState, TResult> fn)
    {
        var outside = Enter(0, Standing(owner));
        try { return fn(state); }
        finally { Leave(outside); }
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

    /// <summary>
    /// Takes back the cleanup of something that is over before its owner is: a window left open for a day would keep
    /// every task and timer it ever started. Looks from the newest on. Does nothing for a cleanup that has run, one
    /// running now, or an owner that is gone.
    /// </summary>
    internal void RemoveCleanup(Owner owner, object state)
    {
        if (!IsLive(owner.Id, owner.Gen) || (Nodes[owner.Id].Marks & NodeMarks.Cleanups) == 0)
        {
            return;
        }

        int newer = 0, c = _cleanupHeads[owner.Id];
        while (c != 0 && !ReferenceEquals(_cleanupState[c], state))
        {
            newer = c;
            c = _cleanupNext[c];
        }

        if (c == 0)
        {
            return;
        }

        int older = _cleanupNext[c];
        if (newer != 0)
        {
            _cleanupNext[newer] = older;
        }
        else if (older != 0)
        {
            _cleanupHeads[owner.Id] = older;
        }
        else
        {
            _cleanupHeads.Remove(owner.Id);
            Nodes[owner.Id].Marks &= ~NodeMarks.Cleanups;
        }

        _cleanupFn[c] = null;
        _cleanupState[c] = null;
        _cleanupNext[c] = _freeCleanup;
        _freeCleanup = c;
        LiveCleanups--;
    }
}
