using System.Globalization;

namespace Iodine.CSUI;

/// <summary>
/// Finds where a caret may stop in a line of text, and where words begin and end.
/// </summary>
/// <remarks>
/// Indices are UTF-16 offsets. A caret stops only between grapheme clusters (what a reader sees as one character:
/// a letter with its accents, an emoji, a surrogate pair), so moving and deleting never split one.
/// </remarks>
internal static class TextBoundaries
{
    /// <summary>Finds the caret stop after an index: one step right.</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index to step from.</param>
    /// <returns>The first grapheme boundary after <paramref name="index"/>; the text's length at or past its end, and 0 for a negative index.</returns>
    public static int NextGrapheme(ReadOnlySpan<char> text, int index)
    {
        if (index >= text.Length)
        {
            return text.Length;
        }

        if (index < 0)
        {
            return 0;
        }

        return Typography.Graphemes.Next(text, index);
    }

    /// <summary>Finds the caret stop before an index: one step left.</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index to step from.</param>
    /// <returns>The last grapheme boundary before <paramref name="index"/>, or 0 at or before the start.</returns>
    public static int PreviousGrapheme(ReadOnlySpan<char> text, int index) => Typography.Graphemes.Previous(text, index);

    /// <summary>Finds the caret stop at or before an index.</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index to round down.</param>
    /// <returns><paramref name="index"/> if it is a grapheme boundary, else the boundary before it, clamped to the text.</returns>
    public static int Floor(ReadOnlySpan<char> text, int index) => Typography.Graphemes.Floor(text, index);

    /// <summary>Determines whether a character belongs to a word.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> if <paramref name="c"/> is a letter, digit, combining mark or underscore; otherwise, <see langword="false"/>.</returns>
    public static bool IsWordChar(char c) =>
        char.IsLetterOrDigit(c) || c == '_' || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    /// <summary>Finds the start of the word before an index, skipping spaces and punctuation first.</summary>
    /// <remarks>This is where ⌥← on macOS, or Ctrl+← elsewhere, moves the caret.</remarks>
    /// <param name="text">The text.</param>
    /// <param name="index">The index to move from.</param>
    /// <returns>The index the word starts at, or 0 if there is no word before <paramref name="index"/>.</returns>
    public static int PreviousWordStart(ReadOnlySpan<char> text, int index)
    {
        int i = Math.Clamp(index, 0, text.Length);
        while (i > 0 && !IsWordChar(text[i - 1]))
        {
            i--;
        }

        while (i > 0 && IsWordChar(text[i - 1]))
        {
            i--;
        }

        return i;
    }

    /// <summary>Finds the end of the word after an index, skipping spaces and punctuation first.</summary>
    /// <remarks>This is where ⌥→ on macOS, or Ctrl+→ elsewhere, moves the caret.</remarks>
    /// <param name="text">The text.</param>
    /// <param name="index">The index to move from.</param>
    /// <returns>The index just past the word, or the text's length if there is no word after <paramref name="index"/>.</returns>
    public static int NextWordEnd(ReadOnlySpan<char> text, int index)
    {
        int i = Math.Clamp(index, 0, text.Length);
        while (i < text.Length && !IsWordChar(text[i]))
        {
            i++;
        }

        while (i < text.Length && IsWordChar(text[i]))
        {
            i++;
        }

        return i;
    }

    /// <summary>
    /// Finds the word, run of white space or single other character at an index, as a double click selects it.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index clicked; at the end of the text, the character before it counts.</param>
    /// <returns>The range found, from <c>Start</c> up to <c>End</c>; (0, 0) for empty text.</returns>
    public static (int Start, int End) WordAt(ReadOnlySpan<char> text, int index)
    {
        if (text.IsEmpty)
        {
            return (0, 0);
        }

        int i = Math.Clamp(index, 0, text.Length - 1);
        if (IsWordChar(text[i]))
        {
            int s = i, e = i;
            while (s > 0 && IsWordChar(text[s - 1]))
            {
                s--;
            }

            while (e < text.Length && IsWordChar(text[e]))
            {
                e++;
            }

            return (s, e);
        }
        if (char.IsWhiteSpace(text[i]))
        {
            int s = i, e = i;
            while (s > 0 && char.IsWhiteSpace(text[s - 1]))
            {
                s--;
            }

            while (e < text.Length && char.IsWhiteSpace(text[e]))
            {
                e++;
            }

            return (s, e);
        }
        int start = Floor(text, i);
        return (start, NextGrapheme(text, start));
    }
}
