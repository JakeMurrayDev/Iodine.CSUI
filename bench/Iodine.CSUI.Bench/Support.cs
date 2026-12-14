using Iodine.CSUI.Apps;
using Iodine.CSUI.Apps.Signals;
using Iodine.CSUI.Rendering;

namespace Iodine.CSUI.Bench;

public sealed class Options
{
    public int Iterations = 100;
    public int Warmup = 8;
    public string? Filter;
    public string OutDir = Path.Combine("out", "bench");
    public Size Viewport = new(1280, 800);
    public float Scale = 2f;
    /// <summary>The components bench fails when a row allocates over its budget.</summary>
    public bool AllocCheck;

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            string Next() => args[++i];
            switch (args[i])
            {
                case "--iterations": o.Iterations = int.Parse(Next()); break;
                case "--warmup": o.Warmup = int.Parse(Next()); break;
                case "--filter": o.Filter = Next(); break;
                case "--out": o.OutDir = Next(); break;
                case "--scale": o.Scale = float.Parse(Next()); break;
                case "--alloc-check": o.AllocCheck = true; break;
            }
        }
        return o;
    }
}

static class Cpu
{
    [System.Runtime.InteropServices.DllImport("libSystem.dylib")]
    static extern int pthread_set_qos_class_self_np(int qos, int relpri);
    const int QOS_CLASS_USER_INTERACTIVE = 0x21;

    /// <summary>UI threads on macOS run at user-interactive QoS (performance cores); do the same.</summary>
    public static void UseInteractiveQos()
    {
        if (OperatingSystem.IsMacOS())
        {
            pthread_set_qos_class_self_np(QOS_CLASS_USER_INTERACTIVE, 0);
        }
    }

    /// <summary>Busy-spin briefly so the timed region does not start on a down-clocked core.</summary>
    public static void SpinUp(double ms = 3)
    {
        long start = Clock.Now;
        double x = 0;
        while (Clock.Ms(start) < ms)
        {
            x += Math.Sqrt(x + 1);
        }

        GC.KeepAlive(x);
    }
}

static class Screens
{
    /// <summary>Render the table and grid to PNG.</summary>
    public static void Capture(GpuContext gpu, TextSystem text, Options o)
    {
        Directory.CreateDirectory(o.OutDir);
        using var host = new HeadlessHost(gpu, text, o.Viewport, o.Scale);
        using var app = new SignalsTableApp(host);
        app.Draw();
        app.Create(1000);
        app.Draw();
        app.Select(3);
        app.UpdateEvery10th();
        app.IncrementCounter();
        app.Dispatch(new MouseMoveEvent(new Point(400, AppTheme.RowCenterY(6))));
        app.Draw();
        var path = Path.Combine(o.OutDir, "table-signals.png");
        host.SavePng(path);
        var s = app.LastStats;
        Console.WriteLine($"{path}  quads={s.Quads} sprites={s.Sprites} draws={s.DrawCalls}");

        using var ghost = new HeadlessHost(gpu, text, o.Viewport, o.Scale);
        using var grid = new SignalsGridApp(ghost, 100, 100);
        grid.Draw();
        var gpath = Path.Combine(o.OutDir, "grid-signals.png");
        ghost.SavePng(gpath);
        Console.WriteLine($"{gpath}  quads={grid.LastStats.Quads} draws={grid.LastStats.DrawCalls}");
    }
}
