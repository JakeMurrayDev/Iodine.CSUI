using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using SDL;

using Silk.NET.WebGPU;

using static SDL.SDL3;

namespace Iodine.CSUI;

public sealed unsafe partial class PlatformWindow
{
    /// <summary>SDL's position that centres a window on its display.</summary>
    const int Centered = 0x2FFF0000;

    /// <summary>How far in from a borderless window's edge a press resizes it, in logical pixels.</summary>
    const float ResizeEdge = 6;

    readonly TitleBarStyle _titleBar;
    readonly WindowBackground _background;
    CompositeAlphaMode _alpha = CompositeAlphaMode.Auto;
    Func<Point, WindowRegion>? _hitTest;
    bool _hitTestOn;
    Size? _minimumSize, _maximumSize;
    Point _normalPosition;
    Size _normalSize;
    Action? _titleBarDoubleClick;

    [LibraryImport("SDL3", EntryPoint = "SDL_SetWindowHitTest")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool SetWindowHitTest(SDL_Window* window, delegate* unmanaged[Cdecl]<SDL_Window*, int*, void*, int> callback, void* data);

    /// <summary>Occurs when the window moves on the desktop.</summary>
    public event Action? Moved;

    /// <summary>Occurs when the window is minimized, maximized, made full screen or restored.</summary>
    public event Action? StateChanged;

    /// <summary>Gets how the window's title bar shows.</summary>
    /// <value>The style it opened with.</value>
    public TitleBarStyle TitleBar => _titleBar;

    /// <summary>Gets what shows behind the window's content where it draws nothing.</summary>
    /// <value>The background it opened with.</value>
    public WindowBackground Background => _background;

    /// <summary>Gets or sets the size of the window's content.</summary>
    /// <value>The size, in logical pixels. Setting it resizes the window within its minimum and maximum sizes.</value>
    public Size Size
    {
        get => LogicalSize;
        set
        {
            if (_window != null && !_closing)
            {
                SDL_SetWindowSize(_window, ToWindow(value.Width), ToWindow(value.Height));
            }
        }
    }

    /// <summary>Gets or sets the smallest size the window's content can be resized to.</summary>
    /// <value>The size, in logical pixels, or <see langword="null"/> for no limit.</value>
    public Size? MinimumSize
    {
        get => _minimumSize;
        set
        {
            _minimumSize = value;
            if (_window != null && !_closing)
            {
                SDL_SetWindowMinimumSize(_window, value is { } s ? ToWindow(s.Width) : 0, value is { } t ? ToWindow(t.Height) : 0);
                if (OperatingSystem.IsIOS())
                {
                    UIKitScenes.Describe(this);
                }
            }
        }
    }

    /// <summary>Gets or sets the largest size the window's content can be resized to.</summary>
    /// <value>The size, in logical pixels, or <see langword="null"/> for no limit.</value>
    public Size? MaximumSize
    {
        get => _maximumSize;
        set
        {
            _maximumSize = value;
            if (_window != null && !_closing)
            {
                SDL_SetWindowMaximumSize(_window, value is { } s ? ToWindow(s.Width) : 0, value is { } t ? ToWindow(t.Height) : 0);
                if (OperatingSystem.IsIOS())
                {
                    UIKitScenes.Describe(this);
                }
            }
        }
    }

    /// <summary>Gets or sets where the window's top-left corner is on the desktop.</summary>
    /// <value>The position, in logical pixels.</value>
    public Point Position
    {
        get
        {
            if (_window == null)
            {
                return _normalPosition;
            }

            int x, y;
            SDL_GetWindowPosition(_window, &x, &y);
            float k = WindowToLogical();
            return new Point(x * k, y * k);
        }
        set
        {
            if (_window != null && !_closing)
            {
                SDL_SetWindowPosition(_window, ToWindow(value.X), ToWindow(value.Y));
            }
        }
    }

    /// <summary>Gets or sets a value indicating whether the person can resize the window.</summary>
    /// <value><see langword="true"/> if the window can be resized; otherwise, <see langword="false"/>.</value>
    public bool Resizable
    {
        get => _window != null && (SDL_GetWindowFlags(_window) & SDL_WindowFlags.SDL_WINDOW_RESIZABLE) != 0;
        set
        {
            if (_window == null || _closing || value == Resizable)
            {
                return;
            }

            SDL_SetWindowResizable(_window, value);
            if (value && OperatingSystem.IsIOS())
            {
                UIKitScenes.Describe(this);
            }

            KeepTitleBarHidden();
            UpdateHitTest();
        }
    }

    /// <summary>Gets or sets a value indicating whether the window stays above other apps' windows.</summary>
    /// <value><see langword="true"/> if the window stays on top; otherwise, <see langword="false"/>.</value>
    public bool AlwaysOnTop
    {
        get => _window != null && (SDL_GetWindowFlags(_window) & SDL_WindowFlags.SDL_WINDOW_ALWAYS_ON_TOP) != 0;
        set
        {
            if (_window != null && !_closing)
            {
                SDL_SetWindowAlwaysOnTop(_window, value);
            }
        }
    }

    /// <summary>Gets or sets whether the window shows normally, minimized, maximized or full screen.</summary>
    /// <value>
    /// The state. Setting it asks the OS, which may finish the change after the call returns; <see cref="StateChanged"/> occurs once it has.
    /// On iPhone and iPad a window nobody sees is <see cref="WindowState.Minimized"/>: the person put it away, or it waits for
    /// the system or for another display. Only the person can put one away there. What is set meanwhile shows once they see it.
    /// </value>
    public WindowState State
    {
        get
        {
            if (_window == null)
            {
                return WindowState.Normal;
            }

            var flags = SDL_GetWindowFlags(_window);
            if (OperatingSystem.IsIOS())
            {
                return _away ? WindowState.Minimized : (flags & SDL_WindowFlags.SDL_WINDOW_FULLSCREEN) != 0 ? WindowState.FullScreen : WindowState.Normal;
            }

            return (flags & SDL_WindowFlags.SDL_WINDOW_FULLSCREEN) != 0 ? WindowState.FullScreen
                : (flags & SDL_WindowFlags.SDL_WINDOW_MINIMIZED) != 0 ? WindowState.Minimized
                : (flags & SDL_WindowFlags.SDL_WINDOW_MAXIMIZED) != 0 ? WindowState.Maximized
                : WindowState.Normal;
        }
        set
        {
            if (OperatingSystem.IsIOS())
            {
                FillScreen(value);
                return;
            }

            var now = State;
            if (_window == null || _closing || value == now)
            {
                return;
            }

            if (now == WindowState.FullScreen)
            {
                SDL_SetWindowFullscreen(_window, false);
            }

            switch (value)
            {
                case WindowState.Normal:
                    SDL_RestoreWindow(_window);
                    break;
                case WindowState.Minimized:
                    SDL_MinimizeWindow(_window);
                    break;
                case WindowState.Maximized:
                    SDL_MaximizeWindow(_window);
                    break;
                case WindowState.FullScreen:
                    SDL_SetWindowFullscreen(_window, true);
                    break;
            }
        }
    }

    /// <summary>
    /// Has a window on iOS fill the screen, without the system's bars, or not. That is all an app decides of its state there,
    /// and it may do so while nobody sees the window: SDL keeps it for a window it hasn't shown yet.
    /// </summary>
    void FillScreen(WindowState state)
    {
        if (_window == null || _closing || state == WindowState.Minimized)
        {
            return;
        }

        bool full = state == WindowState.FullScreen;
        var flags = SDL_GetWindowFlags(_window);
        if ((flags & SDL_WindowFlags.SDL_WINDOW_HIDDEN) != 0 || full != ((flags & SDL_WindowFlags.SDL_WINDOW_FULLSCREEN) != 0))
        {
            SDL_SetWindowFullscreen(_window, full);
        }
    }

    /// <summary>Gets a value indicating whether the window has the keyboard: it is the key window of the app in front.</summary>
    /// <value><see langword="true"/> while keys come to this window; <see langword="false"/> while another window or app has them.</value>
    public bool IsActive => _window != null && !_closing && (SDL_GetWindowFlags(_window) & SDL_WindowFlags.SDL_WINDOW_INPUT_FOCUS) != 0;

    /// <summary>
    /// Brings the window in front of the app's other windows and gives it the keyboard, showing it again first if it is
    /// minimized.
    /// </summary>
    /// <remarks>
    /// <para>
    /// For a window that should come forward when asked: the document a second launch opens, the window a notification
    /// belongs to, one chosen from a list of the app's windows. It asks the OS, which may finish after the call returns:
    /// the window's <see cref="Input"/> then gets a <see cref="WindowFocusEvent"/>, and <see cref="IsActive"/> is true.
    /// </para>
    /// <para>
    /// Between the app's own windows it always works. Whether an app in the background may take the keyboard from the
    /// one in front is the OS's to decide. macOS makes the app active unless the person is busy in another one. Windows
    /// lets only the app in front, or one it hands the foreground to, take it; otherwise the window's taskbar button
    /// flashes. On Wayland the compositor decides, and may only mark the window as wanting attention. A full-screen
    /// window stays full screen. On an iPad the system shows the window as it shows windows: beside the one in front, or in its place.
    /// </para>
    /// </remarks>
    public void Activate()
    {
        if (_window == null || _closing)
        {
            return;
        }

        if (OperatingSystem.IsIOS())
        {
            UIKitScenes.Activate(this);
            return;
        }

        if ((SDL_GetWindowFlags(_window) & SDL_WindowFlags.SDL_WINDOW_MINIMIZED) != 0)
        {
            SDL_RestoreWindow(_window);
        }

        SDL_RaiseWindow(_window);
    }

    /// <summary>Gets where the window is, its size and its state, to save and open it there again with <see cref="WindowOptions.At(WindowPlacement)"/>.</summary>
    /// <value>The placement: the position and size the window last had while neither minimized, maximized nor full screen, and its state now.</value>
    public WindowPlacement Placement => new(_normalPosition, _normalSize, State == WindowState.Minimized ? WindowState.Normal : State);

    /// <summary>Gets where the window's own buttons sit over its content, for a title bar the content draws.</summary>
    /// <value>
    /// On macOS with <see cref="TitleBarStyle.Hidden"/>, the box round the close, minimize and zoom buttons, in logical
    /// pixels from the content's top-left corner, which a title bar leaves clear; otherwise <see langword="null"/>.
    /// </value>
    public Bounds? WindowControls =>
        OperatingSystem.IsMacOS() && _titleBar == TitleBarStyle.Hidden && _nsWindow != 0 && !_closing ? MacWindow.Controls(_nsWindow) : null;

    /// <summary>Centres the window on its display.</summary>
    public void Center()
    {
        if (_window != null && !_closing)
        {
            SDL_SetWindowPosition(_window, Centered, Centered);
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// A press on a region that drags moves the window through the OS, as its title bar would, and a double click there
    /// does what one on a title bar does: on macOS by the choice in System Settings (zoom, minimize or nothing), on
    /// Windows maximize or restore. A window with no title bar that can be resized also resizes from its edges,
    /// whatever the test says, except on macOS, where the OS does that itself.
    /// </remarks>
    public void SetHitTest(Func<Point, WindowRegion>? test)
    {
        _hitTest = test;
        UpdateHitTest();
    }

    /// <summary>
    /// What the app chose for its windows, asked before a new one shows: its title bar then never shows the system's look
    /// first. <c>Themes</c> sets it.
    /// </summary>
    internal static Func<SystemTheme>? AppearanceOfApp;

    void IWindowHost.SetAppearance(SystemTheme appearance)
    {
        if (!_closing)
        {
            SetAppearance(appearance);
        }
    }

    /// <summary>
    /// The window alone is told, and not the app: SDL reads the system's mode from the app's appearance on macOS, and
    /// <see cref="Platform.Theme"/> would then give the app's own choice back.
    /// </summary>
    void SetAppearance(SystemTheme appearance)
    {
        if (OperatingSystem.IsMacOS() && _nsWindow != 0)
        {
            AppleView.SetAppearance(_nsWindow, appearance);
        }
        else if (OperatingSystem.IsWindows() && _hwnd != 0)
        {
            WinWindow.SetAppearance(_hwnd, appearance);
        }
    }

    /// <summary>Whether AppKit draws the window dark (macOS), and whether that is the app's choice for it, for checks.</summary>
    internal (bool Dark, bool Chosen) NativeAppearance => OperatingSystem.IsMacOS() && _nsWindow != 0 ? MacWindow.Appearance(_nsWindow) : default;

    /// <summary>Whether AppKit draws the window as not opaque (macOS), for checks.</summary>
    internal bool NativeTransparent => OperatingSystem.IsMacOS() && _nsWindow != 0 && MacWindow.IsTransparent(_nsWindow);

    /// <summary>Whether a material view lies behind the window's drawing (macOS), for checks.</summary>
    internal bool NativeMaterial => OperatingSystem.IsMacOS() && _metalView != 0 && MacWindow.HasMaterial(_metalView);

    /// <summary>Gets a value indicating whether the window's surface allows copying from it, as a backdrop blur needs.</summary>
    internal bool SurfaceCopyable => _copyable;

    /// <summary>Whether the content runs under the title bar (macOS), for checks.</summary>
    internal bool NativeFullSizeContent => OperatingSystem.IsMacOS() && _nsWindow != 0 && MacWindow.HasFullSizeContent(_nsWindow);

    /// <summary>The window's size as SDL keeps it, in its window coordinates, for checks: SDL places the pointer by it.</summary>
    internal Size SdlWindowSize
    {
        get
        {
            int w = 0, h = 0;
            if (_window != null)
            {
                SDL_GetWindowSize(_window, &w, &h);
            }

            return new Size(w, h);
        }
    }

    /// <summary>The surface's alpha mode, for checks.</summary>
    internal CompositeAlphaMode AlphaMode => _alpha;

    /// <summary>
    /// What the window's hit test answers at a point in logical pixels, for checks: the point is turned into SDL's window
    /// coordinates, as the OS would give it, which are pixels on Windows and points on macOS.
    /// </summary>
    internal int HitTestAt(Point logical) => RegionAt(ToWindow(logical.X), ToWindow(logical.Y));

    /// <summary>The factor from SDL's window coordinates to logical pixels: 1 where the OS works in points, as macOS does.</summary>
    float WindowToLogical()
    {
        if (_window == null)
        {
            return _toLogical;
        }

        float density = SDL_GetWindowPixelDensity(_window), scale = SDL_GetWindowDisplayScale(_window);
        return density <= 0 || scale <= 0 ? 1 : density / scale;
    }

    int ToWindow(float logical) => (int)MathF.Round(logical / WindowToLogical());

    /// <summary>Sizes and places the window as the options say, before it shows.</summary>
    void Place(WindowOptions options)
    {
        if (OperatingSystem.IsAndroid())
        {
            return;
        }

        if (WindowToLogical() != 1)
        {
            SDL_SetWindowSize(_window, ToWindow(options.Size.Width), ToWindow(options.Size.Height));
        }

        if (OperatingSystem.IsMacOS() && _titleBar == TitleBarStyle.Hidden && _nsWindow != 0)
        {
            MacWindow.HideTitleBar(_nsWindow, options.Size);
        }

        if (options.MinimumSize != null)
        {
            MinimumSize = options.MinimumSize;
        }

        if (options.MaximumSize != null)
        {
            MaximumSize = options.MaximumSize;
        }

        if (options.Position is { } p)
        {
            Position = p;
        }
        else if (options.ExternalDisplay && OtherDisplay() is { } other)
        {
            SDL_SetWindowPosition(_window, Centered | (int)other, Centered | (int)other);
        }
        else
        {
            Center();
        }

        UpdateHitTest();
    }

    /// <summary>A display that isn't the main one, if there is any.</summary>
    static SDL_DisplayID? OtherDisplay()
    {
        int count;
        var displays = SDL_GetDisplays(&count);
        var main = SDL_GetPrimaryDisplay();
        SDL_DisplayID? other = null;
        for (int i = 0; i < count && other is null; i++)
        {
            other = displays[i] == main ? null : displays[i];
        }

        SDL_free(displays);
        return other;
    }

    /// <summary>The surface's alpha mode for a window that isn't opaque: premultiplied, as the renderer draws, where the surface offers it.</summary>
    CompositeAlphaMode TransparentAlpha()
    {
        SurfaceCapabilities caps = default;
        Gpu.Api.SurfaceGetCapabilities(_surface, Gpu.Adapter, &caps);
        var best = CompositeAlphaMode.Auto;
        for (nuint i = 0; i < caps.AlphaModeCount; i++)
        {
            var mode = caps.AlphaModes[i];
            if (mode == CompositeAlphaMode.Premultiplied)
            {
                best = mode;
                break;
            }

            if (mode is CompositeAlphaMode.Inherit or CompositeAlphaMode.Unpremultiplied && best == CompositeAlphaMode.Auto)
            {
                best = mode;
            }
        }

        Gpu.Api.SurfaceCapabilitiesFreeMembers(caps);
        return best;
    }

    void AddMaterial()
    {
        if (_background != WindowBackground.Material)
        {
            return;
        }

        if (OperatingSystem.IsMacOS() && _metalView != 0)
        {
            MacWindow.AddMaterial(_metalView);
        }
        else if (OperatingSystem.IsWindows() && _hwnd != 0)
        {
            WinWindow.Mica(_hwnd);
        }
    }

    /// <summary>SDL sets the window's style mask whole when its resizability changes, which takes away a hidden title bar.</summary>
    void KeepTitleBarHidden()
    {
        if (OperatingSystem.IsMacOS() && _titleBar == TitleBarStyle.Hidden && _nsWindow != 0 && !MacWindow.HasFullSizeContent(_nsWindow))
        {
            MacWindow.HideTitleBar(_nsWindow, null);
        }
    }

    void RememberPlacement()
    {
        if (_window != null && !_closing && State == WindowState.Normal)
        {
            _normalPosition = Position;
            _normalSize = LogicalSize;
        }
    }

    /// <summary>Whether a press near the window's edge resizes it: a window without the OS's frame, which the OS doesn't resize (macOS does).</summary>
    bool ResizesAtEdges => !OperatingSystem.IsMacOS() && _titleBar != TitleBarStyle.Standard && Resizable;

    void UpdateHitTest()
    {
        bool want = _hitTest != null || ResizesAtEdges;
        if (_window == null || want == _hitTestOn)
        {
            return;
        }

        _hitTestOn = want;
        SetWindowHitTest(_window, want ? &HitTestCallback : null, (void*)(nuint)(uint)Id);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static int HitTestCallback(SDL_Window* window, int* area, void* data)
    {
        try
        {
            return Platform.Find((SDL_WindowID)(uint)(nuint)data)?.RegionAt(area[0], area[1]) ?? 0;
        }
        catch (Exception e)
        {
            Platform.Fail(e);
            return 0;
        }
    }

    /// <summary>SDL's answer for a point in window coordinates: 0 the content, 1 a drag, 2 to 9 an edge or corner that resizes.</summary>
    int RegionAt(int x, int y)
    {
        float k = WindowToLogical();
        var p = new Point(x * k, y * k);
        if (ResizesAtEdges && State == WindowState.Normal)
        {
            var size = LogicalSize;
            bool left = p.X < ResizeEdge, right = p.X >= size.Width - ResizeEdge, top = p.Y < ResizeEdge, bottom = p.Y >= size.Height - ResizeEdge;
            if (left || right || top || bottom)
            {
                return top ? (left ? 2 : right ? 4 : 3) : bottom ? (left ? 8 : right ? 6 : 7) : left ? 9 : 5;
            }
        }

        if (_hitTest == null || _hitTest(p) != WindowRegion.Drag)
        {
            return 0;
        }

        if (OperatingSystem.IsMacOS() && _nsWindow != 0 && MacWindow.IsDoubleClick())
        {
            Platform.Post(_titleBarDoubleClick ??= () => MacWindow.TitleBarDoubleClicked(_nsWindow));
        }

        return 1;
    }
}
