using Iodine.CSUI;
using Iodine.CSUI.Apps;
using Iodine.CSUI.Apps.Signals;
using Iodine.CSUI.Rendering;
using Iodine.CSUI.Testing;

namespace Iodine.CSUI.Bench;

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
                Add("adapter: the whole table sent as a screen reader connects", Micro.Time(() => window.AccessKitWriteOnly(full: true), 200, warmup: 20),
                    $"walk every node, describe and push all {tree.Count:N0}");
                window.AccessKitWriteOnly(full: true);
                int s = 0;
                Add("adapter: what changed sent, after a frame selecting a row", AfterFrame(() => { table.Select(s++ % 1000); table.Draw(); }, () => window.AccessKitWriteOnly(full: false), 400),
                    "nothing a screen reader sees changed");
                Add("adapter: what changed sent, after a frame that repaints and moves nothing", AfterFrame(() => { window.InvalidatePaint(); table.Draw(); }, () => window.AccessKitWriteOnly(full: false), 400),
                    "no position summed again");
                Add("adapter: what changed sent, after a frame changing the header's count", AfterFrame(() => { table.IncrementCounter(); table.Draw(); }, () => window.AccessKitWriteOnly(full: false), 400),
                    "the header's label and what follows it");
                int wheel = 0;
                Add("adapter: what changed sent, after a frame scrolling the rows", AfterFrame(() =>
                {
                    window.Dispatch(new ScrollWheelEvent(new Point(400, 400), new Point(0, wheel++ % 2 == 0 ? -40 : 40), Precise: true));
                    table.Draw();
                }, () => window.AccessKitWriteOnly(full: false), 400), "every row moved");
                table.SwapRows();
                table.Draw();
                int pushed = System.Text.RegularExpressions.Regex.Count(window.AccessKitUpdate(full: false), @"\(#\d+, Node \{");
                Add("adapter: what changed sent, after a frame swapping two rows", AfterFrame(() => { table.SwapRows(); table.Draw(); }, () => window.AccessKitWriteOnly(full: false), 400),
                    $"{pushed} nodes pushed");
                Add("frame swapping two rows, no screen reader", Micro.Time(() => { table.SwapRows(); table.Draw(); }, 400, warmup: 20), "for comparison");
            }
            table.Dispose();
        });
        if (AccessKit.Available)
        {
            Isolated(() =>
            {
                var doc = string.Join("\n", Enumerable.Range(0, 200).Select(i => TextBench.Lorem[(i * 37 % 300)..]));
                Node area = default;
                var window = SignalWindow.Mount(host, () => UI.Div().SizeFull().P(20).Child(area = UI.TextArea(doc, rows: 30).W(600)));
                area.Focus();
                window.Draw();
                for (int k = 0; k < 400; k++)
                {
                    window.Dispatch(new KeyDownEvent(Key.Up));
                }

                window.Draw();
                Add("adapter: a 200-paragraph text area sent as a screen reader connects", Micro.Time(() => window.AccessKitWriteOnly(full: true), 50, warmup: 5),
                    "every visual line a text run");
                window.AccessKitWriteOnly(full: true);
                int step = 0;
                Add("adapter: what changed sent, after a caret move in the area", AfterFrame(() => { window.Dispatch(new KeyDownEvent((step++ & 1) == 0 ? Key.Down : Key.Up)); window.Draw(); }, () => window.AccessKitWriteOnly(full: false), 400),
                    "the selection only: the runs are kept");
                int toggle = 0;
                Add("adapter: what changed sent, after a keystroke in the area", AfterFrame(() =>
                {
                    window.Dispatch((toggle++ & 1) == 0 ? new TextInputEvent(new System.Text.Rune('x')) : new KeyDownEvent(Key.Backspace));
                    window.Draw();
                }, () => window.AccessKitWriteOnly(full: false), 200), "every run laid out again, the one that changed pushed");
                window.Dispose();
            });
        }

        Isolated(() =>
        {
            using var page = new SignalsServicesApp(host);
            page.Draw();
            Add("accessibility tree of the services page", Micro.Time(() => page.Window.Accessibility(), 2000),
                $"{page.Window.Accessibility().Count} accessible nodes");
        });

        TestWindow.Run(() =>
        {
            SignalsServicesApp page = null!;
            using var w = TestWindow.Attach(h => (page = new SignalsServicesApp(h)).Window);
            Themes.Mode = ThemeMode.Light;
            var r = Micro.Time(() => w.Click(w.Get(Role.Button, "Light")), 2000, warmup: 50);
            Add("test step: find a button by role and name, click it, draw", r, "the find makes the tree");
            var button = w.Get(Role.Button, "Light");
            r = Micro.Time(() => w.Click(button), 2000, warmup: 50);
            Add("test step: click a node already found, draw", r, "for comparison");
            Themes.Mode = ThemeMode.System;
        });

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

        Isolated(() =>
        {
            var src = Reactive.Signal(0);
            long sink = 0;
            var owner = Reactive.Root(o =>
            {
                for (int i = 0; i < 1000; i++)
                {
                    Reactive.Effect(() => sink += src.Value);
                }

                return o;
            });
            var closedRuns = Micro.Time(() => src.Value++, 2000, warmup: 100);
            Add("1,000 effects run again, DevTools closed", closedRuns, "nothing recorded");

            var table = new SignalsTableApp(host);
            table.Create(1_000);
            table.Draw();
            var window = table.Window;
            var labels = new (Signal<string> Label, string A, string B)[100];
            for (int k = 0; k < labels.Length; k++)
            {
                var l = table.LabelAt(k * 10);
                labels[k] = (l, l.Peek(), l.Peek() + " !!!");
            }
            bool flip = false;
            void Relabel()
            {
                flip = !flip;
                using (Reactive.BatchScope())
                {
                    foreach (var (l, a, b) in labels)
                    {
                        l.Value = flip ? b : a;
                    }
                }

                table.Draw();
            }
            var closed = Micro.Time(Relabel, 400, warmup: 20);
            Add("frame relabelling 100 rows, DevTools closed", closed, "nothing recorded");

            var dev = window.OpenDevTools(new Micro.CpuHost(text));
            dev.RefreshInterval = TimeSpan.FromHours(1);
            dev.Window.Draw();
            var openRuns = Micro.Time(() => src.Value++, 2000, warmup: 100);
            Add("1,000 effects run again, DevTools open (recording)", openRuns, "each run counted");
            var recording = Micro.Time(Relabel, 400, warmup: 20);
            Add("frame relabelling 100 rows, DevTools open (recording)", recording, "each run counted");

            var store = UiStore.Current;
            var wanted = table.LabelAt(500).Peek();
            int label = 0;
            Find(window.Root.Id);
            dev.Select(store.NodeOf(label));
            dev.Refresh();
            dev.Window.Draw();
            Add("DevTools catching up with the table (Elements)", Micro.Time(() => { dev.Refresh(); dev.Window.Draw(); }, 400, warmup: 20),
                "the tree flattened again, rows and style fields read again");
            dev.ShowTab(1);
            dev.Refresh();
            dev.Window.Draw();
            Add("DevTools catching up with the table (Graph of a row's label)", Micro.Time(() => { dev.Refresh(); dev.Window.Draw(); }, 400, warmup: 20),
                $"{dev.Model.Boxes.Length} boxes; the graph scanned for the label's bindings");
            dev.Dispose();
            table.Dispose();
            owner.Dispose();

            void Find(int id)
            {
                if ((store.Ui[id].Flags & UiFlags.Text) != 0 && store.GetText(store.NodeOf(id)) == wanted)
                {
                    label = id;
                }

                for (int c = store.Tree.FirstChild(id); c != 0 && label == 0; c = store.Tree.NextSibling(c))
                {
                    Find(c);
                }
            }
        });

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
            w.Dispatch(new KeyDownEvent(Key.Up));
            page.Draw();
            Directory.CreateDirectory(o.OutDir);
            var shot = Path.Combine(o.OutDir, "inspector.png");
            gpuHost.SavePng(shot);
            Console.WriteLine($"Wrote {shot}");
        }

        using (var appHost = new HeadlessHost(gpu, text, new Size(1280, 800), 2f))
        using (var page = new SignalsServicesApp(appHost))
        using (var devHost = new HeadlessHost(gpu, text, new Size(1080, 720), 2f))
        {
            page.Draw();
            var w = page.Window;
            var dev = w.OpenDevTools(devHost);
            dev.RefreshInterval = TimeSpan.Zero;
            dev.Pick();
            var at = page.ColumnNode(1).WindowPosition;
            var p = new Point(at.X + 40, at.Y + 60);
            w.Dispatch(new MouseMoveEvent(p));
            w.Dispatch(new MouseDownEvent(p, MouseButton.Left));
            w.Dispatch(new MouseUpEvent(p, MouseButton.Left));
            page.Draw();
            dev.Window.Draw();
            Directory.CreateDirectory(o.OutDir);
            var shot = Path.Combine(o.OutDir, "devtools.png");
            devHost.SavePng(shot);
            Console.WriteLine($"Wrote {shot}");

            dev.Select(w.Accessibility().GetByText("Throughput: 42 cards a week").Node);
            dev.ShowTab(1);
            dev.Refresh();
            dev.Window.Draw();
            shot = Path.Combine(o.OutDir, "devtools-graph.png");
            devHost.SavePng(shot);
            Console.WriteLine($"Wrote {shot}");
            dev.Dispose();
        }

        var md = new System.Text.StringBuilder();
        md.AppendLine($"Tools · .NET {Environment.Version}");
        md.AppendLine();
        md.AppendLine("| operation | median µs | allocated per op | note |");
        md.AppendLine("|---|---:|---:|---|");
        foreach (var r in rows)
        {
            md.AppendLine($"| {r.Name} | {r.Us:0.000} | {r.Bytes} B | {r.Note} |");
        }

        Console.WriteLine();
        Console.Write(md);
        Directory.CreateDirectory(o.OutDir);
        File.WriteAllText(Path.Combine(o.OutDir, "tools.md"), md.ToString());
        Console.WriteLine($"Wrote {Path.Combine(o.OutDir, "tools.md")}");

        void Add(string name, (double Us, long Bytes) t, string note = "") { lock (rows) { rows.Add((name, t.Us, t.Bytes, note)); } }

        static void Isolated(Action section)
        {
            Exception? failed = null;
            var t = new Thread(() => { try { section(); } catch (Exception e) { failed = e; } }, 16 << 20);
            t.Start();
            t.Join();
            if (failed != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failed).Throw();
            }
        }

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
