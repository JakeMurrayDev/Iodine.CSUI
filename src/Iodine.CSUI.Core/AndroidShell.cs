using SDL;

namespace Iodine.CSUI;

/// <summary>
/// What the framework asks of Android, and Android of the framework, where only Java reaches: the package
/// Iodine.CSUI.Android does it, over .NET's own bindings, so that this library needs none. Android calls an app on its main
/// thread, while the app's own thread, which is SDL's, draws and handles input.
/// </summary>
internal abstract class AndroidShell
{
    /// <summary>How long Android waits for the app to be put away, in milliseconds. It ends an app that takes about 5 seconds.</summary>
    const int LongestPutAwayMs = 4_000;

    /// <summary>What Android says of an app that is short of memory (<c>ComponentCallbacks2</c>): while it runs, and while it is hidden.</summary>
    const int TrimRunningLow = 10, TrimHidden = 20, TrimBackground = 40;

    static readonly ManualResetEventSlim s_putAway = new(true);
    static readonly Lock s_gate = new();
    static volatile AppState s_state;
    static WindowInsets s_insets;
    static bool s_sliding;

    /// <summary>Gets or sets the shell of the app, set before its thread starts.</summary>
    /// <value>The shell, or <see langword="null"/> off Android.</value>
    internal static AndroidShell? Current { get; set; }

    /// <summary>Gets a value indicating whether the app's thread runs.</summary>
    /// <value><see langword="true"/> until the app's main returns; otherwise, <see langword="false"/>.</value>
    internal abstract bool IsAppRunning { get; }

    /// <summary>Gets what hands Android the window's tree, for TalkBack.</summary>
    internal abstract AndroidAccess Access { get; }

    /// <summary>Reads the person's accessibility settings, on any thread.</summary>
    internal abstract SystemPreferences ReadPreferences();

    /// <summary>Paints what shows where the window has drawn nothing, and has the system bars' icons read on it.</summary>
    /// <param name="color">The window's background.</param>
    /// <param name="isDark">Whether the icons should be light.</param>
    internal abstract void SetBackground(Rgba color, bool isDark);

    /// <summary>The window has shown its first frame, so the app's start screen can go.</summary>
    internal abstract void Drawn();

    /// <summary>Nothing in the app took the person's way back: leaves the app, as Android's own do.</summary>
    internal abstract void Leave();

    /// <summary>Occurs on Android's main thread when a setting that <see cref="ReadPreferences"/> reads may have changed.</summary>
    internal static Action? PreferencesChanged { get; set; }

    /// <summary>Notes what Android covers of the window, on Android's main thread.</summary>
    /// <param name="insets">The insets, in device pixels.</param>
    /// <param name="sliding">Whether the keyboard is on its way, and another call comes.</param>
    internal static void Cover(in WindowInsets insets, bool sliding)
    {
        lock (s_gate)
        {
            if (insets == s_insets && sliding == s_sliding)
            {
                return;
            }

            (s_insets, s_sliding) = (insets, sliding);
        }

        Platform.Redraw();
    }

    /// <summary>Gets what Android covers of the window, on any thread.</summary>
    /// <value>The insets, in device pixels.</value>
    internal static WindowInsets Insets
    {
        get
        {
            lock (s_gate)
            {
                return s_insets;
            }
        }
    }

    /// <summary>
    /// Android showed the app, put it behind another or put it away. The last waits for the app's handlers, as Android may end
    /// the app any time after.
    /// </summary>
    /// <param name="state">What it is now.</param>
    internal void Become(AppState state)
    {
        s_state = state;
        if (!Platform.IsStarted || !IsAppRunning)
        {
            return;
        }

        if (state != AppState.Background)
        {
            Platform.Post(s_follow);
            return;
        }

        s_putAway.Reset();
        Platform.Post(s_follow);
        for (int waited = 0; waited < LongestPutAwayMs && !s_putAway.Wait(50) && IsAppRunning; waited += 50)
        {
        }
    }

    static readonly Action s_follow = Follow;

    static void Follow()
    {
        var state = s_state;
        try { Platform.Become(state); }
        finally
        {
            if (state == AppState.Background)
            {
                s_putAway.Set();
            }
        }
    }

    /// <summary>
    /// Android wants memory back. It also says when the app is merely hidden, each time, which is no reason to let go of
    /// everything: the framework lets go of what it doesn't use by itself.
    /// </summary>
    /// <param name="level">Android's level (<c>onTrimMemory</c>).</param>
    internal static void Trim(int level)
    {
        if (IsShort(level) && Platform.IsStarted)
        {
            Platform.Post(static () => Platform.Lifecycle(SDL_EventType.SDL_EVENT_LOW_MEMORY));
        }
    }

    /// <summary>Whether a level of Android's means that the app may be ended for what it holds.</summary>
    internal static bool IsShort(int level) => level is >= TrimRunningLow and < TrimHidden or >= TrimBackground;

    /// <summary>The person went back, by the button or from the screen's edge: the window has it, or the app is left.</summary>
    internal void GoBack() => Platform.Post(() =>
    {
        if (Platform.FrontWindow?.GoBack() != true)
        {
            Leave();
        }
    });
}
