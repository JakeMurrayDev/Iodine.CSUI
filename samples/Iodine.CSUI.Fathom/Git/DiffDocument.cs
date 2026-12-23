using System.Buffers.Text;
using System.Text;

namespace Iodine.CSUI.Fathom;

/// <summary>What a line of a diff is.</summary>
enum DiffLineKind : byte
{
    /// <summary>What git says of the file as a whole: that it is binary, new, or moved.</summary>
    Note,

    /// <summary>The start of a hunk.</summary>
    Hunk,

    Context,
    Added,
    Removed,

    /// <summary>That the line before it has no line break after it.</summary>
    NoNewline,
}

/// <summary>A line of a diff: where its bytes are, its number on each side, and how the lexer stood at its start.</summary>
readonly record struct DiffLine(int At, int Length, int Old, int New, DiffLineKind Kind, LexState State);

/// <summary>
/// One file's diff, read as git writes it: a background thread adds lines while the UI thread reads those it has been told
/// of. The bytes are kept as they came, since a patch made from some of the lines must hold them exactly.
/// </summary>
sealed class DiffDocument(string path)
{
    const int BlockBits = 16;

    /// <summary>The most bytes of a line that are shown and colored; a patch holds all of it.</summary>
    public const int MostShown = 2000;

    readonly Chunks<byte[]> _blocks = new(6);
    readonly Chunks<DiffLine> _lines = new();
    readonly List<int> _hunks = [];
    readonly char[] _chars = new char[MostShown];
    byte[] _line = [];
    long _end, _lineStart;
    int _oldLeft, _newLeft, _old, _new, _headerEnd;
    LexState _oldState, _newState;
    bool _combined;

    /// <summary>The file, by its path in the repository.</summary>
    public string Path { get; } = path;

    public Language Language { get; } = Language.Of(path);

    /// <summary>How many lines have been read so far. Only the thread that reads the diff asks.</summary>
    public int Read => _lines.Count;

    public int Added { get; private set; }

    public int Removed { get; private set; }

    /// <summary>The most columns a line can take as it is shown: a little over for text that isn't ASCII.</summary>
    public int Widest { get; private set; }

    /// <summary>The lines that start a hunk.</summary>
    public IReadOnlyList<int> Hunks => _hunks;

    public DiffLine this[int line] => _lines[line];

    /// <summary>Takes the next bytes git wrote, which may end anywhere.</summary>
    public void Parse(ReadOnlySpan<byte> bytes)
    {
        if (_end + bytes.Length > int.MaxValue)
        {
            throw new GitException("The diff is too long to show");
        }

        while (bytes.Length > 0)
        {
            int newline = bytes.IndexOf((byte)'\n');
            var part = newline < 0 ? bytes : bytes[..(newline + 1)];
            Append(part);
            bytes = bytes[part.Length..];
            if (newline >= 0)
            {
                Line((int)_lineStart, (int)(_end - _lineStart) - 1);
                _lineStart = _end;
            }
        }
    }

    /// <summary>Whether two diffs that have been read in full say the same.</summary>
    public bool SameAs(DiffDocument other)
    {
        if (_end != other._end || _lines.Count != other._lines.Count)
        {
            return false;
        }

        for (int i = 0; i < _blocks.Count; i++)
        {
            if (!_blocks[i].AsSpan().SequenceEqual(other._blocks[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Ends the diff. A last line without a line break counts too.</summary>
    public void Finish()
    {
        if (_end > _lineStart)
        {
            Line((int)_lineStart, (int)(_end - _lineStart));
            _lineStart = _end;
        }
    }

    void Append(ReadOnlySpan<byte> bytes)
    {
        while (bytes.Length > 0)
        {
            int used = (int)(_end & ((1 << BlockBits) - 1));
            if (used == 0)
            {
                _blocks.Add(new byte[1 << BlockBits]);
            }

            int n = Math.Min(bytes.Length, (1 << BlockBits) - used);
            bytes[..n].CopyTo(_blocks[(int)(_end >> BlockBits)].AsSpan(used));
            _end += n;
            bytes = bytes[n..];
        }
    }

    /// <summary>Copies bytes of the diff out of the blocks they lie in.</summary>
    void Copy(int at, Span<byte> into)
    {
        while (into.Length > 0)
        {
            int used = at & ((1 << BlockBits) - 1);
            int n = Math.Min(into.Length, (1 << BlockBits) - used);
            _blocks[at >> BlockBits].AsSpan(used, n).CopyTo(into);
            at += n;
            into = into[n..];
        }
    }

    void Line(int at, int length)
    {
        int shown = Math.Min(length, MostShown + 1);
        if (_line.Length < shown)
        {
            _line = new byte[Math.Max(shown, 256)];
        }

        var line = _line.AsSpan(0, shown);
        Copy(at, line);
        Widest = Math.Max(Widest, line.Length + (line.Count((byte)'\t') * 3));
        if (_oldLeft > 0 || _newLeft > 0)
        {
            switch (line.Length > 0 ? line[0] : (byte)' ')
            {
                case (byte)'+':
                    Add(new DiffLine(at + 1, length - 1, 0, _new++, DiffLineKind.Added, _newState));
                    _newState = Lex(line[1..], _newState);
                    _newLeft--;
                    Added++;
                    return;
                case (byte)'-':
                    Add(new DiffLine(at + 1, length - 1, _old++, 0, DiffLineKind.Removed, _oldState));
                    _oldState = Lex(line[1..], _oldState);
                    _oldLeft--;
                    Removed++;
                    return;
                case (byte)'\\':
                    Add(new DiffLine(at, length, 0, 0, DiffLineKind.NoNewline, default));
                    return;
                default:
                    Add(new DiffLine(at + 1, Math.Max(0, length - 1), _old++, _new++, DiffLineKind.Context, _newState));
                    _oldState = _newState = Lex(line.Length > 0 ? line[1..] : line, _newState);
                    _oldLeft--;
                    _newLeft--;
                    return;
            }
        }

        if (line.StartsWith("@@ -"u8))
        {
            if (_hunks.Count == 0)
            {
                _headerEnd = at;
            }

            _hunks.Add(_lines.Count);
            Range(line[4..], out _old, out _oldLeft);
            Range(line[(line.IndexOf((byte)'+') + 1)..], out _new, out _newLeft);
            _oldState = _newState = default;
            Add(new DiffLine(at, length, _old, _new, DiffLineKind.Hunk, default));
        }
        else if (line.StartsWith("\\"u8))
        {
            Add(new DiffLine(at, length, 0, 0, DiffLineKind.NoNewline, default));
        }
        else if (IsNote(line))
        {
            Add(new DiffLine(at, length, 0, 0, DiffLineKind.Note, default));
        }
        else if (_combined |= line.StartsWith("@@@"u8))
        {
            // a conflict's diff compares with both sides at once: it is shown as it is, and can't be staged in parts
            Add(new DiffLine(at, length, 0, 0, DiffLineKind.Context, default));
        }
    }

    static bool IsNote(ReadOnlySpan<byte> line) =>
        line.StartsWith("new file"u8) || line.StartsWith("deleted file"u8) || line.StartsWith("old mode"u8) || line.StartsWith("new mode"u8)
        || line.StartsWith("rename "u8) || line.StartsWith("copy "u8) || line.StartsWith("Binary files"u8) || line.StartsWith("diff --cc"u8);

    static void Range(ReadOnlySpan<byte> text, out int start, out int count)
    {
        Utf8Parser.TryParse(text, out start, out int used);
        count = 1;
        if (used < text.Length && text[used] == ',')
        {
            Utf8Parser.TryParse(text[(used + 1)..], out count, out _);
        }
    }

    void Add(DiffLine line) => _lines.Add(line);

    LexState Lex(ReadOnlySpan<byte> bytes, LexState state)
    {
        if (!Language.Spans)
        {
            return default;
        }

        int n = Encoding.UTF8.GetChars(bytes.Length > MostShown ? bytes[..MostShown] : bytes, _chars);
        return Language.Skip(_chars.AsSpan(0, n), state);
    }

    /// <summary>Decodes a line for showing: no line break, no more than <see cref="MostShown"/> bytes of it.</summary>
    /// <param name="line">The line.</param>
    /// <param name="into">Room for at least <see cref="MostShown"/> characters.</param>
    /// <returns>How many characters it has.</returns>
    public int Decode(int line, Span<char> into)
    {
        var l = _lines[line];
        Span<byte> bytes = stackalloc byte[Math.Min(l.Length, MostShown)];
        Copy(l.At, bytes);
        if (bytes.Length > 0 && bytes[^1] == '\r')
        {
            bytes = bytes[..^1];
        }

        return Encoding.UTF8.GetChars(bytes, into);
    }

    /// <summary>A line's text, all of it, as the file has it.</summary>
    public string TextOf(int line)
    {
        var l = _lines[line];
        byte[] bytes = new byte[l.Length];
        Copy(l.At, bytes);
        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>The hunk a line is in: its first line and the one after its last.</summary>
    /// <param name="line">The line.</param>
    /// <param name="count">How many lines the diff has.</param>
    public (int First, int End) HunkOf(int line, int count)
    {
        // from the lines, as a background thread may be adding to the list of hunks
        int first = line, end = line + 1;
        while (first > 0 && _lines[first].Kind != DiffLineKind.Hunk)
        {
            first--;
        }

        while (end < count && _lines[end].Kind != DiffLineKind.Hunk)
        {
            end++;
        }

        return (first, end);
    }

    /// <summary>
    /// Makes a patch of some of the changed lines. Of the lines left out, those the patch would add are dropped, and those it
    /// would remove stay as they are, so they are written as unchanged. Taken in reverse, the two swap places.
    /// </summary>
    /// <param name="chosen">Whether a changed line is in the patch.</param>
    /// <param name="reverse">Whether the patch will be applied in reverse, as it is to unstage.</param>
    /// <returns>The patch, or <see langword="null"/> when no changed line was chosen.</returns>
    public byte[]? MakePatch(Func<int, bool> chosen, bool reverse)
    {
        var patch = new MemoryStream();
        byte[] header = new byte[_headerEnd];
        Copy(0, header);
        patch.Write(header);
        bool any = false;
        int shift = 0;
        for (int h = 0; h < _hunks.Count; h++)
        {
            int first = _hunks[h], end = h + 1 < _hunks.Count ? _hunks[h + 1] : _lines.Count;
            var body = new MemoryStream();
            int old = 0, now = 0;
            bool changes = false, kept = false;
            for (int i = first + 1; i < end; i++)
            {
                var line = _lines[i];
                char mark;
                switch (line.Kind)
                {
                    case DiffLineKind.NoNewline:
                        // it speaks of the line before it, and goes where that one went
                        if (kept)
                        {
                            Write(body, line, '\0');
                        }

                        continue;
                    case DiffLineKind.Added or DiffLineKind.Removed when chosen(i):
                        mark = line.Kind == DiffLineKind.Added ? '+' : '-';
                        changes = true;
                        break;
                    case DiffLineKind.Added when !reverse:
                    case DiffLineKind.Removed when reverse:
                        kept = false;
                        continue;
                    default:
                        mark = ' ';
                        break;
                }

                kept = true;
                old += mark != '+' ? 1 : 0;
                now += mark != '-' ? 1 : 0;
                Write(body, line, mark);
            }

            if (!changes)
            {
                continue;
            }

            any = true;
            // the side the patch is applied to keeps its place, and the other is off by what the hunks before it added
            int start = reverse ? _lines[first].New : _lines[first].Old;
            int other = start + (reverse ? -shift : shift);
            patch.Write(Encoding.ASCII.GetBytes(reverse ? $"@@ -{other},{old} +{start},{now} @@\n" : $"@@ -{start},{old} +{other},{now} @@\n"));
            body.WriteTo(patch);
            shift += now - old;
        }

        return any ? patch.ToArray() : null;
    }

    void Write(MemoryStream to, DiffLine line, char mark)
    {
        if (mark != '\0')
        {
            to.WriteByte((byte)mark);
        }

        byte[] bytes = new byte[line.Length];
        Copy(line.At, bytes);
        to.Write(bytes);
        to.WriteByte((byte)'\n');
    }
}
