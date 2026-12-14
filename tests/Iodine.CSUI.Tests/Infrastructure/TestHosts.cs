using Iodine.CSUI.Rendering;

namespace Iodine.CSUI.Tests;

/// <summary>Runs the whole CPU side of a frame (layout, paint, scene sort) and skips the GPU.</summary>
public sealed class CpuHost(TextSystem text) : IRenderHost
{
    public Size LogicalSize => new(1280, 800);
    public float ScaleFactor => 2f;
    public TextSystem Text => text;
    GpuFrameStats IRenderHost.Present(Scene scene) => default;
}

/// <summary>
/// One headless GPU device shared by a test class. Without an adapter its tests skip, unless <c>IODINE_GPU_TESTS=on</c>
/// says the machine has one: then they fail, so a runner that lost its GPU can't pass by skipping them all.
/// </summary>
public sealed class GpuFixture : IDisposable
{
    public GpuContext? Gpu { get; }
    public string? Error { get; }
    public bool Required { get; }

    public GpuFixture() : this(Environment.GetEnvironmentVariable("IODINE_GPU_TESTS"), GpuContext.CreateHeadless)
    {
    }

    internal GpuFixture(string? setting, Func<GpuContext> create)
    {
        if (setting is not null && setting.Equals("off", StringComparison.OrdinalIgnoreCase))
        {
            Error = "turned off by IODINE_GPU_TESTS=off";
            return;
        }
        Required = setting is not null && setting.Equals("on", StringComparison.OrdinalIgnoreCase);
        try { Gpu = create(); }
        catch (Exception e) { Error = e.Message; }
    }

    /// <summary>What a test that needs the GPU throws when there is none: a skip, or a failure if one was required.</summary>
    public Exception Missing() => Required
        ? new InvalidOperationException($"Iodine: IODINE_GPU_TESTS=on, but there is no GPU adapter: {Error}")
        : Xunit.Sdk.SkipException.ForSkip($"No GPU adapter: {Error}");

    public void Dispose() => Gpu?.Dispose();
}
