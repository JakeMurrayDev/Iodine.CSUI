using System.Runtime.InteropServices;
using System.Text;

using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

/// <summary>Represents a place between two characters in lines of text.</summary>
/// <param name="Line">The index of the line.</param>
/// <param name="Column">The offset in the line, in UTF-16 code units.</param>
public readonly record struct LinePosition(int Line, int Column) : IComparable<LinePosition>
{
    /// <inheritdoc />
    public int CompareTo(LinePosition other) => Line != other.Line ? Line.CompareTo(other.Line) : Column.CompareTo(other.Column);

    /// <summary>Returns a value indicating whether one position comes before another.</summary>
    /// <param name="left">The first position.</param>
    /// <param name="right">The second position.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> comes first; otherwise, <see langword="false"/>.</returns>
    public static bool operator <(LinePosition left, LinePosition right) => left.CompareTo(right) < 0;

    /// <summary>Returns a value indicating whether one position comes after another.</summary>
    /// <param name="left">The first position.</param>
    /// <param name="right">The second position.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> comes last; otherwise, <see langword="false"/>.</returns>
    public static bool operator >(LinePosition left, LinePosition right) => left.CompareTo(right) > 0;

    /// <summary>Returns a value indicating whether one position comes before another or is the same.</summary>
    /// <param name="left">The first position.</param>
    /// <param name="right">The second position.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> doesn't come last; otherwise, <see langword="false"/>.</returns>
    public static bool operator <=(LinePosition left, LinePosition right) => left.CompareTo(right) <= 0;

    /// <summary>Returns a value indicating whether one position comes after another or is the same.</summary>
    /// <param name="left">The first position.</param>
    /// <param name="right">The second position.</param>
    /// <returns><see langword="true"/> if <paramref name="left"/> doesn't come first; otherwise, <see langword="false"/>.</returns>
    public static bool operator >=(LinePosition left, LinePosition right) => left.CompareTo(right) >= 0;
}

/// <summary>
/// Selects and copies text across many text nodes, one for each line of a text: a log, a chat, a file or its diff.
/// </summary>
/// <remarks>
/// The lines scroll in one view, which takes focus and hears the pointer and the keys. A press puts the selection down, a
/// drag extends it and scrolls the view past its edges, a second press takes a word and a third the line. Shift with a
/// press extends it. A finger scrolls the view instead.
/// <para>
/// The view takes its keys itself, so an app binds none of them: <see cref="ModifierKeys.Primary"/> with A selects every
/// line and with C copies, as <see cref="Edit.SelectAll"/> and <see cref="Edit.Copy"/> from a menu do. Shift extends the
/// selection with Left and Right by a character, with Up and Down by a line, and with Home and End to the ends of the
/// line. Every other key goes on to the view's own handlers and the app's.
/// </para>
/// <para>
/// The selection is kept as positions, not nodes, so it reaches over the rows a <see cref="VirtualList{T}"/> hasn't made.
/// It stays when the view loses focus, drawn paler.
/// </para>
/// </remarks>
public sealed class LineSelection
{
    readonly Func<int> _count;
    readonly Func<int, string> _text;
    readonly List<LineEntry> _lines = [];
    readonly Signal<LinePosition> _anchor = UI.Signal(default(LinePosition)), _caret = UI.Signal(default(LinePosition));
    readonly Signal<bool> _focused = UI.Signal(false);
    Node _view;
    Point _pointer;
    FrameCallback? _scrolling;
    bool _dragging;

    /// <summary>Initializes a new instance of the <see cref="LineSelection"/> class.</summary>
    /// <param name="count">How many lines there are.</param>
    /// <param name="text">The text of a line, as its node shows it.</param>
    public LineSelection(Func<int> count, Func<int, string> text) => (_count, _text) = (count, text);

    /// <summary>Gets or initializes what copies part of a line, for lines that show something else than what they stand for, as one whose tabs are drawn as spaces.</summary>
    /// <value>Given a line, and the start and the end of what is selected in it, the text to copy; <see langword="null"/> to copy what is shown.</value>
    public Func<int, int, int, string>? CopyLine { get; init; }

    /// <summary>Gets or initializes the color drawn behind what is selected.</summary>
    /// <value>A color of the theme: its selection color unless set.</value>
    public Func<Theme, Rgba> Highlight { get; init; } = static t => t.Selection;

    /// <summary>Gets or sets the list the lines are rows of, which scrolls to a line the keys move to.</summary>
    /// <value>The list, or <see langword="null"/> when every line has its node.</value>
    public IListLayout? Layout { get; set; }

    /// <summary>Gets where the selection was put down.</summary>
    /// <remarks>Read in a binding, it follows the selection.</remarks>
    /// <value>The end of the selection that stays as it is extended.</value>
    public LinePosition Anchor => _anchor.Value;

    /// <summary>Gets where the selection was extended to.</summary>
    /// <remarks>Read in a binding, it follows the selection.</remarks>
    /// <value>The end of the selection that moves.</value>
    public LinePosition Caret => _caret.Value;

    /// <summary>Gets a value indicating whether nothing is selected.</summary>
    /// <remarks>Read in a binding, it follows the selection.</remarks>
    /// <value><see langword="true"/> if both ends are in the same place; otherwise, <see langword="false"/>.</value>
    public bool IsEmpty => _anchor.Value == _caret.Value;

    /// <summary>Gets the first place of the selection.</summary>
    /// <remarks>Read in a binding, it follows the selection.</remarks>
    /// <value>Whichever of <see cref="Anchor"/> and <see cref="Caret"/> comes first.</value>
    public LinePosition Start => Anchor <= Caret ? Anchor : Caret;

    /// <summary>Gets the last place of the selection.</summary>
    /// <remarks>Read in a binding, it follows the selection.</remarks>
    /// <value>Whichever of <see cref="Anchor"/> and <see cref="Caret"/> comes last.</value>
    public LinePosition End => Anchor <= Caret ? Caret : Anchor;

    /// <summary>Makes a node the view the lines scroll in.</summary>
    /// <param name="view">The node: a scroll view, or a <see cref="VirtualList{T}"/>'s.</param>
    /// <returns>The same node.</returns>
    /// <remarks>
    /// The view becomes focusable, with no focus ring, and keeps the role it has: assistive technology hears a
    /// <see cref="Role.Group"/>, and a <see cref="Role.ScrollView"/> once the view has scrolled, or from the start on
    /// Android. Name it with <see cref="NodeExtensions.Label(Node, string)"/>.
    /// </remarks>
    public Node Root(Node view)
    {
        _view = view;
        return view.Focusable().FocusRing(false).Cursor(CursorStyle.Text)
            .OnMouseDown(Press)
            .OnPan(Drag)
            .OnKeyDown(KeyDown)
            .OnFocus(on => _focused.Value = on)
            .OnAction<Edit.SelectAll>(_ => SelectAll())
            .OnAction<Edit.Copy>(_ => Copy());
    }

    /// <summary>Makes a text node show a line, with what is selected of it marked.</summary>
    /// <param name="text">The text node. Its box is marked to its far edge where the selection goes on to the next line.</param>
    /// <param name="line">The index of the line it shows, read as a signal.</param>
    /// <returns>The same node.</returns>
    public Node Line(Node text, Func<int> line) => Line(text, line, static () => false);

    /// <summary>Makes a text node in a virtual list's row show the row's line, with what is selected of it marked.</summary>
    /// <typeparam name="T">The type of the list's items.</typeparam>
    /// <param name="text">The text node. Its box is marked to its far edge where the selection goes on to the next line.</param>
    /// <param name="row">The row, whose index is the line's.</param>
    /// <returns>The same node.</returns>
    public Node Line<T>(Node text, VirtualRow<T> row)
        where T : notnull => Line(text, () => row.Index, () => row.Parked);

    Node Line(Node text, Func<int> line, Func<bool> parked)
    {
        var entry = new LineEntry(text, line, parked);
        _lines.Add(entry);
        UI.OnCleanup(() => _lines.Remove(entry));
        UI.Effect(() => Mark(entry));
        return text;
    }

    void Mark(LineEntry entry)
    {
        int line = entry.Line();
        var (start, end) = (Start, End);
        var color = Highlight(Themes.Current);
        if (!_focused.Value)
        {
            color = color with { A = color.A * 0.5f };
        }

        if (start == end || line < start.Line || line > end.Line)
        {
            entry.Text.Store.MarkText(entry.Text, 0, 0, false, default);
            return;
        }

        entry.Text.Store.MarkText(entry.Text, line == start.Line ? start.Column : 0, line == end.Line ? end.Column : int.MaxValue, line < end.Line, color);
    }

    /// <summary>Selects what lies between two places.</summary>
    /// <param name="anchor">The end that stays as the selection is extended.</param>
    /// <param name="caret">The end that moves.</param>
    public void Select(LinePosition anchor, LinePosition caret)
    {
        using var _ = Reactive.BatchScope();
        _anchor.Value = anchor;
        _caret.Value = caret;
    }

    /// <summary>Selects every line.</summary>
    public void SelectAll()
    {
        int last = UI.Untrack(_count) - 1;
        if (last >= 0)
        {
            Select(default, new LinePosition(last, LengthOf(last)));
        }
    }

    /// <summary>Selects nothing. An app calls it when the lines are replaced by others.</summary>
    public void Clear() => Select(default, default);

    /// <summary>Returns what is selected, its lines parted by line breaks.</summary>
    /// <returns>The text, empty when nothing is selected.</returns>
    public string GetText()
    {
        using var _ = UI.UntrackScope();
        var (start, end) = (Start, End);
        if (start == end)
        {
            return "";
        }

        var text = new StringBuilder();
        int last = Math.Min(end.Line, _count() - 1);
        for (int line = start.Line; line <= last; line++)
        {
            string shown = _text(line);
            int from = line == start.Line ? Math.Min(start.Column, shown.Length) : 0;
            int to = line == end.Line ? Math.Min(end.Column, shown.Length) : shown.Length;
            text.Append(CopyLine is { } copy ? copy(line, from, to) : shown.AsSpan(from, to - from));
            if (line < last)
            {
                text.Append('\n');
            }
        }

        return text.ToString();
    }

    /// <summary>Puts what is selected on the clipboard. With nothing selected, what is there stays.</summary>
    /// <returns><see langword="true"/> if there was something to copy; otherwise, <see langword="false"/>.</returns>
    public bool Copy()
    {
        if (UI.Untrack(() => IsEmpty) || _view.Store.WindowOf(_view) is not { } window)
        {
            return false;
        }

        window.Clipboard.SetText(GetText());
        return true;
    }

    int LengthOf(int line) => _text(line).Length;

    void Press(MouseDownEvent e)
    {
        if (PlatformConventions.Current.Touches(e.Pointer))
        {
            return;
        }

        _dragging = false;
        if (e.Button != MouseButton.Left || At(e.Position) is not { } hit)
        {
            return;
        }

        _pointer = e.Position;
        _dragging = e.ClickCount == 1;
        var at = hit.At;
        if (e.ClickCount == 1)
        {
            Select(e.Modifiers.Has(Modifiers.Shift) ? _anchor.Peek() : at, at);
            return;
        }

        var text = hit.Entry.Text.Store.TextChars(hit.Entry.Text.Id);
        var (from, to) = e.ClickCount == 2 ? TextBoundaries.WordAt(text, at.Column) : (0, text.Length);
        Select(at with { Column = from }, at with { Column = to });
    }

    /// <summary>A drag extends what the press began. A finger's is left to scroll the view.</summary>
    bool Drag(PanEvent e)
    {
        if (e.Phase == PanPhase.Began && (!_dragging || PlatformConventions.Current.Touches(e.Pointer)))
        {
            return false;
        }

        if (e.Phase is not (PanPhase.Began or PanPhase.Changed))
        {
            _dragging = false;
            StopScrolling();
            return true;
        }

        _pointer = e.Position;
        Extend();
        if (Beyond() != 0)
        {
            _scrolling ??= UI.EveryFrame(ScrollOn);
        }

        return true;
    }

    void Extend()
    {
        if (At(_pointer) is { } hit)
        {
            _caret.Value = hit.At;
        }
    }

    /// <summary>How far above the view the pointer is, as less than 0, or below it.</summary>
    float Beyond()
    {
        var box = _view.Store.WindowBoundsOf(_view.Id).Box;
        return _pointer.Y < box.Y ? _pointer.Y - box.Y : Math.Max(0, _pointer.Y - box.Bottom);
    }

    /// <summary>Scrolls while the pointer is dragged past an edge, faster the farther it is, and takes the selection along.</summary>
    void ScrollOn(TimeSpan elapsed)
    {
        float beyond = _dragging && _view.IsAlive ? Beyond() : 0;
        if (beyond == 0)
        {
            StopScrolling();
            return;
        }

        var offset = _view.ScrollOffset;
        _view.ScrollOffset = offset with { Y = offset.Y + (beyond * 12 * (float)Math.Min(elapsed.TotalSeconds, 0.1)) };
        Extend();
    }

    void StopScrolling()
    {
        _scrolling?.Dispose();
        _scrolling = null;
    }

    /// <summary>The place nearest a point in the window, on the line that shows there or, past the lines, the nearest one.</summary>
    (LineEntry Entry, LinePosition At)? At(Point point)
    {
        var store = _view.Store;
        var view = store.WindowBoundsOf(_view.Id).Box;
        point = point with { Y = Math.Clamp(point.Y, view.Y, Math.Max(view.Y, view.Bottom - 1)) };
        LineEntry? nearest = null;
        float distance = float.MaxValue;
        foreach (var entry in CollectionsMarshal.AsSpan(_lines))
        {
            if (!entry.Text.IsAlive || entry.Parked())
            {
                continue;
            }

            var box = store.WindowBoundsOf(entry.Text.Id).Box;
            float away = point.Y < box.Y ? box.Y - point.Y : Math.Max(0, point.Y - box.Bottom);
            if (box.Height > 0 && away < distance)
            {
                (nearest, distance) = (entry, away);
            }
        }

        if (nearest is null)
        {
            return null;
        }

        var shown = store.WindowBoundsOf(nearest.Text.Id).Box;
        var inside = point with { Y = Math.Clamp(point.Y, shown.Y, Math.Max(shown.Y, shown.Bottom - 0.5f)) };
        return (nearest, new LinePosition(UI.Untrack(nearest.Line), store.ParagraphIndexAt(nearest.Text.Id, inside)));
    }

    bool KeyDown(KeyDownEvent k)
    {
        if (k.Modifiers.Has(ModifierKeys.Primary) && !k.Modifiers.Has(Modifiers.Shift))
        {
            switch (k.Key)
            {
                case Key.A:
                    SelectAll();
                    return true;
                case Key.C:
                    return Copy();
            }

            return false;
        }

        if (k.Modifiers != Modifiers.Shift || UI.Untrack(_count) is not (> 0 and var count))
        {
            return false;
        }

        var at = _caret.Peek();
        int line = Math.Min(at.Line, count - 1);
        string text = _text(line);
        int column = Math.Min(at.Column, text.Length);
        LinePosition? to = k.Key switch
        {
            Key.Left when column > 0 => new LinePosition(line, TextBoundaries.PreviousGrapheme(text, column)),
            Key.Left when line > 0 => new LinePosition(line - 1, LengthOf(line - 1)),
            Key.Right when column < text.Length => new LinePosition(line, TextBoundaries.NextGrapheme(text, column)),
            Key.Right when line < count - 1 => new LinePosition(line + 1, 0),
            Key.Up when line > 0 => new LinePosition(line - 1, Math.Min(at.Column, LengthOf(line - 1))),
            Key.Up => default(LinePosition),
            Key.Down when line < count - 1 => new LinePosition(line + 1, Math.Min(at.Column, LengthOf(line + 1))),
            Key.Down => new LinePosition(line, text.Length),
            Key.Home => new LinePosition(line, 0),
            Key.End => new LinePosition(line, text.Length),
            _ => null,
        };
        if (to is not { } moved)
        {
            return k.Key is Key.Left or Key.Right;
        }

        _caret.Value = moved;
        Layout?.ScrollToIndex(moved.Line);
        return true;
    }

    sealed class LineEntry(Node text, Func<int> line, Func<bool> parked)
    {
        public readonly Node Text = text;
        public readonly Func<int> Line = line;
        public readonly Func<bool> Parked = parked;
    }
}

/// <summary>What <see cref="LineSelection"/> marks of a text node.</summary>
internal readonly record struct TextMark(int Start, int End, bool GoesOn, Rgba Color);

internal sealed partial class UiStore
{
    readonly Dictionary<int, TextMark> _marks = new();

    internal SignalWindow? WindowOf(Node node) => _windows.GetValueOrDefault(RootOf(Check(node)));

    /// <summary>Marks part of a text node, and with <paramref name="goesOn"/> its box from there to its far edge; nothing when the part is empty and doesn't go on.</summary>
    internal void MarkText(Node text, int start, int end, bool goesOn, Rgba color)
    {
        int id = Check(text);
        if ((Ui[id].Flags & UiFlags.Text) == 0)
        {
            ThrowNotText();
        }

        var mark = new TextMark(start, end, goesOn, color);
        bool had = _marks.TryGetValue(id, out var was);
        if (start >= end && !goesOn)
        {
            if (had)
            {
                _marks.Remove(id);
                InvalidatePaint(id);
            }
        }
        else if (!had || was != mark)
        {
            _marks[id] = mark;
            InvalidatePaint(id);
        }
    }

    /// <summary>A mark fills its node's box from top to bottom, so that marks on lines one under another touch.</summary>
    void PaintMark(int id, ref TextRun run, in ParagraphView view, float boxWidth, TextAlign align, Point origin, Point content, Scene scene, in Bounds mask, float scale)
    {
        if (!_marks.TryGetValue(id, out var mark))
        {
            return;
        }

        int start = Math.Min(mark.Start, run.Length), end = Math.Min(mark.End, run.Length);
        if (view.Lines.Length != 1)
        {
            PaintRange(ref run, view, boxWidth, align, content, start, end, mark.Color, scene, mask, scale);
            return;
        }

        ref readonly var line = ref view.Lines[0];
        bool rightToLeft = (run.BaseLevel & 1) != 0;
        float x0 = TextLayout.CaretX(view.Text, view.Glyphs, run.Width, line, run.BaseLevel, start);
        float x1 = TextLayout.CaretX(view.Text, view.Glyphs, run.Width, line, run.BaseLevel, end);
        float shift = content.X + TextLayout.AlignOffset(line, boxWidth, align, run.BaseLevel);
        float left = shift + MathF.Min(x0, x1), right = shift + MathF.Max(x0, x1);
        if (mark.GoesOn)
        {
            (left, right) = rightToLeft ? (MathF.Min(left, content.X), right) : (left, MathF.Max(right, content.X + boxWidth));
        }

        if (right > left)
        {
            scene.InsertQuad(new QuadPrim
            {
                Bounds = new Bounds(left, origin.Y, right - left, Tree.Box(id).Height).Scale(scale),
                ContentMask = mask,
                Background = mark.Color,
            });
        }
    }
}
