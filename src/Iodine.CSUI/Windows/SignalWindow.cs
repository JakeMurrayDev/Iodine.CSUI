using System.Numerics;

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
public sealed partial class SignalWindow : IDisposable, IWindowContent
{
    static int s_nextStamp;

    readonly IRenderHost _host;
    readonly IWindowHost? _windowHost;
    CursorStyle _cursor;
    bool _textInputSynced;
    int _textInputVersion;
    TextInputKind _textInputKind;
    TextTraits _textInputTraits;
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
    bool _closesHost;
    bool _answersHitTest;
    readonly List<(int Id, int Gen)> _path = new();
    const MouseButton NoButton = (MouseButton)byte.MaxValue;
    readonly FocusManager _focus;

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

        /// <summary>Whether it only keeps presses from what is under it, as a screen that leaves does.</summary>
        public bool Blocks;

        /// <summary>Whether it is there for the presses alone, as that of a filled bar is: the wheel, a drop and a drag of the window go through it.</summary>
        public bool Bar;
    }

    readonly List<(int Id, Point Origin, TextStyle Style, int Priority, bool NoHits, CornerCurve Curve)> _deferred = new();
    int _overlayNow;
    Bounds _paintedWindow;
    readonly Canvas _canvas = new();
    List<(int Id, int Gen)> _hovered = new(), _hoveredSpare = new(), _paintHovered = new();
    readonly List<(int Id, int Gen)> _hoverTold = new();
    bool _hoverRecheck;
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
    public Node Focused => _focus.Focused;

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

    bool Changed => _store.Graph.HasCrossThreadWrites || CaretMovedHere || NeedsLayout || NeedsRepaint || _host.LogicalSize != _lastViewport || _host.ScaleFactor != _lastScale || HostInsets != InsetsNow || _store.HasRestyles(_root.Id) || BlinkDue || BarsDue || AtlasStale || _store.StatesQueued || _hoverStale || AnimationDue || _streamDue || _scrollRequests.Count > 0;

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
        _focus = new FocusManager(this, _store);
        _app = app;
        if (host is PlatformWindow)
        {
            Themes.FollowSystem();
            Preferences.FollowSystem();
            Power.FollowSystem();
        }

        if (host is PlatformWindow platform)
        {
            platform.Content = this;
            IdleTrim.FollowSystem();
        }

        Clipboard = host as IClipboard ?? new LocalClipboard();
        if (HostInsets is var insets && insets != default)
        {
            _covering = new(insets);
        }

        ColorsNow = HostColors;
        host.Prepare(Themes.AppNow.CornerCurve);
        Build();
        if (_disposed)
        {
            return;
        }

        host.Prepare(_store.CurveOf(_root.Id) ?? CornerCurve.Circular);
        if (host is PlatformWindow { Accessibility: { } access })
        {
            AttachAccessibility(access);
        }
    }

    /// <summary>
    /// Run the root function under a new owner and make what it returns this window's tree. A root function that throws
    /// leaves nothing behind: what it made is disposed and freed, and the error goes on. So does one that closes the window, or
    /// has it built again, which is then the tree that stays.
    /// </summary>
    void Build()
    {
        int build = ++_builds;
        var owner = _store.Graph.CreateRoot();
        var built = _store.BuildWindow(owner, (Window: this, App: _app), static a =>
        {
            var made = a.App();
            var store = made.Store;
            var root = store.RootFor(made);
            store.StartTextColor(root);
            store.StartCurve(root);
            Reactive.Bind(root, static () => Preferences.TextScale, static (n, scale) => n.Store.TakeTextScale(n.Id, scale));
            var theme = store.ThemeStartedAt(made);
            Reactive.Bind(a.Window, () => (theme.IsDisposed ? Themes.App : theme.Value).WindowBackground, static (w, c) => w.SetBackground(c));
            Reactive.Bind(a.Window, static () => Themes.WindowAppearance, static (w, appearance) => w._windowHost?.SetAppearance(appearance));
            return root;
        });
        if (_disposed || build != _builds)
        {
            var thrown = default(Thrown);
            _store.Discard(owner, built, ref thrown);
            thrown.Throw();
            return;
        }

        Install(owner, built);
    }

    /// <summary>How often the tree was built, or begun: a build that finds it moved on isn't the last any more.</summary>
    int _builds;

    /// <summary>The colour shown where the tree draws nothing, in an opaque window: its root's theme's background.</summary>
    internal Rgba Background { get; private set; }

    void SetBackground(Rgba color)
    {
        Background = color;
        _host.SetBackground(color);
    }

    /// <summary>Has the host let go of GPU memory: what the last frame did without, or all that the next one can make again.</summary>
    internal void LetGo(bool all) => _host.LetGo(all);

    /// <summary>Show a failed rebuild's error in the window, so the window stays whole until the next rebuild.</summary>
    void BuildFailed(Exception error)
    {
        var owner = _store.Graph.CreateRoot();
        Install(owner, _store.BuildWindow(owner, error, static e => UI.Div().SizeFull().P(16).Bg(new Rgba(0.35f, 0.05f, 0.05f, 1))
            .Child(UI.Text("The window's root function threw while hot reload rebuilt it:\n" + e.Message)
                .TextColor(Rgba.White))));
    }

    void Install(Owner owner, Node root)
    {
        _owner = owner;
        if (_store.Graph.Serving.IsDisposed)
        {
            _store.Graph.Serving = owner;
        }

        _store.Share(root);
        _root = root;
        _store.Tree.MarkDirty(root.Id);
        _store.AddWindow(root.Id, this);
        if (InsetsNow != default)
        {
            _store.InsetsChanged(root);
        }

        _store.TellJoined();
        TakePendingFocus();
    }

    /// <summary>Whether the window's tree is there, and not on its way out.</summary>
    internal bool HasTree => !_owner.IsDisposed;

    /// <summary>
    /// This window's tree goes, with the preview of a drag begun in it, which was made last. What an app keeps and reads from now
    /// on joins another window, if one is open.
    /// </summary>
    void DisposeTree(ref Thrown thrown)
    {
        if (_store.Graph.Serving.Equals(_owner))
        {
            _store.Graph.Serving = _store.AnotherWindow(this)?._owner ?? default;
        }

        if (_dndActive)
        {
            EndDnd(ref thrown);
        }

        _dndSource = default;
        _owner.DisposeInto(ref thrown);
    }

    /// <summary>Gives focus to the node waiting for it, once it is in this window. Returns whether focus moved.</summary>
    internal bool TakePendingFocus()
    {
        var pending = _store.PendingFocus;
        if (pending == default || (pending.IsAlive && !Contains(pending.Id)))
        {
            return false;
        }

        _store.PendingFocus = default;
        if (!pending.IsAlive)
        {
            return false;
        }

        if (pending.IsFocused)
        {
            _focus.Stay();
            return false;
        }

        SetFocus(pending);
        return true;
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

        Exception? error;
        var graph = _store.Graph;
        graph.BatchDepth++;
        try { error = BuildAgain(); }
        finally { graph.BatchDepth--; }

        try { graph.FlushQueued(); }
        catch (Exception e) { error = error == null ? e : new AggregateException(error, e); }

        if (!_disposed)
        {
            _hoverStale = true;
            _repaint = true;
            _lastViewport = default;
            _access = null;
            if (_accessBridge != null)
            {
                _accessBridge.SendAll();
                _accessDirty = true;
            }

            _windowHost?.RequestFrame();
        }

        if (error != null)
        {
            _ = Diagnostics.Handled(error);
        }
    }

    /// <summary>
    /// Takes the old tree down and builds the new one, and returns what went wrong. It is a batch: what reads something the old
    /// tree kept finds the new one there. What goes may close the window or have it built again itself: then that is done.
    /// </summary>
    Exception? BuildAgain()
    {
        int builds = _builds;
        var thrown = default(Thrown);
        DisposeTree(ref thrown);
        var error = thrown.Error?.SourceException;
        if (_disposed || builds != _builds)
        {
            return error;
        }

        _store.RemoveWindow(_root.Id);
        DropPresses();
        _focus.Reset();
        _motion.StopAll();
        _store.ClearRestyles(_root.Id);
        if (_root.IsAlive)
        {
            _store.FreeSubtree(_root.Id);
        }

        _path.Clear();
        _hovered.Clear();
        _hoverTold.Clear();
        _scrollRequests.Clear();
        _waitingScrolls = 0;
        _inspected = default;
        _picking = _inspecting;
        try { Build(); }
        catch (Exception e)
        {
            error = error == null ? e : new AggregateException(error, e);
            if (!_disposed && _owner.IsDisposed)
            {
                BuildFailed(error);
            }
        }

        return error;
    }

    internal bool Contains(int id)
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
        var held = _focus.Held;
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

    /// <summary>
    /// Spawns a foreground asynchronous task bound to this window's lifetime.
    /// </summary>
    /// <param name="work">The asynchronous work, given an <see cref="AsyncContext"/>.</param>
    /// <returns>A handle that cancels the task when cancelled, disposed, or when this window closes.</returns>
    public TaskHandle Spawn(Func<AsyncContext, Task> work)
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(SignalWindow), "Iodine: Cannot spawn a task on a disposed window.");
        }

        return AsyncRunner.Start(_dispatcher, _owner, CancellationToken.None, work);
    }

    /// <summary>
    /// Spawns a value-returning foreground asynchronous task bound to this window's lifetime.
    /// </summary>
    /// <typeparam name="T">The type of the task's result.</typeparam>
    /// <param name="work">The asynchronous work, given an <see cref="AsyncContext"/>.</param>
    /// <returns>A handle that exposes the task and cancels it when cancelled, disposed, or when this window closes.</returns>
    public TaskHandle<T> Spawn<T>(Func<AsyncContext, Task<T>> work)
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(SignalWindow), "Iodine: Cannot spawn a task on a disposed window.");
        }

        return AsyncRunner.Start(_dispatcher, _owner, CancellationToken.None, work);
    }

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

    /// <summary>Opens a window with an app's content in it, which gets the window's input and frames and goes as the window closes.</summary>
    /// <remarks>
    /// <para>Call <see cref="Platform.Run"/> once the first is open. Every window may be opened this way, and each closed by its
    /// own button, by <see cref="PlatformWindow.Close"/> or by <see cref="Dispose"/>, from its content's own handlers, builders
    /// and cleanups too. However it closes, its content is disposed before the <see cref="PlatformWindow.Closed"/> handlers
    /// the app adds are called. One still open after <see cref="Platform.Quit"/> closes as <see cref="Platform.Run"/> returns.</para>
    /// <para>If <paramref name="app"/> throws, the window closes again and the error goes on.</para>
    /// <para>To draw in a window some other way, make a <see cref="PlatformWindow"/>, <see cref="Mount"/> the content in it, and
    /// pass its events on.</para>
    /// </remarks>
    /// <param name="options">The window's title, size and place, the limits on its size, and how it looks.</param>
    /// <param name="app">The component function that builds the tree, given the window, for its title bar, its dialogs, or to close it.</param>
    /// <param name="text">The fonts the window draws with; <see langword="null"/> for those of the windows open already, or the system's own while none is.</param>
    /// <returns>The window's content. <see cref="PlatformWindow"/> is the window.</returns>
    /// <exception cref="InvalidOperationException">
    /// The caller isn't the platform's thread, or on macOS isn't the main thread, or SDL or WebGPU couldn't make the window.
    /// </exception>
    public static SignalWindow Open(WindowOptions options, Func<PlatformWindow, Node> app, TextSystem? text = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(app);
        var platform = new PlatformWindow(options, text ?? SharedText);
        return Fill(platform, () => app(platform));
    }

    static TextSystem? s_firstText;

    /// <summary>
    /// The fonts a window opened without any draws with: those of the windows open already, or the system's own. Those are made once
    /// and kept, for the windows opened after the last has closed.
    /// </summary>
    internal static TextSystem SharedText => Platform.SharedText ?? (s_firstText ??= TextSystem.CreateDefault());

    /// <summary>Puts content in a window just made, and keeps the two together from then on.</summary>
    internal static SignalWindow Fill(IOpenWindow host, Func<Node> app)
    {
        SignalWindow? content = null;
        bool closed = false;
        host.Closed += () =>
        {
            closed = true;
            Platform.Emptied(host);
            try { content?.Dispose(); }
            catch (Exception error) when (Diagnostics.Handled(error)) { }
        };
        try { content = new SignalWindow(host, app) { _closesHost = true }; }
        catch
        {
            host.Dispose();
            throw;
        }

        if (closed)
        {
            content.Dispose();
            return content;
        }

        Platform.Filled(host);
        host.Input += e => content.Dispatch(e);
        host.Frame += () => content.Draw();
        return content;
    }

    /// <summary>Gets the window on the screen that the content is in.</summary>
    /// <value>The window, or <see langword="null"/> for content in a host that is none, such as a test's.</value>
    public PlatformWindow? PlatformWindow => _host as PlatformWindow;

    /// <inheritdoc />
    /// <remarks>
    /// Disposing the window disposes what its component function made (nodes, bindings, effects, timers and key
    /// bindings made inside it) and frees its tree. One made by <see cref="Open"/> closes the window it is in.
    /// </remarks>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Profile?.Dispose();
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
            var thrown = default(Thrown);
            DisposeTree(ref thrown);
            thrown.Throw();
        }
        finally
        {
            _store.RemoveWindow(_root.Id);
            DropPresses();
            _focus.Reset();
            _blinkTimer.Cancel();
            _animationTimer.Cancel();
            _animated.Clear();
            WatchStreams(null);
            (_imagesShown, _imagesShownBefore) = (_imagesShownBefore, _imagesShown);
            LeaveImages(_host.Text.Images);
            _barTimer.Cancel();
            _restTimer.Cancel();
            _motion.StopAll();
            _store.ClearRestyles(_root.Id);
            DetachAccessibility();
            if (_root.IsAlive)
            {
                _store.FreeSubtree(_root.Id);
            }

            if (_textClient != null)
            {
                _textClient = null;
                _windowHost?.EditText(null);
            }

            KeepScreenOn(false);
            if (_host is PlatformWindow platform)
            {
                platform.Content = null;
            }

            _store.SweepWindowHandlers();
            IdleTrim.OnWindowClosed(_store);
            if (_closesHost)
            {
                ((IOpenWindow)_host).Close();
            }
        }
    }
}
