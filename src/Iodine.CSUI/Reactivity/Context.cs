namespace Iodine.CSUI;

/// <summary>
/// Represents a value handed down the tree without passing it through every function on the way: a theme, the
/// signed-in user, a service.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="UI.Provide{T}(Context{T}, T, Func{Node})"/> gives the context a value for what is built inside;
/// <see cref="Value"/> reads the nearest one.
/// </para>
/// <code>
/// static readonly Context&lt;Session&gt; CurrentSession = new(Session.Anonymous);
/// UI.Provide(CurrentSession, session, () => Page());
/// // anywhere inside Page, while building or in a binding:
/// var who = CurrentSession.Value;
/// </code>
/// <para>A provided value is fixed for that part of the tree. Provide a signal to hand down something that changes.</para>
/// </remarks>
/// <typeparam name="T">The type of the value handed down.</typeparam>
/// <param name="defaultValue">The value read where no provider is above.</param>
public sealed class Context<T>(T defaultValue = default!)
{
    internal readonly int Id = ContextIds.Next();

    /// <summary>Gets what <see cref="Value"/> gives where no provider is above.</summary>
    /// <value>The context's default value.</value>
    public T Default { get; } = defaultValue;

    /// <summary>Gets the value the nearest provider above the running code gives, or <see cref="Default"/>.</summary>
    /// <remarks>
    /// Read it while building, or inside a binding, an effect or a state's style, where the code knows its place in the
    /// tree. An event handler runs outside the tree: read the value while building and keep it.
    /// </remarks>
    /// <value>The nearest provided value, or <see cref="Default"/> when none is provided above.</value>
    public T Value => Graph.Current.FindContext(Id) is Provided<T> p ? p.Value : Default;

    /// <summary>Gets a value indicating whether a provider above the running code gives this context a value.</summary>
    /// <value><see langword="true"/> if a provider above gives a value; otherwise, <see langword="false"/>.</value>
    public bool IsProvided => Graph.Current.FindContext(Id) is Provided<T>;
}

/// <summary>The keys contexts provide their values under, one per context.</summary>
internal static class ContextIds
{
    static int s_next;

    public static int Next() => Interlocked.Increment(ref s_next);
}

/// <summary>One provided value in an owner's chain of them, nearest first.</summary>
internal abstract class ContextFrame(int key)
{
    /// <summary>The key error boundaries provide themselves under.</summary>
    public const int ErrorKey = -1;
    /// <summary>The key loading (suspense) boundaries provide themselves under.</summary>
    public const int SuspenseKey = -2;

    public readonly int Key = key;
    public ContextFrame? Next;
}

/// <summary>The link itself holds the value, including a struct without boxing it.</summary>
internal sealed class Provided<T>(int key, T value) : ContextFrame(key)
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
    Action? _reset;
    Owner _branch;
    Exception? _error, _pending;
    bool _building, _showingFallback, _closed, _declines;

    public BoundarySegment(Node parent, Func<Node> content, Func<Exception, Action, Node> fallback)
    {
        (_store, _parent, _content, _fallback) = (parent.Store, parent.Id, content, fallback);
    }

    /// <summary>The error being shown, if any.</summary>
    public Exception? Error => _error;

    public void Start()
    {
        var g = Graph.Current;
        var scope = g.CreateOwner(g.CurrentOwner, new Provided<IErrorSink>(ContextFrame.ErrorKey, this));
        Reactive.RunWithOwner(scope, this, static seg =>
        {
            Reactive.OnCleanup(seg, static s => ((BoundarySegment)s).Close());
            Reactive.Bind(seg, seg._version, static (s, _) => s.Switch());
            return 0;
        });
    }

    void Close()
    {
        _closed = true;
        var thrown = default(Thrown);
        _branch.DisposeInto(ref thrown);
        if (Nodes.Count > 0)
        {
            _store.Boundaries.Remove(Nodes[0].Id);
        }

        thrown.Throw();
    }

    /// <summary>
    /// What was shown goes, and the content or the fallback is built. What the cleanups of the old throw goes to the next
    /// boundary out, once the new one shows.
    /// </summary>
    void Switch()
    {
        var store = _store;
        var old = Nodes.Count > 0 ? Nodes[0] : default;
        if (store.Tree.IsLive(old.Id, old.Gen))
        {
            store.Removing(old.Id);
        }

        var thrown = default(Thrown);
        _branch.DisposeInto(ref thrown);
        if (_closed)
        {
            thrown.Throw();
            return;
        }

        Nodes.Clear();
        if (store.Tree.IsLive(old.Id, old.Gen))
        {
            store.Boundaries.Remove(old.Id);
        }

        Node node = default;
        Owner branch = default;
        _showingFallback = false;
        if (_error == null)
        {
            branch = store.Graph.CreateBranch();
            var log = store.BeginCreationLog(out var outer);
            _building = true;
            _pending = null;
            try { node = store.Build(branch, _content, static c => c()); }
            catch (Exception ex) { _pending ??= ex; }
            finally
            {
                _building = false;
                store.EndCreationLog(outer);
            }
            if (_pending != null)
            {
                var undone = store.RollBack(branch, log);
                _error = undone == null ? _pending : new AggregateException(_pending, undone);
                _pending = null;
                node = default;
            }

            outer?.AddRange(log);
            store.ReturnCreationLog(log);
        }

        if (_error != null && _closed)
        {
            thrown.Add(_error);
        }
        else if (_error != null)
        {
            _showingFallback = true;
            branch = store.Graph.CreateBranch();
            try { node = store.Build(branch, this, static s => s._fallback(s._error!, s._reset ??= s.Reset)); }
            catch (Exception error) { thrown.Add(error); }
        }

        if (_closed)
        {
            store.Discard(branch, node, ref thrown);
            thrown.Throw();
            return;
        }

        _branch = branch;
        if (node.IsAlive)
        {
            store.Share(node);
            Nodes.Add((node.Id, node.Gen));
            if (_error == null)
            {
                store.Boundaries[node.Id] = this;
            }
        }

        store.RebuildChildren(_parent);
        if (store.Tree.IsLive(old.Id, old.Gen))
        {
            store.FreeSubtree(old.Id);
        }

        _declines = thrown.Any;
        thrown.Throw();
    }

    /// <summary>
    /// Take an error from the content: the first switches to the fallback, and any more before the switch, from other
    /// parts of the content running in the same pass, are taken too. An error once the fallback shows is the
    /// fallback's, and goes to the next boundary out, as one does that comes while the boundary itself goes.
    /// </summary>
    public bool Report(Exception error)
    {
        if (_closed || _declines)
        {
            _declines = false;
            return false;
        }

        if (_building)
        {
            _pending ??= error;
            return true;
        }
        if (_error != null)
        {
            return !_showingFallback;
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
    /// <summary>Represents which way the layout reads: where rows start, and which way keys move along them.</summary>
    /// <remarks>
    /// <para>
    /// In a right-to-left layout, rows, grid columns and what a column holds at its start begin at the right, and
    /// <c>Ps</c>, <c>Pe</c>, <c>Ms</c>, <c>Me</c>, <c>Start</c>, <c>End</c>, <c>BorderS</c> and <c>BorderE</c> set the
    /// edges that follow. <c>Pl</c>, <c>Left</c> and the rest stay left and right. Children keep their order. A view
    /// that scrolls sideways starts at its right, and its offset goes from 0 down.
    /// </para>
    /// <para>
    /// Left moves forward through a horizontal group, a slider and a row of slots, and Right back, and popups placed at
    /// the inline start or end take the other side. Up, Down, Home and End don't change.
    /// </para>
    /// <para>
    /// Provide it around the part of the tree it applies to:
    /// <c>Provide(ReadingDirection, TextDirection.RightToLeft, () => content)</c>. What reads it reads it where it is made.
    /// </para>
    /// </remarks>
    public static readonly Context<TextDirection> ReadingDirection = new(TextDirection.LeftToRight);

    /// <summary>
    /// Builds content with a context giving a value to everything inside it, until a provider further in gives another.
    /// </summary>
    /// <typeparam name="T">The type of the context's value.</typeparam>
    /// <param name="context">The context.</param>
    /// <param name="value">The value the context gives inside the content.</param>
    /// <param name="content">Builds the content.</param>
    /// <returns>The node <paramref name="content"/> built.</returns>
    public static Node Provide<T>(Context<T> context, T value, Func<Node> content)
    {
        var g = Graph.Current;
        var owner = g.CreateOwner(g.CurrentOwner, new Provided<T>(context.Id, value));
        return value is TextDirection direction && context.Id == ReadingDirection.Id
            ? UiStore.Current.BuildDirected(owner, direction, content)
            : Reactive.RunWithOwner(owner, content);
    }
}

public static partial class NodeExtensions
{
    /// <summary>
    /// Shows content as the node's next child, or a fallback once something inside the content throws.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The boundary catches what throws while the content is built, when a binding or effect inside it runs again, or
    /// in an event handler of a node inside it. The fallback gets the error and an action that builds the content
    /// again. A fallback that throws passes its error to the next boundary out.
    /// </para>
    /// <code>
    /// panel.ErrorBoundary(() => Chart(data), (error, retry) =>
    ///     Div().Children(Text("The chart failed: " + error.Message), Button("Retry", retry)));
    /// </code>
    /// <para>An error with no boundary above it is thrown on.</para>
    /// </remarks>
    /// <param name="node">The node the content or fallback is added to.</param>
    /// <param name="content">Builds the content.</param>
    /// <param name="fallback">Builds what shows instead, from the error and an action that retries.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node ErrorBoundary(this Node node, Func<Node> content, Func<Exception, Action, Node> fallback)
    {
        var seg = new BoundarySegment(node, content, fallback);
        node.Store.AddSegment(node, seg);
        seg.Start();
        return node;
    }
}
