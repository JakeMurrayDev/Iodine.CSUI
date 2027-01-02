using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Characters [<paramref name="Start"/>, <paramref name="End"/>) of a text, and the colour they have instead of the text's own.</summary>
internal readonly record struct ColorRun(int Start, int End, Rgba Color)
{
    /// <summary>How many characters' room a run takes, where runs are kept after the characters they colour.</summary>
    public const int Chars = (2 * sizeof(int) + 4 * sizeof(float)) / sizeof(char);
}

/// <summary>
/// Text with colours of its own: what <see cref="TextBuilder"/> is given with one. It is plain text to everything but paint.
/// The runs are kept in the text's own block of the arena, after its characters, and <see cref="TextRun.Rich"/> counts them
/// below zero, so a text without them has nothing more to keep or to look at.
/// </summary>
internal sealed partial class UiStore
{
    const int FewColors = 8, FewPaints = 16;

    ColorRun[] _colors = new ColorRun[FewColors];
    int _colorCount, _colorsFirst, _colorsFrom;

    int[] _paintStarts = new int[FewPaints];
    int[] _paintNumbers = new int[FewPaints];
    RunPaint[] _paints = new RunPaint[FewPaints];

    /// <summary>The room kept for gathering colours and for painting in them.</summary>
    long ColorsReservedBytes => (long)_colors.Length * Unsafe.SizeOf<ColorRun>() + (_paintStarts.Length + _paintNumbers.Length) * (long)sizeof(int)
        + (long)_paints.Length * Unsafe.SizeOf<RunPaint>();

    /// <summary>Give back the room a text in very many colours took. Painting uses its own only while it paints.</summary>
    void TrimColors()
    {
        if (_colorCount == 0 && _colors.Length > FewColors)
        {
            _colors = new ColorRun[FewColors];
        }

        if (_paints.Length > FewPaints)
        {
            _paints = new RunPaint[FewPaints];
        }

        if (_paintStarts.Length > FewPaints)
        {
            _paintStarts = new int[FewPaints];
            _paintNumbers = new int[FewPaints];
        }
    }

    /// <summary>Where the runs are, counted from a text's first character: past its last, at an even place, as blocks start at one.</summary>
    static int ColorsAt(int length) => (length + 1) & ~1;

    /// <summary>The room a text and its colours take, in characters.</summary>
    static int RoomFor(int length, int colors) => colors == 0 ? length : ColorsAt(length) + colors * ColorRun.Chars;

    /// <summary>The colours a run has of its own, in the order of its characters. They stay put until its text is next set.</summary>
    ReadOnlySpan<ColorRun> ColorsOf(in TextRun run) => run.Rich >= 0
        ? default
        : MemoryMarshal.Cast<char, ColorRun>(Arena.Chars.AsSpan(run.Offset + ColorsAt(run.Length), -run.Rich * ColorRun.Chars));

    /// <summary>Put a text and its colours in a run's block, or in another where that one is too small or far too large.</summary>
    void Keep(ref TextRun run, ReadOnlySpan<char> value, ReadOnlySpan<ColorRun> colors)
    {
        int room = RoomFor(value.Length, colors.Length), cap = TextArena.CapacityOf(run.Class);
        if (room > cap || (cap > TextArena.MinCapacity && room <= cap / 4))
        {
            Arena.Free(run.Offset, run.Class);
            run.Offset = Arena.Alloc(room, out int sizeClass);
            run.Class = (byte)sizeClass;
        }

        value.CopyTo(Arena.Chars.AsSpan(run.Offset));
        run.Length = value.Length;
        if (run.Rich <= 0)
        {
            run.Rich = -colors.Length;
            if (!colors.IsEmpty)
            {
                MemoryMarshal.Cast<ColorRun, char>(colors).CopyTo(Arena.Chars.AsSpan(run.Offset + ColorsAt(value.Length)));
            }
        }
    }

    /// <summary>A text says what it did, in other colours: it is painted again, and keeps its glyphs and its lines.</summary>
    void Recolor(int id, ref TextRun run, ReadOnlySpan<char> value, ReadOnlySpan<ColorRun> colors)
    {
        if (MemoryMarshal.AsBytes(colors).SequenceEqual(MemoryMarshal.AsBytes(ColorsOf(run))))
        {
            return;
        }

        Keep(ref run, value, colors);
        run.OneColor = false;
        InvalidatePaint(id);
        PartChanged(id);
    }

    /// <summary>What the builder wrote since <paramref name="from"/> has a colour. What had one already gets this one instead.</summary>
    internal void ScratchColor(int from, Rgba color)
    {
        int start = from - _colorsFrom, end = _scratchLength - _colorsFrom;
        if (start >= end)
        {
            return;
        }

        while (_colorCount > _colorsFirst && _colors[_colorCount - 1].Start >= start)
        {
            _colorCount--;
        }

        if (_colorCount > _colorsFirst)
        {
            ref var last = ref _colors[_colorCount - 1];
            if (last.End >= start && last.Color == color)
            {
                last = last with { End = end };
                return;
            }

            if (last.End > start)
            {
                last = last with { End = start };
            }
        }

        if (_colorCount == _colors.Length)
        {
            Array.Resize(ref _colors, _colorCount * 2);
        }

        _colors[_colorCount++] = new ColorRun(start, end, color);
    }

    /// <summary>
    /// Draw a paragraph in the first <paramref name="count"/> stretches that <c>PaintsOf</c> said. It is apart from
    /// <see cref="PaintText"/>, which makes room for all its locals each time, for text without colours too.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    void PaintInColors(TextSystem text, Scene scene, in ParagraphView view, int count, in ParagraphPaint p, Point content, in Bounds mask, float scale) =>
        text.PaintRichLines(scene, view.Text, view.Glyphs, view.Lines, view.Boxes, _paintStarts.AsSpan(0, count), _paintNumbers.AsSpan(0, count), _paints, p, content, mask, scale);

    /// <summary>
    /// Say how each stretch of a text with colours paints, for <see cref="TextSystem.PaintRichLines"/>: in the text's own
    /// style, or that in a colour.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    int PaintsOf(in TextRun run, TextSystem text, in TextStyle ts)
    {
        var d = ts.Underline || ts.Strikethrough ? text.DecorationMetrics(run.PrimaryFont, run.FontSize) : default;
        var own = new RunPaint(run.FontSize, ts.Color, ts.Underline, ts.Strikethrough, d.UnderlineOffset, d.UnderlineThickness, d.StrikeOffset, d.StrikeThickness);
        int count = 0;
        AddPaints(ColorsOf(run), 0, run.Length, 0, own, 1, ref count);
        _paints[0] = own;
        return count;
    }

    /// <summary>Whether some part of a text has characters in colours of their own.</summary>
    bool HasColors(InlineText inline)
    {
        foreach (ref readonly var part in inline.Parts.AsSpan(0, inline.PartCount))
        {
            if (!part.Drawn && Runs[Tree.Payload(part.Id)].Rich < 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The same for a text made of parts, some with colours: each part's characters paint as the part does, and those with a
    /// colour in that, as faint as the part is.
    /// </summary>
    int PaintsOf(InlineText inline, ReadOnlySpan<RunPaint> paints)
    {
        int count = 0;
        for (int k = 0; k < inline.Count; k++)
        {
            int start = inline.Starts[k], end = inline.End(k), format = inline.Formats[k];
            ref readonly var part = ref inline.Parts[format - 1];
            var colors = part.Drawn ? default : ColorsOf(Runs[Tree.Payload(part.Id)]);
            AddPaints(colors, start, end, format, paints[format], part.Opacity, ref count, paints.Length);
        }

        paints.CopyTo(_paints);
        return count;
    }

    /// <summary>
    /// Add the stretches of characters [<paramref name="start"/>, <paramref name="end"/>): those <paramref name="colors"/>
    /// has none for paint as number <paramref name="plain"/>. Paints of a colour are numbered from the stretch they are of,
    /// after <paramref name="taken"/> others.
    /// </summary>
    void AddPaints(ReadOnlySpan<ColorRun> colors, int start, int end, int plain, in RunPaint own, float opacity, ref int count, int taken = 1)
    {
        int most = count + 2 * colors.Length + 1;
        if (_paintStarts.Length < most)
        {
            int size = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)most);
            Array.Resize(ref _paintStarts, size);
            Array.Resize(ref _paintNumbers, size);
        }

        if (_paints.Length < most + taken)
        {
            Array.Resize(ref _paints, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)(most + taken)));
        }

        int at = start;
        foreach (ref readonly var run in colors)
        {
            if (start + run.Start > at)
            {
                (_paintStarts[count], _paintNumbers[count++]) = (at, plain);
            }

            _paints[count + taken] = own with { Color = run.Color with { A = run.Color.A * opacity } };
            (_paintStarts[count], _paintNumbers[count]) = (start + run.Start, count + taken);
            count++;
            at = start + run.End;
        }

        if (at < end || colors.IsEmpty)
        {
            (_paintStarts[count], _paintNumbers[count++]) = (at, plain);
        }
    }
}
