using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Iodine.CSUI.Testing;

using Microsoft.Win32;

using SDL;

using static Iodine.CSUI.UI;
using static SDL.SDL3;

namespace Iodine.CSUI.Bench;

/// <summary>
/// What Windows itself does with the app: its menu bar takes the keyboard for Alt and F10, a setting changed is heard,
/// its notifications take texts XML has to escape, and a title bar stays as light or dark as the app chose. The menu bar
/// and the title bar are on small windows that draw nothing, so it runs without a GPU, as on CI. Animation effects and the text size are changed for a moment and put back, and the notifications are removed.
/// </summary>
[SupportedOSPlatform("windows")]
static unsafe partial class WinDesktopCheck
{
    const uint GetAnimation = 0x1042, SetAnimation = 0x1043, KeepAndTell = 3;
    const uint CancelMode = 0x001F, KeyDown = 0x0100, Escape = 0x1B;
    const uint KeyReleased = 2, SettingChange = 0x001A;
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
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint SendMessage(IntPtr window, uint message, nuint wParam, string lParam);
    [LibraryImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    private static partial int GetAttribute(IntPtr window, int attribute, int* value, int size);
    [LibraryImport("user32.dll")]
    private static partial IntPtr SetActiveWindow(IntPtr window);
    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();
    [LibraryImport("user32.dll", EntryPoint = "keybd_event")]
    private static partial void PressKey(byte key, byte scan, uint flags, nuint extra);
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
        TitleBar(check);
        Toasts(check);
    }

    /// <summary>
    /// One of the two choices isn't the system's, whichever that is, so SDL setting the title bar by the system again shows.
    /// </summary>
    static void TitleBar(Action<string, bool, string> check)
    {
        var shown = SDL_CreateWindow("Iodine title bar check"u8, 400, 200, 0);
        var hwnd = Handle(shown);
        foreach (var chosen in new[] { SystemTheme.Dark, SystemTheme.Light, SystemTheme.Dark })
        {
            WinWindow.SetAppearance(hwnd, chosen);
            var at = Drawn(hwnd);
            SendMessage(hwnd, SettingChange, 0, "ImmersiveColorSet");
            var after = Drawn(hwnd);
            check($"a title bar is {chosen} when the app chose that, and stays so when Windows says its colors changed",
                at == chosen && after == chosen, $"{at}, then {after}, system {Platform.Theme}");
        }

        WinWindow.SetAppearance(hwnd, SystemTheme.Unknown);
        check("left to the system, a title bar is as the system is", Drawn(hwnd) == Platform.Theme, $"{Drawn(hwnd)}, system {Platform.Theme}");
        SDL_DestroyWindow(shown);
    }

    /// <summary>What Windows says it draws the title bar as, or unknown if it doesn't say. Windows 10 before 20H1 has it under 19.</summary>
    static SystemTheme Drawn(IntPtr hwnd)
    {
        int dark = 0;
        return GetAttribute(hwnd, 20, &dark, sizeof(int)) == 0 || GetAttribute(hwnd, 19, &dark, sizeof(int)) == 0
            ? dark != 0 ? SystemTheme.Dark : SystemTheme.Light
            : SystemTheme.Unknown;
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
            bool took = app.Window.Dispatch(new KeyUpEvent(key, Modifiers.None));
            var (entered, lit) = LeaveMenu(bar, pumpUntil);
            check($"{key} alone gives the menu bar the keyboard, its first menu lit, and Escape gives it back", took && entered && lit, $"taken {took}, entered {entered}, lit {lit}");
        }

        RealKeys(app, shown, hwnd, bar, check);

        var other = SDL_CreateWindow("Iodine menu bar check, another window"u8, 200, 100, 0);
        SetActiveWindow(Handle(other));
        app.Window.Dispatch(new KeyDownEvent(Key.AltLeft, Modifiers.Alt));
        app.Window.Dispatch(new KeyUpEvent(Key.AltLeft, Modifiers.None));
        check("Alt let go as Alt+Tab leaves the window doesn't open its menu bar", !LeaveMenu(bar, pumpUntil).Entered, "");

        WinMenus.Set(app.Window, hwnd, null, null);
        SDL_DestroyWindow(other);
        SDL_DestroyWindow(shown);
    }

    /// <summary>
    /// The same keys as a keyboard presses them: through Windows, to SDL, to the window. A held key repeats, as the
    /// keyboard makes it. They go to whatever window has the keyboard, so nothing is pressed unless that is ours.
    /// </summary>
    static void RealKeys(TestWindow app, SDL_Window* shown, IntPtr hwnd, IntPtr bar, Action<string, bool, string> check)
    {
        foreach (var (what, key, scan, downs) in new[] { ("Alt tapped", 0x12, 0x38, 1), ("Alt held", 0x12, 0x38, 12), ("F10 tapped", 0x79, 0x44, 1), ("F10 held", 0x79, 0x44, 12) })
        {
            SDL_RaiseWindow(shown);
            Deliver(app, 20);
            if (GetForegroundWindow() != hwnd)
            {
                Console.WriteLine($"      {what} on the keyboard: not pressed, since another app has the keyboard");
                continue;
            }

            int heard = 0;
            for (int i = 0; i < downs; i++)
            {
                PressKey((byte)key, (byte)scan, 0, 0);
                heard += Deliver(app, 4);
            }

            PressKey((byte)key, (byte)scan, KeyReleased, 0);
            var (entered, lit) = LeaveMenu(bar, done =>
            {
                for (int i = 0; i < 200 && !done(); i++)
                {
                    heard += Deliver(app, 1);
                }

                return done();
            });
            check($"{what} on the keyboard gives the menu bar the keyboard", entered && lit, $"{heard} key events, entered {entered}, lit {lit}");
        }
    }

    /// <summary>Hand SDL's key and focus events to the window as they come, for about 10 ms a pass, and count the keys.</summary>
    static int Deliver(TestWindow app, int passes)
    {
        int keys = 0;
        for (int i = 0; i < passes; i++)
        {
            SDL_Event e;
            while (SDL_PollEvent(&e))
            {
                switch ((SDL_EventType)e.type)
                {
                    case SDL_EventType.SDL_EVENT_KEY_DOWN:
                        keys++;
                        app.Window.Dispatch(new KeyDownEvent(SdlInput.MapScancode(e.key.scancode), SdlInput.Mods(e.key.mod), e.key.repeat));
                        break;
                    case SDL_EventType.SDL_EVENT_KEY_UP:
                        keys++;
                        app.Window.Dispatch(new KeyUpEvent(SdlInput.MapScancode(e.key.scancode), SdlInput.Mods(e.key.mod)));
                        break;
                    case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST:
                        app.Window.Dispatch(new WindowFocusEvent(false));
                        break;
                }
            }

            Thread.Sleep(10);
        }

        return keys;
    }

    /// <summary>
    /// Pump for a second while another thread looks for the menu bar having the keyboard, since Windows runs a loop of its
    /// own then, and presses Escape until it gives it back. Says whether it had it, and whether its first menu was lit.
    /// </summary>
    static (bool Entered, bool Lit) LeaveMenu(IntPtr bar, Func<Func<bool>, bool> pumpUntil)
    {
        uint ours = GetCurrentThreadId();
        bool entered = false, lit = false, over = false;
        var watcher = new Thread(() =>
        {
            for (int i = 0; i < 100 || MenuOwner(ours) != 0; i++)
            {
                var owner = MenuOwner(ours);
                if (owner != 0)
                {
                    entered = true;
                    lit |= (GetMenuState(bar, 0, ByPosition) & Highlighted) != 0;
                    if (lit || i > 100)
                    {
                        PostMessage(owner, KeyDown, Escape, 0);
                        PostMessage(owner, CancelMode, 0, 0);
                    }
                }

                Thread.Sleep(10);
            }

            Volatile.Write(ref over, true);
        });
        watcher.Start();
        pumpUntil(() => Volatile.Read(ref over));
        watcher.Join();
        return (entered, lit);
    }

    static IntPtr Handle(SDL_Window* window)
    {
        fixed (byte* key = SDL_PROP_WINDOW_WIN32_HWND_POINTER)
        {
            return SDL_GetPointerProperty(SDL_GetWindowProperties(window), key, 0);
        }
    }

    /// <summary>The window whose menu has <paramref name="thread"/>'s keyboard, or 0.</summary>
    static IntPtr MenuOwner(uint thread)
    {
        ThreadInfo now = new() { Size = (uint)sizeof(ThreadInfo) };
        return GetGUIThreadInfo(thread, &now) != 0 && (now.Flags & InMenuMode) != 0 ? now.MenuOwner : 0;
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

        TextGrows(pumpUntil, check);
    }

    /// <summary>
    /// Text grows when it is raised in Windows Settings, which keeps it in the registry: also the
    /// first time, when there may be no key for it yet.
    /// </summary>
    static void TextGrows(Func<Func<bool>, bool> pumpUntil, Action<string, bool, string> check)
    {
        const string Name = "TextScaleFactor";
        Preferences.FollowSystem();
        bool ready = false;
        Platform.Post(() => ready = true);
        pumpUntil(() => ready);
        Node line = default;
        using var app = new TestWindow(() => Div().SizeFull().Flex().ItemsStart().Children(
            line = Text("This line grows with the text size.")));
        float Tall() => line.BoundsIn().Size.Height;
        float before = Tall();
        object? was = null;
        bool known = false;
        using (var now = Registry.CurrentUser.OpenSubKey(WinSettings.TextSize))
        {
            known = now is not null;
            was = now?.GetValue(Name);
        }

        int other = was is 150 ? 200 : 150;
        try
        {
            using (var key = Registry.CurrentUser.CreateSubKey(WinSettings.TextSize))
            {
                key.SetValue(Name, other);
            }

            bool grew = pumpUntil(() =>
            {
                app.Draw();
                return Preferences.TextScale == other / 100f && Tall() != before;
            });
            check($"text follows the person's text size{(known ? "" : ", with no key for it before")}", grew, $"{before} px tall, then {Tall()} px at {Preferences.TextScale * 100:0}%");
        }
        finally
        {
            using var key = Registry.CurrentUser.CreateSubKey(WinSettings.TextSize);
            if (was is null)
            {
                key.DeleteValue(Name, throwOnMissingValue: false);
            }
            else
            {
                key.SetValue(Name, was);
            }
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
