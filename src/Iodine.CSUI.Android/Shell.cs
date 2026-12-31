using Android.App;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Provider;
using Android.Views;
using Android.Window;

using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

/// <summary>The activity's side of the framework: what the window can't ask Android itself, and what Android says of it.</summary>
internal sealed class Shell : AndroidShell
{
    /// <summary>How long the start screen stays for the app's first frame, in milliseconds. An app that asks something first shows its window without.</summary>
    const int LongestStartMs = 3_000;

    readonly IodineActivity _activity;
    readonly SystemBars _bars;
    Surface? _surface;
    volatile bool _drawn;
    SystemPreferences _preferences;

    public Shell(IodineActivity activity)
    {
        _activity = activity;
        _bars = new SystemBars(activity);
        Reader = new ScreenReader(activity);
        _preferences = Read(activity.Resources!.Configuration!);
        AndroidFonts.Languages = Languages(activity.Resources.Configuration!);
        Current = this;
    }

    internal override bool IsAppRunning => IodineActivity.IsAppRunning;

    /// <summary>Gets what TalkBack is told of the window.</summary>
    internal ScreenReader Reader { get; }

    internal override AndroidAccess Access => Reader;

    /// <summary>Makes the view the window draws on, for SDL.</summary>
    internal Surface MakeSurface(Context context) => _surface = new Surface(context, this);

    /// <summary>Sets up the activity's window, once SDL has given it its views.</summary>
    internal void Settle()
    {
        _bars.LayOut();
        if (_surface is { } surface)
        {
            surface.FollowKeyboard();
            surface.FollowTyping();
            Reader.Follow(surface);
            HoldStart(surface);
        }

        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            _activity.OnBackInvokedDispatcher.RegisterOnBackInvokedCallback(IOnBackInvokedDispatcher.PriorityDefault, new Back(this));
        }
    }

    /// <summary>
    /// Keeps the start screen until the app has drawn. Android takes it away with the first drawing of the activity's views,
    /// and the surface isn't one: without this an empty window shows between the two.
    /// </summary>
    void HoldStart(Surface surface)
    {
        var observer = surface.ViewTreeObserver;
        if (observer is null)
        {
            return;
        }

        observer.AddOnPreDrawListener(new FirstDraw(surface, SystemClock.UptimeMillis() + LongestStartMs, this));
    }

    internal override void Drawn() => _drawn = true;

    sealed class FirstDraw(Surface surface, long until, Shell shell) : Java.Lang.Object, ViewTreeObserver.IOnPreDrawListener
    {
        public bool OnPreDraw()
        {
            if (!shell._drawn && SystemClock.UptimeMillis() < until)
            {
                return false;
            }

            surface.ViewTreeObserver?.RemoveOnPreDrawListener(this);
            return true;
        }
    }

    sealed class Back(Shell shell) : Java.Lang.Object, IOnBackInvokedCallback
    {
        public void OnBackInvoked() => shell.GoBack();
    }

    /// <summary>
    /// Leaves the app as Android leaves its own: one the person started stays as it is behind the home screen, and one that
    /// another app opened gives way to that app.
    /// </summary>
    internal override void Leave() => _activity.RunOnUiThread(() =>
    {
        if (!_activity.IsTaskRoot || !_activity.MoveTaskToBack(true))
        {
            _activity.Finish();
        }
    });

    internal override void SetBackground(Rgba color, bool isDark) => _activity.RunOnUiThread(() => _bars.Set(ToColor(color), isDark));

    /// <summary>Has the system's bars be as they were, after SDL changed them.</summary>
    internal void Follow() => _activity.RunOnUiThread(_bars.LayOut);

    static Color ToColor(Rgba c) => new((byte)MathF.Round(Math.Clamp(c.R, 0, 1) * 255), (byte)MathF.Round(Math.Clamp(c.G, 0, 1) * 255), (byte)MathF.Round(Math.Clamp(c.B, 0, 1) * 255));

    internal override SystemPreferences ReadPreferences() => Volatile.Read(ref _preferences);

    /// <summary>The phone's configuration changed: reads what of it the framework goes by.</summary>
    internal void Reread(Configuration configuration)
    {
        Volatile.Write(ref _preferences, Read(configuration));
        AndroidFonts.Languages = Languages(configuration);
        PreferencesChanged?.Invoke();
        _surface?.RequestApplyInsets();
    }

    SystemPreferences Read(Configuration configuration) => new()
    {
        TextScale = configuration.FontScale is > 0 and var scale ? scale : 1,
        ReduceMotion = Settings.Global.GetFloat(_activity.ContentResolver, Settings.Global.AnimatorDurationScale, 1) == 0,
        IncreaseContrast = OperatingSystem.IsAndroidVersionAtLeast(34)
            && _activity.GetSystemService(Context.UiModeService) is UiModeManager { Contrast: >= 0.5f },
    };

    static string Languages(Configuration configuration) => configuration.Locales.ToLanguageTags();

    /// <summary>Hands the app what it was asked to open: a link, or another app's document.</summary>
    internal static void Open(Intent? intent)
    {
        if (intent is { Data: { } data })
        {
            var request = new OpenRequest(data.ToString()!, null);
            Platform.Post(() => Platform.Open(request));
        }
    }
}
