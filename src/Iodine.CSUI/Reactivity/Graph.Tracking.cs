namespace Iodine.CSUI;

internal sealed partial class Graph
{
    /// <summary>Subscribe the running computation to a signal, giving the signal a graph record if it has none.</summary>
    internal void TrackSource(object signal, ref int node, ref int gen)
    {
        if (!IsLive(node, gen))
        {
            node = AllocNode(NodeKind.Source, parent: 0);
            gen = Nodes[node].Gen;
            SetFn(node, signal);
        }
        Track(node);
    }

    /// <summary>Whether a computation last read a signal, itself or through memos, that an animation moves now.</summary>
    internal bool ReadsAnimated(int computation, Animator animator)
    {
        for (int l = Nodes[computation].DepsHead; l != 0; l = Links[l].NextDep)
        {
            int dep = Links[l].Dep;
            if (Nodes[dep].Kind == NodeKind.Memo ? ReadsAnimated(dep, animator) : FnOf(dep) is { } signal && animator.Moves(signal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a computation last read a signal, itself or through memos.</summary>
    internal bool Reads(int computation, object signal)
    {
        for (int l = Nodes[computation].DepsHead; l != 0; l = Links[l].NextDep)
        {
            int dep = Links[l].Dep;
            if (Nodes[dep].Kind == NodeKind.Memo ? Reads(dep, signal) : ReferenceEquals(FnOf(dep), signal))
            {
                return true;
            }
        }

        return false;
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

    /// <summary>
    /// A computation for code the frame loop runs when it is ready to, such as a node's state styles: it keeps what the
    /// code read (<see cref="BeginWatch"/>), and a change runs <paramref name="ops"/>, which only asks for the code to
    /// run again.
    /// </summary>
    internal int CreateWatch(ComputeOps ops)
    {
        int id = AllocNode(NodeKind.Effect, parent: 0);
        Nodes[id].OpsId = ops.Id;
        return id;
    }

    /// <summary>
    /// Run what follows as if inside <paramref name="owner"/>, with what it reads kept by <paramref name="watch"/>, or
    /// not tracked when that is 0. It is a batch: what it writes takes effect after <see cref="EndWatch"/>. Returns what
    /// ran before, for that.
    /// </summary>
    internal Outside BeginWatch(int watch, Owner owner)
    {
        var before = Enter(watch, IsLive(owner.Id, owner.Gen) ? owner.Id : 0);
        if (watch != 0)
        {
            ref var n = ref Nodes[watch];
            n.DepsTail = 0;
            n.Marks |= NodeMarks.Running;
        }

        BatchDepth++;
        return before;
    }

    /// <summary>End what <see cref="BeginWatch"/> began. Returns whether the code read anything that can change, and is still there to hear of it.</summary>
    internal bool EndWatch(int watch, in Outside before)
    {
        BatchDepth--;
        Leave(before);
        if (watch == 0)
        {
            return false;
        }

        Nodes[watch].Marks &= ~NodeMarks.Running;
        if ((Nodes[watch].Marks & NodeMarks.Going) != 0)
        {
            var thrown = default(Thrown);
            FinishDisposal(watch, ref thrown);
            thrown.Throw();
            return false;
        }

        EndTracking(watch);
        return Nodes[watch].DepsHead != 0;
    }

    /// <summary>The nearest owner around what runs now, not the computation that runs; default when none.</summary>
    internal Owner NearestOwner()
    {
        int id = CurrentOwner;
        while (id != 0 && Nodes[id].Kind != NodeKind.Owner)
        {
            id = Nodes[id].Parent;
        }

        return id == 0 ? default : new Owner(id, Nodes[id].Gen);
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
                Links.Resize(_linkCount < 8192 ? _linkCount * 2 : _linkCount + _linkCount / 2);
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
            (FnOf(dep) as IKeyedSource)?.Release(Nodes[dep].Slot);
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
            _queue.Resize(_queueCount * 2);
        }

        _queue[_queueCount++] = (id, gen);
    }
}
