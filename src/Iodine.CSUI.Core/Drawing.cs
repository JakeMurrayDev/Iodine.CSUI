using System.Numerics;

namespace Iodine.CSUI;

/// <summary>A gradient's colour at a position along it, from 0 (its start) to 1 (its end).</summary>
public readonly record struct ColorStop(Rgba Color, float Position);

public enum GradientKind : byte { Linear, Radial }

/// <summary>
/// A gradient fill for a box's background: linear along an angle, or radial out from a point, through two to
/// four colour stops. Colours blend with premultiplied alpha, so a stop fading to transparent keeps its hue
/// rather than passing through grey; the GPU adds a little noise so slow gradients do not band.
/// A plain value of 48 bytes (the stops are held inline, no allocation), so a style holds it as it holds a colour,
/// and styles with equal gradients are shared. <c>default</c> is no gradient. Stop colours are kept at 8 bits a
/// channel, as the screen shows them: a colour made with <see cref="Rgba.Hex(uint, float)"/> comes back exactly,
/// any other to the nearest 1/255.
/// </summary>
public readonly struct Gradient : IEquatable<Gradient>
{
    public const int MaxStops = 4;

    // Stop colours are kept at 8 bits a channel, as the screen shows them (a colour from Rgba.Hex comes back exactly).
    readonly uint _c0, _c1, _c2, _c3;
    readonly float _p0, _p1, _p2, _p3;
    /// <summary>A linear gradient's direction, in degrees clockwise from "to top", as in CSS (90 runs to the right).</summary>
    public float Angle { get; }
    /// <summary>A radial gradient's centre, as fractions of the box.</summary>
    public Point Center { get; }
    public GradientKind Kind { get; }
    readonly byte _count;
    /// <summary>How many stops it has: 2 to 4, or 0 for none.</summary>
    public int Count => _count;

    public bool IsNone => Count == 0;

    public ColorStop this[int i] => (uint)i >= (uint)Count ? throw new ArgumentOutOfRangeException(nameof(i)) : i switch
    {
        0 => new(Unpack(_c0), _p0),
        1 => new(Unpack(_c1), _p1),
        2 => new(Unpack(_c2), _p2),
        _ => new(Unpack(_c3), _p3),
    };

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    static uint Pack(Rgba c) =>
            Byte(c.R) | (uint)Byte(c.G) << 8 | (uint)Byte(c.B) << 16 | (uint)Byte(c.A) << 24;

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    static byte Byte(float v) => (byte)MathF.Round(Math.Clamp(float.IsNaN(v) ? 0 : v, 0, 1) * 255);

    static Rgba Unpack(uint c) =>
        new((c & 0xFF) / 255f, (c >> 8 & 0xFF) / 255f, (c >> 16 & 0xFF) / 255f, (c >> 24) / 255f);

    Gradient(GradientKind kind, float angle, Point center, ReadOnlySpan<ColorStop> stops)
    {
        if (stops.Length is < 2 or > MaxStops)
        {
            throw new ArgumentException($"Iodine: A gradient takes 2 to {MaxStops} stops.", nameof(stops));
        }

        for (int i = 1; i < stops.Length; i++)
        {
            if (stops[i].Position < stops[i - 1].Position)
            {
                throw new ArgumentException("Iodine: Stops must be in order.", nameof(stops));
            }
        }

        Kind = kind;
        Angle = angle;
        Center = center;
        _count = (byte)stops.Length;
        // Unused stops repeat the last, so the GPU reads the same colour past the end.
        var last = stops[^1];
        var s2 = stops.Length > 2 ? stops[2] : last;
        var s3 = stops.Length > 3 ? stops[3] : last;
        (_c0, _p0) = (Pack(stops[0].Color), stops[0].Position);
        (_c1, _p1) = (Pack(stops[1].Color), stops[1].Position);
        (_c2, _p2) = (Pack(s2.Color), s2.Position);
        (_c3, _p3) = (Pack(s3.Color), s3.Position);
    }

    /// <summary>A linear gradient at <paramref name="angle"/> degrees (CSS: 0 runs up, 90 right, 180 down).</summary>
    public static Gradient Linear(float angle, params ReadOnlySpan<ColorStop> stops) => new(GradientKind.Linear, angle, default, stops);

    /// <summary>A linear gradient through colours spaced evenly from start to end.</summary>
    public static Gradient Linear(float angle, params ReadOnlySpan<Rgba> colors) => Linear(angle, Even(colors, stackalloc ColorStop[MaxStops]));

    /// <summary>A radial gradient: an ellipse out from <paramref name="center"/> (fractions of the box) to the farthest corner.</summary>
    public static Gradient Radial(Point center, params ReadOnlySpan<ColorStop> stops) => new(GradientKind.Radial, 0, center, stops);

    /// <summary>A radial gradient from the box's centre through colours spaced evenly to the farthest corner.</summary>
    public static Gradient Radial(params ReadOnlySpan<Rgba> colors) => Radial(new Point(0.5f, 0.5f), Even(colors, stackalloc ColorStop[MaxStops]));

    static ReadOnlySpan<ColorStop> Even(ReadOnlySpan<Rgba> colors, Span<ColorStop> into)
    {
        if (colors.Length is < 2 or > MaxStops)
        {
            throw new ArgumentException($"Iodine: A gradient takes 2 to {MaxStops} colours.", nameof(colors));
        }

        for (int i = 0; i < colors.Length; i++)
        {
            into[i] = new ColorStop(colors[i], i / (float)(colors.Length - 1));
        }

        return into[..colors.Length];
    }

    /// <summary>Add what the GPU reads to fill <paramref name="box"/> (device px) to <paramref name="scene"/>; returns its index.</summary>
    public uint AddTo(Scene scene, in Bounds box)
    {
        uint index = scene.AddGradient(ToPrim(box), Count, out var stops);
        stops[0] = new GradientStop(Unpack(_c0), _p0);
        stops[1] = new GradientStop(Unpack(_c1), _p1);
        if (Count > 2)
        {
            stops[2] = new GradientStop(Unpack(_c2), _p2);
        }

        if (Count > 3)
        {
            stops[3] = new GradientStop(Unpack(_c3), _p3);
        }

        return index;
    }

    GradientPrim ToPrim(in Bounds box)
    {
        var g = new GradientPrim { Kind = Kind == GradientKind.Linear ? GradientPrim.Linear : GradientPrim.Ellipse, I11 = 1, I22 = 1 };
        if (Kind == GradientKind.Linear)
        {
            // As CSS: the gradient line passes through the centre, long enough that its ends' perpendiculars
            // touch the corners.
            float rad = Angle * MathF.PI / 180f;
            float dx = MathF.Sin(rad), dy = -MathF.Cos(rad);
            float half = (MathF.Abs(box.Width * dx) + MathF.Abs(box.Height * dy)) / 2;
            float cx = box.X + box.Width / 2, cy = box.Y + box.Height / 2;
            g.X0 = cx - dx * half; g.Y0 = cy - dy * half;
            g.X1 = cx + dx * half; g.Y1 = cy + dy * half;
        }
        else
        {
            float cx = Center.X * box.Width, cy = Center.Y * box.Height;
            g.X0 = box.X + cx; g.Y0 = box.Y + cy;
            g.X1 = MathF.Max(cx, box.Width - cx) * MathF.Sqrt(2);
            g.Y1 = MathF.Max(cy, box.Height - cy) * MathF.Sqrt(2);
        }
        return g;
    }

    public bool Equals(Gradient o) =>
        _count == o._count && Kind == o.Kind && Angle.Equals(o.Angle) && Center == o.Center
        && _c0 == o._c0 && _c1 == o._c1 && _c2 == o._c2 && _c3 == o._c3
        && _p0.Equals(o._p0) && _p1.Equals(o._p1) && _p2.Equals(o._p2) && _p3.Equals(o._p3);

    public override bool Equals(object? obj) => obj is Gradient g && Equals(g);

    public override int GetHashCode() => HashCode.Combine(Kind, Angle, Center, _count, _c0, _c1, _c2, HashCode.Combine(_c3, _p0, _p1, _p2, _p3));

    public static bool operator ==(Gradient a, Gradient b) => a.Equals(b);
    public static bool operator !=(Gradient a, Gradient b) => !a.Equals(b);
}

/// <summary>
/// A 2D transform for a box and what it holds: moved, scaled, turned or skewed about an origin (fractions of
/// the box; its centre unless set). It changes how the box is drawn and where it is hit, not its layout.
/// Combine with <see cref="Then"/>: <c>Transform.Scale(1.2f).Then(Transform.Rotate(15))</c> scales, then turns.
/// </summary>
public readonly record struct Transform(Matrix3x2 Matrix, float OriginX = 0.5f, float OriginY = 0.5f)
{
    public static readonly Transform Identity = new(Matrix3x2.Identity);

    public static Transform Translate(float x, float y) => new(Matrix3x2.CreateTranslation(x, y));
    public static Transform Scale(float s) => new(Matrix3x2.CreateScale(s));
    public static Transform Scale(float x, float y) => new(Matrix3x2.CreateScale(x, y));
    /// <summary>Turn clockwise (on screen, where y runs down) by <paramref name="degrees"/>.</summary>
    public static Transform Rotate(float degrees) => new(Matrix3x2.CreateRotation(degrees * MathF.PI / 180f));
    public static Transform Skew(float xDegrees, float yDegrees) => new(Matrix3x2.CreateSkew(xDegrees * MathF.PI / 180f, yDegrees * MathF.PI / 180f));

    /// <summary>This, then <paramref name="next"/>, about this transform's origin.</summary>
    public Transform Then(Transform next) => this with { Matrix = Matrix * next.Matrix };

    /// <summary>The same transform about another origin (fractions of the box: 0,0 is its top-left).</summary>
    public Transform About(float originX, float originY) => this with { OriginX = originX, OriginY = originY };

    public bool IsIdentity => Matrix.IsIdentity;

    /// <summary>
    /// The transform in device px for a box at <paramref name="box"/> (logical px), at <paramref name="scale"/>
    /// device px per logical px: about the origin, its translation scaled to device px.
    /// </summary>
    public Matrix3x2 ToDevice(in Bounds box, float scale)
    {
        var m = Matrix;
        m.M31 *= scale;
        m.M32 *= scale;
        float ox = (box.X + OriginX * box.Width) * scale, oy = (box.Y + OriginY * box.Height) * scale;
        return Matrix3x2.CreateTranslation(-ox, -oy) * m * Matrix3x2.CreateTranslation(ox, oy);
    }
}
