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

    public static TheoryData<int, bool> SeedsAndCurves
    {
        get
        {
            var all = new TheoryData<int, bool>();
            foreach (var seed in Seeds)
            {
                all.Add(seed.Data, false);
                all.Add(seed.Data, true);
            }

            return all;
        }
    }

    [Theory]
    [MemberData(nameof(SeedsAndCurves))]
    public void The_shaders_shortcuts_change_no_pixel(int seed, bool curves)
    {
        var text = TextSystem.CreateDefault();
        using var target = new OffscreenTarget(Gpu, (uint)PrimitiveScenes.Viewport.Width, (uint)PrimitiveScenes.Viewport.Height);
        using var quick = new SceneRenderer(Gpu, OffscreenTarget.Format, text);
        using var full = new SceneRenderer(Gpu, OffscreenTarget.Format, text, shortcuts: false);
        var scene = new Scene();
        PrimitiveScenes.Fill(scene, text, seed, curves);
        scene.HasCurves.Should().Be(curves);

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

    public static TheoryData<int, bool> SeedsAndRanges => SeedsAndCurves;

    [Theory]
    [MemberData(nameof(SeedsAndRanges))]
    public void Shaders_with_continuous_corners_draw_a_scene_without_one_the_same(int seed, bool ranged)
    {
        var text = TextSystem.CreateDefault();
        using var target = new OffscreenTarget(Gpu, (uint)PrimitiveScenes.Viewport.Width, (uint)PrimitiveScenes.Viewport.Height);
        using var renderer = new SceneRenderer(Gpu, OffscreenTarget.Format, text, ranged: ranged);
        var scene = new Scene();
        PrimitiveScenes.Fill(scene, text, seed, wide: ranged);
        scene.HasCurves.Should().BeFalse();
        var expected = Draw(renderer, target, scene);
        scene.HasCurves = true;
        var drawn = Draw(renderer, target, scene);

        int rounding = Gpu.AdapterType == "Cpu" ? 0 : 1;
        int at = 0;
        while (at < expected.Length && Math.Abs(drawn[at] - expected[at]) <= rounding)
        {
            at++;
        }

        at.Should().Be(expected.Length, $"seed {seed} differs first at x = {at / 4 % target.Width}, y = {at / 4 / target.Width}");
    }

    [Fact]
    public void An_app_makes_the_pipelines_its_corners_need_and_not_the_others()
    {
        _ = Gpu;
        var text = TextSystem.CreateDefault();
        foreach (bool curves in new[] { false, true })
        {
            using var context = GpuContext.CreateHeadless();
            using var target = new OffscreenTarget(context, 64, 64);
            using var renderer = new SceneRenderer(context, OffscreenTarget.Format, text);
            var made = context.Pipelines(OffscreenTarget.Format, subpixel: false, shortcuts: true);
            var scene = new Scene();
            Fill(curves ? CornerCurve.Continuous : CornerCurve.Circular);
            Draw(renderer, target, scene);
            made.Has(PipelineKind.Quad, curves).Should().BeTrue();
            made.Has(PipelineKind.Sprite, curves).Should().BeTrue("the first scene has all of its kind made");
            if (!OperatingSystem.IsLinux())
            {
                made.Has(PipelineKind.Quad, !curves).Should().BeFalse();
            }

            Fill(curves ? CornerCurve.Circular : CornerCurve.Continuous);
            Draw(renderer, target, scene);
            made.Has(PipelineKind.Quad, !curves).Should().BeTrue();

            void Fill(CornerCurve curve)
            {
                scene.Begin(new Size(64, 64));
                scene.Curve = curve;
                var all = new Bounds(0, 0, 64, 64);
                scene.InsertQuad(new QuadPrim { Bounds = all, ContentMask = all, Background = Rgba.White, CornerRadii = Corners.All(9) });
                scene.Finish();
            }
        }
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
        ((nint)first.Get(PipelineKind.Quad, curves: false)).Should().NotBe(0);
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
        ((nint)lost.Get(PipelineKind.Quad, curves: false)).Should().NotBe(0, "a renderer still holds the lost device");
        renderer.Dispose();
        ((nint)lost.Get(PipelineKind.Quad, curves: false)).Should().Be(0);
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
            ((nint)made.Get(PipelineKind.Image, curves: false)).Should().Be(0, "they are released");
            errors.Should().BeEmpty();
        }
    }

    [Fact]
    public void Pipelines_are_released_while_threads_make_them_ahead_on_every_platform()
    {
        _ = Gpu;
        using var context = GpuContext.CreateHeadless();
        foreach (bool ranged in new[] { false, true })
        {
            for (int i = 0; i < 6; i++)
            {
                var made = new RenderPipelines(context.Api, context.Device, OffscreenTarget.Format, subpixel: true, shortcuts: true, ranged, ahead: true);
                Thread.Sleep(i);
                made.Release();
                ((nint)made.Get(PipelineKind.Quad, curves: true)).Should().Be(0);
                made.Has(PipelineKind.Quad, curves: false).Should().BeFalse();
            }
        }

        context.ErrorCount.Should().Be(0);
    }
}
