using Iodine.CSUI.Rendering;

namespace Iodine.CSUI.Tests;

public unsafe class RenderPipelinesTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    GpuContext Gpu => gpu.Gpu ?? throw gpu.Missing();

    static byte[] Draw(SceneRenderer renderer, OffscreenTarget target, Scene scene)
    {
        renderer.Render(scene, target.Texture, target.View, wait: true).Errors.Should().Be(0);
        return target.ReadPixels();
    }

    public static TheoryData<int> Seeds => FuzzSeeds.Range(80);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void The_shaders_shortcuts_change_no_pixel(int seed)
    {
        var text = TextSystem.CreateDefault();
        using var target = new OffscreenTarget(Gpu, (uint)PrimitiveScenes.Viewport.Width, (uint)PrimitiveScenes.Viewport.Height);
        using var quick = new SceneRenderer(Gpu, OffscreenTarget.Format, text);
        using var full = new SceneRenderer(Gpu, OffscreenTarget.Format, text, shortcuts: false);
        var scene = new Scene();
        PrimitiveScenes.Fill(scene, text, seed);

        var expected = Draw(full, target, scene);
        var drawn = Draw(quick, target, scene);

        int rounding = Gpu.AdapterType == "Cpu" ? 0 : 1;
        int at = 0;
        while (at < expected.Length && Math.Abs(drawn[at] - expected[at]) <= rounding)
        {
            at++;
        }

        at.Should().Be(expected.Length, $"seed {seed} differs first at x = {at / 4 % target.Width}, y = {at / 4 / target.Width}");
    }

    [Fact]
    public void Renderers_of_one_device_and_format_draw_with_the_same_pipelines()
    {
        _ = Gpu;
        using var context = GpuContext.CreateHeadless();
        var first = context.Pipelines(OffscreenTarget.Format, subpixel: false, shortcuts: true);

        context.Pipelines(OffscreenTarget.Format, subpixel: false, shortcuts: true).Should().BeSameAs(first);
        context.Pipelines(OffscreenTarget.Format, subpixel: true, shortcuts: true).Should().NotBeSameAs(first);
        context.Pipelines(Silk.NET.WebGPU.TextureFormat.Bgra8Unorm, subpixel: false, shortcuts: true).Should().NotBeSameAs(first);
        ((nint)first.Get(PipelineKind.Quad)).Should().NotBe(0);
    }

    [Fact]
    public void A_recovered_context_makes_its_pipelines_again_and_lets_go_of_the_lost_devices()
    {
        _ = Gpu;
        using var context = GpuContext.CreateHeadless();
        var text = TextSystem.CreateDefault();
        var renderer = new SceneRenderer(context, OffscreenTarget.Format, text);
        var lost = context.Pipelines(OffscreenTarget.Format, subpixel: false, shortcuts: true);
        context.Lose(GpuLossReason.Unknown, "Lost on purpose.");
        context.TryRecover(null).Should().BeTrue();

        context.Pipelines(OffscreenTarget.Format, subpixel: false, shortcuts: true).Should().NotBeSameAs(lost);
        ((nint)lost.Get(PipelineKind.Quad)).Should().NotBe(0, "a renderer still holds the lost device");
        renderer.Dispose();
        ((nint)lost.Get(PipelineKind.Quad)).Should().Be(0);
    }

    [Fact]
    public void A_context_disposed_while_its_pipelines_are_being_made_waits_for_them()
    {
        _ = Gpu;
        var text = TextSystem.CreateDefault();
        for (int i = 0; i < 12; i++)
        {
            var errors = new System.Collections.Concurrent.ConcurrentQueue<string>();
            var context = GpuContext.CreateHeadless();
            context.Error += e => errors.Enqueue(e.Message);
            var made = context.Pipelines(OffscreenTarget.Format, subpixel: false, shortcuts: true);
            new SceneRenderer(context, OffscreenTarget.Format, text).Dispose();
            context.Dispose();
            ((nint)made.Get(PipelineKind.Image)).Should().Be(0, "they are released");
            errors.Should().BeEmpty();
        }
    }
}
