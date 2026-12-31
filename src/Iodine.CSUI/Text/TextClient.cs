using System.Numerics;

using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

/// <summary>
/// What a host that edits text itself asks of a text field, a text area or selectable text. Its indexes count the
/// characters shown, an input method's text in progress among them, but for a password's, which count its text's.
/// Its coordinates start at the first line's start, as if nothing scrolled the text.
/// </summary>
internal sealed partial class UiStore
{
    /// <summary>The run a node's text is in, shaped and broken into lines, and where its first line starts in the node's box, scrolled.</summary>
    ref TextRun LinesOf(int id, out Point start, out float width, out TextAlign align)
    {
        start = TextStart(id, out width, out align);
        int text = TextNodeOf(id);
        if (text != id)
        {
            return ref EditorRun(text);
        }

        ref var run = ref Shaped(text, Tree.Payload(text));
        Wrap(ref run, width);
        return ref run;
    }

    SecretText? SecretOf(int id) => (Ui[id].Flags & UiFlags.Editor) != 0 ? EditorRef(id).Secret : null;

    /// <summary>What of the text the client's index names, as an index of the characters shown.</summary>
    int ToShown(int id, int index) => SecretOf(id) is { } secret ? secret.Index(index) : index;

    int FromShown(int id, int index) => SecretOf(id) is { } secret ? secret.Offset(index) : index;

    internal ReadOnlySpan<char> ClientChars(int id) => SecretOf(id) is { } secret ? secret.Text : TextChars(TextNodeOf(id));

    internal int ClientVersion(int id) =>
        (Ui[id].Flags & UiFlags.Editor) == 0 ? SelectionRef(id).Version
        : EditorRef(id) is { Secret: { } secret } ? secret.Version : EditorRef(id).TextVersion;

    /// <summary>
    /// A number that differs once the selection's ends or the lines of the text are drawn elsewhere. Drawn as before, the text
    /// has the same one, however often it was shaped or wrapped since.
    /// </summary>
    internal int ClientLayout(int id)
    {
        ref var run = ref LinesOf(id, out _, out _, out _);
        int lines = HashCode.Combine(run.Width, run.Widest, run.LineCount, run.LineHeight);
        var (anchor, caret) = ClientSelection(id);
        bool upstream = (Ui[id].Flags & UiFlags.Editor) != 0 && EditorRef(id).Upstream;
        return HashCode.Combine(lines, ClientCaret(id, new TextSpot(caret, upstream)), anchor == caret ? default : ClientCaret(id, new TextSpot(anchor)));
    }

    internal (int Anchor, int Caret) ClientSelection(int id)
    {
        if ((Ui[id].Flags & UiFlags.Editor) == 0)
        {
            ref var s = ref SelectionRef(id);
            return (s.Anchor, s.Caret);
        }

        ref var ed = ref EditorRef(id);
        if (ed.Composing)
        {
            int start = ed.ComposeStart + ed.ComposeMarkStart;
            return (start, start + ed.ComposeMarkLength);
        }

        return (FromShown(id, ed.Anchor), FromShown(id, ed.Caret));
    }

    /// <summary>What an input method has in progress in an editor, or null.</summary>
    internal (int Start, int End)? ClientMarked(int id)
    {
        if ((Ui[id].Flags & UiFlags.Editor) == 0)
        {
            return null;
        }

        ref var ed = ref EditorRef(id);
        return ed.Composing ? (ed.ComposeStart, ed.ComposeStart + ed.ComposeLength) : null;
    }

    /// <summary>Selects from <paramref name="anchor"/> to <paramref name="caret"/>, the end that moves and is scrolled to.</summary>
    internal void ClientSelect(int id, int anchor, TextSpot caret)
    {
        if ((Ui[id].Flags & UiFlags.Editor) == 0)
        {
            SelectText(NodeOf(id), anchor, caret.Index);
            return;
        }

        ref var ed = ref EditorRef(id);
        if (ed.Composing)
        {
            int from = Math.Min(anchor, caret.Index) - ed.ComposeStart, to = Math.Max(anchor, caret.Index) - ed.ComposeStart;
            if (from >= 0 && to <= ed.ComposeLength)
            {
                (ed.ComposeMarkStart, ed.ComposeMarkLength) = (from, to - from);
                Placed(ref ed, ed.ComposeStart + from, ed.ComposeStart + from);
                InvalidatePaint(id);
                return;
            }

            CommitComposition(id);
            ed = ref EditorRef(id);
        }

        ed.History?.Close();
        var text = LineChars(ed.Line);
        int moved = TextBoundaries.Floor(text, Math.Clamp(ToShown(id, caret.Index), 0, text.Length));
        int stays = TextBoundaries.Floor(text, Math.Clamp(ToShown(id, anchor), 0, text.Length));
        float goal = _goal.Id == id && _goal.Index == caret.Index ? _goal.X : float.NaN;
        Placed(ref ed, moved, stays, caret.Upstream);
        ed.GoalX = goal;
        InvalidatePaint(id);
    }

    /// <summary>The column a line up or down was last asked for from, which goes with the caret if it goes there.</summary>
    (int Id, int Index, float X) _goal;

    /// <summary>Puts text in place of a range, as a correction does, and the caret after it.</summary>
    internal void ClientReplace(int id, int start, int end, ReadOnlySpan<char> by)
    {
        CommitComposition(id);
        int length = ClientChars(id).Length;
        (start, end) = (Math.Clamp(start, 0, length), Math.Clamp(end, start, length));
        InsertOver(id, ToShown(id, start), ToShown(id, end), by, EditKind.Other, EditSource.Typing);
    }

    /// <summary>Erases a range, as Backspace does, and leaves the caret there.</summary>
    internal void ClientErase(int id, int start, int end)
    {
        CommitComposition(id);
        int length = ClientChars(id).Length;
        (start, end) = (Math.Clamp(start, 0, length), Math.Clamp(end, start, length));
        Replace(id, ToShown(id, start), ToShown(id, end), default, EditKind.Backspace, EditSource.Erasing);
    }

    /// <summary>Underlines a range an on-screen keyboard works on, or nothing for -1.</summary>
    internal void ClientUnderline(int id, int start, int end)
    {
        ref var ed = ref EditorRef(id);
        var now = start < 0 ? new Underlined(0, 0) : new Underlined(ToShown(id, start), ToShown(id, end));
        if (ed.Underlined != now)
        {
            ed.Underlined = now;
            InvalidatePaint(id);
        }
    }

    /// <summary>Types text at the caret or over the selection, or in place of what an input method has in progress.</summary>
    internal void ClientInsert(int id, ReadOnlySpan<char> text)
    {
        EndComposition(id);
        Insert(id, text);
    }

    internal void ClientKeep(int id) => CommitComposition(id);

    /// <summary>Whether an editor or selectable text would take a key itself.</summary>
    internal bool TakesKey(int id, in KeyDownEvent k)
    {
        bool primary = k.Modifiers.Has(ModifierKeys.Primary);
        if ((Ui[id].Flags & UiFlags.Editor) == 0)
        {
            return primary && k.Key is Key.A or Key.C;
        }

        ref var ed = ref EditorRef(id);
        if (ed.Passes is { } passes && passes(k, ed.Anchor, ed.Caret, LineChars(ed.Line).Length))
        {
            return false;
        }

        return k.Key switch
        {
            Key.Up or Key.Down => !ed.PassesUpDown || (k.Modifiers & ~(Modifiers.Shift | Modifiers.Alt)) != 0,
            Key.Left or Key.Right or Key.Backspace => true,
            Key.A or Key.C or Key.X or Key.V or Key.Z => primary,
            _ => false,
        };
    }

    /// <summary>The index some graphemes after another, or before it for a negative number.</summary>
    internal int ClientStep(int id, int index, int graphemes)
    {
        var text = ClientChars(id);
        index = Math.Clamp(index, 0, text.Length);
        for (; graphemes > 0 && index < text.Length; graphemes--)
        {
            index = TextBoundaries.NextGrapheme(text, index);
        }

        for (; graphemes < 0 && index > 0; graphemes++)
        {
            index = TextBoundaries.PreviousGrapheme(text, index);
        }

        return index;
    }

    internal Bounds ClientCaret(int id, TextSpot at)
    {
        ref var run = ref LinesOf(id, out _, out float width, out var align);
        TextLine single = default;
        var view = Paragraph(ref run, ref single);
        int index = Math.Clamp(ToShown(id, at.Index), 0, run.Length);
        int i = CaretLine(view.Lines, index, at.Upstream);
        ref readonly var line = ref view.Lines[i];
        float x = TextLayout.AlignOffset(line, width, align, run.BaseLevel) + TextLayout.CaretX(view.Text, view.Glyphs, run.Width, line, run.BaseLevel, index);
        return new Bounds(x, view.LineTop(i, run.LineHeight), CaretWidth, view.LineHeightOf(i, run.LineHeight));
    }

    internal void ClientCover(int id, int start, int end, List<Bounds> into)
    {
        ref var run = ref LinesOf(id, out _, out float width, out var align);
        TextLine single = default;
        var view = Paragraph(ref run, ref single);
        (start, end) = (Math.Clamp(ToShown(id, start), 0, run.Length), Math.Clamp(ToShown(id, end), 0, run.Length));
        if (end <= start)
        {
            return;
        }

        for (int i = TextLayout.LineOf(view.Lines, start); i < view.Lines.Length && end > view.Lines[i].TextStart; i++)
        {
            if (LineRange(ref run, view, width, align, i, start, end, toLineEnd: true, out var covered))
            {
                into.Add(covered);
            }
        }
    }

    internal TextSpot ClientSpotAt(int id, Point at)
    {
        ref var run = ref LinesOf(id, out _, out float width, out var align);
        TextLine single = default;
        var view = Paragraph(ref run, ref single);
        int i = view.LineAt(at.Y, run.LineHeight);
        ref readonly var line = ref view.Lines[i];
        return SpotOn(id, ref run, view, i, at.X - TextLayout.AlignOffset(line, width, align, run.BaseLevel));
    }

    /// <summary>The place on a line nearest <paramref name="x"/>, from the line's own start.</summary>
    TextSpot SpotOn(int id, ref TextRun run, in ParagraphView view, int i, float x)
    {
        ref readonly var line = ref view.Lines[i];
        int index = TextLayout.HitTest(view.Text, view.Glyphs, run.Width, line, run.BaseLevel, x);
        bool upstream = index == line.TextEnd && i + 1 < view.Lines.Length && view.Lines[i + 1].TextStart == index;
        return new TextSpot(FromShown(id, index), upstream);
    }

    internal (int Start, int End) ClientLine(int id, TextSpot at)
    {
        ref var run = ref LinesOf(id, out _, out _, out _);
        TextLine single = default;
        var view = Paragraph(ref run, ref single);
        ref readonly var line = ref view.Lines[CaretLine(view.Lines, Math.Clamp(ToShown(id, at.Index), 0, run.Length), at.Upstream)];
        int end = line.TextEnd;
        while (end > line.TextStart && TextLayout.IsHardBreak(view.Text[end - 1]))
        {
            end--;
        }

        return (FromShown(id, line.TextStart), FromShown(id, end));
    }

    /// <summary>The place some lines under another, in its column, or the text's start or end past the first and last line.</summary>
    internal TextSpot ClientBelow(int id, TextSpot at, int lines)
    {
        ref var run = ref LinesOf(id, out _, out float width, out var align);
        TextLine single = default;
        var view = Paragraph(ref run, ref single);
        int index = Math.Clamp(ToShown(id, at.Index), 0, run.Length), from = CaretLine(view.Lines, index, at.Upstream), to = from + lines;
        ref readonly var line = ref view.Lines[from];
        bool kept = (Ui[id].Flags & UiFlags.Editor) != 0 && EditorRef(id) is var ed && ed.Caret == index && !float.IsNaN(ed.GoalX);
        float x = kept ? EditorRef(id).GoalX
            : TextLayout.AlignOffset(line, width, align, run.BaseLevel) + TextLayout.CaretX(view.Text, view.Glyphs, run.Width, line, run.BaseLevel, index);
        var found = to < 0 ? new TextSpot(0)
            : to >= view.Lines.Length ? new TextSpot(FromShown(id, run.Length))
            : SpotOn(id, ref run, view, to, x - TextLayout.AlignOffset(view.Lines[to], width, align, run.BaseLevel));
        _goal = (id, found.Index, x);
        return found;
    }

    internal bool ClientRightToLeft(int id) => (LinesOf(id, out _, out _, out _).BaseLevel & 1) != 0;

    /// <summary>
    /// Where a node's text is drawn, in its own coordinates: what of it shows, the field around that, and as far around the
    /// field as a selection's handles may reach. They reach over an edge of the field only where no more text is hidden
    /// beyond it, which would show there too, and not over the edge of a view that scrolls the field.
    /// </summary>
    internal TextClientPlace ClientPlace(int id)
    {
        const float Above = 16, Beside = 10;
        var place = PlaceOf(id);
        ref var run = ref LinesOf(id, out var start, out float width, out var align);
        TextLine single = default;
        var view = Paragraph(ref run, ref single);
        float height = view.Height(run.LineHeight);
        var matrix = Matrix3x2.CreateTranslation(place.Box.X + start.X, place.Box.Y + start.Y);
        var field = new Bounds(-start.X, -start.Y, place.Box.Width, place.Box.Height);
        Bounds text;
        if ((Ui[id].Flags & UiFlags.Editor) != 0)
        {
            ref var ed = ref EditorRef(id);
            var (viewWidth, viewHeight) = EditorView(id);
            text = new Bounds(ed.ScrollX, ed.ScrollY, viewWidth, viewHeight);
        }
        else
        {
            text = new Bounds(0, 0, width, height);
        }

        if (place.Transformed)
        {
            matrix *= place.Transform;
        }

        if (!Matrix3x2.Invert(matrix, out var back))
        {
            return new TextClientPlace(default, default, default, Matrix3x2.Identity);
        }

        var clip = Around(place.Clip, back);
        Bounds seen = field.Intersect(clip), shown = text.Intersect(clip);
        if (seen.Width <= 0 || seen.Height <= 0)
        {
            return new TextClientPlace(default, default, default, matrix);
        }

        bool one = (Ui[id].Flags & UiFlags.Editor) != 0 && !EditorRef(id).Multiline;
        float lineStart = one ? TextLayout.AlignOffset(view.Lines[0], width, align, run.BaseLevel) : text.X, lineEnd = one ? lineStart + view.Lines[0].Width : text.Right;
        float left = seen.X > field.X + 0.5f || lineStart < text.X - 0.5f ? 0 : Beside, right = seen.Right < field.Right - 0.5f || lineEnd > text.Right + 0.5f ? 0 : Beside;
        float top = seen.Y > field.Y + 0.5f || text.Y > 0.5f ? 0 : Above, bottom = seen.Bottom < field.Bottom - 0.5f || height > text.Bottom + 0.5f ? 0 : Above;
        var around = new Bounds(seen.X - left, seen.Y - top, seen.Width + left + right, seen.Height + top + bottom);
        return new TextClientPlace(shown, seen, around, matrix);
    }

    static Bounds Around(Bounds b, in Matrix3x2 by)
    {
        Vector2 p0 = Vector2.Transform(new(b.X, b.Y), by), p1 = Vector2.Transform(new(b.Right, b.Y), by),
            p2 = Vector2.Transform(new(b.X, b.Bottom), by), p3 = Vector2.Transform(new(b.Right, b.Bottom), by);
        var min = Vector2.Min(Vector2.Min(p0, p1), Vector2.Min(p2, p3));
        var max = Vector2.Max(Vector2.Max(p0, p1), Vector2.Max(p2, p3));
        return new Bounds(min.X, min.Y, max.X - min.X, max.Y - min.Y);
    }
}
