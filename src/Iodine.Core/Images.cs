using StbImageSharp;

namespace Iodine;

/// <summary>
/// A decoded image: premultiplied RGBA, eight bits a channel, rows top to bottom. Immutable, so it can be
/// decoded on any thread and drawn by any window. PNG, JPEG, GIF (first frame), BMP, TGA, PSD and HDR decode
/// through stb_image.
/// </summary>
public sealed class ImageData
{
    /// <summary>The largest side kept: a bigger image is scaled down when decoded, as one GPU texture holds it.</summary>
    public const int MaxSide = 8192;

    public int Width { get; }
    public int Height { get; }
    /// <summary>Premultiplied RGBA, <see cref="Width"/> × <see cref="Height"/> × 4 bytes.</summary>
    public ReadOnlyMemory<byte> Pixels => _pixels;
    internal readonly byte[] _pixels;

    ImageData(int width, int height, byte[] pixels)
    {
        Width = width;
        Height = height;
        _pixels = pixels;
    }

    /// <summary>Its size in pixels.</summary>
    public Size Size => new(Width, Height);

    /// <summary>Decode an encoded image (PNG, JPEG, …).</summary>
    public static ImageData Decode(ReadOnlySpan<byte> encoded)
    {
        ImageResult r;
        unsafe
        {
            fixed (byte* p = encoded)
            using (var stream = new UnmanagedMemoryStream(p, encoded.Length))
                r = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        }
        return FromRgba(r.Width, r.Height, r.Data, premultiplied: false);
    }

    /// <summary>Read and decode an image file.</summary>
    public static ImageData Load(string path) => Decode(File.ReadAllBytes(path));

    /// <summary>Read and decode an image file on the thread pool.</summary>
    public static async Task<ImageData> LoadAsync(string path, CancellationToken cancel = default)
    {
        var bytes = await File.ReadAllBytesAsync(path, cancel).ConfigureAwait(false);
        cancel.ThrowIfCancellationRequested();
        return await Task.Run(() => Decode(bytes), cancel).ConfigureAwait(false);
    }

    /// <summary>
    /// An image from RGBA pixels, rows top to bottom. Straight alpha is premultiplied here. The array is
    /// copied when premultiplying or scaling, and kept otherwise.
    /// </summary>
    public static ImageData FromRgba(int width, int height, byte[] rgba, bool premultiplied)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width), "An image needs pixels.");
        if (rgba.Length < width * height * 4) throw new ArgumentException("Too few bytes for the size.", nameof(rgba));
        if (!premultiplied)
        {
            var p = new byte[width * height * 4];
            for (int i = 0; i < p.Length; i += 4)
            {
                int a = rgba[i + 3];
                p[i] = (byte)((rgba[i] * a + 127) / 255);
                p[i + 1] = (byte)((rgba[i + 1] * a + 127) / 255);
                p[i + 2] = (byte)((rgba[i + 2] * a + 127) / 255);
                p[i + 3] = (byte)a;
            }
            rgba = p;
        }
        if (width > MaxSide || height > MaxSide)
        {
            float s = MathF.Min(MaxSide / (float)width, MaxSide / (float)height);
            int w = Math.Max(1, (int)(width * s)), h = Math.Max(1, (int)(height * s));
            var scaled = new byte[w * h * 4];
            Downsample(rgba, width, height, scaled, w, h);
            return new ImageData(w, h, scaled);
        }
        return new ImageData(width, height, rgba);
    }

    /// <summary>
    /// Scale premultiplied pixels down by averaging the source pixels each destination pixel covers (a box
    /// filter, weighted at the edges), which keeps fine detail from aliasing.
    /// </summary>
    internal static void Downsample(ReadOnlySpan<byte> src, int sw, int sh, Span<byte> dst, int dw, int dh)
    {
        float fx = sw / (float)dw, fy = sh / (float)dh;
        for (int y = 0; y < dh; y++)
        {
            float y0 = y * fy, y1 = y0 + fy;
            for (int x = 0; x < dw; x++)
            {
                float x0 = x * fx, x1 = x0 + fx;
                float r = 0, g = 0, b = 0, a = 0, total = 0;
                for (int sy = (int)y0; sy < Math.Min(sh, (int)MathF.Ceiling(y1)); sy++)
                {
                    float wy = MathF.Min(sy + 1, y1) - MathF.Max(sy, y0);
                    for (int sx = (int)x0; sx < Math.Min(sw, (int)MathF.Ceiling(x1)); sx++)
                    {
                        float w = wy * (MathF.Min(sx + 1, x1) - MathF.Max(sx, x0));
                        int i = (sy * sw + sx) * 4;
                        r += src[i] * w; g += src[i + 1] * w; b += src[i + 2] * w; a += src[i + 3] * w;
                        total += w;
                    }
                }
                int o = (y * dw + x) * 4;
                float k = total > 0 ? 1f / total : 0;
                dst[o] = (byte)(r * k + 0.5f);
                dst[o + 1] = (byte)(g * k + 0.5f);
                dst[o + 2] = (byte)(b * k + 0.5f);
                dst[o + 3] = (byte)(a * k + 0.5f);
            }
        }
    }
}

/// <summary>Where an image's texels are: its page, and its top-left in that page.</summary>
public readonly record struct ImageSlot(int Page, int X, int Y, int Width, int Height);

/// <summary>
/// Places images in GPU pages for drawing. Small images (both sides at most <see cref="SmallSide"/>) share
/// <see cref="SharedPageSize"/>-square pages, packed in shelves, so a list of avatars or icons draws in one
/// batch; a larger image gets a page of its own, with mipmaps, so it stays smooth drawn small. Renderers upload
/// what was placed since they last looked, as they do for glyph atlases.
/// <para>Placed images stay until the pages hold more than <see cref="Budget"/> bytes. Then, at the end of a
/// frame, the images not drawn longest are let go: a large one's page at once, a shared page once nothing on it
/// is left. One drawn again is placed again.</para>
/// </summary>
public sealed class ImagePages
{
    public const int SmallSide = 256;
    public const int SharedPageSize = 1024;

    /// <summary>Bytes the pages may hold before images not drawn lately are let go (mipmaps included).</summary>
    public long Budget { get; set; } = 256L << 20;

    /// <summary>One GPU texture's worth of images.</summary>
    public sealed class Page
    {
        public int Id { get; init; }
        public int Width { get; init; }
        public int Height { get; init; }
        /// <summary>Mip levels the page's texture has (1 for a shared page).</summary>
        public int Levels { get; init; }
        /// <summary>Bumped when the page is emptied for reuse: a renderer starts its uploads over.</summary>
        public int Generation { get; internal set; }
        /// <summary>Texels to upload, in order: level, rectangle, and premultiplied RGBA rows.</summary>
        public List<(int Level, int X, int Y, int W, int H, byte[] Pixels)> Uploads { get; } = new();
        internal bool _shelves;
        internal int ShelfX, ShelfY, ShelfH, Live;
        internal long Bytes;
    }

    sealed class Entry
    {
        public ImageSlot Slot;
        public long LastFrame;
    }

    readonly Dictionary<int, Page> _pages = new();
    readonly List<Page> _list = new();
    readonly Dictionary<ImageData, Entry> _placed = new(ReferenceEqualityComparer.Instance);
    readonly List<ImageData> _scratch = new();
    Comparison<ImageData>? _byLastDrawn;   // made once: a lambda over this would be a new delegate each eviction
    long _frame;
    long _bytes;
    int _nextPage = 1;
    const int Pad = 1;

    /// <summary>Bumped whenever a page is added or removed.</summary>
    public int Version { get; private set; }
    public int PageCount => _list.Count;
    /// <summary>The <paramref name="index"/>th page held (0 ≤ index &lt; <see cref="PageCount"/>).</summary>
    public Page PageAt(int index) => _list[index];
    public bool HasPage(int id) => _pages.ContainsKey(id);
    /// <summary>Bytes held by all pages.</summary>
    public long Bytes => _bytes;
    public int ImageCount => _placed.Count;

    /// <summary>Where <paramref name="image"/> is, placing it first if it is not yet; marks it drawn this frame.</summary>
    public ImageSlot Place(ImageData image)
    {
        if (_placed.TryGetValue(image, out var e))
        {
            e.LastFrame = _frame;
            return e.Slot;
        }
        var slot = image.Width <= SmallSide && image.Height <= SmallSide ? PlaceSmall(image) : PlaceLarge(image);
        _placed[image] = new Entry { Slot = slot, LastFrame = _frame };
        return slot;
    }

    ImageSlot PlaceSmall(ImageData image)
    {
        int w = image.Width, h = image.Height;
        foreach (var page in _list)
            if (page._shelves && TryShelf(page, w, h, out int x, out int y)) return Put(page, image, x, y);
        var p = AddPage(SharedPageSize, SharedPageSize, 1, shelves: true);
        TryShelf(p, w, h, out int px, out int py);
        return Put(p, image, px, py);
    }

    static bool TryShelf(Page p, int w, int h, out int x, out int y)
    {
        if (p.ShelfX + w + Pad > p.Width) { p.ShelfX = Pad; p.ShelfY += p.ShelfH + Pad; p.ShelfH = 0; }
        if (p.ShelfY + h + Pad > p.Height) { x = y = 0; return false; }
        x = p.ShelfX;
        y = p.ShelfY;
        p.ShelfX += w + Pad;
        p.ShelfH = Math.Max(p.ShelfH, h);
        return true;
    }

    ImageSlot Put(Page page, ImageData image, int x, int y)
    {
        page.Uploads.Add((0, x, y, image.Width, image.Height, image._pixels));
        page.Live++;
        return new ImageSlot(page.Id, x, y, image.Width, image.Height);
    }

    ImageSlot PlaceLarge(ImageData image)
    {
        int w = image.Width, h = image.Height;
        int levels = 1 + (int)MathF.Floor(MathF.Log2(Math.Max(w, h)));
        var page = AddPage(w, h, levels, shelves: false);
        page.Uploads.Add((0, 0, 0, w, h, image._pixels));
        byte[] src = image._pixels;
        for (int level = 1; level < levels; level++)
        {
            int lw = Math.Max(1, w >> 1), lh = Math.Max(1, h >> 1);
            var dst = new byte[lw * lh * 4];
            ImageData.Downsample(src, w, h, dst, lw, lh);
            page.Uploads.Add((level, 0, 0, lw, lh, dst));
            (src, w, h) = (dst, lw, lh);
        }
        page.Live = 1;
        return new ImageSlot(page.Id, 0, 0, image.Width, image.Height);
    }

    Page AddPage(int w, int h, int levels, bool shelves)
    {
        long bytes = (long)w * h * 4 * (levels > 1 ? 4 : 3) / 3;
        var p = new Page { Id = _nextPage++, Width = w, Height = h, Levels = levels, _shelves = shelves, ShelfX = Pad, ShelfY = Pad, Bytes = bytes };
        _pages.Add(p.Id, p);
        _list.Add(p);
        _bytes += bytes;
        Version++;
        return p;
    }

    /// <summary>Let an image go now: its texels are no longer needed (until it is drawn again).</summary>
    public void Release(ImageData image)
    {
        if (!_placed.Remove(image, out var e)) return;
        Free(e.Slot.Page);
    }

    void Free(int pageId)
    {
        var page = _pages[pageId];
        if (--page.Live > 0) return;
        if (page._shelves)
        {
            // Nothing left on it: start it over, keeping the texture.
            page.ShelfX = page.ShelfY = Pad;
            page.ShelfH = 0;
            page.Uploads.Clear();
            page.Generation++;
            return;
        }
        _pages.Remove(pageId);
        _list.Remove(page);
        _bytes -= page.Bytes;
        Version++;
    }

    /// <summary>
    /// End a frame: when over <see cref="Budget"/>, let go of the images drawn longest ago (never one drawn this
    /// frame) until under it or none is left to let go.
    /// </summary>
    public void EndFrame()
    {
        if (_bytes > Budget && _placed.Count > 0)
        {
            _scratch.Clear();
            foreach (var (image, e) in _placed)
                if (e.LastFrame < _frame) _scratch.Add(image);
            _scratch.Sort(_byLastDrawn ??= (a, b) => _placed[a].LastFrame.CompareTo(_placed[b].LastFrame));
            foreach (var image in _scratch)
            {
                if (_bytes <= Budget) break;
                Release(image);
            }
            _scratch.Clear();
        }
        _frame++;
    }
}
