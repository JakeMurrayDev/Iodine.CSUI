using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

using Iodine.CSUI.Apps.Signals;
using Iodine.CSUI.Rendering;

using static Iodine.CSUI.UI;
using static SDL.SDL3;

namespace Iodine.CSUI.Bench;

/// <summary>
/// What a user of an app built on the framework would notice, measured whole: how long a launch takes to its first
/// frame, how long an input takes to reach the screen and how often a frame comes late, and whether memory and GPU
/// memory stay flat while windows open and close for a long time. Runs on the main thread; the session opens a real
/// window.
/// </summary>
static unsafe class AppBench
{
    const string FirstPresent = "first-present";
    const int Rows = 1000;

    sealed record AppOptions(int Launches, int Seconds, double Minutes, int Cycles, string OutDir, bool SkipWindows);

    static AppOptions Parse(string[] args)
    {
        int launches = 10;
        int seconds = 60;
        double minutes = 2;
        int cycles = 0;
        string outDir = Path.Combine("out", "bench");
        bool skipWindows = false;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--launches": launches = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--seconds": seconds = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--minutes": minutes = double.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--cycles": cycles = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--out": outDir = args[++i]; break;
                case "--soak-only": skipWindows = true; break;
            }
        }

        return new AppOptions(launches, seconds, minutes, cycles, outDir, skipWindows);
    }

    static string Runtime => RuntimeFeature.IsDynamicCodeSupported ? "JIT" : "Native AOT";

    /// <summary>The child a cold start launches: a window with a thousand-row table, until its first frame is on screen.</summary>
    public static int Child(TextSystem text)
    {
        var window = new PlatformWindow(new WindowOptions { Title = "Iodine cold start", Size = new Size(960, 640) }, text);
        var app = new SignalsTableApp(window);
        app.Create(Rows);
        bool drawn = false;
        window.Frame += () => drawn |= app.Draw();
        window.RequestFrame();
        var until = Stopwatch.StartNew();
        while (!drawn && until.Elapsed < TimeSpan.FromSeconds(20))
        {
            Platform.RunOnce(wait: false);
        }

        double sinceStart = (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds;
        Console.WriteLine(drawn ? $"{FirstPresent} {sinceStart.ToString("F1", CultureInfo.InvariantCulture)}" : "no frame");
        Console.Out.Flush();
        app.Dispose();
        window.Dispose();
        return drawn ? 0 : 1;
    }

    public static int Run(TextSystem text, string[] args)
    {
        var o = Parse(args);
        var body = new StringBuilder();
        bool ok = true;
        if (!o.SkipWindows)
        {
            ColdStart(o, body);
            ok &= Session(text, o, body);
        }

        using var gpu = GpuContext.CreateHeadless();
        ok &= Soak(text, gpu, o, body);
        var md = new StringBuilder();
        md.AppendLine(CultureInfo.InvariantCulture, $"App metrics · {Runtime} · .NET {Environment.Version} · {gpu.AdapterName} ({gpu.Backend}) · {RuntimeInformationText()}");
        md.AppendLine();
        md.Append(body);
        Directory.CreateDirectory(o.OutDir);
        string file = Path.Combine(o.OutDir, RuntimeFeature.IsDynamicCodeSupported ? "app.md" : "app-aot.md");
        File.WriteAllText(file, md.ToString());
        Console.WriteLine(md.ToString());
        Console.WriteLine(ok ? "app check passed" : "app check failed");
        return ok ? 0 : 1;
    }

    static string RuntimeInformationText() =>
        $"{System.Runtime.InteropServices.RuntimeInformation.OSDescription.Trim()}, {Environment.ProcessorCount} cores";

    static void ColdStart(AppOptions o, StringBuilder md)
    {
        string host = Environment.ProcessPath!;
        bool dotnet = Path.GetFileNameWithoutExtension(host) == "dotnet";
        var wall = new List<double>();
        var self = new List<double>();
        for (int i = 0; i < o.Launches; i++)
        {
            var start = new ProcessStartInfo(host) { RedirectStandardOutput = true, UseShellExecute = false };
            if (dotnet)
            {
                start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Iodine.CSUI.Bench.dll"));
            }

            start.ArgumentList.Add("app-child");
            var clock = Stopwatch.StartNew();
            using var child = Process.Start(start)!;
            string? line;
            double? reported = null;
            while ((line = child.StandardOutput.ReadLine()) != null)
            {
                if (line.StartsWith(FirstPresent, StringComparison.Ordinal))
                {
                    wall.Add(clock.Elapsed.TotalMilliseconds);
                    reported = double.Parse(line[(FirstPresent.Length + 1)..], CultureInfo.InvariantCulture);
                    break;
                }
            }

            child.StandardOutput.ReadToEnd();
            child.WaitForExit();
            if (reported is { } r)
            {
                self.Add(r);
            }
        }

        md.AppendLine(CultureInfo.InvariantCulture, $"## Cold start to the first frame ({o.Launches} launches)");
        md.AppendLine();
        md.AppendLine("A new process opens a 960 × 640 window holding a table of 1,000 rows and runs until its first frame has been presented. Wall time is the parent's clock from starting the process to reading the child's line; the child's own figure counts from the start time the OS gives the process.");
        md.AppendLine();
        md.AppendLine("<!-- table: cold -->");
        md.AppendLine("| measure | first launch ms | median ms | min ms | max ms |");
        md.AppendLine("|---|---:|---:|---:|---:|");
        Row(md, "wall time, parent's clock", wall);
        Row(md, "since process start, child's clock", self);
        md.AppendLine("<!-- /table -->");
        md.AppendLine();
        if (wall.Count < o.Launches)
        {
            md.AppendLine(CultureInfo.InvariantCulture, $"{o.Launches - wall.Count} launches drew no frame.");
            md.AppendLine();
        }
    }

    static void Row(StringBuilder md, string name, List<double> samples)
    {
        if (samples.Count == 0)
        {
            md.AppendLine(CultureInfo.InvariantCulture, $"| {name} | – | – | – | – |");
            return;
        }

        var sorted = samples.Order().ToList();
        md.AppendLine(CultureInfo.InvariantCulture, $"| {name} | {samples[0]:F1} | {Percentile(sorted, 0.5):F1} | {sorted[0]:F1} | {sorted[^1]:F1} |");
    }

    /// <summary>
    /// A value rounded as it will be printed, a negative one that rounds to zero made zero: .NET formats -0.001 with
    /// "+0.00;-0.00" as "-+0.00".
    /// </summary>
    static double Rounded(double value, int digits) => Math.Round(value, digits) + 0.0;

    static double Percentile(List<double> sorted, double p)
    {
        if (sorted.Count == 0)
        {
            return double.NaN;
        }

        double at = p * (sorted.Count - 1);
        int lo = (int)Math.Floor(at);
        int hi = Math.Min(sorted.Count - 1, lo + 1);
        return sorted[lo] + ((sorted[hi] - sorted[lo]) * (at - lo));
    }

    /// <summary>
    /// A scripted minute in a real window: a timer thread posts an input to the loop every 30 to 70 ms (a wheel
    /// scroll, a click that selects a row, every tenth label changed, or the counter), and the app animates its counter
    /// every frame, so each display refresh should bring one frame.
    /// </summary>
    static bool Session(TextSystem text, AppOptions o, StringBuilder md)
    {
        var window = new PlatformWindow(new WindowOptions { Title = "Iodine app session", Size = new Size(960, 640) }, text);
        var app = new SignalsTableApp(window);
        app.Create(Rows);
        var mode = SDL_GetCurrentDisplayMode(SDL_GetDisplayForWindow(window.SdlWindow));
        double hz = mode != null && mode->refresh_rate > 0 ? mode->refresh_rate : 60;
        double period = 1000.0 / hz;
        var pending = new List<long>(64);
        var latencies = new List<double>(o.Seconds * 40);
        var presents = new List<long>((int)(o.Seconds * hz * 1.25) + 1024);
        int unchanged = 0;
        bool running = true;
        window.Frame += () =>
        {
            app.IncrementCounter();
            bool drew = app.Draw();
            long now = Clock.Now;
            if (drew)
            {
                presents.Add(now);
                foreach (long t0 in pending)
                {
                    latencies.Add(Clock.Between(t0, now));
                }

                pending.Clear();
            }
            else if (pending.Count > 0)
            {
                unchanged += pending.Count;
                pending.Clear();
            }

            window.RequestFrame();
        };
        window.Input += app.Dispatch;
        window.RequestFrame();
        var rng = new Random(7);
        var poster = new Thread(() =>
        {
            var script = new Random(11);
            while (Volatile.Read(ref running))
            {
                Thread.Sleep(30 + script.Next(41));
                long t0 = Clock.Now;
                int kind = script.Next(100);
                int row = script.Next(Rows);
                float dy = script.Next(2) == 0 ? 120 : -120;
                Platform.Post(() =>
                {
                    pending.Add(t0);
                    if (kind < 40)
                    {
                        app.Dispatch(new ScrollWheelEvent(new Point(480, 400), new Point(0, dy), Precise: true));
                    }
                    else if (kind < 70)
                    {
                        app.Select(row);
                    }
                    else if (kind < 85)
                    {
                        app.ToggleEvery10th();
                    }
                    else
                    {
                        app.IncrementCounter();
                    }
                });
            }
        }) { IsBackground = true };
        ShellCheck.WarmUp(app);
        var warm = Stopwatch.StartNew();
        while (warm.Elapsed < TimeSpan.FromSeconds(2))
        {
            Platform.RunOnce(wait: true);
        }

        presents.Clear();
        latencies.Clear();
        unchanged = 0;
        poster.Start();
        long start = Stopwatch.GetTimestamp();
        long gcBefore = GC.CollectionCount(0);
        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        while (Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(o.Seconds))
        {
            Platform.RunOnce(wait: true);
        }

        Volatile.Write(ref running, false);
        poster.Join();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        long gcs = GC.CollectionCount(0) - gcBefore;
        app.Dispose();
        window.Dispose();
        _ = rng;

        int missed = 0;
        int late = 0;
        double worstGap = 0;
        for (int i = 1; i < presents.Count; i++)
        {
            double gap = Clock.Between(presents[i - 1], presents[i]);
            worstGap = Math.Max(worstGap, gap);
            if (gap > period * 1.5)
            {
                late++;
                missed += (int)Math.Round(gap / period) - 1;
            }
        }

        var sorted = latencies.Order().ToList();
        md.AppendLine(CultureInfo.InvariantCulture, $"## Input to present, and missed frames ({o.Seconds} s in a real window)");
        md.AppendLine();
        md.AppendLine(CultureInfo.InvariantCulture, $"The table of 1,000 rows in a 960 × 640 window on a {hz:F0} Hz display, presenting with Fifo (vsync). A thread posts an input to the loop every 30–70 ms: a wheel scroll (40%), a click selecting a row (30%), every tenth label changed (15%: \" !!!\" added, or taken off again, so labels keep their length) or the counter (15%). Before it, every row is selected once, the labels changed both ways and the table scrolled to its end and back, so what is measured is the app in use, not the first time each thing happens. The counter also moves every frame, so each refresh should bring a frame. Latency runs from posting the input to the end of the present that shows it, so it includes waiting for the loop and for the display; the OS's own input queue comes before it and isn't counted.");
        md.AppendLine();
        md.AppendLine("<!-- table: latency -->");
        md.AppendLine("| inputs | p50 ms | p95 ms | p99 ms | max ms | inputs that changed nothing |");
        md.AppendLine("|---:|---:|---:|---:|---:|---:|");
        md.AppendLine(CultureInfo.InvariantCulture, $"| {latencies.Count} | {Percentile(sorted, 0.5):F2} | {Percentile(sorted, 0.95):F2} | {Percentile(sorted, 0.99):F2} | {(sorted.Count > 0 ? sorted[^1] : double.NaN):F2} | {unchanged} |");
        md.AppendLine("<!-- /table -->");
        md.AppendLine();
        double expected = o.Seconds * hz;
        md.AppendLine("<!-- table: frames -->");
        md.AppendLine("| frames presented | refreshes in the session | late presents (gap over 1.5 refreshes) | refreshes missed | longest gap ms | allocated on the UI thread | gen-0 GCs |");
        md.AppendLine("|---:|---:|---:|---:|---:|---:|---:|");
        md.AppendLine(CultureInfo.InvariantCulture, $"| {presents.Count} | {expected:F0} | {late} | {missed} | {worstGap:F2} | {allocated / 1024.0:F1} KB | {gcs} |");
        md.AppendLine("<!-- /table -->");
        md.AppendLine();
        return presents.Count > 0;
    }

    sealed record Sample(double Minutes, int Cycles, long Managed, long Resident, long GpuLive, long GpuDevice, int UiNodes, int GraphNodes, long Reserved, int Renderers, int Timers);

    /// <summary>
    /// Windows opened, used and closed for minutes on end, offscreen: each cycle mounts a window with a text field, a
    /// virtual list of 10,000 items and a ticking timer, types, scrolls, replaces the items, lets a second pass, and
    /// closes it. Between samples the thread trims and the GC collects; a sample is taken with no window open.
    /// </summary>
    static bool Soak(TextSystem text, GpuContext gpu, AppOptions o, StringBuilder md)
    {
        var samples = new List<Sample>();
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                Dispatcher.Current.UseManualTime();
                var clock = Stopwatch.StartNew();
                int cycles = 0;
                var labels = new string[10_000];
                for (int i = 0; i < labels.Length; i++)
                {
                    labels[i] = "Item " + i.ToString(CultureInfo.InvariantCulture);
                }

                var nextSample = TimeSpan.Zero;
                var every = o.Cycles > 0 ? TimeSpan.MaxValue : TimeSpan.FromMinutes(Math.Max(o.Minutes / 40, 0.02));
                int sampleEvery = o.Cycles > 0 ? Math.Max(1, o.Cycles / 40) : int.MaxValue;
                bool More() => o.Cycles > 0 ? cycles < o.Cycles : clock.Elapsed < TimeSpan.FromMinutes(o.Minutes);
                while (More() || samples.Count < 3)
                {
                    Cycle(text, gpu, labels, cycles);
                    cycles++;
                    if (clock.Elapsed >= nextSample || cycles % sampleEvery == 0 || (o.Cycles > 0 && cycles == 1))
                    {
                        UI.TrimExcess();
                        Reactive.TrimExcess();
                        GC.Collect();
                        GC.WaitForPendingFinalizers();
                        GC.Collect();
                        samples.Add(new Sample(clock.Elapsed.TotalMinutes, cycles, GC.GetTotalMemory(false),
                            Process.GetCurrentProcess().WorkingSet64, GpuBytes.Live, GpuBytes.DeviceAllocated(),
                            UI.LiveCounts.Nodes, Reactive.LiveCounts.Nodes, UI.ReservedBytes, SceneRenderer.Live, Dispatcher.Current.TimerCount));
                        nextSample = every == TimeSpan.MaxValue ? TimeSpan.MaxValue : clock.Elapsed + every;
                    }
                }
            }
            catch (Exception e)
            {
                error = e;
            }
            finally
            {
                Dispatcher.Current.Shutdown();
            }
        }, 16 << 20);
        thread.Start();
        thread.Join();

        string length = o.Cycles > 0 ? $"{o.Cycles:N0} times" : $"for {o.Minutes:0.#} minutes";
        md.AppendLine(CultureInfo.InvariantCulture, $"## Soak: windows opened, used and closed {length} (offscreen)");
        md.AppendLine();
        md.AppendLine("Each cycle mounts a 960 × 640 window on an offscreen GPU target with a text field, a virtual list of 10,000 items and a timer ticking every 100 ms; types 20 characters, scrolls 10 times, replaces the items, lets a second pass, draws after each step and closes the window. Samples are taken between cycles, with no window open, after a trim and a full GC. GPU bytes are the buffers and textures the renderer holds; the driver's figure is Metal's `currentAllocatedSize` for the process (macOS only).");
        md.AppendLine();
        if (error is not null || samples.Count < 2)
        {
            md.AppendLine(CultureInfo.InvariantCulture, $"The soak failed: {error?.GetType().Name}: {error?.Message}");
            md.AppendLine();
            return false;
        }

        md.AppendLine("<!-- table: soak -->");
        md.AppendLine("| minute | cycles | managed MB | resident MB | GPU bytes held | driver MB | UI nodes | graph nodes | reserved KB | renderers | timers |");
        md.AppendLine("|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        int step = Math.Max(1, samples.Count / 10);
        for (int i = 0; i < samples.Count; i++)
        {
            if (i % step == 0 || i == samples.Count - 1)
            {
                var s = samples[i];
                md.AppendLine(CultureInfo.InvariantCulture, $"| {s.Minutes:F1} | {s.Cycles} | {s.Managed / 1048576.0:F2} | {s.Resident / 1048576.0:F1} | {s.GpuLive} | {(s.GpuDevice < 0 ? "–" : (s.GpuDevice / 1048576.0).ToString("F1", CultureInfo.InvariantCulture))} | {s.UiNodes} | {s.GraphNodes} | {s.Reserved / 1024.0:F1} | {s.Renderers} | {s.Timers} |");
            }
        }

        md.AppendLine("<!-- /table -->");
        md.AppendLine();
        var first = samples[1];
        var last = samples[^1];
        bool counts = last.UiNodes == first.UiNodes && last.GraphNodes == first.GraphNodes && last.Renderers == first.Renderers && last.GpuLive == first.GpuLive && last.Timers == first.Timers;
        double managedGrowth = (last.Managed - first.Managed) / 1048576.0;
        double residentGrowth = (last.Resident - first.Resident) / 1048576.0;
        double deviceGrowth = first.GpuDevice < 0 ? 0 : (last.GpuDevice - first.GpuDevice) / 1048576.0;
        bool flat = counts && managedGrowth < 2 && residentGrowth < 64 && deviceGrowth < 16;
        md.AppendLine(CultureInfo.InvariantCulture, $"From the second sample to the last ({last.Cycles - first.Cycles} cycles): managed {Rounded(managedGrowth, 2):+0.00;-0.00} MB, resident {Rounded(residentGrowth, 1):+0.0;-0.0} MB, driver {Rounded(deviceGrowth, 1):+0.0;-0.0} MB; UI nodes, graph nodes, renderers, timers and GPU bytes held {(counts ? "back where they were" : "changed")}. **{(flat ? "Flat" : "Not flat")}**: live counts and GPU bytes must match exactly, managed memory may move by under 2 MB, resident memory by under 64 MB and the driver's figure by under 16 MB.");
        md.AppendLine();
        return flat;
    }

    static void Cycle(TextSystem text, GpuContext gpu, string[] labels, int cycle)
    {
        using var host = new HeadlessHost(gpu, text, new Size(960, 640), 2f);
        var draft = Signal("");
        var ticks = Signal(0);
        var items = Signal<IReadOnlyList<string>>(labels);
        Node field = default;
        var window = SignalWindow.Mount(host, () =>
        {
            field = TextField(draft);
            UI.Every(TimeSpan.FromMilliseconds(100), () => ticks.Value++);
            return Div().SizeFull().FlexCol().Gap(8).P(12)
                .Child(field.W(400))
                .Child(Text(b => b.Append(ticks.Value)))
                .Child(VirtualList(items, 20, r => Div().H(20).Child(Text(() => r.Item))).W(400).H(480));
        });
        window.Draw();
        field.Focus();
        window.Draw();
        for (int i = 0; i < 20; i++)
        {
            window.Dispatch(new TextInputEvent(new System.Text.Rune('a' + ((cycle + i) % 26))));
            window.Draw();
        }

        for (int i = 0; i < 10; i++)
        {
            window.Dispatch(new ScrollWheelEvent(new Point(200, 300), new Point(0, -400), Precise: true));
            window.Draw();
        }

        items.Value = labels.AsSpan(cycle % 100, 9_000).ToArray();
        window.Draw();
        Dispatcher.Current.AdvanceTime(TimeSpan.FromSeconds(1));
        window.Draw();
        if (draft.Peek().Length != 20)
        {
            throw new InvalidOperationException("Iodine: the soak's typing didn't reach its field: \"" + draft.Peek() + "\"");
        }

        window.Dispose();
    }
}
