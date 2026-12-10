using Iodine.CSUI.Rendering;

namespace Iodine.CSUI.Tests;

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
        // CI turns GPU tests off where the only adapter crashes wgpu (see .github/workflows/ci.yml).
        if (Environment.GetEnvironmentVariable("IODINE_GPU_TESTS") is { } off && off.Equals("off", StringComparison.OrdinalIgnoreCase))
        {
            Error = "turned off by IODINE_GPU_TESTS=off";
            return;
        }
        try { Gpu = GpuContext.CreateHeadless(); }
        catch (Exception e) { Error = e.Message; }
    }

    public void Dispose() => Gpu?.Dispose();
}
