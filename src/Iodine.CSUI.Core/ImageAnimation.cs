using System.Buffers.Binary;
using System.Diagnostics;

using StbImageSharp;

namespace Iodine.CSUI;

/// <summary>
/// The frames of an animated image (an animated GIF), each a whole picture as it shows, and how long each
/// shows. The <see cref="ImageData"/> that holds it is its first frame, so anything that draws images draws an
/// animated one; a window drawing it plays it (see <see cref="ImagePages.Animate"/>).
/// </summary>
public sealed class ImageAnimation
{
    /// <summary>Frames shorter than this are shown this long, as browsers do: GIFs made for them count on it.</summary>
    public static readonly TimeSpan ShortestDelay = TimeSpan.FromMilliseconds(100);

    readonly ImageData[] _frames;
    readonly long[] _ends;   // ms from the start of a play at which each frame ends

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

    public int FrameCount => _frames.Length;

    /// <summary>The <paramref name="index"/>th frame (the first is the image that holds this animation).</summary>
    public ImageData Frame(int index) => _frames[index];

    /// <summary>How long the <paramref name="index"/>th frame shows.</summary>
    public TimeSpan Delay(int index) => TimeSpan.FromMilliseconds(_ends[index] - (index == 0 ? 0 : _ends[index - 1]));

    /// <summary>How long one play takes.</summary>
    public TimeSpan Duration => TimeSpan.FromMilliseconds(_ends[^1]);

    /// <summary>How many times it plays: 0 for ever. It then stays on its last frame.</summary>
    public int Iterations { get; }

    /// <summary>The frame showing <paramref name="elapsed"/> after it started.</summary>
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
            nextMs = long.MaxValue;   // the last frame of the last play stays
        }

        return lo;
    }

    // ---------------------------------------------------------------- GIF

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
                break;   // trailer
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

                at++;   // LZW minimum code size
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

    /// <summary>Decode every frame of an animated GIF, composed as each shows. Null if it holds one image.</summary>
    internal static ImageData? DecodeGif(ReadOnlySpan<byte> gif)
    {
        if (!ReadGif(gif, out int count, out int iterations) || count < 2)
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
                        // The decoder hands back one buffer, drawn over for each frame: each is copied (premultiplied).
                        frames.Add(ImageData.FromRgba(f.Width, f.Height, f.Data, premultiplied: false));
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
}
