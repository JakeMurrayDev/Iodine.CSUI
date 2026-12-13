using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI.Typography;

/// <summary>
/// Paints COLRv1 colour glyphs on the CPU, into premultiplied RGBA for the colour atlas. HarfBuzz walks the
/// glyph's paint graph and calls back in order; this keeps the state those calls build up:
/// <list type="bullet">
/// <item>a stack of transforms, from the glyph's font units to the tile's pixels;</item>
/// <item>a stack of clips, each a coverage mask (a glyph outline or a rectangle, under any transform) multiplied
/// into the one below, so nested clips intersect;</item>
/// <item>a stack of layers for groups, each composited into the one below by one of the COLR composite modes
/// when it is popped (Porter-Duff, the separable blend modes, and the HSL ones);</item>
/// <item>fills: a solid colour, or a linear, radial (two circles) or sweep gradient with pad, repeat or
/// reflect, its colours interpolated premultiplied. Each fills the current layer through the current clip.</item>
/// </list>
/// Buffers are reused glyph to glyph, so it allocates only while they grow. Belongs to one thread.
/// </summary>
internal sealed unsafe class ColorPainter
{
    static readonly IntPtr s_funcs = CreateFuncs();
    [ThreadStatic] static ColorPainter? t_current;

    readonly GlyphRasterizer _raster;
    int _w, _h, _n;
    float[][] _layers = [];
    int _layer;
    float[][] _clips = [];
    int _clip;
    Matrix3x2[] _transforms = new Matrix3x2[16];
    int _transform;
    byte[] _coverage = [];
    HB.ColorStop[] _stops = new HB.ColorStop[16];
    bool _usedForeground;

    public ColorPainter(GlyphRasterizer raster) => _raster = raster;

    /// <summary>
    /// Paint <paramref name="glyph"/> at <paramref name="sizePx"/> with <paramref name="foreground"/> (straight
    /// RGBA bytes) as the text colour. Its box comes out as an offset from the pen and a size; read the pixels
    /// with <see cref="CopyTo"/>. False for a glyph with no paint, or an empty one. <paramref name="usesForeground"/>
    /// says whether any of it was painted with the text colour, so the tile depends on that colour.
    /// </summary>
    public bool Paint(FontInstance inst, uint glyph, float sizePx, uint foreground, out int left, out int top, out int width, out int height, out bool usesForeground)
    {
        left = top = width = height = 0;
        usesForeground = false;
        if (HB.OtColorGlyphHasPaint(inst.Face.Face, glyph) == 0)
        {
            return false;
        }

        if (HB.FontGetGlyphExtents(inst.Font, glyph, out var e) == 0 || e.Width == 0 || e.Height == 0)
        {
            return false;
        }

        float s = inst.Scale(sizePx);
        float x0 = e.XBearing * s, x1 = (e.XBearing + e.Width) * s;
        float y0 = -e.YBearing * s, y1 = -(e.YBearing + e.Height) * s;
        left = (int)MathF.Floor(MathF.Min(x0, x1)) - 1;
        top = (int)MathF.Floor(MathF.Min(y0, y1)) - 1;
        width = Math.Min(2048, (int)MathF.Ceiling(MathF.Max(x0, x1)) + 1 - left);
        height = Math.Min(2048, (int)MathF.Ceiling(MathF.Max(y0, y1)) + 1 - top);
        Begin(width, height);
        _transforms[0] = new Matrix3x2(s, 0, 0, -s, -left, -top);
        uint fg = (foreground & 0xFF) << 8 | (foreground >> 8 & 0xFF) << 16 | (foreground >> 16 & 0xFF) << 24 | foreground >> 24;
        t_current = this;
        try { HB.FontPaintGlyph(inst.Font, glyph, s_funcs, null, 0, fg); }
        finally { t_current = null; }
        NativeCallback.Rethrow();
        usesForeground = _usedForeground;
        return true;
    }

    /// <summary>The last glyph painted, as premultiplied RGBA bytes.</summary>
    public void CopyTo(Span<byte> rgba)
    {
        var px = _layers[0];
        for (int i = 0; i < _n * 4; i++)
        {
            rgba[i] = (byte)(Math.Clamp(px[i], 0, 1) * 255 + 0.5f);
        }
    }

    void Begin(int w, int h)
    {
        _w = w;
        _h = h;
        _n = w * h;
        _layer = 0;
        _clip = 0;
        _transform = 0;
        _usedForeground = false;
        Layer(0).AsSpan(0, _n * 4).Clear();
        Clip(0).AsSpan(0, _n).Fill(1);
    }

    float[] Layer(int i)
    {
        if (i >= _layers.Length)
        {
            Array.Resize(ref _layers, Math.Max(4, i * 2));
        }

        if (_layers[i] is not { } l || l.Length < _n * 4)
        {
            l = _layers[i] = new float[Math.Max(_n * 4, 4096)];
        }

        return l;
    }

    float[] Clip(int i)
    {
        if (i >= _clips.Length)
        {
            Array.Resize(ref _clips, Math.Max(4, i * 2));
        }

        if (_clips[i] is not { } c || c.Length < _n)
        {
            c = _clips[i] = new float[Math.Max(_n, 1024)];
        }

        return c;
    }

    void PushTransform(Matrix3x2 m)
    {
        if (_transform + 1 == _transforms.Length)
        {
            Array.Resize(ref _transforms, _transforms.Length * 2);
        }

        _transforms[_transform + 1] = m * _transforms[_transform];
        _transform++;
    }

    void PopTransform()
    {
        if (_transform > 0)
        {
            _transform--;
        }
    }

    void PushClipGlyph(uint glyph, IntPtr font)
    {
        bool any = _raster.Collect(font, glyph, _transforms[_transform]);
        PushCoverage(any);
    }

    void PushClipRectangle(float xmin, float ymin, float xmax, float ymax)
    {
        var m = _transforms[_transform];
        var a = Vector2.Transform(new Vector2(xmin, ymin), m);
        var b = Vector2.Transform(new Vector2(xmax, ymin), m);
        var c = Vector2.Transform(new Vector2(xmax, ymax), m);
        var d = Vector2.Transform(new Vector2(xmin, ymax), m);
        _raster.BeginPath();
        _raster.PathMoveTo(a.X, a.Y);
        _raster.PathLineTo(b.X, b.Y);
        _raster.PathLineTo(c.X, c.Y);
        _raster.PathLineTo(d.X, d.Y);
        PushCoverage(_raster.Finish());
    }

    /// <summary>A clip of what the rasterizer collected (nothing if <paramref name="any"/> is false), within the one below.</summary>
    void PushCoverage(bool any)
    {
        var below = Clip(_clip);
        var clip = Clip(_clip + 1);
        _clip++;
        if (!any) { clip.AsSpan(0, _n).Clear(); return; }
        if (_coverage.Length < _n)
        {
            _coverage = new byte[Math.Max(_n, 1024)];
        }

        _raster.Fill(_coverage, 0, 0, _w, _h);
        for (int i = 0; i < _n; i++)
        {
            clip[i] = below[i] * _coverage[i] * (1 / 255f);
        }
    }

    void PopClip()
    {
        if (_clip > 0)
        {
            _clip--;
        }
    }

    void FillColor(bool foreground, uint color)
    {
        _usedForeground |= foreground;
        var c = Premultiplied(color);
        var px = _layers[_layer];
        var clip = _clips[_clip];
        for (int i = 0; i < _n; i++)
        {
            float k = clip[i];
            if (k <= 0)
            {
                continue;
            }

            Over(px, i * 4, c * k);
        }
    }

    enum Kind { Linear, Radial, Sweep }

    void FillGradient(IntPtr line, Kind kind, float a0, float a1, float a2, float a3, float a4, float a5)
    {
        int stops = Stops(line, out int extend);
        if (stops == 0)
        {
            return;
        }

        if (!Matrix3x2.Invert(_transforms[_transform], out var inverse))
        {
            return;
        }

        float lo = _stops[0].Offset, hi = _stops[stops - 1].Offset;
        float lx = 0, ly = 0, lsq = 1;
        if (kind == Kind.Linear)
        {
            float q2x = a4 - a0, q2y = a5 - a1, q1x = a2 - a0, q1y = a3 - a1;
            float s2 = q2x * q2x + q2y * q2y;
            float k = s2 < 1e-6f ? 0 : (q2x * q1x + q2y * q1y) / s2;
            lx = q1x - k * q2x;
            ly = q1y - k * q2y;
            lsq = lx * lx + ly * ly;
            if (lsq < 1e-6f)
            {
                return;
            }
        }
        var px = _layers[_layer];
        var clip = _clips[_clip];
        for (int y = 0; y < _h; y++)
        {
            for (int x = 0; x < _w; x++)
            {
                int i = y * _w + x;
                float k = clip[i];
                if (k <= 0)
                {
                    continue;
                }

                var g = Vector2.Transform(new Vector2(x + 0.5f, y + 0.5f), inverse);
                float t;
                switch (kind)
                {
                    case Kind.Linear:
                        t = ((g.X - a0) * lx + (g.Y - a1) * ly) / lsq;
                        break;
                    case Kind.Radial:
                        if (!Conical(g.X, g.Y, a0, a1, a2, a3, a4, a5, out t))
                        {
                            continue;
                        }

                        break;
                    default:
                        {
                            float angle = MathF.Atan2(g.Y - a1, g.X - a0);
                            if (angle < 0)
                            {
                                angle += 2 * MathF.PI;
                            }

                            float span = a3 - a2;
                            if (MathF.Abs(span) < 1e-6f)
                            {
                                continue;
                            }

                            t = (angle - a2) / span;
                            break;
                        }
                }
                Over(px, i * 4, Sample(stops, t, lo, hi, extend) * k);
            }
        }
    }

    /// <summary>
    /// The largest t whose circle, between (x0, y0, r0) at 0 and (x1, y1, r1) at 1, passes through (x, y) with
    /// a radius not below zero: CSS's two-point conical gradient.
    /// </summary>
    static bool Conical(float x, float y, float x0, float y0, float r0, float x1, float y1, float r1, out float t)
    {
        float cdx = x1 - x0, cdy = y1 - y0, dr = r1 - r0;
        float pdx = x - x0, pdy = y - y0;
        float a = cdx * cdx + cdy * cdy - dr * dr;
        float b = pdx * cdx + pdy * cdy + r0 * dr;
        float c = pdx * pdx + pdy * pdy - r0 * r0;
        if (MathF.Abs(a) < 1e-6f)
        {
            t = 0;
            if (MathF.Abs(b) < 1e-6f)
            {
                return false;
            }

            t = c / (2 * b);
            return r0 + t * dr >= 0;
        }
        float disc = b * b - a * c;
        t = 0;
        if (disc < 0)
        {
            return false;
        }

        float root = MathF.Sqrt(disc);
        float ta = (b + root) / a, tb = (b - root) / a;
        float big = MathF.Max(ta, tb), small = MathF.Min(ta, tb);
        if (r0 + big * dr >= 0) { t = big; return true; }
        if (r0 + small * dr >= 0) { t = small; return true; }
        return false;
    }

    /// <summary>The colour line's stops, sorted by offset, and its extend mode. Returns how many.</summary>
    int Stops(IntPtr line, out int extend)
    {
        extend = HB.ColorLineGetExtend(line);
        uint count = 0;
        uint total = HB.ColorLineGetColorStops(line, 0, ref count, null);
        if (total == 0)
        {
            return 0;
        }

        if (_stops.Length < total)
        {
            _stops = new HB.ColorStop[Math.Max((int)total, _stops.Length * 2)];
        }

        count = total;
        fixed (HB.ColorStop* p = _stops)
        {
            HB.ColorLineGetColorStops(line, 0, ref count, p);
        }

        int n = (int)count;
        for (int i = 1; i < n; i++)
        {
            var s = _stops[i];
            int j = i - 1;
            while (j >= 0 && _stops[j].Offset > s.Offset) { _stops[j + 1] = _stops[j]; j--; }
            _stops[j + 1] = s;
        }
        for (int i = 0; i < n; i++)
        {
            _usedForeground |= _stops[i].IsForeground != 0;
        }

        return n;
    }

    /// <summary>The colour at <paramref name="t"/> on a line whose stops run from <paramref name="lo"/> to <paramref name="hi"/>, extended past them.</summary>
    Vector4 Sample(int n, float t, float lo, float hi, int extend)
    {
        float span = hi - lo;
        if (span > 1e-6f && extend != HB.ExtendPad)
        {
            float u = (t - lo) / span;
            if (extend == HB.ExtendRepeat)
            {
                u -= MathF.Floor(u);
            }
            else
            {
                u = MathF.Abs(u) % 2;
                if (u > 1)
                {
                    u = 2 - u;
                }
            }
            t = lo + u * span;
        }
        if (t <= _stops[0].Offset)
        {
            return Premultiplied(_stops[0].Color);
        }

        if (t >= _stops[n - 1].Offset)
        {
            return Premultiplied(_stops[n - 1].Color);
        }

        int k = 1;
        while (k < n - 1 && _stops[k].Offset < t)
        {
            k++;
        }

        float a = _stops[k - 1].Offset, b = _stops[k].Offset;
        float f = b - a < 1e-6f ? 1 : (t - a) / (b - a);
        return Vector4.Lerp(Premultiplied(_stops[k - 1].Color), Premultiplied(_stops[k].Color), f);
    }

    /// <summary>An hb_color_t (blue high, alpha low) as premultiplied RGBA 0 to 1.</summary>
    static Vector4 Premultiplied(uint c)
    {
        float a = (c & 0xFF) / 255f;
        return new Vector4((c >> 8 & 0xFF) / 255f * a, (c >> 16 & 0xFF) / 255f * a, (c >> 24) / 255f * a, a);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void Over(float[] px, int o, Vector4 s)
    {
        float keep = 1 - s.W;
        px[o] = s.X + px[o] * keep;
        px[o + 1] = s.Y + px[o + 1] * keep;
        px[o + 2] = s.Z + px[o + 2] * keep;
        px[o + 3] = s.W + px[o + 3] * keep;
    }

    void PushGroup()
    {
        Layer(_layer + 1).AsSpan(0, _n * 4).Clear();
        _layer++;
    }

    /// <summary>Composite the top layer into the one below by <paramref name="mode"/>, within the current clip.</summary>
    void PopGroup(int mode)
    {
        if (_layer == 0)
        {
            return;
        }

        var src = _layers[_layer];
        var dst = _layers[_layer - 1];
        var clip = _clips[_clip];
        _layer--;
        for (int i = 0; i < _n; i++)
        {
            float k = clip[i];
            if (k <= 0)
            {
                continue;
            }

            int o = i * 4;
            var s = new Vector4(src[o], src[o + 1], src[o + 2], src[o + 3]);
            var d = new Vector4(dst[o], dst[o + 1], dst[o + 2], dst[o + 3]);
            var r = Composite(s, d, mode);
            if (k < 1)
            {
                r = Vector4.Lerp(d, r, k);
            }

            dst[o] = r.X; dst[o + 1] = r.Y; dst[o + 2] = r.Z; dst[o + 3] = r.W;
        }
    }

    /// <summary>hb_paint_composite_mode_t, the COLR CompositeMode order.</summary>
    enum Mode
    {
        Clear, Src, Dest, SrcOver, DestOver, SrcIn, DestIn, SrcOut, DestOut, SrcAtop, DestAtop, Xor, Plus,
        Screen, Overlay, Darken, Lighten, ColorDodge, ColorBurn, HardLight, SoftLight, Difference, Exclusion, Multiply,
        Hue, Saturation, Color, Luminosity,
    }

    /// <summary>Source <paramref name="s"/> onto backdrop <paramref name="d"/>, both premultiplied (W3C Compositing and Blending).</summary>
    internal static Vector4 Composite(Vector4 s, Vector4 d, int mode)
    {
        float sa = s.W, da = d.W;
        switch ((Mode)mode)
        {
            case Mode.Clear: return Vector4.Zero;
            case Mode.Src: return s;
            case Mode.Dest: return d;
            case Mode.SrcOver: return s + d * (1 - sa);
            case Mode.DestOver: return d + s * (1 - da);
            case Mode.SrcIn: return s * da;
            case Mode.DestIn: return d * sa;
            case Mode.SrcOut: return s * (1 - da);
            case Mode.DestOut: return d * (1 - sa);
            case Mode.SrcAtop: return s * da + d * (1 - sa);
            case Mode.DestAtop: return d * sa + s * (1 - da);
            case Mode.Xor: return s * (1 - da) + d * (1 - sa);
            case Mode.Plus: return Vector4.Min(s + d, Vector4.One);
        }
        if (mode > (int)Mode.Luminosity)
        {
            return s + d * (1 - sa);
        }
        var cs = sa > 0 ? new Vector3(s.X, s.Y, s.Z) / sa : Vector3.Zero;
        var cd = da > 0 ? new Vector3(d.X, d.Y, d.Z) / da : Vector3.Zero;
        Vector3 b = (Mode)mode switch
        {
            Mode.Hue => SetLum(SetSat(cs, Sat(cd)), Lum(cd)),
            Mode.Saturation => SetLum(SetSat(cd, Sat(cs)), Lum(cd)),
            Mode.Color => SetLum(cs, Lum(cd)),
            Mode.Luminosity => SetLum(cd, Lum(cs)),
            _ => new Vector3(Blend(cs.X, cd.X, mode), Blend(cs.Y, cd.Y, mode), Blend(cs.Z, cd.Z, mode)),
        };
        var rgb = (1 - da) * new Vector3(s.X, s.Y, s.Z) + (1 - sa) * new Vector3(d.X, d.Y, d.Z) + sa * da * b;
        return new Vector4(rgb, sa + da - sa * da);
    }

    static float Blend(float cs, float cd, int mode) => (Mode)mode switch
    {
        Mode.Screen => cs + cd - cs * cd,
        Mode.Overlay => HardLight(cd, cs),
        Mode.Darken => MathF.Min(cs, cd),
        Mode.Lighten => MathF.Max(cs, cd),
        Mode.ColorDodge => cd <= 0 ? 0 : cs >= 1 ? 1 : MathF.Min(1, cd / (1 - cs)),
        Mode.ColorBurn => cd >= 1 ? 1 : cs <= 0 ? 0 : 1 - MathF.Min(1, (1 - cd) / cs),
        Mode.HardLight => HardLight(cs, cd),
        Mode.SoftLight => SoftLight(cs, cd),
        Mode.Difference => MathF.Abs(cs - cd),
        Mode.Exclusion => cs + cd - 2 * cs * cd,
        _ => cs * cd,
    };

    static float HardLight(float cs, float cd) => cs <= 0.5f ? cd * 2 * cs : Screen(cd, 2 * cs - 1);
    static float Screen(float a, float b) => a + b - a * b;

    static float SoftLight(float cs, float cd)
    {
        if (cs <= 0.5f)
        {
            return cd - (1 - 2 * cs) * cd * (1 - cd);
        }

        float d = cd <= 0.25f ? ((16 * cd - 12) * cd + 4) * cd : MathF.Sqrt(cd);
        return cd + (2 * cs - 1) * (d - cd);
    }

    static float Lum(Vector3 c) => 0.3f * c.X + 0.59f * c.Y + 0.11f * c.Z;

    static Vector3 SetLum(Vector3 c, float l)
    {
        float d = l - Lum(c);
        c += new Vector3(d);
        float lum = Lum(c), n = MathF.Min(c.X, MathF.Min(c.Y, c.Z)), x = MathF.Max(c.X, MathF.Max(c.Y, c.Z));
        if (n < 0)
        {
            c = new Vector3(lum) + (c - new Vector3(lum)) * lum / (lum - n);
        }

        if (x > 1)
        {
            c = new Vector3(lum) + (c - new Vector3(lum)) * (1 - lum) / (x - lum);
        }

        return c;
    }

    static float Sat(Vector3 c) => MathF.Max(c.X, MathF.Max(c.Y, c.Z)) - MathF.Min(c.X, MathF.Min(c.Y, c.Z));

    static Vector3 SetSat(Vector3 c, float s)
    {
        float max = MathF.Max(c.X, MathF.Max(c.Y, c.Z)), min = MathF.Min(c.X, MathF.Min(c.Y, c.Z));
        if (max <= min)
        {
            return Vector3.Zero;
        }

        return (c - new Vector3(min)) * s / (max - min);
    }

    static IntPtr CreateFuncs()
    {
        var f = HB.PaintFuncsCreate();
        HB.PaintFuncsSetPushTransform(f, &OnPushTransform, null, IntPtr.Zero);
        HB.PaintFuncsSetPopTransform(f, &OnPopTransform, null, IntPtr.Zero);
        HB.PaintFuncsSetPushClipGlyph(f, &OnPushClipGlyph, null, IntPtr.Zero);
        HB.PaintFuncsSetPushClipRectangle(f, &OnPushClipRectangle, null, IntPtr.Zero);
        HB.PaintFuncsSetPopClip(f, &OnPopClip, null, IntPtr.Zero);
        HB.PaintFuncsSetColor(f, &OnColor, null, IntPtr.Zero);
        HB.PaintFuncsSetLinearGradient(f, &OnLinear, null, IntPtr.Zero);
        HB.PaintFuncsSetRadialGradient(f, &OnRadial, null, IntPtr.Zero);
        HB.PaintFuncsSetSweepGradient(f, &OnSweep, null, IntPtr.Zero);
        HB.PaintFuncsSetPushGroup(f, &OnPushGroup, null, IntPtr.Zero);
        HB.PaintFuncsSetPopGroup(f, &OnPopGroup, null, IntPtr.Zero);
        HB.PaintFuncsMakeImmutable(f);
        return f;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnPushTransform(IntPtr funcs, void* data, float xx, float yx, float xy, float yy, float dx, float dy, void* user)
    {
        try
        {
            t_current!.PushTransform(new Matrix3x2(xx, yx, xy, yy, dx, dy));
        }
        catch (Exception e) { NativeCallback.Keep(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnPopTransform(IntPtr funcs, void* data, void* user)
    {
        try
        {
            t_current!.PopTransform();
        }
        catch (Exception e) { NativeCallback.Keep(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnPushClipGlyph(IntPtr funcs, void* data, uint glyph, IntPtr font, void* user)
    {
        try
        {
            t_current!.PushClipGlyph(glyph, font);
        }
        catch (Exception e) { NativeCallback.Keep(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnPushClipRectangle(IntPtr funcs, void* data, float xmin, float ymin, float xmax, float ymax, void* user)
    {
        try
        {
            t_current!.PushClipRectangle(xmin, ymin, xmax, ymax);
        }
        catch (Exception e) { NativeCallback.Keep(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnPopClip(IntPtr funcs, void* data, void* user)
    {
        try
        {
            t_current!.PopClip();
        }
        catch (Exception e) { NativeCallback.Keep(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnColor(IntPtr funcs, void* data, int isForeground, uint color, void* user)
    {
        try
        {
            t_current!.FillColor(isForeground != 0, color);
        }
        catch (Exception e) { NativeCallback.Keep(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnLinear(IntPtr funcs, void* data, IntPtr line, float x0, float y0, float x1, float y1, float x2, float y2, void* user)
    {
        try
        {
            t_current!.FillGradient(line, Kind.Linear, x0, y0, x1, y1, x2, y2);
        }
        catch (Exception e) { NativeCallback.Keep(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnRadial(IntPtr funcs, void* data, IntPtr line, float x0, float y0, float r0, float x1, float y1, float r1, void* user)
    {
        try
        {
            t_current!.FillGradient(line, Kind.Radial, x0, y0, r0, x1, y1, r1);
        }
        catch (Exception e) { NativeCallback.Keep(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnSweep(IntPtr funcs, void* data, IntPtr line, float cx, float cy, float start, float end, void* user)
    {
        try
        {
            t_current!.FillGradient(line, Kind.Sweep, cx, cy, start, end, 0, 0);
        }
        catch (Exception e) { NativeCallback.Keep(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnPushGroup(IntPtr funcs, void* data, void* user)
    {
        try
        {
            t_current!.PushGroup();
        }
        catch (Exception e) { NativeCallback.Keep(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnPopGroup(IntPtr funcs, void* data, int mode, void* user)
    {
        try
        {
            t_current!.PopGroup(mode);
        }
        catch (Exception e) { NativeCallback.Keep(e); }
    }
}
