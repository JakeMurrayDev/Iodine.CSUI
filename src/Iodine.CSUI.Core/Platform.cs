using System.Diagnostics;
using System.IO.Compression;

using Iodine.CSUI.Rendering;

using Silk.NET.WebGPU;

namespace Iodine.CSUI;

/// <summary>Represents one frame's CPU and GPU timings and counts, filled in by the framework windows and the render host.</summary>
public record struct FrameStats
{
    /// <summary>Represents the milliseconds spent building the element tree; zero for the retained signal tree.</summary>
    public double RenderMs;

    /// <summary>Represents the milliseconds spent laying out.</summary>
    public double LayoutMs;

    /// <summary>Represents the milliseconds spent walking the tree and putting primitives into the scene, sorted.</summary>
    public double PaintMs;

    /// <summary>Represents the milliseconds spent encoding the GPU's commands.</summary>
    public double GpuEncodeMs;

    /// <summary>Represents the milliseconds spent waiting for the GPU to finish.</summary>
    public double GpuWaitMs;

    /// <summary>Represents the milliseconds a window spent waiting for the system to give it a surface to draw on.</summary>
    /// <remarks>
    /// It is long when the display hasn't taken the frames before this one yet. None of it is the app's own work, so a frame
    /// that comes late with most of its time here wasn't made late by the app.
    /// </remarks>
    public double SurfaceWaitMs;

    /// <summary>Represents the number of quads drawn.</summary>
    public int Quads;

    /// <summary>Represents the number of sprites drawn.</summary>
    public int Sprites;

    /// <summary>Represents the number of shadows drawn.</summary>
    public int Shadows;

    /// <summary>Represents the number of draw calls made.</summary>
    public int DrawCalls;

    /// <summary>Represents the bytes of primitives sent to the GPU for the frame.</summary>
    public long UploadedBytes;

    /// <summary>Gets the milliseconds the CPU spent on the frame.</summary>
    /// <value>The sum of <see cref="RenderMs"/>, <see cref="LayoutMs"/> and <see cref="PaintMs"/>.</value>
    public double CpuMs => RenderMs + LayoutMs + PaintMs;
}

/// <summary>Defines what a framework window renders into: a real OS window or an offscreen texture.</summary>
/// <remarks>
/// <see cref="PlatformWindow"/>, <see cref="HeadlessHost"/> and the testing package's <c>TestHost</c> are the hosts.
/// Presenting a frame is internal to the framework, so other types can't implement this interface.
/// </remarks>
public interface IRenderHost
{
    /// <summary>Gets the size of what is drawn into, in logical pixels.</summary>
    /// <value>The width and the height, in logical pixels.</value>
    Size LogicalSize { get; }

    /// <summary>Gets the number of device pixels to a logical pixel.</summary>
    /// <value>The scale factor, such as 2 on a Retina display.</value>
    float ScaleFactor { get; }

    /// <summary>Gets the text system that shapes and rasterizes text for this host.</summary>
    /// <value>The text system.</value>
    TextSystem Text { get; }

    /// <summary>Renders a scene on the GPU and shows it.</summary>
    /// <param name="scene">The scene to render.</param>
    /// <returns>The GPU's timings for the frame.</returns>
    internal GpuFrameStats Present(Scene scene);

    /// <summary>Gets a value indicating whether what the host showed is gone, as when its GPU device was lost, so the next
    /// frame must present even if nothing in the window changed.</summary>
    /// <value><see langword="true"/> until a frame is presented on a working device; otherwise, <see langword="false"/>.</value>
    internal bool NeedsPresent => false;

    /// <summary>Has threads get ready to draw the scenes to come before the first of them is presented, on a platform where they do.</summary>
    /// <param name="curve">How most corners in those scenes look like turning.</param>
    internal void Prepare(CornerCurve curve)
    {
    }

    /// <summary>
    /// Sets the opaque color behind the scene. The host shows it from its next frame, which it asks for with
    /// <see cref="NeedsPresent"/>; a window that lets what is behind it through ignores it.
    /// </summary>
    /// <param name="color">The color.</param>
    internal void SetBackground(Rgba color)
    {
    }

    /// <summary>Lets go of GPU memory: what the last frame did without, or all that the next one can make again.</summary>
    /// <param name="all">Whether what the last frame used goes too.</param>
    internal void LetGo(bool all)
    {
    }
}

/// <summary>Represents an offscreen host that renders to a texture.</summary>
/// <remarks>
/// <para>It can wait for the GPU after each frame, so timings are real.</para>
/// <para>When its context loses its device, frames draw nothing until the context has one again; the first frame after
/// that makes the texture and renderer again and draws the whole scene.</para>
/// <para>An app that shows the frames itself, as a game engine does, learns from it what the window would ask of the OS:
/// the pointer's shape (<see cref="Cursor"/>), where text is being typed (<see cref="TextInput"/>) and whether the screen
/// is to stay on (<see cref="KeepsScreenOn"/>).</para>
/// </remarks>
public sealed unsafe class HeadlessHost : IRenderHost, IWindowHost, IDisposable
{
    OffscreenTarget _target;
    SceneRenderer _renderer;
    bool _disposed, _backgroundChanged, _colorsChanged;

    /// <summary>Gets what draws the texture, for checks.</summary>
    /// <value>The renderer, another one after the device was lost.</value>
    internal SceneRenderer Renderer => _renderer;

    /// <summary>Gets the GPU the host renders with.</summary>
    /// <value>The GPU context.</value>
    public GpuContext Gpu { get; }

    /// <inheritdoc />
    public Size LogicalSize { get; }

    /// <inheritdoc />
    public float ScaleFactor { get; }

    /// <inheritdoc />
    public TextSystem Text { get; }

    /// <summary>Gets or sets a value indicating whether <see cref="Present"/> waits for the GPU to finish the frame.</summary>
    /// <value><see langword="true"/> to wait, so timings are real; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
    public bool WaitForGpu { get; set; } = true;

    /// <summary>Gets or sets what a system would cover of the window, to draw a phone's screen where there is no phone.</summary>
    /// <value>The insets; none at first. The window follows them at its next frame.</value>
    public WindowInsets Insets { get; set; }

    /// <summary>Gets the shape the window wants the pointer to have while it is over the window.</summary>
    /// <value>The shape; <see cref="CursorStyle.Arrow"/> until the window asks for another.</value>
    public CursorStyle Cursor { get; private set; } = CursorStyle.Arrow;

    /// <summary>Occurs when <see cref="Cursor"/> changes, with the new shape.</summary>
    /// <remarks>It is raised as the window handles input or draws, on the window's thread.</remarks>
    public event Action<CursorStyle>? CursorChanged;

    /// <summary>Gets where text is being typed in the window.</summary>
    /// <value>The line and the caret in it, or <see langword="null"/> while nothing that takes text has focus.</value>
    public TextInputArea? TextInput { get; private set; }

    /// <summary>
    /// Occurs when <see cref="TextInput"/> changes, with the new area: something that takes text gets focus, its caret
    /// moves or it is laid out again, or nothing does any more.
    /// </summary>
    /// <remarks>It is raised as the window handles input or draws, on the window's thread.</remarks>
    public event Action<TextInputArea?>? TextInputChanged;

    /// <summary>Gets a value indicating whether something the window shows needs the screen to stay on, as a video does.</summary>
    /// <value><see langword="true"/> if something does; otherwise, <see langword="false"/>. It is settled as the window draws.</value>
    public bool KeepsScreenOn { get; private set; }

    ColorRange _colorRange;
    ScreenColors _screen = new(true, 1, 1);

    /// <summary>Gets or sets which colors the texture holds, beyond sRGB's.</summary>
    /// <value>
    /// The range; <see cref="ColorRange.Standard"/> by default. With more, the texture takes 8 bytes a pixel in place of 4,
    /// and <see cref="ReadColors"/> reads what it holds.
    /// </value>
    public ColorRange ColorRange
    {
        get => _colorRange;
        set
        {
            _colorRange = value;
            _colorsChanged = true;
        }
    }

    /// <summary>Gets or sets what of the window's colors its screen can show.</summary>
    /// <value>
    /// Set it to what the screen the frames end up on can show. It reads as that within the window's
    /// <see cref="ColorRange"/>, so a window that asked for no more has <see cref="ScreenColors.Standard"/>. Until it is set,
    /// a screen with every color and no light above white is taken.
    /// </value>
    public ScreenColors ScreenColors
    {
        get => _screen.Within(_colorRange, held: false);
        set
        {
            _screen = value;
            _colorsChanged = true;
        }
    }

    /// <summary>Initializes a new instance of the <see cref="HeadlessHost"/> class.</summary>
    /// <param name="gpu">The GPU to render with.</param>
    /// <param name="text">The text system that shapes and rasterizes text.</param>
    /// <param name="logicalSize">The size of the texture, in logical pixels.</param>
    /// <param name="scaleFactor">The number of device pixels to a logical pixel.</param>
    public HeadlessHost(GpuContext gpu, TextSystem text, Size logicalSize, float scaleFactor)
    {
        Gpu = gpu;
        Text = text;
        LogicalSize = logicalSize;
        ScaleFactor = scaleFactor;
        _target = new OffscreenTarget(gpu, (uint)(logicalSize.Width * scaleFactor), (uint)(logicalSize.Height * scaleFactor));
        try
        {
            _renderer = new SceneRenderer(gpu, OffscreenTarget.Format, text);
        }
        catch
        {
            _target.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    internal GpuFrameStats Present(Scene scene)
    {
        if (_renderer.Stale && !Renew())
        {
            return default;
        }

        if (_colorsChanged)
        {
            SyncColors();
        }

        _backgroundChanged = false;
        return _renderer.Render(scene, _target.Texture, _target.View, WaitForGpu);
    }

    TextureFormat Format => ScreenColors.NeedsWideTarget ? SceneRenderer.WideFormat : OffscreenTarget.Format;

    /// <summary>Draws for the colors asked for from now on, into another texture if this one can't hold them.</summary>
    void SyncColors()
    {
        _colorsChanged = false;
        if (Format != _target.Holds)
        {
            var target = new OffscreenTarget(Gpu, _target.Width, _target.Height, Format);
            _target.Dispose();
            _target = target;
        }

        _renderer.Retarget(Format, _colorRange != ColorRange.Standard);
        (_renderer.IsWide, _renderer.Headroom) = (ScreenColors.IsWide, ScreenColors.Headroom);
    }

    /// <summary>Makes the texture and renderer again on the context's new device, once it has one.</summary>
    /// <returns><see langword="true"/> when the host can draw; <see langword="false"/> while there is no device.</returns>
    bool Renew()
    {
        if (!Gpu.TryRecover(null))
        {
            return false;
        }

        var target = new OffscreenTarget(Gpu, _target.Width, _target.Height, Format);
        SceneRenderer renderer;
        try
        {
            renderer = new SceneRenderer(Gpu, Format, Text, ranged: _colorRange != ColorRange.Standard) { ClearColor = _renderer.ClearColor, IsWide = ScreenColors.IsWide, Headroom = ScreenColors.Headroom };
        }
        catch
        {
            target.Dispose();
            throw;
        }

        _renderer.Dispose();
        _target.Dispose();
        (_target, _renderer) = (target, renderer);
        return true;
    }

    GpuFrameStats IRenderHost.Present(Scene scene) => Present(scene);

    bool IRenderHost.NeedsPresent => _renderer.Stale || _backgroundChanged || _colorsChanged;

    void IRenderHost.Prepare(CornerCurve curve)
    {
        if (_renderer.Stale)
        {
            return;
        }

        if (_colorsChanged)
        {
            SyncColors();
        }

        _renderer.Prepare(curve != CornerCurve.Circular);
    }

    void IRenderHost.SetBackground(Rgba color)
    {
        _backgroundChanged |= _renderer.ClearColor != color;
        _renderer.ClearColor = color;
    }

    void IRenderHost.LetGo(bool all) => _renderer.LetGo(all);

    void IWindowHost.SetCursor(CursorStyle cursor)
    {
        if (cursor != Cursor)
        {
            Cursor = cursor;
            CursorChanged?.Invoke(cursor);
        }
    }

    void IWindowHost.KeepScreenOn(bool on) => KeepsScreenOn = on;

    void IWindowHost.StartTextInput(Bounds area, float cursor) => SetTextInput(new TextInputArea(area, cursor, TextInputKind.Text));

    void IWindowHost.StartTextInput(Bounds area, float cursor, TextInputKind kind) => SetTextInput(new TextInputArea(area, cursor, kind));

    void IWindowHost.StartTextInput(in TextInputArea area) => SetTextInput(area);

    void IWindowHost.StopTextInput() => SetTextInput(null);

    void SetTextInput(TextInputArea? area)
    {
        if (area != TextInput)
        {
            TextInput = area;
            TextInputChanged?.Invoke(area);
        }
    }

    void IWindowHost.RequestFrame()
    {
    }

    /// <summary>Reads the texture's pixels back from the GPU.</summary>
    /// <returns>The pixels, 4 bytes each in RGBA order, row by row from the top. A color sRGB doesn't have is the nearest it has.</returns>
    public byte[] ReadPixels() => _target.ReadPixels();

    /// <summary>Reads the texture's pixels back from the GPU, with the colors sRGB doesn't have.</summary>
    /// <returns>
    /// The pixels, 4 numbers each in RGBA order, row by row from the top, in extended sRGB: a channel is below 0 or above 1
    /// for a color sRGB doesn't have, or one brighter than white.
    /// </returns>
    public Half[] ReadColors() => _target.ReadColors();

    /// <inheritdoc cref="OffscreenTarget.ReadPixels(uint, uint, uint, uint, Span{byte})"/>
    internal void ReadPixels(uint x, uint y, uint width, uint height, Span<byte> pixels) => _target.ReadPixels(x, y, width, height, pixels);

    /// <summary>Reads the texture's pixels back from the GPU and writes them to a PNG file.</summary>
    /// <param name="path">The file to write.</param>
    public void SavePng(string path) => Png.Write(path, (int)_target.Width, (int)_target.Height, _target.ReadPixels());

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _renderer.Dispose();
        _target.Dispose();
    }
}

/// <summary>Provides a minimal PNG writer, so screenshots need no imaging library.</summary>
public static class Png
{
    /// <summary>Writes pixels to a PNG file.</summary>
    /// <remarks>It makes the file's folder if it doesn't exist.</remarks>
    /// <param name="path">The file to write.</param>
    /// <param name="w">The width, in pixels.</param>
    /// <param name="h">The height, in pixels.</param>
    /// <param name="rgba">The pixels, 4 bytes each in RGBA order, row by row from the top.</param>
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

/// <summary>Provides the clock that phases of work are timed with.</summary>
public static class Clock
{
    /// <summary>Gets the time now, in <see cref="Stopwatch"/> ticks.</summary>
    /// <value>The timestamp from <see cref="Stopwatch.GetTimestamp"/>.</value>
    public static long Now => Stopwatch.GetTimestamp();

    /// <summary>Gets the milliseconds since a time.</summary>
    /// <param name="since">The earlier time, a <see cref="Now"/> value.</param>
    /// <returns>The milliseconds from <paramref name="since"/> to now.</returns>
    public static double Ms(long since) => Stopwatch.GetElapsedTime(since).TotalMilliseconds;

    /// <summary>Gets the milliseconds between two times.</summary>
    /// <param name="start">The earlier time, a <see cref="Now"/> value.</param>
    /// <param name="end">The later time, a <see cref="Now"/> value.</param>
    /// <returns>The milliseconds from <paramref name="start"/> to <paramref name="end"/>.</returns>
    public static double Between(long start, long end) => (end - start) * 1000.0 / Stopwatch.Frequency;
}
