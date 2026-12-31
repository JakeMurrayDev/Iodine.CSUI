using System.Globalization;

namespace Iodine.CSUI;

/// <summary>Reads a text a piece at a time, as TalkBack asks of what isn't edited: by letters, words or paragraphs.</summary>
internal static class AccessReading
{
    /// <summary>Android's numbers for the pieces (<c>MOVEMENT_GRANULARITY_*</c>).</summary>
    public const int Letter = 1, Word = 2, Paragraph = 8;

    /// <summary>The piece after a place in the text, or before it.</summary>
    /// <param name="text">The text.</param>
    /// <param name="at">The place, or -1 to begin at the end the reading starts from.</param>
    /// <param name="piece">Which kind of piece.</param>
    /// <param name="forward">Whether to read on, not back.</param>
    /// <returns>Where the piece starts and ends, or <see langword="null"/> if there is no more.</returns>
    public static (int Start, int End)? Next(string text, int at, int piece, bool forward)
    {
        at = at < 0 ? forward ? 0 : text.Length : Math.Min(at, text.Length);
        (int Start, int End)? before = null;
        for (int start = 0; start < text.Length;)
        {
            int end = start + LengthAt(text, start, piece);
            bool counts = piece == Letter || !text.AsSpan(start, end - start).IsWhiteSpace();
            if (counts && forward && start >= at)
            {
                return Trim(text, start, end, piece);
            }

            if (counts && !forward && Trim(text, start, end, piece) is var last && last.End <= at)
            {
                before = last;
            }

            start = end;
        }

        return before;
    }

    static int LengthAt(string text, int start, int piece)
    {
        if (piece == Letter)
        {
            return StringInfo.GetNextTextElementLength(text, start);
        }

        int end = start;
        if (piece == Paragraph)
        {
            end = text.IndexOf('\n', start);
            return end < 0 ? text.Length - start : end + 1 - start;
        }

        bool spaces = char.IsWhiteSpace(text[start]);
        while (end < text.Length && char.IsWhiteSpace(text[end]) == spaces)
        {
            end++;
        }

        return end - start;
    }

    static (int Start, int End) Trim(string text, int start, int end, int piece)
    {
        while (piece == Paragraph && end > start && text[end - 1] is '\n' or '\r')
        {
            end--;
        }

        return (start, end);
    }
}
