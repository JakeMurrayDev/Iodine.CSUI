using Iodine.CSUI.Rendering;
using Iodine.CSUI.Testing;

namespace Iodine.CSUI.Tests;

/// <summary>
/// What a renderer sends its textures. On Apple's GPUs a block of 16 × 16 texels that two small copies of one submission
/// wrote parts of was now and then garbled, and a letter or a picture stayed wrong: once in some 100,000 frames, with
/// other processes drawing. No test can wait for that, so these hold every frame to writing each block once.
/// </summary>
public unsafe class TextureBlockTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Size s_size = new(640, 480);

    GpuContext Gpu => gpu.Gpu ?? throw gpu.Missing();

    /// <summary>The blocks that more than one of the writes has texels in.</summary>
    static List<(nint Texture, int Level, int Layer, int X, int Y)> Shared(IEnumerable<TextureWrite> writes)
    {
        var seen = new HashSet<(nint, int, int, int, int)>();
        var shared = new List<(nint, int, int, int, int)>();
        foreach (var w in writes)
        {
            for (int y = w.Y / TextureBlocks.Side; y <= (w.Y + w.H - 1) / TextureBlocks.Side; y++)
            {
                for (int x = w.X / TextureBlocks.Side; x <= (w.X + w.W - 1) / TextureBlocks.Side; x++)
                {
                    if (!seen.Add((w.Texture, w.Level, w.Layer, x, y)))
                    {
                        shared.Add((w.Texture, w.Level, w.Layer, x, y));
                    }
                }
            }
        }

        return shared;
    }

    static ImageData Picture(Random random, int most)
    {
        int w = random.Next(1, most), h = random.Next(1, most);
        var pixels = new byte[w * h * 4];
        random.NextBytes(pixels);
        return ImageData.FromRgba(w, h, pixels, premultiplied: true);
    }

    [Theory]
    [InlineData(SubpixelOrder.None)]
    [InlineData(SubpixelOrder.Rgb)]
    public void No_frame_writes_to_a_block_of_a_texture_twice(SubpixelOrder order)
    {
        var random = new Random(3);
        var text = new TextSystem(512, order);
        using var target = new OffscreenTarget(Gpu, (uint)s_size.Width, (uint)s_size.Height);
        using var renderer = new SceneRenderer(Gpu, OffscreenTarget.Format, text);
        var all = new Bounds(Point.Zero, s_size);
        var scene = new Scene();
        int frames = 0, several = 0;
        for (int frame = 0; frame < 60; frame++)
        {
            scene.Begin(s_size);
            for (int i = random.Next(6); i >= 0; i--)
            {
                text.Paint(scene, text.ShapeUncached("Quick 123 waltz 😀🎉 " + random.Next(1000), random.Next(9, 40)), new Point(random.Next(300), random.Next(400)), Rgba.White, all, 1);
            }

            for (int i = random.Next(12); i > 0; i--)
            {
                var slot = text.Images.Place(Picture(random, i == 1 ? 300 : 60));
                var image = new SpritePrim { Bounds = new Bounds(9, 9, 50, 50), ContentMask = all, Color = Rgba.White, Texture = (uint)slot.Page };
                image.SetUv(slot.X, slot.Y, slot.Width, slot.Height);
                scene.InsertImage(image);
            }

            scene.Finish();
            renderer.Written = [];
            renderer.Render(scene, target.Texture, target.View, wait: false).Errors.Should().Be(0);
            Shared(renderer.Written).Should().BeEmpty($"frame {frame} is one submission");
            frames += renderer.Written.Count > 0 ? 1 : 0;
            several += renderer.Written.GroupBy(static w => (w.Texture, w.Level, w.Layer)).Any(static g => g.Count() > 1) ? 1 : 0;
        }

        frames.Should().BeGreaterThan(40, "most frames have new letters or pictures");
        several.Should().BePositive("a page takes more than one picture in a frame");
        text.Atlas.Generation.Should().BePositive("the atlas was emptied on the way");
    }

    /// <summary>A texture kept by the areas a renderer writes, against the atlas's tiles laid out one by one.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void The_areas_written_add_up_to_the_atlas(int bytes)
    {
        var random = new Random(bytes);
        var atlas = new GlyphAtlas(128, bytes);
        int row = 128 * bytes, uploaded = 0, generation = 0, wrapped = 0;
        var texture = new byte[row * 128];
        for (int frame = 0; frame < 400; frame++)
        {
            for (int i = random.Next(5); i > 0; i--)
            {
                int w = random.Next(1, 30), h = random.Next(1, 30);
                var px = new byte[w * h * bytes];
                random.NextBytes(px);
                if (!atlas.TryAdd(0, 0, w, h, px, out _))
                {
                    atlas.Reset();
                    atlas.Add(0, 0, w, h, px);
                }
            }

            if (generation != atlas.Generation)
            {
                (generation, uploaded) = (atlas.Generation, 0);
                Array.Clear(texture);
            }

            if (uploaded < atlas.RasterizedCount)
            {
                var (x, y, w, h) = atlas.AreaFrom(uploaded);
                (x >= 0 && y >= 0 && x + w <= 128 && y + h <= 128).Should().BeTrue();
                wrapped += uploaded > 0 && atlas.RasterizedTile(uploaded - 1, out _).Y + h > y + 31 ? 1 : 0;
                int half = h / 2;
                Put(x, y, w, half);
                Put(x, y + half, w, h - half);
                uploaded = atlas.RasterizedCount;
            }

            var expected = new byte[row * 128];
            for (int i = 0; i < atlas.RasterizedCount; i++)
            {
                var (x, y, w, h) = atlas.RasterizedTile(i, out var px);
                for (int line = 0; line < h; line++)
                {
                    px.Slice(line * w * bytes, w * bytes).CopyTo(expected.AsSpan((y + line) * row + x * bytes));
                }
            }

            texture.AsSpan().SequenceEqual(expected).Should().BeTrue($"frame {frame} leaves the texture as the atlas is");
        }

        generation.Should().BePositive("the atlas filled up");
        wrapped.Should().BePositive("some areas reach over two shelves");

        void Put(int x, int y, int w, int h)
        {
            var px = atlas.Texels(x, y, w, h);
            px.Length.Should().Be(w * h * bytes);
            for (int line = 0; line < h; line++)
            {
                px.Slice(line * w * bytes, w * bytes).CopyTo(texture.AsSpan((y + line) * row + x * bytes));
            }
        }
    }

    [Fact]
    public void A_renderer_reads_a_new_letter_back_as_one_that_was_there_from_the_start()
    {
        var text = TextSystem.CreateDefault();
        using var target = new OffscreenTarget(Gpu, (uint)s_size.Width, (uint)s_size.Height);
        using var kept = new SceneRenderer(Gpu, OffscreenTarget.Format, text);
        var scene = new Scene();
        for (int frame = 0; frame < 12; frame++)
        {
            scene.Begin(s_size);
            for (int i = 0; i <= frame; i++)
            {
                text.Paint(scene, text.ShapeUncached("Letters " + (char)('a' + i) + i, 11 + i), new Point(8 + i * 20, 8 + i * 34), Rgba.White, new Bounds(Point.Zero, s_size), 1);
            }

            scene.Finish();
            kept.Render(scene, target.Texture, target.View, wait: true).Errors.Should().Be(0);
            var drawn = target.ReadPixels();
            using var fresh = new SceneRenderer(Gpu, OffscreenTarget.Format, text);
            fresh.Render(scene, target.Texture, target.View, wait: true).Errors.Should().Be(0);
            drawn.AsSpan().SequenceEqual(target.ReadPixels()).Should().BeTrue($"frame {frame}");
        }
    }
}
