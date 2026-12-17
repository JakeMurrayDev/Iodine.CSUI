using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Puts a window's <see cref="NativeMenuBar"/> in the OS's menus: AppKit's on macOS, Win32's on Windows.</summary>
internal static class NativeMenus
{
    /// <summary>The window's bar changed (or was set to null).</summary>
    public static void Set(SignalWindow window, NativeMenuBar? bar)
    {
        if (window.Host is not PlatformWindow platform)
        {
            return;
        }

        if (OperatingSystem.IsMacOS())
        {
            MacMenus.Set(window, platform, bar);
        }
        else if (OperatingSystem.IsWindows())
        {
            WinMenus.Set(window, platform.Hwnd, platform, bar);
        }
    }

    /// <summary>The window became the active one: on macOS its bar, if it has one, takes the top of the screen.</summary>
    public static void Activated(SignalWindow window)
    {
        if (OperatingSystem.IsMacOS() && window.MenuBar is { } bar && window.Host is PlatformWindow platform)
        {
            MacMenus.Show(window, platform, bar);
        }
    }

    public static void Closed(SignalWindow window)
    {
        if (window.Host is not PlatformWindow platform)
        {
            return;
        }

        if (OperatingSystem.IsMacOS())
        {
            MacMenus.Forget(window);
        }
        else if (OperatingSystem.IsWindows())
        {
            WinMenus.Set(window, platform.Hwnd, platform, null);
        }
    }
}

/// <summary>
/// The macOS menu bar: an NSMenu built from the model, whose items call one target object of a class of our own.
/// Its <c>validateMenuItem:</c> reads each item's state as the menu opens; its action dispatches the item's action in
/// the window whose bar it is. A key equivalent that fires is delivered as the key press it is, so the keymap decides
/// what it does, once.
/// </summary>
internal static unsafe class MacMenus
{
    static IntPtr s_target;
    static IntPtr s_main;
    static SignalWindow? s_window;
    static readonly List<NativeMenuItem> s_items = new();
    static readonly List<Keystroke?> s_equivalents = new();

    const nint ShiftMask = 1 << 17, ControlMask = 1 << 18, OptionMask = 1 << 19, CommandMask = 1 << 20;
    const nuint KeyDownType = 10;

    static IntPtr Sel(string name) => ObjC.Selector(name);
    static IntPtr App => ObjC.Send(ObjC.Class("NSApplication"), Sel("sharedApplication"));

    /// <summary>The window whose bar is shown, for the shell's checks.</summary>
    internal static SignalWindow? Window => s_window;

    /// <summary>The NSMenu shown, for the shell's checks.</summary>
    internal static IntPtr MainMenu => s_main;

    public static void Set(SignalWindow window, PlatformWindow platform, NativeMenuBar? bar)
    {
        if (bar == null)
        {
            if (s_window == window) { s_window = null; }
            return;
        }
        if (s_window == null || s_window == window || platform.HasKeyboardFocus)
        {
            Show(window, platform, bar);
        }
    }

    public static void Forget(SignalWindow window)
    {
        if (s_window == window)
        {
            s_window = null;
        }
    }

    public static void Show(SignalWindow window, PlatformWindow platform, NativeMenuBar bar)
    {
        EnsureTarget();
        var pool = ObjC.PoolPush();
        try
        {
            s_items.Clear();
            s_equivalents.Clear();
            IntPtr windowsMenu = 0, servicesMenu = 0;
            var main = NewMenu("Main");
            foreach (var menu in bar.Menus)
            {
                var sub = Build(menu, window.Keymap, ref windowsMenu, ref servicesMenu);
                if (sub == 0)
                {
                    continue;
                }

                AddSubmenuItem(main, menu.Title, sub);
            }
            ObjC.Send(App, Sel("setMainMenu:"), main);
            if (windowsMenu != 0)
            {
                ObjC.Send(App, Sel("setWindowsMenu:"), windowsMenu);
            }

            if (servicesMenu != 0)
            {
                ObjC.Send(App, Sel("setServicesMenu:"), servicesMenu);
            }

            ObjC.Release(s_main);
            s_main = main;
            s_window = window;
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>An NSMenu for <paramref name="menu"/> (owned by the caller), or 0 if nothing in it is for this platform.</summary>
    static IntPtr Build(NativeMenu menu, Keymap keymap, ref IntPtr windowsMenu, ref IntPtr servicesMenu)
    {
        var ns = NewMenu(menu.Title);
        bool any = false, lastSeparator = true;
        foreach (var item in menu.Items)
        {
            if (!item.OnThisPlatform)
            {
                continue;
            }

            if (item.Kind == NativeMenuItem.ItemKind.Separator)
            {
                if (lastSeparator)
                {
                    continue;
                }

                ObjC.Send(ns, Sel("addItem:"), ObjC.Send(ObjC.Class("NSMenuItem"), Sel("separatorItem")));
                lastSeparator = true;
                continue;
            }
            any = true;
            lastSeparator = false;
            if (item.Kind == NativeMenuItem.ItemKind.Submenu)
            {
                var sub = Build(item.Submenu!, keymap, ref windowsMenu, ref servicesMenu);
                if (sub != 0)
                {
                    AddSubmenuItem(ns, item.Text, sub);
                }

                continue;
            }
            if (item.Kind == NativeMenuItem.ItemKind.Role)
            {
                if (item.Role == MenuRole.Services)
                {
                    servicesMenu = NewMenu(item.Text);
                    AddSubmenuItem(ns, item.Text, servicesMenu);
                    continue;
                }
                if (item.Role == MenuRole.Minimize)
                {
                    windowsMenu = ns;
                }

                AddItem(ns, item, RoleSelector(item.Role), keymap, target: 0, tag: 0);
                continue;
            }
            s_items.Add(item);
            AddItem(ns, item, Sel("iodineInvoke:"), keymap, s_target, s_items.Count);
        }
        if (!any) { ObjC.Release(ns); return 0; }
        return ns;
    }

    static IntPtr NewMenu(string title)
    {
        var t = ObjC.NewString(title);
        var menu = ObjC.Send(ObjC.Send(ObjC.Class("NSMenu"), Sel("alloc")), Sel("initWithTitle:"), t);
        ObjC.Release(t);
        return menu;
    }

    static void AddSubmenuItem(IntPtr menu, string title, IntPtr submenu)
    {
        var t = ObjC.NewString(title);
        var empty = ObjC.NewString("");
        var mi = ObjC.Send(ObjC.Send(ObjC.Class("NSMenuItem"), Sel("alloc")), Sel("initWithTitle:action:keyEquivalent:"), t, 0, empty);
        ObjC.Send(mi, Sel("setSubmenu:"), submenu);
        ObjC.Send(menu, Sel("addItem:"), mi);
        ObjC.Release(mi);
        ObjC.Release(submenu);
        ObjC.Release(t);
        ObjC.Release(empty);
    }

    static void AddItem(IntPtr menu, NativeMenuItem item, IntPtr action, Keymap keymap, IntPtr target, int tag)
    {
        Keystroke? equivalent = item.ShortcutIn(keymap) is [var only] ? only : null;
        var (key, mask) = equivalent is { } k && Equivalent(k) is { } e ? e : ("", 0);
        if (key.Length == 0)
        {
            equivalent = null;
        }

        if (tag > 0)
        {
            s_equivalents.Add(item.KeymapOwnsShortcut ? equivalent : null);
        }

        var t = ObjC.NewString(item.Text);
        var ke = ObjC.NewString(key);
        var mi = ObjC.Send(ObjC.Send(ObjC.Class("NSMenuItem"), Sel("alloc")), Sel("initWithTitle:action:keyEquivalent:"), t, action, ke);
        if (key.Length > 0)
        {
            ObjC.SendInt(mi, Sel("setKeyEquivalentModifierMask:"), mask);
        }

        if (target != 0)
        {
            ObjC.Send(mi, Sel("setTarget:"), target);
        }

        if (tag > 0)
        {
            ObjC.SendInt(mi, Sel("setTag:"), tag);
        }

        ObjC.Send(menu, Sel("addItem:"), mi);
        ObjC.Release(mi);
        ObjC.Release(t);
        ObjC.Release(ke);
    }

    static IntPtr RoleSelector(MenuRole role) => Sel(role switch
    {
        MenuRole.About => "orderFrontStandardAboutPanel:",
        MenuRole.Hide => "hide:",
        MenuRole.HideOthers => "hideOtherApplications:",
        MenuRole.ShowAll => "unhideAllApplications:",
        MenuRole.Quit => "terminate:",
        MenuRole.Minimize => "performMiniaturize:",
        MenuRole.Zoom => "performZoom:",
        MenuRole.FullScreen => "toggleFullScreen:",
        MenuRole.BringAllToFront => "arrangeInFront:",
        _ => "self",
    });

    /// <summary>A keystroke as AppKit's key equivalent: the character, and the modifier mask.</summary>
    internal static (string Key, nint Mask)? Equivalent(Keystroke k)
    {
        string? key = k.Key switch
        {
            >= Key.A and <= Key.Z => ((char)('a' + (k.Key - Key.A))).ToString(),
            >= Key.D0 and <= Key.D9 => ((char)('0' + (k.Key - Key.D0))).ToString(),
            >= Key.F1 and <= Key.F12 => ((char)(0xF704 + (k.Key - Key.F1))).ToString(),
            Key.Up => "",
            Key.Down => "",
            Key.Left => "",
            Key.Right => "",
            Key.Enter => "\r",
            Key.Escape => "\u001b",
            Key.Tab => "\t",
            Key.Space => " ",
            Key.Backspace => "\b",
            Key.Delete => "",
            Key.Minus => "-",
            Key.Equal => "=",
            Key.Comma => ",",
            Key.Period => ".",
            Key.Slash => "/",
            Key.Semicolon => ";",
            Key.Apostrophe => "'",
            Key.LeftBracket => "[",
            Key.RightBracket => "]",
            Key.Backslash => "\\",
            Key.Grave => "`",
            _ => null,
        };
        if (key == null)
        {
            return null;
        }

        nint mask = 0;
        if ((k.Modifiers & Modifiers.Shift) != 0)
        {
            mask |= ShiftMask;
        }

        if ((k.Modifiers & Modifiers.Control) != 0)
        {
            mask |= ControlMask;
        }

        if ((k.Modifiers & Modifiers.Alt) != 0)
        {
            mask |= OptionMask;
        }

        if ((k.Modifiers & Modifiers.Super) != 0)
        {
            mask |= CommandMask;
        }

        return (key, mask);
    }

    static void EnsureTarget()
    {
        if (s_target != 0)
        {
            return;
        }

        var cls = ObjC.DefineClass("NSObject", "IodineMenuTarget", c =>
        {
            ObjC.AddMethod(c, "iodineInvoke:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Invoke, "v@:@");
            ObjC.AddMethod(c, "validateMenuItem:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte>)&Validate, "c@:@");
        });
        s_target = ObjC.Send(ObjC.Send(cls, Sel("alloc")), Sel("init"));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Invoke(IntPtr self, IntPtr cmd, IntPtr sender)
    {
        try
        {
            int tag = (int)ObjC.GetInt(sender, Sel("tag"));
            if (tag <= 0 || tag > s_items.Count || s_window is not { } window)
            {
                return;
            }

            var current = ObjC.Send(App, Sel("currentEvent"));
            if (current != 0 && (nuint)ObjC.GetInt(current, Sel("type")) == KeyDownType && s_equivalents[tag - 1] is { } pressed)
            {
                if (Platform.KeyDownQueued(pressed.Key))
                {
                    return;
                }

                window.Dispatch(new KeyDownEvent(pressed.Key, pressed.Modifiers));
                window.Dispatch(new KeyUpEvent(pressed.Key, pressed.Modifiers));
                return;
            }
            s_items[tag - 1].Invoke(window);
        }
        catch (Exception e) { Platform.Fail(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte Validate(IntPtr self, IntPtr cmd, IntPtr menuItem)
    {
        try
        {
            int tag = (int)ObjC.GetInt(menuItem, Sel("tag"));
            if (tag <= 0 || tag > s_items.Count)
            {
                return 1;
            }

            var item = s_items[tag - 1];
            var (enabled, on, label) = item.StateIn(s_window);
            ObjC.SendInt(menuItem, Sel("setState:"), on ? 1 : 0);
            if (item.LabelOf != null)
            {
                var t = ObjC.NewString(label);
                ObjC.Send(menuItem, Sel("setTitle:"), t);
                ObjC.Release(t);
            }
            return enabled ? (byte)1 : (byte)0;
        }
        catch (Exception e)
        {
            Platform.Fail(e);
            return 0;
        }
    }
}

/// <summary>
/// Windows menu bars: one HMENU per window, from the model. The window's procedure is wrapped so the menu's messages
/// reach us whether Windows sends or posts them: <c>WM_INITMENUPOPUP</c> as a menu opens (each item's state,
/// label and shortcut text are read then) and <c>WM_COMMAND</c> when an item is chosen. Shortcuts are shown after a
/// tab; the keys themselves go through SDL to the keymap as before, so nothing fires twice. SDL also keeps Alt and F10
/// from Windows, so the window says when one was pressed alone, and <c>WM_SYSCOMMAND</c> then gives the bar the keyboard,
/// going straight to Windows since SDL would drop it. It does so only in the active window: as Alt+Tab leaves one, SDL
/// says Alt came up before it says the keyboard went.
/// </summary>
internal static unsafe partial class WinMenus
{
    const uint MF_STRING = 0, MF_GRAYED = 1, MF_CHECKED = 8, MF_POPUP = 0x10, MF_SEPARATOR = 0x800, MF_BYCOMMAND = 0, MF_UNCHECKED = 0, MF_ENABLED = 0;
    const uint WM_COMMAND = 0x0111, WM_SYSCOMMAND = 0x0112, WM_INITMENUPOPUP = 0x0117, WM_NCDESTROY = 0x0082;
    const nuint SC_KEYMENU = 0xF100;
    const int GWLP_WNDPROC = -4;
    const int FirstId = 0x1000;

    [LibraryImport("user32.dll")] private static partial IntPtr CreateMenu();
    [LibraryImport("user32.dll")] private static partial IntPtr CreatePopupMenu();
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AppendMenuW(IntPtr menu, uint flags, nuint id, string? item);
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ModifyMenuW(IntPtr menu, uint position, uint flags, nuint id, string item);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetMenu(IntPtr hwnd, IntPtr menu);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool DrawMenuBar(IntPtr hwnd);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool DestroyMenu(IntPtr menu);
    [LibraryImport("user32.dll")] private static partial uint EnableMenuItem(IntPtr menu, uint id, uint flags);
    [LibraryImport("user32.dll")] private static partial uint CheckMenuItem(IntPtr menu, uint id, uint flags);
    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static partial IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
    [LibraryImport("user32.dll", EntryPoint = "CallWindowProcW")] private static partial nint CallWindowProc(IntPtr previous, IntPtr hwnd, uint msg, nuint wParam, nint lParam);

    [LibraryImport("user32.dll", EntryPoint = "DefWindowProcW")] private static partial nint DefWindowProc(IntPtr hwnd, uint msg, nuint wParam, nint lParam);
    [LibraryImport("user32.dll")] private static partial IntPtr GetActiveWindow();
    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")] private static partial int PostMessage(IntPtr hwnd, uint msg, nuint wParam, nint lParam);

    sealed class Bar(SignalWindow window, PlatformWindow? platform, IntPtr hmenu)
    {
        public readonly SignalWindow Window = window;
        public readonly PlatformWindow? Platform = platform;
        public IntPtr Menu = hmenu;
        public IntPtr PreviousProc;
        public readonly List<NativeMenuItem> Items = new();
        public readonly Dictionary<IntPtr, List<int>> Popups = new();
    }

    static readonly Dictionary<IntPtr, Bar> s_bars = new();

    /// <summary>The window's menu bar handle, for the shell's checks.</summary>
    internal static IntPtr MenuOf(IntPtr hwnd) => s_bars.TryGetValue(hwnd, out var b) ? b.Menu : 0;

    /// <summary>Show <paramref name="model"/> as the menu bar of the window <paramref name="hwnd"/>, or take its bar away. The shell's checks have a window of their own, with no platform window.</summary>
    public static void Set(SignalWindow window, IntPtr hwnd, PlatformWindow? platform, NativeMenuBar? model)
    {
        if (hwnd == 0)
        {
            return;
        }

        s_bars.TryGetValue(hwnd, out var bar);
        if (bar != null)
        {
            SetMenu(hwnd, 0);
            DestroyMenu(bar.Menu);
            bar.Menu = 0;
            bar.Items.Clear();
            bar.Popups.Clear();
        }
        if (model == null)
        {
            window.EnterMenuBar = null;
            DrawMenuBar(hwnd);
            return;
        }

        window.EnterMenuBar = () => PostMessage(hwnd, WM_SYSCOMMAND, SC_KEYMENU, 0);
        if (bar == null)
        {
            bar = new Bar(window, platform, 0);
            s_bars[hwnd] = bar;
            bar.PreviousProc = SetWindowLongPtr(hwnd, GWLP_WNDPROC, (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint, nuint, nint, nint>)&Proc);
        }
        bar.Menu = CreateMenu();
        foreach (var menu in model.Menus)
        {
            var popup = Build(bar, menu, window.Keymap);
            if (popup != 0)
            {
                AppendMenuW(bar.Menu, MF_POPUP | MF_STRING, (nuint)popup, Plain(menu.Title));
            }
        }
        SetMenu(hwnd, bar.Menu);
        DrawMenuBar(hwnd);
    }

    /// <summary>A menu's or item's text as Windows takes it, where one ampersand would underline the next letter instead of showing.</summary>
    internal static string Plain(string text) => text.Replace("&", "&&", StringComparison.Ordinal);

    /// <summary>The items of a menu as Windows shows them, in order: those for this platform, with no separator first, twice in a row or last.</summary>
    internal static List<NativeMenuItem> Shown(NativeMenu menu)
    {
        var shown = new List<NativeMenuItem>();
        NativeMenuItem? separator = null;
        foreach (var item in menu.Items)
        {
            if (!item.OnThisPlatform)
            {
                continue;
            }

            if (item.Kind == NativeMenuItem.ItemKind.Separator)
            {
                separator = shown.Count > 0 ? item : null;
                continue;
            }

            if (separator != null)
            {
                shown.Add(separator);
                separator = null;
            }

            shown.Add(item);
        }

        return shown;
    }

    static IntPtr Build(Bar bar, NativeMenu menu, Keymap keymap)
    {
        var popup = CreatePopupMenu();
        var ids = new List<int>();
        bool any = false;
        foreach (var item in Shown(menu))
        {
            if (item.Kind == NativeMenuItem.ItemKind.Separator)
            {
                AppendMenuW(popup, MF_SEPARATOR, 0, null);
                continue;
            }

            any = true;
            if (item.Kind == NativeMenuItem.ItemKind.Submenu)
            {
                var sub = Build(bar, item.Submenu!, keymap);
                if (sub != 0)
                {
                    AppendMenuW(popup, MF_POPUP | MF_STRING, (nuint)sub, Plain(item.Text));
                }

                continue;
            }
            bar.Items.Add(item);
            int id = FirstId + bar.Items.Count - 1;
            ids.Add(id);
            AppendMenuW(popup, MF_STRING, (nuint)id, item.LabelWithShortcut(Plain(item.Text), keymap));
        }
        if (!any) { DestroyMenu(popup); return 0; }
        bar.Popups[popup] = ids;
        return popup;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static nint Proc(IntPtr hwnd, uint msg, nuint wParam, nint lParam)
    {
        IntPtr previous = IntPtr.Zero;
        try
        {
            if (!s_bars.TryGetValue(hwnd, out var bar))
            {
                return 0;
            }

            previous = bar.PreviousProc;
            switch (msg)
            {
                case WM_INITMENUPOPUP when bar.Popups.TryGetValue((IntPtr)wParam, out var ids):
                    foreach (int id in ids)
                    {
                        var item = bar.Items[id - FirstId];
                        var (enabled, on, label) = item.StateIn(bar.Window);
                        ModifyMenuW((IntPtr)wParam, (uint)id, MF_BYCOMMAND | MF_STRING, (nuint)id, item.LabelWithShortcut(Plain(label), bar.Window.Keymap));
                        EnableMenuItem((IntPtr)wParam, (uint)id, MF_BYCOMMAND | (enabled ? MF_ENABLED : MF_GRAYED));
                        CheckMenuItem((IntPtr)wParam, (uint)id, MF_BYCOMMAND | (on ? MF_CHECKED : MF_UNCHECKED));
                    }
                    break;
                case WM_SYSCOMMAND when (wParam & 0xFFF0) == SC_KEYMENU && lParam == 0 && bar.Menu != 0 && GetActiveWindow() == hwnd:
                    return DefWindowProc(hwnd, msg, wParam, lParam);
                case WM_COMMAND when (wParam >> 16) == 0 && lParam == 0:
                    int index = (int)(wParam & 0xFFFF) - FirstId;
                    if (index < 0 || index >= bar.Items.Count)
                    {
                        break;
                    }

                    var chosen = bar.Items[index];
                    if (chosen.Kind == NativeMenuItem.ItemKind.Role)
                    {
                        DoRole(bar, chosen.Role);
                    }
                    else
                    {
                        chosen.Invoke(bar.Window);
                    }

                    return 0;
                case WM_NCDESTROY:
                    SetWindowLongPtr(hwnd, GWLP_WNDPROC, previous);
                    s_bars.Remove(hwnd);
                    break;
            }
        }
        catch (Exception e) { Platform.Fail(e); }
        return previous == IntPtr.Zero ? 0 : CallWindowProc(previous, hwnd, msg, wParam, lParam);
    }

    static void DoRole(Bar bar, MenuRole role)
    {
        switch (role)
        {
            case MenuRole.Quit: Platform.AskToQuit(); break;
            case MenuRole.Minimize: bar.Platform?.Minimize(); break;
            case MenuRole.Zoom: bar.Platform?.ToggleMaximized(); break;
            case MenuRole.FullScreen: bar.Platform?.ToggleFullScreen(); break;
        }
    }
}
