using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Logbook;

/// <summary>What someone said about some of the document's words, and where those words are now.</summary>
/// <param name="by">Who said it.</param>
/// <param name="words">What they said.</param>
/// <param name="quote">The words it is about, as they were then.</param>
/// <param name="start">Where those words start.</param>
public sealed class Remark(string by, string words, string quote, int start)
{
    /// <summary>Who said it.</summary>
    public string By => by;

    /// <summary>What they said.</summary>
    public string Words => words;

    /// <summary>The words it is about, as they were then.</summary>
    public string Quote => quote;

    /// <summary>Where its words start.</summary>
    public int Start { get; internal set; } = start;

    /// <summary>How long its words are: 0 once they are all gone.</summary>
    public int Length { get; internal set; } = quote.Length;

    /// <summary>How far down the sheet it stands itself: beside its words, or under the comment above.</summary>
    public Signal<float> Top { get; } = Signal(0f);

    /// <summary>Its card in the margin, while there is a margin.</summary>
    public Signal<Node> Card { get; } = Signal(default(Node));

    /// <summary>What marks the first line of its words.</summary>
    public Node Mark { get; internal set; }
}

/// <summary>A heading of the document.</summary>
public sealed class Chapter
{
    /// <summary>Its words.</summary>
    public Signal<string> Title { get; } = Signal("");

    /// <summary>Where it starts.</summary>
    public int Start { get; internal set; }

    /// <summary>A box where it is, to scroll to.</summary>
    public Node Mark { get; internal set; }
}

/// <summary>
/// What Logbook knows of its document beside the text itself: where its headings and the words commented on are. Both are
/// offsets into the text, which each edit moves.
/// </summary>
public sealed class LogDocument
{
    /// <summary>How large a heading's letters are, which is what makes it one.</summary>
    public const float HeadingSize = 24;

    readonly Signal<int> _edits = Signal(0);
    readonly Signal<int> _words = Signal(0);
    long _headings = -1;
    bool _seeks;

    /// <summary>Make it with the comments made so far.</summary>
    public LogDocument(IEnumerable<Remark> remarks) => Remarks.Value = [.. remarks.OrderBy(static r => r.Start)];

    /// <summary>The comments, in the order of their words.</summary>
    public Signal<IReadOnlyList<Remark>> Remarks { get; } = Signal<IReadOnlyList<Remark>>([]);

    /// <summary>The headings, in order.</summary>
    public Signal<IReadOnlyList<Chapter>> Chapters { get; } = Signal<IReadOnlyList<Chapter>>([]);

    /// <summary>How many words there are.</summary>
    public int Words => _words.Value;

    /// <summary>How many edits were made: a binding that reads it follows every offset.</summary>
    public int Edits => _edits.Value;

    /// <summary>An edit is about to put <paramref name="insert"/> in place of [start, end): every offset goes with its words.</summary>
    public bool Edit(ReadOnlySpan<char> text, int start, int end, ReadOnlySpan<char> insert, EditSource source)
    {
        int grows = insert.Length - (end - start);
        var all = Remarks.Peek();
        for (int i = 0; i < all.Count; i++)
        {
            var r = all[i];
            int from = r.Start, to = r.Start + r.Length;
            if (end <= from)
            {
                r.Start += grows;
            }
            else if (start >= to)
            {
                continue;
            }
            else if (start >= from && end <= to)
            {
                r.Length += grows;
            }
            else if (start >= from)
            {
                r.Length = start - from;
            }
            else
            {
                r.Start = start + insert.Length;
                r.Length = Math.Max(0, to - end);
            }
        }

        _seeks |= source is EditSource.Undo or EditSource.Redo or EditSource.Assistive;
        return true;
    }

    /// <summary>The text changed: find what is new in it.</summary>
    public void Changed(ReadOnlySpan<char> text, Node editor)
    {
        if (_seeks)
        {
            _seeks = false;
            foreach (var r in Remarks.Peek())
            {
                FindAgain(r, text);
            }
        }

        Read(text, editor);
        _words.Value = Count(text);
        _edits.Value = _edits.Peek() + 1;
    }

    /// <summary>
    /// A comment is about its words again when they come back with an undone edit, or are still there in a text that a
    /// screen reader put in place of all of it: the nearest to where they were.
    /// </summary>
    static void FindAgain(Remark r, ReadOnlySpan<char> text)
    {
        if (text.Slice(r.Start, r.Length).SequenceEqual(r.Quote))
        {
            return;
        }

        int best = -1;
        for (int at = text.IndexOf(r.Quote, StringComparison.Ordinal); at >= 0;)
        {
            best = best < 0 || Math.Abs(at - r.Start) < Math.Abs(best - r.Start) ? at : best;
            int next = text[(at + 1)..].IndexOf(r.Quote, StringComparison.Ordinal);
            at = next < 0 ? -1 : at + 1 + next;
        }

        if (best >= 0)
        {
            (r.Start, r.Length) = (best, r.Quote.Length);
        }
    }

    /// <summary>The formats changed, perhaps without the text: look whether the headings did.</summary>
    public void Formatted(Node editor)
    {
        if (Sum(editor) != _headings)
        {
            using (UntrackScope())
            {
                Read(editor.Text, editor);
                _edits.Value = _edits.Peek() + 1;
            }
        }
    }

    static long Sum(Node editor)
    {
        long sum = 17;
        for (var at = editor.Formatting.Runs; Next(ref at, out int start, out int end);)
        {
            sum = (sum * 31) + (start * 7919L) + end;
        }

        return sum;
    }

    /// <summary>The next stretch of letters as large as a heading's, whatever else their formats are.</summary>
    static bool Next(ref FormatRunEnumerator runs, out int start, out int end)
    {
        (start, end) = (-1, -1);
        while (true)
        {
            var ahead = runs;
            if (!ahead.MoveNext() || (start >= 0 && (ahead.Current.Start != end || ahead.Current.Format.Size < HeadingSize)))
            {
                return start >= 0;
            }

            runs = ahead;
            if (ahead.Current.Format.Size >= HeadingSize)
            {
                start = start < 0 ? ahead.Current.Start : start;
                end = ahead.Current.Start + ahead.Current.Length;
            }
        }
    }

    void Read(ReadOnlySpan<char> text, Node editor)
    {
        var known = Chapters.Peek();
        List<Chapter>? next = null;
        int count = 0;
        for (var runs = editor.Formatting.Runs; Next(ref runs, out int start, out int end);)
        {
            for (int at = start; at < end;)
            {
                int line = text[at..end].IndexOf('\n');
                int stop = line < 0 ? end : at + line;
                var title = text[at..stop].Trim();
                if (title.Length > 0)
                {
                    if (count == known.Count && next is null)
                    {
                        next = [.. known];
                    }

                    if (next is not null && count == next.Count)
                    {
                        next.Add(new Chapter());
                    }

                    var chapter = (next ?? known)[count++];
                    chapter.Start = at;
                    if (!title.SequenceEqual(chapter.Title.Peek()))
                    {
                        chapter.Title.Value = title.ToString();
                    }
                }

                at = stop + 1;
            }
        }

        if (next is not null || count < known.Count)
        {
            Chapters.Value = [.. (next ?? known).Take(count)];
        }

        _headings = Sum(editor);
    }

    static int Count(ReadOnlySpan<char> text)
    {
        int count = 0;
        bool inside = false;
        foreach (char c in text)
        {
            bool letter = !char.IsWhiteSpace(c);
            count += letter && !inside ? 1 : 0;
            inside = letter;
        }

        return count;
    }

    /// <summary>Keep a comment on the words [start, start + length).</summary>
    public Remark Add(string by, string words, string quote, int start)
    {
        var remark = new Remark(by, words, quote, start);
        Remarks.Value = [.. Remarks.Peek().Append(remark).OrderBy(static r => r.Start)];
        return remark;
    }

    /// <summary>A comment is dealt with.</summary>
    public void Resolve(Remark remark) => Remarks.Value = [.. Remarks.Peek().Where(r => r != remark)];
}
