namespace Iodine.CSUI;

/// <summary>Something told when a node it watches is freed.</summary>
internal interface IFreeWatcher
{
    /// <summary>The watched node was freed, with everything below it and everything freed with it.</summary>
    /// <param name="node">The node's handle, no longer alive.</param>
    void Freed(Node node);
}

internal sealed partial class UiStore
{
    readonly List<(int Id, int Gen, IFreeWatcher Watcher)> _freeWatches = [];
    readonly List<(Node Node, IFreeWatcher Watcher)> _freedToTell = [];
    bool _tellingFreed;

    /// <summary>
    /// Tells <paramref name="watcher"/> when <paramref name="node"/> is freed, once, after the subtree freed with it is
    /// gone. Focus, modal layers and popups hold on to nodes they don't own; this is how they let go, instead of each
    /// checking whether its node is still alive.
    /// </summary>
    /// <param name="node">The node to watch. A node no longer alive is not watched.</param>
    /// <param name="watcher">What to tell. Watching a node twice with the same watcher tells it once.</param>
    internal void Watch(Node node, IFreeWatcher watcher)
    {
        if (!Tree.IsLive(node.Id, node.Gen))
        {
            return;
        }

        foreach (var w in _freeWatches)
        {
            if (w.Id == node.Id && w.Gen == node.Gen && w.Watcher == watcher)
            {
                return;
            }
        }

        _freeWatches.Add((node.Id, node.Gen, watcher));
    }

    /// <summary>Stops telling <paramref name="watcher"/> about <paramref name="node"/>.</summary>
    /// <param name="node">The watched node.</param>
    /// <param name="watcher">The watcher.</param>
    internal void Unwatch(Node node, IFreeWatcher watcher)
    {
        for (int i = _freeWatches.Count - 1; i >= 0; i--)
        {
            var w = _freeWatches[i];
            if (w.Id == node.Id && w.Gen == node.Gen && w.Watcher == watcher)
            {
                _freeWatches.RemoveAt(i);
                return;
            }
        }
    }

    /// <summary>Gets how many nodes are watched, for tests that a watch goes when its node or its watcher does.</summary>
    internal int WatchCount => _freeWatches.Count;

    /// <summary>
    /// After a subtree is freed: the watches on nodes it held are dropped and their watchers told. A watcher that frees
    /// more is told about those in the same pass.
    /// </summary>
    void TellFreed()
    {
        if (_freeWatches.Count == 0)
        {
            return;
        }

        int kept = 0;
        for (int i = 0; i < _freeWatches.Count; i++)
        {
            var w = _freeWatches[i];
            if (Tree.IsLive(w.Id, w.Gen))
            {
                _freeWatches[kept++] = w;
            }
            else
            {
                _freedToTell.Add((new Node(this, w.Id, w.Gen), w.Watcher));
            }
        }

        _freeWatches.RemoveRange(kept, _freeWatches.Count - kept);
        if (_tellingFreed || _freedToTell.Count == 0)
        {
            return;
        }

        _tellingFreed = true;
        try
        {
            for (int i = 0; i < _freedToTell.Count; i++)
            {
                var (node, watcher) = _freedToTell[i];
                watcher.Freed(node);
            }
        }
        finally
        {
            _freedToTell.Clear();
            _tellingFreed = false;
        }
    }

    void ValidateWatches()
    {
        foreach (var w in _freeWatches)
        {
            if (!Tree.IsLive(w.Id, w.Gen))
            {
                throw new InvalidOperationException($"Iodine: node {w.Id} was freed and its watcher was never told.");
            }
        }

        for (int i = 0; i < _modalCount; i++)
        {
            if (!Tree.IsLive(_modals[i].Id, _modals[i].Gen))
            {
                throw new InvalidOperationException($"Iodine: modal layer {_modals[i].Id} was freed and is still on.");
            }
        }
    }
}
