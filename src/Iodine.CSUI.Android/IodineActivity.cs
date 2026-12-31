using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.OS;
using Android.Runtime;
using Android.Util;
using Android.Views;

using Org.Libsdl.App;

namespace Iodine.CSUI;

/// <summary>Represents the activity an app starts from on Android: derive the app's own from it, and open the first window in its <see cref="Run"/>.</summary>
/// <remarks>
/// <para>
/// The app needs one, with an <see cref="ActivityAttribute"/> that has <see cref="Changes"/>, as every other change ends the
/// app and starts it again:
/// </para>
/// <code>
/// [Activity(Label = "Harbor", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask,
///     ConfigurationChanges = IodineActivity.Changes)]
/// public sealed class MainActivity : IodineActivity
/// {
///     protected override void Run() => Harbor.Run();
/// }
/// </code>
/// <para>
/// <see cref="Run"/> runs on a thread of its own, which is the UI thread to the framework: signals, windows and handlers
/// belong to it. Android calls the activity's own methods, such as <see cref="Activity.OnCreate(Bundle?)"/>, on the process's
/// main thread instead. From there, reach the app with <see cref="Platform.Post"/>.
/// </para>
/// <para>
/// When <see cref="Run"/> returns, the activity ends. When the activity ends, so does the process. An exception that leaves
/// <see cref="Run"/> is written to the phone's log under the tag "Iodine", and ends the app as a crash.
/// </para>
/// </remarks>
public abstract class IodineActivity : SDLActivity
{
    /// <summary>Represents the changes of the phone's that the framework takes as they come: for <see cref="ActivityAttribute.ConfigurationChanges"/>.</summary>
    /// <remarks>They are a turned or folded screen, dark mode, the size of text and of everything, a keyboard, and the language.</remarks>
    public const ConfigChanges Changes = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout
        | ConfigChanges.SmallestScreenSize | ConfigChanges.UiMode | ConfigChanges.Density | ConfigChanges.FontScale
        | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation | ConfigChanges.Touchscreen
        | ConfigChanges.LayoutDirection | ConfigChanges.Locale | ConfigChanges.ColorMode;

    /// <summary>SDL's command to its activity that shows or hides the system's bars (<c>COMMAND_CHANGE_WINDOW_STYLE</c>).</summary>
    const int ChangeWindowStyle = 2;

    Shell? _shell;
    bool _fullScreen;

    /// <summary>Gets a value indicating whether <see cref="Run"/> has begun and not returned.</summary>
    /// <value><see langword="true"/> while the app's thread runs; otherwise, <see langword="false"/>.</value>
    internal static bool IsAppRunning => MSDLThread is { IsAlive: true };

    /// <summary>Initializes a new instance of the <see cref="IodineActivity"/> class. Android makes it.</summary>
    protected IodineActivity()
    {
    }

    /// <summary>Runs the app: opens its first window, and then <see cref="Platform.Run"/>.</summary>
    /// <remarks>It runs once, on the app's own thread, as soon as Android has given the activity a surface to draw on.</remarks>
    protected abstract void Run();

    /// <summary>Runs <see cref="Run"/> on the thread SDL made for the app.</summary>
    /// <remarks>
    /// An exception doesn't get from here to Java on every Android: the app would close as if it had ended well, and say
    /// nothing. So it is written to the log here, and the app crashes here.
    /// </remarks>
    protected sealed override void Main()
    {
        try
        {
            Run();
        }
        catch (Exception e)
        {
            Log.Error("Iodine", e.ToString());
            System.Environment.FailFast("Iodine: the app ended with an exception that nothing caught.", e);
        }
    }

    /// <inheritdoc/>
    protected override string[] GetLibraries() => ["SDL3"];

    /// <inheritdoc/>
    protected override SDLSurface? CreateSDLSurface(Context? context) => _shell!.MakeSurface(context!);

    /// <inheritdoc/>
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        RequestWindowFeature(WindowFeatures.NoTitle);
        _shell = new Shell(this);
        base.OnCreate(savedInstanceState);
        _shell.Settle();
        if (savedInstanceState is null)
        {
            Shell.Open(Intent);
        }
    }

    /// <inheritdoc/>
    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        Shell.Open(intent);
    }

    /// <inheritdoc/>
    protected override void OnStart()
    {
        base.OnStart();
        _shell?.Become(AppState.Inactive);
    }

    /// <inheritdoc/>
    protected override void OnResume()
    {
        base.OnResume();
        _shell?.Become(AppState.Active);
    }

    /// <inheritdoc/>
    protected override void OnPause()
    {
        base.OnPause();
        _shell?.Become(AppState.Inactive);
    }

    /// <inheritdoc/>
    protected override void OnStop()
    {
        base.OnStop();
        _shell?.Become(AppState.Background);
    }

    /// <inheritdoc/>
    /// <remarks>The process ends here. SDL and the app's statics are made once a process, and Android keeps one for the next start otherwise.</remarks>
    protected override void OnDestroy()
    {
        base.OnDestroy();
        Process.KillProcess(Process.MyPid());
    }

    /// <inheritdoc/>
    public override void OnTrimMemory([GeneratedEnum] TrimMemory level)
    {
        base.OnTrimMemory(level);
        AndroidShell.Trim((int)level);
    }

    /// <inheritdoc/>
    public override void OnConfigurationChanged(Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        _shell?.Reread(newConfig);
    }

    /// <inheritdoc/>
    /// <remarks>Back is a key on Android 12 and earlier. Later ones may tell the window's callback instead.</remarks>
    public override bool OnKeyUp(Keycode keyCode, KeyEvent? e)
    {
        if (keyCode != Keycode.Back || e is not { IsTracking: true, IsCanceled: false })
        {
            return base.OnKeyUp(keyCode, e);
        }

        _shell!.GoBack();
        return true;
    }

    /// <summary>SDL asks for an orientation by the size its window was asked for. The app's manifest says which ones it takes.</summary>
    public override void SetOrientationBis(int w, int h, bool resizable, string? hint)
    {
    }

    /// <summary>
    /// SDL has the window lie under the system's bars, or hides them. It asks for the first as it opens a window, waits half a
    /// second for a new size that doesn't come, and undoes what the shell has set. So only full screen reaches it.
    /// </summary>
    protected override bool SendCommand(int command, Java.Lang.Object? data)
    {
        if (command != ChangeWindowStyle)
        {
            return base.SendCommand(command, data);
        }

        bool on = data is Java.Lang.Integer { } style && style.IntValue() != 0;
        if (on == _fullScreen)
        {
            return true;
        }

        _fullScreen = on;
        bool sent = base.SendCommand(command, data);
        _shell?.Follow();
        return sent;
    }
}
