using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

internal sealed partial class UiStore
{
    /// <summary>The boxes of a paragraph's lines worked out last, and what they were worked out for.</summary>
    sealed class TallLines
    {
        public LineBox[] Boxes = new LineBox[4];
        public int Count, Length, GlyphCount, LineOffset;
        public float Width, WrapWidth, LineHeight, FontSize;
    }

    /// <summary>The line boxes of plain text with taller fallback glyphs, by the offset of the text's glyphs.</summary>
    Dictionary<int, TallLines>? _tall;

    /// <summary>The least a line grows by, in ems: less than this and it keeps the paragraph's line height.</summary>
    internal const float MinGrowth = 0.1f;

    /// <summary>
    /// How far a font's glyphs stand above the baseline in a line box of height <paramref name="lineHeight"/>, its
    /// ascent and descent centred in the box as the primary font's are.
    /// </summary>
    internal static float AboveIn(TextSystem text, byte slot, float fontSize, float lineHeight)
    {
        var font = text.Fonts.Slots[slot];
        float s = font.Scale(fontSize);
        float ascent = font.Ascender * s, descent = -font.Descender * s;
        return (lineHeight - (ascent + descent)) / 2 + ascent;
    }

    /// <summary>
    /// Whether a font's glyphs can make a line grow: a colour font's cannot. Emoji are drawn at the em size on the
    /// baseline, and an emoji font's extents describe no ink outside the line: Segoe UI Emoji stands 0.15 em off Windows'
    /// UI font, and its lines would otherwise jump there.
    /// </summary>
    internal static bool Grows(TextSystem text, byte slot) => !text.Fonts.Slots[slot].Face.IsColor;

    float AboveIn(byte slot, float fontSize, float lineHeight) => AboveIn(Text!, slot, fontSize, lineHeight);

    bool Grows(byte slot) => Grows(Text!, slot);

    /// <summary>
    /// Whether any of <paramref name="glyphs"/> comes from a fallback outline font that stands a tenth of an em or more
    /// above or below the primary font in its line box. CJK fonts stand a few hundredths off on macOS and Linux, and
    /// their lines keep the paragraph's height; fonts for tall scripts (Myanmar, Tibetan, Nastaliq) stand far more and
    /// need the room. Colour fonts never make a line grow (<see cref="Grows(TextSystem, byte)"/>).
    /// </summary>
    bool TallFallback(ReadOnlySpan<ShapedGlyph> glyphs, byte primary, float fontSize, float lineHeight)
    {
        byte last = primary;
        float above = float.NaN;
        foreach (ref readonly var g in glyphs)
        {
            if (g.Font == last || g.Font == FontCollection.NoFont)
            {
                continue;
            }

            last = g.Font;
            if (!Grows(g.Font))
            {
                continue;
            }

            if (float.IsNaN(above))
            {
                above = AboveIn(primary, fontSize, lineHeight);
            }

            if (MathF.Abs(AboveIn(g.Font, fontSize, lineHeight) - above) >= fontSize * MinGrowth)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The boxes of a paragraph's lines when some hold taller fallback glyphs: each line as tall as its line height
    /// and as much more as its tallest fallback outline font stands above or below the primary font, as CSS line boxes
    /// grow, when that is at least <see cref="MinGrowth"/>.
    /// Worked out again only when the paragraph's text, wrapping or size changed.
    /// </summary>
    ReadOnlySpan<LineBox> TallBoxes(ref TextRun run, ReadOnlySpan<TextLine> lines, ReadOnlySpan<ShapedGlyph> glyphs)
    {
        _tall ??= new();
        if (!_tall.TryGetValue(run.GlyphOffset, out var t))
        {
            _tall[run.GlyphOffset] = t = new TallLines();
        }
        else if (t.Count == lines.Length && t.Length == run.Length && t.GlyphCount == run.GlyphCount && t.LineOffset == run.LineOffset
            && t.Width == run.Width && t.WrapWidth == run.WrapWidth && t.LineHeight == run.LineHeight && t.FontSize == run.FontSize)
        {
            return t.Boxes.AsSpan(0, t.Count);
        }

        if (t.Boxes.Length < lines.Length)
        {
            t.Boxes = new LineBox[Math.Max(lines.Length, t.Boxes.Length * 2)];
        }

        float lh = run.LineHeight, above = AboveIn(run.PrimaryFont, run.FontSize, lh), top = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            float up = 0, down = 0;
            byte last = run.PrimaryFont;
            for (int g = lines[i].GlyphStart; g < lines[i].GlyphEnd; g++)
            {
                byte font = glyphs[g].Font;
                if (font == last || font == FontCollection.NoFont)
                {
                    continue;
                }

                last = font;
                if (font != run.PrimaryFont && !Grows(font))
                {
                    continue;
                }

                float a = font == run.PrimaryFont ? above : AboveIn(font, run.FontSize, lh);
                up = MathF.Max(up, a - above);
                down = MathF.Max(down, above - a);
            }

            if (up + down < run.FontSize * MinGrowth)
            {
                up = down = 0;
            }

            t.Boxes[i] = new LineBox(top, lh + up + down, run.Ascent + up);
            top += lh + up + down;
        }

        (t.Count, t.Length, t.GlyphCount, t.LineOffset) = (lines.Length, run.Length, run.GlyphCount, run.LineOffset);
        (t.Width, t.WrapWidth, t.LineHeight, t.FontSize) = (run.Width, run.WrapWidth, run.LineHeight, run.FontSize);
        return t.Boxes.AsSpan(0, t.Count);
    }
}
