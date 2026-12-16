using System.Numerics;

namespace Iodine.CSUI.Chandlery;

/// <summary>Paints a photo of a ware, since the store has no camera: a shape under one lamp, on a coloured ground.</summary>
static class Painter
{
    static readonly Vector3[] Ropes = [new(0.78f, 0.62f, 0.38f), new(0.66f, 0.55f, 0.38f), new(0.24f, 0.17f, 0.12f), new(0.86f, 0.88f, 0.9f), new(0.2f, 0.5f, 0.78f)];
    static readonly Vector3[] Metals = [new(0.72f, 0.75f, 0.78f), new(0.62f, 0.42f, 0.22f), new(0.86f, 0.68f, 0.3f), new(0.2f, 0.21f, 0.23f)];
    static readonly Vector3[] Colours = [new(0.78f, 0.14f, 0.12f), new(0.92f, 0.92f, 0.89f), new(0.13f, 0.3f, 0.62f), new(0.1f, 0.45f, 0.3f), new(0.95f, 0.74f, 0.14f), new(0.93f, 0.42f, 0.08f)];
    static readonly Vector3[] Glows = [new(1, 0.16f, 0.1f), new(0.1f, 0.9f, 0.5f), new(1, 0.88f, 0.62f), new(1, 0.78f, 0.45f)];
    static readonly Vector3[] Grounds = [new(0.42f, 0.5f, 0.55f), new(0.62f, 0.6f, 0.55f), new(0.3f, 0.38f, 0.44f), new(0.55f, 0.48f, 0.42f), new(0.36f, 0.45f, 0.42f)];

    static readonly Vector3 Light = Vector3.Normalize(new Vector3(-0.5f, -0.65f, 0.62f));

    /// <summary>What a point of the picture shows: how far inside the shape it is, its colour, which way it faces, and what it gives off.</summary>
    struct Spot
    {
        public float Inside, Gloss;
        public Vector3 Colour, Facing, Glow;

        public void Over(float inside, Vector3 colour, Vector3 facing, float gloss = 0.3f, Vector3 glow = default)
        {
            if (inside > 0 || inside > Inside)
            {
                (Inside, Colour, Facing, Gloss, Glow) = (inside, colour, facing, gloss, glow);
            }
        }
    }

    public static ImageData Paint(Ware ware, int width)
    {
        int height = width * 3 / 4;
        byte[] pixels = new byte[width * height * 4];
        float pixel = 2f / height;
        var ground = Grounds[ware.Id % Grounds.Length];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                var at = new Vector2((x + 0.5f - width / 2f) * pixel, (y + 0.5f - height / 2f) * pixel);
                float shade = Math.Clamp(0.5f + At(ware, at - new Vector2(0.07f, 0.1f)).Inside * 5, 0, 1) * 0.45f;
                var colour = ground * (1.12f - 0.22f * at.Length()) * (1 - shade);
                var spot = At(ware, at);
                float covers = Math.Clamp(0.5f + spot.Inside / pixel, 0, 1);
                if (covers > 0)
                {
                    float lit = MathF.Max(0, Vector3.Dot(spot.Facing, Light)), shine = MathF.Pow(MathF.Max(0, Vector3.Dot(Vector3.Reflect(-Light, spot.Facing), Vector3.UnitZ)), 24) * spot.Gloss;
                    colour = Vector3.Lerp(colour, spot.Colour * (0.28f + 0.85f * lit) + new Vector3(shine) + spot.Glow, covers);
                }

                int i = (y * width + x) * 4;
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (Level(colour.X), Level(colour.Y), Level(colour.Z), 255);
            }
        }

        return ImageData.FromRgba(width, height, pixels, premultiplied: true);

        static byte Level(float v) => (byte)(Math.Clamp(v, 0, 1) * 255);
    }

    static Spot At(Ware ware, Vector2 at)
    {
        var spot = new Spot { Inside = -10, Facing = Vector3.UnitZ };
        float scale = 0.8f + ware.Size * 0.22f;
        var p = at / scale;
        switch (ware.Kind)
        {
            case Kind.Rope:
                Rope(ref spot, p, Ropes[ware.Colour], 0.062f + ware.Size * 0.05f);
                break;
            case Kind.Float:
                Float(ref spot, p, Colours[ware.Colour]);
                break;
            case Kind.Shackle:
                Shackle(ref spot, p, Metals[ware.Colour]);
                break;
            case Kind.Paint:
                Tin(ref spot, p, Colours[ware.Colour]);
                break;
            case Kind.Lamp:
                Lamp(ref spot, p, Metals[(int)(ware.Id % 3) + 1], Glows[ware.Colour]);
                break;
            default:
                Bell(ref spot, p, Metals[ware.Colour]);
                break;
        }

        spot.Inside *= scale;
        return spot;
    }

    /// <summary>A coil seen from above: turns of a twisted line.</summary>
    static void Rope(ref Spot spot, Vector2 p, Vector3 colour, float thick)
    {
        const float Hole = 0.24f;
        float far = p.Length(), turns = MathF.Floor((0.8f - Hole) / thick), edge = Hole + turns * thick;
        float turn = Math.Clamp(MathF.Floor((far - Hole) / thick), 0, turns - 1), across = Math.Clamp((far - Hole - (turn + 0.5f) * thick) / thick * 2, -0.98f, 0.98f);
        var away = far > 0 ? p / far : Vector2.UnitX;
        float twist = MathF.Sin(MathF.Atan2(p.Y, p.X) * MathF.Round((Hole + (turn + 0.5f) * thick) * 7 / thick) + across * 1.7f);
        spot.Over(MathF.Min(far - Hole, edge - far), colour * (0.72f + 0.28f * MathF.Abs(twist)), Facing(away * across * 0.9f), 0.05f);
    }

    /// <summary>A ball with a pale band, and an eye on top to tie it by.</summary>
    static void Float(ref Spot spot, Vector2 p, Vector3 colour)
    {
        Ring(ref spot, p - new Vector2(0, -0.72f), 0.11f, 0.04f, Metals[0]);
        const float Round = 0.66f;
        var from = p - new Vector2(0, 0.08f);
        float band = MathF.Abs(from.Y + 0.12f * MathF.Sqrt(MathF.Max(0, 1 - from.X * from.X / (Round * Round))));
        var pale = colour.X > 0.9f && colour.Z > 0.8f ? Colours[2] : Colours[1];
        spot.Over(Round - from.Length(), Vector3.Lerp(pale, colour, Math.Clamp((band - 0.13f) * 60, 0, 1)), Facing(from / Round), 0.5f);
    }

    /// <summary>A bent bar with a pin through its ends.</summary>
    static void Shackle(ref Spot spot, Vector2 p, Vector3 colour)
    {
        const float Thick = 0.13f, Wide = 0.4f;
        Bar(ref spot, p, new Vector2(-0.62f, 0.52f), new Vector2(0.6f, 0.52f), 0.085f, colour * 0.92f);
        Bar(ref spot, p, new Vector2(0.62f, 0.4f), new Vector2(0.62f, 0.64f), 0.07f, colour * 0.85f);
        var nearest = p.Y < -0.1f ? new Vector2(0, -0.1f) + Vector2.Normalize(p - new Vector2(0, -0.1f)) * Wide : new Vector2(p.X < 0 ? -Wide : Wide, MathF.Min(p.Y, 0.5f));
        var off = p - nearest;
        spot.Over(Thick - off.Length(), colour, Facing(off / Thick), 0.8f);
        var boss = p - new Vector2(p.X < 0 ? -Wide : Wide, 0.52f);
        spot.Over(0.19f - boss.Length(), colour * 0.95f, Facing(boss / 0.19f * 0.6f), 0.8f);
    }

    /// <summary>A tin with a label in the paint's colour, which has run down its side.</summary>
    static void Tin(ref Spot spot, Vector2 p, Vector3 colour)
    {
        const float Wide = 0.52f, Curve = 0.1f;
        float round = p.X / Wide, sag = Curve * MathF.Sqrt(MathF.Max(0, 1 - round * round));
        Ring(ref spot, (p - new Vector2(0, -0.52f)) * new Vector2(0.62f, 0.62f), 0.33f, 0.012f, Metals[0]);
        float side = MathF.Min(Wide - MathF.Abs(p.X), MathF.Min(0.6f + sag - p.Y, p.Y + 0.5f));
        float down = p.Y - sag, run = 0.02f + 0.16f * MathF.Max(0, MathF.Sin(p.X * 9 + 1) * MathF.Sin(p.X * 23)) + (MathF.Abs(p.X + 0.2f) < 0.045f ? 0.22f : 0);
        bool painted = down is > -0.22f and < 0.42f || down < -0.5f + run;
        spot.Over(side, painted ? colour : Metals[0], Facing(new Vector2(Math.Clamp(round, -0.96f, 0.96f), 0)), painted ? 0.15f : 0.7f);
        var lid = new Vector2(p.X / Wide, (p.Y + 0.5f) / Curve);
        float within = (1 - lid.Length()) * Curve;
        spot.Over(within, lid.Length() < 0.86f ? colour : Metals[0] * 1.1f, Vector3.Normalize(new Vector3(0, -0.5f, 0.8f)), 0.3f);
    }

    /// <summary>A lamp that is lit, between its cap and its foot.</summary>
    static void Lamp(ref Spot spot, Vector2 p, Vector3 metal, Vector3 glow)
    {
        Ring(ref spot, p - new Vector2(0, -0.76f), 0.15f, 0.028f, metal);
        float round = p.X / 0.33f;
        float hot = MathF.Exp(-4 * (p - new Vector2(0, 0.05f)).LengthSquared() / 0.09f);
        spot.Over(MathF.Min(0.33f - MathF.Abs(p.X), 0.42f - MathF.Abs(p.Y)), glow * 0.45f, Facing(new Vector2(Math.Clamp(round, -0.96f, 0.96f), 0)), 0.5f, glow * (0.3f + 0.6f * hot));
        foreach (float bar in (ReadOnlySpan<float>)[-0.33f, 0, 0.33f])
        {
            Bar(ref spot, p, new Vector2(bar, -0.42f), new Vector2(bar, 0.42f), 0.022f, metal);
        }

        Turned(ref spot, p, -0.62f, -0.4f, 0.16f, 0.43f, metal);
        Turned(ref spot, p, 0.4f, 0.62f, 0.43f, 0.5f, metal);
    }

    /// <summary>A bell, with its clapper showing.</summary>
    static void Bell(ref Spot spot, Vector2 p, Vector3 metal)
    {
        Ring(ref spot, p - new Vector2(0, -0.7f), 0.1f, 0.035f, metal);
        var ball = p - new Vector2(0, 0.62f);
        spot.Over(0.1f - ball.Length(), metal * 0.7f, Facing(ball / 0.1f), 0.8f);
        float down = Math.Clamp((p.Y + 0.62f) / 1.2f, 0, 1), wide = 0.2f + 0.2f * MathF.Sqrt(down) + 0.28f * MathF.Pow(down, 5);
        float groove = MathF.Abs(down - 0.78f) < 0.012f || MathF.Abs(down - 0.3f) < 0.012f ? 0.7f : 1;
        spot.Over(MathF.Min(wide - MathF.Abs(p.X), MathF.Min(p.Y + 0.62f, 0.58f - p.Y)), metal * groove, Facing(new Vector2(Math.Clamp(p.X / wide, -0.96f, 0.96f), down * 0.35f - 0.15f)), 0.9f);
    }

    /// <summary>A piece turned on a lathe: as wide as one number at its top and another at its foot.</summary>
    static void Turned(ref Spot spot, Vector2 p, float top, float foot, float from, float to, Vector3 colour)
    {
        float wide = float.Lerp(from, to, Math.Clamp((p.Y - top) / (foot - top), 0, 1));
        spot.Over(MathF.Min(wide - MathF.Abs(p.X), MathF.Min(p.Y - top, foot - p.Y)), colour, Facing(new Vector2(Math.Clamp(p.X / wide, -0.96f, 0.96f), -0.1f)), 0.8f);
    }

    static void Bar(ref Spot spot, Vector2 p, Vector2 from, Vector2 to, float thick, Vector3 colour)
    {
        var along = to - from;
        var off = p - from - along * Math.Clamp(Vector2.Dot(p - from, along) / along.LengthSquared(), 0, 1);
        spot.Over(thick - off.Length(), colour, Facing(off / thick), 0.8f);
    }

    static void Ring(ref Spot spot, Vector2 p, float wide, float thick, Vector3 colour)
    {
        var off = p.Length() > 0 ? p - Vector2.Normalize(p) * wide : p;
        spot.Over(thick - off.Length(), colour, Facing(off / thick), 0.8f);
    }

    /// <summary>Which way a round thing faces, so far from its middle.</summary>
    static Vector3 Facing(Vector2 off) => new(off, MathF.Sqrt(MathF.Max(0.02f, 1 - off.LengthSquared())));
}
