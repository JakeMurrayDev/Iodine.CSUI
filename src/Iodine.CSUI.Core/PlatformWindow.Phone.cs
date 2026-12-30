using System.Diagnostics;

using SDL;

using static SDL.SDL3;

namespace Iodine.CSUI;

public sealed unsafe partial class PlatformWindow
{
    DisplayLink? _link;
    UIKitWindow? _uiKit;
    UIKitTextInput? _uiText;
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
        _link = new DisplayLink(uiWindow);
        _linkedScene = _away ? 0 : UIScene;
        _uiKit = new UIKitWindow(this, uiWindow);
        _uiKit.SetBackground(_renderer.ClearColor, _metalView);
        UIKitScenes.Watch(uiWindow);
        HearUIKit(uiWindow);
    }

    /// <summary>Reads the insets at the start of a frame, and asks for another while the keyboard slides.</summary>
    void SyncInsets()
    {
        if (_uiKit is not { } ui)
        {
            return;
        }

        var now = ui.Read(Clock.Now, out bool moving);
        float k = _density / _scale;
        _insets = new WindowInsets(now.SafeArea.Scale(k), now.Keyboard * k)
        {
            RowCorners = now.RowCorners.Scale(k),
            ColumnCorners = now.ColumnCorners.Scale(k),
            Fold = now.Fold is { } fold ? new Bounds(fold.X * k, fold.Y * k, fold.Width * k, fold.Height * k) : null,
            CornerRadius = now.CornerRadius * k,
        };
        if (moving)
        {
            RequestFrame();
        }
    }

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
    /// A finger, as SDL has it: its place is a share of the window's size. Each has a number while it is down, the lowest
    /// free one from 1, and its events carry the time UIKit gives them.
    /// </summary>
    void Finger(in SDL_TouchFingerEvent f)
    {
        long now = Clock.Now;
        _link?.Touched(now);
        var at = new Point(f.x * LogicalSize.Width, f.y * LogicalSize.Height);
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
    /// Whether to pass on SDL's pinch: UIKit recognizes one in two fingers on the glass, which the window already joins into
    /// a pinch from the fingers themselves. A trackpad's comes with no finger on the glass.
    /// </summary>
    bool HearsPinch(SDL_EventType type)
    {
        if (!OperatingSystem.IsIOS())
        {
            return true;
        }

        bool heard = type == SDL_EventType.SDL_EVENT_PINCH_BEGIN ? _fingers is not { Count: > 0 } : _trackpadPinch;
        _trackpadPinch = heard && type != SDL_EventType.SDL_EVENT_PINCH_END;
        return heard;
    }

    bool IWindowHost.EditsText => _uiKit != null;

    void IWindowHost.EditText(ITextInputClient? client)
    {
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
