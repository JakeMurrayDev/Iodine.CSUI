namespace Iodine.CSUI;

/// <summary>
/// A segment that shows its content once every <see cref="Resource{T}"/> read inside it has loaded for the first
/// time, and a fallback until then. The content is built at once and kept: its loads go on, and its bindings
/// run, while it waits out of the tree. A resource that loads again with a value already in hand (refreshing)
/// does not bring the fallback back; one whose source changes before it has ever loaded does.
/// </summary>
internal sealed class SuspenseSegment : Segment
{
    readonly UiStore _store;
    readonly int _parent;
    readonly Func<Node> _content, _fallback;
    readonly Signal<int> _waiting = new(0);
    Owner _contentOwner, _fallbackOwner;
    /// <summary>The context values around it, which the fallback sees: what loads in that is waited for further out.</summary>
    ContextFrame? _around;
    (int Id, int Gen) _shown;
    bool _showsFallback, _started, _closed;

    public SuspenseSegment(Node parent, Func<Node> content, Func<Node> fallback)
    {
        (_store, _parent, _content, _fallback) = (parent.Store, parent.Id, content, fallback);
    }

    /// <summary>How many resources inside have yet to load for the first time.</summary>
    public int Waiting => _waiting.Peek();

    public void Start()
    {
        var g = Graph.Current;
        _around = g.FrameAt(g.CurrentOwner);
        var scope = g.CreateOwner(g.CurrentOwner, new Provided<SuspenseSegment>(ContextFrame.SuspenseKey, this));
        Reactive.RunWithOwner(scope, this, static seg =>
        {
            Reactive.OnCleanup(seg, static s => ((SuspenseSegment)s).Close());
            var owner = seg._store.Graph.CreateBranch();
            var node = seg._store.Build(owner, seg._content, static c => c());
            if (seg._closed)
            {
                var thrown = default(Thrown);
                seg._store.Discard(owner, node, ref thrown);
                thrown.Throw();
                return 0;
            }

            seg._contentOwner = owner;
            seg._store.Share(node);
            seg._shown = (node.Id, node.Gen);
            Reactive.Bind(seg, seg._waiting, static (s, waiting) => s.Switch(waiting > 0));
            return 0;
        });
    }

    /// <summary>A resource inside began its first load, and its value was read.</summary>
    public void Wait()
    {
        if (!_closed)
        {
            _waiting.Set(_waiting.Peek() + 1);
        }
    }

    /// <summary>A resource that was waited for has loaded (or failed, or was let go).</summary>
    public void Done()
    {
        if (!_closed)
        {
            _waiting.Set(Math.Max(0, _waiting.Peek() - 1));
        }
    }

    void Switch(bool waiting)
    {
        if (_closed || (_started && waiting == _showsFallback))
        {
            return;
        }

        _started = true;
        _showsFallback = waiting;
        var store = _store;
        var old = Nodes.Count > 0 ? Nodes[0] : default;
        if (store.Tree.IsLive(old.Id, old.Gen))
        {
            if (!waiting)
            {
                store.Removing(old.Id);
            }
            else if (old == _shown)
            {
                store.Leaving(old.Id);
            }

            if (_closed)
            {
                return;
            }
        }

        Nodes.Clear();
        try
        {
            if (waiting)
            {
                var owner = store.Graph.CreateBranchSeeing(_around);
                var node = store.Build(owner, _fallback, static f => f());
                if (_closed)
                {
                    var thrown = default(Thrown);
                    store.Discard(owner, node, ref thrown);
                    thrown.Throw();
                    return;
                }

                _fallbackOwner = owner;
                store.Share(node);
                Nodes.Add((node.Id, node.Gen));
            }
            else if (store.Tree.IsLive(_shown.Id, _shown.Gen))
            {
                Nodes.Add(_shown);
            }
        }
        finally
        {
            if (!_closed)
            {
                store.RebuildChildren(_parent);
            }
        }

        if (!waiting)
        {
            var thrown = default(Thrown);
            _fallbackOwner.DisposeInto(ref thrown);
            if (!_closed && old != _shown && store.Tree.IsLive(old.Id, old.Gen))
            {
                store.FreeSubtree(old.Id);
            }

            thrown.Throw();
        }
    }

    void Close()
    {
        _closed = true;
        var thrown = default(Thrown);
        _fallbackOwner.DisposeInto(ref thrown);
        _contentOwner.DisposeInto(ref thrown);
        if (_showsFallback && _store.Tree.IsLive(_shown.Id, _shown.Gen) && _store.Tree.Parent(_shown.Id) == 0)
        {
            _store.FreeSubtree(_shown.Id);
        }

        thrown.Throw();
    }
}

public static partial class NodeExtensions
{
    /// <summary>
    /// Shows <paramref name="content"/> as this node's next child once every resource it reads has loaded, and
    /// <paramref name="fallback"/> until then.
    /// </summary>
    /// <param name="node">The node the content goes in.</param>
    /// <param name="content">Builds the content.</param>
    /// <param name="fallback">Builds what shows until the content's first loads are over.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// <code>
    /// panel.Suspense(() => Profile(user), () => Spinner());
    /// </code>
    /// <para>Inside <c>Profile</c>, a binding such as <c>Text(() => user.Value?.Name ?? "")</c> reads the resource. A
    /// <see cref="Resource{T}"/> whose <see cref="Resource{T}.Value"/> is read while its first load is under way holds
    /// up the nearest boundary above where it is read. The content is built at once, and kept built and running while
    /// it waits, so it shows the moment the last load lands.</para>
    /// <para>Loading again with a value in hand (<see cref="ResourceState.Refreshing"/>) keeps the content; read
    /// <see cref="Resource{T}.Loading"/> to show that. A resource with no source yet
    /// (<see cref="ResourceState.Unresolved"/>) holds nothing up: nothing is loading. One that fails lets the content
    /// show, and reading its value throws to the nearest error boundary.</para>
    /// </remarks>
    public static Node Suspense(this Node node, Func<Node> content, Func<Node> fallback)
    {
        var seg = new SuspenseSegment(node, content, fallback);
        node.Store.AddSegment(node, seg);
        seg.Start();
        return node;
    }
}
