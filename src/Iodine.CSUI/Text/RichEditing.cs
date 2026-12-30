using System.Runtime.CompilerServices;

using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

/// <summary>
/// Rich text areas: a text area whose line keeps formats (<see cref="RichText"/>) beside its characters.
/// Editing goes through the plain editor's code; the places that change characters carry formats along, and
/// shaping, wrapping and painting read them through the line's <see cref="TextRun.Rich"/>.
/// </summary>
internal sealed partial class UiStore
{
    string? _copiedText;
    FormatRun[] _copiedRuns = [];
    int _copiedRunCount;

    internal Node NewRichTextArea(ReadOnlySpan<char> text, string? placeholder, TextFieldColors? colors, int rows)
    {
        var area = NewTextArea(text, placeholder, colors, rows);
        ref var ed = ref EditorRef(area.Id);
        var rich = new RichText(text.Length);
        ed.Rich = rich;
        ref var run = ref Runs[Tree.Payload(ed.Line)];
        run.Rich = KeepRich(rich);
        run.GlyphCount = -1;
        return area;
    }

    RichText? RichOfLine(int line)
    {
        int r = Runs[Tree.Payload(line)].Rich;
        return r != 0 ? _richTexts[r - 1] as RichText : null;
    }

    ref EditorState RichEditor(Node editor, out RichText rich)
    {
        ref var ed = ref EditorRef(Check(editor));
        if (Unsafe.IsNullRef(ref ed) || ed.Rich == null)
        {
            throw new InvalidOperationException("Iodine: Not a rich text area.");
        }

        rich = ed.Rich;
        return ref ed;
    }

    /// <summary>A rich text area's runs, over its text without what an input method is composing in it.</summary>
    internal FormatRunEnumerator RunsOf(Node editor)
    {
        ref var ed = ref RichEditor(editor, out var rich);
        ReadsText(editor);
        return new FormatRunEnumerator(rich, ed.Composing ? ed.ComposeStart : 0, ed.Composing ? ed.ComposeLength : 0);
    }

    /// <summary>The caret moved: a format chosen for typing at the old place is dropped.</summary>
    void ForgetTyping(ref EditorState ed)
    {
        if (ed.Rich is not { Typing: >= 0 } rich)
        {
            return;
        }

        rich.Typing = -1;
        rich.BoxesStale = true;
        TextTouched(ed.Line);
        Tree.MarkDirty(ed.Line);
    }

    /// <summary>
    /// Formats of [start, end) changed. A change that shapes differently (font, weight, slant, size) reshapes
    /// the paragraphs it touches and lays out again; colours and lines over the text only repaint.
    /// </summary>
    void NoteFormats(int line, int start, int end, bool reshape)
    {
        ref var run = ref Runs[Tree.Payload(line)];
        TextTouched(line);
        if (run.Rich != 0)
        {
            _richTexts[run.Rich - 1]!.BoxesStale = true;
        }

        if (!reshape)
        {
            return;
        }

        if (run.GlyphCount >= 0)
        {
            NoteEdit(ref run, start, end, end);
        }

        ref var ed = ref EditorRef(Tree.Parent(line));
        if (!Unsafe.IsNullRef(ref ed))
        {
            AccessMoved(ref ed, start, end, end);
        }

        Tree.MarkDirty(line);
    }

    /// <summary>Undo or redo a step that changed only formats: put <paramref name="spans"/> back, and select what it changed.</summary>
    void Reformat(int box, in TextEdit e, ReadOnlySpan<FormatSpan> spans)
    {
        ref var ed = ref EditorRef(box);
        ed.Rich!.Replace(e.Start, e.Start + e.Removed, spans);
        NoteFormats(ed.Line, e.Start, e.Start + e.Removed, reshape: true);
        Placed(ref ed, e.CaretBefore, e.AnchorBefore);
        InvalidatePaint(box);
    }

    /// <summary>Copy [lo, hi) of an editor's text; from a rich text area, remember its formats for a paste.</summary>
    void Copy(int box, int lo, int hi, IClipboard clipboard)
    {
        ref var ed = ref EditorRef(box);
        string copied = LineChars(ed.Line)[lo..hi].ToString();
        if (ed.Rich is not { } rich)
        {
            clipboard.SetText(copied);
            return;
        }

        int n = rich.Spans(lo, hi, ref rich.Before);
        if (_copiedRuns.Length < n)
        {
            _copiedRuns = new FormatRun[Math.Max(n, _copiedRuns.Length * 2)];
        }

        for (int i = 0, at = 0; i < n; i++)
        {
            var s = rich.Before[i];
            _copiedRuns[i] = new FormatRun(at, s.Length, rich.FormatOf(s.Format));
            at += s.Length;
        }
        _copiedRunCount = n;
        _copiedText = copied;
        clipboard.Set(ClipboardItem.Text(copied), new ClipboardItem("text/html", RichHtml.Write(copied, _copiedRuns.AsSpan(0, n))));
    }

    /// <summary>Formats for pasting <paramref name="pasted"/> into a rich text area: those it was copied with, if a rich text area here copied it.</summary>
    ReadOnlySpan<FormatSpan> PastedFormats(int box, string pasted)
    {
        if (EditorRef(box).Rich is not { } rich || _copiedText == null || !pasted.AsSpan().SequenceEqual(_copiedText))
        {
            return default;
        }

        if (rich.After.Length < _copiedRunCount)
        {
            rich.After = new FormatSpan[_copiedRunCount];
        }

        for (int i = 0; i < _copiedRunCount; i++)
        {
            rich.After[i] = new FormatSpan(_copiedRuns[i].Length, rich.Number(_copiedRuns[i].Format));
        }

        return rich.After.AsSpan(0, _copiedRunCount);
    }

    internal void ToggleFormat(int box, FormatFlags flags)
    {
        var editor = NodeOf(box);
        ApplyFormat(editor, SelectionHasFormat(editor, flags) ? new FormatChange(Clear: flags) : new FormatChange(Set: flags));
    }

    /// <summary>
    /// Change the formats of the selection, as one undo step; with nothing selected, change the format the
    /// next typed text takes.
    /// </summary>
    internal void ApplyFormat(Node editor, in FormatChange change)
    {
        int box = Check(editor);
        ref var ed = ref RichEditor(editor, out var rich);
        if (ed.Composing)
        {
            CommitComposition(box);
            ed = ref EditorRef(box);
        }
        int lo = ed.SelectionStart, hi = ed.SelectionEnd;
        if (lo == hi)
        {
            var was = rich.FormatOf(rich.InsertFormat(LineChars(ed.Line), lo, lo));
            var now = change.Apply(was);
            rich.Typing = rich.Number(now);
            NoteFormats(ed.Line, lo, lo, FormatChange.Reshapes(in was, in now));
            InvalidatePaint(box);
            return;
        }
        var (before, after, reshapes) = rich.Apply(lo, hi, change);
        if (before == 0)
        {
            return;
        }

        ed.History ??= new UndoHistory();
        ed.History.RecordFormat(lo, hi - lo, rich.Before.AsSpan(0, before), rich.After.AsSpan(0, after), ed.Caret, ed.Anchor);
        NoteFormats(ed.Line, lo, hi, reshapes);
        InvalidatePaint(box);
    }

    internal bool SelectionHasFormat(Node editor, FormatFlags flags)
    {
        ref var ed = ref RichEditor(editor, out var rich);
        ReadsText(editor);
        int lo = ed.SelectionStart, hi = ed.SelectionEnd;
        if (lo == hi)
        {
            return rich.FormatOf(rich.InsertFormat(LineChars(ed.Line), lo, lo)).Has(flags);
        }

        for (int k = rich.RunAt(lo); k < rich.Count && rich.Starts[k] < hi; k++)
        {
            if (!rich.FormatOf(rich.Formats[k]).Has(flags))
            {
                return false;
            }
        }

        return true;
    }

    internal TextFormat FormatAt(Node editor, int index)
    {
        RichEditor(editor, out var rich);
        ReadsText(editor);
        return rich.FormatOf(rich.FormatAt(Math.Clamp(Shown(editor.Id, index, starts: true), 0, Math.Max(0, rich.Length - 1))));
    }

    internal TextFormat TypingFormat(Node editor)
    {
        ref var ed = ref RichEditor(editor, out var rich);
        ReadsText(editor);
        return rich.FormatOf(rich.InsertFormat(LineChars(ed.Line), ed.SelectionStart, ed.SelectionEnd));
    }

    internal void SetRichText(Node editor, ReadOnlySpan<char> text, ReadOnlySpan<FormatRun> runs)
    {
        int box = Check(editor);
        RichEditor(editor, out var rich);
        EndComposition(box);
        SetFieldText(box, text);
        ref var ed = ref EditorRef(box);
        ed.History?.Clear();
        rich.Reset(text.Length);
        foreach (var r in runs)
        {
            int start = Math.Clamp(r.Start, 0, text.Length), end = Math.Clamp(r.Start + r.Length, start, text.Length);
            if (end == start)
            {
                continue;
            }

            var span = new FormatSpan(end - start, rich.Number(r.Format));
            rich.Replace(start, end, new ReadOnlySpan<FormatSpan>(in span));
        }
        NoteFormats(ed.Line, 0, text.Length, reshape: true);
        InvalidatePaint(box);
    }
}
