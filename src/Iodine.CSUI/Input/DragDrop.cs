using System.Numerics;

namespace Iodine.CSUI;

/// <summary>Represents a file dropped on a window from the system.</summary>
/// <remarks>
/// It is delivered to <see cref="NodeExtensions.OnDrop{T}"/> handlers for this type. On macOS, Windows and Linux it is the
/// file itself, where the person has it. On iOS it is a copy among the app's temporary files, which is the app's: move it
/// to keep it, as the system may empty that folder while the app isn't running.
/// </remarks>
/// <param name="Path">The full path of the dropped file.</param>
public sealed record DroppedFile(string Path);

/// <summary>Represents text dropped on a window from another app.</summary>
/// <remarks>It is delivered to <see cref="NodeExtensions.OnDrop{T}"/> handlers for this type.</remarks>
/// <param name="Text">The dropped text.</param>
public sealed record DroppedText(string Text);

/// <summary>What a draggable node hands over, and how it shows while dragged.</summary>
internal sealed class DragSource(int type, Func<object> payload, Func<object, Node>? preview, Owner home)
{
    /// <summary>What owned the code that made the node draggable: the payload and preview are made as if inside it.</summary>
    public readonly Owner Home = home;
    public readonly int Type = type;
    public readonly Func<object> Payload = payload;
    public readonly Func<object, Node>? Preview = preview;
    /// <summary>What it carries to another app, once the pointer leaves the window (<see cref="NodeExtensions.DragOut{T}"/>).</summary>
    public Func<object, DragData?>? Out;
}

/// <summary>What a node takes when something is dropped on it, by the payload's type.</summary>
internal sealed class DropTarget
{
    public readonly List<(int Type, Func<object, bool>? Accept, Action<object, Point> Drop)> Handlers = new(1);

    /// <summary>Whether it takes files or text from the system: what a drag from another app may hold.</summary>
    public bool TakesSystemDrops
    {
        get
        {
            foreach (var (t, _, _) in Handlers)
            {
                if (t == TypeKey<DroppedFile>.Id || t == TypeKey<DroppedText>.Id)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Whether it has a handler for a type, whatever that would say to one payload.</summary>
    public bool Takes(int type)
    {
        foreach (var (t, _, _) in Handlers)
        {
            if (t == type)
            {
                return true;
            }
        }

        return false;
    }

    public Action<object, Point>? Find(int type, object payload)
    {
        foreach (var (t, accept, drop) in Handlers)
        {
            if (t == type && (accept == null || accept(payload)))
            {
                return drop;
            }
        }

        return null;
    }
}

internal sealed partial class UiStore
{
    readonly Dictionary<int, DragSource> _dragSources = new();
    readonly Dictionary<int, DropTarget> _dropTargets = new();

    internal void SetDragSource(Node n, DragSource source)
    {
        int id = Check(n);
        _dragSources[id] = source;
        GainHandler(id, UiFlags.Draggable);
    }

    internal DropTarget DropTargetRef(Node n)
    {
        int id = Check(n);
        if ((Ui[id].Flags & UiFlags.DropTarget) != 0)
        {
            return _dropTargets[id];
        }

        GainHandler(id, UiFlags.DropTarget);
        return _dropTargets[id] = new DropTarget();
    }

    internal DragSource? DragSourceOf(int id) => (Ui[id].Flags & UiFlags.Draggable) != 0 ? _dragSources[id] : null;
    internal DropTarget? DropTargetOf(int id) => (Ui[id].Flags & UiFlags.DropTarget) != 0 ? _dropTargets[id] : null;

    void FreeDragDrop(int id, UiFlags f)
    {
        if ((f & UiFlags.Draggable) != 0)
        {
            _dragSources.Remove(id);
        }

        if ((f & UiFlags.DropTarget) != 0)
        {
            _dropTargets.Remove(id);
        }
    }
}

public static partial class NodeExtensions
{
    /// <summary>Lets the node be dragged, carrying a payload to a node that takes its type.</summary>
    /// <remarks>
    /// A press on the node that moves a few pixels picks up the payload, and letting go over a node that takes its type
    /// (<see cref="OnDrop{T}"/>) drops it there. While dragged, the preview, if given, is built and drawn under the
    /// pointer, above everything. Escape cancels.
    /// </remarks>
    /// <typeparam name="T">The type of the payload.</typeparam>
    /// <param name="node">The node.</param>
    /// <param name="payload">Makes the payload as the drag starts.</param>
    /// <param name="preview">Builds the node drawn under the pointer while dragged, or <see langword="null"/> for none.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node Draggable<T>(this Node node, Func<T> payload, Func<T, Node>? preview = null) where T : class
    {
        node.Store.SetDragSource(node, new DragSource(TypeKey<T>.Id, payload, preview == null ? null : o => preview((T)o), node.Store.Graph.CurrentOwnerHandle));
        return node;
    }

    /// <summary>Lets a drag from a <see cref="Draggable{T}"/> node leave the app.</summary>
    /// <remarks>
    /// When the pointer, still held, leaves the window, the drag passes to the OS carrying what <paramref name="data"/>
    /// gives for the payload (files or text), and any app that takes it can be dropped on, the Finder or Explorer
    /// included. Inside the window it is the app's own drag as before. Where the OS can't take it over (Linux, for now),
    /// or <paramref name="data"/> gives <see langword="null"/>, it stays the app's own.
    /// <para>
    /// On iOS the system has the drag from the start: a finger holds the node to lift it, further nodes can be tapped into the
    /// drag, and it goes between windows and apps on an iPad. What it shows is a picture of the node, not the preview given to
    /// <see cref="Draggable{T}"/>, and <paramref name="data"/> is asked for as the node is lifted: <see langword="null"/> then
    /// means that it isn't dragged at all. Nodes of the app get the payload itself, as from any other drag of its own.
    /// </para>
    /// </remarks>
    /// <typeparam name="T">The type of the payload, as given to <see cref="Draggable{T}"/>.</typeparam>
    /// <param name="node">The draggable node.</param>
    /// <param name="data">Gives what the drag carries to other apps for a payload, or <see langword="null"/> to keep it in the app.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="node"/> is not draggable, or was made draggable with a payload type other than <typeparamref name="T"/>.
    /// </exception>
    public static Node DragOut<T>(this Node node, Func<T, DragData?> data) where T : class
    {
        var store = node.Store;
        var source = store.DragSourceOf(store.Check(node))
            ?? throw new InvalidOperationException("Iodine: DragOut gives a draggable node somewhere to go outside the app: make the node Draggable first.");
        if (source.Type != TypeKey<T>.Id)
        {
            throw new InvalidOperationException($"Iodine: The node drags {typeof(T)} values only if Draggable was given that type.");
        }

        source.Out = o => data((T)o);
        return node;
    }

    /// <summary>
    /// Makes the node take drops of <typeparamref name="T"/>: payloads dragged from a <see cref="Draggable{T}"/> node,
    /// or, for <see cref="DroppedFile"/> and <see cref="DroppedText"/>, files and text dragged from other apps.
    /// </summary>
    /// <remarks>
    /// While a payload the node takes is over it, the node is in <see cref="NodeStates.DragOver"/>. A drag from another
    /// app says what it holds only as it is dropped, so while it is held over the window the innermost node that takes
    /// files or text is in <see cref="NodeStates.DragOver"/>, whatever <paramref name="accept"/> would say.
    /// </remarks>
    /// <typeparam name="T">The type of the payload taken.</typeparam>
    /// <param name="node">The node.</param>
    /// <param name="drop">Gets the payload and where it was let go, in window coordinates.</param>
    /// <param name="accept">Decides which payloads the node takes, or <see langword="null"/> to take all.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node OnDrop<T>(this Node node, Action<T, Point> drop, Func<T, bool>? accept = null) where T : class
    {
        node.Store.DropTargetRef(node).Handlers.Add((TypeKey<T>.Id, accept == null ? null : o => accept((T)o), (o, p) => drop((T)o, p)));
        return node;
    }
}

public sealed partial class SignalWindow
{
    /// <summary>Gets or sets the opacity of a drag preview.</summary>
    /// <value>The opacity, from 0 to 1; 0.85 by default.</value>
    public static float DragPreviewOpacity { get; set; } = 0.85f;

    Node _dndSource, _dndTarget, _dndPreview;
    Point _dndGrab, _dndAt;
    bool _dndActive, _noHits, _dndOutTried;
    object? _dndPayload;

    /// <summary>What the payload is to other apps, once the drag has left the window: where the OS gives the drag back, it may leave again.</summary>
    DragData? _dndOut;
    int _dndType;
    Owner _dndOwner;

    /// <summary>Gets a value indicating whether a drag is under way.</summary>
    /// <value><see langword="true"/> if a drag is under way; otherwise, <see langword="false"/>.</value>
    public bool IsDragging => _dndActive;

    /// <summary>Gets what is being dragged.</summary>
    /// <value>The payload of the drag under way, or <see langword="null"/> when there is none.</value>
    public object? DragPayload => _dndPayload;

    /// <summary>Gets the node a drop would go to now.</summary>
    /// <value>The drop target under the pointer, or the default node when there is none.</value>
    public Node DropTarget => _dndTarget.IsAlive ? _dndTarget : default;

    /// <summary>
    /// Whether what a node gave is still carried: a drag may end before the pointer that began it lifts, and another pointer
    /// carry something else since.
    /// </summary>
    bool Carries(Node source) => _dndActive && _dndSource == source;

    /// <summary>The pointer moved with something carried; <see langword="false"/> once nothing is.</summary>
    bool DndMoved(PointerPress p, Point at)
    {
        if (!_dndActive)
        {
            return false;
        }

        _dndAt = at;
        if (LeavingApp(p, at))
        {
            return true;
        }

        SetDropTarget(DropTargetAt(at));
        if (_dndPreview.IsAlive)
        {
            _repaint = true;
        }

        return true;
    }

    /// <summary>
    /// The pointer left the window with a drag that can leave the app: hand it to the OS, ending the app's own drag
    /// and the press it began with. Tried once each time the pointer leaves. Where the OS gives the drag back as the pointer
    /// returns (Windows), it has gone on all along: its preview and the card itself are still here.
    /// </summary>
    bool LeavingApp(PointerPress p, Point at)
    {
        var vp = _host.LogicalSize;
        bool outside = at.X < 0 || at.Y < 0 || at.X >= vp.Width || at.Y >= vp.Height;
        if (!outside) { _dndOutTried = false; return false; }
        if (_dndOutTried || _windowHost == null || _store.DragSourceOf(_dndSource.Id)?.Out is not { } carry)
        {
            return false;
        }

        _dndOutTried = true;
        if ((_dndOut ??= carry(_dndPayload!)) is not { } data || !_windowHost.StartSystemDrag(data))
        {
            return false;
        }

        AbandonPress(p, at, Modifiers.None);
        return true;
    }

    bool DndReleased(in MouseUpEvent u)
    {
        if (!_dndActive)
        {
            return false;
        }
        var target = DropTargetAt(u.Position);
        var payload = _dndPayload!;
        int type = _dndType;
        EndDnd();
        if (target.IsAlive && _store.DropTargetOf(target.Id)?.Find(type, payload) is { } drop)
        {
            _handlerNode = target;
            drop(payload, u.Position);
        }
        return true;
    }

    /// <summary>Drop a file from the system on the innermost node under it that takes files.</summary>
    bool OnFileDrop(in FileDropEvent f) => SystemDrop(f.Position, TypeKey<DroppedFile>.Id, new DroppedFile(f.Path));

    /// <summary>Drop text from another app on the innermost node under it that takes text.</summary>
    bool OnTextDrop(in TextDropEvent t) => SystemDrop(t.Position, TypeKey<DroppedText>.Id, new DroppedText(t.Text));

    bool SystemDrop(Point at, int type, object payload)
    {
        _mouse = at;
        HitTestPastBars(at, _path);
        for (int i = _path.Count - 1; i >= 0; i--)
        {
            var n = At(_path, i);
            if (!n.IsAlive || _store.IsDisabled(n.Id) || _store.DropTargetOf(n.Id)?.Find(type, payload) is not { } drop)
            {
                continue;
            }

            _handlerNode = n;
            drop(payload, at);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Something from another app is held over the window, or has gone: the innermost node that takes files or text
    /// is in DragOver while it is over it.
    /// </summary>
    bool OnDropHover(in DropHoverEvent h)
    {
        if (_dndActive)
        {
            return false;
        }

        if (h.Ended)
        {
            SetDropTarget(default);
            return false;
        }
        _mouse = h.Position;
        HitTestPastBars(h.Position, _path);
        Node target = default;
        for (int i = _path.Count - 1; i >= 0 && !target.IsAlive; i--)
        {
            var n = At(_path, i);
            if (n.IsAlive && !_store.IsDisabled(n.Id) && _store.DropTargetOf(n.Id) is { TakesSystemDrops: true })
            {
                target = n;
            }
        }
        SetDropTarget(target);
        return target.IsAlive;
    }

    /// <summary>Ends a drag without dropping.</summary>
    /// <remarks>Escape and the window losing focus cancel a drag this way.</remarks>
    public void CancelDrag()
    {
        if (_dndActive)
        {
            EndDnd();
        }

        _dndSource = default;
    }

    void StartDnd(Node from, Point pressed)
    {
        var source = _store.DragSourceOf(from.Id)!;
        _dndSource = from;
        _dndGrab = from.ToLocal(pressed);
        _dndAt = pressed;
        _dndOutTried = false;
        _handlerNode = from;
        try { _store.Graph.RunAs(source.Home, static a => a.Window.PickUp(a.Source), (Window: this, Source: source)); }
        finally
        {
            if (!_dndActive)
            {
                _dndSource = default;
                _dndPayload = null;
            }
        }

        UpdateCursor();
    }

    /// <summary>
    /// Make what a drag carries and shows. The drag is on only once both are made: if either throws, closes the window or cancels
    /// the drag, there is none.
    /// </summary>
    void PickUp(DragSource source)
    {
        object payload = source.Payload();
        if (_dndSource == default)
        {
            return;
        }

        (_dndPayload, _dndType) = (payload, source.Type);
        if (source.Preview != null)
        {
            var owner = source.Home.Id == 0 ? _store.Graph.CreateRoot() : _store.Graph.CreateBranch();
            var made = _store.Build(owner, (source, payload), static s =>
            {
                var preview = s.source.Preview!(s.Item2);
                preview.Store.StartTextColor(preview);
                preview.Store.StartCurve(preview);
                return preview;
            });
            if (_dndSource == default)
            {
                var thrown = default(Thrown);
                _store.Discard(owner, made, ref thrown);
                thrown.Throw();
                return;
            }

            (_dndOwner, _dndPreview) = (owner, made);
            _store.Share(made);
        }

        _dndActive = true;
    }

    void EndDnd()
    {
        var thrown = default(Thrown);
        EndDnd(ref thrown);
        thrown.Throw();
    }

    void EndDnd(ref Thrown thrown)
    {
        SetDropTarget(default);
        if (_dndPreview.IsAlive)
        {
            _dndOwner.DisposeInto(ref thrown);
            _store.FreeSubtree(_dndPreview.Id);
            _repaint = true;
        }
        _dndPreview = default;
        _dndActive = false;
        _dndSource = default;
        _dndPayload = null;
        _dndOut = null;
        UpdateCursor();
    }

    Node DropTargetAt(Point p)
    {
        HitTestPastBars(p, _path);
        for (int i = _path.Count - 1; i >= 0; i--)
        {
            var n = At(_path, i);
            if (n.IsAlive && !_store.IsDisabled(n.Id) && _store.DropTargetOf(n.Id)?.Find(_dndType, _dndPayload!) != null)
            {
                return n;
            }
        }
        return default;
    }

    void SetDropTarget(Node target)
    {
        if (target == _dndTarget)
        {
            return;
        }

        if (_dndTarget.IsAlive)
        {
            _store.SetState(_dndTarget.Id, NodeStates.DragOver, false);
        }

        _dndTarget = target;
        if (target.IsAlive)
        {
            _store.SetState(target.Id, NodeStates.DragOver, true);
        }
    }

    /// <summary>Lay the drag preview out at its own size, once, before painting it.</summary>
    void LayoutPreview(Size vp)
    {
        if (_dndPreview.IsAlive && !_store.Tree.IsLayoutValid(_dndPreview.Id))
        {
            FlexLayout.ComputeContent(_store.Tree, _dndPreview.Id, vp);
        }
    }

    /// <summary>Draw the drag preview under the pointer, where it was grabbed, above everything; it is never hit.</summary>
    void PaintPreview(Bounds window, float scale)
    {
        if (!_dndPreview.IsAlive)
        {
            return;
        }

        var origin = new Point(_dndAt.X - _dndGrab.X, _dndAt.Y - _dndGrab.Y);
        _noHits = true;
        _scene.PushLayer(Matrix3x2.Identity, DragPreviewOpacity);
        PaintNode(_dndPreview.Id, origin, window, UiStore.RootTextStyle, scale);
        _scene.PopLayer();
        _noHits = false;
    }
}
