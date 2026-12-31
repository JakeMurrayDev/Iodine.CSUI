using System.Numerics;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

public sealed partial class ImageData
{
    /// <summary>Gets how the image's texels are kept.</summary>
    internal Texels Texels { get; private init; }

    /// <summary>Gets the colors the image has.</summary>
    /// <value>
    /// <see cref="ColorRange.Standard"/> if sRGB has them all; <see cref="ColorRange.Wide"/> if some lie beyond it, and
    /// <see cref="ColorRange.High"/> if some are brighter than white. It is more than <see cref="ColorRange.Standard"/> only
    /// for an image asked to keep them. A window whose own <see cref="ColorRange"/> is less shows the nearest it can.
    /// </value>
    public ColorRange Range => Texels == Texels.Srgb8 ? ColorRange.Standard : Brightest > 1 ? ColorRange.High : ColorRange.Wide;

    /// <summary>Gets how many times as bright as the interface's white the brightest pixel is.</summary>
    /// <value>
    /// The light of the brightest pixel, or 1 if nothing is brighter than white. Where the screen has less room above white,
    /// what is brightest is drawn closer together to fit, and the rest as it is.
    /// </value>
    public float Brightest { get; private init; } = 1;

    /// <summary>The pixels in 8 bits a channel, premultiplied sRGB, whatever the image keeps.</summary>
    internal byte[] Rgba8 => Texels == Texels.Srgb8 ? _kept : _narrow ??= Narrow();

    /// <summary>What the image's sprite carries as its color.</summary>
    internal Rgba SpriteColor(float opacity) => Texels.SpriteColor(Brightest, opacity);

    /// <summary>Decodes an encoded image, keeping the colors sRGB doesn't have.</summary>
    /// <param name="encoded">The image file's bytes.</param>
    /// <param name="range">
    /// The colors to keep: <see cref="ColorRange.Wide"/> for a photo's stronger ones, <see cref="ColorRange.High"/> for the
    /// light above white of an HDR photo too. <see cref="ColorRange.Standard"/> is the same as leaving it out.
    /// </param>
    /// <returns>The decoded image, upright. One that has no such colors keeps 8 bits a channel, as if they weren't asked for.</returns>
    /// <remarks>
    /// <para>An opaque image takes no more memory for it. One with transparency takes twice as much. Ask only where the window
    /// shows them, with its own <see cref="ColorRange"/>.</para>
    /// <para>On macOS and iOS the system's decoder reads it, HEIC files among them. From macOS 14 and iOS 17 that gives the
    /// light above white of photos with a gain map, as phones take them, and of those in PQ or HLG. Elsewhere an image's
    /// color profile gives its wide colors, and nothing is brighter than white. An animated image is always in sRGB.</para>
    /// </remarks>
    public static ImageData Decode(ReadOnlySpan<byte> encoded, ColorRange range)
    {
        if ((ImageAnimation.DecodeGif(encoded) ?? ImageAnimation.DecodePng(encoded)) is { } animated)
        {
            return animated;
        }

        if ((OperatingSystem.IsMacOS() || OperatingSystem.IsIOS()) && (range != ColorRange.Standard || !IsReadHere(encoded))
            && SystemImages.TryDecode(encoded, range) is { } image)
        {
            return image;
        }

        return DecodeHere(encoded, range);
    }

    /// <summary>Opens, reads and decodes an image file on the thread pool.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="range">The colors to keep, if more than sRGB's.</param>
    /// <param name="cancel">A token that gives up waiting for the image. The load itself stops once everyone waiting for it has given up.</param>
    /// <returns>A task that completes with the decoded image, as <see cref="Decode(ReadOnlySpan{byte}, ColorRange)"/> makes it.</returns>
    /// <remarks>
    /// A file asked for again with the same colors while it loads, or while its image is still in use, isn't read again: every
    /// caller gets the same image. One that changed since, by its time or its length, is.
    /// </remarks>
    public static Task<ImageData> LoadAsync(string path, ColorRange range = ColorRange.Standard, CancellationToken cancel = default) => ImageLoads.Get(path, range, cancel);

    /// <summary>Makes an image from colors, which may be ones sRGB doesn't have or brighter than white, rows top to bottom.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="colors">The pixels, not premultiplied: at least <paramref name="width"/> × <paramref name="height"/>.</param>
    /// <returns>The image, scaled down to fit <see cref="MaxSide"/> if a side is longer. It keeps 8 bits a channel if sRGB has all of its colors.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is not positive.</exception>
    /// <exception cref="ArgumentException"><paramref name="colors"/> holds too few for the size.</exception>
    /// <remarks>A color more than 8 times as bright as white is dimmed to that. Make large images off the UI thread.</remarks>
    public static ImageData FromColors(int width, int height, ReadOnlySpan<Rgba> colors)
    {
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Iodine: An image needs pixels.");
        }

        if (colors.Length < (long)width * height)
        {
            throw new ArgumentException("Iodine: Too few colors for the size.", nameof(colors));
        }

        var pixels = new Vector4[width * height];
        for (int i = 0; i < pixels.Length; i++)
        {
            var c = colors[i];
            float a = Math.Clamp(c.A, 0, 1);
            pixels[i] = new Vector4(c.R * a, c.G * a, c.B * a, a);
        }

        if (FromWide(width, height, (y, rows) => pixels.AsSpan(y * width, rows.Length).CopyTo(rows)) is { } wide)
        {
            return wide;
        }

        var rgba = new byte[pixels.Length * 4];
        for (int i = 0; i < pixels.Length; i++)
        {
            WideTexels.Write(Texels.Srgb8, pixels[i], rgba.AsSpan(i * 4));
        }

        return FromRgba(width, height, rgba, premultiplied: true);
    }

    /// <summary>Fills in rows of premultiplied extended sRGB: as many as fit, from <paramref name="y"/> on.</summary>
    internal delegate void WideRows(int y, Span<Vector4> rows);

    /// <summary>
    /// Makes an image that keeps colors sRGB doesn't have, or returns <see langword="null"/> if none of these is one. It
    /// takes the image for an opaque one first, as photos are, and reads the rows again if it isn't. One larger than an
    /// image can be is made smaller as it is read, so it is never whole in memory in more than 8 bits.
    /// </summary>
    internal static ImageData? FromWide(int width, int height, WideRows read, bool opaque = true)
    {
        if (width > MaxSide || height > MaxSide)
        {
            var (w, h) = Fit(width, height, MaxSide);
            return FromWide(w, h, new ShrunkRows(read, width, height, w, h).Read, opaque);
        }

        int strip = StripRows(width, height);
        var texels = opaque ? Texels.Wide10 : Texels.Float16;
        int size = texels.Bytes();
        var kept = new byte[width * height * size];
        var rows = new Vector4[width * strip];
        float least = 0, most = 1, brightest = 1, seen = 1;
        for (int y = 0; y < height; y += strip)
        {
            var some = rows.AsSpan(0, width * Math.Min(strip, height - y));
            read(y, some);
            var to = kept.AsSpan(y * width * size);
            for (int i = 0; i < some.Length; i++)
            {
                var c = some[i];
                if (c.W < 1)
                {
                    if (opaque && c.W < 1 - 0.5f / 255)
                    {
                        return FromWide(width, height, read, opaque: false);
                    }

                    c = c.W <= 0 ? Vector4.Zero : c;
                }

                float a = c.W > 0 ? c.W : 1, max = MathF.Max(c.X, MathF.Max(c.Y, c.Z)) / a;
                least = MathF.Min(least, MathF.Min(c.X, MathF.Min(c.Y, c.Z)) / a);
                if (max > WideTexels.Most)
                {
                    c = new Vector4(WideTexels.Dim(c.AsVector3() / a) * a, c.W);
                    max = WideTexels.Most;
                }

                most = MathF.Max(most, max);
                if (max > seen && WideColor.Brightness(new Rgba(c.X / a, c.Y / a, c.Z / a, 1)) is var light && light > brightest)
                {
                    (brightest, seen) = (light, WideColor.FromLinear(light));
                }

                WideTexels.Write(texels, c, to[(i * size)..]);
            }
        }

        const float rounding = 0.5f / 255;
        if (least >= -rounding && most <= 1 + rounding)
        {
            return null;
        }

        var image = new ImageData(width, height, kept) { Texels = texels, Brightest = brightest > WideColor.AboveWhite ? brightest : 1 };
        if (image.IsLarge)
        {
            image.Levels();
        }

        return image;
    }

    /// <summary>How many rows are read at a time: 64, or fewer of very long ones, so a strip takes at most 4 MB or one row.</summary>
    static int StripRows(int width, int height) => Math.Min(height, Math.Clamp((1 << 18) / width, 1, 64));

    /// <summary>
    /// The rows of an image too large to keep, as the smaller one's that is kept: each pixel averages those it covers, as
    /// <see cref="Downsample"/> has it. It reads the large one a strip at a time.
    /// </summary>
    sealed class ShrunkRows(WideRows read, int width, int height, int toWidth, int toHeight)
    {
        readonly Vector4[] _strip = new Vector4[width * StripRows(width, height)];

        public void Read(int y, Span<Vector4> rows)
        {
            rows.Clear();
            double by = height / (double)toHeight;
            int end = y + rows.Length / toWidth, last = Math.Min(height, (int)Math.Ceiling(end * by));
            for (int from = (int)(y * by); from < last;)
            {
                var strip = _strip.AsSpan(0, Math.Min(_strip.Length / width, last - from) * width);
                read(from, strip);
                for (; !strip.IsEmpty; strip = strip[width..], from++)
                {
                    for (int row = Math.Max(y, (int)(from / by)); row < end && row * by < from + 1; row++)
                    {
                        double part = Math.Min(from + 1, (row + 1) * by) - Math.Max(from, row * by);
                        Add(strip[..width], rows.Slice((row - y) * toWidth, toWidth), (float)(part / by));
                    }
                }
            }
        }

        static void Add(ReadOnlySpan<Vector4> row, Span<Vector4> to, float share)
        {
            double by = row.Length / (double)to.Length;
            for (int x = 0; x < to.Length; x++)
            {
                double left = x * by, right = Math.Min(left + by, row.Length);
                var sum = Vector4.Zero;
                for (int i = (int)left; i < right; i++)
                {
                    sum += row[i] * (float)(Math.Min(i + 1, right) - Math.Max(i, left));
                }

                to[x] += sum * (share / (float)by);
            }
        }
    }

    ImageData WideWithin(int w, int h)
    {
        var scaled = new byte[w * h * Texels.Bytes()];
        WideTexels.Downsample(Texels, _kept, Width, Height, scaled, w, h);
        var image = new ImageData(w, h, scaled) { Texels = Texels, Brightest = Brightest };
        if (image.IsLarge)
        {
            image.Levels();
        }

        return image;
    }

    byte[][] WideLevels()
    {
        int w = Width, h = Height;
        var levels = new byte[(int)MathF.Floor(MathF.Log2(Math.Max(w, h)))][];
        var src = _kept;
        for (int i = 0; i < levels.Length; i++)
        {
            int lw = Math.Max(1, w >> 1), lh = Math.Max(1, h >> 1);
            var dst = new byte[lw * lh * Texels.Bytes()];
            WideTexels.Downsample(Texels, src, w, h, dst, lw, lh);
            (src, w, h) = (levels[i] = dst, lw, lh);
        }

        return levels;
    }

    /// <summary>The image as a window that shows only sRGB draws it.</summary>
    byte[] Narrow()
    {
        int size = Texels.Bytes();
        var rgba = new byte[Width * Height * 4];
        for (int i = 0; i < Width * Height; i++)
        {
            var c = WideTexels.Read(Texels, _kept.AsSpan(i * size));
            if (Brightest > 1 && c.W > 0)
            {
                c = new Vector4(WideTexels.Rolled(c.AsVector3() / c.W, Brightest) * c.W, c.W);
            }

            c = Vector4.Clamp(c, Vector4.Zero, new Vector4(c.W));
            WideTexels.Write(Texels.Srgb8, c, rgba.AsSpan(i * 4));
        }

        return rgba;
    }
}
