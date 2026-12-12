using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

using Iodine.CSUI;

using Xunit;

namespace Iodine.CSUI.Tests;

/// <summary>Images in other colour spaces than sRGB are converted when decoded.</summary>
public class ColorTests
{
    // Display P3's primaries in the profile connection space (D50), as Apple's profile gives them.
    static readonly (float, float, float) P3Red = (0.515121f, 0.241196f, -0.001053f), P3Green = (0.291977f, 0.692245f, 0.041885f), P3Blue = (0.157104f, 0.066574f, 0.784073f);
    static readonly (float, float, float) SrgbRed = (0.436066f, 0.222488f, 0.013916f), SrgbGreen = (0.385147f, 0.716873f, 0.097076f), SrgbBlue = (0.143066f, 0.060608f, 0.714096f);

    static byte[] DisplayP3 => RgbProfile(P3Red, P3Green, P3Blue, SrgbCurve());

    [Fact]
    public void A_png_in_display_p3_is_converted_to_srgb()
    {
        byte[] px = [200, 150, 100, 255, 128, 128, 128, 255, 255, 0, 0, 255, 0, 255, 0, 255];
        var image = ImageData.Decode(Png(4, 1, 6, px, ("iCCP", Iccp(DisplayP3))));
        var p = image.Pixels.Span;
        Near(P3ToSrgb(200, 150, 100), (p[0], p[1], p[2]));
        Near((128, 128, 128), (p[4], p[5], p[6]), 1);            // the same white and curve: grey stays grey
        Near((255, 0, 0), (p[8], p[9], p[10]), 1);                // P3's red is past sRGB's: clipped to it
        Near(P3ToSrgb(0, 255, 0), (p[12], p[13], p[14]));
        (p[13] == 255 && p[12] == 0).Should().BeTrue();                  // P3's green, clipped too
        // Not converted, the same file draws P3's values as sRGB.
        var plain = ImageData.Decode(Png(4, 1, 6, px)).Pixels.Span;
        ((plain[0], plain[1], plain[2])).Should().Be((200, 150, 100));
    }

    [Fact]
    public void A_jpeg_profile_is_put_together_from_its_chunks_in_order()
    {
        var icc = DisplayP3;
        int half = icc.Length / 2;
        // A JPEG's headers: JFIF, the profile's second chunk before its first, then the scan.
        var jpeg = new List<byte> { 0xFF, 0xD8 };
        Segment(jpeg, 0xE0, [.. "JFIF\0"u8, 1, 1, 0, 0, 1, 0, 1, 0, 0]);
        Segment(jpeg, 0xE2, [.. "ICC_PROFILE\0"u8, 2, 2, .. icc[half..]]);
        Segment(jpeg, 0xE2, [.. "ICC_PROFILE\0"u8, 1, 2, .. icc[..half]]);
        jpeg.AddRange([0xFF, 0xDA, 0, 2, 0xFF, 0xD9]);
        var fromJpeg = ColorProfile.Of(jpeg.ToArray());
        var direct = ColorProfile.FromIcc(icc);
        fromJpeg.Should().NotBeNull();
        fromJpeg.Matrix.ToArray().Should().Equal(direct!.Matrix.ToArray());
        fromJpeg.Curve(1).ToArray().Should().Equal(direct.Curve(1).ToArray());

        // A chunk missing: the profile is not used.
        var cut = new List<byte> { 0xFF, 0xD8 };
        Segment(cut, 0xE2, [.. "ICC_PROFILE\0"u8, 2, 2, .. icc[half..]]);
        cut.AddRange([0xFF, 0xDA, 0, 2]);
        ColorProfile.Of(cut.ToArray()).Should().BeNull();
    }

    [Fact]
    public void A_png_gamma_and_primaries_are_honoured_and_srgb_wins_over_them()
    {
        byte[] px = [128, 128, 128, 255, 200, 150, 100, 255];
        // Linear values (gamma 1): 128 is half the light, sRGB's 188.
        var linear = ImageData.Decode(Png(2, 1, 6, px, ("gAMA", U32(100000)))).Pixels.Span;
        Near((188, 188, 188), (linear[0], linear[1], linear[2]), 1);
        // sRGB said, or 1/2.2 alone (what encoders write for sRGB): left alone.
        ColorProfile.Of(Png(2, 1, 6, px, ("gAMA", U32(100000)), ("sRGB", [0]))).Should().BeNull();
        ColorProfile.Of(Png(2, 1, 6, px, ("gAMA", U32(45455)))).Should().BeNull();
        // P3's primaries and white given as xy, with sRGB's curve: as the P3 profile converts.
        var chrm = Png(2, 1, 6, px, ("gAMA", U32(45455)), ("cHRM", [.. U32(31270), .. U32(32900), .. U32(68000), .. U32(32000), .. U32(26500), .. U32(69000), .. U32(15000), .. U32(6000)]));
        var p = ImageData.Decode(chrm).Pixels.Span;
        Near(P3ToSrgb(200, 150, 100), (p[4], p[5], p[6]));
        // A profile wins over sRGB said beside it.
        ColorProfile.Of(Png(2, 1, 6, px, ("sRGB", [0]), ("iCCP", Iccp(DisplayP3)))).Should().NotBeNull();
    }

    [Fact]
    public void A_grey_profile_applies_its_curve()
    {
        var gray = Icc("GRAY", "XYZ ", ("kTRC", Gamma(1)));
        var p = ImageData.Decode(Png(2, 1, 0, [128, 255], ("iCCP", Iccp(gray)))).Pixels.Span;
        Near((188, 188, 188), (p[0], p[1], p[2]), 1);
        ((p[4], p[5], p[6])).Should().Be((255, 255, 255));
    }

    [Fact]
    public void Profiles_that_cannot_be_used_or_change_nothing_leave_pixels_as_they_are()
    {
        byte[] px = [200, 150, 100, 255];
        // sRGB's own profile (its primaries rounded as profiles store them): nothing to do.
        ColorProfile.Of(Png(1, 1, 6, px, ("iCCP", Iccp(RgbProfile(SrgbRed, SrgbGreen, SrgbBlue, SrgbCurve()))))).Should().BeNull();
        // Lookup tables only, a Lab connection space, CMYK, a damaged profile, a damaged compressed stream.
        ColorProfile.Of(Png(1, 1, 6, px, ("iCCP", Iccp(Icc("RGB ", "XYZ ", ("A2B0", new byte[64])))))).Should().BeNull();
        ColorProfile.Of(Png(1, 1, 6, px, ("iCCP", Iccp(Icc("RGB ", "Lab ", ("rXYZ", Xyz(P3Red))))))).Should().BeNull();
        ColorProfile.Of(Png(1, 1, 6, px, ("iCCP", Iccp(Icc("CMYK", "XYZ "))))).Should().BeNull();
        ColorProfile.Of(Png(1, 1, 6, px, ("iCCP", Iccp(DisplayP3[..100])))).Should().BeNull();
        ColorProfile.Of(Png(1, 1, 6, px, ("iCCP", [.. "p3\0"u8, 0, 1, 2, 3, 4]))).Should().BeNull();
        Rgb(ImageData.Decode(Png(1, 1, 6, px, ("iCCP", [.. "p3\0"u8, 0, 1, 2, 3, 4])))).Should().Be((200, 150, 100));
        // Formats that carry no colour space.
        ColorProfile.Of("GIF89a"u8.ToArray()).Should().BeNull();
    }

    [Fact]
    public void Four_pixels_at_a_time_match_one_at_a_time()
    {
        var profile = ColorProfile.FromIcc(DisplayP3)!;
        var rng = new Random(7);
        var px = new byte[4 * 1001];   // not a multiple of four pixels
        rng.NextBytes(px);
        var a = px.ToArray();
        var b = px.ToArray();
        profile.ToSrgbScalar(a);
        profile.ToSrgbVector(b);
        b.Should().Equal(a);
        for (int i = 3; i < px.Length; i += 4)
        {
            a[i].Should().Be(px[i]);   // alpha untouched
        }
    }

    // ---------------------------------------------------------------- reference

    static float Decode(int v) { float x = v / 255f; return x <= 0.04045f ? x / 12.92f : MathF.Pow((x + 0.055f) / 1.055f, 2.4f); }
    static int Encode(float v) { v = Math.Clamp(v, 0, 1); return (int)MathF.Round((v <= 0.0031308f ? v * 12.92f : 1.055f * MathF.Pow(v, 1 / 2.4f) - 0.055f) * 255); }

    /// <summary>Display P3 to sRGB through the matrix between them (both D65), clipped.</summary>
    static (int, int, int) P3ToSrgb(int r, int g, int b)
    {
        float R = Decode(r), G = Decode(g), B = Decode(b);
        return (Encode(1.2249401f * R - 0.2249404f * G), Encode(-0.0420569f * R + 1.0420571f * G), Encode(-0.0196376f * R - 0.0786361f * G + 1.0982735f * B));
    }

    static void Near((int, int, int) expected, (int, int, int) actual, int tolerance = 2) =>
        (Math.Abs(expected.Item1 - actual.Item1) <= tolerance && Math.Abs(expected.Item2 - actual.Item2) <= tolerance
            && Math.Abs(expected.Item3 - actual.Item3) <= tolerance).Should().BeTrue($"expected {expected}, got {actual}");

    static (int, int, int) Rgb(ImageData image) => (image.Pixels.Span[0], image.Pixels.Span[1], image.Pixels.Span[2]);

    // ---------------------------------------------------------------- files

    static byte[] U32(uint v) { var b = new byte[4]; BinaryPrimitives.WriteUInt32BigEndian(b, v); return b; }
    static byte[] S15(float v) { var b = new byte[4]; BinaryPrimitives.WriteInt32BigEndian(b, (int)MathF.Round(v * 65536)); return b; }

    static byte[] Xyz((float X, float Y, float Z) c) => [.. "XYZ "u8, 0, 0, 0, 0, .. S15(c.X), .. S15(c.Y), .. S15(c.Z)];
    static byte[] Gamma(float g) => [.. "curv"u8, 0, 0, 0, 0, 0, 0, 0, 1, (byte)((int)(g * 256) >> 8), (byte)(int)(g * 256), 0, 0];
    static byte[] SrgbCurve() =>
        [.. "para"u8, 0, 0, 0, 0, 0, 3, 0, 0, .. S15(2.4f), .. S15(1 / 1.055f), .. S15(0.055f / 1.055f), .. S15(1 / 12.92f), .. S15(0.04045f)];

    static byte[] RgbProfile((float, float, float) r, (float, float, float) g, (float, float, float) b, byte[] curve) =>
        Icc("RGB ", "XYZ ", ("rXYZ", Xyz(r)), ("gXYZ", Xyz(g)), ("bXYZ", Xyz(b)), ("rTRC", curve), ("gTRC", curve), ("bTRC", curve));

    /// <summary>An ICC profile: a 128-byte header (size, version, class, colour space, connection space, signature), its tag table and tags.</summary>
    static byte[] Icc(string space, string pcs, params (string Sig, byte[] Data)[] tags)
    {
        int at = 132 + tags.Length * 12;
        var body = new List<byte>();
        var table = new List<byte>();
        foreach (var (sig, data) in tags)
        {
            table.AddRange(Encoding.ASCII.GetBytes(sig));
            table.AddRange(U32((uint)(at + body.Count)));
            table.AddRange(U32((uint)data.Length));
            body.AddRange(data);
            while (body.Count % 4 != 0)
            {
                body.Add(0);
            }
        }
        var header = new byte[128];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)(at + body.Count));
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(8), 0x04300000);
        Encoding.ASCII.GetBytes("mntr").CopyTo(header, 12);
        Encoding.ASCII.GetBytes(space).CopyTo(header, 16);
        Encoding.ASCII.GetBytes(pcs).CopyTo(header, 20);
        Encoding.ASCII.GetBytes("acsp").CopyTo(header, 36);
        return [.. header, .. U32((uint)tags.Length), .. table, .. body];
    }

    static byte[] Zlib(byte[] data)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, true))
        {
            z.Write(data);
        }

        return ms.ToArray();
    }

    static byte[] Iccp(byte[] icc) => [.. "profile\0"u8, 0, .. Zlib(icc)];

    /// <summary>A PNG of 8-bit pixels (colour type 0 grey, 2 RGB or 6 RGBA) with extra chunks before its data.</summary>
    static byte[] Png(int w, int h, byte colorType, byte[] pixels, params (string Type, byte[] Data)[] chunks)
    {
        int bpp = colorType switch { 0 => 1, 2 => 3, _ => 4 };
        var png = new List<byte> { 137, 80, 78, 71, 13, 10, 26, 10 };
        Chunk(png, "IHDR", [.. U32((uint)w), .. U32((uint)h), 8, colorType, 0, 0, 0]);
        foreach (var (type, data) in chunks)
        {
            Chunk(png, type, data);
        }

        var raw = new List<byte>();
        for (int y = 0; y < h; y++) { raw.Add(0); raw.AddRange(pixels.AsSpan(y * w * bpp, w * bpp).ToArray()); }
        Chunk(png, "IDAT", Zlib(raw.ToArray()));
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    static void Chunk(List<byte> png, string type, byte[] data)
    {
        var t = Encoding.ASCII.GetBytes(type);
        png.AddRange(U32((uint)data.Length));
        png.AddRange(t);
        png.AddRange(data);
        uint crc = 0xFFFFFFFF;
        foreach (var b in t.Concat(data))
        {
            crc ^= b;
            for (int k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
            }
        }
        png.AddRange(U32(crc ^ 0xFFFFFFFF));
    }

    static void Segment(List<byte> jpeg, byte marker, byte[] data)
    {
        jpeg.Add(0xFF);
        jpeg.Add(marker);
        jpeg.Add((byte)((data.Length + 2) >> 8));
        jpeg.Add((byte)(data.Length + 2));
        jpeg.AddRange(data);
    }
}
