using System.Numerics;

namespace Iodine.CSUI;

/// <summary>A file dropped on a window from the system: delivered to <see cref="NodeExtensions.OnDrop{T}"/> handlers for this type.</summary>
public sealed record DroppedFile(string Path);

/// <summary>Text dropped on a window from another app: delivered to <see cref="NodeExtensions.OnDrop{T}"/> handlers for this type.</summary>
public sealed record DroppedText(string Text);

/// <summary>What a draggable node hands over, and how it shows while dragged.</summary>
internal sealed class DragSource(int type, Func<object> payload, Func<object, Node>? preview)
{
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
    /// <summary>
    /// Let the node be dragged: a press on it that moves a few pixels picks up <paramref name="payload"/>, and
    /// letting go over a node that takes its type (<see cref="OnDrop{T}"/>) drops it there. While dragged,
    /// <paramref name="preview"/>, if given, is built and drawn under the pointer, above everything; Escape cancels.
    /// </summary>
    public static Node Draggable<T>(this Node node, Func<T> payload, Func<T, Node>? preview = null) where T : class
    {
        node.Store.SetDragSource(node, new DragSource(TypeKey<T>.Id, payload, preview == null ? null : o => preview((T)o)));
        return node;
    }

    /// <summary>
    /// Let a drag from this <see cref="Draggable{T}"/> node leave the app: when the pointer, still held, leaves the
    /// window, the drag passes to the OS carrying what <paramref name="data"/> gives for the payload (files or text),
    /// and any app that takes it can be dropped on, the Finder or Explorer included. Inside the window it is the
    /// app's own drag as before. Where the OS can't take it over (Linux, for now), or <paramref name="data"/> gives
    /// null, it stays the app's own.
    /// </summary>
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
    /// Take drops of <typeparamref name="T"/>: dragged from a <see cref="Draggable{T}"/> node, or, for
    /// <see cref="DroppedFile"/> and <see cref="DroppedText"/>, files and text dragged from other apps.
    /// <paramref name="drop"/> gets the payload and where it was let go (in window coordinates). With
    /// <paramref name="accept"/>, only payloads it accepts. While a payload it takes is over it, the node is in
    /// <see cref="NodeStates.DragOver"/>. A drag from another app says what it holds only as it is dropped, so while
    /// it is held over the window the innermost node that takes files or text is in DragOver, whatever
    /// <paramref name="accept"/> would say.
    /// </summary>
    public static Node OnDrop<T>(this Node node, Action<T, Point> drop, Func<T, bool>? accept = null) where T : class
    {
        node.Store.DropTargetRef(node).Handlers.Add((TypeKey<T>.Id, accept == null ? null : o => accept((T)o), (o, p) => drop((T)o, p)));
        return node;
    }
}

public sealed partial class SignalWindow
{
    /// <summary>The opacity of a drag preview.</summary>
    public static float DragPreviewOpacity { get; set; } = 0.85f;

    Node _dndSource, _dndTarget, _dndPreview;
    Point _dndStart, _dndGrab;
    bool _dndActive, _noHits, _dndOutTried;
    object? _dndPayload;
    int _dndType;
    Owner _dndOwner;

    /// <summary>Whether a drag is under way.</summary>
    public bool IsDragging => _dndActive;

    /// <summary>What is being dragged, if anything.</summary>
    public object? DragPayload => _dndPayload;

    /// <summary>The node a drop would go to now, if any.</summary>
    public Node DropTarget => _dndTarget.IsAlive ? _dndTarget : default;

    /// <summary>A press may begin a drag: note the innermost draggable node pressed.</summary>
    bool DndMouseDown(in MouseDownEvent d)
    {
        _dndSource = default;
        if (d.Button != MouseButton.Left)
        {
            return false;
        }

        for (int i = _path.Count - 1; i >= 0; i--)
        {
            var n = At(_path, i);
            if (!n.IsAlive || (_store.Ui[n.Id].Flags & UiFlags.Draggable) == 0 || _store.IsDisabled(n.Id))
            {
                continue;
            }

            _dndSource = n;
            _dndStart = d.Position;
            var at = n.WindowPosition;
            _dndGrab = new Point(d.Position.X - at.X, d.Position.Y - at.Y);
            return true;
        }
        return false;
    }

    bool DndMouseMove(in MouseMoveEvent m)
    {
        if (!_dndActive)
        {
            if (!_dndSource.IsAlive)
            {
                return false;
            }

            if (MathF.Abs(m.Position.X - _dndStart.X) + MathF.Abs(m.Position.Y - _dndStart.Y) < DragSlop)
            {
                return false;
            }

            StartDnd();
        }
        if (LeavingApp(m.Position))
        {
            return true;
        }

        SetDropTarget(DropTargetAt(m.Position));
        if (_dndPreview.IsAlive)
        {
            _repaint = true;   // the preview follows the pointer
        }

        return true;
    }

    /// <summary>
    /// The pointer left the window with a drag that can leave the app: hand it to the OS, ending the app's own drag
    /// and the press it began with. Tried once each time the pointer leaves.
    /// </summary>
    bool LeavingApp(Point p)
    {
        var vp = _host.LogicalSize;
        bool outside = p.X < 0 || p.Y < 0 || p.X >= vp.Width || p.Y >= vp.Height;
        if (!outside) { _dndOutTried = false; return false; }
        if (_dndOutTried || _windowHost == null || _store.DragSourceOf(_dndSource.Id)?.Out is not { } carry)
        {
            return false;
        }

        _dndOutTried = true;
        if (carry(_dndPayload!) is not { } data || !_windowHost.StartSystemDrag(data))
        {
            return false;
        }

        EndDnd();
        ClearPressed();
        _downPath.Clear();
        return true;
    }

    bool DndMouseUp(in MouseUpEvent u)
    {
        if (!_dndActive)
        {
            _dndSource = default;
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
        HitTest(at, _path);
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
            return false;   // our own drag has the pointer
        }

        if (h.Ended)
        {
            SetDropTarget(default);
            return false;
        }
        _mouse = h.Position;
        HitTest(h.Position, _path);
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

    /// <summary>End a drag without dropping (Escape, or the window losing focus).</summary>
    public void CancelDrag()
    {
        if (_dndActive)
        {
            EndDnd();
        }

        _dndSource = default;
    }

    void StartDnd()
    {
        var source = _store.DragSourceOf(_dndSource.Id)!;
        _dndActive = true;
        _dndOutTried = false;
        _downPath.Clear();      // a drag is not a click on what it began over
        _capture = default;
        _dragNode = default;    // nor a drag-scroll of the list it began in
        _handlerNode = _dndSource;
        _dndPayload = source.Payload();
        _dndType = source.Type;
        if (source.Preview != null)
        {
            _dndOwner = Reactive.CreateOwner();
            _dndPreview = Reactive.RunWithOwner(_dndOwner, (source, _dndPayload), static s => s.source.Preview!(s.Item2));
            _store.Share(_dndPreview);
        }
        UpdateCursor();
    }

    void EndDnd()
    {
        SetDropTarget(default);
        if (_dndPreview.IsAlive)
        {
            _dndOwner.Dispose();
            _store.FreeSubtree(_dndPreview.Id);
            _repaint = true;
        }
        _dndPreview = default;
        _dndActive = false;
        _dndSource = default;
        _dndPayload = null;
        UpdateCursor();
    }

    Node DropTargetAt(Point p)
    {
        HitTest(p, _path);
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

        var origin = new Point(_mouse.X - _dndGrab.X, _mouse.Y - _dndGrab.Y);
        _noHits = true;
        _scene.PushLayer(Matrix3x2.Identity, DragPreviewOpacity);
        PaintNode(_dndPreview.Id, origin, window, TextStyle.Default, scale);
        _scene.PopLayer();
        _noHits = false;
    }
}
