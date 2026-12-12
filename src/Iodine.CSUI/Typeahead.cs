
namespace Iodine.CSUI;

/// <summary>Represents typing to jump to an item, as in a native list or menu.</summary>
/// <remarks>
/// The letters typed within <see cref="ResetAfter"/> of each other build a prefix, and the next item whose label starts
/// with it (case ignored, from after the current item, wrapping) is matched. Typing one letter over and over cycles
/// through the items starting with it, unless some label begins with a doubled letter, in which case the letters add up
/// ("aa"). A space continues a prefix ("new yo") but doesn't start one, so a list can still give Space its own meaning.
/// Feed it the text and keys of the part it serves; it tells <see cref="Matched"/> the index it found. It has no nodes
/// of its own.
/// </remarks>
public sealed class Typeahead
{
    readonly Func<int> _count;
    readonly Func<int, string?> _label;
    readonly Action _expire;
    readonly char[] _buffer = new char[64];
    int _length, _previous = -1, _match = -1;
    TimerHandle _timer;

    /// <summary>Initializes a new instance of the <see cref="Typeahead"/> class.</summary>
    /// <param name="count">Gives the number of items to search.</param>
    /// <param name="label">Gives item <c>i</c>'s label, or <see langword="null"/> for one that can't be
    /// matched.</param>
    public Typeahead(Func<int> count, Func<int, string?> label)
    {
        _count = count;
        _label = label;
        _expire = Expire;
    }

    /// <summary>Gets or initializes how long after the last letter a new prefix starts.</summary>
    /// <value>The time; 750 milliseconds by default. Menus use 500.</value>
    public TimeSpan ResetAfter { get; init; } = TimeSpan.FromMilliseconds(750);

    /// <summary>Gets or initializes whether item <c>i</c> can be matched now.</summary>
    /// <value>A test of an item's index, or <see langword="null"/> when all can. Disabled and hidden items usually
    /// can't.</value>
    public Func<int, bool>? Available { get; init; }

    /// <summary>Gets or initializes the index a new prefix searches after: the selected or highlighted item.</summary>
    /// <value>A function that returns the index, or -1 for none; or <see langword="null"/> to search from the
    /// start.</value>
    public Func<int>? Current { get; init; }

    /// <summary>Gets or initializes the handler called with the index of the item a prefix matched.</summary>
    /// <value>The handler, or <see langword="null"/>.</value>
    public Action<int>? Matched { get; init; }

    /// <summary>Gets or initializes the handler told whether a prefix is being typed.</summary>
    /// <value>The handler, called with <see langword="true"/> as typing goes on and <see langword="false"/> when the
    /// prefix is let go, so that a list knows whether Space is typing; or <see langword="null"/>.</value>
    public Action<bool>? Typing { get; init; }

    /// <summary>Gets a value indicating whether a prefix is being typed.</summary>
    /// <value><see langword="true"/> while a prefix is being typed; otherwise, <see langword="false"/>.</value>
    public bool IsTyping => _length > 0;

    /// <summary>Feeds the typeahead a key.</summary>
    /// <param name="key">The key pressed.</param>
    /// <returns><see langword="true"/> if the key was taken: Space while a prefix is being typed continues it, so the
    /// part doesn't also act on Space; otherwise, <see langword="false"/>.</returns>
    public bool Key(in KeyDownEvent key)
    {
        if (key.Key != Iodine.CSUI.Key.Space || _length == 0 || (key.Modifiers & ~Modifiers.Shift) != 0)
        {
            return false;
        }

        Typing?.Invoke(true);
        Add(' ');
        return true;
    }

    /// <summary>Feeds the typeahead typed text.</summary>
    /// <param name="text">The text typed.</param>
    /// <returns><see langword="true"/> when the character went into the prefix, so the part takes it;
    /// <see langword="false"/> otherwise, a space that would start a prefix included, which is left to the
    /// part.</returns>
    public bool Text(in TextInputEvent text)
    {
        if (text.Text.Utf16SequenceLength != 1)
        {
            return false;
        }

        char c = (char)text.Text.Value;
        if (char.IsControl(c))
        {
            return false;
        }

        if (c == ' ')
        {
            if (_length > 0)
            {
                return true;
            }

            Add(' ');
            return false;
        }
        Typing?.Invoke(true);
        Add(c);
        return true;
    }

    /// <summary>Lets go of the prefix, as when focus left the part or it closed.</summary>
    public void Clear()
    {
        _timer.Cancel();
        _previous = _match;
        if (_length == 0)
        {
            return;
        }

        _length = 0;
        Typing?.Invoke(false);
    }

    /// <summary>
    /// Lets go of the prefix and forgets the last match too, as when a list opens again or its selection changes.
    /// </summary>
    public void Reset()
    {
        Clear();
        _match = -1;
    }

    void Add(char c)
    {
        int count = _count();
        bool fresh = _length == 0;
        if (fresh)
        {
            _previous = Current?.Invoke() ?? -1;
        }
        if (_length == 1 && char.ToLowerInvariant(_buffer[0]) == char.ToLowerInvariant(c) && Cycles(count))
        {
            _length = 0;
            _previous = _match;
        }
        if (_length < _buffer.Length)
        {
            _buffer[_length++] = c;
        }

        _timer.Cancel();
        _timer = Dispatcher.Current.After(ResetAfter, _expire);
        int found = Find(count, _buffer.AsSpan(0, _length), _previous + 1);
        if (found >= 0)
        {
            _match = found;
            Matched?.Invoke(found);
        }
        else if (c != ' ')
        {
            _length = 0;
            Typing?.Invoke(false);
        }
    }

    bool Cycles(int count)
    {
        for (int i = 0; i < count; i++)
        {
            if (_label(i) is { Length: >= 2 } text && Can(i) && char.ToLowerInvariant(text[0]) == char.ToLowerInvariant(text[1]))
            {
                return false;
            }
        }

        return true;
    }

    int Find(int count, ReadOnlySpan<char> prefix, int start)
    {
        if (count == 0)
        {
            return -1;
        }

        start = ((start % count) + count) % count;
        for (int offset = 0; offset < count; offset++)
        {
            int i = (start + offset) % count;
            if (_label(i) is { } text && text.AsSpan().StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && Can(i))
            {
                return i;
            }
        }
        return -1;
    }

    bool Can(int i) => Available is not { } available || available(i);

    void Expire()
    {
        _previous = _match;
        if (_length == 0)
        {
            return;
        }

        _length = 0;
        Typing?.Invoke(false);
    }
}
