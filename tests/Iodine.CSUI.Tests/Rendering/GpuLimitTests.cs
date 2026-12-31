using Iodine.CSUI.Rendering;
using Silk.NET.WebGPU;

namespace Iodine.CSUI.Tests;

/// <summary>
/// A frame bigger than the device can bind is refused with an error and doesn't stop later frames; buffers grow only
/// to the device's limit and shrink again; a lost device raises its event and gets no more work.
/// </summary>
public unsafe class GpuLimitTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    const int Side = 8;
    const int Many = 1_100_000;
    static readonly Rgba Green = Rgba.Hex(0x00FF00);
    static readonly Rgba Red = Rgba.Hex(0xFF0000);
    static readonly Bounds Whole = new(0, 0, Side, Side);

    GpuContext Gpu => gpu.Gpu ?? throw gpu.Missing();

    static Scene Quads(int count, int side = Side)
    {
        var whole = new Bounds(0, 0, side, side);
        var scene = new Scene();
        scene.Begin(new Size(side, side));
        for (int i = 0; i < count; i++)
        {
            scene.InsertQuad(new QuadPrim { Bounds = whole, ContentMask = whole, Background = i == count - 1 ? Red : Green });
        }

        scene.Finish();
        return scene;
    }

    static (byte R, byte G, byte B) Middle(byte[] pixels)
    {
        int at = (Side / 2 * Side + Side / 2) * 4;
        return (pixels[at], pixels[at + 1], pixels[at + 2]);
    }

    [Fact]
    public void A_million_quads_within_the_limit_draw_though_doubling_the_buffer_would_pass_it()
    {
        var device = Gpu;
        var text = TextSystem.CreateDefault();
        using var target = new OffscreenTarget(device, Side, Side);
        using var renderer = new SceneRenderer(device, OffscreenTarget.Format, text) { StorageLimit = 128UL << 20 };
        int errors = 0;
        void Count(GpuError _) => errors++;
        device.Error += Count;
        try
        {
            var stats = renderer.Render(Quads(Many), target.Texture, target.View, wait: true);

            stats.Errors.Should().Be(0);
            errors.Should().Be(0);
            renderer.QuadBufferBytes.Should().BeLessThanOrEqualTo(128UL << 20, "doubling stops at the limit");
            Middle(target.ReadPixels()).Should().Be(((byte)255, (byte)0, (byte)0), "the last of the quads is on top");
        }
        finally
        {
            device.Error -= Count;
        }
    }

    [Fact]
    public void A_frame_too_large_for_the_device_is_refused_with_one_error_and_the_next_frame_draws()
    {
        var device = Gpu;
        var text = TextSystem.CreateDefault();
        using var target = new OffscreenTarget(device, Side, Side);
        using var renderer = new SceneRenderer(device, OffscreenTarget.Format, text) { StorageLimit = 64UL << 20 };
        var seen = new List<GpuError>();
        void Note(GpuError e) => seen.Add(e);
        device.Error += Note;
        try
        {
            var large = Quads(Many);
            var refused = renderer.Render(large, target.Texture, target.View, wait: true);
            var again = renderer.Render(large, target.Texture, target.View, wait: true);

            refused.Errors.Should().Be(1);
            again.Errors.Should().Be(0, "a scene still too large is reported once until a frame fits");
            seen.Should().ContainSingle().Which.Kind.Should().Be(GpuErrorKind.SceneTooLarge);
            seen[0].Message.Should().Contain(Many.ToString(System.Globalization.CultureInfo.InvariantCulture) + " quads");
            Middle(target.ReadPixels()).Should().NotBe(((byte)255, (byte)0, (byte)0), "the refused frame draws nothing");

            var one = Quads(1);
            var drawn = renderer.Render(one, target.Texture, target.View, wait: true);

            drawn.Errors.Should().Be(0);
            drawn.DrawCalls.Should().BeGreaterThan(0);
            Middle(target.ReadPixels()).Should().Be(((byte)255, (byte)0, (byte)0));
            renderer.QuadBufferBytes.Should().BeLessThanOrEqualTo(64UL << 20);

            renderer.Render(large, target.Texture, target.View, wait: true).Errors.Should().Be(1, "after a frame that fit, a refusal is reported again");
        }
        finally
        {
            device.Error -= Note;
        }
    }

    [Fact]
    public void A_buffer_grown_for_a_large_frame_shrinks_after_a_run_of_small_ones()
    {
        var device = Gpu;
        var text = TextSystem.CreateDefault();
        using var target = new OffscreenTarget(device, Side, Side);
        using var renderer = new SceneRenderer(device, OffscreenTarget.Format, text);
        ulong initial = renderer.QuadBufferBytes;
        renderer.Render(Quads(100_000), target.Texture, target.View, wait: true);
        ulong grown = renderer.QuadBufferBytes;
        (grown > initial).Should().BeTrue();

        var one = Quads(1);
        for (int i = 0; i < 119; i++)
        {
            one.Begin(new Size(Side, Side));
            one.InsertQuad(new QuadPrim { Bounds = Whole, ContentMask = Whole, Background = Red });
            one.Finish();
            renderer.Render(one, target.Texture, target.View, wait: false);
        }

        renderer.QuadBufferBytes.Should().Be(grown, "a few small frames don't shrink it");
        renderer.Render(one, target.Texture, target.View, wait: true);

        renderer.QuadBufferBytes.Should().Be(initial);
        Middle(target.ReadPixels()).Should().Be(((byte)255, (byte)0, (byte)0), "the frame that shrank it uploads again and draws");
    }

    [Fact]
    public void A_lost_device_raises_its_event_once_and_later_frames_make_no_calls()
    {
        _ = Gpu;
        var text = TextSystem.CreateDefault();
        using var device = GpuContext.CreateHeadless();
        using var target = new OffscreenTarget(device, Side, Side);
        using var renderer = new SceneRenderer(device, OffscreenTarget.Format, text);
        var scene = Quads(1);
        renderer.Render(scene, target.Texture, target.View, wait: true).DrawCalls.Should().BeGreaterThan(0);
        var losses = new List<GpuDeviceLoss>();
        device.DeviceLost += losses.Add;

        var message = "Device lost for the test"u8;
        fixed (byte* bytes = message)
        {
            GpuContext.LostEntry(DeviceLostReason.Destroyed, bytes, (void*)device.CallbackId);
            GpuContext.LostEntry(DeviceLostReason.Destroyed, bytes, (void*)device.CallbackId);
        }

        losses.Should().ContainSingle().Which.Reason.Should().Be(GpuLossReason.Destroyed);
        device.IsLost.Should().BeTrue();
        int submitted = renderer.Submissions;
        renderer.Render(scene, target.Texture, target.View, wait: true).Should().Be(default(GpuFrameStats));
        renderer.Submissions.Should().Be(submitted);
        var reading = () => target.ReadPixels();
        reading.Should().Throw<InvalidOperationException>().WithMessage("Iodine: *lost*");
    }

    [Fact]
    public void A_wait_given_up_leaves_the_work_to_finish_and_a_GPU_that_never_does_is_replaced()
    {
        _ = Gpu;
        var text = TextSystem.CreateDefault();
        using var device = GpuContext.CreateHeadless();
        using var target = new OffscreenTarget(device, Side, Side);
        using var renderer = new SceneRenderer(device, OffscreenTarget.Format, text);
        device.Finish(0).Should().BeTrue("it has nothing to do");
        var scene = Quads(Many);
        renderer.Render(scene, target.Texture, target.View, wait: false);
        device.Finish(0).Should().BeFalse("a million quads take longer than that");
        device.IsLost.Should().BeFalse("the wait was only for so long");
        Middle(target.ReadPixels()).Should().Be(((byte)255, (byte)0, (byte)0), "reading waits for all of them");
        device.Finish(0).Should().BeTrue();

        var losses = new List<GpuDeviceLoss>();
        device.DeviceLost += losses.Add;
        device.Patience = 0;
        renderer.Render(scene, target.Texture, target.View, wait: true);

        losses.Should().ContainSingle().Which.Message.Should().Contain("not finished");
        var reading = () => target.ReadPixels();
        reading.Should().Throw<InvalidOperationException>().WithMessage("Iodine: *lost*");
    }

    /// <summary>
    /// One frame here takes a software driver on a fast machine 9 seconds. wgpu gives up on a device it frees after 5, so
    /// this ended the process on Linux. A frame of 8 by 8 pixels takes 2 seconds there, and only slow machines crashed.
    /// </summary>
    [Fact]
    public void A_GPU_let_go_of_while_it_works_is_left_to_finish()
    {
        const int large = 32;
        _ = Gpu;
        var text = TextSystem.CreateDefault();
        using (var device = GpuContext.CreateHeadless())
        {
            using var target = new OffscreenTarget(device, large, large);
            using var renderer = new SceneRenderer(device, OffscreenTarget.Format, text);
            renderer.Render(Quads(Many, large), target.Texture, target.View, wait: false);
            device.Patience = 0;
            device.WaitIdle();
            device.IsLost.Should().BeTrue("a million quads take longer than that");
        }

        using var next = GpuContext.CreateHeadless();
        using var other = new OffscreenTarget(next, Side, Side);
        using var draws = new SceneRenderer(next, OffscreenTarget.Format, text);
        draws.Render(Quads(1), other.Texture, other.View, wait: true).Errors.Should().Be(0);
        Middle(other.ReadPixels()).Should().Be(((byte)255, (byte)0, (byte)0));
        SpinWait.SpinUntil(() => GpuContext.ReleaseFinished() == 0, 60_000).Should().BeTrue("it is released once the GPU is done");
    }
}
