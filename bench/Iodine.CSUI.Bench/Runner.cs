using System.Text;
using System.Text.Json;

using Iodine.CSUI.Apps;
using Iodine.CSUI.Rendering;

namespace Iodine.CSUI.Bench;

/// <summary>One timed iteration.</summary>
public record struct Sample(
    double Update, double Render, double Layout, double Paint, double GpuEncode, double GpuWait,
    double Total, long AllocBytes, int Gen0, int Gen1, int Gen2, int Quads, int Sprites, int Draws)
{
    public readonly double Cpu => Update + Render + Layout + Paint;
    public readonly double Gpu => GpuEncode + GpuWait;
}

public sealed record ScenarioResult(string Scenario, string Group, string Model, Sample Median, double TotalP90, double TotalP99, double TotalMin, double TotalMax,
    double CpuMedian, double CpuP90, double CpuP99, double CpuMax, long AllocMedian, int GcTotal, int Iterations);

/// <summary>A scenario: build state (untimed), then apply one operation and draw a frame (timed).</summary>
sealed record Scenario(string Name, string Group, Func<HeadlessHost, Model, object> Setup, Action<object, int> Act)
{
    public static Scenario Table(string name, Action<ITableApp> setup, Action<ITableApp, int> act) =>
        new(name, "table", (h, m) => { var a = Models.CreateTable(m, h); a.Draw(); setup(a); a.Draw(); return a; },
            (o, i) => act((ITableApp)o, i));

    public static Scenario Grid(string name, Action<IGridApp, int> act) =>
        new(name, "grid", (h, m) => { var g = Models.CreateGrid(m, h, 100, 100); g.Draw(); return g; },
            (o, i) => act((IGridApp)o, i));
}

static class Runner
{
    static Scenario[] Scenarios()
    {
        var all = Enumerable.Range(0, 100 * 100).ToArray();
        var picks = Enumerable.Range(0, 512).Select(seed =>
        {
            var r = new Random(seed);
            return Enumerable.Range(0, 100).Select(_ => r.Next(all.Length)).Distinct().ToArray();
        }).ToArray();
        return
        [
            Scenario.Table("create 1,000 rows", _ => { }, (a, _) => a.Create(1000)),
            Scenario.Table("replace all 1,000 rows", a => a.Create(1000), (a, _) => a.Create(1000)),
            Scenario.Table("update every 10th row", a => a.Create(1000), (a, _) => a.UpdateEvery10th()),
            Scenario.Table("select row", a => a.Create(1000), (a, i) => a.Select(i % 20)),
            Scenario.Table("swap rows", a => a.Create(1000), (a, _) => a.SwapRows()),
            Scenario.Table("remove row", a => a.Create(1000), (a, _) => a.Remove(5)),
            Scenario.Table("create 10,000 rows", _ => { }, (a, _) => a.Create(10000)),
            Scenario.Table("append 1,000 rows to 1,000", a => a.Create(1000), (a, _) => a.Append(1000)),
            Scenario.Table("clear 1,000 rows", a => a.Create(1000), (a, _) => a.Clear()),
            Scenario.Table("counter +1 (1,000 rows mounted)", a => a.Create(1000), (a, _) => a.IncrementCounter()),
            Scenario.Table("hover next row (1,000 rows)", a => { a.Create(1000); a.Draw(); a.Dispatch(new MouseMoveEvent(new Point(500, AppTheme.RowCenterY(3)))); },
                (a, _) => a.Dispatch(new MouseMoveEvent(new Point(500, AppTheme.RowCenterY(4))))),
            Scenario.Table("scroll 2 rows (1,000 rows)", a => a.Create(1000), (a, _) => a.Dispatch(new ScrollWheelEvent(new Point(500, 400), new Point(0, -56), Precise: true))),
            Scenario.Grid("grid 100×100: recolor all cells", (g, i) => g.Recolor(all, 0.01f)),
            Scenario.Grid("grid 100×100: recolor 1% of cells", (g, i) => g.Recolor(picks[i % picks.Length], 0.05f)),
            Scenario.Grid("grid 100×100: recolor 1 cell", (g, i) => g.Recolor(new[] { (i * 7919) % all.Length }, 0.05f)),
        ];
    }

    public static void Run(GpuContext gpu, TextSystem text, Options o)
    {
        var scenarios = Scenarios().Where(s => o.Filter == null || s.Name.Contains(o.Filter, StringComparison.OrdinalIgnoreCase)).ToArray();
        var results = new List<ScenarioResult>();
        Console.WriteLine($"Viewport {o.Viewport} @{o.Scale}x · {o.Warmup} warm-up + {o.Iterations} interleaved timed iterations per scenario/model · GPU wait included");
        Console.WriteLine();
        Console.WriteLine($"{"scenario",-36} {"model",-12} {"total",8} {"cpu",8} {"update",8} {"render",8} {"layout",8} {"paint",8} {"gpu",7} {"alloc",9} {"gc",3}");

        using var host = new HeadlessHost(gpu, text, o.Viewport, o.Scale);

        Console.Write("warming up ");
        foreach (var sc in scenarios)
        {
            foreach (var model in o.Models)
            {
                for (int i = 0; i < o.Warmup; i++)
                {
                    var state = sc.Setup(host, model);
                    Measure(state, sc, i);
                    (state as IDisposable)?.Dispose();
                }
            }

            Console.Write('.');
        }
        Console.WriteLine();

        foreach (var sc in scenarios)
        {
            var samples = o.Models.ToDictionary(m => m, _ => new List<Sample>());
            for (int i = 0; i < o.Iterations; i++)
            {
                for (int k = 0; k < o.Models.Length; k++)
                {
                    var model = o.Models[(i + k) % o.Models.Length];
                    var state = sc.Setup(host, model);
                    samples[model].Add(Measure(state, sc, o.Warmup + i));
                    (state as IDisposable)?.Dispose();
                }
            }

            foreach (var model in o.Models)
            {
                var r = Summarize(sc, model, samples[model]);
                results.Add(r);
                var m = r.Median;
                Console.WriteLine($"{sc.Name,-36} {Models.Label(model),-12} {m.Total,8:0.00} {r.CpuMedian,8:0.00} {m.Update,8:0.00} {m.Render,8:0.00} {m.Layout,8:0.00} {m.Paint,8:0.00} {m.Gpu,7:0.00} {Kb(r.AllocMedian),9} {r.GcTotal,3}");
            }
        }

        Console.WriteLine();
        var memory = MeasureMemory(gpu, text, o);
        foreach (var r in memory)
        {
            Console.WriteLine($"retained heap with {r.Rows:N0} rows  {Models.Label(r.Model),-12} {r.Open,8:0.0} MB open, {r.Closed,6:0.0} MB closed" +
                (double.IsNaN(r.Trimmed) ? "" : $", {r.Trimmed:0.0} MB trimmed"));
        }

        Directory.CreateDirectory(o.OutDir);
        var meta = new
        {
            gpu = gpu.AdapterName,
            backend = gpu.Backend,
            dotnet = Environment.Version.ToString(),
            os = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
            viewport = $"{o.Viewport.Width}x{o.Viewport.Height}@{o.Scale}x",
            o.Iterations,
            o.Warmup,
            date = DateTime.UtcNow.ToString("u"),
        };
        using (var stream = File.Create(Path.Combine(o.OutDir, "results.json")))
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteStartObject("meta");
            json.WriteString("gpu", meta.gpu);
            json.WriteString("backend", meta.backend);
            json.WriteString("dotnet", meta.dotnet);
            json.WriteString("os", meta.os);
            json.WriteString("viewport", meta.viewport);
            json.WriteNumber("Iterations", meta.Iterations);
            json.WriteNumber("Warmup", meta.Warmup);
            json.WriteString("date", meta.date);
            json.WriteEndObject();
            json.WriteStartArray("results");
            foreach (var r in results)
            {
                json.WriteStartObject();
                json.WriteString("Scenario", r.Scenario);
                json.WriteString("Group", r.Group);
                json.WriteString("Model", r.Model);
                json.WriteNumber("Iterations", r.Iterations);
                json.WriteNumber("GcTotal", r.GcTotal);
                json.WriteNumber("AllocMedian", r.AllocMedian);
                json.WriteNumber("TotalP90", r.TotalP90);
                json.WriteNumber("TotalP99", r.TotalP99);
                json.WriteNumber("TotalMin", r.TotalMin);
                json.WriteNumber("TotalMax", r.TotalMax);
                json.WriteNumber("CpuMedian", r.CpuMedian);
                json.WriteNumber("CpuP90", r.CpuP90);
                json.WriteNumber("CpuP99", r.CpuP99);
                json.WriteNumber("CpuMax", r.CpuMax);
                var m = r.Median;
                json.WriteStartObject("median");
                json.WriteNumber("Total", m.Total);
                json.WriteNumber("Cpu", m.Cpu);
                json.WriteNumber("Update", m.Update);
                json.WriteNumber("Render", m.Render);
                json.WriteNumber("Layout", m.Layout);
                json.WriteNumber("Paint", m.Paint);
                json.WriteNumber("Gpu", m.Gpu);
                json.WriteNumber("GpuEncode", m.GpuEncode);
                json.WriteNumber("GpuWait", m.GpuWait);
                json.WriteNumber("Quads", m.Quads);
                json.WriteNumber("Sprites", m.Sprites);
                json.WriteNumber("Draws", m.Draws);
                json.WriteEndObject();
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteStartArray("memory");
            foreach (var x in memory)
            {
                json.WriteStartObject();
                json.WriteString("model", Models.Label(x.Model));
                json.WriteNumber("rows", x.Rows);
                json.WriteNumber("mb", x.Open);
                json.WriteNumber("closedMb", x.Closed);
                if (double.IsNaN(x.Trimmed))
                {
                    json.WriteNull("trimmedMb");
                }
                else
                {
                    json.WriteNumber("trimmedMb", x.Trimmed);
                }

                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteEndObject();
        }
        File.WriteAllText(Path.Combine(o.OutDir, "results.md"), Markdown(results, memory, meta.gpu, meta.viewport, o));
        Console.WriteLine($"\nWrote {Path.Combine(o.OutDir, "results.json")} and results.md");
    }

    static Sample Measure(object state, Scenario sc, int iteration)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
        Cpu.SpinUp();
        long t0 = Clock.Now;
        sc.Act(state, iteration);
        long t1 = Clock.Now;
        bool drew = state is ITableApp ta ? ta.Draw() : ((IGridApp)state).Draw();
        long t2 = Clock.Now;
        long a1 = GC.GetAllocatedBytesForCurrentThread();
        var f = drew ? (state is ITableApp t ? t.LastStats : ((IGridApp)state).LastStats) : default;
        return new Sample(
            Update: Clock.Between(t0, t1),
            Render: f.RenderMs, Layout: f.LayoutMs, Paint: f.PaintMs, GpuEncode: f.GpuEncodeMs, GpuWait: f.GpuWaitMs,
            Total: Clock.Between(t0, t2),
            AllocBytes: a1 - a0,
            Gen0: GC.CollectionCount(0) - g0, Gen1: GC.CollectionCount(1) - g1, Gen2: GC.CollectionCount(2) - g2,
            Quads: f.Quads, Sprites: f.Sprites, Draws: f.DrawCalls);
    }

    static double Median(IEnumerable<double> xs)
    {
        var a = xs.OrderBy(x => x).ToArray();
        return a.Length == 0 ? 0 : a.Length % 2 == 1 ? a[a.Length / 2] : (a[a.Length / 2 - 1] + a[a.Length / 2]) / 2;
    }

    static double Percentile(IEnumerable<double> xs, double p)
    {
        var a = xs.OrderBy(x => x).ToArray();
        if (a.Length == 0)
        {
            return 0;
        }

        double at = p * (a.Length - 1);
        int lo = (int)Math.Floor(at);
        int hi = Math.Min(a.Length - 1, lo + 1);
        return a[lo] + (a[hi] - a[lo]) * (at - lo);
    }

    static ScenarioResult Summarize(Scenario sc, Model model, List<Sample> s)
    {
        var med = new Sample(
            Median(s.Select(x => x.Update)), Median(s.Select(x => x.Render)), Median(s.Select(x => x.Layout)),
            Median(s.Select(x => x.Paint)), Median(s.Select(x => x.GpuEncode)), Median(s.Select(x => x.GpuWait)),
            Median(s.Select(x => x.Total)), (long)Median(s.Select(x => (double)x.AllocBytes)),
            0, 0, 0, s[0].Quads, s[0].Sprites, s[0].Draws);
        return new ScenarioResult(sc.Name, sc.Group, Models.Label(model), med,
            Percentile(s.Select(x => x.Total), 0.9), Percentile(s.Select(x => x.Total), 0.99), s.Min(x => x.Total), s.Max(x => x.Total),
            Median(s.Select(x => x.Cpu)), Percentile(s.Select(x => x.Cpu), 0.9), Percentile(s.Select(x => x.Cpu), 0.99), s.Max(x => x.Cpu),
            med.AllocBytes, s.Sum(x => x.Gen0 + x.Gen1 + x.Gen2), s.Count);
    }

    /// <summary>
    /// Managed memory a window keeps alive: the live heap with it mounted, less the live heap just before.
    /// Then the same after it closes, and for signals after <c>UI.TrimExcess</c> as well.
    /// <para>Each window is built on a thread of its own. Signals keeps its graph, node store and text
    /// arena per thread, and they keep their capacity after a window closes, so a before-and-after-unmount
    /// measurement on a shared thread would leave them out. A fresh thread counts them, as the window
    /// that made them grow. An identical window built first on another thread warms the text system, so
    /// the glyph atlas, which both models share, is not counted.</para>
    /// </summary>
    static List<Retained> MeasureMemory(GpuContext gpu, TextSystem _, Options o)
    {
        var list = new List<Retained>();
        const double MB = 1024.0 * 1024.0;
        foreach (var rows in new[] { 1000, 10000 })
        {
            foreach (var m in o.Models)
            {
                List<double> open = [], closed = [], trimmed = [];
                for (int rep = 0; rep < 3; rep++)
                {
                    var text = TextSystem.CreateDefault();
                    OnThread(() =>
                    {
                        using var host = new HeadlessHost(gpu, text, o.Viewport, o.Scale);
                        Unmount(Mount(m, host, rows));
                    });
                    OnThread(() =>
                    {
                        using var host = new HeadlessHost(gpu, text, o.Viewport, o.Scale);
                        long before = FullHeap();
                        var handle = Mount(m, host, rows);
                        open.Add((FullHeap() - before) / MB);
                        Unmount(handle);
                        long afterClose = FullHeap();
                        closed.Add((afterClose - before) / MB);
                        if (m == Model.Signals)
                        {
                            Iodine.CSUI.UI.TrimExcess();
                            trimmed.Add((FullHeap() - before) / MB);
                        }
                    });
                    GC.KeepAlive(text);
                }
                list.Add(new Retained(m, rows, Median(open), Median(closed), trimmed.Count > 0 ? Median(trimmed) : double.NaN));
            }
        }

        return list;
    }

    /// <summary>Managed heap kept with the window open, after it closes, and after a trim (signals only; NaN otherwise).</summary>
    internal readonly record struct Retained(Model Model, int Rows, double Open, double Closed, double Trimmed);

    static void OnThread(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { action(); } catch (Exception e) { error = e; } }, 16 << 20);
        thread.Start();
        thread.Join();
        if (error != null)
        {
            throw new InvalidOperationException("Memory measurement failed.", error);
        }
    }

    /// <summary>
    /// Bytes the GC finds live after a full, blocking, compacting collection. Not <c>GC.GetTotalMemory</c>:
    /// after the same collection that reports about twice the size of small objects kept alive (exact
    /// only for large arrays), and the excess moves with the heap's history.
    /// </summary>
    static long FullHeap()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        return GC.GetGCMemoryInfo(GCKind.FullBlocking).PromotedBytes;
    }

    sealed class Handle { public ITableApp? App; }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static Handle Mount(Model m, HeadlessHost host, int rows)
    {
        var app = Models.CreateTable(m, host);
        app.Create(rows);
        app.Draw();
        app.Select(3);
        app.Draw();
        return new Handle { App = app };
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Unmount(Handle h)
    {
        h.App!.Dispose();
        h.App = null;
    }

    static string Kb(long bytes) => bytes < 1024 * 1024 ? $"{bytes / 1024.0:0}K" : $"{bytes / (1024.0 * 1024):0.0}M";

    static string Markdown(List<ScenarioResult> results, List<Retained> memory, string gpu, string viewport, Options o)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Median of {o.Iterations} interleaved runs after a global warm-up of {o.Warmup} runs per scenario and model · {gpu} · {viewport} · .NET {Environment.Version}");
        sb.AppendLine();
        sb.AppendLine("Times in ms. **cpu** = state update + render + layout + paint (best per scenario in bold). " +
                      "**gpu** = encode + submit + wait for the GPU to finish; every model draws a pixel-identical frame, so differences in that column are GPU clock/power-state noise, not model cost. " +
                      "**alloc** = managed bytes allocated by the update and the frame.");
        sb.AppendLine();
        sb.AppendLine("| scenario | model | cpu | update | render | layout | paint | gpu | total | alloc | cpu p90 | cpu p99 | cpu max | total p99 | total max |");
        sb.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var g in results.GroupBy(r => r.Scenario))
        {
            double best = g.Min(r => r.CpuMedian);
            foreach (var r in g)
            {
                var m = r.Median;
                string cpu = Math.Abs(r.CpuMedian - best) < 1e-9 ? $"**{r.CpuMedian:0.00}**" : $"{r.CpuMedian:0.00}";
                sb.AppendLine($"| {r.Scenario} | {r.Model} | {cpu} | {m.Update:0.00} | {m.Render:0.00} | {m.Layout:0.00} | {m.Paint:0.00} | {m.Gpu:0.00} | {m.Total:0.00} | {Kb(r.AllocMedian)} | {r.CpuP90:0.00} | {r.CpuP99:0.00} | {r.CpuMax:0.00} | {r.TotalP99:0.00} | {r.TotalMax:0.00} |");
            }
        }
        sb.AppendLine();
        string labels = string.Join(" | ", o.Models.Select(Models.Label));
        string right = string.Concat(o.Models.Select(_ => "---:|"));

        sb.AppendLine("CPU ms per operation (median; best in bold) and managed bytes the operation and its frame allocate. The docs copy this table.");
        sb.AppendLine();
        sb.AppendLine("<!-- table: cpu -->");
        sb.AppendLine($"| scenario | {labels} | allocated ({string.Join(" / ", o.Models.Select(Models.Label))}) |");
        sb.AppendLine($"|---|{right}---|");
        foreach (var g in results.GroupBy(r => r.Scenario))
        {
            string best = $"{g.Min(r => r.CpuMedian):0.00}";
            sb.AppendLine($"| {g.Key} | " + string.Join(" | ", g.Select(r => $"{r.CpuMedian:0.00}" == best ? $"**{r.CpuMedian:0.00}**" : $"{r.CpuMedian:0.00}")) +
                " | " + string.Join(" / ", g.Select(r => Bytes(r.AllocMedian))) + " |");
        }
        sb.AppendLine("<!-- /table -->");
        sb.AppendLine();

        sb.AppendLine("The slowest samples: CPU ms at the 99th percentile and the worst of the runs.");
        sb.AppendLine();
        sb.AppendLine("<!-- table: tails -->");
        sb.AppendLine($"| scenario | {string.Join(" | ", o.Models.Select(m => Models.Label(m) + " p99 / max"))} |");
        sb.AppendLine($"|---|{right}");
        foreach (var g in results.GroupBy(r => r.Scenario))
        {
            sb.AppendLine($"| {g.Key} | " + string.Join(" | ", g.Select(r => $"{r.CpuP99:0.00} / {r.CpuMax:0.00}")) + " |");
        }
        sb.AppendLine("<!-- /table -->");
        sb.AppendLine();

        sb.AppendLine("The whole frame, CPU and GPU: ms from the operation to the GPU finishing, median and 99th percentile.");
        sb.AppendLine();
        sb.AppendLine("<!-- table: frame -->");
        sb.AppendLine($"| scenario | {string.Join(" | ", o.Models.Select(m => Models.Label(m) + " median / p99"))} |");
        sb.AppendLine($"|---|{right}");
        foreach (var g in results.GroupBy(r => r.Scenario))
        {
            sb.AppendLine($"| {g.Key} | " + string.Join(" | ", g.Select(r => $"{r.Median.Total:0.00} / {r.TotalP99:0.00}")) + " |");
        }
        sb.AppendLine("<!-- /table -->");
        sb.AppendLine();

        sb.AppendLine("Managed memory a window keeps: the live heap after a full, compacting collection, less the live heap before it was built.");
        sb.AppendLine();
        sb.AppendLine("<!-- table: memory -->");
        sb.AppendLine($"| retained managed heap | {labels} |");
        sb.AppendLine($"|---|{right}");
        foreach (var g in memory.GroupBy(x => x.Rows))
        {
            sb.AppendLine($"| {g.Key:N0} rows | " + string.Join(" | ", g.Select(x => $"{x.Open:0.0} MB")) + " |");
            sb.AppendLine($"| {g.Key:N0} rows, after closing | " + string.Join(" | ", g.Select(x => $"{x.Closed:0.0} MB")) + " |");
            sb.AppendLine($"| {g.Key:N0} rows, after closing and `UI.TrimExcess` | " +
                string.Join(" | ", g.Select(x => double.IsNaN(x.Trimmed) ? "—" : $"{x.Trimmed:0.0} MB")) + " |");
        }
        sb.AppendLine("<!-- /table -->");
        return sb.ToString();
    }

    static string Bytes(long bytes) => bytes < 1024 * 1024 ? $"{bytes / 1024.0:0} KB" : $"{bytes / (1024.0 * 1024):0.0} MB";
}
