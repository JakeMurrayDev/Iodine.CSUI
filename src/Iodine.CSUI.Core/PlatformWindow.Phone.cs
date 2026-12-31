using System.Diagnostics;

using SDL;

using static SDL.SDL3;

namespace Iodine.CSUI;

public sealed unsafe partial class PlatformWindow
{
    DisplayLink? _link;
    UIKitWindow? _uiKit;
    UIKitTextInput? _uiText;
    AndroidTextInput? _androidText;
    internal WindowInsets _insets;
    FingerSlots? _fingers;
    TapCounter _taps;
    bool _trackpadPinch;

    /// <summary>Gets what the system covers of the window: a phone's bars, notch and home indicator, and its on-screen keyboard.</summary>
    /// <value>The insets, in logical pixels; none on a desktop.</value>
    public WindowInsets Insets => _insets;

    /// <summary>How many of the system's own points a logical pixel is, which places what it shows beside a node.</summary>
    internal float PointsPerPixel => _scale / _density;

    /// <summary>Has a window on iOS follow the display, the safe area and the keyboard.</summary>
    void FollowUIKit(IntPtr uiWindow)
    {
        UIWindow = uiWindow;
        _link = new UIKitDisplayLink(uiWindow);
        _linkedScene = _away ? 0 : UIScene;
        _uiKit = new UIKitWindow(this, uiWindow);
        _uiKit.SetBackground(_renderer.ClearColor, _metalView);
        UIKitScenes.Watch(uiWindow);
        HearUIKit(uiWindow);
    }

    /// <summary>Has a window on Android follow the display, the keyboard and the color behind it.</summary>
    void FollowAndroid()
    {
        _link = new AndroidDisplayLink();
        AndroidShell.Current?.SetBackground(_renderer.ClearColor, IsDark(_renderer.ClearColor));
        if (AndroidKeyboard.Current is { } keyboard)
        {
            _androidText = new AndroidTextInput(keyboard, RequestFrame, Platform.Post);
        }
    }

    /// <summary>
    /// Has the window let go of the surface Android is taking, or draw on the one it gave: at each pass of the loop, before the
    /// frames. What was drawn last is drawn again, as a new surface is empty.
    /// </summary>
    internal void SyncSurface()
    {
        if (_closing)
        {
            return;
        }

        if (_surface != null && !AndroidSurface.IsHere)
        {
            ReleaseSurface();
            return;
        }

        if (_surface == null && TakeSurface())
        {
            SurfacesMade++;
            _backgroundChanged = true;
            Configure();
            RequestFrame();
        }
    }

    /// <summary>Makes the window's first surface: Android has given one by the time it starts the app's thread, and may have taken it since.</summary>
    void AwaitSurface()
    {
        while (!TakeSurface())
        {
            SDL_PumpEvents();
            SDL_Delay(10);
        }
    }

    bool TakeSurface() => AndroidSurface.TryHold(MakeSurface);

    bool MakeSurface()
    {
        _surface = Pointer(SDL_GetWindowProperties(_window), SDL_PROP_WINDOW_ANDROID_WINDOW_POINTER) == 0 ? null : CreateSurface();
        return _surface != null;
    }

    /// <summary>Lets go of the window's surface. What was configured goes with it.</summary>
    void ReleaseSurface()
    {
        if (_surface == null)
        {
            return;
        }

        Gpu.Api.SurfaceRelease(_surface);
        _surface = null;
        if (OperatingSystem.IsAndroid())
        {
            _configuredWidth = _configuredHeight = 0;
            AndroidSurface.LetGo();
        }
    }

    /// <summary>Whether light text reads better than dark on a color.</summary>
    internal static bool IsDark(Rgba color) => (0.299f * color.R) + (0.587f * color.G) + (0.114f * color.B) < 0.5f;

    /// <summary>The person went back, as Android's button and its swipe from the edge do. Returns whether anything in the window took it.</summary>
    internal bool GoBack() => Content?.GoBack() ?? false;

    /// <summary>Reads the insets at the start of a frame, and asks for another while the keyboard slides.</summary>
    void SyncInsets()
    {
        if (OperatingSystem.IsAndroid())
        {
            _insets = InPixels(AndroidShell.Insets, 1 / _scale);
            return;
        }

        if (_uiKit is not { } ui)
        {
            return;
        }

        var now = ui.Read(Clock.Now, out bool moving);
        _insets = InPixels(now, _density / _scale);
        if (moving)
        {
            RequestFrame();
        }
    }

    /// <summary>The system's insets in logical pixels, of which one of its units is <paramref name="k"/>.</summary>
    static WindowInsets InPixels(in WindowInsets now, float k) => new(now.SafeArea.Scale(k), now.Keyboard * k)
    {
        RowCorners = now.RowCorners.Scale(k),
        ColumnCorners = now.ColumnCorners.Scale(k),
        Fold = now.Fold is { } fold ? new Bounds(fold.X * k, fold.Y * k, fold.Width * k, fold.Height * k) : null,
        CornerRadius = now.CornerRadius * k,
    };

    /// <summary>How long the GPU gets to finish as the app goes to the background, in milliseconds: iOS gives the app about 5 seconds for everything.</summary>
    const long LongestRestMs = 3_000;

    /// <summary>
    /// The app goes to the background: no frame starts until it is back, and the GPU finishes what it has, as iOS fails work
    /// left for later.
    /// </summary>
    internal void Rest()
    {
        _link?.Stop();
        Gpu.Finish(LongestRestMs);
    }

    /// <summary>
    /// A finger, as SDL has it: its place is a share of the window's size, on Android of the way to the last pixel. Each has a
    /// number while it is down, the lowest free one from 1, and its events carry the time SDL gives them, which on iOS is UIKit's.
    /// </summary>
    void Finger(in SDL_TouchFingerEvent f)
    {
        long now = Clock.Now;
        _link?.Touched(now);
        var at = OperatingSystem.IsAndroid() ? new Point(f.x * (_pixelWidth - 1) / _scale, f.y * (_pixelHeight - 1) / _scale)
            : new Point(f.x * LogicalSize.Width, f.y * LogicalSize.Height);
        var fingers = _fingers ??= new FingerSlots();
        ulong id = (ulong)f.fingerID;
        byte finger = f.type switch
        {
            SDL_EventType.SDL_EVENT_FINGER_DOWN => fingers.Down(id),
            SDL_EventType.SDL_EVENT_FINGER_MOTION => fingers.Find(id),
            _ => fingers.Up(id),
        };
        if (finger == 0)
        {
            return;
        }

        long when = HappenedAt(f.timestamp, SDL_GetTicksNS(), now);
        var mods = SdlInput.Mods(SDL_GetModState());
        using var time = InputTime.At(when);
        switch (f.type)
        {
            case SDL_EventType.SDL_EVENT_FINGER_DOWN:
                Raise(new MouseDownEvent(at, MouseButton.Left, mods, _taps.Down(finger, at, when), PointerKind.Touch) { PointerId = finger });
                break;
            case SDL_EventType.SDL_EVENT_FINGER_MOTION:
                Raise(new MouseMoveEvent(at, mods, PointerKind.Touch) { PointerId = finger });
                break;
            default:
                bool canceled = f.type == SDL_EventType.SDL_EVENT_FINGER_CANCELED;
                _taps.Up(finger, at, when, canceled);
                Raise(new MouseUpEvent(at, MouseButton.Left, mods, PointerKind.Touch) { PointerId = finger, IsCanceled = canceled });
                break;
        }
    }

    /// <summary>
    /// When an event happened on our clock, from SDL's, which counts nanoseconds from its start. An event can't be from the
    /// future, and one said to be older than a second is taken to be new.
    /// </summary>
    internal static long HappenedAt(ulong timestamp, ulong sdlNow, long now)
    {
        const ulong Second = 1_000_000_000;
        ulong age = timestamp != 0 && timestamp <= sdlNow ? sdlNow - timestamp : 0;
        return age < Second ? now - (long)(age * (ulong)Stopwatch.Frequency / Second) : now;
    }

    /// <summary>
    /// Whether to pass on SDL's pinch: a phone recognizes one in two fingers on the glass, which the window already joins into
    /// a pinch from the fingers themselves. A trackpad's comes with no finger on the glass.
    /// </summary>
    bool HearsPinch(SDL_EventType type)
    {
        if (!Platform.IsPhone)
        {
            return true;
        }

        bool heard = type == SDL_EventType.SDL_EVENT_PINCH_BEGIN ? _fingers is not { Count: > 0 } : _trackpadPinch;
        _trackpadPinch = heard && type != SDL_EventType.SDL_EVENT_PINCH_END;
        return heard;
    }

    bool IWindowHost.EditsText => _uiKit != null || _androidText != null;

    bool IWindowHost.CoversText => _uiKit != null;

    void IWindowHost.TextTapped() => _androidText?.Tapped();

    void IWindowHost.EditText(ITextInputClient? client)
    {
        if (_androidText is { } android && !_closing)
        {
            android.Follow(client, _scale);
            return;
        }

        if (_closing || _uiKit is not { } ui)
        {
            return;
        }

        if (TextWaits(client))
        {
            client = null;
        }

        if (client == null && _uiText == null)
        {
            return;
        }

        (_uiText ??= new UIKitTextInput(this, ui.View)).Follow(client, PointsPerPixel);
    }

    void IWindowHost.ShowEditMenu() => _uiText?.ShowMenu();

    IPasteControl? IWindowHost.NewPasteControl(IReadOnlyList<string> mimeTypes, PasteButtonLabel label, Action<ClipboardItem> pasted) =>
        _uiKit is { } ui && UIKitPasteControl.Exists ? new UIKitPasteControl(this, ui.View, mimeTypes, label, pasted) : null;

    /// <summary>A key SDL heard. One the text's view heard too is not said twice.</summary>
    bool Hears(in SDL_KeyboardEvent key) => _uiText is not { } text || !text.Hears((int)key.scancode, key.down);
}
