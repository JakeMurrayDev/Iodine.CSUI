using Iodine.CSUI;
using Iodine.CSUI.Rendering;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Harbor.Probes;

public static class Kit
{
    public static Finding Window(Func<Node> app, Func<TestWindow, Finding> test, float width = 1000, float height = 640, float scale = 2, Func<Tokens>? tokens = null) =>
        TestWindow.Run(() =>
        {
            tokens ??= static () => Tokens.Desk;
            using var w = new TestWindow(() => HarborUI.Provide(tokens, app), new Size(width, height), scale);
            return test(w);
        });

    public static Finding Bare(Func<Node> app, Func<TestWindow, Finding> test, float width = 400, float height = 300) =>
        TestWindow.Run(() =>
        {
            using var w = new TestWindow(app, new Size(width, height));
            return test(w);
        });

    public static string Hex(Rgba? c) => c is not { } v ? "none" : $"#{(int)MathF.Round(v.R * 255):X2}{(int)MathF.Round(v.G * 255):X2}{(int)MathF.Round(v.B * 255):X2}/{v.A:0.##}";

    public static bool Near(Rgba a, Rgba b, float by = 0.01f) =>
        MathF.Abs(a.R - b.R) < by && MathF.Abs(a.G - b.G) < by && MathF.Abs(a.B - b.B) < by && MathF.Abs(a.A - b.A) < by;

    /// <summary>A window drawn by the GPU with no window on screen, read back as pixels.</summary>
    public static T Gpu<T>(Func<Node> app, Func<SignalWindow, HeadlessHost, T> test, float width = 400, float height = 300, float scale = 2, Func<Tokens>? tokens = null) =>
        TestWindow.Run(() =>
        {
            tokens ??= static () => Tokens.Desk;
            using var gpu = GpuContext.CreateHeadless();
            using var text = TextSystem.CreateDefault();
            using var host = new HeadlessHost(gpu, text, new Size(width, height), scale) { WaitForGpu = true };
            using var window = SignalWindow.Mount(host, () => HarborUI.Provide(tokens, app));
            window.Draw();
            return test(window, host);
        });

    public static (byte R, byte G, byte B) Pixel(this HeadlessHost host, float x, float y)
    {
        var all = host.ReadPixels();
        int stride = (int)MathF.Round(host.LogicalSize.Width * host.ScaleFactor);
        int at = ((int)(y * host.ScaleFactor) * stride + (int)(x * host.ScaleFactor)) * 4;
        return (all[at], all[at + 1], all[at + 2]);
    }

    /// <summary>Waits on real time for work on other threads, running what it posts back.</summary>
    public static bool Until(Func<bool> done, Action? step = null, int milliseconds = 3000)
    {
        long end = Environment.TickCount64 + milliseconds;
        while (Environment.TickCount64 < end)
        {
            Dispatcher.Current.RunDue();
            step?.Invoke();
            if (done())
            {
                return true;
            }

            Thread.Sleep(1);
        }

        return false;
    }

    /// <summary>A solid 24-bit BMP, written by hand so the probes need no asset files.</summary>
    public static byte[] Bmp(int side, byte r, byte g, byte b) => Bmp(side, side, r, g, b);

    /// <summary>The same, of any shape.</summary>
    public static byte[] Bmp(int width, int height, byte r, byte g, byte b)
    {
        int row = (width * 3 + 3) / 4 * 4, size = 54 + row * height;
        var d = new byte[size];
        d[0] = (byte)'B';
        d[1] = (byte)'M';
        BitConverter.TryWriteBytes(d.AsSpan(2), size);
        BitConverter.TryWriteBytes(d.AsSpan(10), 54);
        BitConverter.TryWriteBytes(d.AsSpan(14), 40);
        BitConverter.TryWriteBytes(d.AsSpan(18), width);
        BitConverter.TryWriteBytes(d.AsSpan(22), height);
        BitConverter.TryWriteBytes(d.AsSpan(26), (short)1);
        BitConverter.TryWriteBytes(d.AsSpan(28), (short)24);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int at = 54 + y * row + x * 3;
                (d[at], d[at + 1], d[at + 2]) = (b, g, r);
            }
        }

        return d;
    }

    public static string Folder()
    {
        string dir = Path.Combine(Path.GetTempPath(), "harbor-probes-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }
}
