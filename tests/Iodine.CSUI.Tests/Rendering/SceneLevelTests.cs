using Iodine.CSUI.Rendering;

namespace Iodine.CSUI.Tests;

/// <summary>The levels a scene is drawn in where the system's own views lie between what it draws.</summary>
public class SceneLevelTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Bounds Whole = new(0, 0, 400, 400);
    static readonly Rgba Red = Rgba.Hex(0xFF0000), Green = Rgba.Hex(0x00FF00), Blue = Rgba.Hex(0x0000FF);

    static Scene Begun()
    {
        var scene = new Scene();
        scene.Begin(new Size(400, 400));
        return scene;
    }

    static int Quad(Scene scene, float x, float y, float side, Rgba color) =>
        scene.InsertQuad(new QuadPrim { Bounds = new Bounds(x, y, side, side), ContentMask = Whole, Background = color });

    static NativeItem View(Scene scene, float x, float y, float side, NativeItem? group = null)
    {
        var item = NativeItem.Glass();
        scene.InsertNative(item, new Bounds(x, y, side, side), Whole, default, group).Should().BeTrue();
        return item;
    }

    /// <summary>The colors of the quads each level draws, in draw order.</summary>
    static Rgba[][] Levels(Scene scene)
    {
        var levels = new Rgba[scene.LevelCount][];
        for (int level = 0; level < levels.Length; level++)
        {
            var colors = new List<Rgba>();
            for (int i = scene.LevelStart(level); i < scene.LevelStart(level + 1); i++)
            {
                var batch = scene.Batches[i];
                batch.Kind.Should().Be(PrimitiveKind.Quad);
                colors.AddRange(scene.SortedQuads[batch.Start..(batch.Start + batch.Count)].Select(static q => q.Background));
            }

            levels[level] = [.. colors];
            scene.LevelDraws(level).Should().Be(colors.Count > 0);
        }

        return levels;
    }

    [Fact]
    public void A_scene_with_none_of_the_systems_views_has_one_level()
    {
        var scene = Begun();
        Quad(scene, 0, 0, 100, Red);
        Quad(scene, 50, 0, 100, Green);
        scene.Finish();
        scene.LevelCount.Should().Be(1);
        Levels(scene).Should().BeEquivalentTo([new[] { Red, Green }], static o => o.WithStrictOrdering());
    }

    [Fact]
    public void Only_what_lies_over_a_view_and_came_after_it_is_drawn_above_it()
    {
        var scene = Begun();
        Quad(scene, 0, 0, 100, Red);
        View(scene, 0, 0, 100);
        Quad(scene, 50, 50, 100, Green);
        Quad(scene, 300, 300, 50, Blue);
        scene.Finish();
        scene.Natives[0].Level.Should().Be(1);
        Levels(scene).Should().BeEquivalentTo([new[] { Red, Blue }, [Green]], static o => o.WithStrictOrdering());
    }

    [Fact]
    public void A_view_nothing_lies_over_needs_nothing_drawn_above_it()
    {
        var scene = Begun();
        Quad(scene, 0, 0, 100, Red);
        View(scene, 0, 0, 100);
        scene.Finish();
        (scene.LevelCount, scene.LevelDraws(1)).Should().Be((2, false));
        scene.Begin(new Size(400, 400));
        scene.Finish();
        (scene.LevelCount, scene.Natives.Length).Should().Be((1, 0), "the next frame starts anew");
    }

    [Fact]
    public void Views_share_a_level_unless_one_lies_over_what_is_drawn_above_another()
    {
        var scene = Begun();
        var first = View(scene, 0, 0, 100);
        Quad(scene, 0, 0, 50, Red);
        var beside = View(scene, 200, 0, 100);
        Quad(scene, 200, 0, 50, Green);
        var over = View(scene, 25, 25, 50);
        Quad(scene, 25, 25, 10, Blue);
        scene.Finish();
        scene.Natives.ToArray().Select(static n => (n.Item, n.Level)).Should().Equal((first, 1), (beside, 1), (over, 2));
        Levels(scene).Should().BeEquivalentTo([[], new[] { Red, Green }, [Blue]], static o => o.WithStrictOrdering());
    }

    [Fact]
    public void What_a_group_of_glass_or_a_live_layer_lifts_shares_a_level_if_it_meets_nothing()
    {
        var scene = Begun();
        View(scene, 0, 0, 100);
        Quad(scene, 0, 0, 50, Red);
        scene.BeginGlassGroup(20);
        var holder = NativeItem.GlassGroup(20);
        View(scene, 200, 0, 50, holder);
        Quad(scene, 200, 0, 20, Green);
        View(scene, 260, 0, 50, holder);
        scene.EndGlassGroup();
        View(scene, 0, 200, 100);
        Quad(scene, 0, 200, 50, Blue);
        scene.Finish();
        Levels(scene).Should().BeEquivalentTo([[], new[] { Red, Green, Blue }], static o => o.WithStrictOrdering());
        scene.Natives.ToArray().Should().OnlyContain(static n => n.Level == 1);
    }

    [Fact]
    public void A_group_lies_together_under_what_it_holds()
    {
        var scene = Begun();
        Quad(scene, 0, 0, 200, Red);
        scene.BeginGlassGroup(20);
        var holder = NativeItem.GlassGroup(20);
        View(scene, 0, 0, 100, holder);
        Quad(scene, 0, 0, 100, Green);
        View(scene, 50, 0, 100, holder);
        scene.EndGlassGroup();
        scene.Finish();
        scene.Natives.ToArray().Should().OnlyContain(n => n.Level == 1 && n.Group == holder);
        Levels(scene).Should().BeEquivalentTo([new[] { Red }, [Green]], static o => o.WithStrictOrdering());
    }

    [Fact]
    public void A_view_in_a_live_layer_may_come_to_lie_over_anything()
    {
        var scene = Begun();
        View(scene, 0, 0, 100);
        Quad(scene, 0, 0, 50, Red);
        scene.PushLayer(System.Numerics.Matrix3x2.Identity, 1, live: true);
        var moves = View(scene, 200, 200, 50);
        scene.PopLayer();
        scene.Finish();
        scene.Natives.ToArray().Single(n => n.Item == moves).Level.Should().Be(2);
    }

    [Fact]
    public void A_live_layer_that_stays_where_it_is_shares_a_level_with_what_is_around_it()
    {
        var scene = Begun();
        View(scene, 0, 0, 100);
        Quad(scene, 0, 0, 50, Red);
        scene.PushLayer(System.Numerics.Matrix3x2.Identity, 1, live: true, stays: true);
        View(scene, 200, 200, 50);
        Quad(scene, 200, 200, 20, Green);
        scene.PopLayer();
        Quad(scene, 300, 0, 50, Blue);
        scene.Finish();
        Levels(scene).Should().BeEquivalentTo([new[] { Blue }, [Red, Green]], static o => o.WithStrictOrdering());
    }

    [Fact]
    public void Glass_above_a_view_makes_its_level_and_those_under_it_readable()
    {
        var scene = Begun();
        Quad(scene, 0, 0, 200, Red);
        View(scene, 0, 0, 100);
        scene.InsertGlass(new GlassPrim { Shape = new QuadPrim { Bounds = new Bounds(20, 20, 50, 50), ContentMask = Whole }, Scale = 1 }, 10);
        scene.Finish();
        (scene.LevelCount, scene.LevelReads(0), scene.LevelReads(1)).Should().Be((2, true, true));
    }

    [Fact]
    public void A_view_that_is_clipped_away_is_not_in_the_scene()
    {
        var scene = Begun();
        scene.InsertNative(NativeItem.Glass(), new Bounds(0, 0, 50, 50), new Bounds(100, 100, 50, 50), default).Should().BeFalse();
        scene.Finish();
        (scene.LevelCount, scene.Natives.Length).Should().Be((1, 0));
    }

    /// <summary>The sort counted the orders up to as many as it had primitives, and a few quads drawn over many glyphs have higher ones.</summary>
    [Fact]
    public void A_few_quads_over_a_deep_pile_of_something_else_sort_into_draw_order()
    {
        var scene = Begun();
        for (int i = 0; i < 400; i++)
        {
            scene.InsertShadow(new ShadowPrim { Bounds = new Bounds(0, 0, 50, 50), ContentMask = Whole, Color = Red });
        }

        Quad(scene, 0, 0, 50, Green);
        Quad(scene, 300, 300, 50, Blue);
        scene.Finish();
        scene.SortedQuads[..2].Select(static q => q.Background).Should().Equal(Blue, Green);
    }

    /// <summary>The system shows its views between the levels' targets, so what lies over one must be on a target of its own and nowhere else.</summary>
    [Fact]
    public unsafe void Each_level_is_drawn_into_its_own_target_and_the_rest_of_that_is_clear()
    {
        if (gpu.Gpu == null)
        {
            throw gpu.Missing();
        }

        var scene = new Scene();
        scene.Begin(new Size(64, 64));
        Quad(scene, 0, 0, 64, Red);
        View(scene, 0, 0, 32);
        Quad(scene, 8, 8, 16, Green);
        scene.Finish();
        using var below = new OffscreenTarget(gpu.Gpu, 64, 64);
        using var above = new OffscreenTarget(gpu.Gpu, 64, 64);
        using var renderer = new SceneRenderer(gpu.Gpu, OffscreenTarget.Format, TextSystem.CreateDefault());
        var targets = stackalloc SceneTarget[2];
        targets[0] = new SceneTarget { Texture = below.Texture, View = below.View };
        targets[1] = new SceneTarget { Texture = above.Texture, View = above.View };
        renderer.Render(scene, targets, 2, wait: true).Errors.Should().Be(0);
        (byte[] low, byte[] high) = (below.ReadPixels(), above.ReadPixels());
        At(low, 16, 16).Should().Be((255, 0, 0, 255), "the quad over the view is on the other target");
        At(high, 16, 16).Should().Be((0, 255, 0, 255));
        At(high, 40, 40).Should().Be((0, 0, 0, 0), "the view and what is under it show through");

        renderer.Render(scene, targets, 1, wait: true).Errors.Should().Be(0);
        At(below.ReadPixels(), 16, 16).Should().Be((0, 255, 0, 255), "without a target of its own a level goes into the one before it");

        static (int R, int G, int B, int A) At(byte[] px, int x, int y) => (px[(y * 64 + x) * 4], px[(y * 64 + x) * 4 + 1], px[(y * 64 + x) * 4 + 2], px[(y * 64 + x) * 4 + 3]);
    }

    /// <summary>Glass above a view bends what the framework drew under it, whichever target that is on.</summary>
    [Fact]
    public unsafe void Glass_over_a_view_shows_what_is_drawn_on_every_target_under_it()
    {
        if (gpu.Gpu == null)
        {
            throw gpu.Missing();
        }

        var scene = new Scene();
        scene.Begin(new Size(64, 64));
        Quad(scene, 0, 0, 64, Blue);
        View(scene, 0, 0, 16);
        Quad(scene, 0, 0, 4, Red);
        scene.InsertGlass(new GlassPrim { Shape = new QuadPrim { Bounds = new Bounds(8, 8, 48, 48), ContentMask = new Bounds(0, 0, 64, 64) }, Look = GlassLook.Clear, Scale = 1 }, 10);
        scene.Finish();
        scene.LevelCount.Should().Be(2);
        using var below = new OffscreenTarget(gpu.Gpu, 64, 64);
        using var above = new OffscreenTarget(gpu.Gpu, 64, 64);
        using var renderer = new SceneRenderer(gpu.Gpu, OffscreenTarget.Format, TextSystem.CreateDefault());
        var targets = stackalloc SceneTarget[2];
        targets[0] = new SceneTarget { Texture = below.Texture, View = below.View };
        targets[1] = new SceneTarget { Texture = above.Texture, View = above.View };
        renderer.Render(scene, targets, 2, wait: true).Errors.Should().Be(0);
        var px = above.ReadPixels();
        int at = (32 * 64 + 32) * 4;
        ((int)px[at + 2]).Should().BeGreaterThan(200, "the blue is on the target below");
        ((int)px[at + 3]).Should().Be(255);
    }

    [Fact]
    public unsafe void Drawing_levels_into_their_targets_allocates_nothing()
    {
        if (gpu.Gpu == null)
        {
            throw gpu.Missing();
        }

        using var below = new OffscreenTarget(gpu.Gpu, 64, 64);
        using var above = new OffscreenTarget(gpu.Gpu, 64, 64);
        using var renderer = new SceneRenderer(gpu.Gpu, OffscreenTarget.Format, TextSystem.CreateDefault());
        var targets = stackalloc SceneTarget[2];
        targets[0] = new SceneTarget { Texture = below.Texture, View = below.View };
        targets[1] = new SceneTarget { Texture = above.Texture, View = above.View };
        var scene = new Scene();
        var view = NativeItem.Glass();
        long before = 0;
        for (int i = 0; i < 60; i++)
        {
            if (i == 40)
            {
                before = GC.GetAllocatedBytesForCurrentThread();
            }

            scene.Begin(new Size(64, 64));
            Quad(scene, 0, 0, 64, Red);
            scene.InsertNative(view, new Bounds(0, 0, 32 + i % 4, 32), Whole, default, null);
            Quad(scene, 8, 8, 16, Green);
            scene.InsertGlass(new GlassPrim { Shape = new QuadPrim { Bounds = new Bounds(10, 10, 40, 40), ContentMask = Whole }, Scale = 1 }, 10);
            scene.Finish();
            renderer.Render(scene, targets, 2, wait: true);
        }

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().Be(0);
    }
}
