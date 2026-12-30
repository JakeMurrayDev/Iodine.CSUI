using SDL;

using static SDL.SDL3;

namespace Iodine.CSUI;

/// <summary>
/// A window's place in iOS: the native window, controller and views SDL made for it, and the scene they are in. Whatever adds a
/// view, a gesture or a layer to a window finds them here, in every window alike.
/// </summary>
public sealed unsafe partial class PlatformWindow
{
    SceneBook<PlatformWindow>.Place? _place;
    IntPtr _linkedScene;
    bool _away, _toldAway, _toldFocus;
    string? _restoreKey;

    /// <summary>The window's UIWindow (iOS), or 0.</summary>
    internal IntPtr UIWindow { get; private set; }

    /// <summary>SDL's view controller, over which the system's own screens are presented (iOS), or 0.</summary>
    internal IntPtr RootController => UIWindow == 0 ? 0 : ObjC.Send(UIWindow, UIKitScenes.RootViewController);

    /// <summary>SDL's view, which has the touches and holds the Metal view and what lies over it (iOS), or 0.</summary>
    internal IntPtr RootView => ObjC.Send(RootController, UIKitScenes.View);

    /// <summary>The view with the Metal layer the window draws in (macOS and iOS), or 0.</summary>
    internal IntPtr MetalView => _metalView;

    /// <summary>The scene the window is in (iOS), or 0. It changes while the window lives: hold on to none.</summary>
    internal IntPtr UIScene => UIWindow == 0 ? 0 : ObjC.Send(UIWindow, UIKitScenes.WindowScene);

    /// <summary>Whether the person can see the window: it is shown, and on iOS its scene is too.</summary>
    bool Showing => _visible && !_away;

    /// <summary>Whether the window can be the one in front.</summary>
    internal bool IsInFront => Showing && !_closing;

    /// <summary>Gets or sets what the app calls what the window shows, by which the system brings the window back.</summary>
    /// <value>
    /// A short text of the app's own, such as a document's number, or <see langword="null"/>. A window opened without one has
    /// the one the system kept, if it shows a window from the last time the app ran.
    /// </value>
    /// <remarks>
    /// <para>
    /// An iPad reopens the windows an app had, long after the app has ended. The system keeps this text with each, so the app
    /// can tell what it showed: from the first window, once it is open, and from <see cref="WindowRequest.RestoreKey"/> for
    /// every other. Set it whenever the window comes to show something else.
    /// </para>
    /// <para>On a desktop nothing keeps it from one start to the next.</para>
    /// </remarks>
    public string? RestoreKey
    {
        get => _restoreKey;
        set
        {
            _restoreKey = value;
            if (OperatingSystem.IsIOS() && !_closing)
            {
                UIKitScenes.Remember(this);
            }
        }
    }

    /// <summary>
    /// The window goes in a scene: the one it was made in, or on iPad one that came later, or a new one in place of one the
    /// system took away. What was made for the scene before is made again.
    /// </summary>
    internal void Enter(SceneBook<PlatformWindow>.Place place)
    {
        _place = place;
        _restoreKey ??= place.Key;
        UIKitScenes.Remember(this);
        bool moves = UIScene != place.Scene;
        if (moves)
        {
            ObjC.Send(UIWindow, ObjC.Selector("setWindowScene:"), place.Scene);
        }

        if (_linkedScene != place.Scene)
        {
            _link?.Dispose();
            _link = new DisplayLink(UIWindow);
            _linkedScene = place.Scene;
        }

        UIKitScenes.Describe(this);
        if ((SDL_GetWindowFlags(_window) & SDL_WindowFlags.SDL_WINDOW_HIDDEN) != 0)
        {
            SDL_ShowWindow(_window);
        }
        else if (moves)
        {
            ObjC.Send(UIWindow, "makeKeyAndVisible");
        }

        See(place.IsShown);
    }

    /// <summary>The person sees the window's scene, or no longer does: a window nobody sees draws nothing, and its display link rests.</summary>
    internal void See(bool shown)
    {
        if (_away != shown || _closing)
        {
            return;
        }

        _away = !shown;
        if (_away)
        {
            _link?.Stop();
        }
        else
        {
            RequestFrame();
        }

        Platform.Post(TellState);
    }

    /// <summary>
    /// SDL gave a window the keyboard or took it, perhaps in passing (<see cref="UIKitScenes.Focus"/>). The window in front has
    /// it, and this one says so only if that changed something for it.
    /// </summary>
    void SettleFocus()
    {
        if (Platform.FrontWindow is { } front)
        {
            UIKitScenes.Focus(front);
        }

        bool focused = HasKeyboardFocus;
        if (_toldFocus != focused)
        {
            _toldFocus = focused;
            Accessibility?.FocusChanged(focused);
            Raise(new WindowFocusEvent(focused));
        }
    }

    /// <summary>Says the state changed, unless it changed back before the app could be told.</summary>
    void TellState()
    {
        if (_toldAway != _away)
        {
            _toldAway = _away;
            StateChanged?.Invoke();
        }
    }
}
