using Iodine.CSUI.Typography;

using StbImageSharp;

namespace Iodine.CSUI;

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

/// <summary>
/// Where a line of mixed sizes sits in its paragraph: its top, its height (as tall as its tallest text needs
/// above and below the baseline) and its baseline, from the top. Logical px.
/// </summary>
internal readonly record struct LineBox(float Top, float Height, float Baseline);

/// <summary>
/// How a run of rich text paints: its size and colour, and the lines drawn under or through it (offsets down
/// from the baseline and thicknesses, logical px).
/// </summary>
internal readonly record struct RunPaint(float Size, Rgba Color, bool Underline, bool Strikethrough,
    float UnderlineOffset, float UnderlineThickness, float StrikeOffset, float StrikeThickness);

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
    /// <summary>
    /// How glyph edges are antialiased: in grey, or per colour subpixel in this order. With subpixel text the
    /// coverage atlas holds RGBA texels, and a renderer draws glyphs in three passes, one a colour channel (a
    /// turned or skewed glyph, or one drawn into a transparent target, falls back to grey).
    /// </summary>
    public SubpixelOrder Subpixel { get; }
    public GlyphAtlas ColorAtlas { get; }
    /// <summary>The GPU pages images are drawn from, shared by the windows that share this text system.</summary>
    public ImagePages Images { get; } = new();
    /// <summary>Vector paths rasterized into <see cref="Atlas"/> for drawing.</summary>
    public PathCache Paths { get; }
    readonly GlyphRasterizer _raster = new();
    readonly Dictionary<GlyphKey, AtlasTile> _tiles = new();
    readonly Dictionary<GlyphKey, AtlasTile> _colorTiles = new();
    readonly Dictionary<(GlyphKey, uint), AtlasTile> _textColorTiles = new();   // glyphs painted partly in the text colour, by that colour
    ColorPainter? _painter;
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

    /// <summary>
    /// A text system whose glyph atlas is <paramref name="atlasSize"/> texels square, drawing text antialiased by
    /// <paramref name="subpixel"/> (by default, what <see cref="SubpixelText.ForPlatform"/> says).
    /// </summary>
    public TextSystem(int atlasSize = 2048, SubpixelOrder? subpixel = null)
    {
        Subpixel = subpixel ?? SubpixelText.ForPlatform();
        Fonts = new FontCollection();
        Shaper = new TextShaper(Fonts);
        // Subpixel text keeps three coverages a texel (red, green and blue; the fourth byte is their mean), and
        // paths and the rest keep grey in all three.
        Atlas = new GlyphAtlas(atlasSize, Subpixel == SubpixelOrder.None ? 1 : 4);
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
        if (_scratch.Length < bytes)
        {
            _scratch = new byte[System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(bytes, 4096))];
        }

        var s = _scratch.AsSpan(0, bytes);
        s.Clear();
        return s;
    }
    byte[] _scratch = [];

    /// <summary>Put grey coverage in the atlas (spread to all three channels in a subpixel atlas).</summary>
    internal AtlasTile AddMono(int left, int top, int w, int h, ReadOnlySpan<byte> px)
    {
        if (Atlas.BytesPerPixel == 4)
        {
            int n = w * h;
            if (_wide.Length < n * 4)
            {
                _wide = new byte[System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(n * 4, 4096))];
            }

            var wide = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(_wide.AsSpan(0, n * 4));
            for (int i = 0; i < n; i++)
            {
                wide[i] = px[i] * 0x01010101u;
            }

            return AddCoverage(left, top, w, h, _wide.AsSpan(0, n * 4));
        }
        return AddCoverage(left, top, w, h, px);
    }
    byte[] _wide = [];

    AtlasTile AddCoverage(int left, int top, int w, int h, ReadOnlySpan<byte> px)
    {
        if (Atlas.TryAdd(left, top, w, h, px, out var tile))
        {
            return tile;
        }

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
        if (ColorAtlas.TryAdd(left, top, w, h, px, out var tile))
        {
            return tile;
        }

        ColorAtlas.Reset();
        _colorTiles.Clear();
        _textColorTiles.Clear();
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
        if (_current.TryGetValue(key, out var line))
        {
            return line;
        }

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
            GlyphStart = 0,
            GlyphEnd = line.Glyphs.Length,
            TextStart = 0,
            TextEnd = line.Text.Length,
            Width = line.Width,
            PenStart = 0,
            PenEnd = line.Width,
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
            if (lineBounds.Intersect(contentMaskDevice).IsEmpty)
            {
                continue;
            }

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
                {
                    DrawGlyph(scene, glyphs[g], x + glyphs[g].X - pieceStart, baselineY, sizePx, scaleFactor, color, contentMaskDevice);
                }

                x += (piece.End < glyphs.Length ? glyphs[piece.End].X : p.ParagraphWidth) - pieceStart;
            }
            FlushRun(scene);
        }
    }

    /// <summary>
    /// Emit a paragraph whose runs differ in size, colour and decoration: lines at their own
    /// <paramref name="boxes"/>, and each glyph in the paint of the run holding its first character
    /// (<paramref name="runStarts"/> ascending, run k painting as <c>paints[runPaint[k]]</c>). Underlines and
    /// strikethroughs go over the line's glyphs, one bar for each stretch of a run.
    /// </summary>
    internal void PaintRichLines(Scene scene, ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, ReadOnlySpan<TextLine> lines,
        ReadOnlySpan<LineBox> boxes, ReadOnlySpan<int> runStarts, ReadOnlySpan<int> runPaint, ReadOnlySpan<RunPaint> paints,
        in ParagraphPaint p, Point origin, in Bounds contentMaskDevice, float scaleFactor)
    {
        int run = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            ref readonly var line = ref lines[i];
            var box = boxes[i];
            float top = origin.Y + box.Top;
            float overhang = box.Height;
            var lineBounds = new Bounds((origin.X - overhang) * scaleFactor, (top - overhang) * scaleFactor,
                (MathF.Max(p.BoxWidth, line.PenEnd - line.PenStart) + 2 * overhang) * scaleFactor, (box.Height + 2 * overhang) * scaleFactor);
            if (lineBounds.Intersect(contentMaskDevice).IsEmpty)
            {
                continue;
            }

            float baselineY = MathF.Round((top + box.Baseline) * scaleFactor);
            float x = origin.X + (p.BoxWidth > 0 ? TextLayout.AlignOffset(line, p.BoxWidth, p.Align, p.BaseLevel) : 0);
            int count = TextLayout.VisualPieces(text, glyphs, line, p.BaseLevel, ref _pieces);
            _barCount = 0;
            for (int k = 0; k < count; k++)
            {
                var piece = _pieces[k];
                float pieceStart = glyphs[piece.Start].X;
                for (int g = piece.Start; g < piece.End; g++)
                {
                    int cluster = glyphs[g].Cluster;
                    // Clusters mostly rise through a line: look from the run found last before searching.
                    if (!(cluster >= runStarts[run] && (run + 1 == runStarts.Length || cluster < runStarts[run + 1])))
                    {
                        int at = runStarts.BinarySearch(cluster);
                        run = at >= 0 ? at : Math.Max(0, ~at - 1);
                    }
                    int paint = runPaint[run];
                    ref readonly var rp = ref paints[paint];
                    float gx = x + glyphs[g].X - pieceStart;
                    DrawGlyph(scene, glyphs[g], gx, baselineY, rp.Size * scaleFactor, scaleFactor, rp.Color, contentMaskDevice);
                    if (rp.Underline || rp.Strikethrough)
                    {
                        AddBar(paint, gx, gx + TextLayout.Advance(glyphs, g, p.ParagraphWidth));
                    }
                }
                x += (piece.End < glyphs.Length ? glyphs[piece.End].X : p.ParagraphWidth) - pieceStart;
            }
            FlushRun(scene);
            for (int b = 0; b < _barCount; b++)
            {
                var bar = _bars[b];
                ref readonly var rp = ref paints[bar.Paint];
                if (rp.Underline)
                {
                    Bar(scene, bar, baselineY, rp.UnderlineOffset, rp.UnderlineThickness, rp.Color, contentMaskDevice, scaleFactor);
                }

                if (rp.Strikethrough)
                {
                    Bar(scene, bar, baselineY, rp.StrikeOffset, rp.StrikeThickness, rp.Color, contentMaskDevice, scaleFactor);
                }
            }
        }
    }

    record struct TextBar(int Paint, float Left, float Right);
    TextBar[] _bars = new TextBar[8];
    int _barCount;

    /// <summary>Extend the last bar when the glyph continues it, else start one.</summary>
    void AddBar(int paint, float left, float right)
    {
        if (_barCount > 0)
        {
            ref var last = ref _bars[_barCount - 1];
            if (last.Paint == paint && MathF.Abs(last.Right - left) < 0.01f) { last.Right = right; return; }
        }
        if (_barCount == _bars.Length)
        {
            Array.Resize(ref _bars, _bars.Length * 2);
        }

        _bars[_barCount++] = new TextBar(paint, left, right);
    }

    static void Bar(Scene scene, TextBar bar, float baselineY, float offset, float thickness, Rgba color, in Bounds mask, float scale)
    {
        float h = MathF.Max(1, MathF.Round(thickness * scale));
        float y = MathF.Round(baselineY + offset * scale - h / 2);
        scene.InsertQuad(new QuadPrim
        {
            Bounds = new Bounds(bar.Left * scale, y, (bar.Right - bar.Left) * scale, h),
            ContentMask = mask,
            Background = color,
        });
    }

    /// <summary>
    /// Where font slot <paramref name="font"/> draws its underline and strikethrough at <paramref name="size"/>:
    /// offsets down from the baseline and thicknesses, logical px.
    /// </summary>
    internal (float UnderlineOffset, float UnderlineThickness, float StrikeOffset, float StrikeThickness) DecorationMetrics(byte font, float size)
    {
        var inst = Fonts.Slots[font];
        float s = inst.Scale(size);
        HB.OtMetricsGetPositionWithFallback(inst.Font, HB.MetricsUnderlineOffset, out int uo);
        HB.OtMetricsGetPositionWithFallback(inst.Font, HB.MetricsUnderlineSize, out int us);
        HB.OtMetricsGetPositionWithFallback(inst.Font, HB.MetricsStrikeoutOffset, out int so);
        HB.OtMetricsGetPositionWithFallback(inst.Font, HB.MetricsStrikeoutSize, out int ss);
        // The underline's offset is to its top edge in the post table; the bar is centred on the offset plus half its size.
        float ut = MathF.Max(us * s, size / 20), st = MathF.Max(ss * s, size / 20);
        return (-uo * s + ut / 2, ut, -so * s + st / 2, st);
    }

    void FlushRun(Scene scene)
    {
        if (_runCount == 0)
        {
            return;
        }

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
                if (right - left > room)
                {
                    goto done;
                }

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
        if (_ellipsis.TryGetValue((font, size), out var e))
        {
            return e;
        }

        var inst = Fonts.Slots[font];
        HB.FontGetNominalGlyph(inst.Font, 0x2026, out uint glyph);
        e = ((ushort)glyph, HB.FontGetGlyphHAdvance(inst.Font, glyph) * inst.Scale(size));
        _ellipsis[(font, size)] = e;
        return e;
    }

    void DrawGlyph(Scene scene, in ShapedGlyph g, float penX, float baselineY, float sizePx, float scale, Rgba color, in Bounds mask)
    {
        if (g.Font == FontCollection.NoFont)
        {
            return;
        }

        float x = (penX + g.Dx / 64f) * scale;
        float y = baselineY + MathF.Round(g.Dy / 64f * scale);
        var inst = Fonts.Slots[g.Font];
        if (inst.Face.IsColor)
        {
            var c = ColorTile(g.Font, inst, g.Id, sizePx, color);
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
            if (c.Width == 0)
            {
                return;
            }
        }
        float fx = MathF.Floor(x);
        int variant = (int)((x - fx) * SubpixelVariants);
        var tile = MonoTile(g.Font, inst, g.Id, sizePx, variant);
        if (tile.Width == 0)
        {
            return;
        }

        if (_runCount == _run.Length)
        {
            Array.Resize(ref _run, _run.Length * 2);
        }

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
        if (_recentKeys[slot] == key && _recentSet[slot])
        {
            return _recentTiles[slot];
        }

        if (_tiles.TryGetValue(key, out var t)) { (_recentKeys[slot], _recentTiles[slot], _recentSet[slot]) = (key, t, true); return t; }
        if (!inst.Face.HasOutlines)
        {
            t = SystemTile(inst, glyph, sizePx, variant);
        }
        else if (Subpixel != SubpixelOrder.None)
        {
            t = LcdTile(inst, glyph, sizePx, variant);
        }
        else if (!_raster.Collect(inst.Font, glyph, inst.Scale(sizePx), variant / (float)SubpixelVariants))
        {
            t = default;
        }
        else
        {
            var px = Scratch(_raster.Width * _raster.Height);
            _raster.Fill(px, _raster.Left, _raster.Top, _raster.Width, _raster.Height);
            t = AddMono(_raster.Left, _raster.Top, _raster.Width, _raster.Height, px);
        }
        _tiles[key] = t;
        return t;
    }

    /// <summary>
    /// A glyph of a face whose outlines HarfBuzz can't read (Apple's hvgl, as PingFang UI keeps its own), drawn by
    /// the platform: grey coverage, in a sub-pixel atlas too.
    /// </summary>
    AtlasTile SystemTile(FontInstance inst, ushort glyph, float sizePx, int variant)
    {
        var px = Fonts.System.RasterizeGlyph(inst.Face, glyph, sizePx, inst.Weight, variant / (float)SubpixelVariants,
            out int left, out int top, out int w, out int h);
        return px == null ? default : AddMono(left, top, w, h, px);
    }

    // FreeType's default LCD filter: each subpixel's coverage spread over its neighbours, two each way, so a
    // stroke's colour fringes are faint and its total coverage is kept (the weights sum to 256).
    static ReadOnlySpan<int> LcdFilter => [8, 77, 86, 77, 8];

    /// <summary>
    /// A glyph's subpixel coverage: rasterized at three times the width, filtered, and each pixel's three
    /// subpixels taken as its red, green and blue (or blue, green and red), with their mean in the fourth byte.
    /// </summary>
    AtlasTile LcdTile(FontInstance inst, ushort glyph, float sizePx, int variant)
    {
        float s = inst.Scale(sizePx);
        float shift = variant / (float)SubpixelVariants;
        if (!_raster.Collect(inst.Font, glyph, new System.Numerics.Matrix3x2(3 * s, 0, 0, -s, 3 * shift, 0)))
        {
            return default;
        }

        int left = (int)MathF.Floor((_raster.Left - 2) / 3f), right = (int)MathF.Ceiling((_raster.Left + _raster.Width + 2) / 3f);
        int w = right - left, h = _raster.Height, w3 = w * 3;
        if (_coverage.Length < w3 * h)
        {
            _coverage = new byte[System.Numerics.BitOperations.RoundUpToPowerOf2((uint)(w3 * h))];
        }

        var cov = _coverage.AsSpan(0, w3 * h);
        _raster.Fill(cov, left * 3, _raster.Top, w3, h);
        var px = Scratch(w * h * 4);
        var filter = LcdFilter;
        int red = Subpixel == SubpixelOrder.Bgr ? 2 : 0;
        for (int y = 0; y < h; y++)
        {
            var row = cov.Slice(y * w3, w3);
            for (int x = 0; x < w; x++)
            {
                int o = (y * w + x) * 4, total = 0;
                for (int c = 0; c < 3; c++)
                {
                    int k = x * 3 + c, sum = 0;
                    for (int j = -2; j <= 2; j++)
                    {
                        int at = k + j;
                        if ((uint)at < (uint)w3)
                        {
                            sum += filter[j + 2] * row[at];
                        }
                    }
                    int v = (sum + 128) >> 8;
                    px[o + (c == 1 ? 1 : c == 0 ? red : 2 - red)] = (byte)v;
                    total += v;
                }
                px[o + 3] = (byte)((total + 1) / 3);
            }
        }
        return AddCoverage(left, _raster.Top, w, h, px);
    }

    const float TextColored = -2;   // a tile width meaning "painted partly in the text colour: look it up by that colour"

    /// <summary>
    /// A colour glyph's tile; Width 0 for an empty glyph, -1 for one with no colour data (draw its outline). The
    /// sources go in order: PNG strikes, COLRv1 paint, COLRv0 layers, then the platform's own rasterizer. A glyph
    /// painted partly in the text colour (palette entry 0xFFFF) gets a tile for each text colour it is drawn in;
    /// the colour's alpha is applied when it is drawn, so only its red, green and blue pick the tile.
    /// </summary>
    AtlasTile ColorTile(byte font, FontInstance inst, ushort glyph, float sizePx, Rgba color)
    {
        var key = new GlyphKey(font, glyph, Quantize(sizePx), 0);
        if (_colorTiles.TryGetValue(key, out var t) && t.Width != TextColored)
        {
            return t;
        }

        uint rgb = Opaque(color);
        if (t.Width == TextColored)
        {
            return _textColorTiles.TryGetValue((key, rgb), out var tc) ? tc : _textColorTiles[(key, rgb)] = Paint(inst, glyph, sizePx, rgb, out _);
        }

        t = Paint(inst, glyph, sizePx, rgb, out bool textColored);
        if (textColored)
        {
            _textColorTiles[(key, rgb)] = t;
            t = new AtlasTile(0, 0, TextColored, 0, 0, 0);
        }
        _colorTiles[key] = t;
        return textColored ? _textColorTiles[(key, rgb)] : t;
    }

    AtlasTile Paint(FontInstance inst, ushort glyph, float sizePx, uint rgb, out bool textColored)
    {
        textColored = false;
        var t = new AtlasTile(0, 0, -1, 0, 0, 0);   // no colour data: draw the outline
        if (inst.Face.HasPng)
        {
            t = PngTile(inst, glyph, sizePx);
        }

        if (t.Width < 0 && inst.Face.HasPaint)
        {
            t = PaintTile(inst, glyph, sizePx, rgb, out textColored);
        }

        if (t.Width < 0 && inst.Face.HasLayers)
        {
            t = LayerTile(inst, glyph, sizePx, rgb, out textColored);
        }

        if (t.Width < 0 && Fonts.System.RasterizeColorGlyph(inst.Face, glyph, sizePx, out int left, out int top, out int w, out int h) is { } px)
        {
            t = AddColor(left, top, w, h, px);
        }

        return t;
    }

    /// <summary><paramref name="c"/> as RGBA bytes (red lowest) with full alpha.</summary>
    static uint Opaque(Rgba c) =>
        (uint)(Math.Clamp(c.R, 0, 1) * 255 + 0.5f) | (uint)(Math.Clamp(c.G, 0, 1) * 255 + 0.5f) << 8 | (uint)(Math.Clamp(c.B, 0, 1) * 255 + 0.5f) << 16 | 0xFF000000u;

    /// <summary>COLR version 1: the glyph's paint graph, painted on the CPU.</summary>
    AtlasTile PaintTile(FontInstance inst, ushort glyph, float sizePx, uint rgb, out bool textColored)
    {
        _painter ??= new ColorPainter(_raster);
        if (!_painter.Paint(inst, glyph, sizePx, rgb, out int left, out int top, out int w, out int h, out textColored))
        {
            return new AtlasTile(0, 0, -1, 0, 0, 0);
        }

        var px = Scratch(w * h * 4);
        _painter.CopyTo(px);
        return AddColor(left, top, w, h, px);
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
            if (length == 0)
            {
                return new AtlasTile(0, 0, -1, 0, 0, 0);
            }

            if (HB.FontGetGlyphExtents(inst.Font, glyph, out var ext) == 0)
            {
                return default;
            }

            ImageResult image;
            using (var stream = new UnmanagedMemoryStream(data, length))
            {
                image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
            }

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
            if (blob != IntPtr.Zero)
            {
                HB.BlobDestroy(blob);
            }

            HB.FontSetPpem(inst.Font, 0, 0);
        }
    }

    /// <summary>COLR version 0: outline layers, each filled with a palette colour, composited in order.</summary>
    AtlasTile LayerTile(FontInstance inst, ushort glyph, float sizePx, uint rgb, out bool textColored)
    {
        textColored = false;
        var face = inst.Face.Face;
        uint count = 0;
        uint total = HB.OtColorGlyphGetLayers(face, glyph, 0, ref count, null);
        if (total == 0)
        {
            return new AtlasTile(0, 0, -1, 0, 0, 0);
        }

        var layers = new HB.ColorLayer[total];
        count = total;
        fixed (HB.ColorLayer* l = layers)
        {
            HB.OtColorGlyphGetLayers(face, glyph, 0, ref count, l);
        }

        uint colorCount = 0;
        uint paletteSize = HB.OtColorPaletteGetColors(face, 0, 0, ref colorCount, null);
        var palette = new uint[paletteSize];
        colorCount = paletteSize;
        fixed (uint* c = palette)
        {
            HB.OtColorPaletteGetColors(face, 0, 0, ref colorCount, c);
        }

        float s = inst.Scale(sizePx);
        int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        foreach (var layer in layers)
        {
            if (!_raster.Collect(inst.Font, layer.Glyph, s, 0))
            {
                continue;
            }

            left = Math.Min(left, _raster.Left);
            top = Math.Min(top, _raster.Top);
            right = Math.Max(right, _raster.Left + _raster.Width);
            bottom = Math.Max(bottom, _raster.Top + _raster.Height);
        }
        if (left >= right || top >= bottom)
        {
            return default;
        }

        int w = right - left, h = bottom - top;
        var px = Scratch(w * h * 4);
        if (_coverage.Length < w * h)
        {
            _coverage = new byte[w * h];
        }

        foreach (var layer in layers)
        {
            if (!_raster.Collect(inst.Font, layer.Glyph, s, 0))
            {
                continue;
            }

            _raster.Fill(_coverage, left, top, w, h);
            // hb_color_t is BGRA in its bytes from high to low; 0xFFFF means the text colour.
            uint c;
            if (layer.ColorIndex < palette.Length)
            {
                c = palette[layer.ColorIndex];
            }
            else
            {
                textColored = true;
                c = (rgb & 0xFF) << 8 | (rgb >> 8 & 0xFF) << 16 | (rgb >> 16 & 0xFF) << 24 | 0xFF;
            }
            float cb = (c >> 24) / 255f, cg = ((c >> 16) & 0xFF) / 255f, cr = ((c >> 8) & 0xFF) / 255f, ca = (c & 0xFF) / 255f;
            for (int i = 0; i < w * h; i++)
            {
                float a = _coverage[i] / 255f * ca;
                if (a <= 0)
                {
                    continue;
                }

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
                    if (wy <= 0)
                    {
                        continue;
                    }

                    for (int ix = (int)sx0; ix < sx1; ix++)
                    {
                        float wx = MathF.Min(ix + 1, sx1) - MathF.Max(ix, sx0);
                        if (wx <= 0)
                        {
                            continue;
                        }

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
                if (area <= 0)
                {
                    continue;
                }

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
        TryAdd(offsetX, offsetY, w, h, pixels, out var tile) ? tile : throw new InvalidOperationException("Iodine: Glyph atlas full");

    /// <summary>Place a tile if there is room; false when the atlas is full.</summary>
    public bool TryAdd(int offsetX, int offsetY, int w, int h, ReadOnlySpan<byte> pixels, out AtlasTile tile)
    {
        int bytes = w * h * BytesPerPixel;
        if (pixels.Length != bytes)
        {
            throw new ArgumentException($"Iodine: A {w}x{h} tile takes {bytes} bytes, not {pixels.Length}.", nameof(pixels));
        }

        tile = default;
        if (w + 2 * Pad > Size || h + 2 * Pad > Size)
        {
            return false;
        }

        int shelfX = _shelfX, shelfY = _shelfY, shelfH = _shelfH;
        if (shelfX + w + Pad > Size) { shelfX = Pad; shelfY += shelfH + Pad; shelfH = 0; }
        if (shelfY + h + Pad > Size)
        {
            return false;
        }

        _shelfX = shelfX + w + Pad;
        _shelfY = shelfY;
        _shelfH = Math.Max(shelfH, h);
        if (_pixelCount + bytes > _pixels.Length)
        {
            Array.Resize(ref _pixels, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(16 * 1024, _pixelCount + bytes)));
        }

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
