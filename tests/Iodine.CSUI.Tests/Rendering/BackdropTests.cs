using System.Numerics;

using Iodine.CSUI.Rendering;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public class BackdropTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Rgba Black = Rgba.Hex(0x000000), White = Rgba.Hex(0xFFFFFF);

    byte[] Render(Func<Node> app, int width = 200, int height = 100)
    {
        if (gpu.Gpu == null)
        {
            throw gpu.Missing();
        }

        byte[]? pixels = null;
        var t = new Thread(() =>
        {
            using var host = new HeadlessHost(gpu.Gpu, TextSystem.CreateDefault(), new Size(width, height), 1f);
            using var w = SignalWindow.Mount(host, app);
            w.Draw();
            pixels = host.ReadPixels();
        });
        t.Start();
        t.Join();
        return pixels!;
    }

    static int Red(byte[] px, int x, int y, int width = 200) => px[(y * width + x) * 4];

    static Node Halves(params ReadOnlySpan<Node> over) => Div().SizeFull().Children(
        [Div().Absolute().Left(0).Top(0).W(100).H(100).Bg(Black), Div().Absolute().Left(100).Top(0).W(100).H(100).Bg(White), .. over]);

    static double Phi(double z) => 0.5 * (1 + Erf(z / Math.Sqrt(2)));

    static double Erf(double x)
    {
        double t = 1 / (1 + 0.3275911 * Math.Abs(x));
        double y = 1 - (((((1.061405429 * t - 1.453152027) * t) + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * Math.Exp(-x * x);
        return x >= 0 ? y : -y;
    }

    [Fact]
    public void A_panel_blurs_what_is_under_it_and_leaves_the_rest_sharp()
    {
        var px = Render(() => Halves(Div().Absolute().Left(40).Top(20).W(120).H(60).BackdropBlur(6)));
        Red(px, 99, 10).Should().BeLessThan(3);
        Red(px, 100, 10).Should().BeGreaterThan(252);
        for (int x = 70; x <= 130; x += 5)
        {
            double expected = 255 * Phi((x + 0.5 - 100) / 6.0);
            Red(px, x, 50).Should().BeCloseTo((int)Math.Round(expected), 3, $"x = {x}, a Gaussian of radius 6");
        }

        for (int x = 70; x < 130; x++)
        {
            Red(px, x + 1, 50).Should().BeGreaterThanOrEqualTo(Red(px, x, 50) - 1, $"the blurred edge rises steadily at x = {x}");
        }

        Red(px, 45, 50).Should().BeLessThan(6);
        Red(px, 155, 50).Should().BeGreaterThan(249);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(12)]
    [InlineData(24)]
    [InlineData(70)]
    public void The_blur_is_a_gaussian_of_its_radius_within_two_levels(int radius)
    {
        int width = Math.Max(200, 8 * radius + 40);
        var px = Render(() => Div().SizeFull().Children(
            Div().Absolute().Left(0).Top(0).W(width / 2).H(100).Bg(Black),
            Div().Absolute().Left(width / 2).Top(0).W(width / 2).H(100).Bg(White),
            Div().Absolute().Left(10).Top(20).W(width - 20).H(60).BackdropBlur(radius)), width);
        int edge = width / 2;
        for (int x = edge - 2 * radius; x <= edge + 2 * radius; x++)
        {
            double expected = 255 * Phi((x + 0.5 - edge) / radius);
            Red(px, x, 50, width).Should().BeCloseTo((int)Math.Round(expected), 2, $"x = {x}");
        }
    }

    [Fact]
    public void What_was_drawn_before_it_just_outside_its_box_bleeds_into_its_edge()
    {
        var px = Render(() => Div().SizeFull().Bg(Black).Children(
            Div().Absolute().Left(100).Top(0).W(100).H(100).Bg(Black),
            Div().Absolute().Left(100).Top(0).W(100).H(100).Bg(Black),
            Div().Absolute().Left(100).Top(0).W(100).H(100).Bg(Black),
            Div().Absolute().Left(100).Top(0).W(100).H(100).Bg(White),
            Div().Absolute().Left(30).Top(20).W(70).H(60).BackdropBlur(6)));
        Red(px, 95, 50).Should().BeCloseTo((int)Math.Round(255 * Phi((95.5 - 100) / 6)), 3, "the white beside the panel blurs into its edge");
        Red(px, 100, 50).Should().BeGreaterThan(252, "and stays sharp outside it");
    }

    [Fact]
    public void Its_rounded_corner_leaves_what_is_outside_it_sharp()
    {
        var px = Render(() => Halves(Div().Absolute().Left(95).Top(20).W(80).H(60).Rounded(16).BackdropBlur(6)));
        Red(px, 96, 21).Should().BeLessThan(3, "outside the rounded corner the black stays black");
        Red(px, 96, 50).Should().BeGreaterThan(30, "inside, the white beside it blurs in");
    }

    [Fact]
    public void Its_children_draw_sharp_over_the_blur_and_its_background_tints_it()
    {
        var px = Render(() => Halves(
            Div().Absolute().Left(20).Top(20).W(160).H(60).BackdropBlur(8).Bg(White.WithAlpha(0.5f)).Child(
                Div().Absolute().Left(10).Top(10).W(10).H(10).Bg(Black))));
        Red(px, 34, 34).Should().BeLessThan(3, "a child is drawn after the blur, sharp");
        Red(px, 60, 60).Should().BeCloseTo(128, 8, "far from the edge the blurred black is tinted half white");
        Red(px, 10, 10).Should().BeLessThan(3, "outside the panel nothing changes");
    }

    [Fact]
    public void A_panel_turned_and_moved_blurs_where_it_is_drawn()
    {
        var px = Render(() => Halves(Div().Absolute().Left(0).Top(20).W(120).H(60).BackdropBlur(6)
            .Transform(Transform.Translate(40, 0))));
        Red(px, 100, 50).Should().BeCloseTo(128, 40, "the edge under the moved panel is blurred");
        Red(px, 30, 50).Should().BeLessThan(3, "where the panel was laid out but isn't drawn, black stays black");
    }

    [Fact]
    public void A_backdrop_is_its_own_batch_after_what_lies_under_it()
    {
        var scene = new Scene();
        scene.Begin(new Size(20, 20));
        scene.InsertQuad(new QuadPrim { Bounds = new Bounds(0, 0, 20, 20), ContentMask = new Bounds(0, 0, 20, 20), Background = White });
        scene.InsertBackdrop(new BackdropPrim { Shape = new QuadPrim { Bounds = new Bounds(5, 5, 10, 10), ContentMask = new Bounds(0, 0, 20, 20) }, Radius = 4 });
        scene.Finish();
        scene.Batches.Select(b => b.Kind).Should().Equal([PrimitiveKind.Quad, PrimitiveKind.Backdrop]);
    }

    [Theory]
    [InlineData(0.5f)]
    [InlineData(1.2f)]
    [InlineData(5.9f)]
    [InlineData(18.6f)]
    [InlineData(400f)]
    public void A_blurs_samples_weigh_one_together_and_spread_it_as_far_as_was_asked(float sigma)
    {
        Span<Vector2> taps = stackalloc Vector2[SceneRenderer.MostTaps];
        int count = SceneRenderer.Taps(sigma, taps, out float least);

        count.Should().Be(Math.Min((int)MathF.Ceiling(MathF.Ceiling(3 * sigma) / 2), taps.Length), "a blur wider than any app asks for is cut off, not refused");
        double weight = least, spread = 0;
        foreach (var tap in taps[..count])
        {
            weight += 2 * tap.Y;
            spread += 2 * tap.Y * tap.X * tap.X;
        }

        weight.Should().BeApproximately(1, 1e-4);
        if (count < taps.Length)
        {
            Math.Sqrt(spread).Should().BeApproximately(sigma, 0.06 * sigma + 0.05);
        }
    }
}
