using System.Numerics;
using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>
/// Represents a window that hosts a retained node tree, built once by a component function and patched in place as
/// signals change.
/// </summary>
/// <remarks>
/// <para>A frame happens only when an effect marked something stale. Layout runs incrementally, clean subtrees hitting
/// their layout cache, and only when something changed size, position, text or visibility. A repaint walks the tree
/// into a fresh scene, skipping subtrees whose ink misses the clip. When only box colours changed (a bound background,
/// a border colour, hover), the window keeps last frame's scene and restyles those quads in place: no walk, no
/// ordering, no sort, and the GPU receives just the edited quads.</para>
/// <para>Scroll views draw overlay scrollbars that show while a view scrolls and fade after, and can be dragged and
/// clicked; a mouse wheel's notches ease into a glide; content that drags to scroll can be pressed and flung; and a
/// node can be scrolled into view.</para>
/// <para>On a window on the platform, the accessibility tree is handed to the OS through an AccessKit adapter. Nothing
/// happens until an assistive technology connects; then the whole tree goes across once, and after each frame only the
/// nodes that changed, with the focus. Requests from the screen reader come back as <see cref="AccessAction"/>s, on the
/// UI thread.</para>
/// </remarks>
public sealed partial class SignalWindow : IDisposable
{
    static int s_nextStamp;

    readonly IRenderHost _host;
    readonly IWindowHost? _windowHost;
    CursorStyle _cursor;
    bool _textInputSynced;
    int _textInputVersion;
    TextInputKind _textInputKind;
    int _textInputTarget;
    Bounds _imeArea;
    float _imeCursor;

    readonly Dispatcher _dispatcher = Dispatcher.Current;

    int _caretQuad = -1;
    Rgba _caretColor;
    bool _caretShown;
    Node _caretEditor;
    Point _caretText;
    float _caretScrollX, _caretScrollY, _caretVisibleWidth, _caretVisibleHeight, _caretFieldX, _caretFieldWidth;
    long _blinkFrom;
    long _blinkAt;
    TimerHandle _blinkTimer;
    static readonly Action s_wake = static () => { };

    readonly List<int> _animated = new();
    long _animationDue = long.MaxValue, _animationAt;
    TimerHandle _animationTimer;
    readonly UiStore _store;
    readonly Func<Node> _app;
    Owner _owner;
    Node _root;
    readonly Scene _scene = new();
    Size _lastViewport;
    float _lastScale;
    int _stamp;
    bool _repaint = true;
    bool _disposed;
    bool _answersHitTest;
    readonly List<(int Id, int Gen)> _path = new();
    readonly List<(int Id, int Gen)> _downPath = new();
    int _downClicks;
    MouseButton _downButton = NoButton;
    const MouseButton NoButton = (MouseButton)byte.MaxValue;
    Node _focused;
    Node _capture;

    Hitbox[] _hits = new Hitbox[64];
    int _hitCount;

    struct Hitbox
    {
        public int Id, Gen;
        public Bounds Bounds;
        public Bounds Mask;
        public Matrix3x2 Inverse;
        public bool Transformed;
        public int Layer;
        public uint Clip;
    }

    readonly List<(int Id, Point Origin, TextStyle Style, int Priority, bool NoHits)> _deferred = new();
    int _overlayNow;
    readonly Canvas _canvas = new();
    List<(int Id, int Gen)> _hovered = new(), _hoveredSpare = new(), _paintHovered = new();
    Point _mouse = new(-1, -1);
    Point _hoverMouse = new(-1, -1);

    /// <summary>Gets the text system the window shapes and draws text with.</summary>
    /// <value>The host's text system.</value>
    public TextSystem Text => _host.Text;

    /// <summary>Gets the times and counts of the last frame.</summary>
    /// <value>The last frame's statistics.</value>
    public FrameStats LastStats { get; private set; }

    /// <summary>Gets the scene the window last painted.</summary>
    /// <value>The kept scene, which restyles edit in place.</value>
    internal Scene Scene => _scene;

    /// <summary>Gets the root of the window's tree.</summary>
    /// <value>The node the component function built.</value>
    public Node Root => _root;

    /// <summary>Gets the node with focus.</summary>
    /// <value>The focused node, or <see langword="default"/> when none has focus.</value>
    public Node Focused => _focused.IsAlive ? _focused : default;

    NativeMenuBar? _menuBar;

    /// <summary>Gets or sets the menus of this window.</summary>
    /// <value>The menu bar, or <see langword="null"/> for none.</value>
    /// <remarks>
    /// The bar shows across the top of the screen on macOS while the window is active (or until another window with
    /// menus is), and at the top of the window on Windows. Items act on this window. On Linux, and on hosts that are
    /// not an OS window, the bar is kept but not shown.
    /// </remarks>
    public NativeMenuBar? MenuBar
    {
        get => _menuBar;
        set
        {
            if (ReferenceEquals(value, _menuBar))
            {
                return;
            }

            _menuBar = value;
            NativeMenus.Set(this, value);
        }
    }

    /// <summary>
    /// Gets a value indicating whether the OS window is the active one, as last told by a
    /// <see cref="WindowFocusEvent"/>.
    /// </summary>
    /// <value><see langword="true"/> if the window is active; otherwise, <see langword="false"/>.</value>
    public bool IsWindowFocused { get; private set; } = true;

    /// <summary>Gets or sets where cut, copy and paste go.</summary>
    /// <value>The host's clipboard if it has one, else one of the window's own.</value>
    public IClipboard Clipboard { get; set; }

    /// <summary>Gets or sets how long a text caret shows, then hides.</summary>
    /// <value>The blink's half period; 530 milliseconds by default. Zero keeps the caret solid.</value>
    /// <remarks>
    /// The caret shows solid again after any key, click or edit. A blink restyles one quad, and the GPU receives just
    /// that quad.
    /// </remarks>
    public TimeSpan CaretBlinkInterval { get; set; } = TimeSpan.FromMilliseconds(530);

    bool NeedsLayout => !_store.Tree.IsLayoutValid(_root.Id);
    bool NeedsRepaint => _repaint || (_store.Ui[_root.Id].Flags & UiFlags.PaintDirty) != 0;

    /// <summary>Gets a value indicating whether <see cref="Draw"/> has anything to do.</summary>
    /// <value><see langword="true"/> if something changed, the caret blinks, or something animates; otherwise,
    /// <see langword="false"/>.</value>
    public bool IsDirty => !_disposed && (Changed || Animator.Current.HasActive);

    bool CaretMovedHere => _store.MovedCaret.IsAlive && Contains(_store.MovedCaret.Id);

    bool Changed => CaretMovedHere || NeedsLayout || NeedsRepaint || _host.LogicalSize != _lastViewport || _host.ScaleFactor != _lastScale || _store.HasRestyles(_root.Id) || BlinkDue || BarsDue || AtlasStale || _store.StatesQueued || _hoverStale || AnimationDue || _scrollRequests.Count > 0;

    int _atlasGeneration = -1;
    bool AtlasStale => _host.Text.AtlasGeneration != _atlasGeneration;

    bool BlinkDue => _caretQuad >= 0 && CaretShows(_dispatcher.Now) != _caretShown;

    bool AnimationDue => _animationDue != long.MaxValue && _dispatcher.Now >= _animationDue;

    /// <summary>Whether the caret is in a showing half of its blink at <paramref name="now"/>.</summary>
    bool CaretShows(long now)
    {
        long period = BlinkTicks;
        return period <= 0 || (now - _blinkFrom) / period % 2 == 0;
    }

    long BlinkTicks => (long)(CaretBlinkInterval.TotalSeconds * System.Diagnostics.Stopwatch.Frequency);

    /// <summary>The caret shows solid from now: something just happened in the focused editor.</summary>
    void ResetBlink() => _blinkFrom = _dispatcher.Now;

    SignalWindow(IRenderHost host, Func<Node> app)
    {
        _blinkFrom = _dispatcher.Now;
        _host = host;
        _windowHost = host as IWindowHost;
        _store = UiStore.Current;
        _app = app;
        if (host is PlatformWindow)
        {
            Themes.FollowSystem();
        }

        Clipboard = host as IClipboard ?? new LocalClipboard();
        Build();
        if (host is PlatformWindow { Accessibility: { } access })
        {
            AttachAccessibility(access);
        }
    }

    /// <summary>
    /// Run the root function under a new owner and make what it returns this window's tree. A root function that throws
    /// leaves nothing behind: what it made is disposed and freed, and the error goes on.
    /// </summary>
    void Build()
    {
        var owner = Reactive.CreateOwner();
        Install(owner, _store.Build(owner, _app, static app => app()));
    }

    /// <summary>Show a failed rebuild's error in the window, so the window stays whole until the next rebuild.</summary>
    void BuildFailed(Exception error)
    {
        var owner = Reactive.CreateOwner();
        Install(owner, _store.Build(owner, error, static e => UI.Div().SizeFull().P(16).Bg(new Rgba(0.35f, 0.05f, 0.05f, 1))
            .Child(UI.Text("The window's root function threw while hot reload rebuilt it:\n" + e.Message)
                .TextColor(Rgba.White))));
    }

    void Install(Owner owner, Node root)
    {
        _owner = owner;
        _store.Share(root);
        _root = root;
        _store.Tree.MarkDirty(root.Id);
        _store.AddWindow(root.Id, this);
        var pending = _store.PendingFocus;
        if (pending.IsAlive && Contains(pending.Id))
        {
            _store.PendingFocus = default;
            SetFocus(pending);
        }
    }

    /// <summary>
    /// Build the tree again from the root function, as hot reload does once new code is in: everything the old tree
    /// made is disposed, as on closing, and the new tree is laid out and painted afresh. State the app keeps outside
    /// the root function (signals in its model, the window's keymap) carries over; focus, hover, scroll offsets and
    /// anything made inside start again. A screen reader is sent the whole new tree.
    /// </summary>
    internal void Rebuild()
    {
        if (_disposed)
        {
            return;
        }

        Exception? error = null;
        try { _owner.Dispose(); }
        catch (Exception e) { error = e; }
        _store.RemoveWindow(_root.Id);
        _focused = _capture = default;
        _withinCount = 0;
        _leaving = 0;
        _motion.StopAll();
        _store.ClearRestyles(_root.Id);
        if (_root.IsAlive)
        {
            _store.FreeSubtree(_root.Id);
        }

        _path.Clear();
        _downPath.Clear();
        _hovered.Clear();
        _scrollRequests.Clear();
        _inspected = default;
        _picking = _inspecting;
        try { Build(); }
        catch (Exception e)
        {
            error = error == null ? e : new AggregateException(error, e);
            BuildFailed(error);
        }

        _hoverStale = true;
        _repaint = true;
        _lastViewport = default;
        if (_access != null)
        {
            _access = null;
        }

        if (_accessBridge != null)
        {
            _accessBridge.SendAll();
            _accessDirty = true;
        }
        _windowHost?.RequestFrame();
        if (error != null)
        {
            _ = Diagnostics.Handled(error);
        }
    }

    bool Contains(int id)
    {
        var tree = _store.Tree;
        int n = id;
        for (int p = tree.Parent(n); p != 0; p = tree.Parent(p))
        {
            n = p;
        }

        return n == _root.Id;
    }

    /// <summary>
    /// Checks the framework's own bookkeeping, and throws naming the first thing found wrong: the reactive graph's links,
    /// free lists and ownership on this thread, the node tree's child lists, the rows virtual lists keep for reuse, and
    /// that focus is on nothing or on a live node in this window.
    /// </summary>
    /// <remarks>
    /// <para>Nothing an app does should make it throw: it finds defects in the framework. <c>TestWindow</c> calls it
    /// after each step, and a Debug build of the library after each frame.</para>
    /// <para>It reads every record, so it costs time in proportion to the thread's nodes. Call it after the window has
    /// drawn: focus leaves a node taken out of the window when the next frame starts.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Something is inconsistent.</exception>
    public void CheckInvariants()
    {
        _store.Graph.Validate();
        _store.Validate();
        var held = _focused;
        if (_disposed || held == default)
        {
            return;
        }

        if (!held.IsAlive)
        {
            throw new InvalidOperationException($"Iodine: focus is on node {held.Id}, which was freed.");
        }

        if (!_store.Tree.Reaches(held.Id, _root.Id))
        {
            throw new InvalidOperationException($"Iodine: focus is on node {held.Id}, which is not in its window.");
        }
    }

    /// <summary>Repaints the whole window on the next frame instead of restyling what changed.</summary>
    public void InvalidatePaint() => _repaint = true;

    /// <summary>Runs the component function once and mounts its tree in a new window.</summary>
    /// <param name="host">Where the window draws and gets its input: an OS window, or a host with no GPU for
    /// tests.</param>
    /// <param name="app">The component function that builds the tree.</param>
    /// <returns>The window.</returns>
    /// <remarks>
    /// Under hot reload, each window builds its tree again from this function once new code is in, so state the app
    /// keeps outside it keeps its values.
    /// </remarks>
    public static SignalWindow Mount(IRenderHost host, Func<Node> app) => new(host, app);

    [ThreadStatic] static long t_framesDrawn, t_framesRun;
    internal static long FramesDrawn => t_framesDrawn;
    internal static long FramesRun => t_framesRun;

    /// <summary>
    /// Brings the window up to date: runs animations, lays out and paints or restyles what changed, and presents.
    /// </summary>
    /// <returns><see langword="true"/> if anything was drawn; <see langword="false"/> if nothing had changed, or the
    /// window is disposed.</returns>
    /// <remarks>A screen reader, if one is reading the window, hears of what changed.</remarks>
    public bool Draw()
    {
        if (_disposed)
        {
            return false;
        }

        if (_store.HasWindowDrag && !_answersHitTest && _windowHost != null)
        {
            _answersHitTest = true;
            _windowHost.SetHitTest(RegionAt);
        }

        bool drew = DrawFrame();
        if (drew)
        {
            t_framesDrawn++;
        }

        t_framesRun++;
        if (_platformAccess != null && (drew || _accessDirty))
        {
            UpdatePlatformAccess();
        }

        if (drew && _devtools != null)
        {
            _devtools.TargetDrew();
        }

        if (ChecksEachDraw)
        {
            CheckInvariants();
        }

        return drew;
    }

    /// <summary>Whether every <see cref="Draw"/> ends with <see cref="CheckInvariants"/>: in Debug builds, and in the framework's own tests.</summary>
#if DEBUG
    internal static bool ChecksEachDraw { get; set; } = true;
#else
    internal static bool ChecksEachDraw { get; set; }
#endif

    /// <summary>Nodes whose states or base style changed get their style, so layout and paint see it.</summary>
    void ResolveQueued()
    {
        if (_store.StatesQueued)
        {
            _store.ResolveStates();
        }

        _store.FlushTextWrites();
        if (_store.TransitionsQueued && _store.StartTransitions(_dispatcher.Now))
        {
            _windowHost?.RequestFrame();
        }
    }

    bool DrawFrame()
    {
        IdleTrim.Touch();
        var animator = Animator.Current;
        if (animator.HasActive)
        {
            animator.Tick(_dispatcher.Now);
            if (animator.HasActive)
            {
                _windowHost?.RequestFrame();
            }
        }
        var vp = _host.LogicalSize;
        ResolveQueued();
        if (_store.TransitionsRunning > 0)
        {
            _store.TickTransitions(_dispatcher.Now);
        }

        if (!Changed && !_host.NeedsPresent)
        {
            return false;
        }

        var tree = _store.Tree;
        _store.Text = _host.Text;
        var stats = new FrameStats();
        float scale = _host.ScaleFactor;
        bool virtualLists = _store.VirtualLists.Count > 0;
        if (virtualLists)
        {
            UpdateVirtualLists(vp);
            if (_store.StatesQueued)
            {
                ResolveQueued();
            }
        }

        if (SettleFocus() && _store.StatesQueued)
        {
            ResolveQueued();
        }

        bool repaint = NeedsRepaint || NeedsLayout || vp != _lastViewport || scale != _lastScale || AtlasStale || _ringsReserved != RingShowsHere();
        long t0 = Clock.Now, t1;
        _store.BeginTextPass();
        try
        {
            if (NeedsLayout || vp != _lastViewport)
            {
                if (vp != _lastViewport)
                {
                    tree.MarkDirty(_root.Id);
                }

                _store.FlushTextWrites();
                FlexLayout.Compute(tree, _root.Id, vp);
                for (int pass = 0; virtualLists && pass < 3 && MeasureVirtualLists(); pass++)
                {
                    _store.BeginTextPass();
                    UpdateVirtualLists(vp);
                    ResolveQueued();
                    FlexLayout.Compute(tree, _root.Id, vp);
                }
                for (int pass = 0; _store.HasLayoutWatches && pass < 3 && _store.UpdateLayoutWatches(); pass++)
                {
                    ResolveQueued();
                    if (virtualLists)
                    {
                        UpdateVirtualLists(vp);
                        ResolveQueued();
                    }

                    if (!NeedsLayout)
                    {
                        break;
                    }

                    FlexLayout.Compute(tree, _root.Id, vp);
                }
                _lastViewport = vp;
            }
            t1 = Clock.Now;
            if (!repaint && (_mouse != _hoverMouse || _hoverStale))
            {
                _hoverStale = false;
                UpdateHover(fireHandlers: false);
                if (_store.StatesQueued)
                {
                    _store.ResolveStates();
                    _store.FlushTextWrites();
                    if (_store.TransitionsQueued && _store.StartTransitions(_dispatcher.Now))
                    {
                        _windowHost?.RequestFrame();
                    }

                    if (NeedsLayout)
                    {
                        FlexLayout.Compute(tree, _root.Id, vp);
                    }
                }
                repaint = NeedsRepaint || NeedsLayout;
            }
            if (_scrollRequests.Count > 0 && ScrollRequested())
            {
                repaint = true;
            }

            if (_dndPreview.IsAlive && !tree.IsLayoutValid(_dndPreview.Id)) { LayoutPreview(vp); repaint = true; }
            if (!repaint)
            {
                repaint = !Restyle(scale);
            }

            if (!repaint)
            {
                UpdateBars();
            }

            if (CaretMovedHere)
            {
                int moved = _store.MovedCaret.Id;
                _store.MovedCaret = default;
                if (!repaint && !MoveCaretInPlace(moved, scale))
                {
                    repaint = true;
                }
            }
            if (!repaint && _caretQuad >= 0)
            {
                bool show = CaretShows(_dispatcher.Now);
                if (show != _caretShown)
                {
                    var q = _scene.Quad(_caretQuad);
                    q.Background = show ? _caretColor : default;
                    _scene.RestyleQuad(_caretQuad, q);
                    _caretShown = show;
                }
            }
            if (repaint)
            {
                _lastScale = scale;
                for (int pass = 0; ; pass++)
                {
                    int generation = _host.Text.AtlasGeneration;
                    Paint(vp, scale);
                    if (_host.Text.AtlasGeneration == generation)
                    {
                        _atlasGeneration = generation;
                        break;
                    }
                    if (pass == 1)
                    {
                        throw new InvalidOperationException("Iodine: One frame's glyphs and paths do not fit in the atlas.");
                    }
                }
                (_hovered, _paintHovered) = (_paintHovered, _hovered);
                _hoverMouse = _mouse;
                _hoverStale = false;
                SettleHover(scale);
                FindAnimations();
            }
            if (_animated.Count > 0 && (repaint || AnimationDue))
            {
                Animate();
            }

            _store.ClearRestyles(_root.Id);
        }
        finally { _store.EndTextPass(); }
        long t2 = Clock.Now;
        _repaint = false;
        _store.Ui[_root.Id].Flags &= ~UiFlags.PaintDirty;
        _host.Text.EndFrame();
        AskForNextBlink();
        AskForNextAnimationFrame();

        stats.LayoutMs = Clock.Between(t0, t1);
        stats.PaintMs = Clock.Between(t1, t2);
        var gpu = _host.Present(_scene);
        stats.GpuEncodeMs = gpu.EncodeMs;
        stats.GpuWaitMs = gpu.GpuWaitMs;
        stats.DrawCalls = gpu.DrawCalls;
        stats.UploadedBytes = gpu.UploadedBytes;
        stats.Quads = _scene.QuadCount;
        stats.Sprites = _scene.SpriteCount;
        stats.Shadows = _scene.ShadowCount;
        LastStats = stats;
        if (repaint)
        {
            UpdateCursor();
        }
        if (!_textInputSynced || _textInputVersion != _store.TextInputVersion)
        {
            UpdateTextInput();
        }

        return true;
    }

    bool _ringsReserved;

    bool RingShowsHere()
    {
        foreach (var (id, _) in _store.RingsShown())
        {
            if (Contains(id))
            {
                return true;
            }
        }

        return false;
    }

    void Paint(Size vp, float scale)
    {
        _stamp = Interlocked.Increment(ref s_nextStamp);
        _caretQuad = -1;
        _ringsReserved = RingShowsHere();
        _scene.Begin(vp * scale);
        _paintHovered.Clear();
        _hitCount = 0;
        _deferred.Clear();
        BeginBars();
        var window = new Bounds(0, 0, vp.Width * scale, vp.Height * scale);
        if (_store.Tree.FixedPlaced is { Count: > 0 } placed)
        {
            foreach (var (id, gen) in placed)
            {
                if (_store.Tree.IsLive(id, gen))
                {
                    _store.EffectsRef(id);
                }
            }

            placed.Clear();
        }
        if (_store.HasSticky)
        {
            (_sticky ??= new()).Port = new Bounds(0, 0, vp.Width, vp.Height);
        }

        PaintNode(_root.Id, Point.Zero, window, TextStyle.Default, scale);
        PaintOverlays(window, scale);
        PaintPreview(window, scale);
        PaintInspector(window, scale);
        EndBars();
        _scene.Finish();
    }

    /// <summary>
    /// Restyle queued boxes in last frame's scene. Returns false if one needs a repaint instead: it drew
    /// no quad last frame and needs one now.
    /// </summary>
    bool Restyle(float scale)
    {
        var tree = _store.Tree;
        foreach (var (id, gen, root) in _store.Restyles)
        {
            if (root != _root.Id || !tree.IsLive(id, gen))
            {
                continue;
            }

            ref var ui = ref _store.Ui[id];
            if (ui.PaintStamp != _stamp)
            {
                continue;
            }

            if ((ui.Flags & UiFlags.Effects) != 0)
            {
                ref var fx = ref _store.EffectsOf(id);
                if (fx.Layer > 0 && fx.LayerStamp == _stamp)
                {
                    _scene.SetLayerOpacity(fx.Layer, fx.Opacity);
                    if (fx.Live)
                    {
                        MoveLayer(fx.Layer, fx.Transform is { } t ? t.ToDevice(fx.PaintBox, scale) : Matrix3x2.Identity);
                    }
                }
                else if (fx.Opacity != 1 || fx.KeepLayer || fx.Live)
                {
                    return false;
                }
            }
            ref readonly var st = ref tree.StyleOf(id);
            var background = _store.BackgroundOf(in ui, in st);
            bool hovered = (ui.Flags & UiFlags.Hovered) != 0;
            if (ui.Quad >= 0)
            {
                var q = _scene.Quad(ui.Quad);
                Painter.Fill(ref q, st, background, scale, hovered);
                _scene.RestyleQuad(ui.Quad, q);
            }
            else if (ui.Quad == Painter.NoQuad && Painter.HasQuad(st, background, hovered))
            {
                return false;
            }

            if (UiStore.HasOutline(ui.Flags, in st))
            {
                var o = _store.OutlineOf(id, ui.Flags, in st);
                if (ui.Outline > 0)
                {
                    var q = _scene.Quad(ui.Outline - 1);
                    if (q.BorderWidths.Top != o.Width * scale
                        || MathF.Abs(q.Bounds.Size.Width - (tree.Box(id).Width + 2 * (o.Offset + o.Width)) * scale) > 0.01f)
                    {
                        return false;
                    }

                    Painter.FillOutline(ref q, o, st.CornerRadii, scale);
                    _scene.RestyleQuad(ui.Outline - 1, q);
                }
                else if (ui.Outline == 0 && !o.Color.IsTransparent)
                {
                    return false;
                }
            }
            if ((ui.Flags & UiFlags.Text) != 0 && !_store.RecolorText(id, _scene))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Move a live layer in the kept scene, and the hitboxes drawn in it. Hover is worked out again next frame,
    /// as it is when content moves under a still pointer on a repaint.
    /// </summary>
    void MoveLayer(int layer, in Matrix3x2 transform)
    {
        if (_scene.LayerLocalTransform(layer) == transform)
        {
            return;
        }

        _scene.SetLayerTransform(layer, transform);
        int end = _scene.LayerEnd(layer);
        for (int i = 0; i < _hitCount; i++)
        {
            ref var h = ref _hits[i];
            if (h.Layer >= layer && h.Layer < end)
            {
                Matrix3x2.Invert(_scene.Layers[h.Layer].Transform, out h.Inverse);
            }
        }
        _hoverStale = true;
        _windowHost?.RequestFrame();
    }

    bool _hoverStale;

    Bounds _cull = Bounds.Infinite;

    void PaintNode(int id, Point parentOrigin, Bounds mask, TextStyle ts, float scale)
    {
        var tree = _store.Tree;
        ref readonly var st = ref tree.StyleOf(id);
        if (st.Hidden)
        {
            return;
        }

        ref readonly var box = ref tree.Box(id);
        var at = new Point(parentOrigin.X + box.X, parentOrigin.Y + box.Y);
        if ((_store.Ui[id].Flags & UiFlags.Effects) != 0)
        {
            PaintWithEffects(id, parentOrigin, in st, in box, at, mask, ts, scale);
            return;
        }
        ref readonly var ink = ref tree.Ink![id];
        if (_scene.IsTransformed || _scene.InLiveLayer)
        {
            if (!InView(ink.Offset(at).Scale(scale), mask))
            {
                return;
            }
        }
        else
        {
            float x = (ink.X + at.X) * scale, y = (ink.Y + at.Y) * scale, w = ink.Width * scale, h = ink.Height * scale;
            if (!(x < mask.X + mask.Width && mask.X < x + w && y < mask.Y + mask.Height && mask.Y < y + h
                && w > 0 && h > 0 && mask.Width > 0 && mask.Height > 0))
            {
                return;
            }
        }
        PaintBox(id, in st, in box, new Bounds(at.X, at.Y, box.Width, box.Height), mask, ts, scale);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    bool InView(in Bounds ink, Bounds mask) => _scene.InLiveLayer ? InLiveView(ink) : _scene.ToWindow(ink).Intersects(mask);

    [MethodImpl(MethodImplOptions.NoInlining)]
    void PaintWithEffects(int id, Point parentOrigin, in Style st, in LayoutBox box, Point at, Bounds mask, TextStyle ts, float scale)
    {
        if (st.Position == Position.Fixed && id != _overlayNow)
        {
            at = new Point(box.X, box.Y);
        }
        else if (_store.HasSticky)
        {
            ref var fx = ref _store.EffectsOf(id);
            if (fx.Sticky)
            {
                at = Stuck(id, fx.StickTo, parentOrigin, in box, at);
            }
        }

        var b = new Bounds(at.X, at.Y, box.Width, box.Height);
        bool noHits = _noHits;
        var e = PaintEffects(id, parentOrigin, in st, in box, b, mask, ts, scale);
        if (e != EffectsDone)
        {
            var ink = _store.Tree.Ink![id].Offset(at).Scale(scale);
            if (_scene.InLiveLayer ? InLiveView(ink) : _scene.ToWindow(ink).Intersects(mask))
            {
                PaintBox(id, in st, in box, b, mask, ts, scale);
            }

            if (e == EffectsLayer)
            {
                _scene.PopLayer();
            }
        }
        _noHits = noHits;
    }

    const int EffectsNone = 0, EffectsLayer = 1, EffectsDone = 2;

    /// <summary>
    /// A node with effects: an overlay is put off until the rest is painted, and opacity and a transform draw the
    /// node and what it holds through a layer of their own, which a live node paints here. Says whether the node
    /// is done, has a layer pushed, or neither.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    int PaintEffects(int id, Point parentOrigin, in Style st, in LayoutBox box, Bounds b, Bounds mask, TextStyle ts, float scale)
    {
        ref var fx = ref _store.EffectsOf(id);
        if (fx.Overlay && id != _overlayNow)
        {
            _deferred.Add((id, parentOrigin, ts, fx.OverlayPriority, _noHits));
            return EffectsDone;
        }
        if (fx.PassThrough || fx.Inert)
        {
            _noHits = true;
        }

        if (!(fx.Opacity != 1 || fx.KeepLayer || fx.Transform.HasValue || fx.Live))
        {
            return EffectsNone;
        }

        var m = fx.Transform is { } t ? t.ToDevice(b, scale) : Matrix3x2.Identity;
        fx.Layer = _scene.PushLayer(m, fx.Opacity, fx.Live);
        fx.LayerStamp = _stamp;
        fx.PaintBox = b;
        if (!fx.Live)
        {
            return EffectsLayer;
        }

        PaintLive(id, in st, in box, b, mask, ts, scale);
        return EffectsDone;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    bool InLiveView(in Bounds ink) => _scene.ToLiveSpace(ink).Intersects(_cull);

    /// <summary>A live node, its layer pushed: nothing in it is skipped for lying outside the window now, since it may move into view.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    void PaintLive(int id, in Style st, in LayoutBox box, Bounds b, Bounds mask, TextStyle ts, float scale)
    {
        var cull = _cull;
        _cull = Bounds.Infinite;
        PaintBox(id, in st, in box, b, mask, ts, scale);
        _cull = cull;
        _scene.PopLayer();
    }

    void PaintBox(int id, in Style st, in LayoutBox box, Bounds b, Bounds mask, TextStyle ts, float scale)
    {
        PaintBoxAndContent(id, in st, in box, b, mask, ts, scale);
        if (UiStore.DrawsOutline(_store.Ui[id].Flags, in st, _ringsReserved))
        {
            PaintOutline(id, in st, b, mask, scale);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    void PaintOutline(int id, in Style st, Bounds b, Bounds mask, float scale)
    {
        ref var ui = ref _store.Ui[id];
        int q = Painter.PaintOutline(_scene, _store.OutlineOf(id, ui.Flags, in st), st.CornerRadii, b, mask, scale);
        ui.Outline = q >= 0 ? q + 1 : -1;
    }

    void PaintBoxAndContent(int id, in Style st, in LayoutBox box, Bounds b, Bounds mask, TextStyle ts, float scale)
    {
        var tree = _store.Tree;
        ref var ui = ref _store.Ui[id];
        ui.PaintStamp = _stamp;
        ui.Outline = 0;
        bool hovered = false;
        if (!_noHits && _store.IsInteractive(id, in st))
        {
            var hit = new Hitbox { Id = id, Gen = tree.Generation(id), Mask = mask.Scale(1f / scale) };
            if (_scene.InLiveLayer)
            {
                Matrix3x2.Invert(_scene.LayerTransform, out hit.Inverse);
                hit.Transformed = true;
                hit.Bounds = b;
                hit.Layer = _scene.CurrentLayer;
                hit.Clip = _scene.CurrentClip;
            }
            else if (_scene.IsTransformed)
            {
                Matrix3x2.Invert(_scene.LayerTransform, out hit.Inverse);
                hit.Transformed = true;
                hit.Bounds = b;
            }
            else
            {
                hit.Bounds = b.Intersect(hit.Mask);
            }

            if (!hit.Bounds.IsEmpty && !hit.Mask.IsEmpty)
            {
                if (_hitCount == _hits.Length)
                {
                    Array.Resize(ref _hits, _hits.Length * 2);
                }

                _hits[_hitCount++] = hit;
                hovered = Hit(hit, _mouse, scale);
            }
        }
        if ((ui.Flags & UiFlags.StateStyled) != 0 && hovered != ((ui.Flags & UiFlags.Hovered) != 0))
        {
            _store.SetState(id, NodeStates.Hover, hovered);
            _windowHost?.RequestFrame();
        }
        if (hovered)
        {
            ui.Flags |= UiFlags.Hovered;
            _paintHovered.Add((id, _store.Tree.Generation(id)));
        }
        else
        {
            ui.Flags &= ~UiFlags.Hovered;
        }
        bool own = (ui.Flags & UiFlags.OwnBackground) != 0;
        var background = _store.BackgroundOf(in ui, in st);
        ui.Quad = Painter.PaintBox(_scene, st, background, b, mask, scale, hovered,
            reserve: own || st.HoverBackground.HasValue || (ui.Flags & UiFlags.StateStyled) != 0,
            backdrop: (ui.Flags & UiFlags.Effects) != 0 ? _store.BackdropOf(id) : 0);
        if ((ui.Flags & UiFlags.Text) != 0)
        {
            _store.PaintText(id, _host.Text, _scene, b.Origin, _store.WithOwnColor(in ui, ts.Refine(st)), mask, scale);
            return;
        }
        if ((ui.Flags & UiFlags.Content) != 0)
        {
            PaintContent(id, in st, b, _store.WithOwnColor(in ui, ts.Refine(st)), mask, scale);
            return;
        }
        int first = tree.FirstChild(id);
        bool scroller = (ui.Flags & UiFlags.Scroll) != 0 && LayoutTree.IsScrollContainer(st);
        if (first == 0 && !scroller)
        {
            return;
        }

        var cts = _store.WithOwnColor(in ui, ts.Refine(st));
        var cmask = mask;
        bool clip = false, liveClip = false;
        if (st.ClipsContent)
        {
            if (_scene.InLiveLayer)
            {
                LiveClip(Painter.Inner(st, b).Scale(scale));
                clip = liveClip = true;
            }
            else
            {
                cmask = _scene.ToWindow(Painter.Inner(st, b).Scale(scale)).Intersect(mask);
                clip = !st.CornerRadii.IsZero || !_scene.IsAxisAligned;
            }
        }
        if (clip)
        {
            _scene.PushClip(Painter.Inner(st, b).Scale(scale), Painter.InnerRadii(st).Scale(scale));
        }

        var origin = b.Origin;
        if ((ui.Flags & UiFlags.Editor) != 0)
        {
            PaintField(id, in box, in st, (ui.Flags & UiFlags.Focused) != 0, origin, cmask, cts, scale);
        }
        else
        {
            if (scroller)
            {
                var content = tree.ContentSize(id);
                ref var s = ref _store.ScrollRef(id);
                var held = new Point(
                    Math.Clamp(s.X, 0, MathF.Max(0, content.Width - box.Width)),
                    Math.Clamp(s.Y, 0, MathF.Max(0, content.Height - box.Height)));
                if (held != s)
                {
                    s = held;
                    tree.MarkMoved(id, MoveMarks.Scrolled);
                }
                origin -= s;
                if (_gestures is { Stretches.Count: > 0 })
                {
                    origin -= StretchOf(id);
                }
            }

            if (_store.HasSticky)
            {
                PaintChildrenSticky(in st, b, first, origin, cmask, cts, scale);
            }
            else
            {
                for (int c = first; c != 0; c = tree.NextSibling(c))
                {
                    PaintNode(c, origin, cmask, cts, scale);
                }
            }

            if (scroller)
            {
                PaintBars(id, in st, b, cmask, scale);
            }
        }
        if (clip)
        {
            _scene.PopLayer();
        }

        if (liveClip)
        {
            _cull = _cullStack.Pop();
        }
    }

    readonly Stack<Bounds> _cullStack = new();

    /// <summary>What painting sticky nodes needs, made with the window's first one: a window with none keeps only this reference.</summary>
    sealed class StickyPaint
    {
        /// <summary>The inside of the view that scrolls what is being painted, where sticky nodes stick, in paint space.</summary>
        public Bounds Port;

        /// <summary>Sticky children waiting for their siblings to paint, a stack shared by every level of the walk.</summary>
        public readonly List<int> Later = [];
    }

    StickyPaint? _sticky;

    /// <summary>
    /// A node's children, in a store that holds sticky nodes: in order, the sticky ones after the rest, as CSS paints
    /// positioned boxes after the boxes in flow, and with the node's inside as where they stick if it scrolls them.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    void PaintChildrenSticky(in Style st, Bounds b, int first, Point origin, Bounds cmask, TextStyle cts, float scale)
    {
        var sticky = _sticky ??= new();
        var port = sticky.Port;
        if (LayoutTree.IsScrollContainer(st))
        {
            sticky.Port = Painter.Inner(st, b);
        }

        var tree = _store.Tree;
        var waiting = sticky.Later;
        int later = waiting.Count;
        for (int c = first; c != 0; c = tree.NextSibling(c))
        {
            if ((_store.Ui[c].Flags & UiFlags.Effects) != 0 && _store.IsSticky(c))
            {
                waiting.Add(c);
                continue;
            }

            PaintNode(c, origin, cmask, cts, scale);
        }

        for (int i = later; i < waiting.Count; i++)
        {
            PaintNode(waiting[i], origin, cmask, cts, scale);
        }

        waiting.RemoveRange(later, waiting.Count - later);
        sticky.Port = port;
    }

    /// <summary>
    /// Where a sticky node is drawn: where layout put it, moved to stay the distances it asks from the edges of the view
    /// that scrolls it, but never out of the box that holds it, nor past where layout put it away from that edge.
    /// </summary>
    Point Stuck(int id, Edges edges, Point parentOrigin, in LayoutBox box, Point at)
    {
        var tree = _store.Tree;
        int parent = tree.Parent(id);
        Bounds holder;
        var port = _sticky!.Port;
        if (parent == 0)
        {
            holder = port;
        }
        else
        {
            ref readonly var pst = ref tree.StyleOf(parent);
            ref readonly var pbox = ref tree.Box(parent);
            if (LayoutTree.IsScrollContainer(pst))
            {
                var content = tree.ContentSize(parent);
                holder = new Bounds(parentOrigin.X, parentOrigin.Y, MathF.Max(content.Width, pbox.Width), MathF.Max(content.Height, pbox.Height));
            }
            else
            {
                holder = Painter.Inner(pst, new Bounds(parentOrigin.X, parentOrigin.Y, pbox.Width, pbox.Height));
                var p = pst.Padding;
                holder = new Bounds(holder.X + p.Left, holder.Y + p.Top, MathF.Max(0, holder.Width - p.Horizontal), MathF.Max(0, holder.Height - p.Vertical));
            }
        }

        float x = at.X, y = at.Y;
        if (!float.IsNaN(edges.Top) && y < port.Y + edges.Top)
        {
            y = MathF.Max(at.Y, MathF.Min(port.Y + edges.Top, holder.Bottom - box.Height));
        }
        else if (!float.IsNaN(edges.Bottom) && y + box.Height > port.Bottom - edges.Bottom)
        {
            y = MathF.Min(at.Y, MathF.Max(port.Bottom - edges.Bottom - box.Height, holder.Y));
        }

        if (!float.IsNaN(edges.Left) && x < port.X + edges.Left)
        {
            x = MathF.Max(at.X, MathF.Min(port.X + edges.Left, holder.Right - box.Width));
        }
        else if (!float.IsNaN(edges.Right) && x + box.Width > port.Right - edges.Right)
        {
            x = MathF.Min(at.X, MathF.Max(port.Right - edges.Right - box.Width, holder.X));
        }

        return new Point(x, y);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    void LiveClip(in Bounds inner)
    {
        _cullStack.Push(_cull);
        _cull = _scene.ToLiveSpace(inner).Intersect(_cull);
    }

    /// <summary>An image, SVG drawing or canvas, in the box inside its padding and border.</summary>
    void PaintContent(int id, in Style st, Bounds b, TextStyle ts, Bounds mask, float scale)
    {
        var c = _store.ContentOf(id)!;
        var p = st.Padding;
        var inner = Painter.Inner(st, b);
        inner = new Bounds(inner.X + p.Left, inner.Y + p.Top, MathF.Max(0, inner.Width - p.Horizontal), MathF.Max(0, inner.Height - p.Vertical));
        switch (c.Kind)
        {
            case ContentKind.Image when c.Image is { } image:
                {
                    var dest = UiStore.Fit(inner, c.Natural, c.Fit);
                    bool clip = !st.CornerRadii.IsZero || !inner.Contains(dest);
                    if (clip)
                    {
                        _scene.PushClip(inner.Scale(scale), Painter.InnerRadii(st).Scale(scale));
                    }

                    UiStore.PaintImage(_scene, _host.Text, image, dest.Scale(scale), mask, 1);
                    if (clip)
                    {
                        _scene.PopLayer();
                    }

                    break;
                }
            case ContentKind.Svg when c.Svg is { } svg:
                svg.Paint(_scene, _host.Text.Paths, UiStore.Fit(inner, c.Natural, c.Fit == ImageFit.Fill ? ImageFit.Contain : c.Fit), scale, ts.Color, mask);
                break;
            case ContentKind.Canvas when c.Draw is { } draw:
                {
                    var canvas = _canvas;
                    canvas.Scene = _scene;
                    canvas.Text = _host.Text;
                    canvas.Origin = inner.Origin;
                    canvas.Scale = scale;
                    canvas.Size = inner.Size;
                    if (_scene.InLiveLayer)
                    {
                        canvas.Mask = mask;
                        _scene.PushClip(inner.Scale(scale), default);
                        draw.Run(canvas);
                        _scene.PopLayer();
                    }
                    else
                    {
                        canvas.Mask = _scene.ToWindow(inner.Scale(scale)).Intersect(mask);
                        draw.Run(canvas);
                    }
                    break;
                }
        }
    }

    /// <summary>
    /// Paint the overlays the walk put off, above everything, outside the clips, transforms and opacity around
    /// them: by priority, then in the order met. One inside an overlay is met while painting that one, and follows.
    /// </summary>
    void PaintOverlays(Bounds window, float scale)
    {
        int done = 0;
        while (done < _deferred.Count)
        {
            for (int i = done + 1; i < _deferred.Count; i++)
            {
                var item = _deferred[i];
                int j = i - 1;
                while (j >= done && _deferred[j].Priority > item.Priority) { _deferred[j + 1] = _deferred[j]; j--; }
                _deferred[j + 1] = item;
            }
            int end = _deferred.Count;
            for (; done < end; done++)
            {
                var (id, origin, ts, _, noHits) = _deferred[done];
                ref readonly var box = ref _store.Tree.Box(id);
                ref var fx = ref _store.EffectsOf(id);
                if (_store.Tree.StyleOf(id).Position == Position.Fixed)
                {
                    origin = default;
                }

                if (fx.Snap)
                {
                    var vp = _host.LogicalSize;
                    float x = origin.X + box.X, y = origin.Y + box.Y;
                    float dx = MathF.Max(-x, MathF.Min(0, vp.Width - (x + box.Width)));
                    float dy = MathF.Max(-y, MathF.Min(0, vp.Height - (y + box.Height)));
                    origin = new Point(origin.X + dx, origin.Y + dy);
                }
                _overlayNow = id;
                bool hits = _noHits;
                _noHits |= noHits;
                PaintNode(id, origin, window, ts, scale);
                _noHits = hits;
                _overlayNow = 0;
            }
        }
        _deferred.Clear();
    }

    /// <summary>Whether <paramref name="p"/> (logical px) falls on the hitbox, through its layer's transform.</summary>
    bool Hit(in Hitbox h, Point p, float scale)
    {
        if (!h.Mask.Contains(p))
        {
            return false;
        }

        if (!h.Transformed)
        {
            return h.Bounds.Contains(p);
        }

        var device = new Vector2(p.X * scale, p.Y * scale);
        var d = Vector2.Transform(device, h.Inverse);
        return h.Bounds.Contains(new Point(d.X / scale, d.Y / scale)) && (h.Clip == 0 || InsideClips(h.Clip, device));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    bool InsideClips(uint clip, Vector2 device) => _scene.InsideClips(clip, device);

    /// <summary>
    /// Hover as painted came from each box alone; what is on top decides. A node painted hovered that is not on
    /// the hit path (an overlay or a later sibling covers it) is unhovered, and its quad restyled.
    /// </summary>
    void SettleHover(float scale)
    {
        if (_hovered.Count == 0)
        {
            return;
        }

        HitTest(_mouse, _path, scale);
        for (int i = _hovered.Count - 1; i >= 0; i--)
        {
            var n = At(_hovered, i);
            if (_path.Contains((n.Id, n.Gen)))
            {
                continue;
            }

            _hovered.RemoveAt(i);
            if (!n.IsAlive)
            {
                continue;
            }

            ref var ui = ref _store.Ui[n.Id];
            ui.Flags &= ~UiFlags.Hovered;
            if ((ui.Flags & UiFlags.StateStyled) != 0) { _store.SetState(n.Id, NodeStates.Hover, false); _windowHost?.RequestFrame(); }
            if (ui.Quad < 0)
            {
                continue;
            }

            ref readonly var st = ref _store.Tree.StyleOf(n.Id);
            var q = _scene.Quad(ui.Quad);
            Painter.Fill(ref q, st, _store.BackgroundOf(in ui, in st), scale, hovered: false);
            _scene.RestyleQuad(ui.Quad, q);
        }
    }

    /// <summary>
    /// A drawn caret blinks: set a timer for when it next shows or hides, so a sleeping loop wakes then and
    /// the frame after restyles it. One timer, moved only when the time changes.
    /// </summary>
    /// <summary>The animated images' pages among the images the scene draws (none to look for, most of the time).</summary>
    void FindAnimations()
    {
        _animated.Clear();
        var pages = _host.Text.Images;
        if (pages.AnimationCount == 0)
        {
            return;
        }

        var images = _scene.SortedImages;
        for (int i = 0; i < _scene.ImageCount; i++)
        {
            int page = (int)images[i].Texture;
            if (pages.IsAnimated(page) && !_animated.Contains(page))
            {
                _animated.Add(page);
            }
        }
    }

    /// <summary>Move each animated image drawn to its frame for now: a layer chosen or a frame uploaded, nothing repainted.</summary>
    void Animate()
    {
        long now = _dispatcher.Now, due = long.MaxValue;
        var pages = _host.Text.Images;
        foreach (int page in _animated)
        {
            due = Math.Min(due, pages.Animate(page, now));
        }

        _animationDue = due;
    }

    void AskForNextAnimationFrame()
    {
        if (_animated.Count == 0)
        {
            _animationDue = long.MaxValue;
        }

        if (_animationDue == long.MaxValue) { _animationTimer.Cancel(); return; }
        if (_animationDue == _animationAt && _animationTimer.IsActive)
        {
            return;
        }

        _animationTimer.Cancel();
        _animationAt = _animationDue;
        _animationTimer = _dispatcher.Schedule(_animationDue, 0, s_wake);
    }

    void AskForNextBlink()
    {
        long period = BlinkTicks;
        if (_caretQuad < 0 || period <= 0)
        {
            _blinkTimer.Cancel();
            return;
        }
        long now = _dispatcher.Now;
        long next = _blinkFrom + ((now - _blinkFrom) / period + 1) * period;
        if (next == _blinkAt && _blinkTimer.IsActive)
        {
            return;
        }

        _blinkTimer.Cancel();
        _blinkAt = next;
        _blinkTimer = _dispatcher.Schedule(next, 0, s_wake);
    }

    /// <summary>
    /// A text field or text area: its line drawn scrolled to keep the caret in view, over the selection and
    /// under the input method's underline and the caret (each primitive draws above what it overlaps and was
    /// inserted before it).
    /// </summary>
    void PaintField(int id, in LayoutBox box, in Style st, bool focused, Point origin, Bounds cmask, TextStyle cts, float scale)
    {
        var tree = _store.Tree;
        ref var ed = ref _store.EditorRef(id);
        int line = ed.Line;
        var lineBox = tree.Box(line);
        float caretWidth = 1f;
        float visibleWidth = box.Width - lineBox.X - st.Padding.Right - st.BorderWidths.Right;
        float visibleHeight = box.Height - lineBox.Y - st.Padding.Bottom - st.BorderWidths.Bottom;
        var g = _store.LayoutEditor(id, visibleWidth, visibleHeight, caretWidth);
        ed = ref _store.EditorRef(id);
        var colors = ed.Colors;
        bool selection = ed.HasSelection;
        int lo = ed.SelectionStart, hi = ed.SelectionEnd;
        int composeStart = ed.ComposeStart, composeEnd = ed.ComposeStart + ed.ComposeLength;
        int markStart = composeStart + ed.ComposeMarkStart, markEnd = markStart + ed.ComposeMarkLength;
        var text = new Point(origin.X + lineBox.X - g.ScrollX, origin.Y + lineBox.Y - g.ScrollY);
        if (focused && selection)
        {
            _store.PaintEditorRange(id, lo, hi, colors.Selection, text, _scene, cmask, scale);
        }

        for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
        {
            PaintNode(c, c == line ? new Point(origin.X - g.ScrollX, origin.Y - g.ScrollY) : origin, cmask, cts, scale);
        }

        if (composeStart >= 0)
        {
            _store.PaintEditorRange(id, composeStart, composeEnd, colors.Caret, text, _scene, cmask, scale, underline: 1);
            if (markEnd > markStart)
            {
                _store.PaintEditorRange(id, markStart, markEnd, colors.Caret, text, _scene, cmask, scale, underline: 2);
            }
        }
        if (focused && IsWindowFocused && !selection)
        {
            bool show = CaretShows(_dispatcher.Now);
            _caretColor = colors.Caret;
            _caretShown = show;
            var inside = Painter.Inner(st, new Bounds(origin.X, origin.Y, box.Width, box.Height)).Scale(scale);
            _caretQuad = _scene.InsertMovableQuad(new QuadPrim
            {
                Bounds = CaretBounds(text, g, caretWidth, scale),
                ContentMask = cmask,
                Background = show ? colors.Caret : default,
            }, inside);
            if (_caretQuad >= 0)
            {
                _caretEditor = _store.NodeOf(id);
                _caretText = text;
                (_caretScrollX, _caretScrollY) = (g.ScrollX, g.ScrollY);
                (_caretVisibleWidth, _caretVisibleHeight) = (visibleWidth, visibleHeight);
                (_caretFieldX, _caretFieldWidth) = (origin.X, box.Width);
            }
        }
        if (focused)
        {
            TellInputMethod(id, origin.X, box.Width, text, g);
        }
    }

    static Bounds CaretBounds(Point text, in EditorGeometry g, float caretWidth, float scale) =>
        new(MathF.Round((text.X + g.CaretX) * scale), (text.Y + g.CaretY) * scale, MathF.Max(1, MathF.Round(caretWidth * scale)), g.LineHeight * scale);

    /// <summary>The input method's candidate window goes under the caret's line.</summary>
    void TellInputMethod(int id, float fieldX, float fieldWidth, Point text, in EditorGeometry g)
    {
        if (_textInputTarget != id || _windowHost == null)
        {
            return;
        }

        var area = new Bounds(fieldX, text.Y + g.CaretY, fieldWidth, g.LineHeight);
        float cursor = text.X + g.CaretX - fieldX;
        if (area != _imeArea || cursor != _imeCursor)
        {
            _imeArea = area;
            _imeCursor = cursor;
            _windowHost.StartTextInput(area, cursor, _textInputKind);
        }
    }

    /// <summary>
    /// The caret of <paramref name="box"/> moved and nothing else changed: move its quad where a repaint would put
    /// it. False if a repaint is needed instead: no caret was drawn for it, or the field must scroll to show it.
    /// </summary>
    bool MoveCaretInPlace(int box, float scale)
    {
        if (_caretQuad < 0 || _caretEditor.Id != box || !_caretEditor.IsAlive)
        {
            return false;
        }

        ref var ed = ref _store.EditorRef(box);
        if (ed.HasSelection || ed.ComposeStart >= 0)
        {
            return false;
        }

        const float caretWidth = 1f;
        var g = _store.LayoutEditor(box, _caretVisibleWidth, _caretVisibleHeight, caretWidth);
        if (g.ScrollX != _caretScrollX || g.ScrollY != _caretScrollY)
        {
            return false;
        }

        bool show = CaretShows(_dispatcher.Now);
        var q = _scene.Quad(_caretQuad);
        q.Bounds = CaretBounds(_caretText, g, caretWidth, scale);
        q.Background = show ? _caretColor : default;
        _scene.MoveQuad(_caretQuad, q);
        _caretShown = show;
        TellInputMethod(box, _caretFieldX, _caretFieldWidth, _caretText, g);
        return true;
    }

    /// <summary>
    /// All interactive nodes under the point, outermost first, where the last repaint drew them: the
    /// hitboxes it left. Rows scrolled out of view, or drawn by an earlier repaint only, left none.
    /// A node freed since is still listed; callers check each node as they reach it, since a handler
    /// can free nodes further along the path.
    /// </summary>
    void HitTest(Point p, List<(int Id, int Gen)> path) => HitTest(p, path, _lastScale);

    /// <summary>Gets what a press at a point does: drag the window, where the topmost node there was made with <see cref="Node.WindowDrag(bool)"/>, or go to the content.</summary>
    /// <param name="point">The point, in logical pixels from the window's top-left corner.</param>
    /// <returns><see cref="WindowRegion.Drag"/> if a press there drags the window; otherwise, <see cref="WindowRegion.Client"/>.</returns>
    /// <remarks>
    /// It reads what the last frame drew, as the pointer does: the topmost node the frame left a hitbox for decides, so a
    /// button inside a title bar, or an overlay over it, keeps its presses. The window answers its host's hit test with
    /// it once a node drags the window.
    /// </remarks>
    public WindowRegion RegionAt(Point point)
    {
        if (!_store.HasWindowDrag || _disposed)
        {
            return WindowRegion.Client;
        }

        var hits = _hits;
        for (int i = _hitCount - 1; i >= 0; i--)
        {
            if (Hit(hits[i], point, _lastScale))
            {
                int id = hits[i].Id;
                return _store.Tree.IsLive(id, hits[i].Gen) && _store.IsWindowDrag(id) && !_store.IsDisabled(id)
                    ? WindowRegion.Drag : WindowRegion.Client;
            }
        }

        return WindowRegion.Client;
    }

    Node At(List<(int Id, int Gen)> list, int i) { var (id, gen) = list[i]; return new Node(_store, id, gen); }

    /// <summary>
    /// The path is the topmost hitbox under the point (the last painted) and those of its ancestors under it: a
    /// sibling or an overlay drawn over a node keeps the pointer from it.
    /// </summary>
    void HitTest(Point p, List<(int Id, int Gen)> path, float scale)
    {
        path.Clear();
        var hits = _hits;
        int layer = 0;
        Node reach = default;
        if (_store.HasModals)
        {
            layer = _store.ModalLayer(_root.Id, ModalMode.BlockPointer, out reach);
        }

        int top = -1;
        for (int i = _hitCount - 1; i >= 0; i--)
        {
            if (Hit(hits[i], p, scale) && (layer == 0 || Reaches(in hits[i], layer, reach) != 0)) { top = i; break; }
        }

        if (top < 0)
        {
            return;
        }

        var tree = _store.Tree;
        int topId = hits[top].Id;
        bool alive = tree.IsLive(topId, hits[top].Gen);
        int stop = layer == 0 ? 0 : Reaches(in hits[top], layer, reach);
        for (int i = 0; i < top; i++)
        {
            if (!Hit(hits[i], p, scale))
            {
                continue;
            }

            var (id, gen) = (hits[i].Id, hits[i].Gen);
            if (!alive) { if (layer == 0 || Reaches(in hits[i], layer, reach) != 0) { path.Add((id, gen)); } continue; }
            if (!tree.IsLive(id, gen))
            {
                continue;
            }

            for (int a = topId == stop ? 0 : tree.Parent(topId); a != 0; a = a == stop ? 0 : tree.Parent(a))
            {
                if (a == id) { path.Add((id, gen)); break; }
            }
        }
        path.Add((topId, hits[top].Gen));
    }

    /// <summary>
    /// The modal layer that kept the last hit test from what is under the pointer, if one did: the test hit nothing
    /// (a window is covered by its root, so only a layer leaves it empty) and a layer holds the pointer. Worked out
    /// when asked rather than kept, so the window stays the size it was.
    /// </summary>
    Node Blocked() => _path.Count == 0 && _store.HasModals
        && _store.ModalLayer(_root.Id, ModalMode.BlockPointer, out _) is var layer and not 0 ? _store.NodeOf(layer) : default;

    /// <summary>
    /// The press going on became something else (a swipe): letting go clicks nothing. Its click count goes to 0, which
    /// no real press has, rather than a flag of its own, so the window stays the size it was.
    /// </summary>
    internal void CancelClick()
    {
        _downClicks = 0;
        ClearPressed();
    }

    int Reaches(in Hitbox h, int layer, Node reach)
    {
        if (!_store.Tree.IsLive(h.Id, h.Gen))
        {
            return 0;
        }

        if (_store.Within(h.Id, layer))
        {
            return layer;
        }

        return reach.IsAlive && _store.Within(h.Id, reach.Id) ? reach.Id : 0;
    }

    /// <summary>A modal layer came on or went off: what the pointer is over is worked out again.</summary>
    internal void ModalChanged()
    {
        _hoverStale = true;
        _windowHost?.RequestFrame();
    }

    void UpdateHover(bool fireHandlers)
    {
        HitTest(_mouse, _path);
        _hoverMouse = _mouse;
        var tree = _store.Tree;
        for (int i = 0; i < _path.Count; i++)
        {
            var n = At(_path, i);
            if (!n.IsAlive)
            {
                continue;
            }

            if ((_store.Ui[n.Id].Flags & UiFlags.Hovered) != 0)
            {
                continue;
            }

            _store.Ui[n.Id].Flags |= UiFlags.Hovered;
            _store.SetState(n.Id, NodeStates.Hover, true);
            if (tree.StyleOf(n.Id).HoverBackground.HasValue)
            {
                _store.InvalidateBox(n.Id);
            }

            if (fireHandlers && _store.HoverHandler(n.Id) is { } enter && !_store.IsDisabled(n.Id)) { _handlerNode = n; enter(true); }
        }
        for (int i = 0; i < _hovered.Count; i++)
        {
            var n = At(_hovered, i);
            if (!n.IsAlive)
            {
                continue;
            }
            if ((_store.Ui[n.Id].Flags & UiFlags.Hovered) == 0 || _path.Contains((n.Id, n.Gen)))
            {
                continue;
            }

            _store.Ui[n.Id].Flags &= ~UiFlags.Hovered;
            _store.SetState(n.Id, NodeStates.Hover, false);
            if (tree.StyleOf(n.Id).HoverBackground.HasValue)
            {
                _store.InvalidateBox(n.Id);
            }

            if (fireHandlers && _store.HoverHandler(n.Id) is { } leave && !_store.IsDisabled(n.Id)) { _handlerNode = n; leave(false); }
        }
        (_hovered, _hoveredSpare) = (_hoveredSpare, _hovered);
        _hovered.Clear();
        _hovered.AddRange(_path);
        UpdateCursor();
    }

    /// <summary>
    /// The pointer's shape: from the node holding the pointer while a press is held (so dragging a selection
    /// out of a field keeps the I-beam), else from the innermost node under it. The first node, going outward,
    /// that sets a cursor or is a text field decides; with none, the arrow.
    /// </summary>
    void UpdateCursor()
    {
        if (_windowHost == null)
        {
            return;
        }

        var cursor = _dndActive ? CursorStyle.Grabbing : CursorStyle.Auto;
        if (_dndActive) { }
        else if (_capture.IsAlive)
        {
            var tree = _store.Tree;
            for (int id = _capture.Id; id != 0 && cursor == CursorStyle.Auto; id = id == _root.Id ? 0 : tree.Parent(id))
            {
                cursor = CursorOf(id);
            }
        }
        else
        {
            for (int i = _hovered.Count - 1; i >= 0 && cursor == CursorStyle.Auto; i--)
            {
                if (_store.Tree.IsLive(_hovered[i].Id, _hovered[i].Gen))
                {
                    cursor = CursorOf(_hovered[i].Id);
                }
            }
        }

        if (cursor == CursorStyle.Auto)
        {
            cursor = CursorStyle.Arrow;
        }

        if (cursor == _cursor)
        {
            return;
        }

        _cursor = cursor;
        _windowHost.SetCursor(cursor);
    }

    CursorStyle CursorOf(int id)
    {
        var c = _store.Tree.StyleOf(id).Cursor;
        if (c != CursorStyle.Auto)
        {
            return c;
        }

        return (_store.Ui[id].Flags & (UiFlags.Editor | UiFlags.Selectable)) != 0 ? CursorStyle.Text : CursorStyle.Auto;
    }

    /// <summary>
    /// Text input (and an input method's composition window) is on only while what has focus takes text: a
    /// field, or a node in the focus path with a text handler. Elsewhere keys arrive as keys alone, so an
    /// input method doesn't open over shortcuts.
    /// </summary>
    void UpdateTextInput()
    {
        if (_windowHost == null)
        {
            return;
        }
        _textInputSynced = !NeedsLayout;
        if (!_textInputSynced)
        {
            return;
        }

        _textInputVersion = _store.TextInputVersion;
        var tree = _store.Tree;
        int target = 0;
        var focused = Focused;
        if (focused.IsAlive && (_store.Ui[focused.Id].Flags & UiFlags.Editor) != 0)
        {
            target = _store.EditorRef(focused.Id).ReadOnly ? 0 : focused.Id;
        }
        else
        {
            for (int id = focused.IsAlive ? focused.Id : _root.Id; id != 0; id = id == _root.Id ? 0 : tree.Parent(id))
            {
                ref var h = ref _store.InputOf(id);
                if (!Unsafe.IsNullRef(ref h) && h.TextInput != null) { target = id; break; }
            }
        }

        _textInputTarget = target;
        if (target == 0)
        {
            _windowHost.StopTextInput();
            return;
        }
        var at = _store.WindowOrigin(target);
        var box = tree.Box(target);
        _imeArea = new Bounds(at.X, at.Y, box.Width, box.Height);
        _imeCursor = 0;
        _textInputKind = (_store.Ui[target].Flags & UiFlags.Editor) != 0 && _store.EditorRef(target).Secret != null ? TextInputKind.Password : TextInputKind.Text;
        _windowHost.StartTextInput(_imeArea, 0, _textInputKind);
        if ((_store.Ui[target].Flags & UiFlags.Editor) != 0)
        {
            _repaint = true;
        }
    }

    /// <summary>Delivers input to the window.</summary>
    /// <param name="e">The event.</param>
    /// <returns><see langword="true"/> if anything took the event: a key or text handler that returned
    /// <see langword="true"/>, a field, Tab moving focus, or a pointer event over an interactive node; otherwise,
    /// <see langword="false"/>.</returns>
    /// <remarks>
    /// Handlers run inside one reactive batch. An app can give keys nobody took to its own shortcuts.
    /// </remarks>
    public bool Dispatch(InputEvent e)
    {
        if (_disposed)
        {
            return false;
        }

        using var _ = Reactive.BatchScope();
        _handlerNode = default;
        IdleTrim.Touch();
        SettleFocus();

        try { return DispatchEvent(e); }
        catch (Exception error)
        {
            var from = _handlerNode;
            _handlerNode = default;
            if (!_store.RouteHandlerError(from, error))
            {
                throw;
            }

            return true;
        }
    }

    /// <summary>The node whose handler runs now, for routing its error to a boundary.</summary>
    Node _handlerNode;

    /// <summary>The node whose handler runs now, for a handler shared by many nodes.</summary>
    internal Node HandlerNode => _handlerNode;

    /// <summary>The innermost node under the pointer while a press is dispatched, for a handler on a node that holds many.</summary>
    internal Node PressTarget => _path.Count > 0 ? At(_path, _path.Count - 1) : default;

    bool DispatchEvent(InputEvent e)
    {
        if ((_inspecting || InspectorShortcut != null) && InspectorEvent(e))
        {
            return true;
        }
        switch (e)
        {
            case MouseMoveEvent m:
                {
                    bool took = OnMouseMove(m);
                    if (_store.HasWindowPointers)
                    {
                        WindowPointer(new WindowPointerEvent(PointerPhase.Move, m.Position, PathTarget(), default, m.Modifiers, m.Pointer) { BlockedBy = Blocked() });
                    }

                    return took;
                }
            case MouseDownEvent d:
                {
                    bool bar = false;
                    bool took = OnMouseDown(d, ref bar);
                    if (!bar && _store.HasWindowPointers)
                    {
                        WindowPointer(new WindowPointerEvent(PointerPhase.Down, d.Position, PathTarget(), d.Button, d.Modifiers, d.Pointer) { BlockedBy = Blocked() });
                    }

                    return took;
                }
            case MouseUpEvent u:
                {
                    bool took = OnMouseUp(u);
                    if (_store.HasWindowPointers)
                    {
                        WindowPointer(new WindowPointerEvent(PointerPhase.Up, u.Position, PathTarget(), u.Button, u.Modifiers, u.Pointer) { BlockedBy = Blocked() });
                    }

                    return took;
                }
            case ScrollWheelEvent s: return OnScroll(s);
            case PinchEvent p: return OnPinch(p);
            case KeyDownEvent k: return OnKeyDown(k);
            case KeyUpEvent k: return OnKeyUp(k);
            case TextInputEvent t: return OnTextInput(t);
            case CompositionEvent c: return OnComposition(c);
            case PointerLeaveEvent:
                {
                    bool took = OnPointerLeave();
                    if (_store.HasWindowPointers)
                    {
                        WindowPointer(new WindowPointerEvent(PointerPhase.Leave, new Point(-1, -1), default));
                    }

                    return took;
                }
            case WindowFocusEvent f: return OnWindowFocus(f);
            case FileDropEvent f: return OnFileDrop(f);
            case TextDropEvent t: return OnTextDrop(t);
            case DropHoverEvent h: return OnDropHover(h);
            default: return false;
        }
    }

    Node PathTarget()
    {
        for (int i = _path.Count - 1; i >= 0; i--)
        {
            if (At(_path, i) is { IsAlive: true } n)
            {
                return n;
            }
        }

        return default;
    }

    void WindowPointer(in WindowPointerEvent e) => _store.WindowPointer(this, e);

    internal bool Holds(int id) => Contains(id);

    internal void RunWindowHandler(Node node, Action<WindowPointerEvent> handler, in WindowPointerEvent e)
    {
        _handlerNode = node;
        handler(e);
    }

    internal void RunWindowFocus(Node node, Action<Node> handler, Node now)
    {
        var was = _handlerNode;
        _handlerNode = node;
        handler(now);
        _handlerNode = was;
    }

    internal void RunWindowActive(Node node, Action<bool> handler, bool active)
    {
        var was = _handlerNode;
        _handlerNode = node;
        handler(active);
        _handlerNode = was;
    }

    internal bool RunWindowKey(Node node, Func<KeyDownEvent, bool> handler, in KeyDownEvent k)
    {
        _handlerNode = node;
        return handler(k);
    }

    bool OnPointerLeave()
    {
        bool hovering = _hovered.Count > 0;
        _mouse = new Point(-1, -1);
        UpdateHover(fireHandlers: true);
        return hovering;
    }

    bool OnWindowFocus(in WindowFocusEvent f)
    {
        if (!f.Focused)
        {
            ShowAccessKeys(false);
        }

        if (f.Focused && _menuBar != null)
        {
            NativeMenus.Activated(this);
        }

        bool changed = IsWindowFocused != f.Focused;
        IsWindowFocused = f.Focused;
        if (changed && _store.HasWindowActive)
        {
            _store.WindowActive(this, f.Focused);
        }
        if (Focused.IsAlive && (_store.Ui[Focused.Id].Flags & UiFlags.Editor) != 0) { _repaint = true; ResetBlink(); }
        if (!f.Focused) { ClearPressed(); _spaceHeld = default; CancelDrag(); }
        if (!f.Focused && _capture.IsAlive)
        {
            ReleaseTextDrag(_capture.Id);
            _capture = default;
            UpdateCursor();
        }
        return false;
    }

    bool OnMouseMove(in MouseMoveEvent m)
    {
        _mouse = m.Position;
        if (BarMouseMove(m) || DndMouseMove(m) || DragMouseMove(m))
        {
            return true;
        }

        UpdateHover(fireHandlers: true);
        if (_capture.IsAlive)
        {
            int id = _capture.Id;
            var flags = _store.Ui[id].Flags;
            if ((flags & UiFlags.Editor) != 0) { _store.EditorPointerMove(id, m.Position); ResetBlink(); }
            else if ((flags & UiFlags.Selectable) != 0)
            {
                _store.SelectablePointerMove(id, m.Position);
            }

            if (_capture.IsAlive && MouseMoveHandler(id) is { } captured && !_store.IsDisabled(id)) { _handlerNode = _capture; captured(m); }
            return true;
        }
        for (int i = _path.Count - 1; i >= 0; i--)
        {
            var n = At(_path, i);
            if (!n.IsAlive || MouseMoveHandler(n.Id) is not { } move || _store.IsDisabled(n.Id))
            {
                continue;
            }

            _handlerNode = n;
            move(m);
            return true;
        }
        return _path.Count > 0;
    }

    Action<MouseMoveEvent>? MouseMoveHandler(int id)
    {
        ref var h = ref _store.InputOf(id);
        return Unsafe.IsNullRef(ref h) ? null : h.MouseMove;
    }

    bool OnMouseDown(in MouseDownEvent d, ref bool bar)
    {
        _mouse = d.Position;
        _keyboardFocus = false;
        if (BarMouseDown(d)) { bar = true; return true; }
        HitTest(d.Position, _path);
        _downPath.Clear();
        _downPath.AddRange(_path);
        _downClicks = Math.Max(1, d.ClickCount);
        _downButton = d.Button;
        if (d.Button == MouseButton.Left)
        {
            Node focus = default;
            bool keep = false;
            for (int i = _path.Count - 1; i >= 0; i--)
            {
                var n = At(_path, i);
                if (!n.IsAlive)
                {
                    continue;
                }

                var flags = _store.Ui[n.Id].Flags;
                if ((flags & UiFlags.Focusable) != 0) { focus = n; break; }
                if ((flags & UiFlags.KeepsFocus) != 0) { keep = true; break; }
            }
            if (!keep)
            {
                SetFocus(focus);
            }
            ClearPressed();
            foreach (var (id, gen) in _path)
            {
                if (_store.Tree.IsLive(id, gen) && (_store.Ui[id].Flags & UiFlags.StateStyled) != 0 && !_store.IsDisabled(id))
                {
                    _store.SetState(id, NodeStates.Active, true);
                    _pressed.Add((id, gen));
                }
            }
            _capture = default;
            for (int i = _path.Count - 1; i >= 0; i--)
            {
                var n = At(_path, i);
                if (!n.IsAlive || _store.IsDisabled(n.Id))
                {
                    continue;
                }

                if ((_store.Ui[n.Id].Flags & UiFlags.Editor) != 0)
                {
                    _capture = n;
                    _store.EditorPointerDown(n.Id, d.Position, d.ClickCount, extend: (d.Modifiers & Modifiers.Shift) != 0);
                    ResetBlink();
                    break;
                }
                if ((_store.Ui[n.Id].Flags & UiFlags.Selectable) != 0)
                {
                    _capture = n;
                    _store.SelectablePointerDown(n.Id, d.Position, d.ClickCount, extend: (d.Modifiers & Modifiers.Shift) != 0);
                    break;
                }
                if (MouseMoveHandler(n.Id) != null) { _capture = n; break; }
            }
        }
        DragMouseDown(d);
        DndMouseDown(d);
        for (int i = _path.Count - 1; i >= 0; i--)
        {
            var n = At(_path, i);
            if (n.IsAlive && _store.MouseDownHandler(n.Id) is { } down && !_store.IsDisabled(n.Id)) { _handlerNode = n; down(d); }
        }
        return _path.Count > 0;
    }

    bool OnMouseUp(in MouseUpEvent u)
    {
        _mouse = u.Position;
        if (u.Button == _downButton)
        {
            _downButton = NoButton;
            Released(u);
        }
        if (u.Button == MouseButton.Left)
        {
            ClearPressed();
        }

        if (u.Button == MouseButton.Left && (BarMouseUp() || DndMouseUp(u) || DragMouseUp(u)))
        {
            _capture = default;
            _downPath.Clear();
            return true;
        }
        if (u.Button == MouseButton.Left)
        {
            if (_capture.IsAlive)
            {
                ReleaseTextDrag(_capture.Id);
            }

            bool held = _capture.IsAlive;
            _capture = default;
            if (held)
            {
                UpdateCursor();
            }
        }
        HitTest(u.Position, _path);
        for (int i = _path.Count - 1; i >= 0; i--)
        {
            var n = At(_path, i);
            if (!n.IsAlive)
            {
                continue;
            }

            var click = _store.Clicks[n.Id];
            if (click != null && _downClicks > 0 && _downPath.Contains((n.Id, n.Gen)) && !_store.IsDisabled(n.Id))
            {
                _handlerNode = n;
                click(new ClickEvent(u.Position, u.Button, u.Modifiers, _downClicks, u.Pointer));
                break;
            }
        }
        return _path.Count > 0;
    }

    /// <summary>
    /// The button that pressed comes up: the nodes the press went through hear it, innermost first, wherever the
    /// pointer is now. One disabled since still hears it, so a drag it began can end.
    /// </summary>
    void Released(in MouseUpEvent u)
    {
        for (int i = _downPath.Count - 1; i >= 0; i--)
        {
            var n = At(_downPath, i);
            if (n.IsAlive && _store.MouseUpHandler(n.Id) is { } up) { _handlerNode = n; up(u); }
        }
    }

    /// <summary>End a drag selecting text in a field or selectable text.</summary>
    void ReleaseTextDrag(int id)
    {
        var flags = _store.Ui[id].Flags;
        if ((flags & UiFlags.Editor) != 0)
        {
            _store.EditorPointerUp(id);
        }
        else if ((flags & UiFlags.Selectable) != 0)
        {
            _store.SelectablePointerUp(id);
        }
    }

    bool OnKeyDown(in KeyDownEvent k)
    {
        if (!k.Key.IsModifier())
        {
            _keyboardFocus = true;
        }
        else if (k.Key is Key.AltLeft or Key.AltRight)
        {
            ShowAccessKeys(true);
        }

        if (_dndActive && k.Key == Key.Escape)
        {
            CancelDrag();
            return true;
        }
        var focused = Focused;
        if (focused.IsAlive && _store.IsDisabled(focused.Id))
        {
            focused = default;
        }

        if (focused.IsAlive && (_store.Ui[focused.Id].Flags & UiFlags.Editor) != 0 && _store.EditorKeyDown(focused.Id, k, Clipboard))
        {
            ResetBlink();
            return true;
        }
        if (focused.IsAlive && (_store.Ui[focused.Id].Flags & UiFlags.Selectable) != 0 && _store.SelectableKeyDown(focused.Id, k, Clipboard))
        {
            return true;
        }
        if (MatchBindings(k))
        {
            return true;
        }

        if (Bubble(k, static h => h.KeyDown))
        {
            return true;
        }
        if (_store.WindowKey(this, k))
        {
            return true;
        }
        focused = Focused;
        if (focused.IsAlive && TakesActivation(focused.Id, k.Key, k.Modifiers))
        {
            if (k.IsRepeat)
            {
                return true;
            }

            if (k.Key == Key.Enter || PressesOnKeyDown(focused.Id))
            {
                Press(focused);
            }
            else
            {
                HoldSpace(focused);
            }

            return true;
        }
        if (k.Key == Key.Tab && (k.Modifiers & ~Modifiers.Shift) == 0)
        {
            MoveFocus(backward: (k.Modifiers & Modifiers.Shift) != 0);
            return true;
        }

        if (k.Modifiers == Modifiers.None && k.Key is Key.Enter or Key.Escape
            && _store.DialogButtonIn(DialogScope(), k.Key == Key.Enter ? DialogButtonRole.Default : DialogButtonRole.Cancel) is var button and not 0)
        {
            if (!k.IsRepeat)
            {
                Press(_store.NodeOf(button));
            }

            return true;
        }

        if (k.Modifiers == Modifiers.Alt && PlatformConventions.Current.AccessKeys && AccessKeyChar(k.Key) is var letter and not '\0'
            && _store.AccessKeyIn(DialogScope(), letter) is var keyed and not 0)
        {
            var target = _store.NodeOf(keyed);
            if ((_store.Ui[keyed].Flags & UiFlags.Editor) != 0 || _store.Clicks[keyed] is null)
            {
                SetFocus(target);
            }
            else if (!k.IsRepeat)
            {
                Press(target);
            }

            return true;
        }

        return ScrollByKey(focused, k);
    }

    int DialogScope() =>
        _store.HasModals && _store.ModalLayer(_root.Id, ModalMode.TrapFocus, out _) is var layer and not 0 ? layer : _root.Id;

    static char AccessKeyChar(Key key) => key switch
    {
        >= Key.A and <= Key.Z => (char)('A' + (key - Key.A)),
        >= Key.D0 and <= Key.D9 => (char)('0' + (key - Key.D0)),
        _ => '\0',
    };

    static readonly ConditionalWeakTable<SignalWindow, Signal<bool>> s_accessKeysShown = new();

    /// <summary>
    /// Gets a value indicating whether access keys show: while Alt is held, where the platform uses access keys.
    /// </summary>
    /// <value><see langword="true"/> while access keys show; otherwise, <see langword="false"/>.</value>
    /// <remarks>Read in a binding, it follows the key, so a label can underline its access key only then.</remarks>
    public bool AccessKeysShown => s_accessKeysShown.GetValue(this, static _ => new Signal<bool>(false)).Value;

    void ShowAccessKeys(bool on)
    {
        if (s_accessKeysShown.TryGetValue(this, out var shown) && (!on || PlatformConventions.Current.AccessKeys))
        {
            shown.Value = on;
        }
    }

    bool OnKeyUp(in KeyUpEvent k)
    {
        if (k.Key is Key.AltLeft or Key.AltRight)
        {
            ShowAccessKeys(false);
        }

        if (k.Key == Key.Space && _spaceHeld != default)
        {
            var n = _spaceHeld;
            ReleaseSpace();
            if (n.IsAlive && n == Focused && TakesActivation(n.Id, Key.Space, Modifiers.None))
            {
                Press(n);
            }

            return true;
        }
        return Bubble(k, static h => h.KeyUp);
    }

    bool PressesOnKeyDown(int id)
    {
        ref var input = ref _store.InputOf(id);
        return !Unsafe.IsNullRef(ref input) && input.PressOnKeyDown;
    }

    bool TakesActivation(int id, Key key, Modifiers modifiers) =>
        key is Key.Enter or Key.Space && modifiers == Modifiers.None
        && (_store.Ui[id].Flags & (key == Key.Enter ? UiFlags.Editor | UiFlags.NoEnterActivation : UiFlags.Editor)) == 0
        && _store.Clicks[id] != null && !_store.IsDisabled(id)
        && (key == Key.Enter || _store.AccessOf(id)?.Role != Role.Link);

    /// <summary>Click <paramref name="node"/> at its centre with the primary button, as a key or an assistive technology presses it.</summary>
    internal void Press(Node node)
    {
        if (_store.Clicks[node.Id] is not { } click)
        {
            return;
        }

        var at = node.WindowPosition;
        ref readonly var box = ref _store.Tree.Box(node.Id);
        _handlerNode = node;
        click(new ClickEvent(new Point(at.X + box.Width / 2, at.Y + box.Height / 2), MouseButton.Left, Pointer: PointerKind.Keyboard));
    }

    Node _spaceHeld;

    void HoldSpace(Node n)
    {
        ReleaseSpace();
        _spaceHeld = n;
        if ((_store.Ui[n.Id].Flags & UiFlags.StateStyled) == 0)
        {
            return;
        }

        _store.SetState(n.Id, NodeStates.Active, true);
        _pressed.Add((n.Id, n.Gen));
    }

    void ReleaseSpace()
    {
        var n = _spaceHeld;
        _spaceHeld = default;
        if (!_pressed.Remove((n.Id, n.Gen)) || !n.IsAlive)
        {
            return;
        }

        _store.SetState(n.Id, NodeStates.Active, false);
    }

    bool OnTextInput(in TextInputEvent t)
    {
        var focused = Focused;
        if (focused.IsAlive && (_store.Ui[focused.Id].Flags & UiFlags.Editor) != 0 && !_store.IsDisabled(focused.Id) && _store.EditorTextInput(focused.Id, t))
        {
            ResetBlink();
            return true;
        }
        return Bubble(t, static h => h.TextInput);
    }

    /// <summary>The input method's text in progress goes to the focused editor, shown in place.</summary>
    bool OnComposition(in CompositionEvent c)
    {
        var focused = Focused;
        if (!focused.IsAlive || (_store.Ui[focused.Id].Flags & UiFlags.Editor) == 0 || _store.IsDisabled(focused.Id))
        {
            return false;
        }

        ResetBlink();
        return _store.EditorComposition(focused.Id, c);
    }

    /// <summary>
    /// Offer a keyboard event to the focused node, then each ancestor up to the root, until a handler
    /// returns true. With nothing focused, only the root is asked. A handler may free nodes, so the next
    /// one up is taken before it runs and checked after.
    /// </summary>
    bool Bubble<T>(T e, Func<InputHandlers, Func<T, bool>?> pick)
    {
        var tree = _store.Tree;
        var n = Focused.IsAlive ? Focused : _root;
        while (n.IsAlive)
        {
            int p = n.Id == _root.Id ? 0 : tree.Parent(n.Id);
            var up = p != 0 ? _store.NodeOf(p) : default;
            ref var h = ref _store.InputOf(n.Id);
            if (!Unsafe.IsNullRef(ref h) && pick(h) is { } handler && !_store.IsDisabled(n.Id))
            {
                _handlerNode = n;
                if (handler(e))
                {
                    return true;
                }
            }
            n = up;
        }
        return false;
    }

    /// <summary>
    /// Move focus to <paramref name="n"/> (or nowhere, for <c>default</c>), telling both nodes. Focus shows as
    /// visible when it came from the keyboard, or lands on a text field.
    /// </summary>
    internal void SetFocus(Node n)
    {
        _leaving = 0;
        if (!n.IsAlive || !Contains(n.Id) || !_store.CanHoldFocus(n.Id))
        {
            n = default;
        }

        var old = Focused;
        bool visible = n.IsAlive && (_keyboardFocus || (_store.Ui[n.Id].Flags & UiFlags.Editor) != 0);
        if (n == old)
        {
            _focused = n;
            _focusVisible = visible;
            if (n.IsAlive)
            {
                _store.SetState(n.Id, NodeStates.FocusVisible, visible);
                _store.ShowRing(n.Id, visible);
            }
            return;
        }
        if (old.IsAlive)
        {
            Remember(old);
        }

        _focused = n;
        _focusVisible = visible;
        if (_spaceHeld != default)
        {
            ReleaseSpace();
        }

        using (Reactive.BatchScope())
        {
            Span<int> path = stackalloc int[WithinPath];
            int count = 0;
            if (n.IsAlive)
            {
                count = FocusStatesOn(n, visible, path);
            }

            var tree = _store.Tree;
            for (int i = 0; i < count; i++)
            {
                _withinIds[i] = path[i];
                _withinGens[i] = tree.Generation(path[i]);
            }

            _withinCount = count;

            if (old.IsAlive)
            {
                FocusStatesOff(old, path[..count], count == WithinPath ? n.Id : 0);
            }

            if (old.IsAlive)
            {
                _store.FocusChanged(old.Id, focused: false);
            }

            if (n.IsAlive && n == _focused)
            {
                _store.FocusChanged(n.Id, focused: true);
            }

            if (n == _focused)
            {
                _store.WindowFocus(this, n);
            }
        }
        ResetBlink();
        UpdateTextInput();
        if (old.IsAlive)
        {
            _store.Tree.MarkChanged(old.Id, ChangeMarks.States);
        }

        if (n.IsAlive)
        {
            _store.Tree.MarkChanged(n.Id, ChangeMarks.States);
        }

        _accessDirty = true;
    }

    /// <summary>Takes focus away from whatever has it.</summary>
    public void ClearFocus() => SetFocus(default);

    readonly int[] _withinIds = new int[WithinPath], _withinGens = new int[WithinPath];
    int _withinCount;

    const int Recent = 16;
    readonly int[] _recentIds = new int[Recent], _recentGens = new int[Recent];
    int _recentNext, _recentCount;

    /// <summary>Notes a node that is losing focus, newest last, keeping the last <see cref="Recent"/>.</summary>
    void Remember(Node n)
    {
        _recentIds[_recentNext] = n.Id;
        _recentGens[_recentNext] = n.Gen;
        _recentNext = (_recentNext + 1) % Recent;
        _recentCount = Math.Min(_recentCount + 1, Recent);
    }

    /// <summary>
    /// Returns the node that most recently had focus and still can take it: alive, in the window, not disabled, not
    /// the focused node and not inside <paramref name="outside"/>. A popup returns focus here when its trigger is gone.
    /// </summary>
    internal Node RecentFocus(Node outside)
    {
        var tree = _store.Tree;
        for (int k = 1; k <= _recentCount; k++)
        {
            int at = (_recentNext - k + Recent) % Recent;
            int id = _recentIds[at];
            if (id == _focused.Id || !tree.IsLive(id, _recentGens[at]) || !Contains(id) || !_store.CanFocus(id))
            {
                continue;
            }

            if (outside.IsAlive && _store.Within(id, outside.Id))
            {
                continue;
            }

            return new Node(_store, id, _recentGens[at]);
        }

        return default;
    }

    /// <summary>
    /// The focused node was freed, or left the window: take focus off it and give it to the nearest node it was inside
    /// that can hold it, or to none. Keys and text would otherwise go to a node no one sees. Returns whether focus moved.
    /// </summary>
    bool KeepFocusAttached()
    {
        var held = _focused;
        if (held.IsAlive && Contains(held.Id))
        {
            return false;
        }

        MoveFocusOut(held, 0);
        return true;
    }

    /// <summary>
    /// <paramref name="id"/> is about to leave the window or show something else (a virtual list's row put aside or
    /// given another item): if focus is inside it, focus lets go of it once the lists are settled, unless something
    /// asks for focus first, as a list does to follow its focused item into the row now showing it. Otherwise keys and
    /// text would go on to a node a reused row shows another item in.
    /// </summary>
    internal void Leaving(int id)
    {
        var held = _focused;
        if (!held.IsAlive)
        {
            return;
        }

        var tree = _store.Tree;
        for (int a = held.Id; a != 0; a = tree.Parent(a))
        {
            if (a == id)
            {
                _leaving = id;
                _windowHost?.RequestFrame();
                return;
            }
        }
    }

    /// <summary>
    /// Lets go of focus a row left (see <see cref="Leaving"/>) and of focus on a node no longer in the window. Returns
    /// whether focus moved.
    /// </summary>
    bool SettleFocus()
    {
        int leaving = _leaving;
        _leaving = 0;
        var held = _focused;
        if (leaving != 0 && held.IsAlive)
        {
            var tree = _store.Tree;
            for (int a = held.Id; a != 0; a = tree.Parent(a))
            {
                if (a == leaving)
                {
                    MoveFocusOut(held, leaving);
                    return true;
                }
            }
        }

        return held != default && KeepFocusAttached();
    }

    void MoveFocusOut(Node held, int leaving)
    {
        var tree = _store.Tree;
        Node next = default;
        int i = 0;
        if (leaving != 0)
        {
            while (i < _withinCount && _withinIds[i] != leaving)
            {
                i++;
            }

            i++;
        }

        for (; i < _withinCount; i++)
        {
            int id = _withinIds[i];
            if (id != held.Id && tree.IsLive(id, _withinGens[i]) && Contains(id) && _store.CanFocus(id))
            {
                next = new Node(_store, id, _withinGens[i]);
                break;
            }
        }

        using (Reactive.BatchScope())
        {
            for (int k = 0; k < _withinCount; k++)
            {
                if (tree.IsLive(_withinIds[k], _withinGens[k]))
                {
                    _store.SetState(_withinIds[k], NodeStates.FocusWithin, false);
                }
            }

            _withinCount = 0;
            _focused = default;
            _focusVisible = false;
            if (_spaceHeld != default)
            {
                ReleaseSpace();
            }

            if (held.IsAlive)
            {
                _store.SetState(held.Id, NodeStates.Focused, false);
                _store.SetState(held.Id, NodeStates.FocusVisible, false);
                _store.ShowRing(held.Id, false);
                _store.FocusChanged(held.Id, focused: false);
                tree.MarkChanged(held.Id, ChangeMarks.States);
            }

            _store.WindowFocus(this, default);
        }

        ResetBlink();
        UpdateTextInput();
        _accessDirty = true;
        if (next.IsAlive)
        {
            SetFocus(next);
        }
    }

    bool _focusVisible;
    int _leaving;

    internal bool FocusVisible => _focusVisible && _focused.IsAlive;

    bool _keyboardFocus;
    readonly List<(int Id, int Gen)> _pressed = new();

    const int WithinPath = 64;

    int FocusStatesOn(Node n, bool visible, Span<int> path)
    {
        _store.SetState(n.Id, NodeStates.Focused, true);
        _store.SetState(n.Id, NodeStates.FocusVisible, visible);
        _store.ShowRing(n.Id, visible);
        var tree = _store.Tree;
        int count = 0;
        for (int a = n.Id; a != 0; a = a == _root.Id ? 0 : tree.Parent(a))
        {
            _store.SetState(a, NodeStates.FocusWithin, true);
            if (count < path.Length)
            {
                path[count++] = a;
            }
        }
        return count;
    }

    void FocusStatesOff(Node n, ReadOnlySpan<int> path, int deep)
    {
        _store.SetState(n.Id, NodeStates.Focused, false);
        _store.SetState(n.Id, NodeStates.FocusVisible, false);
        _store.ShowRing(n.Id, false);
        var tree = _store.Tree;
        for (int a = n.Id; a != 0; a = a == _root.Id ? 0 : tree.Parent(a))
        {
            if (path.Contains(a) || deep != 0 && _store.Within(deep, a))
            {
                return;
            }

            _store.SetState(a, NodeStates.FocusWithin, false);
        }
    }

    void ClearPressed()
    {
        foreach (var (id, gen) in _pressed)
        {
            if (_store.Tree.IsLive(id, gen))
            {
                _store.SetState(id, NodeStates.Active, false);
            }
        }

        _pressed.Clear();
    }

    /// <summary>A node was disabled: focus, a held press and pointer capture inside it end.</summary>
    internal void Disabled(int id)
    {
        bool Inside(Node n)
        {
            if (!n.IsAlive)
            {
                return false;
            }

            for (int a = n.Id; a != 0; a = _store.Tree.Parent(a))
            {
                if (a == id)
                {
                    return true;
                }
            }

            return false;
        }
        if (Inside(Focused) && !_store.CanHoldFocus(Focused.Id))
        {
            ClearFocus();
        }

        if (Inside(_spaceHeld))
        {
            ReleaseSpace();
        }

        if (Inside(_capture))
        {
            _capture = default;
        }

        for (int i = _pressed.Count - 1; i >= 0; i--)
        {
            if (Inside(At(_pressed, i)))
            {
                _store.SetState(_pressed[i].Id, NodeStates.Active, false);
                _pressed.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// Tab and Shift+Tab: the next or previous focusable node in tree order, skipping hidden subtrees,
    /// wrapping at either end. Walks the whole tree, which a key press can afford.
    /// </summary>
    void MoveFocus(bool backward) => FocusTabStop(TabTarget(Focused.IsAlive ? Focused.Id : 0, backward));

    /// <summary>
    /// The stop Tab (or Shift+Tab) goes to from <paramref name="current"/> (0 for none): the next or previous in Tab
    /// order, round past either end, within the modal layer that keeps Tab to itself; 0 when there is none.
    /// </summary>
    internal int TabTarget(int current, bool backward)
    {
        var tree = _store.Tree;
        int first = 0, last = 0, before = 0, after = 0;
        bool seen = false;
        int root = _store.HasModals && _store.ModalLayer(_root.Id, ModalMode.TrapFocus, out _) is var layer and not 0 ? layer : _root.Id;
        bool allControls = PlatformConventions.Current.KeyboardReach == KeyboardReach.AllControls;
        if (_store.HasTabMoves)
        {
            var scan = new TabScan { Current = current, AllControls = allControls };
            ScanTabOrder(root, root, ref scan);
            (first, last, before, after, seen) = (scan.First, scan.Last, scan.Before, scan.After, scan.Seen);
        }
        else
        {
            var walk = new TabScan { Current = current };
            if (allControls)
            {
                WalkTabOrder<EveryControl>(root, ref walk);
            }
            else
            {
                WalkTabOrder<TextAndLists>(root, ref walk);
            }

            (first, last, before, after, seen) = (walk.First, walk.Last, walk.Before, walk.After, walk.Seen);
        }

        return !seen ? (backward ? last : first)
            : backward ? (before != 0 ? before : last)
            : (after != 0 ? after : first);
    }

    void WalkTabOrder<TReach>(int root, ref TabScan s)
        where TReach : struct, ITabReach
    {
        var tree = _store.Tree;
        for (int id = root; id != 0;)
        {
            var flags = _store.Ui[id].Flags;
            bool hidden = tree.StyleOf(id).Hidden || _store.IsInert(id, flags);
            bool disabled = (flags & UiFlags.Disabled) != 0;
            bool stop = (flags & (UiFlags.Focusable | UiFlags.NotTabStop)) == UiFlags.Focusable
                && (!disabled || (flags & UiFlags.FocusableDisabled) != 0)
                && TReach.Reaches(this, id, flags);
            if (!hidden && id == s.Current)
            {
                s.Seen = true;
            }
            else if (!hidden && stop)
            {
                if (s.First == 0)
                {
                    s.First = id;
                }

                s.Last = id;
                if (!s.Seen)
                {
                    s.Before = id;
                }
                else if (s.After == 0)
                {
                    s.After = id;
                }
            }
            int next = hidden || disabled ? 0 : tree.FirstChild(id);
            if (next == 0)
            {
                int n = id;
                while (n != root && tree.NextSibling(n) == 0)
                {
                    n = tree.Parent(n);
                }

                next = n == root ? 0 : tree.NextSibling(n);
            }
            id = next;
        }
    }

    interface ITabReach
    {
        static abstract bool Reaches(SignalWindow window, int id, UiFlags flags);
    }

    struct EveryControl : ITabReach
    {
        public static bool Reaches(SignalWindow window, int id, UiFlags flags) => true;
    }

    struct TextAndLists : ITabReach
    {
        public static bool Reaches(SignalWindow window, int id, UiFlags flags) => window.ReachedInTextAndLists(id, flags);
    }

    struct TabScan
    {
        public int Current, First, Last, Before, After;
        public bool Seen, AllControls;
    }

    bool ReachedInTextAndLists(int id, UiFlags flags) =>
        (flags & UiFlags.Editor) != 0
        || _store.AccessOf(id)?.Role is Role.TextField or Role.TextArea or Role.SearchBox or Role.PasswordField or Role.ComboBox
            or Role.List or Role.ListBox or Role.Tree or Role.Table or Role.Grid;

    void ScanTabOrder(int id, int root, ref TabScan s)
    {
        var tree = _store.Tree;
        var flags = _store.Ui[id].Flags;
        bool hidden = tree.StyleOf(id).Hidden || _store.IsInert(id, flags);
        bool disabled = (flags & UiFlags.Disabled) != 0;
        bool stop = (flags & (UiFlags.Focusable | UiFlags.NotTabStop)) == UiFlags.Focusable
            && (!disabled || (flags & UiFlags.FocusableDisabled) != 0)
            && (s.AllControls || ReachedInTextAndLists(id, flags));
        if (!hidden && id == s.Current)
        {
            s.Seen = true;
        }
        else if (!hidden && stop)
        {
            if (s.First == 0)
            {
                s.First = id;
            }

            s.Last = id;
            if (!s.Seen)
            {
                s.Before = id;
            }
            else if (s.After == 0)
            {
                s.After = id;
            }
        }
        if (!hidden && !disabled)
        {
            for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
            {
                if (!_store.TabMoved(c, root))
                {
                    ScanTabOrder(c, root, ref s);
                }
            }
        }

        for (int from = 0, moved; (moved = _store.TabMovedAfter(id, ref from)) != 0;)
        {
            if (_store.TabMoved(moved, root) && _store.TabOpenAbove(moved, root))
            {
                ScanTabOrder(moved, root, ref s);
            }
        }
    }

    void FocusTabStop(int target)
    {
        if (target != 0)
        {
            var node = _store.NodeOf(target);
            SetFocus(node);
            RequestScrollIntoView(node, ScrollAlign.Nearest, animate: false, byUser: true);
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Disposing the window disposes what its component function made (nodes, bindings, effects, timers and key
    /// bindings made inside it) and frees its tree.
    /// </remarks>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_answersHitTest)
        {
            _windowHost?.SetHitTest(null);
        }

        if (_menuBar != null)
        {
            NativeMenus.Closed(this);
        }

        try
        {
            _devtools?.Dispose();
            _owner.Dispose();
        }
        finally
        {
            _store.RemoveWindow(_root.Id);
            _focused = _capture = default;
            _withinCount = 0;
            _leaving = 0;
            _blinkTimer.Cancel();
            _animationTimer.Cancel();
            _barTimer.Cancel();
            _motion.StopAll();
            _store.ClearRestyles(_root.Id);
            DetachAccessibility();
            if (_root.IsAlive)
            {
                _store.FreeSubtree(_root.Id);
            }

            _store.SweepWindowHandlers();
            IdleTrim.Touch();
        }
    }
}
