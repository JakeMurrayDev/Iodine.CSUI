using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.Intrinsics;

using StbImageSharp;

namespace Iodine.CSUI;

/// <summary>
/// The colour space an encoded image says its pixels are in, and their conversion to sRGB, the space everything
/// is drawn in. Read from the file itself, since stb_image ignores it: a PNG's <c>iCCP</c>, <c>sRGB</c>,
/// <c>gAMA</c> and <c>cHRM</c> chunks (in that order of precedence), and a JPEG's ICC profile in APP2 segments.
/// <para>ICC profiles of the matrix/TRC kind are used: a curve per channel and three primaries (or one grey
/// curve). That covers Display P3, Adobe RGB, ProPhoto, camera and most working spaces. Profiles described only
/// by lookup tables, and any whose connection space is Lab, draw as sRGB. Colours outside sRGB are clipped to it, unless
/// the image is asked to keep them (<see cref="TryDecodeWide"/>).</para>
/// <para>Conversion goes through linear light: each channel's 256 values through its curve, a 3×3 matrix to linear
/// sRGB (both spaces adapted to D50 white with Bradford's transform, as ICC's connection space is), then sRGB's
/// curve from an 8,192-entry table, within a fifth of a level in the darkest values.</para>
/// </summary>
internal sealed class ColorProfile
{
    readonly float[] _linear;
    readonly float[] _m;

    ColorProfile(float[] linear, float[] m)
    {
        _linear = linear;
        _m = m;
    }

    /// <summary>The linear light each of a channel's 256 values stands for (0 red, 1 green, 2 blue).</summary>
    internal ReadOnlySpan<float> Curve(int channel) => _linear.AsSpan(channel * 256, 256);

    /// <summary>Linear RGB to linear sRGB, row-major.</summary>
    internal ReadOnlySpan<float> Matrix => _m;

    /// <summary>
    /// The conversion an encoded image needs, or null if its pixels are sRGB already: it says so, says nothing,
    /// is in a format that carries no colour space, or has a profile that cannot be used.
    /// </summary>
    public static ColorProfile? Of(ReadOnlySpan<byte> file)
    {
        if (file.Length > 8 && file[..8].SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return FromPng(file);
        }

        if (file.Length > 4 && file[0] == 0xFF && file[1] == 0xD8)
        {
            return FromJpeg(file);
        }

        return null;
    }

    static ColorProfile? FromPng(ReadOnlySpan<byte> f)
    {
        int p = 8;
        bool srgb = false, chrm = false;
        float gamma = 0;
        Span<float> xy = stackalloc float[8];
        while (p + 12 <= f.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(f[p..]);
            if (length < 0 || p + 12 + length > f.Length)
            {
                break;
            }

            var type = f.Slice(p + 4, 4);
            var data = f.Slice(p + 8, length);
            p += 12 + length;
            if (type.SequenceEqual("IDAT"u8))
            {
                break;
            }

            if (type.SequenceEqual("iCCP"u8))
            {
                int nul = data.IndexOf((byte)0);
                if (nul <= 0 || nul + 2 > data.Length || data[nul + 1] != 0)
                {
                    return null;
                }

                return Inflate(data[(nul + 2)..]) is { } icc ? FromIcc(icc) : null;
            }
            if (type.SequenceEqual("sRGB"u8))
            {
                srgb = true;
            }
            else if (type.SequenceEqual("gAMA"u8) && length == 4)
            {
                gamma = BinaryPrimitives.ReadUInt32BigEndian(data) / 100000f;
            }
            else if (type.SequenceEqual("cHRM"u8) && length == 32)
            {
                chrm = true;
                for (int i = 0; i < 8; i++)
                {
                    xy[i] = BinaryPrimitives.ReadUInt32BigEndian(data[(i * 4)..]) / 100000f;
                }
            }
        }
        if (srgb || (gamma <= 0 && !chrm))
        {
            return null;
        }

        return FromGammaAndPrimaries(gamma, chrm ? xy : default);
    }

    static ColorProfile? FromJpeg(ReadOnlySpan<byte> f)
    {
        Span<int> starts = stackalloc int[256], lengths = stackalloc int[256];
        int count = 0, total = 0;
        int p = 2;
        while (p + 4 <= f.Length && f[p] == 0xFF)
        {
            byte marker = f[p + 1];
            if (marker == 0xD8 || marker is >= 0xD0 and <= 0xD7 || marker == 0x01 || marker == 0xFF) { p += marker == 0xFF ? 1 : 2; continue; }
            if (marker is 0xDA or 0xD9)
            {
                break;
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(f[(p + 2)..]);
            if (length < 2 || p + 2 + length > f.Length)
            {
                break;
            }

            var data = f.Slice(p + 4, length - 2);
            if (marker == 0xE2 && data.Length > 14 && data[..12].SequenceEqual("ICC_PROFILE\0"u8))
            {
                int seq = data[12];
                count = Math.Max(count, data[13]);
                if (seq >= 1)
                {
                    starts[seq - 1] = p + 4 + 14;
                    lengths[seq - 1] = data.Length - 14;
                    total += data.Length - 14;
                }
            }
            p += 2 + length;
        }
        if (count == 0)
        {
            return null;
        }

        var icc = new byte[total];
        int at = 0;
        for (int i = 0; i < count; i++)
        {
            if (lengths[i] == 0)
            {
                return null;
            }

            f.Slice(starts[i], lengths[i]).CopyTo(icc.AsSpan(at));
            at += lengths[i];
        }
        return FromIcc(icc);
    }

    static byte[]? Inflate(ReadOnlySpan<byte> zlib)
    {
        try
        {
            using var input = new MemoryStream(zlib.ToArray());
            using var z = new ZLibStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            z.CopyTo(output);
            return output.ToArray();
        }
        catch (InvalidDataException) { return null; }
    }

    static uint Tag(string s) => (uint)s[0] << 24 | (uint)s[1] << 16 | (uint)s[2] << 8 | s[3];

    /// <summary>The conversion for an ICC profile of the matrix/TRC kind, or null (sRGB, or one that cannot be used).</summary>
    internal static ColorProfile? FromIcc(ReadOnlySpan<byte> icc)
    {
        if (icc.Length < 132)
        {
            return null;
        }

        uint space = BinaryPrimitives.ReadUInt32BigEndian(icc[16..]);
        uint pcs = BinaryPrimitives.ReadUInt32BigEndian(icc[20..]);
        if (pcs != Tag("XYZ "))
        {
            return null;
        }

        var linear = new float[3 * 256];
        if (space == Tag("GRAY"))
        {
            if (!Curve(Find(icc, "kTRC"), linear.AsSpan(0, 256)))
            {
                return null;
            }

            linear.AsSpan(0, 256).CopyTo(linear.AsSpan(256));
            linear.AsSpan(0, 256).CopyTo(linear.AsSpan(512));
            return Make(linear, [1, 0, 0, 0, 1, 0, 0, 0, 1]);
        }
        if (space != Tag("RGB "))
        {
            return null;
        }

        Span<float> m = stackalloc float[9];
        if (!Xyz(Find(icc, "rXYZ"), m, 0) || !Xyz(Find(icc, "gXYZ"), m, 1) || !Xyz(Find(icc, "bXYZ"), m, 2))
        {
            return null;
        }

        if (!Curve(Find(icc, "rTRC"), linear.AsSpan(0, 256)) || !Curve(Find(icc, "gTRC"), linear.AsSpan(256, 256))
            || !Curve(Find(icc, "bTRC"), linear.AsSpan(512, 256)))
        {
            return null;
        }
        return Make(linear, Multiply(Invert(SrgbToXyzD50), m));
    }

    /// <summary>A tag's data, or empty.</summary>
    static ReadOnlySpan<byte> Find(ReadOnlySpan<byte> icc, string name)
    {
        uint sig = Tag(name);
        int count = BinaryPrimitives.ReadInt32BigEndian(icc[128..]);
        for (int i = 0; i < count && 132 + i * 12 + 12 <= icc.Length; i++)
        {
            var entry = icc.Slice(132 + i * 12, 12);
            if (BinaryPrimitives.ReadUInt32BigEndian(entry) != sig)
            {
                continue;
            }

            uint offset = BinaryPrimitives.ReadUInt32BigEndian(entry[4..]), size = BinaryPrimitives.ReadUInt32BigEndian(entry[8..]);
            if (offset + (ulong)size > (ulong)icc.Length)
            {
                return default;
            }

            return icc.Slice((int)offset, (int)size);
        }
        return default;
    }

    static float Fixed(ReadOnlySpan<byte> b) => BinaryPrimitives.ReadInt32BigEndian(b) / 65536f;

    /// <summary>An XYZType tag into column <paramref name="column"/> of a row-major 3×3 matrix.</summary>
    static bool Xyz(ReadOnlySpan<byte> tag, Span<float> m, int column)
    {
        if (tag.Length < 20 || BinaryPrimitives.ReadUInt32BigEndian(tag) != Tag("XYZ "))
        {
            return false;
        }

        for (int row = 0; row < 3; row++)
        {
            m[row * 3 + column] = Fixed(tag[(8 + row * 4)..]);
        }

        return true;
    }

    /// <summary>A curveType or parametricCurveType tag, evaluated at each of 256 encoded values.</summary>
    static bool Curve(ReadOnlySpan<byte> tag, Span<float> into)
    {
        if (tag.Length < 12)
        {
            return false;
        }

        uint type = BinaryPrimitives.ReadUInt32BigEndian(tag);
        if (type == Tag("curv"))
        {
            int n = BinaryPrimitives.ReadInt32BigEndian(tag[8..]);
            if (n < 0 || tag.Length < 12 + n * 2)
            {
                return false;
            }

            if (n == 0) { for (int i = 0; i < 256; i++) { into[i] = i / 255f; } return true; }
            if (n == 1)
            {
                float g = BinaryPrimitives.ReadUInt16BigEndian(tag[12..]) / 256f;
                for (int i = 0; i < 256; i++)
                {
                    into[i] = MathF.Pow(i / 255f, g);
                }

                return true;
            }
            for (int i = 0; i < 256; i++)
            {
                float x = i / 255f * (n - 1);
                int k = Math.Min((int)x, n - 2);
                float a = BinaryPrimitives.ReadUInt16BigEndian(tag[(12 + k * 2)..]) / 65535f;
                float b = BinaryPrimitives.ReadUInt16BigEndian(tag[(12 + (k + 1) * 2)..]) / 65535f;
                into[i] = a + (b - a) * (x - k);
            }
            return true;
        }
        if (type == Tag("para"))
        {
            int function = BinaryPrimitives.ReadUInt16BigEndian(tag[8..]);
            int count = function switch { 0 => 1, 1 => 3, 2 => 4, 3 => 5, 4 => 7, _ => 0 };
            if (count == 0 || tag.Length < 12 + count * 4)
            {
                return false;
            }

            Span<float> k = stackalloc float[7];
            for (int i = 0; i < count; i++)
            {
                k[i] = Fixed(tag[(12 + i * 4)..]);
            }

            float g = k[0], a = k[1], b = k[2], c = k[3], d = k[4], e = k[5], f = k[6];
            for (int i = 0; i < 256; i++)
            {
                float x = i / 255f;
                float y = function switch
                {
                    0 => MathF.Pow(x, g),
                    1 => x >= -b / a ? MathF.Pow(a * x + b, g) : 0,
                    2 => x >= -b / a ? MathF.Pow(a * x + b, g) + c : c,
                    3 => x >= d ? MathF.Pow(a * x + b, g) : c * x,
                    _ => x >= d ? MathF.Pow(a * x + b, g) + e : c * x + f,
                };
                into[i] = float.IsFinite(y) ? Math.Clamp(y, 0, 1) : 0;
            }
            return true;
        }
        return false;
    }

    /// <summary>
    /// From a PNG's gAMA (the encoding exponent; none means sRGB's curve) and cHRM (white and primaries as xy; none
    /// means sRGB's). A gamma within 1% of 1/2.2 is taken as sRGB's curve, as encoders write it for sRGB images.
    /// </summary>
    static ColorProfile? FromGammaAndPrimaries(float gamma, ReadOnlySpan<float> xy)
    {
        bool srgbCurve = gamma <= 0 || MathF.Abs(gamma * 2.2f - 1) < 0.01f;
        float[]? m = null;
        if (xy.Length == 8 && xy[1] > 0 && xy[3] > 0 && xy[5] > 0 && xy[7] > 0)
        {
            Span<float> primaries = stackalloc float[9];
            if (RgbToXyz(xy[2], xy[3], xy[4], xy[5], xy[6], xy[7], xy[0], xy[1], primaries))
            {
                var adapted = Multiply(Bradford(xy[0], xy[1]), primaries);
                m = Multiply(Invert(SrgbToXyzD50), adapted);
            }
        }
        var linear = new float[3 * 256];
        for (int i = 0; i < 256; i++)
        {
            linear[i] = srgbCurve ? SrgbToLinear(i / 255f) : MathF.Pow(i / 255f, 1 / gamma);
        }

        linear.AsSpan(0, 256).CopyTo(linear.AsSpan(256));
        linear.AsSpan(0, 256).CopyTo(linear.AsSpan(512));
        return Make(linear, m ?? [1, 0, 0, 0, 1, 0, 0, 0, 1]);
    }

    /// <summary>A conversion, or null if it changes nothing: the curves are sRGB's to within a level and the matrix is identity to 0.2%.</summary>
    static ColorProfile? Make(float[] linear, float[] m)
    {
        bool identity = true;
        for (int i = 0; i < 9 && identity; i++)
        {
            identity = MathF.Abs(m[i] - (i % 4 == 0 ? 1 : 0)) < 0.002f;
        }

        for (int i = 0; i < 768 && identity; i++)
        {
            identity = Encode(linear[i]) == i % 256;
        }

        return identity ? null : new ColorProfile(linear, m);
    }

    static float SrgbToLinear(float v) => v <= 0.04045f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f);
    static float LinearToSrgb(float v) => v <= 0.0031308f ? v * 12.92f : 1.055f * MathF.Pow(v, 1 / 2.4f) - 0.055f;

    const int EncodeSteps = 8191;
    static readonly byte[] s_encode = MakeEncode();

    static byte[] MakeEncode()
    {
        var t = new byte[EncodeSteps + 1];
        for (int i = 0; i <= EncodeSteps; i++)
        {
            t[i] = (byte)(LinearToSrgb(i / (float)EncodeSteps) * 255 + 0.5f);
        }

        return t;
    }

    static byte Encode(float linear) => s_encode[(int)(Math.Clamp(linear, 0, 1) * EncodeSteps + 0.5f)];

    /// <summary>sRGB's primaries (D65) adapted to D50, as XYZ columns.</summary>
    static readonly float[] SrgbToXyzD50 = MakeSrgbD50();

    static float[] MakeSrgbD50()
    {
        Span<float> m = stackalloc float[9];
        RgbToXyz(0.64f, 0.33f, 0.30f, 0.60f, 0.15f, 0.06f, 0.3127f, 0.3290f, m);
        return Multiply(Bradford(0.3127f, 0.3290f), m);
    }

    /// <summary>The RGB to XYZ matrix of primaries and a white point given as xy (white at Y = 1).</summary>
    static bool RgbToXyz(float rx, float ry, float gx, float gy, float bx, float by, float wx, float wy, Span<float> into)
    {
        float[] p =
        [
            rx / ry, gx / gy, bx / by,
            1, 1, 1,
            (1 - rx - ry) / ry, (1 - gx - gy) / gy, (1 - bx - by) / by,
        ];
        if (Invert(p) is not { } inverse)
        {
            return false;
        }

        float wX = wx / wy, wZ = (1 - wx - wy) / wy;
        for (int col = 0; col < 3; col++)
        {
            float s = inverse[col * 3] * wX + inverse[col * 3 + 1] + inverse[col * 3 + 2] * wZ;
            for (int row = 0; row < 3; row++)
            {
                into[row * 3 + col] = p[row * 3 + col] * s;
            }
        }
        return true;
    }

    /// <summary>Bradford's chromatic adaptation from a white point (xy) to D50.</summary>
    static float[] Bradford(float wx, float wy)
    {
        float[] b = [0.8951f, 0.2664f, -0.1614f, -0.7502f, 1.7135f, 0.0367f, 0.0389f, -0.0685f, 1.0296f];
        float[] from = Apply(b, wx / wy, 1, (1 - wx - wy) / wy), to = Apply(b, 0.9642f, 1, 0.8249f);
        float[] scale = [to[0] / from[0], 0, 0, 0, to[1] / from[1], 0, 0, 0, to[2] / from[2]];
        return Multiply(Invert(b)!, Multiply(scale, b));
    }

    static float[] Apply(ReadOnlySpan<float> m, float x, float y, float z) =>
        [m[0] * x + m[1] * y + m[2] * z, m[3] * x + m[4] * y + m[5] * z, m[6] * x + m[7] * y + m[8] * z];

    static float[] Multiply(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var r = new float[9];
        for (int i = 0; i < 3; i++)
        {
            for (int j = 0; j < 3; j++)
            {
                r[i * 3 + j] = a[i * 3] * b[j] + a[i * 3 + 1] * b[3 + j] + a[i * 3 + 2] * b[6 + j];
            }
        }

        return r;
    }

    static float[]? Invert(ReadOnlySpan<float> m)
    {
        double a = m[0], b = m[1], c = m[2], d = m[3], e = m[4], f = m[5], g = m[6], h = m[7], i = m[8];
        double det = a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
        if (Math.Abs(det) < 1e-12)
        {
            return null;
        }

        double k = 1 / det;
        return
        [
            (float)((e * i - f * h) * k), (float)((c * h - b * i) * k), (float)((b * f - c * e) * k),
            (float)((f * g - d * i) * k), (float)((a * i - c * g) * k), (float)((c * d - a * f) * k),
            (float)((d * h - e * g) * k), (float)((b * g - a * h) * k), (float)((a * e - b * d) * k),
        ];
    }

    /// <summary>Convert straight-alpha RGBA pixels to sRGB in place (alpha is left as it is).</summary>
    public void ToSrgb(Span<byte> rgba)
    {
        if (Vector128.IsHardwareAccelerated && UseVectors)
        {
            ToSrgbVector(rgba);
        }
        else
        {
            ToSrgbScalar(rgba);
        }
    }

    /// <summary>
    /// Decodes the image this is the profile of, keeping the colors sRGB doesn't have, or returns <see langword="null"/> if
    /// it has none of them.
    /// </summary>
    public ImageData? TryDecodeWide(ReadOnlySpan<byte> file)
    {
        ImageResult r;
        unsafe
        {
            fixed (byte* p = file)
            {
                using var stream = new UnmanagedMemoryStream(p, file.Length);
                r = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
            }
        }

        var (rgba, width) = (r.Data, r.Width);
        return ImageData.FromWide(width, r.Height, (y, rows) => ToExtended(rgba.AsSpan(y * width * 4), rows));
    }

    /// <summary>Convert straight-alpha RGBA pixels to premultiplied extended sRGB.</summary>
    internal void ToExtended(ReadOnlySpan<byte> rgba, Span<Vector4> to)
    {
        var lin = _linear;
        var x = new Vector4(_m[0], _m[3], _m[6], 0);
        var y = new Vector4(_m[1], _m[4], _m[7], 0);
        var z = new Vector4(_m[2], _m[5], _m[8], 0);
        var half = new Vector4(0.5f);
        var last = new Vector4(ExtendSteps - 1);
        var enc = s_extend;
        for (int i = 0; i < to.Length; i++)
        {
            var light = x * lin[rgba[i * 4]] + y * lin[256 + rgba[i * 4 + 1]] + z * lin[512 + rgba[i * 4 + 2]];
            var at = Vector4.Min(Vector4.Abs(light) * (ExtendSteps / ExtendTo) + half, last);
            float a = rgba[i * 4 + 3] / 255f;
            to[i] = new Vector4(MathF.CopySign(enc[(int)at.X], light.X) * a, MathF.CopySign(enc[(int)at.Y], light.Y) * a, MathF.CopySign(enc[(int)at.Z], light.Z) * a, a);
        }
    }

    /// <summary>The most light a channel has in sRGB for a color of any space with real primaries no brighter than white: ProPhoto's red has 2.04.</summary>
    const float ExtendTo = 2.1f;
    const int ExtendSteps = 1 << 15;
    static readonly float[] s_extend = MakeExtend();

    static float[] MakeExtend()
    {
        var t = new float[ExtendSteps];
        for (int i = 0; i < t.Length; i++)
        {
            t[i] = LinearToSrgb(i * ExtendTo / ExtendSteps);
        }

        return t;
    }

    /// <summary>Off in tests and the bench, to compare the two.</summary>
    internal static bool UseVectors = true;

    internal void ToSrgbScalar(Span<byte> rgba)
    {
        var lin = _linear;
        var m = _m;
        float m00 = m[0], m01 = m[1], m02 = m[2], m10 = m[3], m11 = m[4], m12 = m[5], m20 = m[6], m21 = m[7], m22 = m[8];
        var enc = s_encode;
        for (int i = 0; i + 3 < rgba.Length; i += 4)
        {
            float r = lin[rgba[i]], g = lin[256 + rgba[i + 1]], b = lin[512 + rgba[i + 2]];
            rgba[i] = enc[(int)(Math.Clamp(m00 * r + m01 * g + m02 * b, 0, 1) * EncodeSteps + 0.5f)];
            rgba[i + 1] = enc[(int)(Math.Clamp(m10 * r + m11 * g + m12 * b, 0, 1) * EncodeSteps + 0.5f)];
            rgba[i + 2] = enc[(int)(Math.Clamp(m20 * r + m21 * g + m22 * b, 0, 1) * EncodeSteps + 0.5f)];
        }
    }

    /// <summary>
    /// Four pixels at a time: their linear values gathered into vectors, the matrix and clamp done on all four
    /// at once, and the table indices taken out of one vector.
    /// </summary>
    internal void ToSrgbVector(Span<byte> rgba)
    {
        var lin = _linear;
        var m = _m;
        var m00 = Vector128.Create(m[0]); var m01 = Vector128.Create(m[1]); var m02 = Vector128.Create(m[2]);
        var m10 = Vector128.Create(m[3]); var m11 = Vector128.Create(m[4]); var m12 = Vector128.Create(m[5]);
        var m20 = Vector128.Create(m[6]); var m21 = Vector128.Create(m[7]); var m22 = Vector128.Create(m[8]);
        var steps = Vector128.Create((float)EncodeSteps);
        var half = Vector128.Create(0.5f);
        var zero = Vector128<float>.Zero;
        var one = Vector128<float>.One;
        var enc = s_encode;
        int n = rgba.Length / 4, i = 0;
        for (; i + 4 <= n; i += 4)
        {
            int o = i * 4;
            var r = Vector128.Create(lin[rgba[o]], lin[rgba[o + 4]], lin[rgba[o + 8]], lin[rgba[o + 12]]);
            var g = Vector128.Create(lin[256 + rgba[o + 1]], lin[256 + rgba[o + 5]], lin[256 + rgba[o + 9]], lin[256 + rgba[o + 13]]);
            var b = Vector128.Create(lin[512 + rgba[o + 2]], lin[512 + rgba[o + 6]], lin[512 + rgba[o + 10]], lin[512 + rgba[o + 14]]);
            var R = Vector128.ConvertToInt32(Vector128.Min(Vector128.Max(m00 * r + m01 * g + m02 * b, zero), one) * steps + half);
            var G = Vector128.ConvertToInt32(Vector128.Min(Vector128.Max(m10 * r + m11 * g + m12 * b, zero), one) * steps + half);
            var B = Vector128.ConvertToInt32(Vector128.Min(Vector128.Max(m20 * r + m21 * g + m22 * b, zero), one) * steps + half);
            for (int k = 0; k < 4; k++)
            {
                rgba[o + k * 4] = enc[R.GetElement(k)];
                rgba[o + k * 4 + 1] = enc[G.GetElement(k)];
                rgba[o + k * 4 + 2] = enc[B.GetElement(k)];
            }
        }
        if (i < n)
        {
            ToSrgbScalar(rgba[(i * 4)..]);
        }
    }
}
