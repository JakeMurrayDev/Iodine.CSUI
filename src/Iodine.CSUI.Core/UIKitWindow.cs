using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// What a window asks UIKit itself on iOS, beside SDL: how much of the window the system covers, where the on-screen
/// keyboard is while it slides, whether the status bar's text is light or dark, and what shows where nothing is drawn yet.
/// </summary>
internal sealed unsafe partial class UIKitWindow : IDisposable
{
    const string Runtime = "/usr/lib/libobjc.A.dylib";

    [StructLayout(LayoutKind.Sequential)]
    struct EdgeInsets
    {
        public double Top, Left, Bottom, Right;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Rect
    {
        public double X, Y, Width, Height;
    }

    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial EdgeInsets GetInsets(IntPtr receiver, IntPtr selector);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial Rect GetRect(IntPtr receiver, IntPtr selector);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr Color(IntPtr receiver, IntPtr selector, double red, double green, double blue, double alpha);
    [LibraryImport(Runtime, EntryPoint = "object_getClass")] private static partial IntPtr ClassOf(IntPtr receiver);

    static readonly List<UIKitWindow> s_windows = [];
    static readonly IntPtr s_safeAreaInsets = ObjC.Selector("safeAreaInsets"), s_layer = ObjC.Selector("layer"),
        s_presentationLayer = ObjC.Selector("presentationLayer"), s_frame = ObjC.Selector("frame"), s_bounds = ObjC.Selector("bounds");

    readonly PlatformWindow _window;
    readonly IntPtr _uiWindow, _controller, _view, _probe;
    readonly bool _toTheEdge;
    bool _lightText;
    KeyboardSlide _keyboard;
    readonly UIKitRegions _regions;

    /// <summary>Follows a window's view.</summary>
    /// <param name="window">The window told of changes.</param>
    /// <param name="uiWindow">Its <c>UIWindow</c>.</param>
    public UIKitWindow(PlatformWindow window, IntPtr uiWindow)
    {
        _window = window;
        _uiWindow = uiWindow;
        var pool = ObjC.PoolPush();
        try
        {
            _controller = ObjC.Send(uiWindow, "rootViewController");
            _view = ObjC.Send(_controller, "view");
            _probe = Probe(_view, out _toTheEdge);
            _regions = new UIKitRegions(_view, window);
            ObjC.TryAddMethod(ClassOf(_controller), "preferredStatusBarStyle", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, nint>)&StatusBarStyle, "q@:");
        }
        finally { ObjC.PoolPop(pool); }

        s_windows.Add(this);
        if (s_windows.Count == 1 && !s_observing)
        {
            s_observing = true;
            ObjC.Observe(ObjC.Send(ObjC.Class("NSNotificationCenter"), "defaultCenter"), "UIKeyboardWillChangeFrameNotification", "IodineKeyboardObserver",
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&KeyboardMoves);
        }
    }

    static bool s_observing;

    /// <summary>
    /// A view nobody sees, from the keyboard's top to the window's bottom. UIKit moves it with the keyboard, so where it is
    /// drawn at some moment of the slide is where the keyboard is: the curve the keyboard follows is Apple's own and isn't
    /// documented. Without a keyboard it has no height, or on systems before iOS 17 the height of the safe area.
    /// </summary>
    static IntPtr Probe(IntPtr view, out bool toTheEdge)
    {
        var probe = ObjC.Send(ObjC.Send(ObjC.Class("UIView"), "alloc"), "init");
        ObjC.SendBool(probe, ObjC.Selector("setTranslatesAutoresizingMaskIntoConstraints:"), 0);
        ObjC.SendBool(probe, ObjC.Selector("setUserInteractionEnabled:"), 0);
        ObjC.SendBool(probe, ObjC.Selector("setHidden:"), 1);
        ObjC.Send(view, ObjC.Selector("insertSubview:atIndex:"), probe, 0);
        var guide = ObjC.Send(view, "keyboardLayoutGuide");
        var wholeWindow = ObjC.Selector("setUsesBottomSafeArea:");
        toTheEdge = ObjC.Responds(guide, wholeWindow);
        if (toTheEdge)
        {
            ObjC.SendBool(guide, wholeWindow, 0);
        }

        Pin(probe, "topAnchor", guide);
        Pin(probe, "bottomAnchor", view);
        Pin(probe, "leadingAnchor", view);
        Pin(probe, "trailingAnchor", view);
        return probe;
    }

    static void Pin(IntPtr view, string anchor, IntPtr to)
    {
        var constraint = ObjC.Send(ObjC.Send(view, anchor), ObjC.Selector("constraintEqualToAnchor:"), ObjC.Send(to, anchor));
        ObjC.SendBool(constraint, ObjC.Selector("setActive:"), 1);
    }

    /// <summary>
    /// Reads what the system covers now. While the keyboard slides it is where the keyboard shows, and the window is to ask
    /// again with its next frame.
    /// </summary>
    /// <param name="now">The time now, as a <see cref="Clock.Now"/> value.</param>
    /// <param name="moving"><see langword="true"/> while the keyboard slides.</param>
    /// <returns>The insets, in UIKit's points.</returns>
    public WindowInsets Read(long now, out bool moving)
    {
        var pool = ObjC.PoolPush();
        try
        {
            var safe = GetInsets(_view, s_safeAreaInsets);
            if (_keyboard.Moves)
            {
                var layer = ObjC.Send(_probe, s_layer);
                var shown = ObjC.Send(layer, s_presentationLayer);
                float height = (float)GetRect(shown != 0 ? shown : layer, s_frame).Height;
                _keyboard.Shows(!_toTheEdge && height <= safe.Bottom + 0.5 ? 0 : height, now);
            }

            moving = _keyboard.Moves;
            var area = new Edges((float)safe.Top, (float)safe.Right, (float)safe.Bottom, (float)safe.Left);
            _regions.Follow(area);
            return new WindowInsets(area, _keyboard.Height) { RowCorners = _regions.Row, ColumnCorners = _regions.Column, Fold = _regions.Fold };
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>
    /// Has the status bar's text light or dark, whichever reads on a background, and paints the views under the window's
    /// drawing with it. They show before the first frame, when the launch screen fades, and at the edges while the
    /// phone turns, and were black.
    /// </summary>
    /// <param name="background">The window's background.</param>
    /// <param name="drawnOn">The view with the Metal layer, which is black while nothing was drawn, or 0.</param>
    public void SetBackground(Rgba background, IntPtr drawnOn)
    {
        var pool = ObjC.PoolPush();
        try
        {
            var color = Color(ObjC.Class("UIColor"), ObjC.Selector("colorWithRed:green:blue:alpha:"), background.R, background.G, background.B, 1);
            ObjC.Send(_uiWindow, ObjC.Selector("setBackgroundColor:"), color);
            ObjC.Send(_view, ObjC.Selector("setBackgroundColor:"), color);
            ObjC.Send(drawnOn, ObjC.Selector("setBackgroundColor:"), color);
        }
        finally { ObjC.PoolPop(pool); }

        bool light = (0.299f * background.R) + (0.587f * background.G) + (0.114f * background.B) < 0.5f;
        if (light != _lightText)
        {
            _lightText = light;
            ObjC.Send(_controller, "setNeedsStatusBarAppearanceUpdate");
        }
    }

    /// <summary>
    /// Has the hidden field SDL types through keep no undo of its own. Undoing in it, as ⌘Z on a hardware keyboard and a
    /// shake do, brought back the 64 spaces SDL keeps in it, and typed them into the app's field.
    /// </summary>
    public static void StopFieldUndo() =>
        ObjC.TryAddMethod(ObjC.Class("SDLUITextField"), "undoManager", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&NoUndo, "@@:");

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr NoUndo(IntPtr self, IntPtr cmd) => 0;

    /// <summary>Determines whether the field SDL types through still has the keyboard, which the person can put away.</summary>
    /// <returns><see langword="true"/> if it has; otherwise, <see langword="false"/>.</returns>
    public bool TextFieldHasKeyboard()
    {
        var views = ObjC.Send(ObjC.Send(_controller, "view"), "subviews");
        nint count = views == 0 ? 0 : ObjC.GetInt(views, ObjC.Selector("count"));
        for (nint i = 0; i < count; i++)
        {
            var view = ObjC.SendInt(views, ObjC.Selector("objectAtIndex:"), i);
            if (ObjC.Send(view, "class") == ObjC.Class("SDLUITextField"))
            {
                return ObjC.GetBool(view, ObjC.Selector("isFirstResponder")) != 0;
            }
        }

        return false;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static nint StatusBarStyle(IntPtr self, IntPtr cmd)
    {
        const nint LightContent = 1, DarkContent = 3;
        try
        {
            foreach (var w in s_windows)
            {
                if (w._controller == self)
                {
                    return w._lightText ? LightContent : DarkContent;
                }
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }

        return DarkContent;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void KeyboardMoves(IntPtr self, IntPtr cmd, IntPtr notification)
    {
        try
        {
            foreach (var w in s_windows)
            {
                w._keyboard.Begin();
                w._window.RequestFrame();
            }

            MainRunLoop.Wake();
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    public void Dispose()
    {
        if (s_windows.Remove(this))
        {
            ObjC.Send(_probe, "removeFromSuperview");
            ObjC.Release(_probe);
            _regions.Dispose();
        }
    }
}
