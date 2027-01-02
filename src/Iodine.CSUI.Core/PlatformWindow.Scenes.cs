using SDL;

using static SDL.SDL3;

namespace Iodine.CSUI;

public sealed unsafe partial class PlatformWindow
{
    SceneBook<PlatformWindow>.Place? _place;
    IntPtr _linkedScene;
    bool _away;

    /// <summary>What the window last said of the keyboard. Until it says something, what it shows takes itself to have it.</summary>
    bool? _toldFocus;
    WindowState _toldState;
    string? _restoreKey;

    /// <summary>
    /// The window's UIWindow (iOS), or 0. Whatever adds a view, a gesture or a layer to a window finds what SDL made for it in
    /// this and the next four, in every window alike.
    /// </summary>
    internal IntPtr UIWindow { get; private set; }

    /// <summary>SDL's view controller, over which the system's own screens are presented (iOS), or 0.</summary>
    internal IntPtr RootController => UIWindow == 0 ? 0 : ObjC.Send(UIWindow, UIKitScenes.RootViewController);

    /// <summary>SDL's view, which has the touches and holds the Metal view and what lies over it (iOS), or 0.</summary>
    internal IntPtr RootView => ObjC.Send(RootController, UIKitScenes.View);

    /// <summary>The view with the Metal layer the window draws in (macOS and iOS), or 0.</summary>
    internal IntPtr MetalView => _metalView;

    /// <summary>The scene the window is in (iOS), or 0. It changes while the window lives: hold on to none.</summary>
    internal IntPtr UIScene => UIWindow == 0 ? 0 : ObjC.Send(UIWindow, UIKitScenes.WindowScene);

    /// <summary>Whether the person can see the window: it is shown, on iOS its scene is too, and on Android it has a surface.</summary>
    bool Showing => _visible && !_away && _surface != null;

    /// <summary>Whether the system has the window's scene put away, or hasn't made one for it yet (iOS).</summary>
    internal bool IsAway => _away;

    /// <summary>Whether the person can press things in the window: not on a display that only shows it (iOS).</summary>
    internal bool TakesInput { get; private set; } = true;

    /// <summary>Whether the person sees the window, and will go on seeing it.</summary>
    internal bool IsSeen => Showing && !_closing;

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
    /// <para>
    /// Several windows may have the same: each shows that thing, and the system brings each back with it. A window opened with
    /// one that another window has gets a scene of its own. To bring the window there forward instead, look for it among
    /// the app's windows and call <see cref="Activate"/>. A window that closes takes its text with it.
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
            _link = new UIKitDisplayLink(UIWindow);
            _linkedScene = place.Scene;
        }

        UIKitScenes.Describe(this);
        if ((SDL_GetWindowFlags(_window) & SDL_WindowFlags.SDL_WINDOW_HIDDEN) != 0)
        {
            SDL_ShowWindow(_window);
            Accessibility?.Shown();
        }
        else if (moves)
        {
            ObjC.Send(UIWindow, "makeKeyAndVisible");
        }

        See(place.IsShown);
    }

    /// <summary>
    /// The system took the window's scene away. What was made for it is made again for the next, which may be at the same address.
    /// </summary>
    internal void Lose()
    {
        _linkedScene = 0;
        See(false);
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
            _natives?.Rest();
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
        Platform.GiveKeyboard();
        bool focused = HasKeyboardFocus;
        if (_toldFocus != focused)
        {
            _toldFocus = focused;
            Accessibility?.FocusChanged(focused);
            Raise(new WindowFocusEvent(focused));
        }
    }

    /// <summary>
    /// Says the state changed (iOS), unless it changed back before the app could be told, or SDL and the scene both say so of
    /// one change.
    /// </summary>
    void TellState()
    {
        if (State is var state && _toldState != state)
        {
            _toldState = state;
            StateChanged?.Invoke();
        }
    }
}
