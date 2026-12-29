using Iodine.CSUI.Rendering;
using Silk.NET.WebGPU;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// A lost device is replaced at the next frame: a window draws its whole scene again on the new device, text, paths
/// and images included; what was made on the old device draws nothing; a device that keeps failing is asked less
/// often.
/// </summary>
public unsafe class DeviceRecoveryTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    const string Star = "<svg viewBox='0 0 20 20'><path d='M10 1 L13 8 L20 8 L14 12 L16 19 L10 15 L4 19 L6 12 L0 8 L7 8 Z' fill='#ffcc00'/></svg>";

    GpuContext Gpu => gpu.Gpu ?? throw gpu.Missing();

    static void Lose(GpuContext device, nint id)
    {
        var message = "Device lost for the test"u8;
        fixed (byte* bytes = message)
        {
            GpuContext.LostEntry(DeviceLostReason.Unknown, bytes, (void*)id);
        }
    }

    static ImageData Checks()
    {
        var px = new byte[8 * 8 * 4];
        for (int i = 0; i < 64; i++)
        {
            bool on = (i / 8 + i % 8) % 2 == 0;
            px[i * 4] = on ? (byte)255 : (byte)0;
            px[i * 4 + 2] = on ? (byte)0 : (byte)255;
            px[i * 4 + 3] = 255;
        }

        return ImageData.FromRgba(8, 8, px, premultiplied: true);
    }

    static Node App(ImageData image) =>
        Div().SizeFull().Bg(Rgba.Hex(0x204060)).P(10).Flex().Gap(8).ItemsCenter().Children(
            Text("Recovered").TextColor(Rgba.Hex(0xFFFFFF)),
            Image(image).Size(32),
            Svg(Star).Size(32));

    [Fact]
    public void A_window_draws_its_whole_scene_again_on_a_new_device_at_the_next_frame()
    {
        _ = Gpu;
        var text = TextSystem.CreateDefault();
        using var device = GpuContext.CreateHeadless();
        using var host = new HeadlessHost(device, text, new Size(200, 60), 2);
        var image = Checks();
        var window = SignalWindow.Mount(host, () => App(image));
        window.Draw();
        var before = host.ReadPixels();
        var losses = new List<GpuDeviceLoss>();
        int recoveries = 0;
        device.DeviceLost += losses.Add;
        device.Recovered += () => recoveries++;
        nint first = device.CallbackId;

        Lose(device, first);
        device.IsLost.Should().BeTrue();
        var reading = () => host.ReadPixels();
        reading.Should().Throw<InvalidOperationException>("the texture went with the device");
        window.Draw();

        device.IsLost.Should().BeFalse("the next frame gets a new device");
        losses.Should().ContainSingle();
        recoveries.Should().Be(1);
        host.ReadPixels().Should().Equal(before, "the whole scene is drawn again, glyphs, path and image uploaded again");
        device.CallbackId.Should().NotBe(first);
        device.RetiredDevices.Should().Be(0, "the host let go of everything made on the old device, which released it");
        Lose(device, first);
        device.IsLost.Should().BeFalse("the old device's callbacks no longer reach the context");
        window.Dispose();
    }

    [Fact]
    public void What_was_made_on_the_old_device_draws_nothing_once_another_host_has_recovered()
    {
        _ = Gpu;
        var text = TextSystem.CreateDefault();
        using var device = GpuContext.CreateHeadless();
        using var host = new HeadlessHost(device, text, new Size(40, 40), 1);
        using var renderer = new SceneRenderer(device, OffscreenTarget.Format, text);
        using var target = new OffscreenTarget(device, 8, 8);
        var window = SignalWindow.Mount(host, () => Div().SizeFull().Bg(Rgba.Hex(0x00FF00)));
        window.Draw();
        var scene = new Scene();
        scene.Begin(new Size(8, 8));
        scene.InsertQuad(new QuadPrim { Bounds = new Bounds(0, 0, 8, 8), ContentMask = new Bounds(0, 0, 8, 8), Background = Rgba.Hex(0xFF0000) });
        scene.Finish();
        renderer.Render(scene, target.Texture, target.View, wait: true).DrawCalls.Should().BeGreaterThan(0);

        Lose(device, device.CallbackId);
        window.Draw();
        device.IsLost.Should().BeFalse();
        int submitted = renderer.Submissions;
        renderer.Render(scene, target.Texture, target.View, wait: true).Should().Be(default(GpuFrameStats), "its buffers belong to the old device");
        renderer.Submissions.Should().Be(submitted);
        device.RetiredDevices.Should().Be(1, "the old device is kept while a renderer and a target made on it are alive");
        var reading = () => target.ReadPixels();
        reading.Should().Throw<InvalidOperationException>().WithMessage("Iodine: *lost*");
        host.ReadPixels()[1].Should().Be(255, "the host made its own again and draws");
        window.Dispose();
    }

    [Fact]
    public void A_device_lost_again_soon_after_it_was_recovered_is_not_asked_for_again_at_once()
    {
        _ = Gpu;
        var text = TextSystem.CreateDefault();
        using var device = GpuContext.CreateHeadless();
        using var host = new HeadlessHost(device, text, new Size(40, 40), 1);
        var window = SignalWindow.Mount(host, () => Div().SizeFull().Bg(Rgba.Hex(0x00FF00)));
        window.Draw();

        Lose(device, device.CallbackId);
        window.Draw();
        device.IsLost.Should().BeFalse("a first loss is recovered at the next frame");
        Lose(device, device.CallbackId);
        window.Draw();
        device.IsLost.Should().BeTrue("a loss within seconds of a recovery waits before asking again");
        window.Draw();
        device.IsLost.Should().BeTrue();
        window.Dispose();
    }

    [Fact]
    public void A_context_that_lost_a_device_with_a_renderer_that_never_drew_draws_after_losing_the_next()
    {
        _ = Gpu;
        using var context = GpuContext.CreateHeadless();
        LoseUnderARendererThatNeverDrew(context, recover: true);
        using var shown = new OffscreenTarget(context, 8, 8);
        context.Lose(GpuLossReason.Unknown, "Lost on purpose, again.");
        Thread.Sleep((int)GpuContext.Wait(1) + 100);

        context.TryRecover(null).Should().BeTrue();

        DrawsRed(context);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_context_made_after_another_lost_its_device_draws_on_its_first_device_and_its_next(bool recovered)
    {
        _ = Gpu;
        using (var other = GpuContext.CreateHeadless())
        {
            LoseUnderARendererThatNeverDrew(other, recovered);
        }

        using var context = GpuContext.CreateHeadless();
        DrawsRed(context);
        context.Lose(GpuLossReason.Unknown, "Lost on purpose.");

        context.TryRecover(null).Should().BeTrue();

        DrawsRed(context);
    }

    static void LoseUnderARendererThatNeverDrew(GpuContext context, bool recover)
    {
        using var renderer = new SceneRenderer(context, OffscreenTarget.Format, TextSystem.CreateDefault());
        context.Lose(GpuLossReason.Unknown, "Lost on purpose.");
        if (recover)
        {
            context.TryRecover(null).Should().BeTrue();
        }
    }

    static void DrawsRed(GpuContext context)
    {
        using var renderer = new SceneRenderer(context, OffscreenTarget.Format, TextSystem.CreateDefault());
        using var target = new OffscreenTarget(context, 8, 8);
        var scene = new Scene();
        scene.Begin(new Size(8, 8));
        scene.InsertQuad(new QuadPrim { Bounds = new Bounds(0, 0, 8, 8), ContentMask = new Bounds(0, 0, 8, 8), Background = Rgba.Hex(0xFF0000) });
        scene.Finish();

        renderer.Render(scene, target.Texture, target.View, wait: true).DrawCalls.Should().BeGreaterThan(0);

        target.ReadPixels()[..4].Should().Equal(255, 0, 0, 255);
        context.ErrorCount.Should().Be(0);
    }

    [Theory]
    [InlineData(1, 500)]
    [InlineData(2, 1_000)]
    [InlineData(3, 2_000)]
    [InlineData(6, 16_000)]
    [InlineData(7, 30_000)]
    [InlineData(40, 30_000)]
    public void Waits_between_attempts_double_from_half_a_second_to_thirty(int attempts, long ms) =>
        GpuContext.Wait(attempts).Should().Be(ms);
}
