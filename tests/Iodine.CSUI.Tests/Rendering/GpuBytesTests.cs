using Iodine.CSUI.Rendering;
using Silk.NET.WebGPU;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The count of GPU bytes the renderer holds, which soaks read: it grows by what a window takes and returns to where it
/// was once the window is gone. Alone in its collection, so no other test's windows move it meanwhile.
/// </summary>
[Collection(AllocationBudgets.Name)]
public sealed class GpuBytesTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    [Fact]
    public void A_headless_window_gives_back_every_GPU_byte_it_took()
    {
        var context = gpu.Gpu ?? throw gpu.Missing();
        var text = TextSystem.CreateDefault();
        long before = GpuBytes.Live;
        long during;
        using (var host = new HeadlessHost(context, text, new Size(400, 300), 2f))
        {
            using var window = SignalWindow.Mount(host, () => Div().SizeFull().Bg(Rgba.Hex(0x3366FF)).Child(Text("Bytes")));
            window.Draw();
            during = GpuBytes.Live;
        }

        (during - before).Should().BeGreaterThanOrEqualTo(800L * 600 * 4, "the target texture alone is 800 × 600 pixels of 4 bytes");
        GpuBytes.Live.Should().Be(before);
        text.Dispose();
    }

    [Fact]
    public void A_textures_bytes_count_every_mip_level_and_layer()
    {
        GpuBytes.Bytes(8, 4, 2, TextureFormat.Rgba8Unorm, 2).Should().Be((8 * 4 * 2 * 4) + (4 * 2 * 2 * 4));
        GpuBytes.Bytes(16, 16, 1, TextureFormat.R8Unorm, 1).Should().Be(256);
        GpuBytes.Bytes(1, 1, 1, TextureFormat.Rgba16float, 3).Should().Be(24);
    }

    [Fact]
    public void The_driver_reports_its_figure_on_macOS_only()
    {
        long bytes = GpuBytes.DeviceAllocated();
        if (OperatingSystem.IsMacOS())
        {
            bytes.Should().BeGreaterThanOrEqualTo(0);
        }
        else
        {
            bytes.Should().Be(-1);
        }
    }
}
