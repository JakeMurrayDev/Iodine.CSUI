using System.Buffers.Binary;
using System.IO.Compression;

namespace Iodine.CSUI.Tests;

/// <summary>Animated PNGs: decoded frame by frame, each composed on the last as its frame says, with a still image to fall back on.</summary>
public sealed class AnimatedPngTests
{
    static readonly Rgba Clear = Rgba.Transparent, Red = Rgba.Hex(0xFF0000), Green = Rgba.Hex(0x00FF00), Blue = Rgba.Hex(0x0000FF);

    readonly record struct Frame(int X, int Y, int W, int H, Rgba Color, int Delay = 1, int DelayOf = 10, byte Dispose = 0, byte Blend = 0);

    static byte[] Png(int width, int height, int? plays, Frame[] frames, bool stillFirst = false, int? says = null)
    {
        var file = new List<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk("IHDR", [.. Int(width), .. Int(height), 8, 6, 0, 0, 0]);
        if (plays is { } n)
        {
            Chunk("acTL", [.. Int(says ?? frames.Length), .. Int(n)]);
        }

        if (stillFirst)
        {
            Chunk("IDAT", Pixels(new Frame(0, 0, width, height, Rgba.White)));
        }

        int sequence = 0;
        for (int i = 0; i < frames.Length; i++)
        {
            var f = frames[i];
            if (plays != null)
            {
                Chunk("fcTL", [.. Int(sequence++), .. Int(f.W), .. Int(f.H), .. Int(f.X), .. Int(f.Y), .. Short(f.Delay), .. Short(f.DelayOf), f.Dispose, f.Blend]);
            }

            var pixels = Pixels(f);
            if (i == 0 && !stillFirst)
            {
                Chunk("IDAT", pixels[..5]);
                Chunk("IDAT", pixels[5..]);
            }
            else
            {
                Chunk("fdAT", [.. Int(sequence++), .. pixels]);
            }
        }

        Chunk("IEND", []);
        return [.. file];

        void Chunk(string kind, byte[] body)
        {
            file.AddRange(Int(body.Length));
            file.AddRange(kind.Select(c => (byte)c));
            file.AddRange(body);
            file.AddRange(Int(0));
        }

        static byte[] Pixels(Frame f)
        {
            using var to = new MemoryStream();
            using (var deflate = new ZLibStream(to, CompressionLevel.Fastest, leaveOpen: true))
            {
                byte[] pixel = [(byte)MathF.Round(f.Color.R * 255), (byte)MathF.Round(f.Color.G * 255), (byte)MathF.Round(f.Color.B * 255), (byte)MathF.Round(f.Color.A * 255)];
                for (int y = 0; y < f.H; y++)
                {
                    deflate.WriteByte(0);
                    for (int x = 0; x < f.W; x++)
                    {
                        deflate.Write(pixel);
                    }
                }
            }

            return to.ToArray();
        }
    }

    static byte[] Int(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        return bytes;
    }

    static byte[] Short(int value) => [(byte)(value >> 8), (byte)value];

    static (int, int, int, int) At(ImageData image, int x, int y)
    {
        var p = image.Pixels.Span[(((y * image.Width) + x) * 4)..];
        return (p[0], p[1], p[2], p[3]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    [InlineData(-1)]
    public void Frames_that_would_take_too_much_together_leave_its_still_image(int? says)
    {
        var small = Enumerable.Repeat(new Frame(0, 0, 1, 1, Red), 10).ToArray();
        byte[] png = Png(64, 64, 0, small, says: says);
        const long Ten = 64 * 64 * 4 * 10;
        ImageAnimation.DecodePng(png, Ten)!.Animation!.FrameCount.Should().Be(10);
        ImageAnimation.DecodePng(png, Ten - 1).Should().BeNull();
    }

    [Fact]
    public void A_small_file_that_asks_for_a_great_deal_is_turned_down_before_any_of_it_is_taken()
    {
        byte[] png = Png(8192, 8192, 0, [.. Enumerable.Repeat(new Frame(0, 0, 1, 1, Red), 100)]);
        long before = GC.GetAllocatedBytesForCurrentThread();
        ImageAnimation.DecodePng(png).Should().BeNull();
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(1 << 20);
    }

    [Fact]
    public void A_GIF_whose_frames_would_take_too_much_together_is_its_first()
    {
        byte[] gif = AnimatedImageTests.Gif(8, 8, 0, new AnimatedImageTests.GifFrame(0, 0, 8, 8, new byte[64], 10), new AnimatedImageTests.GifFrame(0, 0, 8, 8, new byte[64], 10));
        const long Two = 8 * 8 * 4 * 2;
        ImageAnimation.DecodeGif(gif, Two)!.Animation!.FrameCount.Should().Be(2);
        ImageAnimation.DecodeGif(gif, Two - 1).Should().BeNull();
    }

    [Fact]
    public void Frames_a_GIF_hides_from_a_first_look_count_too()
    {
        byte[] seen = AnimatedImageTests.Gif(8, 8, 0, new AnimatedImageTests.GifFrame(0, 0, 8, 8, new byte[64], 10), new AnimatedImageTests.GifFrame(0, 0, 8, 8, new byte[64], 10));
        seen[^1].Should().Be(0x3B);
        byte[] hidden = [0x2C, 0, 0, 0, 0, 1, 0, 1, 0, 0, 2, 32, 0x44, 0x01, .. new byte[30], 0];
        hidden.Should().HaveCount(45, "what looks for frames takes 0x2C here for the length of a block of 44 bytes");
        byte[] gif = [.. seen[..^1], 0x21, 0xF9, 1, 0, .. Enumerable.Repeat(hidden, 10).SelectMany(static h => h), 0x3B];
        ImageAnimation.ReadGif(gif, out int count, out _).Should().BeTrue();
        count.Should().Be(2);
        const long Twelve = 8 * 8 * 4 * 12;
        ImageAnimation.DecodeGif(gif, Twelve)!.Animation!.FrameCount.Should().Be(12);
        ImageAnimation.DecodeGif(gif, Twelve - 1).Should().BeNull();
    }

    [Fact]
    public void Its_frames_go_on_each_other_with_their_delays_and_plays()
    {
        var image = ImageData.Decode(Png(4, 4, 3,
        [
            new Frame(0, 0, 4, 4, Red, 2, 10),
            new Frame(1, 1, 2, 2, Blue, 50, 1000),
            new Frame(0, 0, 1, 1, Green, 1, 0),
        ]));
        var a = image.Animation!;
        a.FrameCount.Should().Be(3);
        a.Frame(0).Should().BeSameAs(image);
        a.Iterations.Should().Be(3);
        Enumerable.Range(0, 3).Select(i => (int)a.Delay(i).TotalMilliseconds).Should().Equal([200, 50, 100]);
        At(a.Frame(1), 0, 0).Should().Be((255, 0, 0, 255));
        At(a.Frame(1), 2, 2).Should().Be((0, 0, 255, 255));
        At(a.Frame(2), 0, 0).Should().Be((0, 255, 0, 255));
        At(a.Frame(2), 2, 2).Should().Be((0, 0, 255, 255));
    }

    [Fact]
    public void A_frame_can_be_cleared_or_undone_before_the_next()
    {
        var a = ImageData.Decode(Png(4, 1, 0,
        [
            new Frame(0, 0, 4, 1, Red),
            new Frame(0, 0, 2, 1, Blue, Dispose: 2),
            new Frame(3, 0, 1, 1, Green, Dispose: 1),
            new Frame(1, 0, 1, 1, Blue),
        ])).Animation!;
        a.Iterations.Should().Be(0);
        Enumerable.Range(0, 4).Select(x => At(a.Frame(2), x, 0)).Should().Equal([(255, 0, 0, 255), (255, 0, 0, 255), (255, 0, 0, 255), (0, 255, 0, 255)]);
        Enumerable.Range(0, 4).Select(x => At(a.Frame(3), x, 0)).Should().Equal([(255, 0, 0, 255), (0, 0, 255, 255), (255, 0, 0, 255), (0, 0, 0, 0)]);
    }

    [Fact]
    public void A_frame_seen_through_goes_over_or_in_place_of_what_is_there()
    {
        var half = Blue with { A = 128 / 255f };
        var a = ImageData.Decode(Png(2, 1, 0, [new Frame(0, 0, 2, 1, Red), new Frame(0, 0, 1, 1, half, Blend: 1), new Frame(1, 0, 1, 1, half)])).Animation!;
        At(a.Frame(1), 0, 0).Should().Be((127, 0, 128, 255));
        At(a.Frame(2), 1, 0).Should().Be((0, 0, 128, 128));
        ImageData.Decode(Png(2, 1, 0, [new Frame(0, 0, 2, 1, Clear), new Frame(0, 0, 1, 1, half, Blend: 1)])).Animation!.Frame(1).Pixels.Span[..4].ToArray().Should().Equal([0, 0, 128, 128]);
    }

    [Fact]
    public void A_still_image_before_the_frames_isnt_one_of_them()
    {
        var image = ImageData.Decode(Png(2, 2, 0, [new Frame(0, 0, 2, 2, Red), new Frame(0, 0, 2, 2, Blue)], stillFirst: true));
        image.Animation!.FrameCount.Should().Be(2);
        At(image, 0, 0).Should().Be((255, 0, 0, 255));
    }

    [Fact]
    public void What_isnt_an_animation_that_makes_sense_is_its_still_image()
    {
        Still(Png(2, 2, null, [new Frame(0, 0, 2, 2, Red)]));
        Still(Png(2, 2, 0, [new Frame(0, 0, 2, 2, Red)]));
        Still(Png(2, 2, 0, [new Frame(0, 0, 2, 2, Red), new Frame(1, 1, 2, 2, Blue)]));

        static void Still(byte[] png)
        {
            var image = ImageData.Decode(png);
            image.Animation.Should().BeNull();
            At(image, 1, 1).Should().Be((255, 0, 0, 255));
        }
    }

    [Fact]
    public void One_cut_short_anywhere_never_reads_past_its_end()
    {
        var png = Png(4, 4, 0, [new Frame(0, 0, 4, 4, Red), new Frame(0, 0, 4, 4, Blue), new Frame(0, 0, 4, 4, Green)]);
        for (int length = 0; length < png.Length; length++)
        {
            ImageAnimation.DecodePng(png.AsSpan(0, length))?.Animation!.FrameCount.Should().BeInRange(2, 3);
        }
    }
}
