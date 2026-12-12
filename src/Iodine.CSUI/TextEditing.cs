using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

/// <summary>
/// Colours of a text field or text area. A field made without them takes <see cref="FromTheme"/> of the theme
/// where it is built, and follows it; one given them keeps them.
/// </summary>
public readonly record struct TextFieldColors(Rgba Background, Rgba Border, Rgba FocusBorder, Rgba Selection, Rgba Caret, Rgba Placeholder)
{
    /// <summary>
    /// A field's colours in <paramref name="theme"/>: a raised surface with a strong border, the focus colour when
    /// focused, the theme's selection, a caret in the text colour and a muted placeholder.
    /// </summary>
    public static TextFieldColors FromTheme(Theme theme) => new(
        Background: theme.SurfaceRaised, Border: theme.BorderStrong, FocusBorder: theme.Focus,
        Selection: theme.Selection, Caret: theme.Text, Placeholder: theme.TextMuted);
}

/// <summary>
/// A text editor's state, kept in the store's editor table under the editor's id: the caret, the other end
/// of the selection, how far the text is scrolled, the input method's text in progress, and the undo
/// history. The text itself is the line's: a text node, the editor's first child, whose characters live in
/// the arena. A text field's line stays on one line and scrolls sideways; a text area's wraps and scrolls
/// down.
/// </summary>
internal struct EditorState
{
    public int Line;                // the text node holding the characters
    public int Placeholder;         // a text node shown while the line is empty, or 0
    public int Caret, Anchor;       // UTF-16 offsets; the selection runs between them
    public float ScrollX, ScrollY;  // the line is drawn this far left and up
    public float GoalX;             // the x kept while moving up and down through lines; NaN when none
    public bool Dragging;           // a press that began in the editor is held: moving extends the selection
    public bool Multiline;          // a text area
    public bool PassesUpDown;       // a one-line field that leaves Up and Down (unmodified) to its key handlers: a stepper
    public FieldKeyFilter? Passes;  // keys it leaves to its key handlers and the nodes around it, asked first (PassKeys)
    public FieldEditFilter? Filter; // asked before each edit, which it can refuse (FilterEdits)
    public bool Upstream;           // at a soft line break, the caret shows at the end of the line above
    public bool FollowCaret;        // the next paint scrolls a text area to the caret
    public int ComposeStart;        // the input method's text in progress is [ComposeStart, +ComposeLength); -1 when none
    public int ComposeLength;
    public int ComposeMarkStart, ComposeMarkLength;   // the part of it the input method marks (the clause it converts)
    // The selection a field's filter kept when composing began over it: taken out of the line while the text in progress
    // shows in its place, and put back, selected, when the composition ends, so its result replaces it as one edit.
    public char[]? Held;
    public int HeldStart, HeldLength;
    public TextFieldColors Colors;
    public Signal<string>? Value;   // two-way binding: set on every edit (one string each)
    public Action<ReadOnlySpan<char>>? Changed;   // told of every edit, with the characters in place (no string)
    public UndoHistory? History;    // made at the first edit
    public RichText? Rich;          // a rich text area's formats; null for plain text

    public readonly int SelectionStart => Math.Min(Caret, Anchor);
    public readonly int SelectionEnd => Math.Max(Caret, Anchor);
    public readonly bool HasSelection => Caret != Anchor;
    public readonly bool Composing => ComposeStart >= 0;
}

/// <summary>
/// Whether a text field leaves <paramref name="key"/> to its key handlers and the nodes around it, given its selection
/// (<paramref name="anchor"/> to <paramref name="caret"/>, UTF-16 offsets) and its text's <paramref name="length"/>.
/// </summary>
public delegate bool FieldKeyFilter(in KeyDownEvent key, int anchor, int caret, int length);

/// <summary>Where an edit to a text field came from.</summary>
public enum EditSource : byte
{
    /// <summary>Text typed at the caret (or over the selection), an input method's result included, and Enter in a text area.</summary>
    Typing,
    /// <summary>Backspace or Delete, of characters, words or lines, or of the selection.</summary>
    Erasing,
    /// <summary>The selection cut to the clipboard.</summary>
    Cut,
    /// <summary>Text pasted from the clipboard.</summary>
    Paste,
    /// <summary>An input method's text: the selection it replaces as it begins, or its text kept when focus leaves.</summary>
    Composition,
    /// <summary>Assistive technology setting the field's value.</summary>
    Assistive,
    /// <summary>Undo taking an edit back.</summary>
    Undo,
    /// <summary>Redo making an undone edit again.</summary>
    Redo,
}

/// <summary>
/// Whether a text field takes an edit: characters [<paramref name="start"/>, <paramref name="end"/>) of its
/// <paramref name="text"/> replaced by <paramref name="insert"/>, from <paramref name="source"/>. Return false to
/// refuse it: the text, the caret and the selection stay as they are, and the field's listeners hear nothing. The
/// spans are valid only during the call.
/// </summary>
public delegate bool FieldEditFilter(ReadOnlySpan<char> text, int start, int end, ReadOnlySpan<char> insert, EditSource source);

/// <summary>Where an editor's caret is, in its line node's coordinates, and how far the line is scrolled.</summary>
internal readonly record struct EditorGeometry(float CaretX, float CaretY, float LineHeight, float ScrollX, float ScrollY);

internal sealed partial class UiStore
{
    readonly Dictionary<int, EditorState> _editors = new();

    internal ref EditorState EditorRef(int id) => ref CollectionsMarshal.GetValueRefOrNullRef(_editors, id);

    internal Node NewField(ReadOnlySpan<char> text, string? placeholder, TextFieldColors? given)
    {
        var colors = given ?? ThemeFieldColors();
        var line = NewText(text).FlexNone().NoWrap();   // keeps its full width: the field clips and scrolls it
        var box = NewNode()
            .FlexRow().ItemsCenter().W(240).Px(8).Py(6)
            .Bg(colors.Background).Border(1).BorderColor(colors.Border).Rounded(6).OverflowHidden();
        AddChild(box, line);
        int ph = 0;
        if (placeholder != null)
        {
            var p = NewText(placeholder).FlexNone().NoWrap().TextColor(colors.Placeholder).Hidden(!text.IsEmpty);
            AddChild(box, p);
            ph = p.Id;
        }
        return Editor(box, line, ph, text.Length, colors, multiline: false, followTheme: given == null);
    }

    internal Node NewTextArea(ReadOnlySpan<char> text, string? placeholder, TextFieldColors? given, int rows)
    {
        var colors = given ?? ThemeFieldColors();
        // The column stretches the line across the area, where it wraps; FlexNone keeps all its lines'
        // height, and the area clips and scrolls them.
        var line = NewText(text).FlexNone();
        var box = NewNode()
            .FlexCol().W(320).H(Math.Max(1, rows) * TextStyle.Default.LineBoxHeight + 2 * 6 + 2).Px(8).Py(6)
            .Bg(colors.Background).Border(1).BorderColor(colors.Border).Rounded(6).OverflowHidden();
        AddChild(box, line);
        int ph = 0;
        if (placeholder != null)
        {
            // Over the empty line, where its first line would be.
            var p = NewText(placeholder).Absolute().Left(8).Top(6).Right(8).TextColor(colors.Placeholder).Hidden(!text.IsEmpty);
            AddChild(box, p);
            ph = p.Id;
        }
        return Editor(box, line, ph, text.Length, colors, multiline: true, followTheme: given == null);
    }

    static TextFieldColors ThemeFieldColors() => TextFieldColors.FromTheme(Reactive.Untrack(static () => Themes.Current));

    Node Editor(Node box, Node line, int placeholder, int caret, in TextFieldColors colors, bool multiline, bool followTheme)
    {
        GainHandler(box.Id, UiFlags.Focusable);
        Ui[box.Id].Flags |= UiFlags.Editor;
        _editors.Add(box.Id, new EditorState
        {
            Line = line.Id,
            Placeholder = placeholder,
            Caret = caret,
            Anchor = caret,
            Colors = colors,
            Multiline = multiline,
            GoalX = float.NaN,
            ComposeStart = -1,
            FollowCaret = true,
        });
        // A binding, so a provided theme reaches it as it reaches .Bg(t => …). Its first run finds the colours in place.
        if (followTheme)
        {
            Reactive.Bind(box, static () => Themes.Current, static (n, theme) => n.Store.RethemeField(n.Id, theme));
        }

        return box;
    }

    /// <summary>
    /// The theme of a field that follows it changed. Every colour the field set itself takes the new theme's; a
    /// background or border the app set on the field stays.
    /// </summary>
    internal void RethemeField(int box, Theme theme)
    {
        ref var ed = ref EditorRef(box);
        var was = ed.Colors;
        var next = TextFieldColors.FromTheme(theme);
        if (was == next)
        {
            return;
        }

        ed.Colors = next;
        bool focused = (Ui[box].Flags & UiFlags.Focused) != 0;
        int placeholder = ed.Placeholder;
        var flags = Ui[box].Flags;
        if ((flags & UiFlags.StateStyled) != 0)
        {
            ref var b = ref BaseStyle(box);
            if (b.Background == was.Background)
            {
                b.Background = next.Background;
            }
        }
        else if ((flags & UiFlags.OwnBackground) == 0 && Tree.StyleOf(box).Background == was.Background)
        {
            Tree.MutableStyle(box).Background = next.Background;
            Tree.ReshareStyle(box);
            InvalidateBox(box);
        }
        var node = NodeOf(box);
        var border = (Ui[box].Flags & UiFlags.StateStyled) != 0 ? _states[box].Base.BorderColor : Tree.StyleOf(box).BorderColor;
        if (border == (focused ? was.FocusBorder : was.Border))
        {
            SetBorderColor(node, focused ? next.FocusBorder : next.Border);
        }

        if (placeholder != 0)
        {
            SetTextColor(NodeOf(placeholder), next.Placeholder);
        }

        InvalidatePaint(box);   // the selection and the caret
    }

    internal void BindField(Node box, Signal<string>? value, Action<ReadOnlySpan<char>>? changed)
    {
        ref var ed = ref FieldOf(box);
        if (value != null)
        {
            ed.Value = value;
        }

        if (changed != null)
        {
            ed.Changed = changed;
        }
    }

    ref EditorState FieldOf(Node box)
    {
        ref var ed = ref EditorRef(Check(box));
        if (Unsafe.IsNullRef(ref ed))
        {
            throw new InvalidOperationException("Iodine: Not a text field.");
        }

        return ref ed;
    }

    internal (int Anchor, int Caret) SelectionOf(Node box)
    {
        if ((Ui[Check(box)].Flags & UiFlags.Selectable) != 0)
        {
            return TextSelectionOf(box);
        }

        ref var ed = ref FieldOf(box);
        return (ed.Anchor, ed.Caret);
    }

    internal void SetSelection(Node box, int anchor, int caret)
    {
        if ((Ui[Check(box)].Flags & UiFlags.Selectable) != 0) { SelectText(box, anchor, caret); return; }
        ref var ed = ref FieldOf(box);
        var text = LineChars(ed.Line);
        ed.History?.Close();
        Placed(ref ed, TextBoundaries.Floor(text, Math.Clamp(caret, 0, text.Length)), TextBoundaries.Floor(text, Math.Clamp(anchor, 0, text.Length)));
        InvalidatePaint(box.Id);
    }

    internal bool CanUndo(Node box) => FieldOf(box).History is { CanUndo: true };
    internal bool CanRedo(Node box) => FieldOf(box).History is { CanRedo: true };

    ReadOnlySpan<char> LineChars(int line)
    {
        ref readonly var run = ref Runs[Tree.Payload(line)];
        return Arena.Chars.AsSpan(run.Offset, run.Length);
    }

    /// <summary>Set an editor's text from outside (code or a binding): the caret goes to the end, and the history starts over. Edits are not reported back.</summary>
    void SetFieldText(int box, ReadOnlySpan<char> value)
    {
        ref var ed = ref EditorRef(box);
        if (LineChars(ed.Line).SequenceEqual(value) && !ed.Composing)
        {
            return;
        }

        ed.ComposeStart = -1;
        ed.HeldLength = 0;
        ed.History?.Clear();
        SetTextOf(ed.Line, value);
        if (ed.Rich is { } rich)
        {
            rich.Reset(value.Length);
            NoteFormats(ed.Line, 0, value.Length, reshape: true);
        }
        Placed(ref ed, value.Length, value.Length);
        var signal = ed.Value;
        int placeholder = ed.Placeholder;
        if (placeholder != 0)
        {
            SetHidden(NodeOf(placeholder), !value.IsEmpty);
        }

        InvalidatePaint(box);
        if (signal != null && !signal.Peek().AsSpan().SequenceEqual(value))
        {
            signal.Set(value.ToString());
        }
    }

    /// <summary>
    /// Replace [start, end) of the line's characters with <paramref name="insert"/>, and nothing else: no caret,
    /// history or listeners. In rich text the new characters take the formats of <paramref name="spans"/>, or
    /// with none, the format typing there takes.
    /// </summary>
    void SpliceLine(int line, int start, int end, ReadOnlySpan<char> insert, ReadOnlySpan<FormatSpan> spans = default)
    {
        var chars = LineChars(line);
        var rich = RichOfLine(line);
        var typed = rich != null && spans.IsEmpty ? new FormatSpan(insert.Length, rich.InsertFormat(chars, start, end)) : default;
        int length = start + insert.Length + (chars.Length - end);
        int at = _scratchLength;
        ScratchReserve(length);
        var composed = _scratch.AsSpan(at, length);
        chars[..start].CopyTo(composed);
        insert.CopyTo(composed[start..]);
        chars[end..].CopyTo(composed[(start + insert.Length)..]);
        _scratchLength += length;
        try { SetTextOf(line, composed); }
        finally { _scratchLength = at; }
        if (rich != null)
        {
            rich.Replace(start, end, spans.IsEmpty ? new ReadOnlySpan<FormatSpan>(in typed) : spans);
            // The same characters in new formats leave the text as it was: shaping must still hear of them.
            NoteFormats(line, start, start + insert.Length, reshape: true);
        }
    }

    /// <summary>Replace [start, end) of the editor's text with <paramref name="insert"/>, recorded for undo, leaving the caret after it.</summary>
    /// <summary>Replace [start, end) with insert, unless the field's filter refuses it. True when the text changed.</summary>
    bool Replace(int box, int start, int end, ReadOnlySpan<char> insert, EditKind kind, EditSource source, ReadOnlySpan<FormatSpan> spans = default)
    {
        if (start == end && insert.IsEmpty)
        {
            return false;   // nothing to do: a paste of only control characters
        }
        // The filter is outside code: it may change the editor table, so the editor is looked up after it.
        if (EditorRef(box).Filter is { } filter && !filter(LineChars(EditorRef(box).Line), start, end, insert, source))
        {
            return false;
        }

        ref var ed = ref EditorRef(box);
        var history = ed.History ??= new UndoHistory();
        var chars = LineChars(ed.Line);
        if (ed.Rich is not { } rich)
        {
            history.Record(start, chars[start..end], insert, ed.Caret, ed.Anchor, kind);
        }
        else
        {
            int before = rich.Spans(start, end, ref rich.Before);
            if (spans.IsEmpty && !insert.IsEmpty)
            {
                rich.After[0] = new FormatSpan(insert.Length, rich.InsertFormat(chars, start, end));
                spans = rich.After.AsSpan(0, 1);
            }
            history.Record(start, chars[start..end], insert, ed.Caret, ed.Anchor, kind, rich.Before.AsSpan(0, before), spans);
        }
        SpliceLine(ed.Line, start, end, insert, spans);
        Placed(ref ed, start + insert.Length, start + insert.Length);
        Edited(box);
        return true;
    }

    /// <summary>The caret and anchor moved somewhere new: forget the column kept for moving up and down, and show the caret.</summary>
    void Placed(ref EditorState ed, int caret, int anchor, bool upstream = false)
    {
        ForgetTyping(ref ed);
        ed.Caret = caret;
        ed.Anchor = anchor;
        ed.Upstream = upstream;
        ed.GoalX = float.NaN;
        ed.FollowCaret = true;
    }

    /// <summary>After an edit: show or hide the placeholder, repaint, and tell the editor's listeners.</summary>
    void Edited(int box)
    {
        ref var ed = ref EditorRef(box);
        var signal = ed.Value;
        var changed = ed.Changed;
        int line = ed.Line, placeholder = ed.Placeholder, lineGen = Tree.Generation(line);
        int length = Runs[Tree.Payload(line)].Length;
        if (placeholder != 0)
        {
            SetHidden(NodeOf(placeholder), length > 0);
        }

        InvalidatePaint(box);
        // Listeners are outside code: they may add editors (moving the table under any ref) or free this one.
        changed?.Invoke(LineChars(line));
        if (signal != null && Tree.IsLive(line, lineGen))
        {
            var now = LineChars(line);
            if (!signal.Peek().AsSpan().SequenceEqual(now))
            {
                signal.Set(now.ToString());
            }
        }
    }

    void MoveCaret(int box, int to, bool extend, bool upstream = false, float goalX = float.NaN)
    {
        ref var ed = ref EditorRef(box);
        ed.History?.Close();
        ForgetTyping(ref ed);
        bool bare = !extend && !ed.HasSelection && ed.ComposeStart < 0;   // no selection before or after: only the caret moves
        ed.Caret = to;
        if (!extend)
        {
            ed.Anchor = to;
        }

        ed.Upstream = upstream;
        ed.GoalX = goalX;
        ed.FollowCaret = true;
        if (bare)
        {
            CaretMoved(box);
        }
        else
        {
            InvalidatePaint(box);
        }
    }

    /// <summary>
    /// An editor whose caret moved with nothing else to show: its window moves the caret's quad in place, or
    /// repaints if it cannot (see <c>SignalWindow.MoveCaretInPlace</c>).
    /// </summary>
    internal Node MovedCaret;

    void CaretMoved(int box)
    {
        // One is kept: another editor's move waiting still (in another window) falls back to a repaint.
        if (MovedCaret.IsAlive && MovedCaret.Id != box)
        {
            InvalidatePaint(MovedCaret.Id);
        }

        MovedCaret = NodeOf(box);
    }

    // ---------------------------------------------------------------- keys

    /// <summary>A key pressed in a focused editor. Returns false for keys it leaves to others (Escape, Tab, unknown shortcuts; Enter in a field).</summary>
    internal bool EditorKeyDown(int box, in KeyDownEvent k, IClipboard clipboard)
    {
        ref var ed = ref EditorRef(box);
        // While an input method composes, the keys are its own: they edit what it composes.
        if (ed.Composing)
        {
            return true;
        }

        var text = LineChars(ed.Line);
        if (ed.Passes is { } passes && passes(k, ed.Anchor, ed.Caret, text.Length))
        {
            return false;
        }

        var m = k.Modifiers;
        bool shift = (m & Modifiers.Shift) != 0, multi = ed.Multiline;
        if (ed.PassesUpDown && k.Key is Key.Up or Key.Down && (m & ~(Modifiers.Shift | Modifiers.Alt)) == 0)
        {
            return false;
        }

        int caret = ed.Caret, lo = ed.SelectionStart, hi = ed.SelectionEnd;
        switch (k.Key)
        {
            case Key.Left when multi && m.Has(ModifierKeys.Line):
                MoveCaret(box, VisualLineOf(box, caret, ed.Upstream).TextStart, shift);
                return true;
            case Key.Right when multi && m.Has(ModifierKeys.Line):
            case Key.End when multi && !m.Has(ModifierKeys.Primary):
                LineEnd(box, shift);
                return true;
            case Key.Home when multi && !m.Has(ModifierKeys.Primary):
                MoveCaret(box, VisualLineOf(box, caret, ed.Upstream).TextStart, shift);
                return true;
            case Key.Left:
                MoveCaret(box,
                    m.Has(ModifierKeys.Line) ? 0
                    : m.Has(ModifierKeys.Word) ? TextBoundaries.PreviousWordStart(text, caret)
                    : lo != hi && !shift ? lo
                    : TextBoundaries.PreviousGrapheme(text, caret), shift);
                return true;
            case Key.Right:
                MoveCaret(box,
                    m.Has(ModifierKeys.Line) ? text.Length
                    : m.Has(ModifierKeys.Word) ? TextBoundaries.NextWordEnd(text, caret)
                    : lo != hi && !shift ? hi
                    : TextBoundaries.NextGrapheme(text, caret), shift);
                return true;
            case Key.Up or Key.Down when multi && !m.Has(ModifierKeys.Line):
                {
                    bool up = k.Key == Key.Up;
                    if (m.Has(ModifierKeys.Word))
                    {
                        // To the start of this paragraph (or the one before, from its start), or the end of this one (or the next).
                        int to = up ? ParagraphStart(text, caret > 0 && caret == ParagraphStart(text, caret) ? caret - 1 : caret)
                                    : ParagraphEnd(text, caret < text.Length && caret == ParagraphEnd(text, caret) ? caret + 1 : caret);
                        MoveCaret(box, to, shift);
                    }
                    else
                    {
                        VerticalMove(box, up ? -1 : 1, shift);
                    }

                    return true;
                }
            case Key.PageUp or Key.PageDown when multi:
                VerticalMove(box, (k.Key == Key.PageUp ? -1 : 1) * Math.Max(1, VisibleRows(box) - 1), shift);
                return true;
            case Key.Home or Key.Up or Key.PageUp:
                MoveCaret(box, 0, shift);
                return true;
            case Key.End or Key.Down or Key.PageDown:
                MoveCaret(box, text.Length, shift);
                return true;
            case Key.Enter when multi && !m.Has(ModifierKeys.Primary):
                Replace(box, lo, hi, "\n", EditKind.Typing, EditSource.Typing);
                return true;
            case Key.Backspace:
                if (lo != hi)
                {
                    Replace(box, lo, hi, default, EditKind.Other, EditSource.Erasing);
                }
                else if (caret > 0)
                {
                    Replace(box,
                        m.Has(ModifierKeys.Line) ? (multi ? VisualLineOf(box, caret, ed.Upstream).TextStart is var s && s < caret ? s : ParagraphStart(text, caret - 1) : 0)
                        : m.Has(ModifierKeys.Word) ? TextBoundaries.PreviousWordStart(text, caret)
                        : TextBoundaries.PreviousGrapheme(text, caret), caret, default, EditKind.Backspace, EditSource.Erasing);
                }

                return true;
            case Key.Delete:
                if (lo != hi)
                {
                    Replace(box, lo, hi, default, EditKind.Other, EditSource.Erasing);
                }
                else if (caret < text.Length)
                {
                    Replace(box, caret,
                        m.Has(ModifierKeys.Word) ? TextBoundaries.NextWordEnd(text, caret)
                        : TextBoundaries.NextGrapheme(text, caret), default, EditKind.Delete, EditSource.Erasing);
                }

                return true;
        }
        if (!m.Has(ModifierKeys.Primary))
        {
            return false;
        }

        switch (k.Key)
        {
            case Key.Home or Key.Up:
                MoveCaret(box, 0, shift);
                return true;
            case Key.End or Key.Down:
                MoveCaret(box, text.Length, shift);
                return true;
            case Key.A:
                ed.History?.Close();
                ForgetTyping(ref ed);
                ed.Anchor = 0;
                ed.Caret = text.Length;
                ed.Upstream = false;
                ed.GoalX = float.NaN;
                InvalidatePaint(box);
                return true;
            case Key.C:
                if (lo != hi)
                {
                    Copy(box, lo, hi, clipboard);
                }

                return true;
            case Key.X:
                if (lo != hi)
                {
                    Copy(box, lo, hi, clipboard);
                    Replace(box, lo, hi, default, EditKind.Other, EditSource.Cut);
                }
                return true;
            case Key.V:
                if (clipboard.GetText() is { Length: > 0 } pasted)
                {
                    Insert(box, pasted, EditKind.Other, EditSource.Paste, PastedFormats(box, pasted));
                }

                return true;
            case Key.B when ed.Rich != null:
                ToggleFormat(box, FormatFlags.Bold);
                return true;
            case Key.I when ed.Rich != null:
                ToggleFormat(box, FormatFlags.Italic);
                return true;
            case Key.U when ed.Rich != null:
                ToggleFormat(box, FormatFlags.Underline);
                return true;
            case Key.Z:
                if (shift)
                {
                    Redo(box);
                }
                else
                {
                    Undo(box);
                }

                return true;
            case Key.Y when !OperatingSystem.IsMacOS():
                Redo(box);
                return true;
        }
        return false;
    }

    /// <summary>
    /// Type text over the selection. A field is one line: line breaks and tabs become spaces. A text area
    /// keeps tabs and makes every line break a line feed. Other control characters are dropped.
    /// </summary>
    internal void Insert(int box, ReadOnlySpan<char> s, EditKind kind = EditKind.Typing, EditSource source = EditSource.Typing, ReadOnlySpan<FormatSpan> spans = default)
    {
        bool multi = EditorRef(box).Multiline;
        int at = _scratchLength;
        ScratchReserve(s.Length);
        int n = 0;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\r')
            {
                if (multi && !(i + 1 < s.Length && s[i + 1] == '\n'))
                {
                    _scratch[at + n++] = '\n';
                }
            }
            else if (c is '\n' or '\t' or '\u2028' or '\u2029')
            {
                _scratch[at + n++] = multi ? (c == '\t' ? '\t' : '\n') : ' ';
            }
            else if (!char.IsControl(c))
            {
                _scratch[at + n++] = c;
            }
        }
        _scratchLength += n;
        try
        {
            ref var ed = ref EditorRef(box);
            // Formats fit the text only if nothing was taken out of it.
            Replace(box, ed.SelectionStart, ed.SelectionEnd, _scratch.AsSpan(at, n), kind, source, n == s.Length ? spans : default);
        }
        finally { _scratchLength = at; }
    }

    internal bool EditorTextInput(int box, in TextInputEvent t)
    {
        Span<char> buffer = stackalloc char[2];
        int n = t.Text.EncodeToUtf16(buffer);
        if (char.IsControl(buffer[0]))
        {
            return false;
        }
        // Text arriving while an input method composes is its result: the text in progress gives way to it.
        EndComposition(box);
        Insert(box, buffer[..n]);
        return true;
    }

    // ---------------------------------------------------------------- undo

    void Undo(int box)
    {
        ref var ed = ref EditorRef(box);
        if (ed.History is not { CanUndo: true } history)
        {
            return;
        }

        var e = history.Undo();
        if (e.FormatOnly)
        {
            int count = history.CopyRemovedSpans(e, ref ed.Rich!.Before);
            Reformat(box, e, ed.Rich.Before.AsSpan(0, count));
            return;
        }
        var rich = ed.Rich;
        int spans = rich != null ? history.CopyRemovedSpans(e, ref rich.Before) : 0;
        int at = _scratchLength;
        ScratchReserve(e.Removed);
        var removed = _scratch.AsSpan(at, e.Removed);
        history.CopyRemoved(e, removed);
        _scratchLength += e.Removed;
        if (ed.Filter is { } filter && !filter(LineChars(ed.Line), e.Start, e.Start + e.Inserted, removed, EditSource.Undo))
        {
            _scratchLength = at;
            ed = ref EditorRef(box);   // the filter is outside code
            ed.History?.Redo();        // refused: the step stays to undo
            return;
        }
        ed = ref EditorRef(box);
        try { SpliceLine(ed.Line, e.Start, e.Start + e.Inserted, removed, rich != null ? rich.Before.AsSpan(0, spans) : default); }
        finally { _scratchLength = at; }
        int length = Runs[Tree.Payload(ed.Line)].Length;
        Placed(ref ed, Math.Min(e.CaretBefore, length), Math.Min(e.AnchorBefore, length));
        Edited(box);
    }

    void Redo(int box)
    {
        ref var ed = ref EditorRef(box);
        if (ed.History is not { CanRedo: true } history)
        {
            return;
        }

        var e = history.Redo();
        if (e.FormatOnly)
        {
            Reformat(box, e, history.InsertedSpansOf(e));
            return;
        }
        if (ed.Filter is { } filter && !filter(LineChars(ed.Line), e.Start, e.Start + e.Removed, history.InsertedOf(e), EditSource.Redo))
        {
            history.Undo();   // refused: the step stays to redo
            return;
        }
        ed = ref EditorRef(box);   // the filter is outside code
        SpliceLine(ed.Line, e.Start, e.Start + e.Removed, history.InsertedOf(e), history.InsertedSpansOf(e));
        Placed(ref ed, e.Start + e.Inserted, e.Start + e.Inserted);
        Edited(box);
    }

    // ---------------------------------------------------------------- input method

    /// <summary>
    /// The input method's text in progress. It is shown in place of the selection, underlined, and is not
    /// the editor's text yet: listeners hear nothing, and undo skips it, until the input method commits
    /// (a <see cref="TextInputEvent"/>). Empty text ends the composition.
    /// </summary>
    internal bool EditorComposition(int box, in CompositionEvent c)
    {
        ref var ed = ref EditorRef(box);
        var text = c.Text.AsSpan();
        if (!ed.Composing)
        {
            if (text.IsEmpty)
            {
                return true;
            }
            // Composing replaces the selection, as typing would. A filter that refuses keeps it: it is set aside while the
            // text in progress shows in its place, and comes back selected for the result to replace, or if it is dropped.
            if (ed.HasSelection)
            {
                int from = ed.SelectionStart, to = ed.SelectionEnd;
                bool replaced = Replace(box, from, to, default, EditKind.Other, EditSource.Composition);
                ed = ref EditorRef(box);
                if (!replaced && ed.Rich is null && ed.SelectionStart == from && ed.SelectionEnd == to)
                {
                    int length = to - from;
                    if (ed.Held is null || ed.Held.Length < length)
                    {
                        ed.Held = new char[Math.Max(length, 8)];
                    }

                    LineChars(ed.Line)[from..to].CopyTo(ed.Held);
                    (ed.HeldStart, ed.HeldLength) = (from, length);
                    SpliceLine(ed.Line, from, to, default);
                    Placed(ref ed, from, from);
                }
            }
            ed = ref EditorRef(box);
            ed.History?.Close();
            ed.ComposeStart = ed.Caret;
            ed.ComposeLength = 0;
        }
        int start = ed.ComposeStart;
        if (text.IsEmpty)
        {
            EndComposition(box);
        }
        else
        {
            SpliceLine(ed.Line, start, start + ed.ComposeLength, text);
            ed.ComposeLength = text.Length;
            ed.ComposeMarkStart = Math.Clamp(c.SelectionStart, 0, text.Length);
            ed.ComposeMarkLength = Math.Clamp(c.SelectionLength, 0, text.Length - ed.ComposeMarkStart);
            int caret = start + ed.ComposeMarkStart;
            Placed(ref ed, caret, caret);
        }
        if (ed.Placeholder != 0)
        {
            SetHidden(NodeOf(ed.Placeholder), Runs[Tree.Payload(ed.Line)].Length > 0);
        }

        InvalidatePaint(box);
        return true;
    }

    /// <summary>
    /// Take away the text in progress, if any, leaving the caret where it began, or the selection it began over when a
    /// filter kept that.
    /// </summary>
    void EndComposition(int box)
    {
        ref var ed = ref EditorRef(box);
        if (!ed.Composing)
        {
            return;
        }

        int start = ed.ComposeStart;
        SpliceLine(ed.Line, start, start + ed.ComposeLength, default);
        ed.ComposeStart = -1;
        ed.ComposeLength = ed.ComposeMarkStart = ed.ComposeMarkLength = 0;
        if (ed.HeldLength > 0)
        {
            int at = ed.HeldStart, length = ed.HeldLength;
            ed.HeldLength = 0;
            SpliceLine(ed.Line, at, at, ed.Held.AsSpan(0, length));
            ed = ref EditorRef(box);
            Placed(ref ed, at + length, at);
        }
        else
        {
            Placed(ref ed, start, start);
        }
    }

    /// <summary>Losing focus while composing keeps what was composed, as typed text.</summary>
    void CommitComposition(int box)
    {
        ref var ed = ref EditorRef(box);
        if (!ed.Composing)
        {
            return;
        }

        int start = ed.ComposeStart, length = ed.ComposeLength;
        int at = _scratchLength;
        ScratchReserve(length);
        LineChars(ed.Line).Slice(start, length).CopyTo(_scratch.AsSpan(at));
        _scratchLength += length;
        try
        {
            EndComposition(box);
            Insert(box, _scratch.AsSpan(at, length), EditKind.Other, EditSource.Composition);
        }
        finally { _scratchLength = at; }
    }

    // ---------------------------------------------------------------- pointer

    /// <summary>A press in the editor: place the caret (or extend the selection), select a word on a double click, the line or paragraph on a triple.</summary>
    internal void EditorPointerDown(int box, Point at, int clickCount, bool extend)
    {
        if (EditorRef(box).Composing)
        {
            CommitComposition(box);
        }

        var (i, upstream) = IndexAt(box, at);
        ref var ed = ref EditorRef(box);
        ed.History?.Close();
        var text = LineChars(ed.Line);
        if (clickCount == 2) { var (a, c) = TextBoundaries.WordAt(text, i); Placed(ref ed, c, a); }
        else if (clickCount >= 3)
        {
            var (a, c) = ed.Multiline ? (ParagraphStart(text, i), ParagraphEnd(text, i)) : (0, text.Length);
            Placed(ref ed, c, a);
        }
        else
        {
            Placed(ref ed, i, extend ? ed.Anchor : i, upstream);
        }

        ed.Dragging = clickCount == 1;
        InvalidatePaint(box);
    }

    internal void EditorPointerMove(int box, Point at)
    {
        if (!EditorRef(box).Dragging)
        {
            return;
        }

        var (i, upstream) = IndexAt(box, at);
        ref var ed = ref EditorRef(box);
        if (i == ed.Caret && upstream == ed.Upstream)
        {
            return;
        }

        Placed(ref ed, i, ed.Anchor, upstream);
        InvalidatePaint(box);
    }

    internal void EditorPointerUp(int box) => EditorRef(box).Dragging = false;

    internal void FocusChanged(int id, bool focused)
    {
        ref var ui = ref Ui[id];
        if (focused)
        {
            ui.Flags |= UiFlags.Focused;
        }
        else
        {
            ui.Flags &= ~UiFlags.Focused;
        }

        if ((ui.Flags & UiFlags.Editor) != 0)
        {
            if (!focused)
            {
                CommitComposition(id);
            }

            ref var ed = ref EditorRef(id);
            if (!focused)
            {
                ed.Dragging = false;
            }

            ed.History?.Close();
            ed.FollowCaret = true;
            var border = focused ? ed.Colors.FocusBorder : ed.Colors.Border;
            SetBorderColor(NodeOf(id), border);
            InvalidatePaint(id);   // caret and selection show only while focused
        }
        if ((ui.Flags & UiFlags.Selectable) != 0)
        {
            SelectableFocusChanged(id, focused);
        }

        ref var h = ref InputOf(id);
        if (!Unsafe.IsNullRef(ref h))
        {
            h.Focus?.Invoke(focused);
        }
    }

    /// <summary>Scroll a text area by a wheel's delta. Returns whether it moved.</summary>
    internal bool EditorScroll(int box, Point delta)
    {
        ref var ed = ref EditorRef(box);
        if (!ed.Multiline)
        {
            return false;
        }

        ref var run = ref EditorRun(ed.Line);
        TextLine single = default;
        float content = Paragraph(ref run, ref single).Height(run.LineHeight);
        float max = MathF.Max(0, content - VisibleHeight(box));
        float y = Math.Clamp(ed.ScrollY - delta.Y, 0, max);
        if (y == ed.ScrollY)
        {
            return false;
        }

        ed.ScrollY = y;
        ed.FollowCaret = false;
        InvalidatePaint(box);
        return true;
    }

    // ---------------------------------------------------------------- lines

    /// <summary>The editor's line node, shaped and, for a text area, broken at its width. Input can arrive before the first frame after an edit, so it may shape now.</summary>
    ref TextRun EditorRun(int line)
    {
        ref var run = ref Shaped(line, Tree.Payload(line));
        Wrap(ref run, Tree.Box(line).Width);
        return ref run;
    }

    /// <summary>The line the caret at <paramref name="index"/> shows on: at a soft break, the one above when <paramref name="upstream"/>.</summary>
    static int CaretLine(ReadOnlySpan<TextLine> lines, int index, bool upstream)
    {
        int i = TextLayout.LineOf(lines, index);
        if (upstream && i > 0 && index == lines[i].TextStart && lines[i - 1].TextEnd == index)
        {
            i--;
        }

        return i;
    }

    TextLine VisualLineOf(int box, int index, bool upstream)
    {
        ref var run = ref EditorRun(EditorRef(box).Line);
        TextLine single = default;
        var view = Paragraph(ref run, ref single);
        return view.Lines[CaretLine(view.Lines, index, upstream)];
    }

    /// <summary>To the end of the caret's line: before its line break, or past its trailing spaces at a soft break.</summary>
    void LineEnd(int box, bool extend)
    {
        ref var ed = ref EditorRef(box);
        var text = LineChars(ed.Line);
        var line = VisualLineOf(box, ed.Caret, ed.Upstream);
        int end = line.TextEnd;
        bool hard = end > line.TextStart && TextLayout.IsHardBreak(text[end - 1]);
        if (hard)
        {
            end = end >= 2 && text[end - 1] == '\n' && text[end - 2] == '\r' ? end - 2 : end - 1;
        }

        MoveCaret(box, end, extend, upstream: !hard && end < text.Length);
    }

    /// <summary>Move the caret <paramref name="lines"/> visual lines up (negative) or down, keeping its column.</summary>
    void VerticalMove(int box, int lines, bool extend)
    {
        ref var ed = ref EditorRef(box);
        ref var run = ref EditorRun(ed.Line);
        TextLine single = default;
        var view = Paragraph(ref run, ref single);
        int from = CaretLine(view.Lines, ed.Caret, ed.Upstream);
        float x = float.IsNaN(ed.GoalX)
            ? TextLayout.AlignOffset(view.Lines[from], run.WrapWidth, TextAlign.Start, run.BaseLevel)
              + TextLayout.CaretX(view.Text, view.Glyphs, run.Width, view.Lines[from], run.BaseLevel, ed.Caret)
            : ed.GoalX;
        int to = from + lines;
        if (to < 0) { MoveCaret(box, 0, extend, goalX: x); return; }
        if (to >= view.Lines.Length) { MoveCaret(box, view.Text.Length, extend, goalX: x); return; }
        var line = view.Lines[to];
        float local = x - TextLayout.AlignOffset(line, run.WrapWidth, TextAlign.Start, run.BaseLevel);
        int index = TextLayout.HitTest(view.Text, view.Glyphs, run.Width, line, run.BaseLevel, local);
        bool upstream = index == line.TextEnd && to + 1 < view.Lines.Length && view.Lines[to + 1].TextStart == index;
        MoveCaret(box, index, extend, upstream, x);
    }

    float VisibleHeight(int box)
    {
        ref readonly var st = ref Tree.StyleOf(box);
        return Tree.Box(box).Height - st.Padding.Vertical - st.BorderWidths.Vertical;
    }

    int VisibleRows(int box)
    {
        ref readonly var run = ref Runs[Tree.Payload(EditorRef(box).Line)];
        return run.LineHeight > 0 ? (int)(VisibleHeight(box) / run.LineHeight) : 1;
    }

    static int ParagraphStart(ReadOnlySpan<char> text, int index)
    {
        int i = Math.Clamp(index, 0, text.Length);
        while (i > 0 && !TextLayout.IsHardBreak(text[i - 1]))
        {
            i--;
        }

        return i;
    }

    static int ParagraphEnd(ReadOnlySpan<char> text, int index)
    {
        int i = Math.Clamp(index, 0, text.Length);
        while (i < text.Length && !TextLayout.IsHardBreak(text[i]))
        {
            i++;
        }

        return i;
    }

    // ---------------------------------------------------------------- geometry

    /// <summary>The x of the caret stop before character <paramref name="index"/>, from the start of its line.</summary>
    internal float CaretX(int line, int index)
    {
        ref var run = ref EditorRun(line);
        TextLine single = default;
        var view = Paragraph(ref run, ref single);
        return TextLayout.CaretX(view.Text, view.Glyphs, run.Width, view.Lines[TextLayout.LineOf(view.Lines, index)], run.BaseLevel, index);
    }

    /// <summary>The caret stop nearest window point <paramref name="at"/>, and whether it belongs at the end of the line above a soft break.</summary>
    (int Index, bool Upstream) IndexAt(int box, Point at)
    {
        ref var ed = ref EditorRef(box);
        int lineNode = ed.Line;
        var origin = WindowOrigin(lineNode);
        float x = at.X - origin.X + ed.ScrollX, y = at.Y - origin.Y + ed.ScrollY;
        ref var run = ref EditorRun(lineNode);
        TextLine single = default;
        var view = Paragraph(ref run, ref single);
        int i = ed.Multiline ? view.LineAt(y, run.LineHeight) : 0;
        var line = view.Lines[i];
        float local = x - (ed.Multiline ? TextLayout.AlignOffset(line, run.WrapWidth, TextAlign.Start, run.BaseLevel) : 0);
        int index = TextLayout.HitTest(view.Text, view.Glyphs, run.Width, line, run.BaseLevel, local);
        bool upstream = index == line.TextEnd && i + 1 < view.Lines.Length && view.Lines[i + 1].TextStart == index;
        return (index, upstream);
    }

    /// <summary>
    /// Where to draw an editor's caret, given the size of its visible area, and the scroll that shows it.
    /// A field always keeps the caret in view; a text area scrolls to it after a change of caret or text,
    /// and otherwise stays where the wheel left it. Neither scrolls further than the text needs.
    /// </summary>
    internal EditorGeometry LayoutEditor(int box, float visibleWidth, float visibleHeight, float caretWidth)
    {
        ref var ed = ref EditorRef(box);
        ref var run = ref EditorRun(ed.Line);
        TextLine single = default;
        var view = Paragraph(ref run, ref single);
        int li = CaretLine(view.Lines, ed.Caret, ed.Upstream);
        var line = view.Lines[li];
        float lineHeight = view.LineHeightOf(li, run.LineHeight);
        float caretX = (ed.Multiline ? TextLayout.AlignOffset(line, run.WrapWidth, TextAlign.Start, run.BaseLevel) : 0)
            + TextLayout.CaretX(view.Text, view.Glyphs, run.Width, line, run.BaseLevel, ed.Caret);
        float caretY = view.LineTop(li, run.LineHeight);
        if (ed.Multiline)
        {
            float scroll = ed.ScrollY;
            if (ed.FollowCaret)
            {
                if (caretY + lineHeight - scroll > visibleHeight)
                {
                    scroll = caretY + lineHeight - visibleHeight;
                }

                if (caretY - scroll < 0)
                {
                    scroll = caretY;
                }
            }
            ed.ScrollY = Math.Clamp(scroll, 0, MathF.Max(0, view.Height(run.LineHeight) - visibleHeight));
            ed.ScrollX = 0;
        }
        else
        {
            float scroll = ed.ScrollX;
            if (caretX - scroll > visibleWidth - caretWidth)
            {
                scroll = caretX - visibleWidth + caretWidth;
            }

            if (caretX - scroll < 0)
            {
                scroll = caretX;
            }

            ed.ScrollX = Math.Clamp(scroll, 0, MathF.Max(0, run.Width + caretWidth - visibleWidth));
        }
        ed.FollowCaret = false;
        return new EditorGeometry(caretX, caretY, lineHeight, ed.ScrollX, ed.ScrollY);
    }

    /// <summary>
    /// Highlight [start, end) of an editor's text: a rectangle per line, or with <paramref name="underline"/>
    /// above 0, a bar that thick along the bottom of each line (an input method's text in progress).
    /// <paramref name="origin"/> is where the line node's first line starts, scroll applied.
    /// </summary>
    internal void PaintEditorRange(int box, int start, int end, Rgba color, Point origin, Scene scene, in Bounds mask, float scale, float underline = 0)
    {
        ref var ed = ref EditorRef(box);
        ref var run = ref EditorRun(ed.Line);
        TextLine single = default;
        var view = Paragraph(ref run, ref single);
        float width = ed.Multiline ? run.WrapWidth : 0;
        PaintRange(ref run, view, width, TextAlign.Start, origin, start, end, color, scene, mask, scale, underline);
    }
}
