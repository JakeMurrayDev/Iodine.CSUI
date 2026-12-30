using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

/// <summary>
/// One text run of an editor, as a screen reader is told it: a stretch of one visual line, with the UTF-8 length,
/// start and width of each of its graphemes and the graphemes its words start at. A grapheme's start is counted from the
/// run's left edge, or its right one in a paragraph that runs right to left, as AccessKit has it. Each run keeps its own
/// arrays, so a run carried over from before an edit moves as a whole.
/// </summary>
internal struct AccessRun
{
    public int TextStart, TextEnd, Chars, Words;
    public byte[] Lengths, WordStarts;
    public float[] Positions, Widths;
    public Bounds Bounds;
    public ulong Content, Hash;
    public bool Plain;
}

/// <summary>
/// Where the text of an editor is: the transforms it is drawn through, its line before them, scrolled, and what of it is
/// selected. All of it can change while the editor's own bounds don't, as when a field is turned half way round.
/// </summary>
internal readonly record struct FieldPlace(Matrix3x2 Through, Bounds Line, int Anchor, int Caret);

/// <summary>
/// The text of one editor as a screen reader reads it: its visual lines as runs of at most 255 graphemes, and where
/// the selection's ends fall in them. Kept beside the editor's accessibility record with what was last sent of it.
/// An edit lays out again only the lines in the range it touched: lines before it are kept, and lines after it are
/// shifted. A change of wrapping, size or place lays all of them out; a caret move only finds the selection again.
/// </summary>
internal sealed class AccessRuns
{
    public const int MaxChars = 255;

    public Node Field;
    public int Version = -1, GlyphOffset, GlyphCount;
    public float WrapWidth, FontSize, Width;
    public byte BaseLevel;
    public Point Origin;
    public bool Revealed;

    public AccessRun[] Runs = new AccessRun[4];
    public AccessRun[] Old = new AccessRun[4];
    public int Count, OldCount;
    public int AnchorRun, AnchorChar, FocusRun, FocusChar;
    public bool RightToLeft;

    public ulong[] Sent = new ulong[4];
    public int SentCount = -1;
    public int SentAnchorRun, SentAnchorChar, SentFocusRun, SentFocusChar;
    public int DescribedAt;

    /// <summary>Where the editor's box was when it was last described, and the transforms from there to the window.</summary>
    public Point Box;
    public Matrix3x2 Transform = Matrix3x2.Identity;

    readonly Stack<(byte[] Lengths, byte[] Words, float[] Positions, float[] Widths)> _spare = new();

    /// <summary>What its record last had of where the editor's text is, with the selection the adapter was sent since.</summary>
    public FieldPlace Told;

    /// <summary>The editor is drawn at <paramref name="at"/>. Through other transforms than before, every run is to be sent again.</summary>
    public void Place(in DrawnPlace at)
    {
        Box = at.Box.Origin;
        var through = at.Transformed ? at.Transform : Matrix3x2.Identity;
        if (through != Transform)
        {
            (Transform, SentCount) = (through, -1);
        }
    }

    /// <summary>Begin laying out again: the runs so far become the old ones, which the new ones may take over.</summary>
    public void Begin()
    {
        (Runs, Old) = (Old, Runs);
        OldCount = Count;
        Count = 0;
    }

    /// <summary>Done laying out: the arrays of old runs that were not taken over wait for new runs.</summary>
    public void End()
    {
        for (int i = 0; i < OldCount; i++)
        {
            ref var r = ref Old[i];
            if (r.Lengths != null)
            {
                _spare.Push((r.Lengths, r.WordStarts, r.Positions, r.Widths));
            }

            r = default;
        }

        OldCount = 0;
    }

    public ref AccessRun Add()
    {
        if (Count == Runs.Length)
        {
            Array.Resize(ref Runs, Runs.Length * 2);
        }

        return ref Runs[Count++];
    }

    /// <summary>A new run, with arrays from one let go if there is one.</summary>
    public ref AccessRun AddNew(int textStart)
    {
        ref var r = ref Add();
        if (_spare.TryPop(out var arrays))
        {
            r = new AccessRun { Lengths = arrays.Lengths, WordStarts = arrays.Words, Positions = arrays.Positions, Widths = arrays.Widths };
        }
        else
        {
            r = new AccessRun { Lengths = new byte[16], WordStarts = new byte[8], Positions = new float[16], Widths = new float[16] };
        }

        r.TextStart = textStart;
        return ref r;
    }

    public static void AddChar(ref AccessRun r, byte utf8, float position, float width)
    {
        if (r.Chars == r.Lengths.Length)
        {
            int n = Math.Min(r.Lengths.Length * 2, MaxChars + 1);
            Array.Resize(ref r.Lengths, n);
            Array.Resize(ref r.Positions, n);
            Array.Resize(ref r.Widths, n);
        }

        r.Lengths[r.Chars] = utf8;
        r.Positions[r.Chars] = position;
        r.Widths[r.Chars] = width;
        r.Chars++;
    }

    public static void AddWord(ref AccessRun r)
    {
        if (r.Words == r.WordStarts.Length)
        {
            Array.Resize(ref r.WordStarts, Math.Min(r.WordStarts.Length * 2, MaxChars + 1));
        }

        r.WordStarts[r.Words++] = (byte)r.Chars;
    }

    /// <summary>The old run starting at <paramref name="textStart"/>, or -1.</summary>
    public int OldAt(int textStart)
    {
        int lo = 0, hi = OldCount - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            int s = Old[mid].TextStart;
            if (s == textStart)
            {
                return mid;
            }

            if (s < textStart)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return -1;
    }

    public static ulong Mix(ulong content, Bounds b)
    {
        ulong hash = content;
        hash = (hash ^ (uint)BitConverter.SingleToInt32Bits(b.X)) * 1099511628211UL;
        hash = (hash ^ (uint)BitConverter.SingleToInt32Bits(b.Y)) * 1099511628211UL;
        hash = (hash ^ (uint)BitConverter.SingleToInt32Bits(b.Width)) * 1099511628211UL;
        return (hash ^ (uint)BitConverter.SingleToInt32Bits(b.Height)) * 1099511628211UL;
    }

    /// <summary>Whether the runs or the selection differ from what was last sent.</summary>
    public bool Unsent()
    {
        if (SentCount != Count || SentAnchorRun != AnchorRun || SentAnchorChar != AnchorChar || SentFocusRun != FocusRun || SentFocusChar != FocusChar)
        {
            return true;
        }

        for (int i = 0; i < Count; i++)
        {
            if (Sent[i] != Runs[i].Hash)
            {
                return true;
            }
        }

        return false;
    }

    public void MarkSent()
    {
        if (Sent.Length < Count)
        {
            Array.Resize(ref Sent, Math.Max(Count, Sent.Length * 2));
        }

        for (int i = 0; i < Count; i++)
        {
            Sent[i] = Runs[i].Hash;
        }

        SentCount = Count;
        (SentAnchorRun, SentAnchorChar, SentFocusRun, SentFocusChar) = (AnchorRun, AnchorChar, FocusRun, FocusChar);
    }
}

internal sealed partial class UiStore
{
    bool IsEditorLine(int id)
    {
        int box = Tree.Parent(id);
        return box != 0 && (Ui[box].Flags & UiFlags.Editor) != 0;
    }

    /// <summary>
    /// An editor's line changed in [<paramref name="start"/>, <paramref name="oldEnd"/>), now [<paramref name="start"/>,
    /// <paramref name="newEnd"/>): its text has a new version, and the range touched since its runs were last laid out
    /// grows to hold this one.
    /// </summary>
    void EditorTextChanged(int line, int start, int oldEnd, int newEnd)
    {
        ref var ed = ref CollectionsMarshal.GetValueRefOrNullRef(_editors, Tree.Parent(line));
        if (Unsafe.IsNullRef(ref ed) || ed.Line != line)
        {
            return;
        }

        ed.TextVersion++;
        AccessMoved(ref ed, start, oldEnd, newEnd);
    }

    /// <summary>What an editor drew in [<paramref name="start"/>, <paramref name="oldEnd"/>) is drawn anew, as other text or in other formats.</summary>
    static void AccessMoved(ref EditorState ed, int start, int oldEnd, int newEnd)
    {
        int delta = newEnd - oldEnd;
        if (!ed.AccessDirty)
        {
            (ed.AccessDirtyStart, ed.AccessDirtyEnd, ed.AccessDelta, ed.AccessDirty) = (start, newEnd, delta, true);
            return;
        }

        int end = ed.AccessDirtyEnd <= start ? ed.AccessDirtyEnd : ed.AccessDirtyEnd >= oldEnd ? ed.AccessDirtyEnd + delta : newEnd;
        ed.AccessDirtyStart = Math.Min(ed.AccessDirtyStart, start);
        ed.AccessDirtyEnd = Math.Max(end, newEnd);
        ed.AccessDelta += delta;
    }

    /// <summary>
    /// Bring an editor's runs up to date for a screen reader, from the editor's box at <paramref name="origin"/> in the
    /// window before any transforms, its scroll applied, and find where its selection's ends fall in them.
    /// A password field's runs hold its mask, and a revealed one has none.
    /// </summary>
    /// <returns><see langword="true"/> if any run was laid out again; <see langword="false"/> if only the selection was found.</returns>
    internal bool TextRuns(int box, Point origin, AccessRuns into)
    {
        ref var ed = ref EditorRef(box);
        int line = ed.Line;
        bool revealed = ed.Secret is { Revealed: true };
        ref var run = ref EditorRun(line);
        ed = ref EditorRef(box);
        ref readonly var lineBox = ref Tree.Box(line);
        var at = new Point(origin.X + lineBox.X - ed.ScrollX, origin.Y + lineBox.Y - ed.ScrollY);
        bool sameShape = into.Version >= 0 && into.WrapWidth == run.WrapWidth && into.FontSize == run.FontSize
            && into.Revealed == revealed && into.BaseLevel == run.BaseLevel;
        bool sameText = into.Version == ed.TextVersion && !ed.AccessDirty && into.Width == run.Width
            && into.GlyphOffset == run.GlyphOffset && into.GlyphCount == run.GlyphCount;
        bool fresh = !sameShape || !sameText || into.Origin != at;
        if (fresh)
        {
            int dirtyStart = -1, dirtyEnd = int.MaxValue, delta = 0;
            if (sameShape && sameText)
            {
                dirtyStart = int.MaxValue;
            }
            else if (sameShape && ed.AccessDirty)
            {
                (dirtyStart, dirtyEnd, delta) = (ed.AccessDirtyStart, ed.AccessDirtyEnd, ed.AccessDelta);
            }

            var moved = new Point(at.X - into.Origin.X, at.Y - into.Origin.Y);
            into.Version = ed.TextVersion;
            into.WrapWidth = run.WrapWidth;
            into.FontSize = run.FontSize;
            into.Width = run.Width;
            into.GlyphOffset = run.GlyphOffset;
            into.GlyphCount = run.GlyphCount;
            into.BaseLevel = run.BaseLevel;
            into.Origin = at;
            into.Revealed = revealed;
            into.Begin();
            if (!revealed)
            {
                Lay(ref run, at, ed.Multiline, into, dirtyStart, dirtyEnd, delta, moved.X);
            }

            into.End();
            ed.AccessDirty = false;
        }

        var text = LineChars(line);
        Locate(text, into, ed.Anchor, out into.AnchorRun, out into.AnchorChar);
        Locate(text, into, ed.Caret, out into.FocusRun, out into.FocusChar);
        return fresh;
    }

    void Lay(ref TextRun run, Point origin, bool multiline, AccessRuns into, int dirtyStart, int dirtyEnd, int delta, float dx)
    {
        TextLine single = default;
        var view = Paragraph(ref run, ref single);
        var text = view.Text;
        var glyphs = view.Glyphs;
        into.RightToLeft = (run.BaseLevel & 1) != 0;
        var (editFrom, editTo) = EditedParagraphs(text, dirtyStart, dirtyEnd);
        for (int i = 0; i < view.Lines.Length; i++)
        {
            var line = view.Lines[i];
            float x0 = origin.X + (multiline ? TextLayout.AlignOffset(line, run.WrapWidth, TextAlign.Start, run.BaseLevel) : 0);
            float y0 = origin.Y + view.LineTop(i, run.LineHeight), height = view.LineHeightOf(i, run.LineHeight);
            bool edited = line.TextStart < editTo && line.TextEnd > editFrom;
            bool plain = edited && Plain(glyphs, line, run.BaseLevel);
            if (Carry(into, line, dx, y0, height, dirtyStart, dirtyEnd, delta, edited, plain))
            {
                continue;
            }

            if (!edited)
            {
                plain = Plain(glyphs, line, run.BaseLevel);
            }

            bool oneWay = plain || OneWay(glyphs, line, run.BaseLevel);
            int g0 = line.GlyphStart;
            float start = g0 < line.GlyphEnd ? glyphs[g0].X : 0;
            int pos = line.TextStart;
            do
            {
                ref var r = ref into.AddNew(pos);
                ulong hash = 14695981039346656037UL;
                bool wordBefore = false;
                float left = float.MaxValue, right = float.MinValue;
                while (pos < line.TextEnd && r.Chars < AccessRuns.MaxChars)
                {
                    int next = Math.Min(TextBoundaries.NextGrapheme(text, pos), line.TextEnd);
                    var grapheme = text[pos..next];
                    float a, b;
                    if (plain)
                    {
                        while (g0 < line.GlyphEnd && glyphs[g0].Cluster < pos)
                        {
                            g0++;
                        }

                        a = g0 < line.GlyphEnd ? glyphs[g0].X - start : line.Width;
                        int g1 = g0;
                        while (g1 < line.GlyphEnd && glyphs[g1].Cluster < next)
                        {
                            g1++;
                        }

                        b = g1 < line.GlyphEnd ? glyphs[g1].X - start : MathF.Max(a, line.PenEnd - line.PenStart);
                    }
                    else if (oneWay || !TextLayout.GlyphEdges(text, glyphs, run.Width, line, run.BaseLevel, pos, next, out a, out b))
                    {
                        a = TextLayout.CaretX(text, glyphs, run.Width, line, run.BaseLevel, pos);
                        b = oneWay ? TextLayout.CaretX(text, glyphs, run.Width, line, run.BaseLevel, next) : a;
                    }

                    if (TextLayout.IsHardBreak(grapheme[0]))
                    {
                        b = a;
                    }

                    bool word = char.IsLetterOrDigit(grapheme[0]) || char.IsSurrogate(grapheme[0]);
                    if (word && !wordBefore)
                    {
                        AccessRuns.AddWord(ref r);
                    }

                    wordBefore = word;
                    float lo = MathF.Min(a, b), hi = MathF.Max(a, b);
                    AccessRuns.AddChar(ref r, (byte)Math.Min(Encoding.UTF8.GetByteCount(grapheme), 255), lo, hi - lo);
                    left = MathF.Min(left, lo);
                    right = MathF.Max(right, hi);
                    foreach (char c in grapheme)
                    {
                        hash = (hash ^ c) * 1099511628211UL;
                    }

                    pos = next;
                }

                if (r.Chars == 0)
                {
                    left = right = 0;
                }

                for (int c = 0; c < r.Chars; c++)
                {
                    r.Positions[c] = into.RightToLeft ? right - r.Positions[c] - r.Widths[c] : r.Positions[c] - left;
                    hash = (hash ^ (uint)BitConverter.SingleToInt32Bits(r.Positions[c])) * 1099511628211UL;
                }

                r.TextEnd = pos;
                r.Plain = plain;
                r.Content = hash ^ (ulong)r.Chars << 56;
                r.Bounds = new Bounds(x0 + left, y0, MathF.Max(0, right - left), height);
                r.Hash = AccessRuns.Mix(r.Content, r.Bounds);
            }
            while (pos < line.TextEnd);
        }
    }

    /// <summary>Whether every glyph of a line runs left to right, in a paragraph that does.</summary>
    static bool Plain(ReadOnlySpan<ShapedGlyph> glyphs, in TextLine line, byte baseLevel) => (baseLevel & 1) == 0 && OneWay(glyphs, line, baseLevel);

    /// <summary>Whether every glyph of a line runs the way its paragraph does, so the last character ends where the line does.</summary>
    static bool OneWay(ReadOnlySpan<ShapedGlyph> glyphs, in TextLine line, byte baseLevel)
    {
        bool same = true;
        for (int g = line.GlyphStart; same && g < line.GlyphEnd; g++)
        {
            same = ((glyphs[g].Level ^ baseLevel) & 1) == 0;
        }

        return same;
    }

    /// <summary>
    /// The text of the paragraphs an edit touched, as the reshaping that followed it took them: from the start of the
    /// paragraph before <paramref name="dirtyStart"/> to the end of the paragraph after <paramref name="dirtyEnd"/>.
    /// Empty when nothing was edited.
    /// </summary>
    static (int From, int To) EditedParagraphs(ReadOnlySpan<char> text, int dirtyStart, int dirtyEnd)
    {
        if (dirtyStart < 0 || dirtyStart == int.MaxValue)
        {
            return (0, 0);
        }

        int from = 0;
        for (int i = Math.Min(dirtyStart, text.Length) - 2; i >= 0; i--)
        {
            i = text[..(i + 1)].LastIndexOfAny(ParagraphEnds);
            if (i < 0)
            {
                break;
            }

            if (TextShaper.EndsParagraph(text, i))
            {
                from = i + 1;
                break;
            }
        }

        int to = text.Length;
        for (int i = Math.Min(dirtyEnd, text.Length); i < text.Length; i++)
        {
            int next = text[i..].IndexOfAny(ParagraphEnds);
            if (next < 0)
            {
                break;
            }

            i += next;
            if (TextShaper.EndsParagraph(text, i))
            {
                to = i + 1;
                break;
            }
        }

        return (from, to);
    }

    /// <summary>
    /// Take over the old runs of a line the edit did not touch: one wholly before the range it touched, at the same
    /// place in the text, or wholly after, shifted by the change in length, if the old runs hold exactly its text.
    /// With nothing edited, <paramref name="dirtyStart"/> is <see cref="int.MaxValue"/> and every line is before; with
    /// nothing to carry, it is -1 and none is. The runs move by <paramref name="dx"/> and to the line's top.
    /// A line in a paragraph the edit touched (<paramref name="edited"/>) is taken over only if it ran left to right
    /// before and still does (<paramref name="plain"/>): a space or a digit takes its direction from the strong
    /// characters around it, which may be on another line, so a line holding right-to-left text can be laid out
    /// differently after an edit that left its own text as it was.
    /// </summary>
    static bool Carry(AccessRuns into, in TextLine line, float dx, float y, float height, int dirtyStart, int dirtyEnd, int delta, bool edited, bool plain)
    {
        if (edited && !plain)
        {
            return false;
        }

        int shift;
        if (line.TextEnd <= dirtyStart && line.TextStart < dirtyStart)
        {
            shift = 0;
        }
        else if (line.TextStart >= dirtyEnd && dirtyEnd != int.MaxValue)
        {
            shift = delta;
        }
        else
        {
            return false;
        }

        int k = into.OldAt(line.TextStart - shift);
        if (k < 0)
        {
            return false;
        }

        int m = k;
        while (m < into.OldCount && into.Old[m].TextEnd < line.TextEnd - shift && into.Old[m].Lengths != null)
        {
            m++;
        }

        if (m == into.OldCount || into.Old[m].TextEnd != line.TextEnd - shift)
        {
            return false;
        }

        for (int j = k; j <= m; j++)
        {
            if (into.Old[j].Lengths == null || (edited && !into.Old[j].Plain))
            {
                return false;
            }
        }

        for (int j = k; j <= m; j++)
        {
            ref var old = ref into.Old[j];
            ref var r = ref into.Add();
            r = old;
            old = default;
            r.TextStart += shift;
            r.TextEnd += shift;
            r.Bounds = new Bounds(r.Bounds.X + dx, y, r.Bounds.Width, height);
            r.Hash = AccessRuns.Mix(r.Content, r.Bounds);
        }

        return true;
    }

    /// <summary>The run and character a text index falls at: in the run holding it, or at the end of the last.</summary>
    static void Locate(ReadOnlySpan<char> text, AccessRuns runs, int index, out int run, out int character)
    {
        run = character = 0;
        if (runs.Count == 0)
        {
            return;
        }

        int lo = 0, hi = runs.Count - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) >> 1;
            if (runs.Runs[mid].TextStart <= index)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }

        ref var r = ref runs.Runs[lo];
        int n = 0;
        for (int at = r.TextStart; at < index && at < r.TextEnd && at < text.Length; n++)
        {
            at = Math.Min(TextBoundaries.NextGrapheme(text, at), r.TextEnd);
        }

        run = lo;
        character = Math.Min(n, r.Chars);
    }

    /// <summary>Where in an editor's text character <paramref name="index"/> of run <paramref name="run"/> starts: an end of a selection a screen reader asks for.</summary>
    internal int TextRunOffset(int box, AccessRuns runs, int run, int index)
    {
        if (runs.Count == 0)
        {
            return 0;
        }

        ref var r = ref runs.Runs[Math.Clamp(run, 0, runs.Count - 1)];
        var text = LineChars(EditorRef(box).Line);
        int at = r.TextStart;
        for (int n = 0; n < index && at < r.TextEnd; n++)
        {
            at = Math.Min(TextBoundaries.NextGrapheme(text, at), r.TextEnd);
        }

        return at;
    }
}
