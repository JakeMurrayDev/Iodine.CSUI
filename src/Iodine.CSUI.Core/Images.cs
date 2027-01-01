using System.Runtime.CompilerServices;

using Iodine.CSUI.Rendering;

using StbImageSharp;

namespace Iodine.CSUI;

/// <summary>
/// Represents a decoded image: premultiplied sRGB RGBA, eight bits a channel, rows top to bottom, unless it was asked to
/// keep more than sRGB's colors.
/// </summary>
/// <remarks>
/// An image is immutable, so it can be decoded on any thread and drawn by any window. PNG, JPEG, GIF, BMP, TGA, PSD
/// and HDR decode through stb_image, color profiles are honored, and an animated GIF or PNG keeps its frames (see
/// <see cref="Decode(ReadOnlySpan{byte})"/>).
/// </remarks>
public sealed partial class ImageData
{
    /// <summary>Represents the largest side an image keeps, in pixels: a larger image is scaled down to fit, as one GPU texture must hold it.</summary>
    public const int MaxSide = 8192;

    /// <summary>Gets the image's width.</summary>
    /// <value>The width in pixels.</value>
    public int Width { get; }

    /// <summary>Gets the image's height.</summary>
    /// <value>The height in pixels.</value>
    public int Height { get; }

    /// <summary>Gets the image's pixels.</summary>
    /// <value>
    /// Premultiplied RGBA in sRGB, rows top to bottom: <see cref="Width"/> × <see cref="Height"/> × 4 bytes. Of an image with
    /// more than sRGB's colors they are the nearest sRGB has, made the first time they are asked for.
    /// </value>
    public ReadOnlyMemory<byte> Pixels => Rgba8;

    /// <summary>The image's texels as it keeps them, which <see cref="Texels"/> says how to read.</summary>
    internal readonly byte[] _kept;
    byte[]? _narrow;
    byte[][]? _levels;

    ImageData(int width, int height, byte[] pixels)
    {
        Width = width;
        Height = height;
        _kept = pixels;
    }

    /// <summary>Gets the image's size.</summary>
    /// <value>The width and height in pixels.</value>
    public Size Size => new(Width, Height);

    /// <summary>Gets the image's frames, if it is animated.</summary>
    /// <value>
    /// The frames of a GIF or a PNG of more than one image, this image being the first; or <see langword="null"/> for a still
    /// image. It is set once, as the image is decoded.
    /// </value>
    public ImageAnimation? Animation { get; internal set; }

    /// <summary>Decodes an encoded image, such as a PNG or a JPEG.</summary>
    /// <param name="encoded">The image file's bytes.</param>
    /// <returns>The decoded image, upright, converted to sRGB and premultiplied.</returns>
    /// <remarks>
    /// <para>Everywhere it reads PNG, JPEG, GIF, BMP, TGA and PSD. On macOS and iOS it reads whatever else the system does too,
    /// such as the HEIC photos phones take.</para>
    /// <para>A photo is turned the way its camera says it was held, so its width and height are those it shows with.</para>
    /// <para>Pixels in a color space other than sRGB (a PNG's or JPEG's ICC profile of the matrix and curve kind, or a PNG's
    /// gamma and primaries) are converted to sRGB. Every frame of an animated GIF or PNG is decoded, each composed as it
    /// shows, into <see cref="Animation"/>. A still image over 256 pixels a side also gets the smaller versions it is
    /// drawn from when it is shown small, a third more memory, so decode large images off the UI thread and drawing one
    /// for the first time holds nothing up.</para>
    /// </remarks>
    public static ImageData Decode(ReadOnlySpan<byte> encoded) => Decode(encoded, ColorRange.Standard);

    /// <summary>Whether the framework reads a file itself, by its first bytes.</summary>
    static unsafe bool IsReadHere(ReadOnlySpan<byte> encoded)
    {
        fixed (byte* p = encoded)
        {
            using var stream = new UnmanagedMemoryStream(p, encoded.Length);
            return ImageInfo.FromStream(stream) is not null;
        }
    }

    /// <summary>Decodes a still image without the system: on Windows and Linux every one, and elsewhere those asked for in sRGB.</summary>
    internal static ImageData DecodeHere(ReadOnlySpan<byte> encoded, ColorRange range)
    {
        ImageResult r;
        unsafe
        {
            fixed (byte* p = encoded)
            {
                using (var stream = new UnmanagedMemoryStream(p, encoded.Length))
                {
                    r = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
                }
            }
        }

        var (width, height) = (r.Width, r.Height);
        var rgba = PhotoTurn.Apply(PhotoTurn.Of(encoded), r.Data, ref width, ref height);
        var profile = ColorProfile.Of(encoded);
        if (range != ColorRange.Standard && profile?.TryKeepWide(rgba, width, height) is { } wide)
        {
            return wide;
        }

        var pixels = rgba.AsSpan(0, width * height * 4);
        profile?.ToSrgb(pixels);
        Premultiply(pixels, pixels);
        return FromRgba(width, height, rgba, premultiplied: true);
    }

    /// <summary>Whether the image gets a page of its own, with mipmaps, rather than sharing one.</summary>
    internal bool IsLarge => Width > ImagePages.SmallSide || Height > ImagePages.SmallSide;

    /// <summary>
    /// The image at half its size, a quarter and so on down to one pixel, each side rounded down. Made once: with the
    /// image, or by the first draw of an animation's frame, as most of those aren't shown yet.
    /// </summary>
    internal byte[][] Levels()
    {
        if (_levels is { } made)
        {
            return made;
        }

        if (Texels != Texels.Srgb8)
        {
            return _levels = WideLevels();
        }

        int w = Width, h = Height;
        var levels = new byte[(int)MathF.Floor(MathF.Log2(Math.Max(w, h)))][];
        var src = _kept;
        for (int i = 0; i < levels.Length; i++)
        {
            int lw = Math.Max(1, w >> 1), lh = Math.Max(1, h >> 1);
            var dst = new byte[lw * lh * 4];
            Downsample(src, w, h, dst, lw, lh);
            (src, w, h) = (levels[i] = dst, lw, lh);
        }

        return _levels = levels;
    }

    /// <summary>Reads and decodes an image file.</summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>The decoded image, as <see cref="Decode(ReadOnlySpan{byte})"/> makes it.</returns>
    public static ImageData Load(string path) => Decode(File.ReadAllBytes(path));

    /// <summary>Opens, reads and decodes an image file on the thread pool.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="cancel">A token that gives up waiting for the image. The load itself stops once everyone waiting for it has given up.</param>
    /// <returns>A task that completes with the decoded image, in sRGB.</returns>
    public static Task<ImageData> LoadAsync(string path, CancellationToken cancel) => LoadAsync(path, ColorRange.Standard, cancel);

    /// <summary>Makes an image from RGBA pixels, eight bits a channel, rows top to bottom.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="rgba">The pixels: at least <paramref name="width"/> × <paramref name="height"/> × 4 bytes.</param>
    /// <param name="premultiplied"><see langword="true"/> if the colors are already multiplied by alpha; <see langword="false"/> to premultiply them here.</param>
    /// <returns>The image, scaled down to fit <see cref="MaxSide"/> if a side is longer.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is not positive.</exception>
    /// <exception cref="ArgumentException"><paramref name="rgba"/> holds too few bytes for the size.</exception>
    /// <remarks>
    /// The array is copied when it is premultiplied or scaled, and kept as the image's pixels otherwise, so don't change it
    /// afterwards. An image over 256 pixels a side also gets its smaller versions here, as one that is decoded does, so make
    /// large images off the UI thread and drawing one for the first time holds nothing up.
    /// </remarks>
    public static ImageData FromRgba(int width, int height, byte[] rgba, bool premultiplied)
    {
        var image = WithoutLevels(width, height, rgba, premultiplied);
        if (image.IsLarge)
        {
            image.Levels();
        }

        return image;
    }

    /// <summary>The same, with its smaller versions left to whoever draws it first.</summary>
    internal static ImageData WithoutLevels(int width, int height, byte[] rgba, bool premultiplied)
    {
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Iodine: An image needs pixels.");
        }

        if (rgba.Length < (long)width * height * 4)
        {
            throw new ArgumentException("Iodine: Too few bytes for the size.", nameof(rgba));
        }

        if (!premultiplied)
        {
            var p = new byte[width * height * 4];
            Premultiply(rgba.AsSpan(0, p.Length), p);
            rgba = p;
        }
        if (width > MaxSide || height > MaxSide)
        {
            var (w, h) = Fit(width, height, MaxSide);
            var scaled = new byte[w * h * 4];
            Downsample(rgba, width, height, scaled, w, h);
            return new ImageData(w, h, scaled);
        }
        return new ImageData(width, height, rgba);
    }

    /// <summary>The size of an image with a side longer than <paramref name="side"/>, scaled down until neither is.</summary>
    static (int Width, int Height) Fit(int width, int height, int side)
    {
        float s = MathF.Min(side / (float)width, side / (float)height);
        return (Math.Max(1, (int)(width * s)), Math.Max(1, (int)(height * s)));
    }

    /// <summary>The image with no side longer than asked: itself, or a smaller copy.</summary>
    internal ImageData Within(int maxSide)
    {
        if (Width <= maxSide && Height <= maxSide)
        {
            return this;
        }

        var (w, h) = Fit(Width, Height, maxSide);
        if (Texels != Texels.Srgb8)
        {
            return WideWithin(w, h);
        }

        var scaled = new byte[w * h * 4];
        Downsample(_kept, Width, Height, scaled, w, h);
        return FromRgba(w, h, scaled, premultiplied: true);
    }

    /// <summary>The pixels with their colors no longer multiplied by alpha, as an image file has them.</summary>
    internal byte[] Straight()
    {
        var pixels = Rgba8;
        var rgba = new byte[pixels.Length];
        for (int i = 0; i < rgba.Length; i += 4)
        {
            int a = pixels[i + 3], half = a / 2;
            if (a > 0)
            {
                rgba[i] = (byte)Math.Min(255, (pixels[i] * 255 + half) / a);
                rgba[i + 1] = (byte)Math.Min(255, (pixels[i + 1] * 255 + half) / a);
                rgba[i + 2] = (byte)Math.Min(255, (pixels[i + 2] * 255 + half) / a);
                rgba[i + 3] = (byte)a;
            }
        }

        return rgba;
    }

    /// <summary>Multiply colors by their alpha, into <paramref name="to"/>, which may be the same pixels.</summary>
    static void Premultiply(ReadOnlySpan<byte> rgba, Span<byte> to)
    {
        for (int i = 0; i < to.Length; i += 4)
        {
            int a = rgba[i + 3];
            to[i] = (byte)((rgba[i] * a + 127) / 255);
            to[i + 1] = (byte)((rgba[i + 1] * a + 127) / 255);
            to[i + 2] = (byte)((rgba[i + 2] * a + 127) / 255);
            to[i + 3] = (byte)a;
        }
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

/// <summary>Represents where an image's texels are: its page, and its rectangle in that page.</summary>
/// <param name="Page">The <see cref="ImagePages.Page.Id"/> of the page that holds the image.</param>
/// <param name="X">The left of the image in the page, in texels.</param>
/// <param name="Y">The top of the image in the page, in texels.</param>
/// <param name="Width">The image's width, in texels.</param>
/// <param name="Height">The image's height, in texels.</param>
internal readonly record struct ImageSlot(int Page, int X, int Y, int Width, int Height);

/// <summary>Represents the GPU pages images are placed in for drawing.</summary>
/// <remarks>
/// <para>Small images, both sides at most <see cref="SmallSide"/>, share pages <see cref="SharedPageSize"/> texels
/// square, packed in shelves, so a list of avatars or icons draws in one batch. A larger image gets a page of its own,
/// with mipmaps, so it stays smooth drawn small. Renderers upload what was placed since they last looked, as they do
/// for glyph atlases.</para>
/// <para>Placed images stay until the pages hold more than <see cref="Budget"/> bytes. Then, at the end of a frame,
/// the images not drawn longest are let go: a large one's page at once, a shared page once nothing on it is left. A
/// page a window shows, which it says with <see cref="Hold"/>, stays with all it has. An image drawn again is placed
/// again, which costs its upload.</para>
/// <para>The pages don't keep an image: one that nothing else has any more is let go of too, at the end of the first frame
/// after the garbage collector found that out, whatever the budget.</para>
/// <para>An animated image gets a page of its own, and plays as windows call <see cref="Animate"/>. If its frames
/// together take at most <see cref="ResidentAnimationBytes"/>, they are all uploaded once, one texture layer each, and
/// a new frame is only a different layer drawn. A larger one keeps one frame on the GPU and uploads the next as it
/// comes.</para>
/// <para>An <see cref="ImageStream"/> gets a page of its own too. Renderers upload its newest frame straight from it, just
/// before they draw.</para>
/// </remarks>
internal sealed class ImagePages
{
    /// <summary>Represents the longest side, in pixels, of an image that shares a page with others.</summary>
    public const int SmallSide = 256;

    /// <summary>Represents the side, in texels, of a page that small images share.</summary>
    public const int SharedPageSize = 1024;

    /// <summary>Gets or sets how many bytes the pages may hold before images not drawn lately are let go.</summary>
    /// <value>The budget in bytes, mipmaps included; 64 MB by default.</value>
    public long Budget { get; set; } = 64L << 20;

    /// <summary>Gets or sets the most bytes an animated image's frames may take together for all of them to be kept on the GPU.</summary>
    /// <value>The limit in bytes; 32 MB by default.</value>
    /// <remarks>An animation larger than this, or of more than <see cref="MaxLayers"/> frames, uploads each frame as it shows.</remarks>
    public long ResidentAnimationBytes { get; set; } = 32L << 20;

    /// <summary>Represents the most layers a page's texture has: WebGPU's lowest guaranteed limit on texture array layers.</summary>
    public const int MaxLayers = 256;

    /// <summary>Initializes a new instance of the <see cref="ImagePages"/> class.</summary>
    /// <remarks>The set starts with no pages; images are placed on pages as they are first drawn.</remarks>
    public ImagePages()
    {
    }

    /// <summary>Represents one GPU texture's worth of images.</summary>
    public sealed class Page
    {
        /// <summary>Initializes a new instance of the <see cref="Page"/> class.</summary>
        /// <remarks>The page starts with no uploads.</remarks>
        public Page()
        {
        }

        /// <summary>Gets or initializes the page's identifier, which <see cref="ImageSlot.Page"/> names.</summary>
        /// <value>A positive number, unique among the pages of one <see cref="ImagePages"/>.</value>
        public int Id { get; init; }

        /// <summary>Gets or initializes the width of the page's texture.</summary>
        /// <value>The width in texels.</value>
        public int Width { get; init; }

        /// <summary>Gets or initializes the height of the page's texture.</summary>
        /// <value>The height in texels.</value>
        public int Height { get; init; }

        /// <summary>Gets or initializes how many mip levels the page's texture has.</summary>
        /// <value>The number of mip levels: 1 for a shared page or an animated image's page.</value>
        public int Levels { get; init; }

        /// <summary>Gets or initializes how many layers the page's texture has.</summary>
        /// <value>An animated image's frame count when all its frames are kept on the GPU; otherwise, 1.</value>
        public int Layers { get; init; } = 1;

        /// <summary>Gets or initializes how the page's texels are kept.</summary>
        /// <value>The same for every image on the page.</value>
        public Texels Texels { get; init; }

        /// <summary>Gets the layer to draw.</summary>
        /// <value>The frame an animated image shows now, when all its frames are kept; otherwise, 0.</value>
        public int Layer { get; internal set; }

        /// <summary>Gets the page's generation, which moves on when the page's texels are replaced.</summary>
        /// <value>A number that changes when the page is emptied for reuse or an animation uploads its next frame; a renderer then starts its uploads over.</value>
        public int Generation { get; internal set; }

        /// <summary>Gets the texels to upload to the page's texture, in order.</summary>
        /// <value>Each upload's mip level, layer and rectangle, and its rows, as <see cref="Texels"/> says.</value>
        public List<(int Level, int Layer, int X, int Y, int W, int H, byte[] Pixels)> Uploads { get; } = new();
        internal bool _shelves;
        internal int ShelfX, ShelfY, ShelfH, Live, Held;
        internal long LastHeld;
        internal long Bytes;
        /// <summary>The image on a page of its own, from when it is placed until no window shows it.</summary>
        internal object? Image;
        internal bool Moves;
        internal long Start;
        internal bool Started;
        internal int Frame;
    }

    sealed class Entry(object image, ImageSlot slot, long frame)
    {
        public readonly WeakReference<object> Image = new(image);
        public readonly ImageSlot Slot = slot;
        public long LastFrame = frame;
        public int Index;
    }

    readonly Dictionary<int, Page> _pages = new();
    readonly List<Page> _list = new();
    readonly ConditionalWeakTable<object, Entry> _placed = new();
    readonly List<Entry> _entries = new();
    readonly List<Entry> _scratch = new();
    static readonly Comparison<Entry> s_byLastDrawn = static (a, b) => a.LastFrame.CompareTo(b.LastFrame);
    int _collections;
    long _frame;
    long _bytes;
    int _nextPage = 1;
    const int Pad = 1;

    /// <summary>Gets the version of the set of pages, which moves on whenever a page is added or removed.</summary>
    /// <value>A number that changes whenever a page is added or removed.</value>
    public int Version { get; private set; }

    /// <summary>Gets how many pages are held.</summary>
    /// <value>The number of pages.</value>
    public int PageCount => _list.Count;

    /// <summary>Gets a page held.</summary>
    /// <param name="index">The page's index, from 0 to <see cref="PageCount"/> − 1.</param>
    /// <returns>The page at <paramref name="index"/>.</returns>
    public Page PageAt(int index) => _list[index];

    /// <summary>Tells whether a page is still held.</summary>
    /// <param name="id">The page's <see cref="Page.Id"/>.</param>
    /// <returns><see langword="true"/> if the page is held; otherwise, <see langword="false"/>.</returns>
    public bool HasPage(int id) => _pages.ContainsKey(id);

    /// <summary>Gets how many bytes all pages hold.</summary>
    /// <value>The bytes of every page's texture, mipmaps and layers included.</value>
    public long Bytes => _bytes;

    /// <summary>Gets how many images are placed.</summary>
    /// <value>The number of images placed.</value>
    public int ImageCount => _entries.Count;

    /// <summary>Gets how many animated images and streams are placed.</summary>
    /// <value>The number of animated images and streams placed. While it is 0, windows need not look for any to play.</value>
    public int AnimationCount { get; private set; }

    /// <summary>Finds where an image is, placing it first if it isn't placed yet, and marks it drawn this frame.</summary>
    /// <param name="image">The image to place.</param>
    /// <returns>The page and rectangle that hold the image's texels.</returns>
    public ImageSlot Place(ImageData image)
    {
        if (Placed(image, out var placed))
        {
            return placed;
        }

        var slot = image.Animation is not null ? PlaceAnimated(image)
            : image.IsLarge ? PlaceLarge(image) : PlaceSmall(image);
        Remember(image, slot);
        return slot;
    }

    bool Placed(object image, out ImageSlot slot)
    {
        if (!_placed.TryGetValue(image, out var e))
        {
            slot = default;
            return false;
        }

        e.LastFrame = _frame;
        slot = e.Slot;
        var page = _pages[slot.Page];
        if (!page._shelves)
        {
            page.Image = image;
        }

        return true;
    }

    void Remember(object image, ImageSlot slot)
    {
        var e = new Entry(image, slot, _frame) { Index = _entries.Count };
        _entries.Add(e);
        _placed.Add(image, e);
    }

    /// <summary>Finds where a stream is, making its page first if it has none yet, and marks it drawn this frame.</summary>
    /// <param name="stream">The stream to place.</param>
    /// <returns>The stream's page, all of it.</returns>
    public ImageSlot Place(ImageStream stream)
    {
        if (Placed(stream, out var placed))
        {
            return placed;
        }

        var page = AddPage(stream.Width, stream.Height, 1, shelves: false);
        page.Image = stream;
        page.Moves = true;
        page.Live = 1;
        AnimationCount++;
        var slot = new ImageSlot(page.Id, 0, 0, stream.Width, stream.Height);
        Remember(stream, slot);
        return slot;
    }

    ImageSlot PlaceSmall(ImageData image)
    {
        int w = image.Width, h = image.Height;
        foreach (var page in _list)
        {
            if (page._shelves && page.Texels == image.Texels && TryShelf(page, w, h, out int x, out int y))
            {
                return Put(page, image, x, y);
            }
        }

        var p = AddPage(SharedPageSize, SharedPageSize, 1, shelves: true, texels: image.Texels);
        TryShelf(p, w, h, out int px, out int py);
        return Put(p, image, px, py);
    }

    /// <summary>Finds room for an image on a page, in <see cref="TextureBlocks"/> no other image has texels in: each is written by itself.</summary>
    static bool TryShelf(Page p, int w, int h, out int x, out int y)
    {
        if (p.ShelfX + w + Pad > p.Width) { p.ShelfX = Pad; p.ShelfY = TextureBlocks.From(p.ShelfY + p.ShelfH) + Pad; p.ShelfH = 0; }
        if (p.ShelfY + h + Pad > p.Height) { x = y = 0; return false; }
        x = p.ShelfX;
        y = p.ShelfY;
        p.ShelfX = TextureBlocks.From(x + w) + Pad;
        p.ShelfH = Math.Max(p.ShelfH, h);
        return true;
    }

    ImageSlot Put(Page page, ImageData image, int x, int y)
    {
        page.Uploads.Add((0, 0, x, y, image.Width, image.Height, image._kept));
        page.Live++;
        return new ImageSlot(page.Id, x, y, image.Width, image.Height);
    }

    ImageSlot PlaceLarge(ImageData image)
    {
        int w = image.Width, h = image.Height;
        var levels = image.Levels();
        var page = AddPage(w, h, 1 + levels.Length, shelves: false, texels: image.Texels);
        page.Uploads.Add((0, 0, 0, 0, w, h, image._kept));
        for (int i = 0; i < levels.Length; i++)
        {
            (w, h) = (Math.Max(1, w >> 1), Math.Max(1, h >> 1));
            page.Uploads.Add((i + 1, 0, 0, 0, w, h, levels[i]));
        }

        page.Image = image;
        page.Live = 1;
        return new ImageSlot(page.Id, 0, 0, image.Width, image.Height);
    }

    /// <summary>
    /// An animated image's page, no mipmaps (frames are mostly drawn at their size): every frame a layer of it
    /// if they fit <see cref="ResidentAnimationBytes"/>, else one, re-uploaded with each frame.
    /// </summary>
    ImageSlot PlaceAnimated(ImageData image)
    {
        var a = image.Animation!;
        int w = image.Width, h = image.Height;
        bool resident = a.FrameCount <= MaxLayers && (long)w * h * 4 * a.FrameCount <= ResidentAnimationBytes;
        var page = AddPage(w, h, 1, shelves: false, layers: resident ? a.FrameCount : 1);
        page.Image = image;
        page.Moves = true;
        if (resident)
        {
            for (int i = 0; i < a.FrameCount; i++)
            {
                page.Uploads.Add((0, i, 0, 0, w, h, a.Frame(i)._kept));
            }
        }
        else
        {
            page.Uploads.Add((0, 0, 0, 0, w, h, image._kept));
        }

        page.Live = 1;
        AnimationCount++;
        return new ImageSlot(page.Id, 0, 0, w, h);
    }

    /// <summary>Finds the stream a page holds.</summary>
    /// <param name="pageId">The page's <see cref="Page.Id"/>.</param>
    /// <returns>The stream, or <see langword="null"/> if the page isn't held or holds images.</returns>
    public ImageStream? StreamOn(int pageId) => _pages.TryGetValue(pageId, out var p) ? p.Image as ImageStream : null;

    /// <summary>Tells whether a page holds an animated image.</summary>
    /// <param name="pageId">The page's <see cref="Page.Id"/>.</param>
    /// <returns><see langword="true"/> if the page is held and holds an animated image; otherwise, <see langword="false"/>.</returns>
    public bool IsAnimated(int pageId) => _pages.TryGetValue(pageId, out var p) && p.Moves && p.Image is ImageData;

    /// <summary>Moves an animated image's page to the frame that shows at a given time.</summary>
    /// <param name="pageId">The page's <see cref="Page.Id"/>.</param>
    /// <param name="now">The time, in <see cref="Dispatcher.Now"/> ticks.</param>
    /// <returns>
    /// When the next frame is due, in <see cref="Dispatcher.Now"/> ticks; or <see cref="long.MaxValue"/> if never, because
    /// the animation has played out or the page holds no animated image.
    /// </returns>
    /// <remarks>
    /// The animation's clock starts the first time its page is asked. The image counts as drawn this frame. When all
    /// its frames are kept, this sets <see cref="Page.Layer"/>; otherwise it queues the frame's upload and moves the
    /// page's <see cref="Page.Generation"/> on.
    /// </remarks>
    public long Animate(int pageId, long now)
    {
        if (!_pages.TryGetValue(pageId, out var page))
        {
            return long.MaxValue;
        }

        if (page.Image is not { } shown || !page.Moves)
        {
            return long.MaxValue;
        }

        if (_placed.TryGetValue(shown, out var e))
        {
            e.LastFrame = _frame;
        }

        if (shown is not ImageData image)
        {
            return long.MaxValue;
        }

        var a = image.Animation!;
        if (!page.Started) { page.Start = now; page.Started = true; }
        long f = System.Diagnostics.Stopwatch.Frequency;
        int frame = a.FrameAt((now - page.Start) * 1000 / f, out long nextMs);
        if (frame != page.Frame)
        {
            page.Frame = frame;
            if (page.Layers > 1)
            {
                page.Layer = frame;
            }
            else
            {
                page.Uploads.Clear();
                page.Uploads.Add((0, 0, 0, 0, image.Width, image.Height, a.Frame(frame)._kept));
                page.Generation++;
            }
        }

        return nextMs == long.MaxValue ? long.MaxValue : page.Start + (nextMs * f + 999) / 1000;
    }

    /// <summary>Keeps a page while a window shows it, whether or not the window paints it again.</summary>
    /// <param name="pageId">The page's <see cref="Page.Id"/>.</param>
    /// <remarks>Each call is undone by one to <see cref="Drop"/>.</remarks>
    public void Hold(int pageId) => _pages[pageId].Held++;

    /// <summary>Undoes a <see cref="Hold"/>, as the window shows the page no more.</summary>
    /// <param name="pageId">The page's <see cref="Page.Id"/>.</param>
    public void Drop(int pageId)
    {
        if (_pages.TryGetValue(pageId, out var page) && --page.Held == 0)
        {
            page.LastHeld = _frame - 1;
            page.Image = null;
        }
    }

    Page AddPage(int w, int h, int levels, bool shelves, int layers = 1, Texels texels = Texels.Srgb8)
    {
        long bytes = (long)w * h * texels.Bytes() * layers * (levels > 1 ? 4 : 3) / 3;
        var p = new Page { Id = _nextPage++, Width = w, Height = h, Levels = levels, Layers = layers, Texels = texels, _shelves = shelves, ShelfX = Pad, ShelfY = Pad, Bytes = bytes };
        _pages.Add(p.Id, p);
        _list.Add(p);
        _bytes += bytes;
        Version++;
        return p;
    }

    /// <summary>Lets an image go now, as its texels are no longer needed.</summary>
    /// <param name="image">The image to let go; nothing happens if it isn't placed.</param>
    /// <remarks>An image drawn again after this is placed again.</remarks>
    public void Release(ImageData image)
    {
        if (_placed.TryGetValue(image, out var e))
        {
            LetGo(e);
        }
    }

    void LetGo(Entry e)
    {
        if (e.Image.TryGetTarget(out object? image))
        {
            _placed.Remove(image);
        }

        var last = _entries[^1];
        _entries[last.Index = e.Index] = last;
        _entries.RemoveAt(_entries.Count - 1);
        Free(e.Slot.Page);
    }


    void Free(int pageId)
    {
        var page = _pages[pageId];
        if (--page.Live > 0)
        {
            return;
        }

        if (page._shelves)
        {
            page.ShelfX = page.ShelfY = Pad;
            page.ShelfH = 0;
            page.Uploads.Clear();
            page.Generation++;
            return;
        }
        if (page.Moves)
        {
            AnimationCount--;
        }

        _pages.Remove(pageId);
        _list.Remove(page);
        _bytes -= page.Bytes;
        Version++;
    }

    /// <summary>Ends a frame, letting go of images nothing has any more, and of others if the pages hold more than <see cref="Budget"/>.</summary>
    /// <remarks>
    /// The images drawn longest ago go first, never one drawn this frame or on a page held, until the pages are within the budget or
    /// nothing is left to let go.
    /// </remarks>
    public void EndFrame()
    {
        if (GC.CollectionCount(2) is var collections && collections != _collections)
        {
            _collections = collections;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var e = _entries[i];
                if (_pages[e.Slot.Page].Held == 0 && !e.Image.TryGetTarget(out _))
                {
                    LetGo(e);
                }
            }
        }

        if (_bytes > Budget)
        {
            foreach (var e in _entries)
            {
                var page = _pages[e.Slot.Page];
                e.LastFrame = Math.Max(e.LastFrame, page.LastHeld);
                if (e.LastFrame < _frame && page.Held == 0)
                {
                    _scratch.Add(e);
                }
            }

            _scratch.Sort(s_byLastDrawn);
            foreach (var e in _scratch)
            {
                if (_bytes <= Budget)
                {
                    break;
                }

                LetGo(e);
            }

            _scratch.Clear();
        }

        _frame++;
    }
}
