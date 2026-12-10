namespace Iodine.Signals;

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

/// <summary>One step of a text editor's history: characters [Start, Start + Removed) were replaced by Inserted ones.</summary>
internal struct TextEdit
{
    public int Start;
    public int Removed, Inserted;
    public int TextAt;               // in the history's buffer: the removed characters, then the inserted ones
    public int CaretBefore, AnchorBefore;
    public EditKind Kind;
    public bool RemovedReversed;     // erasing backwards stores what it erased last character first
}

/// <summary>
/// A text editor's undo history: its edits, oldest first, with all their characters in one buffer.
/// <list type="bullet">
/// <item>Typing at the caret extends the last edit, and so does erasing what was just typed, so a run of
/// typing (with its corrections) undoes as one step. Erasing backwards or forwards in a row joins up too.
/// Anything else, and any caret move in between (<see cref="Close"/>), starts a new step.</item>
/// <item>Undone edits stay until a new edit, so they can be redone.</item>
/// <item>At most <see cref="MaxSteps"/> steps and about <see cref="MaxChars"/> characters are kept; the
/// oldest go first. A single edit larger than that is still kept, alone.</item>
/// </list>
/// Its arrays grow while the history fills, and are reused after: steady typing allocates nothing.
/// </summary>
internal sealed class UndoHistory
{
    public const int MaxSteps = 200;
    public const int MaxChars = 1 << 16;

    TextEdit[] _edits = new TextEdit[8];
    char[] _chars = new char[64];
    int _count;       // edits held
    int _done;        // edits applied: those from here to _count can be redone
    int _length;      // characters held
    bool _open;       // the last edit may still grow

    public bool CanUndo => _done > 0;
    public bool CanRedo => _done < _count;
    public int Steps => _count;

    /// <summary>The next edit starts a new step.</summary>
    public void Close() => _open = false;

    public void Clear()
    {
        _count = _done = _length = 0;
        _open = false;
    }

    /// <summary>
    /// Record that [start, start + removed.Length) of the text became <paramref name="inserted"/>, with the
    /// caret and anchor as they were before. Joins the last edit when <paramref name="kind"/> continues it.
    /// </summary>
    public void Record(int start, ReadOnlySpan<char> removed, ReadOnlySpan<char> inserted, int caretBefore, int anchorBefore, EditKind kind)
    {
        if (removed.IsEmpty && inserted.IsEmpty) return;
        if (_done < _count)
        {
            // A new edit after undoing: what was undone can no longer be redone.
            _count = _done;
            _length = _count == 0 ? 0 : End(_edits[_count - 1]);
            _open = false;
        }
        if (_open && _count > 0 && Join(start, removed, inserted, kind)) return;

        int need = removed.Length + inserted.Length;
        while (_count > 0 && (_count >= MaxSteps || _length + need > MaxChars)) DropOldest();
        if (_count == _edits.Length) Array.Resize(ref _edits, Math.Min(MaxSteps, _edits.Length * 2));
        Reserve(need);
        ref var e = ref _edits[_count++];
        e = new TextEdit
        {
            Start = start, Removed = removed.Length, Inserted = inserted.Length, TextAt = _length,
            CaretBefore = caretBefore, AnchorBefore = anchorBefore, Kind = kind, RemovedReversed = kind == EditKind.Backspace,
        };
        if (e.RemovedReversed) CopyReversed(removed, _chars.AsSpan(_length));
        else removed.CopyTo(_chars.AsSpan(_length));
        inserted.CopyTo(_chars.AsSpan(_length + removed.Length));
        _length += need;
        _done = _count;
        _open = kind != EditKind.Other;
    }

    /// <summary>Extend the last edit, if this one continues it. The last edit's characters end the buffer, so it can grow in place.</summary>
    bool Join(int start, ReadOnlySpan<char> removed, ReadOnlySpan<char> inserted, EditKind kind)
    {
        ref var last = ref _edits[_count - 1];
        switch (kind)
        {
            case EditKind.Typing when last.Kind == EditKind.Typing && removed.IsEmpty && start == last.Start + last.Inserted:
                Reserve(inserted.Length);
                inserted.CopyTo(_chars.AsSpan(_length));
                last.Inserted += inserted.Length;
                _length += inserted.Length;
                return true;
            case EditKind.Backspace when last.Kind == EditKind.Typing && inserted.IsEmpty
                                         && start >= last.Start && start + removed.Length == last.Start + last.Inserted:
                // Erasing what was just typed: it was never there.
                last.Inserted -= removed.Length;
                _length -= removed.Length;
                if (last.Inserted == 0 && last.Removed == 0) { _count--; _done = _count; _open = false; }
                return true;
            case EditKind.Backspace when last.Kind == EditKind.Backspace && inserted.IsEmpty && start + removed.Length == last.Start:
                Reserve(removed.Length);
                CopyReversed(removed, _chars.AsSpan(_length));
                last.Removed += removed.Length;
                last.Start = start;
                _length += removed.Length;
                return true;
            case EditKind.Delete when last.Kind == EditKind.Delete && inserted.IsEmpty && start == last.Start:
                Reserve(removed.Length);
                removed.CopyTo(_chars.AsSpan(_length));
                last.Removed += removed.Length;
                _length += removed.Length;
                return true;
        }
        return false;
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
        var removed = _chars.AsSpan(e.TextAt, e.Removed);
        if (e.RemovedReversed) CopyReversed(removed, destination);
        else removed.CopyTo(destination);
    }

    public ReadOnlySpan<char> InsertedOf(in TextEdit e) => _chars.AsSpan(e.TextAt + e.Removed, e.Inserted);

    static int End(in TextEdit e) => e.TextAt + e.Removed + e.Inserted;

    static void CopyReversed(ReadOnlySpan<char> source, Span<char> destination)
    {
        for (int i = 0; i < source.Length; i++) destination[source.Length - 1 - i] = source[i];
    }

    void Reserve(int more)
    {
        if (_length + more <= _chars.Length) return;
        // Over the cap, the oldest steps make room first (never the open one being extended).
        while (_count > 1 && _length + more > MaxChars) DropOldest();
        if (_length + more > _chars.Length)
            Array.Resize(ref _chars, Math.Max(_length + more, Math.Min(MaxChars, _chars.Length * 2)));
    }

    void DropOldest()
    {
        int shift = End(_edits[0]);
        Array.Copy(_edits, 1, _edits, 0, _count - 1);
        _count--;
        _done = Math.Max(0, _done - 1);
        Array.Copy(_chars, shift, _chars, 0, _length - shift);
        _length -= shift;
        for (int i = 0; i < _count; i++) _edits[i].TextAt -= shift;
    }
}
