using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Iodine.CSUI.Flotilla;

/// <summary>A picture to draw simple shapes on, with smooth edges. Its colors aren't multiplied by their alpha, as a PNG's aren't.</summary>
sealed class Sheet(int width, int height)
{
    public int Width => width;

    public int Height => height;

    public byte[] Pixels { get; } = new byte[width * height * 4];

    /// <summary>Colors every pixel by how far it is outside a shape, in pixels: negative inside.</summary>
    public void Fill(Func<float, float, float> outside, Rgba color) => Fill(outside, (_, _) => color);

    public void Fill(Func<float, float, float> outside, Func<float, float, Rgba> color)
    {
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float cover = Math.Clamp(0.5f - outside(x + 0.5f, y + 0.5f), 0, 1);
                if (cover > 0)
                {
                    var c = color(x + 0.5f, y + 0.5f);
                    Put(((y * width) + x) * 4, c, cover * c.A);
                }
            }
        }
    }

    void Put(int at, Rgba c, float a)
    {
        float under = Pixels[at + 3] / 255f, all = a + (under * (1 - a));
        for (int i = 0; i < 3; i++)
        {
            float over = i == 0 ? c.R : i == 1 ? c.G : c.B;
            Pixels[at + i] = (byte)(((over * a) + (Pixels[at + i] / 255f * under * (1 - a))) / all * 255 + 0.5f);
        }

        Pixels[at + 3] = (byte)((all * 255) + 0.5f);
    }

    public static Func<float, float, float> Disc(float x, float y, float radius) => (px, py) => MathF.Sqrt(((px - x) * (px - x)) + ((py - y) * (py - y))) - radius;

    public static Func<float, float, float> Oval(float x, float y, float across, float down) => (px, py) =>
        (MathF.Sqrt(((px - x) * (px - x) / (across * across)) + ((py - y) * (py - y) / (down * down))) - 1) * MathF.Min(across, down);

    public static Func<float, float, float> Box(float x, float y, float w, float h, float round = 0) => (px, py) =>
    {
        float dx = MathF.Abs(px - x - (w / 2)) - (w / 2) + round, dy = MathF.Abs(py - y - (h / 2)) - (h / 2) + round;
        return MathF.Min(MathF.Max(dx, dy), 0) + MathF.Sqrt((MathF.Max(dx, 0) * MathF.Max(dx, 0)) + (MathF.Max(dy, 0) * MathF.Max(dy, 0))) - round;
    };

    /// <summary>A shape with straight sides, its corners in clockwise order.</summary>
    public static Func<float, float, float> Shape(params Point[] corners) => (px, py) =>
    {
        float most = float.MinValue;
        for (int i = 0; i < corners.Length; i++)
        {
            var (a, b) = (corners[i], corners[(i + 1) % corners.Length]);
            float dx = b.X - a.X, dy = b.Y - a.Y;
            most = MathF.Max(most, (((px - a.X) * dy) - ((py - a.Y) * dx)) / MathF.Sqrt((dx * dx) + (dy * dy)));
        }

        return most;
    };
}

/// <summary>Writes pictures as the files a server sends: PNG, animated PNG and GIF.</summary>
static class Pictures
{
    public static byte[] Png(Sheet sheet) => Png([sheet], 0);

    /// <summary>Frames of one size that play for ever, each shown for as long; a single one stands still.</summary>
    public static byte[] Png(ReadOnlySpan<Sheet> frames, int delayMs)
    {
        using var file = new MemoryStream();
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        int width = frames[0].Width, height = frames[0].Height, sequence = 0;
        Chunk(file, "IHDR", [.. Int(width), .. Int(height), 8, 6, 0, 0, 0]);
        if (frames.Length > 1)
        {
            Chunk(file, "acTL", [.. Int(frames.Length), .. Int(0)]);
        }

        for (int i = 0; i < frames.Length; i++)
        {
            if (frames.Length > 1)
            {
                Chunk(file, "fcTL", [.. Int(sequence++), .. Int(width), .. Int(height), .. Int(0), .. Int(0), (byte)(delayMs >> 8), (byte)delayMs, 1000 >> 8, 1000 & 255, 0, 0]);
            }

            byte[] rows = Rows(frames[i]);
            Chunk(file, i == 0 ? "IDAT" : "fdAT", i == 0 ? rows : [.. Int(sequence++), .. rows]);
        }

        Chunk(file, "IEND", []);
        return file.ToArray();
    }

    static byte[] Rows(Sheet sheet)
    {
        using var packed = new MemoryStream();
        using (var deflate = new ZLibStream(packed, CompressionLevel.Fastest, leaveOpen: true))
        {
            for (int y = 0; y < sheet.Height; y++)
            {
                deflate.WriteByte(0);
                deflate.Write(sheet.Pixels, y * sheet.Width * 4, sheet.Width * 4);
            }
        }

        return packed.ToArray();
    }

    static byte[] Int(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        return bytes;
    }

    static void Chunk(Stream to, string kind, byte[] body)
    {
        byte[] name = Encoding.ASCII.GetBytes(kind);
        to.Write(Int(body.Length));
        to.Write(name);
        to.Write(body);
        to.Write(Int((int)Crc(body, Crc(name, uint.MaxValue)) ^ -1));
    }

    static uint Crc(ReadOnlySpan<byte> bytes, uint crc)
    {
        foreach (byte b in bytes)
        {
            crc = s_crc[(crc ^ b) & 255] ^ (crc >> 8);
        }

        return crc;
    }

    static readonly uint[] s_crc = [.. Enumerable.Range(0, 256).Select(static n =>
    {
        uint c = (uint)n;
        for (int k = 0; k < 8; k++)
        {
            c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        }

        return c;
    })];

    /// <summary>A GIF that plays for ever, in the 216 colors that are evenly apart.</summary>
    /// <remarks>Its codes are never longer than nine bits, which makes a large file and a small encoder.</remarks>
    public static byte[] Gif(ReadOnlySpan<Sheet> frames, int delayMs)
    {
        using var file = new MemoryStream();
        int width = frames[0].Width, height = frames[0].Height;
        file.Write("GIF89a"u8);
        file.Write([(byte)width, (byte)(width >> 8), (byte)height, (byte)(height >> 8), 0xF7, 0, 0]);
        for (int i = 0; i < 256; i++)
        {
            file.Write(i < 216 ? [(byte)(i / 36 * 51), (byte)(i / 6 % 6 * 51), (byte)(i % 6 * 51)] : [0, 0, 0]);
        }

        file.Write([0x21, 0xFF, 11, .. "NETSCAPE2.0"u8, 3, 1, 0, 0, 0]);
        foreach (var frame in frames)
        {
            int delay = delayMs / 10;
            file.Write([0x21, 0xF9, 4, 1 << 2, (byte)delay, (byte)(delay >> 8), 0, 0]);
            file.Write([0x2C, 0, 0, 0, 0, (byte)width, (byte)(width >> 8), (byte)height, (byte)(height >> 8), 0, 8]);
            var codes = new List<byte>(width * height * 5 / 4);
            int held = 0, bits = 0;
            for (int i = 0; i < width * height; i++)
            {
                if (i % 200 == 0)
                {
                    Code(256);
                }

                var p = frame.Pixels.AsSpan(i * 4, 3);
                Code(((p[0] + 25) / 51 * 36) + ((p[1] + 25) / 51 * 6) + ((p[2] + 25) / 51));
            }

            Code(257);
            codes.Add((byte)held);
            for (int i = 0; i < codes.Count; i += 255)
            {
                int length = Math.Min(255, codes.Count - i);
                file.WriteByte((byte)length);
                file.Write(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(codes).Slice(i, length));
            }

            file.WriteByte(0);

            void Code(int code)
            {
                held |= code << bits;
                for (bits += 9; bits >= 8; bits -= 8)
                {
                    codes.Add((byte)held);
                    held >>= 8;
                }
            }
        }

        file.WriteByte(0x3B);
        return file.ToArray();
    }
}
