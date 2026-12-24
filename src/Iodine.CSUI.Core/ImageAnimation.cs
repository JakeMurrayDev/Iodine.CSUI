using System.Buffers.Binary;
using System.Diagnostics;

using StbImageSharp;

namespace Iodine.CSUI;

/// <summary>
/// Represents the frames of an animated image, a GIF or a PNG, each a whole picture as it shows, and how long each one
/// shows.
/// </summary>
/// <remarks>
/// The <see cref="ImageData"/> that holds an animation is its first frame, so anything that draws images draws an
/// animated one. A window drawing it plays it (see <see cref="ImagePages.Animate"/>).
/// </remarks>
public sealed class ImageAnimation
{
    /// <summary>Represents how long a frame shows when its delay is 10 ms or less.</summary>
    /// <remarks>Browsers show such frames this long, and images made for them count on it.</remarks>
    public static readonly TimeSpan ShortestDelay = TimeSpan.FromMilliseconds(100);

    /// <summary>The most bytes of pixels an animation's frames may take together, as all of them are kept.</summary>
    /// <remarks>A file of a few kilobytes can ask for any amount: frames that change nothing take no room in it.</remarks>
    internal const long MostBytes = 512L << 20;

    readonly ImageData[] _frames;
    readonly long[] _ends;

    internal ImageAnimation(ImageData[] frames, ReadOnlySpan<int> delaysMs, int iterations)
    {
        _frames = frames;
        _ends = new long[frames.Length];
        long at = 0;
        for (int i = 0; i < frames.Length; i++)
        {
            int ms = delaysMs[i];
            at += ms <= 10 ? (long)ShortestDelay.TotalMilliseconds : ms;
            _ends[i] = at;
        }
        Iterations = iterations;
    }

    /// <summary>Gets how many frames the animation has.</summary>
    /// <value>The number of frames, at least 2.</value>
    public int FrameCount => _frames.Length;

    /// <summary>Gets a frame of the animation.</summary>
    /// <param name="index">The frame's index, from 0 to <see cref="FrameCount"/> − 1.</param>
    /// <returns>The frame, a whole picture as it shows. Frame 0 is the image that holds this animation.</returns>
    public ImageData Frame(int index) => _frames[index];

    /// <summary>Gets how long a frame shows.</summary>
    /// <param name="index">The frame's index, from 0 to <see cref="FrameCount"/> − 1.</param>
    /// <returns>How long the frame shows, with a delay of 10 ms or less taken as <see cref="ShortestDelay"/>.</returns>
    public TimeSpan Delay(int index) => TimeSpan.FromMilliseconds(_ends[index] - (index == 0 ? 0 : _ends[index - 1]));

    /// <summary>Gets how long one play of the animation takes.</summary>
    /// <value>The sum of every frame's <see cref="Delay"/>.</value>
    public TimeSpan Duration => TimeSpan.FromMilliseconds(_ends[^1]);

    /// <summary>Gets how many times the animation plays.</summary>
    /// <value>The number of plays, or 0 to play for ever. Once it has played them all, it stays on its last frame.</value>
    public int Iterations { get; }

    /// <summary>Finds the frame that shows a given time after the animation started.</summary>
    /// <param name="elapsed">The time since the animation started; a negative time counts as 0.</param>
    /// <returns>The index of the frame that shows then.</returns>
    public int FrameAt(TimeSpan elapsed) => FrameAt((long)elapsed.TotalMilliseconds, out _);

    /// <summary>
    /// The frame showing <paramref name="ms"/> after it started, and when (ms after it started) the next one
    /// does: <see cref="long.MaxValue"/> once it has played its iterations.
    /// </summary>
    internal int FrameAt(long ms, out long nextMs)
    {
        long duration = _ends[^1];
        if (ms < 0)
        {
            ms = 0;
        }

        long play = ms / duration;
        if (Iterations > 0 && play >= Iterations)
        {
            nextMs = long.MaxValue;
            return _frames.Length - 1;
        }
        long t = ms - play * duration;
        int lo = 0, hi = _ends.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi) >> 1;
            if (_ends[mid] > t)
            {
                hi = mid;
            }
            else
            {
                lo = mid + 1;
            }
        }
        nextMs = play * duration + _ends[lo];
        if (Iterations > 0 && lo == _ends.Length - 1 && play == Iterations - 1)
        {
            nextMs = long.MaxValue;
        }

        return lo;
    }

    /// <summary>
    /// What a GIF's blocks say without decoding it: how many images it holds, and how many times it plays
    /// (its NETSCAPE2.0 loop count: 0 is for ever, n is n + 1 plays; with none, once, as browsers play it).
    /// False if it is not a GIF or is cut short before its first image.
    /// </summary>
    internal static bool ReadGif(ReadOnlySpan<byte> gif, out int frames, out int iterations)
    {
        frames = 0;
        iterations = 1;
        if (gif.Length < 13 || !gif.StartsWith("GIF8"u8))
        {
            return false;
        }

        int at = 13;
        if ((gif[10] & 0x80) != 0)
        {
            at += 3 << ((gif[10] & 7) + 1);
        }

        while (at < gif.Length)
        {
            byte block = gif[at++];
            if (block == 0x3B)
            {
                break;
            }

            if (block == 0x21)
            {
                if (at + 1 >= gif.Length)
                {
                    break;
                }

                byte label = gif[at++];
                if (label == 0xFF && at + 16 <= gif.Length && gif[at] == 11
                    && (gif.Slice(at + 1, 11).SequenceEqual("NETSCAPE2.0"u8) || gif.Slice(at + 1, 11).SequenceEqual("ANIMEXTS1.0"u8))
                    && gif[at + 12] == 3 && gif[at + 13] == 1)
                {
                    int loops = BinaryPrimitives.ReadUInt16LittleEndian(gif[(at + 14)..]);
                    iterations = loops == 0 ? 0 : loops + 1;
                }
                if (!SkipSubBlocks(gif, ref at))
                {
                    break;
                }
            }
            else if (block == 0x2C)
            {
                if (at + 9 > gif.Length)
                {
                    break;
                }

                byte packed = gif[at + 8];
                at += 9;
                if ((packed & 0x80) != 0)
                {
                    at += 3 << ((packed & 7) + 1);
                }

                at++;
                frames++;
                if (!SkipSubBlocks(gif, ref at))
                {
                    break;
                }
            }
            else
            {
                break;
            }
        }
        return frames > 0;
    }

    static bool SkipSubBlocks(ReadOnlySpan<byte> gif, ref int at)
    {
        while (at < gif.Length)
        {
            int n = gif[at++];
            if (n == 0)
            {
                return true;
            }

            at += n;
        }
        return false;
    }

    /// <summary>
    /// Decode every frame of an animated GIF, composed as each shows. Null if it holds one image, or its frames would take
    /// more than <paramref name="most"/> bytes: its first is then all there is to it.
    /// </summary>
    internal static ImageData? DecodeGif(ReadOnlySpan<byte> gif, long most = MostBytes)
    {
        if (!ReadGif(gif, out int count, out int iterations) || count < 2
            || BytesOf(BinaryPrimitives.ReadUInt16LittleEndian(gif[6..]), BinaryPrimitives.ReadUInt16LittleEndian(gif[8..]), count) > most)
        {
            return null;
        }

        var frames = new List<ImageData>(count);
        var delays = new List<int>(count);
        unsafe
        {
            fixed (byte* p = gif)
            {
                using (var stream = new UnmanagedMemoryStream(p, gif.Length))
                {
                    foreach (var f in ImageResult.AnimatedGifFramesFromStream(stream, ColorComponents.RedGreenBlueAlpha))
                    {
                        if (BytesOf(f.Width, f.Height, frames.Count + 1) > most)
                        {
                            return null;
                        }

                        frames.Add(ImageData.WithoutLevels(f.Width, f.Height, f.Data, premultiplied: false));
                        delays.Add(f.DelayInMs);
                    }
                }
            }
        }
        if (frames.Count < 2)
        {
            return frames.Count == 1 ? frames[0] : null;
        }

        var all = frames.ToArray();
        all[0].Animation = new ImageAnimation(all, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(delays), iterations);
        return all[0];
    }

    static long BytesOf(int width, int height, int frames) => (long)width * height * 4 * frames;

    /// <summary>What an animated PNG says of one of its frames.</summary>
    readonly record struct PngFrame(int X, int Y, int Width, int Height, int DelayMs, byte Dispose, byte Blend)
    {
        public const byte ClearAfter = 1, RestoreAfter = 2, Over = 1;
    }

    /// <summary>
    /// Decode every frame of an animated PNG, composed as each shows, up to one that is cut short or doesn't make sense.
    /// Null if that leaves fewer than two, or they would take more than <paramref name="most"/> bytes: its still image is
    /// then all there is to it.
    /// </summary>
    internal static ImageData? DecodePng(ReadOnlySpan<byte> png, long most = MostBytes)
    {
        if (png.Length < 33 || !png.StartsWith(PngSignature) || !png.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            return null;
        }

        var header = png.Slice(16, 13);
        int width = BinaryPrimitives.ReadInt32BigEndian(header), height = BinaryPrimitives.ReadInt32BigEndian(header[4..]);
        int plays = -1;
        PngFrame? next = null;
        var shared = new List<byte>();
        var data = new List<byte>();
        var frames = new List<ImageData>();
        var delays = new List<int>();
        byte[]? canvas = null;
        var profile = ColorProfile.Of(png);
        for (int at = 33; at + 12 <= png.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png[at..]);
            if (length < 0 || length > png.Length - at - 12)
            {
                break;
            }

            var kind = png.Slice(at + 4, 4);
            var body = png.Slice(at + 8, length);
            if (kind.SequenceEqual("acTL"u8) && length == 8 && canvas == null)
            {
                plays = BinaryPrimitives.ReadInt32BigEndian(body[4..]);
                if (width is < 1 or > ImageData.MaxSide || height is < 1 or > ImageData.MaxSide
                    || BytesOf(width, height, Math.Max(2, BinaryPrimitives.ReadInt32BigEndian(body))) > most)
                {
                    return null;
                }

                canvas = new byte[width * height * 4];
            }
            else if (kind.SequenceEqual("IDAT"u8) || kind.SequenceEqual("fdAT"u8) && length > 4)
            {
                if (canvas == null)
                {
                    return null;
                }

                if (next != null)
                {
                    data.AddRange(kind[0] == (byte)'f' ? body[4..] : body);
                }
            }
            else if (kind.SequenceEqual("fcTL"u8) && length == 26 && canvas != null)
            {
                if (BytesOf(width, height, frames.Count + (next == null ? 1 : 2)) > most)
                {
                    return null;
                }

                if (next is { } ended && !Finish(ended, header))
                {
                    next = null;
                    break;
                }

                int w = BinaryPrimitives.ReadInt32BigEndian(body[4..]), h = BinaryPrimitives.ReadInt32BigEndian(body[8..]);
                int x = BinaryPrimitives.ReadInt32BigEndian(body[12..]), y = BinaryPrimitives.ReadInt32BigEndian(body[16..]);
                int over = BinaryPrimitives.ReadUInt16BigEndian(body[20..]), under = BinaryPrimitives.ReadUInt16BigEndian(body[22..]);
                if (w <= 0 || h <= 0 || x < 0 || y < 0 || w > width - x || h > height - y)
                {
                    next = null;
                    break;
                }

                next = new PngFrame(x, y, w, h, over * 1000 / (under == 0 ? 100 : under), body[24], body[25]);
            }
            else if (next == null && data.Count == 0 && (kind.SequenceEqual("PLTE"u8) || kind.SequenceEqual("tRNS"u8)))
            {
                shared.AddRange(png.Slice(at, length + 12));
            }

            at += length + 12;
        }

        if (next is { } last)
        {
            Finish(last, header);
        }

        if (frames.Count < 2)
        {
            return null;
        }

        var all = frames.ToArray();
        all[0].Animation = new ImageAnimation(all, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(delays), Math.Max(0, plays));
        return all[0];

        bool Finish(in PngFrame frame, ReadOnlySpan<byte> header)
        {
            if (data.Count == 0 || DecodeOne(frame, header) is not { } pixels || pixels.Length < frame.Width * frame.Height * 4)
            {
                return false;
            }

            profile?.ToSrgb(pixels.AsSpan(0, frame.Width * frame.Height * 4));
            byte[]? before = frame.Dispose == PngFrame.RestoreAfter ? [.. canvas!] : null;
            Draw(canvas!, width, pixels, frame);
            frames.Add(ImageData.WithoutLevels(width, height, [.. canvas!], premultiplied: true));
            delays.Add(frame.DelayMs);
            if (before != null)
            {
                canvas = before;
            }
            else if (frame.Dispose == PngFrame.ClearAfter)
            {
                for (int row = 0; row < frame.Height; row++)
                {
                    canvas.AsSpan((((frame.Y + row) * width) + frame.X) * 4, frame.Width * 4).Clear();
                }
            }

            data.Clear();
            return true;
        }

        byte[]? DecodeOne(in PngFrame frame, ReadOnlySpan<byte> header)
        {
            var file = new byte[8 + 25 + shared.Count + 12 + data.Count + 12];
            PngSignature.CopyTo(file);
            var to = file.AsSpan(8);
            BinaryPrimitives.WriteInt32BigEndian(to, 13);
            "IHDR"u8.CopyTo(to[4..]);
            BinaryPrimitives.WriteInt32BigEndian(to[8..], frame.Width);
            BinaryPrimitives.WriteInt32BigEndian(to[12..], frame.Height);
            header[8..].CopyTo(to[16..]);
            to = to[25..];
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(shared).CopyTo(to);
            to = to[shared.Count..];
            BinaryPrimitives.WriteInt32BigEndian(to, data.Count);
            "IDAT"u8.CopyTo(to[4..]);
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(data).CopyTo(to[8..]);
            "IEND"u8.CopyTo(to[(12 + data.Count + 4)..]);
            try { return ImageResult.FromMemory(file, ColorComponents.RedGreenBlueAlpha).Data; }
            catch (InvalidOperationException) { return null; }
        }
    }

    static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Put a frame's pixels, not premultiplied, on a canvas that is: in place of what is there, or over it.</summary>
    static void Draw(byte[] canvas, int width, ReadOnlySpan<byte> pixels, in PngFrame frame)
    {
        for (int row = 0; row < frame.Height; row++)
        {
            var from = pixels.Slice(row * frame.Width * 4, frame.Width * 4);
            var to = canvas.AsSpan((((frame.Y + row) * width) + frame.X) * 4, frame.Width * 4);
            for (int i = 0; i < from.Length; i += 4)
            {
                int a = from[i + 3], under = frame.Blend == PngFrame.Over ? 255 - a : 0;
                to[i] = (byte)(((from[i] * a) + (to[i] * under) + 127) / 255);
                to[i + 1] = (byte)(((from[i + 1] * a) + (to[i + 1] * under) + 127) / 255);
                to[i + 2] = (byte)(((from[i + 2] * a) + (to[i + 2] * under) + 127) / 255);
                to[i + 3] = (byte)(((a * 255) + (to[i + 3] * under) + 127) / 255);
            }
        }
    }
}
