namespace Iodine.CSUI;

/// <summary>Represents a picture whose pixels keep changing, such as a camera's or a playing video's.</summary>
/// <remarks>
/// Any thread writes its frames. A window that shows it draws the newest one at its next refresh, without laying out or
/// repainting anything, so a frame that is written over before then is never shown. Writing a frame allocates nothing.
/// </remarks>
public sealed class ImageStream
{
    readonly Lock _writing = new();
    byte[] _spare, _newest;
    ImageStreamWatch[] _watches = [];
    long _written, _shown, _lastShown;

    /// <summary>Initializes a new instance of the <see cref="ImageStream"/> class.</summary>
    /// <remarks>It is transparent until its first frame.</remarks>
    /// <param name="width">The width of every frame, in pixels.</param>
    /// <param name="height">The height of every frame, in pixels.</param>
    /// <exception cref="ArgumentOutOfRangeException">A side is not from 1 to <see cref="ImageData.MaxSide"/> pixels.</exception>
    public ImageStream(int width, int height)
    {
        if (width is < 1 or > ImageData.MaxSide || height is < 1 or > ImageData.MaxSide)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Iodine: A stream's sides are from 1 to 8192 pixels.");
        }

        Width = width;
        Height = height;
        _spare = new byte[width * height * 4];
        _newest = new byte[width * height * 4];
    }

    /// <summary>Gets the width of the stream's frames.</summary>
    /// <value>The width in pixels.</value>
    public int Width { get; }

    /// <summary>Gets the height of the stream's frames.</summary>
    /// <value>The height in pixels.</value>
    public int Height { get; }

    /// <summary>Gets how many frames were written.</summary>
    /// <value>The number of calls to <see cref="Write"/> that have finished.</value>
    public long FramesWritten => Interlocked.Read(ref _written);

    /// <summary>Gets how many of the frames written were drawn by a window.</summary>
    /// <value>The number of frames shown. The others were written over first, or came while no window showed the stream.</value>
    public long FramesShown => Interlocked.Read(ref _shown);

    /// <summary>Writes the next frame, and asks the windows that show the stream to draw it.</summary>
    /// <remarks>It is safe to call from any thread. The pixels are copied, so the memory can be used again at once.</remarks>
    /// <param name="pixels">Premultiplied sRGB RGBA, eight bits a channel, rows top to bottom: <see cref="Width"/> × <see cref="Height"/> × 4 bytes.</param>
    /// <exception cref="ArgumentException"><paramref name="pixels"/> isn't exactly one frame.</exception>
    public void Write(ReadOnlySpan<byte> pixels)
    {
        if (pixels.Length != Width * Height * 4)
        {
            throw new ArgumentException("Iodine: Write exactly one frame: width × height × 4 bytes.", nameof(pixels));
        }

        lock (_writing)
        {
            pixels.CopyTo(_spare);
            lock (Reading)
            {
                (_spare, _newest) = (_newest, _spare);
                Interlocked.Increment(ref _written);
            }
        }

        foreach (var watch in Volatile.Read(ref _watches))
        {
            watch.Ask();
        }
    }

    /// <summary>Held while the newest frame is read, so that none takes its place meanwhile.</summary>
    internal Lock Reading { get; } = new();

    /// <summary>The newest frame, for whoever holds <see cref="Reading"/>, which counts as showing it.</summary>
    internal ReadOnlySpan<byte> Show()
    {
        if (_lastShown != _written)
        {
            _lastShown = _written;
            Interlocked.Increment(ref _shown);
        }

        return _newest;
    }

    /// <summary>From now on, each frame asks <paramref name="watch"/> for a draw.</summary>
    internal void Add(ImageStreamWatch watch)
    {
        lock (Reading)
        {
            _watches = [.. _watches, watch];
        }
    }

    internal void Remove(ImageStreamWatch watch)
    {
        lock (Reading)
        {
            _watches = Array.FindAll(_watches, w => w != watch);
        }
    }

    internal int WatchCount => Volatile.Read(ref _watches).Length;
}

/// <summary>
/// How streams ask one window to draw: once, however many frames come, until the window says it is about to look at them.
/// </summary>
internal sealed class ImageStreamWatch(Dispatcher dispatcher, Action wake)
{
    int _asked;

    /// <summary>A frame came, on any thread.</summary>
    public void Ask()
    {
        if (Interlocked.Exchange(ref _asked, 1) == 0)
        {
            dispatcher.Post(wake);
        }
    }

    /// <summary>The window is about to read the newest frames: one that comes from now on asks again.</summary>
    public void Answer() => Interlocked.Exchange(ref _asked, 0);
}
