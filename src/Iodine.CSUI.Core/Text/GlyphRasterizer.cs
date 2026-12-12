using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI.Typography;

/// <summary>
/// Turns glyph outlines into 8-bit coverage. HarfBuzz walks the outline (applying the font's variations),
/// curves are flattened into lines within a twentieth of a pixel, and each line adds its signed area to an
/// accumulation buffer; a running sum along each row then gives every pixel's coverage. This is exact area
/// coverage for non-overlapping contours, and overlapping ones (common in variable fonts) clamp to full.
/// Reused for every glyph, so it allocates only while its buffers grow. Belongs to one thread.
/// <para>Paths use it too, through <see cref="BeginPath"/> and the px-space drawing calls: their coverage comes
/// out the same way, by the non-zero rule (clamped) or the even-odd one.</para>
/// </summary>
internal sealed unsafe class GlyphRasterizer
{
    const float Tolerance = 0.05f;   // px: how far a flattened curve may stray from the true one

    static readonly IntPtr s_funcs = CreateFuncs();
    [ThreadStatic] static GlyphRasterizer? t_current;

    float[] _lines = new float[1024];   // x0, y0, x1, y1 per line, in px (y down)
    int _lineFloats;
    float[] _acc = new float[1024];
    Matrix3x2 _m;                       // outline units to px (y down): (x, y) * m
    float _x, _y, _startX, _startY;     // pen and subpath start, px
    bool _open;                         // a subpath has started and not been closed
    float _minX, _minY, _maxX, _maxY;

    /// <summary>Whole-pixel box of the outline collected last: offset from the origin, and size.</summary>
    public int Left, Top, Width, Height;

    /// <summary>
    /// Collect a glyph's outline at <paramref name="scale"/> px per font unit, its origin moved right by
    /// <paramref name="shiftX"/> px (a subpixel position). Returns false for an empty glyph (a space).
    /// </summary>
    public bool Collect(IntPtr font, uint glyph, float scale, float shiftX) =>
        Collect(font, glyph, new Matrix3x2(scale, 0, 0, -scale, shiftX, 0));   // font units run up; px run down

    /// <summary>Collect a glyph's outline mapped to px by <paramref name="toPx"/>: any affine map, a turn or a skew included.</summary>
    public bool Collect(IntPtr font, uint glyph, Matrix3x2 toPx)
    {
        _lineFloats = 0;
        _m = toPx;
        _minX = _minY = float.MaxValue;
        _maxX = _maxY = float.MinValue;
        t_current = this;
        _open = false;
        try
        {
            HB.FontDrawGlyph(font, glyph, s_funcs, null);
            ClosePath();
        }
        finally { t_current = null; }
        if (_lineFloats == 0 || _maxX <= _minX || _maxY <= _minY)
        {
            Left = Top = Width = Height = 0;
            return false;
        }
        Left = (int)MathF.Floor(_minX);
        Top = (int)MathF.Floor(_minY);
        Width = (int)MathF.Ceiling(_maxX) - Left;
        Height = (int)MathF.Ceiling(_maxY) - Top;
        return true;
    }

    /// <summary>
    /// Fill the collected outline into <paramref name="coverage"/>, a <paramref name="width"/> by
    /// <paramref name="height"/> box whose top-left is (<paramref name="left"/>, <paramref name="top"/>)
    /// relative to the origin: one byte per pixel, 255 inside.
    /// </summary>
    public void Fill(Span<byte> coverage, int left, int top, int width, int height) => Fill(coverage, left, top, width, height, evenOdd: false);

    /// <summary>Start collecting a path in px (y down), for <see cref="Finish"/> and <see cref="Fill(Span{byte}, int, int, int, int, bool)"/>.</summary>
    public void BeginPath()
    {
        _lineFloats = 0;
        _m = Matrix3x2.Identity;
        _minX = _minY = float.MaxValue;
        _maxX = _maxY = float.MinValue;
        _open = false;
    }

    public void PathMoveTo(float x, float y) => MoveTo(x, y);
    public void PathLineTo(float x, float y) => LineTo(x, y);
    public void PathQuadTo(float cx, float cy, float x, float y) => QuadTo(cx, cy, x, y);
    public void PathCubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y) => CubicTo(c1x, c1y, c2x, c2y, x, y);
    public void PathClose() => ClosePath();

    /// <summary>Close the last subpath and work out the whole-pixel box (as <see cref="Collect"/> does). False if empty.</summary>
    public bool Finish()
    {
        ClosePath();
        if (_lineFloats == 0 || _maxX <= _minX || _maxY <= _minY)
        {
            Left = Top = Width = Height = 0;
            return false;
        }
        Left = (int)MathF.Floor(_minX);
        Top = (int)MathF.Floor(_minY);
        Width = (int)MathF.Ceiling(_maxX) - Left;
        Height = (int)MathF.Ceiling(_maxY) - Top;
        return true;
    }

    /// <summary>As <see cref="Fill(Span{byte}, int, int, int, int)"/>, by the even-odd rule when <paramref name="evenOdd"/>.</summary>
    public void Fill(Span<byte> coverage, int left, int top, int width, int height, bool evenOdd)
    {
        int size = width * height + width + 4;
        if (_acc.Length < size)
        {
            _acc = new float[(int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)size)];
        }

        var acc = _acc.AsSpan(0, size);
        acc.Clear();
        var lines = _lines;
        for (int i = 0; i < _lineFloats; i += 4)
        {
            AddLine(acc, width, height, lines[i] - left, lines[i + 1] - top, lines[i + 2] - left, lines[i + 3] - top);
        }

        float sum = 0;
        int n = width * height;
        for (int i = 0; i < n; i++)
        {
            sum += acc[i];
            float a = MathF.Abs(sum);
            if (evenOdd)
            {
                a %= 2f;
                if (a > 1f)
                {
                    a = 2f - a;
                }
            }
            else
            {
                a = MathF.Min(a, 1f);
            }

            coverage[i] = (byte)(a * 255f + 0.5f);
        }
    }

    /// <summary>Signed-area coverage of one line (after font-rs): each row it crosses gets its area to the right.</summary>
    static void AddLine(Span<float> acc, int w, int h, float x0, float y0, float x1, float y1)
    {
        if (MathF.Abs(y0 - y1) <= 1e-6f)
        {
            return;
        }
        // A window cut from a larger outline (a path drawn in pieces) has lines crossing its sides. Split such a
        // line where it crosses: the part left of the window acts as an edge at x = 0 (every pixel in the window
        // is right of it), the part right of it as one at x = w (it adds to no pixel in the window, and the row's
        // running sum still returns to zero). Clamping it whole would bend its slope inside the window.
        if ((x0 < 0 && x1 > 0) || (x0 > 0 && x1 < 0))
        {
            float ym = y0 + (0 - x0) * (y1 - y0) / (x1 - x0);
            AddLine(acc, w, h, x0, y0, 0, ym);
            AddLine(acc, w, h, 0, ym, x1, y1);
            return;
        }
        if ((x0 < w && x1 > w) || (x0 > w && x1 < w))
        {
            float ym = y0 + (w - x0) * (y1 - y0) / (x1 - x0);
            AddLine(acc, w, h, x0, y0, w, ym);
            AddLine(acc, w, h, w, ym, x1, y1);
            return;
        }
        // Wholly left, inside or right of the window now (for a whole outline's own box, inside to rounding).
        x0 = Math.Clamp(x0, 0, w);
        x1 = Math.Clamp(x1, 0, w);
        float dir;
        if (y0 < y1)
        {
            dir = 1f;
        }
        else
        {
            dir = -1f;
            (x0, x1) = (x1, x0);
            (y0, y1) = (y1, y0);
        }
        float dxdy = (x1 - x0) / (y1 - y0);
        float x = x0;
        // Stepping row by row rounds: a line ending on the window's side can come out a hair past it, which would
        // floor to the pixel before the first column (before the buffer, on the first row). Keep x inside.
        if (y0 < 0) { x = MathF.Min(MathF.Max(x - y0 * dxdy, 0), w); y0 = 0; }
        int yEnd = Math.Min(h, (int)MathF.Ceiling(y1));
        for (int y = (int)y0; y < yEnd; y++)
        {
            int row = y * w;
            float dy = MathF.Min(y + 1, y1) - MathF.Max(y, y0);
            float xnext = MathF.Min(MathF.Max(x + dxdy * dy, 0), w);
            float d = dy * dir;
            float xa = x < xnext ? x : xnext, xb = x < xnext ? xnext : x;
            float xaFloor = MathF.Floor(xa);
            int xai = (int)xaFloor;
            int xbi = (int)MathF.Ceiling(xb);
            if (xbi <= xai + 1)
            {
                float xmf = 0.5f * (x + xnext) - xaFloor;
                acc[row + xai] += d - d * xmf;
                acc[row + xai + 1] += d * xmf;
            }
            else
            {
                float s = 1f / (xb - xa);
                float xaf = xa - xaFloor;
                float a0 = 0.5f * s * (1 - xaf) * (1 - xaf);
                float xbf = xb - xbi + 1;
                float am = 0.5f * s * xbf * xbf;
                acc[row + xai] += d * a0;
                if (xbi == xai + 2)
                {
                    acc[row + xai + 1] += d * (1 - a0 - am);
                }
                else
                {
                    float a1 = s * (1.5f - xaf);
                    acc[row + xai + 1] += d * (a1 - a0);
                    for (int xi = xai + 2; xi < xbi - 1; xi++)
                    {
                        acc[row + xi] += d * s;
                    }

                    float a2 = a1 + (xbi - xai - 3) * s;
                    acc[row + xbi - 1] += d * (1 - a2 - am);
                }
                acc[row + xbi] += d * am;
            }
            x = xnext;
        }
    }

    // ---------------------------------------------------------------- outline callbacks

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    float Px(float x, float y) => x * _m.M11 + y * _m.M21 + _m.M31;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    float Py(float x, float y) => x * _m.M12 + y * _m.M22 + _m.M32;

    void MoveTo(float x, float y)
    {
        ClosePath();
        _x = _startX = Px(x, y);
        _y = _startY = Py(x, y);
        _open = true;
    }

    void LineTo(float x, float y)
    {
        float px = Px(x, y), py = Py(x, y);
        AddSegment(_x, _y, px, py);
        _x = px;
        _y = py;
    }

    void QuadTo(float cx, float cy, float x, float y)
    {
        float x0 = _x, y0 = _y;
        float x1 = Px(cx, cy), y1 = Py(cx, cy);
        float x2 = Px(x, y), y2 = Py(x, y);
        float ddx = x0 - 2 * x1 + x2, ddy = y0 - 2 * y1 + y2;
        float dd = MathF.Sqrt(ddx * ddx + ddy * ddy);
        int n = Math.Clamp((int)MathF.Ceiling(MathF.Sqrt(dd / (4 * Tolerance))), 1, 64);
        float px = x0, py = y0;
        for (int i = 1; i <= n; i++)
        {
            float t = i / (float)n, mt = 1 - t;
            float qx = mt * mt * x0 + 2 * mt * t * x1 + t * t * x2;
            float qy = mt * mt * y0 + 2 * mt * t * y1 + t * t * y2;
            AddSegment(px, py, qx, qy);
            px = qx;
            py = qy;
        }
        _x = x2;
        _y = y2;
    }

    void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y)
    {
        float x0 = _x, y0 = _y;
        float x1 = Px(c1x, c1y), y1 = Py(c1x, c1y);
        float x2 = Px(c2x, c2y), y2 = Py(c2x, c2y);
        float x3 = Px(x, y), y3 = Py(x, y);
        float ax = x0 - 2 * x1 + x2, ay = y0 - 2 * y1 + y2;
        float bx = x1 - 2 * x2 + x3, by = y1 - 2 * y2 + y3;
        float dd = MathF.Sqrt(MathF.Max(ax * ax + ay * ay, bx * bx + by * by));
        int n = Math.Clamp((int)MathF.Ceiling(MathF.Sqrt(0.75f * dd / Tolerance)), 1, 64);
        float px = x0, py = y0;
        for (int i = 1; i <= n; i++)
        {
            float t = i / (float)n, mt = 1 - t;
            float a = mt * mt * mt, b = 3 * mt * mt * t, c = 3 * mt * t * t, d = t * t * t;
            float qx = a * x0 + b * x1 + c * x2 + d * x3;
            float qy = a * y0 + b * y1 + c * y2 + d * y3;
            AddSegment(px, py, qx, qy);
            px = qx;
            py = qy;
        }
        _x = x3;
        _y = y3;
    }

    void ClosePath()
    {
        if (!_open)
        {
            return;
        }

        if (_x != _startX || _y != _startY)
        {
            AddSegment(_x, _y, _startX, _startY);
        }

        _x = _startX;
        _y = _startY;
        _open = false;
    }

    void AddSegment(float x0, float y0, float x1, float y1)
    {
        if (_lineFloats + 4 > _lines.Length)
        {
            Array.Resize(ref _lines, _lines.Length * 2);
        }

        var l = _lines;
        l[_lineFloats] = x0;
        l[_lineFloats + 1] = y0;
        l[_lineFloats + 2] = x1;
        l[_lineFloats + 3] = y1;
        _lineFloats += 4;
        _minX = MathF.Min(_minX, MathF.Min(x0, x1));
        _maxX = MathF.Max(_maxX, MathF.Max(x0, x1));
        _minY = MathF.Min(_minY, MathF.Min(y0, y1));
        _maxY = MathF.Max(_maxY, MathF.Max(y0, y1));
    }

    static IntPtr CreateFuncs()
    {
        var f = HB.DrawFuncsCreate();
        HB.DrawFuncsSetMoveTo(f, &OnMoveTo, null, IntPtr.Zero);
        HB.DrawFuncsSetLineTo(f, &OnLineTo, null, IntPtr.Zero);
        HB.DrawFuncsSetQuadraticTo(f, &OnQuadTo, null, IntPtr.Zero);
        HB.DrawFuncsSetCubicTo(f, &OnCubicTo, null, IntPtr.Zero);
        HB.DrawFuncsSetClosePath(f, &OnClose, null, IntPtr.Zero);
        HB.DrawFuncsMakeImmutable(f);
        return f;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnMoveTo(IntPtr funcs, void* data, void* state, float x, float y, void* user) => t_current!.MoveTo(x, y);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnLineTo(IntPtr funcs, void* data, void* state, float x, float y, void* user) => t_current!.LineTo(x, y);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnQuadTo(IntPtr funcs, void* data, void* state, float cx, float cy, float x, float y, void* user) => t_current!.QuadTo(cx, cy, x, y);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnCubicTo(IntPtr funcs, void* data, void* state, float c1x, float c1y, float c2x, float c2y, float x, float y, void* user) =>
        t_current!.CubicTo(c1x, c1y, c2x, c2y, x, y);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnClose(IntPtr funcs, void* data, void* state, void* user) => t_current!.ClosePath();
}
