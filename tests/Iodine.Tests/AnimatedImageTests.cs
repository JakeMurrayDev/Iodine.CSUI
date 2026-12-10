using System.Diagnostics;
using System.Runtime.ExceptionServices;
using Iodine.Signals;
using static Iodine.Signals.UI;

namespace Iodine.Tests;

/// <summary>Animated GIFs: decoded frame by frame, kept on the GPU or streamed to it, played by the windows that draw them.</summary>
public class AnimatedImageTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    const byte Black = 0, Red = 1, Green = 2, Blue = 3;

    /// <summary>A 4×4 GIF: red for 200 ms, a blue square drawn over it for 50 ms, then green (no delay given: 100 ms).</summary>
    static byte[] ThreeFrames(int? loops = 3) => Gif(4, 4, loops,
        new GifFrame(0, 0, 4, 4, Fill(16, Red), DelayCs: 20),
        new GifFrame(1, 1, 2, 2, Fill(4, Blue), DelayCs: 5),
        new GifFrame(0, 0, 4, 4, Fill(16, Green), DelayCs: 0));

    [Fact]
    public void An_animated_gif_decodes_every_frame_as_it_shows_with_its_delays_and_plays()
    {
        var image = ImageData.Decode(ThreeFrames());
        var a = image.Animation!;
        Assert.Equal(3, a.FrameCount);
        Assert.Same(image, a.Frame(0));
        Assert.Equal((255, 0, 0), Rgb(a.Frame(0), 0, 0));
        // The second frame is the first with its square drawn over (disposal: leave in place).
        Assert.Equal((255, 0, 0), Rgb(a.Frame(1), 0, 0));
        Assert.Equal((0, 0, 255), Rgb(a.Frame(1), 1, 1));
        Assert.Equal((0, 255, 0), Rgb(a.Frame(2), 3, 3));
        Assert.Equal([200, 50, 100], Enumerable.Range(0, 3).Select(i => (int)a.Delay(i).TotalMilliseconds));
        Assert.Equal(TimeSpan.FromMilliseconds(350), a.Duration);
        Assert.Equal(4, a.Iterations);   // looped 3 times: played 4

        Assert.Equal(0, a.FrameAt(TimeSpan.FromMilliseconds(199)));
        Assert.Equal(1, a.FrameAt(TimeSpan.FromMilliseconds(200)));
        Assert.Equal(2, a.FrameAt(TimeSpan.FromMilliseconds(250)));
        Assert.Equal(0, a.FrameAt(TimeSpan.FromMilliseconds(350)));
        Assert.Equal(1, a.FrameAt(TimeSpan.FromMilliseconds(3 * 350 + 220)));
        Assert.Equal(2, a.FrameAt(TimeSpan.FromMilliseconds(4 * 350 + 10)));   // played out: stays on its last frame

        Assert.Equal(0, ImageData.Decode(ThreeFrames(loops: 0)).Animation!.Iterations);       // loops for ever
        Assert.Equal(1, ImageData.Decode(ThreeFrames(loops: null)).Animation!.Iterations);    // no loop block: once
        // One image: a still.
        var still = ImageData.Decode(Gif(4, 4, 0, new GifFrame(0, 0, 4, 4, Fill(16, Red), 10)));
        Assert.Null(still.Animation);
        Assert.Equal((255, 0, 0), Rgb(still, 2, 2));
    }

    [Fact]
    public void A_frame_shows_until_the_next_is_due_and_a_played_out_animation_is_never_due()
    {
        var a = ImageData.Decode(ThreeFrames(loops: null)).Animation!;
        Assert.Equal(0, a.FrameAt(0, out long next));
        Assert.Equal(200, next);
        Assert.Equal(1, a.FrameAt(200, out next));
        Assert.Equal(250, next);
        Assert.Equal(2, a.FrameAt(260, out next));
        Assert.Equal(long.MaxValue, next);   // the last frame of its only play
        Assert.Equal(2, a.FrameAt(5000, out next));
        Assert.Equal(long.MaxValue, next);
        var forever = ImageData.Decode(ThreeFrames(loops: 0)).Animation!;
        Assert.Equal(2, forever.FrameAt(260, out next));
        Assert.Equal(350, next);
    }

    [Fact]
    public void Its_frames_are_kept_as_layers_when_they_fit_else_each_is_uploaded_as_it_shows()
    {
        var image = ImageData.Decode(ThreeFrames(loops: 0));
        long ms = Stopwatch.Frequency / 1000, t0 = 1000 * ms;

        var resident = new ImagePages();
        var slot = resident.Place(image);
        var page = resident.PageAt(0);
        Assert.True(resident.IsAnimated(slot.Page));
        Assert.Equal(1, resident.AnimationCount);
        Assert.Equal(3, page.Layers);
        Assert.Equal([0, 1, 2], page.Uploads.Select(u => u.Layer));
        Assert.Equal(t0 + 200 * ms, resident.Animate(slot.Page, t0));       // its clock starts now
        Assert.Equal(0, page.Layer);
        Assert.Equal(t0 + 250 * ms, resident.Animate(slot.Page, t0 + 210 * ms));
        Assert.Equal(1, page.Layer);
        Assert.Equal(3, page.Uploads.Count);                                 // nothing more to upload
        resident.Release(image);
        Assert.Equal(0, resident.AnimationCount);
        Assert.Equal(long.MaxValue, resident.Animate(slot.Page, t0));

        var streamed = new ImagePages { ResidentAnimationBytes = 0 };
        slot = streamed.Place(image);
        page = streamed.PageAt(0);
        Assert.Equal(1, page.Layers);
        Assert.Single(page.Uploads);
        streamed.Animate(slot.Page, t0);
        int generation = page.Generation;
        streamed.Animate(slot.Page, t0 + 100 * ms);                          // the same frame: nothing to do
        Assert.Equal(generation, page.Generation);
        streamed.Animate(slot.Page, t0 + 260 * ms);
        Assert.Equal(generation + 1, page.Generation);                      // renderers upload it afresh
        Assert.Same(image.Animation!.Frame(2)._pixels, page.Uploads[0].Pixels);
        Assert.Equal(0, page.Layer);

        // Too many frames to keep as layers: streamed, whatever the budget.
        var many = ImageData.Decode(Gif(2, 2, 0, Enumerable.Range(0, ImagePages.MaxLayers + 1)
            .Select(i => new GifFrame(0, 0, 2, 2, Fill(4, (byte)(i % 4)), 2)).ToArray()));
        var pages = new ImagePages();
        pages.Place(many);
        Assert.Equal(1, pages.PageAt(0).Layers);
    }

    [Fact]
    public void A_window_plays_an_animated_image_in_place_and_not_one_culled_away() => Run(d =>
    {
        var text = TextSystem.CreateDefault();
        var gif = ImageData.Decode(ThreeFrames(loops: 0));
        var host = new WindowHostTests.RecordingHost(text);
        var w = SignalWindow.Mount(host, () => Div().SizeFull().Child(Image(gif).W(40).H(40)));
        w.Draw();
        int version = w.Scene.Version;
        var page = text.Images.PageAt(0);
        Assert.Equal(0, page.Layer);
        Assert.False(w.IsDirty);

        d.UseManualTime(d.Now + Stopwatch.Frequency / 1000 * 199);
        Assert.False(w.IsDirty);
        d.UseManualTime(d.Now + Stopwatch.Frequency / 1000 * 2);
        Assert.True(w.IsDirty);                     // the next frame is due
        Assert.True(w.Draw());
        Assert.Equal(1, page.Layer);
        Assert.Equal(version, w.Scene.Version);     // presented again, not painted again
        Assert.False(w.IsDirty);
        w.Dispose();

        // Out of the window: not in the scene, so never due.
        var hidden = new WindowHostTests.RecordingHost(text);
        var culled = SignalWindow.Mount(hidden, () => Div().SizeFull().Child(Image(gif).W(40).H(40).Absolute().Top(5000)));
        culled.Draw();
        d.UseManualTime(d.Now + Stopwatch.Frequency);
        Assert.False(culled.IsDirty);
        culled.Dispose();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_frame_due_is_the_frame_drawn_kept_or_streamed(bool resident)
    {
        if (gpu.Gpu == null) Assert.Skip($"No GPU adapter: {gpu.Error}");
        var gif = ImageData.Decode(ThreeFrames(loops: 0));
        Run(d =>
        {
            var text = TextSystem.CreateDefault();
            if (!resident) text.Images.ResidentAnimationBytes = 0;
            using var host = new HeadlessHost(gpu.Gpu, text, new Size(40, 40), 1f);
            using var w = SignalWindow.Mount(host, () => Div().SizeFull().Child(Image(gif, ImageFit.Fill).W(40).H(40)));
            w.Draw();
            Near((255, 0, 0), Pixel(host, 5, 5));
            d.UseManualTime(d.Now + Stopwatch.Frequency / 1000 * 210);
            w.Draw();
            Near((255, 0, 0), Pixel(host, 5, 5));
            Near((0, 0, 255), Pixel(host, 20, 20));
            d.UseManualTime(d.Now + Stopwatch.Frequency / 1000 * 50);
            w.Draw();
            Near((0, 255, 0), Pixel(host, 5, 5));
            d.UseManualTime(d.Now + Stopwatch.Frequency / 1000 * 100);   // round again
            w.Draw();
            Near((255, 0, 0), Pixel(host, 20, 20));
        });
    }

    // ---------------------------------------------------------------- helpers

    static (int, int, int) Pixel(HeadlessHost host, int x, int y)
    {
        var px = host.ReadPixels();
        int i = (y * 40 + x) * 4;   // the hosts here are 40 px wide
        return (px[i], px[i + 1], px[i + 2]);
    }

    static void Near((int, int, int) expected, (int, int, int) actual) =>
        Assert.True(Math.Abs(expected.Item1 - actual.Item1) <= 3 && Math.Abs(expected.Item2 - actual.Item2) <= 3
            && Math.Abs(expected.Item3 - actual.Item3) <= 3, $"expected {expected}, got {actual}");

    static (int, int, int) Rgb(ImageData image, int x, int y)
    {
        var p = image.Pixels.Span;
        int i = (y * image.Width + x) * 4;
        return (p[i], p[i + 1], p[i + 2]);
    }

    static void Run(Action<Dispatcher> body)
    {
        ExceptionDispatchInfo? error = null;
        var t = new Thread(() =>
        {
            try
            {
                var d = Dispatcher.Current;
                d.UseManualTime();
                body(d);
            }
            catch (Exception e) { error = ExceptionDispatchInfo.Capture(e); }
        }, 16 << 20);
        t.Start();
        t.Join();
        error?.Throw();
    }

    static byte[] Fill(int n, byte index) => Enumerable.Repeat(index, n).ToArray();

    internal readonly record struct GifFrame(int X, int Y, int W, int H, byte[] Indices, int DelayCs);

    /// <summary>
    /// A GIF89a: a 256-colour table (black, red, green, blue, then black), a NETSCAPE2.0 loop count if given, and each
    /// frame with its delay and "leave in place" disposal. Codes stay 9 bits wide: a clear code every 200 pixels
    /// keeps the decoder's table from growing.
    /// </summary>
    internal static byte[] Gif(int w, int h, int? loops, params GifFrame[] frames)
    {
        var g = new List<byte>();
        g.AddRange("GIF89a"u8.ToArray());
        g.AddRange([(byte)w, (byte)(w >> 8), (byte)h, (byte)(h >> 8), 0xF7, 0, 0]);
        for (int i = 0; i < 256; i++) g.AddRange(i switch { 1 => [255, 0, 0], 2 => [0, 255, 0], 3 => [0, 0, 255], _ => [0, 0, 0] });
        if (loops is int n)
        {
            g.AddRange([0x21, 0xFF, 11, .. "NETSCAPE2.0"u8.ToArray(), 3, 1, (byte)n, (byte)(n >> 8), 0]);
        }
        foreach (var f in frames)
        {
            g.AddRange([0x21, 0xF9, 4, 1 << 2, (byte)f.DelayCs, (byte)(f.DelayCs >> 8), 0, 0]);
            g.AddRange([0x2C, (byte)f.X, (byte)(f.X >> 8), (byte)f.Y, (byte)(f.Y >> 8), (byte)f.W, (byte)(f.W >> 8), (byte)f.H, (byte)(f.H >> 8), 0]);
            g.Add(8);
            var data = new List<byte>();
            int acc = 0, bits = 0;
            void Code(int c)
            {
                acc |= c << bits;
                bits += 9;
                while (bits >= 8) { data.Add((byte)acc); acc >>= 8; bits -= 8; }
            }
            for (int i = 0; i < f.Indices.Length; i++)
            {
                if (i % 200 == 0) Code(256);
                Code(f.Indices[i]);
            }
            Code(257);
            if (bits > 0) data.Add((byte)acc);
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
}
