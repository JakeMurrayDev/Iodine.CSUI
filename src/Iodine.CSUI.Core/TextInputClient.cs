using System.Numerics;

namespace Iodine.CSUI;

/// <summary>Specifies what a host that edits text itself can do with what has the focus.</summary>
internal enum TextClientKind : byte
{
    /// <summary>Specifies text that can be edited.</summary>
    Editable,

    /// <summary>Specifies text that can only be selected and copied: selectable text, or a read-only field.</summary>
    Selectable,

    /// <summary>Specifies something that takes typed characters and has no text of its own to show.</summary>
    Keys,
}

/// <summary>
/// Where the text being edited is drawn. Its own coordinates start at the start of its first line as if nothing scrolled it,
/// in logical pixels.
/// </summary>
/// <param name="Shown">The part of the text its field shows, less what the views around it hide.</param>
/// <param name="Field">The field around it, where a touch is the text's.</param>
/// <param name="Around">The part a selection's handles may show in: <paramref name="Field"/> and a little around it.</param>
/// <param name="ToWindow">From the text's coordinates to the window's.</param>
internal readonly record struct TextClientPlace(Bounds Shown, Bounds Field, Bounds Around, Matrix3x2 ToWindow);

/// <summary>A place between two characters. The end of a wrapped line and the start of the next have one index, which <paramref name="Upstream"/> tells apart.</summary>
/// <param name="Index">The characters before it, in UTF-16 code units.</param>
/// <param name="Upstream">Whether it is at the end of the line above.</param>
internal readonly record struct TextSpot(int Index, bool Upstream = false);

/// <summary>
/// The text that has the focus, as a host sees it that edits text itself: UIKit reads the text around the caret, asks where
/// each character is drawn, and says what to replace. Indexes count UTF-16 code units of the text itself, also in a password
/// field, whose line shows something else. Everything runs on the window's thread.
/// </summary>
internal interface ITextInputClient
{
    /// <summary>Which field this is: it changes as the focus goes to another.</summary>
    ulong Id { get; }

    /// <summary>What can be done with it.</summary>
    TextClientKind Kind { get; }

    /// <summary>Whether it still has the focus, which it may lose to what the host has it do.</summary>
    bool HasFocus { get; }

    /// <summary>Whether a keyboard on the screen is of use: not to text that is only read, nor to a list that finds an item by its first letters.</summary>
    bool Keyboard { get; }

    /// <summary>Whether the text is a password, which is not to be learnt from, copied or read out.</summary>
    bool Secret { get; }

    /// <summary>Whether Enter starts a new line.</summary>
    bool Multiline { get; }

    /// <summary>What the field said of itself, with what follows from that filled in.</summary>
    TextTraits Traits { get; }

    /// <summary>The colour of the highlight and the handles.</summary>
    Rgba Tint { get; }

    /// <summary>The colour of the caret.</summary>
    Rgba Caret { get; }

    /// <summary>Moves when the text changes, whoever changed it.</summary>
    int Version { get; }

    /// <summary>How long the text is.</summary>
    int Length { get; }

    /// <summary>
    /// Moves when the selection's ends, or the lines they are on, are drawn elsewhere in the text's own coordinates, though the text
    /// may be the same: a password shows its characters, or a word before the caret turns bold.
    /// </summary>
    int Layout { get; }

    /// <summary>The end of the selection that stays put, and the end that moves.</summary>
    (int Anchor, int Caret) Selection { get; }

    /// <summary>Whether the caret, where a line wraps at it, shows at the end of the line above.</summary>
    bool Upstream { get; }

    /// <summary>What an input method has in progress, or null.</summary>
    (int Start, int End)? Marked { get; }

    /// <summary>Where the text is drawn now.</summary>
    TextClientPlace Place { get; }

    /// <summary>The characters from <paramref name="start"/> to <paramref name="end"/>, until the text next changes.</summary>
    ReadOnlySpan<char> Text(int start, int end);

    /// <summary>Selects from <paramref name="anchor"/> to <paramref name="caret"/>, which is scrolled into view.</summary>
    void Select(int anchor, TextSpot caret);

    /// <summary>Types <paramref name="text"/> over the selection, or in place of what an input method has in progress.</summary>
    void Insert(ReadOnlySpan<char> text);

    /// <summary>Puts <paramref name="text"/> in place of what is between two indexes, as a correction does.</summary>
    void Replace(int start, int end, ReadOnlySpan<char> text);

    /// <summary>Erases what is between two indexes, as Backspace does.</summary>
    void Erase(int start, int end);

    /// <summary>
    /// Underlines what an on-screen keyboard works on, between two indexes, or nothing for -1. It is the field's text like the
    /// rest, unlike what <see cref="Compose"/> shows.
    /// </summary>
    void Underline(int start, int end);

    /// <summary>What a key types, which goes to what has the focus once the key went down (<see cref="KeyDown"/>).</summary>
    void Type(ReadOnlySpan<char> text);

    /// <summary>Pastes text over the selection.</summary>
    void Paste(string text);

    /// <summary>Shows <paramref name="text"/> as an input method's work in progress, with a part of it selected.</summary>
    void Compose(string text, int start, int length);

    /// <summary>Keeps what an input method has in progress as typed text.</summary>
    void Keep();

    /// <summary>A key went down on a hardware keyboard, or one on the screen that stands for it. Returns whether anything took it.</summary>
    bool KeyDown(Key key, Modifiers modifiers, bool repeat);

    /// <summary>A key a hardware keyboard sent came up.</summary>
    void KeyUp(Key key, Modifiers modifiers);

    /// <summary>Whether the text itself would take a key, for moving its caret or erasing, rather than what is around it.</summary>
    bool Edits(Key key, Modifiers modifiers);

    /// <summary>The return key of an on-screen keyboard, or Enter on another.</summary>
    /// <param name="modifiers">What is held with it.</param>
    /// <param name="repeat">Whether it is held down and has done this before.</param>
    void Return(Modifiers modifiers, bool repeat = false);

    /// <summary>Whether an edit command applies now. Of the clipboard nothing is asked.</summary>
    bool Can(TextClientCommand command);

    /// <summary>Does an edit command.</summary>
    void Do(TextClientCommand command);

    /// <summary>Where the caret shows at a place, in the text's coordinates.</summary>
    Bounds CaretAt(TextSpot at);

    /// <summary>Adds the rectangles that cover what is between two indexes to <paramref name="into"/>, one for a line, in the text's coordinates.</summary>
    void Cover(int start, int end, List<Bounds> into);

    /// <summary>The place nearest a point in the text's coordinates.</summary>
    TextSpot At(Point point);

    /// <summary>The first and last index of the line a place is on, without its line break.</summary>
    (int Start, int End) LineAt(TextSpot at);

    /// <summary>The place some lines below, or above for a negative number, in the same column.</summary>
    TextSpot Below(TextSpot at, int lines);

    /// <summary>The index some characters, as a person counts them, after another, or before for a negative number.</summary>
    int Step(int index, int characters);

    /// <summary>Whether the text at an index runs from right to left.</summary>
    bool RightToLeft(int index);

    /// <summary>The person is done with the text, as when they put the keyboard away.</summary>
    void Ended();
}

/// <summary>Specifies an edit command that a host's own menus and keys give.</summary>
internal enum TextClientCommand : byte
{
    Cut,
    Copy,
    SelectAll,
    SelectWord,
    Delete,
    Undo,
    Redo,
    Bold,
    Italic,
    Underline,
    Paste,
}
