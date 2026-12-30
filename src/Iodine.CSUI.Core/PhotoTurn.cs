using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// Which way up a photo is. A camera writes its pixels as its sensor lies and says in the file how it was held: a phone held
/// upright writes every photo on its side. The note is Exif's, in a JPEG's first segments or a PNG's <c>eXIf</c> chunk.
/// Apple's decoders turn a photo themselves; this is for the files the framework reads.
/// </summary>
internal static class PhotoTurn
{
    const int Upright = 1;

    /// <summary>
    /// How a file says its pixels lie, as Exif has it: 1 for upright, and up to 8 for each way to turn and mirror them. It is
    /// 1 too if the file says nothing or something else.
    /// </summary>
    public static int Of(ReadOnlySpan<byte> file)
    {
        if (file.Length > 8 && file[..8].SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return OfPng(file);
        }

        return file.Length > 4 && file[0] == 0xFF && file[1] == 0xD8 ? OfJpeg(file) : Upright;
    }

    static int OfPng(ReadOnlySpan<byte> f)
    {
        for (int p = 8; p + 12 <= f.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(f[p..]);
            if (length < 0 || length > f.Length - p - 12)
            {
                break;
            }

            if (f.Slice(p + 4, 4).SequenceEqual("eXIf"u8))
            {
                return OfExif(f.Slice(p + 8, length));
            }

            p += 12 + length;
        }

        return Upright;
    }

    static int OfJpeg(ReadOnlySpan<byte> f)
    {
        for (int p = 2; p + 4 <= f.Length && f[p] == 0xFF;)
        {
            byte marker = f[p + 1];
            if (marker == 0xFF)
            {
                p++;
                continue;
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(f[(p + 2)..]);
            if (marker is 0xDA or 0xD9 || length < 2 || p + 2 + length > f.Length)
            {
                break;
            }

            var data = f.Slice(p + 4, length - 2);
            if (marker == 0xE1 && data.StartsWith("Exif\0\0"u8))
            {
                return OfExif(data[6..]);
            }

            p += 2 + length;
        }

        return Upright;
    }

    /// <summary>The orientation in Exif's first directory, which is TIFF's: the byte order, where the directory is, and its entries of 12 bytes.</summary>
    static int OfExif(ReadOnlySpan<byte> tiff)
    {
        const ushort orientation = 0x0112, shorts = 3;
        bool big = tiff.StartsWith("MM\0*"u8);
        if (tiff.Length < 8 || (!big && !tiff.StartsWith("II*\0"u8)))
        {
            return Upright;
        }

        uint at = big ? BinaryPrimitives.ReadUInt32BigEndian(tiff[4..]) : BinaryPrimitives.ReadUInt32LittleEndian(tiff[4..]);
        if (at > tiff.Length - 2)
        {
            return Upright;
        }

        var entries = tiff[((int)at + 2)..];
        for (int left = Short(tiff[(int)at..]); left > 0 && entries.Length >= 12; left--, entries = entries[12..])
        {
            if (Short(entries) == orientation)
            {
                return Short(entries[2..]) == shorts && Short(entries[8..]) is >= 1 and <= 8 and var turn ? turn : Upright;
            }
        }

        return Upright;

        ushort Short(ReadOnlySpan<byte> from) => big ? BinaryPrimitives.ReadUInt16BigEndian(from) : BinaryPrimitives.ReadUInt16LittleEndian(from);
    }

    /// <summary>
    /// Pixels of 4 bytes turned upright, and the size they then have: the same array if they are already, and a new one if
    /// not.
    /// </summary>
    public static byte[] Apply(int turn, byte[] pixels, ref int width, ref int height)
    {
        if (turn == Upright)
        {
            return pixels;
        }

        var turned = new byte[pixels.Length];
        var from = MemoryMarshal.Cast<byte, uint>(pixels);
        var to = MemoryMarshal.Cast<byte, uint>(turned.AsSpan());
        int last = width - 1, lowest = (height - 1) * width;
        var (start, across, down) = turn switch
        {
            2 => (last, -1, width),
            3 => (lowest + last, -1, -width),
            4 => (lowest, 1, -width),
            5 => (0, width, 1),
            6 => (lowest, -width, 1),
            7 => (lowest + last, -width, -1),
            _ => (last, width, -1),
        };
        if (turn >= 5)
        {
            (width, height) = (height, width);
        }

        const int tile = 32;
        for (int top = 0; top < height; top += tile)
        {
            for (int left = 0; left < width; left += tile)
            {
                for (int y = top; y < Math.Min(top + tile, height); y++)
                {
                    for (int x = left; x < Math.Min(left + tile, width); x++)
                    {
                        to[y * width + x] = from[start + x * across + y * down];
                    }
                }
            }
        }

        return turned;
    }
}
