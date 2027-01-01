namespace Iodine.CSUI;

/// <summary>What made an edit, which decides whether the next one joins it.</summary>
internal enum EditKind : byte
{
    /// <summary>Pasting, cutting, dropping, an input method's commit: always a step of its own.</summary>
    Other,
    /// <summary>Characters typed at the caret.</summary>
    Typing,
    /// <summary>Erasing backwards from the caret.</summary>
    Backspace,
    /// <summary>Erasing forwards from the caret.</summary>
    Delete,
}

/// <summary>
/// One step of a text editor's history: characters [Start, Start + Removed) were replaced by Inserted ones.
/// In a rich text editor it also holds the formats of both, as spans; a step that changed only formats
/// (<see cref="FormatOnly"/>) keeps no characters, and Removed and Inserted are the length it changed.
/// </summary>
internal struct TextEdit
{
    public int Start;
    public int Removed, Inserted;
    public int TextAt;
    public int SpanAt;
    public int SpansRemoved, SpansInserted;
    public int CaretBefore, AnchorBefore;
    public EditKind Kind;
    public bool RemovedReversed;
    public bool FormatOnly;

    public readonly int Chars => FormatOnly ? 0 : Removed + Inserted;
}

/// <summary>
/// A text editor's undo history: its edits, oldest first, with all their characters in one buffer.
/// <list type="bullet">
/// <item>Typing at the caret extends the last edit, and so does erasing what was just typed, or typing over what was
/// added to it to complete it, so a run of typing (with its corrections and completions) undoes as one step. Erasing
/// backwards or forwards in a row joins up too.
/// Anything else, and any caret move in between (<see cref="Close"/>), starts a new step.</item>
/// <item>Undone edits stay until a new edit, so they can be redone.</item>
/// <item>At most <see cref="MaxSteps"/> steps and about <see cref="MaxChars"/> characters (and as many
/// format spans) are kept; the oldest go first. A single edit larger than that is still kept, alone.</item>
/// </list>
/// Its arrays grow while the history fills, and are reused after: steady typing allocates nothing.
/// </summary>
internal sealed class UndoHistory
{
    public const int MaxSteps = 200;
    public const int MaxChars = 1 << 16;

    TextEdit[] _edits = new TextEdit[8];
    char[] _chars = new char[64];
    FormatSpan[] _spans = [];
    int _count;
    int _done;
    int _length;
    int _spanLength;
    bool _open;

    public bool CanUndo => _done > 0;
    public bool CanRedo => _done < _count;
    public int Steps => _count;

    /// <summary>The next edit starts a new step.</summary>
    public void Close() => _open = false;

    public void Clear()
    {
        _count = _done = _length = _spanLength = 0;
        _open = false;
    }

    /// <summary>
    /// Record that [start, start + removed.Length) of the text became <paramref name="inserted"/>, with the
    /// caret and anchor as they were before. Joins the last edit when <paramref name="kind"/> continues it.
    /// </summary>
    /// <para>A rich text editor passes the formats of both too, as spans.</para>
    public void Record(int start, ReadOnlySpan<char> removed, ReadOnlySpan<char> inserted, int caretBefore, int anchorBefore, EditKind kind,
        ReadOnlySpan<FormatSpan> removedSpans = default, ReadOnlySpan<FormatSpan> insertedSpans = default)
    {
        if (removed.IsEmpty && inserted.IsEmpty)
        {
            return;
        }

        TruncateRedo();
        if (_open && _count > 0 && Join(start, removed, inserted, kind, removedSpans, insertedSpans))
        {
            return;
        }

        ref var e = ref Add(removed.Length + inserted.Length, removedSpans.Length + insertedSpans.Length);
        e = new TextEdit
        {
            Start = start,
            Removed = removed.Length,
            Inserted = inserted.Length,
            TextAt = _length,
            SpanAt = _spanLength,
            SpansRemoved = removedSpans.Length,
            SpansInserted = insertedSpans.Length,
            CaretBefore = caretBefore,
            AnchorBefore = anchorBefore,
            Kind = kind,
            RemovedReversed = kind == EditKind.Backspace,
        };
        if (e.RemovedReversed)
        {
            CopyReversed(removed, _chars.AsSpan(_length));
            CopyReversed(removedSpans, _spans.AsSpan(_spanLength));
        }
        else
        {
            removed.CopyTo(_chars.AsSpan(_length));
            removedSpans.CopyTo(_spans.AsSpan(_spanLength));
        }
        inserted.CopyTo(_chars.AsSpan(_length + removed.Length));
        insertedSpans.CopyTo(_spans.AsSpan(_spanLength + removedSpans.Length));
        _length += e.Chars;
        _spanLength += e.SpansRemoved + e.SpansInserted;
        _done = _count;
        _open = kind != EditKind.Other;
    }

    /// <summary>Record that the formats of [start, start + length) went from <paramref name="before"/> to <paramref name="after"/>: a step of its own.</summary>
    public void RecordFormat(int start, int length, ReadOnlySpan<FormatSpan> before, ReadOnlySpan<FormatSpan> after, int caretBefore, int anchorBefore)
    {
        TruncateRedo();
        ref var e = ref Add(0, before.Length + after.Length);
        e = new TextEdit
        {
            Start = start,
            Removed = length,
            Inserted = length,
            TextAt = _length,
            SpanAt = _spanLength,
            SpansRemoved = before.Length,
            SpansInserted = after.Length,
            CaretBefore = caretBefore,
            AnchorBefore = anchorBefore,
            Kind = EditKind.Other,
            FormatOnly = true,
        };
        before.CopyTo(_spans.AsSpan(_spanLength));
        after.CopyTo(_spans.AsSpan(_spanLength + before.Length));
        _spanLength += before.Length + after.Length;
        _done = _count;
        _open = false;
    }

    void TruncateRedo()
    {
        if (_done == _count)
        {
            return;
        }
        _count = _done;
        _length = _count == 0 ? 0 : End(_edits[_count - 1]);
        _spanLength = _count == 0 ? 0 : SpanEnd(_edits[_count - 1]);
        _open = false;
    }

    /// <summary>Room for a new step of <paramref name="chars"/> characters and <paramref name="spans"/> spans, dropping the oldest steps over the caps.</summary>
    ref TextEdit Add(int chars, int spans)
    {
        while (_count > 0 && (_count >= MaxSteps || _length + chars > MaxChars || _spanLength + spans > MaxChars))
        {
            DropOldest();
        }

        if (_count == _edits.Length)
        {
            Array.Resize(ref _edits, Math.Min(MaxSteps, _edits.Length * 2));
        }

        Reserve(chars);
        ReserveSpans(spans);
        return ref _edits[_count++];
    }

    /// <summary>Extend the last edit, if this one continues it. The last edit's characters end the buffer, so it can grow in place.</summary>
    bool Join(int start, ReadOnlySpan<char> removed, ReadOnlySpan<char> inserted, EditKind kind,
        ReadOnlySpan<FormatSpan> removedSpans, ReadOnlySpan<FormatSpan> insertedSpans)
    {
        ref var last = ref _edits[_count - 1];
        switch (kind)
        {
            case EditKind.Typing when last.Kind == EditKind.Typing && start >= last.Start && start + removed.Length == last.Start + last.Inserted:
                last.Inserted -= removed.Length;
                _length -= removed.Length;
                TrimSpans(ref last.SpansInserted, removed.Length);
                last = ref Grow(inserted.Length, insertedSpans.Length);
                inserted.CopyTo(_chars.AsSpan(_length));
                last.Inserted += inserted.Length;
                _length += inserted.Length;
                AppendSpans(ref last.SpansInserted, insertedSpans, reversed: false);
                return true;
            case EditKind.Backspace when last.Kind == EditKind.Typing && inserted.IsEmpty
                                         && start >= last.Start && start + removed.Length == last.Start + last.Inserted:
                last.Inserted -= removed.Length;
                _length -= removed.Length;
                TrimSpans(ref last.SpansInserted, removed.Length);
                if (last.Inserted == 0 && last.Removed == 0) { _count--; _done = _count; _open = false; }
                return true;
            case EditKind.Backspace when last.Kind == EditKind.Backspace && inserted.IsEmpty && start + removed.Length == last.Start:
                last = ref Grow(removed.Length, removedSpans.Length);
                CopyReversed(removed, _chars.AsSpan(_length));
                last.Removed += removed.Length;
                last.Start = start;
                _length += removed.Length;
                AppendSpans(ref last.SpansRemoved, removedSpans, reversed: true);
                return true;
            case EditKind.Delete when last.Kind == EditKind.Delete && inserted.IsEmpty && start == last.Start:
                last = ref Grow(removed.Length, removedSpans.Length);
                removed.CopyTo(_chars.AsSpan(_length));
                last.Removed += removed.Length;
                _length += removed.Length;
                AppendSpans(ref last.SpansRemoved, removedSpans, reversed: false);
                return true;
        }
        return false;
    }

    /// <summary>
    /// Room for the last edit to take <paramref name="chars"/> more characters and <paramref name="spans"/> more spans,
    /// then the last edit: making room can drop older steps, which moves it.
    /// </summary>
    ref TextEdit Grow(int chars, int spans)
    {
        Reserve(chars);
        ReserveSpans(spans);
        return ref _edits[_count - 1];
    }

    /// <summary>Spans that continue the last edit's, which end the buffer: one in the same format as the last lengthens it.</summary>
    void AppendSpans(ref int count, ReadOnlySpan<FormatSpan> spans, bool reversed)
    {
        if (spans.IsEmpty)
        {
            return;
        }

        ReserveSpans(spans.Length);
        for (int i = 0; i < spans.Length; i++)
        {
            var s = spans[reversed ? spans.Length - 1 - i : i];
            if (count > 0 && _spans[_spanLength - 1].Format == s.Format)
            {
                _spans[_spanLength - 1].Length += s.Length;
            }
            else { _spans[_spanLength++] = s; count++; }
        }
    }

    /// <summary>Take <paramref name="length"/> characters off the end of the spans that end the buffer.</summary>
    void TrimSpans(ref int count, int length)
    {
        while (length > 0 && count > 0)
        {
            ref var s = ref _spans[_spanLength - 1];
            int cut = Math.Min(length, s.Length);
            s.Length -= cut;
            length -= cut;
            if (s.Length == 0) { _spanLength--; count--; }
        }
    }

    /// <summary>Step back: the edit to reverse. Its removed characters come from <see cref="CopyRemoved"/>.</summary>
    public TextEdit Undo()
    {
        _open = false;
        return _edits[--_done];
    }

    /// <summary>Step forward again: the edit to repeat. Its inserted characters come from <see cref="InsertedOf"/>.</summary>
    public TextEdit Redo()
    {
        _open = false;
        return _edits[_done++];
    }

    /// <summary>The characters <paramref name="e"/> removed, in text order.</summary>
    public void CopyRemoved(in TextEdit e, Span<char> destination)
    {
        ReadOnlySpan<char> removed = _chars.AsSpan(e.TextAt, e.Removed);
        if (e.RemovedReversed)
        {
            CopyReversed(removed, destination);
        }
        else
        {
            removed.CopyTo(destination);
        }
    }

    public ReadOnlySpan<char> InsertedOf(in TextEdit e) => _chars.AsSpan(e.TextAt + e.Removed, e.Inserted);

    /// <summary>The formats of what <paramref name="e"/> removed, in text order, into <paramref name="into"/>; returns how many.</summary>
    public int CopyRemovedSpans(in TextEdit e, ref FormatSpan[] into)
    {
        if (into.Length < e.SpansRemoved)
        {
            into = new FormatSpan[e.SpansRemoved];
        }

        ReadOnlySpan<FormatSpan> removed = _spans.AsSpan(e.SpanAt, e.SpansRemoved);
        if (e.RemovedReversed)
        {
            CopyReversed(removed, into);
        }
        else
        {
            removed.CopyTo(into);
        }

        return e.SpansRemoved;
    }

    public ReadOnlySpan<FormatSpan> InsertedSpansOf(in TextEdit e) => _spans.AsSpan(e.SpanAt + e.SpansRemoved, e.SpansInserted);

    static int End(in TextEdit e) => e.TextAt + e.Chars;
    static int SpanEnd(in TextEdit e) => e.SpanAt + e.SpansRemoved + e.SpansInserted;

    static void CopyReversed<T>(ReadOnlySpan<T> source, Span<T> destination)
    {
        for (int i = 0; i < source.Length; i++)
        {
            destination[source.Length - 1 - i] = source[i];
        }
    }

    void ReserveSpans(int more)
    {
        if (_spanLength + more <= _spans.Length)
        {
            return;
        }

        while (_count > 1 && _spanLength + more > MaxChars)
        {
            DropOldest();
        }

        if (_spanLength + more > _spans.Length)
        {
            Array.Resize(ref _spans, Math.Max(_spanLength + more, Math.Min(MaxChars, Math.Max(8, _spans.Length * 2))));
        }
    }

    void Reserve(int more)
    {
        if (_length + more <= _chars.Length)
        {
            return;
        }
        while (_count > 1 && _length + more > MaxChars)
        {
            DropOldest();
        }

        if (_length + more > _chars.Length)
        {
            Array.Resize(ref _chars, Math.Max(_length + more, Math.Min(MaxChars, _chars.Length * 2)));
        }
    }

    void DropOldest()
    {
        int shift = End(_edits[0]), spanShift = SpanEnd(_edits[0]);
        Array.Copy(_edits, 1, _edits, 0, _count - 1);
        _count--;
        _done = Math.Max(0, _done - 1);
        Array.Copy(_chars, shift, _chars, 0, _length - shift);
        _length -= shift;
        if (spanShift > 0)
        {
            Array.Copy(_spans, spanShift, _spans, 0, _spanLength - spanShift);
        }

        _spanLength -= spanShift;
        for (int i = 0; i < _count; i++)
        {
            _edits[i].TextAt -= shift;
            _edits[i].SpanAt -= spanShift;
        }
    }
}
