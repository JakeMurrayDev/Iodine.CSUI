namespace Iodine.CSUI.Testing;

/// <summary>
/// Represents a window as drawn on the GPU, for comparing with a picture kept with the tests and for reading colors:
/// <c>w.Picture().ShouldMatch("pictures/settings.png")</c>.
/// </summary>
/// <remarks>
/// Compare pictures made on one kind of machine. Fonts differ between platforms and their versions, and GPUs round
/// differently, so keep a picture for each platform the tests run on, or compare on one of them only.
/// </remarks>
public sealed class Picture
{
    /// <summary>Represents the environment variable that, set to 1, makes <see cref="ShouldMatch"/> save pictures rather than compare them.</summary>
    public const string UpdateVariable = "IODINE_UPDATE_PICTURES";

    readonly byte[] _pixels;

    /// <summary>Initializes a new instance of the <see cref="Picture"/> class.</summary>
    /// <param name="width">The width, in pixels.</param>
    /// <param name="height">The height, in pixels.</param>
    /// <param name="rgba">The opaque pixels, 4 bytes each in RGBA order, row by row from the top.</param>
    /// <param name="scale">The number of pixels to a logical pixel.</param>
    /// <exception cref="ArgumentException"><paramref name="rgba"/> doesn't hold exactly that many pixels.</exception>
    public Picture(int width, int height, byte[] rgba, float scale = 1)
    {
        if (rgba.Length != width * height * 4)
        {
            throw new ArgumentException($"Iodine: A picture of {width} × {height} pixels takes {width * height * 4:n0} bytes, not {rgba.Length:n0}.", nameof(rgba));
        }

        (Width, Height, _pixels, Scale) = (width, height, rgba, scale);
    }

    /// <summary>Gets the width.</summary>
    /// <value>The width, in pixels.</value>
    public int Width { get; }

    /// <summary>Gets the height.</summary>
    /// <value>The height, in pixels.</value>
    public int Height { get; }

    /// <summary>Gets the number of pixels to a logical pixel.</summary>
    /// <value>The scale, such as 2 for a Retina display.</value>
    public float Scale { get; }

    /// <summary>Gets the pixels.</summary>
    /// <value>The pixels, 4 bytes each in RGBA order, row by row from the top.</value>
    public ReadOnlyMemory<byte> Pixels => _pixels;

    /// <summary>Reads the color at a point of the window.</summary>
    /// <param name="at">The point, in logical pixels.</param>
    /// <returns>The color of the pixel there.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="at"/> is outside the picture.</exception>
    public Rgba ColorAt(Point at)
    {
        int x = (int)MathF.Floor(at.X * Scale), y = (int)MathF.Floor(at.Y * Scale);
        if (x < 0 || y < 0 || x >= Width || y >= Height)
        {
            throw new ArgumentOutOfRangeException(nameof(at), $"Iodine: {at} is outside the picture, which is {Width / Scale} × {Height / Scale}.");
        }

        return Color(y * Width + x);
    }

    internal Rgba Color(int pixel)
    {
        int at = pixel * 4;
        return new Rgba(_pixels[at] / 255f, _pixels[at + 1] / 255f, _pixels[at + 2] / 255f, _pixels[at + 3] / 255f);
    }

    /// <summary>Reads a picture from a PNG file.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="scale">The number of pixels to a logical pixel.</param>
    /// <returns>The picture.</returns>
    public static Picture Load(string path, float scale = 1)
    {
        var image = ImageData.Load(path);
        return new Picture(image.Width, image.Height, image.Pixels.ToArray(), scale);
    }

    /// <summary>Writes the picture to a PNG file, making its folder if there is none.</summary>
    /// <param name="path">The path of the file.</param>
    public void Save(string path) => Png.Write(path, Width, Height, _pixels);

    /// <summary>Finds where another picture of the same size differs.</summary>
    /// <param name="other">The other picture.</param>
    /// <param name="tolerance">How far apart a pixel's red, green, blue or alpha may be, of 255, and still count as the same.</param>
    /// <returns>What differs.</returns>
    /// <exception cref="ArgumentException">The pictures have different sizes.</exception>
    public PictureDifference DifferenceFrom(Picture other, int tolerance = 0)
    {
        if (other.Width != Width || other.Height != Height)
        {
            throw new ArgumentException($"Iodine: The pictures are {Width} × {Height} and {other.Width} × {other.Height} pixels, so they can't be compared.", nameof(other));
        }

        int count = 0, most = 0, left = Width, top = Height, right = -1, bottom = -1;
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int by = Apart(other, y * Width + x);
                if (by <= tolerance)
                {
                    continue;
                }

                count++;
                most = Math.Max(most, by);
                (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
            }
        }

        return count == 0 ? default : new PictureDifference(count, most, new Bounds(left / Scale, top / Scale, (right + 1 - left) / Scale, (bottom + 1 - top) / Scale));
    }

    int Apart(Picture other, int pixel)
    {
        int at = pixel * 4, most = 0;
        for (int i = at; i < at + 4; i++)
        {
            most = Math.Max(most, Math.Abs(_pixels[i] - other._pixels[i]));
        }

        return most;
    }

    /// <summary>Compares the picture with one kept in a PNG file, and throws if they differ.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="tolerance">How far apart a pixel's red, green, blue or alpha may be, of 255, and still count as the same.</param>
    /// <param name="allowed">How many pixels may be further apart than that.</param>
    /// <exception cref="InvalidOperationException">The pictures differ, or there is no file yet.</exception>
    /// <remarks>
    /// <para>When they differ, or there is no file yet, this picture is saved beside it as <c>name.new.png</c>, and where they
    /// differ as <c>name.difference.png</c>: the kept picture faded, with what changed in red.</para>
    /// <para>To accept what the tests draw now, run them once with <see cref="UpdateVariable"/> set to 1, then look at what
    /// changed before committing it.</para>
    /// </remarks>
    public void ShouldMatch(string path, int tolerance = 4, int allowed = 0)
    {
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            Save(path);
            return;
        }

        string now = Path.ChangeExtension(path, ".new.png");
        if (!File.Exists(path))
        {
            Save(now);
            throw new InvalidOperationException($"Iodine: There is no picture at {path} to compare with. What was drawn is in {now}: if it is right, run the test once with {UpdateVariable}=1 to keep it.");
        }

        var kept = Load(path, Scale);
        if (kept.Width != Width || kept.Height != Height)
        {
            Save(now);
            throw new InvalidOperationException($"Iodine: {path} is {kept.Width} × {kept.Height} pixels and what was drawn is {Width} × {Height}. What was drawn is in {now}.");
        }

        var difference = DifferenceFrom(kept, tolerance);
        if (difference.Pixels <= allowed)
        {
            return;
        }

        string where = Path.ChangeExtension(path, ".difference.png");
        Save(now);
        Mark(kept, tolerance).Save(where);
        throw new InvalidOperationException(
            $"Iodine: What was drawn differs from {path} in {difference.Pixels:n0} of {Width * Height:n0} pixels, by up to {difference.Largest} of 255, inside {difference.Where}. " +
            $"What was drawn is in {now}, and where they differ in {where}. If the change is wanted, run the test once with {UpdateVariable}=1 to keep it.");
    }

    Picture Mark(Picture kept, int tolerance)
    {
        var marked = new byte[_pixels.Length];
        for (int i = 0; i < Width * Height; i++)
        {
            int at = i * 4;
            if (Apart(kept, i) > tolerance)
            {
                (marked[at], marked[at + 3]) = (255, 255);
                continue;
            }

            byte grey = (byte)(190 + (kept._pixels[at] * 2 + kept._pixels[at + 1] * 5 + kept._pixels[at + 2]) / 8 / 4);
            (marked[at], marked[at + 1], marked[at + 2], marked[at + 3]) = (grey, grey, grey, 255);
        }

        return new Picture(Width, Height, marked, Scale);
    }
}

/// <summary>Represents how two pictures differ.</summary>
/// <param name="Pixels">The number of pixels that differ.</param>
/// <param name="Largest">The furthest apart any of them is in red, green, blue or alpha, of 255.</param>
/// <param name="Where">The box around them, in logical pixels.</param>
public readonly record struct PictureDifference(int Pixels, int Largest, Bounds Where);
