using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

/// <summary>A node inside text: which characters of the whole are its own, and how it paints.</summary>
internal struct InlinePart
{
    public int Id, Gen;

    /// <summary>The part it is in, or -1 for one that is straight in the paragraph.</summary>
    public int Parent;
    public int Start, End;

    /// <summary>How many characters it had when the parts were last listed, or -1 if it wasn't there.</summary>
    public int Was;

    /// <summary>What it covers of every line together, empty when nothing of it shows.</summary>
    public Bounds Box;

    /// <summary>The first and the last of its pieces, or -1 when nothing of it shows.</summary>
    public int First, Last;

    /// <summary>The text style it has and passes on, its own colour and opacity included.</summary>
    public TextStyle Style;
    public float Opacity;

    /// <summary>Whether the pointer goes through it.</summary>
    public bool NoHits;

    /// <summary>How its corners turn, as it or a part it is in says; <see langword="null"/> for as the paragraph's do.</summary>
    public CornerCurve? Curve;

    /// <summary>Whether it is a drawing, which one character stands for, and the room it takes with its margins.</summary>
    public bool Drawn;
    public Size Room;
}

/// <summary>A stretch of one line that a part covers, from the top-left of the paragraph's content.</summary>
internal struct InlinePiece
{
    public int Line, Next;
    public Bounds At;
}

/// <summary>
/// A paragraph of static text made of other text nodes, and of drawings among them. The paragraph is shaped, broken into lines and drawn as one; each
/// part is a node like any other, with a style, handlers and a role, whose box is what it covers of the lines.
/// <para>Format 0 is the paragraph's own text style, and format n that of part n - 1. Parts are in the order of the tree, one
/// with parts of its own before them.</para>
/// </summary>
internal sealed class InlineText(UiStore store) : MixedText
{
    /// <summary>Whether a part, its text or its style changed since the paragraph last looked.</summary>
    public bool Stale = true;

    /// <summary>Whether a part's style may shape differently than the paragraph's glyphs were.</summary>
    public bool Restyled = true;

    /// <summary>Whether some part has characters in colours of their own.</summary>
    public bool Colored;

    public InlinePart[] Parts = new InlinePart[4];
    public int PartCount;
    public InlinePiece[] Pieces = new InlinePiece[4];

    int _pieceCount, _known, _listed;
    bool _relisted;
    TextSystem? _text;
    TextStyle _own;
    (int Boxes, float Width, float BoxWidth, TextAlign Align, bool Cut, Point Content) _placed;

    /// <summary>How many parts got longer or shorter since the parts were last listed, and the characters the last of those had before and has now.</summary>
    public int Resized { get; private set; }
    public (int Start, int OldEnd, int NewEnd) ResizedPart { get; private set; }

    /// <summary>Start listing the parts again, until <see cref="Done"/>.</summary>
    public void Begin()
    {
        _listed = PartCount;
        PartCount = Count = Length = Resized = 0;
        Stale = Colored = false;
        Restyled = true;
        BoxesStale = true;
    }

    /// <summary>List a part that starts at character <paramref name="start"/>. One that is new here, or has moved, is looked at afresh.</summary>
    public int Add(int id, int gen, int parent, int start, bool drawn = false)
    {
        if (PartCount == Parts.Length)
        {
            Array.Resize(ref Parts, PartCount * 2);
        }

        ref var part = ref Parts[PartCount];
        bool same = PartCount < _listed && part.Id == id && part.Gen == gen && part.Parent == parent;
        part.Was = same ? part.End - part.Start : -1;
        if (!same)
        {
            _known = Math.Min(_known, PartCount);
            _relisted = true;
        }

        (part.Id, part.Gen, part.Parent, part.Start, part.End, part.Drawn) = (id, gen, parent, start, start, drawn);
        return PartCount++;
    }

    /// <summary>Part <paramref name="index"/> ends before character <paramref name="end"/>; with <paramref name="text"/> its characters are its own, not those of parts in it.</summary>
    public void Close(int index, int end, bool text)
    {
        ref var part = ref Parts[index];
        part.End = Length = end;
        if (!text)
        {
            return;
        }

        if (part.Was >= 0 && part.Was != end - part.Start)
        {
            Resized++;
            ResizedPart = (part.Start, part.Start + part.Was, end);
        }

        if (part.Start == end)
        {
            return;
        }

        if (Count == Starts.Length)
        {
            Array.Resize(ref Starts, Count * 2);
            Array.Resize(ref Formats, Count * 2);
        }

        Starts[Count] = part.Start;
        Formats[Count++] = index + 1;
    }

    /// <summary>Every part is listed. When some came, went or moved, the same characters may now be of other parts.</summary>
    public void Done()
    {
        _relisted |= PartCount != _listed;
        _known = Math.Min(_known, PartCount);
    }

    /// <inheritdoc />
    /// <remarks>It works every part's text style out from the one it is in.</remarks>
    public override bool Resolve(in TextStyle style, TextSystem text)
    {
        bool all = _text != text;
        bool reshape = all || _relisted;
        if (all)
        {
            _known = 0;
        }

        if (all || !style.SameLayout(_own))
        {
            Put(0, text, style);
            reshape = true;
        }

        (_text, _own, Restyled, _relisted) = (text, style, false, false);
        for (int i = 0; i < PartCount; i++)
        {
            ref var part = ref Parts[i];
            bool inside = part.Parent >= 0;
            var was = part.Style;
            part.NoHits = inside && Parts[part.Parent].NoHits;
            part.Opacity = inside ? Parts[part.Parent].Opacity : 1;
            part.Style = store.PartStyle(part.Id, inside ? Parts[part.Parent].Style : style, ref part.Opacity, ref part.NoHits);
            part.Curve = store.Tree.StyleOf(part.Id).CornerCurve ?? (inside ? Parts[part.Parent].Curve : null);
            if (part.Drawn)
            {
                var room = store.RoomOfDrawing(part.Id);
                if (i >= _known || room != part.Room || !part.Style.SameLayout(was))
                {
                    part.Room = room;
                    PutDrawing(i + 1, text, part.Style, room);
                    reshape = true;
                }
            }
            else if (i >= _known || !part.Style.SameLayout(was))
            {
                Put(i + 1, text, part.Style);
                reshape = true;
            }
        }

        _known = PartCount;
        return reshape;
    }

    /// <inheritdoc />
    /// <remarks>The parts paint as <see cref="Resolve"/> found them.</remarks>
    public override ReadOnlySpan<RunPaint> Paints(in TextStyle style)
    {
        Paint(0, style.Color, style.Underline, style.Strikethrough);
        for (int i = 0; i < PartCount; i++)
        {
            ref readonly var part = ref Parts[i];
            var color = part.Style.Color;
            Paint(i + 1, color with { A = color.A * part.Opacity }, part.Style.Underline && !part.Drawn, part.Style.Strikethrough && !part.Drawn);
        }

        return Painted(PartCount + 1);
    }

    /// <inheritdoc />
    protected override int EmptyFormat(int index) => index > 0 ? FormatAt(index - 1) : 0;

    /// <inheritdoc />
    protected override void Grow(ReadOnlySpan<ShapedGlyph> line, ref float above, ref float below) => GrowForFallback(_text!, line, ref above, ref below);

    /// <summary>
    /// Work out which stretches of which lines each part covers, as its background, its outline and the pointer see it: as
    /// tall as its own letters reach, and without the spaces a line broke at or what an ellipsis hides. Returns whether
    /// anything may have moved since the last time.
    /// </summary>
    public bool Place(TextSystem text, in ParagraphView view, in ParagraphPaint p, Point content)
    {
        bool cut = TextSystem.EndsInDots(p, view.Lines[^1]);
        var now = (BoxesMade, p.ParagraphWidth, p.BoxWidth, p.Align, cut, content);
        if (_placed == now)
        {
            return false;
        }

        _placed = now;
        _pieceCount = 0;
        for (int i = 0; i < PartCount; i++)
        {
            Parts[i].First = Parts[i].Last = -1;
        }

        int run = 0;
        for (int i = 0; i < view.Lines.Length && Count > 0; i++)
        {
            ref readonly var line = ref view.Lines[i];
            bool dots = cut && i == view.Lines.Length - 1;
            float x = dots || p.BoxWidth <= 0 ? 0 : TextLayout.AlignOffset(line, p.BoxWidth, p.Align, p.BaseLevel);
            var (left, right) = dots ? (0, text.RoomBeforeDots(p)) : TextSystem.Visible(line, x, p.BaseLevel);
            int count = TextLayout.VisualPieces(view.Text, view.Glyphs, line, p.BaseLevel, ref _visual);
            for (int k = 0; k < count; k++)
            {
                var piece = _visual[k];
                float pieceStart = view.Glyphs[piece.Start].X;
                for (int g = piece.Start; g < piece.End; g++)
                {
                    ref readonly var glyph = ref view.Glyphs[g];
                    float from = x + glyph.X - pieceStart, to = from + TextLayout.Advance(view.Glyphs, g, p.ParagraphWidth);
                    if (dots && to > right)
                    {
                        k = count;
                        break;
                    }

                    if (glyph.Cluster < Starts[run] || glyph.Cluster >= End(run))
                    {
                        run = RunAt(glyph.Cluster);
                    }

                    (from, to) = (MathF.Max(from, left), MathF.Min(to, right));
                    for (int part = Formats[run] - 1; to > from && part >= 0; part = Parts[part].Parent)
                    {
                        Cover(part, i, from, to, view.Boxes[i]);
                    }
                }

                x += (piece.End < view.Glyphs.Length ? view.Glyphs[piece.End].X : p.ParagraphWidth) - pieceStart;
            }
        }

        for (int i = 0; i < PartCount; i++)
        {
            Parts[i].Box = Around(i);
        }

        return true;
    }

    LinePiece[] _visual = new LinePiece[4];

    /// <summary>A part covers a glyph: its last piece grows by it, or it gets another.</summary>
    void Cover(int index, int line, float from, float to, in LineBox box)
    {
        ref var part = ref Parts[index];
        if (part.Last >= 0)
        {
            ref var last = ref Pieces[part.Last];
            if (last.Line == line && MathF.Abs(last.At.Right - from) < 0.01f)
            {
                last.At = last.At with { Width = to - last.At.X };
                return;
            }
        }

        if (_pieceCount == Pieces.Length)
        {
            Array.Resize(ref Pieces, _pieceCount * 2);
        }

        var (ascent, descent) = Reach(index + 1);
        Pieces[_pieceCount] = new InlinePiece
        {
            Line = line,
            Next = -1,
            At = new Bounds(from, box.Top + box.Baseline - ascent, to - from, ascent + descent),
        };
        if (part.Last >= 0)
        {
            Pieces[part.Last].Next = _pieceCount;
        }
        else
        {
            part.First = _pieceCount;
        }

        part.Last = _pieceCount++;
    }

    Bounds Around(int index)
    {
        Bounds all = default;
        for (int i = Parts[index].First; i >= 0; i = Pieces[i].Next)
        {
            all = all.Width > 0 ? all.Union(Pieces[i].At) : Pieces[i].At;
        }

        return all;
    }
}
