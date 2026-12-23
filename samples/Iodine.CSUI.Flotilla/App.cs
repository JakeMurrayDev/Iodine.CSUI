using System.Diagnostics;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Flotilla;

/// <summary>Where the app is shown: a window, or a picture of one offscreen.</summary>
interface IStage
{
    Fleet Fleet { get; }

    Shell Shell { get; }

    SignalWindow Page { get; }

    /// <summary>Called after each pass over the window, whether or not there was a frame to draw.</summary>
    Action? Drawn { get; set; }

    /// <summary>Asks for another pass, though nothing may have changed.</summary>
    void RequestFrame();
}

/// <summary>The app: what it knows, and the window that shows it.</summary>
sealed class App : IStage, IDisposable
{
    public App(TextSystem text, int seed, Size size)
    {
        // the clock of the day takes 10 ms to answer the first time, for its time zone: another thread asks now
        ThreadPool.UnsafeQueueUserWorkItem(static _ => _ = TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow), null);
        Fleet = new Fleet();
        var link = Link.Start(new Inbox(Dispatcher.Current, Take), seed);
        (Fleet.Link, Link) = (link, link);
        Shell = new Shell(Fleet);
        Platform = new PlatformWindow(new WindowOptions { Title = "Flotilla", Size = size, MinimumSize = new Size(760, 480), TitleBar = TitleBarStyle.Hidden }, text);
        Page = SignalWindow.Mount(Platform, Shell.Build);
        Page.Keymap = Shell.Keys().Bind("secondary-w", new CloseWindow());
        Page.MenuBar = Menus();
        Platform.Input += e => Page.Dispatch(e);
        Platform.Frame += Draw;
        Platform.Closed += () =>
        {
            Dispose();
            CSUI.Platform.Post(Platform.Dispose);
        };
    }

    public Fleet Fleet { get; }

    public Link Link { get; }

    public Shell Shell { get; }

    public PlatformWindow Platform { get; }

    public SignalWindow Page { get; }

    public Action? Drawn { get; set; }

    public void RequestFrame() => Platform.RequestFrame();

    void Take(List<Event> events)
    {
        Fleet.Take(events);
        if (!Page.IsDirty)
        {
            Fleet.Meter.Nothing();
        }
    }

    void Draw()
    {
        if (Page.Draw())
        {
            Fleet.Meter.Drew(Page.LastStats.SurfaceWaitMs);
        }

        Drawn?.Invoke();
    }

    NativeMenuBar Menus() => new(
        NativeMenuBar.App("Flotilla"),
        new NativeMenu("File", NativeMenuItem.For("Close Window", new CloseWindow())),
        NativeMenuBar.Edit(),
        new NativeMenu("View",
            NativeMenuItem.For("People", new ShowPeople()).Checked(() => Shell.PeopleShown.Value),
            NativeMenuItem.For("Engine", new ShowEngine()).Checked(() => Shell.EngineShown.Value),
            NativeMenuItem.Separator(),
            NativeMenuItem.For("Next Channel", new NextChannel(1)),
            NativeMenuItem.For("Previous Channel", new NextChannel(-1))),
        NativeMenuBar.Window());

    bool _over;

    public void Dispose()
    {
        if (!_over)
        {
            _over = true;
            Fleet.Call.Leave();
            Page.Dispose();
            Link.Dispose();
        }
    }
}

sealed record CloseWindow;
