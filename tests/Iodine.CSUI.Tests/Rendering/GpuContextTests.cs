using Iodine.CSUI.Rendering;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public unsafe class GpuContextTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    GpuContext Gpu => gpu.Gpu ?? throw gpu.Missing();

    [Fact]
    public void Asking_for_an_adapter_the_machine_lacks_throws_instead_of_ending_the_process()
    {
        _ = Gpu;
        GpuContext? fallback = null;
        try
        {
            fallback = GpuContext.CreateOffscreen(forceFallbackAdapter: true);
        }
        catch (InvalidOperationException e)
        {
            e.Message.Should().StartWith("Iodine: No WebGPU adapter: ");
            return;
        }

        using (fallback)
        {
            fallback.AdapterType.Should().Be("Cpu", "a fallback adapter is a software rasterizer");
            ((nint)fallback.Device).Should().NotBe(0);
        }
    }

    [Fact]
    public void A_context_asked_for_a_second_device_throws_and_keeps_its_first()
    {
        _ = Gpu;
        using var context = GpuContext.CreateOffscreen(forceFallbackAdapter: false);
        nint device = (nint)context.Device;

        var asking = () => context.Initialize(null);
        asking.Should().Throw<InvalidOperationException>().WithMessage("Iodine: *");
        ((nint)context.Device).Should().Be(device);
    }

    [Fact]
    public void Disposing_a_context_twice_is_harmless()
    {
        _ = Gpu;
        var context = GpuContext.CreateHeadless();
        context.Dispose();
        context.Dispose();

        ((nint)context.Device).Should().Be(0);
        ((nint)context.Instance).Should().Be(0);
        var asking = () => context.Initialize(null);
        asking.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void A_context_gets_its_device_after_another_was_disposed()
    {
        _ = Gpu;
        var other = GpuContext.CreateHeadless();
        using var context = new GpuContext();
        other.Dispose();

        context.Initialize(null);

        ((nint)context.Device).Should().NotBe(0);
    }

    [Fact]
    public void Two_contexts_never_share_an_instance()
    {
        _ = Gpu;
        using var context = GpuContext.CreateHeadless();
        using var other = GpuContext.CreateHeadless();

        ((nint)other.Instance).Should().NotBe((nint)context.Instance);
    }

    [Fact]
    public void A_context_draws_after_another_was_disposed_before_what_was_made_on_it()
    {
        _ = Gpu;
        var other = GpuContext.CreateHeadless();
        nint instance = (nint)other.Instance;
        using var left = new OffscreenTarget(other, 8, 8);
        other.Dispose();

        using var context = GpuContext.CreateHeadless();
        if (OperatingSystem.IsLinux())
        {
            ((nint)context.Instance).Should().NotBe(instance, "one is never released there, and the target still holds the other's device");
        }

        using var target = new OffscreenTarget(context, 8, 8);

        target.ReadPixels().Should().HaveCount(8 * 8 * 4);
        context.ErrorCount.Should().Be(0);
    }

    [Fact]
    public void A_lost_context_recovers_after_another_was_disposed()
    {
        _ = Gpu;
        var other = GpuContext.CreateHeadless();
        using var context = GpuContext.CreateHeadless();
        other.Dispose();
        context.Lose(GpuLossReason.Unknown, "Lost on purpose.");

        context.TryRecover(null).Should().BeTrue();

        ((nint)context.Device).Should().NotBe(0);
    }

    [Fact]
    public void Contexts_made_and_disposed_on_several_threads_at_once_each_draw()
    {
        _ = Gpu;
        const int Threads = 6, Each = 4;
        int made = 0;
        var errors = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        using var start = new Barrier(Threads);
        var threads = Enumerable.Range(0, Threads).Select(_ => new Thread(() =>
        {
            start.SignalAndWait();
            for (int i = 0; i < Each; i++)
            {
                try
                {
                    using var context = GpuContext.CreateHeadless();
                    using var target = new OffscreenTarget(context, 8, 8);
                    target.ReadPixels();
                    if (context.ErrorCount == 0)
                    {
                        Interlocked.Increment(ref made);
                    }
                }
                catch (Exception e)
                {
                    errors.Enqueue(e);
                }
            }
        })).ToArray();
        foreach (var t in threads)
        {
            t.Start();
        }

        foreach (var t in threads)
        {
            t.Join();
        }

        errors.Should().BeEmpty();
        made.Should().Be(Threads * Each);
    }

    [Fact]
    public void Disposing_a_headless_host_twice_is_harmless_and_its_device_draws_on()
    {
        var device = Gpu;
        byte[]? pixels = null;
        var t = new Thread(() =>
        {
            var text = TextSystem.CreateDefault();
            var first = new HeadlessHost(device, text, new Size(8, 8), 1f);
            first.Dispose();
            first.Dispose();
            var reading = () => first.ReadPixels();
            reading.Should().Throw<ObjectDisposedException>();

            using var second = new HeadlessHost(device, text, new Size(8, 8), 1f);
            using var w = SignalWindow.Mount(second, () => Div().SizeFull().Bg(Rgba.Hex(0xFF0000)));
            w.Draw();
            pixels = second.ReadPixels();
        });
        t.Start();
        t.Join();

        pixels.Should().NotBeNull();
        pixels![0].Should().Be(255);
        pixels[1].Should().Be(0);
    }

    [Theory]
    [InlineData(8600, 8192u, 8192u)]
    [InlineData(8192, 8192u, 8192u)]
    [InlineData(400, 8192u, 400u)]
    [InlineData(20000, 16384u, 16384u)]
    [InlineData(0, 8192u, 1u)]
    public void A_window_surface_is_never_wider_or_taller_than_the_device_can_draw(int pixels, uint max, uint side) =>
        PlatformWindow.SurfaceSide(pixels, max).Should().Be(side);

    [Fact]
    public void A_device_reports_the_largest_texture_it_can_make()
    {
        Gpu.MaxTextureSide.Should().BeGreaterThanOrEqualTo(2048u);
    }

    [Fact]
    public void Reading_pixels_back_many_times_reads_the_frame_each_time_and_raises_no_gpu_errors()
    {
        var device = Gpu;
        int before = GpuContext.UncapturedErrors;
        var t = new Thread(() =>
        {
            using var host = new HeadlessHost(device, TextSystem.CreateDefault(), new Size(4, 4), 1f);
            using var w = SignalWindow.Mount(host, () => Div().SizeFull().Bg(Rgba.Hex(0x00FF00)));
            w.Draw();
            for (int i = 0; i < 200; i++)
            {
                host.ReadPixels()[1].Should().Be(255);
            }
        });
        t.Start();
        t.Join();

        GpuContext.UncapturedErrors.Should().Be(before);
    }
}
