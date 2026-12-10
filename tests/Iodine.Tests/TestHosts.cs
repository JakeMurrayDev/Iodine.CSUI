using Iodine.Rendering;

namespace Iodine.Tests;

/// <summary>Runs the whole CPU side of a frame (layout, paint, scene sort) and skips the GPU.</summary>
public sealed class CpuHost(TextSystem text) : IRenderHost
{
    public Size LogicalSize => new(1280, 800);
    public float ScaleFactor => 2f;
    public TextSystem Text => text;
    public GpuFrameStats Present(Scene scene) => default;
}

/// <summary>One headless GPU device shared by a test class; tests skip when the machine has none.</summary>
public sealed class GpuFixture : IDisposable
{
    public GpuContext? Gpu { get; }
    public string? Error { get; }

    public GpuFixture()
    {
        try { Gpu = GpuContext.CreateHeadless(); }
        catch (Exception e) { Error = e.Message; }
    }

    public void Dispose() => Gpu?.Dispose();
}
