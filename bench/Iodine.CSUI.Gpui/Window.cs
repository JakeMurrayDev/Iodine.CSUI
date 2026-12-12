namespace Iodine.CSUI.Gpui;

/// <summary>A clickable/hoverable region registered during prepaint (logical px, already clipped).</summary>
public sealed class Hitbox
{
    public Bounds Bounds;
    public bool IsHovered;
}

/// <summary>Bookkeeping for one rendered view, kept per frame so cached views can be replayed.</summary>
internal struct ViewRecord
{
    public EntityId View;
    public EntityId Parent;          // default = root (no parent)
    public HashSet<EntityId>? Accessed;
    public bool Cached;
    public Bounds Bounds, Mask;
    public TextStyle TextStyle;
    public int RecordStart, RecordEnd, HitboxStart, HitboxEnd, ListenerStart, ListenerEnd, OpsStart, OpsEnd;
}

/// <summary>
/// A window renders its root view into a <see cref="Scene"/> whenever something it depends on was
/// notified. Each frame runs GPUI's phases: render views to elements + request layout, compute
/// layout, prepaint (bounds, hitboxes), paint (primitives + this frame's event listeners).
/// Views wrapped with <c>Cached(...)</c> are only re-rendered if they (or an entity they read) were
/// notified, or their bounds changed; otherwise their previous prepaint/paint output is replayed.
/// </summary>
public sealed class Window
{
    readonly App _app;
    readonly IRenderHost _host;
    readonly AnyView _root;

    sealed class Frame
    {
        public readonly List<Hitbox> Hitboxes = new();
        public readonly List<Action<InputEvent, Window, App>> Listeners = new();
        public readonly List<ViewRecord> Records = new();
        public readonly Dictionary<EntityId, int> CachedViews = new();   // view → record index
        public readonly Dictionary<EntityId, EntityId> ViewParents = new();
        public readonly HashSet<EntityId> RenderedViews = new();
        public readonly Dictionary<EntityId, List<EntityId>> Dependents = new(); // entity → views that read it

        public void Clear()
        {
            Hitboxes.Clear(); Listeners.Clear(); Records.Clear(); CachedViews.Clear();
            ViewParents.Clear(); RenderedViews.Clear(); Dependents.Clear();
        }
    }

    Frame _rendered = new(), _next = new();
    Scene _renderedScene = new(), _nextScene = new();
    readonly LayoutTree _layout = new();
    readonly List<IMeasurable> _leaves = new();
    HashSet<EntityId> _dirtyViews = new(), _drawDirtyViews = new();
    bool _dirty = true;
    readonly HashSet<EntityId> _trackerScratch = new();
    readonly Stack<EntityId> _viewStack = new();
    double _subLayoutMs, _subRenderMs;
    bool _propagationStopped;

    internal bool Refreshing;
    Size _lastViewport;
    float _lastScale;
    public TextStyle TextStyle { get; internal set; } = TextStyle.Default;
    /// <summary>Current clip in device pixels.</summary>
    public Bounds ContentMask { get; internal set; }
    public Point MousePosition { get; private set; } = new(-1, -1);
    public Point MouseDownPosition { get; private set; } = new(-1, -1);
    public float ScaleFactor => _host.ScaleFactor;
    public Size Viewport => _host.LogicalSize;
    public TextSystem Text => _app.Text;
    public App App => _app;
    public FrameStats LastStats { get; private set; }
    public bool IsDirty => _dirty;
    public Scene Scene => _renderedScene;
    internal Scene NextScene => _nextScene;
    internal Scene PreviousScene => _renderedScene;
    internal LayoutTree Layout => _layout;

    /// <summary>Register a leaf for this frame's layout; returns the payload to store on its node.</summary>
    internal int AddLeaf(IMeasurable leaf)
    {
        _leaves.Add(leaf);
        return _leaves.Count - 1;
    }

    sealed class LeafMeasure(List<IMeasurable> leaves) : ILeafMeasure
    {
        public Size Measure(LayoutTree tree, int node, int payload, float availableWidth) => leaves[payload].Measure(availableWidth);
    }
    internal EntityId CurrentView => _viewStack.Count > 0 ? _viewStack.Peek() : default;

    internal Window(App app, IRenderHost host, AnyView root)
    {
        _app = app;
        _host = host;
        _root = root;
        _layout.Measurer = new LeafMeasure(_leaves);
    }

    // ------------------------------------------------------------ invalidation

    internal void OnEntityNotified(EntityId id)
    {
        if (_rendered.RenderedViews.Contains(id))
        {
            MarkViewDirty(id);
        }

        if (_rendered.Dependents.TryGetValue(id, out var views))
        {
            foreach (var v in views)
            {
                MarkViewDirty(v);
            }
        }
    }

    /// <summary>Mark a view and all of its ancestors dirty (their cached output contains it).</summary>
    internal void MarkViewDirty(EntityId view)
    {
        _dirty = true;
        while (_dirtyViews.Add(view))
        {
            if (!_rendered.ViewParents.TryGetValue(view, out view))
            {
                break;
            }
        }
    }

    internal void ForgetView(EntityId id) { /* records are rebuilt every frame; nothing to do */ }

    /// <summary>Redraw everything next frame, bypassing view caches.</summary>
    public void Refresh()
    {
        _dirty = true;
        Refreshing = true;
    }

    // ------------------------------------------------------------ frame

    /// <summary>Produce and present a new frame if anything changed. Returns false when clean.</summary>
    public bool Draw()
    {
        // A resize or a move to a display with a different scale invalidates every cached view's
        // bounds, so treat it like GPUI does: redraw the whole window.
        if (_host.LogicalSize != _lastViewport || _host.ScaleFactor != _lastScale)
        {
            _lastViewport = _host.LogicalSize;
            _lastScale = _host.ScaleFactor;
            Refresh();
        }
        if (!_dirty)
        {
            return false;
        }

        (_drawDirtyViews, _dirtyViews) = (_dirtyViews, _drawDirtyViews);
        _dirtyViews.Clear();
        _dirty = false;

        var stats = new FrameStats();
        long t0 = Clock.Now;
        _next.Clear();
        _layout.Clear();
        _leaves.Clear();
        _subLayoutMs = 0;
        _subRenderMs = 0;
        var vp = _host.LogicalSize;
        float scale = _host.ScaleFactor;
        _nextScene.Begin(vp * scale);
        TextStyle = TextStyle.Default;
        ContentMask = new Bounds(0, 0, vp.Width * scale, vp.Height * scale);

        var root = new ViewElement(_root, cached: false, default);
        var rootNode = root.RequestLayout(this);
        long t1 = Clock.Now;
        FlexLayout.Compute(_layout, rootNode, vp);
        long t2 = Clock.Now;
        root.Prepaint(this, Point.Zero);
        HitTest(_next.Hitboxes);
        root.Paint(this);
        _nextScene.Finish();
        FinishFrameRecords(_next);
        long t3 = Clock.Now;

        // Cached views render lazily during prepaint; attribute that time to render/layout, not paint.
        stats.RenderMs = Clock.Between(t0, t1) + _subRenderMs;
        stats.LayoutMs = Clock.Between(t1, t2) + _subLayoutMs;
        stats.PaintMs = Clock.Between(t2, t3) - _subLayoutMs - _subRenderMs;

        (_rendered, _next) = (_next, _rendered);
        (_renderedScene, _nextScene) = (_nextScene, _renderedScene);
        Refreshing = false;
        _drawDirtyViews.Clear();
        _app.Text.EndFrame();

        var gpu = _host.Present(_renderedScene);
        stats.GpuEncodeMs = gpu.EncodeMs;
        stats.GpuWaitMs = gpu.GpuWaitMs;
        stats.DrawCalls = gpu.DrawCalls;
        stats.UploadedBytes = gpu.UploadedBytes;
        stats.Quads = _renderedScene.QuadCount;
        stats.Sprites = _renderedScene.SpriteCount;
        stats.Shadows = _renderedScene.ShadowCount;
        LastStats = stats;
        return true;
    }

    void FinishFrameRecords(Frame f)
    {
        var recs = f.Records;
        for (int i = 0; i < recs.Count; i++)
        {
            var r = recs[i];
            if (r.View == default)
            {
                continue;
            }

            f.RenderedViews.Add(r.View);
            if (r.Parent != default)
            {
                f.ViewParents[r.View] = r.Parent;
            }

            if (r.Cached)
            {
                f.CachedViews[r.View] = i;
            }

            if (r.Accessed != null)
            {
                foreach (var e in r.Accessed)
                {
                    if (!f.Dependents.TryGetValue(e, out var list))
                    {
                        f.Dependents[e] = list = new List<EntityId>(1);
                    }

                    list.Add(r.View);
                }
            }
        }
    }

    internal void AddLayoutTime(double ms) => _subLayoutMs += ms;
    internal void AddRenderTime(double ms) => _subRenderMs += ms;

    // ------------------------------------------------------------ views

    internal int BeginViewRecord(EntityId view, bool cached)
    {
        var parent = CurrentView;
        _next.Records.Add(new ViewRecord { View = view, Parent = parent, Cached = cached, RecordStart = _next.Records.Count });
        return _next.Records.Count - 1;
    }

    internal ref ViewRecord Record(int index) => ref System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_next.Records)[index];

    internal int RecordCount => _next.Records.Count;
    internal int HitboxCount => _next.Hitboxes.Count;
    internal int ListenerCount => _next.Listeners.Count;

    /// <summary>Render a view's element tree, tracking which entities it read.</summary>
    internal Element RenderView(AnyView view, int recordIndex)
    {
        _trackerScratch.Clear();
        var prev = _app.SwapAccessTracker(_trackerScratch);
        Element el;
        try { el = view.Render(this, _app); }
        finally { _app.SwapAccessTracker(prev); }
        if (_trackerScratch.Count > 0)
        {
            _trackerScratch.Remove(view.Id);
            if (_trackerScratch.Count > 0)
            {
                Record(recordIndex).Accessed = new HashSet<EntityId>(_trackerScratch);
            }
        }
        return el;
    }

    internal void PushView(EntityId id) => _viewStack.Push(id);
    internal void PopView() => _viewStack.Pop();

    /// <summary>Can a cached view reuse last frame's output at these bounds?</summary>
    internal bool TryReuse(EntityId view, in Bounds bounds, out int recordIndex)
    {
        recordIndex = -1;
        if (Refreshing || _drawDirtyViews.Contains(view))
        {
            return false;
        }

        if (!_rendered.CachedViews.TryGetValue(view, out recordIndex))
        {
            return false;
        }

        var r = _rendered.Records[recordIndex];
        return r.Bounds == bounds && r.Mask == ContentMask && r.TextStyle == TextStyle;
    }

    /// <summary>Copy a cached view's records and hitboxes from the last frame (prepaint reuse).</summary>
    internal (int recStart, int recEnd) ReusePrepaint(int oldIndex)
    {
        var old = _rendered.Records[oldIndex];
        int recDelta = _next.Records.Count - old.RecordStart;
        int hitDelta = _next.Hitboxes.Count - old.HitboxStart;
        for (int i = old.HitboxStart; i < old.HitboxEnd; i++)
        {
            _next.Hitboxes.Add(_rendered.Hitboxes[i]);
        }

        int start = _next.Records.Count;
        for (int i = old.RecordStart; i < old.RecordEnd; i++)
        {
            var r = _rendered.Records[i];
            r.RecordStart += recDelta; r.RecordEnd += recDelta;
            r.HitboxStart += hitDelta; r.HitboxEnd += hitDelta;
            if (i == old.RecordStart)
            {
                r.Parent = CurrentView;
            }

            _next.Records.Add(r);
        }
        return (start, _next.Records.Count);
    }

    /// <summary>Replay a cached view's primitives and listeners from the last frame (paint reuse).</summary>
    internal void ReusePaint(int oldIndex, int newStart, int newEnd)
    {
        var old = _rendered.Records[oldIndex];
        int lisDelta = _next.Listeners.Count - old.ListenerStart;
        int opsDelta = _nextScene.OpCount - old.OpsStart;
        for (int i = old.ListenerStart; i < old.ListenerEnd; i++)
        {
            _next.Listeners.Add(_rendered.Listeners[i]);
        }

        _nextScene.Replay(_renderedScene, old.OpsStart, old.OpsEnd);
        var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_next.Records);
        for (int i = newStart; i < newEnd; i++)
        {
            ref var r = ref span[i];
            r.ListenerStart += lisDelta; r.ListenerEnd += lisDelta;
            r.OpsStart += opsDelta; r.OpsEnd += opsDelta;
        }
    }

    // ------------------------------------------------------------ hitboxes & listeners

    internal Hitbox InsertHitbox(in Bounds logical)
    {
        var maskLogical = ContentMask.Scale(1f / ScaleFactor);
        var hb = new Hitbox { Bounds = logical.Intersect(maskLogical) };
        _next.Hitboxes.Add(hb);
        return hb;
    }

    /// <summary>Register a listener for this frame (GPUI's <c>window.on_mouse_event</c>).</summary>
    public void OnMouseEvent(Action<InputEvent, Window, App> listener) => _next.Listeners.Add(listener);

    public void StopPropagation() => _propagationStopped = true;

    internal void NotifyView(EntityId view)
    {
        if (view == default)
        {
            view = _root.Id;
        }

        MarkViewDirty(view);
    }

    void HitTest(List<Hitbox> hitboxes)
    {
        var p = MousePosition;
        foreach (var hb in hitboxes)
        {
            hb.IsHovered = hb.Bounds.Contains(p);
        }
    }

    /// <summary>Deliver an input event to the listeners painted in the last frame (topmost first).</summary>
    public void Dispatch(InputEvent e)
    {
        if (e.IsPointer)
        {
            MousePosition = e.Position;
        }

        if (e.Kind == InputKind.MouseDown)
        {
            MouseDownPosition = e.Position;
        }

        HitTest(_rendered.Hitboxes);
        _propagationStopped = false;
        _app.Update(app =>
        {
            var listeners = _rendered.Listeners;
            for (int i = listeners.Count - 1; i >= 0 && !_propagationStopped; i--)
            {
                listeners[i](e, this, app);
            }
        });
    }
}
