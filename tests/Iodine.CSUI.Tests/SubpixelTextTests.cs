using System.Runtime.ExceptionServices;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Text antialiased per colour subpixel: the coverage tiles (three coverages a pixel, filtered so a stroke keeps
/// its weight), the order setting, and pixels drawn on the GPU in three channel passes, in grey when turned.
/// </summary>
public class SubpixelTextTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Rgba Black = new(0, 0, 0, 1), White = new(1, 1, 1, 1);

    [Theory]
    [InlineData("rgb", SubpixelOrder.Rgb)]
    [InlineData(" BGR ", SubpixelOrder.Bgr)]
    [InlineData("none", SubpixelOrder.None)]
    [InlineData("off", SubpixelOrder.None)]
    [InlineData("vrgb", null)]
    [InlineData(null, null)]
    public void The_order_setting_reads_rgb_bgr_or_none(string? value, SubpixelOrder? expected) =>
        SubpixelText.Parse(value).Should().Be(expected);

    /// <summary>The coverage atlas's tiles after drawing <paramref name="text"/> at 40 px: each tile's size and texels.</summary>
    static List<(int W, int H, byte[] Px)> Tiles(SubpixelOrder order, string text)
    {
        var host = new CpuHost(new TextSystem(subpixel: order));
        var w = SignalWindow.Mount(host, () => Div().SizeFull().Child(Text(text).TextSize(20)));
        w.Draw();
        var atlas = host.Text.Atlas;
        var tiles = new List<(int, int, byte[])>();
        for (int i = 0; i < atlas.RasterizedCount; i++)
        {
            var (_, _, tw, th) = atlas.RasterizedTile(i, out var px);
            tiles.Add((tw, th, px.ToArray()));
        }
        w.Dispose();
        return tiles;
    }

    [Fact]
    public void Subpixel_tiles_hold_three_coverages_and_keep_a_strokes_weight()
    {
        var grey = Tiles(SubpixelOrder.None, "l");
        var rgb = Tiles(SubpixelOrder.Rgb, "l");
        grey.Should().ContainSingle();
        rgb.Should().ContainSingle();
        var (gw, gh, gpx) = grey[0];
        var (w, h, px) = rgb[0];
        gpx.Length.Should().Be(gw * gh);
        px.Length.Should().Be(w * h * 4);
        h.Should().Be(gh);

        // Along a row through the stem: coverage rises from red to blue at the left edge (red is the leftmost
        // subpixel) and falls from red to blue at the right one; the fourth byte is the mean of the three.
        int y = h / 2;
        bool rising = false, falling = false;
        long subpixel = 0, flat = 0;
        for (int x = 0; x < w; x++)
        {
            int o = (y * w + x) * 4;
            int r = px[o], g = px[o + 1], b = px[o + 2];
            ((int)px[o + 3]).Should().BeInRange((r + g + b) / 3 - 1, (r + g + b) / 3 + 1);
            rising |= r < g && g < b && b - r > 30;
            falling |= r > g && g > b && r - b > 30;
            subpixel += r + g + b;
        }
        for (int x = 0; x < gw; x++)
        {
            flat += 3 * gpx[y * gw + x];
        }

        (rising && falling).Should().BeTrue("a stem's two edges show opposite fringes");
        subpixel.Should().BeInRange(flat * 97 / 100, flat * 103 / 100);   // the filter keeps the stroke's weight
    }

    [Fact]
    public void Bgr_order_swaps_red_and_blue()
    {
        var (w, h, rgb) = Tiles(SubpixelOrder.Rgb, "l")[0];
        var (_, _, bgr) = Tiles(SubpixelOrder.Bgr, "l")[0];
        for (int i = 0; i < w * h * 4; i += 4)
        {
            bgr[i + 2].Should().Be(rgb[i]);
            bgr[i + 1].Should().Be(rgb[i + 1]);
            bgr[i].Should().Be(rgb[i + 2]);
            bgr[i + 3].Should().Be(rgb[i + 3]);
        }
    }

    byte[] Render(SubpixelOrder order, Func<Node> app, int width = 240, int height = 120)
    {
        if (gpu.Gpu == null)
        {
            throw Xunit.Sdk.SkipException.ForSkip($"No GPU adapter: {gpu.Error}");
        }

        byte[]? pixels = null;
        ExceptionDispatchInfo? error = null;
        var t = new Thread(() =>
        {
            try
            {
                using var host = new HeadlessHost(gpu.Gpu, new TextSystem(subpixel: order), new Size(width, height), 1f);
                using var w = SignalWindow.Mount(host, app);
                w.Draw();
                pixels = host.ReadPixels();
            }
            catch (Exception e) { error = ExceptionDispatchInfo.Capture(e); }
        }, 16 << 20);
        t.Start();
        t.Join();
        error?.Throw();
        return pixels!;
    }

    /// <summary>The most any pixel's red and blue differ, and how many pixels are not the white ground.</summary>
    static (int Fringe, int Inked) Measure(byte[] px)
    {
        int fringe = 0, inked = 0;
        for (int i = 0; i < px.Length; i += 4)
        {
            fringe = Math.Max(fringe, Math.Abs(px[i] - px[i + 2]));
            if (px[i] < 250 || px[i + 1] < 250 || px[i + 2] < 250)
            {
                inked++;
            }
        }
        return (fringe, inked);
    }

    static Node Page(Transform transform) => Div().SizeFull().Bg(White).Child(
        Div().Absolute().Left(20).Top(30).Transform(transform).Child(Text("Illumination 1170").TextSize(16).TextColor(Black)));

    [Fact]
    public void Subpixel_text_is_drawn_per_channel_and_turned_text_in_grey()
    {
        var (greyFringe, greyInk) = Measure(Render(SubpixelOrder.None, () => Page(Transform.Identity)));
        var (fringe, ink) = Measure(Render(SubpixelOrder.Rgb, () => Page(Transform.Identity)));
        var (turnedFringe, turnedInk) = Measure(Render(SubpixelOrder.Rgb, () => Page(Transform.Rotate(20))));
        (greyInk > 100 && ink > 100 && turnedInk > 100).Should().BeTrue();
        (greyFringe <= 1).Should().BeTrue($"grey text has no colour: {greyFringe}");
        (fringe > 40).Should().BeTrue($"subpixel text has colour fringes: {fringe}");
        (turnedFringe <= 2).Should().BeTrue($"turned text falls back to grey: {turnedFringe}");
    }

    [Fact]
    public void Everything_but_text_draws_the_same_with_subpixel_text()
    {
        var svg = SvgDocument.Parse("""
            <svg viewBox="0 0 100 100"><circle cx="50" cy="50" r="40" fill="#3366cc"/><path d="M10 90 L90 10" stroke="#cc3300" stroke-width="7"/></svg>
            """);
        Node App() => Div().SizeFull().Bg(White).P(10).Gap(8).Flex().Children(
            Div().W(60).H(60).Bg(new Rgba(0.2f, 0.6f, 0.3f, 1)).Rounded(14).Border(3).BorderColor(Black),
            Svg(svg).W(90).H(90));
        Render(SubpixelOrder.Rgb, App).Should().Equal(Render(SubpixelOrder.None, App));
    }
}
