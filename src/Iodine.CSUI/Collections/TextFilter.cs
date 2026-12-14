using System.Buffers;
using System.Globalization;

namespace Iodine.CSUI;

/// <summary>
/// Represents a way of matching text as a search box should: ignoring case, accents, width, spaces and punctuation, so
/// that "cafe" finds "Café", "newyork" finds "New York" and "ｆｏｏ" finds "foo".
/// </summary>
/// <remarks>
/// <para>Digits and symbols count. Letters lower case by the culture's rules, so in Turkish "i" finds "İzmir" and not
/// "Isparta". Matching allocates nothing.</para>
/// <para>It reads the same with or without the operating system's language data, under invariant globalization
/// included: the folding is the framework's own, from Unicode 17. A letter with accents reads as its base letter, a
/// full-width or superscript one as the plain one, katakana as hiragana, a ligature or numeral as its letters ("ﬁ" as
/// "fi", "Ⅻ" as "xii"), and as a collator reads them at base strength, "ß" as "ss", "æ" as "ae" and "ł" as "l".</para>
/// </remarks>
public sealed partial class TextFilter
{
    const int StackChars = 256;

    readonly TextInfo _case;
    readonly bool _asciiPlain;

    [ThreadStatic] static char[]? t_raw, t_folded;
    [ThreadStatic] static int t_rawLength, t_foldedLength;
    [ThreadStatic] static TextFilter? t_by;

    /// <summary>Initializes a new instance of the <see cref="TextFilter"/> class.</summary>
    /// <param name="culture">The culture whose rules lower case the letters, or <see langword="null"/> for the current
    /// culture.</param>
    public TextFilter(CultureInfo? culture = null)
    {
        Culture = culture ?? CultureInfo.CurrentCulture;
        _case = Culture.TextInfo;
        _asciiPlain = _case.ToLower('I') == 'i' && _case.ToLower('i') == 'i';
    }

    /// <summary>Gets a filter that lower cases by the invariant culture's rules.</summary>
    /// <value>The invariant filter.</value>
    public static TextFilter Invariant { get; } = new(CultureInfo.InvariantCulture);

    /// <summary>Gets the culture whose rules lower case the letters.</summary>
    /// <value>The culture.</value>
    public CultureInfo Culture { get; }

    /// <summary>
    /// Returns whether <paramref name="text"/> holds <paramref name="query"/>, as the filter reads them.
    /// </summary>
    /// <param name="text">The text to search.</param>
    /// <param name="query">The text to look for.</param>
    /// <returns><see langword="true"/> if the text holds the query; otherwise, <see langword="false"/>. An empty query
    /// is held by any text.</returns>
    public bool Contains(ReadOnlySpan<char> text, ReadOnlySpan<char> query) => Match(text, query, 0);

    /// <summary>
    /// Returns whether <paramref name="text"/> begins with <paramref name="query"/>, as the filter reads them.
    /// </summary>
    /// <param name="text">The text to search.</param>
    /// <param name="query">The text to look for.</param>
    /// <returns><see langword="true"/> if the text begins with the query; otherwise, <see langword="false"/>.</returns>
    public bool StartsWith(ReadOnlySpan<char> text, ReadOnlySpan<char> query) => Match(text, query, 1);

    /// <summary>
    /// Returns whether <paramref name="text"/> ends with <paramref name="query"/>, as the filter reads them.
    /// </summary>
    /// <param name="text">The text to search.</param>
    /// <param name="query">The text to look for.</param>
    /// <returns><see langword="true"/> if the text ends with the query; otherwise, <see langword="false"/>.</returns>
    public bool EndsWith(ReadOnlySpan<char> text, ReadOnlySpan<char> query) => Match(text, query, 2);

    /// <summary>
    /// Writes <paramref name="text"/> into <paramref name="into"/> as the filter reads it: lower case, accents and
    /// width gone, spaces and punctuation left out.
    /// </summary>
    /// <param name="text">The text to fold.</param>
    /// <param name="into">Where to write it; it needs room for <see cref="MaxFoldedLength"/> of
    /// <paramref name="text"/>'s length, as a ligature reads as up to three letters.</param>
    /// <returns>The number of characters written.</returns>
    public int Fold(ReadOnlySpan<char> text, Span<char> into)
    {
        int n = 0;
        bool ascii = _asciiPlain;
        var table = AsciiFolds;
        foreach (char c in text)
        {
            if (c < 0x80 && ascii)
            {
                byte f = table[c];
                if (f != 0)
                {
                    into[n++] = (char)f;
                }
            }
            else
            {
                n = Other(c, into, n);
            }
        }
        return n;
    }

    /// <summary>
    /// Returns the most characters <see cref="Fold"/> can write for a text of <paramref name="length"/>.
    /// </summary>
    /// <param name="length">The length of the text, in UTF-16 code units.</param>
    /// <returns>The most characters the folded text can take.</returns>
    public static int MaxFoldedLength(int length) => length * MaxExpansion;

    bool Match(ReadOnlySpan<char> text, ReadOnlySpan<char> query, int how)
    {
        var q = Folded(query);
        if (q.Length == 0)
        {
            return true;
        }

        if (text.Length * MaxExpansion < q.Length)
        {
            return false;
        }

        int most = text.Length * MaxExpansion;
        char[]? rented = null;
        Span<char> buffer = most <= StackChars ? stackalloc char[StackChars] : rented = ArrayPool<char>.Shared.Rent(most);
        var t = buffer[..Fold(text, buffer)];
        bool found = how switch
        {
            1 => t.StartsWith(q),
            2 => t.EndsWith(q),
            _ => t.IndexOf(q) >= 0,
        };
        if (rented is not null)
        {
            ArrayPool<char>.Shared.Return(rented);
        }

        return found;
    }

    ReadOnlySpan<char> Folded(ReadOnlySpan<char> query)
    {
        if (t_by == this && t_raw is { } raw && query.SequenceEqual(raw.AsSpan(0, t_rawLength)))
        {
            return t_folded.AsSpan(0, t_foldedLength);
        }

        if (t_raw is null || t_raw.Length < query.Length)
        {
            int size = Math.Max(32, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)query.Length));
            t_raw = new char[size];
            t_folded = new char[size * MaxExpansion];
        }
        query.CopyTo(t_raw);
        t_rawLength = query.Length;
        t_foldedLength = Fold(query, t_folded);
        t_by = this;
        return t_folded.AsSpan(0, t_foldedLength);
    }

    static ReadOnlySpan<byte> AsciiFolds => [
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, (byte)'$', 0, 0, 0, 0, 0, 0, (byte)'+', 0, 0, 0, 0,
        (byte)'0', (byte)'1', (byte)'2', (byte)'3', (byte)'4', (byte)'5', (byte)'6', (byte)'7', (byte)'8', (byte)'9',
        0, 0, (byte)'<', (byte)'=', (byte)'>', 0,
        0, (byte)'a', (byte)'b', (byte)'c', (byte)'d', (byte)'e', (byte)'f', (byte)'g', (byte)'h', (byte)'i', (byte)'j',
        (byte)'k', (byte)'l', (byte)'m', (byte)'n', (byte)'o', (byte)'p', (byte)'q', (byte)'r', (byte)'s', (byte)'t', (byte)'u',
        (byte)'v', (byte)'w', (byte)'x', (byte)'y', (byte)'z', 0, 0, 0, (byte)'^', 0,
        (byte)'`', (byte)'a', (byte)'b', (byte)'c', (byte)'d', (byte)'e', (byte)'f', (byte)'g', (byte)'h', (byte)'i', (byte)'j',
        (byte)'k', (byte)'l', (byte)'m', (byte)'n', (byte)'o', (byte)'p', (byte)'q', (byte)'r', (byte)'s', (byte)'t', (byte)'u',
        (byte)'v', (byte)'w', (byte)'x', (byte)'y', (byte)'z', 0, (byte)'|', 0, (byte)'~', 0];

    int Other(char c, Span<char> into, int n)
    {
        switch (CharUnicodeInfo.GetUnicodeCategory(c))
        {
            case UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark
                or UnicodeCategory.SpaceSeparator or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
                or UnicodeCategory.ConnectorPunctuation or UnicodeCategory.DashPunctuation or UnicodeCategory.OpenPunctuation
                or UnicodeCategory.ClosePunctuation or UnicodeCategory.InitialQuotePunctuation
                or UnicodeCategory.FinalQuotePunctuation or UnicodeCategory.OtherPunctuation
                or UnicodeCategory.Control or UnicodeCategory.Format:
                return n;
            case UnicodeCategory.Surrogate:
                into[n] = c;
                return n + 1;
        }
        c = _case.ToLower(c);
        if (c < 0x80)
        {
            byte f = AsciiFolds[c];
            if (f != 0)
            {
                into[n++] = (char)f;
            }

            return n;
        }
        int i = FoldKeys.BinarySearch((ushort)c);
        int v = i >= 0 ? FoldValues[i] : c;
        if (i < 0 || v < ExpansionBase)
        {
            into[n] = (char)v;
            return n + 1;
        }
        v -= ExpansionBase;
        var run = FoldExpansions.Slice(v >> 2, (v & 3) + 1);
        run.CopyTo(into[n..]);
        return n + run.Length;
    }
}
