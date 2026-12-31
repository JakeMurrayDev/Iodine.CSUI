namespace Iodine.CSUI;

/// <summary>
/// A copy of a text that is edited in one place at a time: its characters lie at both ends of an array, with the room between
/// them where the last edit was. Typing then costs the characters typed, however long the text is. What it no longer holds is
/// cleared, as the text may be a password.
/// </summary>
internal sealed class TextBuffer
{
    const int Smallest = 256, Step = 256;

    char[] _chars = new char[Smallest];
    int _gap, _gapEnd = Smallest;

    /// <summary>How many characters it has, in UTF-16 code units.</summary>
    public int Length => _chars.Length - (_gapEnd - _gap);

    /// <summary>The character at an index.</summary>
    public char this[int index] => index < _gap ? _chars[index] : _chars[index + (_gapEnd - _gap)];

    ReadOnlySpan<char> Front => _chars.AsSpan(0, _gap);

    ReadOnlySpan<char> Back => _chars.AsSpan(_gapEnd);

    /// <summary>Puts text in place of what is between two indexes.</summary>
    public void Replace(int start, int end, ReadOnlySpan<char> by)
    {
        Move(start);
        int gone = end - start;
        _chars.AsSpan(_gapEnd, gone).Clear();
        _gapEnd += gone;
        if (by.Length > _gapEnd - _gap)
        {
            Grow(by.Length);
        }

        by.CopyTo(_chars.AsSpan(_gap));
        _gap += by.Length;
    }

    /// <summary>Copies the characters from <paramref name="start"/> on, as many as <paramref name="into"/> holds.</summary>
    public void CopyTo(int start, Span<char> into)
    {
        int front = Math.Clamp(_gap - start, 0, into.Length);
        Front.Slice(Math.Min(start, _gap), front).CopyTo(into);
        Back.Slice(Math.Max(start - _gap, 0), into.Length - front).CopyTo(into[front..]);
    }

    /// <summary>The characters between two indexes, as a string.</summary>
    public string Read(int start, int end) =>
        string.Create(end - start, (Buffer: this, Start: start), static (into, from) => from.Buffer.CopyTo(from.Start, into));

    /// <summary>How many characters it has in common with another text from the start on.</summary>
    public int SharedStart(ReadOnlySpan<char> other)
    {
        int shared = Front.CommonPrefixLength(other);
        return shared < _gap ? shared : shared + Back.CommonPrefixLength(other[shared..]);
    }

    /// <summary>How many characters it has in common with another text from the end back, at most <paramref name="most"/>.</summary>
    public int SharedEnd(ReadOnlySpan<char> other, int most)
    {
        var back = Back;
        int shared = SharedEnd(back, other, Math.Min(most, back.Length));
        return shared < back.Length || shared == most ? shared : shared + SharedEnd(Front, other[..^shared], most - shared);
    }

    static int SharedEnd(ReadOnlySpan<char> a, ReadOnlySpan<char> b, int most)
    {
        most = Math.Min(most, Math.Min(a.Length, b.Length));
        int shared = 0;
        while (most - shared >= Step && a[^(shared + Step)..^shared].SequenceEqual(b[^(shared + Step)..^shared]))
        {
            shared += Step;
        }

        while (shared < most && a[^(shared + 1)] == b[^(shared + 1)])
        {
            shared++;
        }

        return shared;
    }

    /// <summary>Whether it holds the same characters as another text.</summary>
    public bool Holds(ReadOnlySpan<char> other) =>
        other.Length == Length && Front.SequenceEqual(other[.._gap]) && Back.SequenceEqual(other[_gap..]);

    /// <summary>Lets go of all it holds, and of the memory of a long text.</summary>
    public void Clear()
    {
        Array.Clear(_chars);
        if (_chars.Length > 16 * Smallest)
        {
            _chars = new char[Smallest];
        }

        (_gap, _gapEnd) = (0, _chars.Length);
    }

    void Move(int to)
    {
        if (to < _gap)
        {
            int count = _gap - to;
            _chars.AsSpan(to, count).CopyTo(_chars.AsSpan(_gapEnd - count));
            _chars.AsSpan(to, Math.Min(_gap, _gapEnd - count) - to).Clear();
            (_gap, _gapEnd) = (to, _gapEnd - count);
        }
        else if (to > _gap)
        {
            int count = to - _gap, from = Math.Max(to, _gapEnd);
            _chars.AsSpan(_gapEnd, count).CopyTo(_chars.AsSpan(_gap));
            _chars.AsSpan(from, _gapEnd + count - from).Clear();
            (_gap, _gapEnd) = (to, _gapEnd + count);
        }
    }

    void Grow(int room)
    {
        int back = _chars.Length - _gapEnd;
        var grown = new char[Math.Max(_gap + room + back + Smallest, _chars.Length * 2)];
        Front.CopyTo(grown);
        Back.CopyTo(grown.AsSpan(grown.Length - back));
        Array.Clear(_chars);
        (_chars, _gapEnd) = (grown, grown.Length - back);
    }
}
