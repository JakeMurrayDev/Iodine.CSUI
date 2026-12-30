using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Represents a point in logical pixels, or in device pixels inside the scene.</summary>
/// <param name="X">The horizontal coordinate.</param>
/// <param name="Y">The vertical coordinate.</param>
public readonly record struct Point(float X, float Y)
{
    /// <summary>Represents the point at the origin.</summary>
    public static readonly Point Zero = new(0, 0);

    /// <summary>Adds two points, coordinate by coordinate.</summary>
    /// <param name="a">The first point.</param>
    /// <param name="b">The second point.</param>
    /// <returns>The sum of <paramref name="a"/> and <paramref name="b"/>.</returns>
    public static Point operator +(Point a, Point b) => new(a.X + b.X, a.Y + b.Y);

    /// <summary>Subtracts one point from another, coordinate by coordinate.</summary>
    /// <param name="a">The point to subtract from.</param>
    /// <param name="b">The point to subtract.</param>
    /// <returns>The difference of <paramref name="a"/> and <paramref name="b"/>.</returns>
    public static Point operator -(Point a, Point b) => new(a.X - b.X, a.Y - b.Y);

    /// <summary>Multiplies both coordinates of a point by a factor.</summary>
    /// <param name="a">The point to scale.</param>
    /// <param name="s">The factor.</param>
    /// <returns>The scaled point.</returns>
    public static Point operator *(Point a, float s) => new(a.X * s, a.Y * s);

    /// <inheritdoc />
    public override string ToString() => $"({X:0.#}, {Y:0.#})";
}

/// <summary>Represents a width and a height in logical pixels.</summary>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
public readonly record struct Size(float Width, float Height)
{
    /// <summary>Represents a size with no width and no height.</summary>
    public static readonly Size Zero = new(0, 0);

    /// <summary>Multiplies the width and the height of a size by a factor.</summary>
    /// <param name="a">The size to scale.</param>
    /// <param name="s">The factor.</param>
    /// <returns>The scaled size.</returns>
    public static Size operator *(Size a, float s) => new(a.Width * s, a.Height * s);

    /// <inheritdoc />
    public override string ToString() => $"{Width:0.#}x{Height:0.#}";
}

/// <summary>Represents an axis-aligned rectangle.</summary>
/// <remarks>It is laid out as four floats, so it maps one to one onto a WGSL <c>vec4</c>.</remarks>
/// <param name="X">The x coordinate of the left edge.</param>
/// <param name="Y">The y coordinate of the top edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct Bounds(float X, float Y, float Width, float Height)
{
    /// <summary>Represents the empty rectangle at the origin.</summary>
    public static readonly Bounds Empty = new(0, 0, 0, 0);

    /// <summary>Represents a content mask that clips nothing.</summary>
    public static readonly Bounds Infinite = new(-1e7f, -1e7f, 2e7f, 2e7f);

    /// <summary>Initializes a new instance of the <see cref="Bounds"/> record.</summary>
    /// <param name="origin">The top-left corner.</param>
    /// <param name="size">The width and the height.</param>
    public Bounds(Point origin, Size size) : this(origin.X, origin.Y, size.Width, size.Height) { }

    /// <summary>Gets the x coordinate of the right edge.</summary>
    /// <value>The sum of <see cref="X"/> and <see cref="Width"/>.</value>
    public float Right => X + Width;

    /// <summary>Gets the y coordinate of the bottom edge.</summary>
    /// <value>The sum of <see cref="Y"/> and <see cref="Height"/>.</value>
    public float Bottom => Y + Height;

    /// <summary>Gets the top-left corner.</summary>
    /// <value>The point at <see cref="X"/> and <see cref="Y"/>.</value>
    public Point Origin => new(X, Y);

    /// <summary>Gets the width and the height.</summary>
    /// <value>The size of the rectangle.</value>
    public Size Size => new(Width, Height);

    /// <summary>Gets a value indicating whether the rectangle has no area.</summary>
    /// <value><see langword="true"/> if the width or the height is zero or less; otherwise, <see langword="false"/>.</value>
    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>Determines whether a point lies inside the rectangle.</summary>
    /// <remarks>The left and top edges are inside; the right and bottom edges are outside.</remarks>
    /// <param name="p">The point to test.</param>
    /// <returns><see langword="true"/> if <paramref name="p"/> lies inside; otherwise, <see langword="false"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(Point p) => p.X >= X && p.Y >= Y && p.X < X + Width && p.Y < Y + Height;

    /// <summary>Determines whether another rectangle lies wholly inside this one, to within a hundredth of a pixel.</summary>
    /// <param name="o">The rectangle to test.</param>
    /// <returns><see langword="true"/> if <paramref name="o"/> lies wholly inside; otherwise, <see langword="false"/>.</returns>
    public bool Contains(in Bounds o) => o.X >= X - 0.01f && o.Y >= Y - 0.01f && o.Right <= Right + 0.01f && o.Bottom <= Bottom + 0.01f;

    /// <summary>Returns the part of this rectangle that another one overlaps.</summary>
    /// <param name="o">The other rectangle.</param>
    /// <returns>The overlap, or <see cref="Empty"/> if the two don't overlap.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Bounds Intersect(in Bounds o)
    {
        float x0 = MathF.Max(X, o.X), y0 = MathF.Max(Y, o.Y);
        float x1 = MathF.Min(Right, o.Right), y1 = MathF.Min(Bottom, o.Bottom);
        return x1 <= x0 || y1 <= y0 ? Empty : new Bounds(x0, y0, x1 - x0, y1 - y0);
    }

    /// <summary>Returns the smallest rectangle that contains both this one and another.</summary>
    /// <remarks>An empty rectangle contributes nothing.</remarks>
    /// <param name="o">The other rectangle.</param>
    /// <returns>The smallest rectangle containing both.</returns>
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

    /// <summary>Determines whether this rectangle and another overlap.</summary>
    /// <param name="o">The other rectangle.</param>
    /// <returns><see langword="true"/> if both have an area and they overlap; otherwise, <see langword="false"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Intersects(in Bounds o) => X < o.Right && o.X < Right && Y < o.Bottom && o.Y < Bottom && !IsEmpty && !o.IsEmpty;

    /// <summary>Returns the rectangle moved by an offset.</summary>
    /// <param name="d">The offset.</param>
    /// <returns>The moved rectangle, the same size.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Bounds Offset(Point d) => new(X + d.X, Y + d.Y, Width, Height);

    /// <summary>Returns the rectangle shrunk by a distance on every side.</summary>
    /// <param name="d">The distance to move each edge inward.</param>
    /// <returns>The shrunk rectangle.</returns>
    public Bounds Inset(float d) => new(X + d, Y + d, Width - 2 * d, Height - 2 * d);

    /// <summary>Returns the rectangle grown by a distance on every side.</summary>
    /// <param name="d">The distance to move each edge outward.</param>
    /// <returns>The grown rectangle.</returns>
    public Bounds Dilate(float d) => new(X - d, Y - d, Width + 2 * d, Height + 2 * d);

    /// <summary>Returns the rectangle with its position and size multiplied by a factor.</summary>
    /// <param name="s">The factor.</param>
    /// <returns>The scaled rectangle.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Bounds Scale(float s) => new(X * s, Y * s, Width * s, Height * s);

    /// <inheritdoc />
    public override string ToString() => $"[{X:0.#},{Y:0.#} {Width:0.#}x{Height:0.#}]";
}

/// <summary>Represents a value for each side of a box, such as its padding, margin or border widths.</summary>
/// <remarks>The order matches CSS: top, right, bottom, left.</remarks>
/// <param name="Top">The value for the top side.</param>
/// <param name="Right">The value for the right side.</param>
/// <param name="Bottom">The value for the bottom side.</param>
/// <param name="Left">The value for the left side.</param>
[StructLayout(LayoutKind.Sequential)]
public record struct Edges(float Top, float Right, float Bottom, float Left)
{
    /// <summary>Represents zero on every side.</summary>
    public static readonly Edges Zero = default;

    /// <summary>Creates edges with the same value on every side.</summary>
    /// <param name="v">The value for every side.</param>
    /// <returns>The edges.</returns>
    public static Edges All(float v) => new(v, v, v, v);

    /// <summary>Creates edges with one value for the top and bottom and another for the left and right.</summary>
    /// <param name="vertical">The value for the top and the bottom.</param>
    /// <param name="horizontal">The value for the left and the right.</param>
    /// <returns>The edges.</returns>
    public static Edges Symmetric(float vertical, float horizontal) => new(vertical, horizontal, vertical, horizontal);

    /// <summary>Gets the sum of the left and right values.</summary>
    /// <value>The left value plus the right value.</value>
    public readonly float Horizontal => Left + Right;

    /// <summary>Gets the sum of the top and bottom values.</summary>
    /// <value>The top value plus the bottom value.</value>
    public readonly float Vertical => Top + Bottom;

    /// <summary>Gets a value indicating whether every side is zero.</summary>
    /// <value><see langword="true"/> if every side is zero; otherwise, <see langword="false"/>.</value>
    public readonly bool IsZero => Top == 0 && Right == 0 && Bottom == 0 && Left == 0;

    /// <summary>Returns the edges with every side multiplied by a factor.</summary>
    /// <param name="s">The factor.</param>
    /// <returns>The scaled edges.</returns>
    public readonly Edges Scale(float s) => new(Top * s, Right * s, Bottom * s, Left * s);
}

/// <summary>Represents a value for each corner of a box, such as its corner radii.</summary>
/// <param name="TopLeft">The value for the top-left corner.</param>
/// <param name="TopRight">The value for the top-right corner.</param>
/// <param name="BottomRight">The value for the bottom-right corner.</param>
/// <param name="BottomLeft">The value for the bottom-left corner.</param>
[StructLayout(LayoutKind.Sequential)]
public record struct Corners(float TopLeft, float TopRight, float BottomRight, float BottomLeft)
{
    /// <summary>Creates corners with the same value at every corner.</summary>
    /// <param name="v">The value for every corner.</param>
    /// <returns>The corners.</returns>
    public static Corners All(float v) => new(v, v, v, v);

    /// <summary>Returns the corners with every value multiplied by a factor.</summary>
    /// <param name="s">The factor.</param>
    /// <returns>The scaled corners.</returns>
    public readonly Corners Scale(float s) => new(TopLeft * s, TopRight * s, BottomRight * s, BottomLeft * s);

    /// <summary>Gets a value indicating whether every corner is zero.</summary>
    /// <value><see langword="true"/> if every corner is zero; otherwise, <see langword="false"/>.</value>
    public readonly bool IsZero => TopLeft == 0 && TopRight == 0 && BottomRight == 0 && BottomLeft == 0;
}

/// <summary>Represents a color that isn't premultiplied, with a float for each channel.</summary>
/// <remarks>
/// <para>The channels hold sRGB-encoded values: from 0 to 1 for the colors sRGB has, which every window shows.</para>
/// <para>A channel below 0 or above 1 is a color sRGB doesn't have, as in extended sRGB: a stronger one, from
/// <see cref="P3"/>, or one brighter than white, from <see cref="Brighten"/>. A window shows them if it asked for them
/// with its <see cref="ColorRange"/>, as far as its screen can.</para>
/// </remarks>
/// <param name="R">The red channel.</param>
/// <param name="G">The green channel.</param>
/// <param name="B">The blue channel.</param>
/// <param name="A">The alpha channel: 0 is transparent, 1 opaque.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct Rgba(float R, float G, float B, float A)
{
    /// <summary>Represents a fully transparent color.</summary>
    public static readonly Rgba Transparent = new(0, 0, 0, 0);

    /// <summary>Represents opaque white.</summary>
    public static readonly Rgba White = new(1, 1, 1, 1);

    /// <summary>Represents opaque black.</summary>
    public static readonly Rgba Black = new(0, 0, 0, 1);

    /// <summary>Creates a color from a 24-bit RGB value, such as <c>0x3D8BFD</c>.</summary>
    /// <param name="rgb">The red, green and blue channels, 8 bits each, red highest.</param>
    /// <param name="alpha">The alpha channel, from 0 to 1.</param>
    /// <returns>The color.</returns>
    public static Rgba Hex(uint rgb, float alpha = 1f) =>
        new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, alpha);

    /// <summary>Creates a color from its hue, saturation and lightness.</summary>
    /// <param name="h">The hue, from 0 to 1; a value outside that range wraps around.</param>
    /// <param name="s">The saturation, from 0 to 1.</param>
    /// <param name="l">The lightness, from 0 to 1.</param>
    /// <param name="a">The alpha channel, from 0 to 1.</param>
    /// <returns>The color.</returns>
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

    /// <summary>Creates a color from its channels in Display P3, which has stronger reds and greens than sRGB.</summary>
    /// <param name="r">The red channel in Display P3, from 0 to 1.</param>
    /// <param name="g">The green channel in Display P3, from 0 to 1.</param>
    /// <param name="b">The blue channel in Display P3, from 0 to 1.</param>
    /// <param name="a">The alpha channel, from 0 to 1.</param>
    /// <returns>The same color in sRGB's terms: a channel is below 0 or above 1 if sRGB doesn't have the color.</returns>
    /// <remarks>
    /// Where a window or its screen can't show the color, it shows the one sRGB has nearest to it: <c>P3(1, 0, 0)</c> is
    /// then the red of <c>Hex(0xFF0000)</c>.
    /// </remarks>
    public static Rgba P3(float r, float g, float b, float a = 1f) => WideColor.FromP3(r, g, b, a);

    /// <summary>Returns the color at another brightness, as if more or less light shone on it.</summary>
    /// <param name="times">How many times as bright: 1 is the color as it is, 2 twice the light, 0 black.</param>
    /// <returns>The color with every channel's light multiplied by <paramref name="times"/>, and its alpha as it was.</returns>
    /// <remarks>
    /// White made brighter is brighter than anything in the interface. A window whose <see cref="ColorRange"/> is
    /// <see cref="ColorRange.High"/> shows it so, up to the screen's headroom at that moment: a color past that is dimmed
    /// until it fits, and keeps its hue. In a <see cref="ColorRange.Standard"/> window each channel stops at 1.
    /// </remarks>
    public Rgba Brighten(float times) => WideColor.Scale(this, times);

    /// <summary>Returns the color with another alpha.</summary>
    /// <param name="a">The new alpha channel, from 0 to 1.</param>
    /// <returns>The color with <paramref name="a"/> as its alpha.</returns>
    public Rgba WithAlpha(float a) => new(R, G, B, a);

    /// <summary>Gets a value indicating whether the color is fully transparent.</summary>
    /// <value><see langword="true"/> if the alpha is zero or less; otherwise, <see langword="false"/>.</value>
    public bool IsTransparent => A <= 0;

    /// <summary>Whether sRGB doesn't have the color, by more than an 8-bit channel tells apart.</summary>
    internal bool IsWide
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => MathF.Min(R, MathF.Min(G, B)) < -Rounding || MathF.Max(R, MathF.Max(G, B)) > 1 + Rounding;
    }

    const float Rounding = 0.5f / 255;

    /// <summary>
    /// The color at 8 bits a channel, red in the lowest byte, in sRGB if that has it. If not, <paramref name="wide"/>
    /// says so, and the 32 bits are <see cref="WideColor"/>'s.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal uint Pack(out bool wide) =>
        (wide = IsWide) ? WideColor.Pack(this) : Byte(R) | (uint)Byte(G) << 8 | (uint)Byte(B) << 16 | (uint)Byte(A) << 24;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static byte Byte(float v) => (byte)MathF.Round(Math.Clamp(float.IsNaN(v) ? 0 : v, 0, 1) * 255);

    /// <summary>The color <see cref="Pack"/> made <paramref name="c"/> and <paramref name="wide"/> from.</summary>
    internal static Rgba Unpack(uint c, bool wide) =>
        wide ? WideColor.Unpack(c) : new((c & 0xFF) / 255f, (c >> 8 & 0xFF) / 255f, (c >> 16 & 0xFF) / 255f, (c >> 24) / 255f);
}
