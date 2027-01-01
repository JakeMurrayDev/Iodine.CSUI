using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Iodine.CSUI;

internal sealed partial class Graph
{
    /// <summary>
    /// Disposes a node and everything it owns. It is a batch, as a run is: what its cleanups write takes effect once all of it
    /// is gone, so nothing on its way out runs again. Errors wait for the rest to go, and for what was told to run.
    /// </summary>
    internal void Dispose(int id, int gen)
    {
        if (!IsLive(id, gen))
        {
            return;
        }

        ExceptionDispatchInfo? first = null;
        List<Exception>? errors = null;
        _disposals++;
        BatchDepth++;
        try { DisposeNode(id); }
        catch (Exception error) { Collect(error, ref first, ref errors); }

        if (_disposals == 1 && _passing is not null)
        {
            DropPassing(ref first, ref errors);
        }

        BatchDepth--;
        _disposals--;
        TellReaders();
        try { FlushQueued(); }
        catch (Exception error) { Collect(error, ref first, ref errors); }

        ThrowCollected(first, errors);
    }

    int _disposals;

    /// <summary>Whether something is being disposed, so that its cleanups may run now.</summary>
    internal bool IsDisposing => _disposals != 0;

    /// <summary>What was made outside every owner while something was disposed, for a cleanup that read it.</summary>
    List<(int Id, int Gen)>? _passing;

    /// <summary>Has what was made while something is disposed go with it: nothing else would ever free it.</summary>
    internal void DropWithDisposed(int id, int gen) => (_passing ??= []).Add((id, gen));

    void DropPassing(ref ExceptionDispatchInfo? first, ref List<Exception>? errors)
    {
        for (int i = 0; i < _passing!.Count; i++)
        {
            var (id, gen) = _passing[i];
            if (IsLive(id, gen))
            {
                try { DisposeNode(id); }
                catch (Exception error) { Collect(error, ref first, ref errors); }
            }
        }

        _passing.Clear();
    }

    /// <summary>What read a <see cref="NodeMarks.Late"/> memo that was disposed.</summary>
    List<(int Id, int Gen)>? _readers;

    /// <summary>
    /// Marks what read a <see cref="LateMemo{T}"/> that has gone, with its window say, to run again, so that it reads the memo
    /// anew and makes it in a window still open. It waits until everything being disposed is gone, as most of the readers
    /// were in the window that closed.
    /// </summary>
    void TellReaders()
    {
        if (_disposals != 0 || _readers is not { Count: > 0 })
        {
            return;
        }

        foreach (var (id, gen) in _readers)
        {
            if (IsLive(id, gen))
            {
                Stale(id, State.Dirty);
            }
        }

        _readers.Clear();
    }

    /// <summary>
    /// Runs <paramref name="fn"/> as the owner running now goes, in turn with what it made: once everything made later has gone,
    /// and while everything made earlier is still there. An owner's own cleanups wait until all it made has gone, which is too
    /// late for what holds part of a tree: a field in it that saves as it goes reads what was computed around it.
    /// </summary>
    internal void AddCleanupInTurn(Action<object> fn, object state) => AddCleanup(AllocNode(NodeKind.Owner, CurrentOwner), fn, state);

    /// <summary>
    /// Dispose everything an owner owns (newest first), then run its cleanups (newest first). Each child belongs to the owner
    /// until it has gone, so a memo that is read, and runs again, as others go sees the context it always did. One that
    /// throws doesn't stop the rest: the whole teardown runs, then the error is thrown, or an
    /// <see cref="AggregateException"/> when more than one threw. What a cleanup makes under an owner that goes, goes too.
    /// </summary>
    void CleanupOwned(int o)
    {
        ExceptionDispatchInfo? first = null;
        List<Exception>? errors = null;
        do
        {
            for (int child; (child = Nodes[o].FirstChild) != 0;)
            {
                if ((Nodes[child].Marks & NodeMarks.Going) != 0)
                {
                    LeaveOwner(child);
                    continue;
                }

                try { DisposeNode(child); }
                catch (Exception error) { Collect(error, ref first, ref errors); }
            }

            if ((Nodes[o].Marks & NodeMarks.Cleanups) != 0)
            {
                RunCleanups(o, ref first, ref errors);
            }
        }
        while ((Nodes[o].Marks & NodeMarks.Going) != 0 && HoldsAny(o));

        ThrowCollected(first, errors);
    }

    void RunCleanups(int o, ref ExceptionDispatchInfo? first, ref List<Exception>? errors)
    {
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
    /// Dispose a node: what it read, what it owns, its cleanups, and its record. Its generation moves on first, so a handle to
    /// it is stale while its cleanups run, and it hears no more of what it read, which a cleanup may write. Disposing it again
    /// from one of them, itself or the owner around it, does nothing. A computation disposed while it runs keeps its record,
    /// out of the graph, until the run ends (see <see cref="FinishDisposal"/>).
    /// </summary>
    void DisposeNode(int id)
    {
        if (Nodes[id].Kind == NodeKind.Free || (Nodes[id].Marks & NodeMarks.Going) != 0)
        {
            return;
        }

        Nodes[id].Gen++;
        DetachLinks(id);
        if (!HoldsAny(id))
        {
            Unlink(id);
            return;
        }

        Nodes[id].Marks |= NodeMarks.Going;
        try { CleanupOwned(id); }
        finally
        {
            DetachLinks(id);
            Unlink(id);
        }
    }

    /// <summary>Whether a node owns anything or has a cleanup to run. Most don't, such as a binding.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    bool HoldsAny(int id)
    {
        ref var n = ref Nodes[id];
        return n.FirstChild != 0 || (n.Marks & NodeMarks.Cleanups) != 0;
    }

    /// <summary>The rest of disposing a node once what it owns and its cleanups are done.</summary>
    void Unlink(int id)
    {
        LeaveOwner(id);
        if ((Nodes[id].Marks & NodeMarks.Running) != 0)
        {
            Nodes[id].State = State.Dirty;
            if (Listener == id)
            {
                Listener = 0;
            }

            return;
        }

        ComputeOps.ById(Nodes[id].OpsId)?.Release(this, id);
        FreeNode(id);
    }

    /// <summary>Takes a node off its owner's list of what it owns.</summary>
    void LeaveOwner(int id)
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

        n.Parent = n.PrevSibling = n.NextSibling = 0;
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
            ComputeOps.ById(Nodes[id].OpsId)?.Release(this, id);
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
        bool late = (Nodes[id].Marks & NodeMarks.Late) != 0;
        for (int l = Nodes[id].SubsHead; l != 0;)
        {
            int next = Links[l].NextSub;
            if (late)
            {
                (_readers ??= []).Add((Links[l].Sub, Nodes[Links[l].Sub].Gen));
            }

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
            if (idle && (n.Marks & (NodeMarks.Running | NodeMarks.Going)) != 0)
            {
                Fail($"{n.Kind} {id} is marked as running or going, but nothing runs");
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

        if (idle && (_ancestorCount != 0 || _disposals != 0))
        {
            Fail($"nothing runs, but {_ancestorCount} ancestors are still on their stack and {_disposals} disposals go on");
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
