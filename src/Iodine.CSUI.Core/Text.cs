using Iodine.CSUI.Typography;

using StbImageSharp;

namespace Iodine.CSUI;

/// <summary>The size and baseline of a shaped line, in logical pixels.</summary>
/// <param name="FontSize">The font size the line was shaped at.</param>
/// <param name="Width">The line's width.</param>
/// <param name="Ascent">The baseline's distance from the line's top.</param>
/// <param name="LineHeight">The line's height.</param>
internal readonly record struct LineMetrics(float FontSize, float Width, float Ascent, float LineHeight);

/// <summary>A single line of shaped text, kept as an object.</summary>
/// <remarks>
/// <see cref="TextSystem.Shape(string, float)"/> caches these for the inspector. Text nodes keep their
/// glyphs in arenas with no object per line.
/// </remarks>
internal sealed class ShapedLine
{
    /// <summary>Represents the text that was shaped.</summary>
    public required string Text;

    /// <summary>Represents the font size the line was shaped at, in logical pixels.</summary>
    public required float FontSize;

    /// <summary>Represents the line's width, in logical pixels.</summary>
    public required float Width;

    /// <summary>Represents the baseline's distance from the line's top, in logical pixels.</summary>
    public required float Ascent;

    /// <summary>Represents the line's height, in logical pixels.</summary>
    public required float LineHeight;

    /// <summary>Represents the line's shaped glyphs, in the order of the text.</summary>
    public required ShapedGlyph[] Glyphs;

    /// <summary>Represents what shaping found about the text as a paragraph: its width, primary font and direction.</summary>
    public required ShapedParagraph Paragraph;

    /// <summary>Initializes a new instance of the <see cref="ShapedLine"/> class.</summary>
    /// <remarks>Every field is required, so set them all in an object initializer.</remarks>
    public ShapedLine()
    {
    }

    /// <summary>Gets the line's size and baseline.</summary>
    /// <value>The line's <see cref="FontSize"/>, <see cref="Width"/>, <see cref="Ascent"/> and <see cref="LineHeight"/>.</value>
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

/// <summary>Describes how a paragraph's lines are painted: its metrics, direction, alignment and box.</summary>
/// <param name="FontSize">The font size, in logical pixels.</param>
/// <param name="LineHeight">The height of each line, in logical pixels.</param>
/// <param name="Ascent">The baseline's distance from a line's top, in logical pixels.</param>
/// <param name="ParagraphWidth">The width of the whole paragraph shaped on one line, which is where its last glyph's advance ends, in logical pixels.</param>
/// <param name="BaseLevel">The paragraph's bidi embedding level: even for left to right, odd for right to left.</param>
/// <param name="PrimaryFont">The font slot of the paragraph's primary font, which draws the ellipsis.</param>
/// <param name="Align">How lines sit in the box, when <see cref="BoxWidth"/> is greater than 0.</param>
/// <param name="BoxWidth">The width of the box lines are aligned in, in logical pixels, or 0 to start each line at the origin.</param>
/// <param name="Ellipsis">A value indicating whether the last line ends in "…" when the text was cut short or doesn't fit the box.</param>
/// <param name="Truncated">A value indicating whether the text was cut short at a line limit, so that more follows the last line.</param>
/// <param name="Underline">A value indicating whether each line has a line under it.</param>
/// <param name="Strikethrough">A value indicating whether each line has a line through it.</param>
internal readonly record struct ParagraphPaint(
    float FontSize, float LineHeight, float Ascent, float ParagraphWidth, byte BaseLevel, byte PrimaryFont,
    TextAlign Align = TextAlign.Start, float BoxWidth = 0, bool Ellipsis = false, bool Truncated = false,
    bool Underline = false, bool Strikethrough = false);

/// <summary>
/// Holds the text machinery of a UI thread: the fonts, the shaper, a glyph rasterizer and two atlases.
/// </summary>
/// <remarks>
/// One atlas holds coverage for ordinary glyphs and paths, the other color for emoji. Glyphs are drawn at device
/// pixels with 4 horizontal subpixel positions. Shaped lines asked for by string are cached for a frame; entries
/// untouched for a whole frame are dropped at <see cref="EndFrame"/>.
/// </remarks>
public sealed unsafe class TextSystem : IDisposable
{
    /// <summary>Gets the fonts the system shapes and draws with.</summary>
    /// <value>The font collection, whose slots glyphs name.</value>
    public FontCollection Fonts { get; }

    /// <summary>Gets the shaper that turns text into glyphs.</summary>
    /// <value>The shaper, which works in <see cref="Fonts"/>.</value>
    internal TextShaper Shaper { get; }

    /// <summary>Gets the atlas of coverage tiles for glyphs and paths.</summary>
    /// <value>The coverage atlas: one byte a texel, or four with subpixel text.</value>
    /// <remarks>
    /// With subpixel text each texel holds three coverages, red, green and blue, and their mean in the fourth byte.
    /// Paths and other grayscale coverage put the same value in all three.
    /// </remarks>
    internal GlyphAtlas Atlas { get; }

    /// <summary>Gets how glyph edges are antialiased: in grayscale, or per color subpixel in this order.</summary>
    /// <value>The subpixel order, or <see cref="SubpixelOrder.None"/> for grayscale.</value>
    /// <remarks>
    /// With subpixel text the coverage atlas holds RGBA texels, and a renderer draws glyphs in three passes, one a
    /// color channel. A turned or skewed glyph, or one drawn into a transparent target, falls back to grayscale.
    /// </remarks>
    public SubpixelOrder Subpixel { get; }

    /// <summary>Gets the atlas of color glyph tiles, such as emoji.</summary>
    /// <value>The color atlas: four bytes a texel, premultiplied.</value>
    internal GlyphAtlas ColorAtlas { get; }

    /// <summary>Gets the GPU pages images are drawn from.</summary>
    /// <value>The image pages, shared by the windows that share this text system.</value>
    internal ImagePages Images { get; } = new();

    /// <summary>Gets the cache of vector paths rasterized into <see cref="Atlas"/> for drawing.</summary>
    /// <value>The path cache.</value>
    internal PathCache Paths { get; }
    readonly GlyphRasterizer _raster = new();
    readonly Dictionary<GlyphKey, AtlasTile> _tiles = new();
    readonly Dictionary<GlyphKey, AtlasTile> _colorTiles = new();
    readonly Dictionary<(GlyphKey, uint), AtlasTile> _textColorTiles = new();
    ColorPainter? _painter;
    readonly GlyphKey[] _recentKeys = new GlyphKey[1024];
    readonly AtlasTile[] _recentTiles = new AtlasTile[1024];
    readonly bool[] _recentSet = new bool[1024];
    readonly Dictionary<(byte Font, float Size), (ushort Glyph, float Advance)> _ellipsis = new();
    readonly CharacterSize[] _characters = new CharacterSize[CharacterSlots];
    int _characterCount, _characterNext, _charactersRegistered;
    LinePiece[] _pieces = new LinePiece[16];
    SpritePrim[] _run = new SpritePrim[64];
    int _runCount;
    byte[] _coverage = new byte[4096];

    /// <summary>
    /// How many fonts' character widths are remembered. A window asks for one or two, which are found first. Each is looked at
    /// in turn, as no two then share a place: that many in use shape nothing, whichever they are.
    /// </summary>
    internal const int CharacterSlots = 16;

    /// <summary>How wide a character was found to be in a font, a size and a spacing.</summary>
    record struct CharacterSize(TextFont Font, float Size, float Spacing, float Width);

    /// <summary>Represents the default line height as a multiple of the font size.</summary>
    internal const float LineHeightFactor = 1.3f;

    /// <summary>Represents the number of horizontal subpixel positions a glyph is rasterized at.</summary>
    internal const int SubpixelVariants = 4;

    Dictionary<(string, float), ShapedLine> _current = new();
    Dictionary<(string, float), ShapedLine> _previous = new();

    /// <summary>Initializes a new instance of the <see cref="TextSystem"/> class.</summary>
    /// <param name="atlasSize">The width and height of the coverage atlas, in texels.</param>
    /// <param name="subpixel">How glyph edges are antialiased, or <see langword="null"/> for what <see cref="SubpixelText.ForPlatform"/> says.</param>
    public TextSystem(int atlasSize = 2048, SubpixelOrder? subpixel = null)
    {
        Subpixel = subpixel ?? SubpixelText.ForPlatform();
        Fonts = new FontCollection();
        Shaper = new TextShaper(Fonts);
        Atlas = new GlyphAtlas(atlasSize, Subpixel == SubpixelOrder.None ? 1 : 4);
        ColorAtlas = new GlyphAtlas(1024, 4);
        Paths = new PathCache(this);
    }

    /// <summary>Gets a number that moves on whenever an atlas is emptied.</summary>
    /// <value>The sum of both atlases' generations.</value>
    /// <remarks>A scene painted under an older value must be painted again.</remarks>
    internal int AtlasGeneration => Atlas.Generation + ColorAtlas.Generation;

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

        ResetColorAtlas();
        return ColorAtlas.Add(left, top, w, h, px);
    }

    void ResetColorAtlas()
    {
        ColorAtlas.Reset();
        _colorTiles.Clear();
        _textColorTiles.Clear();
    }

    /// <summary>Empty both atlases and forget every tile in them, as in a text system just made.</summary>
    /// <remarks>Fonts, faces and shaped lines are kept.</remarks>
    internal void EmptyAtlases()
    {
        ResetAtlas();
        ResetColorAtlas();
    }

    /// <summary>Creates a text system with the default atlas size and the platform's subpixel order.</summary>
    /// <returns>A new text system.</returns>
    public static TextSystem CreateDefault() => new();

    /// <summary>Gets the file of the default interface font.</summary>
    /// <value>The path of the font file <see cref="FontFamily.SystemUI"/> draws with at normal weight.</value>
    internal string PrimaryFontPath => Fonts.FaceFor(FontFamily.SystemUI, FontWeight.Normal, false).Path;

    /// <summary>Returns the default line height for a font size.</summary>
    /// <param name="fontSize">The font size, in logical pixels.</param>
    /// <returns><paramref name="fontSize"/> times <see cref="LineHeightFactor"/>, rounded to a whole pixel.</returns>
    public float LineHeight(float fontSize) => MathF.Round(fontSize * LineHeightFactor);

    /// <summary>Returns the metrics of a line in the default font, at the default line height.</summary>
    /// <param name="fontSize">The font size, in logical pixels.</param>
    /// <param name="width">The line's width, in logical pixels.</param>
    /// <returns>The line's size and baseline.</returns>
    internal LineMetrics Metrics(float fontSize, float width) =>
        Metrics(Fonts.Resolve(FontFamily.SystemUI, FontWeight.Normal, false, fontSize), fontSize, width);

    /// <summary>Returns the metrics of a line in a font slot, at the default line height.</summary>
    /// <remarks>The font's ascent and descent are centered in the line box, and the baseline is rounded to a whole pixel.</remarks>
    /// <param name="font">The font slot, an index into the slots of <see cref="Fonts"/>.</param>
    /// <param name="fontSize">The font size, in logical pixels.</param>
    /// <param name="width">The line's width, in logical pixels.</param>
    /// <returns>The line's size and baseline.</returns>
    internal LineMetrics Metrics(byte font, float fontSize, float width) => Metrics(font, fontSize, width, LineHeight(fontSize));

    /// <summary>Returns the metrics of a line of a given height in a font slot.</summary>
    /// <remarks>The font's ascent and descent are centered in the line box, and the baseline is rounded to a whole pixel.</remarks>
    /// <param name="font">The font slot, an index into the slots of <see cref="Fonts"/>.</param>
    /// <param name="fontSize">The font size, in logical pixels.</param>
    /// <param name="width">The line's width, in logical pixels.</param>
    /// <param name="lh">The line's height, in logical pixels.</param>
    /// <returns>The line's size and baseline.</returns>
    internal LineMetrics Metrics(byte font, float fontSize, float width, float lh)
    {
        var inst = Fonts.Slots[font];
        float s = inst.Scale(fontSize);
        float asc = inst.Ascender * s, desc = -inst.Descender * s;
        float baseline = MathF.Round((lh - (asc + desc)) / 2 + asc);
        return new LineMetrics(fontSize, width, baseline, lh);
    }

    /// <summary>Returns how wide a character is in a text style: the advance of a "0" and the space after it.</summary>
    /// <remarks>
    /// It is shaped as the style's text is, so a font's features, its optical sizes and the font that stands in for one
    /// without figures all count. What was found is kept, so that every row in view may ask in every layout.
    /// </remarks>
    /// <param name="style">The text style.</param>
    /// <returns>The width, in logical pixels.</returns>
    internal float CharacterWidth(in TextStyle style)
    {
        var font = style.Font;
        float size = style.ShownSize, spacing = style.SpacingPx;
        int registered = FontRegistry.Version;
        if (registered != _charactersRegistered)
        {
            (_characterCount, _characterNext, _charactersRegistered) = (0, 0, registered);
        }

        foreach (ref readonly var known in _characters.AsSpan(0, _characterCount))
        {
            if (known.Size == size && known.Spacing == spacing && known.Font == font)
            {
                return known.Width;
            }
        }

        float width = Shaper.Shape("0", font, size, spacing: spacing).Width;
        _characters[_characterNext] = new CharacterSize(font, size, spacing, width);
        _characterNext = (_characterNext + 1) % CharacterSlots;
        _characterCount = Math.Min(_characterCount + 1, CharacterSlots);
        return width;
    }

    /// <summary>Shapes a line of text in the default font, cached for a frame.</summary>
    /// <remarks>
    /// A line asked for in this frame or the one before comes from the cache. <see cref="EndFrame"/> drops the lines
    /// not asked for in the frame it ends.
    /// </remarks>
    /// <param name="text">The text, shaped on one line.</param>
    /// <param name="fontSize">The font size, in logical pixels.</param>
    /// <returns>The shaped line.</returns>
    internal ShapedLine Shape(string text, float fontSize)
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

    /// <summary>Shapes a line of text in the default font without touching the frame cache.</summary>
    /// <param name="text">The text, shaped on one line.</param>
    /// <param name="fontSize">The font size, in logical pixels.</param>
    /// <returns>A new shaped line.</returns>
    internal ShapedLine ShapeUncached(string text, float fontSize)
    {
        var p = Shaper.Shape(text, TextFont.Default, fontSize);
        var glyphs = Shaper.Glyphs.AsSpan(0, Shaper.GlyphCount).ToArray();
        var m = Metrics(p.PrimaryFont, fontSize, p.Width);
        return new ShapedLine { Text = text, FontSize = fontSize, Width = p.Width, Ascent = m.Ascent, LineHeight = m.LineHeight, Glyphs = glyphs, Paragraph = p };
    }

    /// <summary>Ends a frame for the line cache and the image pages.</summary>
    /// <remarks>
    /// Lines that <see cref="Shape(string, float)"/> was not asked for in the frame that ends are dropped, and
    /// <see cref="Images"/> lets go of the images drawn longest ago if it is over its budget.
    /// </remarks>
    internal void EndFrame()
    {
        (_previous, _current) = (_current, _previous);
        _current.Clear();
        Images.EndFrame();
    }

    /// <summary>Paints a shaped line on one line, its top-left at a point.</summary>
    /// <param name="scene">The scene to add the glyphs to.</param>
    /// <param name="line">The line to paint.</param>
    /// <param name="origin">The line's top-left, in logical pixels.</param>
    /// <param name="color">The text color.</param>
    /// <param name="contentMaskDevice">The rectangle the glyphs are clipped to, in device pixels.</param>
    /// <param name="scaleFactor">The number of device pixels in a logical pixel.</param>
    internal void Paint(Scene scene, ShapedLine line, Point origin, Rgba color, in Bounds contentMaskDevice, float scaleFactor)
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

    /// <summary>Paints lines of a shaped paragraph, the first line's top-left at a point.</summary>
    /// <remarks>
    /// Each line is aligned in the paragraph's box, and right-to-left text shows in visual order. Lines outside the
    /// clip are skipped before their glyphs reach the atlas. The last line ends in an ellipsis if
    /// <see cref="ParagraphPaint.Ellipsis"/> is set and the text was cut short or doesn't fit.
    /// </remarks>
    /// <param name="scene">The scene to add the glyphs to.</param>
    /// <param name="text">The paragraph's text.</param>
    /// <param name="glyphs">The paragraph's shaped glyphs, in the order of the text.</param>
    /// <param name="lines">The lines to paint, as wrapping made them.</param>
    /// <param name="p">How the paragraph is painted.</param>
    /// <param name="origin">The first line's top-left, in logical pixels.</param>
    /// <param name="color">The text color.</param>
    /// <param name="contentMaskDevice">The rectangle the glyphs are clipped to, in device pixels.</param>
    /// <param name="scaleFactor">The number of device pixels in a logical pixel.</param>
    internal void PaintLines(Scene scene, ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, ReadOnlySpan<TextLine> lines,
        in ParagraphPaint p, Point origin, Rgba color, in Bounds contentMaskDevice, float scaleFactor) =>
        PaintLines(scene, text, glyphs, lines, default, p, origin, color, contentMaskDevice, scaleFactor);

    /// <summary>Emit a paragraph's lines in one paint, each at its own box when <paramref name="boxes"/> holds one per line (lines grown for taller fallback glyphs), else one under the other.</summary>
    internal void PaintLines(Scene scene, ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, ReadOnlySpan<TextLine> lines,
        ReadOnlySpan<LineBox> boxes, in ParagraphPaint p, Point origin, Rgba color, in Bounds contentMaskDevice, float scaleFactor)
    {
        float sizePx = p.FontSize * scaleFactor;
        RunPaint marks = default;
        if (p.Underline || p.Strikethrough)
        {
            var d = DecorationMetrics(p.PrimaryFont, p.FontSize);
            marks = new RunPaint(p.FontSize, color, p.Underline, p.Strikethrough, d.UnderlineOffset, d.UnderlineThickness, d.StrikeOffset, d.StrikeThickness);
        }

        for (int i = 0; i < lines.Length; i++)
        {
            ref readonly var line = ref lines[i];
            float top = origin.Y + (boxes.IsEmpty ? i * p.LineHeight : boxes[i].Top);
            float height = boxes.IsEmpty ? p.LineHeight : boxes[i].Height;
            float overhang = p.FontSize;
            var lineBounds = new Bounds((origin.X - overhang) * scaleFactor, (top - overhang) * scaleFactor,
                (MathF.Max(p.BoxWidth, line.PenEnd - line.PenStart) + 2 * overhang) * scaleFactor, (height + 2 * overhang) * scaleFactor);
            if (!scene.MayShow(lineBounds, contentMaskDevice))
            {
                continue;
            }

            float baselineY = MathF.Round((top + (boxes.IsEmpty ? p.Ascent : boxes[i].Baseline)) * scaleFactor);
            float x = origin.X + (p.BoxWidth > 0 ? TextLayout.AlignOffset(line, p.BoxWidth, p.Align, p.BaseLevel) : 0);
            int count = TextLayout.VisualPieces(text, glyphs, line, p.BaseLevel, ref _pieces);
            if (i == lines.Length - 1 && EndsInDots(p, line))
            {
                float end = PaintEllipsized(scene, glyphs, line, p, origin.X, baselineY, sizePx, scaleFactor, color, contentMaskDevice, count);
                Bars(scene, marks, origin.X, end, baselineY, contentMaskDevice, scaleFactor);
                continue;
            }

            var (left, right) = Visible(line, x, p.BaseLevel);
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
            Bars(scene, marks, left, right, baselineY, contentMaskDevice, scaleFactor);
        }
    }

    /// <summary>Whether a paragraph's last line is cut to its box and ends in "…".</summary>
    internal static bool EndsInDots(in ParagraphPaint p, in TextLine last) => p.Ellipsis && (p.Truncated || last.Width > p.BoxWidth + TextLayout.Slack);

    /// <summary>How much of a line that ends in "…" is left for its text.</summary>
    internal float RoomBeforeDots(in ParagraphPaint p) => p.BoxWidth - Ellipsis(p.PrimaryFont, p.FontSize).Advance;

    /// <summary>
    /// Where a line drawn from <paramref name="x"/> shows: without the spaces it broke at, which hang past its end.
    /// </summary>
    internal static (float Left, float Right) Visible(in TextLine line, float x, byte baseLevel) =>
        (baseLevel & 1) == 0 ? (x, x + line.Width) : (x + line.PenEnd - line.PenStart - line.Width, x + line.PenEnd - line.PenStart);

    /// <summary>
    /// Emit a paragraph whose runs differ in size, colour and decoration: lines at their own
    /// <paramref name="boxes"/>, or one under the other when there are none, and each glyph in the paint of the run holding its first character
    /// (<paramref name="runStarts"/> ascending, run k painting as <c>paints[runPaint[k]]</c>). Underlines and
    /// strikethroughs go over the line's glyphs, one bar for each stretch that paints alike. A last line cut short ends in
    /// an ellipsis in the paragraph's own font and the first paint's colour.
    /// </summary>
    internal void PaintRichLines(Scene scene, ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, ReadOnlySpan<TextLine> lines,
        ReadOnlySpan<LineBox> boxes, ReadOnlySpan<int> runStarts, ReadOnlySpan<int> runPaint, ReadOnlySpan<RunPaint> paints,
        in ParagraphPaint p, Point origin, in Bounds contentMaskDevice, float scaleFactor)
    {
        int run = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            ref readonly var line = ref lines[i];
            var box = boxes.IsEmpty ? new LineBox(i * p.LineHeight, p.LineHeight, p.Ascent) : boxes[i];
            float top = origin.Y + box.Top;
            float overhang = box.Height;
            var lineBounds = new Bounds((origin.X - overhang) * scaleFactor, (top - overhang) * scaleFactor,
                (MathF.Max(p.BoxWidth, line.PenEnd - line.PenStart) + 2 * overhang) * scaleFactor, (box.Height + 2 * overhang) * scaleFactor);
            if (!scene.MayShow(lineBounds, contentMaskDevice))
            {
                continue;
            }

            float baselineY = MathF.Round((top + box.Baseline) * scaleFactor);
            float x = origin.X + (p.BoxWidth > 0 ? TextLayout.AlignOffset(line, p.BoxWidth, p.Align, p.BaseLevel) : 0);
            int count = TextLayout.VisualPieces(text, glyphs, line, p.BaseLevel, ref _pieces);
            var (visibleLeft, visibleRight) = Visible(line, x, p.BaseLevel);
            _barCount = 0;
            bool cut = i == lines.Length - 1 && EndsInDots(p, line);
            float limit = float.PositiveInfinity, end = origin.X;
            if (cut)
            {
                x = visibleLeft = origin.X;
                limit = origin.X + RoomBeforeDots(p);
                visibleRight = float.PositiveInfinity;
            }

            for (int k = 0; k < count; k++)
            {
                var piece = _pieces[k];
                float pieceStart = glyphs[piece.Start].X;
                for (int g = piece.Start; g < piece.End; g++)
                {
                    if (cut)
                    {
                        float right = x + glyphs[g].X - pieceStart + TextLayout.Advance(glyphs, g, p.ParagraphWidth);
                        if (right > limit)
                        {
                            k = count;
                            break;
                        }

                        end = right;
                    }

                    int cluster = glyphs[g].Cluster;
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
                        AddBar(paints, paint, gx, gx + TextLayout.Advance(glyphs, g, p.ParagraphWidth));
                    }
                }
                x += (piece.End < glyphs.Length ? glyphs[piece.End].X : p.ParagraphWidth) - pieceStart;
            }

            if (cut)
            {
                var (dots, dotsWidth) = Ellipsis(p.PrimaryFont, p.FontSize);
                DrawGlyph(scene, new ShapedGlyph { Id = dots, Font = p.PrimaryFont }, end, baselineY, p.FontSize * scaleFactor, scaleFactor,
                    paints[0].Color, contentMaskDevice);
                if (paints[0].Underline || paints[0].Strikethrough)
                {
                    AddBar(paints, 0, end, end + dotsWidth);
                }
            }

            FlushRun(scene);
            for (int b = 0; b < _barCount; b++)
            {
                var bar = _bars[b];
                Bars(scene, paints[bar.Paint], MathF.Max(bar.Left, visibleLeft), MathF.Min(bar.Right, visibleRight), baselineY, contentMaskDevice, scaleFactor);
            }
        }
    }

    record struct TextBar(int Paint, float Left, float Right);
    TextBar[] _bars = new TextBar[8];
    int _barCount;

    /// <summary>Extend the last bar when the glyph continues it, else start one.</summary>
    void AddBar(ReadOnlySpan<RunPaint> paints, int paint, float left, float right)
    {
        if (_barCount > 0)
        {
            ref var last = ref _bars[_barCount - 1];
            if (MathF.Abs(last.Right - left) < 0.01f && (last.Paint == paint || paints[last.Paint] == paints[paint])) { last.Right = right; return; }
        }
        if (_barCount == _bars.Length)
        {
            Array.Resize(ref _bars, _bars.Length * 2);
        }

        _bars[_barCount++] = new TextBar(paint, left, right);
    }

    /// <summary>The lines <paramref name="paint"/> draws under and through text from <paramref name="left"/> to <paramref name="right"/>.</summary>
    static void Bars(Scene scene, in RunPaint paint, float left, float right, float baselineY, in Bounds mask, float scale)
    {
        if (right <= left)
        {
            return;
        }

        if (paint.Underline)
        {
            Bar(scene, left, right, baselineY, paint.UnderlineOffset, paint.UnderlineThickness, paint.Color, mask, scale);
        }

        if (paint.Strikethrough)
        {
            Bar(scene, left, right, baselineY, paint.StrikeOffset, paint.StrikeThickness, paint.Color, mask, scale);
        }
    }

    static void Bar(Scene scene, float left, float right, float baselineY, float offset, float thickness, Rgba color, in Bounds mask, float scale)
    {
        float h = MathF.Max(1, MathF.Round(thickness * scale));
        float y = MathF.Round(baselineY + offset * scale - h / 2);
        scene.InsertQuad(new QuadPrim
        {
            Bounds = new Bounds(left * scale, y, (right - left) * scale, h),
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

    /// <summary>A line cut to its box, ending in "…": glyphs that fit before it, in visual order from the left. Returns where it ends.</summary>
    float PaintEllipsized(Scene scene, ReadOnlySpan<ShapedGlyph> glyphs, in TextLine line, in ParagraphPaint p, float left,
        float baselineY, float sizePx, float scale, Rgba color, in Bounds mask, int pieces)
    {
        var (dots, dotsWidth) = Ellipsis(p.PrimaryFont, p.FontSize);
        float room = p.BoxWidth - dotsWidth;
        float x = left, end = left;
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
        return end + dotsWidth;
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
                FlushRun(scene);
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

    const float TextColored = -2;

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
        var t = new AtlasTile(0, 0, -1, 0, 0, 0);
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

    /// <inheritdoc />
    public void Dispose()
    {
        Shaper.Dispose();
        Fonts.Dispose();
    }
}

internal readonly record struct GlyphKey(byte Font, ushort Glyph, int SizeQ, byte Variant);

/// <summary>A rasterized tile in an atlas: where to draw it from the pen, its size, and where its texels are.</summary>
/// <param name="OffsetX">The horizontal distance from the pen to the tile's left edge, in device pixels.</param>
/// <param name="OffsetY">The vertical distance from the pen to the tile's top edge, in device pixels.</param>
/// <param name="Width">The tile's width, in texels; 0 for an empty tile.</param>
/// <param name="Height">The tile's height, in texels.</param>
/// <param name="X">The left of the tile's texels in the atlas.</param>
/// <param name="Y">The top of the tile's texels in the atlas.</param>
internal readonly record struct AtlasTile(float OffsetX, float OffsetY, float Width, float Height, int X, int Y)
{
    /// <summary>Gets the top-left of the tile's texels, packed as <see cref="SpritePrim.UvOrigin"/> wants it.</summary>
    /// <value><see cref="X"/> in the low 16 bits and <see cref="Y"/> in the high 16 bits.</value>
    public uint UvOrigin => (uint)X | (uint)Y << 16;

    /// <summary>Gets the size of the tile's texels, packed as <see cref="SpritePrim.UvSize"/> wants it.</summary>
    /// <value><see cref="Width"/> in the low 16 bits and <see cref="Height"/> in the high 16 bits.</value>
    public uint UvSize => (uint)Width | (uint)Height << 16;
}

/// <summary>An atlas of glyph and path tiles, packed in shelves.</summary>
/// <remarks>
/// Each texel takes one byte (coverage) or four (premultiplied color). Tiles are rasterized on the CPU, and
/// renderers upload the area of the tiles added since they last looked before drawing. The texels of every tile share
/// one buffer, so adding a tile allocates nothing once the buffer has grown.
/// </remarks>
internal sealed class GlyphAtlas
{
    /// <summary>Gets the atlas's width and height, in texels.</summary>
    /// <value>The side of the square atlas.</value>
    public int Size { get; }

    /// <summary>Gets the number of bytes each texel takes.</summary>
    /// <value>1 for coverage, or 4 for color or subpixel coverage.</value>
    public int BytesPerPixel { get; }

    readonly List<(int x, int y, int w, int h, int offset)> _rasterized = new();
    byte[] _pixels = [], _area = [];
    int _pixelCount;
    int _shelfX, _shelfY, _shelfH;
    const int Pad = 1;

    /// <summary>Initializes a new instance of the <see cref="GlyphAtlas"/> class.</summary>
    /// <param name="size">The atlas's width and height, in texels.</param>
    /// <param name="bytesPerPixel">The number of bytes each texel takes: 1 or 4.</param>
    public GlyphAtlas(int size, int bytesPerPixel = 1)
    {
        Size = size;
        BytesPerPixel = bytesPerPixel;
        _shelfX = Pad;
        _shelfY = Pad;
    }

    /// <summary>Gets the number of tiles placed since the atlas was last emptied.</summary>
    /// <value>The count of tiles in this generation.</value>
    public int TileCount => _rasterized.Count;

    /// <summary>Gets how many times the atlas has been emptied.</summary>
    /// <value>The generation the atlas's tiles belong to.</value>
    /// <remarks>
    /// Tiles from an earlier generation are gone: a scene that drew them must be painted again, and a renderer
    /// uploads afresh.
    /// </remarks>
    public int Generation { get; private set; }

    /// <summary>Places a rasterized tile, which must fit.</summary>
    /// <param name="offsetX">The horizontal distance from the pen to the tile's left edge, in device pixels.</param>
    /// <param name="offsetY">The vertical distance from the pen to the tile's top edge, in device pixels.</param>
    /// <param name="w">The tile's width, in texels.</param>
    /// <param name="h">The tile's height, in texels.</param>
    /// <param name="pixels">The tile's texels, row by row: <paramref name="w"/> × <paramref name="h"/> × <see cref="BytesPerPixel"/> bytes.</param>
    /// <returns>The tile placed.</returns>
    /// <exception cref="InvalidOperationException">The atlas has no room for the tile.</exception>
    /// <exception cref="ArgumentException"><paramref name="pixels"/> is not the tile's size.</exception>
    public AtlasTile Add(int offsetX, int offsetY, int w, int h, ReadOnlySpan<byte> pixels) =>
        TryAdd(offsetX, offsetY, w, h, pixels, out var tile) ? tile : throw new InvalidOperationException("Iodine: Glyph atlas full");

    /// <summary>Places a rasterized tile if there is room for it.</summary>
    /// <param name="offsetX">The horizontal distance from the pen to the tile's left edge, in device pixels.</param>
    /// <param name="offsetY">The vertical distance from the pen to the tile's top edge, in device pixels.</param>
    /// <param name="w">The tile's width, in texels.</param>
    /// <param name="h">The tile's height, in texels.</param>
    /// <param name="pixels">The tile's texels, row by row: <paramref name="w"/> × <paramref name="h"/> × <see cref="BytesPerPixel"/> bytes.</param>
    /// <param name="tile">When this method returns, the tile placed, or the default if there was no room.</param>
    /// <returns><see langword="true"/> if the tile was placed; <see langword="false"/> if the atlas is full.</returns>
    /// <exception cref="ArgumentException"><paramref name="pixels"/> is not the tile's size.</exception>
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

    /// <summary>Empties the atlas: every tile is forgotten and the generation moves on.</summary>
    public void Reset()
    {
        _rasterized.Clear();
        _pixelCount = 0;
        _shelfX = Pad;
        _shelfY = Pad;
        _shelfH = 0;
        Generation++;
    }

    /// <summary>Gets the number of tiles rasterized in this generation.</summary>
    /// <value>The count of tiles <see cref="RasterizedTile"/> reads, in the order they were added.</value>
    /// <remarks>
    /// Tiles are only appended within a generation, so several renderers (one for each GPU target) can each upload
    /// from their own cursor.
    /// </remarks>
    public int RasterizedCount => _rasterized.Count;

    /// <summary>Returns where a tile of this generation sits in the atlas, and its texels.</summary>
    /// <param name="index">The tile's place in the order tiles were added, from 0.</param>
    /// <param name="pixels">When this method returns, the tile's texels, valid until the next add or reset.</param>
    /// <returns>The tile's left, top, width and height in the atlas, in texels.</returns>
    public (int X, int Y, int W, int H) RasterizedTile(int index, out ReadOnlySpan<byte> pixels)
    {
        var (x, y, w, h, offset) = _rasterized[index];
        pixels = _pixels.AsSpan(offset, w * h * BytesPerPixel);
        return (x, y, w, h);
    }

    /// <summary>Returns the part of the atlas that holds a tile, every tile added after it, and the empty texels around them.</summary>
    /// <param name="first">The tile's place in the order tiles were added, from 0.</param>
    /// <returns>The area's left, top, width and height, in texels. Tiles added before may lie in it too.</returns>
    public (int X, int Y, int W, int H) AreaFrom(int first)
    {
        var (left, top, _, _, _) = _rasterized[first];
        int right = 0, bottom = 0;
        for (int i = first; i < _rasterized.Count; i++)
        {
            var (x, y, w, h, _) = _rasterized[i];
            left = Math.Min(left, x);
            right = Math.Max(right, x + w);
            bottom = Math.Max(bottom, y + h);
        }

        return (left - Pad, top - Pad, right - left + 2 * Pad, bottom - top + 2 * Pad);
    }

    /// <summary>Puts together the texels of a part of the atlas: its tiles, and zeros between them.</summary>
    /// <param name="x">The part's left, in texels.</param>
    /// <param name="y">Its top.</param>
    /// <param name="w">Its width.</param>
    /// <param name="h">Its height.</param>
    /// <returns>The texels, row by row, valid until the next call.</returns>
    public ReadOnlySpan<byte> Texels(int x, int y, int w, int h)
    {
        int row = w * BytesPerPixel;
        if (_area.Length < row * h)
        {
            _area = new byte[System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(4096, row * h))];
        }

        var area = _area.AsSpan(0, row * h);
        area.Clear();
        int shelf = int.MaxValue;
        for (int i = _rasterized.Count - 1; i >= 0; i--)
        {
            var (tx, ty, tw, th, offset) = _rasterized[i];
            if (ty < shelf && shelf <= y)
            {
                break;
            }

            shelf = ty;
            int left = Math.Max(x, tx), right = Math.Min(x + w, tx + tw);
            if (left >= right)
            {
                continue;
            }

            for (int at = Math.Max(y, ty), end = Math.Min(y + h, ty + th); at < end; at++)
            {
                _pixels.AsSpan(offset + ((at - ty) * tw + left - tx) * BytesPerPixel, (right - left) * BytesPerPixel)
                    .CopyTo(area[((at - y) * row + (left - x) * BytesPerPixel)..]);
            }
        }

        return area;
    }
}
