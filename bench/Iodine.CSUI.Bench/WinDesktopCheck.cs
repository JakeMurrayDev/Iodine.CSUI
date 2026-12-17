using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Iodine.CSUI.Testing;

using SDL;

using static Iodine.CSUI.UI;
using static SDL.SDL3;

namespace Iodine.CSUI.Bench;

/// <summary>
/// What Windows itself does with the app: its menu bar takes the keyboard for Alt and F10, a setting changed is heard,
/// and its notifications take texts XML has to escape. The menu bar is on a small window that draws nothing, so it runs
/// without a GPU, as on CI. Animation effects are switched for a moment and put back, and the notifications are removed.
/// </summary>
[SupportedOSPlatform("windows")]
static unsafe partial class WinDesktopCheck
{
    const uint GetAnimation = 0x1042, SetAnimation = 0x1043, KeepAndTell = 3;
    const uint CancelMode = 0x001F, KeyDown = 0x0100, Escape = 0x1B;
    const uint InMenuMode = 4, ByPosition = 0x400, Highlighted = 0x80;

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    private static partial int SystemParametersInfo(uint action, uint param, void* value, uint winIni);
    [LibraryImport("user32.dll")]
    private static partial int GetGUIThreadInfo(uint thread, ThreadInfo* info);
    [LibraryImport("user32.dll")]
    private static partial uint GetMenuState(IntPtr menu, uint item, uint flags);
    [LibraryImport("user32.dll", EntryPoint = "GetMenuStringW")]
    private static partial int GetMenuString(IntPtr menu, uint item, char* text, int length, uint flags);
    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    private static partial int PostMessage(IntPtr window, uint message, nuint wParam, nint lParam);
    [LibraryImport("user32.dll")]
    private static partial IntPtr SetActiveWindow(IntPtr window);
    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();

    [StructLayout(LayoutKind.Sequential)]
    struct ThreadInfo
    {
        public uint Size, Flags;
        public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public int Left, Top, Right, Bottom;
    }

    public static void Run(Func<Func<bool>, bool> pumpUntil, Action<string, bool, string> check)
    {
        Platform.Start();
        MenuBar(pumpUntil, check);
        Settings(pumpUntil, check);
        Toasts(check);
    }

    static void MenuBar(Func<Func<bool>, bool> pumpUntil, Action<string, bool, string> check)
    {
        var shown = SDL_CreateWindow("Iodine menu bar check"u8, 400, 200, 0);
        var hwnd = Handle(shown);
        using var app = new TestWindow(static () => Div().SizeFull());
        WinMenus.Set(app.Window, hwnd, null, new NativeMenuBar(
            new NativeMenu("Find & Replace", NativeMenuItem.Run("Cut & Paste", static () => { })),
            new NativeMenu("Help", NativeMenuItem.Run("About", static () => { }))));
        var bar = WinMenus.MenuOf(hwnd);
        char* title = stackalloc char[64];
        int length = GetMenuString(bar, 0, title, 64, ByPosition);
        check("an ampersand in a menu's title is shown, not taken for an underline", new string(title, 0, length) == "Find && Replace", new string(title, 0, length));

        foreach (var (key, held) in new[] { (Key.AltLeft, Modifiers.Alt), (Key.F10, Modifiers.None) })
        {
            SetActiveWindow(hwnd);
            app.Window.Dispatch(new KeyDownEvent(key, held));
            uint thread = GetCurrentThreadId();
            bool entered = false, lit = false;
            using var over = new ManualResetEventSlim();
            var watcher = new Thread(() =>
            {
                for (int i = 0; i < 300 && !over.IsSet; i++)
                {
                    if (InMenu(thread))
                    {
                        entered = true;
                        lit |= (GetMenuState(bar, 0, ByPosition) & Highlighted) != 0;
                        PostMessage(hwnd, lit || i > 100 ? CancelMode : 0, 0, 0);
                        PostMessage(hwnd, lit || i > 100 ? KeyDown : 0, Escape, 0);
                    }

                    Thread.Sleep(10);
                }
            });
            watcher.Start();
            bool took = app.Window.Dispatch(new KeyUpEvent(key, Modifiers.None));
            pumpUntil(() => entered && !InMenu(thread));
            over.Set();
            watcher.Join();
            check($"{key} alone gives the menu bar the keyboard, its first menu lit, and Escape gives it back", took && entered && lit && !InMenu(thread), $"taken {took}, entered {entered}, lit {lit}");
        }

        var other = SDL_CreateWindow("Iodine menu bar check, another window"u8, 200, 100, 0);
        SetActiveWindow(Handle(other));
        app.Window.Dispatch(new KeyDownEvent(Key.AltLeft, Modifiers.Alt));
        app.Window.Dispatch(new KeyUpEvent(Key.AltLeft, Modifiers.None));
        bool strayed = false;
        uint ours = GetCurrentThreadId();
        using var looked = new ManualResetEventSlim();
        var look = new Thread(() =>
        {
            for (int i = 0; i < 50; i++)
            {
                if (InMenu(ours))
                {
                    strayed = true;
                    PostMessage(hwnd, CancelMode, 0, 0);
                }

                Thread.Sleep(10);
            }

            looked.Set();
        });
        look.Start();
        pumpUntil(() => looked.IsSet);
        look.Join();
        check("Alt let go as Alt+Tab leaves the window doesn't open its menu bar", !strayed, "");

        WinMenus.Set(app.Window, hwnd, null, null);
        SDL_DestroyWindow(other);
        SDL_DestroyWindow(shown);
    }

    static IntPtr Handle(SDL_Window* window)
    {
        fixed (byte* key = SDL_PROP_WINDOW_WIN32_HWND_POINTER)
        {
            return SDL_GetPointerProperty(SDL_GetWindowProperties(window), key, 0);
        }
    }

    static bool InMenu(uint thread)
    {
        ThreadInfo now = new() { Size = (uint)sizeof(ThreadInfo) };
        return GetGUIThreadInfo(thread, &now) != 0 && (now.Flags & InMenuMode) != 0;
    }

    static void Settings(Func<Func<bool>, bool> pumpUntil, Action<string, bool, string> check)
    {
        int heard = 0;
        Action changed = () => heard++;
        Platform.PreferencesChanged += changed;
        bool ready = false;
        Platform.Post(() => ready = true);
        pumpUntil(() => ready);
        int animates;
        SystemParametersInfo(GetAnimation, 0, &animates, 0);
        try
        {
            foreach (bool on in new[] { animates == 0, animates != 0 })
            {
                int before = heard;
                SystemParametersInfo(SetAnimation, 0, (void*)(on ? 1 : 0), KeepAndTell);
                bool told = pumpUntil(() => heard > before && Platform.Preferences.ReduceMotion == !on);
                check($"animation effects turned {(on ? "on" : "off")} are heard", told, $"{heard - before} events, {Platform.Preferences}");
            }
        }
        finally
        {
            SystemParametersInfo(SetAnimation, 0, (void*)(nint)animates, KeepAndTell);
            Platform.PreferencesChanged -= changed;
        }
    }

    static void Toasts(Action<string, bool, string> check)
    {
        var picture = ImageData.FromRgba(2, 2, new byte[16], premultiplied: true);
        foreach (var (what, show) in new (string, Func<uint>)[]
        {
            ("with two buttons and a picture", () => Notifications.Show("Iodine", "A check", [new("like", "Like"), new("later", "Later")], picture)),
            ("with no message", () => Notifications.Show("Iodine")),
            ("with an ampersand and quotes on a button", () => Notifications.Show("Iodine", "A check", [new("a&b", "\"Save\" & <close>")])),
            ("with what ends a CDATA section in its text", () => Notifications.Show("a ]]> b", "x[1]]]>2 \u0001")),
        })
        {
            uint id = show();
            bool off = id == 0 && Notifications.LastError!.Contains("turned off", StringComparison.Ordinal);
            check($"a notification {what} is taken{(off ? ", or the person's settings say no" : "")}", id != 0 || off, Notifications.LastError ?? "");
            if (id != 0)
            {
                Notifications.Remove(id);
            }
        }

        uint tooLong = Notifications.Show("Iodine", "A check", [new("long", new string('x', 600))]);
        check("a button Windows can't hold is refused with a reason", tooLong == 0 && Notifications.LastError!.Contains("too long", StringComparison.Ordinal), Notifications.LastError ?? "");
    }
}
