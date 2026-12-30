namespace Iodine.CSUI;

/// <summary>
/// The text of a password field, kept apart from what the field shows. Shown masked, the field's line holds one mask
/// character per grapheme of it, so carets, selections and hit tests count graphemes; shown revealed, the line holds the
/// text itself. Its characters are cleared from memory whenever they are replaced or let go.
/// </summary>
internal sealed class SecretText(char mask)
{
    char[] _chars = new char[16];
    int _length;

    public readonly char Mask = mask;

    public bool Revealed;

    /// <summary>Moves with each change of the text.</summary>
    public int Version;

    public ReadOnlySpan<char> Text => _chars.AsSpan(0, _length);

    /// <summary>Where in the text the line's index <paramref name="index"/> falls.</summary>
    public int Offset(int index)
    {
        if (Revealed)
        {
            return Math.Clamp(index, 0, _length);
        }

        var text = Text;
        int at = 0;
        for (int n = 0; n < index && at < text.Length; n++)
        {
            at = TextBoundaries.NextGrapheme(text, at);
        }

        return at;
    }

    /// <summary>The line's index of offset <paramref name="offset"/> of the text.</summary>
    public int Index(int offset)
    {
        if (Revealed)
        {
            return offset;
        }

        var text = Text;
        int n = 0;
        for (int at = 0; at < offset && at < text.Length; at = TextBoundaries.NextGrapheme(text, at))
        {
            n++;
        }

        return n;
    }

    /// <summary>How many characters the line holds for the text.</summary>
    public int LineLength => Revealed ? _length : Graphemes(Text);

    public void Set(ReadOnlySpan<char> value) => Replace(0, _length, value);

    public void Replace(int start, int end, ReadOnlySpan<char> insert)
    {
        Version++;
        int length = _length - (end - start) + insert.Length;
        if (length > _chars.Length)
        {
            var grown = new char[Math.Max(length, _chars.Length * 2)];
            _chars.AsSpan(0, start).CopyTo(grown);
            _chars.AsSpan(end, _length - end).CopyTo(grown.AsSpan(start + insert.Length));
            Array.Clear(_chars);
            _chars = grown;
        }
        else
        {
            _chars.AsSpan(end, _length - end).CopyTo(_chars.AsSpan(start + insert.Length));
        }

        insert.CopyTo(_chars.AsSpan(start));
        if (length < _length)
        {
            _chars.AsSpan(length, _length - length).Clear();
        }

        _length = length;
    }

    public void Clear()
    {
        Version++;
        Array.Clear(_chars);
        _length = 0;
    }

    internal static int Graphemes(ReadOnlySpan<char> text)
    {
        int n = 0;
        for (int at = 0; at < text.Length; at = TextBoundaries.NextGrapheme(text, at))
        {
            n++;
        }

        return n;
    }
}
