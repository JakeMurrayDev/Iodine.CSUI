using System.Numerics;

namespace Iodine.CSUI;

/// <summary>
/// Colors sRGB doesn't have, held in extended sRGB: sRGB's own curve carried on past 1, and mirrored below 0. White and
/// everything sRGB has keep their numbers there, so they mix with other colors as they always did.
/// </summary>
internal static class WideColor
{
    /// <summary>The brightest a packed color can be, as an encoded value: 8.35 times the light of white.</summary>
    public const float Brightest = 2.5f;

    /// <summary>
    /// The light from which something is brighter than white. White and Display P3's strongest colors come out a rounding
    /// above 1, and a screen makes room for whatever is above it, which costs power: nobody sees what is less than this.
    /// </summary>
    public const float AboveWhite = 1.02f;

    /// <summary>The light of a channel, 1 for white's, from its encoded value.</summary>
    public static float ToLinear(float v)
    {
        float a = MathF.Abs(v);
        return MathF.CopySign(a <= 0.04045f ? a / 12.92f : MathF.Pow((a + 0.055f) / 1.055f, 2.4f), v);
    }

    /// <summary>The encoded value of a channel, from its light.</summary>
    public static float FromLinear(float v)
    {
        float a = MathF.Abs(v);
        return MathF.CopySign(a <= 0.0031308f ? a * 12.92f : 1.055f * MathF.Pow(a, 1 / 2.4f) - 0.055f, v);
    }

    public static Rgba FromP3(float r, float g, float b, float a)
    {
        var c = SrgbFromP3(new Vector3(ToLinear(r), ToLinear(g), ToLinear(b)));
        return new(FromLinear(c.X), FromLinear(c.Y), FromLinear(c.Z), a);
    }

    public static Rgba Scale(Rgba c, float times) =>
        times == 1 ? c : new(FromLinear(ToLinear(c.R) * times), FromLinear(ToLinear(c.G) * times), FromLinear(ToLinear(c.B) * times), c.A);

    /// <summary>Linear Display P3 as linear sRGB. Both have the same white, so it stays as it is.</summary>
    public static Vector3 SrgbFromP3(Vector3 c) => new(
        1.2249401763f * c.X - 0.2249401763f * c.Y,
        -0.0420569547f * c.X + 1.0420569547f * c.Y,
        -0.0196375546f * c.X - 0.0786360456f * c.Y + 1.0982736001f * c.Z);

    /// <summary>Linear sRGB as linear Display P3.</summary>
    public static Vector3 P3FromSrgb(Vector3 c) => new(
        0.8224619687f * c.X + 0.1775380313f * c.Y,
        0.0331941989f * c.X + 0.9668058011f * c.Y,
        0.0170826307f * c.X + 0.0723974407f * c.Y + 0.9105199286f * c.Z);

    /// <summary>
    /// How bright a color's brightest channel is in Display P3, as a number of times white's. All that Display P3 has is
    /// at most 1, though some of it is above 1 in sRGB's channels.
    /// </summary>
    public static float Brightness(Rgba c) => Brightness(new Vector3(ToLinear(c.R), ToLinear(c.G), ToLinear(c.B)));

    /// <summary>The same, for linear sRGB.</summary>
    public static float Brightness(Vector3 light)
    {
        var p3 = P3FromSrgb(light);
        return MathF.Max(p3.X, MathF.Max(p3.Y, p3.Z));
    }

    /// <summary>
    /// A wide color in 32 bits: its Display P3 channels at 8 bits each, 7 bits of alpha, and a bit that stretches the
    /// channels to <see cref="Brightest"/> for a color brighter than white. A color of Display P3 written at 8 bits
    /// comes back as it was.
    /// </summary>
    public static uint Pack(Rgba c)
    {
        var light = P3FromSrgb(new Vector3(ToLinear(c.R), ToLinear(c.G), ToLinear(c.B)));
        float r = FromLinear(light.X), g = FromLinear(light.Y), b = FromLinear(light.Z);
        bool bright = MathF.Max(r, MathF.Max(g, b)) > 1 + 0.5f / 255;
        float scale = bright ? 255 / Brightest : 255;
        return Step(r, scale, 255) | Step(g, scale, 255) << 8 | Step(b, scale, 255) << 16 | Step(c.A, 127, 127) << 24 | (bright ? 1u << 31 : 0);
    }

    public static Rgba Unpack(uint c)
    {
        float scale = c >> 31 != 0 ? Brightest / 255 : 1 / 255f;
        return FromP3((c & 0xFF) * scale, (c >> 8 & 0xFF) * scale, (c >> 16 & 0xFF) * scale, (c >> 24 & 0x7F) / 127f);
    }

    static uint Step(float v, float scale, float most) => float.IsNaN(v) ? 0 : (uint)MathF.Round(Math.Clamp(v * scale, 0, most));
}
