using System.Numerics;

namespace Iodine.CSUI;

/// <summary>Represents a gradient's color at a position along it.</summary>
/// <param name="Color">The color at the stop.</param>
/// <param name="Position">Where the stop lies along the gradient, from 0 (its start) to 1 (its end).</param>
public readonly record struct ColorStop(Rgba Color, float Position);

/// <summary>Specifies the shape of a <see cref="Gradient"/>.</summary>
public enum GradientKind : byte
{
    /// <summary>Specifies a gradient along a line at an angle.</summary>
    Linear,

    /// <summary>Specifies a gradient out from a point in ellipses, to the box's farthest corner.</summary>
    Radial,
}

/// <summary>
/// Represents a gradient fill for a box's background: linear along an angle, or radial out from a point, through
/// two to four color stops.
/// </summary>
/// <remarks>
/// <para>Colors blend with premultiplied alpha, so a stop fading to transparent keeps its hue rather than passing
/// through gray. The GPU adds a little noise so slow gradients don't band.</para>
/// <para>A gradient is a plain value of 48 bytes, its stops held inline, so making one allocates nothing. A style
/// holds it as it holds a color, and styles with equal gradients are shared. The <see langword="default"/> value is
/// no gradient.</para>
/// <para>Stop colors are kept at 8 bits a channel: a color made with <see cref="Rgba.Hex(uint, float)"/> comes back
/// exactly, any other to the nearest 1/255. One that sRGB doesn't have is kept at 8 bits a channel in Display P3, or
/// to 2.5/255 if it is brighter than white, up to 8 times.</para>
/// </remarks>
public readonly struct Gradient : IEquatable<Gradient>
{
    /// <summary>Represents the most stops a gradient holds: 4.</summary>
    public const int MaxStops = 4;

    readonly uint _c0, _c1, _c2, _c3;
    readonly float _p0, _p1, _p2, _p3;

    /// <summary>Gets the direction of a linear gradient, in degrees clockwise from "to top", as in CSS.</summary>
    /// <value>The angle in degrees: 0 runs up, 90 to the right, 180 down. A radial gradient's is 0.</value>
    public float Angle { get; }

    /// <summary>Gets the center of a radial gradient, as fractions of the box.</summary>
    /// <value>The center, where (0, 0) is the box's top-left corner and (1, 1) its bottom-right. A linear gradient's is (0, 0).</value>
    public Point Center { get; }

    /// <summary>Gets the shape of the gradient.</summary>
    /// <value><see cref="GradientKind.Linear"/> or <see cref="GradientKind.Radial"/>.</value>
    public GradientKind Kind { get; }

    readonly byte _count;

    /// <summary>A bit for each stop whose color sRGB doesn't have.</summary>
    readonly byte _wide;

    Rgba Color(uint packed, int i) => Rgba.Unpack(packed, (_wide >> i & 1) != 0);

    /// <summary>Gets the number of stops the gradient has.</summary>
    /// <value>From 2 to <see cref="MaxStops"/>, or 0 for no gradient.</value>
    public int Count => _count;

    /// <summary>Gets a value indicating whether this is no gradient.</summary>
    /// <value><see langword="true"/> if the gradient has no stops, as the <see langword="default"/> value has; otherwise, <see langword="false"/>.</value>
    public bool IsNone => Count == 0;

    /// <summary>Gets one of the gradient's stops.</summary>
    /// <param name="i">The index of the stop, from 0 to <see cref="Count"/> − 1.</param>
    /// <value>The stop, its color as kept at 8 bits a channel.</value>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="i"/> is negative, or not less than <see cref="Count"/>.</exception>
    public ColorStop this[int i] => (uint)i >= (uint)Count ? throw new ArgumentOutOfRangeException(nameof(i)) : i switch
    {
        0 => new(Color(_c0, 0), _p0),
        1 => new(Color(_c1, 1), _p1),
        2 => new(Color(_c2, 2), _p2),
        _ => new(Color(_c3, 3), _p3),
    };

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
        var last = stops[^1];
        var s2 = stops.Length > 2 ? stops[2] : last;
        var s3 = stops.Length > 3 ? stops[3] : last;
        (_c0, _p0) = (stops[0].Color.Pack(out bool wide0), stops[0].Position);
        (_c1, _p1) = (stops[1].Color.Pack(out bool wide1), stops[1].Position);
        (_c2, _p2) = (s2.Color.Pack(out bool wide2), s2.Position);
        (_c3, _p3) = (s3.Color.Pack(out bool wide3), s3.Position);
        _wide = (byte)((wide0 ? 1 : 0) | (wide1 ? 2 : 0) | (wide2 ? 4 : 0) | (wide3 ? 8 : 0));
    }

    /// <summary>Creates a linear gradient at an angle through the given stops.</summary>
    /// <param name="angle">The direction in degrees, as in CSS: 0 runs up, 90 to the right, 180 down.</param>
    /// <param name="stops">Two to four stops, in order of position.</param>
    /// <returns>The gradient.</returns>
    /// <exception cref="ArgumentException"><paramref name="stops"/> holds fewer than 2 or more than <see cref="MaxStops"/> stops, or they aren't in order of position.</exception>
    public static Gradient Linear(float angle, params ReadOnlySpan<ColorStop> stops) => new(GradientKind.Linear, angle, default, stops);

    /// <summary>Creates a linear gradient at an angle through colors spaced evenly from its start to its end.</summary>
    /// <param name="angle">The direction in degrees, as in CSS: 0 runs up, 90 to the right, 180 down.</param>
    /// <param name="colors">Two to four colors, from the start to the end.</param>
    /// <returns>The gradient.</returns>
    /// <exception cref="ArgumentException"><paramref name="colors"/> holds fewer than 2 or more than <see cref="MaxStops"/> colors.</exception>
    public static Gradient Linear(float angle, params ReadOnlySpan<Rgba> colors) => Linear(angle, Even(colors, stackalloc ColorStop[MaxStops]));

    /// <summary>Creates a radial gradient in ellipses out from a point to the box's farthest corner, through the given stops.</summary>
    /// <param name="center">The center, as fractions of the box: (0, 0) is its top-left corner, (1, 1) its bottom-right.</param>
    /// <param name="stops">Two to four stops, in order of position.</param>
    /// <returns>The gradient.</returns>
    /// <exception cref="ArgumentException"><paramref name="stops"/> holds fewer than 2 or more than <see cref="MaxStops"/> stops, or they aren't in order of position.</exception>
    public static Gradient Radial(Point center, params ReadOnlySpan<ColorStop> stops) => new(GradientKind.Radial, 0, center, stops);

    /// <summary>Creates a radial gradient from the box's center through colors spaced evenly to its farthest corner.</summary>
    /// <param name="colors">Two to four colors, from the center out.</param>
    /// <returns>The gradient.</returns>
    /// <exception cref="ArgumentException"><paramref name="colors"/> holds fewer than 2 or more than <see cref="MaxStops"/> colors.</exception>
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

    /// <summary>Adds to a scene what the GPU reads to fill a box with this gradient.</summary>
    /// <param name="scene">The scene to add the gradient and its stops to.</param>
    /// <param name="box">The box the gradient fills, in device pixels.</param>
    /// <returns>The gradient's index in the scene, for <see cref="QuadPrim.Gradient"/>.</returns>
    /// <remarks>It takes room for <see cref="MaxStops"/> stops, so <see cref="Change"/> can put any other gradient in its place.</remarks>
    internal uint AddTo(Scene scene, in Bounds box)
    {
        Span<GradientStop> stops = stackalloc GradientStop[MaxStops];
        WriteStops(stops);
        return scene.AddGradient(ToPrim(box), stops);
    }

    /// <summary>Puts this gradient where <see cref="AddTo"/> added another for the same box, in a finished scene.</summary>
    /// <param name="scene">The scene.</param>
    /// <param name="index">The other gradient's index in the scene.</param>
    /// <param name="box">The box, in device pixels.</param>
    internal void Change(Scene scene, uint index, in Bounds box)
    {
        Span<GradientStop> stops = stackalloc GradientStop[MaxStops];
        WriteStops(stops);
        scene.ChangeGradient(index, ToPrim(box), stops);
    }

    void WriteStops(Span<GradientStop> stops)
    {
        stops[0] = new GradientStop(Color(_c0, 0), _p0);
        stops[1] = new GradientStop(Color(_c1, 1), _p1);
        stops[2] = new GradientStop(Color(_c2, 2), _p2);
        stops[3] = new GradientStop(Color(_c3, 3), _p3);
    }

    GradientPrim ToPrim(in Bounds box)
    {
        var g = new GradientPrim { Kind = Kind == GradientKind.Linear ? GradientPrim.Linear : GradientPrim.Ellipse, I11 = 1, I22 = 1 };
        if (Kind == GradientKind.Linear)
        {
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

    /// <inheritdoc />
    public bool Equals(Gradient o) =>
        _count == o._count && _wide == o._wide && Kind == o.Kind && Angle.Equals(o.Angle) && Center == o.Center
        && _c0 == o._c0 && _c1 == o._c1 && _c2 == o._c2 && _c3 == o._c3
        && _p0.Equals(o._p0) && _p1.Equals(o._p1) && _p2.Equals(o._p2) && _p3.Equals(o._p3);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Gradient g && Equals(g);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Kind, Angle, Center, _count, _c0, _c1, _c2, HashCode.Combine(_c3, _p0, _p1, _p2, _p3));

    /// <summary>Determines whether two gradients are equal.</summary>
    /// <param name="a">The first gradient.</param>
    /// <param name="b">The second gradient.</param>
    /// <returns><see langword="true"/> if both have the same shape, angle, center and stops; otherwise, <see langword="false"/>.</returns>
    public static bool operator ==(Gradient a, Gradient b) => a.Equals(b);

    /// <summary>Determines whether two gradients differ.</summary>
    /// <param name="a">The first gradient.</param>
    /// <param name="b">The second gradient.</param>
    /// <returns><see langword="true"/> if they differ in shape, angle, center or stops; otherwise, <see langword="false"/>.</returns>
    public static bool operator !=(Gradient a, Gradient b) => !a.Equals(b);
}

/// <summary>
/// Represents a 2D transform for a box and what it holds: moved, scaled, turned or skewed about an origin. It
/// changes how the box is drawn and where it is hit, not its layout.
/// </summary>
/// <remarks>
/// Combine transforms with <see cref="Then"/>: <c>Transform.Scale(1.2f).Then(Transform.Rotate(15))</c> scales,
/// then turns.
/// </remarks>
/// <param name="Matrix">The transform about the origin, in logical pixels: x′ = x·M11 + y·M21 + M31.</param>
/// <param name="OriginX">The origin's x, as a fraction of the box's width; the center unless set.</param>
/// <param name="OriginY">The origin's y, as a fraction of the box's height; the center unless set.</param>
public readonly record struct Transform(Matrix3x2 Matrix, float OriginX = 0.5f, float OriginY = 0.5f)
{
    /// <summary>Represents the transform that leaves a box as it is.</summary>
    public static readonly Transform Identity = new(Matrix3x2.Identity);

    /// <summary>Creates a transform that moves a box.</summary>
    /// <param name="x">How far to move it right, in logical pixels.</param>
    /// <param name="y">How far to move it down, in logical pixels.</param>
    /// <returns>The transform, about the box's center.</returns>
    public static Transform Translate(float x, float y) => new(Matrix3x2.CreateTranslation(x, y));

    /// <summary>Creates a transform that scales a box by the same amount both ways.</summary>
    /// <param name="s">The scale: 1 leaves the box as it is, 2 doubles it.</param>
    /// <returns>The transform, about the box's center.</returns>
    public static Transform Scale(float s) => new(Matrix3x2.CreateScale(s));

    /// <summary>Creates a transform that scales a box by different amounts across and down.</summary>
    /// <param name="x">The scale across.</param>
    /// <param name="y">The scale down.</param>
    /// <returns>The transform, about the box's center.</returns>
    public static Transform Scale(float x, float y) => new(Matrix3x2.CreateScale(x, y));

    /// <summary>Creates a transform that turns a box clockwise, as seen on screen, where y runs down.</summary>
    /// <param name="degrees">The angle to turn by, in degrees.</param>
    /// <returns>The transform, about the box's center.</returns>
    public static Transform Rotate(float degrees) => new(Matrix3x2.CreateRotation(degrees * MathF.PI / 180f));

    /// <summary>Creates a transform that skews a box.</summary>
    /// <param name="xDegrees">The angle to skew along x by, in degrees.</param>
    /// <param name="yDegrees">The angle to skew along y by, in degrees.</param>
    /// <returns>The transform, about the box's center.</returns>
    public static Transform Skew(float xDegrees, float yDegrees) => new(Matrix3x2.CreateSkew(xDegrees * MathF.PI / 180f, yDegrees * MathF.PI / 180f));

    /// <summary>Combines this transform with another that follows it.</summary>
    /// <param name="next">The transform to apply after this one.</param>
    /// <returns>A transform that applies this one, then <paramref name="next"/>, about this transform's origin.</returns>
    public Transform Then(Transform next) => this with { Matrix = Matrix * next.Matrix };

    /// <summary>Makes the same transform about another origin.</summary>
    /// <param name="originX">The origin's x, as a fraction of the box's width: 0 is its left edge.</param>
    /// <param name="originY">The origin's y, as a fraction of the box's height: 0 is its top edge.</param>
    /// <returns>The transform about the new origin.</returns>
    public Transform About(float originX, float originY) => this with { OriginX = originX, OriginY = originY };

    /// <summary>Gets a value indicating whether the transform leaves a box as it is.</summary>
    /// <value><see langword="true"/> if <see cref="Matrix"/> is the identity; otherwise, <see langword="false"/>.</value>
    public bool IsIdentity => Matrix.IsIdentity;

    /// <summary>Computes the transform in device pixels for a box.</summary>
    /// <param name="box">The box the transform applies to, in logical pixels.</param>
    /// <param name="scale">The number of device pixels per logical pixel.</param>
    /// <returns>The transform from device pixels to device pixels: about the origin, with its translation scaled to device pixels.</returns>
    public Matrix3x2 ToDevice(in Bounds box, float scale)
    {
        var m = Matrix;
        m.M31 *= scale;
        m.M32 *= scale;
        float ox = (box.X + OriginX * box.Width) * scale, oy = (box.Y + OriginY * box.Height) * scale;
        return Matrix3x2.CreateTranslation(-ox, -oy) * m * Matrix3x2.CreateTranslation(ox, oy);
    }
}
