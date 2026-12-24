using System.Diagnostics;

using Iodine.CSUI.Rendering;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Flotilla;

/// <summary>The app without a window or a server of its own, drawn on the GPU all the same: for pictures of it, and for using it for hours.</summary>
sealed class Offscreen : IStage, IDisposable
{
    static readonly TimeSpan s_longest = TimeSpan.FromSeconds(30);

    /// <summary>The size the window opens at.</summary>
    public static readonly Size Window = new(1320, 860);

    readonly HeadlessHost _host;

    /// <summary>Starts the app.</summary>
    /// <param name="gpu">What draws it.</param>
    /// <param name="text">What shapes its text.</param>
    /// <param name="window">How large the window would be.</param>
    /// <param name="connect">Makes the link to a server, which leaves what it says in the inbox.</param>
    public Offscreen(GpuContext gpu, TextSystem text, Size window, int seed)
    {
        Fleet = new Fleet();
        Link = Flotilla.Link.Start(new Inbox(Dispatcher.Current, Take), seed);
        Fleet.Link = Link;
        Shell = new Shell(Fleet);
        _host = new HeadlessHost(gpu, text, window, 2);
        Page = SignalWindow.Mount(_host, Shell.Build);
    }

    public Fleet Fleet { get; }

    public ILink Link { get; }

    public Shell Shell { get; }

    public SignalWindow Page { get; }

    public Action? Drawn { get; set; }

    public void RequestFrame()
    {
        // every step is a pass
    }

    void Take(List<Event> events)
    {
        Fleet.Take(events);
        if (!Page.IsDirty)
        {
            Fleet.Meter.Nothing();
        }
    }

    /// <summary>Runs what is due and draws a frame if anything changed.</summary>
    public void Step()
    {
        Dispatcher.Current.RunDue();
        if (Page.Draw())
        {
            Fleet.Meter.Drew(0);
        }

        Drawn?.Invoke();
    }

    /// <summary>Lets the app work, a frame at a time, until something holds.</summary>
    public void Until(string what, Func<bool> holds)
    {
        var waiting = Stopwatch.StartNew();
        while (!holds())
        {
            if (waiting.Elapsed > s_longest)
            {
                throw new TimeoutException("Iodine: Not within " + s_longest + ": " + what);
            }

            Step();
            Thread.Sleep(1);
        }
    }

    /// <summary>Lets the app work for a while.</summary>
    public void For(TimeSpan time)
    {
        var waiting = Stopwatch.StartNew();
        while (waiting.Elapsed < time)
        {
            Thread.Sleep(4);
            Step();
        }
    }

    /// <summary>Goes to a channel and waits for its messages.</summary>
    public void Go(int channel)
    {
        Fleet.LookAt(Fleet.ChannelOf(channel));
        Until("the channel's messages", () => Fleet.ChannelOf(channel).Log is { } log && Untrack(() => log.At(log.Count - 1)) is not null);
        Step();
    }

    public void Save(string path) => _host.SavePng(path);

    public void Dispose()
    {
        Fleet.Call.Leave();
        Page.Dispose();
        _host.Dispose();
        Link.Dispose();
    }

    /// <summary>
    /// Measures a part of what <see cref="Flotilla.Measure"/> does without a display: <c>--measure PART --offscreen</c>. A pass comes
    /// 120 times a second whatever happens, so its work and what it allocates are the app's own, and its waits are not.
    /// </summary>
    public static int Measured(string part, TimeSpan each, int seed)
    {
        using var gpu = GpuContext.CreateHeadless();
        using var app = new Offscreen(gpu, TextSystem.CreateDefault(), Window, seed);
        bool over = false;
        var measure = new Measure(app, () => over = true, part, each);
        if (measure.Start())
        {
            long pass = Stopwatch.Frequency / 120, next = Stopwatch.GetTimestamp();
            while (!over)
            {
                app.Step();
                next = Math.Max(next + pass, Stopwatch.GetTimestamp() - pass);
                var left = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), next);
                if (left > TimeSpan.Zero)
                {
                    Thread.Sleep(left);
                }
            }
        }

        return measure.Result;
    }

    /// <summary>Saves pictures of the app in both themes: <c>--shots DIR</c>.</summary>
    public static void Shots(string folder, int seed)
    {
        Directory.CreateDirectory(folder);
        using var gpu = GpuContext.CreateHeadless();
        using var app = new Offscreen(gpu, TextSystem.CreateDefault(), Window, seed);
        app.Until("the server's welcome", () => Untrack(() => app.Fleet.Open) is not null);
        app.Go(0);
        foreach (var mode in new[] { ThemeMode.Light, ThemeMode.Dark })
        {
            Themes.Mode = mode;
            string name = mode == ThemeMode.Light ? "day" : "night";
            app.For(TimeSpan.FromSeconds(1));
            app.Save(Path.Combine(folder, name + "-calm.png"));
            app.Shell.Storm.Value = 1000;
            app.For(TimeSpan.FromSeconds(3));
            app.Save(Path.Combine(folder, name + "-storm.png"));
            var open = Untrack(() => app.Fleet.Open)!;
            app.Shell.Side.Toggle(open.Community.Channels.First(static c => c.Shape.Voice));
            app.For(TimeSpan.FromSeconds(2));
            app.Save(Path.Combine(folder, name + "-call.png"));
            app.Shell.Side.Toggle(open.Community.Channels.First(static c => c.Shape.Voice));
            app.Shell.Storm.Value = 0;
        }
    }
}
