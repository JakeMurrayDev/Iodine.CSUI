using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>Specifies how a box's rounded corner turns from one side into the next.</summary>
public enum CornerCurve : byte
{
    /// <summary>Specifies a quarter of a circle, which starts to bend all at once where the side ends.</summary>
    Circular,

    /// <summary>
    /// Specifies a corner that bends little by little, as those of iOS and macOS do. It starts about a quarter of the radius
    /// further out, and looks a little squarer.
    /// </summary>
    Continuous,
}

/// <summary>
/// The shape of a continuous corner, and how the scene and the shaders are told of one: by a radius below 0, so that nothing
/// sent to the GPU grows. The shader's <c>curved_sdf</c> is this shape; docs/design/drawing.md says where its numbers are from.
/// </summary>
internal static class CornerCurves
{
    /// <summary>How far from the corner a continuous one starts to bend, in radii, where the box has the room.</summary>
    public const float Reach = 1.23f;

    /// <summary>The power of the curve x^n + y^n = 1 there. A circle's is 2.</summary>
    public const float Power = 2.58f;

    /// <summary>Gives how the corners of the app on this thread turn, or <see langword="null"/> while nothing has asked for a theme.</summary>
    [ThreadStatic]
    internal static Func<CornerCurve>? OfApp;

    /// <summary>These radii as those of continuous corners. A corner that is square keeps the mark, should it be rounded later.</summary>
    public static Corners Marked(in Corners r) => new(-MathF.Abs(r.TopLeft), -MathF.Abs(r.TopRight), -MathF.Abs(r.BottomRight), -MathF.Abs(r.BottomLeft));

    /// <summary>Whether radii carry the mark of continuous corners. All four do, or none.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsMarked(in Corners r) => float.IsNegative(r.TopLeft);

    /// <summary>The radii a style gives, in device pixels. One below 0, as a transition that swings past its end leaves for a moment, is a square corner's, not the mark.</summary>
    public static Corners Scaled(in Corners r, float scale) =>
        new(MathF.Max(0, r.TopLeft * scale), MathF.Max(0, r.TopRight * scale), MathF.Max(0, r.BottomRight * scale), MathF.Max(0, r.BottomLeft * scale));

    /// <summary>How many radii a continuous corner reaches along each side, from 1, where it is part of a circle, to <see cref="Reach"/>.</summary>
    /// <param name="radius">The corner's radius.</param>
    /// <param name="room">Half of the box's shorter side.</param>
    public static float ReachOf(float radius, float room) => radius < room ? MathF.Min(room / radius, Reach) : 1;

    /// <summary>Whether a corner leaves out a point of its box.</summary>
    /// <param name="x">How far the point is from the upright side that ends in the corner.</param>
    /// <param name="y">How far it is from the level one.</param>
    /// <param name="radius">The corner's radius, below 0 for a continuous corner.</param>
    /// <param name="room">Half of the box's shorter side. A corner as round as that is part of a circle, whichever its curve.</param>
    public static bool LeavesOut(float x, float y, float radius, float room)
    {
        float r = MathF.Min(MathF.Abs(radius), room);
        float reach = radius < 0 ? MathF.Min(r * Reach, room) : r;
        if (x >= reach || y >= reach)
        {
            return false;
        }

        float u = 1 - x / reach, v = 1 - y / reach;
        if (reach <= r)
        {
            return u * u + v * v > 1;
        }

        float n = 2 + (Power - 2) * (reach / r - 1) / (Reach - 1);
        return MathF.Pow(u, n) + MathF.Pow(v, n) > 1;
    }
}
