namespace Iodine.CSUI;

/// <summary>
/// A value handed down the tree without passing it through every function on the way: a theme, the signed-in
/// user, a service. <see cref="UI.Provide{T}(Context{T}, T, Func{Node})"/> gives it a value for what is built
/// inside; <see cref="Value"/> reads the nearest one.
/// <code>
/// static readonly Context&lt;Session&gt; CurrentSession = new(Session.Anonymous);
/// UI.Provide(CurrentSession, session, () => Page());
/// // anywhere inside Page, while building or in a binding:
/// var who = CurrentSession.Value;
/// </code>
/// A provided value is fixed for that part of the tree. Provide a signal to hand down something that changes.
/// </summary>
public sealed class Context<T>(T defaultValue = default!)
{
    // One count for every context, whatever its type: a static field of Context<T> would be one per T, and contexts of
    // two types would share keys.
    internal readonly int Id = ContextIds.Next();

    /// <summary>What <see cref="Value"/> gives where no provider is above.</summary>
    public T Default { get; } = defaultValue;

    /// <summary>
    /// The value the nearest provider above the running code gives, or <see cref="Default"/>. Read it while
    /// building, or inside a binding or an effect, where the code knows its place in the tree. An event
    /// handler runs outside the tree: read the value while building and keep it.
    /// </summary>
    public T Value => Graph.Current.FindContext(Id) is Provided<T> p ? p.Value : Default;

    /// <summary>Whether a provider above the running code gives this context a value.</summary>
    public bool IsProvided => Graph.Current.FindContext(Id) is Provided<T>;
}

/// <summary>The keys contexts provide their values under, one per context.</summary>
internal static class ContextIds
{
    static int s_next;

    public static int Next() => Interlocked.Increment(ref s_next);
}

/// <summary>One provided value in an owner's chain of them, nearest first.</summary>
internal sealed class ContextFrame(int key, object value)
{
    /// <summary>The key error boundaries provide themselves under.</summary>
    public const int ErrorKey = -1;
    /// <summary>The key loading (suspense) boundaries provide themselves under.</summary>
    public const int SuspenseKey = -2;

    public readonly int Key = key;
    public readonly object Value = value;
    public ContextFrame? Next;
}

/// <summary>A provided value, held in an object so a struct is stored without boxing.</summary>
internal sealed class Provided<T>(T value)
{
    public readonly T Value = value;
}

/// <summary>Where an effect's error goes: an error boundary. Returns false to pass it further out.</summary>
internal interface IErrorSink
{
    bool Report(Exception error);
}

/// <summary>
/// A Show-like segment that shows its content until something in it throws, then a fallback. What it catches:
/// an exception while building the content, from an effect or binding inside it when it runs again, and from
/// an event handler of a node inside it. A fallback that throws passes its error to the next boundary out.
/// </summary>
internal sealed class BoundarySegment : Segment, IErrorSink
{
    readonly UiStore _store;
    readonly int _parent;
    readonly Func<Node> _content;
    readonly Func<Exception, Action, Node> _fallback;
    readonly Signal<int> _version = new(0);
    Action? _reset;   // made when a fallback first needs it
    Owner _branch;
    Exception? _error, _pending;
    bool _building;

    public BoundarySegment(Node parent, Func<Node> content, Func<Exception, Action, Node> fallback)
    {
        (_store, _parent, _content, _fallback) = (parent.Store, parent.Id, content, fallback);
    }

    /// <summary>The error being shown, if any.</summary>
    public Exception? Error => _error;

    public void Start()
    {
        var g = Graph.Current;
        // The boundary provides itself to everything built inside, so an effect's error finds it.
        var scope = g.CreateOwner(g.CurrentOwner, new ContextFrame(ContextFrame.ErrorKey, this));
        Reactive.RunWithOwner(scope, this, static seg =>
        {
            Reactive.OnCleanup(seg, static s => ((BoundarySegment)s).Close());
            Reactive.Bind(seg, seg._version, static (s, _) => s.Switch());
            return 0;
        });
    }

    void Close()
    {
        _branch.Dispose();
        if (Nodes.Count > 0)
        {
            _store.Boundaries.Remove(Nodes[0].Id);
        }
    }

    void Switch()
    {
        var store = _store;
        _branch.Dispose();
        var old = Nodes.Count > 0 ? Nodes[0] : default;
        Nodes.Clear();
        if (store.Tree.IsLive(old.Id, old.Gen))
        {
            store.Boundaries.Remove(old.Id);
        }

        Node node = default;
        if (_error == null)
        {
            _branch = Reactive.CreateOwner();
            var log = store.BeginCreationLog(out var outer);
            _building = true;
            _pending = null;
            try { node = Reactive.RunWithOwner(_branch, _content); }
            catch (Exception ex) { _pending ??= ex; }
            finally
            {
                _building = false;
                store.EndCreationLog(outer);
            }
            if (_pending != null)
            {
                // Half-built content: let its owner go, and free the nodes it made that nothing holds.
                _branch.Dispose();
                foreach (var made in log)
                {
                    if (store.Tree.IsLive(made.Id, made.Gen) && store.Tree.Parent(made.Id) == 0)
                    {
                        store.FreeSubtree(made.Id);
                    }
                }

                _error = _pending;
                _pending = null;
                node = default;
            }
            store.ReturnCreationLog(log);
        }
        if (_error != null)
        {
            // Built under this boundary, which now declines errors: the fallback's go further out.
            _branch = Reactive.CreateOwner();
            node = Reactive.RunWithOwner(_branch, this, static s => s._fallback(s._error!, s._reset ??= s.Reset));
        }
        store.Share(node);
        Nodes.Add((node.Id, node.Gen));
        if (_error == null)
        {
            store.Boundaries[node.Id] = this;
        }

        store.RebuildChildren(_parent);
        if (store.Tree.IsLive(old.Id, old.Gen))
        {
            store.FreeSubtree(old.Id);
        }
    }

    public bool Report(Exception error)
    {
        if (_building)
        {
            _pending ??= error;
            return true;
        }
        if (_error != null)
        {
            return false;
        }

        _error = error;
        _version.Set(_version.Peek() + 1);
        return true;
    }

    /// <summary>Build the content again (the fallback's retry).</summary>
    void Reset()
    {
        if (_error == null)
        {
            return;
        }

        _error = null;
        _version.Set(_version.Peek() + 1);
    }
}

public static partial class UI
{
    /// <summary>
    /// Which way the layout reads, for keys that move along it: in a right-to-left layout Left moves forward through a
    /// horizontal group, a slider and a row of slots, and Right back, and popups placed at the inline start or end take
    /// the other side. Up, Down, Home and End don't change. Provide it around the part of the tree it applies to:
    /// <c>Provide(ReadingDirection, TextDirection.RightToLeft, () => content)</c>. What reads it reads it where it is made.
    /// </summary>
    public static readonly Context<TextDirection> ReadingDirection = new(TextDirection.LeftToRight);

    /// <summary>
    /// Build <paramref name="content"/> with <paramref name="context"/> giving <paramref name="value"/> to
    /// everything inside it, until a provider further in gives another.
    /// </summary>
    public static Node Provide<T>(Context<T> context, T value, Func<Node> content)
    {
        var g = Graph.Current;
        var owner = g.CreateOwner(g.CurrentOwner, new ContextFrame(context.Id, new Provided<T>(value)));
        return Reactive.RunWithOwner(owner, content);
    }
}

public static partial class NodeExtensions
{
    /// <summary>
    /// Show <paramref name="content"/> as this node's next child, or <paramref name="fallback"/> once something
    /// inside it throws: while it is built, when a binding or effect inside it runs again, or in an event handler
    /// of a node inside it. The fallback gets the error and an action that builds the content again.
    /// <code>
    /// panel.ErrorBoundary(() => Chart(data), (error, retry) =>
    ///     Div().Children(Text("The chart failed: " + error.Message), Button("Retry", retry)));
    /// </code>
    /// An error with no boundary above it is thrown on, as before.
    /// </summary>
    public static Node ErrorBoundary(this Node node, Func<Node> content, Func<Exception, Action, Node> fallback)
    {
        var seg = new BoundarySegment(node, content, fallback);
        node.Store.AddSegment(node, seg);
        seg.Start();
        return node;
    }
}
