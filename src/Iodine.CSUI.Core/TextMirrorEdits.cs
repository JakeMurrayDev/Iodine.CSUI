using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// What is selected in a text, and what of it an input method works on: indexes of UTF-16 code units, where -1 twice says that
/// an input method works on nothing.
/// </summary>
/// <param name="Anchor">The end of the selection that stays put.</param>
/// <param name="Caret">The end of the selection that moves.</param>
/// <param name="MarkStart">Where what an input method works on starts.</param>
/// <param name="MarkEnd">Where it ends.</param>
internal readonly record struct TextMarks(int Anchor, int Caret, int MarkStart = -1, int MarkEnd = -1)
{
    public int Start => Math.Min(Anchor, Caret);

    public int End => Math.Max(Anchor, Caret);

    public bool HasMark => MarkStart >= 0;
}

/// <summary>A part of a text, with where it starts there and what is selected of it, counted from its own start.</summary>
internal readonly record struct TextExcerpt(string Text, int Offset, int SelectionStart, int SelectionEnd);

/// <summary>Specifies what a keyboard has yet to hear of a text the app changed.</summary>
internal enum TextNews : byte
{
    /// <summary>Specifies nothing: the text is what the keyboard made of it.</summary>
    None,

    /// <summary>Specifies that the selection isn't where the keyboard left it.</summary>
    Moved,

    /// <summary>
    /// Specifies that the text isn't what the keyboard takes it for, in a way that where the caret is doesn't tell: it is to
    /// begin anew. What it does until then isn't done.
    /// </summary>
    Rewritten,
}

/// <summary>What changed between two texts: what was from <paramref name="Start"/> to <paramref name="OldEnd"/> is now from there to <paramref name="NewEnd"/>.</summary>
internal readonly record struct TextChange(int Start, int OldEnd, int NewEnd)
{
    public bool IsNone => OldEnd == Start && NewEnd == Start;

    /// <summary>Where a place in the old text is in the new one. One in the middle of what changed is after it.</summary>
    public int Map(int index) => index <= Start ? index : index >= OldEnd ? index + NewEnd - OldEnd : NewEnd;

    /// <summary>Whether it changed anything between two places in the old text.</summary>
    public bool Touches(int start, int end) => start < end && Start < end && OldEnd > start;
}

/// <summary>Specifies what a keyboard did.</summary>
internal enum MirrorEditKind : byte
{
    /// <summary>Specifies that it put text in place of other text, selected, or marked what it works on.</summary>
    Edit,

    /// <summary>Specifies text for something that shows none of its own.</summary>
    Type,

    /// <summary>Specifies a key that went down.</summary>
    Press,

    /// <summary>Specifies a key that came up.</summary>
    Release,

    /// <summary>Specifies the return key.</summary>
    Return,

    /// <summary>Specifies an edit command.</summary>
    Command,
}

/// <summary>One thing a keyboard did, and what it takes the text for since: the characters from Start to End replaced, and the marks after.</summary>
internal struct MirrorEdit
{
    public MirrorEditKind Kind;
    public int Start, End;
    public int TextAt, TextLength;
    public TextMarks After;
    public Key Key;
    public Modifiers Modifiers;
    public bool IsRepeat;
    public bool Types;

    /// <summary>Whether it is a key only by way of putting it: the keyboard asked for text to be erased.</summary>
    public bool OnScreen;
    public TextClientCommand Command;
}

/// <summary>What a keyboard did, in order, with the characters of all of it in one array that is used again.</summary>
internal sealed class MirrorEdits
{
    readonly List<MirrorEdit> _edits = [];
    char[] _chars = new char[64];
    int _length;

    public int Count => _edits.Count;

    public ref readonly MirrorEdit this[int index] => ref CollectionsMarshal.AsSpan(_edits)[index];

    public ReadOnlySpan<char> TextOf(in MirrorEdit edit) => _chars.AsSpan(edit.TextAt, edit.TextLength);

    public void Add(MirrorEdit edit, ReadOnlySpan<char> text)
    {
        if (_length + text.Length > _chars.Length)
        {
            var grown = new char[Math.Max(_length + text.Length, _chars.Length * 2)];
            _chars.AsSpan(0, _length).CopyTo(grown);
            Array.Clear(_chars);
            _chars = grown;
        }

        text.CopyTo(_chars.AsSpan(_length));
        (edit.TextAt, edit.TextLength) = (_length, text.Length);
        _length += text.Length;
        _edits.Add(edit);
    }

    /// <summary>Hands its first edits over to another, and keeps the rest.</summary>
    public void MoveTo(MirrorEdits other, int count)
    {
        for (int i = 0; i < count; i++)
        {
            ref readonly var edit = ref this[i];
            other.Add(edit, TextOf(edit));
        }

        if (count == _edits.Count)
        {
            Clear();
            return;
        }

        _edits.RemoveRange(0, count);
    }

    public void Clear()
    {
        _chars.AsSpan(0, _length).Clear();
        _length = 0;
        _edits.Clear();
    }
}
