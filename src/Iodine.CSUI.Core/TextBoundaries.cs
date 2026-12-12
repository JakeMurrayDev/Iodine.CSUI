using System.Globalization;

namespace Iodine.CSUI;

/// <summary>
/// Where a caret may stop in a line of text, and where words begin and end. Indices are UTF-16 offsets.
/// A caret stops only between grapheme clusters (what a reader sees as one character: a letter with its
/// accents, an emoji, a surrogate pair), so moving and deleting never split one.
/// </summary>
public static class TextBoundaries
{
    /// <summary>The boundary after <paramref name="index"/>: one step right.</summary>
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

    /// <summary>The boundary before <paramref name="index"/>: one step left.</summary>
    public static int PreviousGrapheme(ReadOnlySpan<char> text, int index) => Typography.Graphemes.Previous(text, index);

    /// <summary>The boundary at or before <paramref name="index"/>.</summary>
    public static int Floor(ReadOnlySpan<char> text, int index) => Typography.Graphemes.Floor(text, index);

    /// <summary>Whether <paramref name="c"/> belongs to a word: a letter, digit, combining mark or underscore.</summary>
    public static bool IsWordChar(char c) =>
        char.IsLetterOrDigit(c) || c == '_' || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    /// <summary>The start of the word before <paramref name="index"/>, skipping spaces and punctuation first (⌥← on macOS, Ctrl+← elsewhere).</summary>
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

    /// <summary>The end of the word after <paramref name="index"/>, skipping spaces and punctuation first (⌥→ on macOS, Ctrl+→ elsewhere).</summary>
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
    /// The word, run of spaces or single other character at <paramref name="index"/>, as a double click
    /// selects it. At the end of the text, the one before.
    /// </summary>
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
