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
        Row("no loading, one decoded image", _ => Image(blank), static () => 1);
        Row("LoadAsync each", i => Loading(ct => ImageData.LoadAsync(files[i % 10], ct)), static () => 100);
        Row("UI.Image(path) each", i => Image(files[i % 10]), static () => 100);
        Row("headless Avatar each", i => new Avatar().Image(Div().Size(16), () => files[i % 10]), static () => 100);
        SharedImages? shared = null;
        Row("consumer's shared loader", i =>
        {
            shared = i == 0 ? new SharedImages() : shared;
            return Loading(ct => shared!.Get(files[i % 10], ct));
        }, static () => 10);

        static Node Loading(Func<CancellationToken, Task<ImageData>> load)
        {
            var image = Signal<ImageData?>(null);
            var dispatcher = Dispatcher.Current;
            var stop = new CancellationTokenSource();
            OnCleanup(stop.Cancel);
            load(stop.Token).ContinueWith(t => dispatcher.Post(() => image.Value = t.Result), CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
            return Image(() => image.Value);
        }

        static void Row(string name, Func<int, Node> one, Func<int> distinct)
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
                    int want = distinct();
                    while (Pages(text).Images < want)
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
        Console.WriteLine("\nFirst frame that shows a decoded, premultiplied still image (fresh image each time; 3 warm-ups, 25 samples; real GPU, waited for)");
        Console.WriteLine($"{"image",-12} {"what",-30} {"median",8} {"p95",8} {"worst",11}  allocated in Draw");
        using var gpu = GpuContext.CreateHeadless();
        var noise = new Random(1);
        foreach (var (w, h) in new[] { (64, 64), (256, 256), (257, 257), (512, 512), (1920, 1080), (3840, 2160) })
        {
            var (whole, paint, encode, wait, next, plain, pool) = (new List<double>(), new List<double>(), new List<double>(), new List<double>(), new List<double>(), new List<double>(), new List<double>());
            long bytes = 0;
            for (int sample = -3; sample < 25; sample++)
            {
                var pixels = new byte[w * h * 4];
                noise.NextBytes(pixels.AsSpan(0, Math.Min(pixels.Length, 4096)));
                var image = ImageData.FromRgba(w, h, pixels, premultiplied: true);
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

            string name = $"{w}×{h}";
            Console.WriteLine($"{name,-12} {"whole frame",-30} {Spread(whole)}  {bytes / 25.0 / 1024,10:n0} KB");
            Console.WriteLine($"{"",-12} {"  of it: paint on the UI thread",-30} {Spread(paint)}");
            Console.WriteLine($"{"",-12} {"  of it: upload and encode",-30} {Spread(encode)}");
            Console.WriteLine($"{"",-12} {"  of it: waiting for the GPU",-30} {Spread(wait)}");
            Console.WriteLine($"{"",-12} {"next repaint",-30} {Spread(next)}");
            Console.WriteLine($"{"",-12} {"same chain, integer 2×2 mean",-30} {Spread(plain)}  (a control, off any frame)");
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
}
