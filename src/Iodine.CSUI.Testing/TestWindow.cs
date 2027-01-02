using System.Runtime.ExceptionServices;
using System.Text;

using Iodine.CSUI;
using Iodine.CSUI.Rendering;

namespace Iodine.CSUI.Testing;

/// <summary>
/// A host for tests: lays out and paints every frame on the CPU and skips the GPU. It keeps what the window asked of
/// it (the cursor, whether text input is on, frames requested) and a clipboard of its own.
/// </summary>
/// <param name="text">The text system that shapes the window's text.</param>
/// <param name="size">The window's size, in logical pixels.</param>
/// <param name="scale">The number of device pixels to a logical pixel.</param>
public sealed class TestHost(TextSystem text, Size size, float scale) : IRenderHost, IWindowHost, IClipboard
{
    Size _size = size;

    /// <inheritdoc />
    public Size LogicalSize => _size;

    /// <inheritdoc />
    public float ScaleFactor => scale;

    /// <inheritdoc />
    public WindowInsets Insets { get; internal set; }

    /// <inheritdoc />
    public ScreenColors ScreenColors { get; internal set; } = ScreenColors.Standard;

    internal bool NativeGlass { get; set; }

    bool IWindowHost.HasNativeGlass => NativeGlass;

    internal bool NativeKeyboard { get; set; }

    bool IWindowHost.TakeKeyboard(bool toEdit)
    {
        bool had = NativeKeyboard;
        NativeKeyboard = false;
        return had;
    }

    /// <summary>What a screen reader may find of the system's own views, and what the app calls each, or null while the host has no say in it.</summary>
    internal Dictionary<NativeItem, string?>? HeardNatives { get; set; }

    bool IWindowHost.HearNative(NativeItem item, bool heard, string? label)
    {
        if (HeardNatives is not { } all)
        {
            return false;
        }

        all.Remove(item);
        if (heard)
        {
            all.Add(item, label);
        }

        return heard;
    }

    /// <inheritdoc />
    public TextSystem Text => text;

    /// <inheritdoc />
    /// <remarks>Nothing is drawn: the frame was laid out and painted into the scene on the CPU. <see cref="TestWindow.Picture"/> draws it.</remarks>
    internal GpuFrameStats Present(Scene scene)
    {
        Presentations++;
        Scene = scene;
        return default;
    }

    GpuFrameStats IRenderHost.Present(Scene scene) => Present(scene);

    void IRenderHost.SetBackground(Rgba color) => _background = color;

    static readonly Lock s_gate = new();
    static GpuContext? s_gpu;

    Rgba? _background;
    HeadlessHost? _drawn;

    /// <summary>The last frame the window painted.</summary>
    internal Scene? Scene { get; private set; }
    internal long Presentations { get; private set; }

    /// <summary>Draws the last frame on the GPU. Tests on every thread share one GPU context, a picture at a time.</summary>
    internal Picture Draw()
    {
        lock (s_gate)
        {
            if (_drawn is null)
            {
                try { s_gpu ??= GpuContext.CreateHeadless(); }
                catch (Exception e) { throw new InvalidOperationException("Iodine: There is no GPU to draw a picture with: " + e.Message, e); }
                _drawn = new HeadlessHost(s_gpu, text, _size, scale);
            }

            if (_background is { } color)
            {
                ((IRenderHost)_drawn).SetBackground(color);
            }

            _drawn.Present(Scene!);
            return new Picture((int)(_size.Width * scale), (int)(_size.Height * scale), _drawn.ReadPixels(), scale);
        }
    }

    /// <summary>The streams the scene draws, each once.</summary>
    internal List<ImageStream> Streams()
    {
        var streams = new List<ImageStream>();
        for (int i = 0; i < Scene!.ImageCount; i++)
        {
            if (text.Images.StreamOn((int)Scene.SortedImages[i].Texture) is { } stream && !streams.Contains(stream))
            {
                streams.Add(stream);
            }
        }

        return streams;
    }

    internal void Resize(Size to)
    {
        if (to != _size)
        {
            Close();
            _size = to;
        }
    }

    internal void Close()
    {
        lock (s_gate)
        {
            _drawn?.Dispose();
            _drawn = null;
        }
    }

    /// <summary>Gets the pointer's shape the window last asked for.</summary>
    /// <value>The cursor. The default is <see cref="CursorStyle.Auto"/>.</value>
    public CursorStyle Cursor { get; private set; } = CursorStyle.Auto;

    /// <summary>Gets a value indicating whether typed text and an input method are on: a field or a text handler has focus.</summary>
    /// <value><see langword="true"/> if text input is on; otherwise, <see langword="false"/>.</value>
    public bool TextInput { get; private set; }

    internal int TextInputsStarted { get; private set; }

    /// <summary>Gets how many times the window asked for another frame (animation, a caret, a drag preview).</summary>
    /// <value>The number of frames requested.</value>
    public int FramesRequested { get; private set; }

    /// <summary>Gets or sets the host's clipboard: what was last cut or copied.</summary>
    /// <value>The clipboard's text, or <see langword="null"/> if nothing was.</value>
    public string? ClipboardText
    {
        get => _clipboardText;
        set
        {
            _clipboardText = value;
            ClipboardItems = [];
        }
    }

    string? _clipboardText;

    /// <inheritdoc />
    public void SetCursor(CursorStyle cursor) => Cursor = cursor;

    /// <summary>Gets a value indicating whether something the window shows needs the screen to stay on.</summary>
    /// <value><see langword="true"/> if a node that shows was made with <c>KeepScreenOn</c>; otherwise, <see langword="false"/>.</value>
    public bool KeepsScreenOn { get; private set; }

    void IWindowHost.KeepScreenOn(bool on) => KeepsScreenOn = on;

    /// <summary>How many times the window said that the node under a pointer at rest is another.</summary>
    internal int PointerStales { get; private set; }

    bool IWindowHost.AsksPointer => true;

    void IWindowHost.PointerStale() => PointerStales++;

    /// <summary>Whether the system picks up what can leave the app and asks for nodes' menus, as iOS does.</summary>
    internal bool TakesHolds { get; set; }

    /// <summary>Whether the host has system menus. Without them, as on Linux, a node's menu is the app's to draw.</summary>
    internal bool ShowsMenus { get; set; } = true;

    /// <summary>The menus the window had shown.</summary>
    internal List<(SystemMenu Menu, Point At)> Menus { get; } = [];

    bool IWindowHost.TakesHolds => TakesHolds;

    bool IWindowHost.ShowsMenus => ShowsMenus;

    bool IWindowHost.ShowMenu(SystemMenu menu, Point at)
    {
        if (ShowsMenus)
        {
            Menus.Add((menu, at));
        }

        return ShowsMenus;
    }

    /// <inheritdoc />
    public void StartTextInput(Bounds area, float cursor = 0)
    {
        TextInputsStarted += TextInput ? 0 : 1;
        TextInput = true;
    }

    /// <inheritdoc />
    public void StopTextInput() => TextInput = false;

    /// <inheritdoc />
    public void RequestFrame() => FramesRequested++;

    /// <summary>Gets what the window answers when its host asks whether a press at a point drags the window.</summary>
    /// <value>The window's hit test, set once a node drags the window, or <see langword="null"/> if none has.</value>
    public Func<Point, WindowRegion>? HitTest { get; private set; }

    /// <inheritdoc />
    public void SetHitTest(Func<Point, WindowRegion>? test) => HitTest = test;

    /// <summary>Gets what the clipboard holds besides its text, by MIME type: what the app last put there with <see cref="IClipboard.Set"/>.</summary>
    /// <value>The items, text included; empty after text alone was set.</value>
    public IReadOnlyList<ClipboardItem> ClipboardItems { get; private set; } = [];

    string? IClipboard.GetText() => ClipboardText;

    void IClipboard.SetText(string text) => ClipboardText = text;

    void IClipboard.Set(params ReadOnlySpan<ClipboardItem> items)
    {
        _clipboardText = null;
        foreach (var item in items)
        {
            if (ClipboardItem.IsText(item.MimeType))
            {
                _clipboardText = item.GetString();
                break;
            }
        }

        ClipboardItems = items.ToArray();
    }

    byte[]? IClipboard.Get(string mimeType)
    {
        foreach (var item in ClipboardItems)
        {
            if (string.Equals(item.MimeType, mimeType, StringComparison.OrdinalIgnoreCase))
            {
                return item.Data.ToArray();
            }
        }

        return ClipboardItem.IsText(mimeType) && ClipboardText is { } text ? System.Text.Encoding.UTF8.GetBytes(text) : null;
    }

    IReadOnlyList<string> IClipboard.Formats =>
        ClipboardItems.Count > 0 ? [.. ClipboardItems.Select(static i => i.MimeType)] : ClipboardText is null ? [] : new[] { ClipboardItem.TextType };
}

/// <summary>Where a pointer goes: a node's center, an accessibility node's center, or a point in the window.</summary>
/// <param name="Point">The point in the window, in logical pixels.</param>
public readonly record struct Target(Point Point)
{
    /// <summary>Converts a point in the window to a target.</summary>
    /// <param name="p">The point, in logical pixels.</param>
    /// <returns>The target at the point.</returns>
    public static implicit operator Target(Point p) => new(p);

    /// <summary>Converts a node to a target at its center, where it is drawn.</summary>
    /// <param name="n">The node.</param>
    /// <returns>The target at the node's center, or at that of its first line for a part of some text that goes on over several.</returns>
    public static implicit operator Target(Node n) => new(n.MiddleInWindow);

    /// <summary>Converts an accessibility node to a target at its center, where it is drawn.</summary>
    /// <param name="n">The accessibility node.</param>
    /// <returns>The target at the node's center.</returns>
    public static implicit operator Target(AccessNode n) => n.Node.IsAlive ? n.Node : new Target(new Point(n.Bounds.X + n.Bounds.Width / 2, n.Bounds.Y + n.Bounds.Height / 2));
}

/// <summary>
/// An app in a window for tests: no GPU and no OS window, time that moves only when the test says, and input given the
/// way a person gives it: <c>Click(Get(Role.Button, "Save"))</c>, <c>Type("hello")</c>, <c>Key("secondary-s")</c>.
/// </summary>
/// <remarks>
/// <para>Every input goes through the window's real hit testing, focus and key routing, and is followed by a frame.
/// Queries read the accessibility tree, so a test finds what a screen reader would.</para>
/// <para>A window belongs to its thread, and a thread's store, graph and dispatcher outlive one test: run each test in
/// <see cref="Run(Action)"/>, which gives it a thread of its own on manual time.</para>
/// <para>A text system shapes on one thread at a time, and tests run on many: each window borrows one that no other
/// window holds, and gives it back when disposed, so fonts load once per thread that needs them, not per test. A borrowed
/// one comes with its atlases emptied, so what a window draws into them, and when they fill, doesn't depend on which tests
/// drew before it.</para>
/// </remarks>
public sealed class TestWindow : IDisposable
{
    static readonly System.Collections.Concurrent.ConcurrentBag<TextSystem> SpareText = new();
    TextSystem? _borrowed;

    /// <summary>Runs a test on a thread of its own, with a fresh store and graph and manual time.</summary>
    /// <param name="test">The test.</param>
    /// <remarks>An exception the test throws is rethrown here. The thread's dispatcher shuts down when the test ends, so
    /// work another thread still has for it is cancelled rather than left waiting. The thread's theme is made before the test
    /// starts, so a test that compares <see cref="Reactive.LiveCounts"/> before and after a window counts the window's own.</remarks>
    public static void Run(Action test) => Run(() => { test(); return 0; });

    /// <summary>
    /// Runs a test as <see cref="Run(Action)"/> does, returning what it returns:
    /// <c>var tree = TestWindow.Run(() => new TestWindow(App).Snapshot());</c>.
    /// </summary>
    /// <typeparam name="T">The type of what the test returns.</typeparam>
    /// <param name="test">The test.</param>
    /// <returns>What the test returned.</returns>
    /// <remarks>Nodes and windows belong to the test's thread, which has ended by then: return plain values. An
    /// exception the test throws is rethrown here.</remarks>
    public static T Run<T>(Func<T> test)
    {
        ExceptionDispatchInfo? error = null;
        T result = default!;
        var thread = new Thread(() =>
        {
            try
            {
                Dispatcher.Current.UseManualTime();
                PlatformConventions.Current = Conventions;
                _ = Themes.App;
                result = test();
            }
            catch (Exception e) { error = ExceptionDispatchInfo.Capture(e); }
            finally { Dispatcher.Current.Shutdown(); }
        }, 16 << 20);
        thread.Start();
        thread.Join();
        error?.Throw();
        return result;
    }

    /// <summary>Gets or sets the conventions <see cref="Run(Action)"/> gives each test's thread.</summary>
    /// <value>The conventions. The default is the running platform's, with Tab reaching every control, as when macOS's
    /// keyboard navigation setting is on, so a test runs the same on every machine of a platform.</value>
    /// <remarks>A test sets <see cref="PlatformConventions.Current"/> itself to try others.</remarks>
    public static PlatformConventions Conventions { get; set; } =
        PlatformConventions.For(PlatformConventions.RunningPlatform) with { KeyboardReach = KeyboardReach.AllControls };

    Point _pointer = new(-1, -1);
    Point[] _fingers = [];

    /// <summary>Initializes a new instance of the <see cref="TestWindow"/> class.</summary>
    /// <param name="app">The function that builds the app's root node.</param>
    /// <param name="size">The window's size in logical pixels, or <see langword="null"/> for 1280 × 800.</param>
    /// <param name="scale">The number of device pixels to a logical pixel.</param>
    /// <param name="text">The text system to shape with, or <see langword="null"/> to borrow one no other window holds, with
    /// its atlases emptied.</param>
    /// <remarks>The app is mounted and its first frame drawn.</remarks>
    public TestWindow(Func<Node> app, Size? size = null, float scale = 2f, TextSystem? text = null)
        : this(h => SignalWindow.Mount(h, app), size, scale, text, scheduler: null) { }

    TestWindow(Func<TestHost, SignalWindow> mount, Size? size, float scale, TextSystem? text, DeterministicScheduler? scheduler)
    {
        AsyncScheduler = scheduler;
        if (text is null)
        {
            if (SpareText.TryTake(out var spare))
            {
                spare.EmptyAtlases();
                text = _borrowed = spare;
            }
            else
            {
                text = _borrowed = TextSystem.CreateDefault();
            }
        }

        Host = new TestHost(text, size ?? new Size(1280, 800), scale);
        try
        {
            Window = mount(Host);
            Draw();
        }
        catch
        {
            AsyncScheduler?.Dispose();
            AsyncScheduler = null;
            if (_borrowed is { } borrowed) { _borrowed = null; SpareText.Add(borrowed); }
            throw;
        }
    }

    /// <summary>
    /// Creates a test window with a seeded <see cref="DeterministicScheduler"/> attached before the component function
    /// runs, so even initial <see cref="UI.Spawn(Func{AsyncContext, Task})"/> and <see cref="Resource{T}"/> loads are
    /// deterministically scheduled.
    /// </summary>
    /// <param name="app">The function that builds the app's root node.</param>
    /// <param name="seed">The random seed controlling continuation and background task ordering.</param>
    /// <param name="size">The window's size in logical pixels, or <see langword="null"/> for 1280 × 800.</param>
    /// <param name="scale">The number of device pixels to a logical pixel.</param>
    /// <param name="text">The text system to shape with, or <see langword="null"/> to borrow one.</param>
    /// <returns>The test window, with its first frame drawn and <see cref="AsyncScheduler"/> installed.</returns>
    public static TestWindow Deterministic(Func<Node> app, int seed, Size? size = null, float scale = 2f, TextSystem? text = null)
    {
        var scheduler = new DeterministicScheduler(seed);
        scheduler.Attach(Dispatcher.Current);
        return new TestWindow(h => SignalWindow.Mount(h, app), size, scale, text, scheduler);
    }

    /// <summary>Tests a window that code under test mounts itself, given the host: <c>Attach(h => new MyApp(h).Window)</c>.</summary>
    /// <param name="mount">The function that mounts the window on the host.</param>
    /// <param name="size">The window's size in logical pixels, or <see langword="null"/> for 1280 × 800.</param>
    /// <param name="scale">The number of device pixels to a logical pixel.</param>
    /// <param name="text">The text system to shape with, or <see langword="null"/> to borrow one no other window holds, with
    /// its atlases emptied.</param>
    /// <returns>The test window, with its first frame drawn.</returns>
    public static TestWindow Attach(Func<IRenderHost, SignalWindow> mount, Size? size = null, float scale = 2f, TextSystem? text = null) =>
        new(h => mount(h), size, scale, text, scheduler: null);

    /// <summary>Gets the host the window draws on.</summary>
    /// <value>The test host.</value>
    public TestHost Host { get; }

    /// <summary>Gets the window under test.</summary>
    /// <value>The signal window.</value>
    public SignalWindow Window { get; }

    /// <summary>Gets the dispatcher of the test's thread, which holds its manual time.</summary>
    /// <value>The current thread's dispatcher.</value>
    public Dispatcher Dispatcher => Dispatcher.Current;

    /// <summary>Gets the deterministic async scheduler attached to this test window, or <see langword="null"/> if not enabled.</summary>
    /// <value>The scheduler, or <see langword="null"/>.</value>
    public DeterministicScheduler? AsyncScheduler { get; private set; }

    /// <summary>
    /// Installs a seeded <see cref="DeterministicScheduler"/> on this test window's dispatcher so foreground
    /// continuations and background tasks execute in deterministic, replayable interleavings.
    /// </summary>
    /// <param name="seed">The random seed controlling continuation and background task ordering.</param>
    /// <returns>This test window.</returns>
    public TestWindow UseDeterministicAsync(int seed)
    {
        AsyncScheduler?.Dispose();
        var scheduler = new DeterministicScheduler(seed);
        scheduler.Attach(Dispatcher);
        AsyncScheduler = scheduler;
        return this;
    }

    /// <summary>Runs up to <paramref name="steps"/> pending async continuations or background tasks and draws a frame.</summary>
    /// <param name="steps">The maximum number of scheduled items to execute.</param>
    /// <returns>This test window.</returns>
    /// <exception cref="InvalidOperationException"><see cref="UseDeterministicAsync"/> has not been called on this window.</exception>
    public TestWindow StepAsync(int steps = 1)
    {
        var scheduler = AsyncScheduler ?? throw new InvalidOperationException("Iodine: Call UseDeterministicAsync(seed) before stepping deterministic async work.");
        scheduler.Step(steps);
        return Draw();
    }

    /// <summary>Runs all pending deterministic async continuations and background tasks until idle, then draws a frame.</summary>
    /// <param name="maxSteps">The safety limit on executed steps.</param>
    /// <returns>This test window.</returns>
    /// <exception cref="InvalidOperationException"><see cref="UseDeterministicAsync"/> has not been called on this window.</exception>
    public TestWindow RunAsyncUntilIdle(int maxSteps = 10_000)
    {
        var scheduler = AsyncScheduler ?? throw new InvalidOperationException("Iodine: Call UseDeterministicAsync(seed) before running deterministic async work.");
        scheduler.RunUntilIdle(maxSteps);
        return Draw();
    }

    /// <summary>Gets the focused node.</summary>
    /// <value>The focused node, or <c>default</c> if nothing has focus.</value>
    public Node Focused => Window.Focused;

    /// <summary>Gets where the pointer is.</summary>
    /// <value>The pointer's position in the window, in logical pixels; (-1, -1) before any pointer input.</value>
    public Point Pointer => _pointer;

    /// <summary>Gets or sets what points: the mouse, a finger or a pen.</summary>
    /// <value>The kind of pointer each press, move and release says it is. The default is <see cref="PointerKind.Mouse"/>.</value>
    /// <remarks>A finger scrolls what it drags and picks things up by a long press:
    /// <c>w.Press(card).Advance(TimeSpan.FromMilliseconds(500))</c>.</remarks>
    public PointerKind PointerKind { get; set; }

    /// <summary>Draws a frame if anything changed.</summary>
    /// <returns>This test window.</returns>
    /// <remarks>Input and <see cref="Advance"/> do this already.</remarks>
    public TestWindow Draw()
    {
        Window.Draw();
        Check();
        return this;
    }

    /// <summary>Gives the window another size and draws a frame, as when a person drags its edge.</summary>
    /// <param name="size">The window's size, in logical pixels.</param>
    /// <returns>This test window.</returns>
    /// <remarks>
    /// To check a layout at every width, and that focus, scrolling and what is selected last through each:
    /// <c>for (int x = 1200; x >= 320; x -= 8) { w.Resize(new Size(x, 800)); … }</c>.
    /// </remarks>
    public TestWindow Resize(Size size)
    {
        Host.Resize(size);
        return Draw();
    }

    /// <summary>Gets what the system covers of the window, as <see cref="SetInsets"/> last set it.</summary>
    /// <value>The insets, in logical pixels. The default is none, as on a desktop.</value>
    public WindowInsets Insets => Host.Insets;

    /// <summary>Covers the window's edges as a phone does, with its bars, notch and on-screen keyboard, and draws a frame.</summary>
    /// <param name="insets">What the system covers from now on, in logical pixels.</param>
    /// <returns>This test window.</returns>
    /// <remarks>
    /// An app that fits a phone: <c>w.Resize(new Size(402, 874)).SetInsets(new WindowInsets(new Edges(62, 0, 34, 0), 0))</c>.
    /// The keyboard comes up as <c>w.SetInsets(w.Insets with { Keyboard = 336 })</c>; nothing raises it when a field takes focus.
    /// To check what shows on its way, set it a step at a time.
    /// </remarks>
    public TestWindow SetInsets(WindowInsets insets)
    {
        Host.Insets = insets;
        return Draw();
    }

    /// <summary>Puts the window on a screen that shows more colors, or has another headroom, and draws a frame.</summary>
    /// <param name="colors">What the screen can show from now on, as a window that asked for it all is told.</param>
    /// <returns>This test window.</returns>
    /// <remarks>
    /// A phone that shows a photo brighter than white: <c>w.SetScreenColors(new(IsWide: true, Headroom: 4, MostHeadroom: 8))</c>.
    /// Pictures are still in sRGB.
    /// </remarks>
    public TestWindow SetScreenColors(ScreenColors colors)
    {
        Host.ScreenColors = colors;
        return Draw();
    }

    /// <summary>
    /// Gets or sets a value indicating whether each step ends by checking the framework's own bookkeeping, as
    /// <see cref="SignalWindow.CheckInvariants"/> does, and that the app's layout rules settled
    /// (<see cref="SignalWindow.LayoutProblem"/>).
    /// </summary>
    /// <value><see langword="true"/>, the default, to check after every frame a step draws; <see langword="false"/> for a
    /// benchmark, where the check, which reads every record, would be most of what is timed.</value>
    public static bool ChecksInvariants { get; set; } = true;

    bool _measuring;

    void Check()
    {
        if (ChecksInvariants && !_measuring)
        {
            Window.CheckInvariants();
            if (Window.LayoutProblem is { } problem)
            {
                throw new InvalidOperationException("Iodine: " + problem);
            }
        }
    }

    /// <summary>
    /// Checks that a step repeated until it is warm allocates no more than <paramref name="budget"/> bytes on the UI
    /// thread, drawing included, and throws saying how much it did.
    /// </summary>
    /// <param name="step">What to repeat, given the number of times it ran before: a hover, a scroll, a write to a signal.
    /// Let it do something each time, such as <c>i => w.Hover(rows[i % 2])</c>.</param>
    /// <param name="budget">The most bytes one step may allocate, on average.</param>
    /// <param name="steps">How many steps to measure, after at least as many, and 400 ms of them, to warm up.</param>
    /// <returns>This test window.</returns>
    /// <remarks>
    /// <para>A frame is drawn after each step if anything changed. Find nodes before the check, not in the step:
    /// <see cref="Get"/> and <see cref="Tree"/> make the accessibility tree, and <see cref="Key(string)"/> reads its
    /// text.</para>
    /// <para>Garbage is collected before the steps are measured, so a step whose caches a collection empties is found
    /// out.</para>
    /// <para>The step is compiled as your tests are, and a Debug build can allocate where a Release build doesn't. Steps
    /// over the budget are measured again, up to twice, since other threads can be counted in now and then.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">The steps allocated more.</exception>
    public TestWindow CheckAllocations(Action<int> step, long budget = 0, int steps = 60)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentOutOfRangeException.ThrowIfNegative(budget);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(steps);
        long bytes;
        Allocation.Allocating allocating;
        _measuring = true;
        try
        {
            Action<int> act = i => { step(i); Window.Draw(); };
            bytes = Allocation.Measure(act, Allocation.WarmUp(act, steps), steps, budget * steps, out allocating);
        }
        finally { _measuring = false; }

        Check();
        return bytes <= budget * steps ? this : throw new InvalidOperationException(FormattableString.Invariant(
            $"Iodine: {steps} steps allocated {bytes:N0} bytes, {bytes / (double)steps:N0} each, where {budget:N0} were allowed: {allocating.Steps} of them did, the first {allocating.First:N0} bytes."));
    }

    /// <summary>Moves time on in frames of 1/60 s: due timers run, animations step, and each frame is drawn, as on a display.</summary>
    /// <param name="time">How long to move time on.</param>
    /// <returns>This test window.</returns>
    public TestWindow Advance(TimeSpan time)
    {
        var d = Dispatcher;
        long end = d.Now + Dispatcher.Ticks(time), frame = Dispatcher.Ticks(TimeSpan.FromSeconds(1.0 / 60));
        while (d.Now < end)
        {
            d.UseManualTime(Math.Min(end, d.Now + frame));
            d.RunDue();
            Window.Draw();
            Check();
        }
        return this;
    }

    /// <summary>Gets the accessibility tree as of now.</summary>
    /// <value>The accessibility tree.</value>
    /// <remarks>A frame is drawn first if anything changed.</remarks>
    public AccessTree Tree
    {
        get
        {
            Window.Draw();
            Check();
            return Window.Accessibility();
        }
    }

    /// <summary>Finds the one accessibility node with a role and, if given, a name.</summary>
    /// <param name="role">The role.</param>
    /// <param name="name">The name, or <see langword="null"/> for any.</param>
    /// <param name="exact">Whether the name must match whole; otherwise it matches a part of the node's name.</param>
    /// <returns>The node.</returns>
    /// <exception cref="InvalidOperationException">No node matches, or several do; the message holds the tree.</exception>
    public AccessNode Get(Role role, string? name = null, bool exact = true) => Tree.Get(role, name, exact);

    /// <summary>Finds the one accessibility node with a role and, if given, a name, if there is one.</summary>
    /// <param name="role">The role.</param>
    /// <param name="name">The name, or <see langword="null"/> for any.</param>
    /// <param name="exact">Whether the name must match whole; otherwise it matches a part of the node's name.</param>
    /// <returns>The node, or <see langword="null"/> if none matches.</returns>
    /// <exception cref="InvalidOperationException">Several nodes match; the message holds the tree.</exception>
    public AccessNode? Query(Role role, string? name = null, bool exact = true) => Tree.Query(role, name, exact);

    /// <summary>Finds every accessibility node with a role and, if given, a name.</summary>
    /// <param name="role">The role.</param>
    /// <param name="name">The name, or <see langword="null"/> for any.</param>
    /// <param name="exact">Whether the name must match whole; otherwise it matches a part of the node's name.</param>
    /// <returns>The nodes, in tree order.</returns>
    public IReadOnlyList<AccessNode> QueryAll(Role role, string? name = null, bool exact = true) => Tree.QueryAll(role, name, exact);

    /// <summary>Finds the one accessibility node with a name, whatever its role.</summary>
    /// <param name="text">The name.</param>
    /// <param name="exact">Whether the name must match whole; otherwise it matches a part of the node's name.</param>
    /// <returns>The node.</returns>
    /// <exception cref="InvalidOperationException">No node matches, or several do; the message holds the tree.</exception>
    public AccessNode GetByText(string text, bool exact = true) => Tree.GetByText(text, exact);

    /// <summary>Writes the accessibility tree as text, one node a line, for snapshot tests and failure messages.</summary>
    /// <returns>The tree as text.</returns>
    public string Snapshot() => Tree.Dump();

    /// <summary>Draws the window on the GPU and reads the picture back.</summary>
    /// <returns>The window as it looks now.</returns>
    /// <exception cref="InvalidOperationException">The machine has no GPU to draw with.</exception>
    /// <remarks>A frame is painted first if anything changed. Nothing else a test window does needs a GPU.</remarks>
    public Picture Picture()
    {
        Draw();
        return Host.Draw();
    }

    /// <summary>Measures how well each node's text stands out from what is drawn behind it.</summary>
    /// <returns>The contrast of every node with text showing, where it is least, in tree order.</returns>
    /// <exception cref="InvalidOperationException">The machine has no GPU to draw with.</exception>
    /// <remarks>
    /// It reads what is drawn, so a background that comes from a binding, a state, a gradient or a picture counts as it
    /// looks. A shadow or a dimming drawn over the text isn't counted. Placeholders and the text of disabled controls are
    /// measured too, and so is what shows behind a modal dialog; icons aren't. The window is drawn several times for it, and an
    /// <see cref="ImageStream"/> it shows stands still meanwhile: a frame written then waits.
    /// </remarks>
    public IReadOnlyList<TextContrast> TextContrasts()
    {
        var reached = Tree;
        var all = Window.AccessibilityOfAll();
        var texts = Window.TextDrawn();
        var streams = Host.Streams();
        foreach (var stream in streams)
        {
            stream.Reading.Enter();
        }

        try
        {
            return TextContrast.Measure(all, reached, texts, Host.Scene!, Host.Draw);
        }
        finally
        {
            foreach (var stream in streams)
            {
                stream.Reading.Exit();
            }
        }
    }

    /// <summary>Checks that all the text showing stands out from what is behind it, and throws naming what doesn't.</summary>
    /// <param name="minimum">The least contrast to accept. WCAG 2.2 asks 4.5, or 3 for text of 24 px and more.</param>
    /// <returns>This test window.</returns>
    /// <exception cref="InvalidOperationException">Some text has less contrast, or the machine has no GPU to draw with.</exception>
    /// <remarks>Disabled controls are let off, as in WCAG, behind a modal dialog too. For other exceptions, filter <see cref="TextContrasts"/>.</remarks>
    public TestWindow CheckContrast(double minimum = 4.5)
    {
        static bool Enabled(AccessNode? node) => node is null || ((node.States & AccessStates.Disabled) == 0 && Enabled(node.Parent));

        var faint = TextContrasts().Where(t => t.Ratio < minimum && Enabled(t.Node)).ToList();
        if (faint.Count > 0)
        {
            throw new InvalidOperationException(FormattableString.Invariant($"Iodine: The text of {faint.Count} nodes has a contrast below {minimum}:1.\n") + string.Join('\n', faint));
        }

        return this;
    }

    /// <summary>Moves the pointer to a target, as a hover.</summary>
    /// <param name="target">Where the pointer goes.</param>
    /// <param name="modifiers">The modifier keys held.</param>
    /// <returns>This test window.</returns>
    public TestWindow Hover(Target target, Modifiers modifiers = Modifiers.None)
    {
        _pointer = target.Point;
        Window.Dispatch(new MouseMoveEvent(_pointer, modifiers, PointerKind));
        return Draw();
    }

    /// <summary>Presses and releases a mouse button over a target.</summary>
    /// <param name="target">Where the pointer goes.</param>
    /// <param name="button">The mouse button.</param>
    /// <param name="modifiers">The modifier keys held.</param>
    /// <param name="count">The number of clicks: 2 for a double click, 3 for a triple click.</param>
    /// <returns>This test window.</returns>
    public TestWindow Click(Target target, MouseButton button = MouseButton.Left, Modifiers modifiers = Modifiers.None, int count = 1)
    {
        Hover(target, modifiers);
        for (int i = 1; i <= count; i++)
        {
            Window.Dispatch(new MouseDownEvent(_pointer, button, modifiers, i, PointerKind));
            Window.Dispatch(new MouseUpEvent(_pointer, button, modifiers, PointerKind));
        }
        return Draw();
    }

    /// <summary>Double-clicks the left mouse button over a target.</summary>
    /// <param name="target">Where the pointer goes.</param>
    /// <returns>This test window.</returns>
    public TestWindow DoubleClick(Target target) => Click(target, count: 2);

    /// <summary>Presses a mouse button over a target and holds it.</summary>
    /// <param name="target">Where the pointer goes.</param>
    /// <param name="button">The mouse button.</param>
    /// <param name="modifiers">The modifier keys held.</param>
    /// <returns>This test window.</returns>
    public TestWindow Press(Target target, MouseButton button = MouseButton.Left, Modifiers modifiers = Modifiers.None)
    {
        Hover(target, modifiers);
        Window.Dispatch(new MouseDownEvent(_pointer, button, modifiers, Pointer: PointerKind));
        return Draw();
    }

    /// <summary>Lets go of a mouse button where the pointer is.</summary>
    /// <param name="button">The mouse button.</param>
    /// <param name="modifiers">The modifier keys held.</param>
    /// <returns>This test window.</returns>
    public TestWindow Release(MouseButton button = MouseButton.Left, Modifiers modifiers = Modifiers.None)
    {
        Window.Dispatch(new MouseUpEvent(_pointer, button, modifiers, PointerKind));
        return Draw();
    }

    /// <summary>Presses on one target, moves to another with a frame for each move, and lets go: a drag and drop, a drag selection, or a drag-scroll.</summary>
    /// <param name="from">Where the press goes.</param>
    /// <param name="to">Where the pointer is let go.</param>
    /// <param name="steps">The number of moves between them.</param>
    /// <param name="modifiers">The modifier keys held.</param>
    /// <returns>This test window.</returns>
    public TestWindow Drag(Target from, Target to, int steps = 8, Modifiers modifiers = Modifiers.None)
    {
        Press(from, modifiers: modifiers);
        var a = from.Point;
        for (int i = 1; i <= steps; i++)
        {
            float t = i / (float)steps;
            _pointer = new Point(a.X + (to.Point.X - a.X) * t, a.Y + (to.Point.Y - a.Y) * t);
            Window.Dispatch(new MouseMoveEvent(_pointer, modifiers, PointerKind));
            Draw();
        }
        return Release(modifiers: modifiers);
    }

    /// <summary>Scrolls over a target, as a trackpad's precise delta.</summary>
    /// <param name="target">Where the pointer goes.</param>
    /// <param name="dy">How far to scroll down, in logical pixels: toward the end when positive.</param>
    /// <param name="dx">How far to scroll across, in logical pixels: to the right when positive, whichever way the view reads.</param>
    /// <returns>This test window.</returns>
    public TestWindow Wheel(Target target, float dy, float dx = 0)
    {
        Hover(target);
        Window.Dispatch(new ScrollWheelEvent(_pointer, new Point(-dx, -dy), Precise: true));
        return Draw();
    }

    /// <summary>Pinches over a target: two fingers touch, move by each factor in turn, and lift.</summary>
    /// <param name="target">Where the pointer is.</param>
    /// <param name="scales">The factor each move scales by: above 1 spreading the fingers, below 1 pinching them.</param>
    /// <returns>This test window.</returns>
    public TestWindow Pinch(Target target, params ReadOnlySpan<float> scales)
    {
        Hover(target);
        Window.Dispatch(new PinchEvent(_pointer, 1, PinchPhase.Began));
        foreach (float scale in scales)
        {
            Window.Dispatch(new PinchEvent(_pointer, scale, PinchPhase.Changed));
            Draw();
        }

        Window.Dispatch(new PinchEvent(_pointer, 1, PinchPhase.Ended));
        return Draw();
    }

    /// <summary>Puts a finger down on a target. Each finger presses on its own, so several can be down at once.</summary>
    /// <param name="finger">The finger's number, as a platform counts them: from 1, the lowest that is free.</param>
    /// <param name="target">Where the finger lands.</param>
    /// <param name="count">The click count: 2 for the second tap of a double tap.</param>
    /// <returns>This test window.</returns>
    /// <remarks>End it with <see cref="TouchUp"/>. <see cref="Press"/> with <see cref="PointerKind"/> set to touch is one finger that the platform reports as the pointer.</remarks>
    public TestWindow TouchDown(byte finger, Target target, int count = 1)
    {
        FingerAt(finger) = target.Point;
        Window.Dispatch(new MouseDownEvent(target.Point, MouseButton.Left, Modifiers.None, count, PointerKind.Touch) { PointerId = finger });
        return Draw();
    }

    /// <summary>Moves a finger that is down to a target, in one move.</summary>
    /// <param name="finger">The finger's number.</param>
    /// <param name="target">Where the finger goes.</param>
    /// <returns>This test window.</returns>
    public TestWindow TouchMove(byte finger, Target target)
    {
        FingerAt(finger) = target.Point;
        Window.Dispatch(new MouseMoveEvent(target.Point, Modifiers.None, PointerKind.Touch) { PointerId = finger });
        return Draw();
    }

    /// <summary>Lifts a finger from where it is.</summary>
    /// <param name="finger">The finger's number.</param>
    /// <param name="canceled">Whether the platform takes the touch back instead, as for a gesture of its own: nothing is clicked.</param>
    /// <returns>This test window.</returns>
    public TestWindow TouchUp(byte finger, bool canceled = false)
    {
        Window.Dispatch(new MouseUpEvent(FingerAt(finger), MouseButton.Left, Modifiers.None, PointerKind.Touch) { PointerId = finger, IsCanceled = canceled });
        return Draw();
    }

    /// <summary>Pinches a target with two fingers on the screen: they land 100 px apart around its middle, change their distance by each factor in turn, and lift.</summary>
    /// <param name="target">What is between the fingers.</param>
    /// <param name="scales">The factor each step scales the distance by: above 1 spreading the fingers, below 1 pinching them.</param>
    /// <returns>This test window.</returns>
    /// <remarks>
    /// The pinch begins once the distance has changed enough to tell it from a drag, and the factors are heard from there:
    /// together they come to a little less than <paramref name="scales"/>. <see cref="Pinch"/> is a trackpad's.
    /// </remarks>
    public TestWindow TouchPinch(Target target, params ReadOnlySpan<float> scales)
    {
        var at = target.Point;
        float apart = 100;
        TouchDown(1, new Point(at.X - apart / 2, at.Y));
        TouchDown(2, new Point(at.X + apart / 2, at.Y));
        foreach (float scale in scales)
        {
            apart *= scale;
            TouchMove(1, new Point(at.X - apart / 2, at.Y));
            TouchMove(2, new Point(at.X + apart / 2, at.Y));
        }

        TouchUp(2);
        return TouchUp(1);
    }

    ref Point FingerAt(byte finger)
    {
        if (finger >= _fingers.Length)
        {
            Array.Resize(ref _fingers, finger + 1);
        }

        return ref _fingers[finger];
    }

    /// <summary>Drops a file from the system on a target, held over it first as the OS does.</summary>
    /// <param name="target">Where the file is dropped.</param>
    /// <param name="path">The file's path.</param>
    /// <returns>This test window.</returns>
    public TestWindow DropFile(Target target, string path)
    {
        _pointer = target.Point;
        Window.Dispatch(new DropHoverEvent(_pointer));
        Window.Dispatch(new FileDropEvent(_pointer, path));
        Window.Dispatch(new DropHoverEvent(default, Ended: true));
        return Draw();
    }

    /// <summary>Drops text from another app on a target, held over it first as the OS does.</summary>
    /// <param name="target">Where the text is dropped.</param>
    /// <param name="text">The text.</param>
    /// <returns>This test window.</returns>
    public TestWindow DropText(Target target, string text)
    {
        _pointer = target.Point;
        Window.Dispatch(new DropHoverEvent(_pointer));
        Window.Dispatch(new TextDropEvent(_pointer, text));
        Window.Dispatch(new DropHoverEvent(default, Ended: true));
        return Draw();
    }

    /// <summary>Holds something from another app over a target without dropping it.</summary>
    /// <param name="target">Where it is held.</param>
    /// <returns>This test window.</returns>
    public TestWindow HoldDrop(Target target)
    {
        _pointer = target.Point;
        Window.Dispatch(new DropHoverEvent(_pointer));
        return Draw();
    }

    /// <summary>Takes what <see cref="HoldDrop"/> held away from the window.</summary>
    /// <returns>This test window.</returns>
    public TestWindow LeaveDrop()
    {
        Window.Dispatch(new DropHoverEvent(default, Ended: true));
        return Draw();
    }

    /// <summary>Presses keys by name, as in a keymap, with a frame after each keystroke.</summary>
    /// <param name="keys">The keystrokes: <c>"enter"</c>, <c>"shift-tab"</c>, <c>"secondary-s"</c> (⌘ on macOS, Ctrl elsewhere), or a sequence <c>"secondary-k secondary-s"</c>.</param>
    /// <returns>This test window.</returns>
    public TestWindow Key(string keys)
    {
        foreach (var part in keys.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var k = Keystroke.Parse(part);
            Window.Dispatch(new KeyDownEvent(k.Key, k.Modifiers));
            Window.Dispatch(new KeyUpEvent(k.Key, k.Modifiers));
            Draw();
        }
        return this;
    }

    /// <summary>Presses a key with modifiers.</summary>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">The modifier keys held.</param>
    /// <returns>This test window.</returns>
    public TestWindow Key(Iodine.CSUI.Key key, Modifiers modifiers = Modifiers.None)
    {
        Window.Dispatch(new KeyDownEvent(key, modifiers));
        Window.Dispatch(new KeyUpEvent(key, modifiers));
        return Draw();
    }

    /// <summary>Types text into whatever has focus, a character at a time, as from a keyboard.</summary>
    /// <param name="text">The text.</param>
    /// <returns>This test window.</returns>
    public TestWindow Type(string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            Window.Dispatch(new TextInputEvent(rune));
        }

        return Draw();
    }

    /// <summary>Moves focus with Tab, or back with Shift+Tab.</summary>
    /// <param name="backward">Whether to move back, with Shift+Tab.</param>
    /// <returns>This test window.</returns>
    public TestWindow Tab(bool backward = false) => Key(Iodine.CSUI.Key.Tab, backward ? Modifiers.Shift : Modifiers.None);

    /// <summary>Asks an accessibility node to do an action, as a screen reader would.</summary>
    /// <param name="node">The node.</param>
    /// <param name="action">The action.</param>
    /// <param name="value">The value, for <see cref="AccessAction.SetValue"/>, or <see langword="null"/>.</param>
    /// <returns>This test window.</returns>
    /// <exception cref="InvalidOperationException">Nothing took the action.</exception>
    public TestWindow Do(AccessNode node, AccessAction action, string? value = null)
    {
        if (!Window.DoAccessAction(node.Node, action, value))
        {
            throw new InvalidOperationException($"Iodine: {node} did nothing for {action}.");
        }

        return Draw();
    }

    /// <summary>Asks an accessibility node for an action it offers by name, as VoiceOver's actions rotor does.</summary>
    /// <param name="node">The node.</param>
    /// <param name="name">The action's name.</param>
    /// <returns>This test window.</returns>
    /// <exception cref="InvalidOperationException">The node doesn't offer the action.</exception>
    public TestWindow Do(AccessNode node, string name)
    {
        if (!Window.DoAccessAction(node.Node, name))
        {
            throw new InvalidOperationException($"Iodine: {node} offers no action \"{name}\", only {string.Join(", ", node.Actions)}.");
        }

        return Draw();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        AsyncScheduler?.Dispose();
        AsyncScheduler = null;
        Window.Dispose();
        Host.Close();
        if (_borrowed is { } text) { _borrowed = null; SpareText.Add(text); }
    }
}
