using System.Numerics;

using Iodine.CSUI.Rendering;

namespace Iodine.CSUI.Tests;

/// <summary>Images that keep the colours sRGB doesn't have, and the light above white.</summary>
public class WideImageTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Rgba P3Red = Rgba.P3(1, 0, 0), White = Rgba.White;

    GpuContext Gpu => gpu.Gpu ?? throw gpu.Missing();

    static void Near(Vector4 expected, Vector4 actual, float tolerance, string because = "") =>
        Vector4.Abs(expected - actual).Length().Should().BeLessThanOrEqualTo(2 * tolerance, $"it was {actual}, not {expected} {because}");

    static Vector4 Kept(ImageData image, int i) => WideTexels.Read(image.Texels, image._kept.AsSpan(i * image.Texels.Bytes()));

    static Vector4 Of(Rgba c) => new(c.R * c.A, c.G * c.A, c.B * c.A, c.A);

    static ImageData Filled(int width, int height, Rgba color)
    {
        var colors = new Rgba[width * height];
        colors.AsSpan().Fill(color);
        return ImageData.FromColors(width, height, colors);
    }

    /// <summary>Draws images side by side at their own size, and reads back what was drawn.</summary>
    unsafe Half[] Draw(float headroom, int width, int height, params ImageData[] images)
    {
        var text = TextSystem.CreateDefault();
        using var target = new OffscreenTarget(Gpu, (uint)width, (uint)height, SceneRenderer.WideFormat);
        using var renderer = new SceneRenderer(Gpu, SceneRenderer.WideFormat, text, ranged: true) { Headroom = headroom, ClearColor = Rgba.Transparent };
        var scene = new Scene();
        scene.Begin(new Size(width, height));
        float x = 0;
        foreach (var image in images)
        {
            var slot = text.Images.Place(image);
            float w = MathF.Min(image.Width, (float)width / images.Length), h = MathF.Min(image.Height, height);
            var sprite = new SpritePrim { Bounds = new Bounds(x, 0, w, h), ContentMask = new Bounds(0, 0, width, height), Color = image.SpriteColor(1), Texture = (uint)slot.Page };
            sprite.SetUv(slot.X, slot.Y, slot.Width, slot.Height);
            scene.InsertImage(sprite);
            x += w;
        }

        scene.Finish();
        renderer.Render(scene, target.Texture, target.View, wait: true).Errors.Should().Be(0);
        return target.ReadColors();
    }

    static Vector4 At(Half[] px, int width, int x, int y)
    {
        int i = (y * width + x) * 4;
        return new((float)px[i], (float)px[i + 1], (float)px[i + 2], (float)px[i + 3]);
    }

    [Fact]
    public void An_image_keeps_what_it_needs_to_for_its_colors_and_no_more()
    {
        var plain = Filled(4, 4, new Rgba(0.2f, 0.4f, 1, 0.5f));
        (plain.Range, plain.Brightest, plain.Texels).Should().Be((ColorRange.Standard, 1f, Texels.Srgb8));
        plain.Pixels.Span[..4].ToArray().Should().Equal([26, 51, 128, 128]);

        var wide = Filled(4, 4, P3Red);
        (wide.Range, wide.Brightest, wide.Texels).Should().Be((ColorRange.Wide, 1f, Texels.Wide10));
        wide._kept.Length.Should().Be(4 * 4 * 4, "as much as in 8 bits");
        Near(Of(P3Red), Kept(wide, 5), 0.0017f);
        wide.Pixels.Span[..4].ToArray().Should().Equal([255, 0, 0, 255]);

        var bright = Filled(4, 4, White.Brighten(4));
        (bright.Range, bright.Texels).Should().Be((ColorRange.High, Texels.Wide10));
        bright.Brightest.Should().BeApproximately(4, 0.001f);
        Near(Of(White.Brighten(4)), Kept(bright, 0), 0.0017f);

        var clear = Filled(4, 4, P3Red with { A = 0.5f });
        (clear.Range, clear.Texels).Should().Be((ColorRange.Wide, Texels.Float16));
        Near(Of(P3Red with { A = 0.5f }), Kept(clear, 0), 0.001f);
        clear.Pixels.Span[..4].ToArray().Should().Equal([128, 0, 0, 128]);
        Filled(1, 1, White.Brighten(100)).Brightest.Should().BeApproximately(WideColor.ToLinear(WideColor.Brightest), 0.01f);
    }

    [Fact]
    public void Too_few_colors_or_no_size_is_refused()
    {
        var few = () => ImageData.FromColors(2, 2, new Rgba[3]);
        few.Should().ThrowExactly<ArgumentException>().WithMessage("Iodine: *");
        var none = () => ImageData.FromColors(0, 2, new Rgba[3]);
        none.Should().ThrowExactly<ArgumentOutOfRangeException>().WithMessage("Iodine: *");
    }

    [Fact]
    public void A_photo_in_display_p3_keeps_its_colors_only_when_asked_to()
    {
        byte[] px = [255, 0, 0, 255, 0, 255, 0, 255, 128, 128, 128, 255, 200, 150, 100, 255];
        var png = ColorTests.Png(4, 1, 6, px, ("iCCP", ColorTests.Iccp(ColorTests.DisplayP3)));
        ImageData.Decode(png).Range.Should().Be(ColorRange.Standard);
        ImageData.Decode(png, ColorRange.Standard).Pixels.ToArray().Should().Equal(ImageData.Decode(png).Pixels.ToArray());

        foreach (var image in new[] { ImageData.Decode(png, ColorRange.Wide), ImageData.Decode(png, ColorRange.High), ColorProfile.Of(png)!.TryDecodeWide(png)! })
        {
            (image.Width, image.Height, image.Range, image.Brightest).Should().Be((4, 1, ColorRange.Wide, 1f));
            Near(Of(P3Red), Kept(image, 0), 0.006f);
            Near(Of(Rgba.P3(0, 1, 0)), Kept(image, 1), 0.006f);
            Near(Of(Rgba.P3(128 / 255f, 128 / 255f, 128 / 255f)), Kept(image, 2), 0.004f);
            Near(Of(Rgba.P3(200 / 255f, 150 / 255f, 100 / 255f)), Kept(image, 3), 0.004f);
        }
    }

    [Fact]
    public void An_image_with_none_of_the_colors_asked_for_is_the_one_there_was()
    {
        byte[] px = [10, 20, 30, 255, 200, 150, 100, 128];
        foreach (var png in new[] { ColorTests.Png(2, 1, 6, px), ColorTests.Png(2, 1, 6, [128, 128, 128, 255, 90, 90, 90, 255], ("iCCP", ColorTests.Iccp(ColorTests.DisplayP3))) })
        {
            var image = ImageData.Decode(png, ColorRange.High);
            (image.Range, image.Texels).Should().Be((ColorRange.Standard, Texels.Srgb8));
            image.Pixels.ToArray().Should().Equal(ImageData.Decode(png).Pixels.ToArray());
        }

        var broken = () => ImageData.Decode([1, 2, 3, 4], ColorRange.High);
        broken.Should().Throw<Exception>();
    }

    [Theory]
    [InlineData("hdr-pq.heic")]
    [InlineData("hdr-hlg.heic")]
    [InlineData("hdr-gain-map.heic")]
    public void An_hdr_photo_has_its_light_above_white(string file)
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw Xunit.Sdk.SkipException.ForSkip("Apple's decoder");
        }

        var image = ImageData.Decode(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "data", file)), ColorRange.High);
        (image.Width, image.Height, image.Range, image.Texels).Should().Be((64, 64, ColorRange.High, Texels.Wide10));
        image.Brightest.Should().BeApproximately(4, 0.2f);
        var strips = new[] { new Rgba(0.735f, 0.735f, 0.735f, 1), White, White.Brighten(4), P3Red };
        for (int i = 0; i < strips.Length; i++)
        {
            Near(Of(strips[i]), Kept(image, 32 * 64 + 8 + i * 16), 0.03f, $"in strip {i}");
        }
    }

    [Fact]
    public void A_wide_image_is_drawn_as_it_is_beside_ordinary_ones()
    {
        var plain = Filled(10, 20, new Rgba(0.25f, 0.5f, 0.75f, 1));
        var px = Draw(1, 40, 20, plain, Filled(10, 20, P3Red), plain, Filled(10, 20, P3Red with { A = 0.5f }));
        Near(new(0.25f, 0.5f, 0.75f, 1), At(px, 40, 5, 10), 0.002f);
        Near(Of(P3Red), At(px, 40, 15, 10), 0.003f);
        Near(new(0.25f, 0.5f, 0.75f, 1), At(px, 40, 25, 10), 0.002f);
        var half = At(px, 40, 35, 10);
        Near(Of(P3Red) / 2, half, 0.003f);
    }

    [Fact]
    public void Images_kept_in_different_ways_never_share_a_texture()
    {
        var text = TextSystem.CreateDefault();
        var pages = new[] { Filled(8, 8, White), Filled(8, 8, P3Red), Filled(8, 8, P3Red with { A = 0.5f }), Filled(8, 8, Rgba.Hex(0x123456)), Filled(8, 8, Rgba.P3(0, 1, 0)) }
            .Select(i => text.Images.Place(i).Page).ToArray();
        pages[3].Should().Be(pages[0]);
        pages[4].Should().Be(pages[1]);
        pages[..3].Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Highlights_fit_the_screen_and_what_isnt_bright_stays_as_it_is()
    {
        var colors = new Rgba[256];
        for (int i = 0; i < colors.Length; i++)
        {
            colors[i] = White.Brighten(6 * i / 255f);
        }

        var image = ImageData.FromColors(256, 1, colors);
        foreach (float headroom in new[] { 1f, 2f, 4f, 8f })
        {
            var px = Draw(headroom, 256, 1, image);
            float before = -1;
            for (int i = 0; i < 256; i++)
            {
                float light = WideColor.ToLinear(At(px, 256, i, 0).X), own = 6 * i / 255f;
                light.Should().BeGreaterThanOrEqualTo(before - 0.02f, "light never turns back");
                light.Should().BeLessThanOrEqualTo(MathF.Min(own, headroom) + 0.03f);
                if (own <= headroom / 2 || headroom >= 6)
                {
                    light.Should().BeApproximately(own, 0.03f + own * 0.01f, $"at headroom {headroom}");
                }

                before = light;
            }

            before.Should().BeApproximately(MathF.Min(6, headroom), 0.05f, "the brightest takes all the room there is");
        }

        var drawn = Draw(1, 256, 1, image);
        var narrow = image.Pixels.Span;
        for (int i = 0; i < 256; i++)
        {
            (narrow[i * 4] / 255f).Should().BeApproximately(At(drawn, 256, i, 0).X, 0.006f, "its 8-bit pixels are what a window without light above white shows");
        }
    }

    [Fact]
    public void A_large_wide_image_shrinks_smoothly_and_within_a_size()
    {
        var colors = new Rgba[1200 * 800];
        for (int i = 0; i < colors.Length; i++)
        {
            colors[i] = i % 1200 < 600 ? P3Red : Rgba.P3(0, 1, 0);
        }

        var image = ImageData.FromColors(1200, 800, colors);
        image.Levels().Should().HaveCount(10);
        image.Levels()[0].Length.Should().Be(600 * 400 * 4);
        Near(Of(P3Red), WideTexels.Read(Texels.Wide10, image.Levels()[2]), 0.004f);
        var px = Draw(1, 60, 40, image);
        Near(Of(P3Red), At(px, 60, 10, 20), 0.004f);
        Near(Of(Rgba.P3(0, 1, 0)), At(px, 60, 50, 20), 0.004f);

        var small = image.Within(300);
        (small.Width, small.Height, small.Range).Should().Be((300, 200, ColorRange.Wide));
        Near(Of(P3Red), Kept(small, 0), 0.004f);
    }

    [Fact]
    public async Task A_file_asked_for_with_other_colors_is_another_image()
    {
        string file = Path.Combine(Path.GetTempPath(), $"wide-{Guid.NewGuid():n}.png");
        await File.WriteAllBytesAsync(file, ColorTests.Png(1, 1, 6, [255, 0, 0, 255], ("iCCP", ColorTests.Iccp(ColorTests.DisplayP3))), TestContext.Current.CancellationToken);
        try
        {
            var plain = await ImageData.LoadAsync(file, TestContext.Current.CancellationToken);
            var wide = await ImageData.LoadAsync(file, ColorRange.Wide, TestContext.Current.CancellationToken);
            (plain.Range, wide.Range).Should().Be((ColorRange.Standard, ColorRange.Wide));
            (await ImageData.LoadAsync(file, ColorRange.Wide, TestContext.Current.CancellationToken)).Should().BeSameAs(wide);
            GC.KeepAlive(plain);
        }
        finally { File.Delete(file); }
    }
}
