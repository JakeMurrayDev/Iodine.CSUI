using Iodine.Apps;
using Iodine.Apps.Signals;
using Iodine.Rendering;
using Iodine.Signals;
using Iodine.Testing;

namespace Iodine.Bench;

/// <summary>
/// The tools around an app: the accessibility tree a screen reader (or a test) reads, the testing package's steps,
/// trimming memory once the UI goes quiet, and the inspector. Medians of many runs on one thread; allocation is
/// managed bytes per operation.
/// </summary>
static class ToolsBench
{
    public static void Run(GpuContext gpu, TextSystem text, Options o)
    {
        Cpu.UseInteractiveQos();
        var rows = new List<(string Name, double Us, long Bytes, string Note)>();
        var host = new Micro.CpuHost(text);

        // ---- the accessibility tree
        Isolated(() =>
        {
            var table = new SignalsTableApp(host);
            table.Create(1_000);
            table.Draw();
            var window = table.Window;
            var tree = window.Accessibility();
            Add("accessibility tree of the 1,000-row table", Micro.Time(() => window.Accessibility(), 200, warmup: 20),
                $"{tree.Count:N0} accessible nodes of {UI.LiveCounts.Nodes:N0}, made from the kept tree");
            var before = window.Accessibility();
            table.UpdateEvery10th();
            table.Draw();
            var after = window.Accessibility();
            Add("which nodes changed after relabelling 100 rows (diff of two trees)", Micro.Time(() => after.ChangedSince(before), 200, warmup: 20),
                $"{after.ChangedSince(before).Count} changed");
            if (AccessKit.Available)
            {
                // With a screen reader connected: the whole tree when it connects, then what changed after each frame.
                Add("adapter: the whole table sent as a screen reader connects", Micro.Time(() => window.AccessKitWriteOnly(full: true), 200, warmup: 20),
                    $"walk every node, describe and push all {tree.Count:N0}");
                window.AccessKitWriteOnly(full: true);
                int s = 0;
                Add("adapter: what changed sent, after a frame selecting a row", AfterFrame(() => { table.Select(s++ % 1000); table.Draw(); }, () => window.AccessKitWriteOnly(full: false), 400),
                    "nothing a screen reader sees changed");
                // A frame that repaints and moves nothing: the kept tree has nothing to look at again.
                Add("adapter: what changed sent, after a frame that repaints and moves nothing", AfterFrame(() => { window.InvalidatePaint(); table.Draw(); }, () => window.AccessKitWriteOnly(full: false), 400),
                    "no position summed again");
                // A count in the header changes: its text and what lies beside it move, and the rows do not.
                Add("adapter: what changed sent, after a frame changing the header's count", AfterFrame(() => { table.IncrementCounter(); table.Draw(); }, () => window.AccessKitWriteOnly(full: false), 400),
                    "the header's label and what follows it");
                // Scrolling moves every row in view and out of it.
                int wheel = 0;
                Add("adapter: what changed sent, after a frame scrolling the rows", AfterFrame(() =>
                {
                    window.Dispatch(new ScrollWheelEvent(new Point(400, 400), new Point(0, wheel++ % 2 == 0 ? -40 : 40), Precise: true));
                    table.Draw();
                }, () => window.AccessKitWriteOnly(full: false), 400), "every row moved");
                // Swapping two rows moves them, their contents and the list's child order: a change a screen reader sees,
                // and one that can repeat without growing anything (relabelling appends to the labels each time).
                table.SwapRows();
                table.Draw();
                int pushed = System.Text.RegularExpressions.Regex.Count(window.AccessKitUpdate(full: false), @"\(#\d+, Node \{");
                Add("adapter: what changed sent, after a frame swapping two rows", AfterFrame(() => { table.SwapRows(); table.Draw(); }, () => window.AccessKitWriteOnly(full: false), 400),
                    $"{pushed} nodes pushed");
                Add("frame swapping two rows, no screen reader", Micro.Time(() => { table.SwapRows(); table.Draw(); }, 400, warmup: 20), "for comparison");
            }
            table.Dispose();
        });
        Isolated(() =>
        {
            using var page = new SignalsServicesApp(host);
            page.Draw();
            Add("accessibility tree of the services page", Micro.Time(() => page.Window.Accessibility(), 2000),
                $"{page.Window.Accessibility().Count} accessible nodes");
        });

        // ---- a test step: find by role, click, draw
        TestWindow.Run(() =>
        {
            SignalsServicesApp page = null!;
            using var w = TestWindow.Attach(h => (page = new SignalsServicesApp(h)).Window);
            Themes.Mode = ThemeMode.Light;   // clicking Light then changes nothing but the button's press style
            var r = Micro.Time(() => w.Click(w.Get(Role.Button, "Light")), 2000, warmup: 50);
            Add("test step: find a button by role and name, click it, draw", r, "the find makes the tree");
            var button = w.Get(Role.Button, "Light");
            r = Micro.Time(() => w.Click(button), 2000, warmup: 50);
            Add("test step: click a node already found, draw", r, "for comparison");
            Themes.Mode = ThemeMode.System;
        });

        // ---- the inspector
        Isolated(() =>
        {
            var table = new SignalsTableApp(host);
            table.Create(1_000);
            table.Draw();
            var window = table.Window;
            int k = 0;
            var closed = Micro.Time(() =>
            {
                window.Dispatch(new MouseMoveEvent(new Point(200, 60 + k++ % 600)));
                window.Draw();
            }, 4000);
            Add("frame: pointer moves over the table, inspector closed", closed, "hover restyles");
            window.InspectorOpen = true;
            window.Draw();
            var picking = Micro.Time(() =>
            {
                window.Dispatch(new MouseMoveEvent(new Point(200, 60 + k++ % 600)));
                window.Draw();
            }, 1000, warmup: 50);
            Add("frame: pointer moves over the table, inspector picking", picking, "a repaint with the panel");
            window.InspectorOpen = false;
            table.Dispose();
        });

        // ---- idle trim
        {
            long fresh = 0, open = 0, kept = 0, after = 0;
            double trimUs = 0;
            var t = new Thread(() =>
            {
                var d = Dispatcher.Current;
                d.UseManualTime();
                var h = new Micro.CpuHost(text);
                fresh = UI.ReservedBytes;
                var table = new SignalsTableApp(h);
                table.Create(10_000);
                table.Draw();
                open = UI.ReservedBytes;
                table.Dispose();
                kept = UI.ReservedBytes;
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                d.AdvanceTime(TimeSpan.FromSeconds(31));
                trimUs = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMicroseconds;
                after = UI.ReservedBytes;
            }, 16 << 20);
            t.Start();
            t.Join();
            rows.Add(("idle trim, 30 s after closing a 10,000-row window", trimUs, 0,
                $"{open / 1e6:0.0} MB open, {kept / 1e6:0.0} MB kept on close, {after / 1e6:0.00} MB after ({fresh / 1e6:0.00} MB fresh)"));
        }

        // The inspector over the services page, rendered for a look.
        using (var gpuHost = new HeadlessHost(gpu, text, new Size(1280, 800), 2f))
        using (var page = new SignalsServicesApp(gpuHost))
        {
            page.Draw();
            var w = page.Window;
            w.InspectorOpen = true;
            var col = page.ColumnNode(1);
            var at = col.WindowPosition;
            w.Dispatch(new MouseMoveEvent(new Point(at.X + 40, at.Y + 60)));
            w.Dispatch(new MouseDownEvent(new Point(at.X + 40, at.Y + 60), MouseButton.Left));
            w.Dispatch(new MouseUpEvent(new Point(at.X + 40, at.Y + 60), MouseButton.Left));
            w.Dispatch(new KeyDownEvent(Key.Up));   // no effect once picked; the card stays
            page.Draw();
            Directory.CreateDirectory(o.OutDir);
            var shot = Path.Combine(o.OutDir, "inspector.png");
            gpuHost.SavePng(shot);
            Console.WriteLine($"Wrote {shot}");
        }

        var md = new System.Text.StringBuilder();
        md.AppendLine($"Tools · .NET {Environment.Version}");
        md.AppendLine();
        md.AppendLine("| operation | median µs | allocated per op | note |");
        md.AppendLine("|---|---:|---:|---|");
        foreach (var r in rows) md.AppendLine($"| {r.Name} | {r.Us:0.000} | {r.Bytes} B | {r.Note} |");
        Console.WriteLine();
        Console.Write(md);
        Directory.CreateDirectory(o.OutDir);
        File.WriteAllText(Path.Combine(o.OutDir, "tools.md"), md.ToString());
        Console.WriteLine($"Wrote {Path.Combine(o.OutDir, "tools.md")}");

        void Add(string name, (double Us, long Bytes) t, string note = "") { lock (rows) rows.Add((name, t.Us, t.Bytes, note)); }

        // Each section on a fresh thread: the store, graph and dispatcher are per thread, so one section's leftovers
        // (grown arrays, a theme, timers) can't slow the next.
        static void Isolated(Action section)
        {
            Exception? failed = null;
            var t = new Thread(() => { try { section(); } catch (Exception e) { failed = e; } }, 16 << 20);
            t.Start();
            t.Join();
            if (failed != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failed).Throw();
        }

        // The median time and bytes of `measured` alone, each run after an untimed `frame`.
        static (double Us, long Bytes) AfterFrame(Action frame, Action measured, int iterations)
        {
            Micro.WarmUp(() => { frame(); measured(); }, 5);
            var us = new double[iterations];
            long bytes = 0;
            for (int i = 0; i < iterations; i++)
            {
                frame();
                long b0 = GC.GetAllocatedBytesForCurrentThread();
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                measured();
                us[i] = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMicroseconds;
                bytes += GC.GetAllocatedBytesForCurrentThread() - b0;
            }
            Array.Sort(us);
            return (us[iterations / 2], bytes / iterations);
        }
    }
}
