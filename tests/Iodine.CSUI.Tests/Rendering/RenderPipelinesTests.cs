using Iodine.CSUI.Rendering;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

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

    /// <summary>
    /// A level may be lost to rounding: the inside of a large box is a rectangle of its own, and what a gradient's pixels
    /// get by interpolating across it differs in the last bits from what they get across the whole box.
    /// </summary>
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

        int at = 0;
        while (at < expected.Length && Math.Abs(drawn[at] - expected[at]) <= 1)
        {
            at++;
        }

        at.Should().Be(expected.Length, $"seed {seed} differs first at x = {at / 4 % target.Width}, y = {at / 4 / target.Width}");
    }

    /// <summary>What lies under the glass may be a level off, as above, and glass makes colors up to twice as strong.</summary>
    [Theory]
    [MemberData(nameof(SeedsAndCurves))]
    public void Glass_drawn_in_parts_is_the_glass_drawn_whole(int seed, bool curves)
    {
        var text = TextSystem.CreateDefault();
        using var target = new OffscreenTarget(Gpu, (uint)PrimitiveScenes.Viewport.Width, (uint)PrimitiveScenes.Viewport.Height);
        using var parts = new SceneRenderer(Gpu, OffscreenTarget.Format, text);
        using var whole = new SceneRenderer(Gpu, OffscreenTarget.Format, text, shortcuts: false);
        var scene = new Scene();
        PrimitiveScenes.FillGlass(scene, text, seed, curves);

        var expected = Draw(whole, target, scene);
        var drawn = Draw(parts, target, scene);

        int at = 0;
        while (at < expected.Length && Math.Abs(drawn[at] - expected[at]) <= 2)
        {
            at++;
        }

        at.Should().Be(expected.Length, $"seed {seed} has {(at < drawn.Length ? drawn[at] : 0)} for {(at < drawn.Length ? expected[at] : 0)} at x = {at / 4 % target.Width}, y = {at / 4 / target.Width}");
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

    /// <summary>The set of pipelines a scene may need has all been made, by the first frame or by threads, and nothing of the other set.</summary>
    static void MadeOnly(RenderPipelines made, bool curves, bool other = false)
    {
        var all = Enumerable.Range((int)PipelineKind.Quad, PipelineKind.Backdrop - PipelineKind.Quad + 1).Select(static k => (PipelineKind)k)
            .Where(static k => k is not (PipelineKind.SpriteRed or PipelineKind.SpriteGreen or PipelineKind.SpriteBlue)).ToArray();
        SpinWait.SpinUntil(() => all.All(k => made.Has(k, curves)), TimeSpan.FromSeconds(20)).Should().BeTrue("all of its kind are made");
        all.Where(k => made.Has(k, !curves) && !other).Should().BeEmpty("nothing drawn needs them");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_app_makes_the_pipelines_its_corners_need_and_not_the_others(bool ahead)
    {
        _ = Gpu;
        var text = TextSystem.CreateDefault();
        foreach (bool curves in new[] { false, true })
        {
            using var context = GpuContext.CreateHeadless();
            context.MakesAhead = ahead;
            using var target = new OffscreenTarget(context, 64, 64);
            using var renderer = new SceneRenderer(context, OffscreenTarget.Format, text);
            var made = context.Pipelines(OffscreenTarget.Format, subpixel: false, shortcuts: true);
            var scene = new Scene();
            Fill(curves ? CornerCurve.Continuous : CornerCurve.Circular);
            Draw(renderer, target, scene);
            MadeOnly(made, curves);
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Threads_make_all_that_glass_alone_is_drawn_with_once_a_scene_has_some(bool curves)
    {
        _ = Gpu;
        PipelineKind[] parts = [PipelineKind.GlassShadow, PipelineKind.GlassEdge, PipelineKind.GlassMiddle];
        using var context = GpuContext.CreateHeadless();
        context.MakesAhead = true;
        using var target = new OffscreenTarget(context, 64, 64);
        using var renderer = new SceneRenderer(context, OffscreenTarget.Format, TextSystem.CreateDefault());
        var made = context.Pipelines(OffscreenTarget.Format, subpixel: false, shortcuts: true);
        var scene = new Scene();
        Fill(glass: false);
        Draw(renderer, target, scene);
        parts.Where(k => made.Has(k, curves)).Should().BeEmpty("an app without glass makes none of them");

        Fill(glass: true);
        Draw(renderer, target, scene);
        SpinWait.SpinUntil(() => parts.All(k => made.Has(k, curves)), TimeSpan.FromSeconds(20)).Should().BeTrue("clear glass has no shadow, but the next piece may");
        parts.Where(k => made.Has(k, !curves)).Should().BeEmpty("nothing drawn needs them");
        made.Has(PipelineKind.Glass, curves).Should().BeFalse("no pieces join");

        void Fill(bool glass)
        {
            scene.Begin(new Size(64, 64));
            scene.Curve = curves ? CornerCurve.Continuous : CornerCurve.Circular;
            var all = new Bounds(0, 0, 64, 64);
            scene.InsertQuad(new QuadPrim { Bounds = all, ContentMask = all, Background = Rgba.White, CornerRadii = Corners.All(9) });
            if (glass)
            {
                var shape = new QuadPrim { Bounds = new Bounds(8, 8, 48, 48), ContentMask = all, CornerRadii = Corners.All(9) };
                scene.InsertGlass(new GlassPrim { Shape = shape, Look = GlassLook.Clear, Scale = 1 }, 4);
            }

            scene.Finish();
        }
    }

    public static TheoryData<bool, string> WaysToHaveContinuousCorners => new()
    {
        { false, "theme" }, { true, "theme" }, { false, "root" }, { true, "root" }, { false, "provided" }, { true, "provided" },
    };

    [Theory]
    [MemberData(nameof(WaysToHaveContinuousCorners))]
    public void A_window_whose_first_scene_is_only_text_makes_the_pipelines_its_boxes_will_need(bool ahead, string way) => TestWindow.Run(() =>
    {
        _ = Gpu;
        using var context = GpuContext.CreateHeadless();
        context.MakesAhead = ahead;
        var text = TextSystem.CreateDefault();
        var open = Signal(false);
        var curved = Theme.Light with { CornerCurve = CornerCurve.Continuous };
        (Themes.LightTheme, Themes.Mode) = (way == "root" ? Theme.Light : way == "theme" ? curved : Theme.Light, ThemeMode.Light);
        using var host = new HeadlessHost(context, text, new Size(200, 200), 1) { ColorRange = ColorRange.High };
        var made = context.Pipelines(SceneRenderer.WideFormat, text.Atlas.BytesPerPixel == 4, shortcuts: true, ranged: true);
        using var w = SignalWindow.Mount(host, () => way == "provided" ? ProvideTheme(() => curved, Page) : way == "root" ? Page().CornerCurve(CornerCurve.Continuous) : Page());
        if (ahead)
        {
            SpinWait.SpinUntil(() => made.Has(PipelineKind.Quad, curves: true), TimeSpan.FromSeconds(20)).Should().BeTrue("threads begin before the first frame");
        }

        bool bothBegun = ahead && way != "theme";
        w.Draw();
        MadeOnly(made, curves: true, bothBegun);
        open.Value = true;
        w.Draw();
        MadeOnly(made, curves: true, bothBegun);

        Node Page() => Div().SizeFull().Children(Text("Loading"), Div().Show(() => open.Value, static () => Div().Size(100).Rounded(20).Bg(Rgba.White)));
    });

    [Fact]
    public void A_window_is_made_for_the_corners_of_the_theme_the_app_has_by_then() => TestWindow.Run(static () =>
    {
        CornerCurves.OfApp?.Invoke().Should().Be(CornerCurve.Circular);
        (Themes.LightTheme, Themes.Mode) = (Theme.Light with { CornerCurve = CornerCurve.Continuous }, ThemeMode.Light);
        CornerCurves.OfApp!().Should().Be(CornerCurve.Continuous);
    });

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
                made.Prepare(curves: i % 2 == 0);
                Thread.Sleep(i);
                made.Release();
                ((nint)made.Get(PipelineKind.Quad, curves: true)).Should().Be(0);
                made.Has(PipelineKind.Quad, curves: false).Should().BeFalse();
                made.Has(PipelineKind.Quad, curves: true).Should().BeFalse();
            }
        }

        context.ErrorCount.Should().Be(0);
    }
}
