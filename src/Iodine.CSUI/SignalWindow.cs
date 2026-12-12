using System.Numerics;
using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>
/// Hosts a retained node tree. A frame happens only when an effect marked something stale.
/// <list type="bullet">
/// <item>Layout runs incrementally (clean subtrees hit their layout cache) and only when something
/// changed size, position, text or visibility.</item>
/// <item>A repaint walks the tree into a fresh scene, skipping subtrees whose ink misses the clip.</item>
/// <item>When only box colours changed (a bound background, a border colour, hover), the window keeps
/// last frame's scene and restyles those quads in place: no walk, no ordering, no sort, and the GPU
/// receives just the edited quads.</item>
/// </list>
/// </summary>
public sealed partial class SignalWindow : IDisposable
{
    static int s_nextStamp;

    readonly IRenderHost _host;
    readonly IWindowHost? _windowHost;   // cursor and text input, when the host is a window on screen
    CursorStyle _cursor;
    bool _textInputSynced;
    int _textInputTarget;                // the node text input was started for, or 0
    Bounds _imeArea;                     // where the input method was last told the edited line is
    float _imeCursor;

    readonly Dispatcher _dispatcher = Dispatcher.Current;   // this thread's clock and timers

    // The focused editor's caret, if the last repaint drew one: a quad that blinking restyles in place, and that a
    // caret move moves in place while nothing else changes (what it was painted from is kept to paint it again).
    int _caretQuad = -1;
    Rgba _caretColor;
    bool _caretShown;
    Node _caretEditor;
    Point _caretText;                    // where the editor's text started, scroll applied (logical px)
    float _caretScrollX, _caretScrollY, _caretVisibleWidth, _caretVisibleHeight, _caretFieldX, _caretFieldWidth;
    long _blinkFrom;                     // the caret shows from here for an interval, hides for one, and so on
    long _blinkAt;                       // when the blink timer is set for
    TimerHandle _blinkTimer;             // wakes the loop when the caret next shows or hides
    static readonly Action s_wake = static () => { };

    // Animated images the last repaint drew (their pages), and when the next of their frames is due. One culled
    // away, or in a window not drawing, is not in the scene: it does not play, and costs nothing.
    readonly List<int> _animated = new();
    long _animationDue = long.MaxValue, _animationAt;
    TimerHandle _animationTimer;         // wakes the loop for the next frame, set for _animationAt
    readonly UiStore _store;
    readonly Func<Node> _app;
    Owner _owner;          // a rebuild (hot reload) replaces both
    Node _root;
    readonly Scene _scene = new();
    Size _lastViewport;
    float _lastScale;
    int _stamp;               // this window's last repaint; nodes it drew carry it in UiRecord.PaintStamp
    bool _repaint = true;     // scroll or hover changes that need a full repaint
    bool _disposed;
    // The window's node lists hold a node's index and generation, not a Node: the window knows its store, so
    // half the bytes do. At() makes the handle.
    readonly List<(int Id, int Gen)> _path = new();
    readonly List<(int Id, int Gen)> _downPath = new();   // what was under the pointer at mouse-down: a click needs its node in both
    int _downClicks;
    // The button of a press whose release hasn't been heard yet, or none. Not a MouseButton?: the runtime places a
    // struct field on an eight-byte boundary, and every window was eight bytes larger.
    MouseButton _downButton = NoButton;
    const MouseButton NoButton = (MouseButton)byte.MaxValue;
    Node _focused;     // gets keys and text first; default (or freed) when nothing has focus
    Node _capture;     // a press began on it and is still held: it gets every pointer move

    // Every interactive node the last repaint drew, in paint order (so outermost first), with its bounds
    // clipped by its ancestors as drawn. Hit testing scans these rather than walking the tree: they are
    // the nodes on screen, so a list of 10,000 rows costs only the rows in view, read in order.
    Hitbox[] _hits = new Hitbox[64];
    int _hitCount;

    struct Hitbox
    {
        public int Id, Gen;          // the node, in this window's store
        public Bounds Bounds;        // logical px; in its layer's space when transformed
        public Bounds Mask;          // logical px, in the window: what the clips around it left
        public Matrix3x2 Inverse;    // when transformed: window device px to its layer's device px
        public bool Transformed;
        public int Layer;            // when in a live layer: the scene layer it was drawn in, to follow it when it moves
        public uint Clip;            // when in a live layer: the exact clip it was drawn inside, or 0
    }

    // Overlays met while painting, painted after the rest: node, parent origin, inherited text style, priority.
    readonly List<(int Id, Point Origin, TextStyle Style, int Priority, bool NoHits)> _deferred = new();
    int _overlayNow;   // the overlay being painted now, which must not defer itself again
    readonly Canvas _canvas = new();
    List<(int Id, int Gen)> _hovered = new(), _hoveredSpare = new(), _paintHovered = new();
    Point _mouse = new(-1, -1);
    Point _hoverMouse = new(-1, -1);   // where hover was last worked out (by a repaint or a mouse move)

    public TextSystem Text => _host.Text;
    public FrameStats LastStats { get; private set; }
    public Scene Scene => _scene;
    public Node Root => _root;

    /// <summary>The node with focus, or <c>default</c>.</summary>
    public Node Focused => _focused.IsAlive ? _focused : default;

    NativeMenuBar? _menuBar;

    /// <summary>
    /// The menus of this window: across the top of the screen on macOS while the window is active (or until another
    /// window with menus is), at the top of the window on Windows. Items act on this window. Null for none; on Linux,
    /// and on hosts that are not an OS window, the bar is kept but not shown.
    /// </summary>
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

    /// <summary>Whether the OS window is the active one (as last told by a <see cref="WindowFocusEvent"/>).</summary>
    public bool IsWindowFocused { get; private set; } = true;

    /// <summary>Where cut, copy and paste go: the host's clipboard if it has one, else one of the window's own.</summary>
    public IClipboard Clipboard { get; set; }

    /// <summary>
    /// How long a text caret shows, then hides. It shows solid again after any key, click or edit. Zero
    /// keeps it solid. A blink restyles one quad and the GPU receives just that quad.
    /// </summary>
    public TimeSpan CaretBlinkInterval { get; set; } = TimeSpan.FromMilliseconds(530);

    bool NeedsLayout => !_store.Tree.IsLayoutValid(_root.Id);
    bool NeedsRepaint => _repaint || (_store.Ui[_root.Id].Flags & UiFlags.PaintDirty) != 0;
    /// <summary>Whether <see cref="Draw"/> has anything to do: something changed, the caret blinks, or something animates.</summary>
    public bool IsDirty => Changed || Animator.Current.HasActive;

    bool CaretMovedHere => _store.MovedCaret.IsAlive && Contains(_store.MovedCaret.Id);

    bool Changed => CaretMovedHere || NeedsLayout || NeedsRepaint || _host.LogicalSize != _lastViewport || _host.ScaleFactor != _lastScale || _store.HasRestyles(_root.Id) || BlinkDue || BarsDue || AtlasStale || _store.StatesQueued || _hoverStale || AnimationDue || _scrollRequests.Count > 0;

    // The atlas generation the kept scene's glyph and path sprites come from. Once the atlas is emptied (to
    // make room, by this window or another sharing the text system), the scene must be painted again.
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
        // A window on the platform keeps the theme in step with the OS, from its first build on.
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

    /// <summary>Run the root function under a new owner and make what it returns this window's tree.</summary>
    void Build()
    {
        Node root = default;
        _owner = Reactive.Root(owner =>
        {
            root = _app();
            return owner;
        });
        _store.Share(root);
        _root = root;
        _store.Tree.MarkDirty(root.Id);
        _store.AddWindow(root.Id, this);
        // A node that asked for focus while the tree was being built gets it now, if it is in this tree.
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

        _owner.Dispose();
        _store.RemoveWindow(_root.Id);
        _focused = _capture = default;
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
        Build();
        _hoverStale = true;
        _repaint = true;
        _lastViewport = default;   // lays the new tree out
        if (_access != null)
        {
            _access = null;   // made again for the new tree on the next request
        }

        if (_accessBridge != null)
        {
            _accessBridge.SendAll();
            _accessDirty = true;
        }
        _windowHost?.RequestFrame();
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

    /// <summary>Repaint the whole window on the next frame instead of restyling what changed.</summary>
    public void InvalidatePaint() => _repaint = true;

    /// <summary>Run the component function once and mount its tree.</summary>
    public static SignalWindow Mount(IRenderHost host, Func<Node> app) => new(host, app);

    /// <summary>
    /// Bring the window up to date: run animations, lay out and paint or restyle what changed, and present. Returns
    /// whether anything was drawn. A screen reader, if one is reading the window, hears of what changed.
    /// </summary>
    [ThreadStatic] static long t_framesDrawn, t_framesRun;
    internal static long FramesDrawn => t_framesDrawn;
    internal static long FramesRun => t_framesRun;

    public bool Draw()
    {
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

        return drew;
    }

    /// <summary>Nodes whose states or base style changed get their style, so layout and paint see it.</summary>
    void ResolveQueued()
    {
        if (_store.StatesQueued)
        {
            _store.ResolveStates();
        }

        _store.FlushTextWrites();
        // A transitioned property given a new value shows where it was, and starts moving from there; then all
        // that run move to now (after, so a move never writes over a value just given).
        if (_store.TransitionsQueued && _store.StartTransitions(_dispatcher.Now))
        {
            _windowHost?.RequestFrame();
        }
    }

    bool DrawFrame()
    {
        IdleTrim.Touch();
        // Animations move first, in one batch, so this frame shows where they are now. While any still
        // move, the host draws again next frame; then the window goes back to drawing only on change.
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

        if (!Changed)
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
            // A row given another item has run its bindings: one with state styles is resolved now, not a frame late.
            if (_store.StatesQueued)
            {
                ResolveQueued();
            }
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
                // Virtual lists learn their rows' real heights from layout; where those differ from what
                // was assumed, the lists move their rows (and maybe make more) and are laid out again.
                for (int pass = 0; virtualLists && pass < 3 && MeasureVirtualLists(); pass++)
                {
                    _store.BeginTextPass();
                    UpdateVirtualLists(vp);
                    ResolveQueued();
                    FlexLayout.Compute(tree, _root.Id, vp);
                }
                // Bindings that read laid-out boxes (BoundsIn) run now, and what they change is laid out in this
                // frame: a tab indicator never shows a frame behind its tab.
                for (int pass = 0; _store.HasLayoutWatches && pass < 3 && _store.UpdateLayoutWatches(); pass++)
                {
                    ResolveQueued();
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
                // A repaint works hover out afresh from the pointer; a restyled frame must too (a click moves
                // the pointer without a mouse move). Handlers don't fire for this, as they don't on repaint.
                UpdateHover(fireHandlers: false);
                if (_store.StatesQueued)
                {
                    // Hover restyled a node with state styles: one that moves things is laid out now.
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
                    // The atlas filled and was emptied while painting: sprites drawn before then are gone, so
                    // paint again into the emptied atlas. A frame that cannot fit even then is too much for it.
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
        // Text input follows focus; the first frame settles it for whatever had focus at mount.
        if (!_textInputSynced)
        {
            UpdateTextInput();
        }

        return true;
    }

    // Whether the last repaint drew every focus ring's quad, clear where none shows, so Tab can move a ring in
    // place: while a ring shows in this window. The first ring to show, and the last to go, repaint.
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
            // Fixed boxes new to layout get effects, which is what sends a node down the paint path that places them.
            foreach (var (id, gen) in placed)
            {
                if (_store.Tree.IsLive(id, gen))
                {
                    _store.EffectsRef(id);
                }
            }

            placed.Clear();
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
            // Not drawn by the last repaint (new, hidden, or outside the clip): the next repaint draws it as it is.
            if (ui.PaintStamp != _stamp)
            {
                continue;
            }

            if ((ui.Flags & UiFlags.Effects) != 0)
            {
                // A faded or moved node drawn through its own layer: rewrite the layer. Without one, repaint.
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
                    Painter.FillOutline(ref q, o, st.CornerRadii, scale);
                    _scene.RestyleQuad(ui.Outline - 1, q);
                }
                else if (ui.Outline == 0 && !o.Color.IsTransparent)
                {
                    return false;   // none drawn: repaint to draw it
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
            return;   // only its opacity changed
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

    bool _hoverStale;   // a live layer moved: what is under the pointer is worked out again next frame

    // Inside a live layer, what may be skipped as out of sight, in the live layer's own space: only clips inside
    // the layer, which move with it.
    Bounds _cull = Bounds.Infinite;

    void PaintNode(int id, Point parentOrigin, Bounds mask, TextStyle ts, float scale)
    {
        // Paint adds no nodes or styles, so references into the store stay valid for the whole walk.
        var tree = _store.Tree;
        ref readonly var st = ref tree.StyleOf(id);
        if (st.Hidden)
        {
            return;
        }

        ref readonly var box = ref tree.Box(id);
        var at = new Point(parentOrigin.X + box.X, parentOrigin.Y + box.Y);
        // A node with effects, and a fixed box (which layout gives effects), take the longer way: the way every other
        // node takes, thousands a frame in a long list, tests nothing more than it did before either existed.
        if ((_store.Ui[id].Flags & UiFlags.Effects) != 0)
        {
            PaintWithEffects(id, parentOrigin, in st, in box, at, mask, ts, scale);
            return;
        }
        // Skip a subtree that cannot draw inside the clip. Its nodes keep an older stamp, so hit
        // testing and restyling leave them alone until a repaint draws them.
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
            // Untransformed, as nearly every node is: the ink in device px tested against the mask in registers
            // (Offset, Scale and Intersects in full, without the struct copies that send them through the stack).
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
        // A fixed box is placed in the window, whatever holds it (as an overlay painted now its origin is the window's).
        if (st.Position == Position.Fixed && id != _overlayNow)
        {
            at = new Point(box.X, box.Y);
        }

        var b = new Bounds(at.X, at.Y, box.Width, box.Height);
        bool noHits = _noHits;   // a pass-through node sets it for its subtree; put back after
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
            _deferred.Add((id, parentOrigin, ts, fx.OverlayPriority, _noHits));   // inside a pass-through node, it passes the pointer too
            return EffectsDone;
        }
        if (fx.PassThrough || fx.Inert)
        {
            _noHits = true;   // PaintNode puts it back once the subtree is drawn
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

    // Out of line, as are PaintEffects and PaintLive: inlined into PaintNode, the walk every repaint makes, they slow it down.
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
        // Its outline or focus ring, over what it holds and outside its own clip.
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
        // An interactive node leaves a hitbox, and hover follows it (like GPUI's hit test after prepaint).
        bool hovered = false;
        if (!_noHits && _store.IsInteractive(id, in st))
        {
            var hit = new Hitbox { Id = id, Gen = tree.Generation(id), Mask = mask.Scale(1f / scale) };
            if (_scene.InLiveLayer)
            {
                // Kept in its layer's space with its exact clips, so it follows the layer when that moves.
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
            // Content moved under a still pointer: the state style shows next frame.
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
        // A box whose colour is bound or changes on hover keeps a quad even while transparent, so a
        // change can be restyled in place instead of repainting.
        bool own = (ui.Flags & UiFlags.OwnBackground) != 0;
        var background = _store.BackgroundOf(in ui, in st);
        ui.Quad = Painter.PaintBox(_scene, st, background, b, mask, scale, hovered,
            reserve: own || st.HoverBackground.HasValue || (ui.Flags & UiFlags.StateStyled) != 0);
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
        // Inside a live layer, the window's mask stays as it came from outside, since the layer moves under it:
        // the box clips exactly, in the layer's space, and culls by where it is drawn now, which moves with it.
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
                // Rounded corners clip what the box holds exactly, as does any clip under a turned layer.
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
            }
            for (int c = first; c != 0; c = tree.NextSibling(c))
            {
                PaintNode(c, origin, cmask, cts, scale);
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

    // Inside a live layer, a box that clips culls what it holds to its inside, kept until it is done.
    readonly Stack<Bounds> _cullStack = new();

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
                    // Rounded corners, or an image larger than its box, clip to the box.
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
                        // Clipped to its box exactly, in the layer's space, since the window's mask does not move with it.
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
            // Sort this wave by priority, keeping tree order among equals (insertion sort: a handful).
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
                // A fixed box's own box is in the window: what holds it adds nothing.
                if (_store.Tree.StyleOf(id).Position == Position.Fixed)
                {
                    origin = default;
                }

                if (fx.Snap)
                {
                    // Moved, not resized, to stay inside the window (the left and top edges win).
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
            // Ordered over all of the field's inside, so a move within it can move the quad and keep its order.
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
            _windowHost.StartTextInput(area, cursor);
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

    // ---------------------------------------------------------------- input

    /// <summary>
    /// All interactive nodes under the point, outermost first, where the last repaint drew them: the
    /// hitboxes it left. Rows scrolled out of view, or drawn by an earlier repaint only, left none.
    /// A node freed since is still listed; callers check each node as they reach it, since a handler
    /// can free nodes further along the path.
    /// </summary>
    void HitTest(Point p, List<(int Id, int Gen)> path) => HitTest(p, path, _lastScale);

    Node At(List<(int Id, int Gen)> list, int i) { var (id, gen) = list[i]; return new Node(_store, id, gen); }

    /// <summary>
    /// The path is the topmost hitbox under the point (the last painted) and those of its ancestors under it: a
    /// sibling or an overlay drawn over a node keeps the pointer from it.
    /// </summary>
    void HitTest(Point p, List<(int Id, int Gen)> path, float scale)
    {
        path.Clear();
        var hits = _hits;
        // A modal layer that blocks the pointer: only it, and the node it lets the pointer reach, are hit.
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
        // The path ends at the layer (or reached node) the top hit is in: nothing above it hears the pointer.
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

    // The root a hit is under, of the modal layer and the node outside it the pointer reaches: that one's id, or 0.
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
        // Hover is recomputed against the bounds from the last paint. Handlers are outside code that
        // may add or free nodes, so every step re-checks its node and never holds a store reference.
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
            // A path is a handful of nodes deep, so a linear search is the cheapest membership test.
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
        // Before the first layout the target has no bounds to place the input method by: settle after the frame.
        _textInputSynced = !NeedsLayout;
        if (!_textInputSynced)
        {
            return;
        }

        var tree = _store.Tree;
        int target = 0;
        var focused = Focused;
        if (focused.IsAlive && (_store.Ui[focused.Id].Flags & UiFlags.Editor) != 0)
        {
            target = focused.Id;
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
        _windowHost.StartTextInput(_imeArea, 0);
        // An editor's repaint then puts the area on the caret's line.
        if ((_store.Ui[target].Flags & UiFlags.Editor) != 0)
        {
            _repaint = true;
        }
    }

    /// <summary>
    /// Deliver input. Handlers run inside one reactive batch. Returns whether anything took the event:
    /// a key or text handler that returned true, a field, Tab moving focus, or a pointer event over an
    /// interactive node. An app can give keys nobody took to its own shortcuts.
    /// </summary>
    public bool Dispatch(InputEvent e)
    {
        using var _ = Reactive.BatchScope();
        _handlerNode = default;
        IdleTrim.Touch();
        try { return DispatchEvent(e); }
        catch (Exception error)
        {
            // A handler of a node inside an error boundary threw: the boundary shows its fallback.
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

    bool DispatchEvent(InputEvent e)
    {
        if ((_inspecting || InspectorShortcut != null) && InspectorEvent(e))
        {
            return true;
        }
        // InputEvent is a hand-written union: this switch calls its TryGetValue overloads and boxes nothing.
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

    // The innermost node the last hit test found under the pointer.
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
        // A caret shows only in the active window.
        if (Focused.IsAlive && (_store.Ui[Focused.Id].Flags & UiFlags.Editor) != 0) { _repaint = true; ResetBlink(); }
        // A press can't be held across a switch to another window: end any drag the release won't reach.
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
            // Focus goes to the innermost focusable node pressed, or nowhere, unless a node that keeps focus comes first.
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
            // What was pressed is active until the button comes up.
            ClearPressed();
            foreach (var (id, gen) in _path)
            {
                if (_store.Tree.IsLive(id, gen) && (_store.Ui[id].Flags & UiFlags.StateStyled) != 0 && !_store.IsDisabled(id))
                {
                    _store.SetState(id, NodeStates.Active, true);
                    _pressed.Add((id, gen));
                }
            }
            // The innermost field or pointer-move listener pressed captures the pointer until release.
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
        // A disabled node that keeps focus (FocusableWhenDisabled) takes no keys: they go on to its ancestors.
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
        // Key bindings, then the nodes' own key handlers.
        if (MatchBindings(k))
        {
            return true;
        }

        if (Bubble(k, static h => h.KeyDown))
        {
            return true;
        }
        // Then the nodes hearing keys from anywhere in the window (a popup's Escape).
        if (_store.WindowKey(this, k))
        {
            return true;
        }
        // What no handler took, the window's defaults get, as Tab does. A focused node with a click handler takes
        // Enter and Space, as a native button does: Enter clicks it, Space clicks it when let go (as it goes down, for
        // one that says PressOnKeyDown), and a held key clicks once. Its own key handler comes first, so a node can
        // give Enter another meaning.
        focused = Focused;   // a handler may have moved focus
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

    Signal<bool>? _accessKeysShown;

    /// <summary>
    /// Gets a value indicating whether access keys show: while Alt is held, where the platform uses access keys. Read in
    /// a binding, it follows the key, so a label can underline its access key only then.
    /// </summary>
    public bool AccessKeysShown => (_accessKeysShown ??= new Signal<bool>(false)).Value;

    void ShowAccessKeys(bool on)
    {
        if (_accessKeysShown is { } shown && (!on || PlatformConventions.Current.AccessKeys))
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
        && (key == Key.Enter || _store.AccessOf(id)?.Role != Role.Link);   // a link follows on Enter, as a native one does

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

    // The node Space went down on: pressed (its Active styles on) until Space comes up, focus moves or it is disabled.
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
        _focused = n;
        _focusVisible = visible;
        if (_spaceHeld != default)
        {
            ReleaseSpace();   // Space held on a node it leaves presses nothing
        }

        using (Reactive.BatchScope())
        {
            // The states first, all of them, so a handler that moves focus on starts from states that match. FocusWithin goes
            // on up the new focus's path, where the nodes holding both already have it, then off up the old one's as far as
            // the first node holding the new: switched off and on, each of those with states would be resolved again.
            Span<int> path = stackalloc int[WithinPath];
            int count = 0;
            if (n.IsAlive)
            {
                count = FocusStatesOn(n, visible, path);
            }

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
            _store.Tree.MarkChanged(old.Id, ChangeMarks.States);   // its focused state, for the accessibility tree
        }

        if (n.IsAlive)
        {
            _store.Tree.MarkChanged(n.Id, ChangeMarks.States);
        }

        _accessDirty = true;
    }

    /// <summary>Take focus away from whatever has it.</summary>
    public void ClearFocus() => SetFocus(default);

    // Whether the focused node's focus came from a key (or it is a text field), as its FocusVisible state says.
    bool _focusVisible;

    internal bool FocusVisible => _focusVisible && _focused.IsAlive;

    // Whether the last input was a key (focus moved by it shows a ring) or the pointer (it doesn't).
    bool _keyboardFocus;
    readonly List<(int Id, int Gen)> _pressed = new();

    const int WithinPath = 64;   // the nodes of the new focus's path kept to stop the old one's at; deeper is checked by walking

    // Focus on the node: Focused, FocusVisible, and FocusWithin on it and the nodes holding it, noted in path (as many as fit).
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

    // Focus off the node, and FocusWithin off it and the nodes holding it, up to the first that holds the new focus too:
    // one in path, or, past a full path, one found holding deep by walking up from it.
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
        // A modal layer that traps focus: Tab goes round its stops only.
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
            for (int id = root; id != 0;)
            {
                // Hidden and disabled subtrees are skipped whole; a node focusable when disabled stays a stop itself.
                var flags = _store.Ui[id].Flags;
                bool hidden = tree.StyleOf(id).Hidden || _store.IsInert(id, flags);
                bool disabled = (flags & UiFlags.Disabled) != 0;
                bool stop = (flags & (UiFlags.Focusable | UiFlags.NotTabStop)) == UiFlags.Focusable
                    && (!disabled || (flags & UiFlags.FocusableDisabled) != 0)
                    && (allControls || ReachedInTextAndLists(id, flags));
                if (!hidden && id == current)
                {
                    seen = true;   // where Tab moves from, a stop or not
                }
                else if (!hidden && stop)
                {
                    if (first == 0)
                    {
                        first = id;
                    }

                    last = id;
                    if (!seen)
                    {
                        before = id;
                    }
                    else if (after == 0)
                    {
                        after = id;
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

        return !seen ? (backward ? last : first)
            : backward ? (before != 0 ? before : last)
            : (after != 0 ? after : first);
    }

    // Where Tab is going from, and the stops around it, as the walk finds them.
    struct TabScan
    {
        public int Current, First, Last, Before, After;
        public bool Seen, AllControls;
    }

    bool ReachedInTextAndLists(int id, UiFlags flags) =>
        (flags & UiFlags.Editor) != 0
        || _store.AccessOf(id)?.Role is Role.TextField or Role.TextArea or Role.SearchBox or Role.ComboBox
            or Role.List or Role.ListBox or Role.Tree or Role.Table or Role.Grid;

    // Tab order with subtrees moved after other nodes (TabOrderAfter): tree order, except that a moved subtree is passed
    // over where it sits and walked right after its anchor and what the anchor holds. Recursive, as a key press affords;
    // the loop above is the same walk when nothing is moved.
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

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_menuBar != null)
        {
            NativeMenus.Closed(this);
        }

        _devtools?.Dispose();
        _owner.Dispose();
        _store.RemoveWindow(_root.Id);
        _focused = _capture = default;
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

        IdleTrim.Touch();   // a closed window may leave the arrays mostly empty: trim once things go quiet
    }
}
