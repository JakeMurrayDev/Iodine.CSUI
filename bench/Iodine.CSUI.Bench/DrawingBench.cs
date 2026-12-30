using System.Numerics;

using Iodine.CSUI;
using Iodine.CSUI.Examples;
using Iodine.CSUI.Rendering;

namespace Iodine.CSUI.Bench;

/// <summary>
/// Drawing beyond boxes and text. Paths: rasterizing coverage against finding it cached. SVG: parsing.
/// Images: placing one already in a page. Frames through a window (no GPU): a hundred cards fading in place
/// against the same change painted from scratch, boxes turning, rounded clips, a scrollbar fading. With the
/// GPU: a grid of images and of SVG icons, its draw calls and GPU time. Medians of many runs; allocation is
/// managed bytes per operation. Also writes a render of the drawing gallery.
/// </summary>
static class DrawingBench
{
    const string Star = """<svg viewBox="0 0 24 24"><path fill="currentColor" d="M12 2l3.1 6.3 6.9 1-5 4.9 1.2 6.8L12 17.8 5.8 21l1.2-6.8-5-4.9 6.9-1z"/></svg>""";
    const string GradientStar = """
        <svg viewBox="0 0 24 24"><defs><radialGradient id="g" fx="0.35" fy="0.3"><stop offset="0" stop-color="#fff"/>
        <stop offset="1" stop-color="currentColor"/></radialGradient></defs>
        <path fill="url(#g)" d="M12 2l3.1 6.3 6.9 1-5 4.9 1.2 6.8L12 17.8 5.8 21l1.2-6.8-5-4.9 6.9-1z"/></svg>
        """;
    const string MaskedStar = """
        <svg viewBox="0 0 24 24"><defs><clipPath id="c"><circle cx="12" cy="12" r="9"/></clipPath>
        <linearGradient id="f" x2="0" y2="1"><stop offset="0" stop-color="#fff"/><stop offset="1" stop-color="#000"/></linearGradient>
        <mask id="m"><rect width="24" height="24" fill="url(#f)"/></mask></defs>
        <path fill="currentColor" clip-path="url(#c)" mask="url(#m)" d="M12 2l3.1 6.3 6.9 1-5 4.9 1.2 6.8L12 17.8 5.8 21l1.2-6.8-5-4.9 6.9-1z"/>
        <text x="12" y="23" font-family="sans-serif" font-size="5" text-anchor="middle" fill="currentColor">Star</text></svg>
        """;

    public static void Run(GpuContext gpu, TextSystem text, Options o)
    {
        Cpu.UseInteractiveQos();
        var rows = new List<(string Name, double Us, long Bytes, string Note)>();
        var d = Dispatcher.Current;
        var red = Rgba.Hex(0xE5484D);
        var blue = Rgba.Hex(0x4C8DFF);

        var svg = SvgDocument.Parse(Star);
        var star = svg.Shapes[0].Path;
        var scene = new Scene();
        scene.Begin(new Size(2560, 1600));
        int miss = 0;
        var raster = Micro.Time(() =>
        {
            float k = 2 + (miss++ % 4000) * 0.0005f;
            text.Paths.Paint(scene, star, Matrix3x2.CreateScale(k), red, Bounds.Infinite);
            if (scene.SpriteCount >= 64)
            {
                scene.Begin(new Size(2560, 1600));
            }
        }, 4000, warmup: 100);
        Add("rasterize a 48 px star path (cache miss)", raster);
        var strokeMiss = 0;
        var circle = new PathBuilder().AddCircle(12, 12, 9).ToPath();
        var stroke = Micro.Time(() =>
        {
            float k = 2 + (strokeMiss++ % 4000) * 0.0005f;
            text.Paths.Paint(scene, circle, Matrix3x2.CreateScale(k), red, Bounds.Infinite, stroke: new StrokeStyle(2, LineCap.Round, LineJoin.Round));
            if (scene.SpriteCount >= 64)
            {
                scene.Begin(new Size(2560, 1600));
            }
        }, 4000, warmup: 100);
        Add("stroke a 48 px circle, 4 px wide (cache miss)", stroke);
        scene.Begin(new Size(2560, 1600));
        var hit = Micro.Time(() =>
        {
            text.Paths.Paint(scene, star, Matrix3x2.CreateScale(2) * Matrix3x2.CreateTranslation(100, 100), red, Bounds.Infinite);
            if (scene.SpriteCount >= 64)
            {
                scene.Begin(new Size(2560, 1600));
            }
        }, 200_000);
        Add("draw a cached path (lookup and one sprite)", hit);
        var rebuilt = Micro.Time(() =>
        {
            text.Paths.Paint(scene, VectorPath.Parse("M12 2l3.1 6.3 6.9 1-5 4.9 1.2 6.8L12 17.8 5.8 21l1.2-6.8-5-4.9 6.9-1z"),
                Matrix3x2.CreateScale(2), red, Bounds.Infinite);
            if (scene.SpriteCount >= 64)
            {
                scene.Begin(new Size(2560, 1600));
            }
        }, 50_000);
        Add("parse the same path again and draw it (equal by content: cached)", rebuilt, "the path is new each time");
        Add("parse a one-path SVG icon", Micro.Time(() => SvgDocument.Parse(Star), 20_000));
        var gradientIcon = SvgDocument.Parse(GradientStar);
        int gm = 0;
        scene.Begin(new Size(2560, 1600));
        Add("draw a 48 px icon with a radial gradient (cache miss)", Micro.Time(() =>
        {
            float k = 48 + (gm++ % 4000) * 0.01f;
            gradientIcon.Paint(scene, text.Paths, new Bounds(0, 0, k, k), 1, red, Bounds.Infinite);
            if (scene.SpriteCount >= 64)
            {
                scene.Begin(new Size(2560, 1600));
            }
        }, 4000, warmup: 100));
        var maskedIcon = SvgDocument.Parse(MaskedStar);
        maskedIcon.LayOutText(text);
        var starOnly = SvgDocument.Parse(Star);
        foreach (bool masked in (ReadOnlySpan<bool>)[false, true])
        {
            int mm = 0;
            scene.Begin(new Size(2560, 1600));
            Add(masked ? "draw a 48 px icon clipped by a circle and masked by a gradient (cache miss)" : "draw a 48 px icon (cache miss)", Micro.Time(() =>
            {
                float k = 48 + (mm++ % 4000) * 0.01f;
                (masked ? maskedIcon : starOnly).Paint(scene, text.Paths, new Bounds(0, 0, k, k), 1, red, Bounds.Infinite);
                if (scene.SpriteCount >= 64)
                {
                    scene.Begin(new Size(2560, 1600));
                }
            }, 4000, warmup: 100), masked ? "with its label: three shapes" : "");
        }
        Add("parse an SVG icon with a label and lay out its text", Micro.Time(() => SvgDocument.Parse(MaskedStar).LayOutText(text), 4000, warmup: 100));

        var image = ImageData.FromRgba(64, 64, new byte[64 * 64 * 4], premultiplied: true);
        text.Images.Place(image);
        Add("place an image already in a page", Micro.Time(() => text.Images.Place(image), 500_000));
        var png = File.ReadAllBytes(WritePng(Path.Combine(o.OutDir, "bench-256.png"), 256));
        Add("decode a 256 px PNG", Micro.Time(() => ImageData.Decode(png), 400, warmup: 20));
        static byte[] Chunk(string type, ReadOnlySpan<byte> data)
        {
            var c = new byte[12 + data.Length];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(c, data.Length);
            System.Text.Encoding.ASCII.GetBytes(type).CopyTo(c, 4);
            data.CopyTo(c.AsSpan(8));
            return c;
        }
        static byte[] U32s(params uint[] v)
        {
            var b = new byte[v.Length * 4];
            for (int i = 0; i < v.Length; i++)
            {
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(i * 4), v[i]);
            }

            return b;
        }
        var p3Chunks = Chunk("cHRM", U32s(31270, 32900, 68000, 32000, 26500, 69000, 15000, 6000));
        byte[] p3Png = [.. png.AsSpan(0, 33), .. p3Chunks, .. png.AsSpan(33)];
        Add("decode a 256 px PNG in Display P3 (converted to sRGB)", Micro.Time(() => ImageData.Decode(p3Png), 400, warmup: 20));
        var p3 = ColorProfile.Of(p3Png)!;
        var megapixel = new byte[1024 * 1024 * 4];
        new Random(3).NextBytes(megapixel);
        Add("convert 1 MP from Display P3 to sRGB, a pixel at a time", Micro.Time(() => p3.ToSrgbScalar(megapixel), 40, warmup: 5));
        Add("convert 1 MP from Display P3 to sRGB, four pixels at a time", Micro.Time(() => p3.ToSrgbVector(megapixel), 40, warmup: 5));

        d.UseManualTime();
        long frame = Dispatcher.Ticks(TimeSpan.FromSeconds(1 / 60.0));
        var host = new Micro.CpuHost(text);
        const int Cards = 100;
        var opacity = new Signal<float>[Cards];
        Node fadeRoot = default;
        var fade = SignalWindow.Mount(host, () =>
        {
            fadeRoot = UI.Div().SizeFull().Flex().P(10).Gap(4);
            for (int i = 0; i < Cards; i++)
            {
                var s = opacity[i] = new Signal<float>(1);
                fadeRoot.Child(UI.Div().W(110).H(70).FlexCol().P(6).Gap(2).Bg(red).Rounded(8).Opacity(() => s.Value)
                    .Child(UI.Div().H(12).Bg(blue).Rounded(3))
                    .Child(UI.Text("Card title"))
                    .Child(UI.Div().TextSm().Child(UI.Text("Two lines of detail"))));
            }
            return fadeRoot;
        });
        fade.Draw();
        int step = 0;
        Add($"frame: 1 of {Cards} cards fades (its layer rewritten)", Micro.Time(() =>
        {
            opacity[37].Value = 0.3f + (step++ % 7) * 0.1f;
            fade.Draw();
        }, 20_000));
        Add($"frame: all {Cards} cards fade together", Micro.Time(() =>
        {
            float v = 0.3f + (step++ % 7) * 0.1f;
            foreach (var s in opacity)
            {
                s.Value = v;
            }

            fade.Draw();
        }, 4000));
        Add($"frame: the same window painted from scratch (a fade without layers)", Micro.Time(() =>
        {
            fadeRoot.InvalidatePaint();
            fade.Draw();
        }, 4000));
        fade.Dispose();

        var angle = new Signal<float>(0);
        var spin = SignalWindow.Mount(host, () =>
        {
            var root = UI.Div().SizeFull().Flex().P(20).Gap(20);
            for (int i = 0; i < 20; i++)
            {
                root.Child(UI.Div().W(60).H(60).Bg(blue).Rounded(8).Transform(() => Transform.Rotate(angle.Value))
                    .Child(UI.Text("Turn")));
            }

            return root;
        });
        spin.Draw();
        Add("frame: 20 boxes turn (their layers moved in place)", Micro.Time(() =>
        {
            angle.Value += 3;
            spin.Draw();
        }, 4000));
        spin.Dispose();

        var cardAngle = new Signal<float>(0);
        Node cardRoot = default;
        var turning = SignalWindow.Mount(host, () =>
        {
            var card = UI.Div().W(320).P(12).Gap(4).Bg(blue).Rounded(12).OverflowHidden()
                .Transform(() => Transform.Rotate(cardAngle.Value));
            for (int i = 0; i < 24; i++)
            {
                card.Child(UI.Div().Flex().Gap(6).Children(
                    UI.Div().W(16).H(16).Rounded(8).Bg(red), UI.Text("Row " + i), UI.Div().FlexGrow(), UI.Text("12:0" + i % 10)));
            }

            return cardRoot = UI.Div().SizeFull().P(40).Child(card);
        });
        turning.Draw();
        cardAngle.Value = 1;
        turning.Draw();
        Add("frame: a card of 100 nodes turns (its layer moved in place)", Micro.Time(() =>
        {
            cardAngle.Value += 3;
            turning.Draw();
        }, 4000));
        Add("frame: the same card painted afresh each turn", Micro.Time(() =>
        {
            cardAngle.Value += 3;
            cardRoot.InvalidatePaint();
            turning.Draw();
        }, 4000));
        turning.Dispose();

        {
            Node root = default;
            var icons = SignalWindow.Mount(host, () =>
            {
                root = UI.Div().SizeFull().Flex().FlexWrap().P(10).Gap(6);
                for (int i = 0; i < 100; i++)
                {
                    root.Child(UI.Svg(gradientIcon).W(24).H(24).TextColor(i % 2 == 0 ? red : blue));
                }

                return root;
            });
            icons.Draw();
            Add("frame: 100 icons with a radial gradient painted", Micro.Time(() =>
            {
                root.InvalidatePaint();
                icons.Draw();
            }, 4000));
            icons.Dispose();
        }
        {
            Node root = default;
            var icons = SignalWindow.Mount(host, () =>
            {
                root = UI.Div().SizeFull().Flex().FlexWrap().P(10).Gap(6);
                for (int i = 0; i < 100; i++)
                {
                    root.Child(UI.Svg(maskedIcon).W(24).H(24).TextColor(i % 2 == 0 ? red : blue));
                }

                return root;
            });
            icons.Draw();
            Add("frame: 100 icons clipped, masked and labelled painted", Micro.Time(() =>
            {
                root.InvalidatePaint();
                icons.Draw();
            }, 4000));
            icons.Dispose();
        }

        foreach (bool rounded in (ReadOnlySpan<bool>)[false, true])
        {
            Node root = default;
            var clipped = SignalWindow.Mount(host, () =>
            {
                root = UI.Div().SizeFull().Flex().P(10).Gap(4);
                for (int i = 0; i < Cards; i++)
                {
                    var card = UI.Div().W(48).H(48).OverflowHidden().Bg(red).Child(UI.Div().W(60).H(60).Bg(blue));
                    if (rounded)
                    {
                        card.Rounded(12);
                    }

                    root.Child(card);
                }
                return root;
            });
            clipped.Draw();
            Add($"frame: {Cards} clipping cards painted, {(rounded ? "rounded (a clip layer each)" : "square (a mask only)")}", Micro.Time(() =>
            {
                root.InvalidatePaint();
                clipped.Draw();
            }, 4000));
            clipped.Dispose();
        }

        Node list = default;
        var scroller = SignalWindow.Mount(host, () =>
        {
            list = UI.Div().W(400).H(600).OverflowYScroll();
            for (int i = 0; i < 200; i++)
            {
                list.Child(UI.Div().H(30).FlexNone().Bg(i % 2 == 0 ? red : blue).Child(UI.Text("row")));
            }

            return UI.Div().SizeFull().Child(list);
        });
        scroller.Draw();
        scroller.Dispatch(new ScrollWheelEvent(new Point(100, 100), new Point(0, -30), Precise: true));
        scroller.Draw();
        Add("frame: a list scrolls 30 px (precise: a repaint)", Micro.Time(() =>
        {
            scroller.Dispatch(new ScrollWheelEvent(new Point(100, 100), new Point(0, step++ % 2 == 0 ? -30 : 30), Precise: true));
            scroller.Draw();
        }, 4000));
        scroller.ScrollbarLinger = TimeSpan.Zero;
        Add("frame: its scrollbar fades (a restyle)", Micro.Time(() =>
        {
            scroller.Dispatch(new ScrollWheelEvent(new Point(100, 100), new Point(0, step++ % 2 == 0 ? -30 : 30), Precise: true));
            scroller.Draw();
            for (int i = 0; i < 4; i++) { d.UseManualTime(d.Now + frame); scroller.Draw(); }
        }, 2000), "per 1 repaint + 4 fade frames");
        scroller.Dispose();
        d.UseRealTime();

        using (var gpuHost = new HeadlessHost(gpu, text, o.Viewport, o.Scale))
        {
            var avatars = new ImageData[10];
            for (int i = 0; i < avatars.Length; i++)
            {
                avatars[i] = Swatch(64, i);
            }

            var icon = SvgDocument.Parse(Star);
            foreach (var what in (ReadOnlySpan<string>)["avatars", "icons", "gradients"])
            {
                Node root = default;
                var w = SignalWindow.Mount(gpuHost, () =>
                {
                    root = UI.Div().SizeFull().Flex().P(10).Gap(6);
                    for (int i = 0; i < 100; i++)
                    {
                        root.Child(what == "avatars"
                            ? UI.Image(avatars[i % avatars.Length], ImageFit.Cover).W(40).H(40).RoundedFull()
                            : UI.Svg(what == "icons" ? icon : gradientIcon).W(24).H(24).TextColor(i % 2 == 0 ? red : blue));
                    }

                    return root;
                });
                w.Draw();
                var stats = w.LastStats;
                var t = Micro.Time(() => { root.InvalidatePaint(); w.Draw(); }, 400, warmup: 40);
                Add(what switch
                {
                    "avatars" => "GPU frame: 100 round avatars (10 images), repainted",
                    "icons" => "GPU frame: 100 SVG icons, repainted",
                    _ => "GPU frame: 100 SVG icons with a radial gradient, repainted",
                }, t, $"{w.LastStats.DrawCalls} draw calls, GPU {w.LastStats.GpuWaitMs:0.00} ms");
                w.Dispose();
            }

            var gifBytes = Gif(128, 128, 12, 4);
            Add("decode a 128 px animated GIF (12 frames)", Micro.Time(() => ImageData.Decode(gifBytes), 100, warmup: 10));
            var small = new ImageData[5];
            for (int i = 0; i < small.Length; i++)
            {
                small[i] = ImageData.Decode(Gif(128, 128, 12, 4, seed: i));
            }

            var large = ImageData.Decode(Gif(480, 270, 30, 4));
            foreach (var (label, images, count, side) in (ReadOnlySpan<(string, ImageData[], int, int)>)[("20 GIFs of 128 px", small, 20, 128), ("a 480×270 GIF", [large], 1, 0)])
            {
                foreach (bool kept in (ReadOnlySpan<bool>)[true, false])
                {
                    var gifText = TextSystem.CreateDefault();
                    if (!kept)
                    {
                        gifText.Images.ResidentAnimationBytes = 0;
                    }

                    using var gifHost = new HeadlessHost(gpu, gifText, o.Viewport, o.Scale);
                    d.UseManualTime(d.Now);
                    var w = SignalWindow.Mount(gifHost, () =>
                    {
                        var root = UI.Div().SizeFull().Flex().FlexWrap().P(10).Gap(6);
                        for (int i = 0; i < count; i++)
                        {
                            root.Child(side > 0 ? UI.Image(images[i % images.Length]).W(side / 2).H(side / 2) : UI.Image(images[0]).W(480));
                        }

                        return root;
                    });
                    w.Draw();
                    long gifStep = System.Diagnostics.Stopwatch.Frequency / 1000 * 40;
                    var t = Micro.Time(() => { d.UseManualTime(d.Now + gifStep); w.Draw(); }, 400, warmup: 40);
                    Add($"GPU frame: {label} step a frame, {(kept ? "every frame kept as a layer" : "each frame uploaded")}", t,
                        $"{w.LastStats.UploadedBytes / 1024} KB of prims, GPU {w.LastStats.GpuWaitMs:0.00} ms");
                    w.Dispose();
                    d.UseRealTime();
                }
            }

            foreach (var order in (ReadOnlySpan<SubpixelOrder>)[SubpixelOrder.None, SubpixelOrder.Rgb])
            {
                var pageText = new TextSystem(subpixel: order);
                using var pageHost = new HeadlessHost(gpu, pageText, new Size(1280, 800), 1f);
                Node root = default;
                var w = SignalWindow.Mount(pageHost, () =>
                {
                    root = UI.Div().SizeFull().Bg(Rgba.White).P(12).Gap(2).TextColor(Rgba.Black).TextSize(13);
                    for (int i = 0; i < 44; i++)
                    {
                        root.Child(UI.Text($"{i:00} The quick brown fox jumps over the lazy dog, and the dog sleeps on through it all; 0123456789 {i}"));
                    }

                    return root;
                });
                w.Draw();
                var t = Micro.Time(() => { root.InvalidatePaint(); w.Draw(); }, 400, warmup: 40);
                Add($"GPU frame: a page of 13 px text at 1x, repainted, {(order == SubpixelOrder.None ? "grey" : "subpixel (3 passes)")}", t,
                    $"{w.LastStats.Sprites} glyphs, {w.LastStats.DrawCalls} draw calls, GPU {w.LastStats.GpuWaitMs:0.00} ms");
                w.Dispose();
            }

            foreach (int panels in (ReadOnlySpan<int>)[0, 1, 5])
            {
                Node root = default;
                var w = SignalWindow.Mount(gpuHost, () =>
                {
                    root = UI.Div().SizeFull().Flex().FlexWrap().P(10).Gap(6);
                    for (int i = 0; i < 300; i++)
                    {
                        root.Child(UI.Div().W(60).H(40).Rounded(6).Bg(Rgba.Hsl(i * 37 % 360, 0.6f, 0.5f)));
                    }

                    for (int i = 0; i < panels; i++)
                    {
                        root.Child(UI.Div().Absolute().Left(40 + i * 230).Top(80 + i * 90).W(360).H(220).Rounded(16)
                            .BackdropBlur(20).Bg(Rgba.White.WithAlpha(0.25f)).P(16).Child(UI.Text("Frosted")));
                    }

                    return root;
                });
                w.Draw();
                var t = Micro.Time(() => { root.InvalidatePaint(); w.Draw(); }, 400, warmup: 40);
                Add(panels == 0
                    ? "GPU frame: 300 cards, repainted, no backdrop blur"
                    : $"GPU frame: the same under {panels} frosted panel{(panels > 1 ? "s" : "")} (blur 20 px)", t,
                    $"{w.LastStats.DrawCalls} draw calls, GPU {w.LastStats.GpuWaitMs:0.00} ms, {GpuThroughput(gpu, gpuHost, root, w):0.000} ms a frame back to back");
                w.Dispose();
            }

            Glass(gpu, text, Add);

            using var gallery = new SignalsGalleryApp(gpuHost);
            gallery.Draw();
            Directory.CreateDirectory(o.OutDir);
            var shot = Path.Combine(o.OutDir, "gallery.png");
            gpuHost.SavePng(shot);
            Console.WriteLine($"Wrote {shot}");
        }

        var md = new System.Text.StringBuilder();
        md.AppendLine($"Drawing · .NET {Environment.Version}");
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
        File.WriteAllText(Path.Combine(o.OutDir, "drawing.md"), md.ToString());
        Console.WriteLine($"Wrote {Path.Combine(o.OutDir, "drawing.md")}");

        void Add(string name, (double Us, long Bytes) t, string note = "") => rows.Add((name, t.Us, t.Bytes, note));
    }

    /// <summary>
    /// An animated GIF of <paramref name="frames"/> frames, each a diagonal band of colour moved along, shown 40 ms
    /// each and looping. Its codes stay 9 bits wide (a clear code every 200 pixels): large, but quick to write.
    /// </summary>
    static byte[] Gif(int w, int h, int frames, int delayCs, int seed = 0)
    {
        var g = new List<byte>();
        g.AddRange("GIF89a"u8.ToArray());
        g.AddRange([(byte)w, (byte)(w >> 8), (byte)h, (byte)(h >> 8), 0xF7, 0, 0]);
        for (int i = 0; i < 256; i++) { var c = Rgba.Hsl(i / 256f, 0.6f, 0.5f); g.AddRange([(byte)(c.R * 255), (byte)(c.G * 255), (byte)(c.B * 255)]); }
        g.AddRange([0x21, 0xFF, 11, .. "NETSCAPE2.0"u8.ToArray(), 3, 1, 0, 0, 0]);
        var data = new List<byte>();
        for (int f = 0; f < frames; f++)
        {
            g.AddRange([0x21, 0xF9, 4, 1 << 2, (byte)delayCs, 0, 0, 0]);
            g.AddRange([0x2C, 0, 0, 0, 0, (byte)w, (byte)(w >> 8), (byte)h, (byte)(h >> 8), 0, 8]);
            data.Clear();
            int acc = 0, bits = 0, n = 0;
            void Code(int c)
            {
                acc |= c << bits;
                for (bits += 9; bits >= 8; bits -= 8) { data.Add((byte)acc); acc >>= 8; }
            }
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (n++ % 200 == 0)
                    {
                        Code(256);
                    }

                    Code(((x + y) / 8 + f * 7 + seed * 40) & 0xFF);
                }
            }

            Code(257);
            if (bits > 0)
            {
                data.Add((byte)acc);
            }

            for (int i = 0; i < data.Count; i += 255)
            {
                int len = Math.Min(255, data.Count - i);
                g.Add((byte)len);
                g.AddRange(data.GetRange(i, len));
            }
            g.Add(0);
        }
        g.Add(0x3B);
        return g.ToArray();
    }

    /// <summary>
    /// What a repainted frame takes on the GPU when frames are sent back to back and waited for once, in ms: the time
    /// a waited frame reports includes the GPU waking, which can be more than the work.
    /// </summary>
    /// <summary>Bars and buttons of an iPhone's screen, frosted and of glass, over a page of rows.</summary>
    static void Glass(GpuContext gpu, TextSystem text, Action<string, (double Us, long Bytes), string> add)
    {
        using var phone = new HeadlessHost(gpu, text, new Size(402, 874), 3);
        foreach (var (name, pieces, glass, group) in (ReadOnlySpan<(string, int, bool, bool)>)
        [
            ("nothing over it", 0, false, false),
            ("one frosted bar", 1, false, false), ("one bar of glass", 1, true, false),
            ("ten frosted pieces", 10, false, false), ("ten pieces of glass", 10, true, false), ("ten in one group", 10, true, true),
        ])
        {
            Node root = default;
            var w = SignalWindow.Mount(phone, () =>
            {
                root = UI.Div().SizeFull().Bg(Rgba.White);
                for (int i = 0; i < 18; i++)
                {
                    root.Child(UI.Div().H(48).Px(16).FlexRow().ItemsCenter().Bg(Rgba.Hsl(i * 37 % 360 / 360f, 0.6f, 0.5f)).Child(UI.Text($"Row {i} of what scrolls behind")));
                }

                var over = UI.Div().Absolute().Left(0).Top(0).SizeFull();
                for (int i = 0; i < pieces; i++)
                {
                    var piece = pieces == 1
                        ? UI.Div().Absolute().Left(16).Top(790).W(370).H(62).Rounded(31)
                        : UI.Div().Absolute().Left(i % 2 == 0 ? 16 : 206).Top(80 + i / 2 * 150).W(180).H(62).Rounded(31);
                    over.Child(glass ? piece.Glass() : piece.BackdropBlur(20).Bg(Rgba.White.WithAlpha(0.25f)));
                }

                return root.Child(group ? over.GlassGroup(20) : over);
            });
            w.Draw();
            var t = Micro.Time(() => { root.InvalidatePaint(); w.Draw(); }, 400, warmup: 40);
            add($"GPU frame: a page at an iPhone's size, {name}", t,
                $"{w.LastStats.DrawCalls} draw calls, {GpuThroughput(gpu, phone, root, w):0.000} ms a frame back to back");
            w.Dispose();
        }
    }

    static double GpuThroughput(GpuContext gpu, HeadlessHost host, Node root, SignalWindow w)
    {
        host.WaitForGpu = false;
        var best = double.MaxValue;
        for (int round = 0; round < 5; round++)
        {
            gpu.WaitIdle();
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = 0; i < 100; i++)
            {
                root.InvalidatePaint();
                w.Draw();
            }

            gpu.WaitIdle();
            best = Math.Min(best, System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds / 100);
        }

        host.WaitForGpu = true;
        return best;
    }

    static ImageData Swatch(int n, int seed)
    {
        var px = new byte[n * n * 4];
        var c = Rgba.Hsl(seed / 10f, 0.6f, 0.5f);
        for (int i = 0; i < px.Length; i += 4)
        {
            float f = (i / 4 % n) / (float)n;
            px[i] = (byte)(c.R * 255 * (0.6f + 0.4f * f));
            px[i + 1] = (byte)(c.G * 255);
            px[i + 2] = (byte)(c.B * 255);
            px[i + 3] = 255;
        }
        return ImageData.FromRgba(n, n, px, premultiplied: true);
    }

    static string WritePng(string path, int n)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var px = new byte[n * n * 4];
        for (int i = 0; i < px.Length; i += 4) { px[i] = (byte)(i % 251); px[i + 1] = (byte)(i / 7 % 253); px[i + 2] = 90; px[i + 3] = 255; }
        Png.Write(path, n, n, px);
        return path;
    }
}
