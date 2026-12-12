using System.Globalization;
using System.Numerics;

using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

public enum FillRule : byte { NonZero, EvenOdd }
public enum LineCap : byte { Butt, Round, Square }
public enum LineJoin : byte { Miter, Round, Bevel }

/// <summary>How a path's outline is stroked: its width (in the path's units), its ends and its corners.</summary>
public readonly record struct StrokeStyle(float Width, LineCap Cap = LineCap.Butt, LineJoin Join = LineJoin.Miter, float MiterLimit = 4);

internal enum PathVerb : byte { Move, Line, Quad, Cubic, Close }

/// <summary>
/// An immutable vector outline: subpaths of lines, quadratic and cubic Béziers (arcs become cubics). Build one
/// with <see cref="PathBuilder"/> or parse SVG path data with <see cref="Parse"/>. Drawn by rasterizing it into
/// the coverage atlas once per size and rotation, then drawing that like a glyph. Equal by content, so a path
/// built again each paint finds the coverage rasterized for an equal one.
/// </summary>
public sealed class VectorPath : IEquatable<VectorPath>
{
    int _hash;   // 0 until first asked for
    internal readonly PathVerb[] Verbs;
    internal readonly float[] Points;   // x, y pairs; each verb takes 1 (move, line), 2 (quad) or 3 (cubic) points, close none
    /// <summary>The box around its points (control points included), in its own units.</summary>
    public Bounds Bounds { get; }

    internal VectorPath(PathVerb[] verbs, float[] points)
    {
        Verbs = verbs;
        Points = points;
        if (points.Length == 0) { Bounds = Bounds.Empty; return; }
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        for (int i = 0; i < points.Length; i += 2)
        {
            minX = MathF.Min(minX, points[i]); maxX = MathF.Max(maxX, points[i]);
            minY = MathF.Min(minY, points[i + 1]); maxY = MathF.Max(maxY, points[i + 1]);
        }
        Bounds = new Bounds(minX, minY, maxX - minX, maxY - minY);
    }

    public bool IsEmpty => Verbs.Length == 0;

    /// <summary>
    /// The box around the outline itself, in its own units: the end points and how far each curve reaches
    /// between them, not its control points. SVG's bounding box, which <c>objectBoundingBox</c> units are of.
    /// </summary>
    public Bounds GeometryBounds()
    {
        if (Points.Length == 0)
        {
            return Bounds.Empty;
        }

        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        void Add(Vector2 v) { min = Vector2.Min(min, v); max = Vector2.Max(max, v); }
        Vector2 P(int i) => new(Points[i], Points[i + 1]);
        var last = Vector2.Zero;
        int p = 0;
        Span<float> roots = stackalloc float[2];
        foreach (var verb in Verbs)
        {
            switch (verb)
            {
                case PathVerb.Move:
                case PathVerb.Line:
                    last = P(p); Add(last); p += 2; break;
                case PathVerb.Quad:
                    {
                        Vector2 c = P(p), e = P(p + 2);
                        Add(e);
                        // Where B'(t) = 0 on each axis: t = (p0 - c) / (p0 - 2c + e).
                        for (int axis = 0; axis < 2; axis++)
                        {
                            float a0 = last[axis], a1 = c[axis], a2 = e[axis], den = a0 - 2 * a1 + a2;
                            if (den == 0)
                            {
                                continue;
                            }

                            float t = (a0 - a1) / den;
                            if (t > 0 && t < 1)
                            {
                                Add(Vector2.Lerp(Vector2.Lerp(last, c, t), Vector2.Lerp(c, e, t), t));
                            }
                        }
                        last = e; p += 4; break;
                    }
                case PathVerb.Cubic:
                    {
                        Vector2 c1 = P(p), c2 = P(p + 2), e = P(p + 4);
                        Add(e);
                        // B'(t)/3 = a t² + b t + c on each axis.
                        for (int axis = 0; axis < 2; axis++)
                        {
                            float p0 = last[axis], p1 = c1[axis], p2 = c2[axis], p3 = e[axis];
                            float a = -p0 + 3 * p1 - 3 * p2 + p3, b = 2 * (p0 - 2 * p1 + p2), cc = p1 - p0;
                            int n = 0;
                            if (MathF.Abs(a) < 1e-12f)
                            {
                                if (b != 0)
                                {
                                    roots[n++] = -cc / b;
                                }
                            }
                            else
                            {
                                float disc = b * b - 4 * a * cc;
                                if (disc >= 0)
                                {
                                    float sq = MathF.Sqrt(disc);
                                    roots[n++] = (-b + sq) / (2 * a);
                                    roots[n++] = (-b - sq) / (2 * a);
                                }
                            }
                            for (int k = 0; k < n; k++)
                            {
                                float t = roots[k], u = 1 - t;
                                if (t > 0 && t < 1)
                                {
                                    Add(u * u * u * last + 3 * u * u * t * c1 + 3 * u * t * t * c2 + t * t * t * e);
                                }
                            }
                        }
                        last = e; p += 6; break;
                    }
            }
        }
        return new Bounds(min.X, min.Y, max.X - min.X, max.Y - min.Y);
    }

    /// <summary>Parse SVG path data (the <c>d</c> attribute): M, L, H, V, C, S, Q, T, A and Z, absolute and relative.</summary>
    public static VectorPath Parse(string data)
    {
        var b = new PathBuilder();
        b.AppendSvg(data);
        return b.ToPath();
    }

    /// <summary>The path with every point moved through <paramref name="m"/>.</summary>
    public VectorPath Transformed(in Matrix3x2 m)
    {
        var pts = new float[Points.Length];
        for (int i = 0; i < pts.Length; i += 2)
        {
            var v = Vector2.Transform(new Vector2(Points[i], Points[i + 1]), m);
            pts[i] = v.X;
            pts[i + 1] = v.Y;
        }
        return new VectorPath(Verbs, pts);
    }

    public bool Equals(VectorPath? other) =>
        ReferenceEquals(this, other)
        || (other is not null && GetHashCode() == other.GetHashCode()
            && Verbs.AsSpan().SequenceEqual(other.Verbs) && Points.AsSpan().SequenceEqual(other.Points));

    public override bool Equals(object? obj) => Equals(obj as VectorPath);

    public override int GetHashCode()
    {
        if (_hash != 0)
        {
            return _hash;
        }

        var h = new HashCode();
        h.AddBytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(Verbs.AsSpan()));
        h.AddBytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(Points.AsSpan()));
        int v = h.ToHashCode();
        return _hash = v == 0 ? 1 : v;
    }
}

/// <summary>Builds a <see cref="Path"/>: subpaths of lines and curves, and common shapes.</summary>
public sealed class PathBuilder
{
    readonly List<PathVerb> _verbs = new();
    readonly List<float> _points = new();
    float _x, _y, _sx, _sy;
    bool _open;

    public PathBuilder MoveTo(float x, float y)
    {
        _verbs.Add(PathVerb.Move);
        _points.Add(x); _points.Add(y);
        _x = _sx = x; _y = _sy = y;
        _open = true;
        return this;
    }

    void Ensure()
    {
        if (!_open)
        {
            MoveTo(_x, _y);
        }
    }

    public PathBuilder LineTo(float x, float y)
    {
        Ensure();
        _verbs.Add(PathVerb.Line);
        _points.Add(x); _points.Add(y);
        _x = x; _y = y;
        return this;
    }

    public PathBuilder QuadTo(float cx, float cy, float x, float y)
    {
        Ensure();
        _verbs.Add(PathVerb.Quad);
        _points.Add(cx); _points.Add(cy); _points.Add(x); _points.Add(y);
        _x = x; _y = y;
        return this;
    }

    public PathBuilder CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y)
    {
        Ensure();
        _verbs.Add(PathVerb.Cubic);
        _points.Add(c1x); _points.Add(c1y); _points.Add(c2x); _points.Add(c2y); _points.Add(x); _points.Add(y);
        _x = x; _y = y;
        return this;
    }

    /// <summary>
    /// An elliptical arc to (<paramref name="x"/>, <paramref name="y"/>), as SVG's <c>A</c>: radii, the ellipse's
    /// rotation in degrees, and which of the four candidate arcs (large, clockwise). Drawn as cubics.
    /// </summary>
    public PathBuilder ArcTo(float rx, float ry, float rotation, bool largeArc, bool sweep, float x, float y)
    {
        Ensure();
        float x0 = _x, y0 = _y;
        if (x0 == x && y0 == y)
        {
            return this;
        }

        rx = MathF.Abs(rx); ry = MathF.Abs(ry);
        if (rx == 0 || ry == 0)
        {
            return LineTo(x, y);
        }
        // SVG's endpoint-to-centre conversion (SVG 1.1, appendix F.6.5).
        float phi = rotation * MathF.PI / 180f, cos = MathF.Cos(phi), sin = MathF.Sin(phi);
        float dx2 = (x0 - x) / 2, dy2 = (y0 - y) / 2;
        float x1p = cos * dx2 + sin * dy2, y1p = -sin * dx2 + cos * dy2;
        float lambda = x1p * x1p / (rx * rx) + y1p * y1p / (ry * ry);
        if (lambda > 1) { float k = MathF.Sqrt(lambda); rx *= k; ry *= k; }
        float num = rx * rx * ry * ry - rx * rx * y1p * y1p - ry * ry * x1p * x1p;
        float den = rx * rx * y1p * y1p + ry * ry * x1p * x1p;
        float coef = MathF.Sqrt(MathF.Max(0, num / den)) * (largeArc == sweep ? -1 : 1);
        float cxp = coef * rx * y1p / ry, cyp = -coef * ry * x1p / rx;
        float cx = cos * cxp - sin * cyp + (x0 + x) / 2, cy = sin * cxp + cos * cyp + (y0 + y) / 2;
        float theta = Angle(1, 0, (x1p - cxp) / rx, (y1p - cyp) / ry);
        float delta = Angle((x1p - cxp) / rx, (y1p - cyp) / ry, (-x1p - cxp) / rx, (-y1p - cyp) / ry);
        if (!sweep && delta > 0)
        {
            delta -= 2 * MathF.PI;
        }
        else if (sweep && delta < 0)
        {
            delta += 2 * MathF.PI;
        }

        int n = Math.Max(1, (int)MathF.Ceiling(MathF.Abs(delta) / (MathF.PI / 2) - 0.001f));
        float step = delta / n;
        float t = 4f / 3f * MathF.Tan(step / 4);
        for (int i = 0; i < n; i++)
        {
            float a0 = theta + i * step, a1 = a0 + step;
            float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0), c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);
            float ex = c1, ey = s1;
            float p1x = c0 - t * s0, p1y = s0 + t * c0;
            float p2x = c1 + t * s1, p2y = s1 - t * c1;
            (float, float) Map(float ux, float uy) => (cos * rx * ux - sin * ry * uy + cx, sin * rx * ux + cos * ry * uy + cy);
            var (ax, ay) = Map(p1x, p1y);
            var (bx, by) = Map(p2x, p2y);
            var (fx, fy) = i == n - 1 ? (x, y) : Map(ex, ey);
            CubicTo(ax, ay, bx, by, fx, fy);
        }
        return this;
    }

    static float Angle(float ux, float uy, float vx, float vy) =>
        MathF.Atan2(ux * vy - uy * vx, ux * vx + uy * vy);

    public PathBuilder Close()
    {
        if (!_open)
        {
            return this;
        }

        _verbs.Add(PathVerb.Close);
        _x = _sx; _y = _sy;
        _open = false;
        return this;
    }

    public PathBuilder AddRect(Bounds r) => MoveTo(r.X, r.Y).LineTo(r.Right, r.Y).LineTo(r.Right, r.Bottom).LineTo(r.X, r.Bottom).Close();

    /// <summary>A rounded rectangle, its corner radii clamped to half its sides.</summary>
    public PathBuilder AddRoundedRect(Bounds r, Corners radii)
    {
        float m = MathF.Min(r.Width, r.Height) / 2;
        float tl = MathF.Min(radii.TopLeft, m), tr = MathF.Min(radii.TopRight, m), br = MathF.Min(radii.BottomRight, m), bl = MathF.Min(radii.BottomLeft, m);
        MoveTo(r.X + tl, r.Y).LineTo(r.Right - tr, r.Y);
        if (tr > 0)
        {
            ArcTo(tr, tr, 0, false, true, r.Right, r.Y + tr);
        }

        LineTo(r.Right, r.Bottom - br);
        if (br > 0)
        {
            ArcTo(br, br, 0, false, true, r.Right - br, r.Bottom);
        }

        LineTo(r.X + bl, r.Bottom);
        if (bl > 0)
        {
            ArcTo(bl, bl, 0, false, true, r.X, r.Bottom - bl);
        }

        LineTo(r.X, r.Y + tl);
        if (tl > 0)
        {
            ArcTo(tl, tl, 0, false, true, r.X + tl, r.Y);
        }

        return Close();
    }

    public PathBuilder AddEllipse(float cx, float cy, float rx, float ry) =>
        MoveTo(cx + rx, cy).ArcTo(rx, ry, 0, false, true, cx - rx, cy).ArcTo(rx, ry, 0, false, true, cx + rx, cy).Close();

    public PathBuilder AddCircle(float cx, float cy, float r) => AddEllipse(cx, cy, r, r);

    public VectorPath ToPath() => new(_verbs.ToArray(), _points.ToArray());

    /// <summary>Append SVG path data.</summary>
    public PathBuilder AppendSvg(ReadOnlySpan<char> d)
    {
        int i = 0;
        char cmd = ' ';
        float lastCx = 0, lastCy = 0;   // the previous curve's last control point, for S and T
        char lastCmd = ' ';
        while (true)
        {
            SkipSeparators(d, ref i);
            if (i >= d.Length)
            {
                break;
            }

            char c = d[i];
            if (char.IsLetter(c)) { cmd = c; i++; }
            else if (cmd == ' ')
            {
                throw new FormatException("Iodine: Path data must start with a command.");
            }

            bool rel = char.IsLower(cmd);
            float ox = rel ? _x : 0, oy = rel ? _y : 0;
            switch (char.ToUpperInvariant(cmd))
            {
                case 'M':
                    MoveTo(ox + Number(d, ref i), oy + Number(d, ref i));
                    cmd = rel ? 'l' : 'L';   // further pairs are lines
                    break;
                case 'L': LineTo(ox + Number(d, ref i), oy + Number(d, ref i)); break;
                case 'H': LineTo(ox + Number(d, ref i), _y); break;
                case 'V': LineTo(_x, oy + Number(d, ref i)); break;
                case 'C':
                    {
                        float x1 = ox + Number(d, ref i), y1 = oy + Number(d, ref i);
                        float x2 = ox + Number(d, ref i), y2 = oy + Number(d, ref i);
                        CubicTo(x1, y1, x2, y2, ox + Number(d, ref i), oy + Number(d, ref i));
                        lastCx = x2; lastCy = y2;
                        break;
                    }
                case 'S':
                    {
                        bool smooth = char.ToUpperInvariant(lastCmd) is 'C' or 'S';
                        float x1 = smooth ? 2 * _x - lastCx : _x, y1 = smooth ? 2 * _y - lastCy : _y;
                        float x2 = ox + Number(d, ref i), y2 = oy + Number(d, ref i);
                        CubicTo(x1, y1, x2, y2, ox + Number(d, ref i), oy + Number(d, ref i));
                        lastCx = x2; lastCy = y2;
                        break;
                    }
                case 'Q':
                    {
                        float x1 = ox + Number(d, ref i), y1 = oy + Number(d, ref i);
                        QuadTo(x1, y1, ox + Number(d, ref i), oy + Number(d, ref i));
                        lastCx = x1; lastCy = y1;
                        break;
                    }
                case 'T':
                    {
                        bool smooth = char.ToUpperInvariant(lastCmd) is 'Q' or 'T';
                        float x1 = smooth ? 2 * _x - lastCx : _x, y1 = smooth ? 2 * _y - lastCy : _y;
                        QuadTo(x1, y1, ox + Number(d, ref i), oy + Number(d, ref i));
                        lastCx = x1; lastCy = y1;
                        break;
                    }
                case 'A':
                    {
                        float rx = Number(d, ref i), ry = Number(d, ref i), rot = Number(d, ref i);
                        bool large = Flag(d, ref i), sweep = Flag(d, ref i);
                        ArcTo(rx, ry, rot, large, sweep, ox + Number(d, ref i), oy + Number(d, ref i));
                        break;
                    }
                case 'Z': Close(); break;
                default: throw new FormatException($"Iodine: Unknown path command '{cmd}'.");
            }
            lastCmd = cmd;
        }
        return this;
    }

    static void SkipSeparators(ReadOnlySpan<char> d, ref int i)
    {
        while (i < d.Length && (char.IsWhiteSpace(d[i]) || d[i] == ','))
        {
            i++;
        }
    }

    static bool Flag(ReadOnlySpan<char> d, ref int i)
    {
        SkipSeparators(d, ref i);
        if (i >= d.Length || (d[i] != '0' && d[i] != '1'))
        {
            throw new FormatException("Iodine: Expected an arc flag.");
        }

        return d[i++] == '1';
    }

    static float Number(ReadOnlySpan<char> d, ref int i)
    {
        SkipSeparators(d, ref i);
        int start = i;
        if (i < d.Length && (d[i] == '+' || d[i] == '-'))
        {
            i++;
        }

        bool dot = false;
        while (i < d.Length && (char.IsDigit(d[i]) || (d[i] == '.' && !dot))) { if (d[i] == '.') { dot = true; } i++; }
        if (i < d.Length && (d[i] == 'e' || d[i] == 'E'))
        {
            i++;
            if (i < d.Length && (d[i] == '+' || d[i] == '-'))
            {
                i++;
            }

            while (i < d.Length && char.IsDigit(d[i]))
            {
                i++;
            }
        }
        if (i == start)
        {
            throw new FormatException("Iodine: Expected a number in path data.");
        }

        return float.Parse(d[start..i], NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// Paths rasterized for drawing: each path, at each size, rotation and quarter-pixel offset, filled or stroked,
/// becomes coverage in the text system's atlas once, and then draws as a tinted sprite like a glyph (a large
/// one as several, in pieces of at most <see cref="Piece"/> px a side). Strokes are turned into outlines first:
/// a quad per segment, a wedge or disc per join, a cap per open end, all wound the same way so that, filled by
/// the non-zero rule, they union. When the atlas fills it is emptied, and what is still drawn is rasterized
/// again.
/// </summary>
public sealed class PathCache
{
    const int Variants = 4;   // quarter-pixel offsets in each direction
    /// <summary>The largest side of one atlas tile; larger coverage is cut into pieces this size.</summary>
    public const int Piece = 256;
    readonly TextSystem _text;
    readonly Dictionary<Key, (int Start, int Count)> _entries = new();
    readonly List<AtlasTile> _pieces = new();
    GlyphRasterizer _raster = new();                     // what Emit and Stroke draw into: the shape's, or for a while _clipRaster
    readonly GlyphRasterizer _clipRaster = new();        // an SVG clip's or mask's outlines
    byte[] _union = [], _one = [];                       // a clip's coverage, and one outline's
    float[] _maskLum = [];                               // a mask's luminance times alpha, a float a pixel
    readonly float[] _maskLut = new float[512];          // a mask gradient's luminance times alpha, and alpha, at 256 positions
    readonly List<Vector2> _poly = new();
    readonly List<(int Start, int Count, bool Closed)> _subpaths = new();
    readonly List<Vector2> _flat = new();

    readonly record struct Key(VectorPath Path, float M11, float M12, float M21, float M22, int Fx, int Fy, StrokeStyle Stroke, FillRule Rule, SvgClip? Clip, Rgba Current);

    internal PathCache(TextSystem text) => _text = text;

    /// <summary>The text system it belongs to (whose fonts SVG text is shaped with).</summary>
    internal TextSystem Text => _text;

    /// <summary>How many (path, transform, paint) entries are cached.</summary>
    public int TileCount => _entries.Count;

    /// <summary>Forget every entry (the atlas was emptied).</summary>
    internal void Clear()
    {
        _entries.Clear();
        _pieces.Clear();
    }

    /// <summary>
    /// Draw <paramref name="path"/>, moved to device px through <paramref name="toDevice"/>: filled by
    /// <paramref name="rule"/>, or stroked when <paramref name="stroke"/> has a width (in the path's units).
    /// With a <paramref name="gradient"/> (from <see cref="Scene.AddGradient(in GradientPrim, ReadOnlySpan{GradientStop})"/>,
    /// mapping device px to its space), the path is painted with it, and <paramref name="color"/>'s alpha is its opacity.
    /// An SVG <paramref name="clip"/> (in the path's units) clips and masks its coverage, with <paramref name="current"/>
    /// as <c>currentColor</c> in what a mask draws.
    /// </summary>
    public void Paint(Scene scene, VectorPath path, in Matrix3x2 toDevice, Rgba color, in Bounds mask, FillRule rule = FillRule.NonZero,
        StrokeStyle stroke = default, uint gradient = 0, SvgClip? clip = null, Rgba current = default)
    {
        if (path.IsEmpty || color.IsTransparent)
        {
            return;
        }

        float tx = toDevice.M31, ty = toDevice.M32;
        float ix = MathF.Floor(tx), iy = MathF.Floor(ty);
        int fx = (int)((tx - ix) * Variants), fy = (int)((ty - iy) * Variants);
        // A mask drawn in currentColor gives coverage that differs with it; otherwise one entry serves every colour.
        if (clip is not { UsesCurrentColor: true })
        {
            current = default;
        }

        var key = new Key(path, toDevice.M11, toDevice.M12, toDevice.M21, toDevice.M22, fx, fy, stroke, rule, clip, current);
        if (!_entries.TryGetValue(key, out var entry))
        {
            var m = toDevice;
            m.M31 = fx / (float)Variants;
            m.M32 = fy / (float)Variants;
            entry = Rasterize(path, m, rule, stroke, clip, current);
            _entries.Add(key, entry);
        }
        for (int i = entry.Start; i < entry.Start + entry.Count; i++)
        {
            var tile = _pieces[i];
            var b = new Bounds(ix + tile.OffsetX, iy + tile.OffsetY, tile.Width, tile.Height);
            if (!b.Intersects(mask))
            {
                continue;
            }

            scene.InsertSprite(new SpritePrim
            {
                Bounds = b,
                ContentMask = mask,
                Color = color,
                UvOrigin = tile.UvOrigin,
                UvSize = tile.UvSize,
                Texture = SpritePrim.PathCoverage | gradient,
            });
        }
    }

    /// <summary>Rasterize into one or more atlas pieces; returns where they sit in <see cref="_pieces"/>.</summary>
    (int Start, int Count) Rasterize(VectorPath path, in Matrix3x2 m, FillRule rule, StrokeStyle stroke, SvgClip? clip, Rgba current)
    {
        var r = _raster;
        r.BeginPath();
        if (stroke.Width > 0)
        {
            Flatten(path, m);
            float scale = MathF.Sqrt(MathF.Abs(m.GetDeterminant()));
            Stroke(stroke with { Width = stroke.Width * scale });
            rule = FillRule.NonZero;
        }
        else
        {
            Emit(path, m);
        }

        if (!r.Finish())
        {
            return (0, 0);
        }

        int left = r.Left, top = r.Top, w = r.Width, h = r.Height;
        // A path as large as the atlas could never fit beside anything else: past that it is not drawn.
        if ((long)w * h > (long)_text.Atlas.Size * _text.Atlas.Size / 2)
        {
            return (0, 0);
        }

        for (int attempt = 0; ; attempt++)
        {
            int gen = _text.Atlas.Generation;
            int start = _pieces.Count;
            bool emptied = false;
            for (int y = 0; y < h && !emptied; y += Piece)
            {
                for (int x = 0; x < w && !emptied; x += Piece)
                {
                    int pw = Math.Min(Piece, w - x), ph = Math.Min(Piece, h - y);
                    var px = _text.Scratch(pw * ph);
                    r.Fill(px, left + x, top + y, pw, ph, rule == FillRule.EvenOdd);
                    if (clip is not null && !IsEmpty(px))
                    {
                        ApplyClip(clip, m, px, left + x, top + y, pw, ph, current);
                    }

                    if (IsEmpty(px))
                    {
                        continue;
                    }

                    var tile = _text.AddMono(left + x, top + y, pw, ph, px);
                    // The atlas was emptied to make room, taking this path's earlier pieces with it: start over.
                    emptied = _text.Atlas.Generation != gen;
                    if (!emptied)
                    {
                        _pieces.Add(tile);
                    }
                }
            }

            if (!emptied)
            {
                return (start, _pieces.Count - start);
            }

            if (attempt == 1)
            {
                throw new InvalidOperationException("Iodine: A path's coverage does not fit in the atlas.");
            }

            _text.ResetAtlas();
        }
    }

    static bool IsEmpty(ReadOnlySpan<byte> px) => !px.ContainsAnyExcept((byte)0);

    // ---------------------------------------------------------------- SVG clips and masks

    /// <summary>
    /// Multiply coverage <paramref name="px"/>, the window at (<paramref name="left"/>, <paramref name="top"/>) in device
    /// px, by each clip path's (the union of its outlines) and each mask's (the luminance of what it draws, inside its region).
    /// </summary>
    void ApplyClip(SvgClip clip, in Matrix3x2 m, Span<byte> px, int left, int top, int w, int h, Rgba current)
    {
        int n = w * h;
        if (_union.Length < n) { _union = new byte[n]; _one = new byte[n]; }
        var union = _union.AsSpan(0, n);
        var one = _one.AsSpan(0, n);
        foreach (var outlines in clip.Clips)
        {
            // A clip path of no outline hides everything; of one, its coverage; of more, their union.
            if (outlines.Length == 0) { px.Clear(); return; }
            Span<byte> cover = one;
            if (outlines.Length == 1)
            {
                Cover(outlines[0].Path, m, outlines[0].Rule, default, one, left, top, w, h);
            }
            else
            {
                union.Clear();
                foreach (var s in outlines)
                {
                    if (!Cover(s.Path, m, s.Rule, default, one, left, top, w, h))
                    {
                        continue;
                    }

                    for (int i = 0; i < n; i++)
                    {
                        union[i] = (byte)(union[i] + one[i] - (union[i] * one[i] + 127) / 255);
                    }
                }
                cover = union;
            }
            for (int i = 0; i < n; i++)
            {
                px[i] = (byte)((px[i] * cover[i] + 127) / 255);
            }
        }
        foreach (var (region, content) in clip.Masks)
        {
            // Source-over is linear in each premultiplied channel, and luminance is a sum of them: what the mask's
            // shapes draw, one over the next, needs only its luminance times alpha kept, one float a pixel.
            if (_maskLum.Length < n)
            {
                _maskLum = new float[n];
            }

            var lum = _maskLum.AsSpan(0, n);
            lum.Clear();
            foreach (var s in content)
            {
                if (s.Fill is { } f)
                {
                    MaskOver(lum, s, f, default, m, left, top, w, h, current);
                }

                if (s.Stroke is { } k)
                {
                    MaskOver(lum, s, k, s.StrokeStyle, m, left, top, w, h, current);
                }
            }
            if (!Cover(region, m, FillRule.NonZero, default, one, left, top, w, h)) { px.Clear(); return; }
            for (int i = 0; i < n; i++)
            {
                px[i] = (byte)(px[i] * Math.Clamp(lum[i], 0, 1) * one[i] * (1 / 255f) + 0.5f);
            }
        }
    }

    static float Luminance(Rgba c) => 0.2125f * c.R + 0.7154f * c.G + 0.0721f * c.B;

    /// <summary>Draw one of a mask's shapes over what it holds so far: its coverage times its colour's or gradient's luminance and alpha.</summary>
    void MaskOver(Span<float> lum, SvgShape s, in SvgPaint paint, StrokeStyle stroke, in Matrix3x2 m, int left, int top, int w, int h, Rgba current)
    {
        int n = w * h;
        var one = _one.AsSpan(0, n);
        if (!Cover(s.Path, m, s.Rule, stroke, one, left, top, w, h))
        {
            return;
        }

        if (paint.Gradient is not { } g)
        {
            var c = paint.Resolve(current);
            float a = c.A * (1 / 255f), l = Luminance(c) * a;
            if (a <= 0)
            {
                return;
            }

            for (int i = 0; i < n; i++)
            {
                lum[i] = l * one[i] + lum[i] * (1 - a * one[i]);
            }

            return;
        }
        if (!Matrix3x2.Invert(paint.Space * m, out var inverse))
        {
            return;
        }
        // Its luminance times alpha, and alpha, premultiplied (so they interpolate as the GPU's colours do), in a
        // table of 256 positions: within half a step of 8-bit coverage.
        var lut = _maskLut;
        float opacity = paint.Color.A;
        int count = g.StopCount;
        for (int e = 0; e < 256; e++)
        {
            float t = e / 255f;
            var c0 = g.StopColor(0, current);
            float a = c0.A * opacity, l = Luminance(c0) * a;
            for (int j = 1; j < count && t > g.StopOffset(j - 1); j++)
            {
                float o0 = g.StopOffset(j - 1), o1 = g.StopOffset(j);
                float u = Math.Clamp((t - o0) / MathF.Max(o1 - o0, 1e-6f), 0, 1);
                Rgba p0 = g.StopColor(j - 1, current), p1 = g.StopColor(j, current);
                float a0 = p0.A * opacity, a1 = p1.A * opacity;
                a = a0 + (a1 - a0) * u;
                l = Luminance(p0) * a0 + (Luminance(p1) * a1 - Luminance(p0) * a0) * u;
            }
            lut[e * 2] = l;
            lut[e * 2 + 1] = a;
        }
        // A linear gradient's position steps by a constant along a row and down a column.
        bool linear = g.IsLinear;
        var origin = Vector2.Transform(new Vector2(left + 0.5f, top + 0.5f), inverse);
        float t0 = linear ? g.Along(origin) : 0;
        float tx = linear ? g.Along(origin + new Vector2(inverse.M11, inverse.M12)) - t0 : 0;
        float ty = linear ? g.Along(origin + new Vector2(inverse.M21, inverse.M22)) - t0 : 0;
        for (int y = 0, i = 0; y < h; y++)
        {
            float row = t0 + ty * y;
            for (int x = 0; x < w; x++, i++)
            {
                if (one[i] == 0)
                {
                    continue;
                }

                float t = linear ? row + tx * x : g.Along(Vector2.Transform(new Vector2(left + x + 0.5f, top + y + 0.5f), inverse));
                int e = (int)(g.Spreads(t) * 255 + 0.5f) * 2;
                float k = one[i] * (1 / 255f);
                lum[i] = lut[e] * k + lum[i] * (1 - lut[e + 1] * k);
            }
        }
    }

    /// <summary>The coverage of an outline (filled, or stroked when <paramref name="stroke"/> has a width) in a window of device px.</summary>
    bool Cover(VectorPath path, in Matrix3x2 m, FillRule rule, StrokeStyle stroke, Span<byte> into, int left, int top, int w, int h)
    {
        // A rectangle around the whole window (a mask's region, mostly) covers all of it: nothing to rasterize.
        if (stroke.Width <= 0 && CoversWindow(path, m, left, top, w, h)) { into.Fill(255); return true; }
        var shape = _raster;
        _raster = _clipRaster;
        try
        {
            _raster.BeginPath();
            if (stroke.Width > 0)
            {
                Flatten(path, m);
                Stroke(stroke with { Width = stroke.Width * MathF.Sqrt(MathF.Abs(m.GetDeterminant())) });
                rule = FillRule.NonZero;
            }
            else
            {
                Emit(path, m);
            }

            if (!_raster.Finish()) { into.Clear(); return false; }
            _raster.Fill(into, left, top, w, h, rule == FillRule.EvenOdd);
            return true;
        }
        finally { _raster = shape; }
    }

    /// <summary>Whether <paramref name="path"/> is one rectangle, upright on the device, holding the whole window.</summary>
    static bool CoversWindow(VectorPath path, in Matrix3x2 m, int left, int top, int w, int h)
    {
        var verbs = path.Verbs;
        if (verbs.Length is < 4 or > 6 || verbs[0] != PathVerb.Move || m.M12 != 0 || m.M21 != 0)
        {
            return false;
        }

        Span<Vector2> p = stackalloc Vector2[5];
        int count = 0;
        for (int v = 0; v < verbs.Length; v++)
        {
            if (verbs[v] is PathVerb.Move or PathVerb.Line)
            {
                if (count == 5 || (v > 0 && verbs[v] == PathVerb.Move))
                {
                    return false;
                }

                p[count] = At(path.Points, count * 2, m);
                count++;
            }
            else if (verbs[v] != PathVerb.Close || v != verbs.Length - 1)
            {
                return false;
            }
        }
        if (count == 5 && p[4] == p[0])
        {
            count = 4;
        }

        if (count != 4)
        {
            return false;
        }

        for (int i = 0; i < 4; i++)
        {
            var a = p[i];
            var b = p[(i + 1) % 4];
            if ((a.X == b.X) == (a.Y == b.Y))
            {
                return false;   // each side upright or level, never a point or a slant
            }
        }
        float minX = MathF.Min(MathF.Min(p[0].X, p[1].X), MathF.Min(p[2].X, p[3].X)), maxX = MathF.Max(MathF.Max(p[0].X, p[1].X), MathF.Max(p[2].X, p[3].X));
        float minY = MathF.Min(MathF.Min(p[0].Y, p[1].Y), MathF.Min(p[2].Y, p[3].Y)), maxY = MathF.Max(MathF.Max(p[0].Y, p[1].Y), MathF.Max(p[2].Y, p[3].Y));
        return minX <= left && minY <= top && maxX >= left + w && maxY >= top + h;
    }

    void Emit(VectorPath path, in Matrix3x2 m)
    {
        var r = _raster;
        var pts = path.Points;
        int p = 0;
        foreach (var verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.Move: { var a = At(pts, p, m); r.PathMoveTo(a.X, a.Y); p += 2; break; }
                case PathVerb.Line: { var a = At(pts, p, m); r.PathLineTo(a.X, a.Y); p += 2; break; }
                case PathVerb.Quad: { var c = At(pts, p, m); var a = At(pts, p + 2, m); r.PathQuadTo(c.X, c.Y, a.X, a.Y); p += 4; break; }
                case PathVerb.Cubic:
                    {
                        var c1 = At(pts, p, m); var c2 = At(pts, p + 2, m); var a = At(pts, p + 4, m);
                        r.PathCubicTo(c1.X, c1.Y, c2.X, c2.Y, a.X, a.Y);
                        p += 6;
                        break;
                    }
                default: r.PathClose(); break;
            }
        }
    }

    static Vector2 At(float[] pts, int i, in Matrix3x2 m) => Vector2.Transform(new Vector2(pts[i], pts[i + 1]), m);

    // ---------------------------------------------------------------- strokes

    /// <summary>Turn the path into polylines in device px, curves within a twentieth of a pixel.</summary>
    void Flatten(VectorPath path, in Matrix3x2 m)
    {
        _flat.Clear();
        _subpaths.Clear();
        var pts = path.Points;
        int p = 0, start = 0;
        Vector2 cur = default;
        void End(bool closed)
        {
            if (_flat.Count - start >= 2 || (_flat.Count - start == 1 && !closed))
            {
                _subpaths.Add((start, _flat.Count - start, closed));
            }

            start = _flat.Count;
        }
        void Add(Vector2 v)
        {
            if (_flat.Count > start && Vector2.DistanceSquared(_flat[^1], v) < 1e-8f)
            {
                return;
            }

            _flat.Add(v);
        }
        foreach (var verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.Move:
                    End(false);
                    cur = At(pts, p, m); p += 2;
                    _flat.Add(cur);
                    break;
                case PathVerb.Line:
                    cur = At(pts, p, m); p += 2;
                    Add(cur);
                    break;
                case PathVerb.Quad:
                    {
                        var c = At(pts, p, m); var a = At(pts, p + 2, m); p += 4;
                        float dd = (cur - 2 * c + a).Length();
                        int n = Math.Clamp((int)MathF.Ceiling(MathF.Sqrt(dd / (4 * 0.05f))), 1, 64);
                        for (int i = 1; i <= n; i++)
                        {
                            float t = i / (float)n, mt = 1 - t;
                            Add(mt * mt * cur + 2 * mt * t * c + t * t * a);
                        }
                        cur = a;
                        break;
                    }
                case PathVerb.Cubic:
                    {
                        var c1 = At(pts, p, m); var c2 = At(pts, p + 2, m); var a = At(pts, p + 4, m); p += 6;
                        float dd = MathF.Max((cur - 2 * c1 + c2).Length(), (c1 - 2 * c2 + a).Length());
                        int n = Math.Clamp((int)MathF.Ceiling(MathF.Sqrt(0.75f * dd / 0.05f)), 1, 64);
                        for (int i = 1; i <= n; i++)
                        {
                            float t = i / (float)n, mt = 1 - t;
                            Add(mt * mt * mt * cur + 3 * mt * mt * t * c1 + 3 * mt * t * t * c2 + t * t * t * a);
                        }
                        cur = a;
                        break;
                    }
                default:
                    {
                        // A closed subpath ends where it began: drop a repeated last point.
                        if (_flat.Count - start >= 2 && Vector2.DistanceSquared(_flat[^1], _flat[start]) < 1e-8f)
                        {
                            _flat.RemoveAt(_flat.Count - 1);
                        }

                        End(true);
                        if (_flat.Count > 0) { cur = _flat[^1]; }
                        break;
                    }
            }
        }
        End(false);
    }

    void Stroke(StrokeStyle s)
    {
        float h = s.Width / 2;
        if (h <= 0)
        {
            return;
        }

        foreach (var (start, count, closed) in _subpaths)
        {
            if (count == 1)
            {
                // A lone point: round and square caps draw a dot.
                var p = _flat[start];
                if (s.Cap == LineCap.Round)
                {
                    Disc(p, h);
                }
                else if (s.Cap == LineCap.Square)
                {
                    Polygon(p + new Vector2(-h, -h), p + new Vector2(h, -h), p + new Vector2(h, h), p + new Vector2(-h, h));
                }

                continue;
            }
            int segments = closed ? count : count - 1;
            for (int i = 0; i < segments; i++)
            {
                var a = _flat[start + i];
                var b = _flat[start + (i + 1) % count];
                var n = Normal(a, b) * h;
                Polygon(a + n, b + n, b - n, a - n);
            }
            int firstJoin = closed ? 0 : 1, lastJoin = closed ? count : count - 1;
            for (int i = firstJoin; i < lastJoin; i++)
            {
                var prev = _flat[start + (i - 1 + count) % count];
                var p = _flat[start + i];
                var next = _flat[start + (i + 1) % count];
                Join(prev, p, next, h, s);
            }
            if (!closed)
            {
                Cap(_flat[start + 1], _flat[start], h, s.Cap);
                Cap(_flat[start + count - 2], _flat[start + count - 1], h, s.Cap);
            }
        }
    }

    static Vector2 Normal(Vector2 a, Vector2 b)
    {
        var d = b - a;
        float len = d.Length();
        return len < 1e-6f ? Vector2.Zero : new Vector2(-d.Y, d.X) / len;
    }

    void Join(Vector2 prev, Vector2 p, Vector2 next, float h, StrokeStyle s)
    {
        var n0 = Normal(prev, p);
        var n1 = Normal(p, next);
        float cross = (p.X - prev.X) * (next.Y - p.Y) - (p.Y - prev.Y) * (next.X - p.X);
        if (MathF.Abs(cross) < 1e-9f && Vector2.Dot(n0, n1) > 0)
        {
            return;   // straight on
        }

        if (s.Join == LineJoin.Round) { Disc(p, h); return; }
        // The outer side is the one the path turns away from.
        float side = cross > 0 ? -1 : 1;
        var a = p + n0 * h * side;
        var b = p + n1 * h * side;
        if (s.Join == LineJoin.Miter)
        {
            var bis = n0 + n1;
            float cosHalf = Vector2.Dot(Vector2.Normalize(bis), n0);
            if (bis.LengthSquared() > 1e-12f && 1 / cosHalf <= s.MiterLimit)
            {
                var tip = p + Vector2.Normalize(bis) * (h / cosHalf) * side;
                Polygon(p, a, tip, b);
                return;
            }
        }
        Polygon(p, a, b);
    }

    void Cap(Vector2 from, Vector2 end, float h, LineCap cap)
    {
        if (cap == LineCap.Butt)
        {
            return;
        }

        if (cap == LineCap.Round) { Disc(end, h); return; }
        var d = end - from;
        float len = d.Length();
        if (len < 1e-6f)
        {
            return;
        }

        d /= len;
        var n = new Vector2(-d.Y, d.X) * h;
        var e = d * h;
        Polygon(end + n, end + n + e, end - n + e, end - n);
    }

    void Disc(Vector2 c, float r)
    {
        int n = Math.Clamp((int)MathF.Ceiling(MathF.PI / MathF.Acos(MathF.Max(-1, 1 - 0.05f / MathF.Max(r, 0.05f)))), 8, 256);
        _poly.Clear();
        for (int i = 0; i < n; i++)
        {
            float t = i * 2 * MathF.PI / n;
            _poly.Add(c + new Vector2(MathF.Cos(t), MathF.Sin(t)) * r);
        }
        EmitPolygon();
    }

    void Polygon(Vector2 a, Vector2 b, Vector2 c)
    {
        _poly.Clear();
        _poly.Add(a); _poly.Add(b); _poly.Add(c);
        EmitPolygon();
    }

    void Polygon(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        _poly.Clear();
        _poly.Add(a); _poly.Add(b); _poly.Add(c); _poly.Add(d);
        EmitPolygon();
    }

    /// <summary>Add the polygon wound positively, so overlapping pieces add up instead of cancelling.</summary>
    void EmitPolygon()
    {
        float area = 0;
        for (int i = 0; i < _poly.Count; i++)
        {
            var p = _poly[i];
            var q = _poly[(i + 1) % _poly.Count];
            area += p.X * q.Y - q.X * p.Y;
        }
        if (MathF.Abs(area) < 1e-9f)
        {
            return;
        }

        var r = _raster;
        if (area > 0)
        {
            r.PathMoveTo(_poly[0].X, _poly[0].Y);
            for (int i = 1; i < _poly.Count; i++)
            {
                r.PathLineTo(_poly[i].X, _poly[i].Y);
            }
        }
        else
        {
            r.PathMoveTo(_poly[^1].X, _poly[^1].Y);
            for (int i = _poly.Count - 2; i >= 0; i--)
            {
                r.PathLineTo(_poly[i].X, _poly[i].Y);
            }
        }
        r.PathClose();
    }
}
