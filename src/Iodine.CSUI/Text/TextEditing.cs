using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

/// <summary>Represents the colours of a text field or text area.</summary>
/// <param name="Background">The field's background.</param>
/// <param name="Border">The field's border while it doesn't have focus.</param>
/// <param name="FocusBorder">The field's border while it has focus.</param>
/// <param name="Selection">The colour behind selected text.</param>
/// <param name="Caret">The caret's colour.</param>
/// <param name="Placeholder">The placeholder's text colour.</param>
/// <remarks>
/// A field made without them takes <see cref="FromTheme"/> of the theme where it is built, and follows it; one given
/// them keeps them.
/// </remarks>
public readonly record struct TextFieldColors(Rgba Background, Rgba Border, Rgba FocusBorder, Rgba Selection, Rgba Caret, Rgba Placeholder)
{
    /// <summary>Gets or initializes the text's colour.</summary>
    /// <value>The colour, or a transparent one to take the colour of the text around the field. The default is
    /// transparent; <see cref="FromTheme"/> gives the theme's text colour.</value>
    public Rgba Text { get; init; }

    /// <summary>Returns a field's colours in <paramref name="theme"/>.</summary>
    /// <param name="theme">The theme to take the colours from.</param>
    /// <returns>A raised surface with a strong border, the focus colour when focused, the theme's selection, text and a
    /// caret in the text colour and a muted placeholder.</returns>
    public static TextFieldColors FromTheme(Theme theme) => new(
        Background: theme.SurfaceRaised, Border: theme.BorderStrong, FocusBorder: theme.Focus,
        Selection: theme.Selection, Caret: theme.Text, Placeholder: theme.TextMuted) { Text = theme.Text };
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
    public int Line;
    public int TextVersion;
    public int AccessDirtyStart, AccessDirtyEnd, AccessDelta;
    public bool AccessDirty;
    public int Placeholder;
    public int Caret, Anchor;
    public float ScrollX, ScrollY;
    public float GoalX;
    public bool Dragging;
    public bool Multiline;
    public bool PassesUpDown;
    public FieldKeyFilter? Passes;
    public FieldEditFilter? Filter;
    public FieldCompletion? Completes;
    public bool Upstream;
    public bool FollowCaret;
    public bool ShowCaret;
    public int ComposeStart;
    public int ComposeLength;
    public int ComposeMarkStart, ComposeMarkLength;
    public char[]? Held;
    public int HeldStart, HeldLength;
    public Underlined Underlined;
    public TextFieldColors Colors;

    /// <summary>Whether the border shows that the field has focus, and the color it had before, to go back to.</summary>
    public bool BorderLit;
    public Rgba Unlit;
    public FieldDraft? Draft;
    public Signal<string>? Value;
    public Action<ReadOnlySpan<char>>? Changed;
    public UndoHistory? History;
    public RichText? Rich;
    public bool ReadOnly;
    public int MaxLength;
    public SecretText? Secret;
    public TextTraits Traits;

    public readonly int SelectionStart => Math.Min(Caret, Anchor);
    public readonly int SelectionEnd => Math.Max(Caret, Anchor);
    public readonly bool HasSelection => Caret != Anchor;
    public readonly bool Composing => ComposeStart >= 0;
}

/// <summary>A part of an editor's text that an on-screen keyboard works on, drawn underlined, or an empty one.</summary>
internal readonly record struct Underlined(int Start, int End);

/// <summary>
/// Represents a test of whether a text field leaves a key to its key handlers and the nodes around it.
/// </summary>
/// <param name="key">The key pressed.</param>
/// <param name="anchor">The end of the selection that stays put, as a UTF-16 offset.</param>
/// <param name="caret">The caret, the end of the selection that moves, as a UTF-16 offset.</param>
/// <param name="length">The length of the field's text, in UTF-16 code units.</param>
/// <returns><see langword="true"/> to leave the key to the handlers around the field; <see langword="false"/> to let
/// the field handle it.</returns>
public delegate bool FieldKeyFilter(in KeyDownEvent key, int anchor, int caret, int length);

/// <summary>Specifies where an edit to a text field came from.</summary>
public enum EditSource : byte
{
    /// <summary>
    /// Specifies text typed at the caret or over the selection, an input method's result included, and Enter in a text
    /// area.
    /// </summary>
    Typing,
    /// <summary>Specifies Backspace or Delete, of characters, words or lines, or of the selection.</summary>
    Erasing,
    /// <summary>Specifies the selection cut to the clipboard.</summary>
    Cut,
    /// <summary>Specifies text pasted from the clipboard.</summary>
    Paste,
    /// <summary>
    /// Specifies an input method's text: the selection it replaces as it begins, or its text kept when focus leaves.
    /// </summary>
    Composition,
    /// <summary>Specifies assistive technology setting the field's value.</summary>
    Assistive,
    /// <summary>Specifies undo taking an edit back.</summary>
    Undo,
    /// <summary>Specifies redo making an undone edit again.</summary>
    Redo,
}

/// <summary>
/// Represents a test of whether a text field takes an edit: characters <paramref name="start"/> to
/// <paramref name="end"/> of its <paramref name="text"/> replaced by <paramref name="insert"/>, from
/// <paramref name="source"/>.
/// </summary>
/// <param name="text">The field's text before the edit.</param>
/// <param name="start">The index of the first character replaced.</param>
/// <param name="end">The index just past the last character replaced.</param>
/// <param name="insert">The text put in their place.</param>
/// <param name="source">Where the edit came from.</param>
/// <returns><see langword="true"/> to take the edit; <see langword="false"/> to refuse it, leaving the text, the caret
/// and the selection as they are, and the field's listeners hearing nothing.</returns>
/// <remarks>The spans are valid only during the call.</remarks>
public delegate bool FieldEditFilter(ReadOnlySpan<char> text, int start, int end, ReadOnlySpan<char> insert, EditSource source);

/// <summary>Where an editor's caret is, in its line node's coordinates, and how far the line is scrolled.</summary>
internal readonly record struct EditorGeometry(float CaretX, float CaretY, float LineHeight, float ScrollX, float ScrollY);

internal sealed partial class UiStore
{
    readonly Dictionary<int, EditorState> _editors = new();

    internal ref EditorState EditorRef(int id) => ref CollectionsMarshal.GetValueRefOrNullRef(_editors, id);

    /// <summary>Throw if an editor's caret, selection or text in progress reaches past its text.</summary>
    void ValidateEditors()
    {
        foreach (var (id, ed) in _editors)
        {
            int length = Runs[Tree.Payload(ed.Line)].Length;
            if ((uint)ed.Caret > (uint)length || (uint)ed.Anchor > (uint)length)
            {
                throw new InvalidOperationException($"Iodine: text field {id} has its caret at {ed.Caret} and anchor at {ed.Anchor}, past its {length} characters.");
            }

            if (ed.Composing && (ed.ComposeLength < 0 || ed.ComposeStart + ed.ComposeLength > length))
            {
                throw new InvalidOperationException($"Iodine: text field {id} is composing {ed.ComposeLength} characters at {ed.ComposeStart}, past its {length} characters.");
            }
        }
    }

    internal Node NewField(ReadOnlySpan<char> text, string? placeholder, TextFieldColors? given)
    {
        var colors = given ?? ThemeFieldColors();
        var line = NewText(text).FlexNone().NoWrap();
        var box = NewNode()
            .FlexRow().ItemsCenter().Px(8).Py(6)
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

    internal Node NewSecureField(ReadOnlySpan<char> text, string? placeholder, TextFieldColors? given)
    {
        var box = NewField(default, placeholder, given);
        var secret = new SecretText(PlatformConventions.Current.MaskCharacter);
        EditorRef(box.Id).Secret = secret;
        SetSecretText(box.Id, secret, text);
        return box;
    }

    internal Node NewTextArea(ReadOnlySpan<char> text, string? placeholder, TextFieldColors? given, int rows)
    {
        var colors = given ?? ThemeFieldColors();
        var line = NewText(text).FlexNone();
        var box = NewNode()
            .FlexCol().H(() => Math.Max(1, rows) * (TextStyle.Default with { Larger = Preferences.TextScale - 1 }).LineBoxHeight + 2 * 6 + 2).Px(8).Py(6)
            .Bg(colors.Background).Border(1).BorderColor(colors.Border).Rounded(6).OverflowHidden();
        AddChild(box, line);
        int ph = 0;
        if (placeholder != null)
        {
            var p = NewText(placeholder).Absolute().Left(8).Top(6).Right(8).TextColor(colors.Placeholder).Hidden(!text.IsEmpty);
            AddChild(box, p);
            ph = p.Id;
        }
        return Editor(box, line, ph, text.Length, colors, multiline: true, followTheme: given == null);
    }

    static TextFieldColors ThemeFieldColors() => TextFieldColors.FromTheme(Reactive.Untrack(static () => Themes.Current));

    Node Editor(Node box, Node line, int placeholder, int caret, in TextFieldColors colors, bool multiline, bool followTheme)
    {
        if (colors.Text.A > 0)
        {
            box.TextColor(colors.Text);
        }

        Tree.UseNaturalWidth(box.Id);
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
        RethemeText(box, was.Text, next.Text);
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
        if (ed.BorderLit && ed.Unlit == was.Border)
        {
            ed.Unlit = next.Border;
        }

        if (BorderOf(box) == (ed.BorderLit ? was.FocusBorder : was.Border))
        {
            SetBorderColor(node, Declared.BorderColor, ed.BorderLit ? next.FocusBorder : next.Border);
        }

        if (placeholder != 0)
        {
            SetTextColor(NodeOf(placeholder), next.Placeholder);
        }

        InvalidatePaint(box);
    }

    /// <summary>
    /// Show a field's focus by its border, or no more: then it takes back the colour it had, which may be an app's or a skin's,
    /// unless it was given another meanwhile.
    /// </summary>
    void LightBorder(int box, ref EditorState ed, bool focused)
    {
        if (focused)
        {
            if (!ed.BorderLit)
            {
                ed.Unlit = BorderOf(box);
                ed.BorderLit = true;
            }

            SetBorderColor(NodeOf(box), Declared.BorderColor, ed.Colors.FocusBorder);
        }
        else if (ed.BorderLit)
        {
            ed.BorderLit = false;
            if (BorderOf(box) == ed.Colors.FocusBorder)
            {
                SetBorderColor(NodeOf(box), Declared.BorderColor, ed.Unlit);
            }
        }
    }

    /// <summary>The border colour a node was given, apart from its state styles and from where a transition shows it now.</summary>
    Rgba BorderOf(int id)
    {
        if ((Ui[id].Flags & UiFlags.StateStyled) != 0)
        {
            return _states[id].Base.BorderColor;
        }

        if ((Ui[id].Flags & UiFlags.Transitions) != 0)
        {
            BeforeStyleWrite(id);
        }

        return Tree.StyleOf(id).BorderColor;
    }

    /// <summary>Give a field's text the new theme's colour, unless the app gave the field one of its own.</summary>
    void RethemeText(int box, Rgba was, Rgba next)
    {
        if ((Ui[box].Flags & UiFlags.StateStyled) != 0)
        {
            ref var b = ref BaseStyle(box);
            if (b.TextColor == was)
            {
                b.TextColor = next;
            }
        }
        else if ((Ui[box].Flags & UiFlags.OwnTextColor) == 0 && Tree.StyleOf(box).TextColor == was)
        {
            Tree.MutableStyle(box).TextColor = next;
            Tree.ReshareStyle(box);
        }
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
        return !ed.Composing ? (ed.Anchor, ed.Caret)
            : ed.HeldLength > 0 ? (ed.HeldStart, ed.HeldStart + ed.HeldLength)
            : (ed.ComposeStart, ed.ComposeStart);
    }

    internal void SetSelection(Node box, int anchor, int caret)
    {
        if ((Ui[Check(box)].Flags & UiFlags.Selectable) != 0) { SelectText(box, anchor, caret); return; }
        ref var ed = ref FieldOf(box);
        var text = LineChars(ed.Line);
        ed.History?.Close();
        Placed(ref ed, TextBoundaries.Floor(text, Math.Clamp(caret, 0, text.Length)), TextBoundaries.Floor(text, Math.Clamp(anchor, 0, text.Length)));
        ed.ShowCaret = false;
        Tree.MarkMoved(box.Id, MoveMarks.Scrolled);
        InvalidatePaint(box.Id);
    }

    internal bool CanUndo(Node box) => FieldOf(box).History is { CanUndo: true };
    internal bool CanRedo(Node box) => FieldOf(box).History is { CanRedo: true };

    internal ReadOnlySpan<char> LineChars(int line)
    {
        ref readonly var run = ref Runs[Tree.Payload(line)];
        return Arena.Chars.AsSpan(run.Offset, run.Length);
    }

    /// <summary>
    /// Whether an editor's text is <paramref name="value"/> already, whatever an input method has in progress in it.
    /// </summary>
    bool Holds(in EditorState ed, ReadOnlySpan<char> value)
    {
        var shown = LineChars(ed.Line);
        if (!ed.Composing)
        {
            return shown.SequenceEqual(value);
        }

        int start = ed.ComposeStart, held = ed.HeldLength;
        var after = shown[(start + ed.ComposeLength)..];
        return value.Length == start + held + after.Length && value[..start].SequenceEqual(shown[..start])
            && value.Slice(start, held).SequenceEqual(ed.Held.AsSpan(0, held)) && value[(start + held)..].SequenceEqual(after);
    }

    /// <summary>
    /// Set an editor's text from outside (code or a binding): the caret goes to the end, and the history starts over. Edits
    /// are not reported back. The accessible value leaves out text being composed, so setting the field to just what is
    /// being composed changes that value though no character changes.
    /// </summary>
    /// <remarks>
    /// Any value ends what an input method has in progress, but for one: an effect that writes the text the field has already.
    /// That is a binding giving back what was typed just before, or what replacing the selection left as composing began.
    /// </remarks>
    void SetFieldText(int box, ReadOnlySpan<char> value)
    {
        ref var ed = ref EditorRef(box);
        if (ed.Secret is { } secret)
        {
            SetSecretText(box, secret, value);
            return;
        }

        if (Holds(ed, value))
        {
            if (ed.Composing && !Graph.IsFlushing)
            {
                EndComposition(box);
                InvalidatePaint(box);
            }

            return;
        }

        if (ed.Composing)
        {
            Tree.MarkChanged(box);
        }

        ed.ComposeStart = -1;
        ed.HeldLength = 0;
        ed.Underlined = default;
        ed.History?.Clear();
        SetTextOf(ed.Line, value);
        if (ed.Rich is { } rich)
        {
            rich.Reset(value.Length);
            NoteFormats(ed.Line, 0, value.Length, reshape: true);
        }
        Placed(ref ed, value.Length, value.Length);
        ed.ShowCaret = false;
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
            NoteFormats(line, start, start + insert.Length, reshape: true);
        }
    }

    /// <summary>
    /// Replace [start, end) of the editor's text with <paramref name="insert"/>, recorded for undo, unless the field's filter
    /// refuses it. The caret goes after it, or to <paramref name="caret"/> with the rest of it selected. True when the text changed.
    /// </summary>
    bool Replace(int box, int start, int end, ReadOnlySpan<char> insert, EditKind kind, EditSource source, ReadOnlySpan<FormatSpan> spans = default,
        int caret = -1)
    {
        if (start == end && insert.IsEmpty)
        {
            return false;
        }

        ref var field = ref EditorRef(box);
        if (field.ReadOnly)
        {
            return false;
        }

        if (field.Secret is { } secret)
        {
            return ReplaceSecret(box, secret, start, end, insert, source);
        }

        if (field.MaxLength > 0 && !insert.IsEmpty)
        {
            int given = insert.Length;
            insert = Fit(LineChars(field.Line), start, end, insert, field.MaxLength);
            if (start == end && insert.IsEmpty)
            {
                return false;
            }

            if (insert.Length != given)
            {
                spans = default;
            }
        }

        if (field.Filter is { } filter && !Takes(filter, field.Line, start, end, insert, source))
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
        Placed(ref ed, caret < 0 ? start + insert.Length : caret, start + insert.Length);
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
        ed.FollowCaret = ed.ShowCaret = true;
    }

    /// <summary>Whether a field's filter takes an edit. The text it is given stays, though it makes more text.</summary>
    bool Takes(FieldEditFilter filter, int line, int start, int end, ReadOnlySpan<char> insert, EditSource source)
    {
        Arena.Chars.Hold();
        try { return filter(LineChars(line), start, end, insert, source); }
        finally { Arena.Chars.Release(); }
    }

    /// <summary>
    /// After an edit: show or hide the placeholder, repaint, and tell the editor's listeners. The text they are given stays,
    /// though they make more text.
    /// </summary>
    void Edited(int box)
    {
        ref var ed = ref EditorRef(box);
        var draft = ed.Draft;
        draft?.Edited();
        var signal = ed.Value;
        var changed = ed.Changed;
        int line = ed.Line, lineGen = Tree.Generation(line);
        HidePlaceholder(ed);
        var secret = ed.Secret;
        InvalidatePaint(box);
        if (changed != null)
        {
            Arena.Chars.Hold();
            try { changed(secret != null ? secret.Text : LineChars(line)); }
            finally { Arena.Chars.Release(); }
        }

        if (signal != null && Tree.IsLive(line, lineGen))
        {
            var now = secret != null ? secret.Text : LineChars(line);
            if (!signal.Peek().AsSpan().SequenceEqual(now))
            {
                signal.Set(now.ToString());
            }
        }

        if (draft is not null && signal is null && changed is null)
        {
            draft.ForgetReported();
        }
    }

    void MoveCaret(int box, int to, bool extend, bool upstream = false, float goalX = float.NaN)
    {
        ref var ed = ref EditorRef(box);
        ed.History?.Close();
        ForgetTyping(ref ed);
        bool bare = !extend && !ed.HasSelection && ed.ComposeStart < 0;
        ed.Caret = to;
        if (!extend)
        {
            ed.Anchor = to;
        }

        ed.Upstream = upstream;
        ed.GoalX = goalX;
        ed.FollowCaret = ed.ShowCaret = true;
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
        if (MovedCaret.IsAlive && MovedCaret.Id != box)
        {
            InvalidatePaint(MovedCaret.Id);
        }

        MovedCaret = NodeOf(box);
    }

    /// <summary>A key pressed in a focused editor. Returns false for keys it leaves to others (Escape, Tab, unknown shortcuts; Enter in a field).</summary>
    internal bool EditorKeyDown(int box, in KeyDownEvent k, IClipboard clipboard)
    {
        ref var ed = ref EditorRef(box);
        if (ed.Composing)
        {
            return true;
        }

        if (ed.Passes is { } passes && passes(k, ed.Anchor, ed.Caret, LineChars(ed.Line).Length))
        {
            return false;
        }

        ed = ref EditorRef(box);
        var text = LineChars(ed.Line);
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
                EditorCommand(box, EditCommand.SelectAll, clipboard, run: true);
                return true;
            case Key.C:
                EditorCommand(box, EditCommand.Copy, clipboard, run: true);
                return true;
            case Key.X:
                EditorCommand(box, EditCommand.Cut, clipboard, run: true);
                return true;
            case Key.V:
                EditorCommand(box, EditCommand.Paste, clipboard, run: true);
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
                return EditorCommand(box, shift ? EditCommand.Redo : EditCommand.Undo, clipboard, run: true) || HasUndoSteps(box);
            case Key.Y when !ApplePlatforms.Running:
                return EditorCommand(box, EditCommand.Redo, clipboard, run: true) || HasUndoSteps(box);
        }
        return false;
    }

    /// <summary>Whether an editor has steps to undo or make again: until it does, those keys are for what is around it.</summary>
    internal bool HasUndoSteps(int box) => EditorRef(box).History is { Steps: > 0 };

    /// <summary>
    /// Whether an edit command applies to an editor now, and with <paramref name="run"/>, does it: what a menu's Cut,
    /// Copy and Paste ask, and what the keys do. A password field copies and cuts nothing, and a read-only one changes
    /// nothing.
    /// </summary>
    internal bool EditorCommand(int box, EditCommand command, IClipboard clipboard, bool run)
    {
        ref var ed = ref EditorRef(box);
        if (ed.Composing)
        {
            return false;
        }

        int lo = ed.SelectionStart, hi = ed.SelectionEnd;
        bool selected = lo != hi, open = !ed.ReadOnly, secret = ed.Secret != null;
        switch (command)
        {
            case EditCommand.SelectAll:
                {
                    int length = LineChars(ed.Line).Length;
                    if (length == 0 || !run)
                    {
                        return length > 0;
                    }

                    ed.History?.Close();
                    ForgetTyping(ref ed);
                    ed.Anchor = 0;
                    ed.Caret = length;
                    ed.Upstream = false;
                    ed.GoalX = float.NaN;
                    InvalidatePaint(box);
                    return true;
                }
            case EditCommand.Copy:
                if (!selected || secret)
                {
                    return false;
                }

                if (run)
                {
                    Copy(box, lo, hi, clipboard);
                }

                return true;
            case EditCommand.Cut:
                if (!selected || secret || !open)
                {
                    return false;
                }

                if (run)
                {
                    Copy(box, lo, hi, clipboard);
                    Replace(box, lo, hi, default, EditKind.Other, EditSource.Cut);
                }

                return true;
            case EditCommand.Delete:
                if (!selected || !open)
                {
                    return false;
                }

                if (run)
                {
                    Replace(box, lo, hi, default, EditKind.Other, EditSource.Erasing);
                }

                return true;
            case EditCommand.Paste:
                {
                    if (!open || !clipboard.HasText)
                    {
                        return false;
                    }

                    if (run)
                    {
                        if (clipboard.GetText() is not { Length: > 0 } pasted)
                        {
                            return false;
                        }

                        EditorPaste(box, pasted);
                    }

                    return true;
                }
            case EditCommand.Undo:
                if (!open || ed.History is not { CanUndo: true })
                {
                    return false;
                }

                if (run)
                {
                    Undo(box);
                }

                return true;
            case EditCommand.Redo:
                if (!open || ed.History is not { CanRedo: true })
                {
                    return false;
                }

                if (run)
                {
                    Redo(box);
                }

                return true;
        }
        return false;
    }

    /// <summary>Paste text over an editor's selection, with the formats it was copied with here.</summary>
    internal void EditorPaste(int box, string pasted)
    {
        pasted = pasted.Replace("\r\n", "\n");
        EndComposition(box);
        Insert(box, pasted, EditKind.Other, EditSource.Paste, PastedFormats(box, pasted));
    }

    /// <summary>
    /// The part of <paramref name="insert"/> that fits a field of at most <paramref name="max"/> graphemes in place of
    /// [<paramref name="start"/>, <paramref name="end"/>) of <paramref name="text"/>: whole graphemes of it, dropped
    /// from its end until the text it would make fits. A mark or joiner typed on the last grapheme adds none.
    /// </summary>
    ReadOnlySpan<char> Fit(ReadOnlySpan<char> text, int start, int end, ReadOnlySpan<char> insert, int max)
    {
        int keep = insert.Length;
        while (keep > 0 && GraphemesAfter(text, start, end, insert[..keep]) > max)
        {
            keep = TextBoundaries.PreviousGrapheme(insert, keep);
        }

        return insert[..keep];
    }

    /// <summary>How many graphemes <paramref name="text"/> has with [<paramref name="start"/>, <paramref name="end"/>) replaced by <paramref name="insert"/>.</summary>
    int GraphemesAfter(ReadOnlySpan<char> text, int start, int end, ReadOnlySpan<char> insert)
    {
        int length = start + insert.Length + (text.Length - end);
        int at = _scratchLength;
        ScratchReserve(length);
        var joined = _scratch.AsSpan(at, length);
        text[..start].CopyTo(joined);
        insert.CopyTo(joined[start..]);
        text[end..].CopyTo(joined[(start + insert.Length)..]);
        int count = SecretText.Graphemes(joined);
        joined.Clear();
        return count;
    }

    /// <summary>
    /// An edit to a password field: [<paramref name="start"/>, <paramref name="end"/>) of what its line shows, made
    /// to its text, which the line then shows again. Its filter and listeners are told the text, and no undo is kept.
    /// </summary>
    bool ReplaceSecret(int box, SecretText secret, int start, int end, ReadOnlySpan<char> insert, EditSource source)
    {
        ref var ed = ref EditorRef(box);
        int from = secret.Offset(start), to = secret.Offset(end);
        if (ed.MaxLength > 0 && !insert.IsEmpty)
        {
            insert = Fit(secret.Text, from, to, insert, ed.MaxLength);
            if (from == to && insert.IsEmpty)
            {
                return false;
            }
        }

        if (ed.Filter is { } filter && !filter(secret.Text, from, to, insert, source))
        {
            return false;
        }

        secret.Replace(from, to, insert);
        ShowSecret(box, secret);
        int caret = secret.Index(from + insert.Length);
        ed = ref EditorRef(box);
        Placed(ref ed, caret, caret);
        Edited(box);
        return true;
    }

    /// <summary>Puts on a password field's line what it shows of its text: a mask character a grapheme, or the text.</summary>
    void ShowSecret(int box, SecretText secret)
    {
        int line = EditorRef(box).Line;
        if (_privateLines != null && _privateLines.Contains(line))
        {
            WipeRun(line);
        }

        if (secret.Revealed)
        {
            (_privateLines ??= new()).Add(line);
            SetTextOf(line, secret.Text);
            return;
        }

        _privateLines?.Remove(line);
        int n = SecretText.Graphemes(secret.Text);
        int at = _scratchLength;
        ScratchReserve(n);
        var mask = _scratch.AsSpan(at, n);
        mask.Fill(secret.Mask);
        _scratchLength += n;
        try { SetTextOf(line, mask); }
        finally { _scratchLength = at; }
    }

    /// <summary>Text nodes showing a revealed password: shaped without the word cache, and cleared before their text is replaced or freed.</summary>
    HashSet<int>? _privateLines;

    /// <summary>Clear a text node's characters and glyphs where they lie, to their runs' whole capacity, before they are replaced or freed.</summary>
    void WipeRun(int id)
    {
        ref var run = ref Runs[Tree.Payload(id)];
        Arena.Chars.AsSpan(run.Offset, TextArena.CapacityOf(run.Class)).Clear();
        if (run.GlyphClass != TextRun.NoSlot)
        {
            Glyphs.Items.AsSpan(run.GlyphOffset, SlotArena<ShapedGlyph>.CapacityOf(run.GlyphClass)).Clear();
        }
    }

    /// <summary>The editor's line node is about to be freed: clear it if it shows a revealed password.</summary>
    void ForgetSecretLine(int line)
    {
        if (_privateLines != null && _privateLines.Remove(line))
        {
            WipeRun(line);
        }
    }

    /// <summary>Whether a text node shows a revealed password.</summary>
    internal bool IsPrivateLine(int id) => _privateLines != null && _privateLines.Contains(id);

    void SetSecretText(int box, SecretText secret, ReadOnlySpan<char> value)
    {
        ref var ed = ref EditorRef(box);
        if (secret.Text.SequenceEqual(value))
        {
            return;
        }

        secret.Set(value);
        ShowSecret(box, secret);
        ed = ref EditorRef(box);
        int end = secret.LineLength;
        Placed(ref ed, end, end);
        var signal = ed.Value;
        if (ed.Placeholder != 0)
        {
            SetHidden(NodeOf(ed.Placeholder), !value.IsEmpty);
        }

        InvalidatePaint(box);
        if (signal != null && !signal.Peek().AsSpan().SequenceEqual(value))
        {
            signal.Set(value.ToString());
        }
    }

    /// <summary>Shows a password field's text, or masks it again, keeping the caret and selection where they were in it.</summary>
    internal void RevealSecret(int box, bool revealed)
    {
        ref var ed = ref EditorRef(box);
        if (ed.Secret is not { } secret || secret.Revealed == revealed)
        {
            return;
        }

        int caret = secret.Offset(ed.Caret), anchor = secret.Offset(ed.Anchor);
        secret.Revealed = revealed;
        ShowSecret(box, secret);
        ed = ref EditorRef(box);
        Placed(ref ed, secret.Index(caret), secret.Index(anchor));
        InvalidatePaint(box);
    }

    /// <summary>Makes an editor read-only or editable again: its caret, selection and copy stay; its edits go.</summary>
    internal void SetReadOnly(int box, bool readOnly)
    {
        ref var ed = ref EditorRef(box);
        if (ed.ReadOnly == readOnly)
        {
            return;
        }

        if (readOnly)
        {
            CommitComposition(box);
            ed = ref EditorRef(box);
            ed.History?.Close();
        }

        ed.ReadOnly = readOnly;
        SetComponentStates(NodeOf(box), NodeStates.ReadOnly, readOnly ? NodeStates.ReadOnly : NodeStates.None);
        TextInputVersion++;
        InvalidatePaint(box);
    }

    /// <summary>Moves when what a focused editor takes changes (made read-only or not), so its window starts or stops text input.</summary>
    internal int TextInputVersion;

    /// <summary>
    /// Type text over the selection. A field is one line: line breaks and tabs become spaces. A text area
    /// keeps tabs and makes every line break a line feed. Other control characters are dropped.
    /// </summary>
    internal void Insert(int box, ReadOnlySpan<char> s, EditKind kind = EditKind.Typing, EditSource source = EditSource.Typing, ReadOnlySpan<FormatSpan> spans = default)
    {
        ref var ed = ref EditorRef(box);
        InsertOver(box, ed.SelectionStart, ed.SelectionEnd, s, kind, source, spans);
    }

    /// <summary>As <see cref="Insert"/>, over [<paramref name="start"/>, <paramref name="end"/>) of what the line shows.</summary>
    void InsertOver(int box, int start, int end, ReadOnlySpan<char> s, EditKind kind, EditSource source, ReadOnlySpan<FormatSpan> spans = default)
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
        try { Replace(box, start, end, _scratch.AsSpan(at, n), kind, source, n == s.Length ? spans : default); }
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
        EndComposition(box);
        if (!InsertCompleted(box, buffer[..n]))
        {
            Insert(box, buffer[..n]);
        }

        CatchUp(box);
        return true;
    }

    void Undo(int box)
    {
        ref var ed = ref EditorRef(box);
        if (ed.ReadOnly || ed.History is not { CanUndo: true } history)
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
        if (ed.Filter is { } filter && !Takes(filter, ed.Line, e.Start, e.Start + e.Inserted, removed, EditSource.Undo))
        {
            _scratchLength = at;
            ed = ref EditorRef(box);
            ed.History?.Redo();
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
        if (ed.ReadOnly || ed.History is not { CanRedo: true } history)
        {
            return;
        }

        var e = history.Redo();
        if (e.FormatOnly)
        {
            Reformat(box, e, history.InsertedSpansOf(e));
            return;
        }
        if (ed.Filter is { } filter && !Takes(filter, ed.Line, e.Start, e.Start + e.Removed, history.InsertedOf(e), EditSource.Redo))
        {
            history.Undo();
            return;
        }
        ed = ref EditorRef(box);
        SpliceLine(ed.Line, e.Start, e.Start + e.Removed, history.InsertedOf(e), history.InsertedSpansOf(e));
        Placed(ref ed, e.Start + e.Inserted, e.Start + e.Inserted);
        Edited(box);
    }

    /// <summary>
    /// The input method's text in progress. It is shown in place of the selection, underlined, and is not
    /// the editor's text yet: listeners hear nothing, and undo skips it, until the input method commits
    /// (a <see cref="TextInputEvent"/>). Empty text ends the composition.
    /// </summary>
    internal bool EditorComposition(int box, in CompositionEvent c)
    {
        ref var ed = ref EditorRef(box);
        if (ed.ReadOnly || ed.Secret != null)
        {
            return true;
        }

        var text = c.Text.AsSpan();
        if (!ed.Composing)
        {
            if (text.IsEmpty)
            {
                return true;
            }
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
            ed.Draft?.Open();
        }
        int start = ed.ComposeStart;
        if (text.IsEmpty)
        {
            EndComposition(box);
            CatchUp(box);
        }
        else
        {
            SpliceLine(ed.Line, start, start + ed.ComposeLength, text);
            ed.ComposeLength = text.Length;
            ed.ComposeMarkStart = Math.Clamp(c.SelectionStart, 0, text.Length);
            ed.ComposeMarkLength = Math.Clamp(c.SelectionLength, 0, text.Length - ed.ComposeMarkStart);
            int caret = start + ed.ComposeMarkStart;
            Placed(ref ed, caret, caret);
            HidePlaceholder(ed);
        }

        InvalidatePaint(box);
        return true;
    }

    /// <summary>The placeholder shows while the editor shows no character, one in progress included.</summary>
    void HidePlaceholder(in EditorState ed)
    {
        if (ed.Placeholder != 0)
        {
            SetHidden(NodeOf(ed.Placeholder), Runs[Tree.Payload(ed.Line)].Length > 0);
        }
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

        HidePlaceholder(ed);
    }

    /// <summary>Losing focus while composing keeps what was composed, as typed text.</summary>
    internal void CommitComposition(int box)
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

        CatchUp(box);
    }

    /// <summary>An input method's text in progress has ended: a field that commits shows its value, if that changed meanwhile and nothing was typed.</summary>
    void CatchUp(int box)
    {
        ref var ed = ref EditorRef(box);
        if (!Unsafe.IsNullRef(ref ed))
        {
            ed.Draft?.CatchUp();
        }
    }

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
            LightBorder(id, ref ed, focused);
            InvalidatePaint(id);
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

    /// <summary>How far a text area can scroll: what of its text is taller than it.</summary>
    internal float EditorScrollRoom(int box)
    {
        ref var ed = ref EditorRef(box);
        if (!ed.Multiline)
        {
            return 0;
        }

        ref var run = ref EditorRun(ed.Line);
        TextLine single = default;
        return MathF.Max(0, Paragraph(ref run, ref single).Height(run.LineHeight) - VisibleHeight(box));
    }

    /// <summary>Scroll a text area by a wheel's delta. Returns whether it moved.</summary>
    internal bool EditorScroll(int box, Point delta) => EditorScrollTo(box, EditorRef(box).ScrollY - delta.Y);

    /// <summary>Scroll a text area to an offset, as far as its text goes. Returns whether it moved.</summary>
    internal bool EditorScrollTo(int box, float y)
    {
        y = Math.Clamp(y, 0, EditorScrollRoom(box));
        ref var ed = ref EditorRef(box);
        if (y == ed.ScrollY)
        {
            return false;
        }

        ed.ScrollY = y;
        ed.FollowCaret = false;
        Tree.MarkMoved(box, MoveMarks.Scrolled);
        InvalidatePaint(box);
        return true;
    }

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
        at = PlaceOf(lineNode).ToLocal(at);
        float x = at.X + ed.ScrollX, y = at.Y + ed.ScrollY;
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
        var scrolled = (ed.ScrollX, ed.ScrollY);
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
        if (scrolled != (ed.ScrollX, ed.ScrollY))
        {
            Tree.MarkMoved(box, MoveMarks.Scrolled);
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
