using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// The AppKit calls behind a window's title bar and background on macOS: a title bar the content runs under, the
/// window's buttons, its material, and what a double click on a title bar does there.
/// </summary>
internal static unsafe partial class MacWindow
{
    const string Runtime = "/usr/lib/libobjc.A.dylib";
    const nint FullSizeContentView = 1 << 15;

    [StructLayout(LayoutKind.Sequential)]
    public struct CGRect(double x, double y, double width, double height)
    {
        public double X = x, Y = y, Width = width, Height = height;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct CGSize(double width, double height)
    {
        public double Width = width, Height = height;
    }

    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial CGRect Rect(IntPtr receiver, IntPtr selector);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend_stret")] private static partial CGRect RectStret(IntPtr receiver, IntPtr selector);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial CGRect ConvertRect(IntPtr receiver, IntPtr selector, CGRect rect, IntPtr view);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend_stret")] private static partial CGRect ConvertRectStret(IntPtr receiver, IntPtr selector, CGRect rect, IntPtr view);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial void SetFrame(IntPtr receiver, IntPtr selector, CGRect rect, byte display);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial void SetSize(IntPtr receiver, IntPtr selector, CGSize size);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr InitWithFrame(IntPtr receiver, IntPtr selector, CGRect rect);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial void AddSubview(IntPtr receiver, IntPtr selector, IntPtr view, nint place, IntPtr relativeTo);

    static bool X64 => RuntimeInformation.ProcessArchitecture == Architecture.X64;

    static IntPtr Sel(string name) => ObjC.Selector(name);

    static CGRect RectOf(IntPtr receiver, string selector) => X64 ? RectStret(receiver, Sel(selector)) : Rect(receiver, Sel(selector));

    /// <summary>Whether the window's content runs under its title bar.</summary>
    public static bool HasFullSizeContent(IntPtr window) => (ObjC.GetInt(window, Sel("styleMask")) & FullSizeContentView) != 0;

    /// <summary>
    /// Runs the content under a transparent title bar with no title, the window's buttons kept over it. The frame is
    /// set again so SDL takes the content's new size: making the content run under the title bar leaves the frame as
    /// it was and tells no one. With <paramref name="contentSize"/>, the window's content is made that size.
    /// </summary>
    public static void HideTitleBar(IntPtr window, Size? contentSize)
    {
        nint mask = ObjC.GetInt(window, Sel("styleMask"));
        ObjC.SendInt(window, Sel("setStyleMask:"), mask | FullSizeContentView);
        ObjC.SendBool(window, Sel("setTitlebarAppearsTransparent:"), 1);
        ObjC.SendInt(window, Sel("setTitleVisibility:"), 1);
        if (contentSize is { } size)
        {
            SetSize(window, Sel("setContentSize:"), new CGSize(size.Width, size.Height));
            return;
        }

        var frame = RectOf(window, "frame");
        SetFrame(window, Sel("setFrame:display:"), frame with { Height = frame.Height + 1 }, 0);
        SetFrame(window, Sel("setFrame:display:"), frame, 1);
    }

    /// <summary>Where the window's close, minimize and zoom buttons are, in logical pixels from the content's top-left corner.</summary>
    public static Bounds? Controls(IntPtr window)
    {
        var content = ObjC.Send(window, Sel("contentView"));
        if (content == 0)
        {
            return null;
        }

        double height = RectOf(content, "bounds").Height;
        double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
        for (nint kind = 0; kind < 3; kind++)
        {
            var button = ObjC.GetInt(window, Sel("standardWindowButton:"), kind);
            if (button == 0 || ObjC.GetBool(button, Sel("isHidden")) != 0)
            {
                continue;
            }

            var r = X64 ? ConvertRectStret(button, Sel("convertRect:toView:"), RectOf(button, "bounds"), 0)
                : ConvertRect(button, Sel("convertRect:toView:"), RectOf(button, "bounds"), 0);
            left = Math.Min(left, r.X);
            right = Math.Max(right, r.X + r.Width);
            top = Math.Min(top, height - (r.Y + r.Height));
            bottom = Math.Max(bottom, height - r.Y);
        }

        return left > right ? null : new Bounds((float)left, (float)top, (float)(right - left), (float)(bottom - top));
    }

    /// <summary>
    /// Puts the window's material behind its drawing: an <c>NSVisualEffectView</c> filling the content view, under the
    /// Metal view, blurring what is behind the window. Returns the view.
    /// </summary>
    public static IntPtr AddMaterial(IntPtr metalView)
    {
        var content = ObjC.Send(metalView, Sel("superview"));
        if (content == 0)
        {
            return 0;
        }

        var effect = InitWithFrame(ObjC.Send(ObjC.Class("NSVisualEffectView"), Sel("alloc")), Sel("initWithFrame:"), RectOf(content, "bounds"));
        ObjC.SendInt(effect, Sel("setAutoresizingMask:"), 2 | 16);
        ObjC.SendInt(effect, Sel("setBlendingMode:"), 0);
        ObjC.SendInt(effect, Sel("setMaterial:"), 21);
        ObjC.SendInt(effect, Sel("setState:"), 0);
        AddSubview(content, Sel("addSubview:positioned:relativeTo:"), effect, -1, metalView);
        ObjC.Release(effect);
        return effect;
    }

    /// <summary>Whether the window is not opaque, so what is behind it shows where it draws nothing.</summary>
    public static bool IsTransparent(IntPtr window) => ObjC.GetBool(window, Sel("isOpaque")) == 0;

    /// <summary>The material view behind the Metal view, if one was added.</summary>
    public static bool HasMaterial(IntPtr metalView)
    {
        var content = ObjC.Send(metalView, Sel("superview"));
        var views = content == 0 ? 0 : ObjC.Send(content, Sel("subviews"));
        nint count = views == 0 ? 0 : ObjC.GetInt(views, Sel("count"));
        var cls = ObjC.Class("NSVisualEffectView");
        for (nint i = 0; i < count; i++)
        {
            if (ObjC.Send(ObjC.GetInt(views, Sel("objectAtIndex:"), i), Sel("class")) == cls)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Where in a trackpad gesture the scroll AppKit is handling comes, and whether its deltas are a trackpad's precise
    /// ones; <see cref="ScrollPhase.None"/> and false when AppKit isn't handling a scroll.
    /// </summary>
    public static ScrollPhase ScrollPhaseNow(out bool precise)
    {
        precise = false;
        var app = ObjC.Send(ObjC.Class("NSApplication"), Sel("sharedApplication"));
        var e = ObjC.Send(app, Sel("currentEvent"));
        if (e == 0 || ObjC.GetInt(e, Sel("type")) != 22)
        {
            return ScrollPhase.None;
        }

        precise = (ObjC.GetInt(e, Sel("hasPreciseScrollingDeltas")) & 0xFF) != 0;
        if (ObjC.GetInt(e, Sel("momentumPhase")) != 0)
        {
            return ScrollPhase.Momentum;
        }

        return ObjC.GetInt(e, Sel("phase")) switch
        {
            0 => ScrollPhase.None,
            1 or 32 => ScrollPhase.Began,
            _ => ScrollPhase.Changed,
        };
    }

    /// <summary>Whether the event AppKit is handling is the second press of a double click with the left button.</summary>
    public static bool IsDoubleClick()
    {
        var app = ObjC.Send(ObjC.Class("NSApplication"), Sel("sharedApplication"));
        var e = ObjC.Send(app, Sel("currentEvent"));
        return e != 0 && ObjC.GetInt(e, Sel("type")) == 1 && ObjC.GetInt(e, Sel("clickCount")) == 2;
    }

    /// <summary>
    /// Does what a double click on a title bar does by the person's choice in System Settings (Desktop &amp; Dock,
    /// "Double-click a window's title bar to"): zooms the window, minimizes it, or nothing.
    /// </summary>
    public static void TitleBarDoubleClicked(IntPtr window)
    {
        var defaults = ObjC.Send(ObjC.Class("NSUserDefaults"), Sel("standardUserDefaults"));
        var key = ObjC.NewString("AppleActionOnDoubleClick");
        var value = ObjC.Send(defaults, Sel("stringForKey:"), key);
        ObjC.Release(key);
        string? action = value == 0 ? null : Marshal.PtrToStringUTF8(ObjC.Send(value, Sel("UTF8String")));
        if (action == "None")
        {
            return;
        }

        ObjC.Send(window, Sel(action == "Minimize" ? "performMiniaturize:" : "performZoom:"), 0);
    }
}

/// <summary>The Desktop Window Manager calls behind a window's material on Windows.</summary>
internal static unsafe partial class WinWindow
{
    [StructLayout(LayoutKind.Sequential)]
    struct Margins
    {
        public int Left, Right, Top, Bottom;
    }

    [LibraryImport("dwmapi", EntryPoint = "DwmSetWindowAttribute")] private static partial int SetAttribute(IntPtr hwnd, int attribute, int* value, int size);
    [LibraryImport("dwmapi", EntryPoint = "DwmExtendFrameIntoClientArea")] private static partial int ExtendFrame(IntPtr hwnd, Margins* margins);

    /// <summary>
    /// Puts Mica behind the window's drawing (Windows 11): the system backdrop for a main window, with the frame
    /// extended over the whole client area so it shows where the content draws nothing. Earlier versions ignore it.
    /// </summary>
    public static void Mica(IntPtr hwnd)
    {
        int backdrop = 2;
        SetAttribute(hwnd, 38, &backdrop, sizeof(int));
        var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        ExtendFrame(hwnd, &margins);
    }
}
