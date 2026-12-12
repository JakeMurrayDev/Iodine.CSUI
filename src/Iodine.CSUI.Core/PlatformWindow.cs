using System.Buffers;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;

using Iodine.CSUI.Rendering;

using SDL;

using Silk.NET.WebGPU;

using static SDL.SDL3;

namespace Iodine.CSUI;

/// <summary>
/// The application's event loop, shared by every <see cref="PlatformWindow"/>. It sleeps until there is
/// something to do, so an idle app uses no CPU. Each pass:
/// <list type="number">
/// <item>Waits for OS input, a posted action, a timer, a requested wake or a requested frame. A window that asked for a
/// frame and presented one last pass doesn't wait at all: its present waits for the display instead, which
/// paces animation to the refresh rate.</item>
/// <item>Delivers every queued OS event to its window's <see cref="PlatformWindow.Input"/>, then runs posted
/// actions and due timers (the thread's <see cref="Iodine.CSUI.Dispatcher"/>).</item>
/// <item>Raises <see cref="PlatformWindow.Frame"/> on every visible window: the app draws if something changed.</item>
/// </list>
/// Everything here runs on the thread that opened the first window, which on macOS must be the main thread.
/// </summary>
public static unsafe class Platform
{
    static bool s_started, s_quit, s_inFrame;
    static int s_thread;
    static uint s_wakeEvent;
    static int s_wakeQueued;     // 1 while a wake event sits in SDL's queue: posting many actions queues one
    static readonly List<PlatformWindow> s_windows = new();
    static readonly ConcurrentQueue<Action> s_posted = new();   // posts made before the loop started
    static Dispatcher? s_dispatcher;
    static readonly PriorityQueue<byte, long> s_wakes = new();
    static ExceptionDispatchInfo? s_watchError;
    static GpuContext? s_gpu;

    /// <summary>The OS switched between light and dark mode.</summary>
    public static event Action? ThemeChanged;

    /// <summary>Whether the OS is in light or dark mode now.</summary>
    public static SystemTheme Theme
    {
        get
        {
            Start();
            return SDL_GetSystemTheme() switch
            {
                SDL_SystemTheme.SDL_SYSTEM_THEME_LIGHT => SystemTheme.Light,
                SDL_SystemTheme.SDL_SYSTEM_THEME_DARK => SystemTheme.Dark,
                _ => SystemTheme.Unknown,
            };
        }
    }

    /// <summary>Windows that share a GPU device: the first window's, unless a window was given its own.</summary>
    internal static GpuContext? SharedGpu { get => s_gpu; set => s_gpu = value; }

    internal static void Start()
    {
        if (s_started)
        {
            if (Environment.CurrentManagedThreadId != s_thread)
            {
                throw new InvalidOperationException("Iodine: The platform runs on one thread: the one that opened the first window. "
                    + "Do work on other threads and send its results to the UI with Platform.Post.");
            }

            return;
        }
        // AppKit makes windows, menus and events on the main thread only; elsewhere it fails deep inside the OS, if
        // it fails at all. Windows and Linux take the first thread to open a window as the UI thread.
        if (OperatingSystem.IsMacOS() && !SDL_IsMainThread())
        {
            throw new InvalidOperationException("Iodine: On macOS, windows open on the main thread only: the thread that runs Main. "
                + "Open them there, do other work on other threads, and send its results to the UI with Platform.Post.");
        }
        // Trackpad flicks keep scrolling after the fingers lift, as in every other macOS app.
        SetHint(SDL_HINT_MAC_SCROLL_MOMENTUM, "1"u8);
        // A click that activates a window also counts as a click in it.
        SetHint(SDL_HINT_MOUSE_FOCUS_CLICKTHROUGH, "1"u8);
        if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO))
        {
            throw new InvalidOperationException("Iodine: SDL_Init failed: " + SDL_GetError());
        }

        s_wakeEvent = SDL_RegisterEvents(1);
        SDL_AddEventWatch(&Watch, IntPtr.Zero);
        s_thread = Environment.CurrentManagedThreadId;
        // This thread's timers and posted work run in the loop, and await continuations come back to it.
        s_dispatcher = Dispatcher.Current;
        s_dispatcher.WakeHook = Wake;
        SynchronizationContext.SetSynchronizationContext(s_dispatcher.SynchronizationContext);
        s_started = true;
    }

    static void SetHint(ReadOnlySpan<byte> name, ReadOnlySpan<byte> value)
    {
        fixed (byte* n = name) fixed (byte* v = value)
        {
            SDL_SetHint(n, v);
        }
    }

    internal static void Add(PlatformWindow w) => s_windows.Add(w);
    internal static void Remove(PlatformWindow w) => s_windows.Remove(w);

    /// <summary>Run until every window has closed or <see cref="Quit"/> is called.</summary>
    public static void Run()
    {
        Start();
        s_quit = false;
        while (!s_quit && s_windows.Count > 0)
        {
            RunOnce();
        }
    }

    /// <summary>Whether the loop was asked to end (by <see cref="Quit"/> or the OS), for checks that pump it themselves.</summary>
    internal static bool QuitRequested => s_quit;

    /// <summary>Make <see cref="Run"/> return after the current pass.</summary>
    public static void Quit()
    {
        s_quit = true;
        Wake();
    }

    /// <summary>
    /// Run <paramref name="action"/> on the platform thread at the next pass of the loop, waking it if it is
    /// asleep. Safe to call from any thread.
    /// </summary>
    public static void Post(Action action)
    {
        var dispatcher = s_dispatcher;
        if (dispatcher != null)
        {
            dispatcher.Post(action);
        }
        else
        {
            s_posted.Enqueue(action);
        }

        Wake();
    }

    /// <summary>The platform thread's dispatcher: its timers and posted work run in the loop. Null until the first window opens.</summary>
    public static Dispatcher? Dispatcher => s_dispatcher;

    /// <summary>Wake the loop if it is asleep. Safe to call from any thread.</summary>
    public static void Wake()
    {
        if (!s_started || Interlocked.Exchange(ref s_wakeQueued, 1) == 1)
        {
            return;
        }

        SDL_Event e = default;
        e.type = s_wakeEvent;
        SDL_PushEvent(&e);
    }

    /// <summary>Run a pass of the loop at <paramref name="timestamp"/> (a <see cref="Clock.Now"/> value) even if nothing else happens.</summary>
    public static void WakeAt(long timestamp) => s_wakes.Enqueue(0, timestamp);

    /// <summary>Run a pass of the loop after <paramref name="delay"/> even if nothing else happens.</summary>
    public static void WakeAfter(TimeSpan delay) => WakeAt(Clock.Now + (long)(delay.TotalSeconds * System.Diagnostics.Stopwatch.Frequency));

    /// <summary>One pass of the loop. With <paramref name="wait"/> false it doesn't sleep, for embedding the loop in another.</summary>
    public static void RunOnce(bool wait = true)
    {
        Start();
        SDL_Event e;
        var dispatcher = s_dispatcher!;
        int timeout = wait && s_posted.IsEmpty && !dispatcher.HasPosted ? Timeout(Clock.Now) : 0;
        if (SDL_WaitEventTimeout(&e, timeout))
        {
            Handle(&e);
            while (SDL_PollEvent(&e))
            {
                Handle(&e);
            }
        }
        Rethrow();
        Interlocked.Exchange(ref s_wakeQueued, 0);
        while (s_posted.TryDequeue(out var action))
        {
            action();
        }

        dispatcher.RunDue();
        long now = Clock.Now;
        while (s_wakes.TryPeek(out _, out long at) && at <= now)
        {
            s_wakes.Dequeue();
        }

        s_inFrame = true;
        try
        {
            for (int i = 0; i < s_windows.Count; i++)
            {
                s_windows[i].RunFrame();
            }
        }
        finally { s_inFrame = false; }
        for (int i = s_windows.Count - 1; i >= 0; i--)
        {
            if (s_windows[i].IsClosing)
            {
                s_windows[i].Destroy();
            }
        }
    }

    /// <summary>How long the loop may sleep: until the next requested frame or wake, or for good (-1).</summary>
    static int Timeout(long now)
    {
        long until = long.MaxValue;
        foreach (var w in s_windows)
        {
            if (w.WantsFrame)
            {
                until = Math.Min(until, w.NextFrameAt);
            }
        }

        if (s_wakes.TryPeek(out _, out long at))
        {
            until = Math.Min(until, at);
        }

        until = Math.Min(until, s_dispatcher!.NextDue);
        if (until == long.MaxValue)
        {
            return -1;
        }

        double ms = Clock.Between(now, until);
        return ms <= 0 ? 0 : (int)Math.Min(ms, int.MaxValue);
    }

    static void Handle(SDL_Event* e)
    {
        if (e->type == s_wakeEvent)
        {
            return;
        }

        if (Notifications.Handle(e))
        {
            return;
        }

        switch ((SDL_EventType)e->type)
        {
            case SDL_EventType.SDL_EVENT_QUIT:
                s_quit = true;
                return;
            case SDL_EventType.SDL_EVENT_SYSTEM_THEME_CHANGED:
                ThemeChanged?.Invoke();
                return;
        }
        // The window, key, text, mouse and drop events all begin with the same header, window id included.
        Find(e->window.windowID)?.Handle(e);
    }

    static PlatformWindow? Find(SDL_WindowID id)
    {
        foreach (var w in s_windows)
        {
            if (w.Id == id)
            {
                return w;
            }
        }

        return null;
    }

    /// <summary>
    /// SDL calls this as each event is queued. While the user drags a window's edge, macOS and Windows run a
    /// loop of their own and ours waits; SDL sends a live-resize expose (data1 = 1) for each step, which may be
    /// drawn from here, so the content follows the edge instead of stretching.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static SDLBool Watch(IntPtr userdata, SDL_Event* e)
    {
        try
        {
            if (e->type == (uint)SDL_EventType.SDL_EVENT_WINDOW_EXPOSED && e->window.data1 == 1 && !s_inFrame)
            {
                s_inFrame = true;
                try { Find(e->window.windowID)?.LiveResize(); }
                finally { s_inFrame = false; }
            }
        }
        catch (Exception ex)
        {
            // An exception must not unwind into SDL: keep it and throw it when SDL returns.
            s_watchError ??= ExceptionDispatchInfo.Capture(ex);
        }
        return true;
    }

    /// <summary>
    /// Whether SDL holds a press of <paramref name="key"/> not yet handed to a window: on macOS a menu's key
    /// equivalent may fire while the same press waits in the queue, which then reaches the window as well.
    /// </summary>
    internal static bool KeyDownQueued(Key key)
    {
        const int Max = 16;
        SDL_Event* events = stackalloc SDL_Event[Max];
        int n = SDL_PeepEvents(events, Max, SDL_EventAction.SDL_PEEKEVENT, (uint)SDL_EventType.SDL_EVENT_KEY_DOWN, (uint)SDL_EventType.SDL_EVENT_KEY_DOWN);
        for (int i = 0; i < n; i++)
        {
            if (SdlInput.MapScancode(events[i].key.scancode) == key)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Keep an exception thrown in a callback the OS made (a menu, a tray entry, a dialog), which must not unwind into
    /// native code: the loop throws it when the OS returns.
    /// </summary>
    internal static void Fail(Exception ex) => s_watchError ??= ExceptionDispatchInfo.Capture(ex);

    static void Rethrow()
    {
        var error = s_watchError;
        s_watchError = null;
        error?.Throw();
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>A null-terminated UTF-8 copy of <paramref name="s"/> in a pooled buffer; return it with <see cref="ReturnUtf8"/>.</summary>
    internal static byte[] RentUtf8(string s)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(Encoding.UTF8.GetMaxByteCount(s.Length) + 1);
        buffer[Encoding.UTF8.GetBytes(s, buffer)] = 0;
        return buffer;
    }

    internal static void ReturnUtf8(byte[] buffer) => ArrayPool<byte>.Shared.Return(buffer);
}

/// <summary>
/// A native window (SDL3) presenting through a WebGPU surface: a CAMetalLayer on macOS, the HWND on Windows,
/// the X11 window or Wayland surface on Linux. Input arrives in logical px, the same units as layout.
/// </summary>
public sealed unsafe class PlatformWindow : IRenderHost, IClipboard, IWindowHost, IDisposable
{
    /// <summary>Logical px one wheel notch (or ten trackpad points) scrolls.</summary>
    const float WheelStep = 20;

    SDL_Window* _window;
    IntPtr _metalView;
    Surface* _surface;
    readonly SceneRenderer _renderer;
    readonly TextureFormat _format = TextureFormat.Bgra8Unorm;
    int _pixelWidth, _pixelHeight, _configuredWidth, _configuredHeight;
    float _scale = 1, _toLogical = 1;
    long _frameInterval, _frameStart;
    bool _frameRequested, _presented, _visible = true, _closing, _textInput, _disposed;
    string _title;
    CursorStyle _cursor;
    static readonly IntPtr[] s_cursors = new IntPtr[(int)CursorStyle.Grabbing + 1];
    byte[] _preeditBytes = [];
    string _preedit = "";

    public GpuContext Gpu { get; }

    /// <summary>Whether the system is told the window's pixels are sRGB, and converts them for the display (macOS); null where every window's are taken as sRGB.</summary>
    public bool? ColorMatched => OperatingSystem.IsMacOS() ? DisplayColor.IsSrgb(SDL_Metal_GetLayer(_metalView)) : null;
    /// <summary>The window's AccessKit adapter: null where its native library isn't shipped.</summary>
    internal WindowAccessibility? Accessibility { get; private set; }
    /// <summary>Whether a screen reader or other assistive technology is reading the window.</summary>
    public bool AccessibilityActive => Accessibility?.Active ?? false;
    readonly IntPtr _nsWindow, _hwnd;

    /// <summary>The SDL window, or null once destroyed.</summary>
    internal SDL_Window* SdlWindow => _window;
    /// <summary>The window's NSWindow (macOS), or 0.</summary>
    internal IntPtr NativeWindow => _nsWindow;
    /// <summary>The window's HWND (Windows), or 0.</summary>
    internal IntPtr Hwnd => _hwnd;
    /// <summary>Whether the window has the keyboard: it is the active window.</summary>
    internal bool HasKeyboardFocus => _window != null && SDL_GetKeyboardFocus() == _window;

    /// <summary>
    /// Hand the drag under way to the OS (macOS, Windows): see <see cref="IWindowHost.StartSystemDrag"/>. On macOS the
    /// session runs on in AppKit's loop; on Windows this returns once it has dropped or been cancelled.
    /// </summary>
    public bool StartSystemDrag(DragData data)
    {
        if (OperatingSystem.IsMacOS() && _nsWindow != 0)
        {
            return MacDrag.Begin(_nsWindow, data);
        }

        if (OperatingSystem.IsWindows() && _hwnd != 0)
        {
            return WinDrag.Run(data, out _);
        }

        return false;
    }

    /// <summary>Minimize the window to the dock or taskbar.</summary>
    public void Minimize()
    {
        if (_window != null)
        {
            SDL_MinimizeWindow(_window);
        }
    }

    /// <summary>Maximize the window, or restore it if it is maximized.</summary>
    public void ToggleMaximized()
    {
        if (_window == null)
        {
            return;
        }

        if ((SDL_GetWindowFlags(_window) & SDL_WindowFlags.SDL_WINDOW_MAXIMIZED) != 0)
        {
            SDL_RestoreWindow(_window);
        }
        else
        {
            SDL_MaximizeWindow(_window);
        }
    }

    /// <summary>Enter full screen, or leave it.</summary>
    public void ToggleFullScreen()
    {
        if (_window == null)
        {
            return;
        }

        SDL_SetWindowFullscreen(_window, (SDL_GetWindowFlags(_window) & SDL_WindowFlags.SDL_WINDOW_FULLSCREEN) == 0);
    }

    /// <summary>
    /// What the OS's accessibility API gives a screen reader for this window, one element a line, indented by depth.
    /// Asking connects the adapter, as a screen reader would. macOS only (null elsewhere, or with no adapter): a check
    /// of the adapter from end to end, for tests and diagnostics.
    /// </summary>
    public string? NativeAccessibilityTree(int maxElements = 200) =>
        OperatingSystem.IsMacOS() && Accessibility != null && _nsWindow != 0 ? NativeAccessibility.Describe(_nsWindow, maxElements) : null;

    /// <summary>Press the first element the OS's accessibility API titles or labels <paramref name="name"/>, as VoiceOver does (macOS).</summary>
    public bool NativeAccessibilityPress(string name) =>
        OperatingSystem.IsMacOS() && Accessibility != null && _nsWindow != 0 && NativeAccessibility.Press(_nsWindow, name);
    public TextSystem Text { get; }
    public Size LogicalSize => new(_pixelWidth / _scale, _pixelHeight / _scale);
    public float ScaleFactor => _scale;
    internal SDL_WindowID Id { get; }
    internal bool IsClosing => _closing;
    /// <summary>A frame was asked for, the window can show it, and the loop shouldn't sleep past <see cref="NextFrameAt"/>.</summary>
    internal bool WantsFrame => _frameRequested && _visible && !_closing;
    /// <summary>
    /// When the requested frame should run. Right away if the last frame presented, since the present itself
    /// waited for the display; otherwise one refresh after the last frame began, so a frame request that
    /// draws nothing can't spin the loop.
    /// </summary>
    internal long NextFrameAt => _presented ? 0 : _frameStart + _frameInterval;

    /// <summary>Input for this window: keys, text, pointer, and window focus.</summary>
    public event Action<InputEvent>? Input;
    /// <summary>The window's size or scale changed.</summary>
    public event Action? Resized;
    /// <summary>
    /// Once per pass of the loop while the window is visible, after input: draw here if anything changed.
    /// Call <see cref="RequestFrame"/> to be called again promptly (for animation) rather than at the next input.
    /// </summary>
    public event Action? Frame;
    /// <summary>The user asked to close the window. Without a handler it closes; with one, the handler decides.</summary>
    public event Action? CloseRequested;
    /// <summary>The window has closed and is gone: raised once, as its native window is destroyed.</summary>
    public event Action? Closed;

    public PlatformWindow(string title, int width, int height, TextSystem text, GpuContext? gpu = null)
    {
        Platform.Start();
        Text = text;
        _title = title;
        var flags = SDL_WindowFlags.SDL_WINDOW_RESIZABLE | SDL_WindowFlags.SDL_WINDOW_HIGH_PIXEL_DENSITY | SDL_WindowFlags.SDL_WINDOW_HIDDEN;
        if (OperatingSystem.IsMacOS())
        {
            flags |= SDL_WindowFlags.SDL_WINDOW_METAL;
        }

        var utf8 = Platform.RentUtf8(title);
        fixed (byte* t = utf8)
        {
            _window = SDL_CreateWindow(t, width, height, flags);
        }

        Platform.ReturnUtf8(utf8);
        if (_window == null)
        {
            throw new InvalidOperationException("Iodine: SDL_CreateWindow failed: " + SDL_GetError());
        }

        Id = SDL_GetWindowID(_window);

        Gpu = gpu ?? Platform.SharedGpu ?? new GpuContext();
        _surface = CreateSurface();
        if (Gpu.Device == null)
        {
            Gpu.Initialize(_surface);
        }

        if (gpu == null)
        {
            Platform.SharedGpu ??= Gpu;
        }

        _renderer = new SceneRenderer(Gpu, _format, Text);
        SyncSize(notify: false);

        // Text arrives until the framework says otherwise: a signal window turns it on only while a text field
        // has focus, so an input method doesn't pop up over shortcuts.
        SDL_StartTextInput(_window);
        _textInput = true;
        // The accessibility adapter comes before the window shows (Windows refuses one after). It does nothing until an
        // assistive technology connects; whatever draws in the window describes it through Accessibility.Source.
        try
        {
            var props = SDL_GetWindowProperties(_window);
            _nsWindow = Pointer(props, SDL_PROP_WINDOW_COCOA_WINDOW_POINTER);
            _hwnd = Pointer(props, SDL_PROP_WINDOW_WIN32_HWND_POINTER);
            Accessibility = WindowAccessibility.TryCreate(_nsWindow, _hwnd, () => _title, () => _scale);
        }
        catch (Exception e) { Console.Error.WriteLine("No accessibility adapter: " + e.Message); }
        SDL_ShowWindow(_window);
        UpdateAccessBounds();
        Platform.Add(this);
    }

    Surface* CreateSurface()
    {
        var api = Gpu.Api;
        Surface* surface;
        if (OperatingSystem.IsMacOS())
        {
            _metalView = SDL_Metal_CreateView(_window);
            var layer = SDL_Metal_GetLayer(_metalView);
            DisplayColor.TagSrgb(layer);
            var metal = new SurfaceDescriptorFromMetalLayer
            {
                Chain = new ChainedStruct { SType = SType.SurfaceDescriptorFromMetalLayer },
                Layer = (void*)layer,
            };
            var desc = new SurfaceDescriptor { NextInChain = &metal.Chain };
            surface = api.InstanceCreateSurface(Gpu.Instance, &desc);
        }
        else
        {
            var props = SDL_GetWindowProperties(_window);
            if (OperatingSystem.IsWindows())
            {
                var win = new SurfaceDescriptorFromWindowsHWND
                {
                    Chain = new ChainedStruct { SType = SType.SurfaceDescriptorFromWindowsHwnd },
                    Hwnd = (void*)Pointer(props, SDL_PROP_WINDOW_WIN32_HWND_POINTER),
                    Hinstance = (void*)Pointer(props, SDL_PROP_WINDOW_WIN32_INSTANCE_POINTER),
                };
                var desc = new SurfaceDescriptor { NextInChain = &win.Chain };
                surface = api.InstanceCreateSurface(Gpu.Instance, &desc);
            }
            else if (Pointer(props, SDL_PROP_WINDOW_WAYLAND_SURFACE_POINTER) is var wl and not 0)
            {
                var wayland = new SurfaceDescriptorFromWaylandSurface
                {
                    Chain = new ChainedStruct { SType = SType.SurfaceDescriptorFromWaylandSurface },
                    Display = (void*)Pointer(props, SDL_PROP_WINDOW_WAYLAND_DISPLAY_POINTER),
                    Surface = (void*)wl,
                };
                var desc = new SurfaceDescriptor { NextInChain = &wayland.Chain };
                surface = api.InstanceCreateSurface(Gpu.Instance, &desc);
            }
            else
            {
                long window;
                fixed (byte* name = SDL_PROP_WINDOW_X11_WINDOW_NUMBER)
                {
                    window = SDL_GetNumberProperty(props, name, 0);
                }

                var x11 = new SurfaceDescriptorFromXlibWindow
                {
                    Chain = new ChainedStruct { SType = SType.SurfaceDescriptorFromXlibWindow },
                    Display = (void*)Pointer(props, SDL_PROP_WINDOW_X11_DISPLAY_POINTER),
                    Window = (ulong)window,
                };
                var desc = new SurfaceDescriptor { NextInChain = &x11.Chain };
                surface = api.InstanceCreateSurface(Gpu.Instance, &desc);
            }
        }
        if (surface == null)
        {
            throw new InvalidOperationException("Iodine: Could not create a WebGPU surface for the window.");
        }

        return surface;
    }

    static IntPtr Pointer(SDL_PropertiesID props, ReadOnlySpan<byte> name)
    {
        fixed (byte* n = name)
        {
            return SDL_GetPointerProperty(props, n, IntPtr.Zero);
        }
    }

    /// <summary>Read the window's pixel size and scale, and resize the surface to match.</summary>
    void SyncSize(bool notify)
    {
        int w, h;
        SDL_GetWindowSizeInPixels(_window, &w, &h);
        float density = SDL_GetWindowPixelDensity(_window), scale = SDL_GetWindowDisplayScale(_window);
        if (density <= 0)
        {
            density = 1;
        }

        if (scale <= 0)
        {
            scale = density;
        }

        bool changed = w != _pixelWidth || h != _pixelHeight || scale != _scale;
        _pixelWidth = w;
        _pixelHeight = h;
        _scale = scale;
        // SDL's window coordinates are points on macOS and pixels on Windows: this takes either to logical px.
        _toLogical = density / scale;
        var mode = SDL_GetCurrentDisplayMode(SDL_GetDisplayForWindow(_window));
        float hz = mode != null && mode->refresh_rate > 0 ? mode->refresh_rate : 60;
        _frameInterval = (long)(System.Diagnostics.Stopwatch.Frequency / hz);
        if (w != _configuredWidth || h != _configuredHeight)
        {
            Configure();
        }

        if (changed && notify)
        {
            Resized?.Invoke();
        }
    }

    void Configure()
    {
        if (_surface == null || _pixelWidth <= 0 || _pixelHeight <= 0)
        {
            return;
        }

        var cfg = new SurfaceConfiguration
        {
            Device = Gpu.Device,
            Format = _format,
            Usage = TextureUsage.RenderAttachment,
            Width = (uint)_pixelWidth,
            Height = (uint)_pixelHeight,
            PresentMode = PresentMode.Fifo,
            AlphaMode = CompositeAlphaMode.Auto,
        };
        Gpu.Api.SurfaceConfigure(_surface, &cfg);
        _configuredWidth = _pixelWidth;
        _configuredHeight = _pixelHeight;
    }

    internal void RunFrame()
    {
        if (_closing || !_visible || _pixelWidth <= 0 || _pixelHeight <= 0)
        {
            return;
        }

        _frameRequested = false;
        _presented = false;
        _frameStart = Clock.Now;
        Frame?.Invoke();
    }

    internal void LiveResize()
    {
        if (_closing)
        {
            return;
        }

        SyncSize(notify: true);
        RunFrame();
    }

    /// <inheritdoc/>
    public void RequestFrame() => _frameRequested = true;

    public GpuFrameStats Present(Scene scene)
    {
        if (_closing || !_visible || _configuredWidth <= 0)
        {
            return default;
        }

        var api = Gpu.Api;
        SurfaceTexture st;
        api.SurfaceGetCurrentTexture(_surface, &st);
        if (st.Status != SurfaceGetCurrentTextureStatus.Success)
        {
            if (st.Texture != null)
            {
                api.TextureRelease(st.Texture);
            }

            Configure();
            return default;
        }
        var view = api.TextureCreateView(st.Texture, null);
        var stats = _renderer.Render(scene, view, wait: false);
        api.SurfacePresent(_surface);
        api.TextureViewRelease(view);
        api.TextureRelease(st.Texture);
        _presented = true;
        return stats;
    }

    // ---------------------------------------------------------------- events

    internal void Handle(SDL_Event* e)
    {
        switch ((SDL_EventType)e->type)
        {
            case SDL_EventType.SDL_EVENT_KEY_DOWN:
                Raise(new KeyDownEvent(SdlInput.MapScancode(e->key.scancode), SdlInput.Mods(e->key.mod), e->key.repeat));
                break;
            case SDL_EventType.SDL_EVENT_KEY_UP:
                Raise(new KeyUpEvent(SdlInput.MapScancode(e->key.scancode), SdlInput.Mods(e->key.mod)));
                break;
            case SDL_EventType.SDL_EVENT_TEXT_INPUT:
                {
                    var utf8 = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(e->text.text);
                    while (SdlInput.NextRune(ref utf8, out var rune))
                    {
                        Raise(new TextInputEvent(rune));
                    }

                    break;
                }
            case SDL_EventType.SDL_EVENT_TEXT_EDITING:
                Raise(Composition(e->edit.text, e->edit.start, e->edit.length));
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                Raise(new MouseMoveEvent(ToLogical(e->motion.x, e->motion.y), SdlInput.Mods(SDL_GetModState()), SdlInput.Pointer(e->motion.which)));
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN:
                // SDL counts double and triple clicks with the system's own interval and distance.
                // A finger or pen arrives as a mouse SDL makes from it, marked by its mouse id.
                Raise(new MouseDownEvent(ToLogical(e->button.x, e->button.y), SdlInput.Button(e->button.button), SdlInput.Mods(SDL_GetModState()), Math.Max(1, (int)e->button.clicks), SdlInput.Pointer(e->button.which)));
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP:
                Raise(new MouseUpEvent(ToLogical(e->button.x, e->button.y), SdlInput.Button(e->button.button), SdlInput.Mods(SDL_GetModState()), SdlInput.Pointer(e->button.which)));
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_WHEEL:
                // SDL's x is positive scrolling right; Delta is the way content moves, as with the y axis. Both
                // already follow the system's natural-scrolling setting. A trackpad's deltas come in fractions of
                // a notch; a wheel's in whole notches.
                Raise(new ScrollWheelEvent(ToLogical(e->wheel.mouse_x, e->wheel.mouse_y),
                    new Point(-e->wheel.x * WheelStep, e->wheel.y * WheelStep), SdlInput.Mods(SDL_GetModState()),
                    Precise: e->wheel.x != MathF.Round(e->wheel.x) || e->wheel.y != MathF.Round(e->wheel.y)));
                break;
            case SDL_EventType.SDL_EVENT_DROP_FILE:
                Raise(new FileDropEvent(ToLogical(e->drop.x, e->drop.y),
                    Marshal.PtrToStringUTF8((IntPtr)e->drop.data) ?? ""));
                break;
            case SDL_EventType.SDL_EVENT_DROP_TEXT:
                Raise(new TextDropEvent(ToLogical(e->drop.x, e->drop.y),
                    Marshal.PtrToStringUTF8((IntPtr)e->drop.data) ?? ""));
                break;
            case SDL_EventType.SDL_EVENT_DROP_POSITION:
                // Sent as something from another app moves over the window (DROP_BEGIN, before it, has no position).
                Raise(new DropHoverEvent(ToLogical(e->drop.x, e->drop.y)));
                break;
            case SDL_EventType.SDL_EVENT_DROP_COMPLETE:
                // After the drop's files or text, or when it left the window without dropping.
                Raise(new DropHoverEvent(default, Ended: true));
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_PIXEL_SIZE_CHANGED:
            case SDL_EventType.SDL_EVENT_WINDOW_RESIZED:
            case SDL_EventType.SDL_EVENT_WINDOW_DISPLAY_SCALE_CHANGED:
            case SDL_EventType.SDL_EVENT_WINDOW_DISPLAY_CHANGED:
                SyncSize(notify: true);
                UpdateAccessBounds();
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE:
                Raise(new PointerLeaveEvent());
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED:
                Accessibility?.FocusChanged(true);
                Raise(new WindowFocusEvent(true));
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST:
                Accessibility?.FocusChanged(false);
                Raise(new WindowFocusEvent(false));
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_MOVED:
                UpdateAccessBounds();
                break;
            // A window nobody can see doesn't draw: on macOS, presenting to a covered window can block for a second.
            case SDL_EventType.SDL_EVENT_WINDOW_MINIMIZED:
            case SDL_EventType.SDL_EVENT_WINDOW_HIDDEN:
            case SDL_EventType.SDL_EVENT_WINDOW_OCCLUDED:
                _visible = false;
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_RESTORED:
            case SDL_EventType.SDL_EVENT_WINDOW_SHOWN:
            case SDL_EventType.SDL_EVENT_WINDOW_EXPOSED:
            case SDL_EventType.SDL_EVENT_WINDOW_MAXIMIZED:
                _visible = (SDL_GetWindowFlags(_window) & (SDL_WindowFlags.SDL_WINDOW_MINIMIZED | SDL_WindowFlags.SDL_WINDOW_HIDDEN)) == 0;
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED:
                if (CloseRequested != null)
                {
                    CloseRequested();
                }
                else
                {
                    Close();
                }

                break;
        }
    }

    void Raise(InputEvent e) => Input?.Invoke(e);

    /// <summary>AT-SPI can't ask where the window is, so it is told (X11; the other platforms ask the window).</summary>
    void UpdateAccessBounds()
    {
        if (Accessibility == null || OperatingSystem.IsMacOS() || OperatingSystem.IsWindows())
        {
            return;
        }

        int x, y, w, h, top, left, bottom, right;
        SDL_GetWindowPosition(_window, &x, &y);
        SDL_GetWindowSize(_window, &w, &h);
        if (!SDL_GetWindowBordersSize(_window, &top, &left, &bottom, &right))
        {
            top = left = bottom = right = 0;
        }

        Accessibility.WindowBounds(new Bounds(x - left, y - top, w + left + right, h + top + bottom), new Bounds(x, y, w, h));
    }

    Point ToLogical(float x, float y) => new(x * _toLogical, y * _toLogical);

    /// <summary>
    /// SDL gives the preedit as UTF-8 with its selection in code points. Input methods resend the same text
    /// as the cursor moves, so an unchanged preedit reuses the last string.
    /// </summary>
    CompositionEvent Composition(byte* text, int start, int length)
    {
        var utf8 = text == null ? default : MemoryMarshal.CreateReadOnlySpanFromNullTerminated(text);
        if (!utf8.SequenceEqual(_preeditBytes))
        {
            _preeditBytes = utf8.ToArray();
            _preedit = Encoding.UTF8.GetString(utf8);
        }
        var s = _preedit;
        if (start < 0) { start = int.MaxValue; length = 0; }
        int from = SdlInput.Utf16Offset(s, start);
        int to = SdlInput.Utf16Offset(s, start + (long)Math.Max(0, length));
        return new CompositionEvent(s, from, to - from);
    }

    // ---------------------------------------------------------------- services

    public void SetCursor(CursorStyle cursor)
    {
        if (cursor == CursorStyle.Auto)
        {
            cursor = CursorStyle.Arrow;
        }

        if (cursor == _cursor)
        {
            return;
        }

        _cursor = cursor;
        ref var c = ref s_cursors[(int)cursor];
        if (c == 0)
        {
            c = (IntPtr)SDL_CreateSystemCursor(SdlInput.SystemCursor(cursor));
        }

        SDL_SetCursor((SDL_Cursor*)c);
    }

    public void StartTextInput(Bounds area, float cursor = 0)
    {
        if (_closing)
        {
            return;
        }

        float k = 1 / _toLogical;
        var rect = new SDL_Rect
        {
            x = (int)MathF.Floor(area.X * k),
            y = (int)MathF.Floor(area.Y * k),
            w = Math.Max(1, (int)MathF.Ceiling(area.Width * k)),
            h = Math.Max(1, (int)MathF.Ceiling(area.Height * k)),
        };
        SDL_SetTextInputArea(_window, &rect, (int)MathF.Round(cursor * k));
        if (_textInput)
        {
            return;
        }

        SDL_StartTextInput(_window);
        _textInput = true;
    }

    public void StopTextInput()
    {
        if (!_textInput || _closing)
        {
            return;
        }

        SDL_StopTextInput(_window);
        _textInput = false;
    }

    /// <summary>Whether text and input-method composition are being delivered.</summary>
    public bool IsTextInputActive => _textInput;

    public string? GetText() => SDL_HasClipboardText() ? SDL_GetClipboardText() : null;

    public void SetText(string text)
    {
        var utf8 = Platform.RentUtf8(text);
        fixed (byte* t = utf8)
        {
            SDL_SetClipboardText(t);
        }

        Platform.ReturnUtf8(utf8);
    }

    public string Title
    {
        get => _title;
        set
        {
            if (value == _title || _closing)
            {
                return;
            }

            _title = value;
            var utf8 = Platform.RentUtf8(value);
            fixed (byte* t = utf8)
            {
                SDL_SetWindowTitle(_window, t);
            }

            Platform.ReturnUtf8(utf8);
        }
    }

    /// <summary>Run the platform loop until every window has closed: <see cref="Platform.Run"/>.</summary>
    public void Run() => Platform.Run();

    /// <summary>Close the window at the end of the current pass of the loop.</summary>
    public void Close()
    {
        if (_closing)
        {
            return;
        }

        _closing = true;
        SDL_HideWindow(_window);
        Platform.Wake();
    }

    /// <summary>Release the surface and the native window, and leave the loop.</summary>
    internal void Destroy()
    {
        _closing = true;
        Platform.Remove(this);
        if (_window != null && Closed is { } closed)
        {
            Closed = null;
            closed();
        }
        Accessibility?.Dispose();
        Accessibility = null;
        if (_surface != null)
        {
            Gpu.Api.SurfaceRelease(_surface);
            _surface = null;
        }
        if (_metalView != 0)
        {
            SDL_Metal_DestroyView(_metalView);
            _metalView = 0;
        }
        if (_window != null)
        {
            SDL_DestroyWindow(_window);
            _window = null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Destroy();
        _renderer.Dispose();
    }
}

/// <summary>SDL's keys, buttons, modifiers and text, in the framework's terms.</summary>
internal static class SdlInput
{
    /// <summary>The key at a physical position, named by the US layout, as <see cref="Key"/> is.</summary>
    public static Key MapScancode(SDL_Scancode s)
    {
        if (s is >= SDL_Scancode.SDL_SCANCODE_A and <= SDL_Scancode.SDL_SCANCODE_Z)
        {
            return (Key)((int)Key.A + (s - SDL_Scancode.SDL_SCANCODE_A));
        }
        // SDL numbers the digit row as the keys sit: 1 to 9, then 0. The keypad is the same.
        if (s is >= SDL_Scancode.SDL_SCANCODE_1 and <= SDL_Scancode.SDL_SCANCODE_9)
        {
            return (Key)((int)Key.D1 + (s - SDL_Scancode.SDL_SCANCODE_1));
        }

        if (s is >= SDL_Scancode.SDL_SCANCODE_F1 and <= SDL_Scancode.SDL_SCANCODE_F12)
        {
            return (Key)((int)Key.F1 + (s - SDL_Scancode.SDL_SCANCODE_F1));
        }

        if (s is >= SDL_Scancode.SDL_SCANCODE_KP_1 and <= SDL_Scancode.SDL_SCANCODE_KP_9)
        {
            return (Key)((int)Key.Numpad1 + (s - SDL_Scancode.SDL_SCANCODE_KP_1));
        }

        return s switch
        {
            SDL_Scancode.SDL_SCANCODE_0 => Key.D0,
            SDL_Scancode.SDL_SCANCODE_KP_0 => Key.Numpad0,
            SDL_Scancode.SDL_SCANCODE_SPACE => Key.Space,
            SDL_Scancode.SDL_SCANCODE_RETURN or SDL_Scancode.SDL_SCANCODE_KP_ENTER => Key.Enter,
            SDL_Scancode.SDL_SCANCODE_ESCAPE => Key.Escape,
            SDL_Scancode.SDL_SCANCODE_TAB => Key.Tab,
            SDL_Scancode.SDL_SCANCODE_BACKSPACE => Key.Backspace,
            SDL_Scancode.SDL_SCANCODE_DELETE => Key.Delete,
            SDL_Scancode.SDL_SCANCODE_INSERT => Key.Insert,
            SDL_Scancode.SDL_SCANCODE_LEFT => Key.Left,
            SDL_Scancode.SDL_SCANCODE_RIGHT => Key.Right,
            SDL_Scancode.SDL_SCANCODE_UP => Key.Up,
            SDL_Scancode.SDL_SCANCODE_DOWN => Key.Down,
            SDL_Scancode.SDL_SCANCODE_HOME => Key.Home,
            SDL_Scancode.SDL_SCANCODE_END => Key.End,
            SDL_Scancode.SDL_SCANCODE_PAGEUP => Key.PageUp,
            SDL_Scancode.SDL_SCANCODE_PAGEDOWN => Key.PageDown,
            SDL_Scancode.SDL_SCANCODE_MINUS => Key.Minus,
            SDL_Scancode.SDL_SCANCODE_EQUALS => Key.Equal,
            SDL_Scancode.SDL_SCANCODE_LEFTBRACKET => Key.LeftBracket,
            SDL_Scancode.SDL_SCANCODE_RIGHTBRACKET => Key.RightBracket,
            SDL_Scancode.SDL_SCANCODE_BACKSLASH => Key.Backslash,
            SDL_Scancode.SDL_SCANCODE_SEMICOLON => Key.Semicolon,
            SDL_Scancode.SDL_SCANCODE_APOSTROPHE => Key.Apostrophe,
            SDL_Scancode.SDL_SCANCODE_COMMA => Key.Comma,
            SDL_Scancode.SDL_SCANCODE_PERIOD => Key.Period,
            SDL_Scancode.SDL_SCANCODE_SLASH => Key.Slash,
            SDL_Scancode.SDL_SCANCODE_GRAVE => Key.Grave,
            SDL_Scancode.SDL_SCANCODE_LSHIFT => Key.ShiftLeft,
            SDL_Scancode.SDL_SCANCODE_RSHIFT => Key.ShiftRight,
            SDL_Scancode.SDL_SCANCODE_LCTRL => Key.ControlLeft,
            SDL_Scancode.SDL_SCANCODE_RCTRL => Key.ControlRight,
            SDL_Scancode.SDL_SCANCODE_LALT => Key.AltLeft,
            SDL_Scancode.SDL_SCANCODE_RALT => Key.AltRight,
            SDL_Scancode.SDL_SCANCODE_LGUI => Key.SuperLeft,
            SDL_Scancode.SDL_SCANCODE_RGUI => Key.SuperRight,
            SDL_Scancode.SDL_SCANCODE_CAPSLOCK => Key.CapsLock,
            SDL_Scancode.SDL_SCANCODE_APPLICATION or SDL_Scancode.SDL_SCANCODE_MENU => Key.Menu,
            SDL_Scancode.SDL_SCANCODE_KP_PERIOD => Key.NumpadDecimal,
            SDL_Scancode.SDL_SCANCODE_KP_DIVIDE => Key.NumpadDivide,
            SDL_Scancode.SDL_SCANCODE_KP_MULTIPLY => Key.NumpadMultiply,
            SDL_Scancode.SDL_SCANCODE_KP_MINUS => Key.NumpadSubtract,
            SDL_Scancode.SDL_SCANCODE_KP_PLUS => Key.NumpadAdd,
            _ => Key.Unknown,
        };
    }

    public static Modifiers Mods(SDL_Keymod m)
    {
        var r = Modifiers.None;
        if ((m & SDL_Keymod.SDL_KMOD_SHIFT) != 0)
        {
            r |= Modifiers.Shift;
        }

        if ((m & SDL_Keymod.SDL_KMOD_CTRL) != 0)
        {
            r |= Modifiers.Control;
        }

        if ((m & SDL_Keymod.SDL_KMOD_ALT) != 0)
        {
            r |= Modifiers.Alt;
        }

        if ((m & SDL_Keymod.SDL_KMOD_GUI) != 0)
        {
            r |= Modifiers.Super;
        }

        return r;
    }

    // SDL's button numbers: 1 left, 2 middle, 3 right.
    /// <summary>What a mouse event came from: SDL makes mouse events from touches and pens, with these ids.</summary>
    public static PointerKind Pointer(SDL_MouseID which) =>
        which == SDL_TOUCH_MOUSEID ? PointerKind.Touch : which == SDL_PEN_MOUSEID ? PointerKind.Pen : PointerKind.Mouse;

    public static MouseButton Button(byte b) => b switch
    {
        2 => MouseButton.Middle,
        3 => MouseButton.Right,
        _ => MouseButton.Left,
    };

    /// <summary>
    /// The next character typed in <paramref name="utf8"/>, skipping control characters and malformed bytes.
    /// SDL delivers typed text as UTF-8 and a single key can type several characters (or one outside the BMP).
    /// </summary>
    public static bool NextRune(ref ReadOnlySpan<byte> utf8, out Rune rune)
    {
        while (!utf8.IsEmpty)
        {
            var status = Rune.DecodeFromUtf8(utf8, out rune, out int used);
            utf8 = utf8[Math.Max(1, used)..];
            if (status == OperationStatus.Done && !Rune.IsControl(rune))
            {
                return true;
            }
        }
        rune = default;
        return false;
    }

    /// <summary>The UTF-16 offset of the <paramref name="codePoints"/>th code point of <paramref name="s"/>, clamped to its end.</summary>
    public static int Utf16Offset(string s, long codePoints)
    {
        int i = 0;
        for (long n = 0; n < codePoints && i < s.Length; n++)
        {
            i += char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]) ? 2 : 1;
        }

        return i;
    }

    public static SDL_SystemCursor SystemCursor(CursorStyle c) => c switch
    {
        CursorStyle.Text => SDL_SystemCursor.SDL_SYSTEM_CURSOR_TEXT,
        CursorStyle.Pointer => SDL_SystemCursor.SDL_SYSTEM_CURSOR_POINTER,
        CursorStyle.Crosshair => SDL_SystemCursor.SDL_SYSTEM_CURSOR_CROSSHAIR,
        CursorStyle.Move => SDL_SystemCursor.SDL_SYSTEM_CURSOR_MOVE,
        CursorStyle.NotAllowed => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NOT_ALLOWED,
        CursorStyle.Wait => SDL_SystemCursor.SDL_SYSTEM_CURSOR_WAIT,
        CursorStyle.Progress => SDL_SystemCursor.SDL_SYSTEM_CURSOR_PROGRESS,
        CursorStyle.ResizeEW => SDL_SystemCursor.SDL_SYSTEM_CURSOR_EW_RESIZE,
        CursorStyle.ResizeNS => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NS_RESIZE,
        CursorStyle.ResizeNWSE => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NWSE_RESIZE,
        CursorStyle.ResizeNESW => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NESW_RESIZE,
        CursorStyle.Grab => SDL_SystemCursor.SDL_SYSTEM_CURSOR_GRAB,
        CursorStyle.Grabbing => SDL_SystemCursor.SDL_SYSTEM_CURSOR_GRABBING,
        _ => SDL_SystemCursor.SDL_SYSTEM_CURSOR_DEFAULT,
    };
}
