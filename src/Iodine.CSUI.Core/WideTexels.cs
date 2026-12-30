using System.Numerics;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Specifies how an image's texels are kept, in memory and on the GPU.</summary>
internal enum Texels : byte
{
    /// <summary>Specifies premultiplied sRGB, 8 bits a channel.</summary>
    Srgb8,

    /// <summary>
    /// Specifies extended sRGB from <see cref="WideTexels.Least"/> to <see cref="WideTexels.Most"/>, 10 bits a channel, in
    /// the 4 bytes of <see cref="Srgb8"/>. It is opaque: 2 bits are left for alpha.
    /// </summary>
    Wide10,

    /// <summary>Specifies premultiplied extended sRGB, a <see cref="Half"/> a channel, in 8 bytes.</summary>
    Float16,
}

/// <summary>Packs and unpacks the texels of images with colors sRGB doesn't have.</summary>
internal static class WideTexels
{
    /// <summary>
    /// The range 10 bits hold: from below any color of Display P3 to <see cref="WideColor.Brightest"/>, 8.35 times white's
    /// light, which is as bright as Apple's gain maps make a photo. A step is 0.0032, less than 8 bits' 0.0039.
    /// </summary>
    public const float Least = -0.75f, Most = WideColor.Brightest;

    const float Range = Most - Least;

    public static int Bytes(this Texels texels) => texels == Texels.Float16 ? 8 : 4;

    /// <summary>What a sprite's color holds for an image kept so: the light of its brightest pixel, and what a texel is multiplied by and lessened by.</summary>
    public static Rgba SpriteColor(this Texels texels, float brightest, float opacity) => texels switch
    {
        Texels.Wide10 => new(brightest, Range, -Least, opacity),
        Texels.Float16 => new(brightest, 1, 0, opacity),
        _ => new(1, 1, 1, opacity),
    };

    /// <summary>One premultiplied color, encoded, put into <paramref name="to"/>.</summary>
    public static void Write(Texels texels, Vector4 c, Span<byte> to)
    {
        if (texels == Texels.Float16)
        {
            var h = MemoryMarshal.Cast<byte, Half>(to);
            (h[0], h[1], h[2], h[3]) = ((Half)c.X, (Half)c.Y, (Half)c.Z, (Half)c.W);
            return;
        }

        if (texels == Texels.Wide10)
        {
            var u = Vector4.Clamp((c - new Vector4(Least)) * (1023 / Range), Vector4.Zero, new Vector4(1023)) + new Vector4(0.5f);
            MemoryMarshal.Write(to, (uint)u.X | (uint)u.Y << 10 | (uint)u.Z << 20 | 3u << 30);
            return;
        }

        var b = Vector4.Clamp(c, Vector4.Zero, Vector4.One) * 255 + new Vector4(0.5f);
        (to[0], to[1], to[2], to[3]) = ((byte)b.X, (byte)b.Y, (byte)b.Z, (byte)b.W);
    }

    /// <summary>The premultiplied color, encoded, that <see cref="Write"/> put there.</summary>
    public static Vector4 Read(Texels texels, ReadOnlySpan<byte> from)
    {
        if (texels == Texels.Float16)
        {
            var h = MemoryMarshal.Cast<byte, Half>(from);
            return new((float)h[0], (float)h[1], (float)h[2], (float)h[3]);
        }

        if (texels == Texels.Wide10)
        {
            uint u = MemoryMarshal.Read<uint>(from);
            return new Vector4(new Vector3(u & 1023, u >> 10 & 1023, u >> 20 & 1023) * (Range / 1023) + new Vector3(Least), 1);
        }

        return new Vector4(from[0], from[1], from[2], from[3]) * (1 / 255f);
    }

    /// <summary>An encoded color brighter than the texels hold, dimmed until they do.</summary>
    public static Vector3 Dim(Vector3 c)
    {
        float max = MathF.Max(c.X, MathF.Max(c.Y, c.Z));
        return float.IsFinite(max) ? Encoded(Light(c) * (WideColor.ToLinear(Most) / WideColor.ToLinear(max))) : new Vector3(Most);
    }

    /// <summary>
    /// An encoded color of an image whose brightest pixel has the light <paramref name="peak"/>, on a screen with nothing
    /// brighter than white and sRGB's colors: what <c>rolled</c> does in the shader.
    /// </summary>
    public static Vector3 Rolled(Vector3 c, float peak)
    {
        const float knee = 0.5f;
        var light = Light(c);
        float m = MathF.Max(light.X, MathF.Max(light.Y, light.Z));
        if (m <= knee)
        {
            return c;
        }

        float by = 1 / (1 - knee) - 1 / (peak - knee);
        return Encoded(light * ((knee + (m - knee) / (1 + by * (m - knee))) / m));
    }

    static Vector3 Light(Vector3 c) => new(WideColor.ToLinear(c.X), WideColor.ToLinear(c.Y), WideColor.ToLinear(c.Z));

    static Vector3 Encoded(Vector3 c) => new(WideColor.FromLinear(c.X), WideColor.FromLinear(c.Y), WideColor.FromLinear(c.Z));

    /// <summary>
    /// Scales pixels down by averaging what each one covers, as <see cref="ImageData.Downsample"/> does for 8 bits.
    /// </summary>
    public static void Downsample(Texels texels, ReadOnlySpan<byte> src, int sw, int sh, Span<byte> dst, int dw, int dh)
    {
        int size = texels.Bytes();
        float fx = sw / (float)dw, fy = sh / (float)dh;
        for (int y = 0; y < dh; y++)
        {
            float y0 = y * fy, y1 = y0 + fy;
            for (int x = 0; x < dw; x++)
            {
                float x0 = x * fx, x1 = x0 + fx, total = 0;
                var sum = Vector4.Zero;
                for (int sy = (int)y0; sy < Math.Min(sh, (int)MathF.Ceiling(y1)); sy++)
                {
                    float wy = MathF.Min(sy + 1, y1) - MathF.Max(sy, y0);
                    for (int sx = (int)x0; sx < Math.Min(sw, (int)MathF.Ceiling(x1)); sx++)
                    {
                        float w = wy * (MathF.Min(sx + 1, x1) - MathF.Max(sx, x0));
                        sum += Read(texels, src[((sy * sw + sx) * size)..]) * w;
                        total += w;
                    }
                }

                Write(texels, total > 0 ? sum / total : sum, dst[((y * dw + x) * size)..]);
            }
        }
    }
}
