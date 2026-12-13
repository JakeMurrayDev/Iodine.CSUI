using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI.Typography;

/// <summary>
/// Glyph outlines as vector paths: HarfBuzz walks the outline (with the font's variations applied) and each
/// segment goes into a <see cref="PathBuilder"/> through a matrix. For text drawn as shapes (SVG text), where
/// transforms, gradients and clips apply to the outlines as to any path.
/// </summary>
internal static unsafe class GlyphOutline
{
    static readonly IntPtr s_funcs = CreateFuncs();
    [ThreadStatic] static PathBuilder? t_into;
    [ThreadStatic] static Matrix3x2 t_m;

    /// <summary>Append <paramref name="glyph"/>'s outline (font units, y up) to <paramref name="into"/>, mapped by <paramref name="m"/>.</summary>
    public static void Append(IntPtr font, uint glyph, in Matrix3x2 m, PathBuilder into)
    {
        t_into = into;
        t_m = m;
        try { HB.FontDrawGlyph(font, glyph, s_funcs, null); }
        finally { t_into = null; }
        NativeCallback.Rethrow();
    }

    static Vector2 At(float x, float y) => Vector2.Transform(new Vector2(x, y), t_m);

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
    static void OnMoveTo(IntPtr funcs, void* data, void* state, float x, float y, void* user)
    {
        try
        {
            var a = At(x, y);
            t_into!.MoveTo(a.X, a.Y);
        }
        catch (Exception e) { NativeCallback.Keep(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnLineTo(IntPtr funcs, void* data, void* state, float x, float y, void* user)
    {
        try
        {
            var a = At(x, y);
            t_into!.LineTo(a.X, a.Y);
        }
        catch (Exception e) { NativeCallback.Keep(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnQuadTo(IntPtr funcs, void* data, void* state, float cx, float cy, float x, float y, void* user)
    {
        try
        {
            var c = At(cx, cy);
            var a = At(x, y);
            t_into!.QuadTo(c.X, c.Y, a.X, a.Y);
        }
        catch (Exception e) { NativeCallback.Keep(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnCubicTo(IntPtr funcs, void* data, void* state, float c1x, float c1y, float c2x, float c2y, float x, float y, void* user)
    {
        try
        {
            var c1 = At(c1x, c1y);
            var c2 = At(c2x, c2y);
            var a = At(x, y);
            t_into!.CubicTo(c1.X, c1.Y, c2.X, c2.Y, a.X, a.Y);
        }
        catch (Exception e) { NativeCallback.Keep(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnClose(IntPtr funcs, void* data, void* state, void* user)
    {
        try
        {
            t_into!.Close();
        }
        catch (Exception e) { NativeCallback.Keep(e); }
    }
}
