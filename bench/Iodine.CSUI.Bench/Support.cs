using Iodine.CSUI.Apps;
using Iodine.CSUI.Rendering;

namespace Iodine.CSUI.Bench;

public sealed class Options
{
    public int Iterations = 25;
    public int Warmup = 8;
    public string? Filter;
    public Model[] Models = Iodine.CSUI.Apps.Models.All;
    public string OutDir = "bench-results";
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
                case "--models": o.Models = Next().Split(',').Select(Iodine.CSUI.Apps.Models.Parse).ToArray(); break;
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
    /// <summary>Render a representative state of every model to PNG.</summary>
    public static void Capture(GpuContext gpu, TextSystem text, Options o)
    {
        Directory.CreateDirectory(o.OutDir);
        foreach (var m in o.Models)
        {
            using var host = new HeadlessHost(gpu, text, o.Viewport, o.Scale);
            using var app = Models.CreateTable(m, host);
            app.Draw();
            app.Create(1000);
            app.Draw();
            app.Select(3);
            app.UpdateEvery10th();
            app.IncrementCounter();
            app.Dispatch(new MouseMoveEvent(new Point(400, AppTheme.RowCenterY(6))));
            app.Draw();
            var path = Path.Combine(o.OutDir, $"table-{Models.Label(m)}.png");
            host.SavePng(path);
            var s = app.LastStats;
            Console.WriteLine($"{Models.Label(m),-12} {path}  quads={s.Quads} sprites={s.Sprites} draws={s.DrawCalls}");

            using var ghost = new HeadlessHost(gpu, text, o.Viewport, o.Scale);
            using var grid = Models.CreateGrid(m, ghost, 100, 100);
            grid.Draw();
            var gpath = Path.Combine(o.OutDir, $"grid-{Models.Label(m)}.png");
            ghost.SavePng(gpath);
            Console.WriteLine($"{"",-12} {gpath}  quads={grid.LastStats.Quads} draws={grid.LastStats.DrawCalls}");
        }
    }
}

static class Verify
{
    /// <summary>
    /// Drive every model through the same operations and compare the GPU output pixel for pixel
    /// (labels that name the model are excluded by comparing below the header).
    /// </summary>
    public static bool Run(GpuContext gpu, TextSystem text, Options o)
    {
        var steps = new (string name, Action<ITableApp> op)[]
        {
            ("initial", _ => { }),
            ("create 1k", a => a.Create(1000)),
            ("update every 10th", a => a.UpdateEvery10th()),
            ("select 5", a => a.Select(5)),
            ("swap", a => a.SwapRows()),
            ("remove 2", a => a.Remove(2)),
            ("hover row 4", a => a.Dispatch(new MouseMoveEvent(new Point(500, AppTheme.RowCenterY(4))))),
            ("click row 7", a => { a.Dispatch(new MouseDownEvent(new Point(500, AppTheme.RowCenterY(7)), MouseButton.Left)); a.Dispatch(new MouseUpEvent(new Point(500, AppTheme.RowCenterY(7)), MouseButton.Left)); }),
            ("scroll", a => a.Dispatch(new ScrollWheelEvent(new Point(500, 400), new Point(0, -100), Precise: true))),
            ("click remove row 9", a => { var p = new Point(o.Viewport.Width - 16 - 11, AppTheme.RowCenterY(9) - 100); a.Dispatch(new MouseDownEvent(p, MouseButton.Left)); a.Dispatch(new MouseUpEvent(p, MouseButton.Left)); }),
            ("append 1k", a => a.Append(1000)),
            ("counter", a => a.IncrementCounter()),
            ("clear", a => a.Clear()),
        };

        var hosts = o.Models.Select(_ => new HeadlessHost(gpu, text, o.Viewport, o.Scale)).ToArray();
        var apps = o.Models.Select((m, i) => Models.CreateTable(m, hosts[i])).ToArray();
        // The baseline draws no scrollbars: compare the content alone.
        foreach (var app in apps)
        {
            if (app is Iodine.CSUI.Apps.Signals.SignalsTableApp t)
            {
                t.Window.Scrollbars = false;
            }
        }

        int w = (int)(o.Viewport.Width * o.Scale), h = (int)(o.Viewport.Height * o.Scale);
        int top = (int)(AppTheme.HeaderHeight * o.Scale); // skip the header (model name differs)
        bool ok = true;
        foreach (var (name, op) in steps)
        {
            var pixels = new byte[apps.Length][];
            var counts = new string[apps.Length];
            for (int i = 0; i < apps.Length; i++)
            {
                op(apps[i]);
                apps[i].Draw();
                pixels[i] = hosts[i].ReadPixels();
                counts[i] = $"rows={apps[i].RowCount}";
            }
            var line = $"{name,-20} {counts[0],-10}";
            for (int i = 1; i < apps.Length; i++)
            {
                int diff = 0, maxDelta = 0;
                for (int p = top * w * 4; p < pixels[0].Length; p++)
                {
                    int d = Math.Abs(pixels[0][p] - pixels[i][p]);
                    if (d > 0) { diff++; maxDelta = Math.Max(maxDelta, d); }
                }
                bool same = diff == 0 && counts[0] == counts[i];
                ok &= same;
                line += $"  {Models.Label(o.Models[0])} vs {Models.Label(o.Models[i])}: {(same ? "identical" : $"DIFF {diff} bytes (max Δ{maxDelta}) {counts[0]} / {counts[i]}")}";
            }
            Console.WriteLine(line);
            if (!ok)
            {
                Directory.CreateDirectory(o.OutDir);
                for (int i = 0; i < apps.Length; i++)
                {
                    Png.Write(Path.Combine(o.OutDir, $"verify-{Models.Label(o.Models[i])}.png"), w, h, pixels[i]);
                }

                Console.WriteLine($"Wrote mismatching frames to {o.OutDir}/verify-*.png");
                break;
            }
        }
        foreach (var a in apps)
        {
            a.Dispose();
        }

        foreach (var hh in hosts)
        {
            hh.Dispose();
        }

        Console.WriteLine(ok ? "All models produced identical frames." : "Mismatch.");
        return ok;
    }
}
