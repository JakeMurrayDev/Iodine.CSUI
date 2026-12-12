using System.Diagnostics;
using System.IO.Compression;

using Iodine.CSUI.Rendering;

using Silk.NET.WebGPU;

namespace Iodine.CSUI;

/// <summary>Per-frame CPU/GPU timing, filled in by the framework windows and the render host.</summary>
public record struct FrameStats
{
    /// <summary>Building the element tree (GPUI) — zero for the retained signal tree.</summary>
    public double RenderMs;
    public double LayoutMs;
    /// <summary>Walking the tree and emitting/sorting primitives into the scene.</summary>
    public double PaintMs;
    public double GpuEncodeMs;
    public double GpuWaitMs;
    public int Quads, Sprites, Shadows, DrawCalls;
    /// <summary>Primitive bytes sent to the GPU for this frame.</summary>
    public long UploadedBytes;
    public double CpuMs => RenderMs + LayoutMs + PaintMs;
}

/// <summary>What a framework window renders into: a real OS window or an offscreen texture.</summary>
public interface IRenderHost
{
    Size LogicalSize { get; }
    float ScaleFactor { get; }
    TextSystem Text { get; }
    /// <summary>Render the scene on the GPU and show it.</summary>
    GpuFrameStats Present(Scene scene);
}

/// <summary>Offscreen host: renders to a texture and (optionally) waits for the GPU so timings are real.</summary>
public sealed unsafe class HeadlessHost : IRenderHost, IDisposable
{
    readonly OffscreenTarget _target;
    readonly SceneRenderer _renderer;
    public GpuContext Gpu { get; }
    public Size LogicalSize { get; }
    public float ScaleFactor { get; }
    public TextSystem Text { get; }
    public bool WaitForGpu { get; set; } = true;

    public HeadlessHost(GpuContext gpu, TextSystem text, Size logicalSize, float scaleFactor)
    {
        Gpu = gpu;
        Text = text;
        LogicalSize = logicalSize;
        ScaleFactor = scaleFactor;
        _target = new OffscreenTarget(gpu, (uint)(logicalSize.Width * scaleFactor), (uint)(logicalSize.Height * scaleFactor));
        _renderer = new SceneRenderer(gpu, OffscreenTarget.Format, text);
    }

    public GpuFrameStats Present(Scene scene) => _renderer.Render(scene, _target.View, WaitForGpu);

    public byte[] ReadPixels() => _target.ReadPixels();

    public void SavePng(string path) => Png.Write(path, (int)_target.Width, (int)_target.Height, _target.ReadPixels());

    public void Dispose()
    {
        _renderer.Dispose();
        _target.Dispose();
    }
}

/// <summary>Minimal PNG writer (RGBA8) so screenshots need no imaging dependency.</summary>
public static class Png
{
    public static void Write(string path, int w, int h, byte[] rgba)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!);
        using var fs = File.Create(path);
        fs.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var ihdr = new byte[13];
        BE(ihdr, 0, (uint)w); BE(ihdr, 4, (uint)h); ihdr[8] = 8; ihdr[9] = 6;
        Chunk(fs, "IHDR", ihdr);
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Fastest, true))
        {
            for (int y = 0; y < h; y++) { z.WriteByte(0); z.Write(rgba, y * w * 4, w * 4); }
        }

        Chunk(fs, "IDAT", ms.ToArray());
        Chunk(fs, "IEND", []);
    }

    static void BE(byte[] b, int o, uint v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }

    static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4]; BE(len, 0, (uint)data.Length); s.Write(len);
        var t = System.Text.Encoding.ASCII.GetBytes(type);
        s.Write(t); s.Write(data);
        uint crc = Crc(t, 0xFFFFFFFF); crc = Crc(data, crc) ^ 0xFFFFFFFF;
        var c = new byte[4]; BE(c, 0, crc); s.Write(c);
    }

    static readonly uint[] Table = Enumerable.Range(0, 256).Select(n =>
    {
        uint c = (uint)n;
        for (int k = 0; k < 8; k++)
        {
            c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        }

        return c;
    }).ToArray();

    static uint Crc(byte[] d, uint c)
    {
        foreach (var b in d)
        {
            c = Table[(c ^ b) & 0xFF] ^ (c >> 8);
        }

        return c;
    }
}

/// <summary>Tiny helper for timing phases.</summary>
public static class Clock
{
    public static long Now => Stopwatch.GetTimestamp();
    public static double Ms(long since) => Stopwatch.GetElapsedTime(since).TotalMilliseconds;
    public static double Between(long start, long end) => (end - start) * 1000.0 / Stopwatch.Frequency;
}
