using System.Runtime.ExceptionServices;
using System.Text;

using Iodine.CSUI;
using Iodine.CSUI.Rendering;

namespace Iodine.CSUI.Testing;

/// <summary>
/// A host for tests: lays out and paints every frame on the CPU and skips the GPU, and keeps what the window asked
/// of it (the cursor, whether text input is on, frames requested) and a clipboard of its own.
/// </summary>
public sealed class TestHost(TextSystem text, Size size, float scale) : IRenderHost, IWindowHost, IClipboard
{
    public Size LogicalSize => size;
    public float ScaleFactor => scale;
    public TextSystem Text => text;
    public GpuFrameStats Present(Scene scene) => default;

    /// <summary>The pointer's shape the window last asked for.</summary>
    public CursorStyle Cursor { get; private set; } = CursorStyle.Auto;
    /// <summary>Whether typed text and an input method are on: a field or a text handler has focus.</summary>
    public bool TextInput { get; private set; }
    /// <summary>How many times the window asked for another frame (animation, a caret, a drag preview).</summary>
    public int FramesRequested { get; private set; }
    /// <summary>What was last cut or copied.</summary>
    public string? ClipboardText { get; set; }

    public void SetCursor(CursorStyle cursor) => Cursor = cursor;
    public void StartTextInput(Bounds area, float cursor = 0) => TextInput = true;
    public void StopTextInput() => TextInput = false;
    public void RequestFrame() => FramesRequested++;
    string? IClipboard.GetText() => ClipboardText;
    void IClipboard.SetText(string text) => ClipboardText = text;
}

/// <summary>Where a pointer goes: a node's centre, an accessibility node's centre, or a point in the window.</summary>
public readonly record struct Target(Point Point)
{
    public static implicit operator Target(Point p) => new(p);
    public static implicit operator Target(Node n)
    {
        var at = n.WindowPosition;
        var box = n.Layout;
        return new(new Point(at.X + box.Width / 2, at.Y + box.Height / 2));
    }
    public static implicit operator Target(AccessNode n) => new(new Point(n.Bounds.X + n.Bounds.Width / 2, n.Bounds.Y + n.Bounds.Height / 2));
}

/// <summary>
/// An app in a window for tests: no GPU and no OS window, time that moves only when the test says, and input
/// given the way a person gives it: <c>Click(Get(Role.Button, "Save"))</c>, <c>Type("hello")</c>,
/// <c>Key("secondary-s")</c>. Every input goes through the window's real hit testing, focus and key routing, and
/// is followed by a frame. Queries read the accessibility tree, so a test finds what a screen reader would.
/// <para>A window belongs to its thread, and a thread's store, graph and dispatcher outlive one test: run each
/// test in <see cref="Run"/>, which gives it a thread of its own on manual time.</para>
/// </summary>
public sealed class TestWindow : IDisposable
{
    // A text system shapes on one thread at a time, and tests run on many: each window borrows one that no other
    // window holds, and gives it back when disposed, so fonts load once per thread that needs them, not per test.
    static readonly System.Collections.Concurrent.ConcurrentBag<TextSystem> SpareText = new();
    TextSystem? _borrowed;

    /// <summary>Run <paramref name="test"/> on a thread of its own, with a fresh store and graph and manual time; its exception is rethrown here.</summary>
    public static void Run(Action test) => Run(() => { test(); return 0; });

    /// <summary>
    /// As <see cref="Run(Action)"/>, returning what <paramref name="test"/> returns: <c>var tree = TestWindow.Run(() => new TestWindow(App).Snapshot());</c>.
    /// Nodes and windows belong to the test's thread, which has ended: return plain values.
    /// </summary>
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
                result = test();
            }
            catch (Exception e) { error = ExceptionDispatchInfo.Capture(e); }
        }, 16 << 20);
        thread.Start();
        thread.Join();
        error?.Throw();
        return result;
    }

    /// <summary>
    /// Gets or sets the conventions <see cref="Run(Action)"/> gives each test's thread: the running platform's, with Tab
    /// reaching every control, as when macOS's keyboard navigation setting is on, so a test runs the same on every
    /// machine of a platform. A test sets <see cref="PlatformConventions.Current"/> itself to try others.
    /// </summary>
    public static PlatformConventions Conventions { get; set; } =
        PlatformConventions.For(PlatformConventions.RunningPlatform) with { KeyboardReach = KeyboardReach.AllControls };

    Point _pointer = new(-1, -1);

    /// <summary>Mount <paramref name="app"/> in a window of <paramref name="size"/> (1280 × 800 by default) and draw its first frame.</summary>
    public TestWindow(Func<Node> app, Size? size = null, float scale = 2f, TextSystem? text = null)
        : this(h => SignalWindow.Mount(h, app), size, scale, text) { }

    TestWindow(Func<TestHost, SignalWindow> mount, Size? size, float scale, TextSystem? text)
    {
        if (text is null)
        {
            text = _borrowed = SpareText.TryTake(out var spare) ? spare : TextSystem.CreateDefault();
        }

        Host = new TestHost(text, size ?? new Size(1280, 800), scale);
        Window = mount(Host);
        Draw();
    }

    /// <summary>Test a window that code under test mounts itself, given the host: <c>Attach(h => new MyApp(h).Window)</c>.</summary>
    public static TestWindow Attach(Func<IRenderHost, SignalWindow> mount, Size? size = null, float scale = 2f, TextSystem? text = null) =>
        new(h => mount(h), size, scale, text);

    public TestHost Host { get; }
    public SignalWindow Window { get; }
    public Dispatcher Dispatcher => Dispatcher.Current;
    /// <summary>The focused node, or default.</summary>
    public Node Focused => Window.Focused;
    /// <summary>Where the pointer is.</summary>
    public Point Pointer => _pointer;

    /// <summary>Draw a frame if anything changed. Input and <see cref="Advance"/> do this already.</summary>
    public TestWindow Draw()
    {
        Window.Draw();
        return this;
    }

    /// <summary>
    /// Move time on by <paramref name="time"/> in frames of 1/60 s: due timers run, animations step, and each frame
    /// is drawn, as on a display.
    /// </summary>
    public TestWindow Advance(TimeSpan time)
    {
        var d = Dispatcher;
        long end = d.Now + Dispatcher.Ticks(time), frame = Dispatcher.Ticks(TimeSpan.FromSeconds(1.0 / 60));
        while (d.Now < end)
        {
            d.UseManualTime(Math.Min(end, d.Now + frame));
            d.RunDue();
            Window.Draw();
        }
        return this;
    }

    // ---------------------------------------------------------------- queries

    /// <summary>The accessibility tree as of now (a frame is drawn first if anything changed).</summary>
    public AccessTree Tree
    {
        get
        {
            Window.Draw();
            return Window.Accessibility();
        }
    }

    /// <summary>The one node with <paramref name="role"/> and <paramref name="name"/>; none or several throws, with the tree.</summary>
    public AccessNode Get(Role role, string? name = null, bool exact = true) => Tree.Get(role, name, exact);
    /// <summary>The one node with <paramref name="role"/> and <paramref name="name"/>, or null.</summary>
    public AccessNode? Query(Role role, string? name = null, bool exact = true) => Tree.Query(role, name, exact);
    /// <summary>Every node with <paramref name="role"/>, and <paramref name="name"/> if given.</summary>
    public IReadOnlyList<AccessNode> QueryAll(Role role, string? name = null, bool exact = true) => Tree.QueryAll(role, name, exact);
    /// <summary>The one node named <paramref name="text"/>, whatever its role.</summary>
    public AccessNode GetByText(string text, bool exact = true) => Tree.GetByText(text, exact);
    /// <summary>The accessibility tree as text, one node a line: for snapshot tests and failure messages.</summary>
    public string Snapshot() => Tree.Dump();

    // ---------------------------------------------------------------- pointer

    /// <summary>Move the pointer to <paramref name="target"/>, as a hover.</summary>
    public TestWindow Hover(Target target, Modifiers modifiers = Modifiers.None)
    {
        _pointer = target.Point;
        Window.Dispatch(new MouseMoveEvent(_pointer, modifiers));
        return Draw();
    }

    /// <summary>Press and release over <paramref name="target"/>; <paramref name="count"/> 2 for a double click.</summary>
    public TestWindow Click(Target target, MouseButton button = MouseButton.Left, Modifiers modifiers = Modifiers.None, int count = 1)
    {
        Hover(target, modifiers);
        for (int i = 1; i <= count; i++)
        {
            Window.Dispatch(new MouseDownEvent(_pointer, button, modifiers, i));
            Window.Dispatch(new MouseUpEvent(_pointer, button, modifiers));
        }
        return Draw();
    }

    public TestWindow DoubleClick(Target target) => Click(target, count: 2);

    /// <summary>Press over <paramref name="target"/> and hold.</summary>
    public TestWindow Press(Target target, MouseButton button = MouseButton.Left, Modifiers modifiers = Modifiers.None)
    {
        Hover(target, modifiers);
        Window.Dispatch(new MouseDownEvent(_pointer, button, modifiers));
        return Draw();
    }

    /// <summary>Let go where the pointer is.</summary>
    public TestWindow Release(MouseButton button = MouseButton.Left, Modifiers modifiers = Modifiers.None)
    {
        Window.Dispatch(new MouseUpEvent(_pointer, button, modifiers));
        return Draw();
    }

    /// <summary>
    /// Press on <paramref name="from"/>, move to <paramref name="to"/> in <paramref name="steps"/> moves with a frame
    /// each, and let go: a drag and drop, a drag selection, or a drag-scroll.
    /// </summary>
    public TestWindow Drag(Target from, Target to, int steps = 8, Modifiers modifiers = Modifiers.None)
    {
        Press(from, modifiers: modifiers);
        var a = from.Point;
        for (int i = 1; i <= steps; i++)
        {
            float t = i / (float)steps;
            _pointer = new Point(a.X + (to.Point.X - a.X) * t, a.Y + (to.Point.Y - a.Y) * t);
            Window.Dispatch(new MouseMoveEvent(_pointer, modifiers));
            Draw();
        }
        return Release(modifiers: modifiers);
    }

    /// <summary>Scroll over <paramref name="target"/> by <paramref name="dy"/> px, towards the end when positive, as a trackpad's precise delta.</summary>
    public TestWindow Wheel(Target target, float dy, float dx = 0)
    {
        Hover(target);
        Window.Dispatch(new ScrollWheelEvent(_pointer, new Point(-dx, -dy), Precise: true));
        return Draw();
    }

    /// <summary>Drop a file from the system on <paramref name="target"/>, held over it first as the OS does.</summary>
    public TestWindow DropFile(Target target, string path)
    {
        _pointer = target.Point;
        Window.Dispatch(new DropHoverEvent(_pointer));
        Window.Dispatch(new FileDropEvent(_pointer, path));
        Window.Dispatch(new DropHoverEvent(default, Ended: true));
        return Draw();
    }

    /// <summary>Drop text from another app on <paramref name="target"/>, held over it first as the OS does.</summary>
    public TestWindow DropText(Target target, string text)
    {
        _pointer = target.Point;
        Window.Dispatch(new DropHoverEvent(_pointer));
        Window.Dispatch(new TextDropEvent(_pointer, text));
        Window.Dispatch(new DropHoverEvent(default, Ended: true));
        return Draw();
    }

    /// <summary>Hold something from another app over <paramref name="target"/> without dropping it.</summary>
    public TestWindow HoldDrop(Target target)
    {
        _pointer = target.Point;
        Window.Dispatch(new DropHoverEvent(_pointer));
        return Draw();
    }

    /// <summary>Take what <see cref="HoldDrop"/> held away from the window.</summary>
    public TestWindow LeaveDrop()
    {
        Window.Dispatch(new DropHoverEvent(default, Ended: true));
        return Draw();
    }

    // ---------------------------------------------------------------- keyboard

    /// <summary>
    /// Press keys by name, as in a keymap: <c>"enter"</c>, <c>"shift-tab"</c>, <c>"secondary-s"</c> (⌘ on macOS, Ctrl
    /// elsewhere), or a sequence <c>"secondary-k secondary-s"</c>.
    /// </summary>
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

    /// <summary>Press <paramref name="key"/> with <paramref name="modifiers"/>.</summary>
    public TestWindow Key(Iodine.CSUI.Key key, Modifiers modifiers = Modifiers.None)
    {
        Window.Dispatch(new KeyDownEvent(key, modifiers));
        Window.Dispatch(new KeyUpEvent(key, modifiers));
        return Draw();
    }

    /// <summary>Type <paramref name="text"/> into whatever has focus, a character at a time, as from a keyboard.</summary>
    public TestWindow Type(string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            Window.Dispatch(new TextInputEvent(rune));
        }

        return Draw();
    }

    /// <summary>Move focus with Tab, or back with Shift+Tab.</summary>
    public TestWindow Tab(bool backward = false) => Key(Iodine.CSUI.Key.Tab, backward ? Modifiers.Shift : Modifiers.None);

    // ---------------------------------------------------------------- assistive technology

    /// <summary>Ask <paramref name="node"/> to do <paramref name="action"/>, as a screen reader would; throws if nothing was done.</summary>
    public TestWindow Do(AccessNode node, AccessAction action, string? value = null)
    {
        if (!Window.DoAccessAction(node.Node, action, value))
        {
            throw new InvalidOperationException($"Iodine: {node} did nothing for {action}.");
        }

        return Draw();
    }

    public void Dispose()
    {
        Window.Dispose();
        if (_borrowed is { } text) { _borrowed = null; SpareText.Add(text); }
    }
}
