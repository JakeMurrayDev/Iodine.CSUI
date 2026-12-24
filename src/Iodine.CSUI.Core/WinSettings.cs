using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security;

using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Iodine.CSUI;

/// <summary>
/// What the person asks for in Windows's Accessibility settings. Animation effects and contrast themes are system
/// parameters, and a contrast theme's colours are the system colours; transparency effects and the text size are kept in the registry,
/// as is the accent colour. Windows tells every top-level window when a parameter changes, so a hidden one listens, and the registry's
/// keys are watched.
/// </summary>
[SupportedOSPlatform("windows")]
internal static unsafe partial class WinSettings
{
    internal const string TextSize = @"Software\Microsoft\Accessibility", Colors = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
        Accent = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent";
    const uint GetHighContrast = 0x0042, GetClientAreaAnimation = 0x1042, HighContrastOn = 1;
    const uint SettingChange = 0x001A, KeyCame = 0x0401, ToolWindow = 0x80, NoActivate = 0x08000000, Popup = 0x80000000;

    static IntPtr s_listener;
    static Action? s_changed;
    static readonly Dictionary<string, RegistryWatch> s_watches = [];

    public static SystemPreferences Read()
    {
        bool contrasts = Contrasts();
        return new()
        {
            ReduceMotion = !Animates(),
            IncreaseContrast = contrasts,
            ContrastColors = contrasts ? ThemeColors() : null,
            ReduceTransparency = Number(Colors, "EnableTransparency") == 0,
            TextScale = SystemDisplay.OfPercent(Number(TextSize, "TextScaleFactor")),
        };
    }

    /// <summary>The colours of the contrast theme that is on, which Windows gives every app as its system colours.</summary>
    static ContrastColors ThemeColors()
    {
        return new()
        {
            Background = Color(5),
            Text = Color(8),
            Link = Color(26),
            Disabled = Color(17),
            Highlight = Color(13),
            HighlightText = Color(14),
            Button = Color(15),
            ButtonText = Color(18),
        };

        static Rgba Color(int which) => SystemDisplay.OfColorRef(GetSysColor(which));
    }

    static bool Animates()
    {
        int on = 1;
        return SystemParametersInfo(GetClientAreaAnimation, 0, &on, 0) == 0 || on != 0;
    }

    static bool Contrasts()
    {
        HighContrast now = new() { Size = (uint)sizeof(HighContrast) };
        return SystemParametersInfo(GetHighContrast, now.Size, &now, 0) != 0 && (now.Flags & HighContrastOn) != 0;
    }

    /// <summary>The accent colour's shades as Explorer keeps them, or null where no one has signed in to it.</summary>
    public static byte[]? AccentPalette() => Value(Accent, "AccentPalette") as byte[];

    static int? Number(string key, string name) => Value(key, name) as int?;

    static object? Value(string key, string name)
    {
        try
        {
            using var open = Registry.CurrentUser.OpenSubKey(key);
            return open?.GetValue(name);
        }
        catch (Exception e) when (e is IOException or SecurityException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Call <paramref name="changed"/> whenever a setting may have changed, on this thread for a system parameter and on
    /// a pool thread for a registry key. The thread has to take its messages, as the platform's loop does.
    /// </summary>
    public static void Listen(Action changed)
    {
        s_changed = changed;
        if (s_listener == 0)
        {
            fixed (char* name = "IodineSettings")
            {
                var instance = GetModuleHandle(0);
                var kind = new WindowClass
                {
                    Size = (uint)sizeof(WindowClass),
                    Procedure = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint, nuint, nint, nint>)&Hear,
                    Instance = instance,
                    Name = name,
                };
                RegisterClass(&kind);
                s_listener = CreateWindow(ToolWindow | NoActivate, name, null, Popup, 0, 0, 0, 0, 0, 0, instance, 0);
            }
        }

        WatchKeys();
    }

    /// <summary>Stop what <see cref="Listen"/> started, on the same thread.</summary>
    internal static void Stop()
    {
        s_changed = null;
        DestroyWindow(s_listener);
        s_listener = 0;
        foreach (var watch in s_watches.Values)
        {
            watch.Dispose();
        }

        s_watches.Clear();
    }

    /// <summary>For checks: tell the listener what Windows tells it when a system parameter changes.</summary>
    internal static void Post() => SendMessage(s_listener, SettingChange, 0, 0);

    /// <summary>
    /// Watch every key. The text size's may not be there until the size is first changed, so the key it goes in is
    /// watched for it meanwhile, and the listener is told on its own thread when a key comes. It is told with a message
    /// of its own, since Windows refuses to post <c>WM_SETTINGCHANGE</c>.
    /// </summary>
    static void WatchKeys()
    {
        foreach (string key in (ReadOnlySpan<string>)[TextSize, Colors, Accent])
        {
            if (s_watches.ContainsKey(key))
            {
                continue;
            }

            string above = key[..key.LastIndexOf('\\')];
            if (!s_watches.ContainsKey(above) && RegistryWatch.Of(above, static () => PostMessage(s_listener, KeyCame, 0, 0), RegistryWatch.Keys) is { } coming)
            {
                s_watches.Add(above, coming);
            }

            if (RegistryWatch.Of(key, static () => s_changed?.Invoke()) is { } watch)
            {
                s_watches.Add(key, watch);
                if (s_watches.Remove(above, out var came))
                {
                    came.Dispose();
                }
            }
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static nint Hear(IntPtr window, uint message, nuint wParam, nint lParam)
    {
        try
        {
            if (message is SettingChange or KeyCame && s_changed is { } changed)
            {
                WatchKeys();
                changed();
            }
        }
        catch (Exception e) { Platform.Fail(e); }

        return DefWindowProc(window, message, wParam, lParam);
    }

    /// <summary>Calls back, on a pool thread, each time a value of a key of the current user's changes, or a key in it comes or goes.</summary>
    internal sealed partial class RegistryWatch : IDisposable
    {
        internal const uint Keys = 1, Values = 4;
        const uint FromAnyThread = 0x10000000;

        readonly RegistryKey _key;
        readonly Action _changed;
        readonly uint _what;
        readonly AutoResetEvent _signal = new(false);
        readonly RegisteredWaitHandle _wait;

        RegistryWatch(RegistryKey key, Action changed, uint what)
        {
            _key = key;
            _changed = changed;
            _what = what;
            _wait = ThreadPool.RegisterWaitForSingleObject(_signal, static (watch, _) => ((RegistryWatch)watch!).Signalled(), this, Timeout.Infinite, executeOnlyOnce: false);
        }

        /// <summary>A watch on the key at <paramref name="path"/>, or null where there is none to watch.</summary>
        public static RegistryWatch? Of(string path, Action changed, uint what = Values)
        {
            RegistryKey? key;
            try { key = Registry.CurrentUser.OpenSubKey(path); }
            catch (Exception e) when (e is IOException or SecurityException or UnauthorizedAccessException) { return null; }

            if (key is null)
            {
                return null;
            }

            var watch = new RegistryWatch(key, changed, what);
            if (watch.Arm())
            {
                return watch;
            }

            watch.Dispose();
            return null;
        }

        bool Arm() => NotifyOfChange(_key.Handle, 0, _what | FromAnyThread, _signal.SafeWaitHandle, 1) == 0;

        void Signalled()
        {
            try
            {
                Arm();
                _changed();
            }
            catch (ObjectDisposedException) { }
            catch (Exception e) { Platform.Fail(e); }
        }

        public void Dispose()
        {
            _wait.Unregister(null);
            _key.Dispose();
            _signal.Dispose();
        }

        [LibraryImport("advapi32.dll", EntryPoint = "RegNotifyChangeKeyValue")]
        private static partial int NotifyOfChange(SafeRegistryHandle key, int subtree, uint filter, SafeWaitHandle signal, int asynchronous);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct HighContrast
    {
        public uint Size, Flags;
        public char* Scheme;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WindowClass
    {
        public uint Size, Style;
        public IntPtr Procedure;
        public int ClassExtra, WindowExtra;
        public IntPtr Instance, Icon, Cursor, Background;
        public char* Menu;
        public char* Name;
        public IntPtr SmallIcon;
    }

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    internal static partial int SystemParametersInfo(uint action, uint param, void* value, uint winIni);

    [LibraryImport("user32.dll")]
    private static partial uint GetSysColor(int which);

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW")]
    private static partial IntPtr GetModuleHandle(IntPtr name);

    [LibraryImport("user32.dll", EntryPoint = "RegisterClassExW")]
    private static partial ushort RegisterClass(WindowClass* kind);

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW")]
    private static partial IntPtr CreateWindow(uint extended, char* kind, char* title, uint style, int x, int y, int width, int height,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);

    [LibraryImport("user32.dll")]
    private static partial int DestroyWindow(IntPtr window);

    [LibraryImport("user32.dll", EntryPoint = "DefWindowProcW")]
    private static partial nint DefWindowProc(IntPtr window, uint message, nuint wParam, nint lParam);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial nint SendMessage(IntPtr window, uint message, nuint wParam, nint lParam);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    private static partial int PostMessage(IntPtr window, uint message, nuint wParam, nint lParam);
}
