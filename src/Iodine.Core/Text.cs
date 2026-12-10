using Iodine.Typography;
using StbImageSharp;

namespace Iodine;

/// <summary>Size and baseline of a shaped line, in logical px. <see cref="Ascent"/> is the baseline's distance from the line's top.</summary>
public readonly record struct LineMetrics(float FontSize, float Width, float Ascent, float LineHeight);

/// <summary>A single line of shaped text, kept as an object (the GPUI baseline's line cache holds these).</summary>
public sealed class ShapedLine
{
    public required string Text;
    public required float FontSize;
    public required float Width;
    public required float Ascent;
    public required float LineHeight;
    public required ShapedGlyph[] Glyphs;
    public required ShapedParagraph Paragraph;

    public LineMetrics Metrics => new(FontSize, Width, Ascent, LineHeight);
}

/// <summary>How a paragraph's lines are painted: its metrics, direction, alignment and box.</summary>
public readonly record struct ParagraphPaint(
    float FontSize, float LineHeight, float Ascent, float ParagraphWidth, byte BaseLevel, byte PrimaryFont,
    TextAlign Align = TextAlign.Start, float BoxWidth = 0, bool Ellipsis = false, bool Truncated = false);

/// <summary>
/// Text for a UI thread: the fonts, the shaper, a glyph rasterizer and two atlases (coverage for ordinary
/// glyphs, colour for emoji). Glyphs are drawn at device pixels with 4 horizontal subpixel positions.
/// Shaped lines asked for by string are cached for a frame; entries untouched for a whole frame are dropped
/// at <see cref="EndFrame"/>.
/// </summary>
public sealed unsafe class TextSystem : IDisposable
{
    public FontCollection Fonts { get; }
    public TextShaper Shaper { get; }
    public GlyphAtlas Atlas { get; }
    public GlyphAtlas ColorAtlas { get; }
    /// <summary>The GPU pages images are drawn from, shared by the windows that share this text system.</summary>
    public ImagePages Images { get; } = new();
    /// <summary>Vector paths rasterized into <see cref="Atlas"/> for drawing.</summary>
    public PathCache Paths { get; }
    readonly GlyphRasterizer _raster = new();
    readonly Dictionary<GlyphKey, AtlasTile> _tiles = new();
    readonly Dictionary<GlyphKey, AtlasTile> _colorTiles = new();
    // The last tile looked up in each of 1,024 slots, in front of the dictionary: a key there costs one hash and one compare.
    readonly GlyphKey[] _recentKeys = new GlyphKey[1024];
    readonly AtlasTile[] _recentTiles = new AtlasTile[1024];
    readonly bool[] _recentSet = new bool[1024];
    readonly Dictionary<(byte Font, float Size), (ushort Glyph, float Advance)> _ellipsis = new();
    LinePiece[] _pieces = new LinePiece[16];
    SpritePrim[] _run = new SpritePrim[64];   // a line's glyph sprites, added to the scene together
    int _runCount;
    byte[] _coverage = new byte[4096];

    public const float LineHeightFactor = 1.3f;
    public const int SubpixelVariants = 4;

    Dictionary<(string, float), ShapedLine> _current = new();
    Dictionary<(string, float), ShapedLine> _previous = new();

    public TextSystem(int atlasSize = 2048)
    {
        Fonts = new FontCollection();
        Shaper = new TextShaper(Fonts);
        Atlas = new GlyphAtlas(atlasSize, 1);
        ColorAtlas = new GlyphAtlas(1024, 4);
        Paths = new PathCache(this);
    }

    /// <summary>Moves on whenever an atlas is emptied: a scene painted under an older value must be painted again.</summary>
    public int AtlasGeneration => Atlas.Generation + ColorAtlas.Generation;

    /// <summary>
    /// Put coverage in the atlas. When it is full, empty it (glyphs and paths alike: whatever is still drawn
    /// is rasterized again as it is drawn) and place the tile in the empty atlas.
    /// </summary>
    /// <summary>
    /// A buffer of <paramref name="bytes"/> zeros to rasterize a tile into before it is added (which copies it).
    /// One per text system, so a new glyph or path piece allocates nothing.
    /// </summary>
    internal Span<byte> Scratch(int bytes)
    {
        if (_scratch.Length < bytes) _scratch = new byte[System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(bytes, 4096))];
        var s = _scratch.AsSpan(0, bytes);
        s.Clear();
        return s;
    }
    byte[] _scratch = [];

    internal AtlasTile AddMono(int left, int top, int w, int h, ReadOnlySpan<byte> px)
    {
        if (Atlas.TryAdd(left, top, w, h, px, out var tile)) return tile;
        ResetAtlas();
        return Atlas.Add(left, top, w, h, px);
    }

    /// <summary>Empty the coverage atlas and forget the glyph and path tiles in it.</summary>
    internal void ResetAtlas()
    {
        Atlas.Reset();
        _tiles.Clear();
        Array.Clear(_recentSet);
        Paths.Clear();
    }

    AtlasTile AddColor(int left, int top, int w, int h, ReadOnlySpan<byte> px)
    {
        if (ColorAtlas.TryAdd(left, top, w, h, px, out var tile)) return tile;
        ColorAtlas.Reset();
        _colorTiles.Clear();
        return ColorAtlas.Add(left, top, w, h, px);
    }

    public static TextSystem CreateDefault() => new();

    /// <summary>The file of the default interface font.</summary>
    public string PrimaryFontPath => Fonts.FaceFor(FontFamily.SystemUI, FontWeight.Normal, false).Path;

    public float LineHeight(float fontSize) => MathF.Round(fontSize * LineHeightFactor);

    /// <summary>Metrics of a line <paramref name="width"/> wide at <paramref name="fontSize"/> in the default font.</summary>
    public LineMetrics Metrics(float fontSize, float width) =>
        Metrics(Fonts.Resolve(FontFamily.SystemUI, FontWeight.Normal, false, fontSize), fontSize, width);

    /// <summary>Metrics of a line in font slot <paramref name="font"/>: its ascent and descent centred in the line box.</summary>
    public LineMetrics Metrics(byte font, float fontSize, float width) => Metrics(font, fontSize, width, LineHeight(fontSize));

    /// <summary>Metrics of a line <paramref name="lh"/> high in font slot <paramref name="font"/>.</summary>
    public LineMetrics Metrics(byte font, float fontSize, float width, float lh)
    {
        var inst = Fonts.Slots[font];
        float s = inst.Scale(fontSize);
        float asc = inst.Ascender * s, desc = -inst.Descender * s;
        float baseline = MathF.Round((lh - (asc + desc)) / 2 + asc);
        return new LineMetrics(fontSize, width, baseline, lh);
    }

    // ---------------------------------------------------------------- lines by string (cached)

    public ShapedLine Shape(string text, float fontSize)
    {
        var key = (text, fontSize);
        if (_current.TryGetValue(key, out var line)) return line;
        if (_previous.Remove(key, out line))
        {
            _current[key] = line;
            return line;
        }
        line = ShapeUncached(text, fontSize);
        _current[key] = line;
        return line;
    }

    /// <summary>Shape a line in the default font without touching the frame cache.</summary>
    public ShapedLine ShapeUncached(string text, float fontSize)
    {
        var p = Shaper.Shape(text, TextFont.Default, fontSize);
        var glyphs = Shaper.Glyphs.AsSpan(0, Shaper.GlyphCount).ToArray();
        var m = Metrics(p.PrimaryFont, fontSize, p.Width);
        return new ShapedLine { Text = text, FontSize = fontSize, Width = p.Width, Ascent = m.Ascent, LineHeight = m.LineHeight, Glyphs = glyphs, Paragraph = p };
    }

    public void EndFrame()
    {
        (_previous, _current) = (_current, _previous);
        _current.Clear();
        Images.EndFrame();
    }

    // ---------------------------------------------------------------- painting

    /// <summary>Paint a shaped line whose top-left is at <paramref name="origin"/> (logical px), on one line.</summary>
    public void Paint(Scene scene, ShapedLine line, Point origin, Rgba color, in Bounds contentMaskDevice, float scaleFactor)
    {
        var p = line.Paragraph;
        var one = new TextLine
        {
            GlyphStart = 0, GlyphEnd = line.Glyphs.Length, TextStart = 0, TextEnd = line.Text.Length,
            Width = line.Width, PenStart = 0, PenEnd = line.Width,
        };
        PaintLines(scene, line.Text, line.Glyphs, new ReadOnlySpan<TextLine>(in one),
            new ParagraphPaint(line.FontSize, line.LineHeight, line.Ascent, line.Width, p.BaseLevel, p.PrimaryFont),
            origin, color, contentMaskDevice, scaleFactor);
    }

    /// <summary>
    /// Paint lines of a shaped paragraph, the first line's top-left at <paramref name="origin"/> (logical px).
    /// Each line is aligned in the paragraph's box; right-to-left text shows in visual order; the last line
    /// ends in an ellipsis if the text was cut short or does not fit and <see cref="ParagraphPaint.Ellipsis"/> is set.
    /// </summary>
    public void PaintLines(Scene scene, ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, ReadOnlySpan<TextLine> lines,
        in ParagraphPaint p, Point origin, Rgba color, in Bounds contentMaskDevice, float scaleFactor)
    {
        float sizePx = p.FontSize * scaleFactor;
        for (int i = 0; i < lines.Length; i++)
        {
            ref readonly var line = ref lines[i];
            float top = origin.Y + i * p.LineHeight;
            // Cull lines outside the clip before touching the atlas.
            float overhang = p.FontSize;
            var lineBounds = new Bounds((origin.X - overhang) * scaleFactor, (top - overhang) * scaleFactor,
                (MathF.Max(p.BoxWidth, line.PenEnd - line.PenStart) + 2 * overhang) * scaleFactor, (p.LineHeight + 2 * overhang) * scaleFactor);
            if (lineBounds.Intersect(contentMaskDevice).IsEmpty) continue;
            float baselineY = MathF.Round((top + p.Ascent) * scaleFactor);
            float x = origin.X + (p.BoxWidth > 0 ? TextLayout.AlignOffset(line, p.BoxWidth, p.Align, p.BaseLevel) : 0);
            bool last = i == lines.Length - 1;
            float limit = p.Ellipsis && last && (p.Truncated || line.Width > p.BoxWidth) ? p.BoxWidth : float.PositiveInfinity;

            int count = TextLayout.VisualPieces(text, glyphs, line, p.BaseLevel, ref _pieces);
            if (!float.IsPositiveInfinity(limit))
            {
                PaintEllipsized(scene, glyphs, line, p, origin.X, baselineY, sizePx, scaleFactor, color, contentMaskDevice, count);
                continue;
            }
            for (int k = 0; k < count; k++)
            {
                var piece = _pieces[k];
                float pieceStart = glyphs[piece.Start].X;
                for (int g = piece.Start; g < piece.End; g++)
                    DrawGlyph(scene, glyphs[g], x + glyphs[g].X - pieceStart, baselineY, sizePx, scaleFactor, color, contentMaskDevice);
                x += (piece.End < glyphs.Length ? glyphs[piece.End].X : p.ParagraphWidth) - pieceStart;
            }
            FlushRun(scene);
        }
    }

    void FlushRun(Scene scene)
    {
        if (_runCount == 0) return;
        scene.InsertSprites(_run.AsSpan(0, _runCount));
        _runCount = 0;
    }

    /// <summary>A line cut to its box, ending in "…": glyphs that fit before it, in visual order from the left.</summary>
    void PaintEllipsized(Scene scene, ReadOnlySpan<ShapedGlyph> glyphs, in TextLine line, in ParagraphPaint p, float left,
        float baselineY, float sizePx, float scale, Rgba color, in Bounds mask, int pieces)
    {
        var (dots, dotsWidth) = Ellipsis(p.PrimaryFont, p.FontSize);
        float room = p.BoxWidth - dotsWidth;
        float x = left, end = left;   // end: right edge of the last glyph drawn
        for (int k = 0; k < pieces; k++)
        {
            var piece = _pieces[k];
            float pieceStart = glyphs[piece.Start].X;
            for (int g = piece.Start; g < piece.End; g++)
            {
                float gx = x + glyphs[g].X - pieceStart;
                float right = gx + TextLayout.Advance(glyphs, g, p.ParagraphWidth);
                if (right - left > room) goto done;
                DrawGlyph(scene, glyphs[g], gx, baselineY, sizePx, scale, color, mask);
                end = right;
            }
            x += (piece.End < glyphs.Length ? glyphs[piece.End].X : p.ParagraphWidth) - pieceStart;
        }
        done:
        DrawGlyph(scene, new ShapedGlyph { Id = dots, Font = p.PrimaryFont }, end, baselineY, sizePx, scale, color, mask);
        FlushRun(scene);
    }

    (ushort Glyph, float Advance) Ellipsis(byte font, float size)
    {
        if (_ellipsis.TryGetValue((font, size), out var e)) return e;
        var inst = Fonts.Slots[font];
        HB.FontGetNominalGlyph(inst.Font, 0x2026, out uint glyph);
        e = ((ushort)glyph, HB.FontGetGlyphHAdvance(inst.Font, glyph) * inst.Scale(size));
        _ellipsis[(font, size)] = e;
        return e;
    }

    void DrawGlyph(Scene scene, in ShapedGlyph g, float penX, float baselineY, float sizePx, float scale, Rgba color, in Bounds mask)
    {
        if (g.Font == FontCollection.NoFont) return;
        float x = (penX + g.Dx / 64f) * scale;
        float y = baselineY + MathF.Round(g.Dy / 64f * scale);
        var inst = Fonts.Slots[g.Font];
        if (inst.Face.IsColor)
        {
            var c = ColorTile(g.Font, inst, g.Id, sizePx);
            if (c.Width > 0)
            {
                FlushRun(scene);   // what came before it in the line goes first
                scene.InsertColorSprite(new SpritePrim
                {
                    Bounds = new Bounds(MathF.Round(x) + c.OffsetX, y + c.OffsetY, c.Width, c.Height),
                    ContentMask = mask,
                    Color = new Rgba(1, 1, 1, color.A),
                    UvOrigin = c.UvOrigin,
                    UvSize = c.UvSize,
                });
                return;
            }
            if (c.Width == 0) return;
        }
        float fx = MathF.Floor(x);
        int variant = (int)((x - fx) * SubpixelVariants);
        var tile = MonoTile(g.Font, inst, g.Id, sizePx, variant);
        if (tile.Width == 0) return;
        if (_runCount == _run.Length) Array.Resize(ref _run, _run.Length * 2);
        _run[_runCount++] = new SpritePrim
        {
            Bounds = new Bounds(fx + tile.OffsetX, y + tile.OffsetY, tile.Width, tile.Height),
            ContentMask = mask,
            Color = color,
            UvOrigin = tile.UvOrigin,
            UvSize = tile.UvSize,
        };
    }

    // ---------------------------------------------------------------- glyph tiles

    static int Quantize(float sizePx) => (int)MathF.Round(sizePx * 4);

    AtlasTile MonoTile(byte font, FontInstance inst, ushort glyph, float sizePx, int variant)
    {
        var key = new GlyphKey(font, glyph, Quantize(sizePx), (byte)variant);
        int slot = (int)(((ulong)font | (ulong)glyph << 8 | (ulong)(byte)variant << 24 | (ulong)(uint)key.SizeQ << 32) * 0x9E3779B97F4A7C15 >> 54);
        if (_recentKeys[slot] == key && _recentSet[slot]) return _recentTiles[slot];
        if (_tiles.TryGetValue(key, out var t)) { (_recentKeys[slot], _recentTiles[slot], _recentSet[slot]) = (key, t, true); return t; }
        if (!_raster.Collect(inst.Font, glyph, inst.Scale(sizePx), variant / (float)SubpixelVariants))
            t = default;
        else
        {
            var px = Scratch(_raster.Width * _raster.Height);
            _raster.Fill(px, _raster.Left, _raster.Top, _raster.Width, _raster.Height);
            t = AddMono(_raster.Left, _raster.Top, _raster.Width, _raster.Height, px);
        }
        _tiles[key] = t;
        return t;
    }

    /// <summary>A colour glyph's tile; Width 0 for an empty glyph, -1 for one with no colour data (draw its outline).</summary>
    AtlasTile ColorTile(byte font, FontInstance inst, ushort glyph, float sizePx)
    {
        var key = new GlyphKey(font, glyph, Quantize(sizePx), 0);
        if (_colorTiles.TryGetValue(key, out var t)) return t;
        t = new AtlasTile(0, 0, -1, 0, 0, 0);   // no colour data: draw the outline (COLRv1 paint is not drawn yet)
        if (inst.Face.HasPng) t = PngTile(inst, glyph, sizePx);
        if (t.Width < 0 && inst.Face.HasLayers) t = LayerTile(inst, glyph, sizePx);
        if (t.Width < 0 && Fonts.System.RasterizeColorGlyph(inst.Face, glyph, sizePx, out int left, out int top, out int w, out int h) is { } px)
            t = AddColor(left, top, w, h, px);
        _colorTiles[key] = t;
        return t;
    }

    AtlasTile PngTile(FontInstance inst, ushort glyph, float sizePx)
    {
        uint ppem = (uint)MathF.Ceiling(sizePx);
        HB.FontSetPpem(inst.Font, ppem, ppem);
        IntPtr blob = IntPtr.Zero;
        try
        {
            blob = HB.OtColorGlyphReferencePng(inst.Font, glyph);
            byte* data = HB.BlobGetData(blob, out uint length);
            if (length == 0) return new AtlasTile(0, 0, -1, 0, 0, 0);
            if (HB.FontGetGlyphExtents(inst.Font, glyph, out var ext) == 0) return default;
            ImageResult image;
            using (var stream = new UnmanagedMemoryStream(data, length))
                image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
            float s = inst.Scale(sizePx);
            float left = ext.XBearing * s, top = -ext.YBearing * s;
            float w = ext.Width * s, h = -ext.Height * s;
            int tw = Math.Max(1, (int)MathF.Round(w)), th = Math.Max(1, (int)MathF.Round(h));
            var px = Scratch(tw * th * 4);
            Resample(image.Data, image.Width, image.Height, px, tw, th);
            return AddColor((int)MathF.Round(left), (int)MathF.Round(top), tw, th, px);
        }
        finally
        {
            if (blob != IntPtr.Zero) HB.BlobDestroy(blob);
            HB.FontSetPpem(inst.Font, 0, 0);
        }
    }

    /// <summary>COLR version 0: outline layers, each filled with a palette colour, composited in order.</summary>
    AtlasTile LayerTile(FontInstance inst, ushort glyph, float sizePx)
    {
        var face = inst.Face.Face;
        uint count = 0;
        uint total = HB.OtColorGlyphGetLayers(face, glyph, 0, ref count, null);
        if (total == 0) return new AtlasTile(0, 0, -1, 0, 0, 0);
        var layers = new HB.ColorLayer[total];
        count = total;
        fixed (HB.ColorLayer* l = layers) HB.OtColorGlyphGetLayers(face, glyph, 0, ref count, l);
        uint colorCount = 0;
        uint paletteSize = HB.OtColorPaletteGetColors(face, 0, 0, ref colorCount, null);
        var palette = new uint[paletteSize];
        colorCount = paletteSize;
        fixed (uint* c = palette) HB.OtColorPaletteGetColors(face, 0, 0, ref colorCount, c);

        float s = inst.Scale(sizePx);
        int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        foreach (var layer in layers)
        {
            if (!_raster.Collect(inst.Font, layer.Glyph, s, 0)) continue;
            left = Math.Min(left, _raster.Left);
            top = Math.Min(top, _raster.Top);
            right = Math.Max(right, _raster.Left + _raster.Width);
            bottom = Math.Max(bottom, _raster.Top + _raster.Height);
        }
        if (left >= right || top >= bottom) return default;
        int w = right - left, h = bottom - top;
        var px = Scratch(w * h * 4);
        if (_coverage.Length < w * h) _coverage = new byte[w * h];
        foreach (var layer in layers)
        {
            if (!_raster.Collect(inst.Font, layer.Glyph, s, 0)) continue;
            _raster.Fill(_coverage, left, top, w, h);
            // hb_color_t is BGRA in its bytes from high to low; 0xFFFF means the text colour (drawn black here).
            uint c = layer.ColorIndex < palette.Length ? palette[layer.ColorIndex] : 0x000000FFu;
            float cb = (c >> 24) / 255f, cg = ((c >> 16) & 0xFF) / 255f, cr = ((c >> 8) & 0xFF) / 255f, ca = (c & 0xFF) / 255f;
            for (int i = 0; i < w * h; i++)
            {
                float a = _coverage[i] / 255f * ca;
                if (a <= 0) continue;
                int o = i * 4;
                float keep = 1 - a;
                px[o] = (byte)(cr * a * 255 + px[o] * keep + 0.5f);
                px[o + 1] = (byte)(cg * a * 255 + px[o + 1] * keep + 0.5f);
                px[o + 2] = (byte)(cb * a * 255 + px[o + 2] * keep + 0.5f);
                px[o + 3] = (byte)(a * 255 + px[o + 3] * keep + 0.5f);
            }
        }
        return AddColor(left, top, w, h, px);
    }

    /// <summary>Area-average resample of straight-alpha RGBA into premultiplied RGBA.</summary>
    static void Resample(byte[] src, int sw, int sh, Span<byte> dst, int dw, int dh)
    {
        float fx = sw / (float)dw, fy = sh / (float)dh;
        for (int y = 0; y < dh; y++)
        {
            float sy0 = y * fy, sy1 = MathF.Min(sh, (y + 1) * fy);
            for (int x = 0; x < dw; x++)
            {
                float sx0 = x * fx, sx1 = MathF.Min(sw, (x + 1) * fx);
                float r = 0, g = 0, b = 0, a = 0, area = 0;
                for (int iy = (int)sy0; iy < sy1; iy++)
                {
                    float wy = MathF.Min(iy + 1, sy1) - MathF.Max(iy, sy0);
                    if (wy <= 0) continue;
                    for (int ix = (int)sx0; ix < sx1; ix++)
                    {
                        float wx = MathF.Min(ix + 1, sx1) - MathF.Max(ix, sx0);
                        if (wx <= 0) continue;
                        float wgt = wx * wy;
                        int o = (iy * sw + ix) * 4;
                        float pa = src[o + 3] / 255f;
                        r += src[o] * pa * wgt;
                        g += src[o + 1] * pa * wgt;
                        b += src[o + 2] * pa * wgt;
                        a += src[o + 3] * wgt;
                        area += wgt;
                    }
                }
                int d = (y * dw + x) * 4;
                if (area <= 0) continue;
                dst[d] = (byte)Math.Clamp(r / area + 0.5f, 0, 255);
                dst[d + 1] = (byte)Math.Clamp(g / area + 0.5f, 0, 255);
                dst[d + 2] = (byte)Math.Clamp(b / area + 0.5f, 0, 255);
                dst[d + 3] = (byte)Math.Clamp(a / area + 0.5f, 0, 255);
            }
        }
    }

    public void Dispose()
    {
        Shaper.Dispose();
        Fonts.Dispose();
    }
}

internal readonly record struct GlyphKey(byte Font, ushort Glyph, int SizeQ, byte Variant);

/// <summary>A rasterized tile: where to draw it from the pen (px), its size, and its texels' top-left in the atlas.</summary>
public readonly record struct AtlasTile(float OffsetX, float OffsetY, float Width, float Height, int X, int Y)
{
    /// <summary>The texels' top-left, packed as <see cref="SpritePrim.UvOrigin"/> wants it.</summary>
    public uint UvOrigin => (uint)X | (uint)Y << 16;
    /// <summary>The texels' size, packed as <see cref="SpritePrim.UvSize"/> wants it.</summary>
    public uint UvSize => (uint)Width | (uint)Height << 16;
}

/// <summary>
/// A glyph atlas packed in shelves: one byte a pixel (coverage) or four (premultiplied colour). Glyphs are
/// rasterized on the CPU; renderers upload the tiles added since they last looked before drawing.
/// </summary>
public sealed class GlyphAtlas
{
    public int Size { get; }
    public int BytesPerPixel { get; }
    // Every tile of this generation: where it sits, and where its pixels start in _pixels. The pixels of all
    // tiles share one buffer, so adding a tile allocates nothing once the buffer has grown.
    readonly List<(int x, int y, int w, int h, int offset)> _rasterized = new();
    byte[] _pixels = [];
    int _pixelCount;
    int _shelfX, _shelfY, _shelfH;
    const int Pad = 1;

    public GlyphAtlas(int size, int bytesPerPixel = 1)
    {
        Size = size;
        BytesPerPixel = bytesPerPixel;
        _shelfX = Pad;
        _shelfY = Pad;
    }

    public int TileCount => _rasterized.Count;

    /// <summary>
    /// How many times the atlas has been emptied. Tiles from an earlier generation are gone: a scene that drew
    /// them must be painted again, and a renderer uploads afresh.
    /// </summary>
    public int Generation { get; private set; }

    /// <summary>Place a rasterized glyph (<paramref name="w"/> by <paramref name="h"/>, its top-left at an offset from the pen).</summary>
    public AtlasTile Add(int offsetX, int offsetY, int w, int h, ReadOnlySpan<byte> pixels) =>
        TryAdd(offsetX, offsetY, w, h, pixels, out var tile) ? tile : throw new InvalidOperationException("Glyph atlas full");

    /// <summary>Place a tile if there is room; false when the atlas is full.</summary>
    public bool TryAdd(int offsetX, int offsetY, int w, int h, ReadOnlySpan<byte> pixels, out AtlasTile tile)
    {
        int bytes = w * h * BytesPerPixel;
        if (pixels.Length != bytes) throw new ArgumentException($"A {w}x{h} tile takes {bytes} bytes, not {pixels.Length}.", nameof(pixels));
        tile = default;
        if (w + 2 * Pad > Size || h + 2 * Pad > Size) return false;
        int shelfX = _shelfX, shelfY = _shelfY, shelfH = _shelfH;
        if (shelfX + w + Pad > Size) { shelfX = Pad; shelfY += shelfH + Pad; shelfH = 0; }
        if (shelfY + h + Pad > Size) return false;
        _shelfX = shelfX + w + Pad;
        _shelfY = shelfY;
        _shelfH = Math.Max(shelfH, h);
        if (_pixelCount + bytes > _pixels.Length)
            Array.Resize(ref _pixels, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(16 * 1024, _pixelCount + bytes)));
        pixels.CopyTo(_pixels.AsSpan(_pixelCount));
        _rasterized.Add((shelfX, shelfY, w, h, _pixelCount));
        _pixelCount += bytes;
        tile = new AtlasTile(offsetX, offsetY, w, h, shelfX, shelfY);
        return true;
    }

    /// <summary>Empty the atlas: every tile is forgotten and the generation moves on.</summary>
    public void Reset()
    {
        _rasterized.Clear();
        _pixelCount = 0;
        _shelfX = Pad;
        _shelfY = Pad;
        _shelfH = 0;
        Generation++;
    }

    /// <summary>
    /// Every tile rasterized in this generation, in order. Append-only within a generation, so several
    /// renderers (one per GPU target) can each upload from their own cursor.
    /// </summary>
    public int RasterizedCount => _rasterized.Count;

    /// <summary>Where the <paramref name="index"/>th tile of this generation sits, and its pixels (valid until the next add or reset).</summary>
    public (int X, int Y, int W, int H) RasterizedTile(int index, out ReadOnlySpan<byte> pixels)
    {
        var (x, y, w, h, offset) = _rasterized[index];
        pixels = _pixels.AsSpan(offset, w * h * BytesPerPixel);
        return (x, y, w, h);
    }
}
