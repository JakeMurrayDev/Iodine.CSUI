using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// macOS: a node's menu as an <c>NSMenu</c> popped up in the window. AppKit runs its own loop while it is open, so it is shown
/// once the event that asked for it has been handled.
/// </summary>
internal static unsafe partial class MacPopup
{
    const nuint LeftMouseUp = 2, RightMouseUp = 4;

    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static partial byte PopUp(IntPtr receiver, IntPtr selector, IntPtr item, ObjC.CGPoint at, IntPtr view);
    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static partial ObjC.CGPoint GetPoint(IntPtr receiver, IntPtr selector);
    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static partial IntPtr MouseEvent(IntPtr cls, IntPtr selector, nuint type, ObjC.CGPoint location, nuint flags, double timestamp,
        nint windowNumber, IntPtr context, nint eventNumber, nint clickCount, float pressure);

    static IntPtr s_target;
    static nint s_chosen;

    static IntPtr Sel(string s) => ObjC.Selector(s);

    /// <summary>Shows a menu and waits for it to close.</summary>
    /// <param name="nsWindow">The window it opens in.</param>
    /// <param name="menu">The menu.</param>
    /// <param name="x">Where it opens, in AppKit's points from the left of the window's content.</param>
    /// <param name="y">Where it opens, from the top of the content.</param>
    /// <param name="height">How tall the content is.</param>
    public static void Show(IntPtr nsWindow, SystemMenu menu, double x, double y, double height)
    {
        var pool = ObjC.PoolPush();
        try
        {
            var runs = new List<SystemMenuItem>();
            var built = Build(menu.Items, runs);
            var view = ObjC.Send(nsWindow, "contentView");
            bool down = ObjC.GetBool(view, Sel("isFlipped")) != 0;
            s_chosen = 0;
            PopUp(built, Sel("popUpMenuPositioningItem:atLocation:inView:"), 0, new ObjC.CGPoint(x, down ? y : height - y), view);
            ObjC.Release(built);
            LetGo(nsWindow, RightMouseUp);
            LetGo(nsWindow, LeftMouseUp);
            if (s_chosen > 0)
            {
                runs[(int)s_chosen - 1].Run?.Invoke();
            }
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>The menu took the event of the button coming up, which SDL still waits for. One that isn't down it ignores.</summary>
    static void LetGo(IntPtr nsWindow, nuint type)
    {
        var at = GetPoint(nsWindow, Sel("mouseLocationOutsideOfEventStream"));
        double now = ObjC.GetDouble(ObjC.Send(ObjC.Class("NSProcessInfo"), "processInfo"), Sel("systemUptime"));
        var up = MouseEvent(ObjC.Class("NSEvent"), Sel("mouseEventWithType:location:modifierFlags:timestamp:windowNumber:context:eventNumber:clickCount:pressure:"),
            type, at, 0, now, ObjC.GetInt(nsWindow, Sel("windowNumber")), 0, 0, 1, 0f);
        ObjC.Send(ObjC.Send(ObjC.Class("NSApplication"), "sharedApplication"), Sel("postEvent:atStart:"), up, 0);
    }

    /// <summary>An <c>NSMenu</c> of some items, which is the caller's to release. Each that runs something has its place in <paramref name="runs"/>, from 1, as its tag.</summary>
    internal static IntPtr Build(IReadOnlyList<SystemMenuItem> items, List<SystemMenuItem> runs)
    {
        EnsureTarget();
        var menu = ObjC.Send(ObjC.Send(ObjC.Class("NSMenu"), "alloc"), "init");
        ObjC.SendBool(menu, Sel("setAutoenablesItems:"), 0);
        var none = ObjC.NewString("");
        foreach (var item in items)
        {
            if (item.Separator)
            {
                ObjC.Send(menu, Sel("addItem:"), ObjC.Send(ObjC.Class("NSMenuItem"), "separatorItem"));
                continue;
            }

            var label = ObjC.NewString(item.Label);
            var made = ObjC.Send(ObjC.Send(ObjC.Class("NSMenuItem"), "alloc"), Sel("initWithTitle:action:keyEquivalent:"), label, item.Items is null ? Sel("iodineChose:") : 0, none);
            ObjC.Release(label);
            ObjC.SendBool(made, Sel("setEnabled:"), item.Enabled ? (byte)1 : (byte)0);
            ObjC.SendInt(made, Sel("setState:"), item.Checked ? 1 : 0);
            if (item.Symbol is { } symbol)
            {
                var name = ObjC.NewString(symbol);
                ObjC.Send(made, Sel("setImage:"), ObjC.Send(ObjC.Class("NSImage"), Sel("imageWithSystemSymbolName:accessibilityDescription:"), name, 0));
                ObjC.Release(name);
            }

            if (item.Items is { } inner)
            {
                var submenu = Build(inner, runs);
                ObjC.Send(made, Sel("setSubmenu:"), submenu);
                ObjC.Release(submenu);
            }
            else
            {
                runs.Add(item);
                ObjC.Send(made, Sel("setTarget:"), s_target);
                ObjC.SendInt(made, Sel("setTag:"), runs.Count);
            }

            ObjC.Send(menu, Sel("addItem:"), made);
            ObjC.Release(made);
        }

        ObjC.Release(none);
        return menu;
    }

    static void EnsureTarget()
    {
        if (s_target == 0)
        {
            var cls = ObjC.DefineClass("NSObject", "IodinePopupTarget", static c =>
                ObjC.AddMethod(c, "iodineChose:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Chose, "v@:@"));
            s_target = ObjC.Send(ObjC.Send(cls, "alloc"), "init");
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Chose(IntPtr self, IntPtr cmd, IntPtr item)
    {
        try { s_chosen = ObjC.GetInt(item, Sel("tag")); }
        catch (Exception ex) { Platform.Fail(ex); }
    }
}

/// <summary>Windows: a node's menu as a popup menu, which runs a loop of its own until it closes and then says what was chosen.</summary>
internal static unsafe partial class WinPopup
{
    const uint MF_STRING = 0, MF_GRAYED = 1, MF_CHECKED = 8, MF_POPUP = 0x10, MF_SEPARATOR = 0x800;
    const uint TPM_RIGHTBUTTON = 2, TPM_RETURNCMD = 0x100;

    [LibraryImport("user32.dll")] private static partial IntPtr CreatePopupMenu();
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AppendMenuW(IntPtr menu, uint flags, nuint id, string? item);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] internal static partial bool DestroyMenu(IntPtr menu);
    [LibraryImport("user32.dll")] private static partial int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr hwnd, IntPtr parameters);
    [LibraryImport("user32.dll")] private static partial int ClientToScreen(IntPtr hwnd, POINT* point);

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }

    /// <summary>Shows a menu, waits for it to close and runs what was chosen.</summary>
    /// <param name="hwnd">The window it opens in.</param>
    /// <param name="menu">The menu.</param>
    /// <param name="x">Where it opens, in pixels from the left of the window's client area.</param>
    /// <param name="y">Where it opens, in pixels from the top.</param>
    public static void Show(IntPtr hwnd, SystemMenu menu, int x, int y)
    {
        var runs = new List<SystemMenuItem>();
        var built = Build(menu.Items, runs);
        var at = new POINT { X = x, Y = y };
        ClientToScreen(hwnd, &at);
        int chosen = TrackPopupMenuEx(built, TPM_RIGHTBUTTON | TPM_RETURNCMD, at.X, at.Y, hwnd, 0);
        DestroyMenu(built);
        if (chosen > 0)
        {
            runs[chosen - 1].Run?.Invoke();
        }
    }

    /// <summary>A popup menu of some items, which is the caller's to destroy. Each that runs something has its place in <paramref name="runs"/>, from 1, as its number.</summary>
    internal static IntPtr Build(IReadOnlyList<SystemMenuItem> items, List<SystemMenuItem> runs)
    {
        var menu = CreatePopupMenu();
        foreach (var item in items)
        {
            if (item.Separator)
            {
                AppendMenuW(menu, MF_SEPARATOR, 0, null);
                continue;
            }

            nuint id;
            uint flags = MF_STRING | (item.Enabled ? 0 : MF_GRAYED) | (item.Checked ? MF_CHECKED : 0);
            if (item.Items is { } inner)
            {
                id = (nuint)Build(inner, runs);
                flags |= MF_POPUP;
            }
            else
            {
                runs.Add(item);
                id = (nuint)runs.Count;
            }

            AppendMenuW(menu, flags, id, item.Label.Replace("&", "&&", StringComparison.Ordinal));
        }

        return menu;
    }
}
