using System.Diagnostics;

using Iodine.CSUI;

namespace Iodine.CSUI.Bench;

/// <summary>
/// Timers, posted work and animation: what scheduling costs, what running due work costs, and what a
/// frame of animation costs through a window, for values nothing reads and for a hundred rows whose
/// colours or widths move. Medians of many runs on one thread; allocation is managed bytes per operation.
/// </summary>
static class TimingBench
{
    public static void Run(TextSystem text, Options o)
    {
        Cpu.UseInteractiveQos();
        var rows = new List<(string Name, double Us, long Bytes)>();
        var d = Dispatcher.Current;
        Action noop = static () => { };

        // Timers: making and cancelling one, and running many that fall due together.
        Add("schedule and cancel a timer", Micro.Time(() => d.After(TimeSpan.FromSeconds(1), noop).Cancel(), 200_000));
        // On a thread of its own, so its dispatcher's ten thousand timers stay out of what follows.
        const int Many = 10_000;
        (double Us, long Bytes) due = default;
        var own = new Thread(() =>
        {
            var td = Dispatcher.Current;
            td.UseManualTime(0);
            for (int i = 0; i < Many; i++)
            {
                td.Every(TimeSpan.FromMilliseconds(16), noop);
            }

            long frame = Dispatcher.Ticks(TimeSpan.FromMilliseconds(16));
            due = Micro.Time(() => { td.UseManualTime(td.Now + frame); td.RunDue(); }, 200, warmup: 20);
        });
        own.Start();
        own.Join();
        Add($"run {Many:N0} repeating timers, all due (per timer)", (due.Us / Many, due.Bytes / Many));

        // Posting: work handed over from another thread, then run here.
        const int Posts = 10_000;
        var posted = Micro.Time(() =>
        {
            var t = new Thread(() => { for (int i = 0; i < Posts; i++) { d.Post(noop); } });
            t.Start();
            int ran = 0;
            while (ran < Posts)
            {
                ran += d.RunDue();
            }

            t.Join();
        }, 40, warmup: 3);
        Add($"post from another thread and run here (per post, {Posts:N0} at a time)", (posted.Us / Posts, 0));

        // Animation, unobserved: what moving a value costs before anything draws it. Each operation is a
        // frame at 60 Hz, on manual time, so a spring takes the four 1/240 s steps a real frame would.
        d.UseManualTime();
        long frame = Dispatcher.Ticks(TimeSpan.FromSeconds(1 / 60.0));
        Add("evaluate an easing curve (CSS ease)", Micro.Time(() => Easing.Ease.Evaluate(0.37f), 500_000));
        const int Values = 1000;
        var curves = Enumerable.Range(0, Values).Select(_ => UI.Animated(0f)).ToArray();
        var springs = Enumerable.Range(0, Values).Select(_ => UI.Animated(0f)).ToArray();
        var animator = Animator();
        bool up = false;
        var curve = Micro.Time(() =>
        {
            if (!curves[0].IsAnimating)
            {
                up = !up; foreach (var c in curves)
                {
                    c.AnimateTo(up ? 100 : 0, TimeSpan.FromSeconds(1));
                }
            }
            d.UseManualTime(d.Now + frame);
            Tick(animator);
        }, 2000);
        foreach (var c in curves)
        {
            c.Stop();
        }

        Add($"tick {Values:N0} values moving along a curve (per value)", (curve.Us / Values, curve.Bytes));
        var spring = Micro.Time(() =>
        {
            if (!springs[0].IsAnimating)
            {
                up = !up; foreach (var s in springs)
                {
                    s.SpringTo(up ? 100 : 0, SpringOptions.Gentle);
                }
            }
            d.UseManualTime(d.Now + frame);
            Tick(animator);
        }, 2000);
        foreach (var s in springs)
        {
            s.Stop();
        }

        Add($"tick {Values:N0} springs (per value, a 60 Hz frame in 1/240 s steps)", (spring.Us / Values, spring.Bytes));

        // Animation through a window: a hundred rows whose backgrounds move (restyled in place) and whose
        // widths move (laid out again), frame included, on a host with no GPU.
        var host = new Micro.CpuHost(text);
        const int Rows = 100;
        var colors = new Animated<Rgba>[Rows];
        var widths = new Animated<float>[Rows];
        var window = SignalWindow.Mount(host, () =>
        {
            var root = UI.Div().SizeFull().FlexCol().P(10);
            for (int r = 0; r < Rows; r++)
            {
                var c = colors[r] = UI.Animated(Rgba.Hex(0x223344));
                var w = widths[r] = UI.Animated(100f);
                var row = UI.Div().H(6).Bg(() => c.Value);
                Reactive.Bind(row, () => w.Value, static (n, v) => n.StyleRef.Width = v);
                root.Child(row);
            }
            return root;
        });
        window.Draw();
        Rgba a = Rgba.Hex(0x223344), b = Rgba.Hex(0x4C8DFF);
        var colorFrame = Micro.Time(() =>
        {
            if (!colors[0].IsAnimating)
            {
                up = !up; foreach (var c in colors)
                {
                    c.AnimateTo(up ? b : a, TimeSpan.FromSeconds(1));
                }
            }
            d.UseManualTime(d.Now + frame);
            window.Draw();
        }, 2000);
        foreach (var c in colors)
        {
            c.Stop();
        }

        Add($"frame: {Rows} row backgrounds moving (restyle, no layout)", colorFrame);
        var widthFrame = Micro.Time(() =>
        {
            if (!widths[0].IsAnimating)
            {
                up = !up; foreach (var w in widths)
                {
                    w.SpringTo(up ? 300 : 100, SpringOptions.Gentle);
                }
            }
            d.UseManualTime(d.Now + frame);
            window.Draw();
        }, 2000);
        foreach (var w in widths)
        {
            w.Stop();
        }

        Add($"frame: {Rows} row widths springing (layout and repaint)", widthFrame);
        window.Dispose();
        d.UseRealTime();

        var md = new System.Text.StringBuilder();
        md.AppendLine($"Timing · .NET {Environment.Version}");
        md.AppendLine();
        md.AppendLine("| operation | median µs | allocated per op |");
        md.AppendLine("|---|---:|---:|");
        foreach (var r in rows)
        {
            md.AppendLine($"| {r.Name} | {r.Us:0.000} | {r.Bytes} B |");
        }

        Console.WriteLine();
        Console.Write(md);
        Directory.CreateDirectory(o.OutDir);
        File.WriteAllText(Path.Combine(o.OutDir, "timing.md"), md.ToString());
        Console.WriteLine($"Wrote {Path.Combine(o.OutDir, "timing.md")}");

        void Add(string name, (double Us, long Bytes) t) => rows.Add((name, t.Us, t.Bytes));
    }

    // The animator is internal to the framework; a window drives it. Here a window with nothing in it does.
    static SignalWindow Animator() => SignalWindow.Mount(new NoHost(), () => UI.Div());

    static void Tick(SignalWindow empty) => empty.Draw();

    sealed class NoHost : IRenderHost
    {
        public Size LogicalSize => new(100, 100);
        public float ScaleFactor => 1;
        public TextSystem Text { get; } = TextSystem.CreateDefault();
        public Iodine.CSUI.Rendering.GpuFrameStats Present(Scene scene) => default;
    }
}
