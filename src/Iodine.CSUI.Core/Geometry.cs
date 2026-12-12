using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>A point in logical pixels (or device pixels inside the scene).</summary>
public readonly record struct Point(float X, float Y)
{
    public static readonly Point Zero = new(0, 0);
    public static Point operator +(Point a, Point b) => new(a.X + b.X, a.Y + b.Y);
    public static Point operator -(Point a, Point b) => new(a.X - b.X, a.Y - b.Y);
    public static Point operator *(Point a, float s) => new(a.X * s, a.Y * s);
    public override string ToString() => $"({X:0.#}, {Y:0.#})";
}

public readonly record struct Size(float Width, float Height)
{
    public static readonly Size Zero = new(0, 0);
    public static Size operator *(Size a, float s) => new(a.Width * s, a.Height * s);
    public override string ToString() => $"{Width:0.#}x{Height:0.#}";
}

/// <summary>Axis-aligned rectangle. Laid out as four floats so it maps 1:1 onto a WGSL vec4.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct Bounds(float X, float Y, float Width, float Height)
{
    public static readonly Bounds Empty = new(0, 0, 0, 0);
    /// <summary>A content mask that clips nothing.</summary>
    public static readonly Bounds Infinite = new(-1e7f, -1e7f, 2e7f, 2e7f);

    public Bounds(Point origin, Size size) : this(origin.X, origin.Y, size.Width, size.Height) { }

    public float Right => X + Width;
    public float Bottom => Y + Height;
    public Point Origin => new(X, Y);
    public Size Size => new(Width, Height);
    public bool IsEmpty => Width <= 0 || Height <= 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(Point p) => p.X >= X && p.Y >= Y && p.X < X + Width && p.Y < Y + Height;
    /// <summary>Whether <paramref name="o"/> lies wholly inside (to within a hundredth of a px).</summary>
    public bool Contains(in Bounds o) => o.X >= X - 0.01f && o.Y >= Y - 0.01f && o.Right <= Right + 0.01f && o.Bottom <= Bottom + 0.01f;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Bounds Intersect(in Bounds o)
    {
        float x0 = MathF.Max(X, o.X), y0 = MathF.Max(Y, o.Y);
        float x1 = MathF.Min(Right, o.Right), y1 = MathF.Min(Bottom, o.Bottom);
        return x1 <= x0 || y1 <= y0 ? Empty : new Bounds(x0, y0, x1 - x0, y1 - y0);
    }

    /// <summary>The smallest bounds containing both. An empty operand contributes nothing.</summary>
    public Bounds Union(in Bounds o)
    {
        if (o.IsEmpty)
        {
            return this;
        }

        if (IsEmpty)
        {
            return o;
        }

        float x0 = MathF.Min(X, o.X), y0 = MathF.Min(Y, o.Y);
        return new Bounds(x0, y0, MathF.Max(Right, o.Right) - x0, MathF.Max(Bottom, o.Bottom) - y0);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Intersects(in Bounds o) => X < o.Right && o.X < Right && Y < o.Bottom && o.Y < Bottom && !IsEmpty && !o.IsEmpty;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Bounds Offset(Point d) => new(X + d.X, Y + d.Y, Width, Height);
    public Bounds Inset(float d) => new(X + d, Y + d, Width - 2 * d, Height - 2 * d);
    public Bounds Dilate(float d) => new(X - d, Y - d, Width + 2 * d, Height + 2 * d);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Bounds Scale(float s) => new(X * s, Y * s, Width * s, Height * s);
    public override string ToString() => $"[{X:0.#},{Y:0.#} {Width:0.#}x{Height:0.#}]";
}

/// <summary>Per-side values (padding, margin, border widths). Order matches CSS: top, right, bottom, left.</summary>
[StructLayout(LayoutKind.Sequential)]
public record struct Edges(float Top, float Right, float Bottom, float Left)
{
    public static readonly Edges Zero = default;
    public static Edges All(float v) => new(v, v, v, v);
    public static Edges Symmetric(float vertical, float horizontal) => new(vertical, horizontal, vertical, horizontal);
    public readonly float Horizontal => Left + Right;
    public readonly float Vertical => Top + Bottom;
    public readonly bool IsZero => Top == 0 && Right == 0 && Bottom == 0 && Left == 0;
    public readonly Edges Scale(float s) => new(Top * s, Right * s, Bottom * s, Left * s);
}

[StructLayout(LayoutKind.Sequential)]
public record struct Corners(float TopLeft, float TopRight, float BottomRight, float BottomLeft)
{
    public static Corners All(float v) => new(v, v, v, v);
    public readonly Corners Scale(float s) => new(TopLeft * s, TopRight * s, BottomRight * s, BottomLeft * s);
    public readonly bool IsZero => TopLeft == 0 && TopRight == 0 && BottomRight == 0 && BottomLeft == 0;
}

/// <summary>Non-premultiplied RGBA color with float channels in [0,1] (sRGB-encoded values).</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct Rgba(float R, float G, float B, float A)
{
    public static readonly Rgba Transparent = new(0, 0, 0, 0);
    public static readonly Rgba White = new(1, 1, 1, 1);
    public static readonly Rgba Black = new(0, 0, 0, 1);

    public static Rgba Hex(uint rgb, float alpha = 1f) =>
        new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, alpha);

    /// <summary>Hue in [0,1), saturation and lightness in [0,1].</summary>
    public static Rgba Hsl(float h, float s, float l, float a = 1f)
    {
        h = h - MathF.Floor(h);
        float c = (1 - MathF.Abs(2 * l - 1)) * s;
        float hp = h * 6;
        float x = c * (1 - MathF.Abs(hp % 2 - 1));
        (float r, float g, float b) = (int)hp switch
        {
            0 => (c, x, 0f),
            1 => (x, c, 0f),
            2 => (0f, c, x),
            3 => (0f, x, c),
            4 => (x, 0f, c),
            _ => (c, 0f, x),
        };
        float m = l - c / 2;
        return new Rgba(r + m, g + m, b + m, a);
    }

    public Rgba WithAlpha(float a) => new(R, G, B, a);
    public bool IsTransparent => A <= 0;
}
