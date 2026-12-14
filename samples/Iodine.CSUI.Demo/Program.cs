// Interactive, GPU-rendered (wgpu → Metal/Vulkan/D3D12) window running either model.
//
//   dotnet run -c Release --project samples/Iodine.CSUI.Demo -- [--model gpui|gpui-cached|signals] [--grid] [--rows N]
//   dotnet run -c Release --project samples/Iodine.CSUI.Demo -- --form
//   dotnet run -c Release --project samples/Iodine.CSUI.Demo -- --gallery
//   dotnet run -c Release --project samples/Iodine.CSUI.Demo -- --layout
//   dotnet run -c Release --project samples/Iodine.CSUI.Demo -- --services
//
// Keys:  M  cycle model     G  table ↔ grid     Space  pause/resume grid animation     Esc  quit
// --form opens a form with text fields (signals only): keys go to the focused field first, and Esc quits.
// --gallery opens the drawing gallery (signals only): gradients, opacity, transforms, SVG, images, a canvas,
//            an overlay menu and a list that scrolls by wheel, scrollbar or drag. Esc quits.
// --layout opens the layout page (signals only): wrapping tags, a grid of 16:9 cards whose columns fill the
//            width, a table grid, and a virtual list of 20,000 messages of different heights. Esc quits.
// --services opens the framework-services page (signals only): a board whose cards drag between columns,
//            theme tokens that follow the OS (or a chosen mode), hover/press/focus styles, shortcuts from a
//            keymap (⌘N, ⌘K ⌘T), a disabled button and an error boundary. Esc cancels a drag, then quits.
// On any signals page (and the signals table), ⌥⌘I (Ctrl+Alt+I elsewhere) opens the inspector: point at
//            anything to see its box, style, states and handlers; click to keep it, arrows walk the tree.
// The title bar shows the model, rolling CPU frame time (render + layout + paint) and drawn FPS.
// --smoke N  runs N seconds of synthetic input (clicks, hover, scroll, grid animation) and exits,
//            printing per-model stats; used to check the windowed path end to end.
// --exit-after N  sits idle and reports the CPU the process used from second 1 to second N.
// --latency N  for N seconds another thread moves the pointer between rows every 50 ms, posting to the
//            loop as OS input arrives; reports the time from posting to waking and to the frame presented.
// The loop sleeps until input arrives or a frame is asked for: the grid animation asks every frame.

using Iodine.CSUI;
using Iodine.CSUI.Apps;
using Iodine.CSUI.Apps.Signals;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        var model = Model.Signals;
        bool gridMode = false, formMode = false;
        string? pageName = null;   // "gallery", "layout" or "services"
        int initialRows = 1000;
        double smokeSeconds = 0, exitAfter = 0, latencySeconds = 0;
        bool accessCheck = false, accessTextCheck = false;
        int accessStep = 0, accessLines = 0;
        long accessAt = 0;
        bool wantDark = false;
        bool notifyCheck = false;
        double notifyWait = 0;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--model": model = Models.Parse(args[++i]); break;
                case "--grid": gridMode = true; break;
                case "--form": formMode = true; break;
                case "--gallery": pageName = "gallery"; break;
                case "--layout": pageName = "layout"; break;
                case "--services": pageName = "services"; break;
                case "--access-check": pageName = "services"; accessCheck = true; break;
                case "--access-text-check": formMode = true; accessTextCheck = true; break;
                case "--notify-check": notifyCheck = true; break;
                case "--notify-wait": notifyCheck = true; notifyWait = double.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture); break;
                case "--rows": initialRows = int.Parse(args[++i]); break;
                case "--smoke": smokeSeconds = double.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture); break;
                case "--exit-after": exitAfter = double.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture); break;
                case "--latency": latencySeconds = double.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture); break;
            }
        }

        var text = TextSystem.CreateDefault();
        using var window = new PlatformWindow("Iodine", 1280, 800, text);
        var colorMatched = window.ColorMatched;   // asked while the window is open
        if (notifyCheck)
        {
            Environment.ExitCode = NotifyCheck() ? 0 : 1;
            return;
        }

        ITableApp? table = null;
        IGridApp? grid = null;
        SignalsFormApp? form = null;
        ISignalsPage? page = null;
        bool animate = true;
        var rng = new Random(1);
        var cells = new int[100];
        var stats = new RollingStats();
        long lastTitle = Clock.Now, started = 0;
        long idleFrom = 0;
        TimeSpan idleCpu0 = default;
        int idleDraws = 0;
        bool idleScheduled = false;
        var wakeMs = new List<double>();
        var presentMs = new List<double>();
        long pendingPost = 0;
        int smokeStep = -1;
        var smokeLog = new List<string>();

        void Build()
        {
            table?.Dispose();
            grid?.Dispose();
            form?.Dispose();
            page?.Dispose();
            table = null;
            grid = null;
            form = null;
            page = null;
            if (pageName == "gallery")
            {
                page = new SignalsGalleryApp(window);
            }
            else if (pageName == "layout")
            {
                page = new SignalsLayoutApp(window);
            }
            else if (pageName == "services")
            {
                var services = new SignalsServicesApp(window);
                services.Window.MenuBar = services.Menus("Iodine Demo");   // the macOS menu bar, or the window's on Windows
                page = services;
            }
            else if (formMode)
            {
                form = new SignalsFormApp(window);
            }
            else if (gridMode)
            {
                grid = Models.CreateGrid(model, window, 100, 100);
            }
            else
            {
                table = Models.CreateTable(model, window);
                if (initialRows > 0)
                {
                    table.Create(initialRows);
                }
            }
            stats.Reset();
        }

        window.Input += e =>
        {
            if (form != null || page != null)
            {
                // The form's fields take keys first; only what nothing took reaches the demo's own shortcut.
                bool taken = form?.Dispatch(e) ?? page!.Dispatch(e);
                if (!taken && e is KeyDownEvent { Key: Key.Escape })
                {
                    // Esc closes the inspector first, if it is open, then the window.
                    var signals = form?.Window ?? page!.Window;
                    if (signals.InspectorOpen)
                    {
                        signals.InspectorOpen = false;
                    }
                    else
                    {
                        window.Close();
                    }
                }
                return;
            }
            switch (e)
            {
                case KeyDownEvent { Key: Key.M }:
                    model = Models.All[(Array.IndexOf(Models.All, model) + 1) % Models.All.Length];
                    Build();
                    return;
                case KeyDownEvent { Key: Key.G }:
                    gridMode = !gridMode;
                    Build();
                    return;
                case KeyDownEvent { Key: Key.Space }:
                    animate = !animate;
                    return;
                case KeyDownEvent { Key: Key.Escape }:
                    window.Close();
                    return;
            }
            table?.Dispatch(e);
        };

        window.Frame += () =>
        {
            if (table == null && grid == null && form == null && page == null)
            {
                Build();
                started = Clock.Now;
                if (latencySeconds > 0)
                {
                    StartLatency();
                }
            }
            if (smokeSeconds > 0)
            {
                Smoke();
                window.RequestFrame();
            }
            IdleProbe();

            if (grid != null && animate)
            {
                for (int i = 0; i < cells.Length; i++)
                {
                    cells[i] = rng.Next(100 * 100);
                }

                grid.Recolor(cells, 0.03f);
                window.RequestFrame();
            }

            bool drew = table?.Draw() ?? form?.Draw() ?? page?.Draw() ?? grid!.Draw();
            if (accessCheck)
            {
                AccessCheck();
            }

            if (accessTextCheck)
            {
                AccessTextCheck();
            }

            if (drew)
            {
                stats.Add(table?.LastStats ?? form?.LastStats ?? page?.LastStats ?? grid!.LastStats);
            }

            if (drew && pendingPost != 0)
            {
                presentMs.Add(Clock.Ms(pendingPost));
                pendingPost = 0;
            }

            // The title shows stats as of a quarter second ago; after the last frame of a burst, one wake brings it up to date.
            if (Clock.Ms(lastTitle) <= 250)
            {
                if (drew)
                {
                    Platform.WakeAt(lastTitle + System.Diagnostics.Stopwatch.Frequency / 4 + 1);
                }
            }
            else
            {
                lastTitle = Clock.Now;
                string what = page != null ? page.Name : form != null ? $"form, {form.Contacts.Count} contacts"
                    : table != null ? $"{table.RowCount:N0} rows" : "grid 100×100" + (animate ? ", 1% recolored/frame" : " (paused)");
                window.Title = $"Iodine · {(form != null || page != null ? "signals" : Models.Label(model))} · {what} · cpu {stats.Cpu:0.00} ms (layout {stats.Layout:0.00}, paint {stats.Paint:0.00}) · " +
                               $"{stats.Fps:0} fps drawn · {stats.LastQuads:N0} quads, {stats.LastSprites:N0} glyphs, {stats.LastDraws} draw calls · M model, G grid, Space pause";
            }
        };

        // Synthetic input script: exercises real window input routing, hit-testing and GPU presentation
        // for each model, then exits. Each step runs for a fixed slice of the smoke duration.
        void Smoke()
        {
            // Each model's table and grid, then the gallery, the layout page and the services page.
            double slice = smokeSeconds / (Models.All.Length * 2 + 3);
            int step = (int)(Clock.Ms(started) / 1000 / slice);
            if (step == smokeStep) { Poke(); return; }
            if (smokeStep >= 0)
            {
                smokeLog.Add($"{Models.Label(model),-12} {(page != null ? page.Name : gridMode ? "grid " : "table")}  frames {stats.Frames,4}  cpu {stats.Cpu,5:0.00} ms  layout {stats.Layout,5:0.00}  paint {stats.Paint,5:0.00}  gpu-encode {stats.Encode,5:0.00}  " +
                         $"quads {stats.LastQuads,6:N0}  glyphs {stats.LastSprites,5:N0}  draws {stats.LastDraws}" + (table != null ? $"  rows {table.RowCount}" : ""));
            }

            smokeStep = step;
            if (step > Models.All.Length * 2 + 2)
            {
                window.Close();
                return;
            }
            int pageStep = step - Models.All.Length * 2;
            pageName = pageStep switch { 0 => "gallery", 1 => "layout", 2 => "services", _ => null };
            model = pageName != null ? Model.Signals : Models.All[step / 2];
            gridMode = pageName == null && step % 2 == 1;
            Build();
        }

        void Poke()
        {
            if (page != null)
            {
                page.Poke((int)(Clock.Ms(started) / 16));
                return;
            }
            if (table == null)
            {
                return;
            }
            // Sweep the pointer down the rows (hover), click "select" on one, scroll a little.
            int t = (int)(Clock.Ms(started) / 16);
            float y = AppTheme.RowCenterY(t % 20);
            table.Dispatch(new MouseMoveEvent(new Point(400, y)));
            if (t % 30 == 0)
            {
                table.Dispatch(new MouseDownEvent(new Point(400, y), MouseButton.Left));
                table.Dispatch(new MouseUpEvent(new Point(400, y), MouseButton.Left));
            }
            if (t % 45 == 0)
            {
                table.Dispatch(new ScrollWheelEvent(new Point(400, 400), new Point(0, -28), Precise: true));
            }
        }

        // --access-check: read the services page through the OS's accessibility API, as a screen reader would, press a
        // theme button through it, check the app saw the press and the OS sees the result, and exit (macOS).
        // --notify-check: show notifications through the OS (from the app bundle on macOS: "out/demo/Iodine Demo.app/
        // Contents/MacOS/Iodine.CSUI.Demo --notify-check"), replace one in place and take them away. --notify-wait N keeps the
        // first up for N seconds and prints what is pressed on it.
        bool NotifyCheck()
        {
            if (!Notifications.Supported) { Console.WriteLine("notify-check: the SDL library shipped has no notification functions"); return false; }
            Console.WriteLine($"permission requested: {Notifications.RequestPermission()}");
            var responses = new List<NotificationResponse>();
            Notifications.Responded += responses.Add;
            var pixels = new byte[64 * 64 * 4];
            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    if ((x - 31.5f) * (x - 31.5f) + (y - 31.5f) * (y - 31.5f) < 900) { int i = (y * 64 + x) * 4; pixels[i] = 40; pixels[i + 1] = 120; pixels[i + 2] = 220; pixels[i + 3] = 255; }
                }
            }

            var image = ImageData.FromRgba(64, 64, pixels, premultiplied: true);

            uint id = Notifications.Show("Iodine", "A notification from the demo's check", [new("open", "Open"), new("later", "Later")], image);
            if (id == 0) { Console.WriteLine("notify-check FAILED: not shown: " + Notifications.LastError); return false; }
            Console.WriteLine($"shown with two actions and an image: id {id}");
            uint second = Notifications.Show("Iodine", "This one is replaced in place", transient: true, priority: NotificationPriority.Low);
            uint replaced = Notifications.Show("Iodine", "Replaced", replaces: second);
            Console.WriteLine($"shown {second}, replaced by {replaced}");
            for (long until = Clock.Now + (long)(notifyWait * System.Diagnostics.Stopwatch.Frequency); Clock.Now < until && responses.Count == 0;)
            {
                Platform.RunOnce(wait: false);
                Thread.Sleep(20);
            }
            foreach (var r in responses)
            {
                Console.WriteLine($"response: notification {r.Notification}, action \"{r.Action}\"");
            }

            bool removed = Notifications.Remove(id) & Notifications.Remove(replaced);
            Console.WriteLine($"removed: {removed}");
            bool ok = replaced != 0 && removed && responses.TrueForAll(r => r.Notification == id);
            Console.WriteLine(ok ? "notify-check passed" : "notify-check FAILED");
            return ok;
        }

        void AccessCheck()
        {
            window.RequestFrame();
            if (accessStep == 0)
            {
                var tree = window.NativeAccessibilityTree(400);
                if (tree == null) { Console.WriteLine("access-check: no accessibility adapter on this platform"); Environment.ExitCode = 1; window.Close(); return; }
                Console.Write(string.Join('\n', tree.Split('\n').Take(40)) + "\n…\n");
                accessLines = tree.Split('\n').Length;
                Console.WriteLine($"adapter active: {window.AccessibilityActive}, window says: {page!.Window.AccessibilityActive}");
                wantDark = !Iodine.CSUI.Themes.IsDark;
                string button = wantDark ? "Dark" : "Light";
                Console.WriteLine($"press \"{button}\" through the accessibility API: {window.NativeAccessibilityPress(button)}");
                accessStep = 1;
                accessAt = Clock.Now;
                return;
            }
            if (accessStep == 1)
            {
                if (Iodine.CSUI.Themes.IsDark != wantDark)
                {
                    if (Clock.Ms(accessAt) < 2000)
                    {
                        return;
                    }

                    Console.WriteLine("access-check FAILED: the press never reached the app");
                    Environment.ExitCode = 1;
                    window.Close();
                    return;
                }
                Console.WriteLine($"the app saw the press: theme is now {(wantDark ? "dark" : "light")} after {Clock.Ms(accessAt):0} ms");
                // A new card reaches the OS as an update: press "Add a card" the same way and count what the OS lists.
                Console.WriteLine($"press \"Add a card\" through the accessibility API: {window.NativeAccessibilityPress("Add a card")}");
                accessStep = 2;
                accessAt = Clock.Now;
                return;
            }
            if (accessStep == 2 && Clock.Ms(accessAt) > 200)
            {
                int lines = (window.NativeAccessibilityTree(400) ?? "").Split('\n').Length;
                Console.WriteLine($"after adding a card the OS lists {lines - 1} elements, {lines - accessLines} more than before");
                if (lines <= accessLines) { Console.WriteLine("access-check FAILED: the new card never reached the OS"); Environment.ExitCode = 1; }
                else
                {
                    Console.WriteLine("access-check passed");
                }

                Iodine.CSUI.Themes.Mode = Iodine.CSUI.ThemeMode.System;
                accessStep = 3;
                window.Close();
            }
        }

        // --access-text-check: on the form page, set the name field's value through the OS's accessibility API, read back its
        // value, selected range and the text in it as VoiceOver would, then select part of it the same way and check the
        // selection reaches the app and comes back; then the same with the About box, a text area that is not focused (macOS).
        void AccessTextCheck()
        {
            window.RequestFrame();
            bool area = accessStep >= 3;
            string kind = area ? "About box" : "name field";
            if (accessStep == 0 && window.NativeAccessibilityTree(400) == null)
            {
                Console.WriteLine("access-text-check: no accessibility adapter on this platform");
                Environment.ExitCode = 1;
                window.Close();
                return;
            }

            if (accessStep is 0 or 3)
            {
                Console.WriteLine($"set the {kind}'s value through the accessibility API: {window.NativeAccessibilityEditField(area, "Ada Lovelace")}");
                accessStep++;
                accessAt = Clock.Now;
                return;
            }

            if (accessStep is 1 or 4 && Clock.Ms(accessAt) > 200)
            {
                var read = window.NativeAccessibilityFieldText(area);
                Console.WriteLine($"the OS reads the {kind}: {read}");
                if (read == null || !read.Contains("value=\"Ada Lovelace\"") || !read.Contains("characters=12")) { Fail($"the {kind}'s value never came back"); return; }
                Console.WriteLine($"select \"Love\" through the accessibility API: {window.NativeAccessibilityEditField(area, null, 4, 4)}");
                accessStep++;
                accessAt = Clock.Now;
                return;
            }

            if (accessStep is 2 or 5 && Clock.Ms(accessAt) > 200)
            {
                var read = window.NativeAccessibilityFieldText(area);
                Console.WriteLine($"the OS reads the {kind}: {read}");
                if (read == null || !read.Contains("selected=(4,4) \"Love\"")) { Fail($"the {kind}'s selection never came back"); return; }
                if (accessStep == 2)
                {
                    accessStep = 3;
                    return;
                }

                Console.WriteLine("access-text-check passed");
                accessStep = 6;
                window.Close();
            }

            void Fail(string why)
            {
                Console.WriteLine("access-text-check FAILED: " + why);
                Environment.ExitCode = 1;
                accessStep = 6;
                window.Close();
            }
        }

        // --exit-after N: sit idle, report the CPU the process used from second 1 to second N, and exit.
        void IdleProbe()
        {
            if (exitAfter <= 0)
            {
                return;
            }

            if (idleFrom == 0 && !idleScheduled)
            {
                // Nothing else wakes an idle loop: ask for a pass at each point the probe reads the clock.
                idleScheduled = true;
                Platform.WakeAfter(TimeSpan.FromSeconds(1));
                Platform.WakeAfter(TimeSpan.FromSeconds(exitAfter));
            }
            double ms = Clock.Ms(started);
            if (idleFrom == 0 && ms >= 1000) { idleFrom = Clock.Now; idleCpu0 = System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime; idleDraws = stats.Frames; }
            if (idleFrom != 0 && ms >= exitAfter * 1000)
            {
                var cpu = System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime - idleCpu0;
                double wall = Clock.Ms(idleFrom);
                Console.WriteLine($"idle: {cpu.TotalMilliseconds:0} ms CPU over {wall / 1000:0.0} s = {cpu.TotalMilliseconds / wall * 100:0.0}% of a core, {stats.Frames - idleDraws} frames drawn");
                window.Close();
            }
        }

        void StartLatency()
        {
            var poster = new Thread(() =>
            {
                long end = Clock.Now + (long)(latencySeconds * System.Diagnostics.Stopwatch.Frequency);
                for (int i = 0; Clock.Now < end; i++)
                {
                    Thread.Sleep(50);
                    long posted = Clock.Now;
                    float y = AppTheme.RowCenterY(3 + i % 2);
                    Platform.Post(() =>
                    {
                        wakeMs.Add(Clock.Ms(posted));
                        pendingPost = posted;
                        table?.Dispatch(new MouseMoveEvent(new Point(400, y)));
                    });
                }
                Platform.Post(() =>
                {
                    static string Summary(List<double> v)
                    {
                        v.Sort();
                        return v.Count == 0 ? "none" : $"median {v[v.Count / 2]:0.000} ms, p95 {v[(int)(v.Count * 0.95)]:0.000} ms, max {v[^1]:0.000} ms ({v.Count})";
                    }
                    Console.WriteLine($"latency  post → wake:    {Summary(wakeMs)}");
                    Console.WriteLine($"latency  post → present: {Summary(presentMs)}");
                    window.Close();
                });
            })
            { IsBackground = true };
            poster.Start();
        }

        window.Run();
        foreach (var line in smokeLog)
        {
            Console.WriteLine(line);
        }

        Console.WriteLine($"GPU: {window.Gpu.AdapterName} ({window.Gpu.Backend} via wgpu), presented to a window surface"
            + (colorMatched is { } matched ? matched ? ", tagged sRGB" : ", NOT tagged sRGB" : ""));
    }
}

/// <summary>Exponentially smoothed frame stats for the title bar.</summary>
sealed class RollingStats
{
    const double A = 0.1;
    long _windowStart = Clock.Now;
    int _windowFrames;
    public double Cpu, Layout, Paint, Encode, Fps;
    public int Frames, LastQuads, LastSprites, LastDraws;

    public void Reset()
    {
        Cpu = Layout = Paint = Encode = Fps = 0;
        Frames = _windowFrames = 0;
        _windowStart = Clock.Now;
    }

    public void Add(FrameStats f)
    {
        double a = Frames == 0 ? 1 : A;
        Cpu += a * (f.CpuMs - Cpu);
        Layout += a * (f.LayoutMs - Layout);
        Paint += a * (f.PaintMs - Paint);
        Encode += a * (f.GpuEncodeMs - Encode);
        LastQuads = f.Quads;
        LastSprites = f.Sprites;
        LastDraws = f.DrawCalls;
        Frames++;
        _windowFrames++;
        double ms = Clock.Ms(_windowStart);
        if (ms >= 500)
        {
            Fps = _windowFrames * 1000 / ms;
            _windowFrames = 0;
            _windowStart = Clock.Now;
        }
    }
}
