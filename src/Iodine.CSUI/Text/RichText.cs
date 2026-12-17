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

/// <summary>
/// A change to formats: flags to set and clear, and the size, colour and family to put in place; or an app's own
/// function from a format to the one that replaces it.
/// </summary>
internal readonly record struct FormatChange(
    FormatFlags Set = FormatFlags.None, FormatFlags Clear = FormatFlags.None,
    bool SetsSize = false, float Size = 0, bool SetsColor = false, Rgba? Color = null, bool SetsFamily = false, FontFamily? Family = null,
    Func<TextFormat, TextFormat>? By = null)
{
    public TextFormat Apply(in TextFormat f)
    {
        if (By is { } by)
        {
            var now = by(f);
            return now with { Size = Math.Max(0, now.Size) };
        }

        return new(
            (f.Flags & ~Clear) | Set,
            SetsSize ? Size : f.Size,
            SetsColor ? Color : f.Color,
            SetsFamily ? Family : f.Family);
    }

    /// <summary>Whether text shapes differently (and so may be wider) in one format than in another, not only paints so.</summary>
    public static bool Reshapes(in TextFormat was, in TextFormat now) =>
        ((was.Flags ^ now.Flags) & (FormatFlags.Bold | FormatFlags.Italic)) != 0 || was.Size != now.Size || was.Family != now.Family;
}

/// <summary>
/// A rich text editor's formats: its characters split into runs, each in one format. The runs are kept as
/// two arrays (where each starts, and its format's number), so an edit rewrites a few numbers and makes no
/// objects. Formats are numbered in a table the editor keeps: number 0 is its own text style. Neighbouring
/// runs always differ; an empty text has none.
/// </summary>
internal sealed class RichText : MixedText
{
    /// <summary>The format the next typed text takes, set by a command with nothing selected; -1 to take it from the text at the caret.</summary>
    public int Typing = -1;

    TextFormat[] _table = new TextFormat[4];
    int _tableCount = 1;
    readonly Dictionary<TextFormat, int> _numbers = new() { [default] = 0 };

    int _resolved;
    TextSystem? _text;
    TextStyle _style;
    bool _hasStyle;

    int[] _starts2 = new int[4], _formats2 = new int[4];
    public FormatSpan[] Before = new FormatSpan[4], After = new FormatSpan[4];

    public RichText(int length) => Reset(length);

    public int FormatCount => _tableCount;
    public TextFormat FormatOf(int number) => _table[number];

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
            Array.Resize(ref _table, n * 2);
        }

        _table[n] = format;
        _numbers.Add(format, n);
        if (_hasStyle)
        {
            ResolveFrom(n);
        }

        return n;
    }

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
    /// Returns how many spans each holds, or 0 for each if nothing changed, and whether the text shapes differently.
    /// </summary>
    public (int Before, int After, bool Reshapes) Apply(int start, int end, in FormatChange change)
    {
        int before = Spans(start, end, ref Before);
        if (After.Length < before)
        {
            After = new FormatSpan[Before.Length];
        }

        bool changed = false, reshapes = false;
        int after = 0;
        for (int i = 0; i < before; i++)
        {
            var s = Before[i];
            int to = Number(change.Apply(_table[s.Format]));
            changed |= to != s.Format;
            reshapes |= FormatChange.Reshapes(in _table[s.Format], in _table[to]);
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
            return default;
        }

        Replace(start, end, After.AsSpan(0, after));
        return (before, after, reshapes);
    }

    /// <inheritdoc />
    /// <remarks>It resolves every format against the editor's text style.</remarks>
    public override bool Resolve(in TextStyle style, TextSystem text)
    {
        bool reshape = !_hasStyle || _text != text || style.Family != _style.Family || style.Weight != _style.Weight
            || style.Italic != _style.Italic || style.FontSize != _style.FontSize || style.LineHeight != _style.LineHeight
            || style.LetterSpacing != _style.LetterSpacing || style.Features != _style.Features
            || style.Larger != _style.Larger || style.FixedSize != _style.FixedSize;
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
        Put(n, _text!, _style with
        {
            Family = f.Family ?? _style.Family,
            Weight = weight,
            Italic = _style.Italic || f.Has(FormatFlags.Italic),
            FontSize = f.Size > 0 ? f.Size : _style.FontSize,
        });
        _resolved = Math.Max(_resolved, n + 1);
    }

    /// <inheritdoc />
    protected override int EmptyFormat(int index) => Typing >= 0 ? Typing : index > 0 ? FormatAt(index - 1) : 0;

    /// <inheritdoc />
    public override ReadOnlySpan<RunPaint> Paints(in TextStyle style)
    {
        for (int n = 0; n < _resolved; n++)
        {
            Paint(n, _table[n].Color ?? style.Color, style.Underline || _table[n].Has(FormatFlags.Underline),
                style.Strikethrough || _table[n].Has(FormatFlags.Strikethrough));
        }

        return Painted(_resolved);
    }
}

/// <summary>
/// Enumerates a rich text editor's runs, from <see cref="TextFormatting.Runs"/>: each stretch of text in one format, in
/// order.
/// </summary>
public ref struct FormatRunEnumerator
{
    readonly RichText _rich;
    readonly int _composeStart, _composeLength;
    int _at;

    internal FormatRunEnumerator(RichText rich, int composeStart, int composeLength)
    {
        _rich = rich;
        _composeStart = composeStart;
        _composeLength = composeLength;
        _at = -1;
    }

    /// <summary>Gets the run at the enumerator's position.</summary>
    /// <value>The current run.</value>
    public readonly FormatRun Current
    {
        get
        {
            int start = Told(_rich.Starts[_at]);
            return new FormatRun(start, Told(_rich.End(_at)) - start, _rich.FormatOf(_rich.Formats[_at]));
        }
    }

    /// <summary>Moves to the next run.</summary>
    /// <returns><see langword="true"/> if there is another run; <see langword="false"/> past the last.</returns>
    public bool MoveNext()
    {
        while (++_at < _rich.Count)
        {
            if (_composeLength == 0 || Told(_rich.End(_at)) > Told(_rich.Starts[_at]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>An offset into the characters the editor shows, as one into its text.</summary>
    readonly int Told(int index) => index <= _composeStart ? index : Math.Max(_composeStart, index - _composeLength);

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

    /// <summary>Changes several things about the format at once, as one undo step.</summary>
    /// <param name="change">
    /// Computes the new format of a stretch of text from its format now. It is called once for each stretch of the
    /// selection in one format, and must not change the editor.
    /// </param>
    /// <remarks>
    /// <code>
    /// editor.Formatting.Change(static f => f with { Size = 24, Flags = f.Flags | FormatFlags.Bold });
    /// </code>
    /// </remarks>
    public void Change(Func<TextFormat, TextFormat> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        Editor.Store.ApplyFormat(Editor, new FormatChange(By: change));
    }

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
    /// <remarks>
    /// A toolbar reads it for the state of its buttons: a binding that reads a format runs again when the selection, the
    /// text or the formats change.
    /// </remarks>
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
    /// <remarks>They cover the area's text, without what an input method is composing in it.</remarks>
    public FormatRunEnumerator Runs => Editor.Store.RunsOf(Editor);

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
