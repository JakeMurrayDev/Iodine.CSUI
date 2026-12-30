using System.Numerics;

using Iodine.CSUI.Rendering;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What is drawn with colours sRGB doesn't have, read back from the GPU as it was drawn.</summary>
public class WideDrawingTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    const float Step = 1.2f / 255;
    static readonly Rgba P3Red = Rgba.P3(1, 0, 0), Black = Rgba.Hex(0x000000), White = Rgba.Hex(0xFFFFFF);
    static readonly ScreenColors Phone = new(true, 4, 8);

    GpuContext Gpu => gpu.Gpu ?? throw gpu.Missing();

    void Draw(ColorRange range, ScreenColors screen, Func<Node> app, Action<SignalWindow, HeadlessHost> then, int size = 60)
    {
        var device = Gpu;
        System.Runtime.ExceptionServices.ExceptionDispatchInfo? error = null;
        var t = new Thread(() =>
        {
            try
            {
                using var host = new HeadlessHost(device, TextSystem.CreateDefault(), new Size(size, size), 1) { ColorRange = range, ScreenColors = screen };
                using var w = SignalWindow.Mount(host, app);
                w.Draw();
                then(w, host);
            }
            catch (Exception e) { error = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e); }
        });
        t.Start();
        t.Join();
        error?.Throw();
    }

    static Vector3 At(HeadlessHost host, int x, int y)
    {
        var px = host.ReadColors();
        int i = (y * (int)host.LogicalSize.Width + x) * 4;
        return new((float)px[i], (float)px[i + 1], (float)px[i + 2]);
    }

    static void Near(Rgba expected, Vector3 actual, float tolerance = Step) =>
        (MathF.Abs(expected.R - actual.X) <= tolerance && MathF.Abs(expected.G - actual.Y) <= tolerance && MathF.Abs(expected.B - actual.Z) <= tolerance)
            .Should().BeTrue($"expected {expected}, got {actual}");

    [Fact]
    public void A_wide_window_draws_p3s_red_and_a_standard_one_srgbs()
    {
        Draw(ColorRange.Wide, Phone, () => Div().SizeFull().Bg(P3Red), (_, host) =>
        {
            Near(P3Red, At(host, 30, 30));
            host.ReadPixels().AsSpan(0, 4).ToArray().Should().Equal([255, 0, 0, 255], "the nearest color sRGB has");
        });
        Draw(ColorRange.Standard, Phone, () => Div().SizeFull().Bg(P3Red), (_, host) => host.ReadPixels().AsSpan(0, 4).ToArray().Should().Equal([255, 0, 0, 255]));
        Draw(ColorRange.High, ScreenColors.Standard, () => Div().SizeFull().Bg(P3Red), (_, host) =>
            host.ReadPixels().AsSpan(0, 4).ToArray().Should().Equal([255, 0, 0, 255], "on a screen that shows no more than sRGB"));
    }

    [Fact]
    public void Light_above_white_goes_as_far_as_the_screen_and_past_that_is_dimmed_with_its_hue()
    {
        var orange = Rgba.Hex(0xFF9500);
        foreach (var (range, headroom, light) in new[] { (ColorRange.High, 4f, 3f), (ColorRange.High, 2f, 2f), (ColorRange.High, 1f, 1f), (ColorRange.Wide, 4f, 1f) })
        {
            Draw(range, new(true, headroom, 8), () => Div().SizeFull().Bg(orange.Brighten(3 / WideColor.Brightness(orange))), (_, host) =>
                Near(orange.Brighten(light / WideColor.Brightness(orange)), At(host, 30, 30), 0.004f));
        }

        Draw(ColorRange.High, new(false, 1, 1), () => Div().SizeFull().Bg(orange.Brighten(3)), (_, host) =>
        {
            var px = host.ReadPixels();
            var color = new Rgba(px[0] / 255f, px[1] / 255f, px[2] / 255f, 1);
            (WideColor.ToLinear(color.G) / WideColor.ToLinear(color.R)).Should().BeApproximately(WideColor.ToLinear(orange.G), 0.02f, "it is orange in 8 bits too, not yellow");
        });
    }

    [Fact]
    public void The_interface_stays_at_white_beside_something_brighter()
    {
        Draw(ColorRange.High, Phone, () => Div().SizeFull().Bg(White).Child(Div().Absolute().Left(0).Top(0).W(30).H(60).Bg(White.Brighten(4))), (_, host) =>
        {
            Near(White.Brighten(4), At(host, 10, 30), 0.004f);
            Near(White, At(host, 50, 30));
        });
    }

    [Fact]
    public void When_the_screens_headroom_changes_what_is_brighter_is_drawn_again()
    {
        Draw(ColorRange.High, new(true, 1, 8), () => Div().SizeFull().Bg(White.Brighten(3)), (w, host) =>
        {
            Near(White, At(host, 30, 30));
            w.Draw().Should().BeFalse("nothing changed");
            host.ScreenColors = new(true, 2, 8);
            w.Draw().Should().BeTrue();
            Near(White.Brighten(2), At(host, 30, 30), 0.004f);
            host.ScreenColors = new(true, 5, 8);
            w.Draw().Should().BeTrue();
            Near(White.Brighten(3), At(host, 30, 30), 0.004f);
        });
    }

    [Fact]
    public void Wide_colors_go_through_opacity_clips_gradients_shadows_borders_and_text()
    {
        var green = Rgba.P3(0, 1, 0);
        Draw(ColorRange.Wide, Phone, () => Div().SizeFull().Bg(White).Children(
            Div().Absolute().Left(0).Top(0).W(20).H(20).Opacity(0.5f).Child(Div().SizeFull().Bg(P3Red)),
            Div().Absolute().Left(20).Top(0).W(20).H(20).Rounded(6).OverflowHidden().Child(Div().SizeFull().Bg(P3Red)),
            Div().Absolute().Left(40).Top(0).W(20).H(20).Bg(Gradient.Linear(90, P3Red, green)),
            Div().Absolute().Left(0).Top(20).W(20).H(20).Border(8).BorderColor(P3Red),
            Div().Absolute().Left(20).Top(20).W(20).H(20).BackdropBlur(2).Bg(P3Red),
            Div().Absolute().Left(0).Top(40).W(60).H(20).Bg(P3Red).Child(Div().Absolute().Left(20).Top(0).W(40).H(20).BackdropBlur(3))), (_, host) =>
        {
            Near(new Rgba((P3Red.R + 1) / 2, (P3Red.G + 1) / 2, (P3Red.B + 1) / 2, 1), At(host, 10, 10));
            Near(P3Red, At(host, 30, 10));
            Near(new Rgba((P3Red.R + green.R) / 2, (P3Red.G + green.G) / 2, (P3Red.B + green.B) / 2, 1), At(host, 50, 10), 0.05f);
            Near(P3Red, At(host, 3, 30));
            Near(White, At(host, 10, 30));
            Near(P3Red, At(host, 30, 30));
            Near(P3Red, At(host, 45, 50));
        });
    }

    [Fact]
    public void Glyphs_take_a_wide_color()
    {
        Draw(ColorRange.Wide, Phone, () => Div().SizeFull().Bg(Black).Child(Text("■■■").TextSize(60).TextColor(P3Red)), (_, host) =>
        {
            var px = host.ReadColors();
            float most = 0;
            for (int i = 0; i < px.Length; i += 4)
            {
                most = MathF.Max(most, (float)px[i]);
            }

            most.Should().BeApproximately(P3Red.R, Step);
        });
    }

    [Fact]
    public void Drawn_glass_over_wide_colors_stays_within_srgb()
    {
        Draw(ColorRange.High, Phone, () => Div().SizeFull().Bg(White.Brighten(4)).Child(Div().Absolute().Left(10).Top(10).W(40).H(40).Glass()), (_, host) =>
        {
            var c = At(host, 30, 30);
            (c.X is >= 0 and <= 1.001f && c.Y is >= 0 and <= 1.001f && c.Z is >= 0 and <= 1.001f).Should().BeTrue($"it was {c}");
        });
    }

    public static TheoryData<int, bool> SeedsAndCurves
    {
        get
        {
            var all = new TheoryData<int, bool>();
            foreach (var seed in FuzzSeeds.Range(20))
            {
                all.Add(seed.Data, false);
                all.Add(seed.Data, true);
            }

            return all;
        }
    }

    [Theory]
    [MemberData(nameof(SeedsAndCurves))]
    public void What_srgb_has_looks_the_same_in_a_window_that_shows_more(int seed, bool curves)
    {
        var text = TextSystem.CreateDefault();
        var (width, height) = ((uint)PrimitiveScenes.Viewport.Width, (uint)PrimitiveScenes.Viewport.Height);
        using var plain = new OffscreenTarget(Gpu, width, height);
        using var wide = new OffscreenTarget(Gpu, width, height, SceneRenderer.WideFormat);
        using var standard = new SceneRenderer(Gpu, OffscreenTarget.Format, text);
        using var ranged = new SceneRenderer(Gpu, OffscreenTarget.Format, text, ranged: true);
        var scene = new Scene();
        PrimitiveScenes.Fill(scene, text, seed, curves);

        Render(standard, scene, plain);
        var expected = plain.ReadPixels();
        Render(ranged, scene, plain);
        Off(expected, plain.ReadPixels()).Should().BeLessThanOrEqualTo(1);
        ranged.Brightest.Should().Be(1);
        ranged.Retarget(SceneRenderer.WideFormat, ranged: true);
        Render(ranged, scene, wide);
        Off(expected, wide.ReadPixels()).Should().BeLessThanOrEqualTo(6, "8 bits round at every layer drawn over another, and floats don't");
    }

    static unsafe void Render(SceneRenderer renderer, Scene scene, OffscreenTarget target) =>
        renderer.Render(scene, target.Texture, target.View, wait: true).Errors.Should().Be(0);

    static int Off(byte[] a, byte[] b)
    {
        int most = 0;
        for (int i = 0; i < a.Length; i++)
        {
            most = Math.Max(most, Math.Abs(a[i] - b[i]));
        }

        return most;
    }

    [Fact]
    public void A_window_that_starts_and_stops_showing_more_keeps_its_images_and_glyphs()
    {
        var image = ImageData.FromRgba(2, 2, [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 255, 255, 255, 255], premultiplied: true);
        Draw(ColorRange.Standard, Phone, () => Div().SizeFull().Bg(White).Children(Text("Words"), Image(image).W(20).H(20), Div().W(20).H(20).BackdropBlur(2)), (w, host) =>
        {
            var before = host.ReadPixels();
            foreach (var range in new[] { ColorRange.High, ColorRange.Standard, ColorRange.Wide, ColorRange.Standard })
            {
                host.ColorRange = range;
                w.Draw().Should().BeTrue();
                Off(before, host.ReadPixels()).Should().BeLessThanOrEqualTo(range == ColorRange.Standard ? 0 : 1);
            }
        });
    }

    [Fact]
    public void A_part_of_a_wide_picture_is_read_in_8_bits()
    {
        using var host = new HeadlessHost(Gpu, TextSystem.CreateDefault(), new Size(100, 40), 1) { ColorRange = ColorRange.High, ScreenColors = Phone };
        using var w = SignalWindow.Mount(host, () => Div().SizeFull().Bg(Rgba.Hex(0x0000FF)).Child(
            Div().Absolute().Left(30).Top(10).W(5).H(4).Bg(White.Brighten(3))));
        w.Draw();
        var part = new byte[7 * 6 * 4];
        host.ReadPixels(29, 9, 7, 6, part);

        part.AsSpan(0, 4).ToArray().Should().Equal(0, 0, 255, 255);
        part.AsSpan((1 * 7 + 1) * 4, 4).ToArray().Should().Equal(255, 255, 255, 255);
        part.AsSpan((4 * 7 + 5) * 4, 4).ToArray().Should().Equal(255, 255, 255, 255);
        part.AsSpan((5 * 7 + 6) * 4, 4).ToArray().Should().Equal(0, 0, 255, 255);
    }

    [Fact]
    public void A_wide_window_draws_again_on_a_new_device()
    {
        _ = Gpu;
        using var device = GpuContext.CreateHeadless();
        using var host = new HeadlessHost(device, TextSystem.CreateDefault(), new Size(20, 20), 1) { ColorRange = ColorRange.High, ScreenColors = Phone };
        using var w = SignalWindow.Mount(host, () => Div().SizeFull().Bg(White.Brighten(3)));
        w.Draw();
        device.Lose(GpuLossReason.Unknown, "Lost on purpose.");
        w.Draw();
        Near(White.Brighten(3), At(host, 10, 10), 0.004f);
    }

    [Fact]
    public void Frames_that_change_a_wide_color_allocate_nothing()
    {
        var device = Gpu;
        TestAllocations(device).Should().Be(0);

        static long TestAllocations(GpuContext device)
        {
            using var host = new HeadlessHost(device, TextSystem.CreateDefault(), new Size(100, 100), 1) { ColorRange = ColorRange.High, ScreenColors = Phone };
            var light = new Signal<float>(1);
            using var w = SignalWindow.Mount(host, () =>
            {
                var panel = Div().SizeFull();
                return panel.Bg(() => panel.ScreenColors().Headroom > 2 ? P3Red.Brighten(light.Value) : White);
            });
            for (int i = 0; i < 200; i++)
            {
                Frame(i);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                Frame(i);
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;

            void Frame(int i)
            {
                light.Value = 1 + i % 7;
                host.ScreenColors = new(true, 1 + i % 5, 8);
                w.Draw();
            }
        }
    }

    /// <summary>The same boxes, border, gradient, glow, glyphs and glass in one color.</summary>
    static Node Painted(Rgba c) => Div().SizeFull().Bg(Black).Children(
        Div().Absolute().Left(0).Top(0).Size(20).Bg(c),
        Div().Absolute().Left(20).Top(0).Size(20).Border(6).BorderColor(c),
        Div().Absolute().Left(40).Top(0).Size(20).Bg(Gradient.Linear(90, c, Black, c)),
        Div().Absolute().Left(10).Top(30).Size(8).Shadow(new BoxShadow(c, default, 8, 0)),
        Div().Absolute().Left(30).Top(20).Child(Text("■").TextSize(30).TextColor(c)),
        Div().Absolute().Left(40).Top(40).Size(20).Glass(Glass.Regular with { Tint = c }));

    [Theory]
    [InlineData(1f)]
    [InlineData(0.5f)]
    [InlineData(0.1f)]
    public void Something_brighter_than_white_is_white_in_a_window_that_asked_for_nothing_however_clear(float alpha)
    {
        byte[] white = [], bright = [], wide = [], red = [];
        Draw(ColorRange.Standard, Phone, () => Painted(White with { A = alpha }), (_, host) => white = host.ReadPixels());
        Draw(ColorRange.Standard, Phone, () => Painted(White.Brighten(4) with { A = alpha }), (_, host) => bright = host.ReadPixels());
        int rounding = alpha == 1 ? 0 : 1;
        Off(white, bright).Should().BeLessThanOrEqualTo(rounding, "a wide color keeps its alpha in 7 bits");
        Draw(ColorRange.Standard, Phone, () => Painted(Rgba.Hex(0xFF0000) with { A = alpha }), (_, host) => red = host.ReadPixels());
        Draw(ColorRange.Standard, Phone, () => Painted(P3Red with { A = alpha }), (_, host) => wide = host.ReadPixels());
        Off(red, wide).Should().BeLessThanOrEqualTo(rounding);
    }

    [Fact]
    public void A_color_of_display_p3_asks_for_no_light_above_white()
    {
        var most = 0f;
        for (int i = 0; i < 27; i++)
        {
            var c = Rgba.P3(i % 3 / 2f, i / 3 % 3 / 2f, i / 9 / 2f);
            most = MathF.Max(most, Brightest(c, Black));
            most = MathF.Max(most, Brightest(Black, c));
        }

        most.Should().Be(1);
        Brightest(White.Brighten(1.1f), Black).Should().BeApproximately(1.1f, 0.001f);
    }

    [Fact]
    public void A_background_brighter_than_white_is_counted_and_dimmed_as_a_box_is()
    {
        var orange = Rgba.Hex(0xFF8800).Brighten(4);
        foreach (var screen in new[] { new ScreenColors(true, 1, 8), new(true, 2, 8), Phone, ScreenColors.Standard })
        {
            Vector3 box = default, back = default;
            Draw(ColorRange.High, screen, () => Div().SizeFull().Bg(orange), (_, host) => box = At(host, 30, 30));
            Draw(ColorRange.High, screen, () => Div(), (w, host) =>
            {
                ((IRenderHost)host).SetBackground(orange);
                w.Draw().Should().BeTrue();
                back = At(host, 30, 30);
            });
            Near(new Rgba(box.X, box.Y, box.Z, 1), back, 0.004f);
        }

        Brightest(Black, orange).Should().BeApproximately(WideColor.Brightness(orange), 0.001f);
        Brightest(orange, Black).Should().BeApproximately(WideColor.Brightness(orange), 0.001f);
    }

    /// <summary>How bright the renderer takes a box over a background to be, when the background came last and nothing else changed.</summary>
    float Brightest(Rgba box, Rgba background)
    {
        using var target = new OffscreenTarget(Gpu, 8, 8, SceneRenderer.WideFormat);
        using var renderer = new SceneRenderer(Gpu, SceneRenderer.WideFormat, TextSystem.CreateDefault(), ranged: true) { ClearColor = Black };
        var scene = new Scene();
        scene.Begin(new Size(8, 8));
        scene.InsertQuad(new QuadPrim { Bounds = new Bounds(0, 0, 4, 8), ContentMask = new Bounds(0, 0, 8, 8), Background = box });
        scene.Finish();
        Render(renderer, scene, target);
        renderer.ClearColor = background;
        Render(renderer, scene, target);
        return renderer.Brightest;
    }
}
