namespace Iodine.CSUI;

/// <remarks>This half is the keyboard's: what it asks of its copy of the text and does to it, on its own thread.</remarks>
internal sealed partial class TextMirror
{
    /// <summary>A keyboard begins with the text: what one before it does isn't done any more, and what it worked on is typed text.</summary>
    /// <returns>The number the keyboard's calls carry.</returns>
    public int Open()
    {
        bool woke;
        int connection;
        lock (_gate)
        {
            if (!_live)
            {
                return 0;
            }

            _depth = 0;
            Finish();
            Ready();
            woke = _ready > 0 || _owed;
            connection = _connection = ++_opened;
        }

        Wake(woke);
        return connection;
    }

    /// <summary>Has the app's thread look at the text again, though nothing was done to it.</summary>
    public void Nudge() => wake();

    /// <summary>A keyboard is done with the text.</summary>
    public void Close(int connection)
    {
        bool woke;
        lock (_gate)
        {
            if (!Owns(connection))
            {
                return;
            }

            _depth = 0;
            Finish();
            Ready();
            woke = _ready > 0 || _owed;
            _connection = 0;
        }

        Wake(woke);
    }

    /// <summary>What follows, until <see cref="End"/>, is one edit.</summary>
    public bool Begin(int connection)
    {
        lock (_gate)
        {
            if (!Owns(connection))
            {
                return false;
            }

            if (_depth++ == 0)
            {
                _since = _now();
            }

            return true;
        }
    }

    /// <summary>Ends what <see cref="Begin"/> began. Returns whether another is still open.</summary>
    public bool End(int connection)
    {
        bool woke;
        lock (_gate)
        {
            if (!Owns(connection) || _depth == 0)
            {
                return false;
            }

            if (--_depth > 0)
            {
                return true;
            }

            Ready();
            woke = _ready > 0 || _owed;
        }

        Wake(woke);
        return false;
    }

    /// <summary>Whether the keyboard is in the middle of an edit of several parts.</summary>
    public bool IsOpen(int connection)
    {
        lock (_gate)
        {
            return Owns(connection) && _depth > 0;
        }
    }

    /// <summary>Whether a keyboard's calls still count.</summary>
    public bool Hears(int connection)
    {
        lock (_gate)
        {
            return Owns(connection);
        }
    }

    /// <summary>Types text over the selection, or in place of what the keyboard works on.</summary>
    /// <param name="connection">The keyboard's number.</param>
    /// <param name="text">The text.</param>
    /// <param name="cursor">Where the caret goes, as Android counts it: 1 is after the text and 0 before it, and so on from there.</param>
    public bool Commit(int connection, ReadOnlySpan<char> text, int cursor) => Edit(connection, text, cursor, composes: false);

    /// <summary>As <see cref="Commit"/>, and goes on working on the text.</summary>
    public bool Compose(int connection, ReadOnlySpan<char> text, int cursor) => Edit(connection, text, cursor, composes: true);

    bool Edit(int connection, ReadOnlySpan<char> text, int cursor, bool composes)
    {
        lock (_gate)
        {
            if (!Owns(connection))
            {
                return false;
            }

            if (text is "\n" && !composes && !_marks.HasMark)
            {
                Enter(Modifiers.None, repeat: false);
            }
            else
            {
                var (start, end) = _marks.HasMark ? (_marks.MarkStart, _marks.MarkEnd) : (_marks.Start, _marks.End);
                Put(start, end, text, cursor, composes);
            }
        }

        Wake();
        return true;
    }

    /// <summary>Puts text in place of what is between two indexes. What the keyboard worked on is typed text from then on.</summary>
    public bool Replace(int connection, int start, int end, ReadOnlySpan<char> text, int cursor)
    {
        lock (_gate)
        {
            if (!Owns(connection))
            {
                return false;
            }

            Finish();
            int length = _text.Length;
            (start, end) = (Math.Clamp(Math.Min(start, end), 0, length), Math.Clamp(Math.Max(start, end), 0, length));
            Put(start, end, text, cursor, composes: false);
        }

        Wake();
        return true;
    }

    /// <summary>Goes on working on text that is there.</summary>
    public bool Mark(int connection, int start, int end)
    {
        lock (_gate)
        {
            if (!Owns(connection))
            {
                return false;
            }

            int length = _text.Length;
            (start, end) = (Math.Clamp(Math.Min(start, end), 0, length), Math.Clamp(Math.Max(start, end), 0, length));
            var marks = start == end ? new TextMarks(_marks.Anchor, _marks.Caret) : _marks with { MarkStart = start, MarkEnd = end };
            if (!_keys && marks != _marks)
            {
                Queue(new MirrorEdit { After = marks }, default);
            }
        }

        Wake();
        return true;
    }

    /// <summary>What the keyboard works on is typed text from now on.</summary>
    public bool Keep(int connection)
    {
        lock (_gate)
        {
            if (!Owns(connection))
            {
                return false;
            }

            Finish();
        }

        Wake();
        return true;
    }

    /// <summary>
    /// Selects. A place outside the text is no place, as Android has it: the keyboard counts on an older text then.
    /// </summary>
    public bool Select(int connection, int anchor, int caret)
    {
        lock (_gate)
        {
            if (!Owns(connection))
            {
                return false;
            }

            int length = _text.Length;
            var marks = _marks with { Anchor = anchor, Caret = caret };
            if (!_keys && anchor >= 0 && caret >= 0 && anchor <= length && caret <= length && marks != _marks)
            {
                Queue(new MirrorEdit { After = marks }, default);
            }
        }

        Wake();
        return true;
    }

    /// <summary>
    /// Erases text on either side of the selection and of what the keyboard works on, which stay. Half of a character that two
    /// code units make is never left behind.
    /// </summary>
    /// <param name="connection">The keyboard's number.</param>
    /// <param name="before">How much before it.</param>
    /// <param name="after">How much after it.</param>
    /// <param name="codePoints">Whether it counts code points, and not UTF-16 code units.</param>
    public bool Erase(int connection, int before, int after, bool codePoints)
    {
        lock (_gate)
        {
            if (!Owns(connection))
            {
                return false;
            }

            var (start, end) = _marks.HasMark ? (Math.Min(_marks.Start, _marks.MarkStart), Math.Max(_marks.End, _marks.MarkEnd)) : (_marks.Start, _marks.End);
            if (_keys)
            {
                for (int i = Math.Min(before, LongestCharacter); i > 0; i--)
                {
                    Queue(new MirrorEdit { Kind = MirrorEditKind.Press, Key = Key.Backspace, OnScreen = true }, default);
                }
            }
            else
            {
                int to = Forward(end, after, codePoints), from = Backward(start, before, codePoints);
                if (to > end)
                {
                    Queue(new MirrorEdit { Start = end, End = to, After = _marks }, default);
                }

                if (before > 0 && start == end && !_marks.HasMark && from == CharacterBefore(start))
                {
                    Queue(new MirrorEdit { Kind = MirrorEditKind.Press, Key = Key.Backspace, OnScreen = true, Start = from, End = start, After = new TextMarks(from, from) }, default);
                }
                else if (from < start)
                {
                    int gone = start - from;
                    Queue(new MirrorEdit { Start = from, End = start, After = Shifted(_marks, -gone) }, default);
                }
            }
        }

        Wake();
        return true;
    }

    /// <summary>The keyboard's return key, or what it shows in its place: search, send or the next field.</summary>
    public bool Return(int connection)
    {
        lock (_gate)
        {
            if (!Owns(connection))
            {
                return false;
            }

            Finish();
            Queue(new MirrorEdit { Kind = MirrorEditKind.Return, After = _marks }, default);
        }

        Wake();
        return true;
    }

    /// <summary>Does an edit command, whose outcome the keyboard hears of once the app has done it.</summary>
    public bool Do(int connection, TextClientCommand command)
    {
        lock (_gate)
        {
            if (!Owns(connection))
            {
                return false;
            }

            Finish();
            Queue(new MirrorEdit { Kind = MirrorEditKind.Command, Command = command, After = _marks }, default);
        }

        Wake();
        return true;
    }

    /// <summary>A key went down, on a hardware keyboard or as one on the screen sends it. Returns whether there is a text to type in.</summary>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">What is held with it.</param>
    /// <param name="repeat">Whether it is held down and has done this before.</param>
    /// <param name="text">What it types, or nothing.</param>
    public bool KeyDown(Key key, Modifiers modifiers, bool repeat, ReadOnlySpan<char> text)
    {
        lock (_gate)
        {
            if (!_live)
            {
                return false;
            }

            Finish();
            if (key == Key.Enter)
            {
                Enter(modifiers, repeat);
            }
            else
            {
                Press(key, modifiers, repeat, text);
            }
        }

        Wake();
        return true;
    }

    /// <summary>A key came up. Returns whether there is a text to type in.</summary>
    public bool KeyUp(Key key, Modifiers modifiers)
    {
        lock (_gate)
        {
            if (!_live)
            {
                return false;
            }

            Queue(new MirrorEdit { Kind = MirrorEditKind.Release, Key = key, Modifiers = modifiers, After = _marks }, default);
        }

        Wake();
        return true;
    }

    /// <summary>The text before the selection, at most <paramref name="count"/> characters of it, or null if the keyboard's calls count no more.</summary>
    public string? Before(int connection, int count)
    {
        lock (_gate)
        {
            return !Owns(connection) ? null : _text.Read(Whole(Math.Max(0, _marks.Start - Part(count)), forward: true), _marks.Start);
        }
    }

    /// <summary>The text after the selection, as <see cref="Before"/>.</summary>
    public string? After(int connection, int count)
    {
        lock (_gate)
        {
            return !Owns(connection) ? null : _text.Read(_marks.End, Whole(Math.Min(_text.Length, _marks.End + Part(count)), forward: false));
        }
    }

    /// <summary>The text selected, or null if none is.</summary>
    public string? Selected(int connection)
    {
        lock (_gate)
        {
            return !Owns(connection) || _marks.Start == _marks.End ? null : _text.Read(_marks.Start, Math.Min(_marks.End, _marks.Start + LongestPart));
        }
    }

    /// <summary>What the keyboard works on, and where it starts, or null if it works on nothing.</summary>
    public string? Marked(out int start)
    {
        lock (_gate)
        {
            start = _marks.MarkStart;
            return !_live || !_marks.HasMark ? null : _text.Read(start, Math.Min(_marks.MarkEnd, start + LongestPart));
        }
    }

    /// <summary>The selection with some of the text on either side of it.</summary>
    public TextExcerpt? Around(int before, int after)
    {
        lock (_gate)
        {
            if (!_live)
            {
                return null;
            }

            int start = _marks.Start, end = Math.Min(_marks.End, start + LongestPart);
            int from = Whole(Math.Max(0, start - Part(before)), forward: true), to = Whole(Math.Min(_text.Length, end + Part(after)), forward: false);
            return new TextExcerpt(_text.Read(from, to), from, start - from, end - from);
        }
    }

    static int Part(int count) => Math.Clamp(count, 0, LongestPart);

    /// <summary>An index that doesn't part the two halves of a character: the one after or before it otherwise.</summary>
    int Whole(int index, bool forward) => !IsHalf(index) ? index : forward ? index + 1 : index - 1;

    bool IsHalf(int index) => index > 0 && index < _text.Length && char.IsLowSurrogate(_text[index]) && char.IsHighSurrogate(_text[index - 1]);

    bool Owns(int connection) => connection != 0 && connection == _connection;

    void Wake(bool needed = true)
    {
        if (needed)
        {
            wake();
        }
    }

    void Ready()
    {
        if (_depth == 0)
        {
            _ready = _queue.Count;
        }
    }

    /// <summary>Makes an edit to the keyboard's copy, and notes it for the app.</summary>
    void Queue(in MirrorEdit edit, ReadOnlySpan<char> text)
    {
        _queue.Add(edit, text);
        if (!_keys)
        {
            _text.Replace(edit.Start, edit.End, text);
            _marks = edit.After;
        }

        _revision++;
        Ready();
    }

    void Put(int start, int end, ReadOnlySpan<char> text, int cursor, bool composes)
    {
        int after = start + text.Length, length = _text.Length - (end - start) + text.Length;
        int caret = (int)Math.Clamp(cursor > 0 ? (long)after + cursor - 1 : (long)start + cursor, 0, length);
        var marks = composes && text.Length > 0 ? new TextMarks(caret, caret, start, after) : new TextMarks(caret, caret);
        if (!_keys)
        {
            Queue(new MirrorEdit { Start = start, End = end, After = marks }, text);
            return;
        }

        _text.Replace(start, end, text);
        _marks = marks;
        _revision++;
        if (!composes)
        {
            Type();
        }
    }

    /// <summary>What was composed for something that shows no text of its own is typed there, and forgotten here.</summary>
    void Type()
    {
        if (_text.Length > 0)
        {
            Queue(new MirrorEdit { Kind = MirrorEditKind.Type }, _text.Read(0, _text.Length));
        }

        _text.Clear();
        _marks = new TextMarks(0, 0);
    }

    void Finish()
    {
        if (!_marks.HasMark)
        {
            return;
        }

        if (_keys)
        {
            Type();
            return;
        }

        Queue(new MirrorEdit { After = new TextMarks(_marks.Anchor, _marks.Caret) }, default);
    }

    void Enter(Modifiers modifiers, bool repeat)
    {
        var edit = new MirrorEdit { Kind = MirrorEditKind.Return, Modifiers = modifiers, IsRepeat = repeat, After = _marks };
        if (!_multiline || _keys || modifiers.Has(ModifierKeys.Primary))
        {
            Queue(edit, default);
            return;
        }

        int caret = _marks.Start + 1;
        Queue(edit with { Start = _marks.Start, End = _marks.End, After = new TextMarks(caret, caret) }, "\n");
    }

    void Press(Key key, Modifiers modifiers, bool repeat, ReadOnlySpan<char> text)
    {
        var edit = new MirrorEdit { Kind = MirrorEditKind.Press, Key = key, Modifiers = modifiers, IsRepeat = repeat, Types = !text.IsEmpty, After = _marks };
        int start = _marks.Start, end = _marks.End;
        if (text.IsEmpty)
        {
            bool erases = !_keys && key is Key.Backspace or Key.Delete && !modifiers.Has(ModifierKeys.Word) && !modifiers.Has(ModifierKeys.Line);
            (start, end) = !erases ? (start, start) : start != end ? (start, end)
                : key == Key.Backspace ? (CharacterBefore(start), start) : (start, CharacterAfter(end));
            Queue(start == end ? edit : edit with { Start = start, End = end, After = new TextMarks(start, start) }, default);
            return;
        }

        int caret = start + text.Length;
        Queue(edit with { Start = start, End = end, After = _keys ? _marks : new TextMarks(caret, caret) }, text);
    }

    static TextMarks Shifted(in TextMarks marks, int by) =>
        new(marks.Anchor + by, marks.Caret + by, marks.HasMark ? marks.MarkStart + by : -1, marks.HasMark ? marks.MarkEnd + by : -1);

    int CharacterBefore(int index)
    {
        int count = Math.Min(index, LongestCharacter);
        Span<char> near = stackalloc char[count];
        _text.CopyTo(index - count, near);
        return index - count + TextBoundaries.PreviousGrapheme(near, count);
    }

    int CharacterAfter(int index)
    {
        Span<char> near = stackalloc char[Math.Min(_text.Length - index, LongestCharacter)];
        _text.CopyTo(index, near);
        return index + TextBoundaries.NextGrapheme(near, 0);
    }

    int Backward(int from, int count, bool codePoints)
    {
        if (!codePoints)
        {
            return Whole(Math.Max(0, from - Math.Max(0, count)), forward: false);
        }

        for (; count > 0 && from > 0; count--)
        {
            from -= IsHalf(from - 1) ? 2 : 1;
        }

        return from;
    }

    int Forward(int from, int count, bool codePoints)
    {
        if (!codePoints)
        {
            return Whole((int)Math.Min(_text.Length, (long)from + Math.Max(0, count)), forward: true);
        }

        for (; count > 0 && from < _text.Length; count--)
        {
            from += IsHalf(from + 1) ? 2 : 1;
        }

        return from;
    }
}
