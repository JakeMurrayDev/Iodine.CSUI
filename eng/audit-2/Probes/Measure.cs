using System.Diagnostics;
using System.Reflection;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Iodine.CSUI;
using Iodine.CSUI.Rendering;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Harbor.Probes;

/// <summary>Timings and allocations, each with its samples' median, 95th percentile and worst.</summary>
public static class Measure
{
    public static int Run(string[] args)
    {
        Console.WriteLine($"{RuntimeInformation.FrameworkDescription}, {(RuntimeFeature.IsDynamicCodeSupported ? "JIT" : "Native AOT")}, {RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}, server GC {GCSettings.IsServerGC}");
        string only = args.Length > 0 ? args[0] : "";
        if (only is "" or "avatars") { Avatars(); }
        if (only is "" or "large") { Large(); }
        if (only is "" or "theme") { Theme(); }
        if (only is "" or "tracks") { Tracks(); }
        if (only is "" or "setters") { Setters(); }
        if (only is "" or "readback") { Readback(); }
        if (only is "" or "burst") { Burst(); }
        if (only is "" or "eviction") { Eviction(); }
        return 0;
    }

    public static string Spread(List<double> all, string unit = "ms")
    {
        all.Sort();
        return $"{all[all.Count / 2],8:0.000} {all[(int)(all.Count * 0.95)],8:0.000} {all[^1],8:0.000} {unit}";
    }

    /// <summary>Pages are not public, so this instrument reads them by reflection. It is not part of the authoring test.</summary>
    static (int Images, int Pages, long Bytes) Pages(TextSystem text)
    {
        if (!RuntimeFeature.IsDynamicCodeSupported)
        {
            return default;
        }

        object pages = typeof(TextSystem).GetProperty("Images", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(text)!;
        T Get<T>(string name) => (T)pages.GetType().GetProperty(name)!.GetValue(pages)!;
        return (Get<int>("ImageCount"), Get<int>("PageCount"), Get<long>("Bytes"));
    }

    /// <summary>How many images the window's scene draws, read by reflection as <see cref="Pages"/> is.</summary>
    static int Shown(SignalWindow window)
    {
        object scene = typeof(SignalWindow).GetProperty("Scene", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
        return (int)scene.GetType().GetProperty("ImageCount")!.GetValue(scene)!;
    }

    static void Avatars()
    {
        string dir = Kit.Folder();
        string[] files = [.. Enumerable.Range(0, 10).Select(i =>
        {
            string path = Path.Combine(dir, i + ".bmp");
            File.WriteAllBytes(path, Kit.Bmp(64, (byte)(i * 20), 90, 160));
            return path;
        })];
        Console.WriteLine("\n100 images over ten 64×64 BMP files, from mount to every image drawn (3 warm-ups, 25 samples)");
        Console.WriteLine($"{"how",-34} {"median",8} {"p95",8} {"worst",11} {"allocated",12}  images  pages");
        var blank = ImageData.FromRgba(64, 64, new byte[64 * 64 * 4], premultiplied: true);
        Row("no loading, one decoded image", _ => Image(blank));
        Row("LoadAsync each", i => Loading(ct => ImageData.LoadAsync(files[i % 10], ct)));
        Row("UI.Image(path) each", i => Image(files[i % 10]));
        Row("headless Avatar each", i => new Avatar().Image(Div().Size(16), () => files[i % 10]));
        SharedImages? shared = null;
        Row("consumer's shared loader", i =>
        {
            shared = i == 0 ? new SharedImages() : shared;
            return Loading(ct => shared!.Get(files[i % 10], ct));
        });

        static Node Loading(Func<CancellationToken, Task<ImageData>> load)
        {
            var image = Signal<ImageData?>(null);
            var dispatcher = Dispatcher.Current;
            var stop = new CancellationTokenSource();
            OnCleanup(stop.Cancel);
            load(stop.Token).ContinueWith(t => dispatcher.Post(() => image.Value = t.Result), CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
            return Image(() => image.Value);
        }

        static void Row(string name, Func<int, Node> one)
        {
            var ms = new List<double>();
            long bytes = 0;
            (int Images, int Pages, long Bytes) pages = default;
            using var gpu = GpuContext.CreateHeadless();
            for (int sample = -3; sample < 25; sample++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                using var text = TextSystem.CreateDefault();
                using var host = new HeadlessHost(gpu, text, new Size(400, 400), 1) { WaitForGpu = true };
                long start = GC.GetTotalAllocatedBytes(precise: true), clock = Stopwatch.GetTimestamp();
                using (var window = SignalWindow.Mount(host, () => Div().SizeFull().Flex().FlexWrap().Children([.. Enumerable.Range(0, 100).Select(i => Div().Size(32).FlexNone().Child(one(i).Size(32)))])))
                {
                    window.Draw();
                    while (Shown(window) < 100)
                    {
                        Dispatcher.Current.RunDue();
                        window.Draw();
                    }

                    if (sample >= 0)
                    {
                        ms.Add(Stopwatch.GetElapsedTime(clock).TotalMilliseconds);
                        bytes += GC.GetTotalAllocatedBytes(precise: true) - start;
                    }

                    pages = Pages(text);
                }
            }

            Console.WriteLine($"{name,-34} {Spread(ms)} {bytes / 25.0 / 1e6,9:0.00} MB  {pages.Images,6}  {pages.Pages,5}");
        }
    }

    static void Large()
    {
        Console.WriteLine("\nFirst frame that shows a still image, made from its pixels and decoded from a file's bytes (fresh image each time; 3 warm-ups, 25 samples; real GPU, waited for)");
        Console.WriteLine($"{"image",-14} {"what",-30} {"median",8} {"p95",8} {"worst",11}  allocated in Draw");
        using var gpu = GpuContext.CreateHeadless();
        var noise = new Random(1);
        foreach (var (w, h, decoded) in new[] { (64, 64, false), (256, 256, false), (257, 257, false), (512, 512, false), (1920, 1080, false), (3840, 2160, false), (1920, 1080, true), (3840, 2160, true) })
        {
            byte[] file = decoded ? Kit.Bmp(w, h, 40, 90, 160) : [];
            var (whole, paint, encode, wait, next, plain, pool) = (new List<double>(), new List<double>(), new List<double>(), new List<double>(), new List<double>(), new List<double>(), new List<double>());
            long bytes = 0;
            for (int sample = -3; sample < 25; sample++)
            {
                var pixels = new byte[w * h * 4];
                noise.NextBytes(pixels.AsSpan(0, Math.Min(pixels.Length, 4096)));
                var image = decoded ? ImageData.Decode(file) : ImageData.FromRgba(w, h, pixels, premultiplied: true);
                using var text = TextSystem.CreateDefault();
                using var host = new HeadlessHost(gpu, text, new Size(800, 600), 2) { WaitForGpu = true };
                var shown = Signal<ImageData?>(null);
                using var window = SignalWindow.Mount(host, () => Div().SizeFull().Child(Image(() => shown.Value).SizeFull()));
                window.Draw();
                shown.Value = image;
                GC.Collect();
                long start = GC.GetAllocatedBytesForCurrentThread(), clock = Stopwatch.GetTimestamp();
                window.Draw();
                double ms = Stopwatch.GetElapsedTime(clock).TotalMilliseconds;
                long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
                var stats = window.LastStats;
                window.InvalidatePaint();
                clock = Stopwatch.GetTimestamp();
                window.Draw();
                double again = Stopwatch.GetElapsedTime(clock).TotalMilliseconds;
                clock = Stopwatch.GetTimestamp();
                long sum = Chain(pixels, w, h);
                double integer = Stopwatch.GetElapsedTime(clock).TotalMilliseconds;
                if (sample < 0)
                {
                    GC.KeepAlive(sum);
                    continue;
                }

                whole.Add(ms);
                paint.Add(stats.PaintMs);
                encode.Add(stats.GpuEncodeMs);
                wait.Add(stats.GpuWaitMs);
                next.Add(again);
                plain.Add(integer);
                bytes += allocated;
            }

            string name = decoded ? $"{w}×{h} file" : $"{w}×{h}";
            Console.WriteLine($"{name,-14} {"whole frame",-30} {Spread(whole)}  {bytes / 25.0 / 1024,10:n0} KB");
            Console.WriteLine($"{"",-14} {"  of it: paint on the UI thread",-30} {Spread(paint)}");
            Console.WriteLine($"{"",-14} {"  of it: upload and encode",-30} {Spread(encode)}");
            Console.WriteLine($"{"",-14} {"  of it: waiting for the GPU",-30} {Spread(wait)}");
            Console.WriteLine($"{"",-14} {"next repaint",-30} {Spread(next)}");
            Console.WriteLine($"{"",-14} {"same chain, integer 2×2 mean",-30} {Spread(plain)}  (a control, off any frame)");
        }
    }

    /// <summary>The mip chain by a plain 2×2 integer mean, to see what the filter itself has to cost.</summary>
    static long Chain(byte[] src, int w, int h)
    {
        long sum = 0;
        while (w > 1 || h > 1)
        {
            int lw = Math.Max(1, w >> 1), lh = Math.Max(1, h >> 1);
            var dst = new byte[lw * lh * 4];
            for (int y = 0; y < lh; y++)
            {
                var above = src.AsSpan(Math.Min(y * 2, h - 1) * w * 4, w * 4);
                var below = src.AsSpan(Math.Min(y * 2 + 1, h - 1) * w * 4, w * 4);
                var to = dst.AsSpan(y * lw * 4, lw * 4);
                for (int x = 0; x < to.Length; x += 4)
                {
                    int left = Math.Min(x * 2, above.Length - 4), right = Math.Min(x * 2 + 4, above.Length - 4);
                    for (int c = 0; c < 4; c++)
                    {
                        to[x + c] = (byte)((above[left + c] + above[right + c] + below[left + c] + below[right + c] + 2) >> 2);
                    }
                }
            }

            sum += dst[0];
            (src, w, h) = (dst, lw, lh);
        }

        return sum;
    }

    static void Theme()
    {
        Console.WriteLine("\nOne theme change, from the write to the end of the frame (no GPU; 60 warm-ups, 200 samples)");
        Console.WriteLine($"{"tree",-52} {"median",8} {"p95",8} {"worst",11}  allocated");
        foreach (var (inside, outside) in new[] { (100, 0), (1000, 0), (100, 1000), (100, 10000) })
        {
            Iodine.CSUI.Testing.TestWindow.Run(() =>
            {
                var night = Signal(false);
                using var w = new Iodine.CSUI.Testing.TestWindow(() => Div().SizeFull().FlexCol().Children(
                    HarborUI.Provide(() => night.Value ? Tokens.DeskNight : Tokens.Desk, () => Rows(inside)),
                    HarborUI.Provide(static () => Tokens.Desk, () => Rows(outside))), new Size(400, 600));
                var ms = new List<double>();
                long bytes = 0;
                for (int i = -60; i < 200; i++)
                {
                    long start = GC.GetAllocatedBytesForCurrentThread(), clock = Stopwatch.GetTimestamp();
                    night.Value = !night.Peek();
                    w.Window.Draw();
                    double took = Stopwatch.GetElapsedTime(clock).TotalMilliseconds;
                    long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
                    if (i >= 0)
                    {
                        ms.Add(took);
                        bytes += allocated;
                    }
                }

                Console.WriteLine($"{$"{inside} rows under it, {outside} selected rows elsewhere",-52} {Spread(ms)}  {bytes / 200.0:n0} B");
                return 0;
            });
        }

        static Node Rows(int count) => Div().FlexCol().Children([.. Enumerable.Range(0, count).Select(i => Div().H(20).FlexNone().Bg(static t => t.Surface)
            .State(NodeStates.Selected, true).When(NodeStates.Selected, static s => s.Bg(static t => t.Selection)).Child(Text("Row").TextColor(static t => t.Text)))]);
    }

    static void Tracks()
    {
        Console.WriteLine("\nDragging a divider bound as a grid track, a new width every frame (no GPU)");
        Console.WriteLine($"{"how",-34} {"frames",8} {"µs a frame",11} {"B a frame",11} {"kept after",12}");
        foreach (bool tracks in new[] { false, true })
        {
            Iodine.CSUI.Testing.TestWindow.Run(() =>
            {
                var width = Signal(100f);
                using var w = new Iodine.CSUI.Testing.TestWindow(() => Div().SizeFull().Child(tracks
                    ? Div().H(200).Bind(() => width.Value, static (n, v) => n.GridCols(GridTrack.Px(v), GridTrack.Fr(1))).Children(Div().H(10), Div().H(10))
                    : Div().H(200).Flex().Children(Div().H(10).FlexNone().Bind(() => width.Value, static (n, v) => n.W(v)), Div().H(10).Flex1())), new Size(800, 300));
                float next = 100;
                void Drag(int frames)
                {
                    for (int i = 0; i < frames; i++)
                    {
                        width.Value = next += 0.015625f;
                        w.Window.Draw();
                    }
                }

                Drag(500);
                long held = GC.GetTotalMemory(forceFullCollection: true);
                foreach (int frames in new[] { 2000, 8000, 10000 })
                {
                    long start = GC.GetAllocatedBytesForCurrentThread(), clock = Stopwatch.GetTimestamp();
                    Drag(frames);
                    double us = Stopwatch.GetElapsedTime(clock).TotalMicroseconds / frames;
                    long bytes = (GC.GetAllocatedBytesForCurrentThread() - start) / frames;
                    Console.WriteLine($"{(tracks ? "GridCols(Px(width), Fr)" : "W(width) beside Flex1()"),-34} {frames,8:n0} {us,11:0.00} {bytes,11:n0} {(GC.GetTotalMemory(forceFullCollection: true) - held) / 1024,9:n0} KB");
                }

                return 0;
            });
        }
    }

    static readonly GridTracks s_one = GridTracks.Repeat(1, GridTrack.Fr(1)), s_two = GridTracks.Repeat(2, GridTrack.Fr(1));

    /// <summary>What each style setter allocates when a signal changes its value and the window draws.</summary>
    static void Setters()
    {
        Console.WriteLine("\nStyle setters in a binding, bytes a change");
        (string Name, Action<Node, bool> Set)[] all =
        [
            ("W", static (n, b) => n.W(b ? 50 : 60)), ("P", static (n, b) => n.P(b ? 5 : 6)), ("Gap", static (n, b) => n.Gap(b ? 5 : 6)),
            ("Bg", static (n, b) => n.Bg(b ? Rgba.White : Rgba.Black)), ("BorderColor", static (n, b) => n.BorderColor(b ? Rgba.White : Rgba.Black)),
            ("Border", static (n, b) => n.Border(b ? 1 : 2)), ("Rounded", static (n, b) => n.Rounded(b ? 1 : 2)), ("TextSize", static (n, b) => n.TextSize(b ? 11 : 12)), ("Opacity", static (n, b) => n.Opacity(b ? 0.5f : 0.6f)),
            ("GridCols(int)", static (n, b) => n.GridCols(b ? 1 : 2)), ("GridCols(kept tracks)", static (n, b) => n.GridCols(b ? s_one : s_two)),
        ];
        foreach (var (name, set) in all)
        {
            var on = Signal(false);
            Kit.Bare(() => Div().Child(Div().Size(60).Bind(() => on.Value, set)), w =>
            {
                void Pass(int k) { for (int i = 0; i < k; i++) { on.Value = !on.Peek(); w.Window.Draw(); } }
                Pass(2000);
                long least = long.MaxValue;
                for (int take = 0; take < 3; take++)
                {
                    long from = GC.GetAllocatedBytesForCurrentThread();
                    Pass(1000);
                    least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - from);
                }

                Console.WriteLine($"  {name,-24}{least / 1000.0,8:0.#}");
                return default;
            });
        }
    }

    /// <summary>What an engine pays today to take a drawn window into its own texture: the pixels through the CPU.</summary>
    static void Readback()
    {
        Console.WriteLine("\nDraw one changed frame, then ReadPixels (median, 95th, worst of 60; bytes a call)");
        foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (3840, 2160) })
        {
            var on = Signal(false);
            Kit.Gpu(() => Div().SizeFull().Bg(() => on.Value ? Rgba.White : Rgba.Black), (window, host) =>
            {
                List<double> draw = [], read = [];
                long bytes = 0;
                for (int i = -10; i < 60; i++)
                {
                    on.Value = !on.Peek();
                    long t = Stopwatch.GetTimestamp();
                    window.Draw();
                    double drawn = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
                    long from = GC.GetAllocatedBytesForCurrentThread();
                    t = Stopwatch.GetTimestamp();
                    host.ReadPixels();
                    double took = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
                    if (i >= 0) { draw.Add(drawn); read.Add(took); bytes = GC.GetAllocatedBytesForCurrentThread() - from; }
                }

                Console.WriteLine($"  {w}x{h}: draw {Spread(draw)}, read {Spread(read)}, {bytes:N0} B");
                return 0;
            }, w, h, 1);
        }
    }

    /// <summary>A large tree appears and goes, the thread is trimmed, and it appears again.</summary>
    static void Burst()
    {
        Console.WriteLine("\nA burst of 5,000 boxes: mount and draw, before and after a trim (ms; managed bytes; bytes the store keeps)");
        var on = Signal(false);
        Kit.Gpu(() => Div().SizeFull().Flex().FlexCol().Show(() => on.Value, static () => Div().Flex().FlexCol().Children([.. Enumerable.Range(0, 5000).Select(static i => Div().H(4).Bg(Rgba.White))])), (w, _) =>
        {
            void Step(string name, Action act)
            {
                long from = GC.GetAllocatedBytesForCurrentThread();
                long t = Stopwatch.GetTimestamp();
                act();
                w.Draw();
                Console.WriteLine($"  {name,-34}{Stopwatch.GetElapsedTime(t).TotalMilliseconds,8:0.00}{GC.GetAllocatedBytesForCurrentThread() - from,14:N0}{ReservedBytes,14:N0}");
            }

            for (int i = 0; i < 60; i++) { on.Value = !on.Peek(); w.Draw(); }
            on.Value = false;
            w.Draw();
            Step("appears, warm", () => on.Value = true);
            Step("goes", () => on.Value = false);
            Step("trimmed", TrimExcess);
            Step("appears, first after the trim", () => on.Value = true);
            Step("goes", () => on.Value = false);
            Step("appears, second after the trim", () => on.Value = true);
            return 0;
        });
    }

    /// <summary>Images shown one after another until their pages pass the budget, then the first again.</summary>
    static void Eviction()
    {
        Console.WriteLine("\n24 images of 2048 px, one shown a frame, then the first again");
        ImageData[] images = [.. Enumerable.Range(0, 24).Select(static i =>
        {
            var pixels = new byte[2048 * 2048 * 4];
            for (int k = 0; k < pixels.Length; k += 4) { pixels[k] = (byte)(i * 10); pixels[k + 1] = 100; pixels[k + 2] = 200; pixels[k + 3] = 255; }
            return ImageData.FromRgba(2048, 2048, pixels, premultiplied: true);
        })];
        var at = Signal(0);
        Kit.Gpu(() => Div().SizeFull().For(() => new[] { at.Value }, i => Image(images[i]).Size(200)), (w, host) =>
        {
            long most = 0;
            for (int i = 0; i < images.Length; i++) { at.Value = i; w.Draw(); most = Math.Max(most, Pages(host.Text).Bytes); }
            var full = Pages(host.Text);
            long t = Stopwatch.GetTimestamp();
            at.Value = 0;
            w.Draw();
            Console.WriteLine($"  most held {most / 1048576.0:0} MB, at the end {full.Bytes / 1048576.0:0} MB in {full.Pages} pages for {full.Images} images; the first drawn again in {Stopwatch.GetElapsedTime(t).TotalMilliseconds:0.0} ms, pixel {host.Pixel(100, 100)}");
            return 0;
        });
    }
}
