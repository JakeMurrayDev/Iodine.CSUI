using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

/// <summary>
/// A text node's paragraph: where its characters, shaped glyphs and wrapped lines sit in the store's
/// arenas, and what shaping and wrapping found. Found through the node's layout payload.
/// </summary>
internal struct TextRun
{
    public int Offset;
    public int Length;
    public int GlyphOffset;
    public int GlyphCount;
    public int EditStart, EditOldEnd, EditNewEnd;
    public int LineOffset;
    public int LineCount;
    public int MaxLines;
    public int SpriteFirst, SpriteCount;
    /// <summary>The number of its mixed text, above 0; below, how many colours it has of its own; 0 for plain text.</summary>
    public int Rich;
    public float FontSize, LineHeight, Ascent;
    public float Width;
    public float WrapWidth;
    public float Widest;
    public byte Class, GlyphClass, LineClass;
    public byte PrimaryFont, BaseLevel;
    public bool HardBreaks, NoWrap, Truncated;
    public bool Edited;
    /// <summary>Whether it painted nothing but glyphs, all in its text colour, so a new colour can be written over the old.</summary>
    public bool OneColor;
    /// <summary>Whether some of its glyphs come from a fallback font that stands taller above or below the baseline than its own, so a line holding them grows.</summary>
    public bool Tall;
    /// <summary>Whether its text is part of the text its node is in, which shapes and draws it.</summary>
    public bool Part;

    public const byte NoSlot = 0xFF;
}

/// <summary>
/// A text node's characters, glyphs and lines, as views into the store's arenas. Lines are all
/// <c>lineHeight</c> tall, one under the other, unless the paragraph mixes sizes (rich text): then
/// <see cref="Boxes"/> says where each sits.
/// </summary>
internal readonly ref struct ParagraphView(ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, ReadOnlySpan<TextLine> lines, ReadOnlySpan<LineBox> boxes = default)
{
    public readonly ReadOnlySpan<char> Text = text;
    public readonly ReadOnlySpan<ShapedGlyph> Glyphs = glyphs;
    public readonly ReadOnlySpan<TextLine> Lines = lines;
    public readonly ReadOnlySpan<LineBox> Boxes = boxes;

    public float LineTop(int i, float lineHeight) => Boxes.IsEmpty ? i * lineHeight : Boxes[i].Top;
    public float LineHeightOf(int i, float lineHeight) => Boxes.IsEmpty ? lineHeight : Boxes[i].Height;
    public float Height(float lineHeight) => Boxes.IsEmpty ? Lines.Length * lineHeight : Boxes[^1].Top + Boxes[^1].Height;

    /// <summary>The line at <paramref name="y"/> down from the first's top, the first or last beyond them.</summary>
    public int LineAt(float y, float lineHeight)
    {
        if (Boxes.IsEmpty)
        {
            return lineHeight > 0 ? Math.Clamp((int)MathF.Floor(y / lineHeight), 0, Lines.Length - 1) : 0;
        }

        int lo = 0, hi = Boxes.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) >>> 1;
            if (Boxes[mid].Top <= y)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }
        return lo;
    }
}
