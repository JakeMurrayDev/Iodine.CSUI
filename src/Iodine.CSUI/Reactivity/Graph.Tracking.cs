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
}
