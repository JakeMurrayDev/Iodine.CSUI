using StbImageSharp;

namespace Iodine.CSUI;

/// <summary>
/// Represents a decoded image: premultiplied sRGB RGBA, eight bits a channel, rows top to bottom.
/// </summary>
/// <remarks>
/// An image is immutable, so it can be decoded on any thread and drawn by any window. PNG, JPEG, GIF, BMP, TGA, PSD
/// and HDR decode through stb_image, color profiles are honored, and an animated GIF or PNG keeps its frames (see
/// <see cref="Decode"/>).
/// </remarks>
public sealed class ImageData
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
    /// <value>Premultiplied RGBA, rows top to bottom: <see cref="Width"/> × <see cref="Height"/> × 4 bytes.</value>
    public ReadOnlyMemory<byte> Pixels => _pixels;
    internal readonly byte[] _pixels;
    byte[][]? _levels;

    ImageData(int width, int height, byte[] pixels)
    {
        Width = width;
        Height = height;
        _pixels = pixels;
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
    /// <returns>The decoded image, converted to sRGB and premultiplied.</returns>
    /// <remarks>
    /// Pixels in a color space other than sRGB (a PNG's or JPEG's ICC profile of the matrix and curve kind, or a PNG's
    /// gamma and primaries) are converted to sRGB. Every frame of an animated GIF or PNG is decoded, each composed as it
    /// shows, into <see cref="Animation"/>. A still image over 256 pixels a side also gets the smaller versions it is
    /// drawn from when it is shown small, a third more memory, so decode large images off the UI thread and drawing one
    /// for the first time holds nothing up.
    /// </remarks>
    public static ImageData Decode(ReadOnlySpan<byte> encoded)
    {
        if ((ImageAnimation.DecodeGif(encoded) ?? ImageAnimation.DecodePng(encoded)) is { } animated)
        {
            return animated;
        }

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
        ColorProfile.Of(encoded)?.ToSrgb(r.Data.AsSpan(0, r.Width * r.Height * 4));
        return FromRgba(r.Width, r.Height, r.Data, premultiplied: false);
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

        int w = Width, h = Height;
        var levels = new byte[(int)MathF.Floor(MathF.Log2(Math.Max(w, h)))][];
        var src = _pixels;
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
    /// <returns>The decoded image, as <see cref="Decode"/> makes it.</returns>
    public static ImageData Load(string path) => Decode(File.ReadAllBytes(path));

    /// <summary>Opens, reads and decodes an image file on the thread pool.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="cancel">A token that gives up waiting for the image. The load itself stops once everyone waiting for it has given up.</param>
    /// <returns>A task that completes with the decoded image, as <see cref="Decode"/> makes it.</returns>
    /// <remarks>
    /// A file asked for again while it loads, or while its image is still in use, isn't read again: every caller gets
    /// the same image. One that changed since, by its time or its length, is.
    /// </remarks>
    public static Task<ImageData> LoadAsync(string path, CancellationToken cancel = default) => ImageLoads.Get(path, cancel);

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

        if (rgba.Length < width * height * 4)
        {
            throw new ArgumentException("Iodine: Too few bytes for the size.", nameof(rgba));
        }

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
/// the images not drawn longest are let go: a large one's page at once, a shared page once nothing on it is left. An
/// image drawn again is placed again.</para>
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
    /// <value>The budget in bytes, mipmaps included; 256 MB by default.</value>
    public long Budget { get; set; } = 256L << 20;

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

        /// <summary>Gets the layer to draw.</summary>
        /// <value>The frame an animated image shows now, when all its frames are kept; otherwise, 0.</value>
        public int Layer { get; internal set; }

        /// <summary>Gets the page's generation, which moves on when the page's texels are replaced.</summary>
        /// <value>A number that changes when the page is emptied for reuse or an animation uploads its next frame; a renderer then starts its uploads over.</value>
        public int Generation { get; internal set; }

        /// <summary>Gets the texels to upload to the page's texture, in order.</summary>
        /// <value>Each upload's mip level, layer and rectangle, and its premultiplied RGBA rows.</value>
        public List<(int Level, int Layer, int X, int Y, int W, int H, byte[] Pixels)> Uploads { get; } = new();
        internal bool _shelves;
        internal int ShelfX, ShelfY, ShelfH, Live;
        internal long Bytes;
        internal ImageData? Animated;
        internal ImageStream? Stream;
        internal long Start;
        internal bool Started;
        internal int Frame;
    }

    sealed class Entry
    {
        public ImageSlot Slot;
        public long LastFrame;
    }

    readonly Dictionary<int, Page> _pages = new();
    readonly List<Page> _list = new();
    readonly Dictionary<object, Entry> _placed = new(ReferenceEqualityComparer.Instance);
    readonly List<object> _scratch = new();
    Comparison<object>? _byLastDrawn;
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
    public int ImageCount => _placed.Count;

    /// <summary>Gets how many animated images and streams are placed.</summary>
    /// <value>The number of animated images and streams placed. While it is 0, windows need not look for any to play.</value>
    public int AnimationCount { get; private set; }

    /// <summary>Finds where an image is, placing it first if it isn't placed yet, and marks it drawn this frame.</summary>
    /// <param name="image">The image to place.</param>
    /// <returns>The page and rectangle that hold the image's texels.</returns>
    public ImageSlot Place(ImageData image)
    {
        if (_placed.TryGetValue(image, out var e))
        {
            e.LastFrame = _frame;
            return e.Slot;
        }
        var slot = image.Animation is not null ? PlaceAnimated(image)
            : image.IsLarge ? PlaceLarge(image) : PlaceSmall(image);
        _placed[image] = new Entry { Slot = slot, LastFrame = _frame };
        return slot;
    }

    /// <summary>Finds where a stream is, making its page first if it has none yet, and marks it drawn this frame.</summary>
    /// <param name="stream">The stream to place.</param>
    /// <returns>The stream's page, all of it.</returns>
    public ImageSlot Place(ImageStream stream)
    {
        if (_placed.TryGetValue(stream, out var e))
        {
            e.LastFrame = _frame;
            return e.Slot;
        }

        var page = AddPage(stream.Width, stream.Height, 1, shelves: false);
        page.Stream = stream;
        page.Live = 1;
        AnimationCount++;
        var slot = new ImageSlot(page.Id, 0, 0, stream.Width, stream.Height);
        _placed[stream] = new Entry { Slot = slot, LastFrame = _frame };
        return slot;
    }

    ImageSlot PlaceSmall(ImageData image)
    {
        int w = image.Width, h = image.Height;
        foreach (var page in _list)
        {
            if (page._shelves && TryShelf(page, w, h, out int x, out int y))
            {
                return Put(page, image, x, y);
            }
        }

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
        page.Uploads.Add((0, 0, x, y, image.Width, image.Height, image._pixels));
        page.Live++;
        return new ImageSlot(page.Id, x, y, image.Width, image.Height);
    }

    ImageSlot PlaceLarge(ImageData image)
    {
        int w = image.Width, h = image.Height;
        var levels = image.Levels();
        var page = AddPage(w, h, 1 + levels.Length, shelves: false);
        page.Uploads.Add((0, 0, 0, 0, w, h, image._pixels));
        for (int i = 0; i < levels.Length; i++)
        {
            (w, h) = (Math.Max(1, w >> 1), Math.Max(1, h >> 1));
            page.Uploads.Add((i + 1, 0, 0, 0, w, h, levels[i]));
        }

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
        page.Animated = image;
        if (resident)
        {
            for (int i = 0; i < a.FrameCount; i++)
            {
                page.Uploads.Add((0, i, 0, 0, w, h, a.Frame(i)._pixels));
            }
        }
        else
        {
            page.Uploads.Add((0, 0, 0, 0, w, h, image._pixels));
        }

        page.Live = 1;
        AnimationCount++;
        return new ImageSlot(page.Id, 0, 0, w, h);
    }

    /// <summary>Finds the stream a page holds.</summary>
    /// <param name="pageId">The page's <see cref="Page.Id"/>.</param>
    /// <returns>The stream, or <see langword="null"/> if the page isn't held or holds images.</returns>
    public ImageStream? StreamOn(int pageId) => _pages.TryGetValue(pageId, out var p) ? p.Stream : null;

    /// <summary>Tells whether a page holds an animated image.</summary>
    /// <param name="pageId">The page's <see cref="Page.Id"/>.</param>
    /// <returns><see langword="true"/> if the page is held and holds an animated image; otherwise, <see langword="false"/>.</returns>
    public bool IsAnimated(int pageId) => _pages.TryGetValue(pageId, out var p) && p.Animated is not null;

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

        if (page.Stream is { } stream)
        {
            _placed[stream].LastFrame = _frame;
            return long.MaxValue;
        }

        if (page.Animated is not { } image)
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
                page.Uploads.Add((0, 0, 0, 0, image.Width, image.Height, a.Frame(frame)._pixels));
                page.Generation++;
            }
        }
        if (_placed.TryGetValue(image, out var e))
        {
            e.LastFrame = _frame;
        }

        return nextMs == long.MaxValue ? long.MaxValue : page.Start + (nextMs * f + 999) / 1000;
    }

    Page AddPage(int w, int h, int levels, bool shelves, int layers = 1)
    {
        long bytes = (long)w * h * 4 * layers * (levels > 1 ? 4 : 3) / 3;
        var p = new Page { Id = _nextPage++, Width = w, Height = h, Levels = levels, Layers = layers, _shelves = shelves, ShelfX = Pad, ShelfY = Pad, Bytes = bytes };
        _pages.Add(p.Id, p);
        _list.Add(p);
        _bytes += bytes;
        Version++;
        return p;
    }

    /// <summary>Lets an image go now, as its texels are no longer needed.</summary>
    /// <param name="image">The image to let go; nothing happens if it isn't placed.</param>
    /// <remarks>An image drawn again after this is placed again.</remarks>
    public void Release(ImageData image) => LetGo(image);

    void LetGo(object image)
    {
        if (!_placed.Remove(image, out var e))
        {
            return;
        }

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
        if (page.Animated is not null || page.Stream is not null)
        {
            AnimationCount--;
        }

        _pages.Remove(pageId);
        _list.Remove(page);
        _bytes -= page.Bytes;
        Version++;
    }

    /// <summary>Ends a frame, letting images go if the pages hold more than <see cref="Budget"/>.</summary>
    /// <remarks>
    /// The images drawn longest ago go first, never one drawn this frame, until the pages are within the budget or
    /// nothing is left to let go.
    /// </remarks>
    public void EndFrame()
    {
        if (_bytes > Budget && _placed.Count > 0)
        {
            _scratch.Clear();
            foreach (var (image, e) in _placed)
            {
                if (e.LastFrame < _frame)
                {
                    _scratch.Add(image);
                }
            }

            _scratch.Sort(_byLastDrawn ??= (a, b) => _placed[a].LastFrame.CompareTo(_placed[b].LastFrame));
            foreach (var image in _scratch)
            {
                if (_bytes <= Budget)
                {
                    break;
                }

                LetGo(image);
            }
            _scratch.Clear();
        }
        _frame++;
    }
}
