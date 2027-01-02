using System.Runtime.ExceptionServices;

namespace Iodine.CSUI;

internal sealed partial class Graph
{
    internal void FlushIfIdle()
    {
        if (BatchDepth == 0 && !_flushing)
        {
            Flush();
        }
    }

    /// <summary>
    /// Run what a computation's writes queued, once no computation is running: a run is a batch, with the cleanups before it,
    /// so what it writes takes effect after it ends, and a computation that changes what it read runs again then.
    /// </summary>
    internal void FlushQueued()
    {
        if (_queueCount != 0 && BatchDepth == 0 && !_flushing)
        {
            Flush();
        }
    }

    /// <summary>
    /// The nodes made by the build that runs now, which go with it where it fails. Those an effect makes that a write in the
    /// build sets off aren't among them: they may be another window's.
    /// </summary>
    internal List<(int Id, int Gen)>? Made;

    internal void Flush()
    {
        if (_flushing)
        {
            return;
        }

        _flushing = true;
        int ancestors = _ancestorCount, rounds = 0;
        var made = Made;
        Made = null;
        ExceptionDispatchInfo? first = null;
        List<Exception>? errors = null;
        try
        {
            while (_queueCount > 0)
            {
                if (++rounds > MaxRounds)
                {
                    for (int i = 0; i < _queueCount; i++)
                    {
                        var (id, gen) = _queue[i];
                        if (IsLive(id, gen))
                        {
                            Nodes[id].State = State.Clean;
                        }
                    }

                    _queueCount = 0;
                    throw new InvalidOperationException($"Iodine: effects went on changing what they read for {MaxRounds} rounds after one write; one probably writes a value it reads every time it runs.");
                }

                (_queue, _running) = (_running, _queue);
                int count = _queueCount;
                _queueCount = 0;
                for (int i = 0; i < count; i++)
                {
                    try
                    {
                        for (; i < count; i++)
                        {
                            RunTop(_running[i].Id, _running[i].Gen);
                        }
                    }
                    catch (Exception error)
                    {
                        _ancestorCount = ancestors;
                        var (id, gen) = _running[i];
                        if (IsLive(id, gen) && Nodes[id].State != State.Clean)
                        {
                            Enqueue(id, gen);
                        }

                        if (first is null)
                        {
                            first = ExceptionDispatchInfo.Capture(error);
                        }
                        else
                        {
                            (errors ??= [first.SourceException]).Add(error);
                        }
                    }
                }
            }
        }
        finally
        {
            _flushing = false;
            Made = made;
            Flushes++;
        }

        if (errors is not null)
        {
            throw new AggregateException("Iodine: more than one effect threw while effects ran after a write.", errors);
        }

        first?.Throw();
    }

    /// <summary>The number of the flush that runs now, or else of the next: it tells what a write set off from what comes later.</summary>
    internal int Flushes { get; private set; }

    /// <summary>The most rounds of effects one write may run, each round the effects the one before made stale.</summary>
    internal const int MaxRounds = 100_000;

    /// <summary>
    /// Update stale owners top-down so a parent that will dispose this effect runs first. A detached owner, such as a
    /// list row's or a branch's, counts the computation that made it as its parent here, so the list or the branch
    /// is brought up to date before anything in a row or branch it is removing.
    /// </summary>
    void RunTop(int id, int gen)
    {
        if (!IsLive(id, gen) || Nodes[id].State == State.Clean)
        {
            return;
        }

        int baseCount = _ancestorCount;
        for (int n = id; n != 0; n = Above(n))
        {
            var k = Nodes[n].Kind;
            if ((k == NodeKind.Effect || k == NodeKind.Memo) && Nodes[n].State != State.Clean)
            {
                if (_ancestorCount == _ancestors.Length)
                {
                    _ancestors.Resize(_ancestorCount * 2);
                }

                _ancestors[_ancestorCount++] = (n, Nodes[n].Gen);
            }
        }
        for (int i = _ancestorCount - 1; i >= baseCount; i--)
        {
            var (c, g) = _ancestors[i];
            if (IsLive(c, g))
            {
                UpdateIfNecessary(c);
            }
        }
        _ancestorCount = baseCount;
    }

    /// <summary>The node <paramref name="n"/> belongs to, or for a detached owner the computation that made it, while that lives.</summary>
    int Above(int n)
    {
        ref var node = ref Nodes[n];
        if (node.Parent != 0)
        {
            return node.Parent;
        }

        return node.Kind == NodeKind.Owner && node.Slot != 0 && IsLive(node.Slot, node.Aux) ? node.Slot : 0;
    }

    internal void UpdateIfNecessary(int c)
    {
        if (Nodes[c].State == State.Check)
        {
            for (int l = Nodes[c].DepsHead; l != 0; l = Links[l].NextDep)
            {
                int d = Links[l].Dep;
                if (Nodes[d].Kind != NodeKind.Memo)
                {
                    continue;
                }

                UpdateIfNecessary(d);
                if (Nodes[c].State == State.Dirty)
                {
                    break;
                }
            }
        }
        if (Nodes[c].State == State.Dirty)
        {
            Update(c);
        }
        else
        {
            Nodes[c].State = State.Clean;
        }
    }

    void Update(int c)
    {
        int gen = Nodes[c].Gen;
        if (Records)
        {
            NotesNow.Ran(c, gen);
        }

        if (HoldsAny(c) && !CleanedUp(c, gen))
        {
            return;
        }

        var outside = Enter(c, c);
        ref var starting = ref Nodes[c];
        starting.DepsTail = 0;
        starting.Marks |= NodeMarks.Running;
        starting.State = State.Clean;
        BatchDepth++;
        bool changed;
        try
        {
            changed = ComputeOps.ById(starting.OpsId)!.Execute(this, c);
        }
        catch (Exception error)
        {
            BatchDepth--;
            Leave(outside);
            Nodes[c].Marks &= ~NodeMarks.Running;
            if (Nodes[c].Gen != gen)
            {
                var thrown = default(Thrown);
                thrown.Add(error);
                FinishDisposal(c, ref thrown);
                thrown.Throw();
                throw;
            }

            EndTracking(c);
            Nodes[c].State = State.Clean;
            if (Nodes[c].Kind == NodeKind.Memo)
            {
                KeepError(c, ExceptionDispatchInfo.Capture(error));
                return;
            }

            if (RouteError(c, error))
            {
                return;
            }

            throw;
        }
        BatchDepth--;
        Leave(outside);
        ref var ran = ref Nodes[c];
        ran.Marks &= ~NodeMarks.Running;
        if (ran.Gen != gen)
        {
            var thrown = default(Thrown);
            FinishDisposal(c, ref thrown);
            thrown.Throw();
            return;
        }

        EndTracking(c);
        if ((ran.Marks & NodeMarks.Error) != 0)
        {
            _errors.Remove(c);
            ran.Marks &= ~NodeMarks.Error;
            changed = true;
        }

        if (changed)
        {
            MarkReadersDirty(c);
        }
    }

    /// <summary>
    /// Takes down what the last run of a computation made, as a batch. Returns whether it can run again: not if one of the
    /// cleanups disposed it, or threw.
    /// </summary>
    bool CleanedUp(int c, int gen)
    {
        var thrown = default(Thrown);
        BatchDepth++;
        CleanupOwned(c, ref thrown);
        BatchDepth--;
        TellReaders();
        if (Nodes[c].Gen != gen)
        {
            thrown.Throw();
            return false;
        }

        if (thrown.Error is not { } error)
        {
            return true;
        }

        Nodes[c].State = State.Clean;
        if (Nodes[c].Kind == NodeKind.Memo)
        {
            KeepError(c, error);
        }
        else if (!RouteError(c, error.SourceException))
        {
            error.Throw();
        }

        return false;
    }

    /// <summary>A memo's run, or the cleanup before it, threw: it keeps the error, and its readers get it when they read.</summary>
    void KeepError(int c, ExceptionDispatchInfo error)
    {
        _errors[c] = error;
        Nodes[c].Marks |= NodeMarks.Error;
        MarkReadersDirty(c);
    }

    /// <summary>
    /// A memo's value changed: its readers must run again. A reader running now that is still clean is the one whose
    /// read brought the memo up to date, or runs inside it, and gets the new value in this run.
    /// </summary>
    void MarkReadersDirty(int c)
    {
        for (int l = Nodes[c].SubsHead; l != 0; l = Links[l].NextSub)
        {
            ref var reader = ref Nodes[Links[l].Sub];
            if ((reader.Marks & NodeMarks.Running) != 0 && reader.State == State.Clean)
            {
                continue;
            }

            reader.State = State.Dirty;
        }
    }
}
