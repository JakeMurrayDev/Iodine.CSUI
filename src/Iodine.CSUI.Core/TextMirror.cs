namespace Iodine.CSUI;

/// <summary>
/// The text that has the focus, as an on-screen keyboard on another thread has it. Android asks for the text and edits it on
/// the process's main thread and wants an answer at once, while the text is the app's, on the app's own thread. So the keyboard
/// has a copy of its own, which its edits change at once, and they go on to the app in the order they were made. Neither thread
/// waits for the other: they share a lock that is held only to change the copy, and never while the app's code runs.
/// </summary>
/// <remarks>
/// <para>
/// The app's text is the one that counts. Once the app has done all the keyboard asked for, the two are compared, and what a
/// filter, a limit or the app itself made different is put in the copy, which the keyboard then hears of.
/// </para>
/// <para>
/// An edit can be made before the keyboard has heard that the app changed the text. What it adds is kept: at the caret if that
/// is where it was typed, or else where its place has gone. What it would replace or erase is left alone if the app has changed
/// it since.
/// </para>
/// </remarks>
/// <param name="wake">Has <see cref="Sync"/> called on the app's thread soon. It is called on the keyboard's.</param>
/// <param name="now">The time in milliseconds, or null for the system's.</param>
internal sealed partial class TextMirror(Action wake, Func<long>? now = null)
{
    /// <summary>
    /// How long edits a keyboard makes as one may wait for the last of them, in milliseconds. After that they are made as they
    /// come, as a keyboard may have gone away in the middle.
    /// </summary>
    public const int LongestBatchMs = 500;

    /// <summary>The most text handed to a keyboard at once, in characters. Android passes it between processes, in messages of limited size.</summary>
    public const int LongestPart = 100_000;

    /// <summary>How many times what the keyboard did meanwhile is done before the app's thread goes on to something else.</summary>
    const int Rounds = 8;

    /// <summary>How far back a character as a person sees it is looked for.</summary>
    const int LongestCharacter = 64;

    readonly Lock _gate = new();
    readonly Func<long> _now = now ?? (static () => Environment.TickCount64);
    readonly TextBuffer _text = new();
    readonly MirrorEdits _queue = new();
    TextMarks _marks;
    int _ready, _depth, _connection, _opened, _revision;
    long _since;
    bool _live, _keys, _multiline, _owed;

    readonly TextBuffer _known = new();
    readonly MirrorEdits _taken = new();
    TextMarks _knownMarks;
    int _at, _changes, _session;
    (int Version, int Anchor, int Caret, int Changes) _compared;
    bool _same, _busy, _left;
    ITextInputClient? _client;

    /// <summary>Whether there is a text to type in.</summary>
    public bool IsLive
    {
        get
        {
            lock (_gate)
            {
                return _live;
            }
        }
    }

    /// <summary>Whether edits wait for the rest of what the keyboard makes as one, or news of the app's for its end.</summary>
    public bool IsHeld
    {
        get
        {
            lock (_gate)
            {
                return _live && _depth > 0 && (_owed || _queue.Count > 0);
            }
        }
    }

    /// <summary>What is selected and in progress, as the keyboard has it, and a number that moves with each change of that or of the text.</summary>
    public TextMarks Read(out int revision)
    {
        lock (_gate)
        {
            revision = _revision;
            return _marks;
        }
    }

    /// <summary>Follows a text of the app's, from the start. What a keyboard does with the one before isn't done any more.</summary>
    public void Start(ITextInputClient client)
    {
        Leave();
        _client = client;
        bool keys = client.Kind == TextClientKind.Keys;
        if (!keys)
        {
            _known.Replace(0, 0, client.Text(0, client.Length));
        }

        var (anchor, caret) = keys ? (0, 0) : client.Selection;
        _knownMarks = new TextMarks(anchor, caret);
        Changed();
        lock (_gate)
        {
            Reset();
            if (!keys)
            {
                _text.Replace(0, 0, client.Text(0, client.Length));
            }

            _marks = _knownMarks;
            (_live, _keys, _multiline) = (true, keys, client.Multiline);
        }
    }

    /// <summary>Goes on with the same text, through another client of it, or as a field that takes other text now.</summary>
    public void Continue(ITextInputClient client)
    {
        _client = client;
        _left = false;
        bool multiline = client.Multiline;
        lock (_gate)
        {
            _multiline = multiline;
        }
    }

    /// <summary>Lets go of the text.</summary>
    public void Stop()
    {
        Leave();
        lock (_gate)
        {
            Reset();
            _live = false;
        }
    }

    void Leave()
    {
        _client = null;
        _known.Clear();
        _taken.Clear();
        (_at, _left) = (0, false);
        _session++;
    }

    void Reset()
    {
        _text.Clear();
        _queue.Clear();
        (_ready, _depth, _connection, _owed) = (0, 0, 0, false);
        _marks = new TextMarks(0, 0);
        _revision++;
    }

    /// <summary>
    /// Does what the keyboard did to the app's text, and puts in the keyboard's copy what the app made of it, or changed itself.
    /// For the app's thread.
    /// </summary>
    /// <returns>What the keyboard is to hear.</returns>
    public TextNews Sync()
    {
        if (_client is null || _busy)
        {
            return TextNews.None;
        }

        _busy = true;
        try
        {
            for (int round = 0; round < Rounds && _client is { } client; round++)
            {
                Drain();
                if (_keys)
                {
                    return TextNews.None;
                }

                bool same = IsSame();
                var change = same ? default : Difference();
                if (!Publish(client, same, change, out var news))
                {
                    continue;
                }

                client.Underline(_knownMarks.MarkStart, _knownMarks.MarkEnd);
                return news;
            }

            return TextNews.None;
        }
        finally { _busy = false; }
    }

    /// <summary>Puts what the app's text has different in both copies, unless the keyboard did something more, which is to be done first.</summary>
    bool Publish(ITextInputClient client, bool same, TextChange change, out TextNews news)
    {
        news = TextNews.None;
        lock (_gate)
        {
            if (_ready > 0)
            {
                return false;
            }

            if (same)
            {
                return true;
            }

            if (_queue.Count > 0 || _depth > 0 && _now() - _since < LongestBatchMs)
            {
                _owed = true;
                return true;
            }

            var by = client.Text(change.Start, change.NewEnd);
            var (anchor, caret) = client.Selection;
            var marks = new TextMarks(anchor, caret, _marks.MarkStart, _marks.MarkEnd);
            bool lost = marks.HasMark && Cuts(change, marks);
            marks = lost ? new TextMarks(anchor, caret)
                : marks.HasMark ? marks with { MarkStart = change.Map(marks.MarkStart), MarkEnd = change.Map(marks.MarkEnd) }
                : marks;
            _text.Replace(change.Start, change.OldEnd, by);
            _known.Replace(change.Start, change.OldEnd, by);
            news = lost || !change.IsNone && marks == _marks ? TextNews.Rewritten : TextNews.Moved;
            if (lost)
            {
                (_connection, _depth) = (0, 0);
            }

            _marks = _knownMarks = marks;
            _owed = false;
            _revision++;
        }

        Changed();
        return true;
    }

    static bool Cuts(TextChange change, in TextMarks marks) =>
        !change.IsNone && (change.Touches(marks.MarkStart, marks.MarkEnd) || change.Start == marks.MarkStart && change.OldEnd == change.Start);

    void Changed() => _changes++;

    /// <summary>Whether the app's text and selection are what the keyboard made of them.</summary>
    bool IsSame()
    {
        var client = _client!;
        var (anchor, caret) = client.Selection;
        var now = (client.Version, anchor, caret, _changes);
        if (now != _compared)
        {
            _same = (anchor, caret) == (_knownMarks.Anchor, _knownMarks.Caret) && HasKnownText();
            _compared = now;
        }

        return _same;
    }

    bool HasKnownText() => _client is { } client && _known.Holds(client.Text(0, client.Length));

    /// <summary>What the app made different from what the keyboard has.</summary>
    TextChange Difference()
    {
        var truth = _client!.Text(0, _client.Length);
        int start = _known.SharedStart(truth), end = _known.SharedEnd(truth, Math.Min(truth.Length, _known.Length) - start);
        if (start > 0 && char.IsHighSurrogate(truth[start - 1]) && (start < truth.Length || start < _known.Length))
        {
            start--;
        }

        if (end > 0 && char.IsLowSurrogate(truth[^end]))
        {
            end--;
        }

        return new TextChange(start, _known.Length - end, truth.Length - end);
    }

    void Drain()
    {
        lock (_gate)
        {
            if (_depth > 0 && _now() - _since >= LongestBatchMs)
            {
                _ready = _queue.Count;
            }

            if (_ready > 0)
            {
                _queue.MoveTo(_taken, _ready);
                _ready = 0;
            }
        }

        try
        {
            while (_at < _taken.Count && _client is { } client)
            {
                Do(client, _taken[_at++]);
            }
        }
        finally
        {
            if (_client != null && _at < _taken.Count)
            {
                wake();
            }
            else
            {
                _taken.Clear();
                _at = 0;
            }
        }
    }

    void Do(ITextInputClient client, MirrorEdit edit)
    {
        int session = _session;
        var text = _taken.TextOf(edit);
        try
        {
            switch (edit.Kind)
            {
                case MirrorEditKind.Press when !edit.OnScreen || client.HasFocus:
                    client.KeyDown(edit.Key, edit.Modifiers, edit.IsRepeat);
                    if (edit.Types && session == _session)
                    {
                        client.Type(text);
                    }

                    break;
                case MirrorEditKind.Release:
                    client.KeyUp(edit.Key, edit.Modifiers);
                    break;
                case MirrorEditKind.Edit or MirrorEditKind.Press when !_left:
                    Change(client, edit, text);
                    break;
                case MirrorEditKind.Type when !_left:
                    client.Insert(text);
                    break;
                case MirrorEditKind.Return when !_left:
                    client.Return(edit.Modifiers, edit.IsRepeat);
                    break;
                case MirrorEditKind.Command when !_left:
                    client.Do(edit.Command);
                    break;
            }
        }
        finally
        {
            if (session == _session)
            {
                _left |= edit.Kind != MirrorEditKind.Edit && !client.HasFocus;
                if (!_keys)
                {
                    _known.Replace(edit.Start, edit.End, _taken.TextOf(edit));
                    _knownMarks = edit.After;
                    Changed();
                }
            }
        }
    }

    /// <summary>
    /// Makes an edit of the keyboard's to the app's text, where that has gone since, and selects what it asks for. If the caret
    /// was moved meanwhile, by a tap, it stays where it was put.
    /// </summary>
    void Change(ITextInputClient client, in MirrorEdit edit, ReadOnlySpan<char> text)
    {
        var app = IsSame() ? default : Difference();
        var own = client.Selection;
        bool strayed = own != (app.Map(_knownMarks.Anchor), app.Map(_knownMarks.Caret));
        bool edits = edit.Start != edit.End || !text.IsEmpty, selects = (_knownMarks.Anchor, _knownMarks.Caret) != (edit.After.Anchor, edit.After.Caret);
        if (!edits)
        {
            if (selects)
            {
                Select(client, app.Map(edit.After.Anchor), app.Map(edit.After.Caret));
            }

            return;
        }

        var (start, end) = Trim(edit.Start, edit.End, ref text);
        if (start == end && text.IsEmpty)
        {
            if (selects && !strayed)
            {
                Select(client, app.Map(edit.After.Anchor), app.Map(edit.After.Caret));
            }

            return;
        }

        bool typed = !_knownMarks.HasMark && !text.IsEmpty && (start, end) == (_knownMarks.Start, _knownMarks.End);
        if (!typed && app.Touches(start, end))
        {
            return;
        }

        var (from, to) = typed ? (Math.Min(own.Anchor, own.Caret), Math.Max(own.Anchor, own.Caret)) : (app.Map(start), Math.Max(app.Map(start), app.Map(end)));
        int length = client.Length;
        bool atCaret = (from, to) == (Math.Min(own.Anchor, own.Caret), Math.Max(own.Anchor, own.Caret));
        if (text.IsEmpty)
        {
            client.Erase(from, to);
        }
        else if (atCaret)
        {
            client.Insert(text);
        }
        else
        {
            client.Replace(from, to, text);
        }

        if (client.Length != length - (to - from) + text.Length)
        {
            return;
        }

        if (strayed || !app.IsNone)
        {
            if (!atCaret)
            {
                var moved = new TextChange(from, to, from + text.Length);
                Select(client, moved.Map(own.Anchor), moved.Map(own.Caret));
            }

            return;
        }

        Select(client, edit.After.Anchor, edit.After.Caret);
    }

    static void Select(ITextInputClient client, int anchor, int caret)
    {
        if (client.Selection != (anchor, caret))
        {
            client.Select(anchor, new TextSpot(caret));
        }
    }

    /// <summary>
    /// Leaves of an edit only what differs from the text there: a word that grows by a letter is that letter typed, to the
    /// field's filter, its undo and what listens to it.
    /// </summary>
    (int Start, int End) Trim(int start, int end, ref ReadOnlySpan<char> text)
    {
        int same = 0, most = Math.Min(end - start, text.Length), after = 0;
        while (same < most && _known[start + same] == text[same])
        {
            same++;
        }

        same -= same > 0 && char.IsHighSurrogate(text[same - 1]) ? 1 : 0;
        while (after < most - same && _known[end - after - 1] == text[^(after + 1)])
        {
            after++;
        }

        after -= after > 0 && char.IsLowSurrogate(text[^after]) ? 1 : 0;
        text = text[same..^after];
        return (start + same, end - after);
    }
}
