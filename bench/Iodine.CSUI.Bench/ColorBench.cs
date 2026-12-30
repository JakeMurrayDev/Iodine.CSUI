using System.Diagnostics;

using Iodine.CSUI.Examples;
using Iodine.CSUI.Rendering;

using Silk.NET.WebGPU;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Bench;

/// <summary>
/// The colour a window's surface holds: 8 bits a channel in sRGB against 16-bit float in extended sRGB. The same scenes are
/// drawn into both, in turns, sent back to back and waited for once, so the graphics card runs at the same speed for both.
/// Also what the first frame in the other format costs, and how far the two pictures are apart.
/// </summary>
static class ColorBench
{
    const TextureFormat Narrow = TextureFormat.Rgba8Unorm, Wide = TextureFormat.Rgba16float;

    public static unsafe void Run(GpuContext gpu, TextSystem text, Options o)
    {
        Cpu.UseInteractiveQos();
        var md = new System.Text.StringBuilder();
        md.AppendLine($"Colour · .NET {Environment.Version} · {gpu.AdapterName}");
        md.AppendLine();
        md.AppendLine("| scene | size | 8-bit ms | 16-bit float ms | ratio | pixels that differ | by most |");
        md.AppendLine("|---|---|---:|---:|---:|---:|---:|");
        foreach (var (name, size, scale, make) in (ReadOnlySpan<(string, Size, float, Func<HeadlessHost, (SignalWindow, IDisposable)>)>)
        [
            ("table of 1,000 rows", new Size(1728, 1080), 2, Table),
            ("gallery", new Size(1728, 1080), 2, Gallery),
            ("iPhone page", new Size(402, 874), 3, static h => Phone(h, 0, false)),
            ("iPhone page, ten frosted", new Size(402, 874), 3, static h => Phone(h, 10, false)),
            ("iPhone page, ten of glass", new Size(402, 874), 3, static h => Phone(h, 10, true)),
        ])
        {
            using var host = new HeadlessHost(gpu, text, size, scale);
            var (window, app) = make(host);
            window.Draw();
            window.Draw();
            uint w = (uint)(size.Width * scale), h = (uint)(size.Height * scale);
            using var narrow = new OffscreenTarget(gpu, w, h, Narrow);
            using var wide = new OffscreenTarget(gpu, w, h, Wide);
            using var narrowly = new SceneRenderer(gpu, Narrow, text) { ClearColor = window.Background };
            using var widely = new SceneRenderer(gpu, Wide, text) { ClearColor = window.Background };
            var (a, b) = Turns(gpu, window.Scene, (narrowly, narrow), (widely, wide));
            var (differ, most) = Apart(narrow.ReadPixels(), wide.ReadPixels());
            md.AppendLine($"| {name} | {w}×{h} | {a:0.000} | {b:0.000} | {b / a:0.00} | {differ * 100.0 / (w * h):0.00} % | {most} of 255 |");
            app.Dispose();
        }

        md.AppendLine();
        foreach (var format in (ReadOnlySpan<TextureFormat>)[Narrow, Wide])
        {
            var times = new double[5];
            var first = new double[5];
            for (int i = 0; i < times.Length; i++)
            {
                using var fresh = GpuContext.CreateHeadless();
                long t0 = Stopwatch.GetTimestamp();
                using var renderer = new SceneRenderer(fresh, format, text);
                times[i] = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
                using var target = new OffscreenTarget(fresh, 804, 1748, format);
                using var host = new HeadlessHost(gpu, text, new Size(402, 874), 2);
                var (window, app) = Phone(host, 1, true);
                window.Draw();
                t0 = Stopwatch.GetTimestamp();
                renderer.Render(window.Scene, target.Texture, target.View, wait: true);
                first[i] = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
                app.Dispose();
            }

            md.AppendLine($"- {format}: a renderer with its pipelines {string.Join(", ", times.Select(static t => t.ToString("0.0")))} ms; its first frame, with glass, {string.Join(", ", first.Select(static t => t.ToString("0.0")))} ms.");
        }

        Console.Write(md);
        Directory.CreateDirectory(o.OutDir);
        File.WriteAllText(Path.Combine(o.OutDir, "color.md"), md.ToString());
    }

    static (SignalWindow, IDisposable) Table(HeadlessHost host)
    {
        var app = new SignalsTableApp(host);
        app.Create(1000);
        return (app.Window, app);
    }

    static (SignalWindow, IDisposable) Gallery(HeadlessHost host)
    {
        var app = new SignalsGalleryApp(host);
        return (app.Window, app);
    }

    static (SignalWindow, IDisposable) Phone(HeadlessHost host, int pieces, bool glass)
    {
        var w = SignalWindow.Mount(host, () =>
        {
            var root = Div().SizeFull().Bg(Rgba.White);
            for (int i = 0; i < 18; i++)
            {
                root.Child(Div().H(48).Px(16).FlexRow().ItemsCenter().Bg(Rgba.Hsl(i * 37 % 360 / 360f, 0.6f, 0.5f)).Child(Text($"Row {i} of what scrolls behind")));
            }

            for (int i = 0; i < pieces; i++)
            {
                var piece = Div().Absolute().Left(i % 2 == 0 ? 16 : 206).Top(80 + i / 2 * 150).W(180).H(62).Rounded(31);
                root.Child(glass ? piece.Glass() : piece.BackdropBlur(20).Bg(Rgba.White.WithAlpha(0.25f)));
            }

            return root;
        });
        return (w, w);
    }

    /// <summary>The middle of 15 rounds of 60 frames in each, in ms a frame, taken in turns.</summary>
    static (double, double) Turns(GpuContext gpu, Scene scene, (SceneRenderer, OffscreenTarget) a, (SceneRenderer, OffscreenTarget) b)
    {
        var (forA, forB) = (new double[15], new double[15]);
        Round(gpu, scene, a);
        Round(gpu, scene, b);
        for (int i = 0; i < forA.Length; i++)
        {
            forA[i] = Round(gpu, scene, a);
            forB[i] = Round(gpu, scene, b);
        }

        Array.Sort(forA);
        Array.Sort(forB);
        return (forA[7], forB[7]);
    }

    static unsafe double Round(GpuContext gpu, Scene scene, (SceneRenderer Renderer, OffscreenTarget Target) into)
    {
        gpu.WaitIdle();
        long t0 = Stopwatch.GetTimestamp();
        for (int i = 0; i < 60; i++)
        {
            into.Renderer.Render(scene, into.Target.Texture, into.Target.View, wait: false);
        }

        gpu.WaitIdle();
        return Stopwatch.GetElapsedTime(t0).TotalMilliseconds / 60;
    }

    static (int Pixels, int Most) Apart(byte[] a, byte[] b)
    {
        int pixels = 0, most = 0;
        for (int i = 0; i < a.Length; i += 4)
        {
            int d = 0;
            for (int c = 0; c < 4; c++)
            {
                d = Math.Max(d, Math.Abs(a[i + c] - b[i + c]));
            }

            pixels += d > 0 ? 1 : 0;
            most = Math.Max(most, d);
        }

        return (pixels, most);
    }
}
