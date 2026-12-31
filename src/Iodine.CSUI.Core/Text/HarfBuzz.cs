using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI.Typography;

/// <summary>
/// The parts of HarfBuzz the text engine calls: faces and fonts (with variations), shaping, glyph outlines
/// (the draw API), colour glyph data (PNG strikes, COLR layers and palettes), names and metrics. Source-generated
/// P/Invoke, so it works under Native AOT. Struct layouts follow hb-common.h, hb-buffer.h, hb-font.h and hb-ot-*.h.
/// </summary>
internal static unsafe partial class HB
{
    const string Lib = "libHarfBuzzSharp";

    public const int DirectionLtr = 4, DirectionRtl = 5;
    public const uint BufferFlagBot = 1, BufferFlagEot = 2;
    public const int MemoryModeReadOnly = 1;

    public static uint Tag(string s) => (uint)(s[0] << 24 | s[1] << 16 | s[2] << 8 | s[3]);

    [StructLayout(LayoutKind.Sequential)]
    public struct GlyphInfo { public uint Codepoint, Mask, Cluster, Var1, Var2; }

    [StructLayout(LayoutKind.Sequential)]
    public struct GlyphPosition { public int XAdvance, YAdvance, XOffset, YOffset, Var; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Variation { public uint Tag; public float Value; }

    /// <summary>An OpenType feature turned on (1) or off (0) for a whole buffer.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Feature(uint tag, uint value) { public uint Tag = tag, Value = value, Start = 0, End = uint.MaxValue; }

    [StructLayout(LayoutKind.Sequential)]
    public struct FontExtents { public int Ascender, Descender, LineGap, R1, R2, R3, R4, R5, R6, R7, R8, R9; }

    [StructLayout(LayoutKind.Sequential)]
    public struct GlyphExtents { public int XBearing, YBearing, Width, Height; }

    [StructLayout(LayoutKind.Sequential)]
    public struct AxisInfo { public uint AxisIndex, Tag, NameId, Flags; public float Min, Default, Max; public uint Reserved; }

    [StructLayout(LayoutKind.Sequential)]
    public struct ColorLayer { public uint Glyph, ColorIndex; }

    [LibraryImport(Lib, EntryPoint = "hb_blob_create")] public static partial IntPtr BlobCreate(void* data, uint length, int mode, void* userData, IntPtr destroy);
    [LibraryImport(Lib, EntryPoint = "hb_blob_destroy")] public static partial void BlobDestroy(IntPtr blob);
    [LibraryImport(Lib, EntryPoint = "hb_blob_get_data")] public static partial byte* BlobGetData(IntPtr blob, out uint length);
    [LibraryImport(Lib, EntryPoint = "hb_blob_get_length")] public static partial uint BlobGetLength(IntPtr blob);
    [LibraryImport(Lib, EntryPoint = "hb_face_count")] public static partial uint FaceCount(IntPtr blob);
    [LibraryImport(Lib, EntryPoint = "hb_face_create")] public static partial IntPtr FaceCreate(IntPtr blob, uint index);
    [LibraryImport(Lib, EntryPoint = "hb_face_destroy")] public static partial void FaceDestroy(IntPtr face);
    [LibraryImport(Lib, EntryPoint = "hb_face_get_upem")] public static partial uint FaceGetUpem(IntPtr face);
    [LibraryImport(Lib, EntryPoint = "hb_face_reference_table")] public static partial IntPtr FaceReferenceTable(IntPtr face, uint tag);
    [LibraryImport(Lib, EntryPoint = "hb_face_get_glyph_count")] public static partial uint FaceGetGlyphCount(IntPtr face);
    [LibraryImport(Lib, EntryPoint = "hb_font_create")] public static partial IntPtr FontCreate(IntPtr face);
    [LibraryImport(Lib, EntryPoint = "hb_font_destroy")] public static partial void FontDestroy(IntPtr font);
    [LibraryImport(Lib, EntryPoint = "hb_font_set_scale")] public static partial void FontSetScale(IntPtr font, int x, int y);
    [LibraryImport(Lib, EntryPoint = "hb_font_set_ppem")] public static partial void FontSetPpem(IntPtr font, uint x, uint y);
    [LibraryImport(Lib, EntryPoint = "hb_font_set_variations")] public static partial void FontSetVariations(IntPtr font, Variation* variations, uint count);
    /// <summary>Leans the glyphs an upright font draws, by this many ems across for one up.</summary>
    [LibraryImport(Lib, EntryPoint = "hb_font_set_synthetic_slant")] public static partial void FontSetSyntheticSlant(IntPtr font, float slant);
    [LibraryImport(Lib, EntryPoint = "hb_face_collect_unicodes")] public static partial void FaceCollectUnicodes(IntPtr face, IntPtr set);
    [LibraryImport(Lib, EntryPoint = "hb_set_create")] public static partial IntPtr SetCreate();
    [LibraryImport(Lib, EntryPoint = "hb_set_destroy")] public static partial void SetDestroy(IntPtr set);
    [LibraryImport(Lib, EntryPoint = "hb_set_next_range")] public static partial int SetNextRange(IntPtr set, ref uint first, ref uint last);
    [LibraryImport(Lib, EntryPoint = "hb_font_get_nominal_glyph")] public static partial int FontGetNominalGlyph(IntPtr font, uint unicode, out uint glyph);
    [LibraryImport(Lib, EntryPoint = "hb_font_get_h_extents")] public static partial int FontGetHExtents(IntPtr font, out FontExtents extents);
    /// <summary>A line metric in font units (y up), from the font's tables or HarfBuzz's estimate when it has none.</summary>
    [LibraryImport(Lib, EntryPoint = "hb_ot_metrics_get_position_with_fallback")] public static partial void OtMetricsGetPositionWithFallback(IntPtr font, uint tag, out int position);
    public const uint MetricsUnderlineOffset = 0x756E646F;
    public const uint MetricsUnderlineSize = 0x756E6473;
    public const uint MetricsStrikeoutOffset = 0x7374726F;
    public const uint MetricsStrikeoutSize = 0x73747273;

    [LibraryImport(Lib, EntryPoint = "hb_font_get_glyph_extents")] public static partial int FontGetGlyphExtents(IntPtr font, uint glyph, out GlyphExtents extents);
    [LibraryImport(Lib, EntryPoint = "hb_font_get_glyph_h_advance")] public static partial int FontGetGlyphHAdvance(IntPtr font, uint glyph);
    [LibraryImport(Lib, EntryPoint = "hb_ot_var_get_axis_count")] public static partial uint OtVarGetAxisCount(IntPtr face);
    [LibraryImport(Lib, EntryPoint = "hb_ot_var_get_axis_infos")] public static partial uint OtVarGetAxisInfos(IntPtr face, uint start, ref uint count, AxisInfo* axes);
    [LibraryImport(Lib, EntryPoint = "hb_ot_name_get_utf16")] public static partial uint OtNameGetUtf16(IntPtr face, uint nameId, IntPtr language, ref uint size, char* text);

    [LibraryImport(Lib, EntryPoint = "hb_buffer_create")] public static partial IntPtr BufferCreate();
    [LibraryImport(Lib, EntryPoint = "hb_buffer_destroy")] public static partial void BufferDestroy(IntPtr buffer);
    [LibraryImport(Lib, EntryPoint = "hb_buffer_clear_contents")] public static partial void BufferClearContents(IntPtr buffer);
    [LibraryImport(Lib, EntryPoint = "hb_buffer_add_utf16")] public static partial void BufferAddUtf16(IntPtr buffer, char* text, int textLength, uint itemOffset, int itemLength);
    [LibraryImport(Lib, EntryPoint = "hb_buffer_set_direction")] public static partial void BufferSetDirection(IntPtr buffer, int direction);
    [LibraryImport(Lib, EntryPoint = "hb_buffer_set_script")] public static partial void BufferSetScript(IntPtr buffer, uint script);
    [LibraryImport(Lib, EntryPoint = "hb_buffer_set_language")] public static partial void BufferSetLanguage(IntPtr buffer, IntPtr language);
    [LibraryImport(Lib, EntryPoint = "hb_buffer_set_flags")] public static partial void BufferSetFlags(IntPtr buffer, uint flags);
    [LibraryImport(Lib, EntryPoint = "hb_buffer_get_length")] public static partial uint BufferGetLength(IntPtr buffer);
    [LibraryImport(Lib, EntryPoint = "hb_buffer_get_glyph_infos")] public static partial GlyphInfo* BufferGetGlyphInfos(IntPtr buffer, out uint length);
    [LibraryImport(Lib, EntryPoint = "hb_buffer_get_glyph_positions")] public static partial GlyphPosition* BufferGetGlyphPositions(IntPtr buffer, out uint length);
    [LibraryImport(Lib, EntryPoint = "hb_shape")] public static partial void Shape(IntPtr font, IntPtr buffer, Feature* features, uint featureCount);
    [LibraryImport(Lib, EntryPoint = "hb_language_from_string")] public static partial IntPtr LanguageFromString(byte* str, int length);

    [LibraryImport(Lib, EntryPoint = "hb_draw_funcs_create")] public static partial IntPtr DrawFuncsCreate();
    [LibraryImport(Lib, EntryPoint = "hb_draw_funcs_set_move_to_func")] public static partial void DrawFuncsSetMoveTo(IntPtr funcs, delegate* unmanaged[Cdecl]<IntPtr, void*, void*, float, float, void*, void> f, void* userData, IntPtr destroy);
    [LibraryImport(Lib, EntryPoint = "hb_draw_funcs_set_line_to_func")] public static partial void DrawFuncsSetLineTo(IntPtr funcs, delegate* unmanaged[Cdecl]<IntPtr, void*, void*, float, float, void*, void> f, void* userData, IntPtr destroy);
    [LibraryImport(Lib, EntryPoint = "hb_draw_funcs_set_quadratic_to_func")] public static partial void DrawFuncsSetQuadraticTo(IntPtr funcs, delegate* unmanaged[Cdecl]<IntPtr, void*, void*, float, float, float, float, void*, void> f, void* userData, IntPtr destroy);
    [LibraryImport(Lib, EntryPoint = "hb_draw_funcs_set_cubic_to_func")] public static partial void DrawFuncsSetCubicTo(IntPtr funcs, delegate* unmanaged[Cdecl]<IntPtr, void*, void*, float, float, float, float, float, float, void*, void> f, void* userData, IntPtr destroy);
    [LibraryImport(Lib, EntryPoint = "hb_draw_funcs_set_close_path_func")] public static partial void DrawFuncsSetClosePath(IntPtr funcs, delegate* unmanaged[Cdecl]<IntPtr, void*, void*, void*, void> f, void* userData, IntPtr destroy);
    [LibraryImport(Lib, EntryPoint = "hb_draw_funcs_make_immutable")] public static partial void DrawFuncsMakeImmutable(IntPtr funcs);
    [LibraryImport(Lib, EntryPoint = "hb_font_draw_glyph")] public static partial void FontDrawGlyph(IntPtr font, uint glyph, IntPtr funcs, void* drawData);

    [LibraryImport(Lib, EntryPoint = "hb_ot_color_has_png")] public static partial int OtColorHasPng(IntPtr face);
    [LibraryImport(Lib, EntryPoint = "hb_ot_color_glyph_reference_png")] public static partial IntPtr OtColorGlyphReferencePng(IntPtr font, uint glyph);
    [LibraryImport(Lib, EntryPoint = "hb_ot_color_has_layers")] public static partial int OtColorHasLayers(IntPtr face);
    [LibraryImport(Lib, EntryPoint = "hb_ot_color_glyph_get_layers")] public static partial uint OtColorGlyphGetLayers(IntPtr face, uint glyph, uint start, ref uint count, ColorLayer* layers);
    [LibraryImport(Lib, EntryPoint = "hb_ot_color_palette_get_colors")] public static partial uint OtColorPaletteGetColors(IntPtr face, uint palette, uint start, ref uint count, uint* colors);
    [LibraryImport(Lib, EntryPoint = "hb_ot_color_has_paint")] public static partial int OtColorHasPaint(IntPtr face);
    [LibraryImport(Lib, EntryPoint = "hb_ot_color_glyph_has_paint")] public static partial int OtColorGlyphHasPaint(IntPtr face, uint glyph);
    [LibraryImport(Lib, EntryPoint = "hb_style_get_value")] public static partial float StyleGetValue(IntPtr font, uint styleTag);

    /// <summary>hb_color_stop_t.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ColorStop { public float Offset; public int IsForeground; public uint Color; }

    public const int ExtendPad = 0, ExtendRepeat = 1, ExtendReflect = 2;

    [LibraryImport(Lib, EntryPoint = "hb_paint_funcs_create")] public static partial IntPtr PaintFuncsCreate();
    [LibraryImport(Lib, EntryPoint = "hb_paint_funcs_make_immutable")] public static partial void PaintFuncsMakeImmutable(IntPtr funcs);
    [LibraryImport(Lib, EntryPoint = "hb_paint_funcs_set_push_transform_func")]
    public static partial void PaintFuncsSetPushTransform(IntPtr funcs, delegate* unmanaged[Cdecl]<IntPtr, void*, float, float, float, float, float, float, void*, void> f, void* userData, IntPtr destroy);
    [LibraryImport(Lib, EntryPoint = "hb_paint_funcs_set_pop_transform_func")]
    public static partial void PaintFuncsSetPopTransform(IntPtr funcs, delegate* unmanaged[Cdecl]<IntPtr, void*, void*, void> f, void* userData, IntPtr destroy);
    [LibraryImport(Lib, EntryPoint = "hb_paint_funcs_set_push_clip_glyph_func")]
    public static partial void PaintFuncsSetPushClipGlyph(IntPtr funcs, delegate* unmanaged[Cdecl]<IntPtr, void*, uint, IntPtr, void*, void> f, void* userData, IntPtr destroy);
    [LibraryImport(Lib, EntryPoint = "hb_paint_funcs_set_push_clip_rectangle_func")]
    public static partial void PaintFuncsSetPushClipRectangle(IntPtr funcs, delegate* unmanaged[Cdecl]<IntPtr, void*, float, float, float, float, void*, void> f, void* userData, IntPtr destroy);
    [LibraryImport(Lib, EntryPoint = "hb_paint_funcs_set_pop_clip_func")]
    public static partial void PaintFuncsSetPopClip(IntPtr funcs, delegate* unmanaged[Cdecl]<IntPtr, void*, void*, void> f, void* userData, IntPtr destroy);
    [LibraryImport(Lib, EntryPoint = "hb_paint_funcs_set_color_func")]
    public static partial void PaintFuncsSetColor(IntPtr funcs, delegate* unmanaged[Cdecl]<IntPtr, void*, int, uint, void*, void> f, void* userData, IntPtr destroy);
    [LibraryImport(Lib, EntryPoint = "hb_paint_funcs_set_linear_gradient_func")]
    public static partial void PaintFuncsSetLinearGradient(IntPtr funcs, delegate* unmanaged[Cdecl]<IntPtr, void*, IntPtr, float, float, float, float, float, float, void*, void> f, void* userData, IntPtr destroy);
    [LibraryImport(Lib, EntryPoint = "hb_paint_funcs_set_radial_gradient_func")]
    public static partial void PaintFuncsSetRadialGradient(IntPtr funcs, delegate* unmanaged[Cdecl]<IntPtr, void*, IntPtr, float, float, float, float, float, float, void*, void> f, void* userData, IntPtr destroy);
    [LibraryImport(Lib, EntryPoint = "hb_paint_funcs_set_sweep_gradient_func")]
    public static partial void PaintFuncsSetSweepGradient(IntPtr funcs, delegate* unmanaged[Cdecl]<IntPtr, void*, IntPtr, float, float, float, float, void*, void> f, void* userData, IntPtr destroy);
    [LibraryImport(Lib, EntryPoint = "hb_paint_funcs_set_push_group_func")]
    public static partial void PaintFuncsSetPushGroup(IntPtr funcs, delegate* unmanaged[Cdecl]<IntPtr, void*, void*, void> f, void* userData, IntPtr destroy);
    [LibraryImport(Lib, EntryPoint = "hb_paint_funcs_set_pop_group_func")]
    public static partial void PaintFuncsSetPopGroup(IntPtr funcs, delegate* unmanaged[Cdecl]<IntPtr, void*, int, void*, void> f, void* userData, IntPtr destroy);
    [LibraryImport(Lib, EntryPoint = "hb_font_paint_glyph")]
    public static partial void FontPaintGlyph(IntPtr font, uint glyph, IntPtr funcs, void* paintData, uint paletteIndex, uint foreground);
    [LibraryImport(Lib, EntryPoint = "hb_color_line_get_color_stops")]
    public static partial uint ColorLineGetColorStops(IntPtr colorLine, uint start, ref uint count, ColorStop* stops);
    [LibraryImport(Lib, EntryPoint = "hb_color_line_get_extend")] public static partial int ColorLineGetExtend(IntPtr colorLine);

    /// <summary>The face's name with <paramref name="nameId"/> (6: PostScript name) in any language, or null.</summary>
    public static string? Name(IntPtr face, uint nameId)
    {
        uint size = 0;
        uint length = OtNameGetUtf16(face, nameId, IntPtr.Zero, ref size, null);
        if (length == 0)
        {
            return null;
        }

        var chars = new char[length + 1];
        size = (uint)chars.Length;
        fixed (char* p = chars)
        {
            OtNameGetUtf16(face, nameId, IntPtr.Zero, ref size, p);
        }

        return new string(chars, 0, (int)size);
    }

    /// <summary>The axes and values of a list such as <c>wdth=75,ital=1</c>; what isn't an axis and a number is left out.</summary>
    public static Variation[] Variations(string? axes)
    {
        if (string.IsNullOrEmpty(axes))
        {
            return [];
        }

        var found = new List<Variation>(4);
        foreach (var axis in axes.Split(','))
        {
            if (axis.Length > 5 && axis[4] == '='
                && float.TryParse(axis.AsSpan(5), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float value))
            {
                found.Add(new Variation { Tag = Tag(axis), Value = value });
            }
        }

        return found.ToArray();
    }

    public static IntPtr Language(string tag)
    {
        Span<byte> bytes = stackalloc byte[tag.Length];
        for (int i = 0; i < tag.Length; i++)
        {
            bytes[i] = (byte)tag[i];
        }

        fixed (byte* p = bytes)
        {
            return LanguageFromString(p, bytes.Length);
        }
    }
}
