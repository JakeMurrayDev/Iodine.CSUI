using System.Runtime.InteropServices;

using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

/// <summary>Specifies the marks a stretch of rich text can carry on top of its editor's text style.</summary>
[Flags]
public enum FormatFlags : byte
{
    /// <summary>Specifies no marks.</summary>
    None = 0,
    /// <summary>Specifies bold text.</summary>
    Bold = 1,
    /// <summary>Specifies italic text.</summary>
    Italic = 2,
    /// <summary>Specifies a line under the text.</summary>
    Underline = 4,
    /// <summary>Specifies a line through the text.</summary>
    Strikethrough = 8,
}

/// <summary>Represents how a stretch of rich text differs from its editor's text style.</summary>
/// <param name="Flags">The marks the text carries: bold, italic, underline and strikethrough.</param>
/// <param name="Size">The font size, in logical pixels; 0 for the editor's.</param>
/// <param name="Color">The text colour; <see langword="null"/> for the editor's.</param>
/// <param name="Family">The font family; <see langword="null"/> for the editor's.</param>
/// <remarks>The default changes nothing: the text shows in the editor's own font, size and colour.</remarks>
public readonly record struct TextFormat(FormatFlags Flags = FormatFlags.None, float Size = 0, Rgba? Color = null, FontFamily? Family = null)
{
    /// <summary>Returns whether every one of <paramref name="flags"/> is set.</summary>
    /// <param name="flags">The marks to test.</param>
    /// <returns><see langword="true"/> if the format carries all of <paramref name="flags"/>; otherwise,
    /// <see langword="false"/>.</returns>
    public bool Has(FormatFlags flags) => (Flags & flags) == flags;
}

/// <summary>Represents a stretch of a rich text editor's characters in one format.</summary>
/// <param name="Start">The index of the stretch's first character.</param>
/// <param name="Length">The number of characters in the stretch.</param>
/// <param name="Format">The stretch's format.</param>
public readonly record struct FormatRun(int Start, int Length, TextFormat Format);

/// <summary>Characters in one format, by the format's number in its editor's table.</summary>
internal record struct FormatSpan(int Length, int Format);

/// <summary>A change to formats: flags to set and clear, and the size, colour and family to put in place.</summary>
internal readonly record struct FormatChange(
    FormatFlags Set = FormatFlags.None, FormatFlags Clear = FormatFlags.None,
    bool SetsSize = false, float Size = 0, bool SetsColor = false, Rgba? Color = null, bool SetsFamily = false, FontFamily? Family = null)
{
    public TextFormat Apply(in TextFormat f) => new(
        (f.Flags & ~Clear) | Set,
        SetsSize ? Size : f.Size,
        SetsColor ? Color : f.Color,
        SetsFamily ? Family : f.Family);

    /// <summary>Whether it can change how the text shapes (and so how wide it is), not only how it is painted.</summary>
    public bool Reshapes => ((Set | Clear) & (FormatFlags.Bold | FormatFlags.Italic)) != 0 || SetsSize || SetsFamily;
}

/// <summary>
/// A rich text editor's formats: its characters split into runs, each in one format. The runs are kept as
/// two arrays (where each starts, and its format's number), so an edit rewrites a few numbers and makes no
/// objects. Formats are numbered in a table the editor keeps: number 0 is its own text style. Neighbouring
/// runs always differ; an empty text has none.
/// <para>For the editor's current text style it also keeps, per format, the font and size it shapes in and
/// what it needs from a line (above and below the baseline), and per line of the text, where the line sits.</para>
/// </summary>
internal sealed class RichText
{
    public int[] Starts = new int[4];
    public int[] Formats = new int[4];
    public int Count;
    public int Length;

    /// <summary>The format the next typed text takes, set by a command with nothing selected; -1 to take it from the text at the caret.</summary>
    public int Typing = -1;

    TextFormat[] _table = new TextFormat[4];
    int _tableCount = 1;
    readonly Dictionary<TextFormat, int> _numbers = new() { [default] = 0 };

    TextFont[] _fonts = new TextFont[4];
    float[] _sizes = new float[4];
    float[] _above = new float[4], _below = new float[4];
    RunPaint[] _paints = new RunPaint[4];
    int _resolved;
    TextSystem? _text;
    TextStyle _style;
    bool _hasStyle;

    LineBox[] _boxes = new LineBox[4];
    int _boxCount;
    public bool BoxesStale = true;

    int[] _starts2 = new int[4], _formats2 = new int[4];
    FontRun[] _fontRuns = new FontRun[4];
    public FormatSpan[] Before = new FormatSpan[4], After = new FormatSpan[4];

    public RichText(int length) => Reset(length);

    public int FormatCount => _tableCount;
    public TextFormat FormatOf(int number) => _table[number];
    public float MaxSize { get; private set; }

    /// <summary>All the text in the editor's own format.</summary>
    public void Reset(int length)
    {
        Length = length;
        Count = length > 0 ? 1 : 0;
        Starts[0] = 0;
        Formats[0] = 0;
        Typing = -1;
        BoxesStale = true;
    }

    /// <summary>The number of <paramref name="format"/>, adding it to the table if it is new.</summary>
    public int Number(in TextFormat format)
    {
        if (_numbers.TryGetValue(format, out int n))
        {
            return n;
        }

        n = _tableCount++;
        if (n == _table.Length)
        {
            Grow(n * 2);
        }

        _table[n] = format;
        _numbers.Add(format, n);
        if (_hasStyle)
        {
            ResolveFrom(n);
        }

        return n;
    }

    void Grow(int size)
    {
        Array.Resize(ref _table, size);
        Array.Resize(ref _fonts, size);
        Array.Resize(ref _sizes, size);
        Array.Resize(ref _above, size);
        Array.Resize(ref _below, size);
        Array.Resize(ref _paints, size);
    }

    /// <summary>The run holding character <paramref name="index"/> (the last run for the text's end).</summary>
    public int RunAt(int index)
    {
        int at = Starts.AsSpan(0, Count).BinarySearch(index);
        return at >= 0 ? at : Math.Max(0, ~at - 1);
    }

    public int End(int run) => run + 1 < Count ? Starts[run + 1] : Length;

    /// <summary>The format number of character <paramref name="index"/>; 0 in an empty text.</summary>
    public int FormatAt(int index) => Count == 0 ? 0 : Formats[RunAt(index)];

    /// <summary>
    /// The format text typed over [<paramref name="start"/>, <paramref name="end"/>) takes: the one a command
    /// chose, else the first replaced character's, else the character's before (at the start of a paragraph,
    /// the one's after, so a paragraph keeps its own look).
    /// </summary>
    public int InsertFormat(ReadOnlySpan<char> text, int start, int end)
    {
        if (Typing >= 0)
        {
            return Typing;
        }

        if (Count == 0)
        {
            return 0;
        }

        if (end > start)
        {
            return FormatAt(start);
        }

        if (start > 0 && !TextLayout.IsHardBreak(text[start - 1]))
        {
            return FormatAt(start - 1);
        }

        if (start < Length)
        {
            return FormatAt(start);
        }

        return start > 0 ? FormatAt(start - 1) : 0;
    }

    /// <summary>The formats of [<paramref name="start"/>, <paramref name="end"/>) into <paramref name="into"/>; returns how many spans.</summary>
    public int Spans(int start, int end, ref FormatSpan[] into)
    {
        if (end <= start || Count == 0)
        {
            return 0;
        }

        int n = 0;
        for (int k = RunAt(start); k < Count && Starts[k] < end; k++)
        {
            int a = Math.Max(start, Starts[k]), b = Math.Min(end, End(k));
            if (n == into.Length)
            {
                Array.Resize(ref into, n * 2);
            }

            into[n++] = new FormatSpan(b - a, Formats[k]);
        }
        return n;
    }

    /// <summary>
    /// Characters [<paramref name="start"/>, <paramref name="end"/>) were replaced by text in the formats of
    /// <paramref name="spans"/> (their lengths add up to its length). Everything after moves by the change.
    /// </summary>
    public void Replace(int start, int end, ReadOnlySpan<FormatSpan> spans)
    {
        int inserted = 0;
        foreach (var s in spans)
        {
            inserted += s.Length;
        }

        int delta = inserted - (end - start);
        int room = Count + spans.Length + 1;
        if (_starts2.Length < room)
        {
            _starts2 = new int[Math.Max(room, _starts2.Length * 2)];
            _formats2 = new int[_starts2.Length];
        }
        int n = 0;
        int k = 0;
        for (; k < Count && Starts[k] < start; k++)
        {
            Push(ref n, Starts[k], Formats[k]);
        }

        int at = start;
        foreach (var s in spans)
        {
            if (s.Length <= 0)
            {
                continue;
            }

            Push(ref n, at, s.Format);
            at += s.Length;
        }
        if (end < Length)
        {
            int r = RunAt(end);
            Push(ref n, end + delta, Formats[r]);
            for (k = r + 1; k < Count; k++)
            {
                Push(ref n, Starts[k] + delta, Formats[k]);
            }
        }
        (Starts, _starts2) = (_starts2, Starts);
        (Formats, _formats2) = (_formats2, Formats);
        Count = n;
        Length += delta;
        BoxesStale = true;
    }

    void Push(ref int n, int start, int format)
    {
        if (n > 0 && _formats2[n - 1] == format)
        {
            return;
        }

        _starts2[n] = start;
        _formats2[n] = format;
        n++;
    }

    /// <summary>
    /// Apply <paramref name="change"/> to [<paramref name="start"/>, <paramref name="end"/>), leaving the
    /// formats before in <see cref="Before"/> and after in <see cref="After"/> (for the undo history).
    /// Returns how many spans each holds, or 0 for each if nothing changed.
    /// </summary>
    public (int Before, int After) Apply(int start, int end, in FormatChange change)
    {
        int before = Spans(start, end, ref Before);
        if (After.Length < before)
        {
            After = new FormatSpan[Before.Length];
        }

        bool changed = false;
        int after = 0;
        for (int i = 0; i < before; i++)
        {
            var s = Before[i];
            int to = Number(change.Apply(_table[s.Format]));
            changed |= to != s.Format;
            if (after > 0 && After[after - 1].Format == to)
            {
                After[after - 1].Length += s.Length;
            }
            else
            {
                After[after++] = new FormatSpan(s.Length, to);
            }
        }
        if (!changed)
        {
            return (0, 0);
        }

        Replace(start, end, After.AsSpan(0, after));
        return (before, after);
    }

    /// <summary>
    /// Resolve every format against the editor's text style. Returns whether the style changed in a way that
    /// shapes the text differently, so all of it must be shaped again.
    /// </summary>
    public bool Resolve(in TextStyle style, TextSystem text)
    {
        bool reshape = !_hasStyle || _text != text || style.Family != _style.Family || style.Weight != _style.Weight
            || style.Italic != _style.Italic || style.FontSize != _style.FontSize || style.LineHeight != _style.LineHeight;
        if (!reshape && _resolved == _tableCount)
        {
            return false;
        }

        _style = style;
        _text = text;
        _hasStyle = true;
        if (reshape) { _resolved = 0; MaxSize = 0; }
        for (int n = _resolved; n < _tableCount; n++)
        {
            ResolveFrom(n);
        }

        return reshape;
    }

    void ResolveFrom(int n)
    {
        var f = _table[n];
        var weight = f.Has(FormatFlags.Bold) ? (FontWeight)Math.Max((int)_style.Weight, (int)FontWeight.Bold) : _style.Weight;
        var font = new TextFont(f.Family ?? _style.Family, weight, _style.Italic || f.Has(FormatFlags.Italic));
        float size = f.Size > 0 ? f.Size : _style.FontSize;
        float box = MathF.Round(size * _style.LineHeight);
        byte slot = _text!.Fonts.Resolve(font.Family, font.Weight, font.Italic, size);
        float above = _text.Metrics(slot, size, 0, box).Ascent;
        var d = _text.DecorationMetrics(slot, size);
        _fonts[n] = font;
        _sizes[n] = size;
        _above[n] = above;
        _below[n] = box - above;
        _paints[n] = new RunPaint(size, default, f.Has(FormatFlags.Underline), f.Has(FormatFlags.Strikethrough),
            d.UnderlineOffset, d.UnderlineThickness, d.StrikeOffset, d.StrikeThickness);
        MaxSize = MathF.Max(MaxSize, size);
        BoxesStale = true;
        _resolved = Math.Max(_resolved, n + 1);
    }

    /// <summary>The fonts and sizes to shape [<paramref name="from"/>, <paramref name="to"/>) in, with ends from <paramref name="from"/>.</summary>
    public ReadOnlySpan<FontRun> FontRuns(int from, int to)
    {
        int n = 0;
        if (Count == 0 || to <= from)
        {
            int f = Typing >= 0 ? Typing : 0;
            _fontRuns[0] = new FontRun(to - from, _fonts[f], _sizes[f]);
            return _fontRuns.AsSpan(0, 1);
        }
        for (int k = RunAt(from); k < Count && Starts[k] < to; k++)
        {
            int f = Formats[k], end = Math.Min(End(k), to) - from;
            if (n > 0 && _fontRuns[n - 1].Font == _fonts[f] && _fontRuns[n - 1].Size == _sizes[f])
            {
                _fontRuns[n - 1] = _fontRuns[n - 1] with { End = end };
                continue;
            }
            if (n == _fontRuns.Length)
            {
                Array.Resize(ref _fontRuns, n * 2);
            }

            _fontRuns[n++] = new FontRun(end, _fonts[f], _sizes[f]);
        }
        return _fontRuns.AsSpan(0, n);
    }

    /// <summary>Each format's paint, its colour (or <paramref name="color"/>, the editor's) filled in.</summary>
    public ReadOnlySpan<RunPaint> Paints(Rgba color)
    {
        for (int n = 0; n < _resolved; n++)
        {
            _paints[n] = _paints[n] with { Color = _table[n].Color ?? color };
        }

        return _paints.AsSpan(0, _resolved);
    }

    /// <summary>
    /// Where each of <paramref name="lines"/> sits: as tall as its formats need above the baseline plus what
    /// they need below it, one under the other. A line's closing line break counts only when it is all the
    /// line holds (an empty paragraph keeps the height of its own format).
    /// </summary>
    public ReadOnlySpan<LineBox> Boxes(ReadOnlySpan<TextLine> lines, ReadOnlySpan<char> text)
    {
        if (!BoxesStale && _boxCount == lines.Length)
        {
            return _boxes.AsSpan(0, _boxCount);
        }

        if (_boxes.Length < lines.Length)
        {
            _boxes = new LineBox[Math.Max(lines.Length, _boxes.Length * 2)];
        }

        float top = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            int a = lines[i].TextStart, b = lines[i].TextEnd;
            if (b - a > 1 && TextLayout.IsHardBreak(text[b - 1]))
            {
                b--;
            }

            float above = 0, below = 0;
            if (b > a && Count > 0)
            {
                for (int k = RunAt(a); k < Count && Starts[k] < b; k++)
                {
                    int f = Formats[k];
                    above = MathF.Max(above, _above[f]);
                    below = MathF.Max(below, _below[f]);
                }
            }
            else
            {
                int f = Typing >= 0 ? Typing : a > 0 ? FormatAt(a - 1) : 0;
                above = _above[f];
                below = _below[f];
            }
            _boxes[i] = new LineBox(top, above + below, above);
            top += above + below;
        }
        _boxCount = lines.Length;
        BoxesStale = false;
        return _boxes.AsSpan(0, _boxCount);
    }
}

/// <summary>
/// Enumerates a rich text editor's runs, from <see cref="TextFormatting.Runs"/>: each stretch of text in one format, in
/// order.
/// </summary>
public ref struct FormatRunEnumerator
{
    readonly RichText _rich;
    int _at;

    internal FormatRunEnumerator(RichText rich)
    {
        _rich = rich;
        _at = -1;
    }

    /// <summary>Gets the run at the enumerator's position.</summary>
    /// <value>The current run.</value>
    public readonly FormatRun Current
    {
        get
        {
            int start = _rich.Starts[_at];
            return new FormatRun(start, _rich.End(_at) - start, _rich.FormatOf(_rich.Formats[_at]));
        }
    }

    /// <summary>Moves to the next run.</summary>
    /// <returns><see langword="true"/> if there is another run; <see langword="false"/> past the last.</returns>
    public bool MoveNext() => ++_at < _rich.Count;

    /// <summary>
    /// Returns the enumerator itself, so that it can be used in a <see langword="foreach"/> statement.
    /// </summary>
    /// <returns>This enumerator.</returns>
    public readonly FormatRunEnumerator GetEnumerator() => this;
}

/// <summary>Represents the formatting commands of a rich text area, from <see cref="Node.Formatting"/>.</summary>
/// <param name="Editor">The rich text area the commands act on.</param>
/// <remarks>
/// Each command acts on the selection and is one undo step; with nothing selected, it sets the format of the text typed
/// next at the caret, until the caret moves.
/// </remarks>
public readonly record struct TextFormatting(Node Editor)
{
    /// <summary>Clears <paramref name="flags"/> if all the selection has them, and sets them otherwise.</summary>
    /// <param name="flags">The marks to toggle: bold, italic and so on.</param>
    public void Toggle(FormatFlags flags) => Set(flags, !Has(flags));

    /// <summary>Sets or clears <paramref name="flags"/> on the selection.</summary>
    /// <param name="flags">The marks to set or clear.</param>
    /// <param name="on"><see langword="true"/> to set them; <see langword="false"/> to clear them.</param>
    public void Set(FormatFlags flags, bool on) =>
        Editor.Store.ApplyFormat(Editor, on ? new FormatChange(Set: flags) : new FormatChange(Clear: flags));

    /// <summary>Sets the font size.</summary>
    /// <param name="size">The size, in logical pixels; 0 for the editor's own.</param>
    public void SetSize(float size) => Editor.Store.ApplyFormat(Editor, new FormatChange(SetsSize: true, Size: Math.Max(0, size)));

    /// <summary>Sets the text colour.</summary>
    /// <param name="color">The colour; <see langword="null"/> for the editor's own.</param>
    public void SetColor(Rgba? color) => Editor.Store.ApplyFormat(Editor, new FormatChange(SetsColor: true, Color: color));

    /// <summary>Sets the font family.</summary>
    /// <param name="family">The family; <see langword="null"/> for the editor's own.</param>
    public void SetFamily(FontFamily? family) => Editor.Store.ApplyFormat(Editor, new FormatChange(SetsFamily: true, Family: family));

    /// <summary>Puts the text back in the editor's own format.</summary>
    public void Clear() => Editor.Store.ApplyFormat(Editor, new FormatChange(
        Clear: FormatFlags.Bold | FormatFlags.Italic | FormatFlags.Underline | FormatFlags.Strikethrough,
        SetsSize: true, SetsColor: true, SetsFamily: true));

    /// <summary>
    /// Returns whether every character selected has <paramref name="flags"/>; with nothing selected, whether typing
    /// would.
    /// </summary>
    /// <param name="flags">The marks to test.</param>
    /// <returns><see langword="true"/> if all of the selection carries <paramref name="flags"/>; otherwise,
    /// <see langword="false"/>.</returns>
    /// <remarks>A toolbar reads it for the state of its buttons.</remarks>
    public bool Has(FormatFlags flags) => Editor.Store.SelectionHasFormat(Editor, flags);

    /// <summary>Returns the format of character <paramref name="index"/>.</summary>
    /// <param name="index">The character's index.</param>
    /// <returns>The character's format.</returns>
    public TextFormat At(int index) => Editor.Store.FormatAt(Editor, index);

    /// <summary>Gets the format text typed at the caret now takes.</summary>
    /// <value>The format of the next typed text.</value>
    public TextFormat Typing => Editor.Store.TypingFormat(Editor);

    /// <summary>Gets the runs of text in one format, in order.</summary>
    /// <value>An enumerator over the runs. Read them before the next edit.</value>
    public FormatRunEnumerator Runs => new(Editor.Store.RichOf(Editor));

    /// <inheritdoc />
    /// <remarks>
    /// The text names the editor the formats belong to, and leaves out <see cref="Runs"/>, an enumerator that a
    /// record's own text would box.
    /// </remarks>
    public override string ToString() => "TextFormatting of " + Editor.ToString();

    /// <summary>Replaces the text and its formats.</summary>
    /// <param name="text">The new text.</param>
    /// <param name="runs">The formats, applied in order over the new text; text they leave out keeps the editor's own
    /// format.</param>
    /// <remarks>The caret goes to the end and the history starts over.</remarks>
    public void SetText(ReadOnlySpan<char> text, ReadOnlySpan<FormatRun> runs) => Editor.Store.SetRichText(Editor, text, runs);
}
