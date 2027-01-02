using System.Buffers;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;

using Iodine.CSUI.Rendering;

using SDL;

using Silk.NET.WebGPU;

using static SDL.SDL3;

namespace Iodine.CSUI;

/// <summary>Provides the application's event loop, shared by every <see cref="PlatformWindow"/>.</summary>
/// <remarks>
/// <para>The loop sleeps until there is something to do, so an idle app uses no CPU. Each pass:</para>
/// <list type="number">
/// <item>Waits for OS input, a posted action, a timer, a requested wake or a requested frame. A window that asked for a
/// frame and presented one last pass doesn't wait at all: its present waits for the display instead, which
/// paces animation to the refresh rate.</item>
/// <item>Delivers every queued OS event to its window's <see cref="PlatformWindow.Input"/>, then runs posted
/// actions and due timers (the thread's <see cref="Iodine.CSUI.Dispatcher"/>).</item>
/// <item>Raises <see cref="PlatformWindow.Frame"/> on every visible window: the app draws if something changed.</item>
/// </list>
/// <para>
/// Everything here runs on the thread that opened the first window. On macOS that must be the main thread, the one
/// that runs <c>Main</c>, since AppKit makes windows, menus and events there only; Windows and Linux take the first
/// thread to open a window as the UI thread. Do other work on other threads, and send its results to the UI with
/// <see cref="Post"/>.
/// </para>
/// <para>
/// On macOS, trackpad flicks keep scrolling after the fingers lift, and a click that activates a window also counts
/// as a click in it, as in other macOS apps.
/// </para>
/// </remarks>
public static unsafe partial class Platform
{
    static bool s_started, s_quit, s_inFrame;
    static int s_thread;
    static uint s_wakeEvent;
    static int s_wakeQueued;
    static readonly List<PlatformWindow> s_windows = new();
    static PlatformWindow?[]? s_spare = new PlatformWindow[4];
    static readonly ConcurrentQueue<Action> s_posted = new();
    static Dispatcher? s_dispatcher;
    static readonly PriorityQueue<byte, long> s_wakes = new();
    static ExceptionDispatchInfo? s_watchError;
    static GpuContext? s_gpu;

    /// <summary>Occurs when the OS switches between light and dark mode.</summary>
    public static event Action? ThemeChanged;

    /// <summary>Gets whether the OS is in light or dark mode now.</summary>
    /// <value>The OS's mode, or <see cref="SystemTheme.Unknown"/> where it doesn't say.</value>
    public static SystemTheme Theme
    {
        get
        {
            Start();
            return SDL_GetSystemTheme() switch
            {
                SDL_SystemTheme.SDL_SYSTEM_THEME_LIGHT => SystemTheme.Light,
                SDL_SystemTheme.SDL_SYSTEM_THEME_DARK => SystemTheme.Dark,
                _ => SystemTheme.Unknown,
            };
        }
    }

    /// <summary>Occurs when the user picks another accent color, on the UI thread.</summary>
    /// <remarks>
    /// It is raised on macOS when AppKit says its system colors changed, and on Windows when <see cref="AccentShades"/> has
    /// another value than before. On Linux it is raised when the desktop portal first gives a color, and when it gives another.
    /// </remarks>
    public static event Action? AccentColorChanged
    {
        add
        {
            if (value is not null)
            {
                SystemAccent.Add(value);
            }
        }

        remove
        {
            if (value is not null)
            {
                SystemAccent.Remove(value);
            }
        }
    }

    /// <summary>Gets the accent color the user picked for controls, in sRGB.</summary>
    /// <value>
    /// The color, as the OS shows it now: AppKit's control accent color on macOS, the one picked in Settings on Windows, and
    /// the one the desktop portal gives on Linux. <see langword="null"/> where the OS doesn't say, such as a Linux desktop
    /// whose portal has none.
    /// </value>
    /// <remarks>It is read each time, and needs no window.</remarks>
    public static Rgba? AccentColor => SystemAccent.Read();

    /// <summary>Gets the accent color the user picked with the lighter and darker shades Windows makes of it, in sRGB.</summary>
    /// <value>
    /// The shades, as Windows keeps them now; <see langword="null"/> on an OS that has none, which is every other.
    /// </value>
    /// <remarks>They are read each time, and need no window. <see cref="AccentColorChanged"/> says when they change.</remarks>
    public static AccentShades? AccentShades => SystemAccent.Shades();

    /// <summary>Occurs when the person changes an accessibility display setting, on the UI thread.</summary>
    /// <remarks>
    /// It is raised when <c>NSWorkspace</c> says its display options changed on macOS, and on Windows and Linux when one of
    /// <see cref="Preferences"/> has another value than before.
    /// </remarks>
    public static event Action? PreferencesChanged
    {
        add
        {
            if (value is not null)
            {
                SystemDisplay.Add(value);
            }
        }

        remove
        {
            if (value is not null)
            {
                SystemDisplay.Remove(value);
            }
        }
    }

    /// <summary>Gets what the person asks of every app: less motion, more contrast, opaque surfaces, larger text.</summary>
    /// <value>The OS's settings now; <see cref="SystemPreferences.None"/> on a Linux desktop without the settings portal.</value>
    /// <remarks>
    /// They need no window. On Linux they come from the desktop portal over D-Bus, and a call waits up to 0.3 seconds for
    /// it unless <see cref="PreferencesChanged"/> is followed, which keeps them at hand.
    /// </remarks>
    public static SystemPreferences Preferences => SystemDisplay.Read();

    /// <summary>Occurs when Low Power Mode is turned on or off, or the device gets warmer or cooler, on the UI thread.</summary>
    /// <remarks>It is raised on iOS and macOS, when <see cref="Power"/> has another value than before.</remarks>
    public static event Action? PowerChanged
    {
        add
        {
            if (value is not null)
            {
                SystemPower.Add(value);
            }
        }

        remove
        {
            if (value is not null)
            {
                SystemPower.Remove(value);
            }
        }
    }

    /// <summary>Gets whether the person saves power, and how warm the device is.</summary>
    /// <value>The state now, on iOS and macOS; elsewhere, no Low Power Mode and <see cref="HeatLevel.Normal"/>.</value>
    /// <remarks>
    /// While power is scarce the framework no longer asks a 120 Hz iPhone for its full rate after a touch. What else to do
    /// without is the app's to say. It needs no window, and an app reads it as signals through <c>Power</c>.
    /// </remarks>
    public static PowerState Power => SystemPower.Read();

    /// <summary>Windows that share a GPU device: the first window's, unless a window was given its own.</summary>
    internal static GpuContext? SharedGpu { get => s_gpu; set => s_gpu = value; }

    internal static void Start()
    {
        if (s_started)
        {
            if (Environment.CurrentManagedThreadId != s_thread)
            {
                throw new InvalidOperationException("Iodine: The platform runs on one thread: the one that opened the first window. "
                    + "Do work on other threads and send its results to the UI with Platform.Post.");
            }

            return;
        }
        if ((OperatingSystem.IsMacOS() || OperatingSystem.IsIOS()) && !SDL_IsMainThread())
        {
            throw new InvalidOperationException("Iodine: On macOS and iOS, windows open on the main thread only: the thread that runs Main. "
                + "Open them there, do other work on other threads, and send its results to the UI with Platform.Post.");
        }
        SetHints();
        if (OperatingSystem.IsIOS())
        {
            MainRunLoop.Start();
        }

        if (OperatingSystem.IsAndroid())
        {
            if (AndroidShell.Current == null)
            {
                throw new InvalidOperationException("Iodine: On Android an app starts from an activity: derive one from IodineActivity, "
                    + "of the package Iodine.CSUI.Android, and open the first window in its Main.");
            }
        }

        if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO))
        {
            throw new InvalidOperationException("Iodine: SDL_Init failed: " + SDL_GetError());
        }

        if (ApartmentAdvice() is { } advice)
        {
            Diagnostics.Report(DiagnosticOrigin.Platform, advice);
        }

        s_wakeEvent = SDL_RegisterEvents(1);
        SDL_AddEventWatch(&Watch, IntPtr.Zero);
        s_thread = Environment.CurrentManagedThreadId;
        s_dispatcher = Dispatcher.Current;
        s_dispatcher.WakeHook = Wake;
        SynchronizationContext.SetSynchronizationContext(s_dispatcher.SynchronizationContext);
        s_started = true;
    }

    /// <summary>
    /// What an app whose UI thread can't use OLE on Windows is told, or null where nothing is wrong: drag and drop
    /// between apps and input methods need a single-threaded apartment, and a Main without <c>[STAThread]</c>, as
    /// statements at the top of a file are, runs in a multithreaded one, which can't be changed once it runs.
    /// </summary>
    internal static string? ApartmentAdvice() =>
        OperatingSystem.IsWindows() && Thread.CurrentThread.GetApartmentState() != ApartmentState.STA
            ? "The UI thread is in a multithreaded apartment, where Windows' drag and drop between apps and its input methods "
                + "don't work: declare Main with [STAThread], which statements at the top of a file can't do."
            : null;

    /// <summary>
    /// What SDL is told before it starts, where a window's needs aren't a game's: among it that the screen may sleep, and what a
    /// Linux desktop says of an app that keeps it on, which would be "Playing a game". On a Mac a click with Control held is a
    /// right click, by the keys AppKit says were down at the click: those the window last heard of may be older, as for a click
    /// that brings the app forward. Under another platform's conventions, where Control selects, it isn't.
    /// </summary>
    internal static void SetHints()
    {
        SetHint(SDL_HINT_VIDEO_ALLOW_SCREENSAVER, "1"u8);
        SetHint(SDL_HINT_SCREENSAVER_INHIBIT_ACTIVITY_NAME, "Keeping the screen on"u8);
        SetHint(SDL_HINT_MAC_SCROLL_MOMENTUM, "1"u8);
        SetHint(SDL_HINT_MOUSE_FOCUS_CLICKTHROUGH, "1"u8);
        SetHint(SDL_HINT_QUIT_ON_LAST_WINDOW_CLOSE, "0"u8);
        SetHint(SDL_HINT_PEN_MOUSE_EVENTS, "0"u8);
        HintClicks();
        if (IsPhone)
        {
            SetHint(SDL_HINT_TOUCH_MOUSE_EVENTS, "0"u8);
            SetHint(SDL_HINT_MOUSE_TOUCH_EVENTS, "0"u8);
            SetHint(SDL_HINT_PEN_TOUCH_EVENTS, "0"u8);
        }

        if (OperatingSystem.IsAndroid())
        {
            SetHint(SDL_HINT_ANDROID_BLOCK_ON_PAUSE, "0"u8);
        }
    }

    static void HintClicks() =>
        SetHint(SDL_HINT_MAC_CTRL_CLICK_EMULATE_RIGHT_CLICK, PlatformConventions.Current.Platform.IsApple() ? "1"u8 : "0"u8);

    /// <summary>
    /// The conventions changed, on any thread: SDL hears what a click with Control held is now, which it looks up at each click.
    /// Those the UI thread follows are the ones that count.
    /// </summary>
    internal static void ConventionsChanged()
    {
        if (!OperatingSystem.IsMacOS() || !IsStarted)
        {
            return;
        }

        if (OnUIThread)
        {
            HintClicks();
        }
        else
        {
            Post(HintClicks);
        }
    }

    static void SetHint(ReadOnlySpan<byte> name, ReadOnlySpan<byte> value)
    {
        fixed (byte* n = name) fixed (byte* v = value)
        {
            SDL_SetHint(n, v);
        }
    }

    /// <summary>Whether the app runs on a phone or a tablet, where the system puts it away, fingers press, and a window fills its place.</summary>
    internal static bool IsPhone => OperatingSystem.IsIOS() || OperatingSystem.IsAndroid();

    /// <summary>Whether the platform has started, on any thread.</summary>
    internal static bool IsStarted => Volatile.Read(ref s_started);

    /// <summary>Has every window draw again, from any thread.</summary>
    internal static void Redraw() => Post(s_redraw);

    static readonly Action s_redraw = static () =>
    {
        foreach (var w in s_windows)
        {
            w.RequestFrame();
        }
    };

    /// <summary>Whether this is the thread the windows run on.</summary>
    internal static bool OnUIThread => s_started && Environment.CurrentManagedThreadId == s_thread;

    /// <summary>
    /// The window the system shows its own screens over when none is named, or <see langword="null"/> if the person can use none
    /// of them.
    /// </summary>
    internal static PlatformWindow? FrontWindow =>
        SceneBook<PlatformWindow>.Front(s_byUse, static w => w.TakesInput, static w => w.IsSeen);

    /// <summary>The open windows, the one the person used last first.</summary>
    static readonly List<PlatformWindow> s_byUse = [];

    /// <summary>Gets the app's open windows, in the order they opened.</summary>
    /// <value>
    /// The windows as they are now: the list follows them, so keep none of it between passes of the loop. One told to close is in it
    /// until it has: it is gone as its <see cref="PlatformWindow.Closed"/> is raised. Empty before the first.
    /// </value>
    /// <remarks>Read it on the UI thread. Every window of the app's is in it, that of <c>DevTools</c> too while it is open.</remarks>
    public static IReadOnlyList<PlatformWindow> Windows { get; } = s_windows.AsReadOnly();

    /// <summary>Gets the window the person works in: the one the keyboard goes to or, while another app has it, the one it went to last.</summary>
    /// <value>The window, or <see langword="null"/> while none is open. One told to close is never it.</value>
    /// <remarks>
    /// It is the one to show a dialog over, or to run a command of the app's menu in. While the person works in the <c>DevTools</c> of a
    /// window it is theirs, as they have a window of their own: an app that looks for one of its own by it has to expect one it
    /// didn't open. Read it on the UI thread.
    /// <see cref="PlatformWindow.IsActive"/> says whether the keyboard goes to it now.
    /// </remarks>
    public static PlatformWindow? ActiveWindow =>
        SceneBook<PlatformWindow>.Front(s_byUse, static w => w.TakesInput && !w.IsClosing, static w => !w.IsAway);

    /// <summary>The fonts the window used last draws with, which a new one shares unless it is given others.</summary>
    internal static TextSystem? SharedText => s_byUse.Count > 0 ? s_byUse[0].Text : null;

    /// <summary>The person turned to a window: it took the keyboard, or was pressed, or came to the front.</summary>
    internal static void Used(PlatformWindow window)
    {
        SceneBook<PlatformWindow>.Use(s_byUse, window);
        if (OperatingSystem.IsIOS())
        {
            UIKitScenes.Used(window);
        }
    }

    /// <summary>How many windows are open, for checks that pump the loop themselves.</summary>
    internal static int WindowCount => s_windows.Count;

    internal static void Add(PlatformWindow w)
    {
        s_windows.Add(w);
        s_byUse.Add(w);
    }

    internal static void Remove(PlatformWindow w)
    {
        s_windows.Remove(w);
        s_byUse.Remove(w);
        SyncScreen();
    }

    /// <summary>
    /// Keeps the screen on while a window the person can see asks for it, and no longer. It is worked out from the windows as they
    /// are, after each pass of the loop and as one goes, so there is nothing a window could forget to give back.
    /// </summary>
    static void SyncScreen()
    {
        bool on = false;
        if (AppState != AppState.Background)
        {
            foreach (var w in s_windows)
            {
                on |= w.KeepsScreenOn;
            }
        }

        ScreenSleep.Hold(on);
    }

    /// <summary>Gets a value indicating whether the app can have several windows open.</summary>
    /// <value>
    /// <see langword="true"/> on a desktop, and on an iPad unless the app's <c>Info.plist</c> turns it off; <see langword="false"/>
    /// on an iPhone and on Android, where opening a second window throws.
    /// </value>
    /// <remarks>
    /// An app asks before it offers to open something in a window of its own. A window on another display
    /// (<see cref="WindowOptions.ExternalDisplay"/>) opens on an iPhone too.
    /// </remarks>
    public static bool SupportsMultipleWindows => OperatingSystem.IsIOS() ? UIKitScenes.AreMany : !OperatingSystem.IsAndroid();

    /// <summary>Occurs when the person opens a window of the app from the system, on the UI thread: open one here, showing what is asked for.</summary>
    /// <remarks>
    /// <para>
    /// An iPad has its own ways to open another window of an app, and reopens the windows an app had. The first window opened
    /// before the handler returns is the one the person sees. If none is, an app with a window open has that brought forward.
    /// </para>
    /// <para>
    /// <see cref="Run"/> goes on when the last window of an app that handles this has closed, as the person can open one again.
    /// The system may still end the app then: it does once it keeps no window of the app's to reopen. Desktops have no such
    /// request, and never raise it.
    /// </para>
    /// </remarks>
    public static event Action<WindowRequest>? WindowRequested;

    /// <summary>Whether the app opens windows the person asks the system for.</summary>
    internal static bool HearsWindowRequests => WindowRequested is not null;

    internal static void RequestWindow(WindowRequest request) => WindowRequested?.Invoke(request);

    /// <summary>Starts the app the way its platform wants, and runs <paramref name="main"/> on the UI thread.</summary>
    /// <remarks>
    /// iOS starts an app itself and only then lets it open a window, so an iPhone app's whole <c>Main</c> is one call to
    /// this. When <paramref name="main"/> returns, the app ends. On the desktop, and in an Android activity's <c>Main</c>, this
    /// calls <paramref name="main"/> directly.
    /// </remarks>
    /// <param name="main">Opens the app's first window and runs it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="main"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">On iOS, the app was started already.</exception>
    public static void Launch(Action main)
    {
        ArgumentNullException.ThrowIfNull(main);
        if (!OperatingSystem.IsIOS())
        {
            main();
            return;
        }

        if (Interlocked.CompareExchange(ref s_main, main, null) != null)
        {
            throw new InvalidOperationException("Iodine: Platform.Launch starts the app once.");
        }

        AppFrameworks.Resolve();
        SDL_SetMainReady();
        UIKitScenes.Follow();
        SDL_RunApp(0, null, &Launched, 0);
    }

    static Action? s_main;

    /// <summary>
    /// Runs the app's main for SDL. An exception can't cross SDL's native frames, so it ends the app here, with its
    /// message in the log. UIKit's loop goes on after main returns, so on iOS the process ends here too.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    static int Launched(int argc, byte** argv)
    {
        try
        {
            s_main!();
            if (OperatingSystem.IsIOS())
            {
                Environment.Exit(Environment.ExitCode);
            }

            return 0;
        }
        catch (Exception error)
        {
            Environment.FailFast("Iodine: the app's main threw.", error);
            return 1;
        }
    }

    /// <summary>Runs the loop until every window has closed or <see cref="Quit"/> is called.</summary>
    /// <remarks>
    /// <para>The windows still open after <see cref="Quit"/> that <c>SignalWindow.Open</c> opened close before this returns, the newest
    /// first, and their <see cref="PlatformWindow.Closed"/> is raised. A window the app made itself is the app's to dispose.</para>
    /// <para>On an iPad it goes on without a window for an app that handles <see cref="WindowRequested"/>, until the system ends the app.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// The caller isn't the platform's thread, or on macOS isn't the main thread, or SDL failed to start.
    /// </exception>
    public static void Run()
    {
        Start();
        MayShow = true;
        s_quit = false;
        while (!s_quit && (s_windows.Count > 0 || (OperatingSystem.IsIOS() && UIKitScenes.MayOpen)))
        {
            RunOnce();
        }

        CloseFilled();
    }

    /// <summary>The open windows that were opened with their content, in the order they opened; null before the first.</summary>
    static List<IOpenWindow>? s_filled;

    /// <summary>A window goes as the loop ends, unless it has closed by then and <see cref="Emptied"/> was called.</summary>
    internal static void Filled(IOpenWindow window) => (s_filled ??= []).Add(window);

    internal static void Emptied(IOpenWindow window) => s_filled?.Remove(window);

    /// <summary>
    /// The loop has ended: closes the windows opened with their content, as nobody else holds them, so that their cleanups run and
    /// their handlers hear of it. The newest goes first, as with <c>using</c>, so an owner is there while what it opened closes. An error
    /// keeps none of the others open. What these told to close goes too, as it would at the end of a pass; one they open stays.
    /// </summary>
    internal static void CloseFilled()
    {
        if (s_filled is not { Count: > 0 } filled)
        {
            return;
        }

        ExceptionDispatchInfo? first = null;
        foreach (var window in Enumerable.Reverse(filled.ToArray()))
        {
            Try(window.Dispose, ref first);
        }

        foreach (var window in s_windows.ToArray())
        {
            if (window.IsClosing)
            {
                Try(window.Destroy, ref first);
            }
        }

        first?.Throw();

        static void Try(Action close, ref ExceptionDispatchInfo? first)
        {
            try { close(); }
            catch (Exception error) when (Diagnostics.Handled(error)) { }
            catch (Exception error) { first ??= ExceptionDispatchInfo.Capture(error); }
        }
    }

    /// <summary>Whether <see cref="Quit"/> was called, for checks that pump the loop themselves.</summary>
    internal static bool Quitting => s_quit;

    /// <summary>Makes <see cref="Run"/> return after the current pass.</summary>
    /// <remarks>
    /// It ends the app at once, asking no one: the user's own ways to quit raise <see cref="QuitRequested"/> instead. Windows opened with
    /// <c>SignalWindow.Open</c> close as <see cref="Run"/> returns, without their <see cref="PlatformWindow.CloseRequested"/>.
    /// </remarks>
    public static void Quit()
    {
        s_quit = true;
        Wake();
    }

    /// <summary>Occurs when the user asks to quit the app: from the app menu, the Dock or the tray, by its key, or as the OS logs out.</summary>
    /// <remarks>
    /// Without a handler every window is asked to close, as its close button does: one whose
    /// <see cref="PlatformWindow.CloseRequested"/> handler keeps it open keeps the app running, and the app ends when the
    /// last window has closed. With a handler, the handler decides, and calls <see cref="Quit"/> to end the app.
    /// </remarks>
    public static event Action? QuitRequested;

    /// <summary>The user asked to quit: their handler decides, or every window is asked to close.</summary>
    internal static void AskToQuit()
    {
        if (QuitRequested is { } handler)
        {
            handler();
            return;
        }

        if (s_windows.Count == 0)
        {
            Quit();
            return;
        }

        var pass = TakePass(out int count);
        try
        {
            for (int i = 0; i < count; i++)
            {
                pass[i]!.AskToClose();
            }
        }
        finally { GiveBack(pass, count); }
    }

    /// <summary>The open windows as they are now, in an array of their own, so a pass over them can open and close windows.</summary>
    static PlatformWindow?[] TakePass(out int count)
    {
        count = s_windows.Count;
        var pass = s_spare is { } spare && spare.Length >= count ? spare : new PlatformWindow[Math.Max(4, count * 2)];
        s_spare = null;
        s_windows.CopyTo(pass!);
        return pass;
    }

    static void GiveBack(PlatformWindow?[] pass, int count)
    {
        Array.Clear(pass, 0, count);
        if (s_spare is null || s_spare.Length < pass.Length)
        {
            s_spare = pass;
        }
    }

    /// <summary>Runs an action on the platform thread at the next pass of the loop, waking the loop if it is asleep.</summary>
    /// <remarks>It is safe to call from any thread, before the loop starts too.</remarks>
    /// <param name="action">The action to run.</param>
    public static void Post(Action action)
    {
        var dispatcher = s_dispatcher;
        if (dispatcher != null)
        {
            dispatcher.Post(action);
        }
        else
        {
            s_posted.Enqueue(action);
        }

        Wake();
    }

    /// <summary>Gets the platform thread's dispatcher, whose timers and posted work run in the loop.</summary>
    /// <remarks><c>await</c> continuations on the platform thread come back to it.</remarks>
    /// <value>The dispatcher, or <see langword="null"/> until the first window opens.</value>
    public static Dispatcher? Dispatcher => s_dispatcher;

    /// <summary>Wakes the loop if it is asleep.</summary>
    /// <remarks>
    /// It is safe to call from any thread, also while the UI thread waits for that thread as the app goes to the background:
    /// SDL holds a lock then that queuing an event takes, so on iOS the run loop is woken itself.
    /// </remarks>
    public static void Wake()
    {
        if (!s_started || Interlocked.Exchange(ref s_wakeQueued, 1) == 1)
        {
            return;
        }

        if (OperatingSystem.IsIOS())
        {
            MainRunLoop.Wake();
            return;
        }

        SDL_Event e = default;
        e.type = s_wakeEvent;
        SDL_PushEvent(&e);
    }

    /// <summary>Runs a pass of the loop at a time, even if nothing else happens.</summary>
    /// <remarks>
    /// It is safe to call from any thread, before the loop starts too: from a thread other than the loop's, the wake is
    /// handed over with <see cref="Post"/>, which wakes the loop to take it.
    /// </remarks>
    /// <param name="timestamp">When to run, as a <see cref="Clock.Now"/> value.</param>
    public static void WakeAt(long timestamp)
    {
        if (!s_started || Environment.CurrentManagedThreadId != s_thread)
        {
            Post(() => s_wakes.Enqueue(0, timestamp));
            return;
        }

        s_wakes.Enqueue(0, timestamp);
    }

    /// <summary>Runs a pass of the loop after a delay, even if nothing else happens.</summary>
    /// <remarks>It is safe to call from any thread, as <see cref="WakeAt"/> is.</remarks>
    /// <param name="delay">How long to wait.</param>
    public static void WakeAfter(TimeSpan delay) => WakeAt(Clock.Now + (long)(delay.TotalSeconds * System.Diagnostics.Stopwatch.Frequency));

    /// <summary>Runs one pass of the loop.</summary>
    /// <param name="wait">
    /// <see langword="true"/> to sleep until there is something to do; <see langword="false"/> to return at once, for
    /// embedding the loop in another.
    /// </param>
    /// <exception cref="InvalidOperationException">
    /// The caller isn't the platform's thread, or on macOS isn't the main thread, or SDL failed to start.
    /// </exception>
    public static void RunOnce(bool wait = true)
    {
        if (!OperatingSystem.IsIOS() && !OperatingSystem.IsMacOS())
        {
            Pass(wait);
            return;
        }

        var pool = ObjC.PoolPush();
        try { Pass(wait); }
        finally { ObjC.PoolPop(pool); }
    }

    static void Pass(bool wait)
    {
        Start();
        SDL_Event e;
        var dispatcher = s_dispatcher!;
        int timeout = 0;
        if (wait && s_posted.IsEmpty && !dispatcher.HasPosted)
        {
            timeout = Timeout(Clock.Now, out ulong rest);
            if (rest > 0)
            {
                SDL_DelayNS(rest);
            }
        }

        if (timeout != 0 && OperatingSystem.IsIOS())
        {
            if (!SDL_HasEvents((uint)SDL_EventType.SDL_EVENT_FIRST, (uint)SDL_EventType.SDL_EVENT_LAST))
            {
                MainRunLoop.Sleep(timeout);
            }

            timeout = 0;
        }

        if (SDL_WaitEventTimeout(&e, timeout))
        {
            Guarded(&e);
            while (SDL_PollEvent(&e))
            {
                Guarded(&e);
            }

            FlushPens();
        }
        try { Rethrow(); }
        catch (Exception error) when (Diagnostics.Handled(error)) { }
        Interlocked.Exchange(ref s_wakeQueued, 0);
        while (s_posted.TryDequeue(out var action))
        {
            try { action(); }
            catch (Exception error) when (Diagnostics.Handled(error)) { }
        }

        dispatcher.RunDue();
        long now = Clock.Now;
        while (s_wakes.TryPeek(out _, out long at) && at <= now)
        {
            s_wakes.Dequeue();
        }

        var pass = TakePass(out int count);
        try
        {
            s_inFrame = true;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    if (OperatingSystem.IsAndroid())
                    {
                        pass[i]!.SyncSurface();
                    }

                    if (pass[i]!.HoldsFrame(now))
                    {
                        pass[i]!.RequestFrame();
                        continue;
                    }

                    try { pass[i]!.RunFrame(); }
                    catch (Exception error) when (Diagnostics.Handled(error)) { }
                }
            }
            finally { s_inFrame = false; }
            for (int i = 0; i < count; i++)
            {
                if (pass[i]!.IsClosing)
                {
                    pass[i]!.Destroy();
                }
            }
        }
        finally { GiveBack(pass, count); }
        SyncScreen();
    }

    /// <summary>What the pens have said since the last frame goes to their windows, before the next is made.</summary>
    static void FlushPens()
    {
        if (!PlatformWindow.PenWaits)
        {
            return;
        }

        PlatformWindow.PenWaits = false;
        var pass = TakePass(out int count);
        try
        {
            for (int i = 0; i < count; i++)
            {
                try { pass[i]!.FlushPen(); }
                catch (Exception error) when (Diagnostics.Handled(error)) { }
            }
        }
        finally { GiveBack(pass, count); }
    }

    /// <summary>How long the loop may sleep: until the next requested frame or wake, or for good (-1).</summary>
    /// <param name="now">The time now.</param>
    /// <param name="rest">
    /// How many nanoseconds to sleep first when a paced frame is due within the millisecond that SDL's wait can't count,
    /// so the loop doesn't spin until then; otherwise 0.
    /// </param>
    /// <returns>The time to wait for events, in milliseconds.</returns>
    static int Timeout(long now, out ulong rest)
    {
        rest = 0;
        bool paced = false;
        long until = long.MaxValue;
        foreach (var w in s_windows)
        {
            if (w.WantsFrame)
            {
                until = Math.Min(until, w.NextFrameAt);
                paced |= w.HoldsFrame(now);
            }
        }

        if (s_wakes.TryPeek(out _, out long at))
        {
            until = Math.Min(until, at);
        }

        until = Math.Min(until, s_dispatcher!.NextDue);
        if (until == long.MaxValue)
        {
            return -1;
        }

        double ms = Clock.Between(now, until);
        if (paced && !OperatingSystem.IsIOS() && ms is > 0 and < 1)
        {
            rest = (ulong)(ms * 1_000_000);
            return 0;
        }

        return ms <= 0 ? 0 : (int)Math.Min(ms, int.MaxValue);
    }

    /// <summary>Handle an event; an error from the app's handlers that a <see cref="Diagnostics.UnhandledError"/> handler handles ends there.</summary>
    static void Guarded(SDL_Event* e)
    {
        try { Handle(e); }
        catch (Exception error) when (Diagnostics.Handled(error)) { }
    }

    /// <summary>
    /// Give an event to whom it is for. A finger is heard as itself on a phone alone: elsewhere SDL makes the mouse of the first
    /// one down as well, and it would press twice. Android's activity ends for good, whatever the app answers, and says itself
    /// what it is to open: SDL has only the path of a link.
    /// </summary>
    static void Handle(SDL_Event* e)
    {
        if (e->type == s_wakeEvent)
        {
            return;
        }

        if (Notifications.Handle(e))
        {
            return;
        }

        switch ((SDL_EventType)e->type)
        {
            case SDL_EventType.SDL_EVENT_QUIT when OperatingSystem.IsAndroid():
                Quit();
                return;
            case SDL_EventType.SDL_EVENT_QUIT:
                AskToQuit();
                return;
            case SDL_EventType.SDL_EVENT_SYSTEM_THEME_CHANGED:
                ThemeChanged?.Invoke();
                return;
            case SDL_EventType.SDL_EVENT_DISPLAY_CURRENT_MODE_CHANGED:
                foreach (var w in s_windows)
                {
                    w.SyncRefreshRate();
                }

                return;
        }
        if (e->type is (uint)SDL_EventType.SDL_EVENT_DROP_FILE && e->drop.windowID == 0)
        {
            if (!OperatingSystem.IsAndroid())
            {
                Open(new OpenRequest(Marshal.PtrToStringUTF8((IntPtr)e->drop.data) ?? "", null));
            }

            return;
        }

        if (e->type is >= (uint)SDL_EventType.SDL_EVENT_FINGER_FIRST and <= (uint)SDL_EventType.SDL_EVENT_FINGER_LAST)
        {
            if (IsPhone)
            {
                Find(e->tfinger.windowID)?.Handle(e);
            }

            return;
        }

        bool pinch = e->type is (uint)SDL_EventType.SDL_EVENT_PINCH_BEGIN or (uint)SDL_EventType.SDL_EVENT_PINCH_UPDATE or (uint)SDL_EventType.SDL_EVENT_PINCH_END;
        Find(pinch ? e->pinch.windowID : e->window.windowID)?.Handle(e);
    }

    internal static PlatformWindow? Find(SDL_WindowID id)
    {
        foreach (var w in s_windows)
        {
            if (w.Id == id)
            {
                return w;
            }
        }

        return null;
    }

    /// <summary>
    /// SDL calls this as each event is queued. While the user drags a window's edge, macOS and Windows run a
    /// loop of their own and ours waits; SDL sends a live-resize expose (data1 = 1) for each step, which may be
    /// drawn from here, so the content follows the edge instead of stretching.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static SDLBool Watch(IntPtr userdata, SDL_Event* e)
    {
        try
        {
            if (OperatingSystem.IsIOS())
            {
                MainRunLoop.Queued();
                Lifecycle((SDL_EventType)e->type);
            }
            else if (e->type == (uint)SDL_EventType.SDL_EVENT_MOUSE_WHEEL && OperatingSystem.IsMacOS())
            {
                var phase = MacWindow.ScrollPhaseNow(out bool precise);
                s_scrolls[s_scrollNext++ & (ScrollRing - 1)] = (e->wheel.timestamp, phase, precise);
            }
            else if (e->type == (uint)SDL_EventType.SDL_EVENT_WINDOW_EXPOSED && e->window.data1 == 1 && !s_inFrame)
            {
                s_inFrame = true;
                try { Find(e->window.windowID)?.LiveResize(); }
                finally { s_inFrame = false; }
            }
        }
        catch (Exception ex)
        {
            s_watchError ??= ExceptionDispatchInfo.Capture(ex);
        }
        return true;
    }

    /// <summary>Gets whether the person can see the app and use it.</summary>
    /// <value>The state; <see cref="AppState.Active"/> always on a desktop.</value>
    public static AppState AppState { get; private set; }

    /// <summary>Occurs when <see cref="AppState"/> changes, on the UI thread, before the system goes on.</summary>
    /// <remarks>
    /// On the way to <see cref="AppState.Background"/> a phone waits for the handlers, about five seconds at most: save
    /// what matters before returning, as the app may be ended while it is suspended and isn't told.
    /// </remarks>
    public static event Action? AppStateChanged;

    /// <summary>Occurs when the system is short of memory and may end the app for what it holds, on the UI thread.</summary>
    /// <remarks>
    /// Let go of what can be made again. The framework lets go of its own, and collects the garbage after the handlers, as
    /// what they let go of isn't free until then. A desktop never raises it.
    /// </remarks>
    public static event Action? MemoryLow;

    static readonly OpenQueue s_opened = new(Post);

    /// <summary>
    /// Occurs when the system asks the app to open something, on the UI thread: a link of a kind the app takes, or a
    /// document, with its URL or its path, and on iPhone and iPad the window it is for.
    /// </summary>
    /// <remarks>
    /// What the app was started with waits for the first handler, so a handler added while the app starts misses nothing. iOS
    /// and macOS ask this way; elsewhere it comes with the command line. On iPhone and iPad the framework holds the leave to use a
    /// document, as it does for one from <see cref="Dialogs"/>, until <see cref="PickedFiles.LetGo"/> or the app's end.
    /// </remarks>
    public static event Action<OpenRequest>? Opened
    {
        add => s_opened.Add(value);
        remove => s_opened.Remove(value);
    }

    internal static void Open(OpenRequest request) => s_opened.Open(request);

    /// <summary>
    /// A phone put the app away or brought it back, or is short of memory. SDL says so only here, as it happens: once it is
    /// in the background the GPU takes no more work, and the app has until this returns.
    /// </summary>
    internal static void Lifecycle(SDL_EventType type)
    {
        switch (type)
        {
            case SDL_EventType.SDL_EVENT_WILL_ENTER_BACKGROUND:
            case SDL_EventType.SDL_EVENT_WILL_ENTER_FOREGROUND:
                Become(AppState.Inactive);
                break;
            case SDL_EventType.SDL_EVENT_DID_ENTER_BACKGROUND:
                Become(AppState.Background);
                break;
            case SDL_EventType.SDL_EVENT_DID_ENTER_FOREGROUND:
                Become(AppState.Active);
                break;
            case SDL_EventType.SDL_EVENT_LOW_MEMORY:
                MemoryLow?.Invoke();
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                break;
        }
    }

    internal static void Become(AppState state)
    {
        if (state == AppState)
        {
            return;
        }

        AppState = state;
        if (state == AppState.Background)
        {
            foreach (var w in s_windows)
            {
                w.Rest();
            }
        }

        foreach (var w in s_windows)
        {
            w.RequestFrame();
        }

        if (s_started)
        {
            SyncScreen();
        }

        if (state == AppState.Active && OperatingSystem.IsIOS())
        {
            Post(GiveKeyboard);
        }

        AppStateChanged?.Invoke();
    }

    /// <summary>
    /// Gives the keyboard to the window in front as the app comes back. SDL gives it to the window that had it before, and to
    /// none if that one closed.
    /// </summary>
    internal static void GiveKeyboard()
    {
        if (FrontWindow is { } front)
        {
            UIKitScenes.Focus(front);
        }
    }

    const int ScrollRing = 64;

    /// <summary>
    /// What AppKit said about each scroll as SDL queued it, by the event's timestamp: SDL's wheel event doesn't carry the
    /// gesture's phase, and by the time it is handed to a window AppKit is handling another event.
    /// </summary>
    static readonly (ulong Timestamp, ScrollPhase Phase, bool Precise)[] s_scrolls = new (ulong, ScrollPhase, bool)[ScrollRing];
    static int s_scrollNext;

    internal static bool ScrollNoted(ulong timestamp, out ScrollPhase phase, out bool precise)
    {
        for (int i = 1; i <= ScrollRing; i++)
        {
            ref readonly var s = ref s_scrolls[(s_scrollNext - i) & (ScrollRing - 1)];
            if (s.Timestamp == timestamp)
            {
                (phase, precise) = (s.Phase, s.Precise);
                return true;
            }
        }

        (phase, precise) = (ScrollPhase.None, false);
        return false;
    }

    /// <summary>
    /// Whether SDL holds a press of <paramref name="key"/> not yet handed to a window: on macOS a menu's key
    /// equivalent may fire while the same press waits in the queue, which then reaches the window as well.
    /// </summary>
    internal static bool KeyDownQueued(Key key)
    {
        const int Max = 16;
        SDL_Event* events = stackalloc SDL_Event[Max];
        int n = SDL_PeepEvents(events, Max, SDL_EventAction.SDL_PEEKEVENT, (uint)SDL_EventType.SDL_EVENT_KEY_DOWN, (uint)SDL_EventType.SDL_EVENT_KEY_DOWN);
        for (int i = 0; i < n; i++)
        {
            if (SdlInput.MapScancode(events[i].key.scancode) == key)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Keep an exception thrown in a callback the OS made (a menu, a tray entry, a dialog), which must not unwind into
    /// native code: the loop throws it when the OS returns.
    /// </summary>
    internal static void Fail(Exception ex) => s_watchError ??= ExceptionDispatchInfo.Capture(ex);

    static void Rethrow()
    {
        var error = s_watchError;
        s_watchError = null;
        error?.Throw();
    }

    /// <summary>A null-terminated UTF-8 copy of <paramref name="s"/> in a pooled buffer; return it with <see cref="ReturnUtf8"/>.</summary>
    internal static byte[] RentUtf8(string s)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(Encoding.UTF8.GetMaxByteCount(s.Length) + 1);
        buffer[Encoding.UTF8.GetBytes(s, buffer)] = 0;
        return buffer;
    }

    internal static void ReturnUtf8(byte[] buffer) => ArrayPool<byte>.Shared.Return(buffer);
}

/// <summary>
/// Represents a native window, made by SDL3, that presents through a WebGPU surface: a CAMetalLayer on macOS, the HWND
/// on Windows, and the X11 window or Wayland surface on Linux.
/// </summary>
/// <remarks>
/// <para>Input arrives in logical pixels, the units layout uses.</para>
/// <para>
/// The window makes its accessibility adapter before it first shows, as Windows requires. The adapter does nothing until
/// an assistive technology connects.
/// </para>
/// </remarks>
public sealed unsafe partial class PlatformWindow : IOpenWindow, IClipboard, IWindowHost
{
    /// <summary>On a Mac SDL does, told by <see cref="Platform.SetHints"/>.</summary>
    bool IOpenWindow.JudgesClicks => OperatingSystem.IsMacOS();

    SDL_Window* _window;
    IntPtr _metalView;
    Surface* _surface;
    SceneRenderer _renderer;
    TextureFormat _format = TextureFormat.Bgra8Unorm;
    int _pixelWidth, _pixelHeight, _configuredWidth, _configuredHeight;
    float _scale = 1, _toLogical = 1, _density = 1;
    long _frameInterval, _paceInterval, _frameStart;
    FramePacer _pacer;
    bool _frameRequested, _presented, _backgroundChanged, _visible = true, _closing, _textInput, _disposed, _secureKeyboard, _copyable;
    Scene? _unpresented;
    TextInputKind _textKind;
    TextTraits _textTraits;
    string _title;
    CursorStyle _cursor;
    static readonly IntPtr[] s_cursors = new IntPtr[(int)CursorStyle.Grabbing + 1];
    byte[] _preeditBytes = [];
    string _preedit = "";

    /// <summary>Gets the GPU the window presents with.</summary>
    /// <value>The GPU context: the one given, or the first window's.</value>
    public GpuContext Gpu { get; }

    /// <summary>Gets a value indicating whether the system is told the window's pixels are sRGB, and converts them for the display.</summary>
    /// <value>
    /// On macOS and iOS, <see langword="true"/> if the window's layer is tagged sRGB, or extended sRGB; otherwise, <see langword="false"/>.
    /// <see langword="null"/> elsewhere, where every window's pixels are taken as sRGB.
    /// </value>
    public bool? ColorMatched => OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() ? DisplayColor.IsSrgb(SDL_Metal_GetLayer(_metalView), _taggedWide) : null;

    /// <summary>The window's AccessKit adapter: null where its native library isn't shipped.</summary>
    internal WindowAccessibility? Accessibility { get; private set; }

    /// <summary>Gets a value indicating whether a screen reader or other assistive technology is reading the window.</summary>
    /// <value><see langword="true"/> if one is connected; otherwise, <see langword="false"/>.</value>
    public bool AccessibilityActive => Accessibility?.Active ?? false;
    readonly IntPtr _nsWindow, _hwnd;

    /// <summary>The SDL window, or null once destroyed.</summary>
    internal SDL_Window* SdlWindow => _window;

    /// <summary>The window's NSWindow (macOS), or 0.</summary>
    internal IntPtr NativeWindow => _nsWindow;

    /// <summary>The window's HWND (Windows), or 0.</summary>
    internal IntPtr Hwnd => _hwnd;

    /// <summary>Whether the window has the keyboard: it is the active window.</summary>
    internal bool HasKeyboardFocus => _window != null && SDL_GetKeyboardFocus() == _window;

    bool IWindowHost.StartSystemDrag(DragData data) => StartSystemDrag(data);

    /// <inheritdoc cref="IWindowHost.StartSystemDrag"/>
    /// <remarks>
    /// It works on macOS and Windows. On macOS the session runs on in AppKit's loop; on Windows this returns once the drag
    /// has dropped or been cancelled, or the pointer has come back over the window, which leaves the drag to the app.
    /// </remarks>
    internal bool StartSystemDrag(DragData data)
    {
        if (OperatingSystem.IsMacOS() && _nsWindow != 0)
        {
            return MacDrag.Begin(_nsWindow, data.Kept());
        }

        if (OperatingSystem.IsWindows() && _hwnd != 0)
        {
            return WinDrag.Run(_hwnd, data.Kept());
        }

        return false;
    }

    bool IWindowHost.ShowsMenus => OperatingSystem.IsMacOS() && _nsWindow != 0 || OperatingSystem.IsWindows() && _hwnd != 0;

    bool IWindowHost.ShowMenu(SystemMenu menu, Point at)
    {
        int x = ToWindow(at.X), y = ToWindow(at.Y), height = ToWindow(LogicalSize.Height);
        if (OperatingSystem.IsMacOS() && _nsWindow != 0)
        {
            Platform.Post(() => { if (_nsWindow != 0) { MacPopup.Show(_nsWindow, menu, x, y, height); } });
            return true;
        }

        if (OperatingSystem.IsWindows() && _hwnd != 0)
        {
            Platform.Post(() => { if (_hwnd != 0) { WinPopup.Show(_hwnd, menu, x, y); } });
            return true;
        }

        return false;
    }

    /// <summary>Minimizes the window to the dock or taskbar.</summary>
    public void Minimize()
    {
        if (_window != null)
        {
            SDL_MinimizeWindow(_window);
        }
    }

    /// <summary>Maximizes the window, or restores it if it is maximized.</summary>
    public void ToggleMaximized()
    {
        if (_window == null)
        {
            return;
        }

        if ((SDL_GetWindowFlags(_window) & SDL_WindowFlags.SDL_WINDOW_MAXIMIZED) != 0)
        {
            SDL_RestoreWindow(_window);
        }
        else
        {
            SDL_MaximizeWindow(_window);
        }
    }

    /// <summary>Makes the window full screen, or leaves full screen.</summary>
    public void ToggleFullScreen()
    {
        if (_window == null)
        {
            return;
        }

        SDL_SetWindowFullscreen(_window, (SDL_GetWindowFlags(_window) & SDL_WindowFlags.SDL_WINDOW_FULLSCREEN) == 0);
    }

    /// <summary>Gets what the OS's accessibility API gives a screen reader for this window, one element a line, indented by depth.</summary>
    /// <remarks>
    /// Asking connects the adapter, as a screen reader would. It checks the adapter from end to end, for tests and
    /// diagnostics, and works on macOS only.
    /// </remarks>
    /// <param name="maxElements">The most elements to describe.</param>
    /// <returns>The description, or <see langword="null"/> on other platforms or without an adapter.</returns>
    public string? NativeAccessibilityTree(int maxElements = 200) =>
        OperatingSystem.IsMacOS() && Accessibility != null && _nsWindow != 0 ? NativeAccessibility.Describe(_nsWindow, maxElements) : null;

    /// <summary>Reads the window's first text field, or text area, through the OS's accessibility API, as VoiceOver does: its value, the selected range, the text in that range, and how large the outline around it is.</summary>
    /// <remarks>It works on macOS only, and makes the window's accessibility adapter active. On an Intel Mac the outline reads as 0 by 0.</remarks>
    /// <param name="multiline"><see langword="true"/> to read the first text area; <see langword="false"/> to read the first single-line field.</param>
    /// <returns>A line describing the field, or <see langword="null"/> if there is none or the platform isn't macOS.</returns>
    public string? NativeAccessibilityFieldText(bool multiline = false) =>
        OperatingSystem.IsMacOS() && Accessibility != null && _nsWindow != 0 ? NativeAccessibility.FieldText(_nsWindow, multiline) : null;

    /// <summary>Edits the window's first text field, or text area, through the OS's accessibility API, as VoiceOver does: sets its value, or selects a range of it.</summary>
    /// <remarks>It works on macOS only.</remarks>
    /// <param name="multiline"><see langword="true"/> to edit the first text area; <see langword="false"/> to edit the first single-line field.</param>
    /// <param name="value">The value to set, or <see langword="null"/> to select a range instead.</param>
    /// <param name="start">Where the range to select starts, in characters.</param>
    /// <param name="length">How many characters the range holds.</param>
    /// <returns><see langword="true"/> if there was a field to edit; otherwise, <see langword="false"/>.</returns>
    public bool NativeAccessibilityEditField(bool multiline, string? value, int start = 0, int length = 0) =>
        OperatingSystem.IsMacOS() && Accessibility != null && _nsWindow != 0 && NativeAccessibility.EditField(_nsWindow, multiline, value, start, length);

    /// <summary>Presses an element through the OS's accessibility API, as VoiceOver does.</summary>
    /// <remarks>It works on macOS only.</remarks>
    /// <param name="name">The title or label of the element to press; the first that has it is pressed.</param>
    /// <returns><see langword="true"/> if an element was pressed; otherwise, <see langword="false"/>.</returns>
    public bool NativeAccessibilityPress(string name) =>
        OperatingSystem.IsMacOS() && Accessibility != null && _nsWindow != 0 && NativeAccessibility.Press(_nsWindow, name);

    /// <inheritdoc />
    public TextSystem Text { get; }

    /// <inheritdoc />
    public Size LogicalSize => new(_pixelWidth / _scale, _pixelHeight / _scale);

    /// <inheritdoc />
    public float ScaleFactor => _scale;
    internal SDL_WindowID Id { get; }
    internal bool IsClosing => _closing;

    /// <summary>A frame was asked for, the window can show it, and the loop shouldn't sleep past <see cref="NextFrameAt"/>.</summary>
    internal bool WantsFrame => _frameRequested && Showing && !_closing && Platform.AppState != AppState.Background;

    /// <summary>
    /// When the requested frame should run. If the last frame presented, when the pacer lets it: right away where the
    /// present itself waits for the display. Otherwise one refresh after the last frame began, so a frame request
    /// that draws nothing can't spin the loop.
    /// </summary>
    internal long NextFrameAt => _presented ? _link?.Due ?? _pacer.Due : _frameStart + _frameInterval;

    /// <summary>Whether the window presented so lately that its next frame should wait, whatever woke the loop.</summary>
    internal bool HoldsFrame(long now) => _link?.Holds(now) ?? _pacer.Holds(now);

    /// <summary>Occurs when input arrives for this window: keys, text, the pointer and window focus.</summary>
    /// <remarks>
    /// Double and triple clicks are counted with the system's own interval and distance. A finger or a pen arrives as
    /// a mouse, marked by its <see cref="PointerKind"/>. Wheel deltas follow the system's natural-scrolling setting; a
    /// trackpad's come in fractions of a notch, and a wheel's in whole notches.
    /// </remarks>
    public event Action<InputEvent>? Input;

    /// <summary>Occurs when the window's size or scale changes.</summary>
    public event Action? Resized;

    /// <summary>Occurs once per pass of the loop while the window is visible, after input: draw here if anything changed.</summary>
    /// <remarks>
    /// Call <see cref="RequestFrame"/> to be called again promptly, for animation, rather than at the next input. A
    /// window nobody can see doesn't draw: on macOS, presenting to a covered window can block for a second.
    /// </remarks>
    public event Action? Frame;

    /// <summary>Occurs when the user asks to close the window.</summary>
    /// <remarks>Without a handler the window closes; with one, the handler decides.</remarks>
    public event Action? CloseRequested;

    /// <summary>Occurs once, as the window closes and its native window is destroyed.</summary>
    public event Action? Closed;

    /// <summary>Initializes a new instance of the <see cref="PlatformWindow"/> class.</summary>
    /// <remarks>
    /// The window opens on the platform's thread: the first window's, which on macOS must be the main thread. Text
    /// input stays off until <see cref="StartTextInput(Bounds, float)"/>.
    /// </remarks>
    /// <param name="title">The window's title.</param>
    /// <param name="width">The window's width, in logical pixels.</param>
    /// <param name="height">The window's height, in logical pixels.</param>
    /// <param name="text">The text system that shapes and rasterizes the window's text.</param>
    /// <param name="gpu">The GPU to present with, or <see langword="null"/> for the first window's.</param>
    /// <exception cref="InvalidOperationException">
    /// The caller isn't the platform's thread, or on macOS isn't the main thread, or SDL or WebGPU couldn't make the window.
    /// </exception>
    public PlatformWindow(string title, int width, int height, TextSystem text, GpuContext? gpu = null)
        : this(new WindowOptions { Title = title, Size = new Size(width, height) }, text, gpu)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PlatformWindow"/> class.</summary>
    /// <remarks>
    /// The window opens as the options say, on the platform's thread: the first window's, which on macOS must be the main thread. Text
    /// input stays off until <see cref="StartTextInput(Bounds, float)"/>.
    /// </remarks>
    /// <param name="options">The window's title, size and place, the limits on its size, and how it looks.</param>
    /// <param name="text">The text system that shapes and rasterizes the window's text.</param>
    /// <param name="gpu">The GPU to present with, or <see langword="null"/> for the first window's.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The caller isn't the platform's thread, or on macOS isn't the main thread, or SDL or WebGPU couldn't make the window.
    /// </exception>
    public PlatformWindow(WindowOptions options, TextSystem text, GpuContext? gpu = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        Platform.Start();
        bool waits = false;
        var place = OperatingSystem.IsIOS() ? UIKitScenes.PlaceFor(options, out waits) : null;
        Text = text;
        _title = options.Title;
        _restoreKey = options.RestoreKey;
        _away = waits;
        TakesInput = !(options.ExternalDisplay && OperatingSystem.IsIOS());
        _titleBar = options.TitleBar;
        _background = options.Background;
        var flags = SDL_WindowFlags.SDL_WINDOW_HIGH_PIXEL_DENSITY | SDL_WindowFlags.SDL_WINDOW_HIDDEN;
        if (options.Resizable)
        {
            flags |= SDL_WindowFlags.SDL_WINDOW_RESIZABLE;
        }

        if (options.AlwaysOnTop)
        {
            flags |= SDL_WindowFlags.SDL_WINDOW_ALWAYS_ON_TOP;
        }

        if (options.TitleBar == TitleBarStyle.None || (options.TitleBar == TitleBarStyle.Hidden && !OperatingSystem.IsMacOS() && !OperatingSystem.IsIOS()))
        {
            flags |= SDL_WindowFlags.SDL_WINDOW_BORDERLESS;
        }

        if (options.Background != WindowBackground.Opaque)
        {
            flags |= SDL_WindowFlags.SDL_WINDOW_TRANSPARENT;
        }

        if (OperatingSystem.IsMacOS() || OperatingSystem.IsIOS())
        {
            flags |= SDL_WindowFlags.SDL_WINDOW_METAL;
        }

        var utf8 = Platform.RentUtf8(options.Title);
        fixed (byte* t = utf8)
        {
            _window = OperatingSystem.IsIOS() ? SceneDisplays.CreateWindow(t, flags, place?.Scene ?? 0)
                : SDL_CreateWindow(t, Math.Max(1, (int)MathF.Round(options.Size.Width)), Math.Max(1, (int)MathF.Round(options.Size.Height)), flags);
        }

        Platform.ReturnUtf8(utf8);
        if (_window == null)
        {
            throw new InvalidOperationException("Iodine: SDL_CreateWindow failed: " + SDL_GetError());
        }

        Id = SDL_GetWindowID(_window);
        var props = SDL_GetWindowProperties(_window);
        _nsWindow = Pointer(props, SDL_PROP_WINDOW_COCOA_WINDOW_POINTER);
        _hwnd = Pointer(props, SDL_PROP_WINDOW_WIN32_HWND_POINTER);
        SetAppearance(AppearanceOfApp?.Invoke() ?? SystemTheme.Unknown);
        Place(options);

        bool made = gpu == null && Platform.SharedGpu == null;
        try
        {
            Gpu = gpu ?? Platform.SharedGpu ?? new GpuContext();
            if (OperatingSystem.IsAndroid())
            {
                AwaitSurface();
            }
            else
            {
                _surface = CreateSurface();
            }

            if (Gpu.Device == null)
            {
                Gpu.Initialize(_surface);
            }

            StartColors(options.ColorRange);
            _renderer = new SceneRenderer(Gpu, _format, Text, ranged: _colorRange != ColorRange.Standard);
            _renderer.Prepare(CornerCurves.OfApp?.Invoke() == CornerCurve.Continuous);
        }
        catch
        {
            Unwind(made);
            throw;
        }

        if (gpu == null)
        {
            Platform.SharedGpu ??= Gpu;
        }

        if (_background != WindowBackground.Opaque)
        {
            _alpha = TransparentAlpha();
            _renderer.ClearColor = Rgba.Transparent;
            AddMaterial();
        }

        if (OperatingSystem.IsIOS())
        {
            SDL_SetiOSAnimationCallback(_window, 1, null, 0);
            FollowUIKit(Pointer(props, SDL_PROP_WINDOW_UIKIT_WINDOW_POINTER));
        }

        if (OperatingSystem.IsAndroid())
        {
            FollowAndroid();
        }

        SyncSize(notify: false);
        if (!Platform.IsPhone)
        {
            SDL_StartTextInput(_window);
            _textInput = true;
        }

        try
        {
            Accessibility = WindowAccessibility.TryCreate(_nsWindow, _hwnd, _uiKit?.View ?? 0, () => _title, () => _scale);
            if (Accessibility is null)
            {
                Diagnostics.Report(DiagnosticOrigin.Accessibility, "No accessibility adapter: the AccessKit library isn't there or didn't start, so screen readers can't read this window.");
            }
            else if (OperatingSystem.IsIOS())
            {
                Accessibility.ToLogical = ToLogical;
            }
        }
        catch (Exception e) { Diagnostics.Report(DiagnosticOrigin.Accessibility, "No accessibility adapter: " + e.Message, e); }
        if (!waits)
        {
            SDL_ShowWindow(_window);
            Accessibility?.Shown();
        }

        State = options.State;
        _toldState = State;
        RememberPlacement();
        UpdateAccessBounds();
        FollowScreen();
        Platform.Add(this);
        Platform.MayShow = true;
        if (OperatingSystem.IsIOS())
        {
            UIKitScenes.Settle(this, place, options, waits);
        }
    }

    void Unwind(bool madeGpu)
    {
        ReleaseSurface();

        if (_metalView != 0)
        {
            SDL_Metal_DestroyView(_metalView);
            _metalView = 0;
        }

        if (madeGpu)
        {
            Gpu?.Dispose();
        }

        SDL_DestroyWindow(_window);
        _window = null;
    }

    Surface* CreateSurface()
    {
        var api = Gpu.Api;
        Surface* surface;
        if (OperatingSystem.IsAndroid())
        {
            var window = Pointer(SDL_GetWindowProperties(_window), SDL_PROP_WINDOW_ANDROID_WINDOW_POINTER);
            if (window == 0)
            {
                throw new InvalidOperationException("Iodine: Could not create a WebGPU surface: SDL did not provide an ANativeWindow.");
            }

            var native = new SurfaceDescriptorFromAndroidNativeWindow
            {
                Chain = new ChainedStruct { SType = SType.SurfaceDescriptorFromAndroidNativeWindow },
                Window = (void*)window,
            };
            var desc = new SurfaceDescriptor { NextInChain = &native.Chain };
            surface = api.InstanceCreateSurface(Gpu.Instance, &desc);
        }
        else if (OperatingSystem.IsMacOS() || OperatingSystem.IsIOS())
        {
            _metalView = SDL_Metal_CreateView(_window);
            var layer = SDL_Metal_GetLayer(_metalView);
            DisplayColor.TagSrgb(layer);
            var metal = new SurfaceDescriptorFromMetalLayer
            {
                Chain = new ChainedStruct { SType = SType.SurfaceDescriptorFromMetalLayer },
                Layer = (void*)layer,
            };
            var desc = new SurfaceDescriptor { NextInChain = &metal.Chain };
            surface = api.InstanceCreateSurface(Gpu.Instance, &desc);
        }
        else
        {
            var props = SDL_GetWindowProperties(_window);
            if (OperatingSystem.IsWindows())
            {
                var hwnd = Pointer(props, SDL_PROP_WINDOW_WIN32_HWND_POINTER);
                ValidateSurfaceHandles(isWindows: true, hwnd, 0, 0, 0, 0);
                var win = new SurfaceDescriptorFromWindowsHWND
                {
                    Chain = new ChainedStruct { SType = SType.SurfaceDescriptorFromWindowsHwnd },
                    Hwnd = (void*)hwnd,
                    Hinstance = (void*)Pointer(props, SDL_PROP_WINDOW_WIN32_INSTANCE_POINTER),
                };
                var desc = new SurfaceDescriptor { NextInChain = &win.Chain };
                surface = api.InstanceCreateSurface(Gpu.Instance, &desc);
            }
            else if (Pointer(props, SDL_PROP_WINDOW_WAYLAND_SURFACE_POINTER) is var wl and not 0)
            {
                var display = Pointer(props, SDL_PROP_WINDOW_WAYLAND_DISPLAY_POINTER);
                ValidateSurfaceHandles(isWindows: false, 0, wl, display, 0, 0);
                var wayland = new SurfaceDescriptorFromWaylandSurface
                {
                    Chain = new ChainedStruct { SType = SType.SurfaceDescriptorFromWaylandSurface },
                    Display = (void*)display,
                    Surface = (void*)wl,
                };
                var desc = new SurfaceDescriptor { NextInChain = &wayland.Chain };
                surface = api.InstanceCreateSurface(Gpu.Instance, &desc);
            }
            else
            {
                long window;
                fixed (byte* name = SDL_PROP_WINDOW_X11_WINDOW_NUMBER)
                {
                    window = SDL_GetNumberProperty(props, name, 0);
                }

                var display = Pointer(props, SDL_PROP_WINDOW_X11_DISPLAY_POINTER);
                ValidateSurfaceHandles(isWindows: false, 0, 0, 0, display, window);
                var x11 = new SurfaceDescriptorFromXlibWindow
                {
                    Chain = new ChainedStruct { SType = SType.SurfaceDescriptorFromXlibWindow },
                    Display = (void*)display,
                    Window = (ulong)window,
                };
                var desc = new SurfaceDescriptor { NextInChain = &x11.Chain };
                surface = api.InstanceCreateSurface(Gpu.Instance, &desc);
            }
        }
        if (surface == null)
        {
            throw new InvalidOperationException("Iodine: Could not create a WebGPU surface for the window.");
        }

        return surface;
    }

    /// <summary>Checks that SDL returned the native handles needed to create a WebGPU surface on Windows, Wayland or X11.</summary>
    internal static void ValidateSurfaceHandles(bool isWindows, IntPtr hwnd, IntPtr waylandSurface, IntPtr waylandDisplay, IntPtr x11Display, long x11Window)
    {
        if (isWindows)
        {
            if (hwnd == 0)
            {
                throw new InvalidOperationException("Iodine: Could not create a WebGPU surface: SDL did not provide a Win32 HWND.");
            }

            return;
        }

        if (waylandSurface != 0)
        {
            if (waylandDisplay == 0)
            {
                throw new InvalidOperationException("Iodine: Could not create a WebGPU surface: SDL provided a Wayland surface without a wl_display handle.");
            }

            return;
        }

        if (x11Display == 0 || x11Window == 0)
        {
            throw new InvalidOperationException("Iodine: Could not create a WebGPU surface: SDL did not provide a Wayland or X11 window handle.");
        }
    }

    /// <summary>Picks a non-sRGB swapchain format supported by the surface, preferring BGRA8 then RGBA8 for Vulkan and Wayland drivers.</summary>
    internal static TextureFormat SelectSurfaceFormat(ReadOnlySpan<TextureFormat> formats)
    {
        bool hasRgba = false;
        var firstUsable = TextureFormat.Undefined;
        for (int i = 0; i < formats.Length; i++)
        {
            var format = formats[i];
            if (format == TextureFormat.Bgra8Unorm)
            {
                return TextureFormat.Bgra8Unorm;
            }

            if (format == TextureFormat.Rgba8Unorm)
            {
                hasRgba = true;
            }
            else if (firstUsable == TextureFormat.Undefined && format != TextureFormat.Undefined)
            {
                firstUsable = format;
            }
        }

        return hasRgba ? TextureFormat.Rgba8Unorm : firstUsable != TextureFormat.Undefined ? firstUsable : TextureFormat.Bgra8Unorm;
    }

    void NegotiateFormat()
    {
        SurfaceCapabilities caps = default;
        Gpu.Api.SurfaceGetCapabilities(_surface, Gpu.Adapter, &caps);
        try
        {
            var span = caps.Formats != null && caps.FormatCount > 0
                ? new ReadOnlySpan<TextureFormat>(caps.Formats, (int)Math.Min(caps.FormatCount, (nuint)int.MaxValue))
                : default;
            _plainFormat = SelectSurfaceFormat(span);
            _hasWideFormat = _metalView != 0 && span.Contains(SceneRenderer.WideFormat);
        }
        finally
        {
            Gpu.Api.SurfaceCapabilitiesFreeMembers(caps);
        }
    }

    /// <summary>Computes the window's logical scale, pointer-to-logical ratio and pixel density from SDL's reported values.</summary>
    internal static (float Scale, float ToLogical, float Density) ComputeWindowScale(float density, float displayScale)
    {
        if (!float.IsFinite(density) || density <= 0)
        {
            density = 1;
        }

        float scale = float.IsFinite(displayScale) && displayScale > 0 ? displayScale : density;
        return (scale, density / scale, density);
    }

    /// <summary>Converts SDL window bounds and frame borders into physical pixel rectangles for AccessKit on Linux.</summary>
    internal static (Bounds Outer, Bounds Inner) ScaleAccessBounds(int x, int y, int w, int h, int top, int left, int bottom, int right, float density)
    {
        float factor = float.IsFinite(density) && density > 0 ? density : 1;
        return (
            new Bounds((x - left) * factor, (y - top) * factor, (w + left + right) * factor, (h + top + bottom) * factor),
            new Bounds(x * factor, y * factor, w * factor, h * factor));
    }

    static IntPtr Pointer(SDL_PropertiesID props, ReadOnlySpan<byte> name)
    {
        fixed (byte* n = name)
        {
            return SDL_GetPointerProperty(props, n, IntPtr.Zero);
        }
    }

    /// <summary>Read the window's pixel size and scale, and resize the surface to match.</summary>
    void SyncSize(bool notify)
    {
        int w, h;
        SDL_GetWindowSizeInPixels(_window, &w, &h);
        var (scale, toLogical, density) = ComputeWindowScale(SDL_GetWindowPixelDensity(_window), SDL_GetWindowDisplayScale(_window));

        bool changed = w != _pixelWidth || h != _pixelHeight || scale != _scale;
        _pixelWidth = w;
        _pixelHeight = h;
        _scale = scale;
        _toLogical = toLogical;
        _density = density;
        SyncRefreshRate();
        if (w != _configuredWidth || h != _configuredHeight)
        {
            Configure();
        }

        if (changed && notify)
        {
            Resized?.Invoke();
        }
    }

    /// <summary>
    /// Read the refresh rate of the window's display. Frames are paced to it on Linux, and nowhere if SDL doesn't know
    /// it: a guess would hold a faster display back.
    /// </summary>
    internal void SyncRefreshRate()
    {
        var mode = SDL_GetCurrentDisplayMode(SDL_GetDisplayForWindow(_window));
        float hz = mode != null ? mode->refresh_rate : 0;
        _frameInterval = (long)(System.Diagnostics.Stopwatch.Frequency / (hz > 0 ? hz : 60));
        _paceInterval = OperatingSystem.IsLinux() && hz > 0 ? _frameInterval : 0;
    }

    void Configure()
    {
        if (_surface == null || _pixelWidth <= 0 || _pixelHeight <= 0 || Gpu.IsLost || (OperatingSystem.IsAndroid() && !AndroidSurface.IsHere))
        {
            return;
        }

        var cfg = new SurfaceConfiguration
        {
            Device = Gpu.Device,
            Format = _format,
            Usage = _copyable ? TextureUsage.RenderAttachment | TextureUsage.CopySrc : TextureUsage.RenderAttachment,
            Width = SurfaceSide(_pixelWidth, Gpu.MaxTextureSide),
            Height = SurfaceSide(_pixelHeight, Gpu.MaxTextureSide),
            PresentMode = PresentMode.Fifo,
            AlphaMode = _alpha,
        };
        Gpu.Api.SurfaceConfigure(_surface, &cfg);
        TagLayer();
        _configuredWidth = _pixelWidth;
        _configuredHeight = _pixelHeight;
    }

    /// <summary>Gets the side of a window's surface for a side in device pixels, no larger than the device allows.</summary>
    /// <param name="pixels">The window's side in device pixels.</param>
    /// <param name="max">The largest texture side the device can make.</param>
    /// <returns>The side to configure the surface with; the compositor stretches a smaller surface over the window.</returns>
    internal static uint SurfaceSide(int pixels, uint max) => (uint)Math.Clamp(pixels, 1, (int)Math.Min(max, int.MaxValue));

    internal void RunFrame()
    {
        if (_closing || !Showing || _pixelWidth <= 0 || _pixelHeight <= 0 || Platform.AppState == AppState.Background)
        {
            return;
        }

        _frameRequested = false;
        SyncInsets();
        SyncColors();
        _presented = false;
        _frameStart = Clock.Now;
        Frame?.Invoke();
        if (!_presented && _unpresented is { } scene)
        {
            Present(scene);
        }

        SyncBrightness();

        if (_pointer is { } pointer)
        {
            _frameRequested |= pointer.Drawn(_presented);
        }
    }

    internal void LiveResize()
    {
        if (_closing)
        {
            return;
        }

        SyncSize(notify: true);
        RunFrame();
    }

    /// <inheritdoc />
    public void RequestFrame() => _frameRequested = true;

    GpuFrameStats IRenderHost.Present(Scene scene) => Present(scene);

    bool IRenderHost.NeedsPresent => _renderer.Stale || _backgroundChanged || _colorsChanged;

    void IRenderHost.Prepare(CornerCurve curve)
    {
        if (!_renderer.Stale)
        {
            _renderer.Prepare(curve != CornerCurve.Circular);
        }
    }

    void IRenderHost.SetBackground(Rgba color)
    {
        if (_background != WindowBackground.Opaque || _renderer.ClearColor == color)
        {
            return;
        }

        _renderer.ClearColor = color;
        _uiKit?.SetBackground(color, _metalView);
        if (OperatingSystem.IsAndroid())
        {
            AndroidShell.Current?.SetBackground(color, IsDark(color));
        }

        _backgroundChanged = true;
        _frameRequested = true;
    }

    void IRenderHost.LetGo(bool all)
    {
        if (!_closing)
        {
            _renderer.LetGo(all);
        }
    }

    /// <summary>Renders a scene on the GPU and shows it.</summary>
    /// <param name="scene">The scene to render.</param>
    /// <returns>The GPU's timings for the frame.</returns>
    internal GpuFrameStats Present(Scene scene)
    {
        if (_closing || !Showing || Platform.AppState == AppState.Background)
        {
            return default;
        }

        if (_renderer.Stale && !Renew())
        {
            _unpresented = scene;
            _frameRequested = true;
            return default;
        }

        if (_configuredWidth <= 0 || (OperatingSystem.IsAndroid() && !AndroidSurface.IsHere))
        {
            return default;
        }

        var api = Gpu.Api;
        if (scene.ReadsTarget && !_copyable)
        {
            _copyable = true;
            Configure();
        }

        bool inStep = HoldsNatives(scene);
        SurfaceTexture st;
        long asked = Clock.Now;
        api.SurfaceGetCurrentTexture(_surface, &st);
        long got = Clock.Now;
        if (st.Status != SurfaceGetCurrentTextureStatus.Success)
        {
            if (st.Texture != null)
            {
                api.TextureRelease(st.Texture);
            }

            if (st.Status is SurfaceGetCurrentTextureStatus.Outdated or SurfaceGetCurrentTextureStatus.Lost)
            {
                Configure();
            }

            if (inStep)
            {
                StepPresenter.Cancel();
            }

            _unpresented = scene;
            _frameRequested = true;
            return default;
        }

        _unpresented = null;
        (_renderer.IsWide, _renderer.Headroom) = (_screenColors.IsWide, _screenColors.Headroom);
        _shown = scene;
        var view = api.TextureCreateView(st.Texture, null);
        try
        {
            GpuFrameStats stats;
            if (!inStep)
            {
                stats = _renderer.Render(scene, _copyable ? st.Texture : null, view, wait: false);
                api.SurfacePresent(_surface);
            }
            else if (!PresentNatives(scene, st.Texture, view, out stats))
            {
                _unpresented = scene;
                _frameRequested = true;
                return default;
            }

            stats.SurfaceWaitMs = Clock.Between(asked, got);
            _presented = true;
            _pacer.Presented(_frameStart, asked, got, _paceInterval);
            _link?.Presented(_frameStart);
            if (OperatingSystem.IsAndroid())
            {
                AndroidShell.Current?.Drawn();
            }

            _backgroundChanged = _colorsChanged = false;
            return stats;
        }
        finally
        {
            api.TextureViewRelease(view);
            api.TextureRelease(st.Texture);
        }
    }

    /// <summary>
    /// Makes the renderer again on the context's new device after a loss, and configures the surface for it: the
    /// scene is then drawn whole, glyphs and images uploaded again. Where the surface is Vulkan's (Windows, Linux, Android) it
    /// is made again rather than configured for the new device, as a swapchain can't pass from one device to another.
    /// The old renderer goes last: it may hold the old device's last reference, which must outlive the old surface.
    /// </summary>
    /// <returns><see langword="true"/> when the window can draw; <see langword="false"/> while there is no device.</returns>
    bool Renew()
    {
        if (!Gpu.TryRecover(_surface))
        {
            return false;
        }

        if (OperatingSystem.IsAndroid())
        {
            ReleaseSurface();
            if (!TakeSurface())
            {
                return false;
            }

            SurfacesMade++;
        }
        else if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsIOS() && _surface != null)
        {
            ReleaseSurface();
            _surface = CreateSurface();
            SurfacesMade++;
        }

        NegotiateFormat();
        _format = ChooseFormat();
        var renderer = new SceneRenderer(Gpu, _format, Text, ranged: _colorRange != ColorRange.Standard) { ClearColor = _renderer.ClearColor };

        if (_background != WindowBackground.Opaque)
        {
            _alpha = TransparentAlpha();
        }

        _configuredWidth = _configuredHeight = 0;
        Configure();
        _natives?.Renew();
        _renderer.Dispose();
        _renderer = renderer;
        return true;
    }

    /// <summary>Gets how many times the window has made its surface again, for a new device or as Android gave it another, for checks.</summary>
    /// <value>The count since the window opened.</value>
    internal int SurfacesMade { get; private set; }

    internal void Handle(SDL_Event* e)
    {
        if (PenSaid(e))
        {
            return;
        }

        switch ((SDL_EventType)e->type)
        {
            case SDL_EventType.SDL_EVENT_KEY_DOWN when Hears(e->key) && !IsNativesKey((int)e->key.scancode, SdlInput.Mods(e->key.mod)):
                Raise(new KeyDownEvent(SdlInput.MapScancode(e->key.scancode), SdlInput.Mods(e->key.mod), e->key.repeat));
                break;
            case SDL_EventType.SDL_EVENT_KEY_UP when Hears(e->key) && !_nativeKeys.Up((int)e->key.scancode):
                Raise(new KeyUpEvent(SdlInput.MapScancode(e->key.scancode), SdlInput.Mods(e->key.mod)));
                break;
            case SDL_EventType.SDL_EVENT_TEXT_INPUT when !NativesType:
                {
                    var utf8 = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(e->text.text);
                    while (SdlInput.NextRune(ref utf8, out var rune))
                    {
                        Raise(new TextInputEvent(rune));
                    }

                    break;
                }
            case SDL_EventType.SDL_EVENT_TEXT_EDITING when !NativesType:
                Raise(Composition(e->edit.text, e->edit.start, e->edit.length));
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                Raise(new MouseMoveEvent(ToLogical(e->motion.x, e->motion.y), SdlInput.Mods(SDL_GetModState()), SdlInput.Pointer(e->motion.which)));
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN:
                Raise(new MouseDownEvent(ToLogical(e->button.x, e->button.y), SdlInput.Button(e->button.button), SdlInput.Mods(SDL_GetModState()), Math.Max(1, (int)e->button.clicks), SdlInput.Pointer(e->button.which)));
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP:
                Raise(new MouseUpEvent(ToLogical(e->button.x, e->button.y), SdlInput.Button(e->button.button), SdlInput.Mods(SDL_GetModState()), SdlInput.Pointer(e->button.which)));
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_WHEEL when !OperatingSystem.IsIOS():
                {
                    bool precise = e->wheel.x != MathF.Round(e->wheel.x) || e->wheel.y != MathF.Round(e->wheel.y);
                    var phase = ScrollPhase.None;
                    if (Platform.ScrollNoted(e->wheel.timestamp, out var noted, out bool appKitPrecise))
                    {
                        (phase, precise) = (noted, appKitPrecise);
                    }

                    var notch = WheelNotch.In(Size);
                    Raise(new ScrollWheelEvent(ToLogical(e->wheel.mouse_x, e->wheel.mouse_y),
                        new Point(-e->wheel.x * notch.X, e->wheel.y * notch.Y), SdlInput.Mods(SDL_GetModState()), precise) { Phase = phase });
                    break;
                }
            case SDL_EventType.SDL_EVENT_PINCH_BEGIN:
            case SDL_EventType.SDL_EVENT_PINCH_UPDATE:
            case SDL_EventType.SDL_EVENT_PINCH_END:
                {
                    if (!HearsPinch((SDL_EventType)e->type))
                    {
                        break;
                    }

                    float mx, my;
                    SDL_GetMouseState(&mx, &my);
                    var pinch = (SDL_EventType)e->type switch
                    {
                        SDL_EventType.SDL_EVENT_PINCH_BEGIN => PinchPhase.Began,
                        SDL_EventType.SDL_EVENT_PINCH_END => PinchPhase.Ended,
                        _ => PinchPhase.Changed,
                    };
                    Raise(new PinchEvent(ToLogical(mx, my), pinch == PinchPhase.Changed ? e->pinch.scale : 1f, pinch, SdlInput.Mods(SDL_GetModState())));
                    break;
                }
            case SDL_EventType.SDL_EVENT_DROP_FILE:
                Raise(new FileDropEvent(ToLogical(e->drop.x, e->drop.y),
                    Marshal.PtrToStringUTF8((IntPtr)e->drop.data) ?? ""));
                break;
            case SDL_EventType.SDL_EVENT_DROP_TEXT:
                Raise(new TextDropEvent(ToLogical(e->drop.x, e->drop.y),
                    Marshal.PtrToStringUTF8((IntPtr)e->drop.data) ?? ""));
                break;
            case SDL_EventType.SDL_EVENT_DROP_POSITION:
                Raise(new DropHoverEvent(ToLogical(e->drop.x, e->drop.y)));
                break;
            case SDL_EventType.SDL_EVENT_DROP_COMPLETE:
                Raise(new DropHoverEvent(default, Ended: true));
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_PIXEL_SIZE_CHANGED:
            case SDL_EventType.SDL_EVENT_WINDOW_RESIZED:
            case SDL_EventType.SDL_EVENT_WINDOW_DISPLAY_SCALE_CHANGED:
            case SDL_EventType.SDL_EVENT_WINDOW_DISPLAY_CHANGED:
                SyncSize(notify: true);
                UpdateAccessBounds();
                RememberPlacement();
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_SAFE_AREA_CHANGED:
                RequestFrame();
                break;
            case SDL_EventType.SDL_EVENT_FINGER_DOWN:
            case SDL_EventType.SDL_EVENT_FINGER_MOTION:
            case SDL_EventType.SDL_EVENT_FINGER_UP:
            case SDL_EventType.SDL_EVENT_FINGER_CANCELED:
                Finger(e->tfinger);
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE:
                Raise(new PointerLeaveEvent());
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED or SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST when OperatingSystem.IsIOS():
                SettleFocus();
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED:
                Platform.Used(this);
                Accessibility?.FocusChanged(true);
                Raise(new WindowFocusEvent(true));
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST:
                Accessibility?.FocusChanged(false);
                Raise(new WindowFocusEvent(false));
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_MOVED:
                UpdateAccessBounds();
                RememberPlacement();
                Moved?.Invoke();
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_MINIMIZED or SDL_EventType.SDL_EVENT_WINDOW_RESTORED when Platform.IsPhone:
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_MINIMIZED:
                _visible = false;
                _natives?.Rest();
                StateChanged?.Invoke();
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_HIDDEN:
            case SDL_EventType.SDL_EVENT_WINDOW_OCCLUDED:
                _visible = false;
                _natives?.Rest();
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_RESTORED:
            case SDL_EventType.SDL_EVENT_WINDOW_MAXIMIZED:
                _visible = (SDL_GetWindowFlags(_window) & (SDL_WindowFlags.SDL_WINDOW_MINIMIZED | SDL_WindowFlags.SDL_WINDOW_HIDDEN)) == 0;
                StateChanged?.Invoke();
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_ENTER_FULLSCREEN or SDL_EventType.SDL_EVENT_WINDOW_LEAVE_FULLSCREEN when OperatingSystem.IsIOS():
                TellState();
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_ENTER_FULLSCREEN:
                StateChanged?.Invoke();
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_LEAVE_FULLSCREEN:
                if (OperatingSystem.IsMacOS() && _titleBar == TitleBarStyle.Hidden && _nsWindow != 0 && !MacWindow.HasFullSizeContent(_nsWindow))
                {
                    MacWindow.HideTitleBar(_nsWindow, null);
                }

                StateChanged?.Invoke();
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_SHOWN:
            case SDL_EventType.SDL_EVENT_WINDOW_EXPOSED:
                _visible = (SDL_GetWindowFlags(_window) & Unseen) == 0;
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED:
                AskToClose();
                break;
        }

        ResumeTextInput();
    }

    /// <summary>The flags of a window that doesn't show. On a phone SDL has every window minimized while the app is inactive, when they show.</summary>
    static readonly SDL_WindowFlags Unseen = Platform.IsPhone ? SDL_WindowFlags.SDL_WINDOW_HIDDEN
        : SDL_WindowFlags.SDL_WINDOW_MINIMIZED | SDL_WindowFlags.SDL_WINDOW_HIDDEN;

    void Raise(InputEvent e)
    {
        if (e is MouseDownEvent)
        {
            Platform.Used(this);
        }

        Input?.Invoke(e);
    }

    /// <summary>AT-SPI can't ask where the window is, so it is told (X11; the other platforms ask the window).</summary>
    void UpdateAccessBounds()
    {
        if (Accessibility == null || OperatingSystem.IsMacOS() || OperatingSystem.IsWindows() || Platform.IsPhone)
        {
            return;
        }

        int x, y, w, h, top, left, bottom, right;
        SDL_GetWindowPosition(_window, &x, &y);
        SDL_GetWindowSize(_window, &w, &h);
        if (!SDL_GetWindowBordersSize(_window, &top, &left, &bottom, &right))
        {
            top = left = bottom = right = 0;
        }

        var (outer, inner) = ScaleAccessBounds(x, y, w, h, top, left, bottom, right, _density);
        Accessibility.WindowBounds(outer, inner);
    }

    Point ToLogical(float x, float y) => new(x * _toLogical, y * _toLogical);

    /// <summary>
    /// SDL gives the preedit as UTF-8 with its selection in code points. Input methods resend the same text
    /// as the cursor moves, so an unchanged preedit reuses the last string.
    /// </summary>
    CompositionEvent Composition(byte* text, int start, int length)
    {
        var utf8 = text == null ? default : MemoryMarshal.CreateReadOnlySpanFromNullTerminated(text);
        if (!utf8.SequenceEqual(_preeditBytes))
        {
            _preeditBytes = utf8.ToArray();
            _preedit = Encoding.UTF8.GetString(utf8);
        }
        var s = _preedit;
        if (start < 0) { start = int.MaxValue; length = 0; }
        int from = SdlInput.Utf16Offset(s, start);
        int to = SdlInput.Utf16Offset(s, start + (long)Math.Max(0, length));
        return new CompositionEvent(s, from, to - from);
    }

    bool _keepsScreenOn;

    void IWindowHost.KeepScreenOn(bool on) => _keepsScreenOn = on;

    /// <summary>Whether what the window shows asks for the screen to stay on, and the person can see it.</summary>
    internal bool KeepsScreenOn => _keepsScreenOn && IsSeen;

    void IWindowHost.SetCursor(CursorStyle cursor) => SetCursor(cursor);

    /// <inheritdoc cref="IWindowHost.SetCursor"/>
    internal void SetCursor(CursorStyle cursor)
    {
        if (cursor == CursorStyle.Auto)
        {
            cursor = CursorStyle.Arrow;
        }

        if (cursor == _cursor)
        {
            return;
        }

        _cursor = cursor;
        if (_pointer is { } pointer)
        {
            pointer.Changed();
            return;
        }

        ref var c = ref s_cursors[(int)cursor];
        if (c == 0)
        {
            c = (IntPtr)SDL_CreateSystemCursor(SdlInput.SystemCursor(cursor));
        }

        SDL_SetCursor((SDL_Cursor*)c);
    }

    void IWindowHost.StartTextInput(Bounds area, float cursor) => StartTextInput(area, cursor, TextInputKind.Text);

    void IWindowHost.StartTextInput(Bounds area, float cursor, TextInputKind kind) => StartTextInput(area, cursor, kind);

    void IWindowHost.StartTextInput(in TextInputArea area) => StartTextInput(area.Line, area.CaretX, area.Kind, area.Traits);

    /// <inheritdoc cref="IWindowHost.StartTextInput(Bounds, float)"/>
    internal void StartTextInput(Bounds area, float cursor = 0) => StartTextInput(area, cursor, TextInputKind.Text);

    /// <inheritdoc cref="IWindowHost.StartTextInput(Bounds, float, TextInputKind)"/>
    internal void StartTextInput(Bounds area, float cursor, TextInputKind kind, TextTraits traits = default)
    {
        if (_closing)
        {
            return;
        }

        _textArea = new TextInputArea(area, cursor, kind) { Traits = traits };
        _textWaits = null;
        if ((!_textInput || _textKind != kind || _textTraits != traits) && NativesType)
        {
            StopTextInput();
            _textWaits = _textArea;
            return;
        }

        float k = 1 / _toLogical;
        var rect = new SDL_Rect
        {
            x = (int)MathF.Floor(area.X * k),
            y = (int)MathF.Floor(area.Y * k),
            w = Math.Max(1, (int)MathF.Ceiling(area.Width * k)),
            h = Math.Max(1, (int)MathF.Ceiling(area.Height * k)),
        };
        SDL_SetTextInputArea(_window, &rect, (int)MathF.Round(cursor * k));
        if (_textInput && _textKind == kind && _textTraits == traits)
        {
            return;
        }

        if (_textInput)
        {
            SDL_StopTextInput(_window);
        }

        if (kind == TextInputKind.Password || traits != default)
        {
            var props = SDL_CreateProperties();
            try
            {
                fixed (byte* n = SDL_PROP_TEXTINPUT_TYPE_NUMBER)
                {
                    SDL_SetNumberProperty(props, n, (long)SdlInput.TextType(kind, traits));
                }

                if (traits.Capitalization != TextCapitalization.Default)
                {
                    fixed (byte* n = SDL_PROP_TEXTINPUT_CAPITALIZATION_NUMBER)
                    {
                        SDL_SetNumberProperty(props, n, (long)SdlInput.Capitals(traits.Capitalization));
                    }
                }

                if (kind == TextInputKind.Password || traits.Correction != TextCorrection.Default)
                {
                    fixed (byte* n = SDL_PROP_TEXTINPUT_AUTOCORRECT_BOOLEAN)
                    {
                        SDL_SetBooleanProperty(props, n, traits.Correction == TextCorrection.On);
                    }
                }

                SDL_StartTextInputWithProperties(_window, props);
            }
            finally { SDL_DestroyProperties(props); }
        }
        else
        {
            SDL_StartTextInput(_window);
        }

        _textInput = true;
        (_textKind, _textTraits) = (kind, traits);
        SecureKeyboard(kind == TextInputKind.Password);
    }

    void IWindowHost.StopTextInput() => StopTextInput();

    /// <inheritdoc cref="IWindowHost.StopTextInput"/>
    internal void StopTextInput()
    {
        _textWaits = null;
        if (!_textInput)
        {
            return;
        }

        _textInput = false;
        if (_window != null)
        {
            SDL_StopTextInput(_window);
        }

        SecureKeyboard(false);
    }

    /// <summary>
    /// Turns macOS's secure keyboard entry on while a password is typed, so no other process can read the keys, and off
    /// again. The OS counts the calls, so each on is matched by one off.
    /// </summary>
    void SecureKeyboard(bool on)
    {
        if (on == _secureKeyboard || !OperatingSystem.IsMacOS())
        {
            return;
        }

        _secureKeyboard = on;
        if (on)
        {
            s_secureKeyboards++;
            _ = SecureEventInput.Enable();
        }
        else
        {
            s_secureKeyboards--;
            _ = SecureEventInput.Disable();
        }
    }

    static int s_secureKeyboards;

    /// <summary>How many windows have macOS's secure keyboard entry on: 0 once no password field has focus.</summary>
    internal static int SecureKeyboards => s_secureKeyboards;

    /// <summary>Gets a value indicating whether typed text and input method composition are being delivered.</summary>
    /// <value><see langword="true"/> between <see cref="StartTextInput(Bounds, float)"/> and <see cref="StopTextInput"/>; otherwise, <see langword="false"/>.</value>
    internal bool IsTextInputActive => _textInput;

    /// <inheritdoc />
    public string? GetText() => SDL_HasClipboardText() ? SDL_GetClipboardText() : null;

    /// <inheritdoc />
    public bool HasText => SDL_HasClipboardText();

    /// <inheritdoc />
    public void SetText(string text)
    {
        var utf8 = Platform.RentUtf8(text);
        fixed (byte* t = utf8)
        {
            SDL_SetClipboardText(t);
        }

        Platform.ReturnUtf8(utf8);
    }

    /// <inheritdoc />
    /// <remarks>HTML and PNG reach other apps as AppKit's own types for them on macOS, and as "HTML Format" and "PNG" on Windows.</remarks>
    public void Set(params ReadOnlySpan<ClipboardItem> items) => ClipboardData.Set(items);

    /// <inheritdoc />
    public byte[]? Get(string mimeType) => ClipboardData.Get(mimeType);

    /// <inheritdoc />
    public IReadOnlyList<string> Formats => ClipboardData.Formats();

    /// <summary>Gets or sets the window's title.</summary>
    /// <value>The title. Setting it on a closing window does nothing.</value>
    public string Title
    {
        get => _title;
        set
        {
            if (value == _title || _closing)
            {
                return;
            }

            _title = value;
            var utf8 = Platform.RentUtf8(value);
            fixed (byte* t = utf8)
            {
                SDL_SetWindowTitle(_window, t);
            }

            Platform.ReturnUtf8(utf8);
            if (OperatingSystem.IsIOS())
            {
                UIKitScenes.Describe(this);
            }
        }
    }

    /// <summary>Runs the platform loop until every window has closed.</summary>
    /// <remarks>It is <see cref="Platform.Run"/>.</remarks>
    public void Run() => Platform.Run();

    /// <summary>The user asked to close the window: its handler decides, or it closes.</summary>
    internal void AskToClose()
    {
        if (_closing)
        {
            return;
        }

        if (CloseRequested is { } handler)
        {
            handler();
        }
        else
        {
            Close();
        }
    }

    /// <summary>Closes the window at the end of the current pass of the loop.</summary>
    public void Close()
    {
        if (_closing)
        {
            return;
        }

        _closing = true;
        SDL_HideWindow(_window);
        if (OperatingSystem.IsIOS())
        {
            UIKitScenes.Release(this);
        }

        Platform.Wake();
    }

    /// <summary>Leave the loop and release everything the window holds: text input and secure entry, its renderer, the surface and the native window.</summary>
    internal void Destroy()
    {
        _closing = true;
        FollowScreen();
        Platform.Remove(this);
        if (_window != null && Closed is { } closed)
        {
            Closed = null;
            try { closed(); }
            finally { Release(); }
            return;
        }

        Release();
    }

    void Release()
    {
        StopTextInput();
        SecureKeyboard(false);
        _link?.Dispose();
        _uiText?.Dispose();
        _androidText?.Close();
        LeaveUIKit();
        _uiKit?.Dispose();
        _natives?.Dispose();
        _natives = null;
        _renderer.Dispose();
        Accessibility?.Dispose();
        Accessibility = null;
        ReleaseSurface();
        if (_metalView != 0)
        {
            SDL_Metal_DestroyView(_metalView);
            _metalView = 0;
        }
        if (_window != null)
        {
            if (OperatingSystem.IsIOS())
            {
                UIKitSheet.Leave(this);
                UIKitScenes.Leave(this);
                UIKitHaptics.Leave(this);
            }

            SDL_DestroyWindow(_window);
            _window = null;
            if (OperatingSystem.IsIOS())
            {
                UIWindow = 0;
                UIKitScenes.Release(this);
                UIKitScenes.End(_place);
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Destroy();
    }
}

/// <summary>SDL's keys, buttons, modifiers and text, in the framework's terms.</summary>
internal static class SdlInput
{
    /// <summary>What SDL calls the text of a field, which an on-screen keyboard outside iOS goes by.</summary>
    public static SDL_TextInputType TextType(TextInputKind kind, TextTraits traits)
    {
        bool digits = traits.Keyboard is TextKeyboard.Digits or TextKeyboard.Decimal or TextKeyboard.Phone;
        return kind == TextInputKind.Password
            ? digits ? SDL_TextInputType.SDL_TEXTINPUT_TYPE_NUMBER_PASSWORD_HIDDEN : SDL_TextInputType.SDL_TEXTINPUT_TYPE_TEXT_PASSWORD_HIDDEN
            : digits ? SDL_TextInputType.SDL_TEXTINPUT_TYPE_NUMBER
            : traits.Keyboard == TextKeyboard.Email ? SDL_TextInputType.SDL_TEXTINPUT_TYPE_TEXT_EMAIL
            : traits.Content switch
            {
                TextContent.Username => SDL_TextInputType.SDL_TEXTINPUT_TYPE_TEXT_USERNAME,
                >= TextContent.Name and <= TextContent.Nickname or TextContent.CardName => SDL_TextInputType.SDL_TEXTINPUT_TYPE_TEXT_NAME,
                _ => SDL_TextInputType.SDL_TEXTINPUT_TYPE_TEXT,
            };
    }

    public static SDL_Capitalization Capitals(TextCapitalization capitals) => capitals switch
    {
        TextCapitalization.Words => SDL_Capitalization.SDL_CAPITALIZE_WORDS,
        TextCapitalization.Sentences => SDL_Capitalization.SDL_CAPITALIZE_SENTENCES,
        TextCapitalization.All => SDL_Capitalization.SDL_CAPITALIZE_LETTERS,
        _ => SDL_Capitalization.SDL_CAPITALIZE_NONE,
    };

    /// <summary>The key at a physical position, named by the US layout, as <see cref="Key"/> is.</summary>
    public static Key MapScancode(SDL_Scancode s)
    {
        if (s is >= SDL_Scancode.SDL_SCANCODE_A and <= SDL_Scancode.SDL_SCANCODE_Z)
        {
            return (Key)((int)Key.A + (s - SDL_Scancode.SDL_SCANCODE_A));
        }
        if (s is >= SDL_Scancode.SDL_SCANCODE_1 and <= SDL_Scancode.SDL_SCANCODE_9)
        {
            return (Key)((int)Key.D1 + (s - SDL_Scancode.SDL_SCANCODE_1));
        }

        if (s is >= SDL_Scancode.SDL_SCANCODE_F1 and <= SDL_Scancode.SDL_SCANCODE_F12)
        {
            return (Key)((int)Key.F1 + (s - SDL_Scancode.SDL_SCANCODE_F1));
        }

        if (s is >= SDL_Scancode.SDL_SCANCODE_KP_1 and <= SDL_Scancode.SDL_SCANCODE_KP_9)
        {
            return (Key)((int)Key.Numpad1 + (s - SDL_Scancode.SDL_SCANCODE_KP_1));
        }

        return s switch
        {
            SDL_Scancode.SDL_SCANCODE_0 => Key.D0,
            SDL_Scancode.SDL_SCANCODE_KP_0 => Key.Numpad0,
            SDL_Scancode.SDL_SCANCODE_SPACE => Key.Space,
            SDL_Scancode.SDL_SCANCODE_RETURN or SDL_Scancode.SDL_SCANCODE_KP_ENTER => Key.Enter,
            SDL_Scancode.SDL_SCANCODE_ESCAPE => Key.Escape,
            SDL_Scancode.SDL_SCANCODE_TAB => Key.Tab,
            SDL_Scancode.SDL_SCANCODE_BACKSPACE => Key.Backspace,
            SDL_Scancode.SDL_SCANCODE_DELETE => Key.Delete,
            SDL_Scancode.SDL_SCANCODE_INSERT => Key.Insert,
            SDL_Scancode.SDL_SCANCODE_LEFT => Key.Left,
            SDL_Scancode.SDL_SCANCODE_RIGHT => Key.Right,
            SDL_Scancode.SDL_SCANCODE_UP => Key.Up,
            SDL_Scancode.SDL_SCANCODE_DOWN => Key.Down,
            SDL_Scancode.SDL_SCANCODE_HOME => Key.Home,
            SDL_Scancode.SDL_SCANCODE_END => Key.End,
            SDL_Scancode.SDL_SCANCODE_PAGEUP => Key.PageUp,
            SDL_Scancode.SDL_SCANCODE_PAGEDOWN => Key.PageDown,
            SDL_Scancode.SDL_SCANCODE_MINUS => Key.Minus,
            SDL_Scancode.SDL_SCANCODE_EQUALS => Key.Equal,
            SDL_Scancode.SDL_SCANCODE_LEFTBRACKET => Key.LeftBracket,
            SDL_Scancode.SDL_SCANCODE_RIGHTBRACKET => Key.RightBracket,
            SDL_Scancode.SDL_SCANCODE_BACKSLASH => Key.Backslash,
            SDL_Scancode.SDL_SCANCODE_SEMICOLON => Key.Semicolon,
            SDL_Scancode.SDL_SCANCODE_APOSTROPHE => Key.Apostrophe,
            SDL_Scancode.SDL_SCANCODE_COMMA => Key.Comma,
            SDL_Scancode.SDL_SCANCODE_PERIOD => Key.Period,
            SDL_Scancode.SDL_SCANCODE_SLASH => Key.Slash,
            SDL_Scancode.SDL_SCANCODE_GRAVE => Key.Grave,
            SDL_Scancode.SDL_SCANCODE_LSHIFT => Key.ShiftLeft,
            SDL_Scancode.SDL_SCANCODE_RSHIFT => Key.ShiftRight,
            SDL_Scancode.SDL_SCANCODE_LCTRL => Key.ControlLeft,
            SDL_Scancode.SDL_SCANCODE_RCTRL => Key.ControlRight,
            SDL_Scancode.SDL_SCANCODE_LALT => Key.AltLeft,
            SDL_Scancode.SDL_SCANCODE_RALT => Key.AltRight,
            SDL_Scancode.SDL_SCANCODE_LGUI => Key.SuperLeft,
            SDL_Scancode.SDL_SCANCODE_RGUI => Key.SuperRight,
            SDL_Scancode.SDL_SCANCODE_CAPSLOCK => Key.CapsLock,
            SDL_Scancode.SDL_SCANCODE_APPLICATION or SDL_Scancode.SDL_SCANCODE_MENU => Key.Menu,
            SDL_Scancode.SDL_SCANCODE_KP_PERIOD => Key.NumpadDecimal,
            SDL_Scancode.SDL_SCANCODE_KP_DIVIDE => Key.NumpadDivide,
            SDL_Scancode.SDL_SCANCODE_KP_MULTIPLY => Key.NumpadMultiply,
            SDL_Scancode.SDL_SCANCODE_KP_MINUS => Key.NumpadSubtract,
            SDL_Scancode.SDL_SCANCODE_KP_PLUS => Key.NumpadAdd,
            _ => Key.Unknown,
        };
    }

    public static Modifiers Mods(SDL_Keymod m)
    {
        var r = Modifiers.None;
        if ((m & SDL_Keymod.SDL_KMOD_SHIFT) != 0)
        {
            r |= Modifiers.Shift;
        }

        if ((m & SDL_Keymod.SDL_KMOD_CTRL) != 0)
        {
            r |= Modifiers.Control;
        }

        if ((m & SDL_Keymod.SDL_KMOD_ALT) != 0)
        {
            r |= Modifiers.Alt;
        }

        if ((m & SDL_Keymod.SDL_KMOD_GUI) != 0)
        {
            r |= Modifiers.Super;
        }

        return r;
    }

    /// <summary>What a mouse event came from: SDL makes mouse events from touches, with this id. A pen's events are its own (<see cref="PenTracker"/>).</summary>
    public static PointerKind Pointer(SDL_MouseID which) =>
        which == SDL_TOUCH_MOUSEID ? PointerKind.Touch : PointerKind.Mouse;

    public static MouseButton Button(byte b) => b switch
    {
        2 => MouseButton.Middle,
        3 => MouseButton.Right,
        4 => MouseButton.Back,
        5 => MouseButton.Forward,
        _ => MouseButton.Left,
    };

    /// <summary>
    /// The next character typed in <paramref name="utf8"/>, skipping control characters and malformed bytes.
    /// SDL delivers typed text as UTF-8 and a single key can type several characters (or one outside the BMP).
    /// </summary>
    public static bool NextRune(ref ReadOnlySpan<byte> utf8, out Rune rune)
    {
        while (!utf8.IsEmpty)
        {
            var status = Rune.DecodeFromUtf8(utf8, out rune, out int used);
            utf8 = utf8[Math.Max(1, used)..];
            if (status == OperationStatus.Done && !Rune.IsControl(rune))
            {
                return true;
            }
        }
        rune = default;
        return false;
    }

    /// <summary>The UTF-16 offset of the <paramref name="codePoints"/>th code point of <paramref name="s"/>, clamped to its end.</summary>
    public static int Utf16Offset(string s, long codePoints)
    {
        int i = 0;
        for (long n = 0; n < codePoints && i < s.Length; n++)
        {
            i += char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]) ? 2 : 1;
        }

        return i;
    }

    public static SDL_SystemCursor SystemCursor(CursorStyle c) => c switch
    {
        CursorStyle.Text => SDL_SystemCursor.SDL_SYSTEM_CURSOR_TEXT,
        CursorStyle.Pointer => SDL_SystemCursor.SDL_SYSTEM_CURSOR_POINTER,
        CursorStyle.Crosshair => SDL_SystemCursor.SDL_SYSTEM_CURSOR_CROSSHAIR,
        CursorStyle.Move => SDL_SystemCursor.SDL_SYSTEM_CURSOR_MOVE,
        CursorStyle.NotAllowed => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NOT_ALLOWED,
        CursorStyle.Wait => SDL_SystemCursor.SDL_SYSTEM_CURSOR_WAIT,
        CursorStyle.Progress => SDL_SystemCursor.SDL_SYSTEM_CURSOR_PROGRESS,
        CursorStyle.ResizeEW => SDL_SystemCursor.SDL_SYSTEM_CURSOR_EW_RESIZE,
        CursorStyle.ResizeNS => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NS_RESIZE,
        CursorStyle.ResizeNWSE => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NWSE_RESIZE,
        CursorStyle.ResizeNESW => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NESW_RESIZE,
        CursorStyle.Grab => SDL_SystemCursor.SDL_SYSTEM_CURSOR_GRAB,
        CursorStyle.Grabbing => SDL_SystemCursor.SDL_SYSTEM_CURSOR_GRABBING,
        _ => SDL_SystemCursor.SDL_SYSTEM_CURSOR_DEFAULT,
    };
}

/// <summary>macOS's secure keyboard entry, from the Carbon framework's HIToolbox.</summary>
internal static partial class SecureEventInput
{
    const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";

    [LibraryImport(Carbon, EntryPoint = "EnableSecureEventInput")]
    public static partial int Enable();

    [LibraryImport(Carbon, EntryPoint = "DisableSecureEventInput")]
    public static partial int Disable();
}
